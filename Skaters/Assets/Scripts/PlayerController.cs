using System.Collections.Generic;
using UnityEngine;

namespace Skaters
{
    /// <summary>
    /// Скейтер: едет вперёд, свободно рулит влево-вправо, прыгает, приседает и делает трюки в воздухе.
    /// На барьеры и блоки можно запрыгнуть и ехать по ним; врезаться в них спереди или сбоку — падение.
    /// Трюк нужно закончить до приземления, иначе скейтер падает.
    /// Очки за трюки начисляются при чистом приземлении, за несколько трюков в одном прыжке — с множителем.
    /// </summary>
    public class PlayerController : MonoBehaviour
    {
        [Header("Скорость")]
        public float StartSpeed = 12f;
        public float MaxSpeed = 30f;
        public float Acceleration = 0.25f;

        [Header("Руль")]
        public float SideSpeed = 9f;
        public float SideAcceleration = 40f;
        /// <summary>Сколько метров вбок даёт проведение пальцем по всей ширине экрана.</summary>
        public float TouchSteerMetersPerScreen = 12f;

        [Header("Прыжок")]
        public float JumpVelocity = 10f;
        public float RampJumpVelocity = 14f;
        public float Gravity = -25f;

        [Header("Приседание")]
        public float StandHeight = 1.8f;
        public float CrouchHeight = 1.1f;
        /// <summary>Сколько держится присед после свайпа вниз на телефоне.</summary>
        public float SwipeCrouchSeconds = 0.9f;

        private const float HalfWidth = 0.4f;
        private const float HalfDepth = 0.6f;
        private const float StepTolerance = 0.15f;
        private const float MaxSubstep = 0.2f;
        private const float SnapDownDistance = 0.3f;

        /// <summary>Положение в координатах трассы: x — вбок, y — высота, z — пройденный путь.</summary>
        public Vector3 TrackPosition { get; private set; }
        public float Speed { get; private set; }
        public bool Grounded { get; private set; } = true;
        public bool Crouching { get; private set; }
        public bool Crashed { get; private set; }

        /// <summary>Вызывается при чистом приземлении с трюками: подпись и очки.</summary>
        public System.Action<string, int> TricksLanded;
        /// <summary>Вызывается при падении: причина.</summary>
        public System.Action<string> Crash;

        private float sideVelocity;
        private float verticalVelocity;
        private float swipeCrouchUntil;

        private Transform visual;
        private Transform board;
        private Transform body;

        private Trick currentTrick;
        private float trickTime;
        private readonly List<Trick> jumpTricks = new List<Trick>();

        private float Height => Crouching ? CrouchHeight : StandHeight;

        private void Awake()
        {
            Speed = StartSpeed;
            BuildVisual();
        }

        private void Start() => SyncTransform();

        /// <summary>Ставит модель в мир по координатам трассы и разворачивает по направлению дороги.</summary>
        private void SyncTransform()
        {
            TrackGenerator track = TrackGenerator.Current;
            if (track == null)
            {
                transform.position = TrackPosition;
                return;
            }

            transform.SetPositionAndRotation(track.TrackToWorld(TrackPosition), track.TrackRotation(TrackPosition.z));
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

            // Приседание: удержание клавиши на ПК или свайп вниз на телефоне.
            if (Grounded && input.SwipeDown) swipeCrouchUntil = Time.time + SwipeCrouchSeconds;
            bool wantCrouch = input.CrouchHeld || Time.time < swipeCrouchUntil;
            bool wasCrouching = Crouching;
            Crouching = Grounded && wantCrouch;

            if (Grounded)
            {
                if (input.Jump)
                {
                    Crouching = false;
                    Launch(JumpVelocity);
                }
            }
            else if (currentTrick == null)
            {
                if (input.Kickflip) StartTrick(Trick.Kickflip);
                else if (input.Grab) StartTrick(Trick.Grab);
                else if (input.Spin) StartTrick(Trick.Spin360);
            }

            // Встать из приседа под перекладиной нельзя — остаёмся присевшими.
            if (wasCrouching && !Crouching && Grounded && HitsSolid(TrackPosition, StandHeight))
            {
                Crouching = true;
            }

            // Руль: клавиши дают плавную скорость вбок, палец двигает напрямую.
            float targetSide = input.Steer * SideSpeed;
            sideVelocity = Mathf.MoveTowards(sideVelocity, targetSide, SideAcceleration * dt);
            float sideMove = sideVelocity * dt + input.TouchSteer * TouchSteerMetersPerScreen;

            // Двигаемся маленькими шагами, чтобы на большой скорости не проскочить тонкую перекладину.
            float forwardMove = Speed * dt;
            int steps = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(forwardMove, Mathf.Abs(sideMove)) / MaxSubstep));
            float stepDt = dt / steps;

            for (int i = 0; i < steps && !Crashed; i++)
            {
                Step(forwardMove / steps, sideMove / steps, stepDt);
            }

            SyncTransform();
            if (!Crashed)
            {
                UpdateTrick(dt);
                UpdatePose();
            }
        }

        private void Step(float forward, float side, float dt)
        {
            Vector3 pos = TrackPosition;
            int lane = TrackGenerator.XToLane(pos.x);
            pos.z += forward;

            // Вбок можно ехать свободно в пределах дороги, но более высокая соседняя полоса — стенка.
            float wanted = pos.x + side;
            pos.x = Mathf.Clamp(wanted, MinX(pos, lane), MaxX(pos, lane));
            if (!Mathf.Approximately(pos.x, wanted)) sideVelocity = 0f;

            float previousY = pos.y;
            float support = SupportHeight(pos, previousY);

            if (Grounded)
            {
                // Небольшой спуск (склон) — прилипаем к дороге; обрыв или край платформы — улетаем.
                if (support < pos.y - SnapDownDistance)
                {
                    Grounded = false;
                    Crouching = false;
                    verticalVelocity = 0f;
                    jumpTricks.Clear();
                }
                else
                {
                    pos.y = support;
                }
            }

            if (!Grounded)
            {
                verticalVelocity += Gravity * dt;
                pos.y += verticalVelocity * dt;
                if (verticalVelocity <= 0f && pos.y <= support)
                {
                    pos.y = support;
                    TrackPosition = pos;
                    Land();
                    if (Crashed) return;
                }
            }

            TrackPosition = pos;
            if (pos.y < -20f)
            {
                Fall("Слетел с трассы");
                return;
            }
            CheckObstacles(pos);
        }

        /// <summary>Правая граница, куда можно сдвинуться с полосы lane: край дороги или стенка более высокой полосы.</summary>
        private float MaxX(Vector3 pos, int lane) => SideLimit(pos, lane, 1);

        private float MinX(Vector3 pos, int lane) => SideLimit(pos, lane, -1);

        private float SideLimit(Vector3 pos, int lane, int dir)
        {
            TrackGenerator track = TrackGenerator.Current;
            float edgeOfLane = (lane + dir * 0.5f) * TrackGenerator.LaneWidth - dir * HalfWidth;
            if (track == null) return dir * 100f;

            int half = track.HalfLanesAt(pos.z);
            if (Mathf.Abs(lane) > half)
            {
                // Полоса под нами закончилась (например, перелетели стенку) — возвращаем на край дороги.
                return dir * ((half + 0.5f) * TrackGenerator.LaneWidth - HalfWidth);
            }

            int next = lane + dir;
            if (!track.LaneHeight(pos.z, next, out float h))
            {
                return edgeOfLane;
            }

            if (h > pos.y + StepTolerance)
            {
                return edgeOfLane;
            }

            // Соседняя полоса не выше — можно ехать дальше, до её внешнего края или следующей стенки.
            return dir * 100f;
        }

        /// <summary>
        /// Высота поверхности под скейтером: дорога (с подъёмами и спусками), крыша препятствия
        /// или заезд на платформу. Крыши и заезды учитываются, только если они не выше ступни
        /// больше чем на StepTolerance — иначе это стена, в которую можно врезаться.
        /// </summary>
        private static float SupportHeight(Vector3 pos, float feetY)
        {
            // Дорога: самая высокая из полос под доской, на которую можно встать.
            // Если полос под нами нет (улетели за край), опоры нет — скейтер падает.
            float support = -1000f;
            TrackGenerator track = TrackGenerator.Current;
            if (track == null)
            {
                support = 0f;
            }
            else
            {
                int first = TrackGenerator.XToLane(pos.x - HalfWidth);
                int last = TrackGenerator.XToLane(pos.x + HalfWidth);
                for (int lane = first; lane <= last; lane++)
                {
                    float a, b;
                    bool hasA = track.LaneHeight(pos.z - HalfDepth, lane, out a);
                    bool hasB = track.LaneHeight(pos.z + HalfDepth, lane, out b);
                    if (!hasA && !hasB) continue;
                    float h = Mathf.Max(hasA ? a : -1000f, hasB ? b : -1000f);
                    if (h <= feetY + StepTolerance && h > support) support = h;
                }
            }

            foreach (Obstacle obstacle in Obstacle.All)
            {
                if (obstacle == null || obstacle.IsRamp) continue;

                foreach (Bounds box in obstacle.TrackBoxes())
                {
                    bool overlapsXZ = Mathf.Abs(box.center.x - pos.x) < box.extents.x + HalfWidth &&
                                      Mathf.Abs(box.center.z - pos.z) < box.extents.z + HalfDepth;
                    float top = box.max.y;
                    if (overlapsXZ && top <= feetY + StepTolerance && top > support)
                    {
                        support = top;
                    }
                }

                foreach (Bounds slope in obstacle.TrackSlopes())
                {
                    // Высоту заезда берём под передним краем доски, чтобы плавно въехать на площадку.
                    float front = pos.z + HalfDepth;
                    bool overlaps = Mathf.Abs(slope.center.x - pos.x) < slope.extents.x + HalfWidth * 0.5f &&
                                    front > slope.min.z && pos.z - HalfDepth < slope.max.z;
                    if (!overlaps) continue;

                    float t = Mathf.Clamp01((front - slope.min.z) / slope.size.z);
                    float h = slope.min.y + slope.size.y * t;
                    if (h <= feetY + StepTolerance && h > support)
                    {
                        support = h;
                    }
                }
            }

            return support;
        }

        private static Bounds PlayerBox(Vector3 pos, float height)
        {
            const float footClearance = 0.05f;
            float bottom = pos.y + footClearance;
            return new Bounds(new Vector3(pos.x, bottom + (height - footClearance) / 2f, pos.z),
                new Vector3(HalfWidth * 2f, height - footClearance, HalfDepth * 2f));
        }

        private static bool HitsSolid(Vector3 pos, float height)
        {
            Bounds playerBox = PlayerBox(pos, height);
            foreach (Obstacle obstacle in Obstacle.All)
            {
                if (obstacle == null || obstacle.IsRamp) continue;
                foreach (Bounds box in obstacle.TrackBoxes())
                {
                    if (playerBox.Intersects(box)) return true;
                }
            }
            return false;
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
            if (trickTime >= currentTrick.Duration)
            {
                jumpTricks.Add(currentTrick);
                currentTrick = null;
            }
        }

        private void UpdatePose()
        {
            visual.localRotation = Quaternion.identity;
            board.localRotation = Quaternion.identity;
            body.localScale = Vector3.one;

            if (currentTrick != null)
            {
                currentTrick.Apply(Mathf.Clamp01(trickTime / currentTrick.Duration), visual, board, body);
            }
            else if (Crouching)
            {
                body.localScale = new Vector3(1.1f, 0.55f, 1.1f);
            }
        }

        private void CheckObstacles(Vector3 pos)
        {
            Bounds playerBox = PlayerBox(pos, Height);

            // Копия списка: при падении трасса может удалять объекты.
            foreach (Obstacle obstacle in Obstacle.All.ToArray())
            {
                if (obstacle == null) continue;

                foreach (Bounds box in obstacle.TrackBoxes())
                {
                    if (!playerBox.Intersects(box)) continue;

                    if (obstacle.IsRamp)
                    {
                        if (Grounded && pos.y < box.min.y + 0.05f) Launch(RampJumpVelocity);
                        break;
                    }

                    Fall(CrashReason(obstacle.Kind));
                    return;
                }
            }
        }

        private static string CrashReason(ObstacleKind kind)
        {
            switch (kind)
            {
                case ObstacleKind.High: return "Врезался в блок";
                case ObstacleKind.Low: return "Зацепился за барьер";
                case ObstacleKind.Platform: return "Врезался в платформу";
                default: return "Не пригнулся под перекладиной";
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
