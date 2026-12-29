using UnityEngine;

namespace Skaters
{
    /// <summary>
    /// Камера сзади и сверху от скейтера. Направление «сзади» берётся из скорости
    /// (куда скейт едет), а не из поворота доски — поэтому спины и флипы не крутят камеру.
    /// </summary>
    public class CameraFollow : MonoBehaviour
    {
        public Rigidbody Target;
        public Vector3 Offset = new Vector3(0f, 3.2f, -6.5f);
        public float LookAheadDistance = 4f;
        public float LookHeight = 1f;
        public float PositionSmoothing = 6f;
        public float TurnSmoothing = 3f;

        private Vector3 heading = Vector3.forward;

        private void LateUpdate()
        {
            if (Target == null) return;

            float dt = Time.deltaTime;
            Vector3 velocity = Target.GetVelocity();
            Vector3 flat = new Vector3(velocity.x, 0f, velocity.z);
            if (flat.magnitude > 2f)
            {
                heading = Vector3.Slerp(heading, flat.normalized, 1f - Mathf.Exp(-TurnSmoothing * dt));
                heading.y = 0f;
                heading.Normalize();
            }

            Quaternion rot = Quaternion.LookRotation(heading, Vector3.up);
            Vector3 targetPos = Target.transform.position;
            Vector3 desired = targetPos + rot * Offset;
            transform.position = Vector3.Lerp(transform.position, desired, 1f - Mathf.Exp(-PositionSmoothing * dt));
            transform.LookAt(targetPos + Vector3.up * LookHeight + heading * LookAheadDistance);
        }

        public void SnapToTarget(Vector3 forward)
        {
            if (Target == null) return;
            heading = new Vector3(forward.x, 0f, forward.z).normalized;
            Quaternion rot = Quaternion.LookRotation(heading, Vector3.up);
            Vector3 targetPos = Target.transform.position;
            transform.position = targetPos + rot * Offset;
            transform.LookAt(targetPos + Vector3.up * LookHeight + heading * LookAheadDistance);
        }
    }
}
