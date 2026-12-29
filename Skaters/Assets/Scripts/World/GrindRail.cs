using System.Collections.Generic;
using UnityEngine;

namespace Skaters
{
    /// <summary>
    /// Линия, по которой можно грайндить: перила, край бортика, копинг рампы.
    /// Хранит две точки верхней кромки в мировых координатах.
    /// </summary>
    public class GrindRail : MonoBehaviour
    {
        public static readonly List<GrindRail> All = new List<GrindRail>();

        public Vector3 A;
        public Vector3 B;

        public Vector3 Direction => (B - A).normalized;
        public float Length => Vector3.Distance(A, B);

        public Vector3 PointAt(float t) => Vector3.Lerp(A, B, t);

        /// <summary>Параметр (0..1) ближайшей к point точки на кромке.</summary>
        public float ClosestT(Vector3 point)
        {
            Vector3 ab = B - A;
            float len2 = ab.sqrMagnitude;
            if (len2 < 1e-6f) return 0f;
            return Mathf.Clamp01(Vector3.Dot(point - A, ab) / len2);
        }

        /// <summary>
        /// Перила: тонкая труба на стойках, локальные точки from → to (верх трубы).
        /// postDepth — высота стоек: насколько пол ниже трубы (для перил над лестницей пол идёт вдоль неё).
        /// </summary>
        public static GrindRail SpawnRail(Transform parent, Vector3 localFrom, Vector3 localTo, Color color, float postDepth, bool glow = false)
        {
            var root = new GameObject("Rail");
            root.transform.SetParent(parent, false);

            Vector3 mid = (localFrom + localTo) / 2f;
            Vector3 dir = localTo - localFrom;
            float length = dir.magnitude;
            Quaternion rot = Quaternion.LookRotation(dir.normalized, Vector3.up);

            const float pipe = 0.08f;
            GameObject tube = glow
                ? Shapes.CreateGlowing(PrimitiveType.Cube, "Pipe", root.transform, mid - Vector3.up * pipe / 2f, new Vector3(pipe, pipe, length), color)
                : Shapes.Create(PrimitiveType.Cube, "Pipe", root.transform, mid - Vector3.up * pipe / 2f, new Vector3(pipe, pipe, length), color);
            tube.transform.localRotation = rot;
            tube.AddComponent<BoxCollider>();
            tube.AddComponent<Surface>().Kind = SurfaceKind.Ground;

            int posts = Mathf.Max(2, Mathf.CeilToInt(length / 3f) + 1);
            for (int i = 0; i < posts; i++)
            {
                Vector3 top = Vector3.Lerp(localFrom, localTo, i / (posts - 1f));
                float h = postDepth;
                Shapes.Create(PrimitiveType.Cube, "Post", root.transform,
                    new Vector3(top.x, top.y - h / 2f, top.z), new Vector3(0.06f, h, 0.06f), color * 0.8f);
            }

            return Register(root, parent.TransformPoint(localFrom), parent.TransformPoint(localTo));
        }

        /// <summary>Сделать край существующего объекта грайндовым (бортик, копинг).</summary>
        public static GrindRail Register(GameObject owner, Vector3 worldA, Vector3 worldB)
        {
            var rail = owner.AddComponent<GrindRail>();
            rail.A = worldA;
            rail.B = worldB;
            return rail;
        }

        private void OnEnable() => All.Add(this);

        private void OnDisable() => All.Remove(this);
    }
}
