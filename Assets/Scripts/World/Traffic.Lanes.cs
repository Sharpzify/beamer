using UnityEngine;

namespace Beamer.World
{
    /// <summary>Blinkers, and moving over to the other lane now and then: from lane to lane on a highway, over to the curb side and back in Beamer City.</summary>
    public sealed partial class TrafficCar
    {
        private const float CurbLane = 2.4f; // how far to the right of the usual line in the city
        private int signal; // -1 left, 1 right, 0 not changing lanes
        private float hop, hopTo, hopPlan, signalTime, nextChange;
        private int wildTurn; // the turn just ahead outside Beamer City

        /// <summary>The blinker that is on: -1 left, 1 right, 0 none.</summary>
        public int Blinker
        {
            get
            {
                if (Wrecked || parked || fadingOut || HeldUp) return 0;
                if (avoidTo != 0f && !crazy) return avoidTo < 0f ? -1 : 1;
                if (signal != 0) return signal;
                if (road != null) return wildTurn;
                if (!turnsNext || path.Count < 2) return 0;
                if (Vector3.Dot(CityBuilder.Node(junctionX, junctionZ) - transform.position, Directions[junctionDirection]) > 38f) return 0;
                return (direction - junctionDirection + 4) % 4 == 1 ? 1 : -1;
            }
        }

        /// <summary>Not everybody blinks at the same moment.</summary>
        public bool BlinkerLit => Mathf.Repeat(Time.time * 1.5f + style.Phase, 1f) < 0.55f;

        private void KeepLane()
        {
            signal = 0;
            hop = hopTo = 0f;
        }

        private void ChangeCityLane(Vector3 way, Vector3 side, float room, float dt)
        {
            bool outside = hop > 0.1f, leftTurn = turnsNext && junctionAhead && (direction - junctionDirection + 4) % 4 == 3;
            if (outside && leftTurn && signal == 0) nextChange = Mathf.Min(nextChange, 0.5f); // back in good time
            if (Shift(way, side, outside ? 0f : CurbLane, !crazy && (outside || !leftTurn) && room > 38f, dt)) nextChange = outside ? Random.Range(50f, 120f) : Random.Range(12f, 25f);
        }

        private void ChangeHighwayLane(Vector3 side, float dt)
        {
            if (road == null) return;
            float other = laneOffset < 4f ? 5.7f + shift * 0.5f : 2.15f + shift * 0.4f;
            if (!Shift(transform.forward, side, other - laneOffset, !crazy && road.Highway && signal == 0 && nextChange < 0.1f && StraightOn(), dt)) return;
            nextChange = Random.Range(35f, 80f);
            // It has arrived: from now on the plan itself runs in the new lane.
            if (planned == road && lane.TrueForAll(s => s.Enter < 0 && s.Leave < 0))
            {
                Vector3 last = from;
                for (int i = 0; i < lane.Count; i++)
                {
                    Step3 step = lane[i];
                    Vector3 ahead = step.P - last;
                    ahead.y = 0f;
                    last = step.P;
                    step.P += Vector3.Cross(Vector3.up, ahead.normalized) * hop;
                    lane[i] = step;
                }
                from += side * hop;
                laneOffset += hop;
                hop = hopTo = 0f;
            }
            else hopTo = 0f;
        }

        /// <summary>Nothing but open highway for as long as moving over takes.</summary>
        private bool StraightOn()
        {
            if (planned != road || !lane.TrueForAll(s => s.Enter < 0 && s.Leave < 0)) return false;
            int end = plannedIndex + plannedHeading * 28;
            if (end < 2 || end > road.Points.Count - 3) return false;
            for (int i = plannedIndex - plannedHeading * Mathf.Min(14, lane.Count); i != end; i += plannedHeading)
                if (i >= 0 && i + plannedHeading >= 0 && i < road.Points.Count && i + plannedHeading < road.Points.Count && CityWall.Between(road.Points[i], road.Points[i + plannedHeading])) return false;
            return true;
        }

        /// <summary>First the blinker, then a last look, then over. True in the moment it has arrived.</summary>
        private bool Shift(Vector3 way, Vector3 side, float target, bool allowed, float dt)
        {
            if (signal == 0)
            {
                hop = Mathf.MoveTowards(hop, hopTo, Mathf.Clamp(speed * 0.12f, 0f, 1.5f) * dt);
                bool held = obstacle && blockerQueued && gap < 18f && blockerSpeed > 3f && blockerSpeed < Fast() * 0.85f;
                nextChange = Mathf.Max(0f, nextChange - (held ? 3f : 1f) * dt); // behind somebody slow it comes sooner
                if (nextChange > 0f || !allowed || speed < 4f || avoidTo != 0f || Mathf.Abs(avoid) > 0.1f || yield > 0.1f || hop != hopTo) return false;
                if (!SideFree(way, side, target - hop)) { nextChange = Random.Range(1f, 3f); return false; }
                hopPlan = target;
                signal = target > hop ? 1 : -1;
                signalTime = Random.Range(1.2f, 1.9f);
                return false;
            }
            if (signalTime > 0f)
            {
                signalTime -= dt;
                if (signalTime > 0f) return false;
                if (avoidTo != 0f || yield > 0.1f || !SideFree(way, side, hopPlan - hop)) { signal = 0; nextChange = Random.Range(3f, 7f); return false; }
                hopTo = hopPlan;
            }
            hop = Mathf.MoveTowards(hop, hopTo, Mathf.Clamp(speed * 0.12f, 0f, 1.5f) * dt);
            if (hop != hopTo) return false;
            signal = 0;
            return true;
        }

        /// <summary>Room beside the car, and nobody coming up fast from behind there.</summary>
        private bool SideFree(Vector3 way, Vector3 side, float offset)
        {
            Vector3 here = body.position + (road != null ? Vector3.up * 0.3f : Vector3.zero);
            if (!Free(here - way * 9f, way, side, offset, 19f + speed * 0.9f)) return false;
            if (Closing(manager.Player.transform.position, manager.Player.Body.linearVelocity)) return false;
            foreach (TrafficCar other in manager.Cars)
                if (other != this && other.gameObject.activeSelf && Closing(other.transform.position, other.body.linearVelocity)) return false;
            return true;

            bool Closing(Vector3 position, Vector3 velocity)
            {
                Vector3 to = position - here;
                float along = Vector3.Dot(to, way);
                return along < 0f && along > -60f && Mathf.Abs(Vector3.Dot(to, side) - offset) < 2.2f && -along < 8f + (Vector3.Dot(velocity, way) - speed) * 3f;
            }
        }
    }
}
