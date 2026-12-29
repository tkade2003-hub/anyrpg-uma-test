using System.Collections.Generic;
using UnityEngine;

namespace AnyRPG {

    /// <summary>
    /// Procedural locomotion polish for humanoid units. UnitAnimator.Init
    /// attaches this next to the UnitAnimationEventReceiver, on the same
    /// GameObject as the unit's Animator.
    ///
    /// Two passes, both skipped unless the animator carries a human
    /// avatar, and both suspended while the template's own parameters
    /// say the unit is airborne, swimming, flying, riding, or dead:
    ///
    /// 1. Foot planting (OnAnimatorIK). The base character controller's
    ///    Base Layer already runs with its IK Pass on, so Unity's
    ///    built in humanoid foot IK is available. When an animated foot
    ///    comes down close to the ground and slows, its world position
    ///    is captured and the leg is solved back to that exact spot
    ///    until the animation carries the foot far enough away to
    ///    release it. That is foot locking: a planted foot does not
    ///    skate. The pelvis is eased toward the planted feet so knees
    ///    stay natural on slopes and steps.
    ///
    /// 2. Body language (LateUpdate). The hips, spine, and chest pitch
    ///    forward with acceleration and speed, roll into turns, and the
    ///    chest lags the pelvis in yaw while turning, a shoulder
    ///    counter-lag. All angles are small and smoothed, so the body
    ///    tips into movement instead of staying bolt upright.
    ///
    /// Bones are resolved lazily through the humanoid avatar and
    /// re-resolved whenever they vanish, because UMA rebuilds the
    /// skeleton when a character is created or re-equipped.
    /// </summary>
    [DisallowMultipleComponent]
    public class LocomotionPolish : MonoBehaviour {

        [Header("Foot Planting")]
        [Tooltip("Master switch for IK foot planting.")]
        public bool footPlanting = true;
        [Tooltip("The animated foot must be within this height of the ground (m) to plant.")]
        public float plantHeight = 0.13f;
        [Tooltip("The animated foot's horizontal speed must be under this (m/s) to plant.")]
        public float plantMaxFootSpeed = 0.85f;
        [Tooltip("The animated foot's downward speed must be under this (m/s) to plant; blocks planting a foot that is lifting off.")]
        public float plantMaxRiseSpeed = 0.35f;
        [Tooltip("A planted foot releases when the animated foot moves this far (m) from the plant spot.")]
        public float releaseDistance = 0.5f;
        [Tooltip("A planted foot releases when the animated foot rises this high (m) above the ground.")]
        public float releaseHeight = 0.3f;
        [Tooltip("How fast the IK weight ramps in and out (per second).")]
        public float weightRamp = 10f;
        [Tooltip("Ground probe distances around the animated foot (m).")]
        public float groundProbeUp = 0.6f;
        public float groundProbeDown = 1.4f;
        [Tooltip("Foot planting is skipped beyond this distance from the main camera (m). 0 disables the cull.")]
        public float cullDistance = 45f;

        [Header("Body Language")]
        [Tooltip("Master switch for procedural lean.")]
        public bool bodyLean = true;
        [Tooltip("Degrees of forward pitch per m/s^2 of forward acceleration.")]
        public float accelLeanDegrees = 0.9f;
        [Tooltip("Degrees of forward pitch per m/s of forward speed.")]
        public float speedLeanDegrees = 0.55f;
        [Tooltip("Forward pitch clamp (degrees). Backward pitch is clamped to a quarter of this.")]
        public float maxForwardLean = 10f;
        [Tooltip("Degrees of roll into a turn per degree/second of turn rate, scaled by speed.")]
        public float turnRollDegrees = 0.045f;
        [Tooltip("Turn roll clamp (degrees).")]
        public float maxTurnRoll = 7f;
        [Tooltip("Degrees the chest lags the pelvis per degree/second of turn rate.")]
        public float counterLagDegrees = 0.05f;
        [Tooltip("Counter lag clamp (degrees).")]
        public float maxCounterLag = 8f;

        private Animator animator;
        private Transform hipsBone;
        private Transform spineBone;
        private Transform chestBone;
        private Transform leftFootBone;
        private Transform rightFootBone;
        private bool bonesResolved = false;
        private float nextBoneResolveTime = 0f;

        private HashSet<string> parameterNames = null;

        private class FootState {
            public bool planted = false;
            public Vector3 plantPosition = Vector3.zero;
            public Quaternion plantRotation = Quaternion.identity;
            public float weight = 0f;
            public float groundOffset = 0f;
            public Vector3 lastAnimatedPosition = Vector3.zero;
            public Vector3 animatedVelocity = Vector3.zero;
            public bool hasLastPosition = false;
        }

        private readonly FootState leftFoot = new FootState();
        private readonly FootState rightFoot = new FootState();
        private bool ikWasActive = false;

        private Vector3 lastRootPosition = Vector3.zero;
        private Vector3 lastRootForward = Vector3.forward;
        private bool hasLastRoot = false;
        private Vector3 smoothedVelocity = Vector3.zero;
        private Vector3 smoothedAcceleration = Vector3.zero;
        private float smoothedTurnRate = 0f;
        private float smoothedPitch = 0f;
        private float smoothedRoll = 0f;
        private float smoothedCounterLag = 0f;
        private float pelvisShift = 0f;

        private int groundMask = -1;

        private void Awake() {
            animator = GetComponent<Animator>();
            // probe everything except this unit's own layer and Ignore Raycast
            groundMask = -1 & ~(1 << gameObject.layer) & ~(1 << 2);
        }

        private bool HasParameter(string parameterName) {
            if (animator == null) {
                return false;
            }
            if (parameterNames == null) {
                parameterNames = new HashSet<string>();
                foreach (AnimatorControllerParameter parameter in animator.parameters) {
                    parameterNames.Add(parameter.name);
                }
            }
            return parameterNames.Contains(parameterName);
        }

        /// <summary>
        /// True when the template's own state vocabulary says the unit
        /// is in ground locomotion: not jumping or falling, not
        /// swimming, flying, riding, or dead.
        /// </summary>
        private bool InGroundLocomotion() {
            if (animator == null || animator.avatar == null || animator.avatar.isHuman == false || animator.enabled == false) {
                return false;
            }
            if (HasParameter("Jumping") && animator.GetInteger("Jumping") != 0) {
                return false;
            }
            if (HasParameter("Falling") && animator.GetBool("Falling")) {
                return false;
            }
            if (HasParameter("Swimming") && animator.GetBool("Swimming")) {
                return false;
            }
            if (HasParameter("Flying") && animator.GetBool("Flying")) {
                return false;
            }
            if (HasParameter("Riding") && animator.GetBool("Riding")) {
                return false;
            }
            if (HasParameter("IsDead") && animator.GetBool("IsDead")) {
                return false;
            }
            return true;
        }

        private bool TryResolveBones() {
            if (animator == null || animator.avatar == null || animator.avatar.isHuman == false) {
                return false;
            }
            hipsBone = animator.GetBoneTransform(HumanBodyBones.Hips);
            leftFootBone = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            rightFootBone = animator.GetBoneTransform(HumanBodyBones.RightFoot);
            spineBone = animator.GetBoneTransform(HumanBodyBones.Spine);
            chestBone = animator.GetBoneTransform(HumanBodyBones.Chest);
            if (chestBone == null) {
                chestBone = animator.GetBoneTransform(HumanBodyBones.UpperChest);
            }
            bonesResolved = (hipsBone != null && leftFootBone != null && rightFootBone != null);
            return bonesResolved;
        }

        private bool BonesReady() {
            // UMA rebuilds destroy the skeleton under us; Unity reports
            // destroyed transforms as null, which is the re-resolve cue.
            if (bonesResolved && hipsBone != null && leftFootBone != null && rightFootBone != null) {
                return true;
            }
            bonesResolved = false;
            if (Time.time < nextBoneResolveTime) {
                return false;
            }
            nextBoneResolveTime = Time.time + 0.5f;
            return TryResolveBones();
        }

        // ---------------------------------------------------------------
        // Foot planting
        // ---------------------------------------------------------------

        private void OnAnimatorIK(int layerIndex) {
            if (animator == null) {
                return;
            }
            bool active = footPlanting && InGroundLocomotion() && WithinCullDistance();
            if (active == false) {
                if (ikWasActive) {
                    // never leave stale IK weights behind
                    animator.SetIKPositionWeight(AvatarIKGoal.LeftFoot, 0f);
                    animator.SetIKRotationWeight(AvatarIKGoal.LeftFoot, 0f);
                    animator.SetIKPositionWeight(AvatarIKGoal.RightFoot, 0f);
                    animator.SetIKRotationWeight(AvatarIKGoal.RightFoot, 0f);
                    leftFoot.planted = false;
                    rightFoot.planted = false;
                    leftFoot.weight = 0f;
                    rightFoot.weight = 0f;
                    ikWasActive = false;
                }
                return;
            }
            if (BonesReady() == false) {
                return;
            }
            ikWasActive = true;

            ProcessFoot(leftFoot, leftFootBone, AvatarIKGoal.LeftFoot);
            ProcessFoot(rightFoot, rightFootBone, AvatarIKGoal.RightFoot);

            // ease the pelvis toward the planted feet so the solved
            // legs keep natural knees on slopes and steps
            float targetShift = 0f;
            bool anyPlanted = false;
            if (leftFoot.planted && leftFoot.weight > 0.5f) {
                targetShift = leftFoot.groundOffset;
                anyPlanted = true;
            }
            if (rightFoot.planted && rightFoot.weight > 0.5f) {
                targetShift = anyPlanted ? Mathf.Min(targetShift, rightFoot.groundOffset) : rightFoot.groundOffset;
                anyPlanted = true;
            }
            if (anyPlanted == false) {
                targetShift = 0f;
            }
            targetShift = Mathf.Clamp(targetShift, -0.22f, 0.08f);
            pelvisShift = Mathf.Lerp(pelvisShift, targetShift, 1f - Mathf.Exp(-10f * Time.deltaTime));
            if (Mathf.Abs(pelvisShift) > 0.001f && hipsBone != null) {
                hipsBone.position += Vector3.up * pelvisShift;
            }
        }

        private bool WithinCullDistance() {
            if (cullDistance <= 0f) {
                return true;
            }
            Camera mainCamera = Camera.main;
            if (mainCamera == null) {
                return true;
            }
            return (mainCamera.transform.position - transform.position).sqrMagnitude <= cullDistance * cullDistance;
        }

        private void ProcessFoot(FootState foot, Transform bone, AvatarIKGoal goal) {
            Vector3 animatedPosition = bone.position;

            if (foot.hasLastPosition) {
                float dt = Mathf.Max(Time.deltaTime, 0.0001f);
                Vector3 rawVelocity = (animatedPosition - foot.lastAnimatedPosition) / dt;
                foot.animatedVelocity = Vector3.Lerp(foot.animatedVelocity, rawVelocity, 0.5f);
            }
            foot.lastAnimatedPosition = animatedPosition;
            foot.hasLastPosition = true;

            RaycastHit hit;
            bool hasGround = Physics.Raycast(animatedPosition + Vector3.up * groundProbeUp, Vector3.down, out hit, groundProbeUp + groundProbeDown, groundMask, QueryTriggerInteraction.Ignore);
            float heightAboveGround = hasGround ? animatedPosition.y - hit.point.y : float.MaxValue;

            if (foot.planted == false) {
                float horizontalSpeed = new Vector2(foot.animatedVelocity.x, foot.animatedVelocity.z).magnitude;
                if (hasGround
                    && heightAboveGround <= plantHeight
                    && horizontalSpeed <= plantMaxFootSpeed
                    && foot.animatedVelocity.y <= plantMaxRiseSpeed) {
                    foot.planted = true;
                    float ankleHeight = Mathf.Clamp(heightAboveGround, 0.03f, 0.16f);
                    foot.plantPosition = new Vector3(animatedPosition.x, hit.point.y + ankleHeight, animatedPosition.z);
                    // keep the foot's own facing, tilted onto the ground plane
                    foot.plantRotation = Quaternion.FromToRotation(Vector3.up, hit.normal) * bone.rotation;
                }
            } else {
                float horizontalDistance = new Vector2(animatedPosition.x - foot.plantPosition.x, animatedPosition.z - foot.plantPosition.z).magnitude;
                if (hasGround == false || horizontalDistance > releaseDistance || heightAboveGround > releaseHeight) {
                    foot.planted = false;
                }
            }

            foot.groundOffset = foot.planted ? (foot.plantPosition.y - animatedPosition.y) : 0f;

            float targetWeight = foot.planted ? 1f : 0f;
            foot.weight = Mathf.MoveTowards(foot.weight, targetWeight, weightRamp * Time.deltaTime);
            if (foot.weight > 0.001f) {
                animator.SetIKPositionWeight(goal, foot.weight);
                animator.SetIKPosition(goal, foot.plantPosition);
                animator.SetIKRotationWeight(goal, foot.weight * 0.75f);
                animator.SetIKRotation(goal, foot.plantRotation);
            } else {
                animator.SetIKPositionWeight(goal, 0f);
                animator.SetIKRotationWeight(goal, 0f);
            }
        }

        // ---------------------------------------------------------------
        // Body language
        // ---------------------------------------------------------------

        private void LateUpdate() {
            if (animator == null) {
                return;
            }
            TrackRootMotion();

            bool active = bodyLean && InGroundLocomotion() && BonesReady();
            float targetPitch = 0f;
            float targetRoll = 0f;
            float targetCounterLag = 0f;
            if (active) {
                Vector3 localVelocity = transform.InverseTransformDirection(smoothedVelocity);
                Vector3 localAcceleration = transform.InverseTransformDirection(smoothedAcceleration);
                float forwardSpeed = localVelocity.z;
                targetPitch = Mathf.Clamp(localAcceleration.z * accelLeanDegrees + forwardSpeed * speedLeanDegrees, -maxForwardLean * 0.4f, maxForwardLean);
                float speedFactor = Mathf.Clamp01(Mathf.Abs(forwardSpeed) / 3f);
                targetRoll = Mathf.Clamp(-smoothedTurnRate * turnRollDegrees * speedFactor, -maxTurnRoll, maxTurnRoll);
                targetCounterLag = Mathf.Clamp(-smoothedTurnRate * counterLagDegrees, -maxCounterLag, maxCounterLag);
            }

            float blend = 1f - Mathf.Exp(-6f * Time.deltaTime);
            smoothedPitch = Mathf.Lerp(smoothedPitch, targetPitch, blend);
            smoothedRoll = Mathf.Lerp(smoothedRoll, targetRoll, blend);
            smoothedCounterLag = Mathf.Lerp(smoothedCounterLag, targetCounterLag, 1f - Mathf.Exp(-5f * Time.deltaTime));

            if (active == false) {
                return;
            }
            if (Mathf.Abs(smoothedPitch) < 0.05f && Mathf.Abs(smoothedRoll) < 0.05f && Mathf.Abs(smoothedCounterLag) < 0.05f) {
                return;
            }

            Vector3 rootRight = transform.right;
            Vector3 rootForward = transform.forward;
            Vector3 rootUp = transform.up;
            Quaternion lean = Quaternion.AngleAxis(smoothedPitch, rootRight) * Quaternion.AngleAxis(smoothedRoll, rootForward);
            if (hipsBone != null) {
                hipsBone.rotation = Quaternion.Slerp(Quaternion.identity, lean, 0.45f) * hipsBone.rotation;
            }
            if (spineBone != null) {
                spineBone.rotation = Quaternion.Slerp(Quaternion.identity, lean, 0.35f) * spineBone.rotation;
            }
            if (chestBone != null) {
                Quaternion chestLean = Quaternion.Slerp(Quaternion.identity, lean, 0.2f);
                Quaternion counterLag = Quaternion.AngleAxis(smoothedCounterLag, rootUp);
                chestBone.rotation = counterLag * chestLean * chestBone.rotation;
            }
        }

        private void TrackRootMotion() {
            Vector3 position = transform.position;
            Vector3 forward = transform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f) {
                forward = lastRootForward;
            } else {
                forward.Normalize();
            }

            if (hasLastRoot == false) {
                lastRootPosition = position;
                lastRootForward = forward;
                hasLastRoot = true;
                return;
            }

            float dt = Mathf.Max(Time.deltaTime, 0.0001f);
            Vector3 rawVelocity = (position - lastRootPosition) / dt;
            Vector3 previousVelocity = smoothedVelocity;
            smoothedVelocity = Vector3.Lerp(smoothedVelocity, rawVelocity, 1f - Mathf.Exp(-8f * dt));
            Vector3 rawAcceleration = (smoothedVelocity - previousVelocity) / dt;
            smoothedAcceleration = Vector3.Lerp(smoothedAcceleration, rawAcceleration, 1f - Mathf.Exp(-6f * dt));

            float turnRate = Vector3.SignedAngle(lastRootForward, forward, Vector3.up) / dt;
            smoothedTurnRate = Mathf.Lerp(smoothedTurnRate, turnRate, 1f - Mathf.Exp(-8f * dt));

            lastRootPosition = position;
            lastRootForward = forward;
        }
    }
}
