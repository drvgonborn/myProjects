using System.Collections.Generic;
using UnityEngine;

namespace Skaters
{
    /// <summary>
    /// Бесконечный уровень из чередующихся кусков:
    /// - зона — широкая площадка локации со своей планировкой (см. ZoneBuilder);
    /// - переход — дорога между зонами: поворачивает влево или вправо, меняет ширину и высоту.
    ///
    /// Так путь поворачивает, пространство расширяется и сужается, а уровни бывают на разной высоте
    /// (переходы поднимают и опускают трассу, внутри зон есть террасы, лестницы и рампы).
    /// Все поверхности — настоящие коллайдеры Unity, по ним ездит физический скейт.
    /// Локации (LocationPreset) сменяются каждые LocationLength метров пройденного пути.
    /// </summary>
    public class LevelGenerator : MonoBehaviour
    {
        public static LevelGenerator Current { get; private set; }

        public float BuildAhead = 260f;
        public float RemoveBehind = 60f;
        public float MaxHeight = 8f;
        public float MaxSlope = 0.15f;
        [Tooltip("Дальше этого угла (в градусах) от исходного направления путь поворачивает обратно.")]
        public float MaxYaw = 50f;
        public float WallHeight = 3.5f;

        [Header("Локации")]
        public float LocationLength = 450f;
        public List<LocationPreset> Locations = new List<LocationPreset>();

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

        public Vector3 StartPosition => pieces[0].Entry + Forward(0f) * 4f;

        // ---------- Генерация ----------

        private void AddStartZone()
        {
            var zone = new Piece
            {
                IsZone = true,
                S0 = 0f,
                Length = 40f,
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
                AddConnector(last, exit, exitYaw);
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

            Shapes.Solid(PrimitiveType.Cube, "Floor", root.transform,
                new Vector3(0f, -0.5f, L / 2f), new Vector3(w + 2f, 1f, L + 0.4f), loc.GroundColor, SurfaceKind.Ground);
            Underpin(root.transform, w + 2f, L, zone.Height0, loc);

            foreach (float side in new[] { -1f, 1f })
            {
                Shapes.Solid(PrimitiveType.Cube, "Wall", root.transform,
                    new Vector3(side * (w / 2f + 0.5f), WallHeight / 2f, L / 2f), new Vector3(1f, WallHeight, L + 0.4f), loc.WallColor, SurfaceKind.Wall);
            }

            ZoneBuilder.SpawnDecor(root.transform, loc, w, 0f, L);

            if (isStart)
            {
                Booster.Spawn(root.transform, new Vector3(0f, 0f, 22f), 0f, 3f, 5f, loc.BoosterColor);
                return;
            }

            ZoneBuilder.Build(root.transform, loc, w, L);
        }

        /// <summary>Опора под приподнятой площадкой, чтобы она не висела в воздухе.</summary>
        private static void Underpin(Transform root, float width, float length, float height, LocationPreset loc)
        {
            if (height <= 0.5f) return;
            float depth = height + 2f;
            Shapes.Create(PrimitiveType.Cube, "Pillar", root,
                new Vector3(0f, -1f - depth / 2f, length / 2f), new Vector3(width, depth, length), loc.WallColor * 0.7f);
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
                if (point.y > 0.5f)
                {
                    float depth = point.y + 2f;
                    Shapes.Create(PrimitiveType.Cube, "Pillar", slab,
                        new Vector3(0f, -1f - depth / 2f, 0f), new Vector3(width + 2f, depth, step + overlap), loc.WallColor * 0.7f);
                }

                foreach (float side in new[] { -1f, 1f })
                {
                    Shapes.Solid(PrimitiveType.Cube, "Wall", slab,
                        new Vector3(side * (width / 2f + 0.5f), WallHeight / 2f, 0f), new Vector3(1f, WallHeight, step + overlap), loc.WallColor, SurfaceKind.Wall);
                }

                if (i % 4 == 2)
                {
                    ZoneBuilder.SpawnDecor(slab, loc, width, -step / 2f, step / 2f);
                }
            }
        }
    }
}
