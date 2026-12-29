using System.Collections.Generic;
using UnityEngine;

namespace Skaters
{
    /// <summary>
    /// Собирает ввод с клавиатуры (ПК) и экрана (телефон) в одни и те же действия.
    /// Вызывается один раз за кадр из GameManager.
    ///
    /// ПК:
    ///   на земле: A/D — руль, W — разгон, S — присесть (сильнее ollie), Пробел — ollie,
    ///             J (держать) — мэнуал, K (держать) — лечь на доску, L (держать) — пауэрслайд;
    ///   в воздухе: A/D — вращение, W/S — сальто вперёд/назад, J/K/L — трюки,
    ///             направление + J/K/L — другой трюк (см. TrickSystem);
    ///   на перилах: J/K/L — смена вида грайнда, Пробел — спрыгнуть.
    /// Телефон: левая половина экрана — джойстик (руль / вращение), справа кнопки прыжка и трёх трюков.
    /// </summary>
    public class GameInput
    {
        public const int TrickButtons = 3;

        /// <summary>Влево-вправо: от -1 до 1.</summary>
        public float Horizontal { get; private set; }
        /// <summary>Вперёд-назад: от -1 до 1.</summary>
        public float Vertical { get; private set; }
        public bool JumpPressed { get; private set; }
        public bool JumpHeld { get; private set; }
        public bool AnyPress { get; private set; }

        private readonly bool[] trickPressed = new bool[TrickButtons];
        private readonly bool[] trickHeld = new bool[TrickButtons];

        public bool TrickPressed(int i) => trickPressed[i];
        public bool TrickHeld(int i) => trickHeld[i];

        /// <summary>Есть ли сенсорный экран: тогда показываем экранные кнопки.</summary>
        public bool TouchAvailable { get; private set; }
        /// <summary>Где сейчас джойстик на экране (для отрисовки), если палец на нём.</summary>
        public Vector2? StickOrigin { get; private set; }
        public Vector2 StickPosition { get; private set; }

        private readonly Dictionary<int, Vector2> stickTouches = new Dictionary<int, Vector2>();

        // ---------- Экранные кнопки (координаты GUI: y сверху вниз) ----------

        public static Rect JumpButtonRect => ButtonRect(0, 1, 1.5f);
        public static Rect TrickButtonRect(int i) => ButtonRect(i, 0, 1f);

        private static Rect ButtonRect(int column, int row, float scale)
        {
            float size = Mathf.Min(Screen.width, Screen.height) * 0.16f;
            float pad = size * 0.25f;
            if (row == 1)
            {
                float big = size * scale;
                return new Rect(Screen.width - big - pad, Screen.height - big - pad, big, big);
            }

            float y = Screen.height - size * 1.5f - pad * 2f - size;
            float x = Screen.width - (TrickButtons - column) * (size + pad);
            return new Rect(x, y, size, size);
        }

        private static float StickRadius => Mathf.Min(Screen.width, Screen.height) * 0.12f;

        public void Poll()
        {
            Horizontal = Vertical = 0f;
            JumpPressed = JumpHeld = false;
            AnyPress = false;
            for (int i = 0; i < TrickButtons; i++) trickPressed[i] = trickHeld[i] = false;
            StickOrigin = null;

            ReadKeyboard();
            ReadTouches();

            Horizontal = Mathf.Clamp(Horizontal, -1f, 1f);
            Vertical = Mathf.Clamp(Vertical, -1f, 1f);
        }

        private void ApplyTouch(int id, Vector2 screenPos, bool began, bool ended)
        {
            if (began) AnyPress = true;

            // Экранные координаты (y снизу) → координаты GUI (y сверху).
            var gui = new Vector2(screenPos.x, Screen.height - screenPos.y);

            if (JumpButtonRect.Contains(gui))
            {
                JumpHeld = !ended;
                if (began) JumpPressed = true;
                return;
            }

            for (int i = 0; i < TrickButtons; i++)
            {
                if (!TrickButtonRect(i).Contains(gui)) continue;
                trickHeld[i] = !ended;
                if (began) trickPressed[i] = true;
                return;
            }

            // Левая половина — джойстик с центром там, где палец коснулся экрана.
            if (began && screenPos.x < Screen.width * 0.5f)
            {
                stickTouches[id] = screenPos;
            }

            if (stickTouches.TryGetValue(id, out Vector2 origin))
            {
                if (ended)
                {
                    stickTouches.Remove(id);
                    return;
                }

                Vector2 delta = (screenPos - origin) / StickRadius;
                if (delta.magnitude > 1f) delta.Normalize();
                if (delta.magnitude < 0.15f) delta = Vector2.zero;
                Horizontal += delta.x;
                Vertical += delta.y;
                StickOrigin = new Vector2(origin.x, Screen.height - origin.y);
                StickPosition = gui;
            }
        }

#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
        // Новая система ввода (Input System Package) — по умолчанию в новых проектах Unity 6.
        private void ReadKeyboard()
        {
            var kb = UnityEngine.InputSystem.Keyboard.current;
            var mouse = UnityEngine.InputSystem.Mouse.current;
            if (mouse != null && mouse.leftButton.wasPressedThisFrame) AnyPress = true;
            if (kb == null) return;

            if (kb.anyKey.wasPressedThisFrame) AnyPress = true;
            Horizontal += (kb.dKey.isPressed || kb.rightArrowKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed || kb.leftArrowKey.isPressed ? 1f : 0f);
            Vertical += (kb.wKey.isPressed || kb.upArrowKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed || kb.downArrowKey.isPressed ? 1f : 0f);
            JumpPressed |= kb.spaceKey.wasPressedThisFrame;
            JumpHeld |= kb.spaceKey.isPressed;

            var keys = new[] { kb.jKey, kb.kKey, kb.lKey };
            for (int i = 0; i < TrickButtons; i++)
            {
                trickPressed[i] |= keys[i].wasPressedThisFrame;
                trickHeld[i] |= keys[i].isPressed;
            }
        }

        private void ReadTouches()
        {
            var screen = UnityEngine.InputSystem.Touchscreen.current;
            TouchAvailable = screen != null;
            if (screen == null) return;

            foreach (var touch in screen.touches)
            {
                bool began = touch.press.wasPressedThisFrame;
                bool ended = touch.press.wasReleasedThisFrame;
                if (!touch.press.isPressed && !ended) continue;
                ApplyTouch(touch.touchId.ReadValue(), touch.position.ReadValue(), began, ended);
            }
        }
#else
        // Старая система ввода (Input Manager).
        private void ReadKeyboard()
        {
            AnyPress |= Input.anyKeyDown;
            Horizontal += (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow) ? 1f : 0f) - (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow) ? 1f : 0f);
            Vertical += (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow) ? 1f : 0f) - (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow) ? 1f : 0f);
            JumpPressed |= Input.GetKeyDown(KeyCode.Space);
            JumpHeld |= Input.GetKey(KeyCode.Space);

            var keys = new[] { KeyCode.J, KeyCode.K, KeyCode.L };
            for (int i = 0; i < TrickButtons; i++)
            {
                trickPressed[i] |= Input.GetKeyDown(keys[i]);
                trickHeld[i] |= Input.GetKey(keys[i]);
            }
        }

        private void ReadTouches()
        {
            TouchAvailable = Input.touchSupported;
            for (int t = 0; t < Input.touchCount; t++)
            {
                Touch touch = Input.GetTouch(t);
                bool began = touch.phase == TouchPhase.Began;
                bool ended = touch.phase == TouchPhase.Ended || touch.phase == TouchPhase.Canceled;
                ApplyTouch(touch.fingerId, touch.position, began, ended);
            }
        }
#endif
    }
}
