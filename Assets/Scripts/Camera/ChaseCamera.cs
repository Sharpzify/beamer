using UnityEngine;
using UnityEngine.InputSystem;

namespace Beamer.Camera
{
    /// <summary>Chase camera that follows the direction of travel, avoids walls and reacts to speed and crashes.</summary>
    public sealed class ChaseCamera : MonoBehaviour
    {
        private enum View { Chase, Far, Hood }

        [SerializeField] private float distance = 5.6f;
        [SerializeField] private float height = 1.15f;
        [SerializeField] private float yawSharpness = 5.5f;
        [SerializeField] private float lookSensitivity = 0.18f;
        [SerializeField] private float speedFieldOfView = 18f;
        [SerializeField] private float nitroFieldOfView = 9f;
        [SerializeField] private float recentreDelay = 2f;

        private Transform target;
        private Beamer.Vehicle.CubeCarController car;
        private UnityEngine.Camera attachedCamera;
        private View view;
        private float yaw;
        private float orbitYaw;
        private float orbitPitch = 11f;
        private float idleTime;
        private float shake;
        private float roll;
        private float currentDistance;
        private float smoothedHeight;

        private void Awake()
        {
            attachedCamera = GetComponent<UnityEngine.Camera>();
            currentDistance = distance;
        }

        public void SetTarget(Transform value)
        {
            target = value;
            car = value != null ? value.GetComponent<Beamer.Vehicle.CubeCarController>() : null;
            if (car != null) { car.Moved += Snap; car.NitroKicked += Kick; }
            Snap();
        }

        private void OnDestroy()
        {
            if (car != null) { car.Moved -= Snap; car.NitroKicked -= Kick; }
        }

        private float kick, pull;

        /// <summary>Boost punches the view wide and leaves the camera behind for a moment.</summary>
        private void Kick(int stage)
        {
            kick = 0.6f + stage * 0.25f;
            AddShake(0.1f + stage * 0.09f);
        }

        private Vector3 blastCentre;
        private float blastTime = -1f;

        /// <summary>Pulls back and up from the exploding car to show the whole city going with it.</summary>
        public void WatchBlast(Vector3 centre)
        {
            blastCentre = centre;
            blastTime = 0f;
            jolt = 1f;
            quake = 1f;
        }

        private Vector3 arrestCentre;
        private float arrestTime = -1f;

        /// <summary>Slowly around the car while the officers close in.</summary>
        public void WatchArrest(Vector3 centre)
        {
            arrestCentre = centre;
            arrestTime = 0f;
        }

        private void FollowArrest(float dt)
        {
            arrestTime += dt;
            float t = Mathf.SmoothStep(0f, 1f, arrestTime / 2.5f);
            float far = car.OnFoot ? Mathf.Lerp(6f, 4.2f, t) : Mathf.Lerp(9f, 6.5f, t) * Mathf.Lerp(1f, car.Spec.CameraDistance, 0.6f);
            Vector3 focus = arrestCentre + Vector3.up * 0.9f;
            Vector3 wanted = focus + Quaternion.Euler(0f, yaw + 150f + arrestTime * 11f, 0f) * Vector3.back * far + Vector3.up * Mathf.Lerp(3.4f, 2.2f, t);
            if (UnityEngine.Physics.Linecast(focus, wanted, out RaycastHit wall, 1, QueryTriggerInteraction.Ignore) && wall.rigidbody == null) wanted = Vector3.Lerp(focus, wall.point, 0.9f);
            transform.position = Vector3.Lerp(transform.position, wanted, 1f - Mathf.Exp(-3.5f * dt));
            transform.rotation = Quaternion.LookRotation(focus - transform.position);
            attachedCamera.fieldOfView = Mathf.Lerp(attachedCamera.fieldOfView, 52f, 1f - Mathf.Exp(-3f * dt));
        }

        private float quake;

        /// <summary>Another bang while the city goes down.</summary>
        public void Quake(float amount) => quake = Mathf.Min(1.15f, quake + amount);

        /// <summary>A new place was found: the view opens up for a moment.</summary>
        public void Celebrate(float amount) { kick = Mathf.Max(kick, amount); AddShake(0.25f * amount); }

        private void FollowBlast(float dt)
        {
            quake = Mathf.MoveTowards(quake, 0f, dt * 0.3f);
            blastTime += dt;
            float t = Mathf.SmoothStep(0f, 1f, blastTime / 4.2f);
            Quaternion around = Quaternion.Euler(0f, yaw + blastTime * 7f, 0f);
            Vector3 wanted = blastCentre + around * Vector3.back * Mathf.Lerp(8f, 105f, t) + Vector3.up * Mathf.Lerp(3f, 62f, t);
            transform.position = Vector3.Lerp(transform.position, wanted, 1f - Mathf.Exp(-6f * dt)) + ShakeOffset(0f);
            transform.rotation = Quaternion.LookRotation(blastCentre + Vector3.up * Mathf.Lerp(1.5f, 14f, t) - transform.position);
            // The whole picture heaves and rattles: turning the camera is what makes it feel like the ground is going.
            float hard = 0.5f * quake * quake * Beamer.Core.GameSettings.ShakeScale, t1 = Time.unscaledTime * 21f, t2 = Time.unscaledTime * 6.5f;
            float Noise(float a, float b) => Mathf.PerlinNoise(a, b) * 2f - 1f;
            transform.rotation *= Quaternion.Euler((Noise(t1, 3f) * 2.6f + Noise(t2, 9f) * 2.2f) * hard, (Noise(5f, t1) * 2.6f + Noise(t2, 17f) * 1.8f) * hard, (Noise(t1, t1 + 31f) * 3.4f + Noise(41f, t2) * 4f) * hard);
            transform.position += new Vector3(Noise(t1, 51f), Noise(61f, t1), Noise(t1, 71f)) * (hard * Mathf.Lerp(0.35f, 2.2f, t));
            attachedCamera.fieldOfView = Mathf.Lerp(attachedCamera.fieldOfView, 64f - quake * 6f, 1f - Mathf.Exp(-3f * dt));
        }

        // ---- on foot ----

        private float walkYaw, walkPitch = 12f, walkDistance = 3.6f, walkClear = 3.6f, walkIdle, blend = 1f;
        private bool walked;
        private Vector3 blendAt;
        private Quaternion blendTurn;

        /// <summary>For a little scene around the car: watch it from this side, a bit further away. The mouse has a break.</summary>
        public float? Beside { get; set; }

        /// <summary>1 while the player aims: closer, over the shoulder.</summary>
        public float Aim { get; set; }
        /// <summary>The view jumps up a little with every shot.</summary>
        public void Recoil(float power) { walkPitch = Mathf.Clamp(walkPitch - power * 0.9f, -28f, 65f); walkYaw += Random.Range(-0.3f, 0.3f) * power; walkIdle = 0f; }
        /// <summary>Turns the view on foot at once.</summary>
        public void LookAlong(float yawDegrees, float pitchDegrees)
        {
            walked = true;
            blend = 1f;
            walkYaw = yawDegrees;
            walkPitch = pitchDegrees;
            walkIdle = 0f;
            walkClear = 1f;
            smoothedHeight = car.Place.y;
        }

        /// <summary>From wherever the view is now it glides over to the new one.</summary>
        private void Glide()
        {
            blend = 0f;
            blendAt = transform.position;
            blendTurn = transform.rotation;
        }

        /// <summary>Over the shoulder; the mouse looks around without a button.</summary>
        private void FollowWalker(float dt)
        {
            Vector2 delta = Vector2.zero;
            if (Mouse.current != null)
            {
                if (Cursor.lockState == CursorLockMode.Locked) delta = Mouse.current.delta.ReadValue() * (lookSensitivity * 0.7f);
                walkDistance = Mathf.Clamp(walkDistance - Mouse.current.scroll.ReadValue().y * 0.0025f, 2f, 7f);
            }
            if (Gamepad.current != null) delta += Gamepad.current.rightStick.ReadValue() * (150f * dt);
            walkIdle = delta.sqrMagnitude > 0.0001f ? 0f : walkIdle + dt;
            walkYaw += delta.x;
            if (walkIdle > 1.2f) walkYaw += Beamer.Input.DriveInput.Walk.x * 55f * dt; // without a mouse the view follows the way they turn
            walkPitch = Mathf.Clamp(walkPitch - delta.y, -28f, 65f);
            Vector3 me = car.Place;
            smoothedHeight = Mathf.Abs(smoothedHeight - me.y) > 6f ? me.y : Mathf.Lerp(smoothedHeight, me.y, 1f - Mathf.Exp(-11f * dt));
            Quaternion look = Quaternion.Euler(walkPitch, walkYaw, 0f);
            Vector3 focus = new Vector3(me.x, smoothedHeight + 1.5f, me.z);
            float reach = Mathf.Lerp(Beamer.World.WorldMood.Indoors ? Mathf.Min(walkDistance, 2.9f) : walkDistance, 1.7f, Aim);
            Vector3 back = (look * new Vector3(Mathf.Lerp(0.45f, 0.62f, Aim), 0.12f, -reach)).normalized;
            float clear = reach;
            int count = UnityEngine.Physics.SphereCastNonAlloc(focus, 0.22f, back, castHits, reach, ~(1 << Beamer.World.CityBuilder.PropLayer | 1 << Beamer.Game.Walker.Layer), QueryTriggerInteraction.Ignore);
            bool over = Beamer.World.WorldMood.Indoors && walkPitch > -4f; // in a shop the view goes over the shelves
            for (int i = 0; i < count; i++) if (castHits[i].distance > 0f && !(over && castHits[i].collider.bounds.max.y < focus.y + 0.12f) && (castHits[i].rigidbody == null || castHits[i].rigidbody.mass > 400f && castHits[i].rigidbody.linearVelocity.sqrMagnitude < 1f)) clear = Mathf.Min(clear, castHits[i].distance);
            walkClear = clear < walkClear ? clear : Mathf.Lerp(walkClear, clear, 1f - Mathf.Exp(-4f * dt));
            shake = Mathf.MoveTowards(shake, 0f, dt * 1.6f);
            jolt = Mathf.MoveTowards(jolt, 0f, dt * 1.6f);
            transform.SetPositionAndRotation(focus + back * walkClear + ShakeOffset(0f), look);
            attachedCamera.fieldOfView = Mathf.Lerp(attachedCamera.fieldOfView, Beamer.Core.GameSettings.BaseFieldOfView + car.WalkerVelocity.magnitude * 0.7f - Aim * 16f, 1f - Mathf.Exp(-(4f + Aim * 8f) * dt));
        }

        private void Snap()
        {
            if (car != null && (car.Swapping || car.OnFoot)) return;
            blastTime = arrestTime = -1f;
            quake = 0f;
            if (target == null) return;
            yaw = target.eulerAngles.y;
            orbitYaw = 0f;
            shake = jolt = 0f;
            smoothedHeight = target.position.y;
        }

        private float jolt;
        /// <summary>A crash: shakes half as far as everything else.</summary>
        public void Jolt(float amount) => jolt = Mathf.Clamp01(jolt + amount);

        public void AddShake(float amount) => shake = Mathf.Clamp01(shake + amount);

        private void LateUpdate()
        {
            if (target == null || car == null || Time.deltaTime <= 0f) return;
            float dt = Time.deltaTime;
            if (blastTime >= 0f)
            {
                shake = Mathf.MoveTowards(shake, 0f, dt * 0.45f);
                jolt = Mathf.MoveTowards(jolt, 0f, dt * 0.45f);
                FollowBlast(dt);
                return;
            }
            if (arrestTime >= 0f) { FollowArrest(dt); return; }
            if (car.OnFoot != walked)
            {
                walked = car.OnFoot;
                Glide();
                if (walked) { walkYaw = transform.eulerAngles.y; walkPitch = 12f; walkIdle = 0f; }
                else { yaw = target.eulerAngles.y; orbitYaw = Mathf.DeltaAngle(yaw, transform.eulerAngles.y); idleTime = recentreDelay; smoothedHeight = target.position.y; }
            }
            if (walked) FollowWalker(dt); else FollowCar(dt);
            if (blend >= 1f) return;
            blend = Mathf.Min(1f, blend + dt / 0.75f);
            float t = Mathf.SmoothStep(0f, 1f, blend);
            transform.SetPositionAndRotation(Vector3.Lerp(blendAt, transform.position, t), Quaternion.Slerp(blendTurn, transform.rotation, t));
        }

        private void FollowCar(float dt)
        {
            if (Beamer.Input.DriveInput.CameraPressed) view = (View)(((int)view + 1) % 3);
            ReadOrbit(dt);

            float speed01 = Mathf.Clamp01(Mathf.Abs(car.Speed) / 55f);
            float fov = Beamer.Core.GameSettings.BaseFieldOfView + speed01 * speedFieldOfView + (car.NitroActive ? nitroFieldOfView * (0.55f + car.NitroStage * 0.25f) : 0f) + kick * 9f;
            kick = Mathf.MoveTowards(kick, 0f, dt * 1.9f);
            pull = Mathf.Lerp(pull, car.NitroActive ? 0.4f + car.NitroStage * 0.45f + kick * 0.7f : 0f, 1f - Mathf.Exp(-5f * dt));
            attachedCamera.fieldOfView = Mathf.Lerp(attachedCamera.fieldOfView, fov, 1f - Mathf.Exp(-4f * dt));
            shake = Mathf.MoveTowards(shake, 0f, dt * 1.6f);
            jolt = Mathf.MoveTowards(jolt, 0f, dt * 1.6f);

            if (view == View.Hood && !Beside.HasValue)
            {
                Quaternion look = target.rotation * Quaternion.Euler(3f, orbitYaw, 0f);
                transform.SetPositionAndRotation(target.TransformPoint(car.Spec.Eye) + ShakeOffset(speed01) * 0.5f, look);
                return;
            }

            // Blend from the car's heading to its travel direction, so slides show the car side-on.
            Vector3 heading = Vector3.ProjectOnPlane(target.forward, Vector3.up);
            Vector3 travel = Vector3.ProjectOnPlane(car.Body.linearVelocity, Vector3.up);
            if (car.Tricking) heading = travel; // the nose points everywhere during a flip, so follow the flight
            else if (car.Speed > 5f) heading = heading.normalized + travel.normalized * 0.7f;
            if (heading.sqrMagnitude > 0.05f)
            {
                float wanted = Quaternion.LookRotation(heading).eulerAngles.y;
                yaw = Mathf.LerpAngle(yaw, wanted, 1f - Mathf.Exp(-yawSharpness * dt));
            }

            smoothedHeight = Mathf.Lerp(smoothedHeight, target.position.y, 1f - Mathf.Exp(-14f * dt));
            Vector3 focus = new Vector3(target.position.x, smoothedHeight + height * car.Spec.CameraHeight / 1.15f, target.position.z);
            Quaternion orbit = Quaternion.Euler(orbitPitch, yaw + orbitYaw, 0f);
            float wantedDistance = (view == View.Far ? distance * 1.7f : distance) * car.Spec.CameraDistance + speed01 * 0.9f + pull + (Beside.HasValue ? 3.5f : 0f);
            float clear = wantedDistance;
            RaycastHit[] hits = castHits;
            int count = UnityEngine.Physics.SphereCastNonAlloc(focus, 0.3f, orbit * Vector3.back, hits, wantedDistance, ~(1 << Beamer.World.CityBuilder.PropLayer), QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (hits[i].rigidbody == null && hits[i].distance > 0f) clear = Mathf.Min(clear, hits[i].distance);
            // Move in instantly when something blocks the view, ease back out afterwards.
            currentDistance = clear < currentDistance ? clear : Mathf.Lerp(currentDistance, clear, 1f - Mathf.Exp(-3f * dt));

            Vector3 position = focus + orbit * Vector3.back * currentDistance;
            Vector3 lookAt = focus + orbit * Vector3.forward * 4f;
            // Lean a little into slides.
            float lean = car.GroundedWheels > 2 ? Mathf.Clamp(car.SlipAngle, -45f, 45f) * 0.09f : 0f;
            roll = Mathf.Lerp(roll, lean, 1f - Mathf.Exp(-4f * dt));
            transform.SetPositionAndRotation(position + ShakeOffset(speed01),
                Quaternion.LookRotation(lookAt - position) * Quaternion.Euler(0f, 0f, roll));
        }

        private readonly RaycastHit[] castHits = new RaycastHit[8];

        private Vector3 ShakeOffset(float speed01)
        {
            float rumble = Mathf.Max(0f, speed01 - 0.45f) * 0.03f + car.NitroStage * 0.011f;
            float amount = (rumble + shake * shake * 0.45f + jolt * jolt * 0.225f) * Beamer.Core.GameSettings.ShakeScale;
            float t = Time.time * 27f;
            return new Vector3(Mathf.PerlinNoise(t, 0f) - 0.5f, Mathf.PerlinNoise(0f, t) - 0.5f, Mathf.PerlinNoise(t, t) - 0.5f) * (2f * amount);
        }

        private void ReadOrbit(float dt)
        {
            if (Beside.HasValue)
            {
                orbitYaw = Mathf.LerpAngle(orbitYaw, Beside.Value, 1f - Mathf.Exp(-3.5f * dt));
                orbitPitch = Mathf.Lerp(orbitPitch, 14f, 1f - Mathf.Exp(-3.5f * dt));
                return;
            }
            Vector2 delta = Vector2.zero;
            if (Mouse.current != null)
            {
                if (Mouse.current.rightButton.isPressed) delta += Mouse.current.delta.ReadValue() * lookSensitivity;
                distance = Mathf.Clamp(distance - Mouse.current.scroll.ReadValue().y * 0.0025f, 3.5f, 11f);
            }
            if (Gamepad.current != null) delta += Gamepad.current.rightStick.ReadValue() * (150f * dt);
            idleTime = delta.sqrMagnitude > 0.0001f || (Mouse.current != null && Mouse.current.rightButton.isPressed) ? 0f : idleTime + dt;
            orbitYaw = Mathf.Repeat(orbitYaw + delta.x + 180f, 360f) - 180f;
            orbitPitch = Mathf.Clamp(orbitPitch - delta.y, -4f, 60f);
            if (idleTime < recentreDelay) return;
            float t = 1f - Mathf.Exp(-3f * dt);
            orbitYaw = Mathf.Lerp(orbitYaw, 0f, t);
            orbitPitch = Mathf.Lerp(orbitPitch, 11f, t);
        }
    }
}
