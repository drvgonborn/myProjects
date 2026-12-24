using System.Collections.Generic;
using UnityEngine;

namespace Skaters
{
    /// <summary>Как выглядит окружение по бокам трассы.</summary>
    public enum DecorStyle
    {
        /// <summary>Дома-коробки разной высоты.</summary>
        Buildings,
        /// <summary>Деревья: ствол и крона.</summary>
        Trees,
        /// <summary>Контейнеры в штабелях и краны.</summary>
        Containers,
        /// <summary>Светящиеся столбы и арки.</summary>
        NeonPillars,
    }

    /// <summary>
    /// Заготовка локации: цвета неба и дороги, окружение и сложность.
    /// Локации сменяют друг друга по пройденной дистанции (см. TrackGenerator.LocationLength).
    ///
    /// Свои локации можно создать в редакторе: Assets → Create → Skaters → Location
    /// и добавить их в список Locations у TrackGenerator. Если список пуст, берутся встроенные заготовки.
    /// </summary>
    [CreateAssetMenu(menuName = "Skaters/Location", fileName = "Location")]
    public class LocationPreset : ScriptableObject
    {
        public string DisplayName = "Локация";

        [Header("Небо и туман")]
        public Color SkyColor = new Color(0.55f, 0.78f, 0.95f);
        public float FogStart = 90f;
        public float FogEnd = 230f;
        public Color SunColor = Color.white;
        public float SunIntensity = 1.1f;

        [Header("Дорога")]
        public Color RoadColor = new Color(0.32f, 0.32f, 0.36f);
        public Color LineColor = new Color(0.9f, 0.9f, 0.9f);
        public Color FoundationColor = new Color(0.22f, 0.22f, 0.25f);

        [Header("Окружение")]
        public DecorStyle Decor = DecorStyle.Buildings;
        public Color[] DecorColors =
        {
            new Color(0.55f, 0.35f, 0.85f),
            new Color(0.2f, 0.75f, 0.55f),
            new Color(0.95f, 0.5f, 0.3f),
        };
        [Range(0, 6)] public int DecorPerSide = 3;

        [Header("Трасса")]
        [Tooltip("Насколько чаще обычного ставятся препятствия (1 — как обычно).")]
        [Range(0.3f, 2f)] public float ObstacleDensity = 1f;
        [Tooltip("Доля кусков трассы с перепадами высот: подъёмы, спуски, обрывы.")]
        [Range(0f, 1f)] public float VerticalChance = 0.4f;
        [Tooltip("Доля кусков с верхними платформами и заездами на них.")]
        [Range(0f, 1f)] public float PlatformChance = 0.2f;
        [Tooltip("Доля кусков трассы с поворотом.")]
        [Range(0f, 1f)] public float TurnChance = 0.35f;
        [Tooltip("Как часто трасса расширяется или сужается.")]
        [Range(0f, 1f)] public float WidthChangeChance = 0.2f;

        /// <summary>Встроенные заготовки: город, парк, порт, неоновая ночь.</summary>
        public static List<LocationPreset> CreateDefaults()
        {
            var city = Create("Город", new Color(0.55f, 0.78f, 0.95f), DecorStyle.Buildings,
                new Color(0.32f, 0.32f, 0.36f), new Color(0.9f, 0.9f, 0.9f),
                new[] { new Color(0.55f, 0.35f, 0.85f), new Color(0.2f, 0.75f, 0.55f), new Color(0.95f, 0.5f, 0.3f) });
            city.VerticalChance = 0.3f;
            city.PlatformChance = 0.15f;

            var park = Create("Парк", new Color(0.65f, 0.85f, 0.75f), DecorStyle.Trees,
                new Color(0.45f, 0.42f, 0.38f), new Color(0.95f, 0.9f, 0.6f),
                new[] { new Color(0.2f, 0.6f, 0.25f), new Color(0.35f, 0.7f, 0.2f), new Color(0.15f, 0.45f, 0.2f) });
            park.ObstacleDensity = 0.85f;
            park.VerticalChance = 0.5f;
            park.PlatformChance = 0.1f;
            park.TurnChance = 0.55f;

            var port = Create("Порт", new Color(0.75f, 0.72f, 0.68f), DecorStyle.Containers,
                new Color(0.38f, 0.36f, 0.33f), new Color(0.95f, 0.8f, 0.2f),
                new[] { new Color(0.8f, 0.25f, 0.2f), new Color(0.2f, 0.4f, 0.75f), new Color(0.9f, 0.6f, 0.15f), new Color(0.25f, 0.6f, 0.4f) });
            port.ObstacleDensity = 1.15f;
            port.VerticalChance = 0.35f;
            port.PlatformChance = 0.35f;
            port.TurnChance = 0.2f;
            port.WidthChangeChance = 0.3f;
            port.FogStart = 70f;
            port.FogEnd = 200f;

            var neon = Create("Неоновая ночь", new Color(0.06f, 0.05f, 0.14f), DecorStyle.NeonPillars,
                new Color(0.12f, 0.12f, 0.18f), new Color(0.2f, 0.95f, 0.95f),
                new[] { new Color(1f, 0.2f, 0.7f), new Color(0.2f, 0.9f, 1f), new Color(0.7f, 0.3f, 1f) });
            neon.ObstacleDensity = 1.3f;
            neon.VerticalChance = 0.55f;
            neon.PlatformChance = 0.25f;
            neon.TurnChance = 0.5f;
            neon.WidthChangeChance = 0.3f;
            neon.SunColor = new Color(0.6f, 0.55f, 0.9f);
            neon.SunIntensity = 0.45f;
            neon.FogStart = 50f;
            neon.FogEnd = 170f;
            neon.FoundationColor = new Color(0.1f, 0.08f, 0.16f);

            return new List<LocationPreset> { city, park, port, neon };
        }

        private static LocationPreset Create(string name, Color sky, DecorStyle decor, Color road, Color line, Color[] decorColors)
        {
            var preset = CreateInstance<LocationPreset>();
            preset.name = name;
            preset.DisplayName = name;
            preset.SkyColor = sky;
            preset.Decor = decor;
            preset.RoadColor = road;
            preset.LineColor = line;
            preset.DecorColors = decorColors;
            return preset;
        }
    }
}
