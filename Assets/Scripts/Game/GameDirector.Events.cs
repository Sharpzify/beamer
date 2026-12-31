using System.Collections.Generic;
using Beamer.Effects;
using Beamer.World;
using UnityEngine;

namespace Beamer.Game
{
    /// <summary>Things that happen on a pizza run. Every stop gets one, in a new order each time.</summary>
    public sealed partial class GameDirector
    {
        private enum Twist { None, Thief, NewAddress, RushHour, DoubleTip }

        private const float ThiefSeconds = 22f, RushSeconds = 20f;

        private readonly List<Twist> twists = new List<Twist>();
        private Rival thief;
        private Twist twist;
        private bool twistStarted;
        private float twistTime, twistDelay;
        private string stopInfo = "";

        private void CreateTwistObjects()
        {
            thief = Rival.Create(car, traffic, new Color(0.12f, 0.13f, 0.15f));
            thief.name = "Pizza Thief";
        }

        private void ShuffleTwists()
        {
            twists.Clear();
            twists.AddRange(new[] { Twist.Thief, Twist.NewAddress, Twist.RushHour, Twist.DoubleTip });
            for (int i = twists.Count - 1; i > 0; i--)
            {
                int other = UnityEngine.Random.Range(0, i + 1);
                (twists[i], twists[other]) = (twists[other], twists[i]);
            }
        }

        private void PrepareTwist()
        {
            twist = twists[stop % twists.Count];
            twistStarted = false;
            twistDelay = UnityEngine.Random.Range(2f, 4.5f);
        }

        private void UpdateTwist(float dt)
        {
            if (twist == Twist.None) return;
            if (!twistStarted)
            {
                twistDelay -= dt;
                // Not while the last banner is still up, and not when it is nearly over anyway.
                if (twistDelay > 0f || Talking) return;
                if (Blocks(car.transform.position, Target) < 75f) { twist = Twist.None; return; }
                StartTwist();
                return;
            }
            twistTime -= dt;
            switch (twist)
            {
                case Twist.Thief:
                    if (twistTime > 0f) break;
                    if (PizzaCondition > 0.35f) AddTip(6, "YOU SHOOK HIM OFF!");
                    EndTwist();
                    break;
                case Twist.RushHour:
                    if (twistTime > 0f) break;
                    AddTip(5, "YOU SURVIVED RUSH HOUR!");
                    EndTwist();
                    break;
            }
        }

        private void StartTwist()
        {
            twistStarted = true;
            CarAudio.Alarm(0.35f);
            switch (twist)
            {
                case Twist.Thief:
                    twistTime = ThiefSeconds;
                    PlaceThief();
                    ShowBanner("PIZZA THIEF!", "The black car wants your pizza. Lose it!", 2.8f, Say.Now);
                    break;
                case Twist.NewAddress:
                    MoveCustomer();
                    break;
                case Twist.RushHour:
                    twistTime = RushSeconds;
                    TrafficCar.RushHour = true;
                    ShowBanner("RUSH HOUR!", "Everybody drives like crazy. Stay in one piece!", 2.6f, Say.Now);
                    break;
                case Twist.DoubleTip:
                    doubleUntil = ActivityTime * 0.38f;
                    ShowBanner("DOUBLE TIP!", "Get there with " + Mathf.CeilToInt(doubleUntil) + " seconds left", 2.6f, Say.Now);
                    break;
            }
        }

        private float doubleUntil;

        /// <summary>What to show next to the address while something is going on.</summary>
        private string TwistInfo()
        {
            if (!twistStarted) return "";
            switch (twist)
            {
                case Twist.Thief: return "   THIEF " + Mathf.CeilToInt(twistTime) + "s";
                case Twist.RushHour: return "   RUSH HOUR " + Mathf.CeilToInt(twistTime) + "s";
                case Twist.DoubleTip: return ActivityTime >= doubleUntil ? "   DOUBLE TIP " + Mathf.CeilToInt(ActivityTime - doubleUntil) + "s" : "";
                default: return "";
            }
        }

        private void AddTip(int dollars, string title)
        {
            tips += dollars;
            CarAudio.Chime();
            ShowBanner(title, "+$" + dollars, 2.2f);
        }

        private void EndTwist()
        {
            thief.Leave();
            TrafficCar.RushHour = false;
            twist = Twist.None;
        }

        // ---- thief ----

        private void PlaceThief()
        {
            // Comes out of the road behind the player.
            Vector3 back = car.transform.position - Vector3.ProjectOnPlane(car.transform.forward, Vector3.up).normalized * 45f;
            List<Vector3> way = new List<Vector3>();
            RoadGraph.Path(back, car.transform.position, way);
            Vector3 spot = way[Mathf.Min(1, way.Count - 1)], ahead = way[Mathf.Min(2, way.Count - 1)] - spot;
            thief.Hunt(spot, ahead.sqrMagnitude > 0.5f ? Quaternion.LookRotation(ahead) : car.transform.rotation);
        }

        // ---- change of address ----

        private void MoveCustomer()
        {
            Address old = stops[stop];
            Vector3 here = car.transform.position;
            Address found = old;
            float best = float.MaxValue;
            foreach (Address address in CityBuilder.Addresses)
            {
                float distance = Blocks(here, address.Stop);
                if (distance < 120f || stops.Exists(s => s.Name == address.Name)) continue;
                // About as far as the old one, but clearly somewhere else.
                float score = Mathf.Abs(distance - Blocks(here, old.Stop)) + (Blocks(address.Stop, old.Stop) < 90f ? 500f : 0f) + UnityEngine.Random.value * 60f;
                if (score >= best) continue;
                best = score;
                found = address;
            }
            stops[stop] = found;
            customers[stop % 2].Leave(false);
            float needed = 7f + Blocks(here, found.Stop) * (found.Country ? 1.2f : 1f) / 13.5f;
            stopSeconds += Mathf.Max(0f, needed - ActivityTime);
            ActivityTime = Mathf.Max(ActivityTime, needed);
            tips += 3;
            customers[stop % 2].Wait(found.Door, stop * 3 + found.Name.Length);
            doorBeacon.transform.position = found.Stop;
            stopInfo = "STOP " + (stop + 1) + " / " + StopCount + "   " + found.Name.ToUpperInvariant();
            routeTimer = 0f;
            ShowBanner("CHANGE OF PLANS!", "\"I'm at a friend's now. " + found.Name + "!\"   +$3", 3.2f, Say.Now);
            twist = Twist.None;
        }
    }
}
