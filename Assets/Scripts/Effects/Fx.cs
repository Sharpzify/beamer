using UnityEngine;

namespace Beamer.Effects
{
    /// <summary>Shared particle systems. One of each kind for the whole game keeps draw calls low.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // statics are reset by hand at start-up
    public sealed class Fx : MonoBehaviour
    {
        private static Fx instance;
        private ParticleSystem smoke;
        private ParticleSystem sparks;
        private ParticleSystem water;
        private ParticleSystem fire, flame;
        private Material flameMaterial;
        private ParticleSystem chips;
        private Vector3 fountainPosition;
        private float fountainTime;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => instance = null;

        private void Awake()
        {
            instance = this;
            smoke = Create("Smoke", "Smoke", 560, 1.3f, 0.02f, false);
            sparks = Create("Sparks", "Glow", 260, 0.55f, 1.6f, true);
            fire = Create("Fire", "Glow", 620, 0.8f, -0.05f, false);
            // Big flames cover what is behind them; the glow on top makes them hot. Glow alone vanishes against a bright sky.
            flame = Create("Flame", "Smoke", 520, 0.9f, -0.05f, false);
            flameMaterial = new Material(flame.GetComponent<ParticleSystemRenderer>().sharedMaterial) { name = "Flame" };
            flame.GetComponent<ParticleSystemRenderer>().sharedMaterial = flameMaterial;
            ParticleSystem.ColorOverLifetimeModule burn = flame.colorOverLifetime;
            Gradient heat = new Gradient();
            heat.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.97f, 0.72f), 0f), new GradientColorKey(new Color(1f, 0.7f, 0.16f), 0.16f), new GradientColorKey(new Color(1f, 0.36f, 0.05f), 0.45f), new GradientColorKey(new Color(0.62f, 0.13f, 0.03f), 0.74f), new GradientColorKey(new Color(0.16f, 0.08f, 0.07f), 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.68f), new GradientAlphaKey(0f, 1f) });
            burn.color = heat;
            chips = Create("Chips", "Smoke", 160, 1.1f, 1.7f, false);
            water = Create("Water", "Smoke", 220, 1.5f, 1.5f, false);
        }

        private ParticleSystem Create(string label, string material, int max, float life, float gravity, bool stretch)
        {
            GameObject go = new GameObject(label);
            go.transform.SetParent(transform, false);
            ParticleSystem system = go.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = system.main;
            main.loop = false;
            main.playOnAwake = false;
            main.maxParticles = max;
            main.startLifetime = life;
            main.gravityModifier = gravity;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            ParticleSystem.EmissionModule emission = system.emission;
            emission.enabled = false;
            ParticleSystem.ShapeModule shape = system.shape;
            shape.enabled = false;
            ParticleSystem.ColorOverLifetimeModule fade = system.colorOverLifetime;
            fade.enabled = true;
            Gradient gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;
            if (!stretch)
            {
                ParticleSystem.SizeOverLifetimeModule size = system.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.45f, 1f, 1f));
            }
            ParticleSystemRenderer view = go.GetComponent<ParticleSystemRenderer>();
            view.sharedMaterial = Beamer.World.CityKit.LoadMaterial(material);
            view.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            // Sprites stand on their bottom edge; centred ones get sliced by the road.
            if (!stretch) view.pivot = new Vector3(0f, 0.5f, 0f);
            if (stretch)
            {
                view.renderMode = ParticleSystemRenderMode.Stretch;
                view.velocityScale = 0.06f;
                view.lengthScale = 1.5f;
            }
            return system;
        }

        /// <summary>Whether to draw this one. Fewer when the settings say so, and fewer still while the frame rate is in trouble.</summary>
        private static bool Keep()
        {
            float share = Beamer.Core.GameSettings.ParticleShare;
            if (Beamer.Core.GameSettings.AutoResolution.Value == 1 && Beamer.Performance.PerformanceOverlay.Fps < 38f) share *= 0.55f;
            return share >= 1f || Random.value < share;
        }

        public static void Smoke(Vector3 position, Vector3 velocity, float size, Color color)
        {
            if (instance == null || !Keep()) return;
            Vector3 drift = Random.insideUnitSphere * 0.7f;
            drift.y = Mathf.Abs(drift.y);
            instance.smoke.Emit(new ParticleSystem.EmitParams
            {
                position = position, startColor = color, startSize = size * Random.Range(0.8f, 1.25f),
                velocity = velocity + drift
            }, 1);
        }

        public static void Sparks(Vector3 position, Vector3 velocity, int count)
        {
            if (instance == null) return;
            for (int i = 0; i < count; i++)
                if (Keep()) instance.sparks.Emit(new ParticleSystem.EmitParams
                {
                    position = position, startSize = Random.Range(0.05f, 0.13f),
                    startColor = Color.Lerp(new Color(1f, 0.55f, 0.15f), new Color(1f, 0.92f, 0.6f), Random.value),
                    velocity = velocity * 0.35f + Random.insideUnitSphere * 6f + Vector3.up * 3f
                }, 1);
        }

        /// <summary>Glass, paint chips and dust from a heavy hit.</summary>
        public static void Wreckage(Vector3 position, Vector3 velocity, float change)
        {
            if (instance == null) return;
            int count = Mathf.Clamp((int)(change * 2f), 8, 40);
            for (int i = 0; i < count; i++)
                if (Keep()) instance.sparks.Emit(new ParticleSystem.EmitParams
                {
                    position = position + Random.insideUnitSphere * 0.5f, startSize = Random.Range(0.04f, 0.1f),
                    startLifetime = Random.Range(0.7f, 1.3f),
                    startColor = Random.value < 0.6f ? new Color(0.75f, 0.92f, 1f) : new Color(0.9f, 0.9f, 0.88f),
                    velocity = velocity * Random.Range(0.1f, 0.5f) + Random.insideUnitSphere * 5f + Vector3.up * Random.Range(2f, 6f)
                }, 1);
            for (int i = 0; i < 7; i++)
                Smoke(position + Random.insideUnitSphere * 0.8f, Random.insideUnitSphere * 2.5f + Vector3.up, 1.4f + change * 0.05f,
                    new Color(0.62f, 0.6f, 0.57f, 0.4f));
        }

        /// <summary>Splinters and leaves from something that just got smashed.</summary>
        public static void Chips(Vector3 position, Vector3 velocity, Color color, int count)
        {
            if (instance == null) return;
            for (int i = 0; i < count; i++)
                if (Keep()) instance.chips.Emit(new ParticleSystem.EmitParams
                {
                    position = position + Random.insideUnitSphere * 0.4f, startSize = Random.Range(0.1f, 0.26f),
                    startColor = color * Random.Range(0.75f, 1.15f) + new Color(0f, 0f, 0f, 1f),
                    velocity = velocity * Random.Range(0.2f, 0.7f) + Random.insideUnitSphere * 3.5f + Vector3.up * Random.Range(1f, 4f)
                }, 1);
        }

        public static void Fire(Vector3 position, Vector3 velocity, float size)
        {
            if (instance == null || !Keep()) return;
            if (size > 1.4f)
            {
                // Two blobs on top of each other make a solid heart.
                Vector3 drift = velocity + Random.insideUnitSphere * size * 0.6f;
                float big = size * Random.Range(0.85f, 1.35f), life = Random.Range(0.55f, 1.15f);
                for (int i = 0; i < 2; i++)
                    instance.flame.Emit(new ParticleSystem.EmitParams { position = position, startSize = big * (i == 0 ? 1.25f : 0.8f), startLifetime = life * (i == 0 ? 1f : 0.8f), startColor = Color.white, velocity = drift }, 1);
                if (Random.value > 0.35f) return;
            }
            instance.fire.Emit(new ParticleSystem.EmitParams
            {
                position = position, startSize = size * Random.Range(0.7f, 1.3f), startLifetime = Random.Range(0.35f, 0.9f),
                startColor = Color.Lerp(new Color(1f, 0.32f, 0.06f), new Color(1f, 0.75f, 0.25f), Random.value),
                velocity = velocity + Random.insideUnitSphere * size * 0.6f
            }, 1);
        }

        /// <summary>A fireball with dark smoke and sparks. Size 1 is about as big as a car.</summary>
        public static void Explosion(Vector3 position, float size)
        {
            if (instance == null) return;
            for (int i = 0; i < 6; i++)
                Fire(position + Random.insideUnitSphere * size, Random.insideUnitSphere * size * 3f + Vector3.up * size * 2f, size * 2.4f);
            for (int i = 0; i < 3; i++)
                Smoke(position + Random.insideUnitSphere * size, Random.insideUnitSphere * size * 1.5f + Vector3.up * size * 2f, size * 2.6f,
                    new Color(0.13f, 0.11f, 0.1f, 0.6f));
            Sparks(position, Vector3.up * 12f, 6);
        }

        /// <summary>Fire racing outwards along the ground.</summary>
        public static void FireRing(Vector3 position, float speed, float size)
        {
            for (int i = 0; i < 26; i++)
            {
                float a = (i + Random.value * 0.6f) * Mathf.PI * 2f / 26f;
                Vector3 way = new Vector3(Mathf.Cos(a), 0.06f, Mathf.Sin(a));
                Fire(position + way * 2f, way * speed, size);
                if (i % 2 == 0) Smoke(position + way * 2f, way * (speed * 0.6f), size * 1.3f, new Color(0.45f, 0.38f, 0.32f, 0.5f));
            }
        }

        /// <summary>A firework: coloured sparks flying out in a ball.</summary>
        public static void Firework(Vector3 position, Color color, float power)
        {
            if (instance == null) return;
            for (int i = 0; i < 34; i++)
                if (Keep()) instance.sparks.Emit(new ParticleSystem.EmitParams
                {
                    position = position, startSize = Random.Range(0.16f, 0.34f), startLifetime = Random.Range(0.7f, 1.3f),
                    startColor = Color.Lerp(color, Color.white, Random.value * 0.5f),
                    velocity = Random.onUnitSphere * power * Random.Range(0.7f, 1.1f) + Vector3.up * 3f
                }, 1);
        }

        private void OnDestroy() { if (flameMaterial != null) Destroy(flameMaterial); }

        public static void Dust(Vector3 position, float size) =>
            Smoke(position, Vector3.up, size, new Color(0.6f, 0.55f, 0.48f, 0.45f));

        public static void Fountain(Vector3 position)
        {
            if (instance == null) return;
            instance.fountainPosition = position;
            instance.fountainTime = 9f;
        }

        /// <summary>Drops thrown up by the car.</summary>
        public static void Splash(Vector3 position, Vector3 velocity, int drops, float power)
        {
            if (instance == null) return;
            for (int i = 0; i < drops; i++)
                if (Keep()) instance.water.Emit(new ParticleSystem.EmitParams
                {
                    position = position + new Vector3(Random.Range(-0.7f, 0.7f), 0.05f, Random.Range(-0.7f, 0.7f)),
                    startSize = Random.Range(0.25f, 0.6f) * (0.7f + power * 0.35f), startLifetime = Random.Range(0.45f, 0.95f),
                    startColor = new Color(0.82f, 0.93f, 1f, Random.Range(0.4f, 0.7f)),
                    velocity = new Vector3(velocity.x, 0f, velocity.z) * Random.Range(0.25f, 0.6f) + new Vector3(Random.Range(-1f, 1f), Random.Range(1.1f, 2.4f), Random.Range(-1f, 1f)) * power * 1.5f
                }, 1);
        }

        private void Update()
        {
            if (fountainTime <= 0f || Time.timeScale <= 0f) return;
            fountainTime -= Time.deltaTime;
            for (int i = 0; i < 2; i++)
                if (Keep()) water.Emit(new ParticleSystem.EmitParams
                {
                    position = fountainPosition + Vector3.up * 0.2f, startSize = Random.Range(0.5f, 1f),
                    startColor = new Color(0.72f, 0.88f, 1f, 0.75f),
                    velocity = Vector3.up * Random.Range(9f, 12f) + Random.insideUnitSphere * 1.4f
                }, 1);
        }
    }
}
