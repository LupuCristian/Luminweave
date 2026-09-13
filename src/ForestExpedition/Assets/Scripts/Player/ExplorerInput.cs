using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace ForestExpedition.Player
{
    /// <summary>Keeps device access outside the movement and interaction rules.</summary>
    internal static class ExplorerInput
    {
        private static bool diagnostic;
        private static Vector2 diagnosticMovement, diagnosticLook;
        private static bool diagnosticSprint, diagnosticDescend, diagnosticAscend, diagnosticJump;
        private static bool diagnosticAim, diagnosticFire, diagnosticReload;
        public static Vector2 Movement => diagnostic ? diagnosticMovement : RawMovement;
        public static Vector2 Look => diagnostic ? diagnosticLook : RawLook;
        public static bool Sprint => diagnostic ? diagnosticSprint : RawSprint;
        public static bool Crouch => diagnostic ? diagnosticDescend : RawCrouch;
        public static bool Jump => diagnostic ? diagnosticJump : RawJump;
        public static bool Ascend => diagnostic ? diagnosticAscend : RawAscend;
        public static bool Reload => diagnostic ? diagnosticReload : RawReload;
        public static bool SelectStick => !diagnostic && RawSelectStick;
        public static bool SelectRifle => !diagnostic && RawSelectRifle;
        public static bool FireHeld => diagnostic ? diagnosticFire : RawFireHeld;
        public static bool Confirm => !diagnostic && RawConfirm;
        public static bool Flashlight => !diagnostic && RawFlashlight;
        public static bool Interact => !diagnostic && RawInteract;
        public static bool Swing => !diagnostic && RawSwing;
        public static bool Inspect => diagnostic ? diagnosticAim : RawInspect;

        public static void SetDiagnosticInput(Vector2 movement, Vector2 look, bool sprint, bool descend, bool ascend)
        {
            diagnostic = true;
            diagnosticMovement = Vector2.ClampMagnitude(movement, 1);
            diagnosticLook = look;
            diagnosticSprint = sprint;
            diagnosticDescend = descend;
            diagnosticJump = ascend && !diagnosticAscend;
            diagnosticAscend = ascend;
        }

        public static void ClearDiagnosticInput()
        {
            diagnostic = diagnosticAscend = diagnosticJump = diagnosticSprint = diagnosticDescend = false;
            diagnosticMovement = diagnosticLook = Vector2.zero;
            diagnosticAim = diagnosticFire = diagnosticReload = false;
        }

        public static void SetDiagnosticActions(bool aim, bool fire = false, bool reload = false)
        {
            diagnostic = true;
            diagnosticAim = aim;
            diagnosticFire = fire;
            diagnosticReload = reload;
        }

#if ENABLE_INPUT_SYSTEM
        private static Vector2 RawMovement
        {
            get
            {
                var keys = Keyboard.current;
                if (keys == null) return Vector2.zero;
                return Vector2.ClampMagnitude(new Vector2(
                    (keys.dKey.isPressed ? 1 : 0) - (keys.aKey.isPressed ? 1 : 0),
                    (keys.wKey.isPressed ? 1 : 0) - (keys.sKey.isPressed ? 1 : 0)), 1);
            }
        }

        private static Vector2 RawLook => Mouse.current?.delta.ReadValue() ?? Vector2.zero;
        private static bool RawSprint => Keyboard.current?.leftShiftKey.isPressed ?? false;
        private static bool RawCrouch => (Keyboard.current?.leftCtrlKey.isPressed ?? false)
            || (Keyboard.current?.cKey.isPressed ?? false);
        private static bool RawJump => Keyboard.current?.spaceKey.wasPressedThisFrame ?? false;
        private static bool RawAscend => Keyboard.current?.spaceKey.isPressed ?? false;
        private static bool RawReload => Keyboard.current?.rKey.wasPressedThisFrame ?? false;
        private static bool RawSelectStick => Keyboard.current?.digit1Key.wasPressedThisFrame ?? false;
        private static bool RawSelectRifle => Keyboard.current?.digit2Key.wasPressedThisFrame ?? false;
        private static bool RawFireHeld => Mouse.current?.leftButton.isPressed ?? false;
        public static bool Pause => Keyboard.current?.escapeKey.wasPressedThisFrame ?? false;
        private static bool RawConfirm => Keyboard.current?.enterKey.wasPressedThisFrame ?? false;
        private static bool RawFlashlight => Keyboard.current?.fKey.wasPressedThisFrame ?? false;
        private static bool RawInteract => Keyboard.current?.eKey.wasPressedThisFrame ?? false;
        private static bool RawSwing => Mouse.current?.leftButton.wasPressedThisFrame ?? false;
        private static bool RawInspect => Mouse.current?.rightButton.isPressed ?? false;
#else
        private static Vector2 RawMovement => Vector2.ClampMagnitude(new Vector2(
            (Input.GetKey(KeyCode.D) ? 1 : 0) - (Input.GetKey(KeyCode.A) ? 1 : 0),
            (Input.GetKey(KeyCode.W) ? 1 : 0) - (Input.GetKey(KeyCode.S) ? 1 : 0)), 1);
        private static Vector2 RawLook => new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")) * 12;
        private static bool RawSprint => Input.GetKey(KeyCode.LeftShift);
        private static bool RawCrouch => Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.C);
        private static bool RawJump => Input.GetKeyDown(KeyCode.Space);
        private static bool RawAscend => Input.GetKey(KeyCode.Space);
        private static bool RawReload => Input.GetKeyDown(KeyCode.R);
        private static bool RawSelectStick => Input.GetKeyDown(KeyCode.Alpha1);
        private static bool RawSelectRifle => Input.GetKeyDown(KeyCode.Alpha2);
        private static bool RawFireHeld => Input.GetMouseButton(0);
        public static bool Pause => Input.GetKeyDown(KeyCode.Escape);
        private static bool RawConfirm => Input.GetKeyDown(KeyCode.Return);
        private static bool RawFlashlight => Input.GetKeyDown(KeyCode.F);
        private static bool RawInteract => Input.GetKeyDown(KeyCode.E);
        private static bool RawSwing => Input.GetMouseButtonDown(0);
        private static bool RawInspect => Input.GetMouseButton(1);
#endif
    }
}
