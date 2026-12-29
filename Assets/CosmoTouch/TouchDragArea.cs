using UnityEngine;
using UnityEngine.EventSystems;

namespace CosmoReels {

    /// <summary>
    /// Invisible drag surface covering the right portion of the screen.
    /// Horizontal drag feeds the camera yaw through
    /// TouchInputState.AddCameraDrag, which the bridge adds to
    /// InputManager.rightAnalogHorizontal, the same field the gamepad right
    /// stick and the template's own camera code read. Vertical drag is
    /// ignored in this version: AnyRPG's third person camera pitch is driven
    /// by mouse Y while the right mouse button is held, and there is no
    /// analog pitch field to feed.
    /// </summary>
    public class TouchDragArea : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler {

        private int activePointerId = -1;
        private Vector2 lastPosition;

        public void OnPointerDown(PointerEventData eventData) {
            if (activePointerId != -1) {
                return;
            }
            activePointerId = eventData.pointerId;
            lastPosition = eventData.position;
        }

        public void OnDrag(PointerEventData eventData) {
            if (eventData.pointerId != activePointerId) {
                return;
            }
            float deltaX = eventData.position.x - lastPosition.x;
            lastPosition = eventData.position;
            if (deltaX != 0f) {
                TouchInputState.AddCameraDrag(deltaX);
            }
        }

        public void OnPointerUp(PointerEventData eventData) {
            if (eventData.pointerId == activePointerId) {
                activePointerId = -1;
            }
        }

        private void OnDisable() {
            activePointerId = -1;
        }
    }
}
