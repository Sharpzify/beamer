using System.Collections.Generic;
using UnityEngine;

namespace Beamer.World
{
    /// <summary>
    /// Lakes and rivers: builds their surface, keeps the shared material in step with the settings and the car,
    /// and answers how high the water stands somewhere.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // reset by hand at start-up
    public sealed class WaterLook : MonoBehaviour
    {
        private static readonly int CarId = Shader.PropertyToID("_BeamerCar"), MotionId = Shader.PropertyToID("_BeamerWake"), ClockId = Shader.PropertyToID("_BeamerClock"),
            RingsId = Shader.PropertyToID("_BeamerRings"), RingCountId = Shader.PropertyToID("_BeamerRingCount");
        private static Material material;
        private Beamer.Vehicle.CubeCarController car;
        private float wake, sprayTimer, clock;
        private static float now;

        // Rings the car leaves behind on the water: place, when it started, and how strong it is.
        private const int Rings = 10;
        private const float RingSeconds = 3.2f;
        private readonly Vector4[] rings = new Vector4[Rings];
        private int nextRing;
        private float ringTimer;
        private Vector3 lastRing;

        private void Ring(Vector3 at, float strength)
        {
            rings[nextRing] = new Vector4(at.x, at.z, clock, strength);
            nextRing = (nextRing + 1) % Rings;
            lastRing = at;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { material = null; now = 0f; }

        public static Material Material
        {
            get
            {
                if (material != null) return material;
                Shader shader = Resources.Load<Shader>("Shaders/BeamerWater");
                if (shader == null || !shader.isSupported) return CityKit.Palette;
                material = new Material(shader) { name = "Water" };
                ApplySettings();
                return material;
            }
        }

        private static void ApplySettings()
        {
            if (material == null) return;
            int level = Beamer.Core.GameSettings.Water.Value;
            Set("_FLOWING", level == 1);
            Set("_REALISTIC", level == 2);
            material.SetFloat("_Src", (float)(level == 2 ? UnityEngine.Rendering.BlendMode.SrcAlpha : UnityEngine.Rendering.BlendMode.One));
            material.SetFloat("_Dst", (float)(level == 2 ? UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha : UnityEngine.Rendering.BlendMode.Zero));
            material.SetFloat("_Depth", level == 2 ? 0f : 1f);
            material.renderQueue = level == 2 ? 2950 : 2010;
        }

        private static void Set(string keyword, bool on) { if (on) material.EnableKeyword(keyword); else material.DisableKeyword(keyword); }

        public void Initialize(Beamer.Vehicle.CubeCarController player)
        {
            car = player;
            Beamer.Core.GameSettings.Changed += ApplySettings;
            car.Splashed += Splash;
        }

        private void OnDestroy()
        {
            Beamer.Core.GameSettings.Changed -= ApplySettings;
            if (car != null) car.Splashed -= Splash;
            if (material != null) Destroy(material);
            material = null;
        }

        private void Splash(float speed)
        {
            Vector3 p = car.transform.position + Vector3.up * car.WaterDepth;
            Beamer.Effects.Fx.Splash(p + car.transform.forward * 1.4f, car.Body.linearVelocity, Mathf.Clamp(Mathf.RoundToInt(speed * 1.6f), 8, 42), Mathf.Clamp(speed * 0.13f, 0.8f, 3.2f));
            Beamer.Effects.CarAudio.Splash(Mathf.Clamp01(speed / 24f));
            Ring(p, 1f + Mathf.Clamp01(speed / 20f));
        }

        private void Update()
        {
            if (car == null || Time.timeScale <= 0f) return;
            now = clock = clock + Time.deltaTime;
            bool wet = car.WaterDepth > 0.06f;
            float speed = car.Body.linearVelocity.magnitude;
            wake = Mathf.MoveTowards(wake, wet ? 0.25f + Mathf.Clamp01(speed / 14f) * 0.75f : 0f, Time.deltaTime * (wet ? 2.5f : 0.6f));
            Vector3 p = car.transform.position;
            Shader.SetGlobalFloat(ClockId, clock);
            Shader.SetGlobalVector(CarId, new Vector4(p.x, p.y, p.z, wake));
            Vector3 flow = car.Body.linearVelocity;
            Shader.SetGlobalVector(MotionId, new Vector4(flow.x, flow.z, speed, 0f));
            // A new ring every few metres while moving, and small slow ones around a car that just stands there.
            ringTimer -= Time.deltaTime;
            if (wet && (ringTimer <= 0f || speed > 2f && (p - lastRing).sqrMagnitude > 3.4f * 3.4f))
            {
                ringTimer = 1.1f;
                Ring(p, speed > 2f ? 0.45f + Mathf.Clamp01(speed / 16f) * 0.75f : 0.3f);
            }
            int alive = 0;
            foreach (Vector4 ring in rings) if (ring.w > 0f && clock - ring.z < RingSeconds) alive++;
            Shader.SetGlobalVectorArray(RingsId, rings);
            Shader.SetGlobalFloat(RingCountId, alive > 0 ? Rings : 0f);
            if (!wet || speed < 3f) return;
            // The wheels throw up a little spray to both sides.
            sprayTimer -= Time.deltaTime;
            if (sprayTimer > 0f) return;
            sprayTimer = Mathf.Lerp(0.09f, 0.03f, speed / 22f);
            float side = Random.value < 0.5f ? -1f : 1f;
            Vector3 wheel = car.transform.TransformPoint(new Vector3(side * car.Spec.Half.x, car.WaterDepth, Random.value < 0.6f ? 1.3f : -1.2f));
            Beamer.Effects.Fx.Splash(wheel, flow * 0.55f + car.transform.right * (side * (2f + speed * 0.2f)), 3, Mathf.Clamp(speed * 0.085f, 0.4f, 2f));
        }

        // ---- where the water is ----

        /// <summary>The level of the water at a spot, or WorldMap.NoWater. The pond next to the city is only painted on, so it counts as a deep puddle.</summary>
        public static float Level(float x, float z)
        {
            if (WorldMap.FromHome(x, z) < WorldMap.HomeHalf)
            {
                float a = (x - SideRoads.LakeX) / 20f, b = (z - SideRoads.LakeZ) / 31f;
                return a * a + b * b < 1f ? 0.24f : WorldMap.NoWater;
            }
            return WorldMap.OnIce(x, z) ? WorldMap.NoWater : WorldMap.Water(x, z);
        }

        /// <summary>True when a spot on the ground lies under water.</summary>
        public static bool Covers(Vector3 p) => Level(p.x, p.z) > p.y + 0.03f;

        /// <summary>How far the surface is above or below its level just now. The shader moves it by the same amount, less where it is shallow.</summary>
        public static float Wave(float x, float z) => 0.05f * Mathf.Sin(x * 0.31f + now * 1.3f) + 0.04f * Mathf.Sin(z * 0.37f - now * 1.05f);

        // ---- the surface ----

        /// <summary>Collects pieces of water. Every corner knows how deep it is there, how far it may rise and fall, and which way the water runs.</summary>
        public sealed class Surface
        {
            private readonly List<Vector3> points = new List<Vector3>();
            private readonly List<Vector4> data = new List<Vector4>();
            private readonly List<int> corners = new List<int>();

            public void Triangle(Vector3 a, Vector3 b, Vector3 c, float da, float db, float dc, Vector2 flow, bool still = false)
            {
                corners.Add(points.Count); corners.Add(points.Count + 1); corners.Add(points.Count + 2);
                points.Add(a); points.Add(b); points.Add(c);
                // Waves die out towards the shore, so the surface never dips below the ground.
                Vector4 Corner(float depth) => new Vector4(depth, still ? 0f : Mathf.Clamp01((depth - 0.05f) / 0.7f), flow.x, flow.y);
                data.Add(Corner(da)); data.Add(Corner(db)); data.Add(Corner(dc));
            }

            public GameObject Spawn(string label, Transform parent)
            {
                Mesh mesh = new Mesh { name = label };
                mesh.SetVertices(points);
                mesh.SetUVs(0, data);
                Vector3[] up = new Vector3[points.Count];
                for (int i = 0; i < up.Length; i++) up[i] = Vector3.up;
                mesh.SetNormals(up);
                mesh.SetTriangles(corners, 0);
                mesh.RecalculateBounds();
                GameObject go = new GameObject(label);
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                MeshRenderer view = go.AddComponent<MeshRenderer>();
                view.sharedMaterial = Material;
                view.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                view.receiveShadows = false;
                return go;
            }
        }
    }
}
