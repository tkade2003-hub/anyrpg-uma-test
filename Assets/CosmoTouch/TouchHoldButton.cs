using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CosmoReels {

    public enum TouchButtonAction {
        Jump,
        Attack,
        Interact
    }

    /// <summary>
    /// On screen button for jump, attack, and interact. Jump and attack track
    /// held state (held matters for AnyRPG: jump held enables fly, attack
    /// held keeps the action button held). Interact is a single press per
    /// tap, matching the template's KeyBindWasPressed("ACCEPT") check.
    /// </summary>
    public class TouchHoldButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler {

        public TouchButtonAction action;
        public Text label;

        private bool held;

        public void OnPointerDown(PointerEventData eventData) {
            if (action == TouchButtonAction.Interact) {
                TouchInputState.PressInteract();
                return;
            }
            held = true;
            if (action == TouchButtonAction.Jump) {
                TouchInputState.SetJumpHeld(true);
            } else if (action == TouchButtonAction.Attack) {
                TouchInputState.SetAttackHeld(true);
            }
        }

        public void OnPointerUp(PointerEventData eventData) {
            Release();
        }

        public void OnPointerExit(PointerEventData eventData) {
            Release();
        }

        private void Release() {
            if (!held) {
                return;
            }
            held = false;
            if (action == TouchButtonAction.Jump) {
                TouchInputState.SetJumpHeld(false);
                ReleaseJumpNode();
            } else if (action == TouchButtonAction.Attack) {
                TouchInputState.SetAttackHeld(false);
                ReleaseAttackNode();
            }
        }

        // RegisterKeyPress locks the node until a key up is registered.
        // The physical polling unlocks on release; the touch path does the
        // same through the InputManager accessor so repeated taps work.
        private void ReleaseJumpNode() {
            AnyRPG.InputManager inputManager = FindInputManager();
            if (inputManager == null) {
                return;
            }
            AnyRPG.InputActionNode node = inputManager.GetInputActionNode("JUMP");
            if (node != null) {
                node.RegisterKeyUp();
                node.UnRegisterKeyHeld();
            }
        }

        private void ReleaseAttackNode() {
            AnyRPG.InputManager inputManager = FindInputManager();
            if (inputManager == null) {
                return;
            }
            AnyRPG.InputActionNode node = inputManager.GetInputActionNode("ACTIONBUTTON1");
            if (node != null) {
                node.RegisterKeyUp();
                node.UnRegisterKeyHeld();
            }
        }

        private static AnyRPG.InputManager FindInputManager() {
            return Object.FindObjectOfType<AnyRPG.InputManager>();
        }

        private void OnDisable() {
            Release();
        }
    }
}
