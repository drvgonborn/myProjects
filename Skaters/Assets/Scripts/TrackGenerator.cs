using System.Collections.Generic;
using UnityEngine;

namespace Skaters
{
    /// <summary>
    /// Бесконечная трасса: добавляет куски впереди скейтера и удаляет те, что остались позади.
    ///
    /// У трассы есть рельеф: ровные куски, подъёмы, спуски и обрывы (с них скейтер улетает в воздух).
    /// На ровных кусках стоят препятствия и верхние платформы с заездами.
    /// Окружение берётся из заготовок локаций (LocationPreset), которые сменяются каждые LocationLength метров.
    /// </summary>
    public class TrackGenerator : MonoBehaviour
    {
        public const int LaneCount = 5;
        public const float LaneWidth = 2.5f;
        public const float SideTerrainWidth = 12f;
        public static float RoadWidth => LaneCount * LaneWidth + 1f;
        public static float RoadHalfWidth => RoadWidth / 2f;

        /// <summary>Текущая трасса: нужна скейтеру, чтобы знать высоту дороги.</summary>
        public static TrackGenerator Current { get; private set; }

        public Transform Player;
        public float SegmentLength = 20f;
        public int SegmentsAhead = 12;
        public int SafeSegments = 2;
        public float RemoveBehindDistance = 40f;

        [Header("Рельеф")]
        public float MaxHeight = 10f;
        public Vector2 SlopeRise = new Vector2(2f, 4f);
        public Vector2 DropDepth = new Vector2(2f, 3.5f);

        [Header("Локации")]
        [Tooltip("Через сколько метров меняется локация.")]
        public float LocationLength = 400f;
        [Tooltip("Свои заготовки локаций. Если пусто — встроенные: город, парк, порт, неоновая ночь.")]
        public List<LocationPreset> Locations = new List<LocationPreset>();

        private enum Profile { Flat, Up, Down, Drop }

        private readonly Queue<GameObject> segments = new Queue<GameObject>();
        /// <summary>Высота дороги в начале и в конце каждого куска, по индексу куска.</summary>
        private readonly List<Vector2> heights = new List<Vector2>();
        private int nextIndex;

        public static float LaneToX(int lane) => (lane - (LaneCount - 1) / 2) * LaneWidth;

        private void Awake()
        {
            Current = this;
            if (Locations == null || Locations.Count == 0)
            {
                Locations = LocationPreset.CreateDefaults();
            }
        }

        private void OnDestroy()
        {
            if (Current == this) Current = null;
        }

        private void Start()
        {
            for (int i = 0; i < SegmentsAhead; i++)
            {
                SpawnSegment();
            }
        }

        private void Update()
        {
            if (Player == null)
            {
                return;
            }

            float playerZ = Player.position.z;
            while (nextIndex * SegmentLength < playerZ + SegmentsAhead * SegmentLength)
            {
                SpawnSegment();
            }

            while (segments.Count > 0)
            {
                GameObject oldest = segments.Peek();
                if (oldest.transform.position.z + SegmentLength > playerZ - RemoveBehindDistance)
                {
                    break;
                }

                Destroy(segments.Dequeue());
            }
        }

        // ---------- Локации ----------

        public int LocationIndexAt(float z) =>
            Mathf.Max(0, Mathf.FloorToInt(z / LocationLength)) % Locations.Count;

        public LocationPreset LocationAt(float z) => Locations[LocationIndexAt(z)];

        // ---------- Рельеф ----------

        /// <summary>Высота дороги в точке z (без препятствий).</summary>
        public float GroundHeight(float z)
        {
            if (heights.Count == 0) return 0f;

            int index = Mathf.FloorToInt(z / SegmentLength);
            if (index < 0) return heights[0].x;
            if (index >= heights.Count) return heights[heights.Count - 1].y;

            float t = (z - index * SegmentLength) / SegmentLength;
            return Mathf.Lerp(heights[index].x, heights[index].y, t);
        }

        private Profile ChooseProfile(float startHeight, LocationPreset location)
        {
            if (nextIndex < SafeSegments || Random.value >= location.VerticalChance)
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

        // ---------- Куски трассы ----------

        private void SpawnSegment()
        {
            float zStart = nextIndex * SegmentLength;
            LocationPreset location = LocationAt(zStart + SegmentLength / 2f);
            float previousEnd = heights.Count > 0 ? heights[heights.Count - 1].y : 0f;

            Profile profile = ChooseProfile(previousEnd, location);
            float h0 = previousEnd;
            float h1 = previousEnd;
            switch (profile)
            {
                case Profile.Up:
                    h1 = Mathf.Min(MaxHeight, h0 + Random.Range(SlopeRise.x, SlopeRise.y));
                    break;
                case Profile.Down:
                    h1 = Mathf.Max(0f, h0 - Random.Range(SlopeRise.x, SlopeRise.y));
                    break;
                case Profile.Drop:
                    h0 = h1 = Mathf.Max(0f, previousEnd - Random.Range(DropDepth.x, DropDepth.y));
                    break;
            }
            heights.Add(new Vector2(h0, h1));

            var segment = new GameObject("Segment " + nextIndex + " (" + location.DisplayName + ")");
            segment.transform.SetParent(transform, false);
            segment.transform.localPosition = new Vector3(0f, 0f, zStart);

            BuildGround(segment.transform, h0, h1, location);
            SpawnDecor(segment.transform, h0, h1, location);

            bool flat = Mathf.Approximately(h0, h1);
            if (flat && nextIndex >= SafeSegments)
            {
                SpawnContent(segment.transform, h0, location);
            }

            segments.Enqueue(segment);
            nextIndex++;
        }

        private void BuildGround(Transform segment, float h0, float h1, LocationPreset location)
        {
            float L = SegmentLength;
            float fullWidth = RoadWidth + SideTerrainWidth * 2f;
            float low = Mathf.Min(h0, h1);

            // Основание: от «дна» мира до нижней точки куска.
            const float bottom = -2f;
            Shapes.Create(PrimitiveType.Cube, "Foundation", segment,
                new Vector3(0f, (bottom + low) / 2f - 0.05f, L / 2f), new Vector3(fullWidth, low - bottom, L), location.FoundationColor);

            if (Mathf.Approximately(h0, h1))
            {
                Shapes.Create(PrimitiveType.Cube, "Road", segment,
                    new Vector3(0f, h0 - 0.1f, L / 2f), new Vector3(RoadWidth, 0.2f, L), location.RoadColor);
                for (int lane = 0; lane < LaneCount - 1; lane++)
                {
                    float x = LaneToX(lane) + LaneWidth / 2f;
                    Shapes.Create(PrimitiveType.Cube, "Line", segment,
                        new Vector3(x, h0 + 0.01f, L / 2f), new Vector3(0.08f, 0.02f, L * 0.9f), location.LineColor);
                }
                return;
            }

            // Наклон: склон по бокам, дорога сверху, разметка по наклону.
            // Толщина склона равна перепаду высот, чтобы под ним не было дыры до основания.
            Shapes.CreateSlope("SideSlope", segment, 0f, fullWidth, 0f, L, h0 - 0.05f, h1 - 0.05f,
                Mathf.Abs(h1 - h0) + 0.5f, location.FoundationColor);
            Shapes.CreateSlope("Road", segment, 0f, RoadWidth, 0f, L, h0, h1, 0.2f, location.RoadColor);
            for (int lane = 0; lane < LaneCount - 1; lane++)
            {
                float x = LaneToX(lane) + LaneWidth / 2f;
                Shapes.CreateSlope("Line", segment, x, 0.08f, L * 0.05f, L * 0.9f,
                    Mathf.Lerp(h0, h1, 0.05f) + 0.02f, Mathf.Lerp(h0, h1, 0.95f) + 0.02f, 0.02f, location.LineColor);
            }
        }

        // ---------- Окружение ----------

        private void SpawnDecor(Transform segment, float h0, float h1, LocationPreset location)
        {
            if (location.DecorColors == null || location.DecorColors.Length == 0) return;

            for (int side = -1; side <= 1; side += 2)
            {
                for (int i = 0; i < location.DecorPerSide; i++)
                {
                    float z = Random.Range(1f, SegmentLength - 1f);
                    float x = side * (RoadHalfWidth + Random.Range(2f, SideTerrainWidth - 2f));
                    float y = Mathf.Lerp(h0, h1, z / SegmentLength);
                    Color color = location.DecorColors[Random.Range(0, location.DecorColors.Length)];
                    SpawnDecorItem(location.Decor, segment, new Vector3(x, y, z), color);
                }
            }
        }

        private static void SpawnDecorItem(DecorStyle style, Transform parent, Vector3 basePos, Color color)
        {
            switch (style)
            {
                case DecorStyle.Buildings:
                {
                    float h = Random.Range(4f, 14f);
                    float w = Random.Range(2.5f, 5f);
                    Shapes.Create(PrimitiveType.Cube, "Building", parent,
                        basePos + new Vector3(0f, h / 2f, 0f), new Vector3(w, h, Random.Range(3f, 6f)), color);
                    break;
                }

                case DecorStyle.Trees:
                {
                    float trunk = Random.Range(1.5f, 3f);
                    float crown = Random.Range(2f, 3.5f);
                    Shapes.Create(PrimitiveType.Cylinder, "Trunk", parent,
                        basePos + new Vector3(0f, trunk / 2f, 0f), new Vector3(0.35f, trunk / 2f, 0.35f), new Color(0.4f, 0.28f, 0.18f));
                    Shapes.Create(PrimitiveType.Sphere, "Crown", parent,
                        basePos + new Vector3(0f, trunk + crown * 0.4f, 0f), Vector3.one * crown, color);
                    break;
                }

                case DecorStyle.Containers:
                {
                    int stack = Random.Range(1, 4);
                    for (int i = 0; i < stack; i++)
                    {
                        Shapes.Create(PrimitiveType.Cube, "Container", parent,
                            basePos + new Vector3(0f, 1.3f * i + 0.65f, 0f), new Vector3(2.4f, 1.3f, 6f),
                            Color.Lerp(color, Color.white, i * 0.12f));
                    }
                    if (Random.value < 0.15f)
                    {
                        Shapes.Create(PrimitiveType.Cube, "CraneMast", parent,
                            basePos + new Vector3(0f, 7f, 0f), new Vector3(0.6f, 14f, 0.6f), new Color(0.95f, 0.75f, 0.1f));
                        Shapes.Create(PrimitiveType.Cube, "CraneArm", parent,
                            basePos + new Vector3(-Mathf.Sign(basePos.x) * 4f, 13.5f, 0f), new Vector3(9f, 0.5f, 0.5f), new Color(0.95f, 0.75f, 0.1f));
                    }
                    break;
                }

                case DecorStyle.NeonPillars:
                {
                    float h = Random.Range(3f, 10f);
                    Shapes.Create(PrimitiveType.Cube, "Tower", parent,
                        basePos + new Vector3(0f, h / 2f, 0f), new Vector3(2f, h, 2f), new Color(0.08f, 0.07f, 0.12f));
                    Shapes.CreateGlowing(PrimitiveType.Cube, "NeonStrip", parent,
                        basePos + new Vector3(0f, h * 0.5f, -1.01f), new Vector3(0.25f, h * 0.9f, 0.05f), color);
                    Shapes.CreateGlowing(PrimitiveType.Cube, "NeonTop", parent,
                        basePos + new Vector3(0f, h + 0.1f, 0f), new Vector3(2.1f, 0.2f, 2.1f), color);
                    break;
                }
            }
        }

        // ---------- Препятствия и платформы ----------

        private void SpawnContent(Transform segment, float height, LocationPreset location)
        {
            var reserved = new bool[LaneCount];

            if (Random.value < location.PlatformChance)
            {
                int count = Random.Range(1, 3);
                for (int i = 0; i < count; i++)
                {
                    int lane = Random.Range(0, LaneCount);
                    if (reserved[lane]) continue;
                    reserved[lane] = true;
                    SpawnPlatform(segment, lane, height);
                }
            }

            SpawnObstacleRow(segment, SegmentLength * 0.25f, height, location.ObstacleDensity, reserved);
            SpawnObstacleRow(segment, SegmentLength * 0.75f, height, location.ObstacleDensity, reserved);
        }

        private void SpawnPlatform(Transform segment, int lane, float height)
        {
            float platformHeight = Random.Range(1.6f, 3f);
            float wedgeLength = platformHeight * 3.2f;
            float topLength = Mathf.Min(Random.Range(6f, 10f), SegmentLength - 2f - wedgeLength);
            Obstacle.SpawnPlatform(segment, new Vector3(LaneToX(lane), height, 1f), platformHeight, wedgeLength, topLength);
        }

        /// <summary>
        /// Ряд препятствий поперёк трассы. Хотя бы одна полоса всегда остаётся без высокого блока.
        /// Иногда вместо ряда ставится перекладина во всю ширину: под ней нужно присесть.
        /// Полосы с платформами пропускаются.
        /// </summary>
        private static void SpawnObstacleRow(Transform segment, float z, float height, float density, bool[] reserved)
        {
            bool anyReserved = System.Array.IndexOf(reserved, true) >= 0;
            if (!anyReserved && Random.value < 0.1f * density)
            {
                Obstacle.Spawn(ObstacleKind.WideBar, segment, new Vector3(0f, height, z), RoadWidth);
                return;
            }

            float obstacleChance = Mathf.Clamp(0.5f * density, 0.15f, 0.85f);
            var kinds = new ObstacleKind?[LaneCount];
            int highCount = 0;

            for (int lane = 0; lane < LaneCount; lane++)
            {
                if (reserved[lane] || Random.value > obstacleChance) continue;

                float roll = Random.value;
                if (roll < 0.38f) kinds[lane] = ObstacleKind.Low;
                else if (roll < 0.62f) { kinds[lane] = ObstacleKind.High; highCount++; }
                else if (roll < 0.8f) kinds[lane] = ObstacleKind.Bar;
                else kinds[lane] = ObstacleKind.Ramp;
            }

            if (highCount >= LaneCount - 1)
            {
                for (int lane = 0; lane < LaneCount; lane++)
                {
                    if (kinds[lane] == ObstacleKind.High) { kinds[lane] = null; break; }
                }
            }

            for (int lane = 0; lane < LaneCount; lane++)
            {
                if (kinds[lane].HasValue)
                {
                    Obstacle.Spawn(kinds[lane].Value, segment, new Vector3(LaneToX(lane), height, z), RoadWidth);
                }
            }
        }
    }
}
