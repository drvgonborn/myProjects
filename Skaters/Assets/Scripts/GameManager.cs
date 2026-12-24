using UnityEngine;

namespace Skaters
{
    public enum GameState
    {
        Ready,
        Playing,
        GameOver,
    }

    /// <summary>
    /// Собирает мир из простых фигур, ведёт счёт и рекорд, показывает интерфейс и перезапускает заезд.
    /// </summary>
    public class GameManager : MonoBehaviour
    {
        private const string HighScoreKey = "Skaters.HighScore";
        private const float RestartDelay = 0.8f;
        private const float TrickMessageSeconds = 1.6f;

        public GameState State { get; private set; }
        public int Score => Mathf.FloorToInt(distance) + trickScore;

        private readonly GameInput input = new GameInput();
        private PlayerController player;
        private TrackGenerator track;
        private CameraFollow cameraFollow;

        private float distance;
        private int trickScore;
        private int highScore;
        private bool newRecord;
        private float gameOverTime;
        private string crashReason = "";
        private string trickMessage = "";
        private float trickMessageUntil;

        private const float LocationBannerSeconds = 2.5f;
        private const float EnvironmentBlendSpeed = 1.2f;

        private Camera cam;
        private Light sun;
        private int locationIndex = -1;
        private string locationName = "";
        private float locationBannerUntil;

        private GUIStyle bigStyle;
        private GUIStyle smallStyle;

        private void Awake()
        {
            Application.targetFrameRate = 60;
            highScore = PlayerPrefs.GetInt(HighScoreKey, 0);
            SetUpEnvironment();
            StartRun();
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
            cam.farClipPlane = 320f;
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

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        }

        private void StartRun()
        {
            if (player != null) Destroy(player.gameObject);
            if (track != null) Destroy(track.gameObject);
            Obstacle.All.Clear();

            player = new GameObject("Skater").AddComponent<PlayerController>();
            player.TricksLanded = OnTricksLanded;
            player.Crash = OnCrash;

            track = new GameObject("Track").AddComponent<TrackGenerator>();
            track.Player = player.transform;

            cameraFollow.Target = player.transform;
            cameraFollow.SnapToTarget();

            locationIndex = -1;
            UpdateEnvironment(true);

            distance = 0f;
            trickScore = 0;
            newRecord = false;
            trickMessage = "";
            State = GameState.Ready;
        }

        private void Update()
        {
            input.Poll();

            switch (State)
            {
                case GameState.Ready:
                    if (input.AnyPress) State = GameState.Playing;
                    break;

                case GameState.Playing:
                    player.Tick(input, Time.deltaTime);
                    distance = player.transform.position.z;
                    UpdateEnvironment(false);
                    break;

                case GameState.GameOver:
                    if (input.AnyPress && Time.time - gameOverTime > RestartDelay) StartRun();
                    break;
            }
        }

        /// <summary>
        /// Плавно меняет небо, туман и свет под текущую локацию и показывает её название при входе.
        /// </summary>
        private void UpdateEnvironment(bool instant)
        {
            if (track == null || player == null) return;

            float z = player.transform.position.z;
            int index = track.LocationIndexAt(z);
            LocationPreset location = track.LocationAt(z);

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
        }

        private void OnTricksLanded(string label, int points)
        {
            trickScore += points;
            trickMessage = label + "  +" + points;
            trickMessageUntil = Time.time + TrickMessageSeconds;
        }

        private void OnCrash(string reason)
        {
            State = GameState.GameOver;
            crashReason = reason;
            gameOverTime = Time.time;

            if (Score > highScore)
            {
                highScore = Score;
                newRecord = true;
                PlayerPrefs.SetInt(HighScoreKey, highScore);
                PlayerPrefs.Save();
            }
        }

        private void OnGUI()
        {
            if (bigStyle == null)
            {
                bigStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
                smallStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperLeft, fontStyle = FontStyle.Bold };
            }

            int unit = Mathf.Max(12, Screen.height / 24);
            bigStyle.fontSize = unit * 2;
            smallStyle.fontSize = unit;
            float pad = unit * 0.6f;

            smallStyle.alignment = TextAnchor.UpperLeft;
            GUI.Label(new Rect(pad, pad, Screen.width, unit * 1.5f), "Очки: " + Score, smallStyle);
            smallStyle.alignment = TextAnchor.UpperRight;
            GUI.Label(new Rect(0f, pad, Screen.width - pad, unit * 1.5f), "Рекорд: " + highScore, smallStyle);
            smallStyle.alignment = TextAnchor.UpperLeft;
            GUI.Label(new Rect(pad, pad + unit * 1.4f, Screen.width, unit * 1.5f), locationName, smallStyle);

            var center = new Rect(0f, Screen.height * 0.2f, Screen.width, Screen.height * 0.3f);
            var below = new Rect(pad, Screen.height * 0.5f, Screen.width - pad * 2f, Screen.height * 0.45f);
            smallStyle.alignment = TextAnchor.UpperCenter;
            smallStyle.wordWrap = true;

            switch (State)
            {
                case GameState.Ready:
                    GUI.Label(center, "SKATERS", bigStyle);
                    GUI.Label(below,
                        "Нажмите любую клавишу или коснитесь экрана\n\n" +
                        "ПК: A/D — руль, Пробел — прыжок, S — присесть, в воздухе J / K / L — трюки\n" +
                        "Телефон: веди пальцем — руль, тап — прыжок, свайп вниз — присесть, в воздухе тап / свайп вниз / вверх — трюки",
                        smallStyle);
                    break;

                case GameState.Playing:
                    if (Time.time < locationBannerUntil)
                    {
                        GUI.Label(new Rect(0f, Screen.height * 0.08f, Screen.width, unit * 3f), locationName, bigStyle);
                    }
                    if (Time.time < trickMessageUntil)
                    {
                        GUI.Label(center, trickMessage, bigStyle);
                    }
                    break;

                case GameState.GameOver:
                    GUI.Label(center, newRecord ? "Новый рекорд!" : "Падение!", bigStyle);
                    GUI.Label(below, crashReason + "\nОчки: " + Score + "\n\nНажмите, чтобы начать заново", smallStyle);
                    break;
            }
        }
    }
}
