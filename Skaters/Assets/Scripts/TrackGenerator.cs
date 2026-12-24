using System.Collections.Generic;
using UnityEngine;

namespace Skaters
{
    /// <summary>
    /// Бесконечная трасса: добавляет куски впереди скейтера и удаляет те, что остались позади.
    ///
    /// Вся игровая логика живёт в координатах трассы: z — путь вдоль трассы, x — смещение вбок
    /// от осевой линии, y — высота. TrackToWorld переводит их в мировые координаты с учётом поворотов,
    /// поэтому столкновения и прыжки считаются так же просто, как на прямой.
    ///
    /// Каждый кусок трассы (SegmentLength метров):
    /// - идёт прямо или по дуге (поворот влево или вправо);
    /// - имеет от 3 до 7 полос; если следующий кусок уже, лишние полосы заканчиваются стенкой;
    /// - у каждой полосы своя высота: ровно, подъём, спуск или обрыв. Более высокая соседняя полоса —
    ///   это стенка (вбок не проехать, только запрыгнуть), на более низкую можно спрыгнуть.
    /// Окружение берётся из заготовок локаций (LocationPreset), которые сменяются каждые LocationLength метров.
    /// </summary>
    public class TrackGenerator : MonoBehaviour
    {
        public const float LaneWidth = 2.5f;
        public const int MaxHalfLanes = 3;
        public const int MinHalfLanes = 1;
        public const float SideTerrainWidth = 12f;

        /// <summary>Текущая трасса: нужна скейтеру и препятствиям.</summary>
        public static TrackGenerator Current { get; private set; }

        public PlayerController Player;
        public float SegmentLength = 20f;
        public int SegmentsAhead = 12;
        public int SafeSegments = 3;
        public float RemoveBehindDistance = 40f;

        [Header("Рельеф")]
        public float MaxHeight = 10f;
        public Vector2 SlopeRise = new Vector2(1.5f, 3.5f);
        public Vector2 DropDepth = new Vector2(1.5f, 3f);
        [Tooltip("Множитель шанса перепада высот для каждой полосы (от VerticalChance локации).")]
        public float LaneVerticalFactor = 0.5f;

        [Header("Повороты")]
        public Vector2 TurnRadius = new Vector2(60f, 150f);
        [Tooltip("Дальше этого угла (в градусах) от исходного направления трасса начинает поворачивать обратно.")]
        public float MaxHeadingDegrees = 60f;
        [Tooltip("Длина кусочка, из которых собирается дорога на повороте.")]
        public float CurvePieceLength = 2.5f;

        [Header("Локации")]
        [Tooltip("Через сколько метров меняется локация.")]
        public float LocationLength = 400f;
        [Tooltip("Свои заготовки локаций. Если пусто — встроенные: город, парк, порт, неоновая ночь.")]
        public List<LocationPreset> Locations = new List<LocationPreset>();

        private enum Profile { Flat, Up, Down, Drop }

        /// <summary>Данные одного куска трассы.</summary>
        private class Segment
        {
            public int Index;
            public float S0;
            /// <summary>Точка осевой линии в начале куска (мировые X и Z).</summary>
            public Vector2 P0;
            /// <summary>Направление в начале куска, в радианах (0 — вдоль мировой оси Z).</summary>
            public float Theta0;
            /// <summary>Кривизна: 0 — прямо, больше нуля — поворот вправо, меньше — влево.</summary>
            public float Curvature;
            public int HalfLanes;
            public readonly float[] H0 = new float[MaxHalfLanes * 2 + 1];
            public readonly float[] H1 = new float[MaxHalfLanes * 2 + 1];
            public readonly bool[] Ending = new bool[MaxHalfLanes * 2 + 1];
            public LocationPreset Location;
            public GameObject Root;

            public bool Has(int lane) => Mathf.Abs(lane) <= HalfLanes;
            public bool IsFlat(int lane) => Mathf.Approximately(H0[lane + MaxHalfLanes], H1[lane + MaxHalfLanes]);
        }

        private readonly List<Segment> segments = new List<Segment>();
        private readonly Queue<Segment> alive = new Queue<Segment>();
        private int nextHalfLanes = 2;

        public static float LaneToX(int lane) => lane * LaneWidth;
        public static int XToLane(float x) => Mathf.RoundToInt(x / LaneWidth);
        public static float RoadWidthFor(int halfLanes) => (halfLanes * 2 + 1) * LaneWidth;

        private void Awake()
        {
            Current = this;
            if (Locations == null || Locations.Count == 0)
            {
                Locations = LocationPreset.CreateDefaults();
            }

            for (int i = 0; i < SegmentsAhead; i++)
            {
                SpawnSegment();
            }
        }

        private void OnDestroy()
        {
            if (Current == this) Current = null;
        }

        private void Update()
        {
            if (Player == null)
            {
                return;
            }

            float playerZ = Player.TrackPosition.z;
            while (segments.Count * SegmentLength < playerZ + SegmentsAhead * SegmentLength)
            {
                SpawnSegment();
            }

            while (alive.Count > 0 && alive.Peek().S0 + SegmentLength < playerZ - RemoveBehindDistance)
            {
                Destroy(alive.Dequeue().Root);
            }
        }

        // ---------- Запросы: где трасса, какие полосы, какая высота ----------

        private Segment SegmentAt(float s)
        {
            int index = Mathf.Clamp(Mathf.FloorToInt(s / SegmentLength), 0, segments.Count - 1);
            return segments[index];
        }

        public int LocationIndexAt(float s) =>
            Mathf.Max(0, Mathf.FloorToInt(s / LocationLength)) % Locations.Count;

        public LocationPreset LocationAt(float s) => Locations[LocationIndexAt(s)];

        /// <summary>Сколько полос по каждую сторону от центральной в точке s.</summary>
        public int HalfLanesAt(float s) => SegmentAt(s).HalfLanes;

        /// <summary>Высота полосы lane в точке s. false — такой полосы здесь нет.</summary>
        public bool LaneHeight(float s, int lane, out float height)
        {
            Segment seg = SegmentAt(s);
            if (!seg.Has(lane))
            {
                height = 0f;
                return false;
            }

            float t = Mathf.Clamp01((s - seg.S0) / SegmentLength);
            height = Mathf.Lerp(seg.H0[lane + MaxHalfLanes], seg.H1[lane + MaxHalfLanes], t);
            return true;
        }

        /// <summary>Направление трассы в точке s, в радианах.</summary>
        public float HeadingAt(float s)
        {
            Segment seg = SegmentAt(s);
            return seg.Theta0 + seg.Curvature * (s - seg.S0);
        }

        public Quaternion TrackRotation(float s) => Quaternion.Euler(0f, HeadingAt(s) * Mathf.Rad2Deg, 0f);

        /// <summary>Переводит координаты трассы (x вбок, y высота, z путь) в мировые.</summary>
        public Vector3 TrackToWorld(Vector3 track)
        {
            Segment seg = SegmentAt(track.z);
            Vector2 center = CenterLine(seg, track.z - seg.S0, out float theta);
            var right = new Vector2(Mathf.Cos(theta), -Mathf.Sin(theta));
            return new Vector3(center.x + right.x * track.x, track.y, center.y + right.y * track.x);
        }

        private static Vector2 CenterLine(Segment seg, float d, out float theta)
        {
            theta = seg.Theta0 + seg.Curvature * d;
            if (Mathf.Abs(seg.Curvature) < 1e-5f)
            {
                return seg.P0 + d * new Vector2(Mathf.Sin(seg.Theta0), Mathf.Cos(seg.Theta0));
            }

            float k = seg.Curvature;
            return seg.P0 + new Vector2(
                (Mathf.Cos(seg.Theta0) - Mathf.Cos(theta)) / k,
                (Mathf.Sin(theta) - Mathf.Sin(seg.Theta0)) / k);
        }

        // ---------- Генерация ----------

        private void SpawnSegment()
        {
            int index = segments.Count;
            Segment prev = index > 0 ? segments[index - 1] : null;
            var seg = new Segment
            {
                Index = index,
                S0 = index * SegmentLength,
                Location = LocationAt(index * SegmentLength + SegmentLength / 2f),
            };

            if (prev != null)
            {
                seg.P0 = CenterLine(prev, SegmentLength, out float endTheta);
                seg.Theta0 = endTheta;
            }

            bool safe = index < SafeSegments;
            seg.Curvature = safe ? 0f : ChooseCurvature(seg.Theta0, seg.Location);

            // Ширину текущего куска выбрали на прошлом шаге, а сейчас выбираем следующую,
            // чтобы заранее поставить стенки в конце полос, которые закончатся.
            seg.HalfLanes = nextHalfLanes;
            if (!safe && Random.value < seg.Location.WidthChangeChance)
            {
                nextHalfLanes = Mathf.Clamp(seg.HalfLanes + (Random.value < 0.5f ? -1 : 1), MinHalfLanes, MaxHalfLanes);
            }

            for (int lane = -seg.HalfLanes; lane <= seg.HalfLanes; lane++)
            {
                int i = lane + MaxHalfLanes;
                seg.Ending[i] = Mathf.Abs(lane) > nextHalfLanes;

                float start = StartHeight(prev, lane);
                Profile profile = safe || seg.Ending[i] ? Profile.Flat : ChooseProfile(start, seg.Location);
                seg.H0[i] = seg.H1[i] = start;
                switch (profile)
                {
                    case Profile.Up:
                        seg.H1[i] = Mathf.Min(MaxHeight, start + Random.Range(SlopeRise.x, SlopeRise.y));
                        break;
                    case Profile.Down:
                        seg.H1[i] = Mathf.Max(0f, start - Random.Range(SlopeRise.x, SlopeRise.y));
                        break;
                    case Profile.Drop:
                        seg.H0[i] = seg.H1[i] = Mathf.Max(0f, start - Random.Range(DropDepth.x, DropDepth.y));
                        break;
                }
            }

            segments.Add(seg);

            seg.Root = new GameObject("Segment " + index + " (" + seg.Location.DisplayName + ")");
            seg.Root.transform.SetParent(transform, false);

            BuildGround(seg);
            SpawnDecor(seg);
            if (!safe)
            {
                SpawnContent(seg);
            }

            alive.Enqueue(seg);
        }

        /// <summary>Полоса продолжает высоту из прошлого куска; новая полоса начинается вровень с соседней.</summary>
        private static float StartHeight(Segment prev, int lane)
        {
            if (prev == null) return 0f;
            int source = lane;
            while (!prev.Has(source) && source != 0)
            {
                source -= (int)Mathf.Sign(source);
            }
            return prev.H1[source + MaxHalfLanes];
        }

        private float ChooseCurvature(float theta, LocationPreset location)
        {
            float maxHeading = MaxHeadingDegrees * Mathf.Deg2Rad;
            float sign;
            if (theta > maxHeading) sign = -1f;
            else if (theta < -maxHeading) sign = 1f;
            else if (Random.value < location.TurnChance) sign = Random.value < 0.5f ? -1f : 1f;
            else return 0f;

            return sign / Random.Range(TurnRadius.x, TurnRadius.y);
        }

        private Profile ChooseProfile(float startHeight, LocationPreset location)
        {
            if (Random.value >= location.VerticalChance * LaneVerticalFactor)
            {
                return Profile.Flat;
            }

            var options = new List<Profile>();
            if (startHeight + SlopeRise.x <= MaxHeight) options.Add(Profile.Up);
            if (startHeight - SlopeRise.x >= 0f) options.Add(Profile.Down);
            if (startHeight - DropDepth.x >= 0f) options.Add(Profile.Drop);
            // Подъёмы чаще, чтобы трасса не застревала внизу.
            if (startHeight < MaxHeight / 2f) options.Add(Profile.Up);

            return options.Count == 0 ? Profile.Flat : options[Random.Range(0, options.Count)];
        }

        // ---------- Дорога ----------

        /// <summary>
        /// Дорога собирается из кусочков: на прямой — один кусочек, на повороте — много коротких,
        /// каждый развёрнут по направлению трассы. Каждая полоса — свой столбик до земли.
        /// </summary>
        private void BuildGround(Segment seg)
        {
            LocationPreset location = seg.Location;
            bool curved = Mathf.Abs(seg.Curvature) > 1e-5f;
            int pieces = curved ? Mathf.Max(1, Mathf.RoundToInt(SegmentLength / CurvePieceLength)) : 1;
            float pieceLength = SegmentLength / pieces;

            float roadHalf = RoadWidthFor(seg.HalfLanes) / 2f;
            float fullWidth = roadHalf * 2f + SideTerrainWidth * 2f;
            float terrainTop = LowestHeight(seg) - 0.3f;
            const float bottom = -3f;

            // Чтобы на повороте не было щелей по внешнему краю, кусочки слегка заходят друг на друга.
            float overlap = curved ? Mathf.Abs(seg.Curvature) * pieceLength * (fullWidth / 2f) + 0.05f : 0f;
            Color laneColorB = Color.Lerp(location.RoadColor, Color.white, 0.08f);

            for (int p = 0; p < pieces; p++)
            {
                float sMid = seg.S0 + (p + 0.5f) * pieceLength;
                var piece = new GameObject("Piece " + p).transform;
                piece.SetParent(seg.Root.transform, false);
                piece.SetPositionAndRotation(TrackToWorld(new Vector3(0f, 0f, sMid)), TrackRotation(sMid));

                float len = pieceLength + overlap;
                Shapes.Create(PrimitiveType.Cube, "Terrain", piece,
                    new Vector3(0f, (bottom + terrainTop) / 2f, 0f), new Vector3(fullWidth, terrainTop - bottom, len), location.FoundationColor);

                float t0 = (float)p / pieces;
                float t1 = (float)(p + 1) / pieces;
                for (int lane = -seg.HalfLanes; lane <= seg.HalfLanes; lane++)
                {
                    int i = lane + MaxHalfLanes;
                    float a = Mathf.Lerp(seg.H0[i], seg.H1[i], t0);
                    float b = Mathf.Lerp(seg.H0[i], seg.H1[i], t1);
                    float thickness = Mathf.Min(a, b) - terrainTop + Mathf.Abs(b - a) + 0.2f;
                    Color color = (lane & 1) == 0 ? location.RoadColor : laneColorB;
                    Shapes.CreateSlope("Lane " + lane, piece, LaneToX(lane), LaneWidth, -len / 2f, len, a, b, thickness, color);
                }

                // Разметка по краям дороги.
                foreach (float side in new[] { -1f, 1f })
                {
                    int edgeLane = (int)side * seg.HalfLanes;
                    int ei = edgeLane + MaxHalfLanes;
                    float a = Mathf.Lerp(seg.H0[ei], seg.H1[ei], t0);
                    float b = Mathf.Lerp(seg.H0[ei], seg.H1[ei], t1);
                    Shapes.CreateSlope("Edge", piece, side * (roadHalf - 0.1f), 0.15f, -len / 2f, len, a + 0.02f, b + 0.02f, 0.05f, location.LineColor);
                }
            }
        }

        private static float LowestHeight(Segment seg)
        {
            float low = float.MaxValue;
            for (int lane = -seg.HalfLanes; lane <= seg.HalfLanes; lane++)
            {
                int i = lane + MaxHalfLanes;
                low = Mathf.Min(low, Mathf.Min(seg.H0[i], seg.H1[i]));
            }
            return low;
        }

        // ---------- Окружение ----------

        private void SpawnDecor(Segment seg)
        {
            LocationPreset location = seg.Location;
            if (location.DecorColors == null || location.DecorColors.Length == 0) return;

            float roadHalf = RoadWidthFor(seg.HalfLanes) / 2f;
            float y = LowestHeight(seg) - 0.3f;

            for (int side = -1; side <= 1; side += 2)
            {
                for (int i = 0; i < location.DecorPerSide; i++)
                {
                    float s = seg.S0 + Random.Range(1f, SegmentLength - 1f);
                    float x = side * (roadHalf + Random.Range(2f, SideTerrainWidth - 2f));
                    var item = new GameObject("Decor").transform;
                    item.SetParent(seg.Root.transform, false);
                    item.SetPositionAndRotation(TrackToWorld(new Vector3(x, y, s)), TrackRotation(s));
                    Color color = location.DecorColors[Random.Range(0, location.DecorColors.Length)];
                    SpawnDecorItem(location.Decor, item, side, color);
                }
            }
        }

        private static void SpawnDecorItem(DecorStyle style, Transform parent, int side, Color color)
        {
            switch (style)
            {
                case DecorStyle.Buildings:
                {
                    float h = Random.Range(4f, 14f);
                    float w = Random.Range(2.5f, 5f);
                    Shapes.Create(PrimitiveType.Cube, "Building", parent,
                        new Vector3(0f, h / 2f, 0f), new Vector3(w, h, Random.Range(3f, 6f)), color);
                    break;
                }

                case DecorStyle.Trees:
                {
                    float trunk = Random.Range(1.5f, 3f);
                    float crown = Random.Range(2f, 3.5f);
                    Shapes.Create(PrimitiveType.Cylinder, "Trunk", parent,
                        new Vector3(0f, trunk / 2f, 0f), new Vector3(0.35f, trunk / 2f, 0.35f), new Color(0.4f, 0.28f, 0.18f));
                    Shapes.Create(PrimitiveType.Sphere, "Crown", parent,
                        new Vector3(0f, trunk + crown * 0.4f, 0f), Vector3.one * crown, color);
                    break;
                }

                case DecorStyle.Containers:
                {
                    int stack = Random.Range(1, 4);
                    for (int i = 0; i < stack; i++)
                    {
                        Shapes.Create(PrimitiveType.Cube, "Container", parent,
                            new Vector3(0f, 1.3f * i + 0.65f, 0f), new Vector3(2.4f, 1.3f, 6f),
                            Color.Lerp(color, Color.white, i * 0.12f));
                    }
                    if (Random.value < 0.15f)
                    {
                        var crane = new Color(0.95f, 0.75f, 0.1f);
                        Shapes.Create(PrimitiveType.Cube, "CraneMast", parent,
                            new Vector3(0f, 7f, 0f), new Vector3(0.6f, 14f, 0.6f), crane);
                        Shapes.Create(PrimitiveType.Cube, "CraneArm", parent,
                            new Vector3(-side * 4f, 13.5f, 0f), new Vector3(9f, 0.5f, 0.5f), crane);
                    }
                    break;
                }

                case DecorStyle.NeonPillars:
                {
                    float h = Random.Range(3f, 10f);
                    Shapes.Create(PrimitiveType.Cube, "Tower", parent,
                        new Vector3(0f, h / 2f, 0f), new Vector3(2f, h, 2f), new Color(0.08f, 0.07f, 0.12f));
                    Shapes.CreateGlowing(PrimitiveType.Cube, "NeonStrip", parent,
                        new Vector3(-side * 1.01f, h * 0.5f, 0f), new Vector3(0.05f, h * 0.9f, 0.25f), color);
                    Shapes.CreateGlowing(PrimitiveType.Cube, "NeonTop", parent,
                        new Vector3(0f, h + 0.1f, 0f), new Vector3(2.1f, 0.2f, 2.1f), color);
                    break;
                }
            }
        }

        // ---------- Препятствия и платформы ----------

        private void SpawnContent(Segment seg)
        {
            Transform parent = seg.Root.transform;
            LocationPreset location = seg.Location;
            int count = seg.HalfLanes * 2 + 1;
            var reserved = new bool[count];

            // Стенки в конце полос, которые заканчиваются.
            for (int lane = -seg.HalfLanes; lane <= seg.HalfLanes; lane++)
            {
                if (!seg.Ending[lane + MaxHalfLanes]) continue;
                reserved[lane + seg.HalfLanes] = true;
                float h = seg.H1[lane + MaxHalfLanes];
                Obstacle.Spawn(ObstacleKind.LaneEnd, parent, new Vector3(LaneToX(lane), h, seg.S0 + SegmentLength - 0.6f), 0f);
            }

            // Платформы — только на прямых и на ровных полосах (длинная модель на дуге уходила бы от трассы).
            bool straight = Mathf.Abs(seg.Curvature) < 1e-5f;
            if (straight && Random.value < location.PlatformChance)
            {
                int tries = Random.Range(1, 3);
                for (int n = 0; n < tries; n++)
                {
                    int lane = Random.Range(-seg.HalfLanes, seg.HalfLanes + 1);
                    if (reserved[lane + seg.HalfLanes] || !seg.IsFlat(lane)) continue;
                    reserved[lane + seg.HalfLanes] = true;

                    float platformHeight = Random.Range(1.6f, 3f);
                    float wedgeLength = platformHeight * 3.2f;
                    float topLength = Mathf.Min(Random.Range(6f, 10f), SegmentLength - 2f - wedgeLength);
                    float h = seg.H0[lane + MaxHalfLanes];
                    Obstacle.SpawnPlatform(parent, new Vector3(LaneToX(lane), h, seg.S0 + 1f), platformHeight, wedgeLength, topLength);
                }
            }

            SpawnObstacleRow(seg, SegmentLength * 0.25f, reserved);
            SpawnObstacleRow(seg, SegmentLength * 0.75f, reserved);
        }

        /// <summary>
        /// Ряд препятствий поперёк трассы, только на ровных полосах. Хотя бы одна полоса остаётся без высокого блока.
        /// Если все полосы ровные и на одной высоте, иногда ставится перекладина во всю ширину.
        /// </summary>
        private void SpawnObstacleRow(Segment seg, float dz, bool[] reserved)
        {
            Transform parent = seg.Root.transform;
            float density = seg.Location.ObstacleDensity;
            float s = seg.S0 + dz;
            int count = seg.HalfLanes * 2 + 1;

            if (System.Array.IndexOf(reserved, true) < 0 && AllLanesLevel(seg) && Random.value < 0.1f * density)
            {
                float width = RoadWidthFor(seg.HalfLanes) + 0.6f;
                Obstacle.Spawn(ObstacleKind.WideBar, parent, new Vector3(0f, seg.H0[MaxHalfLanes], s), width);
                return;
            }

            float obstacleChance = Mathf.Clamp(0.45f * density, 0.15f, 0.8f);
            var kinds = new ObstacleKind?[count];
            int highCount = 0;

            for (int lane = -seg.HalfLanes; lane <= seg.HalfLanes; lane++)
            {
                int r = lane + seg.HalfLanes;
                if (reserved[r] || !seg.IsFlat(lane) || Random.value > obstacleChance) continue;

                float roll = Random.value;
                if (roll < 0.38f) kinds[r] = ObstacleKind.Low;
                else if (roll < 0.6f) { kinds[r] = ObstacleKind.High; highCount++; }
                else if (roll < 0.8f) kinds[r] = ObstacleKind.Bar;
                else kinds[r] = ObstacleKind.Ramp;
            }

            if (highCount >= count - 1)
            {
                for (int r = 0; r < count; r++)
                {
                    if (kinds[r] == ObstacleKind.High) { kinds[r] = null; break; }
                }
            }

            for (int lane = -seg.HalfLanes; lane <= seg.HalfLanes; lane++)
            {
                ObstacleKind? kind = kinds[lane + seg.HalfLanes];
                if (kind.HasValue)
                {
                    Obstacle.Spawn(kind.Value, parent, new Vector3(LaneToX(lane), seg.H0[lane + MaxHalfLanes], s), 0f);
                }
            }
        }

        private static bool AllLanesLevel(Segment seg)
        {
            float h = seg.H0[MaxHalfLanes];
            for (int lane = -seg.HalfLanes; lane <= seg.HalfLanes; lane++)
            {
                int i = lane + MaxHalfLanes;
                if (!Mathf.Approximately(seg.H0[i], h) || !Mathf.Approximately(seg.H1[i], h)) return false;
            }
            return true;
        }
    }
}
