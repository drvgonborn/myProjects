using UnityEngine;

namespace Skaters
{
    /// <summary>
    /// Простые фигуры-заглушки вместо моделей. Коллайдеры удаляются: столкновения считаются вручную.
    /// </summary>
    public static class Shapes
    {
        public static GameObject Create(PrimitiveType type, string name, Transform parent,
            Vector3 localPosition, Vector3 localScale, Color color)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localScale = localScale;
            go.GetComponent<Renderer>().material.color = color;
            return go;
        }
    }
}
