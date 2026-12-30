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
        private const int MinProfileSteps = 14;

        public static GameObject Kicker(Transform parent, Vector3 localPosition, float yawDegrees,
            float width, float radius, float angleDegrees, Color color)
        {
            return Build("Kicker", parent, localPosition, yawDegrees, width, radius, angleDegrees, 0f, color);
        }

        public static GameObject QuarterPipe(Transform parent, Vector3 localPosition, float yawDegrees,
            float width, float radius, float deckLength, Color color, Color copingColor)
        {
            return Transition(parent, localPosition, yawDegrees, width, radius, 90f, deckLength, color, copingColor);
        }

        /// <summary>
        /// Скат с площадкой наверху и копингом по кромке. Угол может быть меньше 90°, тогда с него
        /// удобно съезжать и вылетать вперёд (мини-рамп, чаша, посадочный склон).
        /// </summary>
        public static GameObject Transition(Transform parent, Vector3 localPosition, float yawDegrees,
            float width, float radius, float angleDegrees, float deckLength, Color color, Color copingColor)
        {
            GameObject ramp = Build("Transition", parent, localPosition, yawDegrees, width, radius, angleDegrees, deckLength, color);

            // Копинг — металлическая труба по верхней кромке, по ней можно грайндить.
            Vector3 lip = Lip(radius, angleDegrees);
            var coping = Shapes.Create(PrimitiveType.Cube, "Coping", ramp.transform,
                lip + new Vector3(0f, -0.03f, -0.03f), new Vector3(width, 0.08f, 0.08f), copingColor);
            GrindRail.Register(coping,
                ramp.transform.TransformPoint(lip + Vector3.left * width / 2f), ramp.transform.TransformPoint(lip + Vector3.right * width / 2f));
            return ramp;
        }

        /// <summary>Верхняя кромка рампы относительно её начала: x = 0, y — высота, z — длина заезда.</summary>
        public static Vector3 Lip(float radius, float angleDegrees) => Profile(radius, angleDegrees * Mathf.Deg2Rad);

        private static GameObject Build(string name, Transform parent, Vector3 localPosition, float yawDegrees,
            float width, float radius, float angleDegrees, float deckLength, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = Quaternion.Euler(0f, yawDegrees, 0f);

            Mesh mesh = BuildMesh(width, radius, angleDegrees * Mathf.Deg2Rad, deckLength);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = Shapes.MaterialFor(color);
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            go.AddComponent<Skaters.Surface>().Kind = SurfaceKind.Ground;
            return go;
        }

        /// <summary>Гладкая поверхность по сетке точек (в координатах parent), видимая и твёрдая сверху.</summary>
        public static GameObject Surface(Transform parent, string name, Vector3[,] grid, Color color)
        {
            int rows = grid.GetLength(0);
            int columns = grid.GetLength(1);
            var vertices = new Vector3[rows * columns];
            var triangles = new List<int>();
            for (int i = 0; i < rows; i++)
            {
                for (int k = 0; k < columns; k++) vertices[i * columns + k] = grid[i, k];
            }

            void Up(int a, int b, int c)
            {
                bool facesUp = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]).y > 0f;
                triangles.Add(a);
                triangles.Add(facesUp ? b : c);
                triangles.Add(facesUp ? c : b);
            }

            for (int i = 0; i < rows - 1; i++)
            {
                for (int k = 0; k < columns - 1; k++)
                {
                    int a = i * columns + k;
                    Up(a, a + 1, a + columns);
                    Up(a + 1, a + columns + 1, a + columns);
                }
            }

            var mesh = new Mesh { name = name, vertices = vertices };
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = Shapes.MaterialFor(color);
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            go.AddComponent<Skaters.Surface>().Kind = SurfaceKind.Ground;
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
            // Большие рампы делим мельче, чтобы доска не спотыкалась о грани.
            int steps = Mathf.Clamp(Mathf.CeilToInt(radius * angle / 0.5f), MinProfileSteps, 40);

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
            for (int i = 0; i < steps; i++)
            {
                float a0 = angle * i / steps;
                float a1 = angle * (i + 1) / steps;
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
