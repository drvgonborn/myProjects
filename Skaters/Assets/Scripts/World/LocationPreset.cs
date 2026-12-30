using System.Collections.Generic;
using UnityEngine;

namespace Skaters
{
    /// <summary>Какой набор объектов для катания стоит в зонах локации.</summary>
    public enum ZoneLayout
    {
        /// <summary>Городская площадь: лестницы с перилами, бортики-скамейки, клумбы, террасы, вывески.</summary>
        Plaza,
        /// <summary>Скейт-парк: квотерпайпы по краям, кикеры, фанбоксы, перила, спайны.</summary>
        Skatepark,
        /// <summary>Порт: штабеля контейнеров с заездами наверх, трубы для грайнда, конвейеры-ускорители.</summary>
        Port,
        /// <summary>Неоновый квартал: светящиеся перила, много ускорителей, низкие вывески — лечь на доску.</summary>
        Neon,
        /// <summary>Горный парк: чаши, деревянные рампы, изогнутые перила, много обрывов и пропастей.</summary>
        Mountain,
    }

    /// <summary>Как выглядит окружение за стенами зоны.</summary>
    public enum DecorStyle
    {
        Buildings,
        Trees,
        Containers,
        NeonPillars,
        Pines,
    }

    /// <summary>
    /// Заготовка локации: планировка зон, цвета, окружение и сложность.
    /// Локации сменяют друг друга по пройденному пути (см. LevelGenerator.LocationLength).
    ///
    /// Свои локации можно создать в редакторе: Assets → Create → Skaters → Location
    /// и добавить их в список Locations у LevelGenerator. Если список пуст, берутся встроенные заготовки.
    /// </summary>
    [CreateAssetMenu(menuName = "Skaters/Location", fileName = "Location")]
    public class LocationPreset : ScriptableObject
    {
        public string DisplayName = "Локация";
        public ZoneLayout Layout = ZoneLayout.Plaza;

        [Header("Небо и свет")]
        public Color SkyColor = new Color(0.55f, 0.78f, 0.95f);
        public float FogStart = 60f;
        public float FogEnd = 180f;
        public Color SunColor = Color.white;
        public float SunIntensity = 1.1f;

        [Header("Цвета")]
        public Color GroundColor = new Color(0.55f, 0.55f, 0.58f);
        public Color AccentColor = new Color(0.9f, 0.9f, 0.9f);
        public Color RampColor = new Color(0.75f, 0.6f, 0.4f);
        public Color RailColor = new Color(0.8f, 0.8f, 0.85f);
        public Color ObstacleColor = new Color(0.85f, 0.25f, 0.2f);
        public Color BoosterColor = new Color(0.2f, 0.9f, 1f);
        public Color WallColor = new Color(0.45f, 0.42f, 0.5f);

        [Header("Окружение")]
        public DecorStyle Decor = DecorStyle.Buildings;
        public Color[] DecorColors =
        {
            new Color(0.55f, 0.35f, 0.85f),
            new Color(0.2f, 0.75f, 0.55f),
            new Color(0.95f, 0.5f, 0.3f),
        };

        [Header("Пространство")]
        [Tooltip("Ширина площадок, метров: от и до.")]
        public Vector2 WidthRange = new Vector2(16f, 30f);
        [Tooltip("Длина одной зоны, метров: от и до.")]
        public Vector2 ZoneLength = new Vector2(50f, 70f);
        [Tooltip("Шанс, что переход между зонами поворачивает.")]
        [Range(0f, 1f)] public float TurnChance = 0.6f;
        [Tooltip("Шанс, что переход меняет высоту (подъём или спуск).")]
        [Range(0f, 1f)] public float HeightChangeChance = 0.4f;
        [Tooltip("Шанс приподнятой террасы в ряду объектов: другой уровень высоты внутри зоны.")]
        [Range(0f, 1f)] public float TerraceChance = 0.3f;

        [Header("Высота и пропасти")]
        [Tooltip("Шанс, что вместо обычного перехода будет пропасть, обрыв вниз или взлёт вверх.")]
        [Range(0f, 1f)] public float GapChance = 0.4f;
        [Tooltip("Видимая высота стен по краям. Низкие стены открывают вид, но выехать за них всё равно нельзя.")]
        public float VisibleWallHeight = 3.5f;
        [Tooltip("Цвет воды или дна далеко внизу.")]
        public Color ValleyColor = new Color(0.16f, 0.3f, 0.38f);
        [Tooltip("Цвет гор на горизонте. Их видно, только если туман заканчивается дальше 250 м.")]
        public Color MountainColor = new Color(0.35f, 0.45f, 0.58f);

        [Header("Сложность")]
        [Tooltip("Насколько плотно стоят объекты (1 — обычно).")]
        [Range(0.3f, 2f)] public float Density = 1f;
        [Range(0f, 1f)] public float BoosterChance = 0.3f;

        /// <summary>Встроенные заготовки: горный парк, площадь, скейт-парк, порт, неоновый квартал.</summary>
        public static List<LocationPreset> CreateDefaults()
        {
            var mountain = Create("Горный парк", ZoneLayout.Mountain, DecorStyle.Pines);
            mountain.SkyColor = new Color(0.66f, 0.8f, 0.92f);
            mountain.SunColor = new Color(1f, 0.94f, 0.82f);
            mountain.GroundColor = new Color(0.66f, 0.65f, 0.62f);
            mountain.RampColor = new Color(0.8f, 0.6f, 0.34f);
            mountain.RailColor = new Color(0.85f, 0.2f, 0.18f);
            mountain.WallColor = new Color(0.42f, 0.41f, 0.38f);
            mountain.ValleyColor = new Color(0.12f, 0.38f, 0.46f);
            mountain.DecorColors = new[] { new Color(0.13f, 0.32f, 0.2f), new Color(0.18f, 0.38f, 0.22f), new Color(0.1f, 0.27f, 0.2f) };
            mountain.FogStart = 90f;
            mountain.FogEnd = 420f;
            mountain.WidthRange = new Vector2(20f, 32f);
            mountain.ZoneLength = new Vector2(45f, 65f);
            mountain.GapChance = 0.75f;
            mountain.VisibleWallHeight = 0.7f;

            var plaza = Create("Городская площадь", ZoneLayout.Plaza, DecorStyle.Buildings);
            plaza.SkyColor = new Color(0.55f, 0.78f, 0.95f);
            plaza.GroundColor = new Color(0.62f, 0.6f, 0.58f);
            plaza.RampColor = new Color(0.7f, 0.68f, 0.65f);
            plaza.ObstacleColor = new Color(0.35f, 0.55f, 0.3f);
            plaza.WallColor = new Color(0.75f, 0.65f, 0.55f);

            var park = Create("Скейт-парк", ZoneLayout.Skatepark, DecorStyle.Trees);
            park.SkyColor = new Color(0.65f, 0.85f, 0.75f);
            park.GroundColor = new Color(0.7f, 0.7f, 0.72f);
            park.RampColor = new Color(0.82f, 0.68f, 0.45f);
            park.WallColor = new Color(0.4f, 0.55f, 0.35f);
            park.DecorColors = new[] { new Color(0.2f, 0.6f, 0.25f), new Color(0.35f, 0.7f, 0.2f), new Color(0.15f, 0.45f, 0.2f) };
            park.WidthRange = new Vector2(22f, 34f);
            park.Density = 1.2f;

            var port = Create("Порт", ZoneLayout.Port, DecorStyle.Containers);
            port.SkyColor = new Color(0.75f, 0.72f, 0.68f);
            port.GroundColor = new Color(0.42f, 0.41f, 0.39f);
            port.RampColor = new Color(0.55f, 0.5f, 0.45f);
            port.RailColor = new Color(0.95f, 0.75f, 0.15f);
            port.WallColor = new Color(0.3f, 0.35f, 0.4f);
            port.DecorColors = new[] { new Color(0.8f, 0.25f, 0.2f), new Color(0.2f, 0.4f, 0.75f), new Color(0.9f, 0.6f, 0.15f), new Color(0.25f, 0.6f, 0.4f) };
            port.TerraceChance = 0.5f;
            port.FogStart = 50f;
            port.FogEnd = 160f;

            var neon = Create("Неоновый квартал", ZoneLayout.Neon, DecorStyle.NeonPillars);
            neon.SkyColor = new Color(0.06f, 0.05f, 0.14f);
            neon.GroundColor = new Color(0.14f, 0.14f, 0.2f);
            neon.RampColor = new Color(0.25f, 0.2f, 0.4f);
            neon.RailColor = new Color(1f, 0.2f, 0.7f);
            neon.ObstacleColor = new Color(0.7f, 0.3f, 1f);
            neon.BoosterColor = new Color(0.2f, 1f, 0.6f);
            neon.WallColor = new Color(0.1f, 0.08f, 0.16f);
            neon.DecorColors = new[] { new Color(1f, 0.2f, 0.7f), new Color(0.2f, 0.9f, 1f), new Color(0.7f, 0.3f, 1f) };
            neon.SunColor = new Color(0.6f, 0.55f, 0.9f);
            neon.SunIntensity = 0.45f;
            neon.FogStart = 40f;
            neon.FogEnd = 140f;
            neon.ValleyColor = new Color(0.03f, 0.03f, 0.08f);
            neon.BoosterChance = 0.55f;
            neon.Density = 1.3f;

            return new List<LocationPreset> { mountain, plaza, park, port, neon };
        }

        private static LocationPreset Create(string name, ZoneLayout layout, DecorStyle decor)
        {
            var preset = CreateInstance<LocationPreset>();
            preset.name = name;
            preset.DisplayName = name;
            preset.Layout = layout;
            preset.Decor = decor;
            return preset;
        }
    }
}
