using UnityEngine;
using UnityEngine.InputSystem;

namespace Beamer.Input
{
    /// <summary>Merges keyboard, gamepad and touch. Everything else reads input from here.</summary>
    [DefaultExecutionOrder(-100)]
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // statics are reset by hand at start-up
    public sealed class DriveInput : MonoBehaviour
    {
        public static float Steering { get; private set; }
        public static float Throttle { get; private set; }
        /// <summary>Foot brake. Holding it at a standstill selects reverse.</summary>
        public static float Brake { get; private set; }
        public static float Handbrake { get; private set; }
        /// <summary>In the air: 1 pushes the nose down, -1 pulls it up.</summary>
        public static float Pitch { get; private set; }
        public static bool Nitro { get; private set; }

        // True only during the frame the button went down, so read these from Update, not FixedUpdate.
        public static bool RecoverPressed { get; private set; }
        public static bool HomePressed { get; private set; }
        public static bool CameraPressed { get; private set; }
        public static bool PaintPressed { get; private set; }
        public static bool ActionPressed { get; private set; }
        /// <summary>How long R and E have to be held where a tap would be too easy.</summary>
        public const float HoldSeconds = 3f;
        /// <summary>0 to 1 while the key is held down.</summary>
        public static float RecoverHold { get; private set; }
        public static float ActionHold { get; private set; }
        /// <summary>True only during the frame in which the key was held long enough.</summary>
        public static bool RecoverHeld { get; private set; }
        public static bool ActionHeld { get; private set; }
        private static bool recoverSpent, actionSpent;
        public static bool PausePressed { get; private set; }
        public static bool HelpPressed { get; private set; }
        public static bool MapPressed { get; private set; }
        public static bool GaragePressed { get; private set; }
        /// <summary>1 when the minimap should show more (= key), -1 when it should go closer (- key).</summary>
        public static int MapZoom { get; private set; }

        /// <summary>The player is out of the car: the driving controls rest and the same keys walk.</summary>
        public static bool OnFoot { get; set; }
        /// <summary>Right and forward, at most 1 long.</summary>
        public static Vector2 Walk { get; private set; }
        public static bool Run { get; private set; }
        public static bool JumpPressed { get; private set; }
        /// <summary>F: in and out of cars.</summary>
        public static bool DoorPressed { get; private set; }
        /// <summary>On foot with a gun: left and right mouse button, or the triggers.</summary>
        public static bool FirePressed { get; private set; }
        public static bool FireHeld { get; private set; }
        public static bool Aim { get; private set; }
        public static bool BagPressed { get; private set; }
        /// <summary>1 to 5 for a quick item, otherwise 0.</summary>
        public static int ItemPressed { get; private set; }

        /// <summary>A name is being typed: the keyboard belongs to the text.</summary>
        public static bool Typing { get; set; }

        private static float touchSteering;
        private static float touchThrottle;
        private static float touchBrake;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Steering = Throttle = Brake = Handbrake = Pitch = 0f;
            touchSteering = touchThrottle = touchBrake = 0f;
            Nitro = RecoverPressed = HomePressed = CameraPressed = PaintPressed = false;
            MapZoom = ItemPressed = 0;
            Typing = OnFoot = Run = JumpPressed = DoorPressed = BagPressed = false;
            Walk = Vector2.zero;
            FirePressed = FireHeld = Aim = false;
            ActionPressed = PausePressed = HelpPressed = MapPressed = GaragePressed = false;
            RecoverHold = ActionHold = 0f;
            RecoverHeld = ActionHeld = recoverSpent = actionSpent = false;
        }

        /// <summary>A key that is still down from something else has to be let go before it counts again.</summary>
        public static void ForgetHolds()
        {
            RecoverHold = ActionHold = 0f;
            recoverSpent = actionSpent = true;
        }

        private static float Hold(bool down, float held, ref bool spent, out bool done)
        {
            done = false;
            if (!down) spent = false;
            if (!down || spent || Time.timeScale <= 0f) return 0f;
            held += Mathf.Min(Time.unscaledDeltaTime, 0.1f) / HoldSeconds;
            if (held < 1f) return held;
            done = spent = true;
            return 0f;
        }

        public static void SetTouch(float steering, float throttle, float brake)
        {
            touchSteering = Mathf.Clamp(steering, -1f, 1f);
            touchThrottle = Mathf.Clamp01(throttle);
            touchBrake = Mathf.Clamp01(brake);
        }

        private void Update()
        {
            float steer = touchSteering, throttle = touchThrottle, brake = touchBrake, handbrake = 0f;
            bool nitro = false, recover = false, home = false, view = false;
            bool paint = false, action = false, pause = false, help = false, map = false, garage = false;
            int zoom = 0, item = 0;
            bool jump = false, door = false, bag = false, recoverDown = false, actionDown = false;

            Keyboard k = Keyboard.current;
            if (k != null && !Typing)
            {
                if (k.dKey.isPressed || k.rightArrowKey.isPressed) steer += 1f;
                if (k.aKey.isPressed || k.leftArrowKey.isPressed) steer -= 1f;
                if (k.wKey.isPressed || k.upArrowKey.isPressed) throttle += 1f;
                if (k.sKey.isPressed || k.downArrowKey.isPressed) brake += 1f;
                if (k.spaceKey.isPressed) handbrake = 1f;
                nitro = k.leftShiftKey.isPressed || k.rightShiftKey.isPressed;
                recover = k.rKey.wasPressedThisFrame;
                recoverDown = k.rKey.isPressed;
                actionDown = k.eKey.isPressed || k.enterKey.isPressed;
                home = k.backspaceKey.wasPressedThisFrame;
                view = k.cKey.wasPressedThisFrame;
                paint = k.vKey.wasPressedThisFrame;
                action = k.eKey.wasPressedThisFrame || k.enterKey.wasPressedThisFrame;
                pause = k.escapeKey.wasPressedThisFrame || k.pKey.wasPressedThisFrame;
                help = k.hKey.wasPressedThisFrame;
                map = k.mKey.wasPressedThisFrame;
                if (k.equalsKey.wasPressedThisFrame || k.numpadPlusKey.wasPressedThisFrame) zoom = 1;
                if (k.minusKey.wasPressedThisFrame || k.numpadMinusKey.wasPressedThisFrame) zoom = -1;
                garage = k.gKey.wasPressedThisFrame;
                door = !k.ctrlKey.isPressed && k.fKey.wasPressedThisFrame;
                bag = k.iKey.wasPressedThisFrame || k.tabKey.wasPressedThisFrame;
                jump = k.spaceKey.wasPressedThisFrame;
                item = k.digit1Key.wasPressedThisFrame ? 1 : k.digit2Key.wasPressedThisFrame ? 2 : k.digit3Key.wasPressedThisFrame ? 3 : k.digit4Key.wasPressedThisFrame ? 4 : k.digit5Key.wasPressedThisFrame ? 5 : 0;
            }

            float pitch = Mathf.Clamp01(throttle) - Mathf.Clamp01(brake);
            Vector2 walk = new Vector2(steer, pitch);
            Gamepad g = Gamepad.current;
            if (g != null)
            {
                steer += g.leftStick.x.ReadValue();
                walk += g.leftStick.ReadValue();
                jump |= g.buttonSouth.wasPressedThisFrame;
                door |= g.buttonEast.wasPressedThisFrame;
                bag |= g.dpad.down.wasPressedThisFrame;
                pitch += g.leftStick.y.ReadValue(); // the triggers stay gas and brake
                throttle += g.rightTrigger.ReadValue();
                brake += g.leftTrigger.ReadValue();
                if (g.buttonSouth.isPressed) handbrake = 1f;
                nitro |= g.buttonWest.isPressed || g.rightShoulder.isPressed;
                recover |= g.selectButton.wasPressedThisFrame;
                recoverDown |= g.selectButton.isPressed;
                actionDown |= g.buttonNorth.isPressed;
                view |= g.rightStickButton.wasPressedThisFrame;
                map |= g.dpad.up.wasPressedThisFrame;
                garage |= g.dpad.left.wasPressedThisFrame;
                paint |= g.dpad.right.wasPressedThisFrame;
                action |= g.buttonNorth.wasPressedThisFrame;
                pause |= g.startButton.wasPressedThisFrame;
            }

            // Only while the mouse belongs to the game, so that a click in a menu never goes off as a shot.
            bool fire = false, aim = false;
            if (OnFoot && Mouse.current != null && UnityEngine.Cursor.lockState == CursorLockMode.Locked) { fire = Mouse.current.leftButton.isPressed; aim = Mouse.current.rightButton.isPressed; }
            if (OnFoot && g != null) { fire |= g.rightTrigger.ReadValue() > 0.4f; aim |= g.leftTrigger.ReadValue() > 0.4f; }
            FirePressed = fire && !FireHeld;
            FireHeld = fire;
            Aim = aim;

            Steering = OnFoot ? 0f : Mathf.Clamp(steer, -1f, 1f);
            Throttle = OnFoot ? 0f : Mathf.Clamp01(throttle);
            Brake = OnFoot ? 0f : Mathf.Clamp01(brake);
            Handbrake = OnFoot ? 1f : handbrake;
            Pitch = OnFoot ? 0f : Mathf.Clamp(pitch, -1f, 1f);
            Nitro = nitro && !OnFoot;
            Walk = OnFoot ? Vector2.ClampMagnitude(walk, 1f) : Vector2.zero;
            Run = OnFoot && nitro;
            JumpPressed = OnFoot && jump;
            DoorPressed = door;
            BagPressed = bag;
            ItemPressed = item;
            MapZoom = zoom;
            RecoverHold = Hold(recoverDown, RecoverHold, ref recoverSpent, out bool recovered);
            ActionHold = Hold(actionDown, ActionHold, ref actionSpent, out bool acted);
            RecoverHeld = recovered; ActionHeld = acted;
            RecoverPressed = recover; HomePressed = home; CameraPressed = view; PaintPressed = paint;
            ActionPressed = action; PausePressed = pause; HelpPressed = help; MapPressed = map; GaragePressed = garage;
        }
    }
}
