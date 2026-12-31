using System;
using System.Collections.Generic;
using UnityEngine;

namespace Beamer.Game
{
    public enum Upgrade { Engine, Tank, Suspension, Tyres, Nitro, Armor }

    /// <summary>The space behind the windows, in metres from the middle of the car.</summary>
    public struct Cabin
    {
        /// <summary>Height of the lower edge of the windows.</summary>
        public float Belt;
        /// <summary>How far the bodywork bulges up above that; the floor lies on top of it.</summary>
        public float Bulge;
        public float Back, Front, HalfBack, HalfFront;
        /// <summary>Between the driver's shoulders.</summary>
        public Vector3 Seat;
        /// <summary>Size of the driver, so everybody fits under the roof.</summary>
        public float Scale;
    }

    /// <summary>Everything that makes one car drive differently from another. The numbers are for a car without upgrades.</summary>
    public sealed class CarSpec
    {
        public string Id, Name, Line, Model;
        public int Price;
        /// <summary>What upgrades cost for this car, compared with the coupe.</summary>
        public float Cost = 1f;
        /// <summary>Blueprints needed before it can be bought.</summary>
        public string[] Needs = new string[0];
        public bool TakesArmor;
        /// <summary>Degrees of slope it gets up on top of what a normal car can.</summary>
        public float Climb;
        /// <summary>How much smoke the tyres make while braking.</summary>
        public float BrakeSmoke = 1f;

        public float Mass, WheelRadius, Travel, Spring, Damper, AntiRoll, WheelMass, Torque, FinalDrive, Grip, SteerLow, SteerHigh, Nitro, Fuel, Thirst, Drag, Downforce, Toughness;
        public Vector3 CentreOfMass, Exhaust, Lamp, Engine, Eye, Half;
        public float CameraDistance, CameraHeight;
        public Cabin Cabin;
        /// <summary>Solid boxes: centre and size.</summary>
        public (Vector3 Centre, Vector3 Size)[] Boxes;
        /// <summary>The model from traffic that this car was, or null for the cars from the garage. Its body is <see cref="Shape"/>.</summary>
        public string Kind;
        public Mesh Shape;
        public Beamer.World.Swatch Paint;

        /// <summary>0 to 1, for the bars in the garage: speed, power, handling, toughness.</summary>
        public float[] Bars;
    }

    /// <summary>What the player owns: cars, their upgrades, the map and blueprints. Kept forever, like the points that pay for it.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // reset by hand at start-up
    public static class Garage
    {
        public const int MaxLevel = 3;
        private const string CarKey = "beamer.car", OwnKey = "beamer.own.", UpKey = "beamer.up.", MapKey = "beamer.map", PrintKey = "beamer.print.", StartKey = "beamer.startcar", CityKey = "beamer.city.", PlansKey = "beamer.coupeplans";
        private static readonly int[] UpgradePrices = { 1500, 4000, 10000 }, MapPrices = { 2500, 6000, 15000 };

        public static readonly CarSpec[] Cars =
        {
            new CarSpec
            {
                Id = "pip", Name = "PIP", Line = "Your first car. Tiny, cheap to upgrade and turns on a coin.", Model = "PlayerPip", Cost = 0.6f, BrakeSmoke = 0.3f,
                Mass = 780f, WheelRadius = 0.29f, Travel = 0.18f, Spring = 27500f, Damper = 2750f, AntiRoll = 5200f, WheelMass = 14f, Torque = 262f, FinalDrive = 4.35f,
                Grip = 1.85f, SteerLow = 40f, SteerHigh = 8.5f, Nitro = 4700f, Fuel = 38f, Thirst = 0.6f, Drag = 1f, Downforce = 0.8f, Toughness = 1.1f,
                CentreOfMass = new Vector3(0f, 0.34f, 0.03f), Exhaust = new Vector3(0.30f, 0.24f, -1.6f), Lamp = new Vector3(0.56f, 0.7f, -1.52f), Engine = new Vector3(0f, 0.85f, 1.0f), Eye = new Vector3(0f, 1.2f, 0.35f),
                Half = new Vector3(0.74f, 0.6f, 1.45f), CameraDistance = 0.86f, CameraHeight = 1.05f,
                Cabin = new Cabin { Belt = 0.895f, Bulge = 0.045f, Back = -1.3f, Front = 0.64f, HalfBack = 0.585f, HalfFront = 0.625f, Seat = new Vector3(-0.29f, 0.97f, -0.16f), Scale = 0.95f },
                Boxes = new[] { (new Vector3(0f, 0.58f, 0f), new Vector3(1.48f, 0.54f, 3f)), (new Vector3(0f, 1.12f, -0.42f), new Vector3(1.12f, 0.58f, 1.5f)) },
                Bars = new[] { 0.55f, 0.5f, 0.95f, 0.25f }
            },
            new CarSpec
            {
                Id = "coupe", Name = "COUPE", Line = "Fast, loves to drift, and can wear armor.", Model = "PlayerCoupe", TakesArmor = true, Price = 12000, Needs = new[] { "coupe", "coupe2", "coupe3" },
                Mass = 1200f, WheelRadius = 0.35f, Travel = 0.22f, Spring = 42000f, Damper = 4200f, AntiRoll = 7000f, WheelMass = 22f, Torque = 470f, FinalDrive = 4.6f,
                Grip = 1.7f, SteerLow = 34f, SteerHigh = 7f, Nitro = 9500f, Fuel = 55f, Thirst = 1f, Drag = 0.9f, Downforce = 1.1f, Toughness = 1f,
                CentreOfMass = new Vector3(0f, 0.36f, 0.04f), Exhaust = new Vector3(0.52f, 0.31f, -2.3f), Lamp = new Vector3(0.62f, 0.72f, -2.25f), Engine = new Vector3(0f, 0.95f, 1.5f), Eye = new Vector3(0f, 1.22f, 0.55f),
                Half = new Vector3(0.85f, 0.6f, 2.1f), CameraDistance = 1f, CameraHeight = 1.15f,
                Cabin = new Cabin { Belt = 0.96f, Bulge = 0.075f, Back = -1.42f, Front = 0.62f, HalfBack = 0.66f, HalfFront = 0.745f, Seat = new Vector3(-0.32f, 0.95f, -0.32f), Scale = 0.82f },
                Boxes = new[] { (new Vector3(0f, 0.62f, 0f), new Vector3(1.78f, 0.58f, 4.36f)), (new Vector3(0f, 1.1f, -0.38f), new Vector3(1.25f, 0.46f, 1.6f)) },
                Bars = new[] { 0.85f, 0.75f, 0.7f, 0.45f }
            },
            new CarSpec
            {
                Id = "titan", Name = "TITAN", Line = "A monster truck. Traffic is just another kind of road.", Model = "PlayerTitan", Climb = 9f, Price = 150000, Cost = 2.5f, Needs = new[] { "titan1", "titan2", "titan3", "titan4" },
                Mass = 2800f, WheelRadius = 0.82f, Travel = 0.62f, Spring = 44000f, Damper = 8200f, AntiRoll = 13000f, WheelMass = 85f, Torque = 1060f, FinalDrive = 11.6f,
                Grip = 1.5f, SteerLow = 32f, SteerHigh = 7f, Nitro = 23000f, Fuel = 95f, Thirst = 1.6f, Drag = 3f, Downforce = 2.2f, Toughness = 0.35f,
                CentreOfMass = new Vector3(0f, 0.72f, 0.04f), Exhaust = new Vector3(0.46f, 1.05f, -2.55f), Lamp = new Vector3(0.8f, 1.7f, -2.65f), Engine = new Vector3(0f, 2.05f, 1.6f), Eye = new Vector3(0f, 2.42f, 0.9f),
                Half = new Vector3(0.95f, 1.5f, 2.5f), CameraDistance = 1.5f, CameraHeight = 2.1f,
                Cabin = new Cabin { Belt = 2.045f, Bulge = 0.03f, Back = -0.66f, Front = 0.78f, HalfBack = 0.8f, HalfFront = 0.81f, Seat = new Vector3(-0.38f, 2.12f, -0.06f), Scale = 1f },
                Boxes = new[] { (new Vector3(0f, 1.56f, 0f), new Vector3(1.86f, 0.84f, 5f)), (new Vector3(0f, 2.28f, -0.1f), new Vector3(1.44f, 0.62f, 1.25f)) },
                Bars = new[] { 0.65f, 0.9f, 0.45f, 1f }
            }
        };

        /// <summary>Id, name, and a hint where to look. The director adds the direction.</summary>
        public static readonly (string Id, string Name, string Hint)[] Blueprints =
        {
            ("engine", "ENGINE", "a mechanic off the Mesa Highway"), ("tank", "FUEL TANK", "a dry gas stop off the Sunrise Highway"), ("suspension", "SUSPENSION", "Fay, near the ramps in Beamer City"),
            ("tyres", "TYRES", "a hill of tyres off the Sunrise Highway"), ("nitro", "NITRO", "win any medal in the street race"), ("armor", "ARMOR", "win any medal in Smash Rush"),
            ("map", "MAPS", "an old cabin off the Evergreen Highway"), ("coupe", "COUPE BODY", "win any medal with the pizza job"),
            ("coupe2", "COUPE GEARBOX", "a chest at an empty house off the Avalanche Highway"), ("coupe3", "COUPE WHEELS", "a chest at an empty house off the Timberline Highway"),
            ("titan1", "TITAN FRAME", "a yard full of junk on Frostpeak Pass"), ("titan2", "TITAN WHEELS", "a lonely house off the Timberline Highway"),
            ("titan3", "TITAN ENGINE", "a bee farm in the northern woods"), ("titan4", "TITAN AXLES", "a hut up the track from the ice lake")
        };

        /// <summary>Something was bought, found or swapped.</summary>
        public static event Action Changed;
        /// <summary>The car being driven: the own one, or one that was borrowed without asking.</summary>
        public static CarSpec Car => Borrowed ?? own;
        /// <summary>The own car that was chosen last, wherever it stands.</summary>
        public static CarSpec Mine => own;
        private static CarSpec own;
        /// <summary>A stolen car. It is never saved.</summary>
        public static CarSpec Borrowed { get; private set; }

        public static void Borrow(CarSpec car) => Borrowed = car;

        public static int MapLevel { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Load()
        {
            Changed = null;
            Reload();
        }

        public static void Reload()
        {
            trial = null;
            Borrowed = null;
            StartInPip();
            LockFreeCoupe();
            Read();
        }

        private static void Read()
        {
            string id = PlayerPrefs.GetString(CarKey, Cars[0].Id);
            own = Array.Find(Cars, c => c.Id == id && Owned(c)) ?? Cars[0];
            MapLevel = Mathf.Clamp(PlayerPrefs.GetInt(MapKey, 0), 0, MaxLevel);
        }

        // ---- test mode (Ctrl+F), temporary ----

        /// <summary>What was bought while testing. It is forgotten afterwards; the real save is not touched. Null when not testing.</summary>
        private static Dictionary<string, int> trial;
        public static bool Testing => trial != null;

        public static void Test(bool on)
        {
            trial = on ? new Dictionary<string, int>() : null;
            if (!on) Read();
            Changed?.Invoke();
        }

        private static int Get(string key) => trial != null && trial.TryGetValue(key, out int value) ? value : PlayerPrefs.GetInt(key, 0);

        private static void Set(string key, int value)
        {
            if (trial != null) trial[key] = value;
            else PlayerPrefs.SetInt(key, value);
        }

        // ---- old saves ----

        /// <summary>Once: everybody begins in the Pip.</summary>
        private static void StartInPip()
        {
            if (PlayerPrefs.GetInt(StartKey, 0) == 1) return;
            if (HasBlueprint("pip")) PlayerPrefs.SetInt(PrintKey + "coupe", 1);
            PlayerPrefs.DeleteKey(CarKey);
            PlayerPrefs.SetInt(StartKey, 1);
            PlayerPrefs.Save();
        }

        /// <summary>Once: the coupe was a gift to old players. Without its blueprint it was never bought, so it goes back behind the blueprints. Its upgrades stay.</summary>
        private static void LockFreeCoupe()
        {
            if (PlayerPrefs.GetInt(PlansKey, 0) == 1) return;
            if (PlayerPrefs.GetInt(PrintKey + "coupe", 0) == 0) PlayerPrefs.DeleteKey(OwnKey + "coupe");
            PlayerPrefs.SetInt(PlansKey, 1);
            PlayerPrefs.Save();
        }

        private static void Save()
        {
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        // ---- cars ----

        public static bool Owned(CarSpec car) => car.Id == "pip" || Get(OwnKey + car.Id) == 1;

        public static void Choose(CarSpec car)
        {
            own = car;
            Borrowed = null;
            if (!Testing) PlayerPrefs.SetString(CarKey, car.Id);
            Save();
        }

        public static void Own(CarSpec car)
        {
            Set(OwnKey + car.Id, 1);
            Save();
        }

        /// <summary>The first blueprint still missing for a car, or null.</summary>
        public static string Missing(CarSpec car) => Array.Find(car.Needs, id => !HasBlueprint(id));

        // ---- upgrades ----

        public static int Level(CarSpec car, Upgrade kind) => Mathf.Clamp(Get(UpKey + car.Id + "." + kind), 0, MaxLevel);
        public static int Level(Upgrade kind) => Level(Car, kind);
        public static int Price(CarSpec car, int level) => Mathf.RoundToInt(UpgradePrices[level] * car.Cost / 100f) * 100;
        public static int MapPrice(int level) => MapPrices[level];
        /// <summary>The first step of everything can simply be bought; the rest needs a blueprint.</summary>
        public static bool Unlocked(string blueprint, int level) => level == 0 || HasBlueprint(blueprint);
        public static string BlueprintFor(Upgrade kind) => kind.ToString().ToLowerInvariant();

        public static void Improve(CarSpec car, Upgrade kind)
        {
            Set(UpKey + car.Id + "." + kind, Level(car, kind) + 1);
            Save();
        }

        public static void ImproveMap()
        {
            MapLevel = Mathf.Min(MaxLevel, MapLevel + 1);
            Set(MapKey, MapLevel);
            Save();
        }

        // ---- cities ----

        public static bool CityOpen(string id) => Get(CityKey + id) == 1;

        public static void OpenCity(string id)
        {
            Set(CityKey + id, 1);
            Save();
        }

        // ---- blueprints ----

        /// <summary>Really found, also while testing.</summary>
        private static bool Holds(string id) => PlayerPrefs.GetInt(PrintKey + id, 0) == 1;
        public static bool HasBlueprint(string id) => Testing || Holds(id);
        public static int BlueprintsFound { get { int n = 0; foreach ((string id, _, _) in Blueprints) if (Holds(id)) n++; return n; } }
        public static string BlueprintName(string id) => Array.Find(Blueprints, b => b.Id == id).Name;
        public static string BlueprintHint(string id) => Array.Find(Blueprints, b => b.Id == id).Hint;

        /// <summary>False when it was already there.</summary>
        public static bool AddBlueprint(string id)
        {
            if (Holds(id)) return false;
            PlayerPrefs.SetInt(PrintKey + id, 1);
            Save();
            return true;
        }
    }
}
