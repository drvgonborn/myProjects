using UnityEngine;

namespace Skaters
{
    /// <summary>
    /// Дальний план: вода (или дно) далеко внизу и горы на горизонте. Едет вместе со скейтером,
    /// поэтому до гор нельзя доехать. Цвета берутся из текущей локации.
    /// </summary>
    public class Backdrop : MonoBehaviour
    {
        private const int Peaks = 34;

        private Material water;
        private Material rock;

        public static Backdrop Create(Transform parent)
        {
            var go = new GameObject("Backdrop");
            go.transform.SetParent(parent, false);
            var backdrop = go.AddComponent<Backdrop>();
            backdrop.Build();
            return backdrop;
        }

        private void Build()
        {
            // Свои копии материалов: их цвет плавно меняется, а общие материалы трогать нельзя.
            water = new Material(Shapes.MaterialFor(Color.white));
            rock = new Material(Shapes.MaterialFor(Color.white));

            GameObject plane = Shapes.Create(PrimitiveType.Cube, "Valley", transform,
                new Vector3(0f, LevelGenerator.ValleyY - 0.5f, 0f), new Vector3(1000f, 1f, 1000f), Color.white);
            Dress(plane, water);

            for (int i = 0; i < Peaks; i++)
            {
                float angle = (i + Random.Range(-0.3f, 0.3f)) / Peaks * Mathf.PI * 2f;
                float distance = Random.Range(315f, 365f);
                var position = new Vector3(Mathf.Sin(angle) * distance, LevelGenerator.ValleyY - 2f, Mathf.Cos(angle) * distance);
                var size = new Vector3(Random.Range(80f, 140f), Random.Range(50f, 125f), Random.Range(80f, 140f));
                GameObject peak = Shapes.CreateCone("Mountain", transform, position, size, Color.white);
                peak.transform.localRotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
                Dress(peak, rock);
            }
        }

        private static void Dress(GameObject go, Material material)
        {
            var renderer = go.GetComponent<Renderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        public void Follow(Vector3 position, LocationPreset location, float blend)
        {
            transform.position = new Vector3(position.x, 0f, position.z);
            water.color = Color.Lerp(water.color, location.ValleyColor, blend);
            rock.color = Color.Lerp(rock.color, location.MountainColor, blend);
        }

        private void OnDestroy()
        {
            Destroy(water);
            Destroy(rock);
        }
    }
}
