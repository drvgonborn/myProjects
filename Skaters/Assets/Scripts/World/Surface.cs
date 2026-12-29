using UnityEngine;

namespace Skaters
{
    /// <summary>Чем является поверхность для скейтера.</summary>
    public enum SurfaceKind
    {
        /// <summary>По этому катаются: пол, рампы, крыши, перила. Удар сюда не роняет.</summary>
        Ground,
        /// <summary>Блоки, вывески, столбы: удар на скорости или головой — падение.</summary>
        Obstacle,
        /// <summary>Стены по краям: вдоль них можно чиркнуть, падение только от удара в лоб на скорости.</summary>
        Wall,
    }

    /// <summary>Метка на коллайдере уровня: земля или препятствие.</summary>
    public class Surface : MonoBehaviour
    {
        public SurfaceKind Kind;

        public static SurfaceKind KindOf(Collider collider)
        {
            var surface = collider.GetComponentInParent<Surface>();
            return surface != null ? surface.Kind : SurfaceKind.Obstacle;
        }
    }
}
