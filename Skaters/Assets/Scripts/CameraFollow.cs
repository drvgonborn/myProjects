using UnityEngine;

namespace Skaters
{
    /// <summary>
    /// Камера сзади и сверху от скейтера. Поворачивается вместе с трассой и плавно
    /// следует за сменой полосы, прыжками и перепадами высот.
    /// </summary>
    public class CameraFollow : MonoBehaviour
    {
        public Transform Target;
        public Vector3 Offset = new Vector3(0f, 5.5f, -9f);
        public Vector3 LookAhead = new Vector3(0f, 1f, 6f);
        public float PositionSmoothing = 7f;
        public float HeightSmoothing = 4f;
        public float TurnSmoothing = 4f;

        private Quaternion heading = Quaternion.identity;

        private void LateUpdate()
        {
            if (Target == null)
            {
                return;
            }

            float dt = Time.deltaTime;
            heading = Quaternion.Slerp(heading, Target.rotation, 1f - Mathf.Exp(-TurnSmoothing * dt));

            Vector3 desired = Target.position + heading * Offset;
            Vector3 current = transform.position;
            float kPos = 1f - Mathf.Exp(-PositionSmoothing * dt);
            float kHeight = 1f - Mathf.Exp(-HeightSmoothing * dt);

            var next = new Vector3(
                Mathf.Lerp(current.x, desired.x, kPos),
                Mathf.Lerp(current.y, desired.y, kHeight),
                Mathf.Lerp(current.z, desired.z, kPos));

            // Не даём камере отстать вдоль трассы: на большой скорости она держит дистанцию.
            Vector3 forward = heading * Vector3.forward;
            float lag = Vector3.Dot(desired - next, forward);
            next += forward * lag;

            transform.position = next;
            transform.LookAt(Target.position + heading * LookAhead);
        }

        public void SnapToTarget()
        {
            if (Target == null)
            {
                return;
            }

            heading = Target.rotation;
            transform.position = Target.position + heading * Offset;
            transform.LookAt(Target.position + heading * LookAhead);
        }
    }
}
