using System.Collections.Generic;
using UnityEngine;

namespace Skaters
{
    /// <summary>
    /// Простые фигуры-заглушки вместо моделей. Коллайдеры удаляются: столкновения считаются вручную.
    /// Материалы одного цвета общие, чтобы Unity могла рисовать их пачками (важно для телефонов).
    /// </summary>
    public static class Shapes
    {
        private static readonly Dictionary<Color, Material> Plain = new Dictionary<Color, Material>();
        private static readonly Dictionary<Color, Material> Glowing = new Dictionary<Color, Material>();

        public static GameObject Create(PrimitiveType type, string name, Transform parent,
            Vector3 localPosition, Vector3 localScale, Color color)
        {
            return CreateWith(type, name, parent, localPosition, localScale, color, false);
        }

        /// <summary>Фигура, которая светится своим цветом (для неоновых локаций).</summary>
        public static GameObject CreateGlowing(PrimitiveType type, string name, Transform parent,
            Vector3 localPosition, Vector3 localScale, Color color)
        {
            return CreateWith(type, name, parent, localPosition, localScale, color, true);
        }

        private static GameObject CreateWith(PrimitiveType type, string name, Transform parent,
            Vector3 localPosition, Vector3 localScale, Color color, bool glow)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localScale = localScale;

            var renderer = go.GetComponent<Renderer>();
            renderer.sharedMaterial = GetMaterial(renderer.sharedMaterial, color, glow);
            return go;
        }

        private static Material GetMaterial(Material template, Color color, bool glow)
        {
            Dictionary<Color, Material> cache = glow ? Glowing : Plain;
            if (cache.TryGetValue(color, out Material material) && material != null)
            {
                return material;
            }

            material = new Material(template) { color = color };
            if (glow)
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", color * 2f);
            }

            cache[color] = material;
            return material;
        }

        /// <summary>
        /// Наклонная плита вдоль оси Z: верхняя грань идёт от высоты y0 (в начале) до y1 (в конце),
        /// толщина уходит вниз.
        /// </summary>
        public static GameObject CreateSlope(string name, Transform parent, float x, float width, float zStart, float length,
            float y0, float y1, float thickness, Color color)
        {
            float rise = y1 - y0;
            float slopeLength = Mathf.Sqrt(length * length + rise * rise);
            float angle = Mathf.Atan2(rise, length) * Mathf.Rad2Deg;
            Vector3 normal = Quaternion.Euler(-angle, 0f, 0f) * Vector3.up;
            Vector3 center = new Vector3(x, (y0 + y1) / 2f, zStart + length / 2f) - normal * (thickness / 2f);

            GameObject go = Create(PrimitiveType.Cube, name, parent, center, new Vector3(width, thickness, slopeLength), color);
            go.transform.localRotation = Quaternion.Euler(-angle, 0f, 0f);
            return go;
        }
    }
}
