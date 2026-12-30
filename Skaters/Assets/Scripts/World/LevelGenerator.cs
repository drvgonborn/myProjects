using System.Collections.Generic;
using UnityEngine;

namespace Skaters
{
    /// <summary>
    /// Бесконечный уровень из чередующихся кусков:
    /// - зона — широкая площадка локации со своей планировкой (см. ZoneBuilder);
    /// - переход — дорога между зонами: поворачивает влево или вправо, меняет ширину и высоту.
    ///   Иногда вместо дороги — пропасть, обрыв вниз или взлёт вверх (см. GapBuilder).
    ///
    /// Так путь поворачивает, пространство расширяется и сужается, а уровни бывают на разной высоте
    /// (переходы поднимают и опускают трассу, внутри зон есть террасы, лестницы и рампы).
    /// Все поверхности — настоящие коллайдеры Unity, по ним ездит физический скейт.
    /// Локации (LocationPreset) сменяются каждые LocationLength метров пройденного пути.
    /// </summary>
    public class LevelGenerator : MonoBehaviour
    {
        public static LevelGenerator Current { get; private set; }

        public float BuildAhead = 320f;
        public float RemoveBehind = 60f;
        [Tooltip("Наибольшая высота трассы. Это же и наибольший перепад обрывов и взлётов.")]
        public float MaxHeight = 50f;
        public float MaxSlope = 0.15f;
        [Tooltip("Дальше этого угла (в градусах) от исходного направления путь поворачивает обратно.")]
        public float MaxYaw = 50f;

        [Header("Локации")]
        public float LocationLength = 450f;
        public List<LocationPreset> Locations = new List<LocationPreset>();

        /// <summary>Уровень воды (дна) далеко под трассой.</summary>
        public const float ValleyY = -14f;

        /// <summary>Кусок уровня в координатах мира.</summary>
        private class Piece
        {
            public bool IsZone;
            public float S0;
            public float Length;
            public Vector3 Entry;
            public float EntryYaw;
            public float Width0;
            public float Width1;
            public float Height0;
            public float Height1;
            /// <summary>0 — прямо, 1 — вправо, -1 — влево.</summary>
            public float Turn;
            public float Radius;
            public LocationPreset Location;
            public GameObject Root;
            public GapKind Gap;
            public float ChasmWidth;

            public float End => S0 + Length;
        }

        private readonly List<Piece> pieces = new List<Piece>();
        private readonly Queue<Piece> alive = new Queue<Piece>();
        private int currentIndex;

        public float Progress { get; private set; }

        private void Awake()
        {
            Current = this;
            if (Locations == null || Locations.Count == 0)
            {
                Locations = LocationPreset.CreateDefaults();
            }

            AddStartZone();
            while (pieces[pieces.Count - 1].End < BuildAhead)
            {
                AddNext();
            }
        }

        private void OnDestroy()
        {
            if (Current == this) Current = null;
        }

        // ---------- Направления ----------

        private static Vector3 Forward(float yaw) => Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;

        private static Vector3 Right(float yaw) => Quaternion.Euler(0f, yaw, 0f) * Vector3.right;

        private static Vector3 ArcCenter(Piece p) => p.Entry + Right(p.EntryYaw) * (p.Turn * p.Radius);

        /// <summary>Точка осевой линии куска на расстоянии d от его начала (высота — пол).</summary>
        private static Vector3 PointAt(Piece p, float d, out float yaw)
        {
            float height = Mathf.Lerp(p.Height0, p.Height1, p.Length > 0f ? d / p.Length : 0f);
            Vector3 point;
            if (p.Turn == 0f)
            {
                yaw = p.EntryYaw;
                point = p.Entry + Forward(yaw) * d;
            }
            else
            {
                float angle = d / p.Radius * Mathf.Rad2Deg;
                yaw = p.EntryYaw + p.Turn * angle;
                point = ArcCenter(p) - Right(yaw) * (p.Turn * p.Radius);
            }

            point.y = height;
            return point;
        }

        private static float WidthAt(Piece p, float d) => Mathf.Lerp(p.Width0, p.Width1, p.Length > 0f ? d / p.Length : 0f);

        /// <summary>Расстояние вдоль куска до проекции точки (может выйти за 0..Length).</summary>
        private static float DistanceAlong(Piece p, Vector3 position)
        {
            if (p.Turn == 0f)
            {
                return Vector3.Dot(Flat(position - p.Entry), Forward(p.EntryYaw));
            }

            Vector3 center = ArcCenter(p);
            float angle = Vector3.SignedAngle(Flat(p.Entry - center), Flat(position - center), Vector3.up) * p.Turn;
            return angle * Mathf.Deg2Rad * p.Radius;
        }

        private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        // ---------- Запросы для скейтера, камеры и счёта ----------

        /// <summary>Обновляет пройденный путь по положению скейтера и достраивает уровень.</summary>
        public void Track(Vector3 position)
        {
            for (int guard = 0; guard < 4; guard++)
            {
                Piece p = pieces[currentIndex];
                float d = DistanceAlong(p, position);
                if (d > p.Length && currentIndex < pieces.Count - 1) currentIndex++;
                else if (d < 0f && currentIndex > 0 && pieces[currentIndex - 1].Root != null) currentIndex--;
                else break;
            }

            Piece cur = pieces[currentIndex];
            Progress = cur.S0 + Mathf.Clamp(DistanceAlong(cur, position), 0f, cur.Length);

            while (pieces[pieces.Count - 1].End < Progress + BuildAhead)
            {
                AddNext();
            }

            while (alive.Count > 0 && alive.Peek().End < Progress - RemoveBehind)
            {
                Destroy(alive.Dequeue().Root);
            }
        }

        /// <summary>Направление пути «вперёд» рядом со скейтером.</summary>
        public Vector3 PathForward(Vector3 position)
        {
            Piece p = pieces[currentIndex];
            PointAt(p, Mathf.Clamp(DistanceAlong(p, position), 0f, p.Length), out float yaw);
            return Forward(yaw);
        }

        public int LocationIndexAt(float s) => Mathf.Max(0, Mathf.FloorToInt(s / LocationLength)) % Locations.Count;

        public LocationPreset LocationAt(float s) => Locations[LocationIndexAt(s)];

        /// <summary>
        /// Скейтер провалился: улетел ниже трассы, и приземлиться уже некуда. У обрыва вниз
        /// отсчёт идёт от нижнего участка, иначе прыжок с него считался бы падением.
        /// </summary>
        public bool IsLost(Vector3 position)
        {
            Piece p = pieces[currentIndex];
            float floor = Mathf.Min(p.Height0, p.Height1);
            // Рядом с краем куска учитываем и следующий: после обрыва он ниже.
            if (currentIndex + 1 < pieces.Count) floor = Mathf.Min(floor, Mathf.Min(pieces[currentIndex + 1].Height0, pieces[currentIndex + 1].Height1));
            return position.y < floor - 6f;
        }

        /// <summary>Мини-рамп в начале уровня: на нём проходит заставка.</summary>
        public ZoneBuilder.MiniRamp StartRamp { get; private set; }

        /// <summary>Откуда начинается заезд без заставки: на дороге сразу за мини-рампом.</summary>
        public Vector3 StartPosition => pieces[0].Entry + Forward(0f) * StartDistance;
        public float StartDistance => StartRamp.EndZ + 7f;

        // ---------- Генерация ----------

        private void AddStartZone()
        {
            var zone = new Piece
            {
                IsZone = true,
                S0 = 0f,
                Length = 75f,
                Entry = Vector3.zero,
                EntryYaw = 0f,
                Width0 = 18f,
                Width1 = 18f,
                Location = LocationAt(0f),
            };
            pieces.Add(zone);
            BuildZone(zone, true);
        }

        private void AddNext()
        {
            Piece last = pieces[pieces.Count - 1];
            Vector3 exit = PointAt(last, last.Length, out float exitYaw);

            if (last.IsZone)
            {
                // Первые переходы спокойные, дальше всё чаще пропасти.
                LocationPreset next = LocationAt(last.End + 30f);
                if (pieces.Count > 2 && Random.value < next.GapChance) AddGap(last, next, exit, exitYaw);
                else AddConnector(last, exit, exitYaw);
            }
            else
            {
                LocationPreset location = LocationAt(last.End + 30f);
                var zone = new Piece
                {
                    IsZone = true,
                    S0 = last.End,
                    Length = Random.Range(location.ZoneLength.x, location.ZoneLength.y),
                    Entry = exit,
                    EntryYaw = exitYaw,
                    Width0 = last.Width1,
                    Width1 = last.Width1,
                    Height0 = last.Height1,
                    Height1 = last.Height1,
                    Location = location,
                };
                pieces.Add(zone);
                BuildZone(zone, false);
            }
        }

        private void AddGap(Piece zone, LocationPreset next, Vector3 exit, float exitYaw)
        {
            float height = zone.Height1;
            GapKind kind;
            float roll = Random.value;
            if (height < 12f) kind = roll < 0.6f ? GapKind.Lift : GapKind.Chasm;
            else if (height > 38f) kind = roll < 0.65f ? GapKind.Drop : GapKind.Chasm;
            else kind = roll < 0.3f ? GapKind.Lift : roll < 0.65f ? GapKind.Drop : GapKind.Chasm;

            float rise = 0f;
            switch (kind)
            {
                case GapKind.Lift:
                    rise = Random.value < 0.3f ? MaxHeight : Random.Range(12f, 28f);
                    rise = Mathf.Min(rise, MaxHeight - height);
                    break;
                case GapKind.Drop:
                    rise = Random.value < 0.4f ? -MaxHeight : -Random.Range(12f, 30f);
                    rise = Mathf.Max(rise, -height);
                    break;
                case GapKind.Chasm:
                    rise = Mathf.Clamp(Random.Range(-2.5f, 2.5f), -height, MaxHeight - height);
                    break;
            }

            float width = Mathf.Max(18f, zone.Width1);
            float chasm = Random.Range(24f, 34f);
            var gap = new Piece
            {
                S0 = zone.End,
                Entry = exit,
                EntryYaw = exitYaw,
                Width0 = width,
                Width1 = width,
                Height0 = height,
                Height1 = height + rise,
                Location = next,
                Gap = kind,
                ChasmWidth = chasm,
                Length = GapBuilder.TotalLength(kind, rise, chasm),
            };
            pieces.Add(gap);

            GameObject root = NewRoot(gap, "Gap " + pieces.Count + " (" + kind + ")");
            root.transform.SetPositionAndRotation(exit, Quaternion.Euler(0f, exitYaw, 0f));
            GapBuilder.Build(root.transform, next, kind, width, rise, chasm, height);
        }

        private void AddConnector(Piece zone, Vector3 exit, float exitYaw)
        {
            LocationPreset next = LocationAt(zone.End + 30f);
            var c = new Piece
            {
                S0 = zone.End,
                Entry = exit,
                EntryYaw = exitYaw,
                Width0 = zone.Width1,
                Width1 = Mathf.Round(Random.Range(next.WidthRange.x, next.WidthRange.y)),
                Height0 = zone.Height1,
                Location = next,
            };

            if (exitYaw > MaxYaw) c.Turn = -1f;
            else if (exitYaw < -MaxYaw) c.Turn = 1f;
            else if (Random.value < next.TurnChance) c.Turn = Random.value < 0.5f ? -1f : 1f;

            if (c.Turn != 0f)
            {
                c.Radius = Random.Range(22f, 40f) + Mathf.Max(c.Width0, c.Width1) / 2f;
                c.Length = Random.Range(25f, 60f) * Mathf.Deg2Rad * c.Radius;
            }
            else
            {
                c.Length = Random.Range(14f, 26f);
            }

            c.Height1 = c.Height0;
            if (Random.value < next.HeightChangeChance)
            {
                float delta = Random.Range(1.5f, 3.5f) * (Random.value < 0.5f ? -1f : 1f);
                if (c.Height0 + delta < 0f || c.Height0 + delta > MaxHeight) delta = -delta;
                delta = Mathf.Clamp(delta, -MaxSlope * c.Length, MaxSlope * c.Length);
                c.Height1 = Mathf.Clamp(c.Height0 + delta, 0f, MaxHeight);
            }

            pieces.Add(c);
            BuildConnector(c);
        }

        private GameObject NewRoot(Piece p, string name)
        {
            var root = new GameObject(name);
            root.transform.SetParent(transform, false);
            p.Root = root;
            alive.Enqueue(p);
            return root;
        }

        // ---------- Постройка ----------

        private void BuildZone(Piece zone, bool isStart)
        {
            GameObject root = NewRoot(zone, "Zone " + pieces.Count + " (" + zone.Location.DisplayName + ")");
            root.transform.SetPositionAndRotation(zone.Entry, Quaternion.Euler(0f, zone.EntryYaw, 0f));

            LocationPreset loc = zone.Location;
            float w = zone.Width0;
            float L = zone.Length;

            BuildGround(root.transform, loc, w, 0f, L, 0f, zone.Height0, !isStart);

            if (isStart)
            {
                StartRamp = ZoneBuilder.BuildMiniRamp(root.transform, 2f);
                // Справа от рампа место для камеры заставки, поэтому окружение начинается дальше.
                ZoneBuilder.SpawnDecor(root.transform, loc, w, 36f, L);
                Booster.Spawn(root.transform, new Vector3(0f, 0f, 52f), 0f, 3f, 5f, loc.BoosterColor);
                return;
            }

            ZoneBuilder.Build(root.transform, loc, w, L);
        }

        /// <summary>
        /// Ровная площадка: пол, скала под ним до самой воды, стены и окружение по бокам.
        /// y — высота пола в координатах root, baseHeight — высота самого root над нулём.
        /// </summary>
        public static void BuildGround(Transform root, LocationPreset loc, float width, float z, float length, float y, float baseHeight, bool decor)
        {
            var holder = new GameObject("Ground").transform;
            holder.SetParent(root, false);
            holder.localPosition = new Vector3(0f, y, z);

            Shapes.Solid(PrimitiveType.Cube, "Floor", holder,
                new Vector3(0f, -0.5f, length / 2f), new Vector3(width + 2f, 1f, length + 0.2f), loc.GroundColor, SurfaceKind.Ground);
            Cliff(holder, width, length / 2f, length, baseHeight + y, loc);
            foreach (float side in new[] { -1f, 1f }) Wall(holder, loc, side, width, length / 2f, length + 0.2f);
            if (decor) ZoneBuilder.SpawnDecor(holder, loc, width, 0f, length);
        }

        /// <summary>Скала под площадкой: шире самой дороги, на ней стоят деревья и дома. Высота height — над нулём.</summary>
        private static void Cliff(Transform root, float width, float centerZ, float length, float height, LocationPreset loc)
        {
            float depth = height - ValleyY + 1f;
            Shapes.Create(PrimitiveType.Cube, "Cliff", root,
                new Vector3(0f, -0.15f - depth / 2f, centerZ), new Vector3(width + 24f, depth, length), loc.WallColor * 0.8f);
        }

        /// <summary>Стена по краю. Видимая часть может быть низкой, но коллайдер всегда высокий.</summary>
        private static void Wall(Transform root, LocationPreset loc, float side, float width, float centerZ, float length)
        {
            const float solid = 3.5f;
            float seen = Mathf.Max(0.2f, loc.VisibleWallHeight);
            GameObject wall = Shapes.Solid(PrimitiveType.Cube, "Wall", root,
                new Vector3(side * (width / 2f + 0.5f), seen / 2f, centerZ), new Vector3(1f, seen, length), loc.WallColor, SurfaceKind.Wall);
            if (seen >= solid) return;
            var box = wall.GetComponent<BoxCollider>();
            box.size = new Vector3(1f, solid / seen, 1f);
            box.center = new Vector3(0f, (solid - seen) / 2f / seen, 0f);
        }

        /// <summary>
        /// Переход собирается из коротких плит, каждая развёрнута и наклонена по пути.
        /// Плиты чуть длиннее шага и заходят друг на друга, чтобы на повороте не было щелей.
        /// </summary>
        private void BuildConnector(Piece c)
        {
            GameObject root = NewRoot(c, "Connector " + pieces.Count);
            LocationPreset loc = c.Location;
            int steps = Mathf.Max(1, Mathf.CeilToInt(c.Length / 2f));
            float step = c.Length / steps;
            float slope = (c.Height1 - c.Height0) / c.Length;
            float pitch = -Mathf.Atan(slope) * Mathf.Rad2Deg;

            for (int i = 0; i < steps; i++)
            {
                float d = (i + 0.5f) * step;
                Vector3 point = PointAt(c, d, out float yaw);
                float width = WidthAt(c, d);
                float overlap = c.Turn != 0f ? step * (width / 2f + 1.5f) / c.Radius + 0.1f : 0.05f;
                Quaternion rot = Quaternion.Euler(pitch, yaw, 0f);

                var slab = new GameObject("Slab").transform;
                slab.SetParent(root.transform, false);
                slab.SetPositionAndRotation(point, rot);

                Shapes.Solid(PrimitiveType.Cube, "Road", slab,
                    new Vector3(0f, -0.5f, 0f), new Vector3(width + 2f, 1f, step + overlap), loc.GroundColor, SurfaceKind.Ground);
                Shapes.Create(PrimitiveType.Cube, "Stripe", slab,
                    new Vector3(0f, 0.01f, 0f), new Vector3(0.2f, 0.02f, step * 0.5f), loc.AccentColor);
                Cliff(slab, width, 0f, step + overlap, point.y, loc);
                foreach (float side in new[] { -1f, 1f }) Wall(slab, loc, side, width, 0f, step + overlap);

                if (i % 4 == 2)
                {
                    ZoneBuilder.SpawnDecor(slab, loc, width, -step / 2f, step / 2f);
                }
            }

            if (c.Turn != 0f) BuildTurnBank(root.transform, c);
        }

        /// <summary>
        /// Наклонная стенка снаружи поворота: одна гладкая поверхность, которая плавно вырастает из дороги
        /// и плавно в неё возвращается. По ней поворачивают, не теряя скорости.
        /// </summary>
        private static void BuildTurnBank(Transform root, Piece c)
        {
            const float bankWidth = 5f;
            const float bankHeight = 2.4f;
            const int across = 7;
            int along = Mathf.CeilToInt(c.Length / 1f);
            float outer = -c.Turn;

            var grid = new Vector3[along + 1, across + 1];
            for (int i = 0; i <= along; i++)
            {
                float d = c.Length * i / along;
                Vector3 center = PointAt(c, d, out float yaw);
                Vector3 side = Right(yaw) * outer;
                float half = WidthAt(c, d) / 2f;
                float grow = Mathf.Sin(Mathf.PI * i / along);
                for (int k = 0; k <= across; k++)
                {
                    float u = k / (float)across;
                    grid[i, k] = center + side * (half - bankWidth * (1f - u)) + Vector3.up * (0.01f + bankHeight * grow * grow * u * u);
                }
            }
            RampBuilder.Surface(root, "TurnBank", grid, c.Location.RampColor);
        }
    }
}
