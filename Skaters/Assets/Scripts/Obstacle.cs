using System.Collections.Generic;
using UnityEngine;

namespace Skaters
{
    public enum ObstacleKind
    {
        /// <summary>Низкий барьер — перепрыгнуть.</summary>
        Low,
        /// <summary>Высокий блок — объехать по другой полосе.</summary>
        High,
        /// <summary>Трамплин — подбрасывает выше, чтобы успеть сделать больше трюков.</summary>
        Ramp,
    }

    /// <summary>
    /// Препятствие на трассе. Хранит свои габариты для ручной проверки столкновений.
    /// </summary>
    public class Obstacle : MonoBehaviour
    {
        public static readonly List<Obstacle> All = new List<Obstacle>();

        public ObstacleKind Kind;

        /// <summary>Габариты в мировых координатах (без учёта поворота модели).</summary>
        public Bounds WorldBounds => new Bounds(transform.position + center, size);

        private Vector3 center;
        private Vector3 size;

        public static Obstacle Spawn(ObstacleKind kind, Transform parent, Vector3 localPosition)
        {
            var root = new GameObject(kind.ToString());
            root.transform.SetParent(parent, false);
            root.transform.localPosition = localPosition;

            var obstacle = root.AddComponent<Obstacle>();
            obstacle.Kind = kind;

            switch (kind)
            {
                case ObstacleKind.Low:
                    obstacle.size = new Vector3(2f, 0.8f, 0.5f);
                    Shapes.Create(PrimitiveType.Cube, "Barrier", root.transform,
                        new Vector3(0f, 0.4f, 0f), obstacle.size, new Color(0.95f, 0.75f, 0.1f));
                    break;

                case ObstacleKind.High:
                    obstacle.size = new Vector3(2f, 3f, 2f);
                    Shapes.Create(PrimitiveType.Cube, "Block", root.transform,
                        new Vector3(0f, 1.5f, 0f), obstacle.size, new Color(0.85f, 0.2f, 0.2f));
                    break;

                case ObstacleKind.Ramp:
                    obstacle.size = new Vector3(2f, 0.6f, 3f);
                    var ramp = Shapes.Create(PrimitiveType.Cube, "Ramp", root.transform,
                        new Vector3(0f, 0.3f, 0f), new Vector3(2f, 0.15f, 3.1f), new Color(0.2f, 0.6f, 0.95f));
                    ramp.transform.localRotation = Quaternion.Euler(-11f, 0f, 0f);
                    break;
            }

            obstacle.center = new Vector3(0f, obstacle.size.y / 2f, 0f);
            return obstacle;
        }

        private void OnEnable() => All.Add(this);

        private void OnDisable() => All.Remove(this);
    }
}
