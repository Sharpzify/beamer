using UnityEngine;

namespace Beamer.Effects
{
    public enum HitKind { Car, Wall, Ground, Metal, Wood, Tree, Leaves, Plastic }

    /// <summary>
    /// Every material has its own crash sound, in a few versions that never repeat twice in a row.
    /// Hard hits add breaking glass and falling bits on top. All of it is synthesised at start-up, like the rest of the audio.
    /// </summary>
    public sealed class CrashSounds
    {
        private const int Rate = 22050, Versions = 3;

        private struct Recipe
        {
            public float Seconds;
            public float Thump, ThumpHz, ThumpFade;  // the low punch
            public float Crunch, Bright, CrunchFade; // noise in uneven bursts; Bright 0..1 is how sharp it is
            public float Ring, RingHz, RingFade;     // metal singing
            public int Bits;                         // small pieces landing afterwards
            public float BitsHz, BitsVolume;
        }

        private readonly AudioClip[][] clips = new AudioClip[8][];
        private readonly AudioClip[] glass = new AudioClip[Versions];
        private readonly int[] last = new int[8];
        private readonly AudioSource[] voices = new AudioSource[4];
        private int voice, lastGlass;

        public CrashSounds(GameObject owner)
        {
            for (int i = 0; i < voices.Length; i++)
            {
                voices[i] = owner.AddComponent<AudioSource>(); // one per hit, so changing the pitch leaves other sounds alone
                voices[i].playOnAwake = false;
            }
            Make(HitKind.Car, new Recipe { Seconds = 0.85f, Thump = 0.75f, ThumpHz = 78f, ThumpFade = 9f, Crunch = 1f, Bright = 0.5f, CrunchFade = 6.5f, Ring = 0.16f, RingHz = 410f, RingFade = 9f, Bits = 5, BitsHz = 1500f, BitsVolume = 0.1f });
            Make(HitKind.Wall, new Recipe { Seconds = 1.1f, Thump = 1.2f, ThumpHz = 46f, ThumpFade = 5.5f, Crunch = 0.9f, Bright = 0.16f, CrunchFade = 5f, Bits = 12, BitsHz = 330f, BitsVolume = 0.22f });
            Make(HitKind.Ground, new Recipe { Seconds = 0.4f, Thump = 0.9f, ThumpHz = 62f, ThumpFade = 13f, Crunch = 0.6f, Bright = 0.12f, CrunchFade = 14f });
            Make(HitKind.Metal, new Recipe { Seconds = 1.1f, Thump = 0.4f, ThumpHz = 120f, ThumpFade = 16f, Crunch = 0.45f, Bright = 0.6f, CrunchFade = 24f, Ring = 0.5f, RingHz = 290f, RingFade = 4.2f });
            Make(HitKind.Wood, new Recipe { Seconds = 0.6f, Thump = 0.8f, ThumpHz = 165f, ThumpFade = 22f, Crunch = 0.9f, Bright = 0.38f, CrunchFade = 20f, Bits = 7, BitsHz = 520f, BitsVolume = 0.3f });
            Make(HitKind.Tree, new Recipe { Seconds = 0.9f, Thump = 1f, ThumpHz = 88f, ThumpFade = 11f, Crunch = 0.8f, Bright = 0.3f, CrunchFade = 7f, Bits = 9, BitsHz = 390f, BitsVolume = 0.26f });
            Make(HitKind.Leaves, new Recipe { Seconds = 0.4f, Crunch = 0.55f, Bright = 0.7f, CrunchFade = 9f });
            Make(HitKind.Plastic, new Recipe { Seconds = 0.25f, Thump = 0.9f, ThumpHz = 230f, ThumpFade = 24f, Crunch = 0.3f, Bright = 0.4f, CrunchFade = 32f, Bits = 2, BitsHz = 260f, BitsVolume = 0.35f });
            for (int v = 0; v < Versions; v++)
                glass[v] = Build("Glass " + v, 90 + v, new Recipe { Seconds = 0.9f, Crunch = 0.45f, Bright = 1f, CrunchFade = 16f, Bits = 34, BitsHz = 3300f, BitsVolume = 0.2f });
        }

        private void Make(HitKind kind, Recipe recipe)
        {
            clips[(int)kind] = new AudioClip[Versions];
            for (int v = 0; v < Versions; v++) clips[(int)kind][v] = Build(kind + " Hit " + v, (int)kind * 10 + v, recipe);
        }

        private static AudioClip Build(string label, int seed, Recipe r)
        {
            System.Random random = new System.Random(seed);
            float Next() => (float)random.NextDouble() * 2f - 1f;
            float[] data = new float[(int)(Rate * r.Seconds)];
            float tone = 1f + Next() * 0.16f; // every version is a slightly different object
            float thumpHz = r.ThumpHz * tone, low = 0f, burst = 1f, burstTo = 1f, phase = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)Rate;
                if (i % 330 == 0) burstTo = t < 0.03f ? 1f : (float)random.NextDouble(); // folding metal and cracking stone come in jerks
                burst += (burstTo - burst) * 0.02f;
                low += (Next() - low) * (0.06f + r.Bright * 0.7f);
                phase += thumpHz * (0.6f + 0.8f * Mathf.Exp(-t * 22f)) / Rate;
                data[i] = Mathf.Sin(phase * 2f * Mathf.PI) * r.Thump * Mathf.Exp(-t * r.ThumpFade)
                          + low * burst * r.Crunch * (1.9f - r.Bright) * Mathf.Exp(-t * r.CrunchFade);
            }
            if (r.Ring > 0f)
            {
                float[] partials = { 1f, 1.83f, 2.76f, 4.1f, 5.4f }; // uneven steps are what makes it sound like metal
                for (int n = 0; n < partials.Length; n++)
                    Tone(data, 0, r.RingHz * tone * partials[n] * (1f + Next() * 0.05f), r.Ring / (n + 1f), r.RingFade * (1f + n * 0.5f));
            }
            for (int n = 0; n < r.Bits; n++)
            {
                float when = 0.04f + (float)random.NextDouble() * r.Seconds * 0.7f;
                float volume = r.BitsVolume * (1f - when / r.Seconds) * (0.4f + 0.6f * (float)random.NextDouble());
                Tone(data, (int)(when * Rate), r.BitsHz * (1f + Next() * 0.45f), volume, 55f);
            }
            float peak = 0.01f;
            foreach (float x in data) peak = Mathf.Max(peak, Mathf.Abs(x));
            for (int i = 0; i < data.Length; i++) data[i] *= 0.9f / peak * Mathf.Clamp01((data.Length - i) / 500f);
            AudioClip clip = AudioClip.Create(label, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static void Tone(float[] data, int start, float hertz, float volume, float fade)
        {
            float step = 2f * Mathf.PI * hertz / Rate, keep = Mathf.Exp(-fade / Rate);
            for (int i = start; i < data.Length && volume > 0.0005f; i++, volume *= keep) data[i] += Mathf.Sin((i - start) * step) * volume;
        }

        /// <param name="force">Speed change in m/s: harder hits are louder and deeper.</param>
        public void Play(HitKind kind, float force)
        {
            int k = (int)kind;
            last[k] = (last[k] + Random.Range(1, Versions)) % Versions;
            AudioSource source = Next(Mathf.Lerp(1.18f, 0.82f, force / 18f) * Random.Range(0.93f, 1.07f));
            source.PlayOneShot(clips[k][last[k]], Mathf.Clamp(0.22f + force * 0.06f, 0f, 0.95f));
            if (force < 7f || kind == HitKind.Ground) return;
            lastGlass = (lastGlass + Random.Range(1, Versions)) % Versions;
            Next(Random.Range(0.85f, 1.15f)).PlayOneShot(glass[lastGlass], Mathf.Clamp(force * 0.03f, 0.2f, 0.5f));
        }

        private AudioSource Next(float pitch)
        {
            voice = (voice + 1) % voices.Length;
            voices[voice].pitch = pitch;
            return voices[voice];
        }
    }
}
