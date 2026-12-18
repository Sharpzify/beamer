using UnityEngine;
using UnityEngine.InputSystem;

namespace Beamer.Input
{
    public sealed class DriveInput : MonoBehaviour
    {
        public static float Steering { get; private set; }
        public static float Throttle { get; private set; }
        public static float Brake { get; private set; }
        private static float touchSteering;
        private static float touchThrottle;
        private static float touchBrake;

        public static void SetTouch(float steering, float throttle, float brake)
        {
            touchSteering = Mathf.Clamp(steering, -1f, 1f);
            touchThrottle = Mathf.Clamp01(throttle);
            touchBrake = Mathf.Clamp01(brake);
        }

        private void Update()
        {
            float steer = 0f, throttle = 0f, brake = 0f;
            if (Keyboard.current != null)
            {
                steer += (Keyboard.current.dKey.isPressed || Keyboard.current.rightArrowKey.isPressed ? 1f : 0f);
                steer -= (Keyboard.current.aKey.isPressed || Keyboard.current.leftArrowKey.isPressed ? 1f : 0f);
                throttle += Keyboard.current.wKey.isPressed || Keyboard.current.upArrowKey.isPressed ? 1f : 0f;
                brake += Keyboard.current.sKey.isPressed || Keyboard.current.downArrowKey.isPressed ? 1f : 0f;
            }
            if (Gamepad.current != null)
            {
                steer += Gamepad.current.leftStick.x.ReadValue();
                throttle += Gamepad.current.rightTrigger.ReadValue();
                brake += Gamepad.current.leftTrigger.ReadValue();
            }
            Steering = Mathf.Clamp(steer + touchSteering, -1f, 1f);
            Throttle = Mathf.Clamp01(throttle + touchThrottle);
            Brake = Mathf.Clamp01(brake + touchBrake);
        }
    }
}
