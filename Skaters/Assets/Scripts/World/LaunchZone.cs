using System.Collections.Generic;
using UnityEngine;

namespace Skaters
{
    /// <summary>
    /// Край большой рампы или обрыва. Скейт, проехав здесь с достаточной скоростью, получает
    /// скорость, рассчитанную так, чтобы долететь до места посадки. Если скорости не хватило,
    /// никакой помощи нет: дальше работает обычная физика, и скейтер падает в пропасть.
    ///
    /// Траектория — обычная баллистика при гравитации Physics.gravity (в большом прыжке
    /// дополнительная гравитация отключена, см. SkateboardController.BigAir).
    /// </summary>
    public class LaunchZone : MonoBehaviour
    {
        public static readonly List<LaunchZone> All = new List<LaunchZone>();

        /// <summary>Сколько метров вперёд и вверх (или вниз, если меньше нуля) до места посадки от края.</summary>
        public float Distance;
        public float Rise;
        /// <summary>На сколько метров траектория поднимается над более высокой из двух точек.</summary>
        public float Clearance;
        /// <summary>Наименьшая скорость у края, с которой прыжок засчитан.</summary>
        public float MinSpeed;
        /// <summary>Скорость на подъезде, с которой прыжок точно получится (для подсказки игроку).</summary>
        public float ApproachSpeed => MinSpeed >= 4f ? 11f : 0f;
        /// <summary>Половина ширины места посадки: дальше от центра прыжок не унесёт.</summary>
        public float LandingHalfWidth;
        private float halfWidth;

        public static LaunchZone Spawn(Transform parent, Vector3 localLip, float width, float distance, float rise,
            float clearance, float minSpeed, float landingHalfWidth)
        {
            var go = new GameObject("LaunchZone") { layer = 2 };
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localLip;

            var zone = go.AddComponent<LaunchZone>();
            zone.Distance = distance;
            zone.Rise = rise;
            zone.Clearance = clearance;
            zone.MinSpeed = minSpeed;
            zone.LandingHalfWidth = landingHalfWidth;
            zone.halfWidth = width / 2f;

            // Высокий триггер: ловит и того, кто прыгнул ollie перед самым краем.
            var trigger = go.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.center = new Vector3(0f, 2.5f, 0.7f);
            trigger.size = new Vector3(width, 6f, 1.4f);
            return zone;
        }

        /// <summary>
        /// Время полёта и вертикальная скорость для подъёма rise с запасом clearance над верхней точкой.
        /// </summary>
        public static float FlightTime(float rise, float clearance, float gravity, out float verticalSpeed)
        {
            float apex = Mathf.Max(rise, 0f) + clearance;
            verticalSpeed = Mathf.Sqrt(2f * gravity * apex);
            return verticalSpeed / gravity + Mathf.Sqrt(2f * (apex - rise) / gravity);
        }

        /// <summary>Скорость взлёта для доски в точке position, чтобы сесть на место посадки.</summary>
        public Vector3 LaunchVelocity(Vector3 position)
        {
            Vector3 local = Quaternion.Inverse(transform.rotation) * (position - transform.position);
            float gravity = Physics.gravity.magnitude;
            float time = FlightTime(Rise - local.y, Clearance, gravity, out float up);
            float forward = Mathf.Max(1f, Distance - local.z) / time;
            // Вбок не несёт: только подправляем тех, кто прыгнул с самого края рампы.
            float side = (Mathf.Clamp(local.x, -LandingHalfWidth, LandingHalfWidth) - local.x) / time;
            return transform.rotation * new Vector3(side, up, forward);
        }

        /// <summary>Сколько метров осталось до края, если скейтер едет прямо к нему. Иначе — меньше нуля.</summary>
        public float DistanceAhead(Vector3 position)
        {
            Vector3 local = Quaternion.Inverse(transform.rotation) * (position - transform.position);
            return Mathf.Abs(local.x) < halfWidth && Mathf.Abs(local.y) < 8f ? -local.z : -1f;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (other.attachedRigidbody == null) return;
            var board = other.attachedRigidbody.GetComponent<SkateboardController>();
            if (board != null) board.Launch(this);
        }

        private void OnEnable() => All.Add(this);

        private void OnDisable() => All.Remove(this);
    }
}
