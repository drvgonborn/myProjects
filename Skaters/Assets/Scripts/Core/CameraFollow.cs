using UnityEngine;

namespace Skaters
{
    /// <summary>
    /// Камера сзади и сверху от скейтера. Направление «сзади» берётся из скорости
    /// (куда скейт едет), а не из поворота доски — поэтому спины и флипы не крутят камеру.
    /// В большом прыжке и на проводах камера отходит дальше и смотрит туда, где скейтер приземлится.
    /// </summary>
    public class CameraFollow : MonoBehaviour
    {
        public Rigidbody Target;
        /// <summary>Доска, за которой следим: по ней камера узнаёт про большой прыжок. Может быть пусто.</summary>
        public SkateboardController Board;
        public Vector3 Offset = new Vector3(0f, 3.2f, -6.5f);
        public Vector3 AirOffset = new Vector3(0f, 5f, -9f);
        public float LookAheadDistance = 4f;
        public float LookHeight = 1f;
        public float PositionSmoothing = 6f;
        public float TurnSmoothing = 3f;
        public float BaseFieldOfView = 65f;
        public float FastFieldOfView = 78f;

        private Camera cam;
        private Vector3 heading = Vector3.forward;
        private float air;
        private float shake;
        private float ease = 1f;
        private Vector3 trailing;

        private void Awake() => cam = GetComponent<Camera>();

        /// <summary>Короткая встряска при жёсткой посадке.</summary>
        public void Shake(float strength) => shake = Mathf.Max(shake, Mathf.Clamp01(strength));

        /// <summary>Плавно встать за спину с того места, где камера сейчас (после заставки).</summary>
        public void EaseIn(Vector3 forward)
        {
            heading = new Vector3(forward.x, 0f, forward.z).normalized;
            if (Target != null) trailing = transform.position - Target.transform.position;
            ease = 0f;
        }

        private void LateUpdate()
        {
            if (Target == null) return;

            float dt = Time.deltaTime;
            bool onBoard = Board != null && Target == Board.Body;
            Vector3 velocity = onBoard ? Board.Velocity : Target.GetVelocity();
            Vector3 flat = new Vector3(velocity.x, 0f, velocity.z);
            if (flat.magnitude > 2f)
            {
                heading = Vector3.Slerp(heading, flat.normalized, 1f - Mathf.Exp(-TurnSmoothing * dt));
                heading.y = 0f;
                heading.Normalize();
            }

            bool flying = onBoard && (Board.BigAir || Board.OnWire);
            air = Mathf.MoveTowards(air, flying ? 1f : 0f, dt * 1.6f);
            float airSmooth = Mathf.SmoothStep(0f, 1f, air);

            Quaternion rot = Quaternion.LookRotation(heading, Vector3.up);
            Vector3 targetPos = Target.transform.position;

            // Сглаживаем не положение камеры в мире, а её отступ: на большой скорости скейтер не убегает из кадра.
            Vector3 desired = rot * Vector3.Lerp(Offset, AirOffset, airSmooth);
            trailing = Vector3.Lerp(trailing, desired, 1f - Mathf.Exp(-PositionSmoothing * Mathf.Lerp(0.5f, 1f, ease) * dt));
            transform.position = targetPos + trailing;

            // В полёте смотрим ниже и дальше: видно и позу, и место посадки.
            float drop = Mathf.Clamp(velocity.y * 0.12f, -3f, 1f) * airSmooth;
            Vector3 look = targetPos + Vector3.up * (LookHeight + drop) + heading * Mathf.Lerp(LookAheadDistance, 6f, airSmooth);
            Quaternion aim = Quaternion.LookRotation(look - transform.position, Vector3.up);
            ease = Mathf.MoveTowards(ease, 1f, dt / 0.9f);
            transform.rotation = ease < 1f ? Quaternion.Slerp(transform.rotation, aim, Mathf.SmoothStep(0.05f, 1f, ease)) : aim;

            if (shake > 0.001f)
            {
                transform.position += Random.insideUnitSphere * (shake * 0.25f);
                shake = Mathf.MoveTowards(shake, 0f, dt * 3f);
            }

            if (cam != null)
            {
                float fov = Mathf.Lerp(BaseFieldOfView, FastFieldOfView, Mathf.InverseLerp(12f, 26f, velocity.magnitude));
                cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, fov, 1f - Mathf.Exp(-3f * dt));
            }
        }

        public void SnapToTarget(Vector3 forward)
        {
            if (Target == null) return;
            heading = new Vector3(forward.x, 0f, forward.z).normalized;
            Quaternion rot = Quaternion.LookRotation(heading, Vector3.up);
            Vector3 targetPos = Target.transform.position;
            air = 0f;
            ease = 1f;
            trailing = rot * Offset;
            transform.position = targetPos + trailing;
            transform.LookAt(targetPos + Vector3.up * LookHeight + heading * LookAheadDistance);
        }
    }
}
