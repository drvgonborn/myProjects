using System.Collections.Generic;
using UnityEngine;

namespace Skaters
{
    /// <summary>
    /// Линия, по которой можно грайндить: перила, край бортика, копинг рампы, провод ЛЭП.
    /// Хранит точки верхней кромки в мировых координатах: две для прямой линии, больше — для изогнутой.
    /// Место на линии задаётся параметром t от 0 до 1 по её длине.
    /// </summary>
    public class GrindRail : MonoBehaviour
    {
        public static readonly List<GrindRail> All = new List<GrindRail>();

        /// <summary>Насколько далеко вбок и вверх линия «притягивает» доску. У проводов больше: в них сложнее попасть.</summary>
        public float CatchRadius = 0.5f;
        public float CatchAbove = 0.6f;
        public float CatchBelow = 0.15f;
        /// <summary>Провод ЛЭП: скейтера видно искрами, камера отходит дальше.</summary>
        public bool IsWire;

        private Vector3[] points = { Vector3.zero, Vector3.forward };
        private float[] distances = { 0f, 1f };
        private Bounds bounds;

        public float Length => distances[distances.Length - 1];

        private void SetPoints(IList<Vector3> source)
        {
            points = new Vector3[source.Count];
            distances = new float[source.Count];
            for (int i = 0; i < source.Count; i++)
            {
                points[i] = source[i];
                if (i > 0) distances[i] = distances[i - 1] + Vector3.Distance(points[i - 1], points[i]);
            }

            bounds = new Bounds(points[0], Vector3.zero);
            foreach (Vector3 p in points) bounds.Encapsulate(p);
        }

        /// <summary>Быстрая проверка: стоит ли вообще искать на этой линии ближайшую точку.</summary>
        public bool IsNear(Vector3 point) => bounds.SqrDistance(point) < 4f;

        private int SegmentAt(float t, out float local)
        {
            float d = Mathf.Clamp01(t) * Length;
            int i = 0;
            while (i < points.Length - 2 && distances[i + 1] < d) i++;
            float len = distances[i + 1] - distances[i];
            local = len > 1e-5f ? Mathf.Clamp01((d - distances[i]) / len) : 0f;
            return i;
        }

        public Vector3 PointAt(float t)
        {
            int i = SegmentAt(t, out float local);
            return Vector3.Lerp(points[i], points[i + 1], local);
        }

        /// <summary>Направление линии в точке t. На изгибах сглажено, чтобы доска не дёргалась на стыках.</summary>
        public Vector3 DirectionAt(float t)
        {
            int i = SegmentAt(t, out float local);
            Vector3 dir = Segment(i);
            if (local < 0.5f && i > 0) dir = Vector3.Slerp(Segment(i - 1), dir, 0.5f + local);
            else if (local > 0.5f && i < points.Length - 2) dir = Vector3.Slerp(dir, Segment(i + 1), local - 0.5f);
            return dir.normalized;
        }

        private Vector3 Segment(int i) => (points[i + 1] - points[i]).normalized;

        /// <summary>Параметр (0..1) ближайшей к point точки на линии.</summary>
        public float ClosestT(Vector3 point)
        {
            float best = float.MaxValue;
            float bestDistance = 0f;
            for (int i = 0; i < points.Length - 1; i++)
            {
                Vector3 ab = points[i + 1] - points[i];
                float len2 = ab.sqrMagnitude;
                if (len2 < 1e-6f) continue;
                float k = Mathf.Clamp01(Vector3.Dot(point - points[i], ab) / len2);
                float d2 = (point - (points[i] + ab * k)).sqrMagnitude;
                if (d2 >= best) continue;
                best = d2;
                bestDistance = Mathf.Lerp(distances[i], distances[i + 1], k);
            }
            return Length > 1e-5f ? bestDistance / Length : 0f;
        }

        // ---------- Постройка ----------

        /// <summary>
        /// Перила: тонкая труба на стойках, локальные точки from → to (верх трубы).
        /// postDepth — высота стоек: насколько пол ниже трубы (для перил над лестницей пол идёт вдоль неё).
        /// </summary>
        public static GrindRail SpawnRail(Transform parent, Vector3 localFrom, Vector3 localTo, Color color, float postDepth, bool glow = false)
        {
            return SpawnRail(parent, new[] { localFrom, localTo }, color, postDepth, glow);
        }

        /// <summary>Изогнутые перила через несколько точек.</summary>
        public static GrindRail SpawnRail(Transform parent, IList<Vector3> localPoints, Color color, float postDepth, bool glow = false)
        {
            var root = new GameObject("Rail");
            root.transform.SetParent(parent, false);

            const float pipe = 0.08f;
            float sincePost = float.MaxValue;
            for (int i = 0; i < localPoints.Count; i++)
            {
                if (i < localPoints.Count - 1)
                {
                    GameObject tube = Tube(root.transform, localPoints[i], localPoints[i + 1], pipe, color, glow, pipe / 2f);
                    tube.AddComponent<BoxCollider>();
                    tube.AddComponent<Surface>().Kind = SurfaceKind.Ground;

                    // Стойки внутри длинного прямого куска.
                    float length = Vector3.Distance(localPoints[i], localPoints[i + 1]);
                    int inner = Mathf.CeilToInt(length / 3f);
                    for (int k = 1; k < inner; k++)
                    {
                        Post(root.transform, Vector3.Lerp(localPoints[i], localPoints[i + 1], k / (float)inner), postDepth, color);
                    }
                    if (sincePost > 2f || i == 0)
                    {
                        Post(root.transform, localPoints[i], postDepth, color);
                        sincePost = 0f;
                    }
                    sincePost += length;
                }
                else
                {
                    Post(root.transform, localPoints[i], postDepth, color);
                }
            }

            return Register(root, ToWorld(parent, localPoints));
        }

        /// <summary>
        /// Провод между двумя точками: провисает посередине на sag метров. Коллайдера нет — доска
        /// держится за линию, а мимо провода можно пролететь.
        /// </summary>
        public static GrindRail SpawnWire(Transform parent, Vector3 localFrom, Vector3 localTo, float sag, Color color)
        {
            var root = new GameObject("Wire");
            root.transform.SetParent(parent, false);

            int segments = Mathf.Clamp(Mathf.CeilToInt(Vector3.Distance(localFrom, localTo) / 2.5f), 6, 32);
            var local = new Vector3[segments + 1];
            for (int i = 0; i <= segments; i++)
            {
                float t = i / (float)segments;
                local[i] = Vector3.Lerp(localFrom, localTo, t) + Vector3.down * (4f * sag * t * (1f - t));
            }
            for (int i = 0; i < segments; i++) Tube(root.transform, local[i], local[i + 1], 0.09f, color, false, 0.045f);

            GrindRail rail = Register(root, ToWorld(parent, local));
            rail.IsWire = true;
            rail.CatchRadius = 1.3f;
            rail.CatchAbove = 1f;
            rail.CatchBelow = 0.7f;
            return rail;
        }

        /// <summary>Отрезок трубы между двумя точками (верх трубы на drop выше её оси).</summary>
        public static GameObject Tube(Transform parent, Vector3 a, Vector3 b, float thickness, Color color, bool glow, float drop)
        {
            Vector3 dir = b - a;
            var scale = new Vector3(thickness, thickness, dir.magnitude + thickness * 0.5f);
            Vector3 mid = (a + b) / 2f - Vector3.up * drop;
            GameObject tube = glow
                ? Shapes.CreateGlowing(PrimitiveType.Cube, "Pipe", parent, mid, scale, color)
                : Shapes.Create(PrimitiveType.Cube, "Pipe", parent, mid, scale, color);
            Vector3 up = Mathf.Abs(dir.normalized.y) > 0.99f ? Vector3.forward : Vector3.up;
            tube.transform.localRotation = Quaternion.LookRotation(dir.normalized, up);
            return tube;
        }

        private static void Post(Transform parent, Vector3 top, float height, Color color)
        {
            Shapes.Create(PrimitiveType.Cube, "Post", parent,
                new Vector3(top.x, top.y - height / 2f, top.z), new Vector3(0.06f, height, 0.06f), color * 0.8f);
        }

        private static Vector3[] ToWorld(Transform parent, IList<Vector3> local)
        {
            var world = new Vector3[local.Count];
            for (int i = 0; i < local.Count; i++) world[i] = parent.TransformPoint(local[i]);
            return world;
        }

        /// <summary>Сделать край существующего объекта грайндовым (бортик, копинг).</summary>
        public static GrindRail Register(GameObject owner, Vector3 worldA, Vector3 worldB) => Register(owner, new[] { worldA, worldB });

        public static GrindRail Register(GameObject owner, IList<Vector3> worldPoints)
        {
            var rail = owner.AddComponent<GrindRail>();
            rail.SetPoints(worldPoints);
            return rail;
        }

        private void OnEnable() => All.Add(this);

        private void OnDisable() => All.Remove(this);
    }
}
