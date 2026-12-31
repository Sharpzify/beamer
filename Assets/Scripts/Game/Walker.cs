using System;
using Beamer.Core;
using Beamer.Effects;
using Beamer.Input;
using Beamer.World;
using UnityEngine;

namespace Beamer.Game
{
    /// <summary>The player on their own two feet: walks, runs and jumps where the camera looks, eats, fixes cars, and gets knocked over by them.</summary>
    public sealed class Walker : MonoBehaviour
    {
        /// <summary>Not the layer of everything else, so that looking past the player never counts as a wall.</summary>
        public const int Layer = 10;
        private const float WalkPace = 3.1f, RunPace = 6.3f;

        private Beamer.Vehicle.CubeCarController car;
        private Transform view;
        private CharacterController body;
        private Figure figure;
        private Vector3 velocity;
        private float fall, phase, pace, limpTime, rise, immune, unhurt, boost, idle, act, actTime, air;
        private Action afterAct;
        private Item holding;
        private GameObject held;
        private Mesh heldMesh;
        private bool limp, eating;

        public float Health { get; private set; } = 1f;
        /// <summary>Somebody else moves them right now: getting in or out, or an arrest.</summary>
        public bool Held { get; set; }
        /// <summary>Hands behind the head.</summary>
        public bool Caught { get; set; }
        /// <summary>Lying on the ground.</summary>
        public bool Lying => limp || rise > 0f;
        public bool Busy => Held || Lying || act > 0f;
        public bool Boosted => boost > 0f;
        public float Pace => pace;
        public Figure Figure => figure;
        /// <summary>No health left.</summary>
        public event Action Knocked;

        public static Walker Create(Beamer.Vehicle.CubeCarController player, Transform camera)
        {
            GameObject go = new GameObject("Player On Foot") { layer = Layer };
            Walker walker = go.AddComponent<Walker>();
            walker.car = player;
            walker.view = camera;
            walker.body = go.AddComponent<CharacterController>();
            walker.body.height = 1.72f;
            walker.body.radius = 0.27f;
            walker.body.center = new Vector3(0f, 0.9f, 0f);
            walker.body.stepOffset = 0.42f;
            walker.body.slopeLimit = 52f;
            walker.body.skinWidth = 0.04f;
            go.SetActive(false);
            return walker;
        }

        // ---- a gun in the hand ----

        private GameObject gun, vest;
        private Mesh vestMesh;
        private bool twoHands, aims;
        private Vector3 aimAt;
        private float lift;
        /// <summary>The orange vest of community service.</summary>
        public bool Vest { get; set; }

        /// <summary>Takes a gun into the right hand, or puts it away.</summary>
        public void Carry(Mesh model, bool longOne)
        {
            if (gun != null) Destroy(gun);
            gun = null;
            aims = false;
            twoHands = longOne;
            if (model == null || figure == null) return;
            gun = new GameObject("Gun");
            gun.transform.SetParent(figure.ArmR, false);
            gun.transform.localPosition = new Vector3(0f, -0.66f, 0.03f);
            gun.transform.localRotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
            gun.transform.localScale = Vector3.one * 1.3f;
            gun.AddComponent<MeshFilter>().sharedMesh = model;
            gun.AddComponent<MeshRenderer>().sharedMaterial = CityKit.Palette;
        }

        public void Aim(bool on, Vector3 way)
        {
            aims = on;
            aimAt = way;
        }

        public Vector3 Muzzle(Vector3 way) => transform.position + Vector3.up * 1.37f + Quaternion.LookRotation(way) * new Vector3(0.27f, 0f, twoHands ? 1.35f : 0.95f);

        private void Hold(float dt)
        {
            if (gun != null) gun.SetActive(act <= 0f);
            if (gun == null || act > 0f) { lift = 0f; return; }
            lift = Mathf.MoveTowards(lift, aims ? 1f : 0f, dt * 9f);
            float pitch = Mathf.Asin(Mathf.Clamp(aimAt.normalized.y, -1f, 1f)) * Mathf.Rad2Deg;
            Quaternion up = Quaternion.Euler(-90f - pitch, 0f, 0f) , rest = twoHands ? Quaternion.Euler(-34f, -34f, 0f) : figure.ArmR.localRotation;
            figure.ArmR.localRotation = Quaternion.Slerp(rest, Quaternion.Inverse(figure.Body.localRotation) * up, lift);
            if (twoHands || lift > 0f) figure.ArmL.localRotation = Quaternion.Slerp(twoHands ? Quaternion.Euler(-52f, 40f, 0f) : figure.ArmL.localRotation, Quaternion.Euler(-86f - pitch, 36f, 0f), twoHands ? Mathf.Max(lift, 0.01f) : lift);
            if (lift > 0.3f) figure.Head.localRotation = Quaternion.Euler(-pitch * 0.6f, 0f, 0f);
        }

        private void WearVest()
        {
            if (Vest == (vest != null)) return;
            if (vest != null) { Destroy(vest); Destroy(vestMesh); vest = null; return; }
            ChunkBuilder b = new ChunkBuilder();
            Figure.Block(b, new Vector3(0f, 0.08f, 0f), new Vector2(0.45f, 0.3f), new Vector2(0.49f, 0.32f), 0.46f, (int)Swatch.Orange);
            Figure.Block(b, new Vector3(0f, 0.2f, 0f), new Vector2(0.475f, 0.325f), new Vector2(0.48f, 0.33f), 0.06f, (int)Swatch.Yellow);
            Figure.Block(b, new Vector3(0f, 0.34f, 0f), new Vector2(0.488f, 0.33f), new Vector2(0.492f, 0.335f), 0.06f, (int)Swatch.Yellow);
            vestMesh = b.Build("Vest");
            vest = new GameObject("Vest");
            vest.transform.SetParent(figure.Body, false);
            vest.AddComponent<MeshFilter>().sharedMesh = vestMesh;
            vest.AddComponent<MeshRenderer>().sharedMaterial = CityKit.Palette;
        }

        public void Appear(Vector3 position, Quaternion turn)
        {
            velocity = Vector3.zero;
            fall = pace = limpTime = rise = act = air = 0f;
            limp = Caught = eating = false;
            immune = 1f;
            Drop();
            body.enabled = false;
            transform.SetPositionAndRotation(position, Quaternion.Euler(0f, turn.eulerAngles.y, 0f));
            gameObject.SetActive(true);
            body.enabled = true;
            Dress();
        }

        private void Dress()
        {
            if (figure != null) Destroy(figure.gameObject);
            figure = Figure.Create(Profile.Look, transform);
        }

        public void Hide()
        {
            Drop();
            if (figure != null) Destroy(figure.gameObject);
            figure = null;
            gameObject.SetActive(false);
        }

        public void Place(Vector3 position)
        {
            body.enabled = false;
            transform.position = position;
            body.enabled = !limp;
            fall = 0f;
            velocity = Vector3.zero;
        }

        /// <summary>Moved by something that is stronger than they are.</summary>
        public void Push(Vector3 by) { if (body.enabled) body.Move(by); }

        /// <summary>Both arms out: pulls somebody out of a car.</summary>
        public void Reach()
        {
            figure.Walk(0f, 0f);
            figure.ArmL.localRotation = Quaternion.Euler(-85f, 12f, 0f);
            figure.ArmR.localRotation = Quaternion.Euler(-85f, -12f, 0f);
        }

        /// <summary>Undoes whatever getting into a car did to them.</summary>
        public void StandStraight()
        {
            if (figure == null) return;
            figure.transform.localPosition = Vector3.zero;
            figure.transform.localRotation = Quaternion.identity;
            figure.transform.localScale = Vector3.one;
            figure.Body.localRotation = Quaternion.identity;
            figure.Walk(0f, 0f);
            Place(new Vector3(transform.position.x, PoliceCar.Ground(transform.position) + 0.05f, transform.position.z));
        }

        public void Heal(float amount) => Health = Mathf.Clamp01(Health + amount);
        public void Boost(float seconds) => boost = seconds;

        public void Hurt(float amount, Vector3 from)
        {
            if (limp || Held || !gameObject.activeSelf) return;
            Lose(amount);
            if (Health <= 0f) Knock((transform.position - from).normalized * 3f, null);
        }

        private void Lose(float amount)
        {
            Health = Mathf.Clamp01(Health - amount * GameSettings.DamageScale);
            unhurt = 0f;
        }

        /// <summary>Thrown over: from now on physics has them.</summary>
        private void Knock(Vector3 with, GameObject by)
        {
            limp = true;
            limpTime = act = 0f;
            Drop();
            body.enabled = false;
            figure.transform.SetParent(null, true);
            float speed = with.magnitude;
            figure.GoLimp(with + Vector3.up * Mathf.Min(9f, 1.5f + speed * 0.25f), Vector3.Cross(Vector3.up, with.normalized) * Mathf.Min(10f, speed * 0.4f));
            if (by != null) figure.PassThrough(by);
            CarAudio.Crash(HitKind.Wood, Mathf.Clamp(speed * 0.3f, 1.5f, 6f));
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f || figure == null) return;
            immune -= dt;
            WearVest();
            boost = Mathf.Max(0f, boost - dt);
            unhurt += dt;
            if (unhurt > 7f && Health < 0.6f && Health > 0f) Health = Mathf.Min(0.6f, Health + 0.025f * dt); // catches their breath, but only a snack makes them really well
            if (limp) { Lie(dt); return; }
            if (Held)
            {
                velocity = Vector3.zero;
                car.WalkerVelocity = velocity;
                pace = 0f;
                if (Caught) Surrender();
                return;
            }
            if (rise > 0f) { Rise(dt); return; }
            if (immune <= 0f && Feet.Hit(transform.position, dt, out Rigidbody by))
            {
                Vector3 with = by.linearVelocity;
                Lose(Mathf.Max(0f, with.magnitude - 4f) * 0.034f);
                Knock(with, by.gameObject);
                return;
            }
            Move(dt);
            Animate(dt);
            if (figure != null) Hold(dt);
        }

        private void Move(float dt)
        {
            Vector2 stick = act > 0f && !eating ? Vector2.zero : DriveInput.Walk;
            Vector3 wanted = Quaternion.Euler(0f, view.eulerAngles.y, 0f) * new Vector3(stick.x, 0f, stick.y) * (DriveInput.Run && !eating ? RunPace * (boost > 0f ? 1.4f : 1f) : WalkPace);
            Vector3 p = transform.position;
            float level = p.y < -100f ? WorldMap.NoWater : WaterLook.Level(p.x, p.z), deep = level > WorldMap.NoWater ? level - p.y : 0f;
            if (deep > 0.4f) wanted *= deep > 1f ? 0.42f : 0.65f;
            bool ground = body.isGrounded;
            velocity = Vector3.MoveTowards(velocity, wanted, (ground ? 24f : 7f) * dt);
            if (deep > 1.05f) fall = Mathf.Lerp(fall, (deep - 1.15f) * 2.5f, 1f - Mathf.Exp(-5f * dt)); // floats up to the shoulders
            else if (ground && fall <= 0f)
            {
                if (fall < -13f && air > 0.3f) { Lose((-fall - 13f) * 0.07f); if (fall < -16f || Health <= 0f) { Knock(velocity + Vector3.down, null); return; } }
                if (fall < -5f) CarAudio.Thunk(0.15f);
                fall = -3f;
                if (DriveInput.JumpPressed && act <= 0f) { fall = 6.6f; CarAudio.Thunk(0.08f); }
            }
            else fall -= 19f * dt;
            air = ground || deep > 0.8f ? 0f : air + dt;
            body.Move((velocity + Vector3.up * fall) * dt);
            Vector3 real = transform.position - p;
            real.y = 0f;
            pace = Mathf.Lerp(pace, Mathf.Min(velocity.magnitude, real.magnitude / dt), 1f - Mathf.Exp(-14f * dt));
            car.WalkerVelocity = velocity;
            Vector3 flat = new Vector3(aimAt.x, 0f, aimAt.z);
            if (aims && gun != null && flat.sqrMagnitude > 0.01f) transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(flat), 900f * dt);
            else if (velocity.sqrMagnitude > 0.2f) transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(velocity), 620f * dt);
        }

        private void Animate(float dt)
        {
            idle += dt;
            phase += pace * dt * 3.1f; // the same walk as the police
            figure.Head.localRotation = Quaternion.identity;
            figure.Walk(phase, Mathf.Clamp01(pace / 4f));
            if (pace < 0.15f) figure.Idle(idle);
            if (air > 0.12f)
            {
                figure.ArmL.localRotation = Quaternion.Euler(-40f, 0f, -70f);
                figure.ArmR.localRotation = Quaternion.Euler(-40f, 0f, 70f);
                figure.LegL.localRotation = Quaternion.Euler(-34f, 0f, 0f);
                figure.LegR.localRotation = Quaternion.Euler(24f, 0f, 0f);
            }
            if (act <= 0f) return;
            act -= dt;
            float gone = actTime - act;
            if (eating)
            {
                float up = Mathf.Clamp01(Mathf.Min(gone, act) * 5f);
                figure.ArmR.localRotation = Quaternion.Slerp(figure.ArmR.localRotation, Quaternion.Euler(-128f + Mathf.Sin(gone * 13f) * 9f, -30f, 0f), up);
                figure.Head.localRotation = Quaternion.Euler(Mathf.Sin(gone * 13f) * 5f, 0f, 0f);
            }
            else
            {
                // Bent over the car, both hands busy.
                float down = Mathf.Clamp01(Mathf.Min(gone, act) * 4f);
                figure.Body.localRotation = Quaternion.Euler(38f * down, 0f, 0f);
                figure.LegL.localRotation = figure.LegR.localRotation = Quaternion.Euler(-38f * down, 0f, 0f); // the feet stay under them
                figure.ArmL.localRotation = Quaternion.Euler((-75f + Mathf.Sin(gone * 11f) * 16f) * down, 14f, 0f);
                figure.ArmR.localRotation = Quaternion.Euler((-75f - Mathf.Sin(gone * 11f) * 16f) * down, -14f, 0f);
                figure.Head.localRotation = Quaternion.Euler(-14f * down, 0f, 0f);
            }
            if (act > 0f) return;
            act = 0f;
            Drop();
            Action call = afterAct;
            afterAct = null;
            call?.Invoke();
        }

        private void Surrender()
        {
            figure.Walk(0f, 0f);
            figure.ArmL.localRotation = Quaternion.Euler(-150f, 0f, 26f);
            figure.ArmR.localRotation = Quaternion.Euler(-150f, 0f, -26f);
            figure.Head.localRotation = Quaternion.Euler(16f, 0f, 0f);
        }

        // ---- things in the hand ----

        /// <summary>Eats something while walking on, or works on a car standing still; then <paramref name="after"/> happens.</summary>
        public void Act(Item item, float seconds, bool snack, Vector3 look, Action after)
        {
            act = actTime = seconds;
            eating = snack;
            afterAct = after;
            holding = item;
            if (!snack)
            {
                velocity = Vector3.zero;
                look -= transform.position;
                look.y = 0f;
                if (look.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(look);
            }
            Drop();
            ChunkBuilder b = new ChunkBuilder();
            if (snack) Figure.Block(b, new Vector3(0f, -0.72f, 0.03f), new Vector2(0.09f, 0.06f), new Vector2(0.09f, 0.06f), 0.17f, (int)(holding == Item.Energy ? Swatch.Blue : holding == Item.Sandwich ? Swatch.Orange : holding == Item.Slice || holding == Item.Pizza ? Swatch.Yellow : Swatch.Red));
            else Figure.Block(b, new Vector3(0f, -0.86f, 0.02f), new Vector2(0.14f, 0.3f), new Vector2(0.14f, 0.3f), 0.26f, (int)(holding == Item.FuelCan ? Swatch.Orange : Swatch.Red));
            heldMesh = b.Build("Held Item");
            held = new GameObject("Held Item");
            held.transform.SetParent(figure.ArmR, false);
            held.AddComponent<MeshFilter>().sharedMesh = heldMesh;
            held.AddComponent<MeshRenderer>().sharedMaterial = CityKit.Palette;
        }

        private void Drop()
        {
            if (held != null) Destroy(held);
            if (heldMesh != null) Destroy(heldMesh);
            held = null;
            heldMesh = null;
        }

        // ---- on the ground ----

        private void Lie(float dt)
        {
            limpTime += dt;
            Rigidbody chest = figure.BodyRigid;
            transform.position = chest.position - Vector3.up * 0.3f;
            car.WalkerVelocity = velocity = chest.linearVelocity;
            pace = 0f;
            if (limpTime < 1.7f || velocity.sqrMagnitude > 1.5f && limpTime < 6f) return;
            if (Health <= 0f)
            {
                if (limpTime < 3f || Knocked == null) return;
                limpTime = -99f;
                Knocked.Invoke();
                return;
            }
            Vector3 at = chest.position;
            at.y = PoliceCar.Ground(at) + 0.03f;
            Vector3 up = chest.transform.up; // from the feet to the head
            up.y = 0f;
            Destroy(figure.gameObject);
            figure = null;
            limp = false;
            transform.SetPositionAndRotation(at, Quaternion.LookRotation(up.sqrMagnitude > 0.01f ? -up : transform.forward));
            body.enabled = true;
            Dress();
            rise = 0.85f;
            immune = 1.6f;
            Rise(0f);
        }

        /// <summary>Back on their feet, like a plank that is being put up.</summary>
        private void Rise(float dt)
        {
            rise -= dt;
            float t = Mathf.SmoothStep(0f, 1f, 1f - rise / 0.85f);
            figure.Walk(0f, 0f);
            figure.transform.localPosition = Vector3.up * (0.12f * (1f - t));
            figure.transform.localRotation = Quaternion.Euler(-86f * (1f - t), 0f, 0f);
            figure.ArmL.localRotation = Quaternion.Euler(0f, 0f, -80f * Mathf.Sin(t * Mathf.PI));
            figure.ArmR.localRotation = Quaternion.Euler(0f, 0f, 80f * Mathf.Sin(t * Mathf.PI));
            car.WalkerVelocity = velocity = Vector3.zero;
            fall = -3f;
            if (rise > 0f) return;
            rise = 0f;
            figure.transform.localPosition = Vector3.zero;
            figure.transform.localRotation = Quaternion.identity;
        }

        /// <summary>For the way to a door: moves them there step by step. True when they have arrived.</summary>
        public bool StepTo(Vector3 goal, float dt)
        {
            Vector3 step = goal - transform.position;
            step.y = 0f;
            float speed = 5.2f;
            Vector3 at = Vector3.MoveTowards(transform.position, new Vector3(goal.x, transform.position.y, goal.z), speed * dt);
            at.y = Mathf.MoveTowards(at.y, goal.y, 4f * dt);
            transform.position = at;
            if (step.sqrMagnitude > 0.004f) transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(step), 900f * dt);
            phase += speed * dt * 3.1f;
            figure.Walk(phase, 0.9f);
            return step.magnitude < speed * dt + 0.02f;
        }

        private void OnDestroy() { if (figure != null) Destroy(figure.gameObject); }
    }
}
