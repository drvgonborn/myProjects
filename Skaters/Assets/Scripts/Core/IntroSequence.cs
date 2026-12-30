using UnityEngine;

namespace Skaters
{
    /// <summary>
    /// Заставка в начале игры, около 2,5 секунды: скейтер идёт по площадке мини-рампа с доской в руке,
    /// у края бросает её на скат, запрыгивает и съезжает. Внизу управление переходит к игроку.
    /// Движение задано кодом, физика включается только в конце.
    /// </summary>
    public class IntroSequence
    {
        // Моменты времени от начала, в секундах.
        private const float TossStart = 0.95f;
        private const float TossEnd = 1.3f;
        private const float JumpStart = 1.2f;
        private const float JumpEnd = 1.65f;

        private const float RideHeight = 0.25f;
        private const float DeckDrop = 0.07f;
        private const float StepLength = 0.6f;
        private const float RollStartSpeed = 2.5f;
        private const float RollGravity = 36f;

        private readonly SkateboardController board;
        private readonly Transform camera;
        private readonly ZoneBuilder.MiniRamp ramp;

        private float time;
        private float angle;
        private float speed = RollStartSpeed;
        private Vector3 jumpFrom;

        public bool Finished { get; private set; }

        public IntroSequence(SkateboardController board, Camera cam, ZoneBuilder.MiniRamp ramp)
        {
            this.board = board;
            this.ramp = ramp;
            camera = cam.transform;
            angle = ramp.Angle - 9f;

            board.BeginCinematic();
            board.Rider.FacingYaw = -90f;
            board.Rider.SetPose(RiderPose.Walk, true);
            cam.fieldOfView = 52f;
            Step(0f);
        }

        /// <summary>Пропустить: скейтер сразу внизу ската и уже едет.</summary>
        public void Skip()
        {
            if (!Finished) Finish(12f);
        }

        public void Step(float dt)
        {
            if (Finished) return;
            time += dt;
            Rider rider = board.Rider;

            // Идёт к краю площадки.
            float walkFrom = ramp.DeckStart + 0.35f;
            float walkTo = ramp.LipZ - 0.3f;
            float walked = Mathf.Lerp(0f, walkTo - walkFrom, Mathf.Clamp01(time / JumpStart));
            var ground = new Vector3(0f, ramp.Height, walkFrom + walked);
            rider.WalkPhase = walked / StepLength;

            // Скейт: в руке, потом летит на скат, потом катится.
            SurfacePose(angle, out Vector3 rollPosition, out Quaternion rollRotation);
            Quaternion carried = Quaternion.Euler(0f, 0f, -90f);
            Vector3 inHand = ground + new Vector3(0.4f, 0.82f, 0.08f) + carried * Vector3.up * 0.1f;
            float toss = Mathf.InverseLerp(TossStart, TossEnd, time);
            Vector3 boardPosition = Vector3.Lerp(inHand, rollPosition, toss) + Vector3.up * (Mathf.Sin(toss * Mathf.PI) * 0.25f);
            Quaternion boardRotation = Quaternion.Slerp(carried, rollRotation, Mathf.SmoothStep(0f, 1f, toss));

            if (time < JumpStart)
            {
                jumpFrom = ground;
                rider.Snap(ground, Quaternion.identity);
            }
            else if (time < JumpEnd)
            {
                // Запрыгивает и в прыжке разворачивается боком.
                float k = Mathf.InverseLerp(JumpStart, JumpEnd, time);
                Vector3 deck = rollPosition - rollRotation * Vector3.up * DeckDrop;
                rider.FacingYaw = 0f;
                rider.SetPose(k < 0.75f ? RiderPose.Air : RiderPose.Crouch);
                rider.Snap(Vector3.Lerp(jumpFrom, deck, k) + Vector3.up * (Mathf.Sin(k * Mathf.PI) * 0.5f),
                    Quaternion.Slerp(Quaternion.identity, rollRotation, Mathf.SmoothStep(0f, 1f, k)));
            }
            else
            {
                // Съезжает по дуге: чем ниже, тем быстрее.
                rider.SetPose(RiderPose.Crouch);
                speed += RollGravity * Mathf.Sin(angle * Mathf.Deg2Rad) * dt;
                angle -= speed * dt / ramp.Radius * Mathf.Rad2Deg;
                if (angle <= 0f)
                {
                    Finish(speed);
                    return;
                }

                SurfacePose(angle, out boardPosition, out boardRotation);
                rider.Snap(boardPosition - boardRotation * Vector3.up * DeckDrop, boardRotation);
            }

            board.transform.SetPositionAndRotation(boardPosition, boardRotation);
            MoveCamera(dt);
        }

        /// <summary>Положение доски на ближнем скате под углом a (0 — низ ската).</summary>
        private void SurfacePose(float a, out Vector3 position, out Quaternion rotation)
        {
            float r = a * Mathf.Deg2Rad;
            var normal = new Vector3(0f, Mathf.Cos(r), Mathf.Sin(r));
            var down = new Vector3(0f, -Mathf.Sin(r), Mathf.Cos(r));
            position = new Vector3(0f, ramp.Radius * (1f - Mathf.Cos(r)), ramp.BottomZ - ramp.Radius * Mathf.Sin(r)) + normal * RideHeight;
            rotation = Quaternion.LookRotation(down, normal);
        }

        private void Finish(float exitSpeed)
        {
            Finished = true;
            board.EndCinematic(new Vector3(0f, RideHeight, ramp.BottomZ + 0.2f), Quaternion.identity, Vector3.forward * exitSpeed);
        }

        /// <summary>Камера сбоку, как на схеме рампы: видно площадку, оба ската и скейтера.</summary>
        private void MoveCamera(float dt)
        {
            float k = Mathf.SmoothStep(0f, 1f, time / 2.4f);
            camera.position = Vector3.Lerp(new Vector3(7.6f, 5f, ramp.LipZ + 6f), new Vector3(6.2f, 4.2f, ramp.LipZ + 1.5f), k);
            Vector3 look = board.Rider.transform.position + Vector3.up * 0.8f + Vector3.forward * 1.2f;
            Quaternion aim = Quaternion.LookRotation(look - camera.position, Vector3.up);
            camera.rotation = dt <= 0f ? aim : Quaternion.Slerp(camera.rotation, aim, 1f - Mathf.Exp(-8f * dt));
        }
    }
}
