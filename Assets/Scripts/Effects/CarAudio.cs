using UnityEngine;

namespace Beamer.Effects
{
    /// <summary>All game sound. Every clip is synthesised at start-up, so there are no audio files to load.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // statics are reset by hand at start-up
    public sealed class CarAudio : MonoBehaviour
    {
        private const int Rate = 22050;
        private const float LoopRpm = 3000f; // engine speed at which the loop plays at normal pitch
        private static CarAudio instance;

        private Beamer.Vehicle.CubeCarController car;
        private CarEffects effects;
        private AudioSource engine, skid, wind, nitro, oneShot, combo;
        private readonly AudioClip[] skids = new AudioClip[6];
        private int skidIndex;
        private float skidPitch = 1f;
        private bool sliding;
        private CrashSounds crashes;
        private AudioClip thunk, chime, fanfare, beep, boom, alarm, horn, kick, splash;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => instance = null;

        public void Initialize(Beamer.Vehicle.CubeCarController controller, CarEffects carEffects)
        {
            instance = this;
            car = controller;
            effects = carEffects;
            engine = Loop(EngineLoop());
            for (int i = 0; i < skids.Length; i++) skids[i] = SkidLoop(i);
            skid = Loop(skids[0]);
            wind = Loop(NoiseLoop("Wind", 0.05f));
            nitro = Loop(NoiseLoop("Nitro", 0.22f));
            siren = Loop(SirenLoop());
            rotor = Loop(RotorLoop());
            Siren = Rotor = 0f;
            shot = ShotSound();
            // Two long pieces of different length: together they hardly ever sound the same twice.
            rain = Loop(RainLoop(5, 7.3f));
            drizzle = Loop(RainLoop(6, 5.1f));
            Rain = 0f;
            thunder = ThunderSound();
            oneShot = gameObject.AddComponent<AudioSource>();
            oneShot.playOnAwake = false;
            combo = gameObject.AddComponent<AudioSource>();
            combo.playOnAwake = false;
            crashes = new CrashSounds(gameObject);
            thunk = Impact("Thunk", 0.22f, 22f, 170f, 0.35f);
            boom = Impact("Boom", 2.4f, 2.1f, 42f, 0.8f);
            alarm = Notes("Alarm", 0.14f, 520f, 390f, 520f, 390f);
            horn = Horn();
            splash = SplashSound();
            kick = Impact("Kick", 0.55f, 7f, 62f, 0.6f);
            chime = Notes("Chime", 0.09f, 880f, 1318f);
            fanfare = Notes("Fanfare", 0.13f, 659f, 784f, 988f, 1318f);
            beep = Notes("Beep", 0.12f, 660f);
        }

        private AudioSource Loop(AudioClip clip)
        {
            AudioSource source = gameObject.AddComponent<AudioSource>();
            source.clip = clip;
            source.loop = true;
            source.volume = 0f;
            source.Play();
            return source;
        }

        private static AudioClip Clip(string label, float[] data)
        {
            AudioClip clip = AudioClip.Create(label, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip EngineLoop()
        {
            // Four-cylinder firing order: two pulses per revolution, each cylinder slightly different.
            const int revolutions = 40;
            int samples = Mathf.RoundToInt(Rate * revolutions / (LoopRpm / 60f));
            float[] data = new float[samples];
            float[] strength = { 1f, 0.82f, 0.94f, 0.76f };
            for (int i = 0; i < samples; i++)
            {
                float rev = i / (float)samples * revolutions;
                float fire = rev * 2f;
                float phase = fire - Mathf.Floor(fire);
                float pulse = Mathf.Exp(-phase * 5f) * Mathf.Sin(phase * Mathf.PI * 5f) * strength[(int)fire % 4];
                float hum = Mathf.Sin(rev * Mathf.PI * 2f) * 0.22f + Mathf.Sin(rev * Mathf.PI * 4f) * 0.3f + Mathf.Sin(rev * Mathf.PI * 8f) * 0.1f;
                float x = (pulse * 0.9f + hum) * 1.5f;
                data[i] = x / (1f + Mathf.Abs(x)) * 0.8f;
            }
            return Clip("Engine", data);
        }

        private static AudioClip NoiseLoop(string label, float smoothing)
        {
            float[] raw = new float[Rate + LoopFade];
            System.Random random = new System.Random(3);
            float low = 0f;
            for (int i = 0; i < raw.Length; i++)
            {
                low += ((float)random.NextDouble() * 2f - 1f - low) * smoothing;
                raw[i] = low * 1.6f;
            }
            return Seamless(label, raw);
        }

        private const int LoopFade = 2000;

        /// <summary>Cross-fades the end into the start so the loop has no click.</summary>
        private static AudioClip Seamless(string label, float[] raw)
        {
            float[] data = new float[raw.Length - LoopFade];
            for (int i = 0; i < data.Length; i++)
                data[i] = i < LoopFade ? Mathf.Lerp(raw[data.Length + i], raw[i], i / (float)LoopFade) : raw[i];
            return Clip(label, data);
        }

        /// <summary>One of several tyre sounds: a low, unsteady howl from two tyres over a rough scrubbing noise.</summary>
        private static AudioClip SkidLoop(int variant)
        {
            float[] raw = new float[Rate * 2 + LoopFade];
            System.Random random = new System.Random(40 + variant);
            float Next() => (float)random.NextDouble() * 2f - 1f;
            float note = 210f + variant * 32f, howl = 0.26f + (variant * 2 % 5) * 0.045f;
            float low = 0f, lower = 0f, bend = 0f, bendTo = 0f, first = 0f, second = 0f, peak = 0.01f;
            for (int i = 0; i < raw.Length; i++)
            {
                if (i % 1400 == 0) bendTo = Next(); // the pitch keeps wandering, like rubber gripping and slipping
                bend += (bendTo - bend) * 0.0011f;
                first += note * (1f + bend * 0.13f) / Rate;
                second += note * 1.27f * (1f - bend * 0.1f) / Rate;
                low += (Next() - low) * 0.1f;
                lower += (low - lower) * 0.1f;
                float a = Mathf.Sin(first * 2f * Mathf.PI), b = Mathf.Sin(second * 2f * Mathf.PI);
                float tyres = (a + a * a * a * 0.6f) * (0.7f + 0.3f * bend) + b * (0.45f - 0.3f * bend);
                raw[i] = tyres * howl * (0.75f + lower * 2.5f) + lower * 1.6f;
                peak = Mathf.Max(peak, Mathf.Abs(raw[i]));
            }
            for (int i = 0; i < raw.Length; i++) raw[i] *= 0.85f / peak; // equally loud, and never clipped
            return Seamless("Skid " + variant, raw);
        }

        /// <summary>Every new slide gets another tyre sound at another pitch.</summary>
        private void UpdateSkid(float speed, bool paused)
        {
            bool now = effects.SkidAmount > 0.06f;
            if (now && !sliding && skid.volume < 0.03f)
            {
                skidIndex = (skidIndex + Random.Range(1, skids.Length)) % skids.Length; // never the same one twice in a row
                skidPitch = Random.Range(0.82f, 1.1f);
                skid.clip = skids[skidIndex];
                skid.time = Random.Range(0f, skid.clip.length * 0.9f);
                skid.Play();
            }
            sliding = now;
            Fade(skid, paused ? 0f : effects.SkidAmount * 0.42f);
            skid.pitch = skidPitch * (0.88f + Mathf.Clamp01(speed / 40f) * 0.16f + (Mathf.PerlinNoise(Time.time * 1.7f, 3f) - 0.5f) * 0.1f);
        }

        private static AudioClip Impact(string label, float seconds, float decay, float thump, float crunch)
        {
            float[] data = new float[(int)(Rate * seconds)];
            System.Random random = new System.Random(5);
            float held = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)Rate;
                if (i % 3 == 0) held = (float)random.NextDouble() * 2f - 1f;
                float rattle = 0.6f + 0.4f * Mathf.Sin(t * 180f + Mathf.Sin(t * 47f) * 4f);
                float x = held * crunch * rattle * Mathf.Exp(-t * decay)
                          + Mathf.Sin(2f * Mathf.PI * thump * t * Mathf.Exp(-t * 3f)) * Mathf.Exp(-t * decay * 1.3f)
                          + Mathf.Sin(2f * Mathf.PI * 1730f * t) * Mathf.Exp(-t * decay * 2.5f) * crunch * 0.2f;
                data[i] = Mathf.Clamp(x, -1f, 1f) * Mathf.Clamp01((data.Length - i) / 400f);
            }
            return Clip(label, data);
        }

        /// <summary>A slap, then a hiss that gets softer and darker as the drops fall back.</summary>
        private static AudioClip SplashSound()
        {
            float[] data = new float[(int)(Rate * 0.9f)];
            System.Random random = new System.Random(9);
            float low = 0f, body = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)Rate, noise = (float)random.NextDouble() * 2f - 1f;
                low += (noise - low) * Mathf.Lerp(0.5f, 0.08f, Mathf.Clamp01(t * 2.2f));
                body += (noise - body) * 0.03f;
                data[i] = Mathf.Clamp((low * 0.55f * Mathf.Exp(-t * 4.5f) + body * 2.6f * Mathf.Exp(-t * 11f)) * Mathf.Clamp01(t * 160f), -1f, 1f) * Mathf.Clamp01((data.Length - i) / 400f);
            }
            return Clip("Splash", data);
        }

        private AudioSource siren, rotor;
        private AudioClip shot;
        private float lastShot;
        /// <summary>0 to 1: how loud the nearest siren and the helicopter are.</summary>
        public static float Siren { get; set; }
        public static float Rotor { get; set; }

        public static void Gunshot(float distance)
        {
            if (instance == null || Time.time - instance.lastShot < 0.05f) return;
            instance.lastShot = Time.time;
            instance.oneShot.PlayOneShot(instance.shot, 0.5f * Mathf.Clamp01(1.1f - distance / 70f));
        }

        /// <summary>The click of a camera.</summary>
        public static void Shutter() { if (instance != null) { instance.oneShot.PlayOneShot(instance.beep, 0.25f); instance.oneShot.PlayOneShot(instance.thunk, 0.5f); } }

        /// <summary>Up and down twice, slowly, softened so it does not hurt.</summary>
        private static AudioClip SirenLoop()
        {
            const float seconds = 4f;
            float[] data = new float[(int)(Rate * seconds)];
            float phase = 0f;
            // Whole numbers of waves, so the loop closes without a click.
            float total = 0f;
            for (int i = 0; i < data.Length; i++) total += Pitch(i / (float)data.Length) / Rate;
            float fit = Mathf.Round(total) / total;
            for (int i = 0; i < data.Length; i++)
            {
                phase += Pitch(i / (float)data.Length) * fit / Rate;
                float a = Mathf.Sin(phase * 2f * Mathf.PI);
                data[i] = (a + a * a * a * 0.7f + Mathf.Sin(phase * 4f * Mathf.PI) * 0.18f) * 0.45f;
            }
            return Clip("Siren", data);
            float Pitch(float t) => 760f - 330f * Mathf.Cos(t * 4f * Mathf.PI);
        }

        private static AudioClip RotorLoop()
        {
            // Twelve beats a second, each a dull thud of air.
            float[] data = new float[Rate];
            System.Random random = new System.Random(77);
            float low = 0f, lower = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float beat = Mathf.Repeat(i / (float)Rate * 12f, 1f), noise = (float)random.NextDouble() * 2f - 1f;
                low += (noise - low) * 0.12f;
                lower += (low - lower) * 0.12f;
                data[i] = Mathf.Clamp(Mathf.Exp(-beat * 7f) * Mathf.Clamp01(beat * 30f) * (Mathf.Sin(beat * 12f) * 0.7f + lower * 5f) + low * 0.12f, -1f, 1f);
            }
            return Clip("Rotor", data);
        }

        private static AudioClip ShotSound()
        {
            float[] data = new float[(int)(Rate * 0.32f)];
            System.Random random = new System.Random(13);
            float low = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)Rate, noise = (float)random.NextDouble() * 2f - 1f;
                low += (noise - low) * Mathf.Lerp(0.7f, 0.08f, Mathf.Clamp01(t * 14f));
                data[i] = Mathf.Clamp(low * 1.6f * Mathf.Exp(-t * 17f) + Mathf.Sin(2f * Mathf.PI * 95f * t) * Mathf.Exp(-t * 30f) * 0.7f, -1f, 1f) * Mathf.Clamp01((data.Length - i) / 400f);
            }
            return Clip("Shot", data);
        }

        private AudioSource rain, drizzle;

        /// <summary>
        /// Steady rain: a soft hiss, a deeper rush underneath and lots of single drops. It swells a little, in waves that fit
        /// the length exactly, and the last second melts into the first at even loudness, so there is no seam to hear.
        /// </summary>
        private static AudioClip RainLoop(int seed, float seconds)
        {
            int length = (int)(Rate * seconds), melt = Rate;
            float[] raw = new float[length + melt], data = new float[length];
            System.Random random = new System.Random(seed);
            float low = 0f, deep = 0f, drop = 0f, note = 0f, phase = 0f;
            for (int i = 0; i < raw.Length; i++)
            {
                float noise = (float)random.NextDouble() * 2f - 1f;
                low += (noise - low) * 0.42f;
                deep += (low - deep) * 0.05f;
                if (random.NextDouble() < 95.0 / Rate) { drop = 0.1f + (float)random.NextDouble() * 0.3f; note = 900f + (float)random.NextDouble() * 2600f; phase = 0f; }
                drop *= 1f - 190f / Rate;
                phase += note / Rate;
                raw[i] = (low - deep) * 0.5f + deep * 2.2f + Mathf.Sin(phase * 2f * Mathf.PI) * drop * 0.32f;
            }
            for (int i = 0; i < length; i++)
            {
                float t = i / (float)melt, round = i * 2f * Mathf.PI / length;
                float x = i < melt ? raw[length + i] * Mathf.Cos(t * Mathf.PI * 0.5f) + raw[i] * Mathf.Sin(t * Mathf.PI * 0.5f) : raw[i];
                data[i] = Mathf.Clamp(x * (1f + 0.07f * Mathf.Sin(round * 2f) + 0.05f * Mathf.Sin(round * 5f + 1f)), -1f, 1f);
            }
            return Clip("Rain " + seed, data);
        }

        private AudioClip thunder;
        /// <summary>0 to 1: how hard it rains.</summary>
        public static float Rain { get; set; }
        public static void Thunder(float volume) { if (instance != null) instance.oneShot.PlayOneShot(instance.thunder, volume); }

        /// <summary>A crack, then a long uneven roll that dies away.</summary>
        private static AudioClip ThunderSound()
        {
            float[] data = new float[Rate * 5];
            System.Random random = new System.Random(21);
            float low = 0f, deep = 0f, roll = 1f, rollTo = 1f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)Rate, noise = (float)random.NextDouble() * 2f - 1f;
                if (i % 2600 == 0) rollTo = 0.25f + (float)random.NextDouble() * 1.1f;
                roll += (rollTo - roll) * 0.0009f;
                low += (noise - low) * 0.05f;
                deep += (low - deep) * 0.035f;
                float x = low * 1.6f * Mathf.Exp(-t * 5f) + deep * 9f * roll * Mathf.Exp(-t * 0.75f) * Mathf.Clamp01(t * 6f);
                data[i] = Mathf.Clamp(x, -1f, 1f) * Mathf.Clamp01((data.Length - i) / 6000f);
            }
            return Clip("Thunder", data);
        }

        private static AudioClip Horn()
        {
            float[] data = new float[(int)(Rate * 0.45f)];
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)Rate, x = 0f;
                for (int n = 1; n < 6; n++) x += (Mathf.Sin(2f * Mathf.PI * 392f * n * t) + Mathf.Sin(2f * Mathf.PI * 494f * n * t)) / n;
                data[i] = x * 0.16f * Mathf.Clamp01(t * 60f) * Mathf.Clamp01((data.Length - i) / 1500f);
            }
            return Clip("Horn", data);
        }

        private static AudioClip Notes(string label, float spacing, params float[] notes)
        {
            float[] data = new float[(int)(Rate * (spacing * notes.Length + 0.35f))];
            for (int n = 0; n < notes.Length; n++)
                for (int i = (int)(n * spacing * Rate); i < data.Length; i++)
                {
                    float t = i / (float)Rate - n * spacing;
                    data[i] += Mathf.Sin(2f * Mathf.PI * notes[n] * t) * Mathf.Exp(-t * 9f) * 0.3f * Mathf.Clamp01(t * 300f);
                }
            return Clip(label, data);
        }

        /// <summary>A hit that sounds like the thing that was hit. The force is the speed change in m/s.</summary>
        public static void Crash(HitKind kind, float force) { if (instance != null) instance.crashes.Play(kind, force); }

        public static void Thunk(float volume = 0.55f) { if (instance != null) instance.oneShot.PlayOneShot(instance.thunk, volume); }
        /// <summary>An impatient driver; quieter the further away.</summary>
        public static void Honk(float distance)
        {
            if (instance != null && distance < 60f) instance.combo.PlayOneShot(instance.horn, 0.4f * (1f - distance / 60f));
        }

        /// <summary>The punch when boost kicks in or steps up.</summary>
        public static void Kick(int stage) { if (instance != null) instance.oneShot.PlayOneShot(instance.kick, 0.4f + stage * 0.18f); }

        public static void Splash(float force) { if (instance != null) instance.oneShot.PlayOneShot(instance.splash, 0.2f + force * 0.6f); }
        public static void Boom(float volume) { if (instance != null) instance.oneShot.PlayOneShot(instance.boom, volume); }
        /// <summary>Two-tone warning for a badly damaged car.</summary>
        public static void Alarm(float volume) { if (instance != null) instance.combo.PlayOneShot(instance.alarm, volume); }
        public static void Chime() { if (instance != null) instance.oneShot.PlayOneShot(instance.chime, 0.6f); }
        /// <summary>Several wins at the same moment share one fanfare.</summary>
        public static void Fanfare()
        {
            if (instance == null || Time.unscaledTime - instance.fanfareTime < 1f) return;
            instance.fanfareTime = Time.unscaledTime;
            instance.oneShot.PlayOneShot(instance.fanfare, 0.75f);
        }

        private float fanfareTime = -10f;
        /// <summary>Quick blip whose pitch climbs with the score multiplier.</summary>
        public static void Tick(int step)
        {
            if (instance == null) return;
            instance.combo.pitch = 1f + step * 0.12f;
            instance.combo.PlayOneShot(instance.beep, 0.4f);
        }

        public static void Beep() { if (instance != null) instance.oneShot.PlayOneShot(instance.beep, 0.6f); }

        private void Update()
        {
            if (car == null) return;
            bool paused = Time.timeScale <= 0f;
            float speed = car.Body.linearVelocity.magnitude;
            float rough = car.Health < 0.5f ? (Mathf.PerlinNoise(Time.time * 9f, 0f) - 0.5f) * (0.5f - car.Health) * 0.5f : 0f;
            engine.pitch = Mathf.Clamp(car.EngineRpm / LoopRpm + rough, 0.05f, 3f);
            Fade(engine, paused || !car.EngineRunning ? 0f : (0.16f + car.EngineLoad * 0.2f + car.RpmNormalized * 0.1f)
                * Beamer.Core.GameSettings.EngineVolume.Value * 0.1f);
            UpdateSkid(speed, paused);
            Fade(wind, paused ? 0f : Mathf.Clamp01((speed - 10f) / 45f) * 0.5f);
            wind.pitch = 0.8f + speed * 0.012f;
            Fade(nitro, !paused && car.NitroActive ? 0.28f + car.NitroStage * 0.14f : 0f);
            Fade(siren, paused ? 0f : Siren * 0.3f);
            Fade(rotor, paused ? 0f : Rotor * 0.5f);
            float pour = paused ? 0f : Rain * 0.17f;
            rain.volume = Mathf.MoveTowards(rain.volume, pour, Time.unscaledDeltaTime * (paused ? 0.6f : 0.05f));
            drizzle.volume = Mathf.MoveTowards(drizzle.volume, pour * 0.85f, Time.unscaledDeltaTime * (paused ? 0.6f : 0.05f));
            nitro.pitch = Mathf.MoveTowards(nitro.pitch, 0.75f + car.NitroStage * 0.3f, Time.unscaledDeltaTime * 2.5f);
        }

        private static void Fade(AudioSource source, float target) =>
            source.volume = Mathf.MoveTowards(source.volume, target, Time.unscaledDeltaTime * 3f);
    }
}
