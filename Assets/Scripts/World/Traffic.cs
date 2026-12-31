using System.Collections.Generic;
using UnityEngine;

namespace Beamer.World
{
    /// <summary>Spawns the moving and parked cars.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public sealed partial class TrafficManager : MonoBehaviour
    {
        public readonly List<TrafficCar> Cars = new List<TrafficCar>();
        private readonly List<TrafficCar> parkedCars = new List<TrafficCar>();
        public IReadOnlyList<TrafficCar> Parked => parkedCars;
        public IReadOnlyList<TrafficCar> InTowns => townCars;
        /// <summary>Police cars with their sirens on. Everybody makes way for them.</summary>
        public static readonly List<Transform> Sirens = new List<Transform>();

        /// <summary>A car that is driving through a junction, or waiting at the line because somebody is in its way.</summary>
        private sealed class Claim { public TrafficCar Car; public int In, Out; public float Since, Until; public bool Entered; }
        private readonly Dictionary<int, List<Claim>> junctions = new Dictionary<int, List<Claim>>();
        private bool racing;
        private int essentialFrom = int.MaxValue; // the cars under the jump always stay

        private void ShowParked()
        {
            bool show = Beamer.Core.GameSettings.ParkedCars.Value == 1;
            foreach (TrafficCar car in townCars) if (car != null && car.gameObject.activeSelf != show) car.gameObject.SetActive(show);
            if (away) return;
            for (int i = 0; i < parkedCars.Count && i < essentialFrom; i++)
                if (parkedCars[i].gameObject.activeSelf != show) parkedCars[i].gameObject.SetActive(show);
        }

        /// <summary>During a race only a fifth of the usual traffic is on the road.</summary>
        public bool Racing
        {
            get => racing;
            set { if (racing == value) return; racing = value; MatchSettings(); }
        }
        /// <summary>True while the city is blown up: nobody drives and nobody respawns.</summary>
        public bool Frozen { get; set; }
        public Beamer.Vehicle.CubeCarController Player { get; private set; }

        public void Initialize(Beamer.Vehicle.CubeCarController player)
        {
            Player = player;
            Sirens.Clear();
            player.Moved += MakeRoom;
            Random.InitState(11);
            MatchSettings();
            Beamer.Core.GameSettings.Changed += MatchSettings;

            Vector3 lot = CityBuilder.ParkingLot;
            for (int row = -1; row <= 1; row += 2)
                for (int n = 0; n < 11; n++)
                    if (Random.value < 0.6f)
                        ParkOne(lot + new Vector3(-15f + n * 3f, 0.08f, row * 12f), row > 0 ? 0f : 180f);
            foreach (Pose drive in CityBuilder.Driveways) ParkOne(drive.position, drive.rotation.eulerAngles.y);
            essentialFrom = parkedCars.Count;
            foreach (Pose junk in CityBuilder.JunkCars) ParkOne(junk.position, junk.rotation.eulerAngles.y);
            ShowParked();
        }

        private bool away;

        /// <summary>The player has left for another city: nobody drives and nothing is drawn here until they are back.</summary>
        public void SetAway(bool value)
        {
            if (away == value) return;
            away = value;
            foreach (TrafficCar car in parkedCars) car.gameObject.SetActive(!value);
            // The ones that are already out on the highways stay there.
            foreach (TrafficCar car in Cars)
            {
                if (car.Wild) continue;
                car.gameObject.SetActive(!value);
                if (!value) car.PlaceOnRoad(45f, false);
            }
            if (value) { junctions.Clear(); return; }
            MatchSettings();
        }

        /// <summary>Keeps the share of crazy drivers at what the settings ask for, and at least one.</summary>
        public bool WantsCrazy(TrafficCar asking)
        {
            float share = Beamer.Core.GameSettings.CrazyShare;
            if (share <= 0f || Cars.Count == 0) return false;
            int others = 0;
            foreach (TrafficCar car in Cars) if (car != asking && car.Crazy) others++;
            return others < Mathf.Max(1, Mathf.RoundToInt(Cars.Count * share));
        }

        private void ParkOne(Vector3 position, float yaw)
        {
            TrafficCar car = Create(parkedCars.Count, true);
            car.Park(position, yaw);
            parkedCars.Add(car);
        }

        /// <summary>Whether two ways through a junction get in each other's way. Directions count clockwise from north.</summary>
        private static bool Conflict(int inA, int outA, int inB, int outB)
        {
            if (inA == inB) return false; // one behind the other
            if (outA == outB) return true;
            int turnA = (outA - inA + 4) % 4, turnB = (outB - inB + 4) % 4; // 0 straight on, 1 right, 3 left
            if ((inA - inB + 4) % 4 == 2) return turnA == 3 || turnB == 3; // oncoming: only a left turn cuts across
            return turnA != 1 && turnB != 1;
        }

        /// <summary>
        /// Asks to drive through a junction. Granted when nobody on a crossing path is in it, nobody has waited much longer,
        /// and there is room on the other side, so nobody ends up standing in the middle.
        /// </summary>
        public bool TryEnter(TrafficCar car, int x, int z, int way, int exit)
        {
            int key = x * 16 + z;
            if (!junctions.TryGetValue(key, out List<Claim> claims)) junctions[key] = claims = new List<Claim>();
            float now = Time.time;
            claims.RemoveAll(c => c.Car == null || c.Car.Wrecked || now > c.Until);
            Claim mine = claims.Find(c => c.Car == car);
            if (mine == null) claims.Add(mine = new Claim { Car = car, In = way, Out = exit, Since = now });
            if (mine.Entered) return true;
            mine.In = way;
            mine.Out = exit;
            mine.Until = now + 0.6f; // forgotten unless it keeps asking
            foreach (Claim other in claims)
            {
                if (other == mine || !Conflict(way, exit, other.In, other.Out)) continue;
                if (other.Entered || (now - other.Since > 4f && other.Since < mine.Since)) return false;
            }
            if (!RoomBehind(car, x, z, exit)) { mine.Since = now; return false; }
            mine.Entered = true;
            mine.Until = now + 9f;
            return true;
        }

        private bool RoomBehind(TrafficCar car, int x, int z, int exit)
        {
            Vector3 way = TrafficCar.Way(exit), start = TrafficCar.ExitPoint(x, z, exit);
            bool Blocks(Vector3 position, Vector3 velocity)
            {
                Vector3 offset = position - start;
                float along = Vector3.Dot(offset, way);
                return along > -5f && along < 8f && Mathf.Abs(Vector3.Dot(offset, Vector3.Cross(Vector3.up, way))) < 2.2f && velocity.sqrMagnitude < 4f;
            }
            foreach (TrafficCar other in Cars)
                if (other != car && Blocks(other.transform.position, other.Body.linearVelocity)) return false;
            return !Blocks(Player.transform.position, Player.Body.linearVelocity);
        }

        /// <summary>For cars at a stop sign: is anyone coming who does not have to stop?</summary>
        public bool CrossTraffic(TrafficCar car, int x, int z)
        {
            foreach (TrafficCar other in Cars)
                if (other != car && other.ComesThrough(x, z)) return true;
            Vector3 offset = CityBuilder.Node(x, z) - Player.transform.position;
            float distance = offset.magnitude;
            return distance > 8f && distance < 45f && Vector3.Dot(Player.Body.linearVelocity, offset / distance) > 7f
                && Mathf.Min(Mathf.Abs(offset.x), Mathf.Abs(offset.z)) < 8f;
        }

        public void Leave(TrafficCar car)
        {
            foreach (List<Claim> claims in junctions.Values) claims.RemoveAll(c => c.Car == car);
        }

        public void Blast(Vector3 origin, float from, float to)
        {
            foreach (TrafficCar car in Cars) car.Blast(origin, from, to);
            foreach (TrafficCar car in parkedCars) car.Blast(origin, from, to);
            foreach (TrafficCar car in townCars) if (car != null) car.Blast(origin, from, to);
        }

        /// <summary>Repairs everything and spreads the moving cars out again.</summary>
        public void ResetCars()
        {
            junctions.Clear();
            if (away) return;
            crossings.Clear();
            foreach (TrafficCar car in Cars) { car.gameObject.SetActive(true); car.PlaceOnRoad(45f, false); }
            foreach (TrafficCar car in parkedCars) car.ParkAgain();
            foreach (TrafficCar car in townCars) if (car != null) car.ParkAgain();
        }

        /// <summary>A barrel went off next to them.</summary>
        public void Shove(Vector3 centre)
        {
            foreach (TrafficCar car in Cars) if (car.gameObject.activeSelf) car.Shove(centre);
            foreach (TrafficCar car in townCars) if (car != null) car.Shove(centre);
            foreach (TrafficCar car in parkedCars) if (car.gameObject.activeSelf) car.Shove(centre);
        }

        private void OnDestroy()
        {
            Beamer.Core.GameSettings.Changed -= MatchSettings;
            if (Player != null) Player.Moved -= MakeRoom;
        }

        /// <summary>The player was put down somewhere: cars standing there have to go.</summary>
        private void MakeRoom()
        {
            if (Frozen || Player.Swapping) return;
            Survey();
            foreach (TrafficCar car in Cars)
            {
                if (!car.gameObject.activeSelf || (car.transform.position - Player.transform.position).sqrMagnitude > 11f * 11f) continue;
                if (car.Wild) car.PlaceInWild(); else car.PlaceOnRoad(45f, false);
            }
        }

        /// <summary>Adds or removes moving cars until there are as many as the settings menu asks for.</summary>
        private void MatchSettings()
        {
            ShowParked();
            if (away) { ThinOut(); return; }
            int wanted = Beamer.Core.GameSettings.TrafficCount;
            if (racing) wanted = Mathf.CeilToInt(wanted / 5f);
            while (Cars.Count > wanted)
            {
                Leave(Cars[Cars.Count - 1]);
                Destroy(Cars[Cars.Count - 1].gameObject);
                Cars.RemoveAt(Cars.Count - 1);
            }
            while (Cars.Count < wanted)
            {
                TrafficCar car = Create(Cars.Count, false);
                Cars.Add(car);
                car.PlaceOnRoad(45f, false);
            }
        }

        private TrafficCar Create(int index, bool parked)
        {
            string kind = Random.value < 0.5f ? "C_Sedan" : Random.value < 0.6f ? "C_Hatch" : "C_Van";
            int variant = Random.Range(0, CityKit.Variants);
            GameObject go = CityKit.Spawn(kind, variant, Vector3.down * 20f, Quaternion.identity, transform);
            go.name = (parked ? "Parked " : "Traffic ") + index;
            TrafficCar car = go.AddComponent<TrafficCar>();
            car.Kind = kind;
            car.PaintSwatch = (Swatch)((int)Swatch.CarPaint + 32 * variant);
            car.Initialize(this);
            Occlusion.Watch(go);
            return car;
        }
    }

    /// <summary>Drives lane to lane around the grid until something hits it hard; after that it is just physics.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // statics are reset by hand at start-up
    public sealed partial class TrafficCar : MonoBehaviour
    {
        private static readonly Vector3[] Directions = { Vector3.forward, Vector3.right, Vector3.back, Vector3.left };
        private static PhysicsMaterial rolling;
        private static PhysicsMaterial sliding, skating;
        private float slideTime, smokeTimer;

        private readonly Queue<Vector3> path = new Queue<Vector3>();
        private readonly RaycastHit[] hits = new RaycastHit[6];
        private TrafficManager manager;
        private Rigidbody body;
        private BoxCollider box;
        private MeshFilter filter;
        private Mesh cleanMesh;
        private Mesh dentedMesh;
        private Vector3[] cleanVertices;
        private Vector3[] dentedVertices;
        private int nodeX, nodeZ, direction;
        private int junctionX, junctionZ, junctionDirection;
        private bool junctionAhead, entered;
        private float waited, recycleTimer;
        private Vector3 from; // start of the piece of road being driven now
        private float gap, blockerSpeed, stuckTime, avoid, avoidTo, avoidLeft, pushUntil, honkTimer;
        private bool blockerStuck, blockerIsPlayer;
        private float fade = 1f;
        private bool fadingOut, belongsParked;
        private Vector3 parkPosition;
        private Quaternion parkTurn;
        private float cruise;
        private float speed;
        private float blockedTime;
        private float wreckTime;
        private int tick;
        private bool obstacle;
        private bool parked, farAway;
        private bool runsJunction, turnsNext;
        private float moodTime, mood = 1f, sway;

        /// <summary>0 for sensible drivers, 1 for erratic, 2 for chaos.</summary>
        private static int Chaos => RushHour ? 2 : Mathf.Max(0, Beamer.Core.GameSettings.TrafficStyle.Value - 1);
        /// <summary>Like Chaos, but the few crazy drivers are always at least erratic.</summary>
        private int Wild01 => crazy ? Mathf.Max(1, Chaos) : Chaos;
        /// <summary>Set by the pizza job for a while: everybody drives like crazy.</summary>
        public static bool RushHour { get; set; }

        /// <summary>Erratic drivers change their mind every few seconds: they race, dawdle, brake for nothing and wander across the lane.</summary>
        private float Mood()
        {
            int style = Beamer.Core.GameSettings.TrafficStyle.Value, wild = Wild01;
            if (wild == 0) { sway = 0f; return style == 0 ? 0.75f : 1f; }
            moodTime -= Time.fixedDeltaTime;
            if (moodTime <= 0f)
            {
                float roll = Random.value;
                bool brakeCheck = roll < 0.07f * wild;
                mood = brakeCheck ? 0.05f : roll < 0.3f ? 0.6f : Random.Range(1.1f, wild == 1 ? 1.6f : 2.1f);
                moodTime = brakeCheck ? Random.Range(0.6f, 1.3f) : Random.Range(1.5f, 4.5f);
                sway = Random.Range(0f, wild == 1 ? 1.1f : 2.3f);
            }
            return mood;
        }

        public string Kind { get; set; }
        public Swatch PaintSwatch { get; set; }
        /// <summary>What it looked like when it was new.</summary>
        public Mesh Shape => cleanMesh;
        public float HalfLength => box.size.z * 0.5f;
        public bool Stealable => !Wrecked && !fadingOut && fade >= 1f && squash >= 1f;
        /// <summary>Somebody sits in it.</summary>
        public bool Driven => !belongsParked && !DriverOut;
        /// <summary>The driver stands next to it and phones.</summary>
        public bool DriverOut { get; set; }
        /// <summary>Stands still because the player is at its door.</summary>
        public bool HeldUp { get; set; }
        private bool taken;

        /// <summary>The player drives it now, so it is gone from here. A new one turns up later, where nobody sees it.</summary>
        public void Taken()
        {
            HeldUp = false;
            FadeOut();
            taken = true;
            fade = 0.001f;
            CityKit.Fade(View, 0f);
        }

        public bool Wrecked { get; private set; }
        public Rigidbody Body => body;
        /// <summary>Used by the scoring to count each near miss once.</summary>
        public float NearMissCooldown { get; set; }
        /// <summary>When the player was last close beside this car at speed, 0 while there is nothing to score.</summary>
        public float PassedAt { get; set; }
        public float TouchedAt { get; private set; } = -99f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { rolling = sliding = skating = null; RushHour = false; }

        public void Initialize(TrafficManager owner)
        {
            manager = owner;
            filter = GetComponent<MeshFilter>();
            cleanMesh = filter.sharedMesh;
            if (rolling == null)
            {
                rolling = new PhysicsMaterial("Rolling") { dynamicFriction = 0f, staticFriction = 0f, frictionCombine = PhysicsMaterialCombine.Minimum };
                sliding = new PhysicsMaterial("Sliding") { dynamicFriction = 0.55f, staticFriction = 0.6f };
                skating = new PhysicsMaterial("Skating") { dynamicFriction = 0.2f, staticFriction = 0.2f, frictionCombine = PhysicsMaterialCombine.Minimum };
            }
            box = gameObject.AddComponent<BoxCollider>();
            Bounds b = cleanMesh.bounds;
            box.center = b.center + Vector3.up * 0.04f;
            box.size = new Vector3(b.size.x - 0.1f, b.size.y - 0.08f, b.size.z - 0.1f);
            body = gameObject.AddComponent<Rigidbody>();
            body.mass = 1050f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.centerOfMass = new Vector3(0f, 0.45f, 0f);
            body.angularDamping = 0.8f;
            style = DriverStyle.Pick();
            cruise = Random.Range(9.8f, 12f) * style.Pace;
            highway = Random.Range(18f, 22f) * style.Pace;
            shift = Random.Range(-0.35f, 0.35f);
            tick = Random.Range(0, 6);
        }

        public void Park(Vector3 position, float yaw) => Park(position, Quaternion.Euler(0f, yaw, 0f));

        public void Park(Vector3 position, Quaternion turn)
        {
            parked = belongsParked = true;
            parkPosition = position;
            parkTurn = turn;
            box.sharedMaterial = sliding;
            Place(position, turn);
            body.Sleep();
        }

        public void ParkAgain()
        {
            Clean();
            Park(parkPosition, parkTurn);
            fade = 1f;
            CityKit.Fade(View, 1f);
        }

        private MeshRenderer view;
        private MeshRenderer View => view != null ? view : view = GetComponent<MeshRenderer>();
        private const float FadeSeconds = 1.3f;

        /// <summary>Wrecks dissolve after a while and come back somewhere else. Returns true while the car is on its way out.</summary>
        private bool UpdateFade()
        {
            if (fadingOut)
            {
                fade -= Time.fixedDeltaTime / FadeSeconds;
                CityKit.Fade(View, Mathf.Max(0f, fade));
                if (fade > 0f) return true;
                if (!belongsParked) Respawn();
                else if ((manager.Player.Place - parkPosition).sqrMagnitude > (taken ? 130f * 130f : 20f * 20f)) ParkAgain(); // until then it stays away
                return true;
            }
            if (fade >= 1f) return false;
            fade = Mathf.Min(1f, fade + Time.fixedDeltaTime / FadeSeconds);
            CityKit.Fade(View, fade);
            return false;
        }

        private void FadeOut()
        {
            fadingOut = true;
            manager.Leave(this);
            body.linearVelocity = Vector3.zero;
            body.isKinematic = true;
            box.enabled = false; // from now on others drive right through
        }

        private void Clean()
        {
            Wrecked = taken = HeldUp = DriverOut = false;
            holes = 0f;
            wreckTime = slideTime = 0f;
            body.angularDamping = 0.8f;
            crazy = manager.WantsCrazy(this);
            turning = cutIn = 0f;
            KeepLane();
            nextChange = Random.Range(8f, 100f);
            fadingOut = false;
            body.isKinematic = false;
            box.enabled = true;
            squash = 1f;
            transform.localScale = Vector3.one;
            body.constraints = RigidbodyConstraints.None;
            body.mass = 1050f;
            manager.Leave(this);
            filter.sharedMesh = cleanMesh;
            if (dentedMesh != null) Destroy(dentedMesh);
            dentedMesh = null;
        }

        /// <summary>Throws the car if the shockwave passed it in this step.</summary>
        public void Blast(Vector3 origin, float from, float to)
        {
            Vector3 offset = transform.position - origin;
            float distance = offset.magnitude;
            if (fadingOut || distance < from || distance >= to) return;
            Wrecked = true;
            parked = false;
            wreckTime = 0f;
            box.sharedMaterial = sliding;
            body.linearVelocity = offset.normalized * Random.Range(8f, 18f) + Vector3.up * Random.Range(10f, 20f);
            body.angularVelocity = Random.insideUnitSphere * 5f;
        }

        private void Place(Vector3 position, Quaternion rotation)
        {
            transform.SetPositionAndRotation(position, rotation);
            body.position = position;
            body.rotation = rotation;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }

        /// <summary>Restores the car and puts it on a random road, away from the player and other cars.</summary>
        public void PlaceOnRoad(float clearance, bool outOfSight = true)
        {
            Clean();
            LeaveWild();
            leaving = null;
            box.sharedMaterial = rolling;
            bool nearPlayer = Beamer.Core.GameSettings.TrafficArea.Value == 0;
            Vector3 position = Vector3.zero;
            float best = float.MaxValue;
            for (int attempt = 0; attempt < 40; attempt++)
            {
                int d = Random.Range(0, 4), x = Random.Range(0, CityBuilder.Blocks + 1), z = Random.Range(0, CityBuilder.Blocks + 1);
                if (!Inside(x, z, d)) continue;
                Vector3 p = CityBuilder.Node(x, z) + Directions[d] * Random.Range(16f, 50f)
                            + Right(d) * CityBuilder.LaneOffset + Vector3.up * 0.06f;
                // Lower is better: not on top of the player or another car, not popping up in view, and near the player if wanted.
                float distance = (p - manager.Player.Place).magnitude, penalty = 0f;
                if (distance < clearance) penalty += 1000f;
                if (!ClearOfCars(p)) penalty += 1000f;
                if (nearPlayer) penalty += Mathf.Max(0f, distance - NearDistance);
                if (outOfSight && distance < 140f && InView(p)) penalty += 400f;
                if (penalty >= best) continue;
                best = penalty;
                position = p;
                direction = d; nodeX = x; nodeZ = z;
                if (penalty <= 0f) break;
            }
            junctionAhead = entered = false;
            recycleTimer = stuckTime = avoid = avoidTo = avoidLeft = 0f;
            from = position;
            fade = 0f;
            CityKit.Fade(View, 0f);
            Step(ref nodeX, ref nodeZ, direction);
            path.Clear();
            path.Enqueue(EntryPoint(nodeX, nodeZ, direction));
            speed = cruise;
            blockedTime = 0f;
            Place(position, Quaternion.LookRotation(Directions[direction]));
        }

        private const float NearDistance = 140f, TooFar = 225f;

        private static bool InView(Vector3 p)
        {
            UnityEngine.Camera view = UnityEngine.Camera.main;
            if (view == null) return false;
            Vector3 v = view.WorldToViewportPoint(p);
            return v.z > 0f && v.x > -0.1f && v.x < 1.1f;
        }

        private bool ClearOfCars(Vector3 position)
        {
            foreach (TrafficCar other in manager.Cars)
                if (other != this && (other.transform.position - position).sqrMagnitude < 144f) return false;
            return true;
        }

        private static Vector3 Right(int d) => Directions[(d + 1) % 4];
        private const float TurnRoom = 12f; // turns begin and end this far from the middle, so they are wide enough to look relaxed
        private static Vector3 EntryPoint(int x, int z, int d) => CityBuilder.Node(x, z) - Directions[d] * TurnRoom + Right(d) * CityBuilder.LaneOffset;
        public static Vector3 Way(int d) => Directions[d];
        public static Vector3 ExitPoint(int x, int z, int d) => CityBuilder.Node(x, z) + Directions[d] * TurnRoom + Right(d) * CityBuilder.LaneOffset;

        private static void Step(ref int x, ref int z, int d)
        {
            x += Mathf.RoundToInt(Directions[d].x);
            z += Mathf.RoundToInt(Directions[d].z);
        }

        private static bool Inside(int x, int z, int d)
        {
            Step(ref x, ref z, d);
            return x >= 0 && z >= 0 && x <= CityBuilder.Blocks && z <= CityBuilder.Blocks;
        }

        private void ChooseTurn()
        {
            int next = direction;
            // Some leave the city where a highway starts.
            WildRoad gate = manager.Away ? null : TrafficManager.Gate(nodeX, nodeZ, out next);
            if (gate != null && (next == (direction + 2) % 4 || Random.value > 0.4f)) gate = null;
            for (int attempt = 0; attempt < 12 && gate == null; attempt++)
            {
                float roll = Random.value;
                next = (direction + (roll < 0.5f ? 0 : roll < 0.75f ? 1 : 3)) % 4;
                if (Inside(nodeX, nodeZ, next)) break;
                next = (direction + 1) % 4;
                if (!Inside(nodeX, nodeZ, next)) next = (direction + 3) % 4;
            }
            junctionX = nodeX; junctionZ = nodeZ; junctionDirection = direction;
            junctionAhead = true;
            entered = false;
            turnsNext = next != direction;
            runsJunction = Random.value < (crazy ? 0.75f : Chaos * 0.32f); // some do not care about red lights and stop signs
            waited = 0f;
            Vector3 start = EntryPoint(nodeX, nodeZ, direction), to = ExitPoint(nodeX, nodeZ, next);
            if (next != direction)
            {
                Vector3 a = Directions[direction];
                Vector3 corner = start + a * Vector3.Dot(to - start, a);
                for (int i = 1; i < 8; i++)
                {
                    float t = i / 8f;
                    path.Enqueue(Vector3.Lerp(Vector3.Lerp(start, corner, t), Vector3.Lerp(corner, to, t), t));
                }
            }
            path.Enqueue(to);
            direction = next;
            leaving = gate;
            if (gate != null) return;
            Step(ref nodeX, ref nodeZ, direction);
            path.Enqueue(EntryPoint(nodeX, nodeZ, direction));
        }

        private void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            NearMissCooldown -= dt;
            if (manager.Frozen) { if (road != null) body.useGravity = true; return; }
            if (UpdateFade() || parked) return;
            if (HeldUp && !Wrecked)
            {
                // Hard on the brakes, not from one moment to the next.
                speed = Mathf.MoveTowards(Vector3.Dot(body.linearVelocity, transform.forward), 0f, 9.5f * dt);
                Vector3 roll = transform.forward * speed;
                body.linearVelocity = new Vector3(roll.x, body.linearVelocity.y, roll.z);
                body.angularVelocity = Vector3.zero;
                return;
            }
            if (!belongsParked && KeepNearPlayer()) return;
            if (Wrecked || road == null && transform.position.y < -5f)
            {
                body.useGravity = true;
                if (transform.position.y < -45f) { FadeOut(); return; } // fell out of the world
                wreckTime += dt;
                Slide(dt);
                if (wreckTime > 8f && (body.linearVelocity.sqrMagnitude < 4f || wreckTime > 20f)) FadeOut();
                return;
            }

            if (road != null) { DriveWild(dt); return; }
            if (path.Count < 2 && leaving == null) ChooseTurn();
            Vector3 position = body.position;
            Vector3 piece = path.Peek() - from;
            piece.y = 0f;
            float length = Mathf.Max(0.01f, piece.magnitude), along = Vector3.Dot(position - from, piece / length);
            if (along > length - 1.3f)
            {
                from = path.Dequeue();
                if (entered && !junctionAhead && path.Count <= 1) { manager.Leave(this); entered = false; }
                if (path.Count == 0) { if (leaving != null) JoinHighway(); return; }
                piece = path.Peek() - from;
                piece.y = 0f;
                length = Mathf.Max(0.01f, piece.magnitude);
                along = Vector3.Dot(position - from, piece / length);
            }
            Vector3 way = piece / length, side = Vector3.Cross(Vector3.up, way);
            bool straight = length > 14f;
            float toJunction = junctionAhead ? Vector3.Dot(CityBuilder.Node(junctionX, junctionZ) - position, Directions[junctionDirection]) : 0f;

            // Simple drivers, and drivers nobody can see, look around less often.
            bool simple = Beamer.Core.GameSettings.TrafficBrain.Value == 0;
            if (++tick % (simple || farAway ? 14 : 6) == 0) obstacle = LookAhead();
            bool waiting = obstacle && speed < 0.6f && gap < 7f;
            blockedTime = waiting ? blockedTime + dt : Mathf.Max(0f, blockedTime - dt * 2f);
            stuckTime = waiting && blockerStuck ? stuckTime + dt : 0f;
            if (waiting && blockerQueued) { if (blockedTime > 45f && !InView(position)) FadeOut(); } // in a queue: just wait
            else if (waiting && simple && !blockerIsPlayer) { if (blockedTime > 9f && blockerStuck) FadeOut(); else if (blockedTime > 5f && !blockerStuck) { pushUntil = Time.time + 2f; blockedTime = 0f; } }
            else if (waiting) SolveBlockage(way, side, along, length, straight, toJunction, dt);

            // Swing out around something in the way, and back into the lane once past it.
            if (avoidTo != 0f)
            {
                avoidLeft -= speed * dt;
                if (avoidLeft <= 0f || !straight) avoidTo = 0f;
            }
            avoid = Mathf.MoveTowards(avoid, avoidTo, SwingRate * dt);
            UpdateYield(way, dt);

            if (crazy && straight) DriveCrazy(from + way * Mathf.Max(0f, along), way, side, length - along, dt);

            // Aim at a point a little further along the plan, also around the corner, so the car stays in its lane and turns in gently.
            if (!straight) { if (signal != 0 || hop != 0f) { signal = 0; hop = hopTo = Mathf.MoveTowards(hop, 0f, 3f * dt); } }
            else ChangeCityLane(way, side, length - along, dt);
            float drift = hop + (straight ? avoid + (avoidTo == 0f ? yield : 0f) : 0f);
            float fast = cruise * Mood() * (crazy ? 1.2f : 1f);
            if (Wild01 > 0 && straight && avoidTo == 0f && (!junctionAhead || toJunction > 28f))
                drift += Mathf.Sin(Time.time * 1.9f + cruise * 9f) * sway;
            if (straight) drift += shift + Mathf.Sin(Time.time * style.Beat + style.Phase) * style.Wander;
            Vector3 toTarget = AimAlong(along, length, way, 3.6f + speed * 0.5f) + side * drift - position;
            toTarget.y = 0f;
            float bend = Vector3.Angle(transform.forward, toTarget);

            float corner = style.Turn + Wild01 * 1.2f;
            float wanted = bend > (Wild01 > 0 ? 34f : 24f) || !straight ? corner : fast;
            // Off the gas in good time before a corner, instead of braking in the middle of it.
            if (straight && turnsNext && path.Count > 2) wanted = Mathf.Min(wanted, Mathf.Sqrt(corner * corner + 2f * 3.2f * Mathf.Max(0f, length - along)));
            if (avoidTo != 0f || Mathf.Abs(avoid) > 0.6f) wanted = Mathf.Min(wanted, crazy ? 13f : 6f);
            if (yield > 0.3f) wanted = Mathf.Min(wanted, 4.5f);
            wanted = ForSirens(KeepDistance(wanted, dt));
            if (junctionAhead) wanted = Mathf.Min(wanted, JunctionSpeed(toJunction));
            speed = Mathf.MoveTowards(speed, wanted, (wanted < speed ? style.Brake : style.Accel + Wild01 * 2f) * dt);

            Steer(toTarget, dt);
            Vector3 velocity = transform.forward * speed;
            velocity.y = Mathf.Min(body.linearVelocity.y, 0.5f);
            body.linearVelocity = velocity;
            body.angularVelocity = Vector3.zero;
        }

        private float turning; // degrees per second

        /// <summary>
        /// Turns the car along the arc that leads to a point, like front wheels do. How fast it turns changes gradually,
        /// so it leans into a corner and straightens out again instead of snapping round.
        /// </summary>
        private void Steer(Vector3 toTarget, float dt)
        {
            float distance = toTarget.magnitude;
            if (distance < 0.25f || speed < 0.05f) { turning = 0f; return; }
            Vector3 flat = new Vector3(toTarget.x, 0f, toTarget.z), nose = transform.forward;
            nose.y = 0f;
            float error = Vector3.SignedAngle(nose, flat, Vector3.up);
            float arc = 2f * speed / Mathf.Max(3f, distance) * Mathf.Sin(Mathf.Clamp(error, -90f, 90f) * Mathf.Deg2Rad) * Mathf.Rad2Deg * 1.15f;
            float most = Mathf.Min(82f, speed * 13f);
            turning = Mathf.MoveTowards(turning, Mathf.Clamp(arc, -most, most), 190f * dt);
            float pitch = road == null ? 0f : Mathf.Asin(Mathf.Clamp(toTarget.y / distance, -0.6f, 0.6f)) * -Mathf.Rad2Deg;
            float nowPitch = Mathf.DeltaAngle(0f, body.rotation.eulerAngles.x);
            body.MoveRotation(Quaternion.Euler(Mathf.MoveTowards(nowPitch, pitch, 60f * dt), body.rotation.eulerAngles.y + turning * dt, 0f));
        }

        /// <summary>The point this far along the plan, which may be a few corners further on.</summary>
        private Vector3 AimAlong(float along, float length, Vector3 way, float distance)
        {
            float left = distance + Mathf.Max(0f, along);
            if (left <= length) return from + way * left;
            Vector3 last = from;
            foreach (Vector3 point in path)
            {
                Vector3 piece = point - last;
                piece.y = 0f;
                float size = piece.magnitude;
                if (left <= size) return last + piece * (left / Mathf.Max(0.01f, size));
                left -= size;
                last = point;
            }
            return last;
        }

        // ---- the few who cannot wait ----

        private bool crazy;
        public bool Crazy => crazy;
        private float cutIn;

        /// <summary>
        /// Overtakes whatever is slow, also a queue at a red light, on the wrong side of the road if it must,
        /// and now and then swerves right in front of the player.
        /// </summary>
        private void DriveCrazy(Vector3 lane, Vector3 way, Vector3 side, float left, float dt)
        {
            cutIn -= dt;
            if (tick % 8 != 0) return;
            if (avoidTo != 0f)
            {
                // Do not pull back in while somebody is still beside it.
                if (avoidLeft < 3f && left > 14f && !Free(lane - way * 6f, way, side, 0f, 13f)) avoidLeft = 5f;
                return;
            }
            Rigidbody player = manager.Player.Body;
            Vector3 offset = player.position - transform.position;
            float across = Vector3.Dot(offset, side), ahead = Vector3.Dot(offset, way), theirs = Vector3.Dot(player.linearVelocity, way);
            if (cutIn <= 0f && left > 24f && speed > 4f && Mathf.Abs(across) > 1.8f && Mathf.Abs(across) < 8.5f)
            {
                bool following = theirs > 5f && ahead < -5f && ahead > -17f, meeting = theirs < -5f && ahead > 26f && ahead < 58f;
                if (following || meeting)
                {
                    cutIn = Random.Range(7f, 14f);
                    if (Random.value < 0.7f)
                    {
                        avoidTo = Mathf.Clamp(across + avoid, -6.4f, 2.7f);
                        avoidLeft = following ? 26f : 13f;
                        Beamer.Effects.CarAudio.Honk(offset.magnitude);
                        return;
                    }
                }
            }
            if (!obstacle || blockerSpeed > cruise * 0.75f || gap > 15f || left < 16f) return;
            float reach = Mathf.Min(gap + 12f, left);
            foreach (float way2 in Around)
            {
                if (!Free(lane, way, side, way2, reach + (way2 < 0f ? 12f : 0f))) continue;
                avoidTo = way2;
                avoidLeft = gap + 14f;
                pushUntil = Time.time + 1.2f;
                Beamer.Effects.CarAudio.Honk(offset.magnitude);
                return;
            }
        }

        private static readonly float[] Around = { -5.6f, 2.7f, -3.4f };

        /// <summary>Slows down behind whatever is ahead. The distance grows with speed, and everybody has their own idea of enough.</summary>
        private float KeepDistance(float wanted, float dt)
        {
            if (!obstacle) { standing = false; reversing = 0f; return wanted; }
            gap -= (speed - blockerSpeed) * dt; // between two looks
            if (reversing > 0f)
            {
                reversing -= dt;
                if (gap > 4.6f) reversing = 0f;
                return -1.5f;
            }
            bool still = blockerSpeed < 0.6f;
            if (avoidTo != 0f)
            {
                // Turned out far enough, the way is clear and it is no longer an obstacle.
                float left = gap - 1.1f;
                return left <= 0f ? 0f : Mathf.Min(wanted, crazy ? Mathf.Max(2.4f, Mathf.Sqrt(9f * left)) : 2.6f);
            }
            if (Time.time <= pushUntil && !blockerIsPlayer && !blockerStuck) return Mathf.Min(wanted, gap > 1.5f ? 1.8f : 0f);
            float need = blockerIsPlayer || blockerStuck ? Mathf.Max(3.4f, style.Gap + 0.7f) : style.Gap, room = gap - need;
            if (!still) { standing = false; return Mathf.Min(wanted, Mathf.Max(0f, blockerSpeed + room * 1.1f)); }
            // A clean stop, and then the foot stays on the brake until there is a good bit of room again.
            if (standing && room < 1.6f) return 0f;
            standing = room < 0.25f;
            return standing ? 0f : Mathf.Min(wanted, Mathf.Sqrt(2f * 3f * room));
        }

        private bool standing;
        private float reversing;
        /// <summary>How fast it moves over: slowly while cruising, with full lock from a standstill.</summary>
        private float SwingRate => obstacle && avoidTo != 0f ? 2.6f : Mathf.Clamp(speed, 0.5f, 5f) * 0.8f;

        /// <summary>Too close to steer out: back up a little first, if nobody is behind.</summary>
        private bool NeedsRoom(Vector3 way)
        {
            if (gap > 2.9f) return false;
            if (reversing <= 0f && Free(transform.position - way * (box.size.z * 0.5f + 4.6f), way, Vector3.zero, 0f, 3.2f)) reversing = 1.6f;
            return true;
        }

        private float yield;

        /// <summary>Lets a police car with its siren on through: over to the side of the road, and slowly.</summary>
        private void UpdateYield(Vector3 way, float dt)
        {
            if (tick % 6 == 0)
            {
                pullOver = false;
                giveWay = 99f;
                foreach (Transform siren in TrafficManager.Sirens)
                {
                    if (siren == null) continue;
                    Vector3 to = siren.position - transform.position;
                    float along = Vector3.Dot(to, way);
                    if (along < 26f && along > -45f && (to - way * along).sqrMagnitude < 81f) pullOver = true;
                    // One that comes across: stop before the spot where the two ways meet.
                    if (along < 0f || to.sqrMagnitude > 45f * 45f || !siren.TryGetComponent(out Rigidbody car)) continue;
                    Vector3 going = car.linearVelocity;
                    going.y = 0f;
                    float fast = going.magnitude;
                    if (fast < 3f) continue;
                    going /= fast;
                    float cross = way.x * going.z - way.z * going.x;
                    if (Mathf.Abs(cross) < 0.4f) continue;
                    float mine = (to.x * going.z - to.z * going.x) / cross, theirs = Vector3.Dot(way * mine - to, going);
                    if (mine > 4.5f && mine < 24f && theirs > -3f && theirs < fast * 2.5f) giveWay = Mathf.Min(giveWay, mine);
                }
            }
            yield = Mathf.MoveTowards(yield, pullOver ? road != null ? 1.3f : 2.3f : 0f, Mathf.Clamp(speed, 0.4f, 3f) * 0.8f * dt);
        }

        private bool pullOver;
        private float giveWay = 99f;
        private float ForSirens(float wanted) => giveWay > 90f ? wanted : Mathf.Min(wanted, Mathf.Sqrt(10f * Mathf.Max(0f, giveWay - 6f)));

        /// <summary>What kind of driver sits in a car. It never changes, so after a while you recognise them.</summary>
        private struct DriverStyle
        {
            public float Pace, Accel, Brake, Gap, Turn, React, Wander, Beat, Phase, Grip;

            public static DriverStyle Pick()
            {
                float roll = Random.value;
                DriverStyle s = roll < 0.22f ? new DriverStyle { Pace = 0.8f, Accel = 2.2f, Brake = 8f, Gap = 3.8f, Turn = 4.6f, React = 1.2f, Wander = 0.1f, Grip = 3f } // Sunday driver
                    : roll < 0.62f ? new DriverStyle { Pace = 1f, Accel = 3.4f, Brake = 11f, Gap = 2.5f, Turn = 5.5f, React = 0.5f, Wander = 0.08f, Grip = 4.5f } // everybody else
                    : roll < 0.84f ? new DriverStyle { Pace = 1.2f, Accel = 5.2f, Brake = 13f, Gap = 1.9f, Turn = 6.6f, React = 0.1f, Wander = 0.05f, Grip = 6f } // late for work
                    : new DriverStyle { Pace = 0.93f, Accel = 2.8f, Brake = 9.5f, Gap = 3f, Turn = 5f, React = 1.7f, Wander = 0.38f, Grip = 3.8f }; // on the phone
                s.Pace *= Random.Range(0.94f, 1.06f);
                s.Gap *= Random.Range(0.9f, 1.15f);
                s.React *= Random.Range(0.6f, 1.3f);
                s.Beat = Random.Range(0.45f, 0.9f);
                s.Phase = Random.Range(0f, 6.28f);
                return s;
            }
        }

        private DriverStyle style;
        private float highway, shift, greenTime;
        private bool blockerQueued;

        // ---- getting past a crash ----

        /// <summary>
        /// Standing in front of something. A wreck or a parked player: drive around it if a side is free, otherwise turn back.
        /// Another driver who is also waiting: one of the two creeps forward first.
        /// </summary>
        private void SolveBlockage(Vector3 way, Vector3 side, float along, float length, bool straight, float toJunction, float dt)
        {
            honkTimer -= dt;
            if (honkTimer <= 0f && blockedTime > 1.8f && (blockerIsPlayer || blockerStuck))
            {
                honkTimer = Random.Range(3f, 7f);
                Beamer.Effects.CarAudio.Honk((transform.position - manager.Player.Place).magnitude);
            }
            if (!blockerStuck)
            {
                if (blockerIsPlayer) return; // still rolling: wait and see
                if (blockedTime > 3f + GetHashCode() % 5 * 0.5f && path.Count > 2 || blockedTime > 12f)
                {
                    pushUntil = Time.time + 2f;
                    blockedTime = 0f;
                }
                return;
            }
            if (stuckTime > Patience && straight && avoidTo == 0f && reversing <= 0f && tick % 12 == 0 && !NeedsRoom(way))
            {
                // Squeeze past on the right, or use the other half of the road if nobody is coming.
                Vector3 lane = from + way * along;
                float reach = Mathf.Min(gap + 10f, length - along);
                if (Free(lane, way, side, 2.7f, reach)) StartAvoiding(2.7f);
                else if (Free(lane, way, side, -3.4f, reach + 14f)) StartAvoiding(-3.4f);
                else if (Free(lane, way, side, -6.2f, reach + 14f)) StartAvoiding(-6.2f);
            }
            if (stuckTime > 7f && avoidTo == 0f && junctionAhead && !entered && toJunction > 20f && toJunction < 60f) TurnBack(side);
            else if (stuckTime > 14f && (!InView(transform.position) || stuckTime > 30f)) FadeOut();
        }

        /// <summary>Seconds to stand behind something before pulling out: everybody takes a look first.</summary>
        private float Patience => 1.4f + style.React;

        private void StartAvoiding(float offset)
        {
            avoid += hop; // from where it is now
            KeepLane();
            avoidTo = offset;
            avoidLeft = gap + 11f;
            standing = false;
        }

        private static readonly Collider[] found = new Collider[12];

        private bool Free(Vector3 lane, Vector3 way, Vector3 side, float offset, float reach)
        {
            Vector3 centre = lane + side * offset + way * (reach * 0.5f + 1f) + Vector3.up * 0.9f;
            int count = UnityEngine.Physics.OverlapBoxNonAlloc(centre, new Vector3(1.15f, 0.5f, reach * 0.5f), found, Quaternion.LookRotation(way), ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Rigidbody other = found[i].attachedRigidbody;
                if (other == body || (other != null && other.mass < 500f)) continue;
                return false;
            }
            return true;
        }

        /// <summary>No way through: a U-turn into the other lane, back to where it came from.</summary>
        private void TurnBack(Vector3 side)
        {
            Vector3 ahead = Directions[junctionDirection];
            if (!Free(transform.position, ahead, side, -6.4f, 10f)) return;
            direction = (junctionDirection + 2) % 4;
            nodeX = junctionX;
            nodeZ = junctionZ;
            Step(ref nodeX, ref nodeZ, direction);
            Vector3 entry = EntryPoint(nodeX, nodeZ, direction), here = transform.position;
            Vector3 across = entry - here;
            across -= ahead * Vector3.Dot(across, ahead);
            across.y = 0f;
            path.Clear();
            from = here;
            path.Enqueue(here + ahead * 1.6f + across * 0.35f);
            path.Enqueue(here + ahead * 1.2f + across * 0.8f);
            path.Enqueue(here - ahead * 2.5f + across);
            path.Enqueue(entry);
            junctionAhead = entered = obstacle = false;
            manager.Leave(this);
            stuckTime = blockedTime = avoid = avoidTo = 0f;
            KeepLane();
            pushUntil = Time.time + 2f;
        }

        /// <summary>Moves a car that is out of sight and far away back to where the player is.</summary>
        private bool KeepNearPlayer()
        {
            recycleTimer += Time.fixedDeltaTime;
            if (recycleTimer < 2f) return false;
            recycleTimer = Random.Range(0f, 0.5f);
            farAway = (transform.position - manager.Player.Place).sqrMagnitude > 110f * 110f;
            float distance = (transform.position - manager.Player.Place).magnitude;
            if (road != null)
            {
                if (distance < 430f) return false;
                Respawn();
                return true;
            }
            if (Beamer.Core.GameSettings.TrafficArea.Value != 0) return false;
            // Out in the country every road is far away, so only move when that brings the car closer.
            Vector3 player = manager.Player.Place;
            float outside = Mathf.Max(0f, Mathf.Max(Mathf.Abs(player.x), Mathf.Abs(player.z)) - CityBuilder.HalfCity);
            if (distance < TooFar + outside) return false;
            PlaceOnRoad(70f);
            return true;
        }

        private int ExitDirection => direction; // set by ChooseTurn as soon as the junction is known

        /// <summary>True for a car that is about to cross this junction without having to stop there.</summary>
        public bool ComesThrough(int x, int z)
        {
            if (!junctionAhead || Wrecked || parked || junctionX != x || junctionZ != z || speed < 3f) return false;
            if (CityBuilder.JunctionAt(x, z) != CityBuilder.Junction.Stop || CityBuilder.HasStopSign(x, z, Directions[junctionDirection])) return false;
            return Vector3.Dot(CityBuilder.Node(x, z) - transform.position, Directions[junctionDirection]) < 32f;
        }

        /// <summary>How fast the car may still go, given the light, stop sign or other cars at the junction ahead.</summary>
        private float JunctionSpeed(float distance)
        {
            const float line = 15.4f; // the middle of the car is here when its nose is at the stop line
            if (distance < line - 1.6f) { junctionAhead = false; return float.MaxValue; }
            if (runsJunction) return float.MaxValue;
            float left = distance - line;
            float slowing = Mathf.Sqrt(Mathf.Max(0f, 2f * 4.5f * left));
            if (left > speed * speed / 9f + 3f) return slowing; // too far away to decide
            switch (CityBuilder.JunctionAt(junctionX, junctionZ))
            {
                case CityBuilder.Junction.Lights:
                    TrafficLights.Lamp lamp = TrafficLights.At(junctionX, junctionZ, junctionDirection % 2 == 0);
                    // On yellow, only stop if there is still room to do it.
                    bool go = lamp == TrafficLights.Lamp.Green || (lamp == TrafficLights.Lamp.Yellow && left < speed * speed / 14f);
                    if (!go) { greenTime = 0f; return slowing; }
                    // It takes some people a moment to notice that it is green.
                    greenTime += Time.fixedDeltaTime;
                    if (speed < 0.6f && greenTime < style.React) return slowing;
                    break;
                case CityBuilder.Junction.Stop when CityBuilder.HasStopSign(junctionX, junctionZ, Directions[junctionDirection]):
                    if (speed < 0.6f && left < 2f) waited += Time.fixedDeltaTime;
                    if (waited < 0.8f || (waited < 9f && manager.CrossTraffic(this, junctionX, junctionZ))) return slowing;
                    break;
            }
            if (!entered) entered = manager.TryEnter(this, junctionX, junctionZ, junctionDirection, ExitDirection);
            return entered ? float.MaxValue : slowing;
        }

        /// <summary>Finds the closest car ahead that matters, how far away it is, and whether it is going anywhere.</summary>
        private bool LookAhead()
        {
            Vector3 origin = transform.position + Vector3.up * 0.8f, forward = transform.forward;
            bool turning = road == null && path.Count > 2 && !junctionAhead;
            float nose = box.size.z * 0.5f, reach = nose + (turning ? 4f : 6f + speed * (road != null ? 1.25f : 0.9f));
            int count = UnityEngine.Physics.SphereCastNonAlloc(origin, 0.85f, forward, hits, reach, ~0, QueryTriggerInteraction.Ignore);
            gap = float.MaxValue;
            blockerQueued = blockerIsPlayer = blockerStuck = false;
            for (int i = 0; i < count; i++)
            {
                Rigidbody other = hits[i].rigidbody;
                if (other == null && hits[i].collider.gameObject.layer == Beamer.Game.Walker.Layer)
                {
                    // Somebody on foot: the player.
                    float near = Mathf.Max(0f, hits[i].distance + 0.85f - nose - 0.6f);
                    if (near >= gap) continue;
                    gap = near;
                    blockerSpeed = Mathf.Max(0f, Vector3.Dot(manager.Player.Motion, forward));
                    blockerIsPlayer = true;
                    blockerQueued = false;
                    blockerStuck = manager.Player.Motion.sqrMagnitude < 0.5f;
                    continue;
                }
                if (other == null || other == body || other.mass < 500f) continue;
                Vector3 offset = other.worldCenterOfMass - transform.position;
                if (Vector3.Dot(offset, forward) < 0.5f) continue;
                // Oncoming cars in their own lane are not in the way.
                if (Vector3.Dot(other.linearVelocity, forward) < -1.5f && Mathf.Abs(Vector3.Dot(offset, transform.right)) > 2f) continue;
                TrafficCar car = other.GetComponent<TrafficCar>();
                if (road != null && car != null && !car.Wrecked && Vector3.Dot(other.linearVelocity, forward) < -1.5f) continue; // meets it on the other side of a bend
                float distance = Mathf.Max(0f, hits[i].distance + 0.85f - nose);
                if (distance >= gap) continue;
                gap = distance;
                blockerSpeed = Mathf.Max(0f, Vector3.Dot(other.linearVelocity, forward));
                blockerIsPlayer = other == manager.Player.Body;
                // Somebody in front who is driving the same way is a queue, not a blockage.
                blockerQueued = car != null && !car.Wrecked && !car.parked && Vector3.Dot(car.transform.forward, forward) > 0.6f;
                blockerStuck = car != null ? car.Wrecked || car.parked : other.linearVelocity.sqrMagnitude < 1f;
            }
            // The player standing half in the lane: the feeler in the middle would miss a corner sticking out.
            Rigidbody mine = manager.Player.Body;
            if (mine.linearVelocity.sqrMagnitude < 4f)
            {
                Vector3 local = transform.InverseTransformPoint(mine.position), half = manager.Player.Spec.Half;
                float turn = Mathf.Abs(Vector3.Dot(manager.Player.transform.forward, forward)), wide = half.x * turn + half.z * (1f - turn), longer = half.z * turn + half.x * (1f - turn);
                float near = local.z - longer - nose;
                if (local.z > 0f && near < 9f && near < gap && Mathf.Abs(local.x) < 1.1f + wide && Mathf.Abs(local.y) < 2.5f)
                {
                    gap = Mathf.Max(0f, near);
                    blockerSpeed = Mathf.Max(0f, Vector3.Dot(mine.linearVelocity, forward));
                    blockerIsPlayer = true;
                    blockerQueued = false;
                    blockerStuck = mine.linearVelocity.sqrMagnitude < 1f;
                }
            }
            return gap < float.MaxValue;
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (collision.rigidbody != null && collision.rigidbody == manager.Player.Body) TouchedAt = Time.time;
            float change = collision.impulse.magnitude / body.mass;
            if (change < 1.8f || collision.rigidbody == null || fadingOut) return;
            // Two drivers who merely touch each other carry on.
            TrafficCar other = collision.rigidbody.GetComponent<TrafficCar>();
            if (other != null && change < 3.2f && !Wrecked && !parked) return;
            if (!Wrecked)
            {
                Wrecked = true;
                manager.Leave(this);
                box.sharedMaterial = sliding;
            }
            wreckTime = 0f;
            if (parked) parked = false;
            if (collision.rigidbody == manager.Player.Body && change > 2.5f) Launch(collision, change);
            Dent(collision, change);
        }

        /// <summary>
        /// The player hit it: it skates away, spins when hit off-centre and tips over its far wheels.
        /// The player keeps some of the lost speed, so a hit is a push through instead of a dead stop.
        /// </summary>
        private void Launch(Collision collision, float change)
        {
            slideTime = Mathf.Clamp(0.5f + change * 0.13f, 0.7f, 2.4f);
            box.sharedMaterial = skating;
            body.angularDamping = 0.25f;
            Vector3 contact = collision.GetContact(0).point, way = collision.impulse;
            way.y = 0f;
            if (way.sqrMagnitude < 0.01f) return;
            way.Normalize();
            if (Vector3.Dot(way, body.worldCenterOfMass - collision.rigidbody.worldCenterOfMass) < 0f) way = -way;
            float hit = Mathf.Min(change, 16f);
            Vector3 arm = contact - body.worldCenterOfMass;
            float spin = Mathf.Clamp(Vector3.Cross(arm, way).y + Random.Range(-0.45f, 0.45f), -1.6f, 1.6f); // no hit is perfectly centred
            // Hit from the side it tips more easily than from the front or back.
            float across = Mathf.Abs(Vector3.Dot(way, transform.right));
            body.AddForce(way * (hit * 0.28f) + Vector3.up * Mathf.Min(hit * 0.13f, 1.7f), ForceMode.VelocityChange);
            body.AddTorque(Vector3.Cross(Vector3.up, way) * (hit * Mathf.Lerp(0.07f, 0.24f, across)) + Vector3.up * (spin * hit * 0.14f), ForceMode.VelocityChange);
            collision.rigidbody.AddForce(way * (hit * 0.22f), ForceMode.VelocityChange);
        }

        private float holes;

        /// <summary>A bullet hit it. After a few the engine gives up, and after a few more it goes up in flames.</summary>
        public void Shot(Vector3 at, Vector3 push, float power)
        {
            if (fadingOut) return;
            float before = holes;
            holes += power;
            Beamer.Effects.Fx.Sparks(at, -push.normalized * 3f, 5);
            if (before < 1f && holes >= 1f && !Wrecked)
            {
                Wrecked = true;
                manager.Leave(this);
                box.sharedMaterial = sliding;
                wreckTime = 0f;
                parked = false;
                body.useGravity = true;
                for (int i = 0; i < 4; i++) Beamer.Effects.Fx.Smoke(transform.TransformPoint(0f, 0.9f, HalfLength - 0.5f), Vector3.up * 2f, 1.2f, new Color(0.3f, 0.3f, 0.32f, 0.7f));
            }
            if (Wrecked) body.AddForceAtPosition(push * 0.12f, at, ForceMode.VelocityChange);
            if (before >= 2.4f || holes < 2.4f) return;
            Vector3 middle = body.worldCenterOfMass;
            Beamer.Effects.Fx.Explosion(middle, 1.7f);
            Beamer.Effects.Fx.FireRing(middle, 13f, 1.4f);
            Beamer.Effects.CarAudio.Boom(0.7f);
            body.AddForce(Vector3.up * 7f + push.normalized * 2f, ForceMode.VelocityChange);
            body.AddTorque(Random.insideUnitSphere * 4f, ForceMode.VelocityChange);
            wreckTime = Mathf.Max(wreckTime, 2f);
        }

        private float squash = 1f;

        /// <summary>Flattened bit by bit under the wheel of a monster truck. True in the moment it starts.</summary>
        public bool Crush(float dt)
        {
            if (fadingOut || squash <= 0.58f || Vector3.Angle(transform.up, Vector3.up) > 35f) return false;
            bool first = squash >= 1f;
            squash = Mathf.Max(0.58f, squash - dt * 4f);
            transform.localScale = new Vector3(1f + (1f - squash) * 0.16f, squash, 1f + (1f - squash) * 0.05f);
            if (!first) return false;
            // Pressed flat onto the road it does not tip up under the truck any more.
            body.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
            body.mass = 2600f;
            body.angularVelocity = Vector3.zero;
            if (body.linearVelocity.y > 0f) body.linearVelocity = new Vector3(body.linearVelocity.x, 0f, body.linearVelocity.z);
            if (!Wrecked) { Wrecked = true; manager.Leave(this); }
            body.useGravity = true;
            parked = false;
            wreckTime = 0f;
            TouchedAt = Time.time;
            box.sharedMaterial = sliding;
            return true;
        }

        /// <summary>Thrown by an explosion next to it.</summary>
        public void Shove(Vector3 centre)
        {
            Vector3 away = body.worldCenterOfMass - centre;
            float distance = away.magnitude;
            if (distance > 8.5f || fadingOut) return;
            if (!Wrecked) { Wrecked = true; manager.Leave(this); }
            body.useGravity = true;
            parked = false;
            wreckTime = 0f;
            slideTime = 1f;
            box.sharedMaterial = skating;
            float power = 2f + (1f - distance / 8.5f) * 6f;
            body.AddForce((away.normalized + Vector3.up * 0.8f) * power, ForceMode.VelocityChange);
            body.AddTorque(Vector3.Cross(Vector3.up, away.normalized) * (power * 0.25f), ForceMode.VelocityChange);
        }

        /// <summary>First it skates on locked wheels, then the tyres bite and it comes to rest.</summary>
        private void Slide(float dt)
        {
            if (slideTime <= 0f) return;
            slideTime -= dt;
            if (slideTime <= 0f) { box.sharedMaterial = sliding; body.angularDamping = 0.8f; }
            smokeTimer -= dt;
            if (smokeTimer > 0f || body.linearVelocity.sqrMagnitude < 25f || road == null && transform.position.y > 0.6f) return;
            smokeTimer = 0.07f;
            Beamer.Effects.Fx.Smoke(transform.position + transform.right * Random.Range(-0.8f, 0.8f) + transform.forward * Random.Range(-1.8f, 1.8f) + Vector3.up * 0.1f,
                body.linearVelocity * 0.2f, 1.3f, new Color(0.88f, 0.88f, 0.9f, 0.24f));
        }

        private void Dent(Collision collision, float change)
        {
            if (Beamer.Core.GameSettings.TrafficDents.Value == 0) return;
            if (dentedMesh == null)
            {
                dentedMesh = Instantiate(cleanMesh);
                dentedMesh.MarkDynamic();
                cleanVertices = cleanMesh.vertices;
                dentedVertices = cleanMesh.vertices;
                filter.sharedMesh = dentedMesh;
            }
            ContactPoint contact = collision.GetContact(0);
            Vector3 point = transform.InverseTransformPoint(contact.point);
            Vector3 push = transform.InverseTransformDirection(contact.normal);
            // Normals can point either way depending on which body is reported; always dent inwards.
            if (Vector3.Dot(push, box.center - point) < 0f) push = -push;
            if (Beamer.Vehicle.MeshDeformer.Dent(cleanVertices, dentedVertices, Matrix4x4.identity, point, push,
                    Mathf.Min(change * 0.065f, 0.65f), 0.9f + change * 0.055f, 0.7f))
            {
                dentedMesh.vertices = dentedVertices;
                dentedMesh.RecalculateNormals();
            }
        }

        private void OnDestroy()
        {
            if (dentedMesh != null) Destroy(dentedMesh);
        }
    }
}
