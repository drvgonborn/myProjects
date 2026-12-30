using UnityEngine;

namespace Skaters
{
    public enum GameState
    {
        /// <summary>Заставка: скейтер идёт к краю рампы и запрыгивает на доску.</summary>
        Intro,
        Playing,
        Crashing,
        GameOver,
    }

    /// <summary>
    /// Собирает уровень и скейтера, ведёт счёт и рекорд, показывает интерфейс и перезапускает заезд.
    /// </summary>
    public class GameManager : MonoBehaviour
    {
        private const string HighScoreKey = "Skaters.HighScore";
        private const float RestartDelay = 0.8f;
        private const float CrashShowSeconds = 1.6f;
        private const float TrickMessageSeconds = 2f;
        private const float HintSeconds = 7f;
        private const float RestartSpeed = 8f;
        private const float LocationBannerSeconds = 2.5f;
        private const float EnvironmentBlendSpeed = 1.2f;

        public GameState State { get; private set; }
        public int Score => Mathf.FloorToInt(distance) + trickScore;

        private readonly GameInput input = new GameInput();
        private SkateboardController board;
        private LevelGenerator level;
        private CameraFollow cameraFollow;
        private Camera cam;
        private Light sun;
        private Backdrop backdrop;
        private SkateAudio sound;
        private IntroSequence intro;
        private float hintsUntil;

        private float distance;
        private int trickScore;
        private int highScore;
        private bool newRecord;
        private float crashTime;
        private string crashReason = "";
        private string trickMessage = "";
        private float trickMessageUntil;
        private int locationIndex = -1;
        private string locationName = "";
        private float locationBannerUntil;

        private GUIStyle bigStyle;
        private GUIStyle smallStyle;
        private GUIStyle buttonStyle;

        private void Awake()
        {
            Application.targetFrameRate = 60;
            highScore = PlayerPrefs.GetInt(HighScoreKey, 0);
            SetUpEnvironment();
            StartRun(true);
        }

        private void SetUpEnvironment()
        {
            cam = Camera.main;
            if (cam == null)
            {
                var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
                cam = camGo.AddComponent<Camera>();
                camGo.AddComponent<AudioListener>();
            }

            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.farClipPlane = 500f;
            cam.fieldOfView = 65f;
            cameraFollow = cam.GetComponent<CameraFollow>();
            if (cameraFollow == null) cameraFollow = cam.gameObject.AddComponent<CameraFollow>();

            sun = FindFirstObjectByType<Light>();
            if (sun == null)
            {
                sun = new GameObject("Sun").AddComponent<Light>();
                sun.type = LightType.Directional;
                sun.shadows = LightShadows.Soft;
                sun.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            }

            backdrop = Backdrop.Create(transform);
            sound = gameObject.AddComponent<SkateAudio>();

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;

            // Физика: чаще шаг — устойчивее пружины колёс и грайнд.
            Time.fixedDeltaTime = 1f / 100f;
        }

        /// <summary>Новый заезд. Заставка идёт только при запуске игры, после падения едем сразу.</summary>
        private void StartRun(bool withIntro)
        {
            if (board != null)
            {
                Destroy(board.Rider.gameObject);
                Destroy(board.gameObject);
            }
            if (level != null) Destroy(level.gameObject);

            level = new GameObject("Level").AddComponent<LevelGenerator>();

            board = SkateboardController.Create(level.StartPosition + Vector3.up * 0.4f, Quaternion.identity,
                new Color(0.85f, 0.3f, 0.2f), new Color(0.1f, 0.55f, 0.95f));
            board.Bailed = OnBail;
            board.Tricks.Banked = OnBanked;
            board.Popped = sound.PlayPop;
            board.Landed = OnLanded;
            sound.Board = board;

            cameraFollow.Target = board.Body;
            cameraFollow.Board = board;

            locationIndex = -1;
            distance = 0f;
            trickScore = 0;
            newRecord = false;
            trickMessage = "";
            UpdateEnvironment(true);

            Time.timeScale = 1f;
            if (withIntro)
            {
                State = GameState.Intro;
                cameraFollow.enabled = false;
                intro = new IntroSequence(board, cam, level.StartRamp);
            }
            else
            {
                State = GameState.Playing;
                board.StartRolling(RestartSpeed);
                cameraFollow.SnapToTarget(Vector3.forward);
            }
        }

        private void StepIntro()
        {
            if (input.AnyPress) intro.Skip();
            else intro.Step(Mathf.Min(Time.deltaTime, 0.05f));
            if (!intro.Finished) return;

            intro = null;
            State = GameState.Playing;
            hintsUntil = Time.time + HintSeconds;
            locationBannerUntil = 0f;
            cameraFollow.EaseIn(Vector3.forward);
            cameraFollow.enabled = true;
        }

        private void OnLanded(float impact)
        {
            sound.PlayLand(impact);
            if (impact > 8f) cameraFollow.Shake((impact - 6f) / 14f);
        }

        private void Update()
        {
            input.Poll();

            switch (State)
            {
                case GameState.Intro:
                    StepIntro();
                    break;

                case GameState.Playing:
                    board.HandleInput(input);
                    level.Track(board.Body.position);
                    distance = Mathf.Max(distance, level.Progress - level.StartDistance);
                    UpdateEnvironment(false);
                    break;

                case GameState.Crashing:
                    if (Time.time - crashTime > CrashShowSeconds) State = GameState.GameOver;
                    break;

                case GameState.GameOver:
                    if (input.AnyPress && Time.time - crashTime > CrashShowSeconds + RestartDelay) StartRun(false);
                    break;
            }
        }

        /// <summary>Плавно меняет небо, туман и свет под текущую локацию и показывает её название при входе.</summary>
        private void UpdateEnvironment(bool instant)
        {
            if (level == null) return;

            float s = level.Progress;
            int index = level.LocationIndexAt(s);
            LocationPreset location = level.LocationAt(s);

            if (index != locationIndex)
            {
                locationIndex = index;
                locationName = location.DisplayName;
                locationBannerUntil = Time.time + LocationBannerSeconds;
            }

            float k = instant ? 1f : 1f - Mathf.Exp(-EnvironmentBlendSpeed * Time.deltaTime);
            cam.backgroundColor = Color.Lerp(cam.backgroundColor, location.SkyColor, k);
            RenderSettings.fogColor = cam.backgroundColor;
            RenderSettings.fogStartDistance = Mathf.Lerp(RenderSettings.fogStartDistance, location.FogStart, k);
            RenderSettings.fogEndDistance = Mathf.Lerp(RenderSettings.fogEndDistance, location.FogEnd, k);
            RenderSettings.ambientLight = Color.Lerp(RenderSettings.ambientLight, location.SkyColor * 0.6f, k);
            sun.color = Color.Lerp(sun.color, location.SunColor, k);
            sun.intensity = Mathf.Lerp(sun.intensity, location.SunIntensity, k);
            backdrop.Follow(board.Body.position, location, k);
        }

        private void OnBanked(string label, int points)
        {
            trickScore += points;
            trickMessage = label + "  +" + points;
            trickMessageUntil = Time.time + TrickMessageSeconds;
        }

        private void OnBail(string reason)
        {
            State = GameState.Crashing;
            crashReason = reason;
            crashTime = Time.time;
            sound.PlayCrash();
            cameraFollow.Target = board.Rider.Body;

            if (Score > highScore)
            {
                highScore = Score;
                newRecord = true;
                PlayerPrefs.SetInt(HighScoreKey, highScore);
                PlayerPrefs.Save();
            }
        }

        // ---------- Интерфейс ----------

        private void OnGUI()
        {
            if (bigStyle == null)
            {
                bigStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, wordWrap = true };
                smallStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperLeft, fontStyle = FontStyle.Bold, wordWrap = true };
                buttonStyle = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            }

            int unit = Mathf.Max(12, Screen.height / 26);
            bigStyle.fontSize = Mathf.RoundToInt(unit * 1.8f);
            smallStyle.fontSize = unit;
            buttonStyle.fontSize = unit;
            float pad = unit * 0.6f;

            smallStyle.alignment = TextAnchor.UpperLeft;
            GUI.Label(new Rect(pad, pad, Screen.width, unit * 1.5f), "Очки: " + Score, smallStyle);
            GUI.Label(new Rect(pad, pad + unit * 1.4f, Screen.width, unit * 1.5f), locationName, smallStyle);
            if (board != null)
            {
                GUI.Label(new Rect(pad, pad + unit * 2.8f, Screen.width, unit * 1.5f), Mathf.RoundToInt(board.Speed * 3.6f) + " км/ч", smallStyle);
            }
            smallStyle.alignment = TextAnchor.UpperRight;
            GUI.Label(new Rect(0f, pad, Screen.width - pad, unit * 1.5f), "Рекорд: " + highScore, smallStyle);

            var center = new Rect(0f, Screen.height * 0.18f, Screen.width, Screen.height * 0.25f);
            var below = new Rect(pad, Screen.height * 0.45f, Screen.width - pad * 2f, Screen.height * 0.5f);
            smallStyle.alignment = TextAnchor.UpperCenter;

            switch (State)
            {
                case GameState.Intro:
                    GUI.Label(center, "SKATERS", bigStyle);
                    GUI.Label(new Rect(0f, Screen.height - unit * 2.2f, Screen.width, unit * 2f), "Любая кнопка — пропустить", smallStyle);
                    break;

                case GameState.Playing:
                    if (Time.time < locationBannerUntil)
                    {
                        GUI.Label(new Rect(0f, Screen.height * 0.06f, Screen.width, unit * 3f), locationName, bigStyle);
                    }
                    if (Time.time < trickMessageUntil)
                    {
                        GUI.Label(center, trickMessage, bigStyle);
                    }
                    if (Time.time < hintsUntil && !input.TouchAvailable) GUI.Label(below, Hints, smallStyle);
                    else DrawLiveTricks(unit);
                    DrawJumpHint(unit);
                    break;

                case GameState.Crashing:
                    GUI.Label(center, crashReason, bigStyle);
                    break;

                case GameState.GameOver:
                    GUI.Label(center, newRecord ? "Новый рекорд!" : "Падение!", bigStyle);
                    GUI.Label(below, crashReason + "\nОчки: " + Score + "\n\nНажмите, чтобы начать заново", smallStyle);
                    break;
            }

            if (input.TouchAvailable && State == GameState.Playing) DrawTouchControls();
        }

        private const string Hints =
            "На земле: A/D — руль, W — толкаться, S — присесть, Пробел — ollie\n" +
            "J — мэнуал, K — лечь на доску, L — пауэрслайд (держать)\n" +
            "В воздухе: A/D — вращение, W/S — сальто, J/K/L — трюки\n" +
            "В большом прыжке держите K или L: доска в руке. Отпустите до земли!";

        /// <summary>Перед пропастью и большим взлётом показывает, хватает ли разгона.</summary>
        private void DrawJumpHint(int unit)
        {
            if (board == null || board.Current != SkateboardController.State.Grounded) return;
            foreach (LaunchZone zone in LaunchZone.All)
            {
                if (zone.ApproachSpeed <= 0f) continue;
                float ahead = zone.DistanceAhead(board.Body.position);
                if (ahead < 0f || ahead > 45f) continue;
                bool enough = board.Speed >= zone.ApproachSpeed;
                GUI.Label(new Rect(0f, Screen.height * 0.36f, Screen.width, unit * 1.6f),
                    enough ? "Большой прыжок: скорости хватает" : "Большой прыжок: разгоняйтесь!", smallStyle);
                return;
            }
        }

        private void DrawLiveTricks(int unit)
        {
            if (board == null) return;
            string live = board.Tricks.LiveText;
            string chain = board.Tricks.ChainText;
            var rect = new Rect(0f, Screen.height * 0.62f, Screen.width, unit * 1.6f);
            smallStyle.alignment = TextAnchor.UpperCenter;
            if (!string.IsNullOrEmpty(live)) GUI.Label(rect, live, smallStyle);
            if (!string.IsNullOrEmpty(chain)) GUI.Label(new Rect(0f, rect.y + unit * 1.5f, Screen.width, unit * 3f), chain, smallStyle);
        }

        private void DrawTouchControls()
        {
            GUI.Box(GameInput.JumpButtonRect, "Прыжок", buttonStyle);
            string[] names = { "J\nфлип", "K\nгрэб", "L\nшов-ит" };
            for (int i = 0; i < GameInput.TrickButtons; i++)
            {
                GUI.Box(GameInput.TrickButtonRect(i), names[i], buttonStyle);
            }

            if (input.StickOrigin.HasValue)
            {
                Vector2 o = input.StickOrigin.Value;
                float r = Mathf.Min(Screen.width, Screen.height) * 0.12f;
                GUI.Box(new Rect(o.x - r, o.y - r, r * 2f, r * 2f), "", buttonStyle);
                Vector2 p = input.StickPosition;
                GUI.Box(new Rect(p.x - r * 0.35f, p.y - r * 0.35f, r * 0.7f, r * 0.7f), "", buttonStyle);
            }
        }
    }
}
