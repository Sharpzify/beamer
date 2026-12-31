using System.Collections.Generic;
using Beamer.Effects;
using Beamer.World;
using UnityEngine;

namespace Beamer.Game
{
    /// <summary>
    /// One police car or SWAT van. It cruises, hunts along the roads, rams, boxes the player in, stops to let officers out,
    /// or stands across the road as part of a block. It follows the ground by itself, so it drives anywhere.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // only scratch space and constants
    public sealed class PoliceCar : MonoBehaviour
    {
        public enum Duty { Patrol, Chase, Block }

        private static readonly RaycastHit[] hits = new RaycastHit[12];
        private static readonly float[] Feelers = { 0f, 9f, -9f, 18f, -18f, 34f, -34f, 58f, -58f };

        private Police force;
        private Rigidbody body;
        private BoxCollider box;
        private MeshFilter filter;
        private Mesh dented;
        private Vector3[] clean, current;
        private PhysicsMaterial rolling, sliding;
        private readonly List<Vector3> path = new List<Vector3>();
        private float speed, yawRate, think, knocked, stuck, backing, smoke, deployWait, away;
        private float detour, heading, lost, patience;
        private Vector3 goal;
        private int stuckTimes, step, tip;
        private bool direct;

        public Duty Now { get; private set; }
        public int Role { get; set; }
        /// <summary>Spreads the thinking of several cars over the frames.</summary>
        public int Number { get; private set; }
        public bool Swat { get; private set; }
        public bool Wrecked { get; private set; }
        public float WreckedFor { get; private set; }
        /// <summary>There is nothing between this car and the player.</summary>
        public bool Open { get; set; }
        /// <summary>The crew really has the player in view: open, close enough, and in front of them.</summary>
        public bool Sees { get; set; }
        /// <summary>Keeps getting stuck and will not get anywhere any more.</summary>
        public bool Hopeless => stuckTimes > 5;
        public float Distance { get; private set; }
        public Rigidbody Body => body;
        public Mesh Shape => Swat ? PoliceModels.Van : PoliceModels.Car;
        public DoorWay Door(float side, int row) => DoorWay.Of(transform, Swat ? "C_Van" : "C_Sedan", side, Swat ? Swatch.Black : Swatch.White, row);
        public Vector3 Goal => goal;
        public Vector3 Lamp => Swat ? PoliceModels.VanLamp : PoliceModels.CarLamp;
        public readonly List<PoliceOfficer> Crew = new List<PoliceOfficer>();
        /// <summary>Officers are out of the car or on their way back.</summary>
        public bool Waiting => Crew.Count > 0 || Deserted;
        /// <summary>How many officers came in this car and are still fit. Nobody new appears in it.</summary>
        public int Men { get; set; }
        /// <summary>Its whole crew is down: it stands there with the doors shut until it is towed, or stolen.</summary>
        public bool Deserted => Men <= 0;
        public float DesertedFor { get; private set; }

        public static PoliceCar Create(Police owner, bool swat, Vector3 position, Quaternion turn, Duty duty)
        {
            GameObject go = new GameObject(swat ? "SWAT Van" : "Police Car");
            go.transform.SetParent(owner.transform, false);
            go.transform.SetPositionAndRotation(position, turn);
            PoliceCar car = go.AddComponent<PoliceCar>();
            car.force = owner;
            car.Number = owner.Cars.Count;
            car.Swat = swat;
            car.Men = swat ? 4 : 2;
            car.Now = duty;
            car.filter = go.AddComponent<MeshFilter>();
            car.filter.sharedMesh = swat ? PoliceModels.Van : PoliceModels.Car;
            go.AddComponent<MeshRenderer>().sharedMaterial = CityKit.Palette;
            car.rolling = new PhysicsMaterial("Rolling") { dynamicFriction = 0f, staticFriction = 0f, frictionCombine = PhysicsMaterialCombine.Minimum };
            car.sliding = new PhysicsMaterial("Sliding") { dynamicFriction = 0.45f, staticFriction = 0.5f };
            Bounds b = CityKit.Get(swat ? "C_Van" : "C_Sedan").bounds;
            car.box = go.AddComponent<BoxCollider>();
            car.box.center = b.center + Vector3.up * 0.18f;
            car.box.size = new Vector3(b.size.x - 0.1f, b.size.y - 0.36f, b.size.z);
            car.box.sharedMaterial = car.rolling;
            car.body = go.AddComponent<Rigidbody>();
            car.body.mass = swat ? 2600f : 1450f;
            car.body.interpolation = RigidbodyInterpolation.Interpolate;
            car.body.centerOfMass = new Vector3(0f, 0.45f, 0f);
            car.body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            car.heading = turn.eulerAngles.y;
            car.speed = duty == Duty.Block ? 0f : 9f;
            car.think = Random.Range(0f, 0.4f);
            car.goal = position + turn * Vector3.forward * 60f;
            return car;
        }

        private void OnDestroy()
        {
            if (dented != null) Destroy(dented);
            Destroy(rolling);
            Destroy(sliding);
        }

        public void Order(Duty duty)
        {
            if (Now == duty) return;
            Now = duty;
            path.Clear();
            think = 0f;
            step = 0;
            patience = 0f;
            goal = force.RoadNear(body.position + transform.forward * 60f, transform.forward);
        }

        // ---- driving ----

        private void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            Vector3 toPlayer = force.Car.Place - body.position;
            Distance = toPlayer.magnitude;
            if (Wrecked)
            {
                WreckedFor += dt;
                smoke -= dt;
                if (smoke <= 0f && WreckedFor < 9f && Distance < 90f)
                {
                    smoke = 0.12f;
                    Fx.Smoke(transform.TransformPoint(0f, 0.9f, 1.5f), Vector3.up * 1.6f, 0.9f, new Color(0.2f, 0.2f, 0.22f, 0.5f));
                }
                return;
            }
            if (knocked > 0f)
            {
                knocked -= dt;
                if (knocked > 0f) return;
                if (transform.up.y < 0.6f) { Wreck(Vector3.zero); return; }
                box.sharedMaterial = rolling;
                speed = Mathf.Max(0f, Vector3.Dot(body.linearVelocity, transform.forward));
                yawRate = 0f;
                heading = transform.eulerAngles.y;
            }

            if (Deserted) DesertedFor += dt;
            think -= dt;
            direct = false;
            float wanted = 0f;
            Vector3 aim = body.position + transform.forward * 10f;
            if (Deserted) wanted = 0f;
            else if (Now == Duty.Patrol) { if (!Waiting) aim = Cruise(out wanted); } // otherwise the crew is on its way back
            else if (Now == Duty.Chase) aim = Hunt(toPlayer, dt, out wanted);

            if (Now != Duty.Block && !Waiting)
            {
                if (((force.Beat + Number) & 1) == 0) Feel(aim);
                if (detour != 0f) aim = body.position + Quaternion.Euler(0f, detour, 0f) * Flat(aim - body.position).normalized * 14f;
                bool hurry = Now == Duty.Chase && wanted > 4f;
                wanted = Mathf.Min(wanted, careful);
                // Never faster than the bend to the target allows. Too fast, and a car keeps circling around it.
                Vector3 to = Flat(aim - body.position);
                float angle = Vector3.Angle(Quaternion.Euler(0f, heading, 0f) * Vector3.forward, to);
                float bend = Mathf.Max(4.5f, Mathf.Sqrt(14.5f * to.magnitude / (2f * Mathf.Max(0.05f, Mathf.Sin(Mathf.Min(angle, 90f) * Mathf.Deg2Rad)))) * 0.85f);
                Vector3 going = Flat(force.Car.Motion);
                if (direct && going.sqrMagnitude > 49f && Vector3.Angle(going, transform.forward) < 60f) bend = Mathf.Max(bend, going.magnitude + 4f); // side by side with a moving car
                wanted = Mathf.Min(wanted, bend);
                // Wedged against something: back out with the wheel turned, and in the end start again from a road nearby.
                bool still = (hurry || wanted > 4f) && Flat(body.linearVelocity).sqrMagnitude < 2.2f;
                stuck = still && backing <= 0f ? stuck + dt : 0f;
                if (stuck > 0.9f) { stuckTimes++; backing = 1f + Mathf.Min(stuckTimes, 4) * 0.35f; stuck = 0f; think = 0f; }
                else if (speed > 9f) stuckTimes = 0;
            }
            Drive(aim, wanted, dt);
        }

        private static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        private void Drive(Vector3 aim, float wanted, float dt)
        {
            float push = (Now == Duty.Patrol ? 4f : Swat ? 8f : 11f) * (1f - speed / 70f);
            if (backing > 0f)
            {
                backing -= dt;
                speed = Mathf.MoveTowards(speed, -6f, 14f * dt);
            }
            else speed = Mathf.MoveTowards(speed, wanted, (wanted < speed ? (wanted >= careful ? 19f : 13f) : push) * dt);
            float turn = Vector3.SignedAngle(Quaternion.Euler(0f, heading, 0f) * Vector3.forward, Flat(aim - body.position), Vector3.up);
            float most = Mathf.Min(125f, 14.5f / Mathf.Max(4f, Mathf.Abs(speed)) * Mathf.Rad2Deg);
            float wish = Mathf.Clamp(turn * 3f, -most, most) * Mathf.Clamp01(Mathf.Abs(speed) / 4f); // backwards the nose swings the right way too
            yawRate = Mathf.MoveTowards(yawRate, wish, 300f * dt);

            Vector3 velocity = body.linearVelocity;
            Vector3 ahead;
            heading += yawRate * dt;
            Quaternion facing = Quaternion.Euler(0f, heading, 0f);
            ahead = facing * Vector3.forward;
            // Three points under the car give the height and the slope.
            float front = Ground(body.position + facing * new Vector3(0f, 0f, 2f)), back = Ground(body.position + facing * new Vector3(0f, 0f, -2f)), right = Ground(body.position + facing * new Vector3(0.8f, 0f, 0f));
            float middle = (front + back) * 0.5f, gap = body.position.y - middle;
            if (gap > 0.7f)
            {
                body.useGravity = true; // over a crest or off a ramp
                body.angularVelocity = Vector3.zero;
                return;
            }
            Vector3 forward = facing * new Vector3(0f, 0f, 4f) + Vector3.up * (front - back), across = facing * new Vector3(0.8f, 0f, 0f) + Vector3.up * Mathf.Clamp(right - middle, -0.4f, 0.4f);
            Quaternion lie = Quaternion.LookRotation(forward, Vector3.Cross(forward, across));
            float lean = Mathf.Clamp(yawRate * speed * 0.002f, -5f, 5f);
            body.MoveRotation(Quaternion.Slerp(body.rotation, lie * Quaternion.Euler(0f, 0f, lean), 1f - Mathf.Exp(-14f * dt)));
            body.angularVelocity = Vector3.zero;
            Vector3 travel = Vector3.Lerp(Flat(velocity), ahead * speed, 1f - Mathf.Exp(-(Mathf.Abs(speed) > 20f ? 5.5f : 9f) * dt));
            travel.y = Mathf.Clamp(-gap * 12f + (front - back) / 4f * speed, -14f, 12f);
            body.linearVelocity = travel;
        }

        /// <summary>The height of whatever a wheel would stand on here.</summary>
        public static float Ground(Vector3 at)
        {
            int count = UnityEngine.Physics.RaycastNonAlloc(new Vector3(at.x, at.y + 1.6f, at.z), Vector3.down, hits, 7f, 1, QueryTriggerInteraction.Ignore);
            float best = float.MinValue;
            for (int i = 0; i < count; i++) if (hits[i].rigidbody == null && hits[i].point.y > best) best = hits[i].point.y;
            if (best > float.MinValue) return best;
            return WorldMap.FromHome(at.x, at.z) < WorldMap.HomeHalf ? 0f : WorldMap.Surface(at.x, at.z);
        }

        /// <summary>Reaches out in a few directions and picks the one with room, close to where it wants to go.</summary>
        private void Feel(Vector3 aim)
        {
            Vector3 way = Flat(aim - body.position).normalized;
            if (way == Vector3.zero) way = transform.forward;
            float reach = 7f + Mathf.Abs(speed) * 1.1f, best = float.MinValue;
            float chosen = 0f, room = reach;
            SeeTraffic();
            foreach (float angle in Feelers)
            {
                Vector3 there = Quaternion.Euler(0f, angle, 0f) * way;
                float clear = Mathf.Min(Clear(there, reach), ClearOfTraffic(there, reach));
                float worth = Mathf.Min(clear, reach) - Mathf.Abs(angle) * reach * 0.0085f - Mathf.Abs(Mathf.DeltaAngle(angle, detour)) * 0.01f;
                if (worth > best) { best = worth; chosen = angle; room = clear; }
                if (angle == 0f && clear >= reach) break; // nothing in the way
            }
            detour = chosen;
            careful = room < 0.6f ? 0f : Mathf.Max(2.5f, Mathf.Sqrt(2f * 10f * (room - 0.6f))); // from a standstill it backs out
            if (room >= reach) careful = 99f;
            // It takes a moment to turn away, so what counts is also what the nose still points at.
            Vector3 nose = Quaternion.Euler(0f, heading + yawRate * 0.25f, 0f) * Vector3.forward;
            float straight = ClearOfTraffic(nose, reach);
            if (speed > 0f && straight < reach) careful = Mathf.Min(careful, straight < 0.4f ? 1.5f : Mathf.Max(2.6f, Mathf.Sqrt(2f * 13f * Mathf.Max(0f, straight - 0.6f))));
        }

        private float careful = 99f;

        /// <summary>
        /// How far this car could drive in a direction before it meets one of the others, given where they are going.
        /// </summary>
        private float ClearOfTraffic(Vector3 way, float reach)
        {
            float mine = Mathf.Max(6f, Mathf.Abs(speed)), clear = reach;
            Vector3 going = way * mine;
            foreach (Rigidbody other in near)
            {
                if (other == null) continue;
                Vector3 to = Flat(other.worldCenterOfMass - body.worldCenterOfMass), closing = going - Flat(other.linearVelocity);
                float fast = closing.sqrMagnitude;
                if (fast < 1f || Vector3.Dot(to, way) < -1f) continue;
                float when = Vector3.Dot(to, closing) / fast;
                if (when < 0f || when > 2.6f) continue;
                // A car standing across the way needs more room than one that points along it.
                float across = Mathf.Abs(Vector3.Dot(Vector3.Cross(Vector3.up, way), Flat(other.transform.forward)));
                float miss = (to - closing * when).magnitude, room = (Swat ? 3.05f : 2.85f) + across * 1.2f;
                if (miss >= room) continue;
                clear = Mathf.Min(clear, Mathf.Max(0f, mine * when - 3.6f - (room - miss)));
            }
            return clear;
        }

        private static readonly Collider[] around = new Collider[40];
        private readonly List<Rigidbody> near = new List<Rigidbody>();

        /// <summary>Remembers the cars close by; the player is left out while the chase is on.</summary>
        private void SeeTraffic()
        {
            near.Clear();
            float far = 14f + Mathf.Abs(speed) * 1.3f;
            int count = UnityEngine.Physics.OverlapSphereNonAlloc(body.position + transform.forward * far * 0.6f, far, around, 1, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Rigidbody other = around[i].attachedRigidbody;
                if (other == null || other == body || other.mass < 400f || near.Contains(other)) continue;
                if (Now == Duty.Chase && !force.Car.OnFoot && other == force.Car.Body) continue;
                near.Add(other);
            }
        }

        private float Clear(Vector3 way, float reach)
        {
            float half = Swat ? 1.05f : 0.95f;
            int count = UnityEngine.Physics.SphereCastNonAlloc(body.position + Vector3.up * (half + 0.35f), half, way, hits, reach, 1, QueryTriggerInteraction.Ignore);
            float clear = CityWall.Between(body.position, body.position + way * reach) ? 2f : reach;
            for (int i = 0; i < count; i++)
            {
                Rigidbody other = hits[i].rigidbody;
                if (other == body || hits[i].distance <= 0f && other == null) continue;
                if (other == null) { if (hits[i].normal.y > 0.55f) continue; }
                else
                {
                    if (Now == Duty.Chase && !force.Car.OnFoot && other == force.Car.Body || other.mass < 400f) continue;
                    // Somebody driving the same way is not a wall.
                    float along = Vector3.Dot(other.linearVelocity, way);
                    clear = Mathf.Min(clear, Mathf.Max(0f, hits[i].distance - 1.5f) + Mathf.Max(0f, along) * 0.9f);
                    continue;
                }
                clear = Mathf.Min(clear, hits[i].distance);
            }
            return clear;
        }

        /// <summary>No trouble: along the right-hand lane to some corner of town.</summary>
        private Vector3 Cruise(out float wanted)
        {
            wanted = 11f;
            if (think <= 0f)
            {
                think = 1.5f;
                if (Flat(goal - body.position).sqrMagnitude < 25f * 25f || (patience -= 1.5f) <= 0f) { goal = force.SomewhereAround(body.position + transform.forward * 60f, transform.forward); patience = 40f; }
                path.Clear();
                RoadGraph.Path(body.position, goal, path);
            }
            Vector3 aim = Along(path, 9f + speed * 0.3f, out Vector3 way), far = Along(path, 22f, out Vector3 next);
            if (Vector3.Angle(way, next) > 25f) wanted = 6f;
            return aim + Vector3.Cross(Vector3.up, way) * CityBuilder.LaneOffset;
        }

        private Vector3 Hunt(Vector3 toPlayer, float dt, out float wanted)
        {
            Beamer.Vehicle.CubeCarController target = force.Car;
            Vector3 velocity = Flat(target.Motion), forward = velocity.sqrMagnitude > 16f ? velocity.normalized : Flat(target.Me.forward).normalized;
            bool onFoot = target.OnFoot;
            Vector3 right = Vector3.Cross(Vector3.up, forward), place = target.Place;
            float pace = velocity.magnitude, distance = Flat(toPlayer).magnitude;
            float top = force.TopSpeed * (Swat ? 0.9f : 1f);

            if (Waiting)
            {
                // The officers do the talking. When the player runs for it they get back in.
                wanted = 0f;
                away = distance > (onFoot ? 50f : 24f) || pace > 9f ? away + dt : 0f;
                lost = force.Spotted ? 0f : lost + dt;
                bool recall = away > 0.7f && force.Spotted || lost > (force.LastOnFoot ? 16f : 2.5f) || force.Stars == 0; // after somebody on foot they search the place first
                foreach (PoliceOfficer officer in Crew) officer.Recalled = recall;
                return body.position + transform.forward * 8f;
            }
            away = lost = 0f;

            if (force.Spotted && Open && (onFoot || pace < 4f) && distance < (onFoot ? 17f : 15f))
            {
                // Got them: stop a few metres off, doors open.
                wanted = distance > 9.5f ? 5f : 0f;
                deployWait = Mathf.Abs(speed) < 1f ? deployWait + dt : 0f;
                if (deployWait > 0.35f) { deployWait = 0f; force.Deploy(this); }
                return place;
            }
            if (onFoot && force.Spotted && Open && distance < 60f)
            {
                // Somebody on foot is not rammed: drive up close, and the crew does the rest.
                think = 0f;
                direct = true;
                deployWait = 0f;
                step = 0;
                wanted = Mathf.Clamp((distance - 11f) * 0.7f, 4f, 22f);
                return place + right * ((Role % 2 == 0 ? 1f : -1f) * 4f);
            }
            if (force.Spotted && Open && distance < 60f)
            {
                think = 0f;
                direct = true;
                deployWait = 0f;
                step = 0;
                float ahead = Vector3.Dot(body.position - place, forward), beside = Vector3.Dot(body.position - place, right);
                bool soft = force.Stars < 2; // one star: they bump, two and more: they mean it
                switch (soft ? Role % 2 : Role % 4)
                {
                    case 1:
                    case 2:
                    {
                        // Draw level on one side, then lean in.
                        float side = Role % 4 == 1 ? 1f : -1f;
                        bool level = Mathf.Abs(ahead) < 3.5f && Mathf.Abs(beside) < 5f;
                        wanted = Mathf.Min(top, pace + (distance > 20f ? 13f : level ? 2f : 6f));
                        return level ? place + forward * (soft ? 7f : 5f) - right * ((beside > 0f ? 1f : -1f) * (soft ? 0.8f : 2f)) : place + forward * 4f + right * (side * 3.2f);
                    }
                    case 3:
                        // Overtake and slow down in front.
                        if (ahead > 9f && Mathf.Abs(beside) < 7f) { wanted = Mathf.Max(0f, pace * 0.72f - 1f); return place + forward * (ahead + 14f); }
                        wanted = Mathf.Min(top, pace + 15f);
                        return place + forward * 20f + right * (Mathf.Abs(beside) < 3.4f && ahead < 4f ? (beside >= 0f ? 4.5f : -4.5f) : 0f);
                    default:
                        // Straight into the back.
                        wanted = Mathf.Min(top, pace + (distance > 25f ? 14f : distance > 9f ? 9f : soft ? 4f : 7f));
                        return place + velocity * Mathf.Min(0.45f, distance / 45f);
                }
            }

            // A colleague has them in view and says where on the radio. Otherwise to where they were last seen, then the way
            // they were heading, then through the streets around there. Nobody knows more than somebody saw.
            Vector3 lead = place + velocity * Mathf.Clamp(distance / 40f, 0f, 2.2f);
            if (force.Spotted) { step = 0; patience = 0f; }
            else
            {
                patience -= dt;
                if (tip != force.Lead) { tip = force.Lead; step = 0; }
                bool there = step > 0 && Flat(goal - body.position).sqrMagnitude < 16f * 16f;
                if (step == 0 || there || patience <= 0f)
                {
                    // Every second car goes straight to where they are probably heading.
                    if (step == 0) step = Role % 2;
                    goal = step == 0 ? Reachable(force.LastSeen, transform.forward) : step == 1 ? force.Guess : force.SearchSpot(body.position, transform.forward);
                    step++;
                    patience = step <= 2 ? 16f : 13f;
                    think = 0f;
                }
                lead = goal;
            }
            if (!force.Spotted && force.LastOnFoot && searched != force.Sightings && Flat(force.LastSeen - body.position).sqrMagnitude < 24f * 24f)
            {
                // They ran off somewhere here: everybody out, once.
                wanted = 0f;
                deployWait = Mathf.Abs(speed) < 1f ? deployWait + dt : 0f;
                if (deployWait > 0.5f) { deployWait = 0f; searched = force.Sightings; force.Deploy(this); }
                return body.position + transform.forward * 8f;
            }
            bool searching = !force.Spotted && step > 2;
            if (force.Spotted)
            {
                // Between the houses, behind a fence or up on a roof: park on the closest street and go in on foot.
                if (think <= 0f || path.Count == 0) street = goal = Reachable(lead, velocity);
                lead = street;
                if (WorldMap.FromHome(place.x, place.z) < CityBuilder.HalfCity + 8f && Flat(street - body.position).magnitude < 15f + Role * 7f && pace < 8f)
                {
                    wanted = 0f;
                    deployWait = Mathf.Abs(speed) < 1f && distance < 42f ? deployWait + dt : 0f;
                    if (deployWait > 0.8f) { deployWait = 0f; force.Deploy(this); }
                    return body.position + transform.forward * 8f;
                }
            }
            if (think <= 0f || path.Count == 0)
            {
                think = distance > 90f ? 1.1f : 0.6f;
                path.Clear();
                // Out in the country and off the road: straight across, not back to the road first.
                if (WorldMap.FromHome(lead.x, lead.z) > WorldMap.HomeHalf && WorldMap.RoadGap(lead.x, lead.z) > 6f && Flat(lead - body.position).sqrMagnitude < 110f * 110f)
                {
                    path.Add(Flat(body.position));
                    path.Add(Flat(lead));
                }
                else RoadGraph.Path(body.position, lead, path);
            }
            wanted = force.Spotted ? Mathf.Min(top, pace + (distance > 60f ? 20f : 14f)) : searching ? 19f : Mathf.Min(top, 32f);
            wanted = Mathf.Max(wanted, 16f);
            Vector3 aim = Along(path, 7f + speed * 0.42f, out Vector3 way), far = Along(path, 14f + speed * 1.15f, out Vector3 next);
            float bend = Vector3.Angle(aim - body.position, far - aim);
            if (bend > 25f) wanted = Mathf.Min(wanted, Mathf.Lerp(20f, 11f, (bend - 25f) / 65f));
            return aim;
        }

        private Vector3 street;
        private int searched = -1;

        /// <summary>In town a car stays on the streets; out in the country it can drive nearly anywhere.</summary>
        private Vector3 Reachable(Vector3 at, Vector3 way) => WorldMap.FromHome(at.x, at.z) < CityBuilder.HalfCity + 8f ? force.RoadNear(at, way) : at;

        private Vector3 Along(List<Vector3> route, float distance, out Vector3 way)
        {
            Vector3 at = Flat(body.position);
            way = Flat(transform.forward);
            // Corners that are behind the car or right under it are done.
            while (route.Count > 2 && (Vector3.Dot(Flat(route[1] - at), Flat(route[1] - route[0])) <= 0f || Flat(route[1] - at).sqrMagnitude < 36f)) route.RemoveAt(0);
            for (int i = 1; i < route.Count; i++)
            {
                Vector3 step = Flat(route[i] - at);
                float length = step.magnitude;
                if (length > 0.01f) way = step / length;
                if (length >= distance) return at + step * (distance / length);
                distance -= length;
                at = Flat(route[i]);
            }
            return at;
        }

        // ---- being hit ----

        private void OnCollisionEnter(Collision collision)
        {
            if (Wrecked) return;
            float change = collision.impulse.magnitude / body.mass;
            bool player = collision.rigidbody != null && collision.rigidbody == force.Car.Body;
            if (player) force.Rammed(this, change, collision);
            if (change > 2.5f) Dent(collision, change);
            if (change > (player ? 8.5f : 17f)) { Wreck(player ? force.Car.Body.linearVelocity : Vector3.zero); return; }
            if (change < 4f || Now == Duty.Block && change < 5f) return;
            knocked = Mathf.Clamp(0.4f + change * 0.07f, 0.6f, 1.2f);
            body.useGravity = true;
            box.sharedMaterial = sliding;
        }

        private float holes;

        /// <summary>A bullet hit it.</summary>
        public void Shot(Vector3 at, float power)
        {
            Fx.Sparks(at, Vector3.up * 2f, 5);
            holes += power * 0.6f;
            if (holes >= 1f) Wreck(Vector3.zero);
        }

        public void Wreck(Vector3 hit)
        {
            if (Wrecked) return;
            Wrecked = true;
            Sees = Open = false;
            body.useGravity = true;
            box.sharedMaterial = sliding;
            foreach (PoliceOfficer officer in Crew) officer.Recalled = false;
            if (hit != Vector3.zero)
            {
                body.AddForce(Flat(hit) * 0.25f + Vector3.up * Mathf.Min(4.5f, hit.magnitude * 0.14f), ForceMode.VelocityChange);
                body.AddTorque(Vector3.Cross(Vector3.up, Flat(hit).normalized) * Random.Range(1f, 3f) + Vector3.up * Random.Range(-2.5f, 2.5f), ForceMode.VelocityChange);
            }
            Fx.Sparks(transform.position + Vector3.up, Vector3.up * 3f, 24);
            force.Lost(this, hit != Vector3.zero);
        }

        private void Dent(Collision collision, float change)
        {
            if (clean == null)
            {
                clean = filter.sharedMesh.vertices;
                current = filter.sharedMesh.vertices;
                dented = Instantiate(filter.sharedMesh);
                filter.sharedMesh = dented;
            }
            ContactPoint contact = collision.GetContact(0);
            Vector3 point = transform.InverseTransformPoint(contact.point), push = transform.InverseTransformDirection(contact.normal);
            if (Vector3.Dot(push, new Vector3(0f, 0.6f, 0f) - point) < 0f) push = -push;
            if (!Beamer.Vehicle.MeshDeformer.Dent(clean, current, Matrix4x4.identity, point, push, Mathf.Min(change * 0.05f, 0.5f), 0.9f + change * 0.04f, 0.6f)) return;
            dented.vertices = current;
            dented.RecalculateNormals();
        }
    }
}
