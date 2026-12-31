using System.Collections;
using System.Collections.Generic;
using Beamer.Effects;
using Beamer.Input;
using Beamer.World;
using UnityEngine;

namespace Beamer.Game
{
    /// <summary>Out of the car: doors, other people's cars, shops, and using what is in the bag.</summary>
    public sealed partial class GameDirector
    {
        /// <summary>The front door of a shop.</summary>
        public sealed class Shop
        {
            public string Name;
            public Vector3 Door;
            public Quaternion Turn;
            /// <summary>After a theft they do not let the player in for a while.</summary>
            public float ShutUntil = -1f;
            /// <summary>Where the building stands.</summary>
            public Vector3 At;
            /// <summary>Sells guns.</summary>
            public bool Guns;
            /// <summary>Tony's.</summary>
            public bool Pizza;
            /// <summary>Has a room behind the door. The diner hands everything out at the window.</summary>
            public bool Inside => Name != "DINER";
            public Item[] Goods => Guns ? Inventory.GunsForSale : Pizza ? Inventory.PizzaForSale : Inventory.ForSale;
        }

        private const float ShopReach = 2.6f;

        private Walker walker;
        private readonly List<LeftCar> leftCars = new List<LeftCar>();
        private readonly List<Shop> shops = new List<Shop>();
        private Boarding boarding;
        private bool boarded, changing;
        private GameObject keeperGo;
        private Shop keeperAt;
        private float lookIn;
        private Shop nearShop;

        public bool OnFoot => car != null && car.OnFoot;
        public Walker Walker => walker;
        /// <summary>What the health bar shows: the car, or the player when they walk.</summary>
        public float Vitality => OnFoot ? walker.Health : car.Health;
        /// <summary>Set for a moment when the player walks up to the counter; the HUD opens the shop and clears it.</summary>
        public Shop Visit { get; set; }
        public IReadOnlyList<Shop> Shops => shops;
        public IReadOnlyList<LeftCar> LeftCars => leftCars;
        /// <summary>The own car is somewhere else, so the garage can bring it.</summary>
        public bool CarAway => Garage.Borrowed != null || OnFoot && (car.transform.position - walker.transform.position).sqrMagnitude > 15f * 15f;
        /// <summary>Close enough to the own car to open its trunk.</summary>
        public bool TrunkOpen => Garage.Borrowed == null && (!OnFoot || (car.transform.position - walker.transform.position).sqrMagnitude < 5.5f * 5.5f);

        private void PrepareOnFoot()
        {
            walker = Walker.Create(car, chaseCamera.transform);
            walker.Knocked += OnKnockedOut;
            FindShops();
            ShopFront.Prepare(car, police);
        }

        private void FindShops()
        {
            void Add(string model, Vector3 at, float yaw)
            {
                float front = model == "S_GasStation" ? -5.4f : model == "S_GasSmall" ? -3.3f : model == "B_Diner" ? 5.6f : model == "B_Shop" ? 8.4f : model == "B_Pizza" ? 8f : model == "B_Guns" ? 7.2f : model == "W_Guns" ? 6f : float.NaN;
                if (float.IsNaN(front)) return;
                Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
                shops.Add(new Shop { At = at, Guns = model.EndsWith("_Guns"), Pizza = model == "B_Pizza", Name = model == "B_Pizza" ? "TONY'S PIZZA" : model == "B_Guns" ? "GUN SHOP" : model == "W_Guns" ? "LAST CHANCE GUNS" : model == "B_Diner" ? "DINER" : model == "B_Shop" ? "CORNER SHOP" : "GAS STATION SHOP", Door = at + turn * new Vector3(0f, 0f, front), Turn = turn });
            }
            foreach (CityBuilder.BuildingGroup group in CityBuilder.Groups) foreach (CityBuilder.Building house in group.Buildings) Add(house.Name, house.Position, house.Yaw);
            foreach (WildHouse house in WorldMap.Houses) Add(house.Model, house.Position, house.Yaw);
            foreach (Vector3 pump in WorldMap.Pumps) Add("S_GasSmall", pump, WorldMap.PumpYaw(pump));
        }

        // ---- every frame ----

        private void UpdateOnFoot(float dt)
        {
            if (car.Empty && car.Health <= 0.05f) car.Health = 0.05f; // a car nobody sits in does not take the city with it
            if (changing) return;
            FindRoom();
            UpdateGun(dt);
            if (!OnFoot)
            {
                if (DriveInput.DoorPressed)
                {
                    if (Current != Activity.None) ShowBanner("NOT NOW", "Finish the job first, or hold E to quit it.", 1.8f, Say.Small, "foot");
                    else if (leaving) StopLeaving();
                    else if (car.Body.linearVelocity.magnitude > 22f) ShowBanner("TOO FAST", "Slow down to get out.", 1.4f, Say.Small, "foot");
                    else { leaving = true; leaveIn = 4f; }
                }
                if (leaving)
                {
                    // First it brakes, then the door opens.
                    leaveIn -= dt;
                    if (leaveIn <= 0f || Current != Activity.None) StopLeaving();
                    else if (car.Body.linearVelocity.magnitude < 1.5f) { StopLeaving(); GetOut(); }
                    else { car.HoldBrakes = true; Prompt = "Stopping..."; }
                }
                else if (DriveInput.ItemPressed > 0) UseItem(DriveInput.ItemPressed - 1);
                return;
            }
            Vector3 me = walker.transform.position;
            car.Freeze((car.transform.position - me).sqrMagnitude > (car.Body.isKinematic ? 105f * 105f : 120f * 120f));
            for (int i = leftCars.Count - 1; i >= 0; i--) if (leftCars[i] == null) leftCars.RemoveAt(i);
            foreach (CityWall wall in walls)
            {
                float away = FromWall(wall, me);
                float rim = 0.6f + Mathf.Max(0f, wall.Edge - 2f);
                if (away > rim || away < -12f || !Blocked(wall)) continue;
                walker.Push(new Vector3(me.x - wall.Town.Centre.x, 0f, me.z - wall.Town.Centre.z).normalized * Mathf.Min(rim - away, 12f * dt));
            }
            UpdateKeeper(me);
            if (me.y < -40f) walker.Place(NearestRoad(me));
            if (walker.Busy) return;
            UpdateWitness(me);
            if (Prompt.Length > 0) return;
            if (DriveInput.RecoverHeld && Gun == Item.None) { walker.Place(NearestRoad(me)); return; }
            if (DriveInput.ItemPressed > 0) UseItem(DriveInput.ItemPressed - 1);

            if (Indoors) { if (Browse(me)) return; }
            else if (nearShop != null && (nearShop.Door - me).sqrMagnitude < ShopReach * ShopReach)
            {
                if (nearShop.Inside) { if (Time.time < nearShop.ShutUntil) Prompt = "They remember you. Come back later"; } // the door opens by itself
                else if (Time.time < nearShop.ShutUntil) Prompt = "They remember you. Come back later";
                else if (police.Stars > 0) Prompt = "Lose the police first";
                else
                {
                    Prompt = "Press E: " + nearShop.Name;
                    if (DriveInput.ActionPressed) { Visit = nearShop; return; }
                }
            }
            Ride ride = FindRide(me);
            if (ride.Kind == RideKind.None) return;
            if (Prompt.Length == 0) Prompt = "Press F: " + ride.Words;
            if (DriveInput.DoorPressed) StartCoroutine(GetIn(ride));
        }

        private static Vector3 NearestRoad(Vector3 from)
        {
            RoadGraph.NearestLane(from, Vector3.forward, 0f, out Vector3 spot, out Vector3 along);
            spot += Vector3.Cross(Vector3.up, along) * 3.2f;
            spot.y = WorldMap.FromHome(spot.x, spot.z) < WorldMap.HomeHalf ? 0f : WorldMap.Surface(spot.x, spot.z);
            spot.y = PoliceCar.Ground(spot) + 0.05f;
            return spot;
        }

        /// <summary>Somebody stands at the door of the closest shop.</summary>
        private void UpdateKeeper(Vector3 me)
        {
            lookIn -= Time.deltaTime;
            if (lookIn > 0f) return;
            lookIn = 0.3f;
            nearShop = null;
            float best = 45f * 45f;
            foreach (Shop shop in shops)
            {
                float away = (shop.Door - me).sqrMagnitude;
                if (away >= best) continue;
                best = away;
                nearShop = shop;
            }
            foreach (ShopFront front in ShopFront.All) if (front.Locked && !shops.Exists(s => (s.At - front.transform.position).sqrMagnitude < 4f && Time.time < s.ShutUntil)) front.Locked = false;
            if (nearShop == keeperAt) return;
            keeperAt = nearShop;
            if (keeperGo != null) Destroy(keeperGo);
            if (nearShop == null || nearShop.Inside) return; // the others stand behind their counter
            keeperGo = new GameObject("Shopkeeper");
            Vector3 at = nearShop.Door + nearShop.Turn * new Vector3(1.5f, 0f, -0.1f);
            at.y = PoliceCar.Ground(at);
            keeperGo.transform.SetPositionAndRotation(at, nearShop.Turn);
            keeperGo.AddComponent<Shopkeeper>().Initialize(car, Figure.Anybody());
        }

        // ---- in and out ----

        private static bool Blocked(Vector3 at) => UnityEngine.Physics.CheckCapsule(at + Vector3.up * 0.55f, at + Vector3.up * 1.5f, 0.24f, 1, QueryTriggerInteraction.Ignore);

        private bool leaving;
        private float leaveIn;

        private void StopLeaving() { leaving = false; if (!GameOver && countdown <= 0f) car.HoldBrakes = false; }

        private void GetOut()
        {
            bool upright = car.transform.up.y > 0.6f;
            DoorWay door = DoorWay.Player(car, -1f);
            if (Blocked(door.Outside))
            {
                DoorWay other = DoorWay.Player(car, 1f);
                if (!Blocked(other.Outside)) door = other;
            }
            car.Empty = true;
            DriveInput.OnFoot = true;
            walker.Appear(door.Outside + Vector3.up * 0.03f, Quaternion.LookRotation(Vector3.ProjectOnPlane(car.transform.right * door.Side, Vector3.up).normalized));
            car.Walker = walker.transform;
            car.WalkerVelocity = Vector3.zero;
            lookIn = 0f;
            if (!upright) return;
            walker.Held = true;
            changing = true;
            boarding = Boarding.Begin(walker.Figure, door, false, 0.85f, () =>
            {
                changing = false;
                if (walker == null || GameOver) return;
                walker.Held = false;
            });
        }

        private enum RideKind { None, Own, Left, Traffic, Police }

        private struct Ride
        {
            public RideKind Kind;
            public Transform At;
            public LeftCar Left;
            public TrafficCar Traffic;
            public PoliceCar Police;
            public string Words;
            /// <summary>Somebody sits in it, so it has to be the driver's door.</summary>
            public bool Driven => Kind == RideKind.Traffic && Traffic.Driven;
        }

        /// <summary>The closest car that the player could get into.</summary>
        private Ride FindRide(Vector3 me)
        {
            Ride ride = default;
            float best = 1.9f;
            float Gap(Transform at, Vector3 half)
            {
                Vector3 local = at.InverseTransformPoint(me);
                if (Mathf.Abs(local.y) > 2.2f || at.up.y < 0.5f) return 99f;
                return new Vector2(Mathf.Max(0f, Mathf.Abs(local.x) - half.x), Mathf.Max(0f, Mathf.Abs(local.z) - half.z)).magnitude;
            }
            void Try(float gap, Ride found) { if (gap < best) { best = gap; ride = found; } }

            Try(Gap(car.transform, car.Spec.Half) - 0.4f, new Ride { Kind = RideKind.Own, At = car.transform, Words = "get in" });
            foreach (LeftCar left in leftCars) if (left != null) Try(Gap(left.transform, left.Spec.Half) - 0.3f, new Ride { Kind = RideKind.Left, At = left.transform, Left = left, Words = left.Mine ? "get into your car" : "get in" });
            void Street(TrafficCar other)
            {
                if (other == null || !other.gameObject.activeSelf || (other.transform.position - me).sqrMagnitude > 36f || !other.Stealable || other.Body.linearVelocity.sqrMagnitude > 9f) return;
                Try(Gap(other.transform, new Vector3(0.9f, 0.6f, other.HalfLength)), new Ride { Kind = RideKind.Traffic, At = other.transform, Traffic = other, Words = "steal the " + Plain(other.Kind) });
            }
            foreach (TrafficCar other in traffic.Cars) Street(other);
            foreach (TrafficCar other in traffic.Parked) Street(other);
            foreach (TrafficCar other in traffic.InTowns) Street(other);
            foreach (PoliceCar other in police.Cars)
                if (!other.Wrecked && (other.Waiting || other.Now == PoliceCar.Duty.Block) && other.Body.linearVelocity.sqrMagnitude < 1f)
                    Try(Gap(other.transform, new Vector3(0.9f, 0.6f, 2.2f)), new Ride { Kind = RideKind.Police, At = other.transform, Police = other, Words = other.Swat ? "steal the SWAT van" : "steal the police car" });
            return ride;
        }

        private static string Plain(string kind) => kind == "C_Van" ? "van" : kind == "C_Hatch" ? "hatchback" : "sedan";

        private DoorWay DoorOf(Ride ride, float side)
        {
            switch (ride.Kind)
            {
                case RideKind.Own: return DoorWay.Player(car, side);
                case RideKind.Left: return DoorWay.Of(ride.Left.transform, ride.Left.Spec, side);
                case RideKind.Traffic: return DoorWay.Of(ride.At, ride.Traffic.Kind, side, ride.Traffic.PaintSwatch);
                default: return DoorWay.Of(ride.At, ride.Police.Swat ? "C_Van" : "C_Sedan", side, ride.Police.Swat ? Swatch.Black : Swatch.White);
            }
        }

        private bool Lost(Ride ride) => GameOver || walker.Lying || ride.At == null || !ride.At.gameObject.activeInHierarchy || ride.Kind == RideKind.Traffic && ride.Traffic.Wrecked || ride.Kind == RideKind.Police && ride.Police.Wrecked;

        private Runaway pulledOut;
        private TrafficCar entering; // waits until the player is in

        private IEnumerator GetIn(Ride ride)
        {
            PutGunAway();
            pulledOut = null;
            changing = true;
            walker.Held = true;
            if (ride.Kind == RideKind.Traffic) { entering = ride.Traffic; entering.HeldUp = true; }
            bool ok = false;
            float side = -1f;
            if (!ride.Driven && ride.At.InverseTransformPoint(walker.transform.position).x > 0f) side = 1f;
            if (!ride.Driven && Blocked(DoorOf(ride, side).Outside)) side = -side;
            DoorWay door = DoorOf(ride, side);
            // To the door, around the car if need be.
            float limit = 3.5f;
            while (limit > 0f && !Lost(ride))
            {
                float dt = Time.deltaTime;
                limit -= dt;
                Vector3 goal = door.Outside, at = walker.transform.position;
                Vector3 via = Feet.Steer(ref at, goal, dt, 0.36f);
                bool last = (via - goal).sqrMagnitude < 0.01f;
                if (dt > 0f && walker.StepTo(via, dt) && last) { ok = true; break; }
                yield return null;
            }
            if (ok && ride.Driven && !Lost(ride))
            {
                // Out you go!
                Runaway driver = Runaway.Create(walker.transform, door.Outside, Quaternion.LookRotation(Vector3.ProjectOnPlane(ride.At.right * side, Vector3.up)));
                pulledOut = driver;
                driver.Held = true;
                driver.ClearOf(ride.At, side);
                bool pulled = false;
                boarding = Boarding.Begin(driver.Figure, door, false, 0.6f, () => { pulled = true; if (driver != null) driver.Held = false; });
                CarAudio.Honk(4f);
                while (!pulled && !Lost(ride))
                {
                    // Makes room for them, and holds on.
                    if (Time.deltaTime > 0f && walker.StepTo(door.Outside - ride.At.forward * 0.95f, Time.deltaTime * 0.5f)) { walker.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(ride.At.right * -side + ride.At.forward, Vector3.up)); walker.Reach(); }
                    yield return null;
                }
                if (driver != null) driver.Held = false;
            }
            if (ok && !Lost(ride))
            {
                boarded = false;
                boarding = Boarding.Begin(walker.Figure, door, true, 0.85f, () => boarded = true);
                while (!boarded && !Lost(ride)) yield return null;
                ok = boarded && !Lost(ride);
                if (!ok && boarding != null) Destroy(boarding.gameObject);
            }
            else ok = false;
            changing = false;
            entering = null;
            if (!ok)
            {
                if (ride.Kind == RideKind.Traffic && ride.Traffic != null) ride.Traffic.HeldUp = false;
                if (!GameOver && walker.gameObject.activeSelf && !walker.Lying) { walker.Held = false; walker.StandStraight(); }
                yield break;
            }
            TakeOver(ride);
        }

        /// <summary>From here on the player drives this one.</summary>
        private void TakeOver(Ride ride)
        {
            if (ride.Kind != RideKind.Own)
            {
                LeftCar old = LeftCar.Leave(car, damage);
                CarSpec spec;
                float health = 1f, fuel;
                Beamer.Vehicle.CarDamage.Scars scars = null;
                Vector3 at = ride.At.position;
                Quaternion turn = ride.At.rotation;
                if (ride.Kind == RideKind.Left)
                {
                    spec = ride.Left.Spec;
                    health = ride.Left.Health;
                    fuel = ride.Left.Fuel;
                    scars = ride.Left.Scars;
                    leftCars.Remove(ride.Left);
                    ride.Left.gameObject.SetActive(false);
                    Destroy(ride.Left.gameObject);
                }
                else if (ride.Kind == RideKind.Traffic)
                {
                    spec = StolenCars.Make(ride.Traffic.Kind, ride.Traffic.Shape, ride.Traffic.PaintSwatch, false);
                    fuel = UnityEngine.Random.Range(0.35f, 0.95f);
                    bool driven = ride.Traffic.Driven;
                    ride.Traffic.Taken();
                    if (driven) police.Report("Cars stolen", 1.05f, "You threw somebody out of their car.", false, false, pulledOut);
                    pulledOut = null;
                    if (!driven) police.Report("Cars stolen", 0.6f, "You took somebody's car.");
                    AddToChain(driven ? "CARJACK" : "CAR THIEF", 60f, true);
                }
                else
                {
                    spec = StolenCars.Make(ride.Police.Swat ? "C_Van" : "C_Sedan", ride.Police.Shape, ride.Police.Swat ? Swatch.Black : Swatch.White, true);
                    fuel = 0.9f;
                    police.HandOver(ride.Police);
                    police.Report("Police cars stolen", 2f, "You took a police car. Really?");
                    AddToChain("COP CAR!", 250f, true);
                }
                leftCars.Add(old);
                Garage.Borrow(spec.Shape != null ? spec : null);
                Beamer.Vehicle.CarBuilder.Fit(car, damage, car.GetComponent<CarEffects>(), true);
                PlaceRoofSign();
                car.Become(at, turn, health, fuel);
                if (scars != null) damage.GiveBack(scars);
                ForgetCars();
                if (ride.Kind == RideKind.Traffic || ride.Kind == RideKind.Police) TellWorth(spec, health);
            }
            else
            {
                car.Freeze(false);
            }
            InTheCar();
        }

        private void InTheCar()
        {
            walker.Held = false;
            walker.Hide();
            car.Walker = null;
            car.Empty = false;
            DriveInput.OnFoot = false;
            if (keeperGo != null) Destroy(keeperGo);
            keeperAt = nearShop = null;
        }

        /// <summary>Only so many cars stay where they were left. The player's own is never forgotten.</summary>
        private void ForgetCars()
        {
            while (leftCars.Count > 4)
            {
                LeftCar worst = null;
                foreach (LeftCar left in leftCars)
                    if (!left.Mine && (worst == null || (left.transform.position - car.Place).sqrMagnitude > (worst.transform.position - car.Place).sqrMagnitude)) worst = left;
                if (worst == null) return;
                leftCars.Remove(worst);
                Destroy(worst.gameObject);
            }
        }

        /// <summary>Whatever happened: the player sits in their own car again, and all others are gone.</summary>
        private void BackInOwnCar()
        {
            StopAllCoroutines();
            EndTow();
            if (entering != null) entering.HeldUp = false;
            entering = null;
            if (pulledOut != null) pulledOut.Held = false;
            Curtain = 0f;
            PutGunAway();
            if (boarding != null) Destroy(boarding.gameObject);
            changing = false;
            StopLeaving();
            if (OnFoot) InTheCar();
            foreach (LeftCar left in leftCars) if (left != null) Destroy(left.gameObject);
            leftCars.Clear();
            walker.Heal(1f);
            if (Garage.Borrowed == null) return;
            Garage.Borrow(null);
            Beamer.Vehicle.CarBuilder.Fit(car, damage, car.GetComponent<CarEffects>(), true);
            PlaceRoofSign();
        }

        /// <summary>The main menu is about to put the car somewhere else, and the player has to come along.</summary>
        public void ComeAlong()
        {
            if (OnFoot) BackInOwnCar();
        }

        /// <summary>From the pause menu.</summary>
        public void GoHome()
        {
            if (GameOver) return;
            BackInOwnCar();
            car.Recover(true);
        }

        private void OnKnockedOut()
        {
            if (GameOver) return;
            int bill = Mathf.Min(Wallet, Mathf.Clamp(Mathf.RoundToInt(Wallet * 0.03f / 50f) * 50, 100, 1500));
            if (bill > 0) Spend(bill);
            BankChain();
            police.Clear();
            BackInOwnCar();
            car.Recover(false);
            ShowBanner("KNOCKED OUT", bill > 0 ? "The doctor took " + bill.ToString("N0") + " points. Your car is here." : "You wake up in your car.", 4f, Say.Now);
        }

        /// <summary>A shot found the player.</summary>
        public void WalkerShot(float amount, Vector3 from) => walker.Hurt(amount, from);

        // ---- things ----

        private bool NearCar => (car.transform.position - walker.transform.position).sqrMagnitude < Mathf.Pow(car.Spec.Half.z + 2.4f, 2f);

        /// <summary>Uses one thing from the bag. Tells the player why if that does not work.</summary>
        public void UseItem(int slot)
        {
            if (GameOver || changing || slot < 0 || slot >= Inventory.Slots) return;
            Item item = Inventory.Bag[slot].Item;
            if (Inventory.Bag[slot].Count <= 0 || OnFoot && walker.Busy) return;
            if (IsGun(item))
            {
                if (!OnFoot) ShowBanner("BOTH HANDS ON THE WHEEL", "Get out of the car first (F).", 1.8f, Say.Small, "item");
                else DrawGun(item);
                return;
            }
            void Small(string why) => ShowBanner(Inventory.Of(item).Name.ToUpperInvariant(), why, 1.8f, Say.Small, "item");
            if (Inventory.Of(item).Worth > 0) { Small("Sell it at a shop."); return; }
            if (item == Item.Candy || item == Item.Sandwich || item == Item.Energy || item == Item.Slice || item == Item.Pizza)
            {
                if (item != Item.Energy && walker.Health > 0.99f) { Small("You are not hungry."); return; }
                void Eaten()
                {
                    if (GameOver || Inventory.Bag[slot].Item != item) return; // the bag was changed
                    Inventory.Remove(false, slot);
                    if (item == Item.Energy) { walker.Boost(40f); Small("Wide awake!"); } else walker.Heal(item == Item.Candy ? 0.2f : item == Item.Slice ? 0.4f : item == Item.Pizza ? 1f : 0.6f);
                    CarAudio.Tick(2);
                }
                if (OnFoot) walker.Act(item, 1.5f, true, Vector3.zero, Eaten); else Eaten();
                return;
            }
            if (!OnFoot) { Small("Get out of the car first (F)."); return; }
            if (!NearCar) { Small("Go to your car first."); return; }
            if (item == Item.RepairKit)
            {
                if (!damage.Broken) { Small("The car is fine."); return; }
                Work(item, slot, 3f, () => { damage.Repair(); car.Punctured = 0f; car.Cool(500f); ShowBanner("REPAIRED", "Good as new.", 1.8f, Say.Small, "item"); });
            }
            else
            {
                if (car.FuelFraction > 0.97f) { Small("The tank is full."); return; }
                Work(item, slot, 2.4f, () => { car.Refuel(car.FuelCapacityLiters * 0.4f); ShowBanner("REFUELLED", "", 1.6f, Say.Small, "item"); });
            }
        }

        private void Work(Item item, int slot, float seconds, System.Action finished)
        {
            CarAudio.Thunk(0.25f);
            walker.Act(item, seconds, false, car.transform.position, () =>
            {
                if (GameOver || Inventory.Bag[slot].Item != item) return; // fell over, or the bag was changed
                Inventory.Remove(false, slot);
                finished();
                CarAudio.Chime();
            });
        }

        public bool Buy(Item item)
        {
            if (!Inventory.HasRoom(item) || !CanPay(Inventory.Of(item).Price) || !Spend(Inventory.Of(item).Price)) return false;
            Inventory.Add(item);
            CarAudio.Chime();
            return true;
        }

        public void Sell(int slot)
        {
            int worth = Inventory.Of(Inventory.Bag[slot].Item).Worth;
            if (Inventory.Bag[slot].Count <= 0 || worth <= 0) return;
            Inventory.Remove(false, slot);
            Earn(worth);
            CarAudio.Chime();
        }

        /// <summary>Straight into the jacket. The shop throws the player out and calls the police.</summary>
        public bool Shoplift(Shop shop, Item item)
        {
            if (!Inventory.Add(item)) return false;
            shop.ShutUntil = Time.time + 150f;
            CarAudio.Alarm(0.5f);
            police.Report("Shoplifting", Inventory.Of(item).Price >= 350 ? 1.3f : 1.02f, "The shopkeeper saw that.", false, true);
            if (IsGun(item)) police.Report("Guns stolen", 1.2f, "The shopkeeper pressed the alarm.", false, true);
            foreach (ShopFront front in ShopFront.All) if ((front.transform.position - shop.At).sqrMagnitude < 4f) front.Locked = true;
            AddToChain("SHOPLIFTER", 40f, true);
            return true;
        }
    }

    /// <summary>Waits at the door of a shop and turns to whoever comes near.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // statics are reset by hand
    public sealed class Shopkeeper : MonoBehaviour
    {
        private Beamer.Vehicle.CubeCarController player;
        private Figure figure;
        private float time, scared;
        private Quaternion home;
        /// <summary>Shot. Somebody else is there when the shop opens again.</summary>
        public bool Down { get; private set; }
        /// <summary>The officer at the desk of a police station.</summary>
        public bool Law { get; private set; }
        /// <summary>Everybody who stands in or in front of a shop right now.</summary>
        public static readonly List<Shopkeeper> All = new List<Shopkeeper>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => All.Clear();

        private void OnEnable() => All.Add(this);
        private void OnDisable() => All.Remove(this);

        /// <summary>Hands up for a while.</summary>
        public static void Scare(Vector3 from)
        {
            foreach (Shopkeeper one in All) if ((one.transform.position - from).sqrMagnitude < 14f * 14f) one.scared = 9f;
        }

        public void Shot(Vector3 push)
        {
            if (Down) return;
            Down = true;
            figure.GoLimp(push + Vector3.up * 1.6f, Vector3.Cross(Vector3.up, push.normalized) * 4f);
        }

        public void Initialize(Beamer.Vehicle.CubeCarController who, Look look, bool law = false)
        {
            player = who;
            Law = law;
            home = transform.rotation;
            figure = Figure.Create(look, transform);
        }

        private void Update()
        {
            if (Down) return;
            time += Time.deltaTime;
            scared -= Time.deltaTime;
            Vector3 to = player.Place - transform.position;
            to.y = 0f;
            bool near = to.sqrMagnitude < 64f && to.sqrMagnitude > 0.1f;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, near ? Quaternion.LookRotation(to) : home, 200f * Time.deltaTime);
            figure.Idle(time);
            if (scared > 0f)
            {
                float shake = Mathf.Sin(time * 31f) * 3f;
                figure.ArmR.localRotation = Quaternion.Euler(-168f + shake, 0f, 12f);
                figure.ArmL.localRotation = Quaternion.Euler(-168f - shake, 0f, -12f);
                return;
            }
            if (near && to.sqrMagnitude > 9f) figure.ArmR.localRotation = Quaternion.Euler(-150f, 0f, 14f + Mathf.Sin(time * 9f) * 20f);
        }
    }
}
