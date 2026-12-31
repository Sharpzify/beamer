using UnityEngine;

namespace Beamer.Vehicle
{
    /// <summary>
    /// Player car: WheelCollider suspension, a six-speed automatic, nitro, and arcade helpers
    /// (traction control, anti-lock brakes, counter-steer assist) so it is fun on a keyboard.
    /// The transform origin sits on the ground between the wheels.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // only shared scratch data and constants
    public sealed class CubeCarController : MonoBehaviour
    {
        private static readonly string[] WheelLabels = { "FL", "FR", "RL", "RR" };
        private static readonly float[] GearRatios = { 3.3f, 2.2f, 1.6f, 1.24f, 0.98f, 0.78f };
        private const float ReverseRatio = 3.2f;

        [Header("Handling")]
        [SerializeField] private float lowSpeedSteerAngle = 34f;
        [SerializeField] private float highSpeedSteerAngle = 7f;
        [SerializeField] private float steerTime = 0.09f;
        [SerializeField] private float tireGrip = 1.7f;
        [SerializeField] private float handbrakeGrip = 0.62f;
        [SerializeField] private float frontBrakeTorque = 3200f;
        [SerializeField] private float rearBrakeTorque = 2000f;
        [SerializeField] private float reverseSpeedKph = 45f;

        // Set by Fit from the car and its upgrades.
        private float WheelRadius = 0.35f, SuspensionTravel = 0.22f, antiRoll = 7000f, drag = 0.9f, downforce = 1.1f, thirst = 1f, brakeScale = 1f, airSpeed = StockAirSpeed;

        [Header("Engine and Fuel")]
        [SerializeField] private float peakTorque = 470f;
        [SerializeField] private float idleRpm = 900f;
        [SerializeField] private float redlineRpm = 6800f;
        [SerializeField] private float finalDriveRatio = 4.6f;
        [SerializeField] private float shiftSeconds = 0.16f;
        [SerializeField] private float nitroForce = 9500f;
        [SerializeField] private float nitroSeconds = 4.4f;
        [SerializeField] private float fuelCapacityLiters = 55f;
        [SerializeField] private float idleFuelLitersPerSecond = 0.007f;
        [SerializeField] private float fullThrottleFuelLitersPerSecond = 0.19f;
        [SerializeField] private float ambientTemperatureC = 20f;

        private readonly WheelCollider[] wheels = new WheelCollider[4];
        private readonly Transform[] wheelVisuals = new Transform[4];
        private readonly float[] camber = new float[4];
        private readonly WheelHit[] hits = new WheelHit[4];
        private readonly bool[] grounded = new bool[4];
        private Rigidbody body;
        private Vector3 spawnPosition;
        private Quaternion spawnRotation;
        private float steering;
        private float steerVelocity;
        private float shiftTimer;
        private float highRevs;
        private float holdGear;
        private bool wheelsTooFast;
        private int staleContacts;
        private float rearGrip = 1f, surfaceGrip = 1f;
        private int gear = 1;
        private bool reverseGear;
        private bool nitroLocked;
        /// <summary>Taken away for a while as a punishment.</summary>
        public bool NoNitro { get; set; }

        public Rigidbody Body => body;

        /// <summary>The player while they are on foot, or null while they sit in the car.</summary>
        public Transform Walker { get; set; }
        public Vector3 WalkerVelocity { get; set; }
        public bool OnFoot => Walker != null;
        /// <summary>Whatever the player is right now: this car, or their own two feet.</summary>
        public Transform Me => Walker != null ? Walker : transform;
        public Vector3 Place => Me.position;
        public Vector3 Motion => Walker != null ? WalkerVelocity : body != null ? body.linearVelocity : Vector3.zero;
        /// <summary>Nobody sits in it: the engine is off and the brakes are on.</summary>
        public bool Empty { get; set; }
        /// <summary>The player changes into another car: this is not a jump across the map.</summary>
        public bool Swapping { get; private set; }

        /// <summary>Holds the empty car where it is, for when the world around it is not there any more.</summary>
        public void Freeze(bool on)
        {
            if (body.isKinematic == on) return;
            if (on) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
            body.collisionDetectionMode = on ? CollisionDetectionMode.ContinuousSpeculative : CollisionDetectionMode.ContinuousDynamic;
            body.isKinematic = on;
        }

        /// <summary>Takes the place of a car that the player got into.</summary>
        public void Become(Vector3 position, Quaternion rotation, float health, float fuel)
        {
            Swapping = true;
            PlaceAt(position, rotation);
            Swapping = false;
            Health = health;
            FuelLiters = fuelCapacityLiters * Mathf.Clamp01(fuel);
            EngineTemperatureC = 80f;
            stall = 0f;
            Punctured = 0f;
        }

        public float EngineRpm { get; private set; }
        public float FuelLiters { get; private set; }
        public float FuelCapacityLiters => fuelCapacityLiters;
        public float FuelFraction => fuelCapacityLiters <= 0f ? 0f : Mathf.Clamp01(FuelLiters / fuelCapacityLiters);
        public bool EngineRunning => FuelLiters > 0f && !Destroyed && stall <= 0f && !Empty;
        /// <summary>The engine blew from overheating and is dead for a moment.</summary>
        public bool Stalled => stall > 0f;
        private float stall;
        /// <summary>Raised when the engine boils over: bang, flames, and a few seconds without power.</summary>
        public event System.Action EngineBlew;
        public bool IsReverse => reverseGear;
        public float RpmNormalized => redlineRpm <= 0f ? 0f : Mathf.Clamp01(EngineRpm / redlineRpm);
        public float EngineTemperatureC { get; private set; }
        public const float HotC = 110f, BoilingC = 126f;
        /// <summary>0 while the engine is fine, 1 when it is boiling. A hot engine loses power, a boiling one damages the car.</summary>
        public float Overheat => Mathf.InverseLerp(HotC, BoilingC, EngineTemperatureC);
        /// <summary>False after nitro ran dry, until a little has built up again.</summary>
        public bool NitroReady => !nitroLocked && !NoNitro;
        /// <summary>Signed forward speed in metres per second.</summary>
        public float Speed => body == null ? 0f : Vector3.Dot(body.linearVelocity, transform.forward);
        public int Gear => reverseGear ? -1 : gear;
        public float NitroFraction { get; private set; } = 1f;
        public bool NitroActive { get; private set; }
        /// <summary>0 while off, then 1, 2 and 3 the longer the button is held. Every step is a new kick.</summary>
        public int NitroStage { get; private set; }
        private float nitroTime;
        private static readonly float[] StageStart = { 0f, 1.1f, 2.4f }, StagePower = { 0.85f, 1.25f, 1.8f }, StageKick = { 1.7f, 2f, 3f };
        /// <summary>Boost started or stepped up; the number is the new stage.</summary>
        public event System.Action<int> NitroKicked;
        /// <summary>Boost ended; the number is the stage it had reached.</summary>
        public event System.Action<int> NitroEnded;
        /// <summary>Applied throttle, including while reversing. Used by the sound and exhaust.</summary>
        public float EngineLoad { get; private set; }
        public bool Braking { get; private set; }
        /// <summary>Angle between where the car points and where it is going, in degrees.</summary>
        public float SlipAngle { get; private set; }
        public int GroundedWheels { get; private set; }
        /// <summary>1 is factory fresh, 0 is wrecked. Written by CarDamage.</summary>
        public float Health { get; set; } = 1f;

        /// <summary>0 to 1: how good the current drift is. Written by the scoring, used to heat up the tyre smoke.</summary>
        public float DriftHeat { get; set; }

        /// <summary>Keeps the car still during an event countdown; the engine can still rev.</summary>
        public bool HoldBrakes { get; set; }

        /// <summary>While set, crashes still dent the car but cost no health.</summary>
        public bool Protected { get; set; }

        /// <summary>The car blew up. It ignores all controls until it is restored.</summary>
        public bool Destroyed { get; set; }

        /// <summary>Raised when the car becomes brand new again.</summary>
        public event System.Action Restored;
        /// <summary>Raised after the car jumps to another place, so cameras and skid marks do not stretch across the map.</summary>
        public event System.Action Moved;

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            body.mass = 1200f;
            body.linearDamping = 0.01f;
            body.angularDamping = 0.6f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.maxAngularVelocity = 9f;
            spawnPosition = transform.position;
            spawnRotation = transform.rotation;
            FuelLiters = Mathf.Max(0f, fuelCapacityLiters);
            EngineRpm = idleRpm;
            EngineTemperatureC = 85f;
        }

        public Beamer.Game.CarSpec Spec { get; private set; } = Beamer.Game.Garage.Cars[0];
        /// <summary>Raised after another car or another upgrade was fitted.</summary>
        public event System.Action Fitted;

        /// <summary>Turns this into the given car with everything bought for it. A fresh one comes with a full tank.</summary>
        public void Fit(Beamer.Game.CarSpec spec, bool fresh)
        {
            bool same = Spec == spec && wheels[0] != null;
            float fuel = FuelFraction;
            Spec = spec;
            int Up(Beamer.Game.Upgrade kind) => Beamer.Game.Garage.Level(spec, kind);
            float scale = spec.Mass / 1200f;
            WheelRadius = spec.WheelRadius;
            SuspensionTravel = spec.Travel;
            antiRoll = spec.AntiRoll * (1f + 0.12f * Up(Beamer.Game.Upgrade.Suspension));
            drag = spec.Drag;
            downforce = spec.Downforce;
            thirst = spec.Thirst;
            brakeScale = scale * spec.WheelRadius / 0.35f;
            airSpeed = StockAirSpeed * (1f + 0.35f * Up(Beamer.Game.Upgrade.Suspension));
            tireGrip = spec.Grip * (1f + 0.06f * Up(Beamer.Game.Upgrade.Tyres));
            lowSpeedSteerAngle = spec.SteerLow;
            highSpeedSteerAngle = spec.SteerHigh;
            peakTorque = spec.Torque * (1f + 0.13f * Up(Beamer.Game.Upgrade.Engine));
            finalDriveRatio = spec.FinalDrive;
            nitroForce = spec.Nitro * (1f + 0.06f * Up(Beamer.Game.Upgrade.Nitro));
            nitroSeconds = 4.4f * (1f + 0.25f * Up(Beamer.Game.Upgrade.Nitro));
            fuelCapacityLiters = spec.Fuel * (1f + 0.35f * Up(Beamer.Game.Upgrade.Tank));
            FuelLiters = fresh ? fuelCapacityLiters : fuel * fuelCapacityLiters;
            body.mass = spec.Mass;
            if (!same) CreateWheels();
            LinkWheels();
            MakeGuards();
            float firm = 1f + 0.08f * Up(Beamer.Game.Upgrade.Suspension);
            foreach (WheelCollider wheel in wheels) wheel.suspensionSpring = new JointSpring { spring = spec.Spring * firm, damper = spec.Damper * firm * firm, targetPosition = 0.5f };
            dampBase = spec.Damper * firm * firm;
            dampers = 1f;
            body.ResetInertiaTensor();
            body.centerOfMass = spec.CentreOfMass;
            Fitted?.Invoke();
        }

        private void Update()
        {
            // Button presses belong in Update: FixedUpdate can miss them or see them twice.
            if (Time.timeScale <= 0f || Destroyed) return;
            if (OnFoot) { if (!body.isKinematic && FellOut()) Recover(false); return; }
            if (Towed) return;
            if (Beamer.Input.DriveInput.RecoverHeld) Recover(false);
            else if (Beamer.Input.DriveInput.HomePressed) Recover(true);
            else if (FellOut())
                Recover(false);
        }

        /// <summary>On the hook of the tow truck, which moves it from now on.</summary>
        public bool Towed { get; set; }

        /// <summary>Below the ground, or beyond the mountains at the end of the world.</summary>
        private bool FellOut()
        {
            Vector3 p = transform.position;
            if (p.x < Beamer.World.WorldMap.MinX + 40f || p.x > Beamer.World.WorldMap.MaxX - 40f || p.z < Beamer.World.WorldMap.MinZ + 40f || p.z > Beamer.World.WorldMap.MaxZ - 40f) return true;
            return p.y < -5f && p.y < Beamer.World.WorldMap.Built(p.x, p.z) - 6f;
        }

        private void FixedUpdate()
        {
            if (body.isKinematic) return;
            float dt = Time.fixedDeltaTime;
            Vector3 localVelocity = transform.InverseTransformDirection(body.linearVelocity);
            float forwardSpeed = localVelocity.z;
            float speed = body.linearVelocity.magnitude;
            float planarSpeed = new Vector2(localVelocity.x, localVelocity.z).magnitude;
            SlipAngle = planarSpeed > 3f ? Mathf.Atan2(localVelocity.x, Mathf.Abs(forwardSpeed)) * Mathf.Rad2Deg : 0f;

            GroundedWheels = 0;
            for (int i = 0; i < 4; i++)
            {
                grounded[i] = wheels[i].GetGroundHit(out hits[i]) && staleContacts <= 0;
                if (grounded[i]) GroundedWheels++;
            }

            staleContacts--;

            float throttle = Beamer.Input.DriveInput.Throttle;
            float brake = Beamer.Input.DriveInput.Brake;
            bool handbrake = Beamer.Input.DriveInput.Handbrake > 0.5f;
            if (brake > 0.1f && throttle < 0.1f && forwardSpeed < 1f) reverseGear = true;
            else if (throttle > 0.1f && forwardSpeed > -1f) reverseGear = false;
            float accelerate = reverseGear ? brake : throttle;
            float slow = reverseGear ? throttle : brake;
            if (HoldBrakes || Empty) { reverseGear = false; accelerate = throttle; slow = 1f; }
            if (!EngineRunning) accelerate = 0f;
            if (Destroyed) { slow = 0.3f; handbrake = false; }
            EngineLoad = accelerate;
            Braking = (slow > 0.05f || handbrake) && !Empty;

            UpdateGearbox(Mathf.Abs(forwardSpeed), planarSpeed, accelerate, dt);
            UpdateSteering(planarSpeed, dt);
            UpdateSteep(dt);
            UpdateWater(speed, dt);
            UpdateGrip(handbrake, dt);
            ApplyDrive(HoldBrakes ? 0f : accelerate, slow, handbrake, forwardSpeed);

            UpdateNitro(dt);
            body.AddForce(-body.linearVelocity * (speed * drag));
            if (GroundedWheels > 0)
            {
                body.AddForce(-transform.up * (speed * speed * downforce * (1f - Steep)));
                airSeconds = 0f;
                Tricking = CanTrick = false;
            }
            else ApplyAirControl(dt);
            ApplyAntiRoll(0, 1);
            ApplyAntiRoll(2, 3);
            RollOver(speed);
            GuardSides();
            UpdateFuelAndTemperature(accelerate, speed, dt);
        }

        private float RpmAt(float metresPerSecond, float ratio) =>
            metresPerSecond / (2f * Mathf.PI * WheelRadius) * 60f * ratio * finalDriveRatio;

        private void UpdateGearbox(float forwardSpeed, float planarSpeed, float accelerate, float dt)
        {
            shiftTimer = Mathf.Max(0f, shiftTimer - dt);
            holdGear -= dt;
            // Wheelspin makes the engine rev higher than the road speed says; do not sit there screaming, take the next gear.
            highRevs = EngineRpm > redlineRpm * 0.86f ? highRevs + dt : 0f;
            if (!reverseGear && shiftTimer <= 0f)
            {
                float upshift = Mathf.Lerp(0.46f, 0.82f, accelerate) * redlineRpm;
                float downshift = Mathf.Lerp(0.32f, 0.54f, accelerate) * redlineRpm;
                bool screaming = highRevs > 0.2f && planarSpeed > 6f;
                if (gear < GearRatios.Length && (screaming || RpmAt(forwardSpeed, GearRatios[gear - 1]) > upshift))
                {
                    gear++;
                    shiftTimer = shiftSeconds;
                    highRevs = 0f;
                    if (screaming) holdGear = 1.2f;
                }
                else if (gear > 1 && holdGear <= 0f && RpmAt(forwardSpeed, GearRatios[gear - 2]) < downshift)
                {
                    gear--;
                    shiftTimer = shiftSeconds * 0.5f;
                }
            }

            float wheelRpm = (Mathf.Abs(wheels[2].rpm) + Mathf.Abs(wheels[3].rpm)) * 0.5f;
            float spinning = wheelRpm * CurrentRatio * finalDriveRatio;
            wheelsTooFast = spinning > redlineRpm * 1.03f;
            // Spinning or airborne wheels only add a little noise on top of the real road speed.
            float road = RpmAt(planarSpeed, CurrentRatio);
            float coupled = Mathf.Min(Mathf.Min(spinning, Mathf.Max(road * 1.12f, redlineRpm * 0.55f)), redlineRpm);
            float clutch = Mathf.Lerp(idleRpm, redlineRpm * 0.5f, accelerate);
            float target = !EngineRunning ? 0f : shiftTimer > 0f ? coupled * 0.85f : Mathf.Max(coupled, clutch);
            if (EngineRunning) target = Mathf.Max(target, idleRpm);
            EngineRpm = Mathf.MoveTowards(EngineRpm, target, (target > EngineRpm ? 14000f : 11000f) * dt);
        }

        private float CurrentRatio => reverseGear ? ReverseRatio : GearRatios[gear - 1];

        private void UpdateSteering(float planarSpeed, float dt)
        {
            steering = Mathf.SmoothDamp(steering, Beamer.Input.DriveInput.Steering, ref steerVelocity, steerTime, Mathf.Infinity, dt);
            float limit = Mathf.Lerp(lowSpeedSteerAngle, highSpeedSteerAngle, Mathf.Sqrt(Mathf.Clamp01(planarSpeed / 55f)));
            float angle = steering * limit;
            // Counter-steer assist: point the front wheels towards the slide so drifts can be held.
            if (!reverseGear && planarSpeed > 7f && Mathf.Abs(SlipAngle) > 5f)
                angle += Mathf.Clamp(SlipAngle, -40f, 40f) * 0.55f;
            angle = Mathf.Clamp(angle, -42f, 42f);
            wheels[0].steerAngle = angle;
            wheels[1].steerAngle = angle;
        }

        /// <summary>0 for a dry road, 1 after a long downpour.</summary>
        public float Wet { get; set; }
        /// <summary>Seconds left with holes in the tyres.</summary>
        public float Punctured { get; set; }

        private void UpdateGrip(bool handbrake, float dt)
        {
            // Rear grip drops at once with the handbrake and comes back gradually, so slides flow.
            float target = handbrake ? handbrakeGrip : 1f;
            rearGrip = Mathf.MoveTowards(rearGrip, target, (handbrake ? 6f : 0.75f) * dt);
            // The frozen lake is one big drift pad.
            surfaceGrip = Beamer.World.WorldMap.OnIce(transform.position.x, transform.position.z) ? 0.42f : 1f;
            surfaceGrip *= 1f - 0.13f * Wet;
            Punctured = Mathf.Max(0f, Punctured - dt);
            surfaceGrip *= 1f - 0.42f * Mathf.Clamp01(Punctured);
            surfaceGrip *= Mathf.Lerp(1f, 0.45f, Steep) * Mathf.Lerp(1f, 0.7f, Mathf.Clamp01(WaterDepth));
            for (int i = 0; i < 4; i++)
            {
                WheelFrictionCurve side = wheels[i].sidewaysFriction;
                side.stiffness = tireGrip * (i < 2 ? Mathf.Lerp(1f, surfaceGrip, 0.7f) : rearGrip * surfaceGrip);
                wheels[i].sidewaysFriction = side;
            }
        }

        private void ApplyDrive(float accelerate, float slow, bool handbrake, float forwardSpeed)
        {
            float r = EngineRpm / redlineRpm;
            float curve = Mathf.Clamp01(1f - Mathf.Pow((r - 0.65f) / 0.75f, 2f));
            float torque = peakTorque * curve * CurrentRatio * finalDriveRatio * 0.9f * accelerate * Mathf.Lerp(0.45f, 1f, Health) * Mathf.Lerp(1f, 0.5f, Overheat);
            if (shiftTimer > 0f || r > 0.995f || wheelsTooFast) torque = 0f;
            if (reverseGear && -forwardSpeed * 3.6f > reverseSpeedKph) torque = 0f;
            float direction = reverseGear ? -1f : 1f;
            bool parked = accelerate < 0.05f && slow < 0.05f && Mathf.Abs(forwardSpeed) < 0.6f;

            float climb = Uphill(transform.forward * direction);
            for (int i = 0; i < 4; i++)
            {
                bool front = i < 2;
                float slip = grounded[i] ? Mathf.Abs(hits[i].forwardSlip) : 0f;
                float traction = handbrake ? 1f : Mathf.Clamp(1f - (slip - 0.4f) * 1.6f, 0.15f, 1f);
                wheels[i].motorTorque = direction * torque * climb * (front ? 0.17f : 0.33f) * traction * (handbrake && !front ? 0f : 1f);

                float stop = slow * (front ? frontBrakeTorque : rearBrakeTorque) * brakeScale;
                if (slip > 0.45f && Mathf.Abs(forwardSpeed) > 4f) stop *= 0.35f; // anti-lock
                if (accelerate < 0.05f) stop += 110f * brakeScale; // engine braking
                if (handbrake && !front) stop = 5200f * brakeScale;
                if (parked) stop = 600f * brakeScale;
                wheels[i].brakeTorque = stop;
            }
        }

        // ---- steep ground and water ----

        /// <summary>0 on anything a car can drive up, 1 on a slope that is really a wall. Fades out over a moment after leaving it.</summary>
        public float Steep { get; private set; }
        /// <summary>How deep the car stands in water, in metres.</summary>
        public float WaterDepth { get; private set; }
        /// <summary>Hit the water at speed; the number is how fast.</summary>
        public event System.Action<float> Splashed;
        private float dryTime = 9f;

        /// <summary>
        /// Tyres cannot hold on to a hillside like they do on a road. Past about 33 degrees they start to slip,
        /// the engine and the boost help less and less, and the car slides back down.
        /// </summary>
        private void UpdateSteep(float dt)
        {
            Vector3 normal = Vector3.zero;
            for (int i = 0; i < 4; i++) if (grounded[i]) normal += hits[i].normal;
            float now = 0f;
            if (GroundedWheels > 0)
            {
                normal.Normalize();
                now = Mathf.InverseLerp(33f + Spec.Climb, 50f + Spec.Climb, Vector3.Angle(normal, Vector3.up));
            }
            Steep = now > Steep ? now : Mathf.MoveTowards(Steep, now, dt * (GroundedWheels > 0 ? 4f : 0.9f));
            for (int i = 0; i < 4; i++)
            {
                WheelFrictionCurve forward = wheels[i].forwardFriction;
                float grip = Mathf.Lerp(1.9f, 0.5f, Steep);
                if (Mathf.Abs(forward.stiffness - grip) < 0.001f) continue;
                forward.stiffness = grip;
                wheels[i].forwardFriction = forward;
            }
            if (now <= 0f) return;
            // Speed carries the car up a little, but a wall of earth eats it quickly.
            Vector3 downhill = Vector3.ProjectOnPlane(Vector3.down, normal).normalized;
            float climbing = Mathf.Max(0f, -Vector3.Dot(body.linearVelocity, downhill));
            body.AddForce(downhill * (now * (4f + Mathf.Min(climbing * 0.7f, 16f))), ForceMode.Acceleration);
        }

        /// <summary>What is left of a push in the given direction: nothing is lost on the level or downhill.</summary>
        private float Uphill(Vector3 push) => 1f - 0.9f * Steep * Mathf.Clamp01(push.y * 2.5f);

        /// <summary>Water slows the car down, lifts it a little and rocks it, and the tyres hold less.</summary>
        private void UpdateWater(float speed, float dt)
        {
            Vector3 p = transform.position;
            float level = Beamer.World.WaterLook.Level(p.x, p.z);
            WaterDepth = level > Beamer.World.WorldMap.NoWater ? Mathf.Clamp(level - p.y, 0f, 3f) : 0f;
            dryTime += dt;
            if (WaterDepth < 0.06f) return;
            if (dryTime > 0.7f && speed > 4f) Splashed?.Invoke(speed);
            dryTime = 0f;
            float wet = Mathf.Clamp01(WaterDepth / 0.8f);
            Vector3 flow = body.linearVelocity;
            flow.y *= 0.6f;
            body.AddForce(-flow * (wet * (0.22f + speed * 0.022f)), ForceMode.Acceleration);
            if (wet < 0.25f) return;
            for (int i = 0; i < 4; i++)
            {
                Vector3 corner = transform.TransformPoint(new Vector3(i % 2 == 0 ? -Spec.Half.x : Spec.Half.x, 0f, i < 2 ? Spec.Half.z : -Spec.Half.z));
                float under = Mathf.Clamp(level + Beamer.World.WaterLook.Wave(corner.x, corner.z) - corner.y, 0f, 1.6f);
                float lift = under * 4.6f - body.GetPointVelocity(corner).y * 0.9f * Mathf.Clamp01(under);
                body.AddForceAtPosition(Vector3.up * (lift * body.mass * 0.25f), corner);
            }
            Cool(5f * wet * dt);
        }

        private float nitroOwed;
        /// <summary>Points are flowing into the boost right now.</summary>
        public bool NitroCharging => nitroOwed > 0f && !NitroActive && NitroFraction < 1f;

        /// <summary>Adds boost that runs in quickly but not all at once.</summary>
        public void ChargeNitro(float fraction) => nitroOwed = Mathf.Min(0.7f, nitroOwed + fraction);

        private void UpdateNitro(float dt)
        {
            // Once it is empty it has to build up first. Otherwise it would fire on every tiny drop and flicker on and off.
            if (NitroFraction <= 0f) nitroLocked = true;
            else if (NitroFraction >= 0.12f && !Beamer.Input.DriveInput.Nitro) nitroLocked = false;
            bool was = NitroActive;
            NitroActive = Beamer.Input.DriveInput.Nitro && !nitroLocked && !NoNitro && NitroFraction > 0f && EngineRunning && !HoldBrakes && (!reverseGear || GroundedWheels == 0);
            if (!NitroActive)
            {
                if (was) NitroEnded?.Invoke(NitroStage);
                NitroStage = 0;
                nitroTime = 0f;
                float paid = Mathf.Min(nitroOwed, 0.2f * dt * Beamer.Game.LevelPerks.Nitro);
                nitroOwed = NitroFraction >= 1f ? 0f : nitroOwed - paid;
                NitroFraction = Mathf.Min(1f, NitroFraction + 0.025f * dt * Beamer.Game.LevelPerks.Nitro + paid);
                return;
            }
            NitroFraction = Mathf.Max(0f, NitroFraction - dt / nitroSeconds);
            float fade = 1f - Mathf.Clamp01((Speed - 55f) / (18f + NitroStage * 5f));
            if (NitroStage < 3 && nitroTime >= StageStart[NitroStage])
            {
                // Each stage hits like a gear of its own: a shove, and the nose comes up. A hot drift makes the first one stronger.
                NitroStage++;
                float kick = StageKick[NitroStage - 1] + (NitroStage == 1 ? DriftHeat * 2f : 0f);
                body.AddForce(transform.forward * (kick * Mathf.Max(0.25f, fade) * Uphill(transform.forward)), ForceMode.VelocityChange);
                if (GroundedWheels > 0) body.AddTorque(transform.right * (-0.16f - NitroStage * 0.09f), ForceMode.VelocityChange); // in the air the nose stays where the driver points it
                NitroKicked?.Invoke(NitroStage);
            }
            nitroTime += dt;
            body.AddForce(transform.forward * (nitroForce * StagePower[NitroStage - 1] * fade * Uphill(transform.forward)));
        }

        /// <summary>The driver has taken over the car in the air.</summary>
        public bool Tricking { get; private set; }
        /// <summary>High enough above the ground to start a flip or a roll.</summary>
        public bool CanTrick { get; private set; }
        /// <summary>How far it turned over since it left the ground. Forwards and to the left are positive.</summary>
        public float FlipDegrees { get; private set; }
        public float RollDegrees { get; private set; }
        /// <summary>The furthest it leaned over in the air.</summary>
        public float TiltPeak { get; private set; }
        private float airSeconds;
        private bool pitchFree, rollFree;
        private readonly RaycastHit[] below = new RaycastHit[8];
        private const float StockAirSpeed = 1.32f; // radians per second; better suspension turns faster

        private void ApplyAirControl(float dt)
        {
            float pitch = Beamer.Input.DriveInput.Pitch, turn = Beamer.Input.DriveInput.Steering;
            if (airSeconds <= 0f)
            {
                FlipDegrees = RollDegrees = TiltPeak = 0f;
                pitchFree = rollFree = false;
            }
            airSeconds += dt;
            // Keys still held from driving up the ramp do nothing: a trick starts with a fresh press.
            if (Mathf.Abs(pitch) < 0.2f) pitchFree = true;
            if (Mathf.Abs(turn) < 0.2f) rollFree = true;
            if (!pitchFree) pitch = 0f;
            float roll = rollFree ? turn : 0f;
            if (!CanTrick) CanTrick = !Destroyed && airSeconds > 0.15f && Clearance() > 1.5f;
            if (CanTrick && (Mathf.Abs(pitch) > 0.2f || Mathf.Abs(roll) > 0.2f)) Tricking = true;

            Vector3 spin = transform.InverseTransformDirection(body.angularVelocity);
            if (!Tricking)
            {
                // Gently level the car in flight so jumps land on the wheels; past 75 degrees it is a real rollover.
                if (transform.up.y > 0.25f && body.linearVelocity.sqrMagnitude > 25f)
                {
                    Vector3 level = Vector3.Cross(transform.up, Vector3.up) * 9f;
                    Vector3 tumble = body.angularVelocity - Vector3.Project(body.angularVelocity, transform.up);
                    body.AddTorque(level - tumble * 2.2f, ForceMode.Acceleration);
                }
                body.AddTorque(transform.up * (turn * 0.28f), ForceMode.Acceleration);
                return;
            }

            TiltPeak = Mathf.Max(TiltPeak, Vector3.Angle(transform.up, Vector3.up));
            FlipDegrees += spin.x * Mathf.Rad2Deg * dt;
            RollDegrees += spin.z * Mathf.Rad2Deg * dt;
            bool flipping = Mathf.Abs(pitch) > 0.2f, rolling = Mathf.Abs(roll) > 0.2f;
            if (!flipping && !rolling && transform.up.y > -0.1f)
            {
                // Let go: it finds its wheels again.
                Vector3 level = Vector3.Cross(transform.up, Vector3.up) * 9f;
                Vector3 tumble = body.angularVelocity - Vector3.Project(body.angularVelocity, transform.up);
                body.AddTorque(level - tumble * 4.5f, ForceMode.Acceleration);
                return;
            }
            // Let go upside down: it finishes the turn it was making.
            float wantFlip = flipping ? pitch * airSpeed : !rolling && Mathf.Abs(spin.x) >= Mathf.Abs(spin.z) ? Mathf.Sign(spin.x) * airSpeed : 0f;
            float wantRoll = rolling ? -roll * airSpeed : !flipping && Mathf.Abs(spin.z) > Mathf.Abs(spin.x) ? Mathf.Sign(spin.z) * airSpeed : 0f;
            Vector3 push = new Vector3(Mathf.Clamp((wantFlip - spin.x) * 6f, -12f, 12f), -spin.y * 4f, Mathf.Clamp((wantRoll - spin.z) * 6f, -12f, 12f));
            body.AddRelativeTorque(push, ForceMode.Acceleration);
        }

        /// <summary>Metres from the middle of the car down to whatever is below it.</summary>
        private float Clearance()
        {
            int count = UnityEngine.Physics.RaycastNonAlloc(body.worldCenterOfMass + Vector3.up * 0.3f, Vector3.down, below, 6f, ~(1 << Beamer.World.CityBuilder.PropLayer), QueryTriggerInteraction.Ignore);
            float nearest = 6f;
            for (int i = 0; i < count; i++) if (below[i].rigidbody != body) nearest = Mathf.Min(nearest, below[i].distance - 0.3f);
            return nearest;
        }

        // ---- big wheels ----

        private readonly float[] lift = new float[4];
        private static readonly float[] Ahead = { 0.45f, 0.75f, 0.97f, 1.6f, 2.6f, 3.8f };
        private float dampers = 1f, dampBase;
        /// <summary>A big wheel rolled onto a car and flattened it.</summary>
        public event System.Action<Beamer.World.TrafficCar> Crushed;

        /// <summary>
        /// The wheels of the physics only feel what is right below their middle, so a tall wheel would jump onto a car in
        /// one step. Here the ground under the front of the round tyre counts as well and lifts the wheel bit by bit.
        /// </summary>
        private void RollOver(float speed)
        {
            if (WheelRadius < 0.6f || Destroyed || transform.up.y < 0.35f) return;
            Vector3 along = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            if (Vector3.Dot(body.linearVelocity, along) < -0.3f || reverseGear) along = -along;
            float dt = Time.fixedDeltaTime, share = body.mass * 0.25f, highest = 0f, sight = WheelRadius + speed * 0.22f;
            for (int i = 0; i < 4; i++)
            {
                Vector3 mount = wheels[i].transform.position;
                float rest = mount.y - SuspensionTravel * 0.5f - WheelRadius; // where the tyre touches when it carries its share
                float need = 0f;
                for (int k = 0; k < Ahead.Length; k++)
                {
                    float reach = Ahead[k] * WheelRadius;
                    if (reach > sight + WheelRadius * 0.4f) break;
                    Vector3 from = mount + along * reach + Vector3.up * WheelRadius;
                    if (!UnityEngine.Physics.Raycast(from, Vector3.down, out RaycastHit hit, WheelRadius * 2.6f + SuspensionTravel, ~(1 << Beamer.World.CityBuilder.PropLayer | 1 << Beamer.World.CityBuilder.WheelLayer), QueryTriggerInteraction.Ignore)) continue;
                    if (hit.rigidbody == body || hit.normal.y < 0.35f) continue;
                    Beamer.World.TrafficCar under = hit.rigidbody != null ? hit.rigidbody.GetComponent<Beamer.World.TrafficCar>() : null;
                    if (under != null && reach < WheelRadius * 1.7f && under.Crush(dt)) Crushed?.Invoke(under);
                    // Height of the tread there. Further ahead a gentle ramp, so the truck starts to rise in time.
                    float edge = reach < WheelRadius ? WheelRadius - Mathf.Sqrt(WheelRadius * WheelRadius - reach * reach) : WheelRadius * 0.75f + (reach - WheelRadius) * 0.3f;
                    need = Mathf.Max(need, hit.point.y - edge - rest);
                }
                lift[i] = Mathf.MoveTowards(lift[i], Mathf.Min(need, 1.1f), dt * (need > lift[i] ? 14f : 5f));
                highest = Mathf.Max(highest, lift[i]);
                if (lift[i] < 0.06f) continue;
                float rising = body.GetPointVelocity(mount).y, wanted = Mathf.Min(lift[i] * (3f + speed * 0.3f), 3.6f);
                float push = Mathf.Clamp((wanted - rising) * 8f, 0f, 20f) * Mathf.Clamp01(lift[i] * 4f);
                body.AddForceAtPosition(Vector3.up * (push * share), mount);
            }
            // While it climbs the dampers let go, or they would pull the truck back down onto the car.
            if (highest > 0.06f || dampers < 0.95f)
            {
                Vector3 turning = body.angularVelocity, level = Vector3.Cross(transform.up, Vector3.up);
                turning -= Vector3.Project(turning, transform.up);
                body.AddTorque(level * 7f - turning * 2.6f, ForceMode.Acceleration);
            }
            float soft = highest > 0.06f ? 0.25f : Mathf.MoveTowards(dampers, 1f, dt * 1.6f);
            if (Mathf.Abs(soft - dampers) < 0.001f) return;
            dampers = soft;
            foreach (WheelCollider wheel in wheels)
            {
                JointSpring spring = wheel.suspensionSpring;
                spring.damper = dampBase * dampers;
                wheel.suspensionSpring = spring;
            }
        }

        // ---- lying on the side ----

        private readonly System.Collections.Generic.List<BoxCollider> guards = new System.Collections.Generic.List<BoxCollider>();
        private bool guarded;

        /// <summary>Solid wheels and flanks, only there while the car is tipped over, so they never catch on a kerb while driving.</summary>
        private void MakeGuards()
        {
            foreach (BoxCollider old in guards) if (old != null) Destroy(old);
            guards.Clear();
            guarded = false;
            BoxCollider pattern = GetComponent<BoxCollider>();
            void Add(Vector3 centre, Vector3 size)
            {
                BoxCollider box = gameObject.AddComponent<BoxCollider>();
                box.enabled = false;
                box.center = centre;
                box.size = size;
                if (pattern != null) box.sharedMaterial = pattern.sharedMaterial;
                guards.Add(box);
            }
            for (int i = 0; i < 4; i++)
            {
                if (wheelVisuals[i] == null) continue;
                Bounds look = new Bounds();
                bool any = false;
                foreach (MeshFilter part in wheelVisuals[i].GetComponentsInChildren<MeshFilter>())
                {
                    Bounds mesh = part.sharedMesh.bounds;
                    for (int c = 0; c < 8; c++)
                    {
                        Vector3 corner = mesh.center + Vector3.Scale(mesh.extents, new Vector3((c & 1) * 2 - 1, (c & 2) - 1, (c >> 1 & 2) - 1));
                        corner = transform.InverseTransformPoint(part.transform.TransformPoint(corner));
                        if (any) look.Encapsulate(corner); else look = new Bounds(corner, Vector3.zero);
                        any = true;
                    }
                }
                if (!any) continue;
                Vector3 middle = new Vector3(look.center.x, WheelRadius, wheels[i].transform.localPosition.z);
                Add(middle, new Vector3(Mathf.Min(look.size.x, WheelRadius * 1.6f), WheelRadius * 1.5f, WheelRadius * 1.5f));
            }
            // The flanks from the sills up to the windows, as wide as the car looks.
            Add(new Vector3(0f, Spec.Boxes[0].Centre.y + 0.06f, 0f), new Vector3(Spec.Half.x * 2f, Spec.Boxes[0].Size.y * 0.85f, Spec.Half.z * 1.7f));
        }

        private void GuardSides()
        {
            float up = transform.up.y;
            bool wanted = guarded ? up < 0.72f : up < 0.55f;
            if (wanted == guarded) return;
            guarded = wanted;
            // The car keeps its balance: extra boxes must not change how heavy it feels to turn.
            Vector3 inertia = body.inertiaTensor;
            Quaternion turn = body.inertiaTensorRotation;
            foreach (BoxCollider box in guards) if (box != null) box.enabled = guarded;
            body.inertiaTensor = inertia;
            body.inertiaTensorRotation = turn;
        }

        private void ApplyAntiRoll(int left, int right)
        {
            float travelLeft = grounded[left] ? Travel(left) : 1f;
            float travelRight = grounded[right] ? Travel(right) : 1f;
            float force = (travelLeft - travelRight) * antiRoll;
            if (grounded[left]) body.AddForceAtPosition(wheels[left].transform.up * -force, wheels[left].transform.position);
            if (grounded[right]) body.AddForceAtPosition(wheels[right].transform.up * force, wheels[right].transform.position);
        }

        private float Travel(int i) =>
            (-wheels[i].transform.InverseTransformPoint(hits[i].point).y - WheelRadius) / SuspensionTravel;

        private void UpdateFuelAndTemperature(float load, float speed, float dt)
        {
            if (EngineRunning)
                FuelLiters = Mathf.Max(0f, FuelLiters
                    - (idleFuelLitersPerSecond + load * fullThrottleFuelLitersPerSecond) * thirst * Beamer.Game.LevelPerks.Thirst * Beamer.Core.GameSettings.FuelScale * dt);
            float target = ambientTemperatureC + 64f + load * 14f + RpmNormalized * 6f + (1f - Health) * 14f
                           - Mathf.Min(speed * 0.4f, 18f) + (NitroActive ? 55f : 0f);
            if (!EngineRunning) target = ambientTemperatureC;
            // The hotter it already is, the slower it climbs, so a warm engine is not instantly an overheated one.
            float climb = (NitroActive ? 5f : 0.9f) * Mathf.Lerp(1f, 0.5f, Mathf.InverseLerp(92f, 112f, EngineTemperatureC));
            EngineTemperatureC = Mathf.MoveTowards(EngineTemperatureC, target, (target > EngineTemperatureC ? climb : EngineTemperatureC > 94f ? 3.4f : 1.2f) * dt);
            stall = Mathf.Max(0f, stall - dt);
            if (EngineTemperatureC >= BoilingC && !Destroyed && stall <= 0f)
            {
                stall = 2.6f;
                NitroFraction = 0f;
                nitroLocked = true;
                EngineTemperatureC = 112f; // most of the heat went out with the bang
                if (!Protected && Beamer.Core.GameSettings.DamageScale > 0f) Health = Mathf.Max(Mathf.Min(Health, 0.15f), Health - 0.12f);
                EngineBlew?.Invoke();
            }
            // Boiling eats the engine, but never finishes the car off by itself.
            if (!Protected && EngineTemperatureC > BoilingC - 3f && Health > 0.15f && Beamer.Core.GameSettings.DamageScale > 0f)
                Health = Mathf.Max(0.15f, Health - 0.012f * dt);
        }

        /// <summary>Adds fuel, clamped to the configured tank capacity.</summary>
        public void Refuel(float liters)
        {
            if (liters > 0f) FuelLiters = Mathf.Min(fuelCapacityLiters, FuelLiters + liters);
        }

        /// <summary>Cools a hot engine down to its normal temperature.</summary>
        public void Cool(float degrees)
        {
            if (EngineTemperatureC > 88f) EngineTemperatureC = Mathf.Max(88f, EngineTemperatureC - degrees);
        }

        public void AddNitro(float fraction) => NitroFraction = Mathf.Clamp01(NitroFraction + fraction);

        /// <summary>Knocks a wheel out of line; only to look at, the car still drives straight.</summary>
        public void BendWheel(int index, float degrees)
        {
            camber[index] = Mathf.Clamp(camber[index] + degrees, -16f, 16f);
        }

        public void StraightenWheels()
        {
            for (int i = 0; i < 4; i++) camber[i] = 0f;
        }

        public bool GetWheelContact(int index, out WheelHit hit)
        {
            hit = hits[index];
            return grounded[index];
        }

        /// <summary>Puts the car upright on the nearest road, or back at the start. Damage stays: repairs are at the gas stations.</summary>
        public void Recover(bool toStart)
        {
            Vector3 position = spawnPosition;
            Quaternion rotation = spawnRotation;
            if (!toStart) FindRoad(out position, out rotation);
            PlaceAt(position, rotation);
        }

        private static readonly float[] Shifts = { 0f, 8f, -8f, 16f, -16f, 24f, -24f };
        private static readonly Collider[] around = new Collider[16];

        /// <summary>The right-hand lane of the nearest road, facing the way the car was going, at a spot nobody is standing on.</summary>
        private void FindRoad(out Vector3 position, out Quaternion rotation)
        {
            Vector3 facing = Vector3.ProjectOnPlane(transform.forward, Vector3.up), first = Vector3.zero;
            rotation = Quaternion.identity;
            for (int i = 0; i < Shifts.Length; i++)
            {
                Beamer.World.RoadGraph.NearestLane(transform.position, facing, Shifts[i], out position, out Vector3 along);
                Quaternion turn = Quaternion.LookRotation(along);
                // Start just above car height, so signs and traffic lights over the road are not mistaken for the ground.
                if (UnityEngine.Physics.Raycast(position + Vector3.up * (Beamer.World.WorldMap.Surface(position.x, position.z) + 2.5f), Vector3.down, out RaycastHit ground, 6f, 1, QueryTriggerInteraction.Ignore) && ground.rigidbody == null)
                    position.y = ground.point.y;
                position.y += 0.1f;
                if (i == 0) { first = position; rotation = turn; }
                if (Taken(position + Vector3.up * 0.9f, turn)) continue;
                rotation = turn;
                return;
            }
            position = first;
        }

        /// <summary>Whether the car could stand here without touching anything.</summary>
        public bool Fits(Vector3 onGround, Quaternion turn) => !Taken(onGround + Vector3.up * 0.95f, turn);

        private bool Taken(Vector3 centre, Quaternion turn)
        {
            int count = UnityEngine.Physics.OverlapBoxNonAlloc(centre, new Vector3(1.1f, 0.5f, 2.6f), around, turn, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++) if (around[i].attachedRigidbody != body) return true;
            return false;
        }

        /// <summary>A brand new car with a full tank, somewhere else in the city, for another try.</summary>
        public void Restore()
        {
            Beamer.World.RoadGraph.RandomStart(out spawnPosition, out spawnRotation); // every try starts somewhere else
            Destroyed = false;
            Punctured = 0f;
            stall = 0f;
            FuelLiters = fuelCapacityLiters;
            NitroFraction = 1f;
            nitroOwed = 0f;
            nitroLocked = false;
            EngineTemperatureC = 85f;
            EngineRpm = idleRpm;
            HoldBrakes = false;
            Restored?.Invoke();
            PlaceAt(spawnPosition, spawnRotation);
        }

        /// <summary>A new place to begin: also where the car comes back to with "Back to start".</summary>
        public void StartAt(Vector3 position, Quaternion rotation)
        {
            spawnPosition = position;
            spawnRotation = rotation;
            PlaceAt(position, rotation);
        }

        /// <summary>Moves the car and stops it dead.</summary>
        public void PlaceAt(Vector3 position, Quaternion rotation)
        {
            Freeze(false);
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            transform.SetPositionAndRotation(position, rotation);
            body.position = position;
            body.rotation = rotation;
            reverseGear = false;
            gear = 1;
            steering = steerVelocity = 0f;
            // Wheels keep their own spin; left alone it would drive the car off again.
            for (int i = 0; i < 4; i++)
            {
                wheels[i].rotationSpeed = 0f;
                grounded[i] = false;
            }
            airSeconds = 0f;
            Tricking = CanTrick = false;
            Steep = 0f;
            dryTime = 0f; // put into water is not a splash
            staleContacts = 2; // until physics has run, the wheels still report the ground at the old place
            Moved?.Invoke();
        }

        private void LateUpdate()
        {
            for (int i = 0; i < 4; i++)
            {
                if (wheelVisuals[i] == null) continue;
                wheels[i].GetWorldPose(out Vector3 position, out Quaternion rotation);
                wheelVisuals[i].SetPositionAndRotation(position, Quaternion.AngleAxis(camber[i], transform.forward) * rotation);
            }
        }

        private void CreateWheels()
        {
            for (int i = 0; i < 4; i++)
            {
                if (wheels[i] != null)
                {
                    wheels[i].enabled = false;
                    Destroy(wheels[i].gameObject);
                }
                grounded[i] = false;
                GameObject holder = new GameObject("Wheel Collider " + WheelLabels[i]);
                holder.layer = Beamer.World.CityBuilder.WheelLayer;
                holder.transform.SetParent(transform, false);
                WheelCollider wheel = holder.AddComponent<WheelCollider>();
                wheel.radius = WheelRadius;
                wheel.suspensionDistance = SuspensionTravel;
                wheel.mass = Spec.WheelMass;
                wheel.wheelDampingRate = 0.6f * Spec.WheelMass / 22f;
                wheel.forceAppPointDistance = 0.1f;
                wheel.forwardFriction = new WheelFrictionCurve
                    { extremumSlip = 0.4f, extremumValue = 1f, asymptoteSlip = 0.9f, asymptoteValue = 0.7f, stiffness = 1.9f };
                wheel.sidewaysFriction = new WheelFrictionCurve
                    { extremumSlip = 0.22f, extremumValue = 1f, asymptoteSlip = 0.6f, asymptoteValue = 0.78f, stiffness = tireGrip };
                wheels[i] = wheel;
            }
            wheels[0].ConfigureVehicleSubsteps(6f, 12, 15);
        }

        /// <summary>Finds the four wheels in the model and puts the wheel physics right where they are.</summary>
        private void LinkWheels()
        {
            Transform[] parts = GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < 4; i++)
            {
                bool left = i % 2 == 0, front = i < 2;
                wheelVisuals[i] = null;
                // Blender's X axis is mirrored in Unity, so match wheels by the side they are actually on.
                foreach (Transform part in parts)
                {
                    if (!part.name.StartsWith("Car_Wheel_")) continue;
                    Vector3 local = transform.InverseTransformPoint(part.position);
                    if ((local.x < 0f) != left || (local.z > 0f) != front) continue;
                    wheelVisuals[i] = part;
                    wheels[i].transform.localPosition = new Vector3(local.x, WheelRadius + SuspensionTravel * 0.5f, local.z);
                }
                if (wheelVisuals[i] == null) Debug.LogError("Car model has no wheel for " + WheelLabels[i], this);
            }
        }
    }
}
