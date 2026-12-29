using System.Collections.Generic;
using UnityEngine;

namespace Skaters
{
    /// <summary>
    /// Простые фигуры-заглушки вместо моделей.
    /// Create — только картинка (без коллайдера), Solid — твёрдое тело уровня с коллайдером и меткой поверхности.
    /// Материалы одного цвета общие, чтобы Unity могла рисовать их пачками (важно для телефонов).
    /// </summary>
    public static class Shapes
    {
        /// <summary>Твёрдая фигура уровня: остаётся коллайдер, добавляется метка поверхности.</summary>
        public static GameObject Solid(PrimitiveType type, string name, Transform parent,
            Vector3 localPosition, Vector3 localScale, Color color, SurfaceKind kind, Quaternion? localRotation = null)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localScale = localScale;
            if (localRotation.HasValue) go.transform.localRotation = localRotation.Value;

            var renderer = go.GetComponent<Renderer>();
            renderer.sharedMaterial = GetMaterial(renderer.sharedMaterial, color, false);
            go.AddComponent<Surface>().Kind = kind;
            return go;
        }

        /// <summary>
        /// Твёрдый наклонный заезд (бэнк) вдоль локальной оси Z: верх идёт от высоты y0 в точке zStart
        /// до y1 в точке zStart + length. Толщина уходит вниз до пола, чтобы под заездом не было пустоты.
        /// </summary>
        public static GameObject SolidSlope(string name, Transform parent, float x, float width, float zStart, float length,
            float y0, float y1, Color color, SurfaceKind kind = SurfaceKind.Ground)
        {
            float rise = y1 - y0;
            float slopeLength = Mathf.Sqrt(length * length + rise * rise);
            float angle = Mathf.Atan2(rise, length) * Mathf.Rad2Deg;
            float thickness = Mathf.Max(0.3f, Mathf.Abs(rise) + 0.3f);
            Quaternion rotation = Quaternion.Euler(-angle, 0f, 0f);
            Vector3 normal = rotation * Vector3.up;
            Vector3 center = new Vector3(x, (y0 + y1) / 2f, zStart + length / 2f) - normal * (thickness / 2f);
            return Solid(PrimitiveType.Cube, name, parent, center, new Vector3(width, thickness, slopeLength), color, kind, rotation);
        }

        private static Material template;

        /// <summary>Общий материал нужного цвета (для процедурных мешей).</summary>
        public static Material MaterialFor(Color color, bool glow = false)
        {
            if (template == null)
            {
                GameObject probe = GameObject.CreatePrimitive(PrimitiveType.Cube);
                template = probe.GetComponent<Renderer>().sharedMaterial;
                Object.Destroy(probe);
            }
            return GetMaterial(template, color, glow);
        }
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
