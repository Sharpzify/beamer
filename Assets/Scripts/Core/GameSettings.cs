using System;
using UnityEngine;

namespace Beamer.Core
{
    /// <summary>One line in the settings menu: a fixed list of choices, remembered between sessions.</summary>
    public sealed class Setting
    {
        public readonly string Key, Label;
        public readonly string[] Choices;
        public readonly int Default;
        public int Value { get; private set; }
        public string Text => Choices[Value];

        public Setting(string key, string label, int standard, params string[] choices)
        {
            Key = "beamer.set." + key;
            Label = label;
            Default = standard;
            Choices = choices;
            Value = Mathf.Clamp(PlayerPrefs.GetInt(Key, standard), 0, choices.Length - 1);
        }

        public void Store(int value)
        {
            Value = Mathf.Clamp(value, 0, Choices.Length - 1);
            PlayerPrefs.SetInt(Key, Value);
        }
    }

    /// <summary>Everything the player can change. Other scripts read the values; the menu writes them through Set.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // statics are reset by hand at start-up
    public static class GameSettings
    {
        private const int Custom = 4;
        private static readonly int[] TrafficCounts = { 0, 5, 10, 18, 25, 35, 50 };
        private static readonly float[] Scales = { 0.5f, 0.6f, 0.7f, 0.8f, 0.9f, 1f };

        public static Setting Preset, Resolution, AutoResolution, Shadows, AntiAliasing, ViewDistance, FrameLimit, FpsCounter, Water, Glass, SkipHidden;
        public static Setting Traffic, TrafficArea, TrafficStyle, Damage, FuelUse, FieldOfView, CameraShake, SlowMotion, Units, HealthBar, CrazyDrivers, RoadArrows;
        public static Setting Particles, LooseItems, StreetItems, TrafficBrain, ParkedCars, BlastDetail, SkidMarks, TrafficDents, SmallShadows, Scenery, ScreenEffects, Weather;
        public static Setting MasterVolume, EngineVolume;

        public static Setting Season, TimeOfDay, SkyWeather, DayLength, Clouds, Police, Driver;

        /// <summary>Menu pages, in order.</summary>
        public static Setting[] GraphicsPage, PerformancePage, GamePage, WorldPage, SoundPage;

        public static event Action Changed;

        public static float RenderScale => Scales[Resolution.Value];
        public static float ShadowDistance => Shadows.Value <= 1 ? 45f : Shadows.Value == 2 ? 85f : 130f;
        /// <summary>Far shadows cover more ground, so they need a bigger map and more slices to stay sharp.</summary>
        public static int ShadowMapSize => Shadows.Value == 3 ? 4096 : 2048;
        public static int ShadowSlices => Shadows.Value == 3 ? 3 : 2;
        public static int Msaa => 1 << AntiAliasing.Value;
        public static float PropDistance => ViewDistance.Value == 0 ? 95f : ViewDistance.Value == 1 ? 170f : 280f;
        public static int TrafficCount => TrafficCounts[Traffic.Value];
        public static float DamageScale => Damage.Value == 0 ? 0f : Damage.Value == 1 ? 0.5f : Damage.Value == 2 ? 1f : 1.6f;
        public static float FuelScale => FuelUse.Value == 0 ? 0f : FuelUse.Value == 1 ? 0.4f : 1f;
        public static float BaseFieldOfView => FieldOfView.Value == 0 ? 54f : FieldOfView.Value == 1 ? 62f : 72f;
        public static float ShakeScale => CameraShake.Value * 0.5f;
        /// <summary>Share of the normal amount of smoke, sparks and fire.</summary>
        public static float ParticleShare => Particles.Value == 0 ? 0f : Particles.Value == 1 ? 0.35f : 1f;
        public static int LooseLimit => LooseItems.Value == 0 ? 12 : LooseItems.Value == 1 ? 25 : LooseItems.Value == 2 ? 60 : 1000;
        public static float CrazyShare => CrazyDrivers.Value == 0 ? 0f : CrazyDrivers.Value == 1 ? 0.02f : CrazyDrivers.Value == 2 ? 0.05f : 0.1f;
        /// <summary>How far away houses, trees and rocks of the wide world are built.</summary>
        public static float SceneryReach => Scenery.Value == 0 ? 230f : Scenery.Value == 1 ? 310f : 400f;
        public static bool Metric => Units.Value == 1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Load()
        {
            Changed = null;
            Reload();
        }

        public static void Reload()
        {
            // There used to be one preset fewer; keep what the player had picked.
            if (PlayerPrefs.HasKey("beamer.set.preset") && !PlayerPrefs.HasKey("beamer.set.preset2"))
                PlayerPrefs.SetInt("beamer.set.preset2", PlayerPrefs.GetInt("beamer.set.preset") + 1);
            Preset = new Setting("preset2", "Quality preset", 2, "Very low", "Low", "Medium", "High", "Custom");
            Resolution = new Setting("scale", "3D resolution", 5, "50%", "60%", "70%", "80%", "90%", "100%");
            AutoResolution = new Setting("auto", "Lower resolution if slow", 1, "Off", "On");
            Shadows = new Setting("shadows", "Shadows", 2, "Off", "Near", "Medium", "Far");
            AntiAliasing = new Setting("msaa", "Smooth edges", 1, "Off", "2x", "4x");
            ViewDistance = new Setting("view", "Small object distance", 1, "Near", "Medium", "Far");
            FrameLimit = new Setting("fps", "Frame rate limit", 2, "30", "60", "Match screen", "Unlimited");
            FpsCounter = new Setting("counter", "FPS counter (F3)", 1, "Off", "On");

            Water = new Setting("water", "Water", 2, "Simple", "Flowing", "Realistic");
            Glass = new Setting("glass", "Frosted glass", 2, "Off", "Menus only", "Everywhere");

            SkipHidden = new Setting("occlusion", "Skip hidden buildings", 1, "Off", "On");

            Particles = new Setting("particles", "Smoke, sparks and fire", 2, "Off", "Less", "Full");
            LooseItems = new Setting("loose", "Loose objects at once", 2, "12", "25", "60", "No limit");
            StreetItems = new Setting("items", "Trees and street objects", 2, "Few", "Most", "All");
            TrafficBrain = new Setting("brain", "Traffic AI", 1, "Simple", "Smart");
            ParkedCars = new Setting("parked", "Parked cars", 1, "Off", "On");
            BlastDetail = new Setting("blast", "City explosion", 1, "Simple", "Full");
            SkidMarks = new Setting("skids", "Tyre marks", 1, "Off", "On");
            TrafficDents = new Setting("dents", "Dents on other cars", 1, "Off", "On");
            SmallShadows = new Setting("smallshadows", "Shadows of small objects", 1, "Off", "On");

            Scenery = new Setting("scenery", "Scenery distance", 2, "Near", "Medium", "Far");
            ScreenEffects = new Setting("effects", "Screen effects", 1, "Off", "On");
            Weather = new Setting("weather", "Rain and snow", 2, "Off", "Light", "Full");

            Traffic = new Setting("traffic", "Traffic cars", 3, Array.ConvertAll(TrafficCounts, n => n.ToString()));
            TrafficArea = new Setting("spread", "Traffic drives", 0, "Near you", "Whole city");
            TrafficStyle = new Setting("drivers", "Traffic behavior", 1, "Calm", "Normal", "Erratic", "Chaos");
            CrazyDrivers = new Setting("crazy", "Crazy drivers", 2, "None", "2%", "5%", "10%");
            RoadArrows = new Setting("arrows", "Arrows on the road", 1, "Off", "On");
            Damage = new Setting("damage", "Crash damage", 2, "None", "Light", "Normal", "Heavy");
            FuelUse = new Setting("fuel", "Fuel use", 2, "Off", "Slow", "Normal");
            FieldOfView = new Setting("fov", "Field of view", 1, "Narrow", "Normal", "Wide");
            CameraShake = new Setting("shake", "Camera shake", 2, "Off", "Low", "Normal");
            SlowMotion = new Setting("slowmo", "Slow motion on big crashes", 1, "Off", "On");
            Units = new Setting("units", "Speed", 0, "MPH", "KM/H");
            HealthBar = new Setting("health", "Health bar", 0, "Fades out", "Always visible");

            Season = new Setting("season", "Season", 0, "Changes daily", "Spring", "Summer", "Autumn", "Winter");
            TimeOfDay = new Setting("time", "Time of day", 0, "Clock runs", "Morning", "Day", "Evening", "Night");
            DayLength = new Setting("day", "A day lasts", 1, "12 minutes", "24 minutes", "48 minutes");
            SkyWeather = new Setting("sky", "Weather", 0, "Changes", "Clear", "Cloudy", "Rain", "Storm");
            Clouds = new Setting("clouds", "Clouds", 1, "Off", "On");
            Police = new Setting("police", "Police", 3, "Off", "Relaxed", "Normal", "Tough");
            Driver = new Setting("driver", "Driver in the car", 1, "Hidden", "Visible");

            MasterVolume = new Setting("volume", "Master volume", 10, Percents());
            EngineVolume = new Setting("engine", "Engine volume", 10, Percents());

            GraphicsPage = new[] { Preset, Resolution, AutoResolution, Shadows, AntiAliasing, ViewDistance, SkipHidden, Water, Glass, FrameLimit, FpsCounter };
            PerformancePage = new[] { Particles, LooseItems, StreetItems, TrafficBrain, ParkedCars, BlastDetail, SkidMarks, TrafficDents, SmallShadows, Scenery, ScreenEffects, Weather };
            GamePage = new[] { Traffic, TrafficArea, TrafficStyle, CrazyDrivers, RoadArrows, Damage, FuelUse, FieldOfView, CameraShake, SlowMotion, Units, HealthBar };
            WorldPage = new[] { Police, Driver, Season, TimeOfDay, DayLength, SkyWeather, Clouds };
            SoundPage = new[] { MasterVolume, EngineVolume };
        }

        private static string[] Percents()
        {
            string[] steps = new string[11];
            for (int i = 0; i < steps.Length; i++) steps[i] = i * 10 + "%";
            return steps;
        }

        public static void Set(Setting setting, int value)
        {
            setting.Store(value);
            if (setting == Preset) ApplyPreset(setting.Value);
            else if (setting == Resolution || setting == Shadows || setting == AntiAliasing || setting == ViewDistance || setting == Water || setting == Glass
                || Array.IndexOf(PerformancePage, setting) >= 0) Preset.Store(Custom);
            Save();
        }

        public static void ResetAll()
        {
            foreach (Setting[] page in new[] { GraphicsPage, PerformancePage, GamePage, WorldPage, SoundPage })
                foreach (Setting setting in page) setting.Store(setting.Default);
            Save();
        }

        private static void ApplyPreset(int level)
        {
            if (level >= Custom) return;
            // Very low, low, medium, high. How many cars drive around is left alone, because that changes the game.
            int Pick(int veryLow, int low, int medium, int high) => level == 0 ? veryLow : level == 1 ? low : level == 2 ? medium : high;
            Resolution.Store(Pick(1, 3, 5, 5));
            Shadows.Store(Pick(0, 0, 2, 3));
            AntiAliasing.Store(Pick(0, 0, 1, 2));
            ViewDistance.Store(Pick(0, 0, 1, 2));
            Particles.Store(Pick(1, 1, 2, 2));
            LooseItems.Store(Pick(0, 1, 2, 3));
            StreetItems.Store(Pick(0, 1, 2, 2));
            TrafficBrain.Store(Pick(0, 0, 1, 1));
            ParkedCars.Store(Pick(0, 1, 1, 1));
            BlastDetail.Store(Pick(0, 0, 1, 1));
            SkidMarks.Store(Pick(0, 1, 1, 1));
            TrafficDents.Store(Pick(0, 1, 1, 1));
            SmallShadows.Store(Pick(0, 0, 1, 1));
            Water.Store(Pick(0, 1, 2, 2));
            Glass.Store(Pick(0, 1, 2, 2));
            Scenery.Store(Pick(0, 1, 2, 2));
            ScreenEffects.Store(Pick(0, 1, 1, 1));
            Weather.Store(Pick(0, 1, 2, 2));
        }

        private static void Save()
        {
            PlayerPrefs.Save();
            Changed?.Invoke();
        }
    }
}
