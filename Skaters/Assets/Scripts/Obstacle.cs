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
        /// <summary>Стенка в конце полосы, которая заканчивается (трасса сужается) — перестроиться заранее.</summary>
        LaneEnd,
    }

    /// <summary>
    /// Препятствие на трассе. Состоит из одного или нескольких твёрдых параллелепипедов,
    /// по которым считаются столкновения: сверху на них можно стоять, сбоку и спереди — врезаться.
    ///
    /// Столкновения считаются в координатах трассы (x — вбок, y — высота, z — путь вдоль трассы),
    /// а модель ставится в мир с учётом поворотов (TrackGenerator.TrackToWorld).
    /// </summary>
    public class Obstacle : MonoBehaviour
    {
        public static readonly List<Obstacle> All = new List<Obstacle>();

        public const float BarBottom = 1.35f;
        public const float BarThickness = 0.3f;

        public ObstacleKind Kind;

        /// <summary>Положение в координатах трассы.</summary>
        public Vector3 TrackOrigin;

        /// <summary>Трамплин не твёрдый: он только подбрасывает.</summary>
        public bool IsRamp => Kind == ObstacleKind.Ramp;

        private readonly List<Bounds> localBoxes = new List<Bounds>();
        /// <summary>Пологие заезды: высота растёт от 0 в начале (min.z) до size.y в конце (max.z).</summary>
        private readonly List<Bounds> localSlopes = new List<Bounds>();

        public IEnumerable<Bounds> TrackSlopes()
        {
            Vector3 origin = TrackOrigin;
            foreach (Bounds slope in localSlopes)
            {
                yield return new Bounds(origin + slope.center, slope.size);
            }
        }

        public IEnumerable<Bounds> TrackBoxes()
        {
            Vector3 origin = TrackOrigin;
            foreach (Bounds box in localBoxes)
            {
                yield return new Bounds(origin + box.center, box.size);
            }
        }

        private static Obstacle CreateRoot(string name, ObstacleKind kind, Transform parent, Vector3 trackPosition)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);

            TrackGenerator track = TrackGenerator.Current;
            if (track != null)
            {
                root.transform.SetPositionAndRotation(track.TrackToWorld(trackPosition), track.TrackRotation(trackPosition.z));
            }
            else
            {
                root.transform.position = trackPosition;
            }

            var obstacle = root.AddComponent<Obstacle>();
            obstacle.Kind = kind;
            obstacle.TrackOrigin = trackPosition;
            return obstacle;
        }

        /// <summary>Создаёт препятствие в точке трассы. roadWidth нужна для перекладины во всю ширину.</summary>
        public static Obstacle Spawn(ObstacleKind kind, Transform parent, Vector3 trackPosition, float roadWidth)
        {
            Obstacle obstacle = CreateRoot(kind.ToString(), kind, parent, trackPosition);
            GameObject root = obstacle.gameObject;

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

                case ObstacleKind.LaneEnd:
                    obstacle.AddBox("LaneEnd", new Vector3(0f, 1.25f, 0f), new Vector3(2.4f, 2.5f, 1f), new Color(1f, 0.45f, 0.1f));
                    Shapes.Create(PrimitiveType.Cube, "Stripe", root.transform,
                        new Vector3(0f, 1.25f, -0.51f), new Vector3(2.4f, 0.4f, 0.02f), Color.white);
                    break;
            }

            return obstacle;
        }

        /// <summary>
        /// Верхняя платформа: пологий заезд длиной wedgeLength и площадка длиной topLength на высоте height.
        /// trackPosition — середина полосы в начале заезда (координаты трассы).
        /// </summary>
        public static Obstacle SpawnPlatform(Transform parent, Vector3 trackPosition, float height, float wedgeLength, float topLength)
        {
            Obstacle obstacle = CreateRoot("Platform", ObstacleKind.Platform, parent, trackPosition);
            GameObject root = obstacle.gameObject;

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
