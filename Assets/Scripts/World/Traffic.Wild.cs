using System.Collections.Generic;
using UnityEngine;

namespace Beamer.World
{
    /// <summary>Traffic on the highways and in the far cities. It only exists around the player and is made of the same cars as in Beamer City.</summary>
    public sealed partial class TrafficManager
    {
        private const float NearRoad = 340f;
        private readonly Dictionary<int, (TrafficCar Car, float Until)> crossings = new Dictionary<int, (TrafficCar, float)>();
        private readonly List<TrafficCar> townCars = new List<TrafficCar>();
        private float planTimer;

        public struct Spot { public WildRoad Road; public int Index; }
        /// <summary>Every bit of highway and town street within reach of the player.</summary>
        public readonly List<Spot> Nearby = new List<Spot>();
        public bool Away => away;
        public int WildCount { get; private set; }
        public int WildWanted { get; private set; }

        private void Update()
        {
            planTimer -= Time.deltaTime;
            if (planTimer > 0f || Frozen || Player == null || Time.timeScale <= 0f) return;
            planTimer = 0.35f;
            Survey();
            if (WildCount >= WildWanted) return;
            // Bring in one that nobody will miss: one that is switched off, or the one furthest away in the city.
            TrafficCar pick = null;
            float best = 150f;
            foreach (TrafficCar car in Cars)
            {
                if (!car.gameObject.activeSelf) { pick = car; break; }
                if (car.Wild) continue;
                float distance = (car.transform.position - Player.Place).magnitude;
                if (distance <= best) continue;
                best = distance;
                pick = car;
            }
            if (pick == null) return;
            pick.gameObject.SetActive(true);
            pick.PlaceInWild();
        }

        private void Survey()
        {
            Vector3 p = Player.Place;
            Nearby.Clear();
            WildCount = WildWanted = 0;
            foreach (TrafficCar car in Cars) if (car.Wild && car.gameObject.activeSelf) WildCount++;
            if (WorldMap.FromHome(p.x, p.z) < CityBuilder.HalfCity + 20f) return;
            float metres = 0f;
            foreach (WildRoad road in WorldMap.Roads)
                for (int i = road.Dirt ? int.MaxValue - 9 : 2; i + 3 < road.Points.Count; i++)
                {
                    Vector3 at = road.Points[i];
                    if ((at.x - p.x) * (at.x - p.x) + (at.z - p.z) * (at.z - p.z) > NearRoad * NearRoad) continue;
                    metres += 6f;
                    Nearby.Add(new Spot { Road = road, Index = i });
                }
            WildWanted = Mathf.Min(Mathf.CeilToInt(Beamer.Core.GameSettings.TrafficCount * (racing ? 0.1f : 0.46f)), Mathf.CeilToInt(metres / 85f));
        }

        /// <summary>Away from Beamer City cars are only switched off, so that they are there again later.</summary>
        private void ThinOut()
        {
            Survey();
            for (int i = Cars.Count - 1; i >= 0 && WildCount > WildWanted; i--)
            {
                if (!Cars[i].Wild || !Cars[i].gameObject.activeSelf) continue;
                Cars[i].SwitchOff();
                WildCount--;
            }
        }

        /// <summary>One car at a time over a junction in the far cities.</summary>
        public bool TryCross(TrafficCar car, int node)
        {
            if (crossings.TryGetValue(node, out (TrafficCar Car, float Until) held) && held.Car != null && held.Car != car && !held.Car.Wrecked && held.Car.gameObject.activeSelf && Time.time < held.Until) return false;
            crossings[node] = (car, Time.time + 7f);
            return true;
        }

        public void LeaveCrossing(TrafficCar car, int node)
        {
            if (crossings.TryGetValue(node, out (TrafficCar Car, float Until) held) && held.Car == car) crossings.Remove(node);
        }

        /// <summary>The highway that starts at this junction of Beamer City, if there is one, and which way it leaves.</summary>
        public static WildRoad Gate(int x, int z, out int way)
        {
            Vector3 node = CityBuilder.Node(x, z);
            foreach (WildRoad road in WorldMap.Roads)
            {
                if (road.From >= 0 || road.Dirt) continue;
                Vector3 offset = road.Points[0] - node;
                offset.y = 0f;
                if (offset.magnitude > 12f) continue;
                for (way = 0; way < 4; way++) if (Vector3.Dot(offset.normalized, TrafficCar.Way(way)) > 0.9f) return road;
            }
            way = 0;
            return null;
        }

        /// <summary>A parked car in one of the far cities. It goes when its piece of the world goes.</summary>
        public void ParkInTown(Vector3 position, Quaternion turn, Transform parent)
        {
            townCars.RemoveAll(c => c == null);
            TrafficCar car = Create(townCars.Count, true);
            car.transform.SetParent(parent, true);
            car.Park(position, turn);
            townCars.Add(car);
            car.gameObject.SetActive(Beamer.Core.GameSettings.ParkedCars.Value == 1);
        }
    }

    public sealed partial class TrafficCar
    {
        private struct Step3 { public Vector3 P; public int Enter, Leave, Turn; } // junction that starts or ends here, or -1, and which way it goes: -1 left, 1 right

        private readonly List<Step3> lane = new List<Step3>();
        private WildRoad road, planned;
        private int heading, plannedHeading, plannedIndex;
        private float laneOffset;

        /// <summary>True while driving outside Beamer City.</summary>
        public bool Wild => road != null;

        private void LeaveWild()
        {
            foreach (Step3 step in lane) if (step.Leave >= 0) manager.LeaveCrossing(this, step.Leave);
            road = planned = null;
            lane.Clear();
            body.useGravity = true;
        }

        /// <summary>Comes back wherever the player can meet it.</summary>
        private void Respawn()
        {
            if (manager.Away && manager.WildCount > manager.WildWanted) SwitchOff();
            else if (manager.Away || road != null && manager.WildCount <= manager.WildWanted && manager.Nearby.Count > 0) PlaceInWild();
            else PlaceOnRoad(70f);
        }

        public void SwitchOff()
        {
            Clean();
            LeaveWild();
            gameObject.SetActive(false);
        }

        /// <summary>Puts the car on a highway or a street of a far city, out of sight or far enough away.</summary>
        public void PlaceInWild()
        {
            Clean();
            LeaveWild();
            Vector3 player = manager.Player.Place;
            for (int attempt = 0; attempt < 30 && manager.Nearby.Count > 0; attempt++)
            {
                TrafficManager.Spot spot = manager.Nearby[Random.Range(0, manager.Nearby.Count)];
                int way = Random.value < 0.5f ? 1 : -1;
                float offset = PickLane(spot.Road);
                Vector3 p = LanePoint(spot.Road, spot.Index, way, offset);
                float distance = (p - player).magnitude;
                if (distance < 95f || distance < (attempt < 20 ? 230f : 160f) && InView(p) || !ClearOfCars(p) || CityWall.Buried(p)) continue;
                box.sharedMaterial = rolling;
                Enter(spot.Road, spot.Index, way, offset);
                fade = 0f;
                CityKit.Fade(View, 0f);
                speed = Fast() * 0.8f;
                Place(p, Quaternion.LookRotation(spot.Road.Along(spot.Index) * way));
                return;
            }
            if (manager.Away) gameObject.SetActive(false); else PlaceOnRoad(70f);
        }

        private void Enter(WildRoad on, int index, int way, float offset)
        {
            road = planned = on;
            heading = plannedHeading = way;
            plannedIndex = index + way;
            laneOffset = offset;
            from = LanePoint(on, index, way, offset);
            runsJunction = false;
            obstacle = false;
            lane.Clear();
            path.Clear();
            junctionAhead = entered = false;
            avoid = avoidTo = avoidLeft = stuckTime = blockedTime = recycleTimer = 0f;
            KeepLane();
            body.useGravity = false; // it follows the road exactly, uphill and downhill
            PlanAhead();
        }

        private float PickLane(WildRoad on) => !on.Highway ? 3.1f + shift * 0.5f : style.Pace > 1.02f ? 2.15f + shift * 0.4f : 5.7f + shift * 0.5f;
        private float Fast() => road != null && road.Highway ? highway : cruise;

        private static Vector3 LanePoint(WildRoad on, int index, int way, float offset) => on.Points[index] + on.Right(index) * (offset * way) + Vector3.up * 0.1f;

        /// <summary>Keeps the way ahead planned: down the road, over the junction and on to the next road.</summary>
        private void PlanAhead()
        {
            const int clear = 2; // points next to a junction that belong to it
            while (lane.Count < 14 && planned != null)
            {
                int last = plannedHeading > 0 ? planned.Points.Count - 1 - clear : clear;
                if (plannedHeading > 0 ? plannedIndex < last : plannedIndex > last)
                {
                    if (CityWall.Between(planned.Points[plannedIndex - plannedHeading], planned.Points[plannedIndex]))
                    {
                        // The road is shut there: turn round in front of it.
                        int at = plannedIndex - plannedHeading, back = -plannedHeading;
                        Vector3 a = LanePoint(planned, at, plannedHeading, laneOffset), onward2 = planned.Along(at) * plannedHeading, b = LanePoint(planned, at, back, laneOffset), out2 = (a + b) * 0.5f + onward2 * 8f;
                        lane.Add(new Step3 { P = a, Enter = -1, Leave = -1 });
                        for (int i = 1; i < 6; i++) { float t = i / 5f; lane.Add(new Step3 { P = Vector3.Lerp(Vector3.Lerp(a, out2, t), Vector3.Lerp(out2, b, t), t), Enter = -1, Leave = -1 }); }
                        plannedHeading = back;
                        plannedIndex = at + back;
                        continue;
                    }
                    lane.Add(new Step3 { P = LanePoint(planned, plannedIndex, plannedHeading, laneOffset), Enter = -1, Leave = -1 });
                    plannedIndex += plannedHeading;
                    continue;
                }
                int node = plannedHeading > 0 ? planned.To : planned.From;
                Vector3 start = LanePoint(planned, last, plannedHeading, laneOffset), ahead = planned.Along(last) * plannedHeading;
                if (node < 0) { lane.Add(new Step3 { P = start, Enter = node, Leave = -1 }); planned = null; return; } // the edge of Beamer City
                WildRoad next = null;
                int seen = 0, way = 1;
                foreach (WildRoad other in WorldMap.Roads)
                    for (int d = 1; d >= -1; d -= 2)
                    {
                        if ((d > 0 ? other.From : other.To) != node || other == planned && d == -plannedHeading) continue;
                        if (CityWall.Between(planned.Points[last], other.Points[d > 0 ? clear : other.Points.Count - 1 - clear])) continue; // shut
                        if (Random.Range(0, ++seen) == 0) { next = other; way = d; }
                    }
                if (next == null) { next = planned; way = -plannedHeading; } // a dead end: turn around
                laneOffset = PickLane(next);
                int first = way > 0 ? clear : next.Points.Count - 1 - clear;
                Vector3 to = LanePoint(next, first, way, laneOffset), onward = next.Along(first) * way, corner = (start + to) * 0.5f;
                float swing = Vector3.SignedAngle(ahead, onward, Vector3.up);
                int turn = next == planned || swing < -30f ? -1 : swing > 30f ? 1 : 0;
                lane.Add(new Step3 { P = start, Enter = node, Leave = -1, Turn = turn });
                // The corner is where both lanes would meet if they went straight on.
                float cross = ahead.x * onward.z - ahead.z * onward.x;
                if (next == planned) corner = (start + to) * 0.5f + ahead * 9f;
                else if (Mathf.Abs(cross) > 0.2f)
                {
                    float t = ((to.x - start.x) * onward.z - (to.z - start.z) * onward.x) / cross;
                    if (t > 0f && t < 30f) corner = new Vector3(start.x + ahead.x * t, corner.y, start.z + ahead.z * t);
                }
                for (int i = 1; i < 5; i++)
                {
                    float t = i / 5f;
                    lane.Add(new Step3 { P = Vector3.Lerp(Vector3.Lerp(start, corner, t), Vector3.Lerp(corner, to, t), t), Enter = -1, Leave = -1, Turn = turn });
                }
                lane.Add(new Step3 { P = to, Enter = -1, Leave = node, Turn = turn });
                planned = next;
                plannedHeading = way;
                plannedIndex = first + way;
            }
        }

        private void DriveWild(float dt)
        {
            PlanAhead();
            Vector3 position = body.position;
            while (lane.Count > 1)
            {
                Vector3 next = lane[1].P - lane[0].P, done = position - lane[0].P;
                next.y = done.y = 0f;
                if (Vector3.Dot(next, done) < 0f) break;
                if (lane[0].Leave >= 0) manager.LeaveCrossing(this, lane[0].Leave);
                if (lane[0].Enter >= 0) { road = planned != null ? planned : road; heading = plannedHeading; }
                from = lane[0].P;
                lane.RemoveAt(0);
            }
            if (lane.Count <= 1 && planned == null)
            {
                Vector3 left = lane.Count == 0 ? Vector3.zero : lane[0].P - position;
                left.y = 0f;
                if (left.magnitude < 4f) { ArriveInCity(); return; }
            }
            if (lane.Count == 0) { FadeOut(); return; }

            Vector3 way = lane[0].P - position;
            if (lane.Count > 1 && way.magnitude < 3f) way = lane[1].P - position;
            way = way.normalized;
            Vector3 side = Vector3.Cross(Vector3.up, way).normalized;

            if (++tick % (farAway ? 12 : 5) == 0) obstacle = LookAhead();
            bool waiting = obstacle && speed < 0.6f && gap < 7f;
            blockedTime = waiting ? blockedTime + dt : Mathf.Max(0f, blockedTime - dt * 2f);
            if (waiting && !blockerQueued) SolveWildBlockage(way, side, dt);
            if (fadingOut) return;
            if (crazy && obstacle && avoidTo == 0f && blockerSpeed < Fast() * 0.8f && tick % 10 == 0)
                foreach (float offset in Around)
                    if (Free(position + Vector3.up * 0.3f, way, side, offset, gap + 14f + (offset < 0f ? 26f : 0f))) { avoidTo = offset; avoidLeft = gap + 18f; pushUntil = Time.time + 1f; break; }
            if (avoidTo != 0f) { avoidLeft -= speed * dt; if (avoidLeft <= 0f) avoidTo = 0f; }
            avoid = Mathf.MoveTowards(avoid, avoidTo, SwingRate * dt);
            UpdateYield(way, dt);
            Vector3 along = lane[0].P - from;
            along.y = 0f;
            Vector3 right = along.sqrMagnitude > 0.01f ? Vector3.Cross(Vector3.up, along.normalized) : side;
            ChangeHighwayLane(right, dt);
            wildTurn = 0;

            // Walk along the plan to the point to steer for, and look further on for bends and junctions.
            float aimAt = 4f + speed * 0.5f, walked = 0f, sight = 10f + speed * 1.6f, limit = Fast() * Mood() * (crazy ? 1.2f : 1f);
            Vector3 aim = lane[lane.Count - 1].P, last = position;
            bool aimed = false;
            for (int i = 0; i < lane.Count; i++)
            {
                Vector3 piece = lane[i].P - last;
                float length = piece.magnitude;
                if (!aimed && walked + length >= aimAt) { aimed = true; aim = last + piece * ((aimAt - walked) / Mathf.Max(0.01f, length)); }
                walked += length;
                if (wildTurn == 0 && walked < 42f) wildTurn = lane[i].Turn;
                if (lane[i].Enter >= 0 && !runsJunction)
                {
                    float room = walked - 1f;
                    if (room < speed * speed / 9f + 5f && !manager.TryCross(this, lane[i].Enter)) limit = Mathf.Min(limit, Mathf.Sqrt(Mathf.Max(0f, 9f * room)));
                }
                if (i + 1 < lane.Count && walked < sight)
                {
                    float bend = Vector3.Angle(lane[i].P - last, lane[i + 1].P - lane[i].P); // per 6 metres or so
                    float comfortable = Mathf.Max(style.Turn, Mathf.Sqrt(style.Grip * 6f / Mathf.Max(0.02f, bend * Mathf.Deg2Rad)));
                    limit = Mathf.Min(limit, Mathf.Sqrt(comfortable * comfortable + 2f * 4f * Mathf.Max(0f, walked - 6f)));
                }
                if (walked > sight && aimed) break;
                last = lane[i].P;
            }
            aim += right * hop + side * (avoid + (avoidTo == 0f ? yield : 0f) + Mathf.Sin(Time.time * style.Beat + style.Phase) * style.Wander);
            if (avoidTo != 0f || Mathf.Abs(avoid) > 0.6f) limit = Mathf.Min(limit, crazy ? 30f : 6f);
            if (yield > 0.3f) limit = Mathf.Min(limit, 8f);
            limit = ForSirens(KeepDistance(limit, dt));
            speed = Mathf.MoveTowards(speed, limit, (limit < speed ? style.Brake : style.Accel) * dt);

            Vector3 toTarget = aim - position;
            Steer(toTarget, dt);
            // Hold on to the height of the road between the last point and the next one.
            Vector3 rail = lane[0].P - from, gone = position - from;
            float t2 = Mathf.Clamp01((rail.x * gone.x + rail.z * gone.z) / Mathf.Max(0.01f, rail.x * rail.x + rail.z * rail.z));
            Vector3 velocity = transform.forward * speed;
            velocity.y += Mathf.Clamp((from.y + rail.y * t2 - position.y) * 6f, -4f, 4f);
            body.linearVelocity = velocity;
            body.angularVelocity = Vector3.zero;
        }

        private void SolveWildBlockage(Vector3 way, Vector3 side, float dt)
        {
            honkTimer -= dt;
            if (honkTimer <= 0f && blockedTime > 1.8f && (blockerIsPlayer || blockerStuck))
            {
                honkTimer = Random.Range(3f, 7f);
                Beamer.Effects.CarAudio.Honk((transform.position - manager.Player.Place).magnitude);
            }
            if (blockerIsPlayer && !blockerStuck) return;
            if (!blockerStuck) { if (blockedTime > 4f + style.Phase * 0.3f) { pushUntil = Time.time + 1.5f; blockedTime = 0f; } return; }
            if (blockedTime > Patience && avoidTo == 0f && reversing <= 0f && tick % 10 == 0 && !NeedsRoom(way))
            {
                Vector3 here = transform.position + Vector3.up * 0.3f;
                float reach = gap + 12f;
                foreach (float offset in new[] { -3.5f, 3.2f, -6.4f })
                    if (Free(here, way, side, offset, reach + (offset < 0f ? 12f : 0f))) { StartAvoiding(offset); break; }
            }
            if (blockedTime > 14f && (!InView(transform.position) || blockedTime > 30f)) FadeOut();
        }

        // ---- the edge of Beamer City ----

        private void ArriveInCity()
        {
            if (manager.Away) { FadeOut(); return; }
            Vector3 gate = lane.Count > 0 ? lane[0].P : body.position;
            int bestX = 0, bestZ = 0;
            float best = float.MaxValue;
            for (int x = 0; x <= CityBuilder.Blocks; x++)
                for (int z = 0; z <= CityBuilder.Blocks; z++)
                {
                    float distance = (CityBuilder.Node(x, z) - gate).sqrMagnitude;
                    if (distance >= best) continue;
                    best = distance;
                    bestX = x;
                    bestZ = z;
                }
            WildRoad open = TrafficManager.Gate(bestX, bestZ, out int outward);
            LeaveWild();
            if (open == null) { FadeOut(); return; }
            direction = (outward + 2) % 4;
            nodeX = bestX;
            nodeZ = bestZ;
            from = body.position;
            path.Clear();
            path.Enqueue(EntryPoint(nodeX, nodeZ, direction));
            junctionAhead = entered = obstacle = false;
            avoid = avoidTo = 0f;
            KeepLane();
            speed = Mathf.Min(speed, cruise);
        }

        private WildRoad leaving;

        private void JoinHighway()
        {
            WildRoad onto = leaving;
            leaving = null;
            manager.Leave(this);
            Enter(onto, 0, 1, PickLane(onto));
        }
    }
}
