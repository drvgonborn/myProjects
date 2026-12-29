using UnityEngine;

namespace Skaters
{
    /// <summary>
    /// Ускоритель на земле: светящаяся полоса со стрелками. Скейт, проехав по ней,
    /// получает толчок вперёд вдоль направления ускорителя.
    /// </summary>
    public class Booster : MonoBehaviour
    {
        public float Boost = 8f;

        public static Booster Spawn(Transform parent, Vector3 localPosition, float yawDegrees, float width, float length, Color color)
        {
            var root = new GameObject("Booster");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = localPosition;
            root.transform.localRotation = Quaternion.Euler(0f, yawDegrees, 0f);

            Shapes.CreateGlowing(PrimitiveType.Cube, "Pad", root.transform,
                new Vector3(0f, 0.02f, 0f), new Vector3(width, 0.04f, length), color * 0.6f);
            for (int i = 0; i < 3; i++)
            {
                float z = -length / 2f + length * (i + 0.5f) / 3f;
                var arrow = Shapes.CreateGlowing(PrimitiveType.Cube, "Arrow", root.transform,
                    new Vector3(0f, 0.05f, z), new Vector3(width * 0.15f, 0.03f, width * 0.6f), Color.Lerp(color, Color.white, 0.5f));
                arrow.transform.localRotation = Quaternion.Euler(0f, 45f, 0f);
            }

            var trigger = root.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.center = new Vector3(0f, 0.5f, 0f);
            trigger.size = new Vector3(width, 1f, length);

            return root.AddComponent<Booster>();
        }

        private void OnTriggerEnter(Collider other)
        {
            if (other.attachedRigidbody == null) return;
            var board = other.attachedRigidbody.GetComponent<SkateboardController>();
            if (board != null) board.ApplyBoost(transform.forward, Boost);
        }
    }
}
