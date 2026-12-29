#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace CosmoReels.AnimPass {

    /// <summary>
    /// Animation pass tooling for the AnyRPG character controller.
    ///
    /// Dump:  writes every layer, state machine, state, motion and
    ///        transition (with durations) of the base character
    ///        controller to anim-controller-dump.txt in the project
    ///        root, so tuning decisions rest on the authored facts.
    /// Apply: retunes the locomotion family of transitions in the base
    ///        controller (the one every override controller inherits):
    ///        landings, the jump to fall apex melt, and movement blend
    ///        tree entries and exits that were authored at duration 0
    ///        and therefore snap. AnyState action transitions
    ///        (attacks, casts, actions) are left exactly as authored:
    ///        combat responsiveness is a design choice, not a defect.
    ///        Every change is logged, the asset is saved, and the
    ///        tuned values are read back from the saved asset.
    /// </summary>
    public static class AnimPassTuning {

        private const string ControllerPath = "Assets/AnyRPG/Core/System/Animation/Controllers/AnyRPGCharacterAnimationController.controller";
        private const string DumpPath = "anim-controller-dump.txt";

        public static void Dump() {
            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (controller == null) {
                Debug.LogError("[AnimPass] controller not found at " + ControllerPath);
                EditorApplication.Exit(1);
                return;
            }
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("Controller: " + controller.name);
            foreach (AnimatorControllerLayer layer in controller.layers) {
                sb.AppendLine($"LAYER {layer.name} blendingMode={layer.blendingMode} ikPass={layer.iKPass} defaultWeight={layer.defaultWeight}");
                DumpStateMachine(layer.stateMachine, sb, "  ");
            }
            File.WriteAllText(DumpPath, sb.ToString());
            Debug.Log("[AnimPass] dump written to " + DumpPath);
        }

        private static void DumpStateMachine(AnimatorStateMachine sm, StringBuilder sb, string indent) {
            sb.AppendLine($"{indent}STATEMACHINE {sm.name}");
            foreach (ChildAnimatorState child in sm.states) {
                AnimatorState state = child.state;
                string motionDesc = DescribeMotion(state.motion);
                sb.AppendLine($"{indent}  STATE {state.name} motion={motionDesc} speed={state.speed} cycleOffset={state.cycleOffset}");
                foreach (AnimatorStateTransition t in state.transitions) {
                    sb.AppendLine($"{indent}    -> {DestinationName(t)} duration={t.duration:F3} hasExitTime={t.hasExitTime} exitTime={t.exitTime:F3} conditions={t.conditions.Length} canTransitionToSelf={t.canTransitionToSelf}");
                }
            }
            foreach (AnimatorTransition t in sm.entryTransitions) {
                sb.AppendLine($"{indent}  ENTRY -> {DestinationName(t)} conditions={t.conditions.Length}");
            }
            foreach (ChildAnimatorStateMachine childSm in sm.stateMachines) {
                DumpStateMachine(childSm.stateMachine, sb, indent + "  ");
            }
        }

        private static string DestinationName(AnimatorTransitionBase t) {
            if (t.destinationState != null) return "STATE:" + t.destinationState.name;
            if (t.destinationStateMachine != null) return "SM:" + t.destinationStateMachine.name;
            if (t.isExit) return "EXIT";
            return "?";
        }

        private static string DescribeMotion(Motion motion) {
            if (motion == null) return "none";
            BlendTree bt = motion as BlendTree;
            if (bt != null) {
                StringBuilder sb = new StringBuilder();
                sb.Append($"BlendTree({bt.blendType}, {bt.blendParameter}/{bt.blendParameterY})[");
                foreach (ChildMotion child in bt.children) {
                    sb.Append($"{child.motion?.name}@{child.threshold:F2}; ");
                }
                sb.Append("]");
                return sb.ToString();
            }
            return motion.name;
        }

        // ---- tuning ----

        private class TuneStats {
            public int landEntries;
            public int landExits;
            public int jumpToFall;
            public int movementEntries;
            public int movementExits;
            public int fallToMovement;
            public int untouched;
        }

        public static void Apply() {
            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (controller == null) {
                Debug.LogError("[AnimPass] controller not found at " + ControllerPath);
                EditorApplication.Exit(1);
                return;
            }
            TuneStats stats = new TuneStats();
            foreach (AnimatorControllerLayer layer in controller.layers) {
                TuneStateMachine(layer.stateMachine, stats);
            }
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
            Debug.Log($"[AnimPass] tuning applied: landEntries={stats.landEntries} landExits={stats.landExits} jumpToFall={stats.jumpToFall} movementEntries={stats.movementEntries} movementExits={stats.movementExits} fallToMovement={stats.fallToMovement} untouched={stats.untouched}");

            // verify from the saved asset: reload and recount zero durations
            AssetDatabase.Refresh();
            AnimatorController reloaded = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            int zeroCount = 0, totalCount = 0;
            foreach (AnimatorControllerLayer layer in reloaded.layers) {
                CountTransitions(layer.stateMachine, ref zeroCount, ref totalCount);
            }
            Debug.Log($"[AnimPass] verify after save: {totalCount} state transitions, {zeroCount} still at duration 0");
        }

        private static void CountTransitions(AnimatorStateMachine sm, ref int zeroCount, ref int totalCount) {
            foreach (ChildAnimatorState child in sm.states) {
                foreach (AnimatorStateTransition t in child.state.transitions) {
                    totalCount++;
                    if (t.duration <= 0.0001f) zeroCount++;
                }
            }
            foreach (ChildAnimatorStateMachine childSm in sm.stateMachines) {
                CountTransitions(childSm.stateMachine, ref zeroCount, ref totalCount);
            }
        }

        private static bool IsMovementState(AnimatorState state) {
            return state != null && (state.motion as BlendTree) != null;
        }

        private static void TuneStateMachine(AnimatorStateMachine sm, TuneStats stats) {
            foreach (ChildAnimatorState child in sm.states) {
                AnimatorState src = child.state;
                foreach (AnimatorStateTransition t in src.transitions) {
                    AnimatorState dst = t.destinationState;
                    string srcName = src.name ?? "";
                    string dstName = dst != null ? dst.name : "";
                    bool tuned = true;
                    if (dstName.Contains("Land")) {
                        // landing must read instantly, then melt
                        if (t.duration < 0.08f) t.duration = 0.08f;
                        stats.landEntries++;
                    } else if (srcName.Contains("Land")) {
                        // knees take the landing: a real blend out of the land pose
                        t.duration = 0.18f;
                        stats.landExits++;
                    } else if (srcName.Contains("Jump") && dstName.Contains("Fall")) {
                        // apex melt instead of a pose snap at the top of the jump
                        if (t.duration < 0.15f) t.duration = 0.15f;
                        stats.jumpToFall++;
                    } else if (srcName.Contains("Fall") && IsMovementState(dst)) {
                        if (t.duration < 0.10f) t.duration = 0.10f;
                        stats.fallToMovement++;
                    } else if (IsMovementState(dst) && t.duration <= 0.0001f && !srcName.Contains("Attack") && !srcName.Contains("Cast") && !srcName.Contains("Action")) {
                        t.duration = 0.12f;
                        stats.movementEntries++;
                    } else if (IsMovementState(src) && dstName.Contains("Idle") && t.duration <= 0.0001f) {
                        t.duration = 0.12f;
                        stats.movementExits++;
                    } else {
                        tuned = false;
                    }
                    if (!tuned) stats.untouched++;
                }
            }
            foreach (ChildAnimatorStateMachine childSm in sm.stateMachines) {
                TuneStateMachine(childSm.stateMachine, stats);
            }
        }
    }
}
#endif
