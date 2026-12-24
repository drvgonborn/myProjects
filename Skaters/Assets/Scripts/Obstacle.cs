using System.Collections.Generic;
using UnityEngine;

namespace Skaters
{
    public enum ObstacleKind
    {
        /// <summary>Низкий барьер — перепрыгнуть или запрыгнуть сверху и проехать по нему.</summary>
        Low,
        /// <summary>Высокий блок — объехать; с трамплина можно запрыгнуть на крышу.</summary>
        High,
        /// <summary>Трамплин — подбрасывает выше, чтобы успеть сделать больше трюков.</summary>
        Ramp,
        /// <summary>Перекладина на столбах над одной полосой — проехать под ней присев.</summary>
        Bar,
        /// <summary>Перекладина над всей трассой — присесть или перепрыгнуть.</summary>
        WideBar,
        /// <summary>Верхняя платформа с пологим заездом: заехать наверх и спрыгнуть с края.</summary>
        Platform,
    }

    /// <summary>
    /// Препятствие на трассе. Состоит из одного или нескольких твёрдых параллелепипедов,
    /// по которым считаются столкновения: сверху на них можно стоять, сбоку и спереди — врезаться.
    /// </summary>
    public class Obstacle : MonoBehaviour
    {
        public static readonly List<Obstacle> All = new List<Obstacle>();

        public const float BarBottom = 1.35f;
        public const float BarThickness = 0.3f;

        public ObstacleKind Kind;

        /// <summary>Трамплин не твёрдый: он только подбрасывает.</summary>
        public bool IsRamp => Kind == ObstacleKind.Ramp;

        private readonly List<Bounds> localBoxes = new List<Bounds>();
        /// <summary>Пологие заезды: высота растёт от 0 в начале (min.z) до size.y в конце (max.z).</summary>
        private readonly List<Bounds> localSlopes = new List<Bounds>();

        public IEnumerable<Bounds> WorldSlopes()
        {
            Vector3 origin = transform.position;
            foreach (Bounds slope in localSlopes)
            {
                yield return new Bounds(origin + slope.center, slope.size);
            }
        }

        public IEnumerable<Bounds> WorldBoxes()
        {
            Vector3 origin = transform.position;
            foreach (Bounds box in localBoxes)
            {
                yield return new Bounds(origin + box.center, box.size);
            }
        }

        public static Obstacle Spawn(ObstacleKind kind, Transform parent, Vector3 localPosition, float roadWidth)
        {
            var root = new GameObject(kind.ToString());
            root.transform.SetParent(parent, false);
            root.transform.localPosition = localPosition;

            var obstacle = root.AddComponent<Obstacle>();
            obstacle.Kind = kind;

            switch (kind)
            {
                case ObstacleKind.Low:
                {
                    float depth = Random.Range(0.6f, 4f);
                    obstacle.AddBox("Barrier", new Vector3(0f, 0.4f, 0f), new Vector3(2.2f, 0.8f, depth),
                        new Color(0.95f, 0.75f, 0.1f));
                    break;
                }

                case ObstacleKind.High:
                    obstacle.AddBox("Block", new Vector3(0f, 1.5f, 0f), new Vector3(2.2f, 3f, 2.5f),
                        new Color(0.85f, 0.2f, 0.2f));
                    break;

                case ObstacleKind.Ramp:
                {
                    var ramp = Shapes.Create(PrimitiveType.Cube, "Ramp", root.transform,
                        new Vector3(0f, 0.3f, 0f), new Vector3(2f, 0.15f, 3.1f), new Color(0.2f, 0.6f, 0.95f));
                    ramp.transform.localRotation = Quaternion.Euler(-11f, 0f, 0f);
                    obstacle.localBoxes.Add(new Bounds(new Vector3(0f, 0.3f, 0f), new Vector3(2f, 0.6f, 3f)));
                    break;
                }

                case ObstacleKind.Bar:
                    obstacle.AddGate(2.2f);
                    break;

                case ObstacleKind.WideBar:
                    obstacle.AddGate(roadWidth);
                    break;
            }

            return obstacle;
        }

        /// <summary>
        /// Верхняя платформа: пологий заезд длиной wedgeLength и площадка длиной topLength на высоте height.
        /// localPosition — середина полосы в начале заезда.
        /// </summary>
        public static Obstacle SpawnPlatform(Transform parent, Vector3 localPosition, float height, float wedgeLength, float topLength)
        {
            var root = new GameObject("Platform");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = localPosition;

            var obstacle = root.AddComponent<Obstacle>();
            obstacle.Kind = ObstacleKind.Platform;

            const float width = 2.2f;
            var wedgeColor = new Color(0.3f, 0.8f, 0.45f);
            var topColor = new Color(0.55f, 0.45f, 0.85f);

            Shapes.CreateSlope("Wedge", root.transform, 0f, width, 0f, wedgeLength, 0f, height, height, wedgeColor);
            obstacle.localSlopes.Add(new Bounds(new Vector3(0f, height / 2f, wedgeLength / 2f), new Vector3(width, height, wedgeLength)));

            obstacle.AddBox("Top", new Vector3(0f, height / 2f, wedgeLength + topLength / 2f), new Vector3(width, height, topLength), topColor);
            return obstacle;
        }

        /// <summary>Перекладина на двух столбах. Под ней проезжают присев.</summary>
        private void AddGate(float width)
        {
            var barColor = new Color(0.95f, 0.35f, 0.75f);
            var postColor = new Color(0.25f, 0.25f, 0.3f);
            const float post = 0.2f;
            float top = BarBottom + BarThickness;

            AddBox("Bar", new Vector3(0f, BarBottom + BarThickness / 2f, 0f), new Vector3(width, BarThickness, 0.3f), barColor);
            AddBox("PostL", new Vector3(-width / 2f + post / 2f, top / 2f, 0f), new Vector3(post, top, post), postColor);
            AddBox("PostR", new Vector3(width / 2f - post / 2f, top / 2f, 0f), new Vector3(post, top, post), postColor);
        }

        private void AddBox(string name, Vector3 center, Vector3 size, Color color)
        {
            Shapes.Create(PrimitiveType.Cube, name, transform, center, size, color);
            localBoxes.Add(new Bounds(center, size));
        }

        private void OnEnable() => All.Add(this);

        private void OnDisable() => All.Remove(this);
    }
}
