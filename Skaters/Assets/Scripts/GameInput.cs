using UnityEngine;

namespace Skaters
{
    /// <summary>
    /// Собирает ввод с клавиатуры (ПК) и свайпов (телефон) в одни и те же действия.
    /// Вызывается один раз за кадр из GameManager, до обновления скейтера.
    ///
    /// ПК:      A/D или стрелки — полоса, Пробел/W/стрелка вверх — прыжок,
    ///          в воздухе J — кикфлип, K — грэб, L — 360.
    /// Телефон: свайп влево/вправо — полоса, свайп вверх или тап — прыжок,
    ///          в воздухе тап — кикфлип, свайп вниз — грэб, свайп вверх — 360.
    /// </summary>
    public class GameInput
    {
        private const float SwipeThresholdInches = 0.25f;
        private const float TapMaxSeconds = 0.25f;

        public bool Left { get; private set; }
        public bool Right { get; private set; }
        public bool Jump { get; private set; }
        public bool Kickflip { get; private set; }
        public bool Grab { get; private set; }
        public bool Spin { get; private set; }
        public bool AnyPress { get; private set; }

        private Vector2 touchStart;
        private float touchStartTime;
        private bool touchConsumed;

        public void Poll()
        {
            Left = Right = Jump = Kickflip = Grab = Spin = false;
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
            Left = kb.aKey.wasPressedThisFrame || kb.leftArrowKey.wasPressedThisFrame;
            Right = kb.dKey.wasPressedThisFrame || kb.rightArrowKey.wasPressedThisFrame;
            Jump = kb.spaceKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame || kb.upArrowKey.wasPressedThisFrame;
            Kickflip = kb.jKey.wasPressedThisFrame;
            Grab = kb.kKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame || kb.downArrowKey.wasPressedThisFrame;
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
            Left = Input.GetKeyDown(KeyCode.A) || Input.GetKeyDown(KeyCode.LeftArrow);
            Right = Input.GetKeyDown(KeyCode.D) || Input.GetKeyDown(KeyCode.RightArrow);
            Jump = Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.W) || Input.GetKeyDown(KeyCode.UpArrow);
            Kickflip = Input.GetKeyDown(KeyCode.J);
            Grab = Input.GetKeyDown(KeyCode.K) || Input.GetKeyDown(KeyCode.S) || Input.GetKeyDown(KeyCode.DownArrow);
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
                case TouchPhase.Ended: OnTouchEnded(); break;
                case TouchPhase.Canceled: touchConsumed = true; break;
            }
        }
#endif

        private void OnTouchBegan(Vector2 position)
        {
            touchStart = position;
            touchStartTime = Time.unscaledTime;
            touchConsumed = false;
            AnyPress = true;
        }

        private void OnTouchMoved(Vector2 position)
        {
            if (touchConsumed) return;

            float dpi = Screen.dpi > 0 ? Screen.dpi : 160f;
            Vector2 delta = position - touchStart;
            if (delta.magnitude < SwipeThresholdInches * dpi) return;

            touchConsumed = true;
            if (Mathf.Abs(delta.x) > Mathf.Abs(delta.y))
            {
                if (delta.x < 0) Left = true; else Right = true;
            }
            else if (delta.y > 0)
            {
                Jump = true;
                Spin = true;
            }
            else
            {
                Grab = true;
            }
        }

        private void OnTouchEnded()
        {
            if (!touchConsumed && Time.unscaledTime - touchStartTime <= TapMaxSeconds)
            {
                Jump = true;
                Kickflip = true;
            }
            touchConsumed = true;
        }
    }
}
