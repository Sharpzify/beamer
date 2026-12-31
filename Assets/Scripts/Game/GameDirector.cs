using System;
using Beamer.Effects;
using Beamer.World;
using UnityEngine;

namespace Beamer.Game
{
    /// <summary>Scoring chains, the gas station and the events. The pizza job is in GameDirector.Delivery.cs.</summary>
    public sealed partial class GameDirector : MonoBehaviour
    {
        public enum Activity { None, Race, Smash, Delivery, Drift, Mission }

        private const float ChainSeconds = 2.4f;
        private const float SmashSeconds = 45f, DriftSeconds = 45f;
        private const int DriftGold = 1000;
        private const string BestScoreKey = "beamer.bestScore", BestRaceKey = "beamer.bestRace", BestSmashKey = "beamer.bestSmash",
            BestDriftKey = "beamer.bestDrift";

        // Grid intersections, driven in order. Roughly 1.3 km.
        private static readonly Vector2Int[] Route =
        {
            new Vector2Int(3, 4), new Vector2Int(3, 5), new Vector2Int(5, 5), new Vector2Int(5, 3), new Vector2Int(5, 1), new Vector2Int(3, 1),
            new Vector2Int(1, 1), new Vector2Int(1, 3), new Vector2Int(1, 4), new Vector2Int(3, 4), new Vector2Int(3, 3)
        };

        public static readonly Vector3 RaceStart = new Vector3(CityBuilder.LaneOffset, 0f, -14f);
        public static Vector3 SmashStart => CityBuilder.StuntLot + new Vector3(21f, 0f, -21f);
        public static readonly Vector3 DriftStart = new Vector3(238f, 0f, -144f);

        /// <summary>A glowing ring that starts an event.</summary>
        public sealed class EventStart
        {
            public Activity Kind;
            public Vector3 Position;
            public float Yaw;
            public Color Color;
            public GameObject Beacon;
        }

        private Beamer.Vehicle.CubeCarController car;
        private Beamer.Vehicle.CarDamage damage;
        private TrafficManager traffic;
        private Beamer.Camera.ChaseCamera chaseCamera;
        private EventStart[] starts;
        private GameObject checkpointBeacon;
        private float driftTime, driftIdle, airTime, pumpTime, countdown;
        private float hitStop, trialPoints;
        private bool filling;
        private int chainEvents, checkpoint, lastCount, lastMultiplier = 1;

        public int Score { get; private set; }
        public int BestScore { get; private set; }
        public float ChainPoints { get; private set; }
        public int Multiplier => Mathf.Clamp(1 + chainEvents / 3, 1, 8);
        public string ChainLabel { get; private set; } = "";
        public float ChainTime01 { get; private set; }
        public string Prompt { get; private set; } = "";
        public string Banner { get; private set; } = "";
        public string BannerDetail { get; private set; } = "";
        public float BannerTime { get; private set; }
        /// <summary>1 to 5 when the banner is a delivery rating, otherwise 0.</summary>
        public int BannerStars { get; private set; }
        /// <summary>Set while the banner is about something that was just discovered; it gets a show of its own.</summary>
        public Find BannerFind { get; private set; }
        /// <summary>All points ever banked. They are kept, so they can be spent one day.</summary>
        public int Wallet { get; private set; }
        /// <summary>The most points the player ever had at once.</summary>
        public int Peak { get; private set; }
        private const string WalletKey = "beamer.points", PeakKey = "beamer.peak";
        public int Flattened => blast.Flattened;
        public Activity Current { get; private set; }
        public float ActivityTime { get; private set; }
        public string ActivityInfo { get; private set; } = "";
        public bool CountingDown => countdown > 0f;
        public bool HasTarget => Current == Activity.Race || Current == Activity.Delivery || MissionDrives || Guided;
        public Vector3 Target => Guided ? Waypoint.Value : Current == Activity.Delivery ? stops[stop].Stop : MissionDrives ? mission.Way[checkpoint] : CityBuilder.Node(Route[checkpoint].x, Route[checkpoint].y);
        /// <summary>True for events where the clock runs down.</summary>
        public bool ClockRunsDown => Current == Activity.Smash || Current == Activity.Delivery || Current == Activity.Drift || Current == Activity.Mission;
        public EventStart[] Starts => starts;
        /// <summary>True while the car is sliding for points.</summary>
        public bool Drifting => driftTime > 0.35f && driftIdle <= 0f;

        /// <summary>One-off tricks: name and points. The HUD turns these into little pop-ups.</summary>
        public event Action<string, int> Scored;
        /// <summary>A chain ended and its points, after the multiplier, were added to the score.</summary>
        public event Action<int> Banked;
        public TrafficManager Traffic => traffic;

        /// <summary>The car blew up and took the city with it.</summary>
        public bool GameOver { get; private set; }
        /// <summary>Seconds since the explosion, not slowed down by the slow motion.</summary>
        public float GameOverTime { get; private set; }
        public const float LowHealth = 0.35f, LowFuel = 0.2f;
        /// <summary>True when it is time to visit a gas station.</summary>
        public bool NeedsStation => !GameOver && !OnFoot && (car.Health < LowHealth || car.FuelFraction < LowFuel);
        /// <summary>The closest gas station that is not in a city which is still locked.</summary>
        public Vector3 NearestPump
        {
            get
            {
                Vector3 best = CityBuilder.Pumps[0];
                foreach (Vector3 pump in CityBuilder.Pumps)
                    if (Reachable(pump) && (pump - car.Place).sqrMagnitude < (best - car.Place).sqrMagnitude) best = pump;
                return best;
            }
        }
        private CityBlast blast;

        private Rival rival;
        private float routeLength;
        public Rival Rival => rival;
        /// <summary>True while the player is in front in the race.</summary>
        public bool Leading { get; private set; } = true;
        /// <summary>The car that is after the player right now, for the map: race rival or pizza thief.</summary>
        public Transform Opponent => rival != null && rival.gameObject.activeSelf ? rival.transform : thief != null && thief.gameObject.activeSelf ? thief.transform : null;

        public void Initialize(Beamer.Vehicle.CubeCarController player, Beamer.Vehicle.CarDamage carDamage, TrafficManager manager,
            Beamer.Camera.ChaseCamera view)
        {
            car = player;
            damage = carDamage;
            traffic = manager;
            chaseCamera = view;
            BestScore = PlayerPrefs.GetInt(BestScoreKey, 0);
            damage.Crashed += OnCrashed;
            car.Crushed += OnCrushed;
            damage.PartLost += OnPartLost;
            SmashProp.Smashed += OnSmashed;
            SmashProp.Exploded += OnBarrel;
            starts = new[]
            {
                new EventStart { Kind = Activity.Race, Position = RaceStart, Color = new Color(1f, 0.72f, 0.15f) },
                new EventStart { Kind = Activity.Smash, Position = SmashStart, Yaw = -90f, Color = new Color(1f, 0.25f, 0.3f) },
                new EventStart { Kind = Activity.Delivery, Position = CityBuilder.Pizzeria, Color = new Color(0.35f, 0.95f, 0.45f) },
                new EventStart { Kind = Activity.Drift, Position = DriftStart, Yaw = 90f, Color = new Color(0.8f, 0.42f, 1f) }
            };
            foreach (EventStart start in starts)
            {
                string icon = start.Kind == Activity.Race ? "M_Race" : start.Kind == Activity.Smash ? "M_Smash" : start.Kind == Activity.Drift ? "M_Drift" : "M_Pizza";
                start.Beacon = MissionMarker.Create(transform, start.Kind + " Start", icon, start.Position, 3.4f, 3.7f, 0.95f, 22f, start.Color);
            }
            rival = Rival.Create(car, traffic, new Color(0.35f, 0.9f, 0.2f));
            rival.name = "Race Rival";
            car.EngineBlew += OnEngineBlew;
            CreateDeliveryObjects();
            checkpointBeacon = MissionMarker.Create(transform, "Checkpoint", "M_Race", Vector3.zero, 8f, 6.5f, 1.9f, 34f, new Color(0.2f, 0.85f, 1f));
            checkpointBeacon.SetActive(false);
            PrepareExploration();
            PrepareCities();
            PrepareNeighbors();
            PreparePolice();
            PrepareOnFoot();
            PrepareService();
            PrepareChop();
            blast = CityBlast.Create(traffic, CreateBeacon("Shockwave", Vector3.zero, 1f, 14f, new Color(1f, 0.5f, 0.15f)));
            blast.Shook += chaseCamera.Quake;
            ShowBanner("BEAMER CITY", "Rings start events. Smoke means a job. Mind the police.", 5f);
        }

        private void OnDestroy()
        {
            SaveExploration();
            SmashProp.Smashed -= OnSmashed;
            SmashProp.Exploded -= OnBarrel;
            if (car != null) { car.EngineBlew -= OnEngineBlew; car.Moved -= OnCarMoved; }
            if (damage == null) return;
            damage.Crashed -= OnCrashed;
            car.Crushed -= OnCrushed;
            damage.PartLost -= OnPartLost;
        }

        private void Update()
        {
            if (car == null || Time.timeScale <= 0f) return;
            UpdateSlowMotion();
            if (GameOver) { GameOverTime += Time.unscaledDeltaTime; return; }
            if (car.Health <= 0f && !car.Empty) { Explode(); return; }
            float dt = Time.deltaTime;
            UpdateMessages(dt);
            UpdateDrift(dt);
            UpdateAir(dt);
            UpdateNearMisses();
            UpdateChain(dt);
            UpdateRank();
            Prompt = "";
            UpdateOnFoot(dt);
            UpdateService(dt);
            if (!OnFoot) UpdatePump(dt);
            UpdateChop();
            if (!OnFoot && !Towing) UpdateActivity(dt);
            UpdateCities(dt);
            UpdateExploration(dt);
            UpdateRumors(dt);
            UpdateRoute(dt);
            UpdateTow(dt);
            if (HoldShare > 0.05f) Prompt = HoldWords;
            if (Prompt.Length > 0 || OnFoot) return;
            if (car.CanTrick && hints < 4)
            {
                Prompt = "S backflip    W front flip    A / D roll";
                hinting = true;
                return;
            }
            if (hinting) { hinting = false; hints++; }
            if (car.Stalled) Prompt = "Engine blew! Restarting...";
            else if (!car.EngineRunning) Prompt = TowWords;
            else if (car.Overheat > 0.35f) Prompt = "Engine overheating! Ease off the gas and nitro to cool it down";
            else if (car.Health < 0.18f) Prompt = "One more crash and it blows! Follow the gas icon to repair";
        }

        /// <summary>Overheated: the hood flies off in a ball of fire and the engine is dead for a few seconds.</summary>
        private void OnEngineBlew()
        {
            Vector3 engine = car.transform.TransformPoint(car.Spec.Engine);
            damage.BlowHood();
            Fx.Explosion(engine, 0.8f);
            for (int i = 0; i < 10; i++)
                Fx.Smoke(engine + UnityEngine.Random.insideUnitSphere * 0.5f, car.Body.linearVelocity * 0.4f + Vector3.up * 5f, 2f, new Color(0.95f, 0.97f, 1f, 0.6f));
            CarAudio.Boom(0.6f);
            chaseCamera.AddShake(0.7f);
            if (Beamer.Core.GameSettings.SlowMotion.Value == 1) hitStop = 0.35f;
            ShowBanner("ENGINE BLEW!", "Too hot. Let it cool down, or visit a gas station.", 3f, Say.Now);
        }

        // ---- game over ----

        private void Explode()
        {
            if (Current != Activity.None) Finish(false);
            GameOver = true;
            SaveExploration();
            GameOverTime = 0f;
            BankChain();
            PlayerPrefs.Save();
            Prompt = "";
            HushMessages();
            car.Destroyed = true;
            damage.BlowApart();
            Beamer.Vehicle.CarCabin cabin = car.GetComponentInChildren<Beamer.Vehicle.CarCabin>();
            if (cabin != null) cabin.Eject();
            blast.Begin(car.transform.position);
            chaseCamera.WatchBlast(car.transform.position);
            CarAudio.Boom(1f);
            hitStop = 1.1f;
            foreach (EventStart start in starts) start.Beacon.SetActive(false);
        }

        /// <summary>Puts the city and the car back together and starts over with an empty score.</summary>
        public void Retry()
        {
            if (!GameOver) return;
            Beamer.Input.DriveInput.ForgetHolds();
            bool freed = Busted;
            GameOver = false;
            hitStop = 0f;
            Time.timeScale = 1f;
            BackInOwnCar();
            car.Restore(); // first, so the traffic gathers around the new position
            if (!Busted) blast.Restore();
            Busted = false;
            police.Clear();
            People.Clear();
            Score = 0;
            ChainPoints = FlatPoints = 0f;
            chainEvents = 0;
            driftTime = driftIdle = airTime = pumpTime = 0f;
            foreach (EventStart start in starts) start.Beacon.SetActive(true);
            if (freed) WalkFree();
            else ShowBanner("ROUND TWO", "Try to keep the city in one piece.", 3f, Say.Now);
        }

        private void UpdateSlowMotion()
        {
            if (hitStop <= 0f) return;
            hitStop -= Time.unscaledDeltaTime;
            Time.timeScale = hitStop > 0f ? 0.3f : 1f;
        }

        // ---- keys that have to be held ----

        private bool HoldsRecover => Beamer.Input.DriveInput.RecoverHold > 0f && (!OnFoot || Gun == Item.None && !walker.Busy);
        /// <summary>0 to 1 while R or E is held for something that should not happen by accident.</summary>
        public float HoldShare => GameOver || Towing ? 0f : HoldsRecover ? Beamer.Input.DriveInput.RecoverHold : !OnFoot && Current != Activity.None ? Beamer.Input.DriveInput.ActionHold : 0f;
        private string HoldWords => HoldsRecover ? "Keep holding R: back to the road" : Current == Activity.Mission ? "Keep holding E: cancel the job" : "Keep holding E: cancel the event";

        // ---- scoring ----

        private int rank, pins;
        /// <summary>The title the player has, for ScoreRanks.</summary>
        public int Rank => rank;
        private float pinTime;

        /// <summary>A new title is announced as soon as it is its turn.</summary>
        private void UpdateRank()
        {
            int now = ScoreRanks.IndexOf(Peak);
            if (now <= rank) return;
            rank = now;
            car.AddNitro(1f);
            int next = ScoreRanks.NextAt(now);
            ShowBanner(ScoreRanks.Name(now) + "!", next > 0 ? "New title! Next one at " + next.ToString("N0") + " points" : "The highest title there is", 3f, Say.Normal, "rank", 0, null, CarAudio.Fanfare);
        }

        private void OnBarrel(Vector3 position)
        {
            float near = Mathf.Clamp01(1f - (position - car.Place).magnitude / 30f);
            chaseCamera.AddShake(near * 0.8f);
            if (near > 0.72f) car.Body.AddForce(Vector3.up * 2.4f + (car.transform.position - position).normalized * 1.5f, ForceMode.VelocityChange);
            traffic.Shove(position);
        }

        /// <summary>All ten pins within a few seconds.</summary>
        private void CountPin()
        {
            if (Time.time - pinTime > 5f) pins = 0;
            pinTime = Time.time;
            if (++pins < 10) return;
            pins = 0;
            AddToChain("STRIKE", 1000f / Pay, true, true);
            CarAudio.Fanfare();
            ShowBanner("STRIKE!", "All ten pins   +1,000", 2.4f, Say.Small);
        }

        /// <summary>What a stunt is worth, compared to the numbers it is written down with. Nitro is not affected.</summary>
        private const float Pay = 1f / 3f;

        /// <summary>Points of this chain that the multiplier does not touch: for driving into things.</summary>
        public float FlatPoints { get; private set; }

        private void AddToChain(string label, float points, bool newEvent, bool flat = false)
        {
            car.ChargeNitro(Mathf.Min(0.3f, points / 2200f)); // everything that scores also fills the boost
            points *= Pay;
            // A crash neither raises the multiplier nor keeps a good chain alive.
            if (!flat || ChainPoints <= 0f) ChainTime01 = 1f;
            if (flat) FlatPoints += points; else ChainPoints += points;
            ChainLabel = label;
            if (!newEvent) return;
            if (!flat) chainEvents++;
            Scored?.Invoke(label, Mathf.RoundToInt(points));
        }

        private void UpdateChain(float dt)
        {
            car.DriftHeat = Mathf.MoveTowards(car.DriftHeat, Drifting ? Mathf.Clamp01(driftTime / 5f) : 0f, dt * 1.5f);
            if (Multiplier > lastMultiplier) CarAudio.Tick(Multiplier);
            lastMultiplier = Multiplier;
            if (ChainPoints + FlatPoints <= 0f) return;
            ChainTime01 -= dt / ChainSeconds;
            if (ChainTime01 <= 0f) BankChain();
        }

        private void BankChain()
        {
            if (ChainPoints + FlatPoints <= 0f) return;
            int banked = Mathf.RoundToInt(ChainPoints * Multiplier * LevelPerks.Tricks + FlatPoints);
            Score += banked;
            Banked?.Invoke(banked);
            Earn(banked);
            car.ChargeNitro(Mathf.Min(0.4f, banked / 1000f));
            if (banked >= 330) CarAudio.Chime();
            if (Score > BestScore)
            {
                BestScore = Score;
                PlayerPrefs.SetInt(BestScoreKey, BestScore);
            }
            ChainPoints = FlatPoints = 0f;
            chainEvents = 0;
            ChainTime01 = 0f;
        }

        private void UpdateDrift(float dt)
        {
            float speed = car.Body.linearVelocity.magnitude;
            float angle = Mathf.Abs(car.SlipAngle);
            bool drifting = car.GroundedWheels >= 3 && angle > 13f && angle < 110f && speed > 7f && !car.IsReverse;
            if (drifting)
            {
                driftTime += dt;
                driftIdle = 0f;
                if (driftTime <= 0.35f) return;
                float points = Mathf.Min(angle, 60f) * speed * 0.12f * dt;
                AddToChain("DRIFT", points, false);
                if (Current == Activity.Drift && !CountingDown || mission != null) trialPoints += points;
                return;
            }
            driftIdle += dt;
            if (driftIdle < 0.4f) return;
            if (driftTime > 1f && ChainPoints > 0f) chainEvents++;
            driftTime = 0f;
        }

        private float trickWait;
        private int hints;
        private bool hinting;

        private void UpdateAir(float dt)
        {
            if (car.GroundedWheels == 0)
            {
                airTime += dt;
                trickWait = 0.7f;
                return;
            }
            if (airTime > 0.55f && Mathf.Abs(car.Speed) > 6f)
                AddToChain("AIR " + airTime.ToString("F1") + "s", airTime * 140f, true);
            if (mission != null && airTime > 0.35f) missionCount += airTime;
            if (airTime > 0.8f) ShakePizza(airTime * 0.05f);
            airTime = 0f;
            // A trick counts once the car stands on its wheels again.
            if (trickWait <= 0f) return;
            trickWait -= dt;
            if (car.GroundedWheels < 2 || car.transform.up.y < 0.5f) return;
            trickWait = 0f;
            int flips = Turns(car.FlipDegrees), rolls = Turns(car.RollDegrees);
            if (flips + rolls == 0)
            {
                // Not all the way around, but it still looked good.
                if (car.TiltPeak > 40f) AddToChain("AIR STYLE", Mathf.Round(car.TiltPeak) * 3f, true);
                return;
            }
            string name = flips > 0 ? (car.FlipDegrees < 0f ? "BACKFLIP" : "FRONT FLIP") : "BARREL ROLL";
            int count = flips > 0 ? flips : rolls, points = 600 * (flips + rolls) * (flips + rolls);
            AddToChain(name + (count > 1 ? " x" + count : ""), points, true);
            car.AddNitro(0.35f);
            CarAudio.Fanfare();
            if (!Talking) ShowBanner(name + (count > 1 ? " x" + count : "") + "!", (flips > 0 && rolls > 0 ? "With a roll on top   +" : "Clean landing   +") + points.ToString("N0"), 2f, Say.Small);
        }

        private static int Turns(float degrees) => Mathf.FloorToInt((Mathf.Abs(degrees) + 80f) / 360f);

        private float crashRest;

        /// <summary>
        /// Counted when the other car has been left behind, not while still beside it: by then it is
        /// certain that it really was a miss. Nothing counts right after a crash.
        /// </summary>
        private void UpdateNearMisses()
        {
            crashRest -= Time.deltaTime;
            float now = Time.time;
            foreach (TrafficCar other in traffic.Cars)
            {
                if (other.Wrecked || other.NearMissCooldown > 0f || crashRest > 0f || now - other.TouchedAt < 2f) { other.PassedAt = 0f; continue; }
                Vector3 local = car.transform.InverseTransformPoint(other.transform.position);
                bool beside = Mathf.Abs(local.z) < 2f && Mathf.Abs(local.x) < 3.1f && Mathf.Abs(local.y) < 1.5f;
                if (beside && Mathf.Abs(car.Speed) > 14f && (car.Body.linearVelocity - other.Body.linearVelocity).sqrMagnitude > 25f) other.PassedAt = now;
                if (other.PassedAt <= 0f || now - other.PassedAt < 0.22f) continue;
                other.PassedAt = 0f;
                other.NearMissCooldown = 5f;
                AddToChain("NEAR MISS", 90f, true);
            }
        }

        private void OnCrashed(float change, Vector3 position, Collision collision)
        {
            Rigidbody other = collision.rigidbody;
            bool vehicle = other != null && (other.GetComponent<TrafficCar>() != null || other.GetComponent<Rival>() != null || other.GetComponent<PoliceCar>() != null);
            SmashProp prop = other != null ? other.GetComponent<SmashProp>() : null;
            CarAudio.Crash(vehicle ? HitKind.Car : prop != null ? prop.Sound : other != null ? HitKind.Wood
                : Mathf.Abs(collision.GetContact(0).normal.y) > 0.6f ? HitKind.Ground : HitKind.Wall, change);
            if (car.Empty) return; // somebody drove into it while the player was away
            crashRest = 1.2f;
            chaseCamera.Jolt(change * 0.07f);
            ShakePizza(change * 0.022f);
            if (change > 11f && Beamer.Core.GameSettings.SlowMotion.Value == 1) hitStop = Mathf.Min(0.18f + change * 0.008f, 0.45f);
            if (collision.rigidbody != null && collision.rigidbody.GetComponent<TrafficCar>() != null)
            {
                if (!police.AtFault(collision.rigidbody)) return;
                AddToChain("TRAFFIC HIT", 60f + change * 15f, true, true);
                if (change > 2.5f) police.Report("Cars hit", 0.34f, "Hit and run.");
            }
            else if (change > 5f) AddToChain(change > 11f ? "HUGE CRASH" : "CRASH", change * 12f, true, true);
        }

        private void OnCrushed(TrafficCar flat)
        {
            CarAudio.Crash(HitKind.Car, 5f);
            chaseCamera.Jolt(0.18f);
            Fx.Sparks(flat.transform.position + Vector3.up, Vector3.up * 2f, 8);
            AddToChain("CAR CRUSHED", 150f, true, true);
            police.Report("Cars crushed", 0.45f, "You drove over a car.");
        }

        private void OnPartLost(string part) => AddToChain("LOST " + part, 40f, false, true);

        private void OnSmashed(SmashProp prop, int points)
        {
            CarAudio.Crash(prop.Sound, prop.Breakaway ? 1.5f : Mathf.Clamp(Mathf.Abs(car.Speed) * 0.22f, 2f, 6.5f));
            if (!prop.Breakaway)
            {
                chaseCamera.Jolt(0.12f);
                ShakePizza(points * 0.0003f);
            }
            if (prop.DisplayName == "PIN") CountPin();
            AddToChain(prop.DisplayName, points, true, true);
            if (!prop.Breakaway) police.Report("City property smashed", 0.05f, "You are taking the city apart.");
            if (Current == Activity.Smash && !CountingDown || mission != null && mission.Goal == Goal.Smash) checkpoint++;
        }

        // ---- gas station ----

        private void UpdatePump(float dt)
        {
            if (!CityBuilder.AtPump(car.transform.position)) { pumpTime = 0f; filling = false; return; }
            if (car.FuelFraction < 0.98f) filling = true; // then keep going until it is really full
            if (!filling && car.Health >= 0.99f && car.Overheat <= 0f) { pumpTime = 0f; return; }
            if (Mathf.Abs(car.Speed) > 1.5f) { Prompt = "Stop here to refuel and repair"; pumpTime = 0f; return; }
            pumpTime += dt;
            Prompt = "Refuelling and repairing...";
            car.Refuel(10.5f * dt);
            car.Cool(12f * dt);
            if (filling && car.FuelFraction >= 0.999f) { filling = false; CarAudio.Chime(); }
            if (police.Stars > 0) { Prompt = filling ? "Refuelling. No repairs while the police are after you" : "No repairs while the police are after you"; return; }
            if (pumpTime < 1.5f || car.Health > 0.99f) return;
            damage.Repair();
            CarAudio.Chime();
        }

        // ---- activities ----

        private bool Near(Vector3 marker)
        {
            Vector3 offset = car.transform.position - marker;
            offset.y = 0f;
            return offset.sqrMagnitude < 5f * 5f && Mathf.Abs(car.Speed) < 16f;
        }

        private void UpdateActivity(float dt)
        {
            bool action = Beamer.Input.DriveInput.ActionPressed;
            if (Current == Activity.None && (police.Stars > 0 || police.Known))
            {
                foreach (EventStart start in starts) if (Near(start.Position)) Prompt = "Lose the police first";
                return;
            }
            if (UpdateNeighbors(action)) return;
            if (Current == Activity.None)
            {
                foreach (EventStart start in starts)
                {
                    // The ring marks the spot from afar; from inside it would only tint the whole screen.
                    bool near = Near(start.Position);
                    start.Beacon.SetActive(!near);
                    if (!near) continue;
                    Prompt = "Press E: " + Describe(start.Kind);
                    if (!action) continue;
                    Begin(start.Kind, start.Position, start.Yaw);
                    return;
                }
                return;
            }

            if (countdown > 0f)
            {
                countdown -= dt;
                int count = Mathf.CeilToInt(countdown);
                if (count != lastCount)
                {
                    lastCount = count;
                    if (count > 0) { CarAudio.Beep(); ShowBanner(count.ToString(), "", 1f, Say.Now); }
                    else { CarAudio.Chime(); ShowBanner("GO!", "", 1f, Say.Now); }
                }
                if (countdown > 0f) return;
                car.HoldBrakes = false;
                if (Current == Activity.Race) rival.Go();
            }

            if (Beamer.Input.DriveInput.ActionHeld) { Finish(false); return; }
            switch (Current)
            {
                case Activity.Race: UpdateRace(dt); break;
                case Activity.Delivery: UpdateDelivery(dt); break;
                case Activity.Mission: UpdateMission(dt); break;
                case Activity.Smash: UpdateTimed(dt, checkpoint + " SMASHED"); break;
                default: UpdateTimed(dt, Mathf.RoundToInt(trialPoints).ToString("N0") + " DRIFT POINTS"); break;
            }
        }

        private static string Describe(Activity kind)
        {
            if (kind == Activity.Race)
            {
                float time = PlayerPrefs.GetFloat(BestRaceKey, 0f);
                return "STREET RACE" + (time > 0f ? "   best " + FormatTime(time) : "   gold 1:02");
            }
            string key = kind == Activity.Smash ? BestSmashKey : kind == Activity.Drift ? BestDriftKey : BestTipsKey;
            int best = PlayerPrefs.GetInt(key, 0);
            if (kind == Activity.Smash) return "SMASH RUSH" + (best > 0 ? "   best " + best : "   gold 50") + "   you can't take damage";
            if (kind == Activity.Drift) return "DRIFT TRIAL" + (best > 0 ? "   best " + best.ToString("N0") : "   gold " + DriftGold.ToString("N0"));
            return "PIZZA DELIVERY" + (best > 0 ? "   best tips $" + best : "   5 stops, keep them hot");
        }

        /// <summary>Beeps once a second when the clock is nearly out.</summary>
        private void TickClock()
        {
            int left = Mathf.CeilToInt(ActivityTime);
            if (left == lastCount) return;
            lastCount = left;
            if (left <= 5 && left > 0) CarAudio.Beep();
        }

        private void Begin(Activity activity, Vector3 position, float yaw)
        {
            Beamer.Input.DriveInput.ForgetHolds();
            Current = activity;
            checkpoint = 0;
            trialPoints = 0f;
            ActivityTime = activity == Activity.Smash ? SmashSeconds : activity == Activity.Drift ? DriftSeconds : 0f;
            ActivityInfo = "";
            routeTimer = 0f;
            car.Protected = activity == Activity.Smash; // smash away: nothing in this event can blow up the car
            countdown = 3f;
            lastCount = -1;
            car.PlaceAt(position + Vector3.up * 0.1f, Quaternion.Euler(0f, yaw, 0f));
            car.HoldBrakes = true;
            foreach (EventStart start in starts) start.Beacon.SetActive(false);
            if (activity == Activity.Race) BeginRace();
            else if (activity == Activity.Delivery) BeginDelivery();
        }

        private void BeginRace()
        {
            traffic.Racing = true;
            Vector3[] corners = Array.ConvertAll(Route, n => CityBuilder.Node(n.x, n.y));
            routeLength = (corners[0] - RaceStart).magnitude;
            for (int i = 1; i < corners.Length; i++) routeLength += (corners[i] - corners[i - 1]).magnitude;
            rival.PrepareRace(new Vector3(-RaceStart.x, 0f, RaceStart.z), corners);
            Leading = true;
            rivalDone = false;
            MoveCheckpoint();
        }

        private bool rivalDone;

        /// <summary>How far the player has come, measured the same way as the rival.</summary>
        private float PlayerProgress()
        {
            float left = (car.transform.position - Target).magnitude;
            for (int i = checkpoint + 1; i < Route.Length; i++)
                left += (CityBuilder.Node(Route[i].x, Route[i].y) - CityBuilder.Node(Route[i - 1].x, Route[i - 1].y)).magnitude;
            return (1f - left / routeLength) * (rival.Length - 60f);
        }

        private void MoveCheckpoint()
        {
            checkpointBeacon.SetActive(true);
            checkpointBeacon.transform.position = Target;
            routeTimer = 0f;
        }

        private void UpdateRace(float dt)
        {
            ActivityTime += dt;
            rival.PlayerProgress = PlayerProgress();
            Leading = !rival.Finished && rival.PlayerProgress >= rival.Progress;
            ActivityInfo = (Leading ? "1ST" : "2ND") + "   CHECKPOINT " + (checkpoint + 1) + " / " + Route.Length;
            if (rival.Finished && !rivalDone)
            {
                rivalDone = true;
                CarAudio.Thunk();
                ShowBanner("ACE FINISHED FIRST", "Keep going for the medal!", 2f, Say.Now);
            }
            Vector3 offset = car.transform.position - Target;
            offset.y = 0f;
            if (offset.sqrMagnitude > 9.5f * 9.5f) return;
            checkpoint++;
            if (checkpoint >= Route.Length)
            {
                checkpoint = Route.Length - 1;
                Finish(true);
                return;
            }
            CarAudio.Chime();
            car.AddNitro(0.15f);
            MoveCheckpoint();
        }

        private void UpdateTimed(float dt, string info)
        {
            ActivityTime -= dt;
            ActivityInfo = info;
            TickClock();
            if (ActivityTime <= 0f) Finish(true);
        }

        private void Finish(bool completed)
        {
            if (Current == Activity.Mission) { EndMission(false, "JOB CANCELLED", ""); return; }
            Activity ended = Current;
            Current = Activity.None;
            car.HoldBrakes = false;
            car.Protected = false;
            countdown = 0f;
            bool won = ended == Activity.Race && !rival.Finished;
            rival.Leave();
            traffic.Racing = false;
            checkpointBeacon.SetActive(false);
            foreach (EventStart start in starts) start.Beacon.SetActive(true);
            if (ended == Activity.Delivery) EndDelivery();
            if (!completed) { ShowBanner("EVENT CANCELLED", "", 2f, Say.Now); return; }

            CarAudio.Fanfare();
            if (ended == Activity.Race)
            {
                float best = PlayerPrefs.GetFloat(BestRaceKey, 0f);
                bool record = best <= 0f || ActivityTime < best;
                if (record) PlayerPrefs.SetFloat(BestRaceKey, ActivityTime);
                int medal = ActivityTime < 62f ? 3 : ActivityTime < 78f ? 2 : ActivityTime < 100f ? 1 : 0;
                if (won) { Score += 170; Earn(170); }
                Award(medal, FormatTime(ActivityTime) + (record ? "  NEW BEST" : "  best " + FormatTime(best)) + (won ? "   beat Ace +170" : "   Ace was faster"), won ? "1ST PLACE" : "2ND PLACE");
                if (medal > 0) GiveBlueprint("nitro", "", false);
            }
            else if (ended == Activity.Delivery) AwardTips();
            else if (ended == Activity.Drift)
            {
                int points = Mathf.RoundToInt(trialPoints), best = PlayerPrefs.GetInt(BestDriftKey, 0);
                if (points > best) PlayerPrefs.SetInt(BestDriftKey, points);
                int medal = points >= DriftGold ? 3 : points >= DriftGold * 6 / 10 ? 2 : points >= DriftGold / 4 ? 1 : 0;
                Award(medal, points.ToString("N0") + " points" + (points > best ? "  NEW BEST" : "  best " + best.ToString("N0")));
            }
            else
            {
                int best = PlayerPrefs.GetInt(BestSmashKey, 0);
                bool record = checkpoint > best;
                if (record) PlayerPrefs.SetInt(BestSmashKey, checkpoint);
                int medal = checkpoint >= 50 ? 3 : checkpoint >= 30 ? 2 : checkpoint >= 12 ? 1 : 0;
                Award(medal, checkpoint + " smashed" + (record ? "  NEW BEST" : "  best " + best));
                if (medal > 0) GiveBlueprint("armor", "", false);
            }
            PlayerPrefs.Save();
        }

        private void Award(int medal, string detail, string place = "")
        {
            string[] names = { "FINISHED", "BRONZE!", "SILVER!", "GOLD!" };
            Score += 330 * medal;
            Earn(330 * medal);
            if (Score > BestScore)
            {
                BestScore = Score;
                PlayerPrefs.SetInt(BestScoreKey, BestScore);
            }
            car.AddNitro(1f);
            ShowBanner(place.Length == 0 ? names[medal] : medal > 0 ? place + "  " + names[medal] : place, detail + (medal > 0 ? "   +" + 330 * medal : ""), 5f, Say.Normal, "result");
        }

        public static string FormatTime(float seconds)
        {
            seconds = Mathf.Max(0f, seconds);
            int minutes = (int)(seconds / 60f);
            return minutes + ":" + (seconds - minutes * 60f).ToString("00.0", System.Globalization.CultureInfo.InvariantCulture);
        }

        private GameObject CreateBeacon(string label, Vector3 position, float radius, float height, Color color)
        {
            const int sides = 24;
            Vector3[] vertices = new Vector3[(sides + 1) * 2];
            Color[] colors = new Color[vertices.Length];
            int[] triangles = new int[sides * 6];
            for (int i = 0; i <= sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides;
                Vector3 rim = new Vector3(Mathf.Cos(a) * radius, 0.05f, Mathf.Sin(a) * radius);
                vertices[i * 2] = rim;
                vertices[i * 2 + 1] = rim + Vector3.up * height;
                colors[i * 2] = new Color(color.r, color.g, color.b, 0.32f);
                colors[i * 2 + 1] = new Color(color.r, color.g, color.b, 0f);
                if (i == sides) break;
                int t = i * 6, v = i * 2;
                triangles[t] = v; triangles[t + 1] = v + 1; triangles[t + 2] = v + 2;
                triangles[t + 3] = v + 2; triangles[t + 4] = v + 1; triangles[t + 5] = v + 3;
            }
            Mesh mesh = new Mesh { name = label, vertices = vertices, colors = colors, uv = new Vector2[vertices.Length], triangles = triangles };
            mesh.RecalculateBounds();
            GameObject go = new GameObject(label + " Beacon");
            go.transform.SetParent(transform, false);
            go.transform.position = position;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer view = go.AddComponent<MeshRenderer>();
            view.sharedMaterial = CityKit.LoadMaterial("Beacon");
            view.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }
    }
}
