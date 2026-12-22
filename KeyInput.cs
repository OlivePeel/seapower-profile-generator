using System;
using System.Reflection;
using UnityEngine;

namespace SeaPowerProfileGenerator
{
    /// <summary>
    /// Key-press and modifier-held checks that work whether the game uses the legacy Input Manager or the new Input System.
    /// </summary>
    internal static class KeyInput
    {
        private static bool legacyOk = true;
        private static bool newOk = true;
        private static bool newInit;
        private static PropertyInfo kbCurrent;
        private static MethodInfo kbItem;
        private static PropertyInfo wasPressed;
        private static PropertyInfo isPressed;
        private static Type keyEnum;

        public static bool ToggleShortcutPressed()
        {
            bool ctrl = Held(KeyCode.LeftControl) || Held(KeyCode.RightControl);
            bool shift = Held(KeyCode.LeftShift) || Held(KeyCode.RightShift);
            return ctrl && shift && Pressed(KeyCode.P);
        }

        public static bool Pressed(KeyCode k)
        {
            if (legacyOk)
            {
                try { if (Input.GetKeyDown(k)) return true; }
                catch { legacyOk = false; }
            }
            if (newOk)
            {
                try { return CheckNewKey(k, checkDown: true); }
                catch (Exception e)
                {
                    newOk = false;
                    Debug.LogWarning("[ProfileGenerator] New Input System lookup failed: " + e.Message);
                }
            }
            return false;
        }

        public static bool Held(KeyCode k)
        {
            if (legacyOk)
            {
                try { if (Input.GetKey(k)) return true; }
                catch { legacyOk = false; }
            }
            if (newOk)
            {
                try { return CheckNewKey(k, checkDown: false); }
                catch (Exception e)
                {
                    newOk = false;
                    Debug.LogWarning("[ProfileGenerator] New Input System lookup failed: " + e.Message);
                }
            }
            return false;
        }

        private static bool CheckNewKey(KeyCode k, bool checkDown)
        {
            if (!newInit)
            {
                newInit = true;
                var kbType = Type.GetType("UnityEngine.InputSystem.Keyboard, Unity.InputSystem");
                keyEnum = Type.GetType("UnityEngine.InputSystem.Key, Unity.InputSystem");
                if (kbType == null || keyEnum == null) { newOk = false; return false; }
                kbCurrent = kbType.GetProperty("current", BindingFlags.Public | BindingFlags.Static);
                kbItem = kbType.GetMethod("get_Item", new[] { keyEnum });
                wasPressed = kbItem?.ReturnType.GetProperty("wasPressedThisFrame");
                isPressed = kbItem?.ReturnType.GetProperty("isPressed");
                if (kbCurrent == null || kbItem == null || wasPressed == null || isPressed == null)
                {
                    newOk = false;
                    return false;
                }
            }

            object kb = kbCurrent.GetValue(null, null);
            if (kb == null) return false;

            string keyName = ToInputSystemKeyName(k);
            object key;
            try { key = Enum.Parse(keyEnum, keyName, true); } catch { return false; }
            object ctrl = kbItem.Invoke(kb, new[] { key });
            if (ctrl == null) return false;

            PropertyInfo prop = checkDown ? wasPressed : isPressed;
            return (bool)prop.GetValue(ctrl, null);
        }

        private static string ToInputSystemKeyName(KeyCode k)
        {
            switch (k)
            {
                case KeyCode.LeftControl: return "LeftCtrl";
                case KeyCode.RightControl: return "RightCtrl";
                default: return k.ToString();
            }
        }
    }
}
