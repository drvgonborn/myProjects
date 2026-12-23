using System.Collections.Generic;
using UnityEngine;

namespace Skaters
{
    /// <summary>
    /// Бесконечная трасса: добавляет куски впереди скейтера и удаляет те, что остались позади.
    /// </summary>
    public class TrackGenerator : MonoBehaviour
    {
        public const int LaneCount = 3;
        public const float LaneWidth = 2.5f;
        public static float RoadHalfWidth => (LaneCount * LaneWidth + 1f) / 2f;

        public Transform Player;
        public float SegmentLength = 20f;
        public int SegmentsAhead = 8;
        public int SafeSegments = 2;
        public float RemoveBehindDistance = 30f;

        private readonly Queue<GameObject> segments = new Queue<GameObject>();
        private int nextIndex;

        private static readonly Color RoadColor = new Color(0.32f, 0.32f, 0.36f);
        private static readonly Color LineColor = new Color(0.9f, 0.9f, 0.9f);
        private static readonly Color[] DecorColors =
        {
            new Color(0.55f, 0.35f, 0.85f),
            new Color(0.2f, 0.75f, 0.55f),
            new Color(0.95f, 0.5f, 0.3f),
        };

        public static float LaneToX(int lane) => (lane - (LaneCount - 1) / 2) * LaneWidth;

        private void Start()
        {
            for (int i = 0; i < SegmentsAhead; i++)
            {
                SpawnSegment();
            }
        }

        private void Update()
        {
            if (Player == null)
            {
                return;
            }

            float playerZ = Player.position.z;
            while (nextIndex * SegmentLength < playerZ + SegmentsAhead * SegmentLength)
            {
                SpawnSegment();
            }

            while (segments.Count > 0)
            {
                GameObject oldest = segments.Peek();
                if (oldest.transform.position.z + SegmentLength > playerZ - RemoveBehindDistance)
                {
                    break;
                }

                Destroy(segments.Dequeue());
            }
        }

        private void SpawnSegment()
        {
            var segment = new GameObject("Segment " + nextIndex);
            segment.transform.SetParent(transform, false);
            segment.transform.localPosition = new Vector3(0f, 0f, nextIndex * SegmentLength);

            float roadWidth = LaneCount * LaneWidth + 1f;
            Shapes.Create(PrimitiveType.Cube, "Road", segment.transform,
                new Vector3(0f, -0.1f, SegmentLength / 2f), new Vector3(roadWidth, 0.2f, SegmentLength), RoadColor);

            for (int lane = 0; lane < LaneCount - 1; lane++)
            {
                float x = LaneToX(lane) + LaneWidth / 2f;
                Shapes.Create(PrimitiveType.Cube, "Line", segment.transform,
                    new Vector3(x, 0.01f, SegmentLength / 2f), new Vector3(0.08f, 0.02f, SegmentLength * 0.9f), LineColor);
            }

            SpawnDecor(segment.transform, roadWidth);

            if (nextIndex >= SafeSegments)
            {
                SpawnObstacleRow(segment.transform, SegmentLength * 0.25f, roadWidth);
                SpawnObstacleRow(segment.transform, SegmentLength * 0.75f, roadWidth);
            }

            segments.Enqueue(segment);
            nextIndex++;
        }

        private static void SpawnDecor(Transform segment, float roadWidth)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                float height = Random.Range(2f, 7f);
                Color color = DecorColors[Random.Range(0, DecorColors.Length)];
                Shapes.Create(PrimitiveType.Cube, "Decor", segment,
                    new Vector3(side * (roadWidth / 2f + 2f), height / 2f, Random.Range(2f, 18f)),
                    new Vector3(2f, height, 2f), color);
            }
        }

        /// <summary>
        /// Ряд препятствий поперёк трассы. Хотя бы одна полоса всегда остаётся без высокого блока.
        /// Иногда вместо ряда ставится перекладина во всю ширину: под ней нужно присесть.
        /// </summary>
        private static void SpawnObstacleRow(Transform segment, float z, float roadWidth)
        {
            if (Random.value < 0.12f)
            {
                Obstacle.Spawn(ObstacleKind.WideBar, segment, new Vector3(0f, 0f, z), roadWidth);
                return;
            }

            var kinds = new ObstacleKind?[LaneCount];
            int highCount = 0;

            for (int lane = 0; lane < LaneCount; lane++)
            {
                float roll = Random.value;
                if (roll < 0.42f) kinds[lane] = null;
                else if (roll < 0.64f) kinds[lane] = ObstacleKind.Low;
                else if (roll < 0.78f) { kinds[lane] = ObstacleKind.High; highCount++; }
                else if (roll < 0.88f) kinds[lane] = ObstacleKind.Bar;
                else kinds[lane] = ObstacleKind.Ramp;
            }

            if (highCount == LaneCount)
            {
                kinds[Random.Range(0, LaneCount)] = null;
            }

            for (int lane = 0; lane < LaneCount; lane++)
            {
                if (kinds[lane].HasValue)
                {
                    Obstacle.Spawn(kinds[lane].Value, segment, new Vector3(LaneToX(lane), 0f, z), roadWidth);
                }
            }
        }
    }
}
