using UnityEngine;
using UnityEngine.EventSystems;

namespace CosmoReels {

    /// <summary>
    /// Left thumb virtual joystick. Pointer down inside the base captures the
    /// pointer; drag moves the knob and writes TouchInputState.MoveVector;
    /// release recenters and zeroes the vector. Screen up is forward, which
    /// matches the sign of InputManager.leftAnalogVertical for the gamepad
    /// left stick in AnyRPG (CollectMoveInput adds leftAnalogVertical to the
    /// forward axis).
    /// </summary>
    public class VirtualJoystick : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler {

        public RectTransform knob;
        public float radius = 90f;

        private RectTransform baseRect;
        private int activePointerId = -1;

        private void Awake() {
            baseRect = GetComponent<RectTransform>();
        }

        public void OnPointerDown(PointerEventData eventData) {
            if (activePointerId != -1) {
                return;
            }
            activePointerId = eventData.pointerId;
            UpdateFromPointer(eventData);
        }

        public void OnDrag(PointerEventData eventData) {
            if (eventData.pointerId != activePointerId) {
                return;
            }
            UpdateFromPointer(eventData);
        }

        public void OnPointerUp(PointerEventData eventData) {
            if (eventData.pointerId != activePointerId) {
                return;
            }
            activePointerId = -1;
            TouchInputState.MoveVector = Vector2.zero;
            if (knob != null) {
                knob.anchoredPosition = Vector2.zero;
            }
        }

        private void UpdateFromPointer(PointerEventData eventData) {
            Vector2 localPoint;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(baseRect, eventData.position, eventData.pressEventCamera, out localPoint)) {
                return;
            }
            Vector2 offset = localPoint;
            if (offset.magnitude > radius) {
                offset = offset.normalized * radius;
            }
            if (knob != null) {
                knob.anchoredPosition = offset;
            }
            TouchInputState.MoveVector = new Vector2(offset.x / radius, offset.y / radius);
        }

        private void OnDisable() {
            activePointerId = -1;
            TouchInputState.MoveVector = Vector2.zero;
            if (knob != null) {
                knob.anchoredPosition = Vector2.zero;
            }
        }
    }
}
