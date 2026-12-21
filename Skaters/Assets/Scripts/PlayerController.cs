using System.Collections.Generic;
using UnityEngine;

namespace Skaters
{
    /// <summary>
    /// Скейтер: едет вперёд, переключает полосы, прыгает и делает трюки в воздухе.
    /// Трюк нужно закончить до приземления, иначе скейтер падает.
    /// Очки за трюки начисляются при чистом приземлении, за несколько трюков в одном прыжке — с множителем.
    /// </summary>
    public class PlayerController : MonoBehaviour
    {
        [Header("Скорость")]
        public float StartSpeed = 12f;
        public float MaxSpeed = 30f;
        public float Acceleration = 0.25f;

        [Header("Движение")]
        public float LaneChangeSpeed = 14f;
        public float JumpVelocity = 10f;
        public float RampJumpVelocity = 14f;
        public float Gravity = -25f;

        private static readonly Vector3 HalfExtents = new Vector3(0.4f, 0.8f, 0.6f);

        public float Speed { get; private set; }
        public bool Grounded { get; private set; } = true;
        public bool Crashed { get; private set; }

        /// <summary>Вызывается при чистом приземлении с трюками: подпись и очки.</summary>
        public System.Action<string, int> TricksLanded;
        /// <summary>Вызывается при падении: причина.</summary>
        public System.Action<string> Crash;

        private int lane = 1;
        private float verticalVelocity;

        private Transform visual;
        private Transform board;
        private Transform body;

        private Trick currentTrick;
        private float trickTime;
        private readonly List<Trick> jumpTricks = new List<Trick>();

        private void Awake()
        {
            Speed = StartSpeed;
            BuildVisual();
        }

        private void BuildVisual()
        {
            visual = new GameObject("Visual").transform;
            visual.SetParent(transform, false);

            board = new GameObject("Board").transform;
            board.SetParent(visual, false);
            board.localPosition = new Vector3(0f, 0.2f, 0f);
            Shapes.Create(PrimitiveType.Cube, "Deck", board,
                Vector3.zero, new Vector3(0.5f, 0.08f, 1.4f), new Color(0.15f, 0.15f, 0.15f));
            foreach (float z in new[] { -0.45f, 0.45f })
            {
                var wheels = Shapes.Create(PrimitiveType.Cylinder, "Wheels", board,
                    new Vector3(0f, -0.11f, z), new Vector3(0.14f, 0.25f, 0.14f), new Color(0.95f, 0.95f, 0.85f));
                wheels.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            }

            body = new GameObject("Body").transform;
            body.SetParent(visual, false);
            Shapes.Create(PrimitiveType.Capsule, "Torso", body,
                new Vector3(0f, 1.05f, 0f), new Vector3(0.55f, 0.75f, 0.45f), new Color(0.1f, 0.55f, 0.95f));
            Shapes.Create(PrimitiveType.Sphere, "Head", body,
                new Vector3(0f, 2.0f, 0f), new Vector3(0.4f, 0.4f, 0.4f), new Color(0.95f, 0.8f, 0.65f));
        }

        public void Tick(GameInput input, float dt)
        {
            if (Crashed)
            {
                return;
            }

            Speed = Mathf.Min(MaxSpeed, Speed + Acceleration * dt);

            if (input.Left) lane = Mathf.Max(0, lane - 1);
            if (input.Right) lane = Mathf.Min(TrackGenerator.LaneCount - 1, lane + 1);

            if (Grounded)
            {
                if (input.Jump) Launch(JumpVelocity);
            }
            else if (currentTrick == null)
            {
                if (input.Kickflip) StartTrick(Trick.Kickflip);
                else if (input.Grab) StartTrick(Trick.Grab);
                else if (input.Spin) StartTrick(Trick.Spin360);
            }

            Vector3 pos = transform.position;
            pos.z += Speed * dt;
            pos.x = Mathf.MoveTowards(pos.x, TrackGenerator.LaneToX(lane), LaneChangeSpeed * dt);

            if (!Grounded)
            {
                verticalVelocity += Gravity * dt;
                pos.y += verticalVelocity * dt;
                if (pos.y <= 0f)
                {
                    pos.y = 0f;
                    transform.position = pos;
                    Land();
                    if (Crashed) return;
                }
            }

            transform.position = pos;

            UpdateTrick(dt);
            CheckObstacles();
        }

        private void Launch(float velocity)
        {
            Grounded = false;
            verticalVelocity = velocity;
            jumpTricks.Clear();
        }

        private void Land()
        {
            Grounded = true;
            verticalVelocity = 0f;

            if (currentTrick != null)
            {
                Fall("Не успел докрутить " + currentTrick.Name);
                return;
            }

            if (jumpTricks.Count > 0)
            {
                int sum = 0;
                var names = new List<string>();
                foreach (Trick trick in jumpTricks)
                {
                    sum += trick.Points;
                    names.Add(trick.Name);
                }

                int multiplier = jumpTricks.Count;
                int points = sum * multiplier;
                string label = string.Join(" + ", names) + (multiplier > 1 ? "  x" + multiplier : "");
                TricksLanded?.Invoke(label, points);
            }

            jumpTricks.Clear();
            ResetPose();
        }

        private void StartTrick(Trick trick)
        {
            currentTrick = trick;
            trickTime = 0f;
        }

        private void UpdateTrick(float dt)
        {
            if (currentTrick == null)
            {
                return;
            }

            trickTime += dt;
            float t = Mathf.Clamp01(trickTime / currentTrick.Duration);
            currentTrick.Apply(t, visual, board, body);

            if (t >= 1f)
            {
                jumpTricks.Add(currentTrick);
                currentTrick = null;
                ResetPose();
            }
        }

        private void ResetPose()
        {
            visual.localRotation = Quaternion.identity;
            board.localRotation = Quaternion.identity;
            body.localScale = Vector3.one;
            body.localPosition = Vector3.zero;
        }

        private void CheckObstacles()
        {
            var playerBounds = new Bounds(transform.position + new Vector3(0f, HalfExtents.y, 0f), HalfExtents * 2f);

            // Копия списка: при падении трасса может удалять объекты.
            foreach (Obstacle obstacle in Obstacle.All.ToArray())
            {
                if (obstacle == null || !playerBounds.Intersects(obstacle.WorldBounds))
                {
                    continue;
                }

                if (obstacle.Kind == ObstacleKind.Ramp)
                {
                    if (Grounded) Launch(RampJumpVelocity);
                    continue;
                }

                Fall(obstacle.Kind == ObstacleKind.High ? "Врезался в блок" : "Зацепился за барьер");
                return;
            }
        }

        private void Fall(string reason)
        {
            if (Crashed)
            {
                return;
            }

            Crashed = true;
            currentTrick = null;
            visual.localRotation = Quaternion.Euler(0f, 0f, 80f);
            Crash?.Invoke(reason);
        }
    }

    /// <summary>
    /// Описание трюка: название, длительность, очки и анимация модели.
    /// </summary>
    public class Trick
    {
        public readonly string Name;
        public readonly float Duration;
        public readonly int Points;
        private readonly System.Action<float, Transform, Transform, Transform> apply;

        private Trick(string name, float duration, int points, System.Action<float, Transform, Transform, Transform> apply)
        {
            Name = name;
            Duration = duration;
            Points = points;
            this.apply = apply;
        }

        public void Apply(float t, Transform visual, Transform board, Transform body) => apply(t, visual, board, body);

        public static readonly Trick Kickflip = new Trick("Kickflip", 0.35f, 100,
            (t, visual, board, body) => board.localRotation = Quaternion.Euler(0f, 0f, 360f * t));

        public static readonly Trick Grab = new Trick("Grab", 0.4f, 150,
            (t, visual, board, body) =>
            {
                float crouch = Mathf.Sin(t * Mathf.PI);
                body.localScale = new Vector3(1f, 1f - 0.35f * crouch, 1f);
                board.localRotation = Quaternion.Euler(-25f * crouch, 0f, 0f);
            });

        public static readonly Trick Spin360 = new Trick("360", 0.45f, 200,
            (t, visual, board, body) => visual.localRotation = Quaternion.Euler(0f, 360f * t, 0f));
    }
}
