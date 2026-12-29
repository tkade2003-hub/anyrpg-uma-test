using UnityEngine;

namespace CosmoReels {

    /// <summary>
    /// Static state written by the on screen touch controls and read once per
    /// frame by TouchInputBridge.ApplyTo, which is called from
    /// AnyRPG.ControlsManager.Tick immediately after InputManager.RegisterInput.
    /// The bridge feeds the values into the same InputManager fields and
    /// InputActionNode flags the keyboard and gamepad paths use, so every
    /// downstream reader (PlayerController, UIManager) sees touch input
    /// through the template's own input path. No parallel input system.
    /// </summary>
    public static class TouchInputState {

        // Left thumb joystick, each axis in [-1, 1]. Zero when released.
        public static Vector2 MoveVector = Vector2.zero;

        // Right side drag accumulated since the last ApplyTo, in pixels.
        public static float CameraDragX = 0f;

        private static bool jumpHeld;
        private static bool jumpPressed;
        private static bool attackHeld;
        private static bool attackPressed;
        private static bool interactPressed;

        public static void SetJumpHeld(bool held) {
            if (held && !jumpHeld) {
                jumpPressed = true;
            }
            jumpHeld = held;
        }

        public static void SetAttackHeld(bool held) {
            if (held && !attackHeld) {
                attackPressed = true;
            }
            attackHeld = held;
        }

        public static void PressInteract() {
            interactPressed = true;
        }

        public static void AddCameraDrag(float deltaX) {
            CameraDragX += deltaX;
        }

        internal static bool ConsumeJumpPressed() {
            bool value = jumpPressed;
            jumpPressed = false;
            return value;
        }

        internal static bool ConsumeAttackPressed() {
            bool value = attackPressed;
            attackPressed = false;
            return value;
        }

        internal static bool ConsumeInteractPressed() {
            bool value = interactPressed;
            interactPressed = false;
            return value;
        }

        internal static bool JumpHeld { get { return jumpHeld; } }
        internal static bool AttackHeld { get { return attackHeld; } }
    }

    /// <summary>
    /// Applies the touch state to AnyRPG's InputManager. Called from
    /// ControlsManager.Tick right after inputManager.RegisterInput(), which is
    /// the one point in the frame where the physical devices have been polled
    /// and reset, and PlayerController.ProcessInput has not read the values
    /// yet. Analog values are added to the same public fields the gamepad
    /// path writes. Button presses go through InputActionNode.RegisterKeyPress
    /// and RegisterKeyHeld, the same calls the physical polling makes.
    /// </summary>
    public static class TouchInputBridge {

        // Touch drag pixels to camera turn units. The template multiplies
        // rightAnalogHorizontal by its own turn speed, so this only needs to
        // land in a similar range to a gamepad stick deflection.
        private const float CameraDragScale = 0.01f;

        public static void ApplyTo(AnyRPG.InputManager inputManager) {
            if (inputManager == null) {
                return;
            }

            Vector2 move = TouchInputState.MoveVector;
            if (move != Vector2.zero) {
                inputManager.leftAnalogHorizontal = Mathf.Clamp(inputManager.leftAnalogHorizontal + move.x, -1f, 1f);
                inputManager.leftAnalogVertical = Mathf.Clamp(inputManager.leftAnalogVertical + move.y, -1f, 1f);
            }

            float dragX = TouchInputState.CameraDragX;
            if (dragX != 0f) {
                TouchInputState.CameraDragX = 0f;
                inputManager.rightAnalogHorizontal = Mathf.Clamp(inputManager.rightAnalogHorizontal + dragX * CameraDragScale, -1f, 1f);
            }

            ApplyButton(inputManager, "JUMP", TouchInputState.ConsumeJumpPressed(), TouchInputState.JumpHeld);
            ApplyButton(inputManager, "ACTIONBUTTON1", TouchInputState.ConsumeAttackPressed(), TouchInputState.AttackHeld);
            if (TouchInputState.ConsumeInteractPressed()) {
                AnyRPG.InputActionNode acceptNode = inputManager.GetInputActionNode("ACCEPT");
                if (acceptNode != null) {
                    acceptNode.RegisterKeyPress();
                }
            }
        }

        private static void ApplyButton(AnyRPG.InputManager inputManager, string actionName, bool pressed, bool held) {
            AnyRPG.InputActionNode node = inputManager.GetInputActionNode(actionName);
            if (node == null) {
                return;
            }
            if (pressed) {
                node.RegisterKeyPress();
            }
            if (held) {
                node.RegisterKeyHeld();
            }
        }
    }
}
