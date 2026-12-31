using UnityEngine;

namespace Beamer.World
{
    /// <summary>What everybody on foot needs: a way around cars that stand there, and to notice one that is about to hit them.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // only scratch space and constants
    public static class Feet
    {
        /// <summary>How far from the bodywork people keep, measured from the middle of the body.</summary>
        private const float Room = 0.4f;
        private static readonly Collider[] near = new Collider[32];

        private static bool Vehicle(Collider found, out BoxCollider box, out Rigidbody body)
        {
            box = found as BoxCollider;
            body = found.attachedRigidbody;
            return box != null && body != null && body.mass >= 400f && box.size.z > 1.7f;
        }

        /// <summary>
        /// Moves <paramref name="me"/> out of any car it stands in, and returns where to walk next to get to the goal:
        /// the goal itself, or the corner of the car that is in between.
        /// </summary>
        public static Vector3 Steer(ref Vector3 me, Vector3 goal, float dt, float room = Room)
        {
            Vector3 via = goal;
            float closest = float.MaxValue;
            int count = UnityEngine.Physics.OverlapSphereNonAlloc(me + Vector3.up * 0.8f, 4.5f, near, 1, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (!Vehicle(near[i], out BoxCollider box, out _) || box.transform.up.y < 0.5f) continue;
                Transform car = box.transform;
                Vector3 local = car.InverseTransformPoint(me) - box.center, to = car.InverseTransformPoint(goal) - box.center;
                float x = box.size.x * 0.5f + room, z = box.size.z * 0.5f + room;
                if (Mathf.Abs(local.y) > box.size.y * 0.5f + 1.6f) continue;
                float dx = x - Mathf.Abs(local.x), dz = z - Mathf.Abs(local.z);
                if (dx > 0f && dz > 0f)
                {
                    Vector3 push = dx < dz ? new Vector3(local.x >= 0f ? dx : -dx, 0f, 0f) : new Vector3(0f, 0f, local.z >= 0f ? dz : -dz);
                    push = Vector3.ClampMagnitude(push, 7f * dt);
                    local += push;
                    push = car.TransformDirection(push);
                    push.y = 0f;
                    me += push;
                }
                Vector2 a = new Vector2(local.x, local.z), b = new Vector2(to.x, to.z);
                if (!Crosses(a, b, x - 0.05f, z - 0.05f)) continue;
                float away = Mathf.Max(-dx, -dz);
                if (away >= closest) continue;
                closest = away;
                float best = float.MaxValue;
                for (int c = 0; c < 4; c++)
                {
                    Vector2 corner = new Vector2((c & 1) == 0 ? -x - 0.15f : x + 0.15f, (c & 2) == 0 ? -z - 0.15f : z + 0.15f);
                    if (Crosses(a, corner, x - 0.05f, z - 0.05f)) continue;
                    float cost = (corner - a).magnitude + (b - corner).magnitude + (Crosses(corner, b, x - 0.05f, z - 0.05f) ? 2f * x : 0f);
                    if (cost >= best) continue;
                    best = cost;
                    via = car.TransformPoint(box.center + new Vector3(corner.x, 0f, corner.y));
                    via.y = me.y;
                }
            }
            return via;
        }

        /// <summary>Whether the straight line between two points goes through a rectangle around the origin.</summary>
        private static bool Crosses(Vector2 a, Vector2 b, float x, float z)
        {
            float from = 0f, to = 1f;
            Vector2 way = b - a;
            for (int axis = 0; axis < 2; axis++)
            {
                float half = axis == 0 ? x : z;
                if (Mathf.Abs(way[axis]) < 0.0001f) { if (Mathf.Abs(a[axis]) >= half) return false; continue; }
                float t0 = (-half - a[axis]) / way[axis], t1 = (half - a[axis]) / way[axis];
                from = Mathf.Max(from, Mathf.Min(t0, t1));
                to = Mathf.Min(to, Mathf.Max(t0, t1));
            }
            return to - from > 0.001f;
        }

        /// <summary>A car that is fast enough to knock somebody over is about to touch them.</summary>
        public static bool Hit(Vector3 me, float dt, out Rigidbody by)
        {
            int count = UnityEngine.Physics.OverlapSphereNonAlloc(me + Vector3.up * 0.8f, 4.5f, near, 1, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (!Vehicle(near[i], out BoxCollider box, out by)) continue;
                Vector3 velocity = by.linearVelocity;
                if (velocity.sqrMagnitude < 4.5f * 4.5f) continue;
                Vector3 local = box.transform.InverseTransformPoint(me + Vector3.up * 0.8f - velocity * (dt + 0.02f)) - box.center;
                if (Mathf.Abs(local.x) < box.size.x * 0.5f + 0.32f && Mathf.Abs(local.z) < box.size.z * 0.5f + 0.32f && Mathf.Abs(local.y) < box.size.y * 0.5f + 0.7f) return true;
            }
            by = null;
            return false;
        }
    }

    /// <summary>A driver who was pulled out of the car: runs for it with both arms in the air.</summary>
    public sealed class Runaway : MonoBehaviour
    {
        private Figure figure;
        private Transform from;
        private float phase, pace, age, height, groundIn, shout;
        private Vector3 way;
        private bool down;

        public static Runaway Create(Transform thief, Vector3 position, Quaternion turn)
        {
            GameObject go = new GameObject("Driver On Foot");
            go.transform.SetPositionAndRotation(position, turn);
            Runaway one = go.AddComponent<Runaway>();
            one.from = thief;
            one.height = position.y;
            one.figure = Figure.Create(Figure.Anybody(), go.transform);
            return one;
        }

        /// <summary>Far enough away to take out the phone. Whoever listens takes the figure over.</summary>
        public System.Action<Runaway> Safe { get; set; }
        public bool Fallen => down;
        public void Remove() => Destroy(gameObject);

        private Vector3 side;
        private float first;

        /// <summary>Straight away from the car for a few steps, so nobody walks through the open door.</summary>
        public void ClearOf(Transform car, float doorSide)
        {
            side = Vector3.ProjectOnPlane(car.right * doorSide - car.forward * 0.2f, Vector3.up).normalized;
            first = 2.4f;
        }

        public Figure Figure => figure;
        /// <summary>Still being pulled out.</summary>
        public bool Held { get; set; }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f || Held || down) return;
            Vector3 me = transform.position, away = me - from.position;
            away.y = 0f;
            age += dt;
            if (away.magnitude > 60f || age > 25f) { Destroy(gameObject); return; }
            if (age > 4.2f && Safe != null) { System.Action<Runaway> call = Safe; Safe = null; call(this); return; }
            if (Feet.Hit(me, dt, out Rigidbody by))
            {
                down = true;
                Safe = null;
                Vector3 v = by.linearVelocity;
                figure.GoLimp(v + Vector3.up * Mathf.Min(9f, 2f + v.magnitude * 0.25f), Random.insideUnitSphere * 6f);
                figure.PassThrough(by.gameObject);
                Destroy(gameObject, 9f);
                return;
            }
            if (first > 0f && !down)
            {
                // Clear of the car and its open door before anything else.
                first -= dt * 4f;
                me += side * (4f * dt);
                me.y = Mathf.MoveTowards(me.y, Beamer.Game.PoliceCar.Ground(me), 5f * dt);
                transform.SetPositionAndRotation(me, Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(side), 540f * dt));
                phase += 4f * dt * 3.1f;
                figure.Walk(phase, 1f);
                if (first > 0f) return;
                way = (away.normalized + side * 0.8f).normalized;
            }
            if (way == Vector3.zero) way = away.sqrMagnitude > 0.1f ? away.normalized : transform.forward;
            Vector3 goal = Feet.Steer(ref me, me + way * 6f, dt) - me;
            goal.y = 0f;
            Vector3 step = goal.normalized;
            if (UnityEngine.Physics.Raycast(me + Vector3.up * 0.9f, step, out RaycastHit wall, 0.8f, 1, QueryTriggerInteraction.Ignore) && wall.rigidbody == null)
            {
                Vector3 along = Vector3.Cross(Vector3.up, wall.normal);
                way = Vector3.Dot(along, way) >= 0f ? along : -along;
                step = way;
            }
            pace = Mathf.MoveTowards(pace, age < 6f ? 5.4f : 3f, 12f * dt);
            me += step * (pace * dt);
            groundIn -= dt;
            if (groundIn <= 0f) { groundIn = 0.15f; height = Beamer.Game.PoliceCar.Ground(me); }
            me.y = Mathf.MoveTowards(me.y, height, 5f * dt);
            transform.SetPositionAndRotation(me, Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(step), 540f * dt));
            phase += pace * dt * 3.1f;
            figure.Walk(phase, Mathf.Clamp01(pace / 4f));
            if (age > 6f) return;
            shout = age * 13f;
            figure.ArmL.localRotation = Quaternion.Euler(-165f + Mathf.Sin(shout) * 22f, 0f, -12f);
            figure.ArmR.localRotation = Quaternion.Euler(-165f - Mathf.Sin(shout) * 22f, 0f, 12f);
        }
    }
}
