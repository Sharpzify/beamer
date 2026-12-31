using System.Collections.Generic;
using Beamer.World;
using UnityEngine;

namespace Beamer.Game
{
    /// <summary>
    /// The other driver. In a race it follows its own racing line, brakes for corners and picks a gap in the traffic;
    /// on a pizza run it hunts the player. It steers and accelerates gradually, like a car with weight.
    /// </summary>
    public sealed class Rival : MonoBehaviour
    {
        private const float Spacing = 3f, CornerRadius = 20f, SideGrip = 9.2f, BrakePower = 8f, TopSpeed = 45f;

        private Beamer.Vehicle.CubeCarController player;
        private TrafficManager traffic;
        private Rigidbody body;
        private BoxCollider box;
        private PhysicsMaterial rolling, sliding;
        private Transform model;
        private readonly List<Transform> wheels = new List<Transform>();
        private readonly List<Vector3> line = new List<Vector3>();
        private readonly List<float> limit = new List<float>();
        private readonly List<Vector3> hunt = new List<Vector3>();
        private bool chasing;
        private float speed, yawRate, offset, offsetTo, thinkTimer, knocked, stuck, lean, dive, spin, lastSpeed;
        private int index;

        public bool Driving { get; private set; }
        /// <summary>Metres driven along the race line.</summary>
        public float Progress { get; private set; }
        public float Length => (line.Count - 1) * Spacing;
        public bool Finished { get; private set; }
        public Rigidbody Body => body;

        public static Rival Create(Beamer.Vehicle.CubeCarController player, TrafficManager traffic, Color color)
        {
            GameObject go = new GameObject("Rival");
            Rival rival = go.AddComponent<Rival>();
            rival.player = player;
            rival.traffic = traffic;
            rival.model = Instantiate(Resources.Load<GameObject>("City/PlayerCoupe"), go.transform, false).transform;
            Material paint = new Material(CityKit.LoadMaterial("Paint"));
            paint.SetColor("_BaseColor", color);
            rival.paint = paint;
            foreach (Renderer part in rival.model.GetComponentsInChildren<Renderer>(true))
            {
                Material[] materials = part.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    string slot = materials[i] != null ? materials[i].name.Split('.')[0].Split(' ')[0] : "Trim";
                    materials[i] = slot == "Paint" ? paint : CityKit.LoadMaterial(slot);
                }
                part.sharedMaterials = materials;
                if (part.name.StartsWith("Car_Wheel_")) rival.wheels.Add(part.transform);
            }
            rival.rolling = new PhysicsMaterial("Rolling") { dynamicFriction = 0f, staticFriction = 0f, frictionCombine = PhysicsMaterialCombine.Minimum };
            rival.sliding = new PhysicsMaterial("Sliding") { dynamicFriction = 0.5f, staticFriction = 0.5f };
            rival.box = go.AddComponent<BoxCollider>();
            rival.box.center = new Vector3(0f, 0.68f, 0f);
            rival.box.size = new Vector3(1.76f, 0.96f, 4.3f);
            rival.body = go.AddComponent<Rigidbody>();
            rival.body.mass = 1150f;
            rival.body.interpolation = RigidbodyInterpolation.Interpolate;
            rival.body.centerOfMass = new Vector3(0f, 0.4f, 0f);
            go.SetActive(false);
            return rival;
        }

        private Material paint;

        // ---- starting ----

        /// <summary>Lines up next to the player. The corners are cut from the outside to the inside and back out.</summary>
        public void PrepareRace(Vector3 start, IReadOnlyList<Vector3> corners)
        {
            List<Vector3> rough = new List<Vector3> { start };
            for (int i = 0; i < corners.Count; i++)
            {
                Vector3 corner = corners[i], before = (corner - (i == 0 ? new Vector3(corner.x, 0f, start.z) : corners[i - 1])).normalized;
                Vector3 after = i + 1 < corners.Count ? (corners[i + 1] - corner).normalized : before;
                if (Vector3.Dot(before, after) > 0.9f) { rough.Add(corner); continue; }
                Vector3 a = corner - before * CornerRadius, b = corner + after * CornerRadius;
                for (int k = 0; k <= 10; k++)
                {
                    float t = k / 10f;
                    rough.Add(Vector3.Lerp(Vector3.Lerp(a, corner, t), Vector3.Lerp(corner, b, t), t));
                }
            }
            rough.Add(corners[corners.Count - 1] + (corners[corners.Count - 1] - corners[corners.Count - 2]).normalized * 60f);

            // Even steps, then the speed every bend allows, then braking points worked out backwards.
            line.Clear();
            limit.Clear();
            line.Add(rough[0]);
            float carry = 0f;
            for (int i = 1; i < rough.Count; i++)
            {
                float length = (rough[i] - rough[i - 1]).magnitude, at = Spacing - carry;
                for (; at <= length; at += Spacing) line.Add(Vector3.Lerp(rough[i - 1], rough[i], at / length));
                carry = length - (at - Spacing);
            }
            for (int i = 0; i < line.Count; i++)
            {
                Vector3 a = line[Mathf.Max(0, i - 2)], b = line[i], c = line[Mathf.Min(line.Count - 1, i + 2)];
                float bend = Vector3.Angle(b - a, c - b) * Mathf.Deg2Rad / (Spacing * 2f);
                limit.Add(bend < 0.002f || i < 3 ? TopSpeed : Mathf.Min(TopSpeed, Mathf.Sqrt(SideGrip / bend)));
            }
            for (int i = limit.Count - 2; i >= 0; i--) limit[i] = Mathf.Min(limit[i], Mathf.Sqrt(limit[i + 1] * limit[i + 1] + 2f * BrakePower * Spacing));
            chasing = false;
            Finished = false;
            Progress = 0f;
            index = 0;
            finishAt = Length - 60f;
            PlaceAt(start, Quaternion.LookRotation(line[3] - line[0]));
            Driving = false;
            offset = offsetTo = 0f;
        }

        private float finishAt;

        public void Go() => Driving = true;

        /// <summary>Drives off to ram the player.</summary>
        public void Hunt(Vector3 position, Quaternion rotation)
        {
            chasing = true;
            PlaceAt(position, rotation);
            speed = 12f;
            Driving = true;
        }

        public void Leave()
        {
            Driving = false;
            gameObject.SetActive(false);
        }

        private void PlaceAt(Vector3 position, Quaternion rotation)
        {
            gameObject.SetActive(true);
            position.y = 0.05f;
            transform.SetPositionAndRotation(position, rotation);
            body.position = position;
            body.rotation = rotation;
            body.constraints = RigidbodyConstraints.FreezePositionY | RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
            body.linearVelocity = body.angularVelocity = Vector3.zero;
            box.sharedMaterial = rolling;
            speed = yawRate = knocked = stuck = thinkTimer = lastSpeed = 0f;
        }

        // ---- driving ----

        private void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            if (knocked > 0f) { Tumble(dt); return; }
            if (!Driving) { body.linearVelocity = body.angularVelocity = Vector3.zero; return; }
            thinkTimer -= dt;
            float wanted;
            Vector3 aim;
            if (chasing) aim = HuntAim(out wanted); else aim = RaceAim(dt, out wanted);
            Drive(aim, wanted, dt);

            // Wedged against something: back onto its line a little further on.
            stuck = wanted > 4f && body.linearVelocity.sqrMagnitude < 2.5f ? stuck + dt : 0f;
            if (stuck > 2.5f) PutBack();
        }

        private void Drive(Vector3 aim, float wanted, float dt)
        {
            float push = 7.2f * (1f - speed / 62f);
            speed = Mathf.MoveTowards(speed, wanted, (wanted < speed ? BrakePower * 1.15f : push) * dt);
            Vector3 toAim = aim - body.position;
            toAim.y = 0f;
            float turn = Vector3.SignedAngle(transform.forward, toAim, Vector3.up);
            // The steering wheel takes time to turn and the tyres only hold so much, so it flows instead of snapping around.
            float most = Mathf.Min(105f, SideGrip * 1.35f / Mathf.Max(4f, speed) * Mathf.Rad2Deg);
            float wish = Mathf.Clamp(turn * 2.6f, -most, most) * Mathf.Clamp01(speed / 4f);
            yawRate = Mathf.MoveTowards(yawRate, wish, 210f * dt);
            body.MoveRotation(Quaternion.Euler(0f, transform.eulerAngles.y + yawRate * dt, 0f));
            body.angularVelocity = Vector3.zero;
            Vector3 travel = body.linearVelocity;
            travel.y = 0f;
            body.linearVelocity = Vector3.Lerp(travel, transform.forward * speed, 1f - Mathf.Exp(-9f * dt)); // slides out a touch in corners
        }

        private Vector3 PointAt(float progress, out Vector3 along)
        {
            float at = Mathf.Clamp(progress / Spacing, 0f, line.Count - 1.001f);
            int i = (int)at;
            along = (line[i + 1] - line[i]).normalized;
            return Vector3.Lerp(line[i], line[i + 1], at - i);
        }

        private Vector3 RaceAim(float dt, out float wanted)
        {
            Vector3 position = body.position;
            position.y = 0f;
            while (index < line.Count - 2 && Vector3.Dot(position - line[index + 1], line[index + 1] - line[index]) > 0f) index++;
            Progress = index * Spacing + Mathf.Clamp(Vector3.Dot(position - line[index], (line[index + 1] - line[index]).normalized), 0f, Spacing);
            if (Progress >= finishAt) Finished = true;

            float blocked = float.MaxValue;
            if (thinkTimer <= 0f) { thinkTimer = 0.12f; blocked = ChooseLane(); laneSpeed = blocked; }
            offset = Mathf.MoveTowards(offset, offsetTo, Mathf.Clamp(speed * 0.22f, 0.6f, 4.2f) * dt);
            wanted = Mathf.Min(limit[index] * Pace * (player.Spec.Id == "pip" ? 0.9f : 1f), laneSpeed); // a fair race for a small car
            if (Finished) wanted = 0f;
            Vector3 aim = PointAt(Progress + 5.5f + speed * 0.42f, out Vector3 along);
            return aim + Vector3.Cross(Vector3.up, along) * offset;
        }

        private float laneSpeed = float.MaxValue;

        /// <summary>A little faster when far behind and a little slower when far ahead, so it stays a race.</summary>
        public float PlayerProgress { get; set; }
        private float Pace => Mathf.Clamp(1f + (PlayerProgress - Progress) / 420f, 0.86f, 1.1f);

        private static readonly float[] Lanes = { 0f, 2.4f, -2.4f, 4.6f, -4.6f };

        /// <summary>Looks at all cars on the next stretch and moves to the lane with the most room. Returns the speed to hold if none is free.</summary>
        private float ChooseLane()
        {
            float best = float.MaxValue, slow = float.MaxValue;
            float view = 14f + speed * 1.6f;
            foreach (float lane in Lanes)
            {
                float cost = Mathf.Abs(lane) * 0.5f + Mathf.Abs(lane - offset) * 0.9f, hold = float.MaxValue;
                foreach (TrafficCar other in traffic.Cars) Consider(other.transform.position, other.Body.linearVelocity, lane, view, ref cost, ref hold);
                Consider(player.transform.position, player.Body.linearVelocity, lane, Mathf.Min(view, 20f), ref cost, ref hold);
                if (cost >= best) continue;
                best = cost;
                slow = hold;
                offsetTo = lane;
            }
            return slow;
        }

        private void Consider(Vector3 position, Vector3 velocity, float lane, float view, ref float cost, ref float hold)
        {
            Vector3 toOther = position - body.position;
            if (toOther.sqrMagnitude > view * view || Mathf.Abs(position.y) > 2f) return;
            // Where will it be when the rival gets there?
            float ahead = Vector3.Dot(toOther, transform.forward);
            if (ahead < -1f) return;
            float time = Mathf.Clamp(ahead / Mathf.Max(6f, speed), 0f, 1.3f);
            Vector3 then = position + velocity * time;
            for (float d = Mathf.Max(2f, ahead - 9f); d < ahead + 10f; d += 3f)
            {
                Vector3 point = PointAt(Progress + d, out Vector3 along) + Vector3.Cross(Vector3.up, along) * lane;
                if ((point - new Vector3(then.x, 0f, then.z)).sqrMagnitude > 2.7f * 2.7f) continue;
                cost += 60f * (1f - ahead / (view + 1f)) + 12f;
                float follow = Mathf.Max(0f, Vector3.Dot(velocity, transform.forward)) + Mathf.Max(0f, ahead - 8f) * 0.7f;
                hold = Mathf.Min(hold, Mathf.Max(3f, follow));
                return;
            }
        }

        private Vector3 HuntAim(out float wanted)
        {
            Vector3 toPlayer = player.transform.position - body.position;
            toPlayer.y = 0f;
            float distance = toPlayer.magnitude;
            wanted = Mathf.Clamp(player.Body.linearVelocity.magnitude + (distance > 30f ? 9f : 4f), 10f, 40f);
            if (distance < 26f) return player.transform.position + player.Body.linearVelocity * Mathf.Min(0.5f, distance / 40f);
            if (thinkTimer <= 0f)
            {
                thinkTimer = 0.5f;
                hunt.Clear();
                RoadGraph.Path(body.position, player.transform.position, hunt);
            }
            // Slow down for a corner on the way.
            Vector3 aim = Ahead(hunt, 7f + speed * 0.45f), far = Ahead(hunt, 14f + speed * 1.1f);
            float bend = Vector3.Angle(aim - body.position, far - aim);
            if (bend > 25f) wanted = Mathf.Min(wanted, 13f);
            return aim;
        }

        private Vector3 Ahead(List<Vector3> path, float distance)
        {
            Vector3 at = body.position;
            for (int i = 1; i < path.Count; i++)
            {
                Vector3 step = path[i] - at;
                step.y = 0f;
                if (i == 1 && Vector3.Dot(step, path[Mathf.Min(2, path.Count - 1)] - path[1]) < 0f) continue; // already past it
                float length = step.magnitude;
                if (length >= distance) return at + step * (distance / length);
                distance -= length;
                at = path[i];
            }
            return at;
        }

        // ---- being hit ----

        private void OnCollisionEnter(Collision collision)
        {
            float change = collision.impulse.magnitude / body.mass;
            if (change < 4f || !Driving) return;
            // Hard hits: it really gets thrown for a moment, then catches the car again.
            knocked = Mathf.Clamp(0.5f + change * 0.07f, 0.7f, 1.6f);
            body.constraints = RigidbodyConstraints.None;
            box.sharedMaterial = sliding;
        }

        private void Tumble(float dt)
        {
            knocked -= dt;
            if (knocked > 0f) return;
            if (transform.up.y < 0.75f || transform.position.y > 0.9f) { PutBack(); return; }
            Vector3 heading = Vector3.ProjectOnPlane(transform.forward, Vector3.up), velocity = body.linearVelocity;
            PlaceAt(transform.position, Quaternion.LookRotation(heading));
            Driving = true;
            speed = Mathf.Max(0f, Vector3.Dot(velocity, transform.forward));
            body.linearVelocity = new Vector3(velocity.x, 0f, velocity.z);
        }

        private void PutBack()
        {
            bool drove = Driving;
            if (chasing)
            {
                hunt.Clear();
                RoadGraph.Path(body.position, player.transform.position, hunt);
                Vector3 spot = hunt[Mathf.Min(1, hunt.Count - 1)], way = hunt[Mathf.Min(2, hunt.Count - 1)] - spot;
                PlaceAt(spot, way.sqrMagnitude > 0.1f ? Quaternion.LookRotation(way) : transform.rotation);
            }
            else
            {
                Vector3 spot = PointAt(Progress + 4f, out Vector3 along);
                PlaceAt(spot, Quaternion.LookRotation(along));
                offset = offsetTo = 0f;
            }
            Driving = drove;
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            // Body roll, brake dive and turning wheels.
            lean = Mathf.Lerp(lean, Mathf.Clamp(yawRate * speed * 0.0022f, -4f, 4f), 1f - Mathf.Exp(-6f * dt));
            dive = Mathf.Lerp(dive, Mathf.Clamp((lastSpeed - speed) / dt * 0.22f, -2f, 2.4f), 1f - Mathf.Exp(-5f * dt));
            lastSpeed = speed;
            model.localRotation = Quaternion.Euler(dive, 0f, lean);
            spin = Mathf.Repeat(spin + speed / 0.35f * Mathf.Rad2Deg * dt, 360f);
            foreach (Transform wheel in wheels)
            {
                bool front = transform.InverseTransformPoint(wheel.position).z > 0f;
                wheel.rotation = transform.rotation * Quaternion.Euler(0f, front ? Mathf.Clamp(yawRate * 0.35f, -28f, 28f) : 0f, 0f) * Quaternion.Euler(spin, 0f, 0f);
            }
        }

        private void OnDestroy() { if (paint != null) Destroy(paint); }
    }
}
