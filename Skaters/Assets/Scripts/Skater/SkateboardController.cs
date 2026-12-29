using UnityEngine;

namespace Skaters
{
    /// <summary>
    /// Физический скейт: Rigidbody с четырьмя колёсами-пружинами (лучи вниз от колёс).
    ///
    /// На земле: колёса держат доску на пружинах, доска сама прилегает к поверхности (рампы, склоны, квотеры),
    /// поперёк колёса не скользят — поэтому скейт едет туда, куда смотрит, и поворачивает, «вырезая» дугу.
    /// Разгон толчком ногой до скорости заезда, с горки скейт разгоняется сам, в гору — замедляется.
    /// В воздухе: двигаться нельзя, траекторию задаёт только физика. Кнопки направления вращают скейтера
    /// (A/D — вращение, W/S — сальто), кнопки трюков крутят доску под ногами.
    /// На перилах: доска скользит вдоль кромки, разгоняясь под уклон.
    ///
    /// Скейт и скейтер — разные тела (см. Rider): при падении они разлетаются.
    /// </summary>
    public class SkateboardController : MonoBehaviour
    {
        public enum State { Grounded, Air, Grind, Bailed }

        [Header("Подвеска")]
        public float RayLength = 0.35f;
        public float SpringCompression = 0.1f;
        public float SpringDamping = 0.6f;
        public float ExtraGravity = 0.7f;

        [Header("Езда")]
        public float StartCruiseSpeed = 9f;
        public float MaxCruiseSpeed = 16f;
        public float CruiseGrowth = 0.06f;
        public float PushBonus = 4f;
        public float PushAcceleration = 6f;
        public float RollingResistance = 0.02f;
        public float LateralGrip = 14f;
        public float TurnRate = 2.2f;
        public float AlignStrength = 30f;
        public float MaxBoostSpeed = 28f;

        [Header("Прыжок")]
        public float OllieSpeed = 5.5f;
        public float OllieChargeBonus = 2.5f;
        public float OllieChargeTime = 0.6f;

        [Header("Воздух")]
        public float SpinSpeed = 7f;
        public float FlipSpeed = 6f;
        public float AirAngularDamping = 1.5f;
        public float MaxLandingTilt = 40f;
        public float MaxLandingSideways = 50f;

        [Header("Грайнд")]
        public float GrindCatchRadius = 0.5f;
        public float GrindMinSpeed = 4f;

        [Header("Падения")]
        public float CrashImpactSpeed = 7.5f;

        public State Current { get; private set; } = State.Grounded;
        public float Speed => Body.GetVelocity().magnitude;
        public Rigidbody Body { get; private set; }
        public Rider Rider { get; private set; }
        public TrickSystem Tricks { get; } = new TrickSystem();

        /// <summary>Падение: причина.</summary>
        public System.Action<string> Bailed;

        private static readonly Vector3[] Wheels =
        {
            new Vector3(-0.18f, 0f, 0.38f), new Vector3(0.18f, 0f, 0.38f),
            new Vector3(-0.18f, 0f, -0.38f), new Vector3(0.18f, 0f, -0.38f),
        };

        private Transform boardVisual;
        private float springK;
        private float damperC;

        private Vector3 groundNormal = Vector3.up;
        private float ignoreGroundTimer;
        private float crouchTime;
        private float cruiseSpeed;
        private float boostTimer;
        private float upsideDownTimer;
        private GroundTrick groundTrick;

        // Ввод: Update копит нажатия, FixedUpdate их забирает.
        private float inputX, inputY;
        private bool jumpLatched;
        private readonly bool[] trickLatched = new bool[GameInput.TrickButtons];
        private readonly bool[] trickHeld = new bool[GameInput.TrickButtons];

        // Грайнд.
        private GrindRail rail;
        private GrindRail lastRail;
        private float railT;
        private float railSign;
        private float railSpeed;
        private float regrindTimer;

        public static SkateboardController Create(Vector3 position, Quaternion rotation, Color deckColor, Color shirtColor)
        {
            var go = new GameObject("Skateboard");
            go.layer = 2; // Ignore Raycast: собственные лучи подвески не цепляют доску.
            go.transform.SetPositionAndRotation(position, rotation);
            var board = go.AddComponent<SkateboardController>();
            board.Build(deckColor, shirtColor);
            return board;
        }

        private void Build(Color deckColor, Color shirtColor)
        {
            Body = gameObject.AddComponent<Rigidbody>();
            Body.mass = 8f;
            Body.interpolation = RigidbodyInterpolation.Interpolate;
            Body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            Body.SetDamping(0f, 0.5f);
            Body.centerOfMass = new Vector3(0f, -0.05f, 0f);

            var box = gameObject.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, 0.02f, 0f);
            box.size = new Vector3(0.5f, 0.12f, 1.05f);
            PhysicsCompat.MakeFrictionless(box);

            // Подвеска: в покое каждая из четырёх пружин сжата на SpringCompression.
            // Скейтер — отдельное кинематическое тело и доску не нагружает, поэтому считаем по массе доски.
            float weight = Body.mass * Physics.gravity.magnitude * (1f + ExtraGravity);
            springK = weight / 4f / SpringCompression;
            damperC = 2f * Mathf.Sqrt(springK * Body.mass / 4f) * SpringDamping;

            boardVisual = new GameObject("BoardVisual").transform;
            boardVisual.SetParent(transform, false);
            boardVisual.gameObject.layer = 2;
            // Центр доски висит на пружинах ~0,25 м над землёй; модель опущена, чтобы колёса касались земли.
            var visualOffset = new GameObject("Offset").transform;
            visualOffset.SetParent(boardVisual, false);
            visualOffset.localPosition = new Vector3(0f, -0.16f, 0f);
            Shapes.Create(PrimitiveType.Cube, "Deck", visualOffset, new Vector3(0f, 0.06f, 0f), new Vector3(0.5f, 0.04f, 1.1f), deckColor).layer = 2;
            foreach (Vector3 w in Wheels)
            {
                var wheel = Shapes.Create(PrimitiveType.Cylinder, "Wheel", visualOffset, new Vector3(w.x * 1.1f, -0.1f, w.z), new Vector3(0.12f, 0.04f, 0.12f), new Color(0.95f, 0.95f, 0.85f));
                wheel.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                wheel.layer = 2;
            }

            Rider = Rider.Create(Body, shirtColor);
            Rider.HitObstacle = Bail;
            Rider.Snap(DeckTop, transform.rotation);

            cruiseSpeed = StartCruiseSpeed;
        }

        private Vector3 DeckTop => Body.position - transform.up * 0.07f;

        // ---------- Ввод ----------

        /// <summary>Вызывается из GameManager каждый кадр после опроса ввода.</summary>
        public void HandleInput(GameInput input)
        {
            inputX = input.Horizontal;
            inputY = input.Vertical;
            jumpLatched |= input.JumpPressed;
            for (int i = 0; i < GameInput.TrickButtons; i++)
            {
                trickLatched[i] |= input.TrickPressed(i);
                trickHeld[i] = input.TrickHeld(i);
            }
        }

        private TrickDirection Direction()
        {
            if (Mathf.Abs(inputX) < 0.5f && Mathf.Abs(inputY) < 0.5f) return TrickDirection.None;
            if (Mathf.Abs(inputX) >= Mathf.Abs(inputY)) return inputX < 0f ? TrickDirection.Left : TrickDirection.Right;
            return inputY > 0f ? TrickDirection.Up : TrickDirection.Down;
        }

        private void ClearLatches()
        {
            jumpLatched = false;
            for (int i = 0; i < GameInput.TrickButtons; i++) trickLatched[i] = false;
        }

        // ---------- Физика ----------

        private void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            if (Current == State.Bailed) return;

            if (Body.position.y < -30f)
            {
                Bail("Улетел с площадки");
                return;
            }

            cruiseSpeed = Mathf.Min(MaxCruiseSpeed, cruiseSpeed + CruiseGrowth * dt);
            boostTimer = Mathf.Max(0f, boostTimer - dt);
            regrindTimer = Mathf.Max(0f, regrindTimer - dt);
            ignoreGroundTimer = Mathf.Max(0f, ignoreGroundTimer - dt);

            if (Current == State.Grind)
            {
                GrindStep(dt);
            }
            else
            {
                Body.AddForce(Physics.gravity * ExtraGravity, ForceMode.Acceleration);
                int wheelsDown = Suspension();
                bool grounded = wheelsDown >= 2 && ignoreGroundTimer <= 0f;

                if (grounded && Current == State.Air) Land();
                if (Current == State.Bailed) return;
                if (!grounded && Current == State.Grounded) TakeOff();

                if (Current == State.Grounded) GroundStep(dt);
                else AirStep(dt);
            }

            UpdatePose();
            if (Current != State.Bailed) Rider.Follow(DeckTop, Body.rotation);
            ClearLatches();
        }

        /// <summary>Пружины на четырёх колёсах. Возвращает, сколько колёс касается поверхности.</summary>
        private int Suspension()
        {
            int hits = 0;
            Vector3 normalSum = Vector3.zero;
            Vector3 up = transform.up;

            foreach (Vector3 w in Wheels)
            {
                Vector3 origin = transform.TransformPoint(w);
                if (!Physics.Raycast(origin, -up, out RaycastHit hit, RayLength, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;

                hits++;
                normalSum += hit.normal;
                if (ignoreGroundTimer > 0f) continue;

                float compression = RayLength - hit.distance;
                float springVelocity = Vector3.Dot(Body.GetPointVelocity(origin), up);
                float force = compression * springK - springVelocity * damperC;
                if (force > 0f) Body.AddForceAtPosition(up * force, origin);
            }

            if (hits > 0) groundNormal = (normalSum / hits).normalized;
            return hits;
        }

        private void GroundStep(float dt)
        {
            Vector3 n = groundNormal;
            Vector3 forward = Vector3.ProjectOnPlane(transform.forward, n).normalized;
            Vector3 right = Vector3.Cross(n, forward);
            Vector3 v = Body.GetVelocity();
            float vForward = Vector3.Dot(v, forward);
            float vSide = Vector3.Dot(v, right);

            // Наземные трюки: зажатая кнопка.
            groundTrick = GroundTrick.None;
            if (trickHeld[0]) groundTrick = GroundTrick.Manual;
            else if (trickHeld[1]) groundTrick = GroundTrick.LieDown;
            else if (trickHeld[2]) groundTrick = GroundTrick.Powerslide;
            Tricks.GroundStep(groundTrick, dt);

            // Колёса не скользят вбок (в пауэрслайде — скользят и тормозят).
            float grip = groundTrick == GroundTrick.Powerslide ? 2f : LateralGrip;
            Body.AddForce(-right * vSide * grip, ForceMode.Acceleration);

            // Толчок ногой до скорости заезда; W — толкаться сильнее. Лёжа и в слайде не толкаемся.
            float target = cruiseSpeed + (inputY > 0.3f ? PushBonus : 0f) + (boostTimer > 0f ? 6f : 0f);
            bool canPush = groundTrick == GroundTrick.None || groundTrick == GroundTrick.Manual;
            if (canPush && vForward >= -0.5f && vForward < target)
            {
                Body.AddForce(forward * PushAcceleration, ForceMode.Acceleration);
            }
            Body.AddForce(-v * RollingResistance, ForceMode.Acceleration);
            if (groundTrick == GroundTrick.Powerslide)
            {
                Body.AddForce(-forward * Mathf.Sign(vForward) * Mathf.Min(6f, Mathf.Abs(vForward)), ForceMode.Acceleration);
            }

            // Руль: скорость поворота вокруг нормали; на большой скорости поворачивает мягче.
            Vector3 w = Body.angularVelocity;
            float yawRate = Vector3.Dot(w, n);
            float targetYaw = inputX * TurnRate / (1f + Speed / 18f);

            // Помощь: если скейт развернулся почти поперёк пути, мягко доворачиваем вперёд.
            LevelGenerator level = LevelGenerator.Current;
            if (level != null)
            {
                Vector3 path = Vector3.ProjectOnPlane(level.PathForward(Body.position), n).normalized;
                float off = Vector3.SignedAngle(forward, path, n);
                if (Mathf.Abs(off) > 70f && Vector3.Dot(n, Vector3.up) > 0.7f)
                {
                    targetYaw += Mathf.Sign(off) * 1.2f;
                }
            }

            Body.AddTorque(n * (targetYaw - yawRate) * 10f, ForceMode.Acceleration);

            // Прилегание доски к поверхности.
            Vector3 tilt = Vector3.Cross(transform.up, n);
            Vector3 wNoYaw = w - n * yawRate;
            Body.AddTorque(tilt * AlignStrength - wNoYaw * 6f, ForceMode.Acceleration);

            // Присед (S) — заряжает ollie.
            bool crouching = inputY < -0.3f && groundTrick == GroundTrick.None;
            crouchTime = crouching ? crouchTime + dt : 0f;

            // Скатились задом (например, с квотерпайпа без прыжка) — разворачиваемся по ходу движения.
            if (vForward < -1.5f && Vector3.Dot(n, Vector3.up) > 0.9f)
            {
                Body.MoveRotation(Quaternion.AngleAxis(180f, n) * Body.rotation);
            }

            // Перевёрнутая доска на земле — падение.
            upsideDownTimer = Vector3.Dot(transform.up, Vector3.up) < 0f ? upsideDownTimer + dt : 0f;
            if (upsideDownTimer > 0.4f)
            {
                Bail("Перевернулся");
                return;
            }

            if (jumpLatched && groundTrick != GroundTrick.LieDown)
            {
                Ollie(n);
            }
            else
            {
                TryCatchRail();
            }
        }

        private void Ollie(Vector3 n)
        {
            float charge = Mathf.Clamp01(crouchTime / OllieChargeTime);
            Vector3 v = Body.GetVelocity();
            float vn = Vector3.Dot(v, n);
            if (vn < 0f) v -= n * vn;
            v += n * (OllieSpeed + OllieChargeBonus * charge);
            Body.SetVelocity(v);
            crouchTime = 0f;
            ignoreGroundTimer = 0.2f;
            TakeOff();
        }

        private void TakeOff()
        {
            Current = State.Air;
            upsideDownTimer = 0f;
            groundTrick = GroundTrick.None;
            Tricks.OnTakeoff();
        }

        private void AirStep(float dt)
        {
            // Двигаться в воздухе нельзя: на скорость влияет только физика.
            // Кнопки трюков (с направлением или без) — трюк доской; одно направление — вращение тела.
            bool trickPressed = false;
            for (int i = 0; i < GameInput.TrickButtons; i++)
            {
                if (!trickLatched[i]) continue;
                trickPressed = true;
                Tricks.TryStartAirTrick(i, Direction());
                break;
            }

            Vector3 w = Body.angularVelocity;
            bool rotating = !trickPressed && (Mathf.Abs(inputX) > 0.2f || Mathf.Abs(inputY) > 0.2f);
            if (rotating)
            {
                Vector3 target = Vector3.up * inputX * SpinSpeed + transform.right * inputY * FlipSpeed;
                Body.angularVelocity = Vector3.Lerp(w, target, 1f - Mathf.Exp(-8f * dt));
            }
            else
            {
                Body.angularVelocity = w * Mathf.Exp(-AirAngularDamping * dt);
            }

            w = Body.angularVelocity;
            Tricks.AirStep(Vector3.Dot(w, Vector3.up) * Mathf.Rad2Deg, Vector3.Dot(w, transform.right) * Mathf.Rad2Deg, dt);

            if (regrindTimer <= 0f) TryCatchRail();
        }

        private void Land()
        {
            Vector3 n = groundNormal;
            Vector3 v = Body.GetVelocity();

            if (Tricks.InAirTrick)
            {
                Bail("Не докрутил " + Tricks.Current.Name);
                return;
            }

            if (Vector3.Angle(transform.up, n) > MaxLandingTilt)
            {
                Bail("Приземлился криво");
                return;
            }

            Vector3 along = Vector3.ProjectOnPlane(v, n);
            if (along.magnitude > 2f)
            {
                Vector3 forward = Vector3.ProjectOnPlane(transform.forward, n).normalized;
                float angle = Vector3.Angle(forward, along);
                bool fakie = angle > 90f;
                if (fakie) angle = 180f - angle;
                if (angle > MaxLandingSideways)
                {
                    Bail("Приземлился боком");
                    return;
                }

                // Приземлился задом наперёд — разворачиваем доску (езда в свитче упрощена).
                if (fakie)
                {
                    Body.MoveRotation(Quaternion.AngleAxis(180f, n) * Body.rotation);
                }
            }

            Current = State.Grounded;
            Tricks.OnLand();
        }

        // ---------- Грайнд ----------

        private void TryCatchRail()
        {
            if (GrindRail.All.Count == 0) return;
            Vector3 v = Body.GetVelocity();
            if (v.magnitude < 2f || v.y > 2.5f) return;
            Vector3 bottom = Body.position - transform.up * 0.08f;

            foreach (GrindRail candidate in GrindRail.All)
            {
                if (candidate == null || (candidate == lastRail && regrindTimer > 0f)) continue;

                float t = candidate.ClosestT(bottom);
                if (t <= 0.001f || t >= 0.999f) continue;
                Vector3 p = candidate.PointAt(t);
                Vector3 d = bottom - p;
                Vector3 dir = candidate.Direction;
                Vector3 perp = d - dir * Vector3.Dot(d, dir);
                float vertical = perp.y;
                float horizontal = new Vector3(perp.x, 0f, perp.z).magnitude;
                if (horizontal > GrindCatchRadius || vertical < -0.15f || vertical > 0.6f) continue;

                float alongDot = Vector3.Dot(v.normalized, dir);
                if (Mathf.Abs(alongDot) < 0.55f) continue;

                StartGrind(candidate, t, Mathf.Sign(alongDot), Mathf.Abs(Vector3.Dot(v, dir)));
                return;
            }
        }

        private void StartGrind(GrindRail target, float t, float sign, float speed)
        {
            if (Current == State.Grounded) Tricks.OnTakeoff();
            rail = target;
            railT = t;
            railSign = sign;
            railSpeed = Mathf.Max(speed, GrindMinSpeed);
            Body.isKinematic = true;
            Current = State.Grind;
            Tricks.StartGrind(GrindStyleFromInput());
        }

        private GrindStyle GrindStyleFromInput()
        {
            if (trickHeld[0] || trickLatched[0]) return GrindStyle.Boardslide;
            if (trickHeld[1] || trickLatched[1]) return GrindStyle.Nosegrind;
            if (trickHeld[2] || trickLatched[2]) return GrindStyle.Crooked;
            return GrindStyle.FiftyFifty;
        }

        private void GrindStep(float dt)
        {
            if (rail == null)
            {
                LeaveGrind(0f);
                return;
            }

            for (int i = 0; i < GameInput.TrickButtons; i++)
            {
                if (trickLatched[i]) Tricks.SetGrindStyle((GrindStyle)(i + 1));
            }

            Vector3 dir = rail.Direction * railSign;
            float downhill = Vector3.Dot(Physics.gravity * (1f + ExtraGravity), dir);
            railSpeed = Mathf.Max(GrindMinSpeed * 0.5f, railSpeed + (downhill - 0.8f) * dt);
            railT += railSign * railSpeed * dt / Mathf.Max(0.01f, rail.Length);
            Tricks.GrindStep(dt);

            if (jumpLatched)
            {
                LeaveGrind(OllieSpeed);
                return;
            }

            if (railT <= 0f || railT >= 1f)
            {
                LeaveGrind(1.5f);
                return;
            }

            Vector3 position = rail.PointAt(railT) + Vector3.up * 0.1f;
            Quaternion rotation = Quaternion.LookRotation(dir, Vector3.up);
            Body.MovePosition(position);
            Body.MoveRotation(rotation);
        }

        private void LeaveGrind(float upSpeed)
        {
            Vector3 dir = rail != null ? rail.Direction * railSign : transform.forward;
            lastRail = rail;
            rail = null;
            regrindTimer = 0.35f;
            ignoreGroundTimer = 0.15f;
            Body.isKinematic = false;
            Body.SetVelocity(dir * railSpeed + Vector3.up * upSpeed);
            Body.angularVelocity = Vector3.zero;
            Tricks.EndGrind();
            Current = State.Air;
            Tricks.OnTakeoff();
        }

        // ---------- Ускорители и падения ----------

        public void ApplyBoost(Vector3 direction, float amount)
        {
            if (Current == State.Bailed || Current == State.Grind) return;
            Vector3 v = Body.GetVelocity();
            Vector3 dir = Vector3.ProjectOnPlane(direction, groundNormal).normalized;
            float along = Vector3.Dot(v, dir);
            float add = Mathf.Clamp(MaxBoostSpeed - along, 0f, amount);
            Body.AddForce(dir * add, ForceMode.VelocityChange);
            boostTimer = 1.5f;
        }

        private void OnCollisionEnter(Collision collision) => CheckCollision(collision);

        private void OnCollisionStay(Collision collision) => CheckCollision(collision);

        private void CheckCollision(Collision collision)
        {
            if (Current == State.Bailed || Current == State.Grind) return;

            if (Surface.KindOf(collision.collider) == SurfaceKind.Ground)
            {
                // В воздухе доска легла на поверхность боком или вверх колёсами — падение.
                if (Current == State.Air && collision.contactCount > 0 &&
                    Vector3.Dot(transform.up, collision.GetContact(0).normal) < 0.4f)
                {
                    Bail("Приземлился криво");
                }
                return;
            }

            Vector3 normal = collision.contactCount > 0 ? collision.GetContact(0).normal : -transform.forward;
            float impact = Mathf.Abs(Vector3.Dot(collision.relativeVelocity, normal));
            if (impact > CrashImpactSpeed)
            {
                Bail("Врезался в " + (collision.collider.name == "Wall" ? "стену" : "препятствие"));
            }
        }

        public void Bail(string reason)
        {
            if (Current == State.Bailed) return;
            if (Current == State.Grind)
            {
                rail = null;
                Body.isKinematic = false;
            }

            Current = State.Bailed;
            Tricks.Bail();
            Rider.Bail(Body.GetVelocity());
            Body.angularVelocity += new Vector3(Random.Range(-6f, 6f), Random.Range(-3f, 3f), Random.Range(-6f, 6f));
            Bailed?.Invoke(reason);
        }

        // ---------- Позы ----------

        private void UpdatePose()
        {
            bool grinding = Current == State.Grind;
            boardVisual.localRotation = Tricks.BoardPose(Current == State.Grounded ? groundTrick : GroundTrick.None, grinding);

            RiderPose pose = RiderPose.Stand;
            if (grinding) pose = RiderPose.Grind;
            else if (Current == State.Air)
            {
                if (Tricks.Current != null && Tricks.Current.IsGrab) pose = RiderPose.Grab;
                else pose = RiderPose.Crouch;
            }
            else if (groundTrick == GroundTrick.LieDown) pose = RiderPose.LieDown;
            else if (groundTrick == GroundTrick.Manual) pose = RiderPose.Manual;
            else if (crouchTime > 0f) pose = RiderPose.Crouch;
            Rider.SetPose(pose);
        }
    }
}
