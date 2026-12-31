using System;
using System.Collections.Generic;
using Beamer.Core;
using Beamer.Effects;
using Beamer.World;
using UnityEngine;

namespace Beamer.Game
{
    /// <summary>
    /// The law. Crimes add up to one, two or three stars. The more stars, the more cars come, then road blocks and spike strips,
    /// then SWAT vans and the helicopter. Out of sight for long enough and they give up; standing still next to them is an arrest.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // only constants
    public sealed class Police : MonoBehaviour
    {
        private const float SightRange = 90f, HalfView = 62f, Mirror = 22f, SecondStar = 2.6f, ThirdStar = 5.4f;

        private sealed class RoadBlock
        {
            public Vector3 Middle, Along;
            public readonly List<PoliceCar> Cars = new List<PoliceCar>();
            public readonly List<PoliceOfficer> Guards = new List<PoliceOfficer>();
            public readonly List<GameObject> Things = new List<GameObject>();
            public Transform Spikes;
            public float Age;
            public bool Passed;
        }

        private struct Tracer { public Vector3 From, To; public float Until; }

        private GameDirector director;
        private Beamer.Vehicle.CarDamage damage;
        private UnityEngine.Camera view;
        private readonly List<RoadBlock> blocks = new List<RoadBlock>();
        private readonly List<Tracer> tracers = new List<Tracer>();
        private readonly Dictionary<string, int> crimes = new Dictionary<string, int>();
        private float heat, spawnIn, blockIn, chopperIn, chopperTime, sightIn, speeding, calm, chase;
        private int junction = -1;

        public Beamer.Vehicle.CubeCarController Car { get; private set; }
        public readonly List<PoliceCar> Cars = new List<PoliceCar>();
        public readonly List<PoliceOfficer> Officers = new List<PoliceOfficer>();
        public PoliceChopper Chopper { get; private set; }
        public int Stars { get; private set; }
        /// <summary>Somebody has the player in view.</summary>
        public bool Spotted { get; private set; }
        public Vector3 LastSeen { get; private set; }
        /// <summary>Where the player is probably going, from how they drove when they were last seen.</summary>
        public Vector3 Guess { get; private set; }
        /// <summary>They were running, not driving, when somebody last saw them.</summary>
        public bool LastOnFoot { get; private set; }
        /// <summary>Goes up every time somebody finds the player again.</summary>
        public int Sightings { get; private set; }
        /// <summary>Where an officer on foot looks next: on from where they saw somebody run, every one of them in a slightly different direction.</summary>
        public Vector3 Trail(float spread)
        {
            Vector3 way = lastWay.sqrMagnitude > 0.5f ? lastWay.normalized : Vector3.zero;
            return LastSeen + Quaternion.Euler(0f, spread, 0f) * way * Mathf.Min(24f, Mathf.Max(0f, hidden) * 3.5f);
        }
        private Vector3 lastWay;
        private float callIn;
        private int lead;
        /// <summary>Goes up with every new tip, so that cars that are already searching go there.</summary>
        public int Lead => lead;
        /// <summary>What the helicopter points its light at: the player, or wider and wider circles around the last place.</summary>
        public Vector3 Searchlight => Spotted ? Car.Place : LastSeen + Quaternion.Euler(0f, Time.time * 50f, 0f) * Vector3.forward * Mathf.Min(65f, 6f + Mathf.Max(0f, hidden) * 3f);
        public int Beat { get; private set; }
        /// <summary>0 to 1: how close the player is to being arrested.</summary>
        public float Arrest { get; private set; }
        /// <summary>The handcuffs are on: everybody stays where they are and aims.</summary>
        public bool Arresting { get; private set; }
        /// <summary>Seconds left to stay hidden; 0 while they can see the player.</summary>
        public float HideLeft => Stars == 0 ? known : Spotted ? 0f : Mathf.Clamp(KnownSeconds - hidden, 0f, KnownSeconds);
        /// <summary>The same as a share of the whole time, for the clock in the stars.</summary>
        public float HideShare => HideLeft / KnownSeconds;
        /// <summary>They have stopped searching, but for a while everybody who sees the player still knows the face.</summary>
        public bool Known => Stars == 0 && known > 0f;
        /// <summary>How many stars come back when somebody recognizes the player.</summary>
        public int KnownStars { get; private set; }
        /// <summary>From the moment they lose the player until everything is forgotten.</summary>
        private const float KnownSeconds = 60f;
        private float known;
        public IReadOnlyDictionary<string, int> Crimes => crimes;
        public float ChaseSeconds => chase;
        public float TopChaseSpeed { get; private set; }
        private float hidden;

        private int Mode => GameSettings.Police.Value;
        /// <summary>How hard they go at it: 0.6, 1 or 1.4.</summary>
        public float Fierce => Mode == 1 ? 0.6f : Mode == 3 ? 1.4f : 1f;
        public float TopSpeed => (Stars >= 3 ? 50f : Stars == 2 ? 45f : 38f) * (Mode == 1 ? 0.86f : Mode == 3 ? 1.08f : 1f);
        public bool MayShoot => Stars >= 2 && Spotted && !Arresting && !director.GameOver;
        /// <summary>How long they actively search. After that they go back on patrol.</summary>
        private float HideSeconds => (Stars == 1 ? 18f : Stars == 2 ? 30f : 42f) * (Mode == 1 ? 0.7f : Mode == 3 ? 1.3f : 1f);
        /// <summary>During races and jobs they look the other way.</summary>
        private bool OffDuty => director.Current != GameDirector.Activity.None;

        public void Initialize(GameDirector game, Beamer.Vehicle.CubeCarController player, Beamer.Vehicle.CarDamage carDamage)
        {
            director = game;
            Car = player;
            damage = carDamage;
            view = UnityEngine.Camera.main;
            CreateLights();
            GameSettings.Changed += OnSettings;
        }

        private void OnDestroy()
        {
            GameSettings.Changed -= OnSettings;
            Destroy(lightMesh);
        }

        private void OnSettings() { if (Mode == 0) Clear(); }

        /// <summary>Everybody goes home and nothing is remembered.</summary>
        public void Clear()
        {
            foreach (PoliceCar car in Cars) if (car != null) Destroy(car.gameObject);
            foreach (PoliceOfficer officer in Officers) if (officer != null) Destroy(officer.gameObject);
            foreach (RoadBlock block in blocks) foreach (GameObject thing in block.Things) if (thing != null) Destroy(thing);
            Cars.Clear();
            Officers.Clear();
            blocks.Clear();
            tracers.Clear();
            crimes.Clear();
            if (Chopper != null) Destroy(Chopper.gameObject);
            Chopper = null;
            heat = hidden = Arrest = speeding = calm = chase = TopChaseSpeed = known = 0f;
            onRed = -1;
            Stars = 0;
            Spotted = Arresting = false;
            spawnIn = 4f;
            CarAudio.Siren = CarAudio.Rotor = 0f;
        }

        // ---- crimes ----

        private void Note(string crime) { crimes.TryGetValue(crime, out int n); crimes[crime] = n + 1; }

        private float callHeat;

        /// <summary>
        /// Officers act on what they see. Everything else needs a witness: somebody who saw it, takes out a phone, walks away
        /// and calls. Until that call gets through nothing happens, and if nobody was there nothing ever does.
        /// </summary>
        /// <param name="seenOnly">Only counts when an officer is looking.</param>
        /// <param name="told">Somebody calls at once, like a shopkeeper, or the officers notice it anyway.</param>
        /// <param name="victim">The one it was done to; they run first and call then.</param>
        public void Report(string crime, float weight, string plain, bool seenOnly = false, bool told = false, Runaway victim = null)
        {
            if (Mode == 0 || OffDuty || director.GameOver || Arresting) return;
            bool witness = AnybodySees();
            if (seenOnly && !witness) return;
            weight *= Fierce * (director.ServiceLeft > 0 ? 1.4f : 1f); // on probation they are stricter
            if (Stars == 0 && !witness && !told)
            {
                AskWitness(crime, weight, plain, victim);
                return;
            }
            Note(crime);
            if (Stars == 0)
            {
                heat += weight * (witness ? 3f : 1f);
                calm = 0f;
                if (heat >= 1f) Wanted(1, witness ? plain : "Somebody called the police. " + plain);
                return;
            }
            heat += weight * (Spotted ? 1f : 0.4f);
            // Something big does not go unnoticed: somebody tells them where that was.
            if (!Spotted && weight > 0.3f && hidden > 0f) { Remember(); FindGuess(); hidden = Mathf.Min(hidden, 3f); lead++; }
            if (Stars == 1 && heat >= SecondStar) Wanted(2, "More cars, road blocks, and they shoot.");
            else if (Stars == 2 && heat >= ThirdStar) Wanted(3, "SWAT and a helicopter are on the way.");
        }

        private void AskWitness(string crime, float weight, string plain, Runaway victim)
        {
            Vector3 place = Car.Place;
            if (victim != null)
            {
                Note(crime);
                heat += weight;
                calm = 0f;
                victim.Safe = one =>
                {
                    if (Stars > 0 || director.People.Caller != null || one.Fallen) return;
                    Passer passer = director.People.Adopt(one.Figure, one.transform.position, one.transform.rotation);
                    one.Remove();
                    Phone(passer, place, plain);
                };
                return;
            }
            bool phoning = director.People.Caller != null;
            if (!director.People.FindWitness(place, out Passer seer, out TrafficCar driver))
            {
                if (phoning) heat += weight; // the one on the phone tells them about this as well
                else if (weight >= 0.5f) director.NobodySaw();
                return;
            }
            Note(crime);
            heat += weight;
            calm = 0f;
            if (heat < 1f || phoning || Time.time < callHeat) return;
            callHeat = Time.time + 6f;
            if (seer != null) Phone(seer, place, plain);
            else director.People.StepOut(driver, one => Phone(one, place, plain));
        }

        /// <summary>They have about ten seconds to be stopped: talked to, scared, or left without a view.</summary>
        private void Phone(Passer who, Vector3 place, string plain)
        {
            director.CallStarted();
            who.Call(place, Mode == 3 ? 5.5f : Mode == 1 ? 11f : 8f, (one, through) =>
            {
                if (Stars > 0 || director.GameOver) return;
                if (!through) { heat = Mathf.Min(heat, 0.4f); director.CallStopped(); return; }
                heat = Mathf.Max(heat, 1f);
                bool sees = (one.transform.position - Car.Place).sqrMagnitude < 75f * 75f && Open(one.transform.position + Vector3.up * 1.6f, Car.Place + Vector3.up);
                Wanted(1, "A witness called 911. " + plain);
                if (sees) return;
                // They only know where it happened.
                hidden = 0f;
                LastSeen = place;
                FindGuess();
                lead++;
            });
        }

        /// <summary>A line of light from a shot.</summary>
        public void Trace(Vector3 from, Vector3 to) => tracers.Add(new Tracer { From = from, To = to, Until = Time.time + 0.05f });

        private void Wanted(int stars, string why)
        {
            bool first = Stars == 0, again = first && known > 0f;
            if (again) stars = Mathf.Max(stars, KnownStars);
            known = 0f;
            Stars = stars;
            heat = Mathf.Max(heat, stars == 1 ? 1f : stars == 2 ? SecondStar : ThirdStar);
            Spotted = AnybodySees();
            if (first || Spotted) Remember();
            hidden = first && !Spotted ? -12f : 0f; // after a phone call it takes them a while to get there
            spawnIn = Mathf.Min(spawnIn, 0.5f);
            blockIn = Mathf.Min(blockIn, 9f);
            chopperIn = Mathf.Min(chopperIn, 3f);
            if (first)
            {
                if (!again) chase = TopChaseSpeed = 0f;
                foreach (PoliceCar car in Cars) car.Order(PoliceCar.Duty.Chase);
            }
            GiveRoles();
            director.PoliceNews(again ? "RECOGNIZED" : first ? "WANTED" : stars == 2 ? "TWO STARS" : "THREE STARS", why, first);
        }

        /// <summary>The player and a police car touched.</summary>
        public void Rammed(PoliceCar car, float change, Collision collision)
        {
            if (change < 3f || !AtFault(car.Body)) return;
            Report("Police cars rammed", 0.75f, "You rammed a police car.", false, true);
        }

        /// <summary>Whoever came flying in is to blame.</summary>
        public bool AtFault(Rigidbody other)
        {
            Vector3 between = (other.transform.position - Car.transform.position).normalized;
            return Vector3.Dot(before, between) >= Vector3.Dot(other.linearVelocity, -between) + 3f;
        }

        public void Lost(PoliceCar car, bool byPlayer)
        {
            spawnIn = Mathf.Max(spawnIn, 5f);
            if (byPlayer && Stars > 0) director.PoliceScore("POLICE CAR WRECKED", 250f);
        }

        public void Flattened(PoliceOfficer officer, float speed, bool shot = false)
        {
            foreach (PoliceCar car in Cars) if (car.Crew.Contains(officer)) car.Men--;
            CarAudio.Crash(HitKind.Wood, Mathf.Clamp(speed * 0.3f, 2f, 7f));
            if (!shot) director.PoliceScore("OFFICER LAUNCHED", 100f + speed * 4f);
            Report("Officers launched", 1.1f, "You hit an officer.", false, true);
        }

        private Vector3 before;

        private void FixedUpdate()
        {
            Beat++;
            before = Vector3.Lerp(before, Car.Body.linearVelocity, 0.4f); // how it was going just before a crash
        }

        /// <summary>Speeding and red lights, but only in front of an officer.</summary>
        private void WatchDriving(float dt)
        {
            if (Car.OnFoot) return;
            float speed = Car.Body.linearVelocity.magnitude;
            Vector3 p = Car.transform.position;
            bool city = WorldMap.FromHome(p.x, p.z) < CityBuilder.HalfCity + 12f;
            float limit = city ? 27f : 41f; // 60 and 92 mph
            speeding = speed > limit && Mathf.Abs(Car.Speed) > limit * 0.9f ? speeding + dt : 0f;
            if (speeding > 1.4f) { speeding = -8f; Ticket("Speeding tickets", "Too fast.", AnybodySees()); }

            int at = -1;
            if (city)
            {
                int i = Mathf.RoundToInt(p.x / CityBuilder.Pitch) + CityBuilder.Blocks / 2, j = Mathf.RoundToInt(p.z / CityBuilder.Pitch) + CityBuilder.Blocks / 2;
                if (i >= 0 && j >= 0 && i <= CityBuilder.Blocks && j <= CityBuilder.Blocks)
                {
                    Vector3 node = CityBuilder.Node(i, j);
                    if (Mathf.Abs(node.x - p.x) < 7f && Mathf.Abs(node.z - p.z) < 7f)
                    {
                        at = i * 16 + j;
                        Vector3 v = Car.Body.linearVelocity;
                        if (at != junction && speed > 8f && CityBuilder.JunctionAt(i, j) == CityBuilder.Junction.Lights && TrafficLights.At(i, j, Mathf.Abs(v.z) > Mathf.Abs(v.x)) == TrafficLights.Lamp.Red)
                        {
                            onRed = at;
                            redWay = v;
                            redNode = node;
                            redSeen = AnybodySees();
                        }
                    }
                }
            }
            junction = at;
            if (onRed < 0) return;
            // Turning right on red is fine, so wait until it is clear where they went.
            redSeen |= AnybodySees();
            Vector3 gone = p - redNode;
            if (Mathf.Max(Mathf.Abs(gone.x), Mathf.Abs(gone.z)) < 13f) return;
            onRed = -1;
            float turn = Vector3.SignedAngle(new Vector3(redWay.x, 0f, redWay.z), new Vector3(gone.x, 0f, gone.z), Vector3.up);
            if (turn > 38f && turn < 142f) return;
            Ticket("Red lights run", "You ran a red light.", redSeen);
        }

        private int onRed = -1, tickets;
        private Vector3 redWay, redNode;
        private bool redSeen;
        private float ticketAt = -999f;

        /// <summary>Small things cost a little and nobody goes to jail for them, unless they happen all the time.</summary>
        private void Ticket(string crime, string plain, bool seen)
        {
            if (!seen || Mode == 0 || OffDuty || director.GameOver || Arresting) return;
            if (Stars > 0) { Report(crime, 0.12f, plain, true); return; }
            if (Time.time - ticketAt > 150f || Time.time < ticketAt) tickets = 0;
            ticketAt = Time.time;
            tickets++;
            if (tickets > 3) { tickets = 0; Report(crime, 2f, "Four tickets in a row are enough. " + plain, false, true); return; }
            director.Ticket(plain, tickets);
        }

        private bool AnybodySees()
        {
            foreach (PoliceCar car in Cars) if (!car.Wrecked && car.Sees) return true;
            foreach (PoliceOfficer officer in Officers) if (!officer.Down && Watches(officer)) return true;
            return director.AtTheStation || Chopper != null && Chopper.Sees;
        }

        // ---- the hunt ----

        private void Update()
        {
            float dt = Time.deltaTime;
            if (Car == null || dt <= 0f) return;
            if (Mode == 0 || director.GameOver && !director.Busted) { if (Cars.Count > 0 || Officers.Count > 0 || Stars > 0) Clear(); return; }
            Look(dt);
            Tidy(dt);
            TrafficManager.Sirens.Clear();
            if (Stars > 0) foreach (PoliceCar car in Cars) if (!car.Wrecked && car.Now == PoliceCar.Duty.Chase && !car.Waiting) TrafficManager.Sirens.Add(car.transform);
            UpdateSound();
            if (director.GameOver) return;

            if (OffDuty)
            {
                if (Cars.Count > 0 || Officers.Count > 0) { Clear(); spawnIn = 6f; }
                return;
            }
            WatchDriving(dt);
            if (Stars == 0)
            {
                calm += dt;
                if (known > 0f)
                {
                    known -= dt;
                    if (Spotted) Wanted(KnownStars, "They still know your face.");
                    else if (known <= 0f) Forget();
                }
                if (calm > 5f) heat = Mathf.MoveTowards(heat, 0f, dt * 0.04f);
            }
            else Pursue(dt);
            Recruit(dt);
            UpdateBlocks(dt);
            UpdateChopper(dt);
        }

        private void Pursue(float dt)
        {
            chase += dt;
            TopChaseSpeed = Mathf.Max(TopChaseSpeed, Car.Motion.magnitude);
            if (Spotted)
            {
                hidden = 0f;
                Remember();
                heat += dt * 0.012f * Fierce; // a long chase gets more serious by itself
                if (Stars == 1 && heat >= SecondStar) Wanted(2, "This is taking too long. They shoot now.");
                else if (Stars == 2 && heat >= ThirdStar) Wanted(3, "SWAT and a helicopter are on the way.");
            }
            else
            {
                hidden += dt;
                // Whoever called the police stays on the phone for a moment. After that they only know what they see.
                if (hidden < 0f && (callIn -= dt) <= 0f) { callIn = 2f; Remember(); FindGuess(); lead++; }
                if (hidden - dt <= 0f && hidden > 0f) FindGuess();
                if (hidden >= HideSeconds) { Escape(); return; }
            }

            // Standing still with an officer or a police car right there.
            bool close = false;
            Vector3 me = Car.Place;
            float nearest = 999f;
            foreach (PoliceOfficer officer in Officers) if (!officer.Down) nearest = Mathf.Min(nearest, (officer.transform.position - me).magnitude);
            if (!Spotted && nearest > 2.4f) nearest = 999f; // nobody arrests through a wall
            bool still = Car.Motion.sqrMagnitude < 2.2f * 2.2f;
            float seconds = Mode == 1 ? 4.5f : Mode == 3 ? 2.3f : 3.2f;
            if (!Car.OnFoot) close = nearest < 11f;
            else if (nearest < 2.4f) { close = still = true; seconds *= 0.45f; } // got them by the collar
            else { close = nearest < 7f; seconds *= 0.8f; }
            Arrest = Mathf.MoveTowards(Arrest, close && still ? 1f : 0f, dt / (close && still ? seconds : 1.2f));
            if (Arrest < 1f) return;
            Arresting = true;
            director.Arrest();
        }

        private void Escape()
        {
            KnownStars = Stars;
            known = Mathf.Max(5f, KnownSeconds - hidden);
            Stars = 0;
            heat = hidden = Arrest = 0f;
            foreach (PoliceCar car in Cars) car.Order(PoliceCar.Duty.Patrol);
            foreach (PoliceOfficer officer in Officers) officer.Recalled = true;
            if (Chopper != null) Chopper.Leaving = true;
        }

        private void Forget()
        {
            known = 0f;
            crimes.Clear();
            director.PoliceEscaped(KnownStars, chase);
        }

        private void Look(float dt)
        {
            sightIn -= dt;
            if (sightIn > 0f) return;
            sightIn = 0.2f;
            Vector3 target = Car.Place + Vector3.up;
            bool any = false;
            foreach (PoliceCar car in Cars)
            {
                Vector3 from = car.transform.position + Vector3.up * 1.7f;
                Vector3 way = target - from;
                float distance = way.magnitude;
                car.Open = !car.Wrecked && distance < SightRange && Open(from, target);
                way.y = 0f;
                // Through the windscreen, or right next to them. In a chase they also use the mirrors.
                float around = car.Now == PoliceCar.Duty.Patrol ? 7f : Mirror;
                car.Sees = car.Open && (distance < around || Vector3.Angle(Vector3.ProjectOnPlane(car.transform.forward, Vector3.up), way) < HalfView);
                any |= car.Sees;
            }
            if (!any) foreach (PoliceOfficer officer in Officers) if (!officer.Down && Watches(officer)) { any = true; break; }
            if (Chopper != null && Chopper.Sees) any = true;
            if (director.AtTheStation) any = true; // the officer at the desk
            if (any && !Spotted) Sightings++;
            Spotted = any;
        }

        /// <summary>An officer on foot has the player in front of them and nothing in between.</summary>
        private bool Watches(PoliceOfficer officer)
        {
            Vector3 from = officer.transform.position + Vector3.up * 1.5f, to = Car.Place + Vector3.up, way = to - from;
            float distance = way.magnitude;
            way.y = 0f;
            return distance < 60f && (distance < 5f || Vector3.Angle(officer.transform.forward, way) < HalfView) && Open(from, to);
        }

        private void Remember()
        {
            LastSeen = Guess = Car.Place;
            LastOnFoot = Car.OnFoot;
            lastWay = Car.Motion;
            lastWay.y = 0f;
        }

        /// <summary>They just lost sight: the street the player was on, a few seconds further.</summary>
        private void FindGuess()
        {
            Vector3 way = lastWay.sqrMagnitude > 4f ? lastWay : Car.Me.forward;
            RoadGraph.NearestLane(LastSeen, way, Mathf.Clamp(lastWay.magnitude * 3.5f, 35f, 130f), out Vector3 spot, out _);
            Guess = spot;
        }

        /// <summary>The closest place on a road. Cars only ever head for places they can reach.</summary>
        public Vector3 RoadNear(Vector3 at, Vector3 way)
        {
            RoadGraph.NearestLane(at, way, 0f, out Vector3 spot, out _);
            return spot;
        }

        /// <summary>A street around the last place, further out as time goes by, and not one a colleague is already going to.</summary>
        public Vector3 SearchSpot(Vector3 from, Vector3 way)
        {
            Vector3 centre = Vector3.Lerp(LastSeen, Guess, 0.6f), best = centre;
            float reach = Mathf.Clamp(50f + Mathf.Max(0f, hidden) * 5f, 50f, 170f), most = float.MinValue;
            for (int i = 0; i < 4; i++)
            {
                Vector3 spot = RoadNear(centre + Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f) * Vector3.forward * UnityEngine.Random.Range(reach * 0.4f, reach), way);
                Vector3 to = spot - from;
                to.y = 0f;
                float worth = to.magnitude < 35f ? -100f : Vector3.Dot(to.normalized, way) * 30f; // rather on than back
                foreach (PoliceCar car in Cars) if (!car.Wrecked && car.Now == PoliceCar.Duty.Chase) worth += Mathf.Min(60f, (car.Goal - spot).magnitude) * 0.5f;
                if (worth <= most) continue;
                most = worth;
                best = spot;
            }
            return best;
        }

        /// <summary>Nothing solid in between. Cars do not hide anybody, but the wall behind a car does.</summary>
        internal static bool Open(Vector3 from, Vector3 to)
        {
            Vector3 step = (to - from).normalized * 0.05f;
            for (int i = 0; i < 8; i++)
            {
                if (!UnityEngine.Physics.Linecast(from, to, out RaycastHit hit, 1, QueryTriggerInteraction.Ignore)) return true;
                if (hit.rigidbody == null) return false;
                from = hit.point + step;
                if (Vector3.Dot(to - from, step) <= 0f) return true;
            }
            return false;
        }

        // ---- more of them ----

        private int WantedCars => Stars == 0 ? (Mode == 1 ? 1 : 2) : Stars + 1 + (Mode == 3 ? 1 : 0) - (Mode == 1 && Stars > 1 ? 1 : 0);

        private void Recruit(float dt)
        {
            spawnIn -= dt;
            if (spawnIn > 0f) return;
            int active = 0;
            bool van = false;
            foreach (PoliceCar car in Cars)
                if (!car.Wrecked && car.Now != PoliceCar.Duty.Block && !car.Deserted) { active++; van |= car.Swat; }
            spawnIn = 2f;
            if (active >= WantedCars)
            {
                if (Stars > 0 || active <= WantedCars) return;
                // The chase is over: the extra ones disappear where nobody is looking.
                foreach (PoliceCar car in Cars)
                    if (car.Now == PoliceCar.Duty.Patrol && !car.Waiting && Unseen(car.transform.position)) { Remove(car); return; }
                return;
            }
            if (!FindSpot(Stars == 0 ? 130f : 125f, Stars == 0 ? 240f : 185f, out Vector3 spot, out Quaternion turn)) return;
            Cars.Add(PoliceCar.Create(this, Stars >= 3 && !van, spot, turn, Stars == 0 ? PoliceCar.Duty.Patrol : PoliceCar.Duty.Chase));
            GiveRoles();
        }

        private void GiveRoles()
        {
            int role = 0;
            foreach (PoliceCar car in Cars) if (!car.Wrecked && car.Now == PoliceCar.Duty.Chase) car.Role = role++;
        }

        private bool Unseen(Vector3 at, float far = 280f)
        {
            float distance = (at - Car.Place).magnitude;
            if (distance > far) return true;
            if (distance < 45f) return false;
            Vector3 screen = view.WorldToViewportPoint(at + Vector3.up);
            return screen.z < 0f || screen.x < -0.05f || screen.x > 1.05f || !Open(view.transform.position, at + Vector3.up * 1.5f);
        }

        /// <summary>A place on a road at some distance that the player cannot see.</summary>
        private bool FindSpot(float near, float far, out Vector3 spot, out Quaternion turn)
        {
            Vector3 me = Car.Place;
            // Help comes to where somebody last saw the player, not to where they are hiding.
            bool lost = Stars > 0 && !Spotted;
            Vector3 centre = lost ? LastSeen : me;
            spot = Vector3.zero;
            turn = Quaternion.identity;
            if (lost && new Vector2(centre.x - me.x, centre.z - me.z).magnitude > 260f) return false; // far away from here
            for (int i = 0; i < 6; i++)
            {
                Vector3 way = Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f) * Vector3.forward;
                Vector3 around = centre + way * UnityEngine.Random.Range(near, far);
                RoadGraph.NearestLane(around, Stars > 0 ? -way : Quaternion.Euler(0f, 90f, 0f) * way, 0f, out spot, out Vector3 along);
                float distance = new Vector2(spot.x - me.x, spot.z - me.z).magnitude;
                if (distance < near * 0.75f || distance > far * 1.4f || !Settle(ref spot) || !Unseen(spot) || Occupied(spot)) continue;
                turn = Quaternion.LookRotation(along);
                return true;
            }
            spot = Vector3.zero;
            turn = Quaternion.identity;
            return false;
        }

        private static bool Settle(ref Vector3 spot)
        {
            spot.y = WorldMap.FromHome(spot.x, spot.z) < WorldMap.HomeHalf ? 0f : WorldMap.Surface(spot.x, spot.z);
            spot.y = PoliceCar.Ground(spot) + 0.05f;
            return true;
        }

        private static readonly Collider[] around = new Collider[8];

        private static bool Occupied(Vector3 spot)
        {
            int count = UnityEngine.Physics.OverlapSphereNonAlloc(spot + Vector3.up * 1.3f, 1.1f, around, 1, QueryTriggerInteraction.Ignore);
            return count > 0;
        }

        public Vector3 SomewhereAround(Vector3 centre, Vector3 way) =>
            RoadNear(centre + Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f) * Vector3.forward * UnityEngine.Random.Range(60f, 150f), way);

        /// <summary>Doors open: two officers, or four from a van.</summary>
        public void Deploy(PoliceCar car)
        {
            int count = car.Men;
            for (int i = 0; i < count; i++)
            {
                float side = i % 2 == 0 ? -1f : 1f;
                DoorWay door = car.Door(side, i / 2);
                Vector3 at = door.Outside;
                if (UnityEngine.Physics.CheckCapsule(at + Vector3.up * 0.55f, at + Vector3.up * 1.5f, 0.3f, 1, QueryTriggerInteraction.Ignore))
                {
                    // Another car or a wall is in the way of this door.
                    DoorWay other = car.Door(-side, i / 2);
                    Vector3 there = other.Outside;
                    if (!UnityEngine.Physics.CheckCapsule(there + Vector3.up * 0.55f, there + Vector3.up * 1.5f, 0.3f, 1, QueryTriggerInteraction.Ignore)) { door = other; at = there; }
                }
                Vector3 from = at - Car.Place;
                float angle = Mathf.Atan2(from.x, from.z) * Mathf.Rad2Deg + side * (22f + i * 12f);
                PoliceOfficer officer = PoliceOfficer.Create(this, car, car.Swat, at, angle);
                officer.StepOut(door, i);
                car.Crew.Add(officer);
                Officers.Add(officer);
            }
        }

        /// <summary>The player drives off in it. Its crew stays behind on foot.</summary>
        public void HandOver(PoliceCar car)
        {
            foreach (PoliceOfficer officer in car.Crew) officer.Strand();
            car.Crew.Clear();
            foreach (RoadBlock block in blocks) block.Cars.Remove(car);
            Cars.Remove(car);
            car.gameObject.SetActive(false);
            Destroy(car.gameObject);
            spawnIn = Mathf.Min(spawnIn, 3f);
            GiveRoles();
        }

        private void Remove(PoliceCar car)
        {
            foreach (PoliceOfficer officer in car.Crew) { Officers.Remove(officer); if (officer != null) Destroy(officer.gameObject); }
            Cars.Remove(car);
            Destroy(car.gameObject);
        }

        private void Tidy(float dt)
        {
            Vector3 me = Car.Place;
            for (int i = Officers.Count - 1; i >= 0; i--)
            {
                PoliceOfficer officer = Officers[i];
                float distance = (officer.transform.position - me).magnitude;
                if (!officer.Finished && (distance < 55f || Arresting || !Unseen(officer.transform.position))) continue;
                Officers.RemoveAt(i);
                foreach (PoliceCar car in Cars) car.Crew.Remove(officer);
                foreach (RoadBlock block in blocks) block.Guards.Remove(officer);
                Destroy(officer.gameObject);
            }
            for (int i = Cars.Count - 1; i >= 0; i--)
            {
                PoliceCar car = Cars[i];
                if (car.Wrecked) { if (car.WreckedFor > 14f && Unseen(car.transform.position) || car.WreckedFor > 60f) Remove(car); }
                else if (car.Deserted && (car.DesertedFor > 14f && Unseen(car.transform.position) || car.DesertedFor > 60f)) Remove(car);
                else if (car.transform.position.y < -40f) Remove(car);
                // Left far behind or hopelessly stuck: it drops out. Others take over; nobody jumps ahead.
                else if (car.Now == PoliceCar.Duty.Chase && (car.Distance > 300f || car.Hopeless && car.Distance > 60f) && Unseen(car.transform.position)) { Remove(car); spawnIn = Mathf.Max(spawnIn, 4f); GiveRoles(); }
                else if (car.Now == PoliceCar.Duty.Patrol && car.Distance > 330f) Remove(car);
            }
        }

        // ---- road blocks ----

        private void UpdateBlocks(float dt)
        {
            Vector3 me = Car.transform.position, velocity = Car.Body.linearVelocity;
            for (int i = blocks.Count - 1; i >= 0; i--)
            {
                RoadBlock block = blocks[i];
                block.Age += dt;
                Vector3 offset = me - block.Middle;
                float distance = offset.magnitude;
                if (block.Spikes != null && distance < 30f)
                {
                    Vector3 local = block.Spikes.InverseTransformPoint(me);
                    if (Mathf.Abs(local.x) < 3.2f + Car.Spec.Half.x && Mathf.Abs(local.z) < Car.Spec.Half.z && Mathf.Abs(local.y) < 0.9f && Car.GroundedWheels > 0 && Car.Punctured < 7f)
                    {
                        if (Car.Punctured <= 0f) director.PoliceNews("TYRES SPIKED", "Less grip until they hold air again.", false);
                        Car.Punctured = 9f;
                        CarAudio.Thunk(0.8f);
                    }
                }
                if (!block.Passed && (Vector3.Dot(offset, block.Along) > 14f || distance > 230f || block.Age > 60f || Stars == 0))
                {
                    // They get in and join in.
                    block.Passed = true;
                    foreach (PoliceCar car in block.Cars) if (car != null && !car.Wrecked) car.Order(Stars > 0 ? PoliceCar.Duty.Chase : PoliceCar.Duty.Patrol);
                    foreach (PoliceOfficer officer in block.Guards) officer.Recalled = true;
                    GiveRoles();
                }
                if (!block.Passed || distance < 70f || !Unseen(block.Middle)) continue;
                foreach (GameObject thing in block.Things) if (thing != null) Destroy(thing);
                foreach (PoliceOfficer officer in block.Guards) if (officer != null) { Officers.Remove(officer); Destroy(officer.gameObject); }
                blocks.RemoveAt(i);
            }
            if (Stars < 2 || !Spotted || Mode == 1 && Stars < 3) return;
            blockIn -= dt;
            if (blockIn > 0f || blocks.Count > 0 || velocity.magnitude < 12f) return;
            blockIn = 2f; // look again soon if this place is no good
            velocity.y = 0f;
            RoadGraph.NearestLane(me, velocity, 0f, out Vector3 now, out Vector3 nowAlong);
            if ((now - new Vector3(me.x, 0f, me.z)).sqrMagnitude > 12f * 12f) return; // not on a road
            RoadGraph.NearestLane(me, velocity, Mathf.Clamp(velocity.magnitude * 5f, 130f, 215f), out Vector3 spot, out Vector3 along);
            if ((spot - me).magnitude < 110f || !Unseen(spot, 175f)) return; // nobody sees it being put there
            Settle(ref spot);
            Build(spot, along);
            blockIn = UnityEngine.Random.Range(24f, 36f) / Fierce;
        }

        private void Build(Vector3 spot, Vector3 along)
        {
            Vector3 right = Vector3.Cross(Vector3.up, along);
            float half = CityBuilder.RoadWidth * 0.5f, lane = CityBuilder.LaneOffset;
            if (WorldMap.FromHome(spot.x, spot.z) > WorldMap.HomeHalf)
            {
                lane = Mathf.Max(1f, -WorldMap.RoadGap(spot.x, spot.z));
                half = lane * 2f;
            }
            Vector3 middle = spot - right * lane;
            // Off the crossing, where the road is as wide as it should be.
            if (WorldMap.FromHome(middle.x, middle.z) < CityBuilder.HalfCity)
            {
                float line = Mathf.Abs(along.z) > 0.5f ? middle.z : middle.x, near = Mathf.Round(line / CityBuilder.Pitch) * CityBuilder.Pitch, off = line - near;
                if (Mathf.Abs(off) < 20f) middle += along * ((Vector3.Dot(along, Vector3.one) > 0f ? 1f : -1f) * near - Vector3.Dot(along, middle) + 22f);
            }
            RoadBlock block = new RoadBlock { Middle = middle, Along = along };
            bool swat = Stars >= 3;
            int count = half > 9f ? 3 : 2;
            float space = half * 2f / count;
            for (int i = 0; i < count; i++)
            {
                Vector3 at = middle + right * (-half + space * (i + 0.5f)) + along * (i % 2 == 0 ? 0.6f : -0.6f);
                Settle(ref at);
                Quaternion turn = Quaternion.LookRotation(right * (i % 2 == 0 ? 1f : -1f) + along * 0.18f);
                if (Occupied(at)) continue;
                PoliceCar car = PoliceCar.Create(this, swat && i == 0, at, turn, PoliceCar.Duty.Block);
                Cars.Add(car);
                block.Cars.Add(car);
            }
            // Barriers in front, officers behind, spikes across one side.
            for (int i = 0; i < count + 1; i++)
            {
                Vector3 at = middle + right * Mathf.Lerp(-half + 1.4f, half - 1.4f, i / (float)count) - along * 7f;
                Settle(ref at);
                GameObject barrier = CityKit.Spawn(i % 2 == 0 ? "P_Barrier" : "P_Cone", 0, at, Quaternion.LookRotation(along), transform);
                barrier.AddComponent<BoxCollider>();
                Rigidbody body = barrier.AddComponent<Rigidbody>();
                body.mass = i % 2 == 0 ? 35f : 6f;
                block.Things.Add(barrier);
            }
            int guards = swat ? 4 : 3;
            for (int i = 0; i < guards; i++)
            {
                Vector3 at = middle + right * Mathf.Lerp(-half + 1.5f, half - 1.5f, i / (guards - 1f)) + along * 3.6f;
                Settle(ref at);
                PoliceOfficer officer = PoliceOfficer.Create(this, null, swat, at, 0f);
                Officers.Add(officer);
                block.Guards.Add(officer);
            }
            if (Mode > 1)
            {
                float side = UnityEngine.Random.value < 0.5f ? -1f : 1f;
                Vector3 at = middle + right * (side * Mathf.Max(3.3f, half - 3.4f)) - along * 17f;
                Settle(ref at);
                GameObject strip = new GameObject("Spike Strip");
                strip.transform.SetParent(transform, false);
                strip.transform.SetPositionAndRotation(at, Quaternion.LookRotation(along));
                strip.AddComponent<MeshFilter>().sharedMesh = PoliceModels.Spikes;
                strip.AddComponent<MeshRenderer>().sharedMaterial = CityKit.Palette;
                block.Spikes = strip.transform;
                block.Things.Add(strip);
            }
            blocks.Add(block);
        }

        public int BlockCount => blocks.Count;

        // ---- helicopter ----

        private void UpdateChopper(float dt)
        {
            if (Chopper != null)
            {
                chopperTime -= dt;
                if (chopperTime <= 0f) Chopper.Leaving = true; // has to refuel; the chance to get away
                if (!Chopper.Gone) return;
                Destroy(Chopper.gameObject);
                Chopper = null;
                chopperIn = 28f / Fierce;
                return;
            }
            if (Stars < 3) return;
            chopperIn -= dt;
            if (chopperIn > 0f) return;
            Chopper = PoliceChopper.Create(this);
            chopperTime = 50f * Fierce;
        }

        // ---- shots ----

        /// <param name="chance">That it hits the car at all.</param>
        public void Shot(Vector3 from, float chance, float power)
        {
            if (Car.OnFoot)
            {
                bool found = UnityEngine.Random.value < chance * 0.55f;
                Vector3 body = Car.Place + Vector3.up * UnityEngine.Random.Range(0.5f, 1.5f);
                if (!found) body += Vector3.Cross(Vector3.up, (body - from).normalized) * (UnityEngine.Random.value < 0.5f ? -0.8f : 0.8f) + (body - from).normalized * 12f;
                tracers.Add(new Tracer { From = from, To = body, Until = Time.time + 0.05f });
                CarAudio.Gunshot((from - Car.Place).magnitude);
                if (found) director.WalkerShot(0.07f * power * Fierce, from);
                return;
            }
            bool hit = UnityEngine.Random.value < chance;
            Vector3 half = Car.Spec.Half;
            Vector3 at = hit
                ? Car.transform.TransformPoint(new Vector3(UnityEngine.Random.Range(-half.x, half.x), UnityEngine.Random.Range(0.4f, half.y * 1.5f), UnityEngine.Random.Range(-half.z, half.z) * 0.9f))
                : Car.transform.position + UnityEngine.Random.onUnitSphere * 2.6f + Vector3.up * 1.4f;
            if (!hit) at += (at - from).normalized * 14f;
            tracers.Add(new Tracer { From = from, To = at, Until = Time.time + 0.05f });
            CarAudio.Gunshot((from - Car.transform.position).magnitude);
            if (hit) damage.Shot(at, 0.011f * power * Fierce);
        }

        // ---- lights and sound ----

        private Mesh lightMesh;
        private readonly List<Vector3> v = new List<Vector3>();
        private readonly List<Color> c = new List<Color>();
        private readonly List<int> t = new List<int>();

        private void CreateLights()
        {
            lightMesh = new Mesh { name = "Police Lights" };
            lightMesh.MarkDynamic();
            GameObject go = new GameObject("Police Lights");
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = lightMesh;
            MeshRenderer lamps = go.AddComponent<MeshRenderer>();
            lamps.sharedMaterial = CityKit.LoadMaterial("Beacon");
            lamps.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lamps.receiveShadows = false;
        }

        private void LateUpdate()
        {
            v.Clear();
            c.Clear();
            t.Clear();
            NightLights.Extra.Clear();
            float night = WorldMood.Current != null ? WorldMood.Current.Darkness : 0f, now = Time.time;
            Vector3 eye = view.transform.position;
            Quaternion facing = view.transform.rotation;
            foreach (PoliceCar car in Cars)
            {
                if (car.Wrecked) continue;
                NightLights.Extra.Add(car.transform);
                if (car.Now == PoliceCar.Duty.Patrol && Stars == 0) continue;
                // Two quick flashes left, two quick flashes right.
                float beat = Mathf.Repeat(now * 1.9f + car.Number * 0.13f, 1f);
                bool left = beat < 0.5f, on = Mathf.Repeat(beat * 8f, 2f) < 1.3f;
                if (!on) continue;
                Color color = (left ? new Color(1f, 0.1f, 0.08f) : new Color(0.12f, 0.3f, 1f)).linear;
                Vector3 lamp = car.Lamp;
                Vector3 at = car.transform.TransformPoint(new Vector3(left ? -lamp.x : lamp.x, lamp.y, lamp.z));
                Glow(at, facing, 0.34f, color * 1.5f);
                Glow(at, facing, 1.5f, color * 0.4f);
                Pool(car.transform.position + Vector3.up * 0.13f, 6.5f, color * (0.12f + 0.4f * night));
            }
            foreach (PoliceOfficer officer in Officers) if (officer.Flashing) Glow(officer.Muzzle, facing, 0.32f, new Color(1f, 0.8f, 0.35f));
            for (int i = tracers.Count - 1; i >= 0; i--)
            {
                Tracer tracer = tracers[i];
                if (now > tracer.Until) { tracers.RemoveAt(i); continue; }
                Vector3 side = Vector3.Cross(tracer.To - tracer.From, eye - tracer.From).normalized * 0.035f;
                int first = v.Count;
                v.Add(tracer.From - side); v.Add(tracer.From + side); v.Add(tracer.To + side); v.Add(tracer.To - side);
                Color warm = new Color(1f, 0.82f, 0.4f) * 0.8f;
                c.Add(warm * 0.3f); c.Add(warm * 0.3f); c.Add(warm); c.Add(warm);
                Face(first);
            }
            if (Chopper != null)
            {
                bool red = Mathf.Repeat(now * 2.2f, 1f) < 0.5f;
                Glow(Chopper.transform.TransformPoint(red ? -0.95f : 0.95f, 0.1f, 0f), facing, 0.6f, (red ? new Color(1f, 0.1f, 0.08f) : new Color(0.12f, 0.3f, 1f)).linear * 1.2f);
                if (!Chopper.Leaving) Beam(Chopper.Lamp, Searchlight, 0.1f + 0.35f * night);
            }
            lightMesh.Clear();
            if (v.Count == 0) return;
            lightMesh.SetVertices(v);
            lightMesh.SetColors(c);
            lightMesh.SetTriangles(t, 0, false);
            lightMesh.bounds = new Bounds(Car.Place, Vector3.one * 1200f);
        }

        private void Face(int first) { t.Add(first); t.Add(first + 1); t.Add(first + 2); t.Add(first); t.Add(first + 2); t.Add(first + 3); }

        /// <summary>A soft spot of light that always faces the camera.</summary>
        private void Glow(Vector3 at, Quaternion facing, float radius, Color color) => Disc(at, facing * Vector3.right * radius, facing * Vector3.up * radius, color);

        private void Pool(Vector3 at, float radius, Color color) => Disc(at, Vector3.right * radius, Vector3.forward * radius, color);

        private void Disc(Vector3 at, Vector3 x, Vector3 y, Color color)
        {
            const int rim = 8;
            int first = v.Count;
            v.Add(at);
            c.Add(color);
            for (int i = 0; i < rim; i++)
            {
                float a = i * Mathf.PI * 2f / rim;
                v.Add(at + x * Mathf.Cos(a) + y * Mathf.Sin(a));
                c.Add(Color.clear);
                t.Add(first); t.Add(first + 1 + (i + 1) % rim); t.Add(first + 1 + i);
            }
        }

        private void Beam(Vector3 from, Vector3 to, float strength)
        {
            const int rim = 10;
            Color color = new Color(0.85f, 0.92f, 1f) * strength;
            to.y += 0.16f;
            int first = v.Count;
            v.Add(from);
            c.Add(color * 0.7f);
            for (int i = 0; i < rim; i++)
            {
                float a = i * Mathf.PI * 2f / rim;
                v.Add(to + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 5f);
                c.Add(color * 0.05f);
                t.Add(first); t.Add(first + 1 + i); t.Add(first + 1 + (i + 1) % rim);
            }
            Pool(to, 6f, color * 0.9f);
        }

        private void UpdateSound()
        {
            float nearest = 999f;
            if (Stars > 0) foreach (PoliceCar car in Cars) if (!car.Wrecked && !car.Waiting) nearest = Mathf.Min(nearest, car.Distance);
            CarAudio.Siren = Mathf.Pow(Mathf.Clamp01(1f - nearest / 150f), 1.5f) * (Arresting ? 0.25f : 1f);
            CarAudio.Rotor = Chopper != null ? Mathf.Clamp01(1f - (Chopper.transform.position - Car.Place).magnitude / 130f) : 0f;
        }
    }
}
