using System;
using System.Collections.Generic;
using Beamer.Effects;
using Beamer.World;
using UnityEngine;

namespace Beamer.Game
{
    /// <summary>Neighbors who need a hand and pay with blueprints, and everything about spending points.</summary>
    public sealed partial class GameDirector
    {
        internal enum Goal { Speed, Air, Drift, Smash, Drive, Careful }

        /// <summary>Somebody standing at the side of a road with a job.</summary>
        public sealed class Neighbor
        {
            public string Id, Name, Talk, Task, Blueprint, Rumor;
            internal Goal Goal;
            internal float Amount, Seconds;
            internal int Reward, Look;
            internal Vector3[] Way;
            public Vector3 Stop, Stand, Chimney;
            internal GameObject Beacon;
            internal Customer Person;
            public bool Done;
        }

        private const string MissionKey = "beamer.mission.";
        private const int AgainReward = 1000;
        private readonly List<Neighbor> neighbors = new List<Neighbor>();
        private Neighbor mission, visiting;
        private float missionCount, missionTalk, missionHealth;

        public IReadOnlyList<Neighbor> Neighbors => neighbors;
        private bool MissionDrives => mission != null && mission.Way != null;

        // ---- setting up ----

        private void PrepareNeighbors()
        {
            // Fay needs the ramps of the crash zone. Everybody else lives out in the country, at the end of a dirt road.
            City("fay", "FAY", 4, 4, 2, -8f, 1, "suspension", Goal.Air, 2.5f, 75f, 2500, "My springs need a real test. The ramps are right down the road.", "Spend 2.5 seconds in the air, all jumps together",
                "Somebody near the ramps {0} of here keeps talking about springs.");
            Home("gus", "GUS", 0, "engine", Goal.Speed, 160f, 75f, 2500, "I tuned an engine last night. Take the highway and show me what fast looks like!", "Reach {0} before the clock runs out",
                "An old mechanic works {0} of here. Look for a dirt road off the Mesa Highway.");
            Home("tess", "TESS", 2, "tyres", Goal.Drift, 650f, 75f, 2500, "I have too many tyres. Turn some of them into smoke for me!", "Collect 650 drift points",
                "Black smoke {0} of here again. A dirt road off the Sunrise Highway leads there.");
            Home("finn", "OLD FINN", 3, "map", Goal.Drive, 0f, 160f, 3000, "I am drawing a new map, but my knees are done. Drive the corners of the city for me?", "Visit all four corners of the city",
                "The man who drew the first map still lives {0} of here, off the Evergreen Highway.", CityBuilder.Node(0, 6), CityBuilder.Node(6, 6), CityBuilder.Node(6, 0), CityBuilder.Node(0, 0));
            Home("rosa", "ROSA", 4, "titan1", Goal.Smash, 25f, 75f, 4000, "My ex left all this junk in my yard. Make it disappear!", "Smash 25 things",
                "A woman {0} of here wants her yard cleared. Dirt road, right off Frostpeak Pass.");
            Home("hank", "HANK", 5, "tank", Goal.Drive, 0f, 90f, 3000, "My brother in Dusty Mesa ran dry. Bring him this can, quick!", "Drive to the gas station in Dusty Mesa",
                "There is an old gas stop {0} of here, off the Sunrise Highway. No gas, though.", FindPump(Biome.Desert));
            Home("dusty", "DUSTY", 6, "titan2", Goal.Speed, 185f, 90f, 5000, "Out here we measure friendship in speed. Find a long, straight road.", "Reach {0} before the clock runs out",
                "One lonely light in the desert, far {0} of here, off the Timberline Highway.");
            Home("ivy", "IVY", 7, "titan3", Goal.Careful, 0.25f, 110f, 5000, "Fresh honey for the pizzeria in Beamer City. The jars break easily!", "Bring the honey to the pizzeria with less than 25% damage",
                "Follow the bees {0}, into the woods along the Evergreen Highway.", CityBuilder.Pizzeria);
            Home("bjorn", "BJORN", 0, "titan4", Goal.Drift, 900f, 90f, 5000, "You call that sliding? The ice lake is at the end of my track.", "Collect 900 drift points",
                "Somebody fishes in the ice {0} of here, past the last street of Frostpeak.");

            // Chests that were opened before they had a blueprint in them.
            foreach ((string home, string print, _) in Barns) if (PlayerPrefs.GetInt(FoundKey + "chest_" + home, 0) == 1) Garage.AddBlueprint(print);
            // Medals from before there were blueprints count as well.
            float race = PlayerPrefs.GetFloat(BestRaceKey, 0f);
            if (race > 0f && race < 100f) Garage.AddBlueprint("nitro");
            if (PlayerPrefs.GetInt(BestSmashKey, 0) >= 12) Garage.AddBlueprint("armor");
        }

        private static Vector3 FindPump(Biome biome)
        {
            foreach (Vector3 pump in WorldMap.Pumps) if (WorldMap.BiomeAt(pump) == biome) return pump;
            return WorldMap.Pumps[0];
        }

        /// <summary>On the sidewalk of a block; side 0 is north, then clockwise.</summary>
        private void City(string id, string name, int i, int j, int side, float along, int look, string blueprint, Goal goal, float amount, float seconds, int reward, string talk, string task, string rumor, params Vector3[] way)
        {
            Quaternion turn = Quaternion.Euler(0f, side * 90f, 0f);
            Vector3 centre = CityBuilder.BlockCentre(i, j);
            Add(id, name, centre + turn * new Vector3(along, 0f, 31.5f), centre + turn * new Vector3(along, 0.16f, 26.9f), look, blueprint, goal, amount, seconds, reward, talk, task, rumor, way);
        }

        /// <summary>In front of a lonely house.</summary>
        private void Home(string id, string name, int look, string blueprint, Goal goal, float amount, float seconds, int reward, string talk, string task, string rumor, params Vector3[] way)
        {
            Homestead home = WorldMap.Homes.Find(h => h.Id == id);
            if (home == null) { Debug.LogError("Nobody built a house for " + name); return; }
            Add(id, name, home.Yard, home.Yard + home.Ahead * 7.5f + home.Right * 2.5f, look, blueprint, goal, amount, seconds, reward, talk, task, rumor, way);
            neighbors[neighbors.Count - 1].Chimney = home.Chimney;
        }

        private void Add(string id, string name, Vector3 stopAt, Vector3 stand, int look, string blueprint, Goal goal, float amount, float seconds, int reward, string talk, string task, string rumor, Vector3[] way)
        {
            Neighbor neighbor = new Neighbor
            {
                Id = id, Name = name, Stop = stopAt, Stand = stand, Look = look, Blueprint = blueprint, Goal = goal, Amount = amount, Seconds = seconds, Reward = reward, Talk = talk, Task = task, Rumor = rumor,
                Way = way.Length > 0 ? way : null, Done = PlayerPrefs.GetInt(MissionKey + id, 0) == 1
            };
            neighbor.Person = Customer.Create(car.transform, transform);
            neighbor.Person.name = name;
            neighbor.Beacon = MissionMarker.Create(transform, name, "M_Blueprint", stopAt, 2.8f, 2.7f, 0.8f, 0f, new Color(0.2f, 0.62f, 1f));
            neighbor.Beacon.SetActive(false);
            neighbors.Add(neighbor);
        }

        // ---- meeting them ----

        /// <summary>Shows the ones that are close enough to see. True when a job was started.</summary>
        private bool UpdateNeighbors(bool action)
        {
            Vector3 p = car.Place;
            visiting = null;
            chimneyTime = chimneyTime <= 0f ? 0.32f : chimneyTime - Time.deltaTime;
            foreach (Neighbor neighbor in neighbors)
            {
                Vector2 away = new Vector2(p.x - neighbor.Stop.x, p.z - neighbor.Stop.z);
                bool visible = away.sqrMagnitude < 340f * 340f, near = visible && Current == Activity.None && Near(neighbor.Stop);
                if (visible != neighbor.Person.gameObject.activeSelf) { if (visible) neighbor.Person.Wait(neighbor.Stand, neighbor.Look); else neighbor.Person.gameObject.SetActive(false); }
                bool beacon = away.sqrMagnitude < 55f * 55f && !near && !neighbor.Done && Current == Activity.None;
                if (neighbor.Beacon.activeSelf != beacon) neighbor.Beacon.SetActive(beacon);
                if (near) visiting = neighbor;
                if (visible && !neighbor.Done && neighbor.Chimney != Vector3.zero && chimneyTime <= 0f && Current == Activity.None)
                    Fx.Smoke(neighbor.Chimney, new Vector3(0.8f, 3.4f, 0.3f), 2.6f, new Color(0.86f, 0.87f, 0.9f, 0.6f)); // somebody is home
            }
            if (visiting == null || Current != Activity.None) return false;
            Prompt = "Press E: help " + visiting.Name + (visiting.Done ? " again   +" + AgainReward.ToString("N0") + " points" : "   blueprint: " + Garage.BlueprintName(visiting.Blueprint));
            if (!action) return false;
            BeginMission(visiting);
            return true;
        }

        // ---- hints ----

        /// <summary>The empty houses: which blueprint lies in the chest, and what people say about it.</summary>
        private static readonly (string Home, string Blueprint, string Rumor)[] Barns =
        {
            ("empty1", "coupe2", "Nobody has seen the owner of that house {0} of here for years, nor their sports car. Dirt road off the Avalanche Highway."),
            ("empty2", "coupe3", "A racer used to live {0} of here, off the Timberline Highway. They left everything behind.")
        };

        private static Vector3 HomeAt(string id) => WorldMap.Homes.Find(h => h.Id == id).Yard;

        private float chimneyTime, rumorTime = 80f;
        private int rumorNext;
        private static readonly string[] Winds = { "north", "northeast", "east", "southeast", "south", "southwest", "west", "northwest" };

        private string Wind(Vector3 to)
        {
            Vector3 way = to - car.Place;
            return Winds[Mathf.RoundToInt(Mathf.Repeat(Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg, 360f) / 45f) % 8];
        }

        /// <summary>Where to look for a blueprint: a direction and a few words, never the exact spot.</summary>
        public string Clue(string blueprint)
        {
            Neighbor who = neighbors.Find(n => n.Blueprint == blueprint);
            string barn = Array.Find(Barns, b => b.Blueprint == blueprint).Home;
            if (who == null && barn == null) return Garage.BlueprintHint(blueprint);
            return Garage.BlueprintHint(blueprint) + " (" + Wind(who != null ? who.Stop : HomeAt(barn)) + ")";
        }

        /// <summary>What people say about places with a blueprint; 0 is the closest one. Null when there is none left.</summary>
        public string Rumor(int skip)
        {
            List<(Vector3 Stop, string Rumor)> left = new List<(Vector3, string)>();
            foreach (Neighbor neighbor in neighbors) if (!neighbor.Done) left.Add((neighbor.Stop, neighbor.Rumor));
            foreach ((string home, _, string talk) in Barns) if (!(found.TryGetValue("chest_" + home, out bool opened) && opened)) left.Add((HomeAt(home), talk));
            if (left.Count == 0) return null;
            Vector3 here = car.Place;
            left.Sort((a, b) => (a.Stop - here).sqrMagnitude.CompareTo((b.Stop - here).sqrMagnitude));
            (Vector3 Stop, string Rumor) who = left[skip % Mathf.Min(3, left.Count)];
            return string.Format(who.Rumor, Wind(who.Stop));
        }

        /// <summary>Every few minutes of driving around somebody mentions a place worth a visit.</summary>
        private void UpdateRumors(float dt)
        {
            if (Current != Activity.None || Talking || car.Speed < 4f) return;
            rumorTime -= dt;
            if (rumorTime > 0f) return;
            rumorTime = 210f;
            string rumor = Rumor(rumorNext++);
            if (rumor != null) ShowBanner("THEY SAY...", rumor, 6f, Say.Small);
        }

        private static string TaskOf(Neighbor neighbor) => string.Format(neighbor.Task, SpeedText(neighbor.Amount));
        private static string SpeedText(float kph) => Beamer.Core.GameSettings.Metric ? Mathf.RoundToInt(kph) + " KM/H" : Mathf.RoundToInt(kph * 0.6214f) + " MPH";

        private void BeginMission(Neighbor neighbor)
        {
            BankChain();
            mission = neighbor;
            Current = Activity.Mission;
            ActivityTime = neighbor.Seconds;
            checkpoint = 0;
            trialPoints = missionCount = 0f;
            missionTalk = 3.2f;
            missionHealth = car.Health;
            lastCount = -1;
            routeTimer = 0f;
            foreach (EventStart start in starts) start.Beacon.SetActive(false);
            CarAudio.Chime();
            ShowBanner(neighbor.Name, "\"" + neighbor.Talk + "\"", 3.2f, Say.Now);
            if (MissionDrives) MoveCheckpoint();
        }

        private void UpdateMission(float dt)
        {
            ActivityInfo = Progress();
            if (missionTalk > 0f)
            {
                missionTalk -= dt;
                if (missionTalk <= 0f) ShowBanner("GO!", TaskOf(mission), 3f, Say.Now);
            }
            else
            {
                ActivityTime -= dt;
                TickClock();
            }
            bool won = false;
            switch (mission.Goal)
            {
                case Goal.Speed:
                    missionCount = Mathf.Max(missionCount, car.Speed * 3.6f);
                    won = missionCount >= mission.Amount;
                    break;
                case Goal.Air: won = missionCount >= mission.Amount; break;
                case Goal.Drift: won = trialPoints >= mission.Amount; break;
                case Goal.Smash: won = checkpoint >= mission.Amount; break;
                default:
                    if (mission.Goal == Goal.Careful && missionHealth - car.Health >= mission.Amount) { EndMission(false, "THE HONEY IS GONE", "Drive a little softer next time."); return; }
                    Vector3 offset = car.transform.position - Target;
                    offset.y = 0f;
                    if (offset.sqrMagnitude > 11f * 11f) break;
                    if (checkpoint + 1 >= mission.Way.Length) { won = true; break; }
                    checkpoint++;
                    CarAudio.Chime();
                    car.AddNitro(0.15f);
                    MoveCheckpoint();
                    break;
            }
            if (won) EndMission(true, "", "");
            else if (ActivityTime <= 0f) EndMission(false, "OUT OF TIME", mission.Name + " will let you try again.");
        }

        private string Progress()
        {
            switch (mission.Goal)
            {
                case Goal.Speed: return "TOP SPEED " + SpeedText(missionCount) + " / " + SpeedText(mission.Amount);
                case Goal.Air: return "AIR TIME " + missionCount.ToString("F1") + " / " + mission.Amount.ToString("F1") + " S";
                case Goal.Drift: return "DRIFT " + Mathf.RoundToInt(trialPoints) + " / " + Mathf.RoundToInt(mission.Amount);
                case Goal.Smash: return "SMASHED " + checkpoint + " / " + Mathf.RoundToInt(mission.Amount);
                case Goal.Careful: return "HONEY " + Mathf.RoundToInt(100f * Mathf.Clamp01(1f - (missionHealth - car.Health) / mission.Amount)) + "%";
                default: return mission.Way.Length > 1 ? "CORNER " + (checkpoint + 1) + " / " + mission.Way.Length : "HURRY!";
            }
        }

        private void EndMission(bool won, string title, string detail)
        {
            Neighbor neighbor = mission;
            mission = null;
            Current = Activity.None;
            checkpointBeacon.SetActive(false);
            foreach (EventStart start in starts) start.Beacon.SetActive(true);
            if (!won)
            {
                CarAudio.Thunk();
                ShowBanner(title, detail, 3f, Say.Now);
                return;
            }
            bool again = neighbor.Done;
            neighbor.Done = true;
            PlayerPrefs.SetInt(MissionKey + neighbor.Id, 1);
            Earn(again ? AgainReward : neighbor.Reward);
            car.AddNitro(1f);
            CarAudio.Fanfare();
            if (again) { ShowBanner("THANK YOU!", neighbor.Name + "   +" + AgainReward.ToString("N0") + " points", 3.5f, Say.Now); PlayerPrefs.Save(); return; }
            neighbor.Person.Cheer();
            GiveBlueprint(neighbor.Blueprint, "+" + neighbor.Reward.ToString("N0") + " points", true);
        }

        /// <summary>A new blueprint gets a banner of its own, after whatever is being shown now.</summary>
        private void GiveBlueprint(string id, string detail, bool now)
        {
            if (!Garage.AddBlueprint(id)) return;
            ShowBanner(Garage.BlueprintName(id) + " BLUEPRINT!", (detail.Length > 0 ? detail + "   " : "") + "Press G for the garage", 4.5f, now ? Say.Now : Say.Normal, null, 0, null, PartyForBlueprint);
        }

        private void PartyForBlueprint()
        {
            chaseCamera.Celebrate(1f);
            rockets = 5;
            rocketTime = 0.2f;
            rocketColor = new Color(0.35f, 0.7f, 1f);
            CarAudio.Fanfare();
        }

        // ---- points as money ----

        /// <summary>Adds to the points that can be spent.</summary>
        private void Earn(int points)
        {
            Wallet += points;
            PlayerPrefs.SetInt(WalletKey, Wallet);
        }

        public bool Spend(int points)
        {
            if (Garage.Testing) return true;
            if (points > Wallet) return false;
            Wallet -= points;
            PlayerPrefs.SetInt(WalletKey, Wallet);
            return true;
        }

        public bool CanPay(int points) => Garage.Testing || Wallet >= points;
        public string WalletText => Garage.Testing ? "UNLIMITED" : Wallet.ToString("N0");

        /// <summary>Temporary (Ctrl+F): unlimited points and every blueprint, to try cars. Switching it off brings back what the player really owns.</summary>
        public void ToggleTesting()
        {
            if (!GarageOpen) { CarAudio.Thunk(); return; }
            bool borrowed = Garage.Borrowed != null;
            CarSpec before = Garage.Car;
            Garage.Test(!Garage.Testing);
            if (!Garage.Testing) Inventory.Reload(); // what was in the bag before
            if (!Garage.Testing || borrowed) FitCar(Garage.Car != before);
            CarAudio.Chime();
            ShowBanner(Garage.Testing ? "TEST MODE ON" : "TEST MODE OFF", Garage.Testing ? "Unlimited points, every blueprint. Nothing you buy is kept." : "Back to what you really own.", 3f, Say.Now);
        }

        /// <summary>The garage opens anywhere, except during an event.</summary>
        public bool GarageOpen => Current == Activity.None && !GameOver;

        /// <summary>Puts the chosen car, or a new part of it, on the road.</summary>
        public void FitCar(bool otherCar)
        {
            Beamer.Vehicle.CarBuilder.Fit(car, damage, car.GetComponent<CarEffects>(), false);
            PlaceRoofSign();
            if (!otherCar) return;
            for (int i = leftCars.Count - 1; i >= 0; i--)
                if (leftCars[i] == null || leftCars[i].Mine) { if (leftCars[i] != null) Destroy(leftCars[i].gameObject); leftCars.RemoveAt(i); }
            if (OnFoot) car.PlaceAt(walker.transform.position, walker.transform.rotation); // it is brought to where the player is
            car.Recover(false);
        }
    }
}
