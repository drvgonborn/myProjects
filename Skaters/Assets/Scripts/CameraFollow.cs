using UnityEngine;

namespace Skaters
{
    /// <summary>
    /// Камера сзади и сверху от скейтера, плавно следует за сменой полос и прыжками.
    /// </summary>
    public class CameraFollow : MonoBehaviour
    {
        public Transform Target;
        public Vector3 Offset = new Vector3(0f, 4.5f, -7.5f);
        public Vector3 LookAhead = new Vector3(0f, 1f, 6f);
        public float SideSmoothing = 8f;
        public float HeightSmoothing = 4f;

        private void LateUpdate()
        {
            if (Target == null)
            {
                return;
            }

            Vector3 desired = Target.position + Offset;
            Vector3 current = transform.position;
            float dt = Time.deltaTime;

            current.x = Mathf.Lerp(current.x, desired.x, 1f - Mathf.Exp(-SideSmoothing * dt));
            current.y = Mathf.Lerp(current.y, desired.y, 1f - Mathf.Exp(-HeightSmoothing * dt));
            current.z = desired.z;

            transform.position = current;
            transform.LookAt(new Vector3(current.x, Target.position.y * 0.5f, Target.position.z) + LookAhead);
        }

        public void SnapToTarget()
        {
            if (Target == null)
            {
                return;
            }

            transform.position = Target.position + Offset;
            transform.LookAt(Target.position + LookAhead);
        }
    }
}
