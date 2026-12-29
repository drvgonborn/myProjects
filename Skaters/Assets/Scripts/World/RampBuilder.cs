using System.Collections.Generic;
using UnityEngine;

namespace Skaters
{
    /// <summary>
    /// Закруглённые рампы из процедурного меша с MeshCollider.
    ///
    /// Профиль — дуга окружности радиуса R: от пола (угол 0) до угла angle.
    /// Рампа растёт вдоль локальной оси +Z: скейтер въезжает, двигаясь по +Z.
    /// - кикер: угол 25–45°, подбрасывает вперёд;
    /// - квотерпайп: угол 90°, наверху площадка и копинг для грайнда, выбрасывает вверх.
    /// </summary>
    public static class RampBuilder
    {
        private const int ProfileSteps = 14;

        public static GameObject Kicker(Transform parent, Vector3 localPosition, float yawDegrees,
            float width, float radius, float angleDegrees, Color color)
        {
            return Build("Kicker", parent, localPosition, yawDegrees, width, radius, angleDegrees, 0f, color, false);
        }

        public static GameObject QuarterPipe(Transform parent, Vector3 localPosition, float yawDegrees,
            float width, float radius, float deckLength, Color color, Color copingColor)
        {
            GameObject ramp = Build("QuarterPipe", parent, localPosition, yawDegrees, width, radius, 90f, deckLength, color, true);

            // Копинг — металлическая труба по верхней кромке, по ней можно грайндить.
            Vector3 left = new Vector3(-width / 2f, radius, radius);
            Vector3 right = new Vector3(width / 2f, radius, radius);
            var coping = Shapes.Create(PrimitiveType.Cube, "Coping", ramp.transform,
                new Vector3(0f, radius - 0.03f, radius - 0.03f), new Vector3(width, 0.08f, 0.08f), copingColor);
            GrindRail.Register(coping, ramp.transform.TransformPoint(left), ramp.transform.TransformPoint(right));
            return ramp;
        }

        private static GameObject Build(string name, Transform parent, Vector3 localPosition, float yawDegrees,
            float width, float radius, float angleDegrees, float deckLength, Color color, bool coping)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = Quaternion.Euler(0f, yawDegrees, 0f);

            Mesh mesh = BuildMesh(width, radius, angleDegrees * Mathf.Deg2Rad, deckLength);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = Shapes.MaterialFor(color);
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            go.AddComponent<Surface>().Kind = SurfaceKind.Ground;
            return go;
        }

        private static Vector3 Profile(float radius, float angle) =>
            new Vector3(0f, radius * (1f - Mathf.Cos(angle)), radius * Mathf.Sin(angle));

        /// <summary>
        /// Каждый треугольник со своими вершинами (плоское затенение, простые нормали).
        /// Порядок вершин выбирается по нужной наружной нормали, чтобы грань была видна и попадала в лучи.
        /// </summary>
        private static Mesh BuildMesh(float width, float radius, float angle, float deckLength)
        {
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            float hw = width / 2f;

            void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 outward)
            {
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), outward) < 0f)
                {
                    Vector3 t = b; b = c; c = t;
                }
                int i = vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(c);
                triangles.Add(i); triangles.Add(i + 1); triangles.Add(i + 2);
            }

            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward)
            {
                Tri(a, b, c, outward);
                Tri(a, c, d, outward);
            }

            Vector3 X = Vector3.right * hw;
            Vector3 end = Profile(radius, angle);

            // Поверхность рампы.
            for (int i = 0; i < ProfileSteps; i++)
            {
                float a0 = angle * i / ProfileSteps;
                float a1 = angle * (i + 1) / ProfileSteps;
                Vector3 p0 = Profile(radius, a0);
                Vector3 p1 = Profile(radius, a1);
                float am = (a0 + a1) / 2f;
                var normal = new Vector3(0f, Mathf.Cos(am), -Mathf.Sin(am));
                Quad(p0 - X, p1 - X, p1 + X, p0 + X, normal);

                // Боковины: треугольники между дугой и полом под ней.
                foreach (float side in new[] { -1f, 1f })
                {
                    Vector3 s = Vector3.right * side * hw;
                    Vector3 f0 = new Vector3(0f, 0f, p0.z) + s;
                    Vector3 f1 = new Vector3(0f, 0f, p1.z) + s;
                    Quad(p0 + s, p1 + s, f1, f0, Vector3.right * side);
                }
            }

            // Площадка наверху (у квотерпайпа) и задняя стенка.
            float topZ = end.z + deckLength;
            if (deckLength > 0f)
            {
                Vector3 d0 = new Vector3(0f, end.y, end.z);
                Vector3 d1 = new Vector3(0f, end.y, topZ);
                Quad(d0 - X, d1 - X, d1 + X, d0 + X, Vector3.up);
                foreach (float side in new[] { -1f, 1f })
                {
                    Vector3 s = Vector3.right * side * hw;
                    Quad(d0 + s, d1 + s, new Vector3(0f, 0f, topZ) + s, new Vector3(0f, 0f, end.z) + s, Vector3.right * side);
                }
            }

            Vector3 b0 = new Vector3(0f, 0f, topZ);
            Vector3 b1 = new Vector3(0f, end.y, topZ);
            Quad(b0 - X, b1 - X, b1 + X, b0 + X, Vector3.forward);

            var mesh = new Mesh { name = "Ramp" };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
