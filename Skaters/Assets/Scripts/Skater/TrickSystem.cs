using System.Collections.Generic;
using UnityEngine;

namespace Skaters
{
    /// <summary>Направление, зажатое вместе с кнопкой трюка.</summary>
    public enum TrickDirection { None, Left, Right, Up, Down }

    /// <summary>Вид грайнда — зависит от кнопки, зажатой при заскоке на перила.</summary>
    public enum GrindStyle { FiftyFifty, Boardslide, Nosegrind, Crooked }

    /// <summary>Наземные трюки: держатся, пока зажата кнопка.</summary>
    public enum GroundTrick { None, Manual, LieDown, Powerslide }

    /// <summary>Трюк в воздухе: как крутится доска относительно скейтера.</summary>
    public class TrickDef
    {
        public string Name;
        public int Points;
        public float Duration;
        /// <summary>Сколько градусов доска проворачивает вокруг своей длинной оси (флип), поперечной (импоссибл) и вертикальной (шов-ит).</summary>
        public float Roll, Pitch, Yaw;
        /// <summary>Грэб: скейтер держит доску рукой, доска остаётся под ногами.</summary>
        public bool IsGrab;
    }

    /// <summary>
    /// Трюки и счёт.
    ///
    /// В воздухе кнопка J/K/L даёт трюк, а кнопка вместе с направлением — другой трюк (таблица ниже).
    /// Вращение скейтера (спины и сальто) считается само по повороту тела.
    /// На земле зажатая кнопка — наземный трюк: J — мэнуал, K — лечь на доску, L — пауэрслайд.
    /// На перилах кнопка выбирает вид грайнда.
    ///
    /// Всё, что сделано подряд без касания земли дольше секунды, — одно комбо:
    /// очки складываются и умножаются на число трюков. Падение сгорает всё комбо.
    /// </summary>
    public class TrickSystem
    {
        private static readonly TrickDef[,] AirTricks = BuildTable();

        private static TrickDef[,] BuildTable()
        {
            var t = new TrickDef[GameInput.TrickButtons, 5];
            TrickDef Flip(string n, int p, float roll, float pitch, float yaw, float dur = 0.45f) =>
                new TrickDef { Name = n, Points = p, Duration = dur, Roll = roll, Pitch = pitch, Yaw = yaw };
            TrickDef Grab(string n, int p) => new TrickDef { Name = n, Points = p, Duration = 0.55f, IsGrab = true };

            // J — флипы.
            t[0, (int)TrickDirection.None] = Flip("Kickflip", 100, 360f, 0f, 0f);
            t[0, (int)TrickDirection.Left] = Flip("Heelflip", 110, -360f, 0f, 0f);
            t[0, (int)TrickDirection.Right] = Flip("Hardflip", 160, 360f, 0f, 180f, 0.5f);
            t[0, (int)TrickDirection.Up] = Flip("Varial Kickflip", 150, 360f, 0f, -180f, 0.5f);
            t[0, (int)TrickDirection.Down] = Flip("Impossible", 170, 0f, 360f, 0f, 0.5f);
            // K — грэбы.
            t[1, (int)TrickDirection.None] = Grab("Indy", 120);
            t[1, (int)TrickDirection.Left] = Grab("Melon", 130);
            t[1, (int)TrickDirection.Right] = Grab("Method", 150);
            t[1, (int)TrickDirection.Up] = Grab("Nosegrab", 120);
            t[1, (int)TrickDirection.Down] = Grab("Tailgrab", 120);
            // L — шов-иты и сложные флипы.
            t[2, (int)TrickDirection.None] = Flip("Pop Shove-it", 80, 0f, 0f, 180f, 0.35f);
            t[2, (int)TrickDirection.Left] = Flip("360 Shove-it", 140, 0f, 0f, 360f);
            t[2, (int)TrickDirection.Right] = Flip("Bigspin", 160, 0f, 0f, 360f, 0.5f);
            t[2, (int)TrickDirection.Up] = Flip("Laser Flip", 220, -360f, 0f, -360f, 0.55f);
            t[2, (int)TrickDirection.Down] = Flip("Tre Flip", 200, 360f, 0f, 360f, 0.55f);
            return t;
        }

        public static TrickDef AirTrick(int button, TrickDirection dir) => AirTricks[button, (int)dir];

        public static string GrindName(GrindStyle style)
        {
            switch (style)
            {
                case GrindStyle.Boardslide: return "Boardslide";
                case GrindStyle.Nosegrind: return "Nosegrind";
                case GrindStyle.Crooked: return "Crooked Grind";
                default: return "50-50";
            }
        }

        public static string GroundName(GroundTrick trick)
        {
            switch (trick)
            {
                case GroundTrick.Manual: return "Manual";
                case GroundTrick.LieDown: return "Лёжа на доске";
                case GroundTrick.Powerslide: return "Powerslide";
                default: return "";
            }
        }

        private const float ComboGraceSeconds = 1f;
        private const int SpinPointsPer180 = 100;
        private const int FlipPointsPer360 = 300;
        private const int GrindPointsPerSecond = 120;
        private const int GroundPointsPerSecond = 60;

        /// <summary>Комбо засчитано: подпись и очки.</summary>
        public System.Action<string, int> Banked;

        private readonly List<string> chainNames = new List<string>();
        private int chainPoints;

        public TrickDef Current { get; private set; }
        public float CurrentProgress => Current == null ? 0f : Mathf.Clamp01(currentTime / Current.Duration);
        private float currentTime;

        private float spinDegrees;
        private float flipDegrees;

        private GroundTrick groundTrick;
        private float groundTime;
        private float groundedIdle;

        private GrindStyle grindStyle;
        private float grindTime;

        public bool InAirTrick => Current != null;
        public int ChainCount => chainNames.Count;
        public string ChainText => chainNames.Count == 0 ? "" : string.Join(" + ", chainNames) + "   " + chainPoints + " x" + chainNames.Count;
        public string LiveText { get; private set; } = "";

        // ---------- Воздух ----------

        public void OnTakeoff()
        {
            EndGroundTrick();
            spinDegrees = 0f;
            flipDegrees = 0f;
            Current = null;
            groundedIdle = 0f;
        }

        /// <summary>Каждый физический кадр в воздухе: накопить вращение и продвинуть текущий трюк.</summary>
        public void AirStep(float yawRateDeg, float pitchRateDeg, float dt)
        {
            spinDegrees += yawRateDeg * dt;
            flipDegrees += pitchRateDeg * dt;

            if (Current != null)
            {
                currentTime += dt;
                if (currentTime >= Current.Duration)
                {
                    Add(Current.Name, Current.Points);
                    Current = null;
                }
            }

            LiveText = Current != null ? Current.Name : RotationName();
        }

        public bool TryStartAirTrick(int button, TrickDirection dir)
        {
            if (Current != null) return false;
            Current = AirTrick(button, dir);
            currentTime = 0f;
            return true;
        }

        /// <summary>Чистое приземление: засчитать спины и сальто.</summary>
        public void OnLand()
        {
            int halfSpins = Mathf.FloorToInt((Mathf.Abs(spinDegrees) + 35f) / 180f);
            int flips = Mathf.FloorToInt((Mathf.Abs(flipDegrees) + 50f) / 360f);
            if (flips > 0) Add((flips > 1 ? flips + "x " : "") + (flipDegrees > 0 ? "Frontflip" : "Backflip"), FlipPointsPer360 * flips);
            if (halfSpins > 0) Add(halfSpins * 180 + " Spin", SpinPointsPer180 * halfSpins);

            spinDegrees = flipDegrees = 0f;
            groundedIdle = 0f;
            LiveText = "";
        }

        private string RotationName()
        {
            int halfSpins = Mathf.FloorToInt((Mathf.Abs(spinDegrees) + 35f) / 180f);
            int flips = Mathf.FloorToInt((Mathf.Abs(flipDegrees) + 50f) / 360f);
            if (flips > 0) return flipDegrees > 0 ? "Frontflip" : "Backflip";
            if (halfSpins > 0) return (halfSpins * 180).ToString();
            return "";
        }

        // ---------- Земля ----------

        public GroundTrick GroundTrick => groundTrick;

        /// <summary>Каждый физический кадр на земле. trick — какой наземный трюк сейчас зажат.</summary>
        public void GroundStep(GroundTrick trick, float dt)
        {
            if (trick != groundTrick)
            {
                EndGroundTrick();
                groundTrick = trick;
                groundTime = 0f;
            }

            if (groundTrick != GroundTrick.None)
            {
                groundTime += dt;
                groundedIdle = 0f;
                LiveText = GroundName(groundTrick) + "  " + groundTime.ToString("0.0") + " с";
                return;
            }

            LiveText = "";
            if (chainNames.Count == 0) return;
            groundedIdle += dt;
            if (groundedIdle >= ComboGraceSeconds) Bank();
        }

        private void EndGroundTrick()
        {
            if (groundTrick != GroundTrick.None && groundTime >= 0.4f)
            {
                Add(GroundName(groundTrick), Mathf.RoundToInt(GroundPointsPerSecond * groundTime));
            }
            groundTrick = GroundTrick.None;
            groundTime = 0f;
        }

        // ---------- Грайнд ----------

        public void StartGrind(GrindStyle style)
        {
            EndGroundTrick();
            grindStyle = style;
            grindTime = 0f;
            Current = null;
        }

        public void GrindStep(float dt)
        {
            grindTime += dt;
            LiveText = GrindName(grindStyle) + "  " + grindTime.ToString("0.0") + " с";
        }

        public void SetGrindStyle(GrindStyle style) => grindStyle = style;

        public GrindStyle Grind => grindStyle;

        public void EndGrind()
        {
            Add(GrindName(grindStyle), 50 + Mathf.RoundToInt(GrindPointsPerSecond * grindTime));
            spinDegrees = flipDegrees = 0f;
            LiveText = "";
        }

        // ---------- Комбо ----------

        private void Add(string name, int points)
        {
            chainNames.Add(name);
            chainPoints += points;
        }

        private void Bank()
        {
            if (chainNames.Count == 0) return;
            int total = chainPoints * chainNames.Count;
            string label = chainNames.Count > 1 ? string.Join(" + ", chainNames) + "  x" + chainNames.Count : chainNames[0];
            Banked?.Invoke(label, total);
            chainNames.Clear();
            chainPoints = 0;
        }

        /// <summary>Падение: комбо сгорает.</summary>
        public void Bail()
        {
            chainNames.Clear();
            chainPoints = 0;
            Current = null;
            groundTrick = GroundTrick.None;
            LiveText = "";
        }

        /// <summary>Поворот доски относительно скейтера для текущего трюка.</summary>
        public Quaternion BoardPose(GroundTrick ground, bool grinding)
        {
            if (grinding)
            {
                switch (grindStyle)
                {
                    case GrindStyle.Boardslide: return Quaternion.Euler(0f, 90f, 0f);
                    case GrindStyle.Nosegrind: return Quaternion.Euler(12f, 0f, 0f);
                    case GrindStyle.Crooked: return Quaternion.Euler(10f, 25f, 0f);
                    default: return Quaternion.identity;
                }
            }

            if (Current != null && !Current.IsGrab)
            {
                float t = CurrentProgress;
                return Quaternion.Euler(Current.Pitch * t, Current.Yaw * t, Current.Roll * t);
            }

            switch (ground)
            {
                case GroundTrick.Manual: return Quaternion.Euler(-12f, 0f, 0f);
                case GroundTrick.Powerslide: return Quaternion.Euler(0f, 75f, 0f);
                default: return Quaternion.identity;
            }
        }
    }
}
