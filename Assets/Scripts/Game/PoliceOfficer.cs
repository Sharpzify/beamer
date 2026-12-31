using Beamer.Effects;
using Beamer.World;
using UnityEngine;

namespace Beamer.Game
{
    /// <summary>An officer on foot: takes a position around the car, aims, shoots from two stars on, jumps aside, and flies when hit.</summary>
    public sealed class PoliceOfficer : MonoBehaviour
    {
        private Police force;
        private PoliceCar ride;
        private Figure figure;
        private bool swat, guard;
        private float phase, pace, shotIn, height, groundIn, dodge, post, flash;
        private int burst;
        private Vector3 dodgeWay, slipWay;
        private float watch, scan, slip, slipSide = 1f, late;
        private bool boarding;

        /// <summary>Climbs out of the car first; the ones at the back a moment later.</summary>
        public void StepOut(DoorWay door, int number)
        {
            boarding = true;
            Boarding.Begin(figure, door, false, 0.75f + number * 0.09f, () => boarding = false);
        }

        /// <summary>Their car is gone, so they stay on foot.</summary>
        public void Strand() { ride = null; Recalled = false; }

        /// <summary>Through the nearest front door, and it shuts behind them.</summary>
        private void StepIn(DoorWay door)
        {
            boarding = true;
            transform.position = door.Outside;
            Boarding.Begin(figure, door, true, 0.75f, () => { boarding = false; Finished = true; });
        }

        public bool Recalled { get; set; }
        public bool Down { get; private set; }
        /// <summary>Back in the car, or gone for good.</summary>
        public bool Finished { get; private set; }
        public bool Aiming { get; private set; }
        /// <summary>Position of the muzzle right after a shot, for the flash.</summary>
        public bool Flashing => flash > 0f;
        public Vector3 Muzzle => figure.ArmR.TransformPoint(0f, -0.95f, 0.05f);

        /// <param name="from">The car to get back into, or null for somebody who belongs to a road block.</param>
        public static PoliceOfficer Create(Police owner, PoliceCar from, bool swat, Vector3 position, float post)
        {
            GameObject go = new GameObject(swat ? "SWAT Officer" : "Officer");
            go.transform.SetParent(owner.transform, false);
            go.transform.position = position;
            PoliceOfficer officer = go.AddComponent<PoliceOfficer>();
            officer.force = owner;
            officer.ride = from;
            officer.guard = from == null;
            officer.swat = swat;
            officer.post = post;
            officer.height = PoliceCar.Ground(position);
            officer.shotIn = Random.Range(0.8f, 1.6f);
            officer.figure = Figure.Create(Figure.Officer(swat), go.transform);
            officer.figure.GiveGun(swat);
            officer.transform.position = new Vector3(position.x, officer.height, position.z);
            Vector3 way = owner.Car.Place - position;
            way.y = 0f;
            officer.transform.rotation = Quaternion.LookRotation(way.sqrMagnitude > 0.01f ? way : Vector3.forward);
            officer.watch = officer.transform.eulerAngles.y;
            officer.scan = Random.Range(0f, 6f);
            return officer;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f || Down || Finished) return;
            flash -= dt;
            if (boarding) return;
            bool walking = force.Car.OnFoot;
            Transform player = force.Car.Me;
            Vector3 me = transform.position, to = player.position - me;
            to.y = 0f;
            float distance = to.magnitude;
            Vector3 velocity = force.Car.Body.linearVelocity;
            if (HitByCar(velocity)) return;

            // Look out!
            dodge -= dt;
            Vector3 flat = new Vector3(velocity.x, 0f, velocity.z);
            float fast = walking ? 0f : flat.magnitude;
            if (dodge <= 0f && fast > 7f && distance < fast * 0.85f && Vector3.Dot(flat / fast, -to / Mathf.Max(0.1f, distance)) < -0.93f)
            {
                dodge = 0.9f;
                Vector3 across = Vector3.Cross(Vector3.up, flat / fast);
                dodgeWay = Random.value < 0.5f ? Vector3.zero : Vector3.Dot(-to, across) >= 0f ? across : -across; // or stand there and stare
            }

            Vector3 goal = me;
            float quick = swat ? 4.3f : 3.8f;
            Aiming = false;
            if (dodge > 0f) { goal = me + dodgeWay * 3f; quick = 5.6f; }
            else if (!guard && Recalled && ride != null && !ride.Wrecked)
            {
                DoorWay door = ride.Door(ride.transform.InverseTransformPoint(me).x < 0f ? -1f : 1f, 0);
                goal = door.Outside;
                quick = 5.2f;
                late += dt;
                if (new Vector2(goal.x - me.x, goal.z - me.z).sqrMagnitude < 0.2f) { StepIn(door); return; }
                if (late > 9f && (ride.transform.position - me).sqrMagnitude < 16f) { Finished = true; return; } // cannot get to the door
            }
            else
            {
                late = 0f;
                bool after = force.Stars > 0 && force.Spotted || force.Arresting;
                // Running after somebody on foot takes both arms. They aim when they are close, or stop to shoot.
                Aiming = after && (!walking || distance < 4.5f || force.MayShoot && distance < 22f);
                Vector3 last = force.LastSeen - me;
                last.y = 0f;
                if (after && walking)
                {
                    quick = swat ? 5.9f : 5.6f;
                    if (distance < 45f && (!guard || distance < 35f)) goal = distance < 0.9f && distance > 0.05f ? me - to / distance * 0.6f : force.Arresting || distance < 1.7f ? me : player.position;
                }
                else if (!Aiming)
                {
                    // Has a look where they went, and into the shop next to it.
                    if (!guard && last.sqrMagnitude < 40f * 40f) { if (ShopFront.Beside(force.LastSeen, out Vector3 room)) goal = room; else goal = force.Trail(Mathf.Sin(post) * 55f); }
                }
                else if (!guard && distance > 7.5f && distance < 45f) goal = player.position + Quaternion.Euler(0f, post, 0f) * Vector3.forward * 6f;
                else if (distance < 3.6f && distance > 0.1f) goal = me - to / distance * 2f;
            }

            foreach (PoliceOfficer other in force.Officers)
            {
                Vector3 apart = me - other.transform.position;
                if (other != this && apart.sqrMagnitude < 2.6f && !(walking && distance < 1.7f)) goal += (apart.sqrMagnitude > 0.01f ? apart.normalized : transform.right) * 1.2f;
            }
            // Three go in, the others watch the door.
            ShopFront hall = ShopFront.At(goal);
            if (hall != null && !hall.Holds(me))
            {
                int within = 0;
                foreach (PoliceOfficer other in force.Officers) if (other != this && !other.Down && hall.Holds(other.transform.position)) within++;
                if (within >= 3) goal = hall.Watch(Mathf.Sin(post) * 4.5f);
            }
            float left = new Vector2(goal.x - me.x, goal.z - me.z).magnitude;
            bool shop = left > 0.35f && ShopFront.Guide(me, goal, out goal); // through the door, not through the wall
            Vector3 step = Feet.Steer(ref me, goal, dt) - me; // around cars, never through them
            step.y = 0f;
            float want = left > 0.35f ? quick : 0f;
            pace = Mathf.MoveTowards(pace, want, 14f * dt);
            if (step.sqrMagnitude > 0.01f && pace > 0.05f)
            {
                Vector3 way = step.normalized;
                if (shop) slip = 0f;
                else if (UnityEngine.Physics.Raycast(me + Vector3.up * 0.9f, way, out RaycastHit wall, 0.75f, 1, QueryTriggerInteraction.Ignore) && wall.rigidbody == null)
                {
                    // Along the wall, and stay with one direction for a while.
                    Vector3 along = Vector3.Cross(Vector3.up, wall.normal).normalized;
                    if (slip <= 0f) slipSide = Vector3.Dot(along, way) >= 0f ? 1f : -1f;
                    slip = 1.2f;
                    slipWay = along * slipSide + wall.normal * 0.15f;
                }
                if (slip > 0f)
                {
                    slip -= dt;
                    way = slipWay.normalized;
                    if (UnityEngine.Physics.Raycast(me + Vector3.up * 0.9f, way, out RaycastHit corner, 0.6f, 1, QueryTriggerInteraction.Ignore) && corner.rigidbody == null) { slipSide = -slipSide; slipWay = corner.normal; way = Vector3.zero; }
                }
                me += way * (pace * dt);
            }
            // Nobody stands inside somebody else.
            foreach (PoliceOfficer other in force.Officers)
            {
                if (other == this || other.Down) continue;
                Vector3 apart = me - other.transform.position;
                apart.y = 0f;
                float gap = apart.magnitude;
                if (gap > 0.75f) continue;
                Vector3 there = me + (gap > 0.02f ? apart / gap : Quaternion.Euler(0f, post, 0f) * Vector3.forward) * ((0.75f - gap) * Mathf.Min(1f, 5f * dt));
                if (ShopFront.Free(there)) me = there;
            }
            groundIn -= dt;
            if (groundIn <= 0f) { groundIn = 0.15f; height = PoliceCar.Ground(me); }
            me.y = Mathf.MoveTowards(me.y, height, 5f * dt);
            Vector3 face = Aiming ? to : pace > 0.1f ? step : Quaternion.Euler(0f, watch + Mathf.Sin(Time.time * 0.8f + scan) * 60f, 0f) * Vector3.forward;
            if (Aiming || pace > 0.1f) watch = transform.eulerAngles.y;
            transform.SetPositionAndRotation(me, face.sqrMagnitude > 0.01f ? Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(new Vector3(face.x, 0f, face.z)), 420f * dt) : transform.rotation);

            phase += pace * dt * 3.1f;
            figure.Walk(phase, Mathf.Clamp01(pace / 4f));
            if (!Aiming) return;
            float up = Mathf.Atan2(player.position.y + 0.9f - (me.y + 1.38f), Mathf.Max(1f, distance)) * Mathf.Rad2Deg;
            figure.ArmR.localRotation = Quaternion.Euler(-90f - up - (flash > 0f ? 8f : 0f), -6f, 0f);
            figure.ArmL.localRotation = Quaternion.Euler(-88f - up, 26f, 0f);
            figure.Head.localRotation = Quaternion.Euler(4f, 0f, 0f);
            Shoot(dt, distance, player, fast);
        }

        private void Shoot(float dt, float distance, Transform player, float fast)
        {
            shotIn -= dt;
            if (shotIn > 0f || !force.MayShoot || distance > 48f) return;
            Vector3 from = Muzzle, at = player.position + Vector3.up * 0.8f;
            bool open = !UnityEngine.Physics.Linecast(from, at, out RaycastHit wall, 1, QueryTriggerInteraction.Ignore) || wall.rigidbody != null;
            if (!open) { shotIn = 0.6f; return; }
            if (swat) { burst = burst > 0 ? burst - 1 : 3; shotIn = burst > 0 ? 0.11f : Random.Range(0.9f, 1.5f); }
            else shotIn = Random.Range(0.65f, 1.25f);
            shotIn /= force.Fierce;
            flash = 0.06f;
            float chance = Mathf.Clamp01(0.75f - distance / 70f) * Mathf.Lerp(1f, 0.35f, fast / 35f);
            force.Shot(from, chance, swat ? 0.55f : 1f);
        }

        /// <summary>A bullet from the player: over they go, helmet and all.</summary>
        public void Shot(Vector3 push)
        {
            if (Down || boarding) return;
            Down = true;
            figure.transform.SetParent(force.transform, true);
            figure.GoLimp(push + Vector3.up * 2f, Vector3.Cross(Vector3.up, push.normalized) * 4f);
            Destroy(figure.gameObject, 11f);
            Finished = true;
            force.Flattened(this, push.magnitude, true);
        }

        /// <summary>The car touched them: slowly it only pushes, fast it sends them flying.</summary>
        private bool HitByCar(Vector3 velocity)
        {
            Transform player = force.Car.transform;
            Vector3 local = player.InverseTransformPoint(transform.position + Vector3.up * 0.6f), half = force.Car.Spec.Half;
            if (Mathf.Abs(local.x) > half.x + 0.32f || Mathf.Abs(local.z) > half.z + 0.35f || local.y < -1f || local.y > half.y * 2f + 0.8f) return false;
            float speed = velocity.magnitude;
            if (speed < 4.5f) return false; // Feet.Steer moves them aside
            Down = true;
            Vector3 way = velocity / speed, side = player.right * (local.x / half.x * speed * 0.22f);
            figure.transform.SetParent(force.transform, true);
            figure.GoLimp(velocity * Random.Range(0.95f, 1.2f) + side + Vector3.up * Mathf.Min(14f, 2.2f + speed * 0.3f), Vector3.Cross(Vector3.up, way) * Mathf.Min(12f, speed * 0.4f) + Vector3.up * Random.Range(-4f, 4f));
            figure.PassThrough(force.Car.gameObject);
            Destroy(figure.gameObject, 11f);
            Finished = true;
            force.Flattened(this, speed);
            return true;
        }
    }
}
