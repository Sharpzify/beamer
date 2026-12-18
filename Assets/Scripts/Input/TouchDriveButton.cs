using UnityEngine;
using UnityEngine.EventSystems;

namespace Beamer.Input
{
    public sealed class TouchDriveButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        private static readonly bool[] Held = new bool[4];
        private static readonly float[] Steer = { -1f, 1f, 0f, 0f };
        private static readonly float[] ThrottleValue = { 0f, 0f, 1f, 0f };
        private static readonly float[] BrakeValue = { 0f, 0f, 0f, 1f };
        private int index;
        public void SetValues(float steer, float throttle, float brake)
        {
            index = steer < 0f ? 0 : steer > 0f ? 1 : throttle > 0f ? 2 : 3;
        }
        public void OnPointerDown(PointerEventData eventData) { Held[index] = true; Apply(); }
        public void OnPointerUp(PointerEventData eventData) { Held[index] = false; Apply(); }
        public void OnPointerExit(PointerEventData eventData) { Held[index] = false; Apply(); }
        private void OnDisable() { Held[index] = false; Apply(); }
        private static void Apply()
        {
            float s = 0f, t = 0f, b = 0f;
            for (int i = 0; i < Held.Length; i++) if (Held[i]) { s += Steer[i]; t += ThrottleValue[i]; b += BrakeValue[i]; }
            DriveInput.SetTouch(s, t, b);
        }
    }
}
