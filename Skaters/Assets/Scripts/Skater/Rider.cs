using UnityEngine;

namespace Skaters
{
    /// <summary>Поза скейтера.</summary>
    public enum RiderPose
    {
        Stand, Crouch, LieDown, Grab, Manual, Grind, Push,
        /// <summary>Обычный прыжок: руки в стороны, колени согнуты.</summary>
        Air,
        /// <summary>Доска крутится под ногами: ноги поджаты.</summary>
        Tuck,
        /// <summary>Доска в вытянутой руке, руки в стороны, ноги прямые.</summary>
        ChristAir,
        /// <summary>Доска в руке, ноги «шагают».</summary>
        Airwalk,
        /// <summary>Заставка: идёт пешком.</summary>
        Walk,
    }

    /// <summary>
    /// Скейтер — отдельное от доски тело. Пока он едет, он стоит на доске (кинематическое тело следует за ней),
    /// а голова и корпус — триггер: если врезаться ими в препятствие или вывеску, скейтер падает.
    /// При падении скейтер становится обычным физическим телом и кувыркается сам, отдельно от доски.
    ///
    /// Фигура собрана из частей с коленями и локтями. Поза задаёт только таз, плечи, кисти и ступни,
    /// а сгиб колен и локтей считается сам. Между позами фигура переходит плавно.
    /// Координаты фигуры: y — вверх от доски, z — вдоль доски вперёд, x — туда, куда скейтер стоит лицом.
    /// </summary>
    public class Rider : MonoBehaviour
    {
        private const float ThighLength = 0.44f;
        private const float ShinLength = 0.44f;
        private const float UpperArmLength = 0.3f;
        private const float ForearmLength = 0.3f;
        private const float ShoulderHalf = 0.2f;
        private const float HipHalf = 0.11f;

        /// <summary>Вызывается, когда корпус или голова задели препятствие.</summary>
        public System.Action<string> HitObstacle;

        public Rigidbody Body { get; private set; }
        public bool Bailed { get; private set; }

        /// <summary>Поворот доски под ногами: ступни держатся за неё.</summary>
        public Quaternion FeetRotation { get; set; } = Quaternion.identity;
        /// <summary>Наклон тела в поворот: от -1 (влево) до 1 (вправо).</summary>
        public float Lean { get; set; }
        /// <summary>Фаза шага для ходьбы, в шагах.</summary>
        public float WalkPhase { get; set; }
        /// <summary>Разворот фигуры в градусах: 0 — боком на доске, -90 — лицом по ходу движения.</summary>
        public float FacingYaw { get; set; }

        /// <summary>Опорные точки позы. Left — передняя рука и нога, Right — задняя.</summary>
        private struct Rig
        {
            public Vector3 Pelvis, Neck, HandL, HandR, FootL, FootR;

            public static Rig Lerp(Rig a, Rig b, float t) => new Rig
            {
                Pelvis = Vector3.Lerp(a.Pelvis, b.Pelvis, t),
                Neck = Vector3.Lerp(a.Neck, b.Neck, t),
                HandL = Vector3.Lerp(a.HandL, b.HandL, t),
                HandR = Vector3.Lerp(a.HandR, b.HandR, t),
                FootL = Vector3.Lerp(a.FootL, b.FootL, t),
                FootR = Vector3.Lerp(a.FootR, b.FootR, t),
            };
        }

        private CapsuleCollider capsule;
        private Transform model;
        private Transform torso, hips, head, helmet;
        private Transform upperArmL, upperArmR, forearmL, forearmR, handL, handR;
        private Transform thighL, thighR, shinL, shinR, shoeL, shoeR;
        private Rigidbody board;

        private RiderPose pose = RiderPose.Stand;
        private Rig rig;
        private float lean;
        private float facing;
        private float dip;
        private float dipVelocity;
        private float flailTime;

        public static Rider Create(Rigidbody board, Color shirt)
        {
            var go = new GameObject("Rider");
            go.layer = 2; // Ignore Raycast: лучи подвески доски не должны видеть скейтера.
            var rider = go.AddComponent<Rider>();
            rider.board = board;
            rider.Build(shirt);
            return rider;
        }

        private void Build(Color shirt)
        {
            Body = gameObject.AddComponent<Rigidbody>();
            Body.isKinematic = true;
            Body.interpolation = RigidbodyInterpolation.Interpolate;
            Body.mass = 60f;

            capsule = gameObject.AddComponent<CapsuleCollider>();
            capsule.isTrigger = true;
            capsule.radius = 0.25f;

            model = new GameObject("Model").transform;
            model.SetParent(transform, false);

            var skin = new Color(0.95f, 0.8f, 0.65f);
            var pants = new Color(0.2f, 0.25f, 0.35f);
            var shoes = new Color(0.95f, 0.95f, 0.92f);
            var helmetColor = new Color(0.95f, 0.75f, 0.15f);

            torso = Part("Torso", PrimitiveType.Cube, shirt);
            hips = Part("Hips", PrimitiveType.Cube, pants);
            head = Part("Head", PrimitiveType.Sphere, skin);
            helmet = Part("Helmet", PrimitiveType.Sphere, helmetColor);
            upperArmL = Part("UpperArmL", PrimitiveType.Cube, shirt);
            upperArmR = Part("UpperArmR", PrimitiveType.Cube, shirt);
            forearmL = Part("ForearmL", PrimitiveType.Cube, skin);
            forearmR = Part("ForearmR", PrimitiveType.Cube, skin);
            handL = Part("HandL", PrimitiveType.Sphere, skin);
            handR = Part("HandR", PrimitiveType.Sphere, skin);
            thighL = Part("ThighL", PrimitiveType.Cube, pants);
            thighR = Part("ThighR", PrimitiveType.Cube, pants);
            shinL = Part("ShinL", PrimitiveType.Cube, pants);
            shinR = Part("ShinR", PrimitiveType.Cube, pants);
            shoeL = Part("ShoeL", PrimitiveType.Cube, shoes);
            shoeR = Part("ShoeR", PrimitiveType.Cube, shoes);

            SetPose(RiderPose.Stand, true);
        }

        private Transform Part(string name, PrimitiveType type, Color color)
        {
            Transform t = Shapes.Create(type, name, model, Vector3.zero, Vector3.one, color).transform;
            t.gameObject.layer = 2;
            return t;
        }

        /// <summary>Встать на доску: позиция — над серединой доски, ориентация — как у доски.</summary>
        public void Follow(Vector3 deckTop, Quaternion boardRotation)
        {
            if (Bailed) return;
            Body.MovePosition(deckTop);
            Body.MoveRotation(boardRotation);
        }

        /// <summary>Сразу поставить на доску (при старте заезда).</summary>
        public void Snap(Vector3 deckTop, Quaternion boardRotation)
        {
            transform.SetPositionAndRotation(deckTop, boardRotation);
            Body.position = deckTop;
            Body.rotation = boardRotation;
        }

        // ---------- Заставка ----------

        public void BeginCinematic() => Body.interpolation = RigidbodyInterpolation.None;

        public void EndCinematic(Vector3 deckTop, Quaternion boardRotation)
        {
            Snap(deckTop, boardRotation);
            FacingYaw = 0f;
            Body.interpolation = RigidbodyInterpolation.Interpolate;
        }

        // ---------- Позы ----------

        public void SetPose(RiderPose newPose, bool force = false)
        {
            if (!force && newPose == pose) return;
            pose = newPose;

            // Капсула — то, чем скейтер задевает вывески и столбы.
            switch (pose)
            {
                case RiderPose.LieDown:
                    // Лёжа на спине вдоль доски, ногами вперёд: высота всего ~0,55 м.
                    SetCapsule(2, 1.7f, 0.3f);
                    break;
                case RiderPose.Crouch:
                case RiderPose.Grab:
                case RiderPose.Air:
                case RiderPose.Tuck:
                case RiderPose.ChristAir:
                case RiderPose.Airwalk:
                    SetCapsule(1, 1.05f, 0.62f);
                    break;
                default:
                    SetCapsule(1, 1.6f, 0.95f);
                    break;
            }

            if (!force) return;
            rig = TargetRig();
            ApplyRig(rig);
        }

        private Rig TargetRig()
        {
            // Ступни на доске: 0,08 — толщина подошвы.
            var footL = new Vector3(0f, 0.08f, 0.28f);
            var footR = new Vector3(0f, 0.08f, -0.28f);
            Rig r;
            switch (pose)
            {
                case RiderPose.Crouch:
                    r = Make(-0.24f, 0.46f, 0f, 0.3f, 0.4f, 0.02f, new Vector3(0.3f, 0.4f, 0.5f), new Vector3(-0.1f, 0.75f, -0.6f), footL, footR);
                    break;

                case RiderPose.Air:
                    r = Make(-0.16f, 0.6f, 0f, 0.2f, 0.47f, 0.02f, new Vector3(0.15f, 1.15f, 0.7f), new Vector3(0f, 1.2f, -0.7f), footL, footR);
                    break;

                case RiderPose.Tuck:
                    // Ноги поджаты: доска под ними крутится свободно.
                    footL = new Vector3(0.02f, 0.38f, 0.24f);
                    footR = new Vector3(0.02f, 0.38f, -0.24f);
                    r = Make(-0.14f, 0.78f, 0f, 0.2f, 0.46f, 0f, new Vector3(0.1f, 1.3f, 0.7f), new Vector3(0.05f, 1.35f, -0.7f), footL, footR);
                    break;

                case RiderPose.Grab:
                    r = Make(-0.24f, 0.44f, 0f, 0.34f, 0.32f, -0.04f, new Vector3(-0.05f, 1f, 0.7f), new Vector3(0.24f, 0.03f, -0.08f), footL, footR);
                    break;

                case RiderPose.ChristAir:
                    footL = new Vector3(-0.05f, 0.1f, 0.1f);
                    footR = new Vector3(-0.05f, 0.1f, -0.1f);
                    r = Make(0f, 0.97f, 0f, 0.05f, 0.5f, 0f, new Vector3(0.05f, 1.45f, 0.8f), new Vector3(0.05f, 1.45f, -0.8f), footL, footR);
                    break;

                case RiderPose.Airwalk:
                    footL = new Vector3(0.2f, 0.25f, 0.55f);
                    footR = new Vector3(-0.2f, 0.3f, -0.55f);
                    r = Make(0f, 0.9f, 0f, 0.12f, 0.49f, 0f, new Vector3(0.25f, 1.05f, 0.7f), new Vector3(-0.1f, 1.5f, -0.75f), footL, footR);
                    break;

                case RiderPose.Manual:
                    r = Make(-0.1f, 0.74f, -0.12f, 0.12f, 0.49f, -0.08f, new Vector3(0.1f, 1.25f, 0.6f), new Vector3(0f, 1.05f, -0.8f), footL, footR);
                    break;

                case RiderPose.Grind:
                    r = Make(-0.16f, 0.66f, 0f, 0.18f, 0.47f, 0f, new Vector3(0.1f, 1.2f, 0.75f), new Vector3(0f, 1.25f, -0.75f), footL, footR);
                    break;

                case RiderPose.LieDown:
                    footL = new Vector3(-0.1f, 0.14f, 0.85f);
                    footR = new Vector3(0.1f, 0.14f, 0.85f);
                    return new Rig
                    {
                        Pelvis = new Vector3(0f, 0.16f, 0.02f),
                        Neck = new Vector3(0f, 0.2f, -0.48f),
                        HandL = new Vector3(-0.3f, 0.12f, 0f),
                        HandR = new Vector3(0.3f, 0.12f, 0f),
                        FootL = footL,
                        FootR = footR,
                    };

                case RiderPose.Push:
                {
                    // Первую половину цикла задняя нога отталкивается от земли, вторую — стоит на доске.
                    float cycle = Mathf.Repeat(Time.time / 0.9f, 1f);
                    if (cycle < 0.55f)
                    {
                        float k = cycle / 0.55f;
                        footR = new Vector3(0.28f, -0.1f + 0.25f * Mathf.Sin(k * Mathf.PI) * (k > 0.7f ? 1f : 0.15f), Mathf.Lerp(0.2f, -0.38f, k));
                    }
                    r = Make(-0.02f, 0.68f, 0.05f, 0.14f, 0.46f, 0.14f, new Vector3(0.2f, 0.95f, 0.4f), new Vector3(0f, 0.95f, -0.45f), footL, footR);
                    break;
                }

                case RiderPose.Walk:
                {
                    // Идёт туда, куда смотрит (x). Доска под мышкой в правой руке.
                    float a = WalkPhase * Mathf.PI;
                    float swing = Mathf.Sin(a);
                    float lift = Mathf.Cos(a);
                    return new Rig
                    {
                        Pelvis = new Vector3(0f, 0.9f + 0.025f * Mathf.Abs(lift), 0f),
                        Neck = new Vector3(0.05f, 1.42f + 0.025f * Mathf.Abs(lift), 0f),
                        HandL = new Vector3(-0.28f * swing, 0.88f, 0.3f),
                        HandR = new Vector3(0.06f, 0.86f, -0.33f),
                        FootL = new Vector3(0.32f * swing, 0.08f + 0.12f * Mathf.Max(0f, lift), 0.1f),
                        FootR = new Vector3(-0.32f * swing, 0.08f + 0.12f * Mathf.Max(0f, -lift), -0.1f),
                    };
                }

                default:
                    r = Make(-0.08f, 0.8f, 0f, 0.12f, 0.5f, 0.02f, new Vector3(0.2f, 0.95f, 0.45f), new Vector3(0.02f, 0.95f, -0.5f), footL, footR);
                    break;
            }

            // Ноги держатся за доску, как бы она ни была повёрнута.
            if (pose != RiderPose.Tuck && pose != RiderPose.ChristAir && pose != RiderPose.Airwalk)
            {
                r.FootL = FeetRotation * r.FootL;
                r.FootR = FeetRotation * r.FootR;
            }
            return r;
        }

        private static Rig Make(float px, float py, float pz, float nx, float ny, float nz, Vector3 handL, Vector3 handR, Vector3 footL, Vector3 footR)
        {
            var pelvis = new Vector3(px, py, pz);
            return new Rig { Pelvis = pelvis, Neck = pelvis + new Vector3(nx, ny, nz), HandL = handL, HandR = handR, FootL = footL, FootR = footR };
        }

        /// <summary>Где должна быть доска (центр и поворот в координатах скейтера), когда он держит её в руке.</summary>
        public void BoardInHandPose(bool frontHand, out Vector3 center, out Quaternion rotation)
        {
            // Доска стоит вертикально, плоскостью вперёд; рука держит её за край.
            rotation = Quaternion.LookRotation(Vector3.up, Vector3.right);
            Vector3 hand = frontHand ? rig.HandL : rig.HandR;
            center = hand + new Vector3(0f, 0f, frontHand ? 0.25f : -0.25f);
        }

        /// <summary>Удар при посадке: колени пружинят.</summary>
        public void Impact(float speed) => dipVelocity -= Mathf.Min(speed, 14f) * 0.28f;

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            // Пружина в коленях.
            dipVelocity += (-dip * 130f - dipVelocity * 16f) * dt;
            dip = Mathf.Clamp(dip + dipVelocity * dt, -0.35f, 0.08f);

            Rig target = TargetRig();
            if (Bailed)
            {
                // В падении руки и ноги болтаются.
                flailTime += dt * 9f;
                target.HandL += Wobble(0f) * 0.35f;
                target.HandR += Wobble(1.7f) * 0.35f;
                target.FootL += Wobble(3.1f) * 0.3f;
                target.FootR += Wobble(4.6f) * 0.3f;
            }

            float speed = pose == RiderPose.Walk || pose == RiderPose.Push ? 25f : 13f;
            rig = Rig.Lerp(rig, target, 1f - Mathf.Exp(-speed * dt));
            lean = Mathf.Lerp(lean, Bailed ? 0f : Lean, 1f - Mathf.Exp(-7f * dt));
            facing = Mathf.LerpAngle(facing, FacingYaw, 1f - Mathf.Exp(-16f * dt));

            Rig shown = rig;
            if (pose != RiderPose.LieDown)
            {
                shown.Pelvis.y = Mathf.Max(0.3f, shown.Pelvis.y + dip);
                shown.Neck.y += dip * 1.1f;
            }
            model.localRotation = Quaternion.Euler(0f, facing, 0f) * Quaternion.Euler(0f, 0f, -lean * 14f);
            ApplyRig(shown);
        }

        private Vector3 Wobble(float phase) =>
            new Vector3(Mathf.Sin(flailTime + phase), Mathf.Sin(flailTime * 1.3f + phase * 2f), Mathf.Cos(flailTime * 0.8f + phase));

        private void ApplyRig(Rig r)
        {
            Vector3 spine = (r.Neck - r.Pelvis).normalized;
            Vector3 along = Vector3.ProjectOnPlane(pose == RiderPose.LieDown ? Vector3.left : Vector3.forward, spine).normalized;
            Vector3 front = Vector3.Cross(spine, along).normalized;

            Quaternion body = Quaternion.LookRotation(front, spine);
            Place(torso, Vector3.Lerp(r.Pelvis, r.Neck, 0.58f), body, new Vector3(0.38f, (r.Neck - r.Pelvis).magnitude * 0.85f, 0.2f));
            Place(hips, r.Pelvis, body, new Vector3(0.3f, 0.18f, 0.2f));
            Vector3 skull = r.Neck + spine * 0.17f + front * 0.03f;
            Place(head, skull, body, Vector3.one * 0.25f);
            Place(helmet, skull + spine * 0.045f - front * 0.01f, body, new Vector3(0.29f, 0.23f, 0.31f));

            Vector3 shoulders = r.Neck - spine * 0.06f;
            Limb(upperArmL, forearmL, shoulders + along * ShoulderHalf, ref r.HandL, UpperArmLength, ForearmLength, -front - spine, 0.1f, 0.085f);
            Limb(upperArmR, forearmR, shoulders - along * ShoulderHalf, ref r.HandR, UpperArmLength, ForearmLength, -front - spine, 0.1f, 0.085f);
            Place(handL, r.HandL, body, Vector3.one * 0.11f);
            Place(handR, r.HandR, body, Vector3.one * 0.11f);

            Vector3 kneeHint = pose == RiderPose.LieDown ? Vector3.up : front;
            Limb(thighL, shinL, r.Pelvis + along * HipHalf, ref r.FootL, ThighLength, ShinLength, kneeHint + along * 0.35f, 0.15f, 0.12f);
            Limb(thighR, shinR, r.Pelvis - along * HipHalf, ref r.FootR, ThighLength, ShinLength, kneeHint - along * 0.35f, 0.15f, 0.12f);
            Quaternion shoe = pose == RiderPose.LieDown
                ? Quaternion.LookRotation(Vector3.up, Vector3.back)
                : Quaternion.LookRotation(Vector3.ProjectOnPlane(front, Vector3.up).normalized + Vector3.forward * 0.001f, Vector3.up);
            Place(shoeL, r.FootL + shoe * new Vector3(0f, -0.03f, 0.05f), shoe, new Vector3(0.12f, 0.09f, 0.28f));
            Place(shoeR, r.FootR + shoe * new Vector3(0f, -0.03f, 0.05f), shoe, new Vector3(0.12f, 0.09f, 0.28f));
        }

        /// <summary>Рука или нога из двух костей: сустав сгибается в сторону hint. Слишком далёкая цель подтягивается.</summary>
        private static void Limb(Transform upper, Transform lower, Vector3 root, ref Vector3 end, float a, float b, Vector3 hint, float thickA, float thickB)
        {
            Vector3 d = end - root;
            float length = Mathf.Clamp(d.magnitude, 0.05f, (a + b) * 0.999f);
            Vector3 dir = d.sqrMagnitude > 1e-6f ? d.normalized : Vector3.down;
            end = root + dir * length;

            float along = (a * a - b * b + length * length) / (2f * length);
            float height = Mathf.Sqrt(Mathf.Max(0f, a * a - along * along));
            Vector3 bend = Vector3.ProjectOnPlane(hint, dir);
            bend = bend.sqrMagnitude > 1e-5f ? bend.normalized : Vector3.ProjectOnPlane(Vector3.right, dir).normalized;
            Vector3 joint = root + dir * along + bend * height;

            Bone(upper, root, joint, thickA, bend);
            Bone(lower, joint, end, thickB, bend);
        }

        private static void Bone(Transform bone, Vector3 from, Vector3 to, float thickness, Vector3 side)
        {
            Vector3 d = to - from;
            if (d.sqrMagnitude < 1e-6f) return;
            Place(bone, (from + to) / 2f, Quaternion.LookRotation(d.normalized, side), new Vector3(thickness, thickness, d.magnitude + thickness * 0.4f));
        }

        private static void Place(Transform part, Vector3 position, Quaternion rotation, Vector3 scale)
        {
            part.localPosition = position;
            part.localRotation = rotation;
            part.localScale = scale;
        }

        /// <summary>direction: 1 — вертикальная капсула, 2 — вдоль доски. centerY — высота центра над доской.</summary>
        private void SetCapsule(int direction, float height, float centerY)
        {
            capsule.direction = direction;
            capsule.height = height;
            capsule.center = new Vector3(0f, centerY, 0f);
        }

        /// <summary>Падение: скейтер слетает с доски и дальше движется сам по законам физики.</summary>
        public void Bail(Vector3 velocity)
        {
            if (Bailed) return;
            Bailed = true;
            FeetRotation = Quaternion.identity;
            SetPose(RiderPose.Tuck);
            capsule.isTrigger = false;
            Body.isKinematic = false;
            Body.SetVelocity(velocity * 0.85f + Vector3.up * 2.5f);
            Body.angularVelocity = new Vector3(Random.Range(-4f, 4f), Random.Range(-2f, 2f), Random.Range(-4f, 4f));
        }

        private void OnTriggerEnter(Collider other) => CheckHit(other);

        private void OnTriggerStay(Collider other) => CheckHit(other);

        private void CheckHit(Collider other)
        {
            if (Bailed || other.isTrigger) return;
            if (other.attachedRigidbody != null && (other.attachedRigidbody == board || other.attachedRigidbody == Body)) return;
            if (Surface.KindOf(other) != SurfaceKind.Obstacle) return;
            HitObstacle?.Invoke("Ударился о " + (other.name == "Sign" || other.name == "Post" ? "вывеску" : "препятствие"));
        }
    }
}
