using System;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Beamer.World
{
    /// <summary>
    /// Sky, light and weather. The clock runs through morning, day, evening and night, a season lasts one day, and the
    /// weather changes every few minutes. On top of that every land has its own haze: warm dust in the desert, falling snow in the mountains.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // Current is set again on every start
    public sealed class WorldMood : MonoBehaviour
    {
        public enum Sort { Clear, Cloudy, Rain, Storm }

        /// <summary>How everything looks at one hour. Own says how much of it wins over the colours of the land.</summary>
        private struct Look
        {
            public float Hour, Power, Glow, Night, Own;
            public Color Zenith, Horizon, Sun, Up, Side, Down;

            public Look(float hour, float power, float glow, float night, float own, uint zenith, uint horizon, uint sun, uint up, uint side, uint down)
            {
                Hour = hour; Power = power; Glow = glow; Night = night; Own = own;
                Zenith = Hex(zenith); Horizon = Hex(horizon); Sun = Hex(sun); Up = Hex(up); Side = Hex(side); Down = Hex(down);
            }

            private static Color Hex(uint c) => new Color((c >> 16 & 255) / 255f, (c >> 8 & 255) / 255f, (c & 255) / 255f);

            public static Look Mix(Look a, Look b, float t)
            {
                t = t * t * (3f - 2f * t);
                return new Look
                {
                    Power = Mathf.Lerp(a.Power, b.Power, t), Glow = Mathf.Lerp(a.Glow, b.Glow, t), Night = Mathf.Lerp(a.Night, b.Night, t), Own = Mathf.Lerp(a.Own, b.Own, t),
                    Zenith = Color.Lerp(a.Zenith, b.Zenith, t), Horizon = Color.Lerp(a.Horizon, b.Horizon, t), Sun = Color.Lerp(a.Sun, b.Sun, t),
                    Up = Color.Lerp(a.Up, b.Up, t), Side = Color.Lerp(a.Side, b.Side, t), Down = Color.Lerp(a.Down, b.Down, t)
                };
            }
        }

        private const float Sunrise = 6f, Sunset = 20f;
        private static readonly Look[] Day =
        {
            new Look(0f, 0.42f, 0f, 1f, 0.9f, 0x0a1230, 0x22305a, 0x8fabff, 0x3c4a78, 0x333d60, 0x1e2134),
            new Look(4.8f, 0.4f, 0f, 1f, 0.9f, 0x0c1534, 0x2b365f, 0x8fabff, 0x3c4a78, 0x333d60, 0x1e2134),
            new Look(5.8f, 0.08f, 0.6f, 0.45f, 0.8f, 0x2a3a78, 0xc98a8c, 0xffb089, 0x646a96, 0x5e5a74, 0x35313e),
            new Look(6.8f, 0.9f, 1f, 0f, 0.65f, 0x4a78c4, 0xffbf94, 0xffb070, 0x8a8fae, 0x8a7f86, 0x524a4a),
            new Look(8.6f, 1.28f, 0.3f, 0f, 0f, 0x3a82dc, 0xbfe0f4, 0xffedcc, 0x99b3d1, 0x8f949e, 0x5c5754),
            new Look(16.6f, 1.35f, 0.3f, 0f, 0f, 0x337bdc, 0xb8dcf2, 0xffedcc, 0x99b3d1, 0x8f949e, 0x5c5754),
            new Look(18.6f, 1.12f, 1f, 0f, 0.6f, 0x4a62b8, 0xffa368, 0xff9a52, 0x8c86a8, 0x8f7678, 0x54484a),
            new Look(19.7f, 0.5f, 1f, 0.2f, 0.8f, 0x38357c, 0xf0705a, 0xff6a3c, 0x6c6592, 0x70576a, 0x3e3340),
            new Look(20.4f, 0.06f, 0.5f, 0.6f, 0.88f, 0x1c2358, 0x7d4a70, 0xb08cd0, 0x505082, 0x494666, 0x2a2838),
            new Look(21.6f, 0.42f, 0f, 1f, 0.9f, 0x0a1230, 0x22305a, 0x8fabff, 0x3c4a78, 0x333d60, 0x1e2134),
            new Look(24f, 0.42f, 0f, 1f, 0.9f, 0x0a1230, 0x22305a, 0x8fabff, 0x3c4a78, 0x333d60, 0x1e2134)
        };
        // Colours of the lands by day.
        private static readonly Color DesertFog = new Color(0.93f, 0.8f, 0.62f), ForestFog = new Color(0.66f, 0.8f, 0.78f), SnowFog = new Color(0.86f, 0.91f, 0.97f);
        private static readonly Color DesertSun = new Color(1f, 0.86f, 0.64f), ForestSun = new Color(1f, 0.95f, 0.8f), SnowSun = new Color(0.94f, 0.96f, 1f);
        private static readonly Color DesertSky = new Color(0.72f, 0.66f, 0.62f), SnowSky = new Color(0.7f, 0.77f, 0.88f), ForestSky = new Color(0.55f, 0.7f, 0.72f);
        private static readonly Color DesertTop = new Color(0.36f, 0.55f, 0.8f), ForestTop = new Color(0.25f, 0.5f, 0.78f), SnowTop = new Color(0.36f, 0.56f, 0.82f);
        private static readonly float[] DayMinutes = { 12f, 24f, 48f };
        private const string ClockKey = "beamer.clock";

        private Beamer.Vehicle.CubeCarController car;
        private Beamer.Game.GameDirector director;
        private NightLights lights;
        private Light sun;
        private Material sky;
        private GameObject clouds;
        private ParticleSystem flakes, drops;
        private float snowfall, rainfall, wait, saved, fogStart, fogEnd;
        private float desert, forest, snow, chill = -1f;
        private float cover = 0.36f, grey, wet, haze, wetRoad, thunder = 20f, flash, nextWeather = 150f;
        private Vector2 wind;
        private Look look;

        /// <summary>Hours since the first midnight.</summary>
        public float Clock { get; private set; }
        public float Hour => Mathf.Repeat(Clock, 24f);
        public Sort Weather { get; private set; }
        /// <summary>Extra dust in the air, 0 to 1, for example inside the sandstorm.</summary>
        public float Dust { get; set; }
        public static WorldMood Current { get; private set; }
        /// <summary>1 when a studio picture is being taken: it always gets daylight.</summary>
        public float Darkness => look.Night;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { Current = null; Indoors = false; }

        /// <summary>The player is in a shop: lamps instead of the sun, and the weather stays outside.</summary>
        public static bool Indoors
        {
            get => indoors;
            set
            {
                if (indoors == value) return;
                indoors = value;
                if (!value || Current == null) return;
                Current.flakes.Clear(); // nothing falls through the roof
                Current.drops.Clear();
            }
        }
        private static bool indoors;

        public void Initialize(Beamer.Vehicle.CubeCarController player, Beamer.Game.GameDirector game)
        {
            Current = this;
            car = player;
            director = game;
            fogStart = RenderSettings.fogStartDistance;
            fogEnd = RenderSettings.fogEndDistance;
            foreach (Light found in FindObjectsByType<Light>()) if (found.type == LightType.Directional) { sun = found; break; }
            Shader shader = Resources.Load<Shader>("Shaders/BeamerSky");
            if (shader != null && shader.isSupported) RenderSettings.skybox = sky = new Material(shader) { name = "Blocky Sky" };
            clouds = CloudField.Create(transform);
            lights = new GameObject("Night Lights").AddComponent<NightLights>();
            lights.transform.SetParent(transform, false);
            lights.Initialize(player, game.Traffic);
            Clock = PlayerPrefs.GetFloat(ClockKey, 24f + 9.5f); // the first day is a summer morning
            CreateSnow();
            CreateRain();
            Beamer.Core.GameSettings.Changed += Refresh;
            UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering += BeforeCamera;
            UnityEngine.Rendering.RenderPipelineManager.endCameraRendering += AfterCamera;
            Settle();
            Refresh();
        }

        private void OnDestroy()
        {
            Beamer.Core.GameSettings.Changed -= Refresh;
            UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering -= BeforeCamera;
            UnityEngine.Rendering.RenderPipelineManager.endCameraRendering -= AfterCamera;
            PlayerPrefs.SetFloat(ClockKey, Clock);
            if (sky != null) Destroy(sky);
            if (Current == this) Current = null;
        }

        // ---- studio pictures (garage, mugshot) always get daylight ----

        private Color keptUp, keptSide, keptDown, keptSun;
        private float keptPower;
        private Quaternion keptTurn;
        private bool studio;

        private void BeforeCamera(UnityEngine.Rendering.ScriptableRenderContext context, UnityEngine.Camera camera)
        {
            if (sun == null || studio || !camera.name.StartsWith("Garage") && !camera.name.StartsWith("Studio")) return;
            studio = true;
            (keptUp, keptSide, keptDown) = (RenderSettings.ambientSkyColor, RenderSettings.ambientEquatorColor, RenderSettings.ambientGroundColor);
            (keptSun, keptPower, keptTurn) = (sun.color, sun.intensity, sun.transform.rotation);
            Light(new Color(0.6f, 0.7f, 0.82f), new Color(0.56f, 0.58f, 0.62f), new Color(0.36f, 0.34f, 0.33f), new Color(1f, 0.93f, 0.8f), 1.35f, Quaternion.Euler(42f, 38f, 0f));
        }

        private void AfterCamera(UnityEngine.Rendering.ScriptableRenderContext context, UnityEngine.Camera camera)
        {
            if (!studio) return;
            studio = false;
            Light(keptUp, keptSide, keptDown, keptSun, keptPower, keptTurn);
        }

        private void Light(Color up, Color side, Color down, Color color, float power, Quaternion turn)
        {
            RenderSettings.ambientSkyColor = up;
            RenderSettings.ambientEquatorColor = side;
            RenderSettings.ambientGroundColor = down;
            if (sun == null) return;
            sun.color = color;
            sun.intensity = power;
            sun.transform.rotation = turn;
        }

        // ---- the clock, the seasons and the weather ----

        private Season WantedSeason()
        {
            int fixedTo = Beamer.Core.GameSettings.Season.Value;
            return fixedTo > 0 ? (Season)(fixedTo - 1) : (Season)((int)(Clock / 24f) % 4);
        }

        private bool painted;

        private void Refresh()
        {
            Season season = WantedSeason();
            if (!painted || Seasons.Now != season) { painted = true; Seasons.Apply(season); }
            int pick = Beamer.Core.GameSettings.SkyWeather.Value;
            if (pick > 0) Weather = (Sort)(pick - 1);
            if (clouds != null) clouds.SetActive(Beamer.Core.GameSettings.Clouds.Value == 1);
            wait = 0f;
        }

        private void NextWeather()
        {
            nextWeather = Random.Range(130f, 280f);
            float roll = Random.value;
            Season season = Seasons.Now;
            float rain = season == Season.Autumn ? 0.34f : season == Season.Summer ? 0.14f : 0.24f, storm = season == Season.Summer || season == Season.Autumn ? 0.12f : 0.05f;
            Weather = roll < storm ? Sort.Storm : roll < storm + rain ? Sort.Rain : roll < storm + rain + 0.27f ? Sort.Cloudy : Sort.Clear;
        }

        private void Goals(out float toCover, out float toGrey, out float toWet, out float toHaze)
        {
            bool dry = desert > 0.5f; // it hardly ever rains there, the clouds just pass by
            switch (Weather)
            {
                case Sort.Cloudy: toCover = 0.62f; toGrey = 0.25f; toWet = 0f; toHaze = 0.1f; break;
                case Sort.Rain: toCover = 0.8f; toGrey = dry ? 0.35f : 0.62f; toWet = dry ? 0f : 0.65f; toHaze = 0.35f; break;
                case Sort.Storm: toCover = 0.95f; toGrey = dry ? 0.6f : 0.85f; toWet = dry ? 0.25f : 1f; toHaze = 0.5f; break;
                default: toCover = 0.4f; toGrey = 0f; toWet = 0f; toHaze = 0f; break;
            }
        }

        /// <summary>Jumps straight to the weather instead of drifting there.</summary>
        private void Settle() => Goals(out cover, out grey, out wet, out haze);

        private float ShownHour()
        {
            int pick = Beamer.Core.GameSettings.TimeOfDay.Value;
            return pick == 0 ? Hour : pick == 1 ? 7.4f : pick == 2 ? 12.5f : pick == 3 ? 19f : 23f;
        }

        private void LateUpdate()
        {
            if (car == null || director.GameOver) return;
            float dt = Time.deltaTime;
            if (Beamer.Core.GameSettings.TimeOfDay.Value == 0 || Beamer.Core.GameSettings.Season.Value == 0)
            {
                // Nights pass twice as fast: they are pretty, but harder to drive in.
                float before = Clock, night = Hour < 5f || Hour > 21f ? 2f : 1f;
                Clock += dt * night * 24f / (DayMinutes[Beamer.Core.GameSettings.DayLength.Value] * 60f);
                if ((int)(before / 24f) != (int)(Clock / 24f)) { Refresh(); director.SeasonBegins(Seasons.Now); }
            }
            saved += dt;
            if (saved > 15f) { saved = 0f; PlayerPrefs.SetFloat(ClockKey, Clock); }
            if (Beamer.Core.GameSettings.SkyWeather.Value == 0 && (nextWeather -= dt) <= 0f) NextWeather();
            wind += new Vector2(5.5f, 2.2f) * (dt * (1f + wet * 2f));

            wait -= Time.unscaledDeltaTime;
            if (wait <= 0f) { wait = 0.1f; Paint(0.1f); }
            Fall(dt);
            Storm(dt);
        }

        private void Paint(float dt)
        {
            Vector3 p = car.Place;
            float d = 0f, f = 0f, s = 0f;
            if (WorldMap.FromHome(p.x, p.z) > WorldMap.HomeHalf) WorldMap.Weights(p.x, p.z, out d, out f, out s);
            desert = Mathf.MoveTowards(desert, d, 0.025f);
            forest = Mathf.MoveTowards(forest, f, 0.025f);
            snow = Mathf.MoveTowards(snow, s, 0.025f);
            Goals(out float toCover, out float toGrey, out float toWet, out float toHaze);
            float step = Time.timeScale > 0f ? dt / 14f : 1f; // from the settings menu it changes at once
            cover = Mathf.MoveTowards(cover, toCover, step * 0.6f);
            grey = Mathf.MoveTowards(grey, toGrey, step);
            // The rain waits for the clouds.
            wet = Mathf.MoveTowards(wet, cover > toCover - 0.12f ? toWet : Mathf.Min(wet, toWet), step);
            haze = Mathf.MoveTowards(haze, toHaze, step);

            float hour = ShownHour();
            int next = 1;
            while (next < Day.Length - 1 && Day[next].Hour <= hour) next++;
            look = Look.Mix(Day[next - 1], Day[next], Mathf.InverseLerp(Day[next - 1].Hour, Day[next].Hour, hour));
            Color horizon = Color.Lerp(Mix(look.Horizon, DesertFog, ForestFog, SnowFog, 0.75f), look.Horizon, look.Own);
            Color zenith = Color.Lerp(Mix(look.Zenith, DesertTop, ForestTop, SnowTop, 0.8f), look.Zenith, look.Own);
            Color up = Color.Lerp(Mix(look.Up, DesertSky, ForestSky, SnowSky, 0.7f), look.Up, look.Own), side = look.Side, down = look.Down;
            Color beam = Color.Lerp(Mix(look.Sun, DesertSun, ForestSun, SnowSun, 0.85f), look.Sun, look.Own);
            // Clouds take the colour out of the sky and the strength out of the sun.
            float light = Mathf.Lerp(0.62f, 0.16f, look.Night);
            Color dull = new Color(light * 0.92f, light * 0.98f, light * 1.06f);
            horizon = Color.Lerp(horizon, dull * 1.14f, grey * 0.85f);
            zenith = Color.Lerp(zenith, dull * 0.74f, grey * 0.9f);
            up = Color.Lerp(up, up * 0.86f, grey);
            if (Dust > 0f)
            {
                Color sand = new Color(0.8f, 0.58f, 0.34f) * Mathf.Lerp(1f, 0.3f, look.Night);
                horizon = Color.Lerp(horizon, sand, Dust);
                zenith = Color.Lerp(zenith, sand * 0.85f, Dust * 0.9f);
                beam = Color.Lerp(beam, new Color(1f, 0.7f, 0.42f), Dust);
            }
            horizon.a = zenith.a = 1f;

            // The sun rises in one corner, climbs, and sets in the other. At night the moon takes over.
            float t = Mathf.InverseLerp(Sunrise - 0.4f, Sunset + 0.4f, hour), arc = (hour - Sunrise) / (Sunset - Sunrise);
            bool byDay = hour > Sunrise - 0.4f && hour < Sunset + 0.4f;
            Quaternion toSun = Quaternion.Euler(6f + 42f * Mathf.Sin(t * Mathf.PI), 38f + (t - 0.5f) * 130f, 0f), toMoon = Quaternion.Euler(46f, 205f, 0f);
            Vector3 sunSpot = -(Quaternion.Euler(Mathf.Max(-20f, 48f * Mathf.Sin(Mathf.Clamp(arc, -0.2f, 1.2f) * Mathf.PI)), 38f + (t - 0.5f) * 130f, 0f) * Vector3.forward);
            float power = look.Power * (1f - 0.62f * grey) * (1f - 0.45f * Dust) + flash * 1.6f;
            Light(up * (1f + flash * 0.7f), side * (1f + flash * 0.7f), down, beam, power, byDay ? toSun : toMoon);
            if (sun != null) sun.shadowStrength = Mathf.Lerp(0.72f, 0.4f, Mathf.Max(grey, look.Night * 0.5f));
            RenderSettings.fogColor = horizon;
            RenderSettings.fogStartDistance = fogStart * (1f - 0.55f * haze) * (1f - 0.93f * Dust);
            RenderSettings.fogEndDistance = fogEnd * (1f - 0.28f * haze) * (1f - 0.84f * Dust);

            Vector4 Pack(Color c, float w) { c = c.linear; return new Vector4(c.r, c.g, c.b, w); }
            Shader.SetGlobalVector("_SkyZenith", Pack(zenith, 1f));
            Shader.SetGlobalVector("_SkyHorizon", Pack(horizon, 1f));
            Shader.SetGlobalVector("_SkyGround", Pack(horizon * 0.82f, 1f));
            Shader.SetGlobalVector("_SkySun", new Vector4(sunSpot.x, sunSpot.y, sunSpot.z, byDay ? 1f : 0f));
            Vector3 moon = -(toMoon * Vector3.forward);
            Shader.SetGlobalVector("_SkyMoon", moon);
            Shader.SetGlobalVector("_SkySunColor", Pack(beam, 1f));
            Shader.SetGlobalVector("_SkyState", new Vector4(look.Night, look.Glow, Mathf.Clamp01(Mathf.Max(grey, Dust)), Time.unscaledTime % 1000f));
            Shader.SetGlobalVector("_BeamerSkyLight", Pack(up * 0.82f, 1f));
            // Lit clouds are white by day, take the colour of a low sun, and are dark blue shapes at night.
            Color lit = Color.Lerp(Color.Lerp(Color.white, beam, 0.2f + 0.7f * look.Glow), new Color(0.24f, 0.29f, 0.46f), look.Night);
            Color shade = Color.Lerp(Color.Lerp(new Color(0.71f, 0.79f, 0.9f), Color.Lerp(zenith, horizon, 0.45f), 0.35f + 0.4f * look.Glow), new Color(0.12f, 0.15f, 0.29f), look.Night);
            lit = Color.Lerp(lit, dull * 1.22f, grey) * (1f + flash);
            shade = Color.Lerp(shade, dull * 0.72f, grey) * (1f + flash);
            Shader.SetGlobalVector("_CloudLit", Pack(lit, 1f));
            Shader.SetGlobalVector("_CloudShade", Pack(shade, 1f));
            Shader.SetGlobalVector("_CloudState", new Vector4(cover, wind.x, wind.y, 205f));

            lights.Strength = Mathf.Clamp01(Mathf.Max(look.Night * 1.3f, (grey - 0.5f) * 0.8f, Dust * 0.7f));
            Seasons.LightWindows(Mathf.Clamp01(look.Night * 1.2f));
        }

        // ---- rain, snow and thunder ----

        private void Fall(float dt)
        {
            int amount = Beamer.Core.GameSettings.Weather.Value;
            float share = amount == 0 ? 0f : amount == 1 ? 0.4f : 1f;
            // Rain turns into sleet and then into snow on the way into the cold, and back again: never from one moment to the next.
            float cold = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.12f, 0.7f, Mathf.Max(snow, Seasons.Now == Season.Winter ? 1f - desert * 1.4f : 0f)));
            chill = chill < 0f ? cold : Mathf.MoveTowards(chill, cold, dt / 9f);
            float flurry = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.25f, 1f, chill)), pour = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 0.8f, chill));
            snowfall = Mathf.MoveTowards(snowfall, Mathf.Max(Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.2f, 0.85f, snow)) * 0.75f, wet * 1.15f * flurry), dt * 0.16f);
            rainfall = Mathf.MoveTowards(rainfall, wet * pour, dt * 0.16f);
            ParticleSystem.EmissionModule emission = flakes.emission;
            emission.rateOverTime = Indoors ? 0f : snowfall * share * 250f;
            emission = drops.emission;
            emission.rateOverTime = Indoors ? 0f : rainfall * share * 620f;
            Beamer.Effects.CarAudio.Rain = Indoors ? rainfall * 0.25f : rainfall; // on the roof
            wetRoad = Mathf.MoveTowards(wetRoad, Mathf.Max(rainfall, wet * 0.8f * flurry), dt * 0.05f);
            car.Wet = wetRoad;
            // Start the drops where the camera will be.
            Vector3 ahead = car.Place + car.Motion * 0.9f;
            if (snowfall > 0f) flakes.transform.position = ahead + Vector3.up * 9f;
            if (rainfall > 0f) drops.transform.position = car.Place + car.Motion * 0.45f + Vector3.up * 13f;
        }

        private void Storm(float dt)
        {
            flash = Mathf.MoveTowards(flash, 0f, dt * 3.4f);
            if (Weather != Sort.Storm || grey < 0.6f) return;
            thunder -= dt;
            if (thunder > 0f) return;
            thunder = Random.Range(7f, 22f);
            if (Beamer.Core.GameSettings.ScreenEffects.Value == 1) flash = Random.Range(0.6f, 1f);
            wait = 0f;
            Beamer.Effects.CarAudio.Thunder(Random.Range(0.3f, 0.8f));
        }

        private ParticleSystem Shower(string label, int most, float life, Vector3 area)
        {
            GameObject go = new GameObject(label);
            go.transform.SetParent(transform, false);
            go.SetActive(false);
            ParticleSystem system = go.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = system.main;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = most;
            main.startLifetime = life;
            main.startSpeed = 0f;
            ParticleSystem.EmissionModule emission = system.emission;
            emission.rateOverTime = 0f;
            ParticleSystem.ShapeModule shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = area;
            ParticleSystemRenderer view = go.GetComponent<ParticleSystemRenderer>();
            view.sharedMaterial = CityKit.LoadMaterial("Beacon");
            view.maxParticleSize = 0.012f; // nothing huge right in front of the lens
            view.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return system;
        }

        private static void Blow(ParticleSystem system, float x0, float x1, float y0, float y1, float z0, float z1)
        {
            ParticleSystem.VelocityOverLifetimeModule wind = system.velocityOverLifetime;
            wind.enabled = true;
            wind.space = ParticleSystemSimulationSpace.World;
            wind.x = new ParticleSystem.MinMaxCurve(x0, x1);
            wind.y = new ParticleSystem.MinMaxCurve(y0, y1);
            wind.z = new ParticleSystem.MinMaxCurve(z0, z1);
        }

        private void CreateSnow()
        {
            flakes = Shower("Snowfall", 900, 3.2f, new Vector3(44f, 1f, 44f));
            ParticleSystem.MainModule main = flakes.main;
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.13f);
            main.startColor = new Color(1f, 1f, 1f, 0.9f);
            Blow(flakes, -1.6f, 0.6f, -4.4f, -2.8f, -0.8f, 0.8f);
            flakes.gameObject.SetActive(true);
        }

        private void CreateRain()
        {
            drops = Shower("Rain", 520, 0.62f, new Vector3(40f, 1f, 40f));
            ParticleSystem.MainModule main = drops.main;
            main.startSize = 0.035f;
            main.startColor = new Color(0.62f, 0.72f, 0.85f, 0.42f);
            Blow(drops, 2.4f, 3.6f, -27f, -23f, 0.6f, 1.4f);
            ParticleSystemRenderer view = drops.GetComponent<ParticleSystemRenderer>();
            view.renderMode = ParticleSystemRenderMode.Stretch;
            view.velocityScale = 0.045f;
            view.lengthScale = 1f;
            drops.gameObject.SetActive(true);
        }

        private Color Mix(Color home, Color d, Color f, Color s, float strength)
        {
            float rest = Mathf.Max(0f, 1f - (desert + forest + snow) * strength);
            return home * rest + (d * desert + f * forest + s * snow) * strength;
        }
    }
}
