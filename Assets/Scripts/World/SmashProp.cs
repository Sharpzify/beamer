using System;
using System.Collections.Generic;
using Beamer.Effects;
using UnityEngine;

namespace Beamer.World
{
    /// <summary>
    /// Street furniture. While standing it is only a trigger (no physics cost). When a car hits it,
    /// it becomes a real rigidbody, tumbles away, fades out after a while and fades back in where it stood.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // statics are reset by hand at start-up
    public sealed class SmashProp : MonoBehaviour
    {
        /// <summary>Prop, points value, and whether the player did it.</summary>
        public static event Action<SmashProp, int> Smashed;

        private const float LifeSeconds = 7f, FadeSeconds = 1.4f;
        private const float RespawnSeconds = 24f, PinSeconds = 90f;

        private static readonly List<SmashProp> all = new List<SmashProp>();
        private BoxCollider box;
        private Rigidbody body;
        private MeshRenderer meshRenderer;
        private Vector3 homePosition;
        private Quaternion homeRotation;
        private float mass, hurt = 1f;
        private int points;
        private float minimumSpeed;
        private float timer, pinsBack, fadeIn = 1f;
        /// <summary>What it sounds like when it is hit.</summary>
        public HitKind Sound { get; private set; }
        private bool explosive, optional;
        private float fuse = -1f;
        private static readonly List<SmashProp> loose = new List<SmashProp>();
        /// <summary>A barrel blew up here.</summary>
        public static event Action<Vector3> Exploded;
        private bool stacks, wooden, leafy, byPlayer, scored;
        private Rigidbody passing; // whatever hit this; they ignore each other until they are clear of each other

        public string DisplayName { get; private set; }
        /// <summary>Knocked over, or not back yet.</summary>
        public bool Loose => body != null || !meshRenderer.enabled;
        public bool IsHydrant { get; private set; }
        private bool Tall => Sound == HitKind.Tree || DisplayName == "CACTUS";
        /// <summary>Poles that break away: no damage, no shake and hardly any loss of speed.</summary>
        public bool Breakaway { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Smashed = null;
            all.Clear();
        }

        public void Setup(string kitName)
        {
            switch (kitName)
            {
                case "P_Lamp": Configure("LAMP POST", 90f, 60, 3f); Breakaway = true; break;
                case "P_Signal": Configure("TRAFFIC LIGHT", 110f, 80, 3f); Breakaway = true; break;
                case "P_StopSign": Configure("STOP SIGN", 30f, 50, 2f); Breakaway = true; break;
                case "P_GasSign": Configure("GAS SIGN", 160f, 80, 4f); break;
                case "P_Marker": Configure("MARKER POST", 9f, 15, 1.5f); Breakaway = true; break;
                case "P_Fence": Configure("FENCE", 14f, 15, 1.5f); break;
                case "P_Bush": Configure("BUSH", 8f, 10, 1.5f); break;
                case "P_Grill": Configure("GRILL", 20f, 40, 1f); break;
                case "Y_Swing": Configure("SWING SET", 29f, 60, 2f); break;
                case "Y_Trampoline": Configure("TRAMPOLINE", 29f, 75, 2f); break;
                case "P_Tree": Configure("TREE", 130f, 50, 4f); break;
                case "P_Pine": Configure("PINE TREE", 130f, 50, 4f); break;
                case "P_Hydrant": Configure("HYDRANT", 60f, 100, 2f); IsHydrant = true; break;
                case "P_Dumpster": Configure("DUMPSTER", 200f, 60, 2f); break;
                case "P_Mailbox": Configure("MAILBOX", 35f, 40, 1.5f); break;
                case "P_Bench": Configure("BENCH", 40f, 40, 1.5f); break;
                case "P_Trash": Configure("TRASH CAN", 15f, 25, 1f); break;
                case "P_Barrier": Configure("BARRIER", 25f, 25, 1f); break;
                case "P_Crate": Configure("CRATE", 18f, 25, 1f); break;
                case "P_Barrel": Configure("BARREL", 45f, 60, 1.5f); explosive = true; break;
                case "P_Pin": Configure("PIN", 7f, 40, 0.8f); break;
                case "P_Target": Configure("TARGET", 14f, 40, 1f); break;
                case "P_Tyres": Configure("TYRES", 24f, 20, 1f); break;
                case "P_Saguaro": case "P_SaguaroTall": Configure("CACTUS", 70f, 60, 3f); break;
                case "P_SaguaroYoung": Configure("BABY CACTUS", 25f, 40, 2f); break;
                case "P_BarrelCactus": Configure("BARREL CACTUS", 20f, 45, 1.5f); break;
                case "P_PricklyPear": Configure("PRICKLY PEAR", 10f, 35, 1.5f); break;
                case "P_Agave": Configure("AGAVE", 8f, 25, 1f); break;
                case "P_Tumbleweed": Configure("TUMBLEWEED", 2f, 50, 0.5f); break;
                default: Configure("CONE", 5f, 15, 0.5f); break;
            }

            if (kitName == "P_Tree" || kitName == "P_Pine") hurt = 0.5f; // trees damage the car half as much as their weight says
            meshRenderer = GetComponent<MeshRenderer>();
            stacks = kitName == "P_Crate";
            wooden = stacks || kitName == "P_Target" || kitName == "P_Fence" || kitName == "P_Bench";
            leafy = kitName == "P_Bush" || kitName.StartsWith("P_Saguaro") || kitName == "P_BarrelCactus" || kitName == "P_PricklyPear" || kitName == "P_Agave" || kitName == "P_Tumbleweed" || kitName == "P_Tree" || kitName == "P_Pine";
            Sound = kitName == "P_Tree" || kitName == "P_Pine" ? HitKind.Tree : leafy ? HitKind.Leaves : wooden ? HitKind.Wood
                : kitName == "P_Cone" || kitName == "P_Pin" || kitName == "P_Tyres" || kitName == "P_Marker" || kitName == "P_Barrier" || kitName == "Y_Trampoline" ? HitKind.Plastic : HitKind.Metal;
            box = gameObject.AddComponent<BoxCollider>();
            // Trees and lamps collide with their trunk or pole, not with the full canopy.
            if (kitName == "P_Tree" || kitName == "P_Pine") Shape(0.5f, 3f);
            else if (kitName == "P_Lamp" || kitName == "P_Signal") Shape(0.4f, 5f);
            else if (kitName == "P_StopSign") Shape(0.4f, 3f);
            else if (kitName == "P_GasSign") Shape(1.3f, 6f);
            if (kitName.StartsWith("P_Saguaro")) Shape(0.9f, 3.5f);
            optional = leafy && transform.root.name != "World" || kitName == "P_Lamp" || kitName == "P_Bench" || kitName == "P_Trash" || kitName == "P_Mailbox" || kitName == "P_Dumpster"
                || kitName == "P_Grill" || kitName.StartsWith("Y_");
            box.isTrigger = true;
            homePosition = transform.position;
            homeRotation = transform.rotation;
            all.Add(this);
            enabled = false; // trigger messages still arrive; Update only runs after a hit
        }

        private void Shape(float width, float height)
        {
            box.center = new Vector3(0f, height * 0.5f, 0f);
            box.size = new Vector3(width, height, width);
        }

        private void Configure(string display, float kilograms, int value, float speed)
        {
            DisplayName = display;
            mass = kilograms;
            points = value;
            minimumSpeed = speed;
        }

        private void OnTriggerEnter(Collider other) => TryHit(other);
        private void OnTriggerStay(Collider other) => TryHit(other);

        private void TryHit(Collider other)
        {
            if (body != null || !meshRenderer.enabled) return;
            Rigidbody hitter = other.attachedRigidbody;
            if (hitter == null) return;
            // A flying prop can knock over the next one, as long as it is not much lighter.
            SmashProp domino = hitter.mass < 500f ? hitter.GetComponent<SmashProp>() : null;
            if (hitter.mass < 500f && (domino == null || hitter.mass < mass * 0.25f)) return;
            Vector3 velocity = hitter.linearVelocity;
            float needed = domino != null ? minimumSpeed + 2f : minimumSpeed;
            if (velocity.sqrMagnitude < needed * needed) return;

            Beamer.Vehicle.CarDamage player = hitter.GetComponent<Beamer.Vehicle.CarDamage>();
            Loosen();
            byPlayer = player != null || (domino != null && domino.byPlayer);
            passing = hitter;
            IgnorePassing(true);

            // Hit it where the bumper really touched it. That one push gives the right throw, tumble and sideways bounce.
            Vector3 centre = body.worldCenterOfMass, way = velocity.normalized;
            Vector3 contact = other is BoxCollider ? other.ClosestPoint(centre) : centre;
            if ((contact - centre).sqrMagnitude < 0.01f) contact = centre - way * 0.3f;
            contact.y = Mathf.Clamp(contact.y, hitter.position.y + 0.3f, hitter.position.y + 0.85f);
            Vector3 outward = Vector3.ProjectOnPlane(centre - contact, Vector3.up).normalized;
            float heavy = Mathf.InverseLerp(5f, 150f, mass), speed = velocity.magnitude * (domino != null ? 0.5f : 1f);
            Vector3 push = (way + outward * 0.3f + Vector3.up * Mathf.Lerp(0.26f, 0.08f, heavy)) * (speed * Mathf.Lerp(1.08f, 0.72f, heavy));
            body.AddForceAtPosition(push * mass, Vector3.Lerp(centre, contact, 0.55f), ForceMode.Impulse);
            hitter.AddForce(-velocity * (mass * (Breakaway ? 0.12f : domino != null ? 0.4f : 0.8f)), ForceMode.Impulse);

            if (wooden) Beamer.Effects.Fx.Chips(contact, velocity, new Color(0.55f, 0.36f, 0.2f), 7);
            else if (leafy) Beamer.Effects.Fx.Chips(centre, velocity * 0.4f, new Color(0.35f, 0.6f, 0.25f), 9);
            if (stacks) LoosenNeighbours();
            if (explosive) fuse = 0.09f;
            if (player != null && !Breakaway) player.HitProp(transform.position, velocity, mass * hurt);
            if (byPlayer) Score();
            if (IsHydrant) Beamer.Effects.Fx.Fountain(homePosition);
        }

        /// <summary>Crates that were set free by their neighbour count once the car touches them, or something the car threw does.</summary>
        private void OnCollisionEnter(Collision collision)
        {
            if (scored || body == null || collision.rigidbody == null) return;
            if (collision.rigidbody.GetComponent<Beamer.Vehicle.CarDamage>() == null)
            {
                SmashProp other = collision.rigidbody.GetComponent<SmashProp>();
                if (other == null || !other.byPlayer || collision.impulse.magnitude < mass * 1.5f) return;
            }
            byPlayer = true;
            if (explosive && fuse < 0f) fuse = 0.09f;
            Score();
        }

        /// <summary>A bullet found it.</summary>
        public void Shot(Vector3 at, Vector3 push)
        {
            if (!meshRenderer.enabled) return;
            if (body == null) Loosen();
            byPlayer = true;
            body.AddForceAtPosition(push / Mathf.Max(0.6f, Mathf.Sqrt(mass) * 0.22f), at, ForceMode.VelocityChange);
            if (explosive && fuse < 0f) fuse = 0.04f;
            Score();
        }

        private void Score()
        {
            if (scored) return;
            scored = true;
            Smashed?.Invoke(this, points);
        }

        /// <summary>From standing scenery to a real physics object.</summary>
        private void Loosen()
        {
            if (fadeIn < 1f) CityKit.Fade(meshRenderer, 1f);
            fadeIn = 1f;
            box.isTrigger = false;
            body = gameObject.AddComponent<Rigidbody>();
            body.mass = mass;
            body.angularDamping = 0.35f;
            body.maxAngularVelocity = 11f;
            body.maxDepenetrationVelocity = 3f;
            timer = 0f;
            pinsBack = Time.time + PinSeconds;
            scored = byPlayer = false;
            fuse = -1f;
            enabled = true;
            // Too many loose things cost frames, so the oldest one starts to fade early.
            loose.Add(this);
            int most = Beamer.Core.GameSettings.LooseLimit;
            for (int i = 0; i < loose.Count - most; i++)
                if (loose[i] != null) loose[i].timer = Mathf.Max(loose[i].timer, LifeSeconds);
        }

        /// <summary>A barrel goes up: everything around it flies, other barrels follow a moment later. It does not hurt the player.</summary>
        private void Explode()
        {
            const float radius = 8.5f;
            Vector3 centre = body.worldCenterOfMass;
            bool mine = byPlayer;
            Hide();
            timer = 0f;
            Beamer.Effects.Fx.Explosion(centre, 1.7f);
            Beamer.Effects.Fx.FireRing(centre, 15f, 1.6f);
            Beamer.Effects.CarAudio.Boom(0.6f);
            foreach (SmashProp other in all)
            {
                if (other == null || other == this || !other.meshRenderer.enabled) continue;
                Vector3 away = other.transform.position + Vector3.up * 0.5f - centre;
                float distance = away.magnitude;
                if (distance > radius) continue;
                if (other.body == null) other.Loosen();
                other.byPlayer |= mine;
                float power = (1f - distance / radius) * Mathf.Lerp(15f, 7f, other.mass / 150f) + 2f;
                other.body.AddForce((away.normalized + Vector3.up * 0.7f) * power, ForceMode.VelocityChange);
                other.body.AddTorque(UnityEngine.Random.insideUnitSphere * power * 0.6f, ForceMode.VelocityChange);
                if (other.explosive && other.fuse < 0f) other.fuse = UnityEngine.Random.Range(0.12f, 0.3f);
                if (mine) other.Score();
            }
            Exploded?.Invoke(centre);
        }

        /// <summary>Applies the settings for how many street objects there are and whether they have shadows.</summary>
        public static void ApplySettings()
        {
            int level = Beamer.Core.GameSettings.StreetItems.Value;
            for (int i = 0; i < all.Count; i++)
            {
                SmashProp prop = all[i];
                if (prop == null) continue;
                bool show = !prop.optional || level == 2 || i % 3 <= level;
                if (prop.gameObject.activeSelf != show) prop.gameObject.SetActive(show);
                if (prop.body == null && prop.fadeIn >= 1f && prop.meshRenderer.enabled) CityKit.Fade(prop.meshRenderer, 1f);
            }
        }

        /// <summary>Everything stacked on or against this has lost its support, so gravity takes over for the whole pile.</summary>
        private void LoosenNeighbours()
        {
            foreach (SmashProp other in all)
            {
                if (other == null || !other.stacks || other.body != null || !other.meshRenderer.enabled) continue;
                if ((other.transform.position - transform.position).sqrMagnitude > 1.5f * 1.5f) continue;
                other.Loosen();
                other.LoosenNeighbours();
            }
        }

        private void IgnorePassing(bool ignore)
        {
            if (passing == null) return;
            foreach (Collider part in passing.GetComponentsInChildren<Collider>())
                if (!(part is WheelCollider)) UnityEngine.Physics.IgnoreCollision(box, part, ignore);
        }

        /// <summary>The city is exploding: nearby props fly, the rest just disappear behind the smoke.</summary>
        public static void BlastAll(Vector3 origin, float from, float to, Action<Vector3, Quaternion, Mesh> tree = null)
        {
            foreach (SmashProp prop in all)
            {
                if (prop == null || !prop.meshRenderer.enabled) continue;
                Vector3 offset = prop.transform.position - origin;
                float distance = offset.magnitude;
                if (distance < from || distance >= to) continue;
                if (tree != null && distance < 230f && prop.body == null && prop.Tall)
                {
                    // Torn out by the roots, the whole tree.
                    tree(prop.transform.position, prop.transform.rotation, prop.GetComponent<MeshFilter>().sharedMesh);
                    prop.Hide();
                    continue;
                }
                if (distance > 75f || prop.body != null) { prop.Hide(); continue; }
                prop.Loosen();
                prop.body.linearVelocity = offset.normalized * UnityEngine.Random.Range(9f, 20f) + Vector3.up * UnityEngine.Random.Range(8f, 20f);
                prop.body.angularVelocity = UnityEngine.Random.insideUnitSphere * 6f;
            }
        }

        public static void RestoreAll()
        {
            foreach (SmashProp prop in all)
            {
                if (prop == null) continue;
                prop.Hide();
                prop.Stand();
                prop.fadeIn = 1f;
                prop.enabled = false;
                CityKit.Fade(prop.meshRenderer, 1f);
            }
        }

        private void OnDestroy()
        {
            all.Remove(this);
            loose.Remove(this);
        }

        private void Hide()
        {
            loose.Remove(this);
            if (body != null) DestroyImmediate(body); // at once, so the prop can be hit again this frame
            body = null;
            passing = null;
            box.enabled = false;
            meshRenderer.enabled = false;
        }

        private void Stand()
        {
            transform.SetPositionAndRotation(homePosition, homeRotation);
            box.isTrigger = true;
            box.enabled = true;
            meshRenderer.enabled = true;
            fadeIn = 0f;
            enabled = true;
            CityKit.Fade(meshRenderer, 0f);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            timer += dt;
            if (body != null)
            {
                if (fuse >= 0f && (fuse -= dt) < 0f) { Explode(); return; }
                // Light things may bump into the car again once they are clear of it.
                if (passing != null && mass <= 40f && timer > 0.3f && (passing.position - body.position).sqrMagnitude > 3.6f * 3.6f)
                {
                    IgnorePassing(false);
                    passing = null;
                }
                if (timer < LifeSeconds) return;
                float left = 1f - (timer - LifeSeconds) / FadeSeconds;
                if (left > 0f) CityKit.Fade(meshRenderer, left); else Hide();
                return;
            }
            if (meshRenderer.enabled)
            {
                fadeIn += dt / FadeSeconds;
                CityKit.Fade(meshRenderer, fadeIn);
                if (fadeIn >= 1f) enabled = false;
                return;
            }
            // Pins count by the clock alone. Driving away and back does not bring them back any sooner.
            if (DisplayName == "PIN") { if (Time.time >= pinsBack) Stand(); return; }
            if (timer < RespawnSeconds) return;
            // Not right in front of the car, which would crash into it while it is still faint.
            UnityEngine.Camera view = UnityEngine.Camera.main;
            if (view != null && (view.transform.position - homePosition).sqrMagnitude < 30f * 30f) return;
            Stand();
        }
    }
}
