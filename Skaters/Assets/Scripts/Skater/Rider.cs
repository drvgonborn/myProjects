using UnityEngine;

namespace Skaters
{
    /// <summary>Поза скейтера.</summary>
    public enum RiderPose { Stand, Crouch, LieDown, Grab, Manual, Grind }

    /// <summary>
    /// Скейтер — отдельное от доски тело. Пока он едет, он стоит на доске (кинематическое тело следует за ней),
    /// а голова и корпус — триггер: если врезаться ими в препятствие или вывеску, скейтер падает.
    /// При падении скейтер становится обычным физическим телом и кувыркается сам, отдельно от доски.
    /// </summary>
    public class Rider : MonoBehaviour
    {
        /// <summary>Вызывается, когда корпус или голова задели препятствие.</summary>
        public System.Action<string> HitObstacle;

        public Rigidbody Body { get; private set; }
        public bool Bailed { get; private set; }

        private CapsuleCollider capsule;
        private Transform model;
        private Transform torso;
        private Transform head;
        private Transform armL, armR, legL, legR;
        private Rigidbody board;

        private RiderPose pose = RiderPose.Stand;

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

            // Модель развёрнута боком к направлению езды — как стоят на скейте.
            model = new GameObject("Model").transform;
            model.SetParent(transform, false);
            model.localRotation = Quaternion.Euler(0f, 90f, 0f);

            var skin = new Color(0.95f, 0.8f, 0.65f);
            var pants = new Color(0.2f, 0.25f, 0.35f);
            torso = Part("Torso", PrimitiveType.Capsule, new Vector3(0f, 1.15f, 0f), new Vector3(0.45f, 0.35f, 0.3f), shirt);
            head = Part("Head", PrimitiveType.Sphere, new Vector3(0f, 1.68f, 0f), Vector3.one * 0.3f, skin);
            armL = Part("ArmL", PrimitiveType.Cube, new Vector3(-0.3f, 1.15f, 0f), new Vector3(0.12f, 0.6f, 0.12f), shirt);
            armR = Part("ArmR", PrimitiveType.Cube, new Vector3(0.3f, 1.15f, 0f), new Vector3(0.12f, 0.6f, 0.12f), shirt);
            legL = Part("LegL", PrimitiveType.Cube, new Vector3(-0.22f, 0.45f, 0f), new Vector3(0.16f, 0.8f, 0.16f), pants);
            legR = Part("LegR", PrimitiveType.Cube, new Vector3(0.22f, 0.45f, 0f), new Vector3(0.16f, 0.8f, 0.16f), pants);

            SetPose(RiderPose.Stand, true);
        }

        private Transform Part(string name, PrimitiveType type, Vector3 pos, Vector3 scale, Color color)
        {
            Transform t = Shapes.Create(type, name, model, pos, scale, color).transform;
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
        }

        public void SetPose(RiderPose newPose, bool force = false)
        {
            if (!force && newPose == pose) return;
            pose = newPose;

            model.localPosition = Vector3.zero;
            model.localRotation = Quaternion.Euler(0f, 90f, 0f);
            model.localScale = Vector3.one;
            armL.localRotation = armR.localRotation = Quaternion.identity;
            armL.localPosition = new Vector3(-0.3f, 1.15f, 0f);
            armR.localPosition = new Vector3(0.3f, 1.15f, 0f);

            switch (pose)
            {
                case RiderPose.Stand:
                case RiderPose.Grind:
                    SetCapsule(1, 1.6f, 0.95f);
                    break;

                case RiderPose.Manual:
                    model.localRotation = Quaternion.Euler(0f, 90f, 0f) * Quaternion.Euler(0f, 0f, 10f);
                    SetCapsule(1, 1.6f, 0.95f);
                    break;

                case RiderPose.Crouch:
                    model.localScale = new Vector3(1.05f, 0.62f, 1.05f);
                    SetCapsule(1, 1.05f, 0.62f);
                    break;

                case RiderPose.Grab:
                    model.localScale = new Vector3(1.05f, 0.62f, 1.05f);
                    armR.localPosition = new Vector3(0.25f, 0.55f, 0.15f);
                    armR.localRotation = Quaternion.Euler(-30f, 0f, 0f);
                    SetCapsule(1, 1.05f, 0.62f);
                    break;

                case RiderPose.LieDown:
                    // Лёжа на спине вдоль доски, ногами вперёд: высота всего ~0,55 м.
                    model.localRotation = Quaternion.Euler(-90f, 0f, 0f) * Quaternion.Euler(0f, 0f, 0f);
                    model.localPosition = new Vector3(0f, 0.3f, 0.75f);
                    model.localScale = new Vector3(1f, 0.95f, 1f);
                    SetCapsule(2, 1.7f, 0.3f);
                    break;
            }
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
            SetPose(RiderPose.Crouch);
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
