using UnityEngine;

namespace Skaters
{
    /// <summary>Чем кусок уровня отличается от обычной дороги.</summary>
    public enum GapKind
    {
        None,
        /// <summary>Пропасть: трамплин посередине, мост с одной стороны, провод ЛЭП с другой.</summary>
        Chasm,
        /// <summary>Обрыв: прыжок вниз на участок, который может быть ниже на 50 метров.</summary>
        Drop,
        /// <summary>Рампа, которая подбрасывает вверх на участок, который может быть выше на 50 метров.</summary>
        Lift,
    }

    /// <summary>
    /// Пропасти, обрывы и взлёты. Размеры считаются из траектории прыжка (LaunchZone):
    /// сначала перепад высоты, из него время полёта, а из времени — расстояние до посадки.
    /// Координаты локальные: y = 0 — уровень, с которого скейтер подъезжает, z — вдоль пути.
    /// </summary>
    public static class GapBuilder
    {
        // Участок разгона перед краем.
        private const float Runway = 28f;

        private const float DropSpeed = 15f;
        private const float DropClearance = 1.5f;
        private const float LandingRadius = 16f;
        private const float LandingAngle = 45f;
        private const float LandingTouchAngle = 25f;
        private const float DropRunout = 24f;

        private const float LiftSpeed = 10f;
        private const float LiftClearance = 4f;
        private const float LiftRadius = 7f;
        private const float LiftAngle = 50f;
        private const float LiftLandingDepth = 7f;
        private const float LiftRunout = 26f;

        private const float KickerRadius = 10f;
        private const float KickerAngle = 30f;
        private const float ChasmLandingDepth = 7f;
        private const float ChasmRunout = 24f;

        private const float WireDeck = 2.2f;

        /// <summary>Ширина самой пропасти от края до края.</summary>
        public static float VoidLength(GapKind kind, float rise, float chasmWidth)
        {
            switch (kind)
            {
                case GapKind.Drop: return DropFlight(rise) + TouchOffset - LandingRun;
                case GapKind.Lift: return LiftFlight(rise) - LiftLandingDepth;
                default: return chasmWidth;
            }
        }

        public static float TotalLength(GapKind kind, float rise, float chasmWidth)
        {
            float runout = kind == GapKind.Drop ? LandingRun + DropRunout : kind == GapKind.Lift ? LiftRunout : ChasmRunout;
            return Runway + VoidLength(kind, rise, chasmWidth) + runout;
        }

        private static float LandingRun => RampBuilder.Lip(LandingRadius, LandingAngle).z;
        /// <summary>Место касания на посадочном склоне: высота и расстояние от низа склона.</summary>
        private static Vector3 Touch => RampBuilder.Lip(LandingRadius, LandingTouchAngle);
        private static float TouchOffset => Touch.z;

        private static float DropFlight(float rise) =>
            DropSpeed * LaunchZone.FlightTime(rise + Touch.y, DropClearance, Physics.gravity.magnitude, out _);

        private static float LiftFlight(float rise) =>
            LiftSpeed * LaunchZone.FlightTime(rise - RampBuilder.Lip(LiftRadius, LiftAngle).y, LiftClearance, Physics.gravity.magnitude, out _);

        public static void Build(Transform root, LocationPreset loc, GapKind kind, float width, float rise, float chasmWidth, float baseHeight)
        {
            float gap = VoidLength(kind, rise, chasmWidth);
            float far = Runway + gap;
            float total = TotalLength(kind, rise, chasmWidth);

            LevelGenerator.BuildGround(root, loc, width, 0f, Runway, 0f, baseHeight, true);
            LevelGenerator.BuildGround(root, loc, width, far, total - far, rise, baseHeight, true);
            EdgeStripe(root, width, Runway - 0.3f, 0f);

            // Сторона, где стоит ЛЭП.
            float wireSide = Random.value < 0.5f ? -1f : 1f;
            switch (kind)
            {
                case GapKind.Chasm: BuildChasm(root, loc, width, rise, gap, far, baseHeight, wireSide); break;
                case GapKind.Drop: BuildDrop(root, loc, width, rise, far, baseHeight, wireSide); break;
                case GapKind.Lift: BuildLift(root, loc, width, rise); break;
            }
        }

        // ---------- Пропасть ----------

        private static void BuildChasm(Transform root, LocationPreset loc, float width, float rise, float gap, float far, float baseHeight, float wireSide)
        {
            float half = width / 2f;

            // Трамплин посередине: ускоритель, рампа, посадка на той стороне.
            Vector3 lip = RampBuilder.Lip(KickerRadius, KickerAngle);
            float kickerWidth = width - 11f;
            RampBuilder.Kicker(root, new Vector3(0f, 0f, Runway - lip.z), 0f, kickerWidth, KickerRadius, KickerAngle, loc.RampColor);
            Booster.Spawn(root, new Vector3(0f, 0f, Runway - lip.z - 9f), 0f, Mathf.Min(kickerWidth, 4f), 5f, loc.BoosterColor);
            Chevrons(root, 0f, Runway - lip.z - 18f, loc.AccentColor);
            float distance = gap + ChasmLandingDepth;
            LaunchZone.Spawn(root, new Vector3(0f, lip.y, Runway), kickerWidth, distance, rise - lip.y, Mathf.Max(4.5f, distance * 0.18f), 8f, half - 2.5f);

            // Мост: спокойный путь без очков.
            float bridgeX = -wireSide * (half - 2.5f);
            const float bridgeWidth = 4f;
            Shapes.SolidSlope("Bridge", root, bridgeX, bridgeWidth, Runway - 0.2f, gap + 0.4f, 0f, rise, new Color(0.5f, 0.36f, 0.22f));
            foreach (float side in new[] { -1f, 1f })
            {
                float x = bridgeX + side * (bridgeWidth / 2f - 0.1f);
                var a = new Vector3(x, 0f, Runway);
                var b = new Vector3(x, rise, far);
                GrindRail.Tube(root, a + Vector3.up, b + Vector3.up, 0.12f, new Color(0.42f, 0.3f, 0.18f), false, 0f);
                int posts = Mathf.CeilToInt(gap / 3f);
                for (int i = 0; i <= posts; i++)
                {
                    Shapes.Create(PrimitiveType.Cube, "BridgePost", root, Vector3.Lerp(a, b, i / (float)posts) + Vector3.up * 0.5f,
                        new Vector3(0.12f, 1f, 0.12f), new Color(0.42f, 0.3f, 0.18f));
                }
            }

            // Провода: заезд на помост, два пролёта, между ними вышка.
            float wireX = wireSide * (half - 2f);
            var start = new Vector3(wireX, WireDeck + 0.05f, Runway - 1.5f);
            var end = new Vector3(wireX, rise + 1f, far + 6f);
            Vector3 middle = Vector3.Lerp(start, end, 0.5f) + Vector3.up * 0.6f;
            WireRamp(root, loc, wireX);
            float valley = LevelGenerator.ValleyY - baseHeight;
            Pylon(root, new Vector3(wireX, start.y, Runway - 0.2f), 0f);
            Pylon(root, middle, valley);
            Pylon(root, new Vector3(wireX, end.y, end.z + 0.6f), rise);
            Wire(root, start, middle + Vector3.back, 0.9f);
            Wire(root, middle + Vector3.forward, end, 0.9f);
        }

        // ---------- Обрыв вниз ----------

        private static void BuildDrop(Transform root, LocationPreset loc, float width, float rise, float far, float baseHeight, float wireSide)
        {
            float half = width / 2f;
            Chevrons(root, 0f, Runway - 16f, loc.AccentColor);
            Chevrons(root, 0f, Runway - 8f, loc.AccentColor);
            LaunchZone.Spawn(root, new Vector3(0f, 0f, Runway), width, DropFlight(rise), rise + Touch.y, DropClearance, 1f, half - 2.5f);

            // Посадочный склон: крутой сверху, плавно выходит на ровное.
            float bottom = far + LandingRun;
            RampBuilder.Kicker(root, new Vector3(0f, rise, bottom), 180f, width, LandingRadius, LandingAngle, loc.RampColor);

            // Провод вниз с одной стороны. Провисает так, чтобы к концу почти выровняться.
            float wireX = wireSide * (half - 2f);
            var start = new Vector3(wireX, WireDeck + 0.05f, Runway - 1.5f);
            var end = new Vector3(wireX, rise + 1.3f, bottom + 7f);
            WireRamp(root, loc, wireX);
            Pylon(root, new Vector3(wireX, start.y, Runway - 0.2f), 0f);
            Pylon(root, new Vector3(wireX, end.y, end.z + 0.6f), rise);
            Wire(root, start, end, (start.y - end.y) * 0.15f);
        }

        // ---------- Взлёт вверх ----------

        private static void BuildLift(Transform root, LocationPreset loc, float width, float rise)
        {
            Vector3 lip = RampBuilder.Lip(LiftRadius, LiftAngle);
            float foot = Runway - lip.z;
            RampBuilder.Kicker(root, new Vector3(0f, 0f, foot), 0f, width, LiftRadius, LiftAngle, loc.RampColor);

            // Ускорители во всю ширину: без разгона наверх не попасть.
            float col = width / 3f;
            for (int i = -1; i <= 1; i++)
            {
                Booster.Spawn(root, new Vector3(i * col, 0f, foot - 7f), 0f, col - 1f, 5f, loc.BoosterColor);
                Chevrons(root, i * col, foot - 15f, loc.AccentColor);
            }

            LaunchZone.Spawn(root, new Vector3(0f, lip.y, Runway), width, LiftFlight(rise), rise - lip.y, LiftClearance, 4f, width / 2f - 2.5f);
        }

        // ---------- Детали ----------

        /// <summary>Красная полоса у края: дальше земли нет.</summary>
        private static void EdgeStripe(Transform root, float width, float z, float y)
        {
            Shapes.CreateGlowing(PrimitiveType.Cube, "Edge", root, new Vector3(0f, y + 0.012f, z), new Vector3(width, 0.02f, 0.35f), new Color(0.9f, 0.18f, 0.12f));
        }

        /// <summary>Стрелки на земле: сюда можно прыгать.</summary>
        private static void Chevrons(Transform root, float x, float z, Color color)
        {
            for (int i = 0; i < 2; i++)
            {
                foreach (float side in new[] { -1f, 1f })
                {
                    GameObject bar = Shapes.Create(PrimitiveType.Cube, "Chevron", root,
                        new Vector3(x + side * 0.6f, 0.012f, z + i * 1.6f), new Vector3(0.3f, 0.02f, 1.7f), color);
                    bar.transform.localRotation = Quaternion.Euler(0f, -side * 45f, 0f);
                }
            }
        }

        /// <summary>Заезд и помост, с которого скейт попадает прямо на провод.</summary>
        private static void WireRamp(Transform root, LocationPreset loc, float x)
        {
            const float width = 3f;
            const float bank = WireDeck / 0.25f;
            const float deck = 4f;
            float z = Runway - deck - bank;
            Shapes.SolidSlope("WireBank", root, x, width, z, bank, 0f, WireDeck, loc.RampColor);
            Shapes.Solid(PrimitiveType.Cube, "WireDeck", root, new Vector3(x, WireDeck / 2f, Runway - deck / 2f), new Vector3(width, WireDeck, deck), loc.RampColor, SurfaceKind.Ground);
        }

        private static void Wire(Transform root, Vector3 from, Vector3 to, float sag)
        {
            GrindRail.SpawnWire(root, from, to, sag, new Color(0.12f, 0.12f, 0.14f));
            // Верхние провода — только для вида.
            foreach (float side in new[] { -1f, 1f })
            {
                Vector3 shift = new Vector3(side * 2.4f, 6f, 0f);
                const int parts = 8;
                Vector3 previous = from + shift;
                for (int i = 1; i <= parts; i++)
                {
                    float t = i / (float)parts;
                    Vector3 point = Vector3.Lerp(from, to, t) + shift + Vector3.down * (4f * sag * t * (1f - t));
                    GrindRail.Tube(root, previous, point, 0.05f, new Color(0.12f, 0.12f, 0.14f), false, 0f);
                    previous = point;
                }
            }
        }

        /// <summary>
        /// Вышка ЛЭП в виде ворот: скейтер едет по нижнему проводу между её опорами.
        /// wire — точка, где проходит провод, ground — высота, на которой стоят опоры.
        /// </summary>
        private static void Pylon(Transform root, Vector3 wire, float ground)
        {
            var steel = new Color(0.55f, 0.58f, 0.6f);
            const float top = 7.5f;
            float height = wire.y + top - ground;
            float foot = 1.7f + height * 0.02f;

            foreach (float side in new[] { -1f, 1f })
            {
                var low = new Vector3(wire.x + side * foot, ground, wire.z);
                var high = new Vector3(wire.x + side * 1.6f, wire.y + top, wire.z);
                GrindRail.Tube(root, low, high, 0.22f, steel, false, 0f);
                GrindRail.Tube(root, high + Vector3.down * 1.5f, new Vector3(wire.x + side * 3.2f, wire.y + 6f, wire.z), 0.14f, steel, false, 0f);
                // Изолятор под верхним проводом.
                Shapes.Create(PrimitiveType.Cylinder, "Insulator", root, new Vector3(wire.x + side * 2.4f, wire.y + 6.2f, wire.z), new Vector3(0.18f, 0.25f, 0.18f), new Color(0.45f, 0.2f, 0.12f));
            }

            // Перекладины и раскосы ниже провода, чтобы не мешать ехать.
            GrindRail.Tube(root, new Vector3(wire.x - 3.2f, wire.y + 6.5f, wire.z), new Vector3(wire.x + 3.2f, wire.y + 6.5f, wire.z), 0.18f, steel, false, 0f);
            float under = wire.y - 0.25f;
            if (under - ground > 0.8f)
            {
                GrindRail.Tube(root, new Vector3(wire.x - 1.7f, under, wire.z), new Vector3(wire.x + 1.7f, under, wire.z), 0.18f, steel, false, 0f);
                int braces = Mathf.Clamp(Mathf.FloorToInt((under - ground) / 4f), 0, 10);
                for (int i = 0; i < braces; i++)
                {
                    float y = under - i * 4f;
                    float s = i % 2 == 0 ? 1f : -1f;
                    GrindRail.Tube(root, new Vector3(wire.x - s * 1.7f, y, wire.z), new Vector3(wire.x + s * 1.8f, y - 4f, wire.z), 0.1f, steel, false, 0f);
                }
            }

            // Красный огонь на верхушке.
            Shapes.CreateGlowing(PrimitiveType.Sphere, "Beacon", root, new Vector3(wire.x, wire.y + 6.8f, wire.z), Vector3.one * 0.35f, new Color(1f, 0.15f, 0.1f));
        }
    }
}
