using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace ForestExpedition.Player
{
    /// <summary>Keeps device access outside the movement and interaction rules.</summary>
    internal static class ExplorerInput
    {
#if ENABLE_INPUT_SYSTEM
        public static Vector2 Movement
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

        public static Vector2 Look => Mouse.current?.delta.ReadValue() ?? Vector2.zero;
        public static bool Sprint => Keyboard.current?.leftShiftKey.isPressed ?? false;
        public static bool Crouch => (Keyboard.current?.leftCtrlKey.isPressed ?? false)
            || (Keyboard.current?.cKey.isPressed ?? false);
        public static bool Jump => Keyboard.current?.spaceKey.wasPressedThisFrame ?? false;
        public static bool Pause => Keyboard.current?.escapeKey.wasPressedThisFrame ?? false;
        public static bool Confirm => Keyboard.current?.enterKey.wasPressedThisFrame ?? false;
        public static bool Flashlight => Keyboard.current?.fKey.wasPressedThisFrame ?? false;
        public static bool Interact => Keyboard.current?.eKey.wasPressedThisFrame ?? false;
        public static bool Swing => Mouse.current?.leftButton.wasPressedThisFrame ?? false;
        public static bool Inspect => Mouse.current?.rightButton.isPressed ?? false;
#else
        public static Vector2 Movement => Vector2.ClampMagnitude(new Vector2(
            (Input.GetKey(KeyCode.D) ? 1 : 0) - (Input.GetKey(KeyCode.A) ? 1 : 0),
            (Input.GetKey(KeyCode.W) ? 1 : 0) - (Input.GetKey(KeyCode.S) ? 1 : 0)), 1);
        public static Vector2 Look => new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")) * 12;
        public static bool Sprint => Input.GetKey(KeyCode.LeftShift);
        public static bool Crouch => Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.C);
        public static bool Jump => Input.GetKeyDown(KeyCode.Space);
        public static bool Pause => Input.GetKeyDown(KeyCode.Escape);
        public static bool Confirm => Input.GetKeyDown(KeyCode.Return);
        public static bool Flashlight => Input.GetKeyDown(KeyCode.F);
        public static bool Interact => Input.GetKeyDown(KeyCode.E);
        public static bool Swing => Input.GetMouseButtonDown(0);
        public static bool Inspect => Input.GetMouseButton(1);
#endif
    }
}
