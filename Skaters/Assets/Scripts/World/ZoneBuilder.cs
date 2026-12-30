using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Skaters
{
    /// <summary>
    /// Планировка зон локаций. Зона — площадка шириной width и длиной length в локальных координатах
    /// (x от -width/2 до width/2, z от 0 до length, пол на y = 0).
    ///
    /// Объекты расставляются рядами поперёк зоны. Ряд — это либо терраса во всю ширину (другой уровень
    /// высоты: заезд наверх, площадка, спуск по лестнице или спрыгивание с края), либо три колонки
    /// с отдельными объектами. В каждом ряду не больше одного непроезжаемого блока.
    /// </summary>
    public static class ZoneBuilder
    {
        private enum Feature
        {
            Empty,
            Kicker,
            Rail,
            Ledge,
            Funbox,
            Spine,
            Booster,
            Planter,
            SignHigh,
            SignLow,
            Stairs,
            ContainerRamp,
            Container,
            PipeRail,
            CurvedRail,
        }

        /// <summary>Вес каждого объекта для планировки: чем больше, тем чаще.</summary>
        private static readonly Dictionary<ZoneLayout, (Feature, float)[]> Weights = new Dictionary<ZoneLayout, (Feature, float)[]>
        {
            [ZoneLayout.Plaza] = new[]
            {
                (Feature.Stairs, 2f), (Feature.Ledge, 2f), (Feature.Rail, 1.5f), (Feature.Planter, 1f),
                (Feature.SignHigh, 1f), (Feature.Kicker, 1f), (Feature.Booster, 1f), (Feature.Empty, 0.6f),
            },
            [ZoneLayout.Skatepark] = new[]
            {
                (Feature.Kicker, 2.5f), (Feature.Funbox, 2f), (Feature.Rail, 1.5f), (Feature.Spine, 1.5f),
                (Feature.Ledge, 1f), (Feature.Booster, 1f), (Feature.Empty, 0.5f),
            },
            [ZoneLayout.Port] = new[]
            {
                (Feature.ContainerRamp, 2.5f), (Feature.Container, 1.2f), (Feature.PipeRail, 2f), (Feature.Booster, 1.5f),
                (Feature.Kicker, 1.5f), (Feature.SignHigh, 1f), (Feature.Empty, 0.5f),
            },
            [ZoneLayout.Neon] = new[]
            {
                (Feature.Booster, 2.5f), (Feature.SignLow, 2f), (Feature.Rail, 2f), (Feature.Kicker, 1.5f),
                (Feature.SignHigh, 1f), (Feature.Ledge, 1f), (Feature.Empty, 0.8f),
            },
            [ZoneLayout.Mountain] = new[]
            {
                (Feature.CurvedRail, 2.5f), (Feature.Kicker, 2f), (Feature.Spine, 1.5f), (Feature.Ledge, 1f),
                (Feature.Funbox, 1f), (Feature.Booster, 1f), (Feature.Empty, 1f),
            },
        };

        private static bool IsBlocking(Feature f) => f == Feature.Planter || f == Feature.Container;

        public static void Build(Transform root, LocationPreset loc, float width, float length)
        {
            float usableWidth = width;
            float sideInset = 0f;

            if (loc.Layout == ZoneLayout.Skatepark)
            {
                sideInset = BuildSideQuarterPipes(root, loc, width, length);
                usableWidth = width - sideInset * 2f;
            }

            float z = 8f;
            float gap = Mathf.Lerp(9f, 5f, Mathf.InverseLerp(0.5f, 1.5f, loc.Density));
            while (z < length - 10f)
            {
                float depth;
                bool bowls = loc.Layout == ZoneLayout.Mountain || loc.Layout == ZoneLayout.Skatepark;
                if (bowls && Random.value < 0.35f && length - z > BowlLength + 8f)
                {
                    depth = BuildBowl(root, loc, usableWidth, z);
                }
                else if (Random.value < loc.TerraceChance && length - z > 24f)
                {
                    depth = BuildTerrace(root, loc, usableWidth, z);
                }
                else
                {
                    depth = BuildRow(root, loc, usableWidth, z, length - 6f - z);
                }

                z += depth + gap + Random.Range(0f, 3f);
            }
        }

        // ---------- Ряд из трёх колонок ----------

        private static float BuildRow(Transform root, LocationPreset loc, float width, float z, float room)
        {
            const int columns = 3;
            float col = width / columns;
            float depth = 2f;
            bool blocked = false;

            for (int c = 0; c < columns; c++)
            {
                float x = -width / 2f + col * (c + 0.5f);
                Feature f = Pick(loc);
                if (Random.value < loc.BoosterChance * 0.3f) f = Feature.Booster;
                if (IsBlocking(f))
                {
                    if (blocked) f = Feature.Empty;
                    blocked = true;
                }

                depth = Mathf.Max(depth, BuildFeature(root, loc, f, x, z, col, room));
            }

            return depth;
        }

        private static Feature Pick(LocationPreset loc)
        {
            (Feature, float)[] table = Weights[loc.Layout];
            float total = 0f;
            foreach ((Feature _, float w) in table) total += w;
            float roll = Random.value * total;
            foreach ((Feature f, float w) in table)
            {
                roll -= w;
                if (roll <= 0f) return f;
            }
            return Feature.Empty;
        }

        /// <summary>Ставит объект в колонке и возвращает, сколько метров вдоль зоны он занял.</summary>
        private static float BuildFeature(Transform root, LocationPreset loc, Feature f, float x, float z, float col, float room)
        {
            float w = Mathf.Min(col - 1f, 5f);
            switch (f)
            {
                case Feature.Kicker:
                {
                    float radius = Random.Range(3.5f, 5.5f);
                    float angle = Random.Range(25f, 40f);
                    RampBuilder.Kicker(root, new Vector3(x, 0f, z), 0f, w, radius, angle, loc.RampColor);
                    return radius * Mathf.Sin(angle * Mathf.Deg2Rad);
                }

                case Feature.Rail:
                {
                    float len = Mathf.Min(Random.Range(6f, 10f), room);
                    float h = Random.Range(0.4f, 0.65f);
                    GrindRail.SpawnRail(root, new Vector3(x, h, z), new Vector3(x, h, z + len), loc.RailColor, h, loc.Layout == ZoneLayout.Neon);
                    return len;
                }

                case Feature.CurvedRail:
                {
                    // Дуга: начинается вдоль пути и плавно уводит вбок.
                    float len = Mathf.Min(Random.Range(9f, 14f), room);
                    float h = Random.Range(0.45f, 0.6f);
                    float bend = Mathf.Min(col * 0.3f, 2f) * (Random.value < 0.5f ? -1f : 1f);
                    const int parts = 9;
                    var points = new Vector3[parts + 1];
                    for (int i = 0; i <= parts; i++)
                    {
                        float t = i / (float)parts;
                        points[i] = new Vector3(x - bend / 2f + bend * Mathf.SmoothStep(0f, 1f, t), h, z + len * t);
                    }
                    GrindRail.SpawnRail(root, points, loc.RailColor, h);
                    return len;
                }

                case Feature.PipeRail:
                {
                    float len = Mathf.Min(Random.Range(8f, 14f), room);
                    float h = Random.Range(0.6f, 0.9f);
                    GrindRail.SpawnRail(root, new Vector3(x, h, z), new Vector3(x, h, z + len), loc.RailColor, h);
                    return len;
                }

                case Feature.Ledge:
                {
                    float len = Mathf.Min(Random.Range(5f, 9f), room);
                    BuildLedge(root, loc, x, z, len, 0.45f, 0.9f);
                    return len;
                }

                case Feature.Funbox:
                    return BuildFunbox(root, loc, x, z, w);

                case Feature.Spine:
                {
                    float radius = 3f;
                    float angle = 35f;
                    float run = radius * Mathf.Sin(angle * Mathf.Deg2Rad);
                    RampBuilder.Kicker(root, new Vector3(x, 0f, z), 0f, w, radius, angle, loc.RampColor);
                    RampBuilder.Kicker(root, new Vector3(x, 0f, z + run * 2f), 180f, w, radius, angle, loc.RampColor);
                    return run * 2f;
                }

                case Feature.Booster:
                    Booster.Spawn(root, new Vector3(x, 0f, z + 2f), 0f, Mathf.Min(w, 3f), 4f, loc.BoosterColor);
                    return 4f;

                case Feature.Planter:
                {
                    float h = Random.Range(0.5f, 0.9f);
                    Shapes.Solid(PrimitiveType.Cube, "Planter", root, new Vector3(x, h / 2f, z + 1f), new Vector3(w, h, 2f), loc.ObstacleColor, SurfaceKind.Obstacle);
                    Shapes.Create(PrimitiveType.Sphere, "Bush", root, new Vector3(x, h + 0.4f, z + 1f), new Vector3(w * 0.8f, 0.9f, 1.6f), new Color(0.25f, 0.55f, 0.25f));
                    return 2f;
                }

                case Feature.Container:
                {
                    Color color = loc.DecorColors[Random.Range(0, loc.DecorColors.Length)];
                    Shapes.Solid(PrimitiveType.Cube, "Container", root, new Vector3(x, 1.3f, z + 3f), new Vector3(Mathf.Min(w, 2.5f), 2.6f, 6f), color, SurfaceKind.Obstacle);
                    return 6f;
                }

                case Feature.ContainerRamp:
                    return BuildContainerRamp(root, loc, x, z, Mathf.Min(w, 2.5f), room);

                case Feature.SignHigh:
                    // Под этой вывеской проезжают присев.
                    BuildSign(root, loc, x, z, col, 1.5f);
                    return 1f;

                case Feature.SignLow:
                    // А под этой — только лёжа на доске.
                    BuildSign(root, loc, x, z, col, 1.05f);
                    return 1f;

                case Feature.Stairs:
                    return BuildStairsBlock(root, loc, x, z, w, room);
            }

            return 2f;
        }

        // ---------- Объекты ----------

        private const float BowlRadius = 4f;
        private const float BowlAngle = 60f;
        private const float BowlFlat = 9f;
        private const float BowlDeck = 2f;
        private static readonly Vector3 BowlLip = RampBuilder.Lip(BowlRadius, BowlAngle);
        private static float BowlBank => BowlLip.y / 0.25f;
        /// <summary>Чаша целиком: заезд, площадка, скат вниз, дно, скат вверх, площадка и место посадки.</summary>
        private static float BowlLength => BowlBank + BowlDeck * 2f + BowlLip.z * 2f + BowlFlat + 9f;

        /// <summary>
        /// Чаша: въезд с одного края, вылет с другого. По бокам дна тоже скаты, сбоку от чаши остаётся объезд.
        /// </summary>
        private static float BuildBowl(Transform root, LocationPreset loc, float width, float z)
        {
            float w = Mathf.Min(width * 0.6f, 14f);
            float x = (width - w) / 2f * (Random.value < 0.5f ? -1f : 1f);
            Color coping = new Color(0.8f, 0.8f, 0.85f);
            Color concrete = loc.GroundColor * 0.85f;
            float h = BowlLip.y;

            Shapes.SolidSlope("BowlBank", root, x, w, z, BowlBank, 0f, h, loc.RampColor);
            float bottom = z + BowlBank + BowlDeck + BowlLip.z;
            RampBuilder.Transition(root, new Vector3(x, 0f, bottom), 180f, w, BowlRadius, BowlAngle, BowlDeck, concrete, coping);
            float rise = bottom + BowlFlat;
            RampBuilder.Transition(root, new Vector3(x, 0f, rise), 0f, w, BowlRadius, BowlAngle, BowlDeck, concrete, coping);

            // Боковые скаты дна.
            foreach (float side in new[] { -1f, 1f })
            {
                RampBuilder.Transition(root, new Vector3(x + side * (w / 2f - BowlLip.z), 0f, bottom + BowlFlat / 2f), side * 90f,
                    BowlFlat, BowlRadius, BowlAngle, 0.4f, concrete, coping);
            }

            // Вылет через дальнюю площадку на землю за чашей.
            LaunchZone.Spawn(root, new Vector3(x, h, rise + BowlLip.z), w, BowlDeck + 5f, -h, 3.4f, 1.5f, w / 2f);
            return BowlLength;
        }

        private const float MiniRampRadius = 4f;
        private const float MiniRampAngle = 65f;
        private const float MiniRampFlat = 7f;
        private const float MiniRampDeck = 2.6f;
        private const float MiniRampWidth = 10f;

        /// <summary>
        /// Деревянный мини-рамп для заставки: два ската друг напротив друга, ровное дно между ними,
        /// наверху площадки с перилами. Ближняя площадка начинается в точке z.
        /// </summary>
        public static MiniRamp BuildMiniRamp(Transform root, float z)
        {
            var wood = new Color(0.84f, 0.68f, 0.42f);
            var concrete = new Color(0.52f, 0.49f, 0.44f);
            var steel = new Color(0.3f, 0.33f, 0.36f);
            Vector3 lip = RampBuilder.Lip(MiniRampRadius, MiniRampAngle);

            float bottom = z + MiniRampDeck + lip.z;
            float rise = bottom + MiniRampFlat;
            RampBuilder.Transition(root, new Vector3(0f, 0f, bottom), 180f, MiniRampWidth, MiniRampRadius, MiniRampAngle, MiniRampDeck, wood, steel);
            RampBuilder.Transition(root, new Vector3(0f, 0f, rise), 0f, MiniRampWidth, MiniRampRadius, MiniRampAngle, MiniRampDeck, wood, steel);
            Shapes.Create(PrimitiveType.Cube, "Flat", root, new Vector3(0f, 0.005f, (bottom + rise) / 2f), new Vector3(MiniRampWidth, 0.03f, MiniRampFlat), wood);
            for (int i = -1; i <= 1; i++)
            {
                Shapes.Create(PrimitiveType.Cube, "Seam", root, new Vector3(i * 2.5f, 0.022f, (bottom + rise) / 2f), new Vector3(0.03f, 0.01f, MiniRampFlat), wood * 0.75f);
            }

            float farLip = rise + lip.z;
            foreach (bool far in new[] { false, true })
            {
                float back = far ? farLip + MiniRampDeck : z;
                float edge = far ? farLip : z + MiniRampDeck;
                float middle = (back + edge) / 2f;

                // Серые боковины площадок.
                foreach (float side in new[] { -1f, 1f })
                {
                    Shapes.Create(PrimitiveType.Cube, "Side", root, new Vector3(side * (MiniRampWidth / 2f + 0.03f), lip.y / 2f - 0.02f, middle),
                        new Vector3(0.08f, lip.y, MiniRampDeck), concrete);
                    Fence(root, new Vector3(side * MiniRampWidth / 2f, lip.y, back), new Vector3(side * MiniRampWidth / 2f, lip.y, edge), steel);
                }
                Fence(root, new Vector3(-MiniRampWidth / 2f, lip.y, back), new Vector3(MiniRampWidth / 2f, lip.y, back), steel);
            }

            // С дальнего ската вылетают через его площадку и перила на дорогу.
            LaunchZone.Spawn(root, new Vector3(0f, lip.y, farLip), MiniRampWidth, MiniRampDeck + 7f, -lip.y, 5f, 1f, 6f);

            return new MiniRamp
            {
                DeckStart = z,
                LipZ = z + MiniRampDeck,
                Height = lip.y,
                BottomZ = bottom,
                Radius = MiniRampRadius,
                Angle = MiniRampAngle,
                EndZ = farLip + MiniRampDeck,
            };
        }

        /// <summary>Размеры мини-рампа вдоль z — по ним ходит и съезжает скейтер в заставке.</summary>
        public struct MiniRamp
        {
            public float DeckStart, LipZ, Height, BottomZ, Radius, Angle, EndZ;
        }

        /// <summary>Перила-ограждение с частыми стойками. Только картинка.</summary>
        private static void Fence(Transform root, Vector3 from, Vector3 to, Color color)
        {
            const float height = 0.95f;
            GrindRail.Tube(root, from + Vector3.up * height, to + Vector3.up * height, 0.09f, color, false, 0f);
            GrindRail.Tube(root, from + Vector3.up * 0.12f, to + Vector3.up * 0.12f, 0.06f, color, false, 0f);
            int posts = Mathf.Max(2, Mathf.RoundToInt(Vector3.Distance(from, to) / 0.45f));
            for (int i = 0; i <= posts; i++)
            {
                Vector3 p = Vector3.Lerp(from, to, i / (float)posts);
                Shapes.Create(PrimitiveType.Cube, "FencePost", root, p + Vector3.up * height / 2f, new Vector3(0.05f, height, 0.05f), color);
            }
        }

        /// <summary>Бортик (скамейка): на него запрыгивают и грайндят по обеим верхним кромкам.</summary>
        private static void BuildLedge(Transform root, LocationPreset loc, float x, float z, float length, float height, float depth)
        {
            GameObject ledge = Shapes.Solid(PrimitiveType.Cube, "Ledge", root,
                new Vector3(x, height / 2f, z + length / 2f), new Vector3(depth, height, length), loc.RampColor, SurfaceKind.Ground);
            foreach (float side in new[] { -1f, 1f })
            {
                Vector3 a = root.TransformPoint(new Vector3(x + side * depth / 2f, height, z));
                Vector3 b = root.TransformPoint(new Vector3(x + side * depth / 2f, height, z + length));
                GrindRail.Register(ledge, a, b);
            }
        }

        /// <summary>Фанбокс: заезд, площадка с перилами наверху, съезд.</summary>
        private static float BuildFunbox(Transform root, LocationPreset loc, float x, float z, float w)
        {
            const float h = 0.8f;
            const float bank = 3f;
            float top = Random.Range(4f, 7f);
            Shapes.SolidSlope("BankUp", root, x, w, z, bank, 0f, h, loc.RampColor);
            Shapes.Solid(PrimitiveType.Cube, "Top", root, new Vector3(x, h / 2f, z + bank + top / 2f), new Vector3(w, h, top), loc.RampColor, SurfaceKind.Ground);
            Shapes.SolidSlope("BankDown", root, x, w, z + bank + top, bank, h, 0f, loc.RampColor);
            GrindRail.SpawnRail(root, new Vector3(x, h + 0.45f, z + bank + 0.5f), new Vector3(x, h + 0.45f, z + bank + top - 0.5f), loc.RailColor, 0.45f);
            return bank * 2f + top;
        }

        /// <summary>Контейнер с заездом на крышу: ехать поверху и спрыгнуть с края.</summary>
        private static float BuildContainerRamp(Transform root, LocationPreset loc, float x, float z, float w, float room)
        {
            const float h = 2.6f;
            float bank = h / 0.3f;
            float len = Mathf.Min(Random.Range(10f, 14f), Mathf.Max(6f, room - bank));
            Color color = loc.DecorColors[Random.Range(0, loc.DecorColors.Length)];
            Shapes.SolidSlope("Ramp", root, x, w, z, bank, 0f, h, loc.RampColor);
            Shapes.Solid(PrimitiveType.Cube, "Container", root, new Vector3(x, h / 2f, z + bank + len / 2f), new Vector3(w, h, len), color, SurfaceKind.Ground);
            return bank + len;
        }

        /// <summary>Вывеска на столбах поперёк колонки. bottom — высота нижнего края.</summary>
        private static void BuildSign(Transform root, LocationPreset loc, float x, float z, float col, float bottom)
        {
            const float thick = 0.35f;
            Color color = loc.ObstacleColor;
            var sign = Shapes.Solid(PrimitiveType.Cube, "Sign", root, new Vector3(x, bottom + thick / 2f, z), new Vector3(col, thick, 0.25f), color, SurfaceKind.Obstacle);
            if (loc.Layout == ZoneLayout.Neon)
            {
                Shapes.CreateGlowing(PrimitiveType.Cube, "Glow", sign.transform, new Vector3(0f, 0f, -0.55f), new Vector3(0.95f, 0.5f, 0.1f), loc.RailColor);
            }
            foreach (float side in new[] { -1f, 1f })
            {
                Shapes.Solid(PrimitiveType.Cube, "Post", root, new Vector3(x + side * (col / 2f - 0.1f), (bottom + thick) / 2f, z),
                    new Vector3(0.15f, bottom + thick, 0.15f), color * 0.7f, SurfaceKind.Obstacle);
            }
        }

        /// <summary>Заезд на возвышение и лестница вниз с перилами посередине — классика площадей.</summary>
        private static float BuildStairsBlock(Transform root, LocationPreset loc, float x, float z, float w, float room)
        {
            const float stepRise = 0.3f;
            const float stepRun = 0.7f;
            int steps = Random.Range(3, 6);
            float h = steps * stepRise;
            float bank = h / 0.25f;
            float top = 3f;
            float total = bank + top + steps * stepRun;
            if (total > room) return 2f;

            Shapes.SolidSlope("Bank", root, x, w, z, bank, 0f, h, loc.RampColor);
            Shapes.Solid(PrimitiveType.Cube, "Landing", root, new Vector3(x, h / 2f, z + bank + top / 2f), new Vector3(w, h, top), loc.RampColor, SurfaceKind.Ground);

            float z0 = z + bank + top;
            for (int i = 0; i < steps; i++)
            {
                float sh = h - (i + 1) * stepRise;
                if (sh <= 0.01f) break;
                Shapes.Solid(PrimitiveType.Cube, "Step", root, new Vector3(x, sh / 2f, z0 + stepRun * (i + 0.5f)), new Vector3(w, sh, stepRun), loc.RampColor, SurfaceKind.Ground);
            }

            const float railHeight = 0.7f;
            GrindRail.SpawnRail(root, new Vector3(x, h + railHeight, z0 - 0.5f), new Vector3(x, railHeight, z0 + steps * stepRun + 0.3f), loc.RailColor, railHeight);
            return total;
        }

        /// <summary>
        /// Терраса во всю ширину: пологий заезд, верхний уровень с объектами и съезд.
        /// Съезд — лестница с перилами, обрыв с краем для спрыгивания или бэнк вниз.
        /// </summary>
        private static float BuildTerrace(Transform root, LocationPreset loc, float width, float z)
        {
            float h = Random.Range(1.2f, 2.4f);
            float bank = h / 0.25f;
            float top = Random.Range(10f, 16f);
            float zTop = z + bank;

            // Заезд не во всю ширину: сбоку остаётся проезд внизу.
            float rampWidth = width * Random.Range(0.55f, 0.75f);
            float side = Random.value < 0.5f ? -1f : 1f;
            float cx = side * (width - rampWidth) / 2f;

            Shapes.SolidSlope("TerraceBank", root, cx, rampWidth, z, bank, 0f, h, loc.RampColor);
            Shapes.Solid(PrimitiveType.Cube, "Terrace", root, new Vector3(cx, h / 2f, zTop + top / 2f), new Vector3(rampWidth, h, top), loc.RampColor * 0.95f, SurfaceKind.Ground);

            // На террасе — бортик или перила вдоль.
            if (Random.value < 0.5f)
                BuildLedge(root, loc, cx, zTop + 2f, top - 4f, 0.4f, 0.8f);
            else
                GrindRail.SpawnRail(root, new Vector3(cx, h + 0.5f, zTop + 2f), new Vector3(cx, h + 0.5f, zTop + top - 2f), loc.RailColor, 0.5f);

            // Край террасы со стороны нижнего проезда — грайндовый.
            float edgeX = cx - side * rampWidth / 2f;
            GameObject edgeOwner = new GameObject("TerraceEdge");
            edgeOwner.transform.SetParent(root, false);
            GrindRail.Register(edgeOwner, root.TransformPoint(new Vector3(edgeX, h, zTop)), root.TransformPoint(new Vector3(edgeX, h, zTop + top)));

            float end = zTop + top;
            switch (Random.Range(0, 3))
            {
                case 0:
                    // Обрыв: просто спрыгнуть вниз.
                    return end - z;

                case 1:
                {
                    // Бэнк вниз.
                    float down = h / 0.25f;
                    Shapes.SolidSlope("TerraceDown", root, cx, rampWidth, end, down, h, 0f, loc.RampColor);
                    return end + down - z;
                }

                default:
                {
                    // Лестница вниз с перилами.
                    const float stepRun = 0.7f;
                    int steps = Mathf.CeilToInt(h / 0.3f);
                    float rise = h / steps;
                    for (int i = 0; i < steps - 1; i++)
                    {
                        float sh = h - (i + 1) * rise;
                        Shapes.Solid(PrimitiveType.Cube, "Step", root, new Vector3(cx, sh / 2f, end + stepRun * (i + 0.5f)), new Vector3(rampWidth, sh, stepRun), loc.RampColor, SurfaceKind.Ground);
                    }
                    GrindRail.SpawnRail(root, new Vector3(cx, h + 0.7f, end - 0.5f), new Vector3(cx, 0.7f, end + steps * stepRun + 0.3f), loc.RailColor, 0.7f);
                    return end + steps * stepRun - z;
                }
            }
        }

        /// <summary>Квотерпайпы вдоль обеих стен скейт-парка. Возвращает, сколько ширины они заняли с каждой стороны.</summary>
        private static float BuildSideQuarterPipes(Transform root, LocationPreset loc, float width, float length)
        {
            const float radius = 3f;
            const float deck = 1.5f;
            const float section = 10f;
            float inset = radius + deck;
            int count = Mathf.FloorToInt((length - 4f) / section);
            Color coping = new Color(0.8f, 0.8f, 0.85f);

            foreach (float side in new[] { -1f, 1f })
            {
                float x = side * (width / 2f - inset);
                for (int i = 0; i < count; i++)
                {
                    float z = 2f + section * (i + 0.5f);
                    RampBuilder.QuarterPipe(root, new Vector3(x, 0f, z), side * 90f, section, radius, deck, loc.RampColor, coping);
                }
            }

            return inset;
        }

        // ---------- Окружение за стенами ----------

        public static void SpawnDecor(Transform parent, LocationPreset loc, float width, float zFrom, float zTo)
        {
            if (loc.DecorColors == null || loc.DecorColors.Length == 0) return;

            int count = Mathf.Max(1, Mathf.RoundToInt((zTo - zFrom) / 10f));
            foreach (float side in new[] { -1f, 1f })
            {
                for (int i = 0; i < count; i++)
                {
                    float z = Mathf.Lerp(zFrom, zTo, (i + Random.Range(0.2f, 0.8f)) / count);
                    float x = side * (width / 2f + Random.Range(3.5f, 8f));
                    var item = new GameObject("Decor").transform;
                    item.SetParent(parent, false);
                    item.localPosition = new Vector3(x, 0f, z);
                    Color color = loc.DecorColors[Random.Range(0, loc.DecorColors.Length)];
                    SpawnDecorItem(loc.Decor, item, (int)side, color);
                }
            }
        }

        private static void SpawnDecorItem(DecorStyle style, Transform parent, int side, Color color)
        {
            switch (style)
            {
                case DecorStyle.Buildings:
                {
                    float h = Random.Range(6f, 18f);
                    float w = Random.Range(4f, 7f);
                    Shapes.Create(PrimitiveType.Cube, "Building", parent, new Vector3(0f, h / 2f, 0f), new Vector3(w, h, Random.Range(6f, 10f)), color);
                    break;
                }

                case DecorStyle.Trees:
                {
                    float trunk = Random.Range(1.5f, 3f);
                    float crown = Random.Range(2.5f, 4f);
                    Shapes.Create(PrimitiveType.Cylinder, "Trunk", parent, new Vector3(0f, trunk / 2f, 0f), new Vector3(0.35f, trunk / 2f, 0.35f), new Color(0.4f, 0.28f, 0.18f));
                    Shapes.Create(PrimitiveType.Sphere, "Crown", parent, new Vector3(0f, trunk + crown * 0.4f, 0f), Vector3.one * crown, color);
                    break;
                }

                case DecorStyle.Containers:
                {
                    int stack = Random.Range(1, 4);
                    for (int i = 0; i < stack; i++)
                    {
                        Shapes.Create(PrimitiveType.Cube, "Container", parent, new Vector3(0f, 1.3f * i + 0.65f, 0f), new Vector3(2.4f, 1.3f, 6f),
                            Color.Lerp(color, Color.white, i * 0.12f));
                    }
                    if (Random.value < 0.2f)
                    {
                        var crane = new Color(0.95f, 0.75f, 0.1f);
                        Shapes.Create(PrimitiveType.Cube, "CraneMast", parent, new Vector3(0f, 8f, 0f), new Vector3(0.6f, 16f, 0.6f), crane);
                        Shapes.Create(PrimitiveType.Cube, "CraneArm", parent, new Vector3(-side * 4f, 15.5f, 0f), new Vector3(10f, 0.5f, 0.5f), crane);
                    }
                    break;
                }

                case DecorStyle.Pines:
                {
                    if (Random.value < 0.25f)
                    {
                        float size = Random.Range(1.5f, 3.5f);
                        var rock = Shapes.Create(PrimitiveType.Cube, "Rock", parent, new Vector3(0f, size * 0.25f, 0f),
                            new Vector3(size, size * 0.8f, size * 1.2f), new Color(0.45f, 0.45f, 0.42f));
                        rock.transform.localRotation = Quaternion.Euler(Random.Range(-20f, 20f), Random.Range(0f, 90f), Random.Range(-20f, 20f));
                        break;
                    }

                    float tall = Random.Range(6f, 11f);
                    float wide = tall * 0.45f;
                    Shapes.Create(PrimitiveType.Cylinder, "Trunk", parent, new Vector3(0f, tall * 0.1f, 0f), new Vector3(0.4f, tall * 0.1f, 0.4f), new Color(0.35f, 0.25f, 0.17f));
                    for (int i = 0; i < 3; i++)
                    {
                        float k = 1f - i * 0.26f;
                        Shapes.CreateCone("Needles", parent, new Vector3(0f, tall * (0.16f + 0.24f * i), 0f), new Vector3(wide * k, tall * 0.4f, wide * k), color);
                    }
                    break;
                }

                case DecorStyle.NeonPillars:
                {
                    float h = Random.Range(5f, 14f);
                    Shapes.Create(PrimitiveType.Cube, "Tower", parent, new Vector3(0f, h / 2f, 0f), new Vector3(3f, h, 3f), new Color(0.08f, 0.07f, 0.12f));
                    Shapes.CreateGlowing(PrimitiveType.Cube, "NeonStrip", parent, new Vector3(-side * 1.51f, h * 0.5f, 0f), new Vector3(0.05f, h * 0.9f, 0.3f), color);
                    Shapes.CreateGlowing(PrimitiveType.Cube, "NeonTop", parent, new Vector3(0f, h + 0.1f, 0f), new Vector3(3.1f, 0.2f, 3.1f), color);
                    break;
                }
            }
        }
    }
}
