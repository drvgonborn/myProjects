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
        /// <summary>Доска снята с ног и вытянута в руке. До земли её нужно успеть вернуть, иначе падение.</summary>
        public bool BoardInHand;
        /// <summary>Очки за каждую секунду удержания (грэбы и трюки с доской в руке).</summary>
        public int HoldPoints;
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
            TrickDef Grab(string n, int p) => new TrickDef { Name = n, Points = p, Duration = 0.4f, IsGrab = true, HoldPoints = 150 };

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

        /// <summary>K в большом прыжке, если не отпускать: тело вытянуто, руки в стороны, доска в руке.</summary>
        public static readonly TrickDef ChristAir = new TrickDef { Name = "Christ Air", Points = 200, Duration = 0.35f, BoardInHand = true, HoldPoints = 350 };
        /// <summary>L в большом прыжке: доска в руке, ноги «шагают» по воздуху.</summary>
        public static readonly TrickDef Airwalk = new TrickDef { Name = "Airwalk", Points = 180, Duration = 0.35f, BoardInHand = true, HoldPoints = 320 };

        private const float ChristAirDelay = 0.3f;
        private const float BoardReturnTime = 0.25f;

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
        private int currentButton;
        private bool plainPress;
        private bool returning;
        private float returnTime;
        private float flipAtStart;

        /// <summary>0 — доска под ногами, 1 — в вытянутой руке.</summary>
        public float HandBlend
        {
            get
            {
                if (Current == null || !Current.BoardInHand) return 0f;
                float t = returning ? 1f - returnTime / BoardReturnTime : currentTime / 0.2f;
                return Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t));
            }
        }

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

        /// <summary>
        /// Каждый физический кадр в воздухе: накопить вращение и продвинуть текущий трюк.
        /// held — какие кнопки трюков зажаты, bigAir — большой прыжок, в нём доступны трюки с доской в руке.
        /// </summary>
        public void AirStep(float yawRateDeg, float pitchRateDeg, bool[] held, bool bigAir, float dt)
        {
            spinDegrees += yawRateDeg * dt;
            flipDegrees += pitchRateDeg * dt;
            if (Current != null) AdvanceTrick(held[currentButton], bigAir, dt);

            if (Current == null) LiveText = RotationName();
            else if (Current.HoldPoints > 0) LiveText = Current.Name + "  " + currentTime.ToString("0.0") + " с";
            else LiveText = Current.Name;
        }

        private void AdvanceTrick(bool held, bool bigAir, float dt)
        {
            if (returning)
            {
                returnTime += dt;
                if (returnTime >= BoardReturnTime) Complete();
                return;
            }

            currentTime += dt;

            // Короткое K — Indy; если не отпускать в большом прыжке, скейтер снимает доску с ног.
            if (currentButton == 1 && plainPress && bigAir && held && !Current.BoardInHand && currentTime >= ChristAirDelay)
            {
                Current = ChristAir;
                currentTime = 0f;
                flipAtStart = flipDegrees;
                return;
            }

            if (currentTime < Current.Duration) return;
            if (Current.HoldPoints > 0 && held) return;
            if (Current.BoardInHand) returning = true;
            else Complete();
        }

        private void Complete()
        {
            string name = Current.Name;
            int points = Current.Points + Mathf.RoundToInt(Current.HoldPoints * Mathf.Max(0f, currentTime - Current.Duration));
            if (Current.BoardInHand && Mathf.Abs(flipDegrees - flipAtStart) > 200f)
            {
                name += " в сальто";
                points += 250;
            }
            Add(name, points);
            Current = null;
            returning = false;
        }

        public bool TryStartAirTrick(int button, TrickDirection dir, bool bigAir)
        {
            if (Current != null) return false;
            plainPress = dir == TrickDirection.None;
            Current = bigAir && button == 2 && plainPress ? Airwalk : AirTrick(button, dir);
            currentButton = button;
            currentTime = 0f;
            returning = false;
            returnTime = 0f;
            flipAtStart = flipDegrees;
            return true;
        }

        /// <summary>Обычный грэб можно держать до самой земли: при касании он просто заканчивается.</summary>
        public void ReleaseGrab()
        {
            if (Current == null || !Current.IsGrab) return;
            if (currentTime >= 0.2f) Complete();
            else Current = null;
        }

        public void AddBonus(string name, int points) => Add(name, points);

        /// <summary>Чистое приземление: засчитать спины и сальто.</summary>
        public void OnLand()
        {
            int halfSpins = Mathf.FloorToInt((Mathf.Abs(spinDegrees) + 35f) / 180f);
            int flips = Mathf.FloorToInt((Mathf.Abs(flipDegrees) + 50f) / 360f);
            if (flips > 0) Add((flips > 1 ? flips + "x " : "") + (flipDegrees > 0 ? "Frontflip" : "Backflip"), FlipPointsPer360 * flips);
            if (halfSpins > 0) Add(halfSpins * 180 + " Spin", SpinPointsPer180 * halfSpins);
            if (flips > 0 && halfSpins > 0) Add("Cork", 200);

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

            if (Current != null && !Current.IsGrab && !Current.BoardInHand)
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
