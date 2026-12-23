using UnityEngine;

namespace Skaters
{
    /// <summary>
    /// Собирает ввод с клавиатуры (ПК) и пальца (телефон) в одни и те же действия.
    /// Вызывается один раз за кадр из GameManager, до обновления скейтера.
    ///
    /// ПК:      A/D или ←/→ (удерживать) — руль влево-вправо, Пробел/W/↑ — прыжок,
    ///          S/↓/Ctrl (удерживать) — присесть, в воздухе J — кикфлип, K — грэб, L — 360.
    /// Телефон: вести пальцем влево-вправо — руль, тап или свайп вверх — прыжок,
    ///          свайп вниз — присесть, в воздухе тап — кикфлип, свайп вниз — грэб, свайп вверх — 360.
    /// </summary>
    public class GameInput
    {
        private const float SwipeThresholdInches = 0.3f;
        private const float TapMaxSeconds = 0.25f;
        private const float TapMaxMoveInches = 0.15f;

        /// <summary>Руль с клавиатуры: от -1 (влево) до 1 (вправо).</summary>
        public float Steer { get; private set; }
        /// <summary>Сдвиг пальца по горизонтали за кадр, в долях ширины экрана.</summary>
        public float TouchSteer { get; private set; }
        public bool CrouchHeld { get; private set; }
        /// <summary>Свайп вниз: присесть ненадолго (на земле) или грэб (в воздухе).</summary>
        public bool SwipeDown { get; private set; }
        public bool Jump { get; private set; }
        public bool Kickflip { get; private set; }
        public bool Grab { get; private set; }
        public bool Spin { get; private set; }
        public bool AnyPress { get; private set; }

        private Vector2 touchStart;
        private Vector2 touchLast;
        private float touchStartTime;
        private float touchMaxMove;
        private bool swipeDone;

        public void Poll()
        {
            Steer = TouchSteer = 0f;
            CrouchHeld = SwipeDown = Jump = Kickflip = Grab = Spin = false;
            AnyPress = false;

            ReadKeyboard();
            ReadTouch();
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
            float left = kb.aKey.isPressed || kb.leftArrowKey.isPressed ? 1f : 0f;
            float right = kb.dKey.isPressed || kb.rightArrowKey.isPressed ? 1f : 0f;
            Steer = right - left;
            CrouchHeld = kb.sKey.isPressed || kb.downArrowKey.isPressed || kb.leftCtrlKey.isPressed;
            Jump = kb.spaceKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame || kb.upArrowKey.wasPressedThisFrame;
            Kickflip = kb.jKey.wasPressedThisFrame;
            Grab = kb.kKey.wasPressedThisFrame;
            Spin = kb.lKey.wasPressedThisFrame;
        }

        private void ReadTouch()
        {
            var screen = UnityEngine.InputSystem.Touchscreen.current;
            if (screen == null) return;

            var touch = screen.primaryTouch;
            Vector2 position = touch.position.ReadValue();
            if (touch.press.wasPressedThisFrame) OnTouchBegan(position);
            else if (touch.press.wasReleasedThisFrame) OnTouchEnded();
            else if (touch.press.isPressed) OnTouchMoved(position);
        }
#else
        // Старая система ввода (Input Manager).
        private void ReadKeyboard()
        {
            AnyPress = Input.anyKeyDown;
            float left = Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow) ? 1f : 0f;
            float right = Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow) ? 1f : 0f;
            Steer = right - left;
            CrouchHeld = Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow) || Input.GetKey(KeyCode.LeftControl);
            Jump = Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.W) || Input.GetKeyDown(KeyCode.UpArrow);
            Kickflip = Input.GetKeyDown(KeyCode.J);
            Grab = Input.GetKeyDown(KeyCode.K);
            Spin = Input.GetKeyDown(KeyCode.L);
        }

        private void ReadTouch()
        {
            if (Input.touchCount == 0) return;

            Touch touch = Input.GetTouch(0);
            switch (touch.phase)
            {
                case TouchPhase.Began: OnTouchBegan(touch.position); break;
                case TouchPhase.Moved:
                case TouchPhase.Stationary: OnTouchMoved(touch.position); break;
                case TouchPhase.Ended:
                case TouchPhase.Canceled: OnTouchEnded(); break;
            }
        }
#endif

        private static float Dpi => Screen.dpi > 0 ? Screen.dpi : 160f;

        private void OnTouchBegan(Vector2 position)
        {
            touchStart = touchLast = position;
            touchStartTime = Time.unscaledTime;
            touchMaxMove = 0f;
            swipeDone = false;
            AnyPress = true;
        }

        private void OnTouchMoved(Vector2 position)
        {
            // Горизонталь — непрерывный руль: скейтер следует за пальцем.
            TouchSteer = (position.x - touchLast.x) / Mathf.Max(1, Screen.width);
            touchLast = position;

            Vector2 delta = position - touchStart;
            touchMaxMove = Mathf.Max(touchMaxMove, delta.magnitude);

            // Вертикальный свайп — одно действие за касание.
            if (swipeDone || Mathf.Abs(delta.y) < SwipeThresholdInches * Dpi || Mathf.Abs(delta.y) < Mathf.Abs(delta.x))
            {
                return;
            }

            swipeDone = true;
            if (delta.y > 0)
            {
                Jump = true;
                Spin = true;
            }
            else
            {
                SwipeDown = true;
                Grab = true;
            }
        }

        private void OnTouchEnded()
        {
            bool shortPress = Time.unscaledTime - touchStartTime <= TapMaxSeconds;
            if (!swipeDone && shortPress && touchMaxMove <= TapMaxMoveInches * Dpi)
            {
                Jump = true;
                Kickflip = true;
            }
            swipeDone = true;
        }
    }
}
