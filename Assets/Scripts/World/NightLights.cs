using System.Collections.Generic;
using UnityEngine;

namespace Beamer.World
{
    /// <summary>Lights after dark: the headlights of the player, pools below the street lamps, and lamps on every other car. Two draw calls. And the blinkers, by day as well, in a third.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // emptied by hand in Initialize
    public sealed class NightLights : MonoBehaviour
    {
        /// <summary>Other cars that need lamps after dark, filled by the police.</summary>
        public static readonly List<Transform> Extra = new List<Transform>();

        private TrafficManager traffic;
        private Beamer.Vehicle.CubeCarController car;
        private Light beam;
        private MeshRenderer pools, lamps, blinkers;
        private Mesh poolMesh, lampMesh, blinkMesh;
        private Material amber;
        private readonly Dictionary<SmashProp, int> poolOf = new Dictionary<SmashProp, int>();
        private Color[] poolColors;
        private const int Rim = 10;
        private float nextPools;

        /// <summary>0 by day, 1 at night.</summary>
        public float Strength { get; set; }

        public void Initialize(Beamer.Vehicle.CubeCarController player, TrafficManager manager)
        {
            Extra.Clear();
            car = player;
            traffic = manager;
            beam = new GameObject("Headlights").AddComponent<Light>();
            beam.type = LightType.Spot;
            beam.range = 58f;
            beam.spotAngle = 82f;
            beam.innerSpotAngle = 30f;
            beam.color = new Color(1f, 0.93f, 0.78f);
            beam.shadows = LightShadows.None;
            beam.transform.SetParent(player.transform, false);
            beam.enabled = false;
            BuildPools();
            lampMesh = new Mesh { name = "Car Lights" };
            lampMesh.MarkDynamic();
            lamps = View("Car Lights", lampMesh);
            blinkMesh = new Mesh { name = "Blinkers" };
            blinkMesh.MarkDynamic();
            blinkers = View("Blinkers", blinkMesh);
            amber = new Material(CityKit.LoadMaterial("SignalYellow")) { name = "Blinker" };
            amber.SetColor("_BaseColor", new Color(1f, 0.42f, 0.02f));
            amber.EnableKeyword("_EMISSION");
            amber.SetColor("_EmissionColor", new Color(1f, 0.3f, 0.01f) * 2.6f);
            blinkers.sharedMaterial = amber;
            Beamer.Core.GameSettings.Changed += Refit;
            player.Fitted += Refit;
            Refit();
        }

        private void OnDestroy()
        {
            Beamer.Core.GameSettings.Changed -= Refit;
            if (car != null) car.Fitted -= Refit;
            Destroy(poolMesh);
            Destroy(lampMesh);
            Destroy(blinkMesh);
            Destroy(amber);
        }

        private void Refit()
        {
            Beamer.Game.CarSpec spec = car.Spec;
            if (spec == null || beam == null) return;
            beam.transform.localPosition = new Vector3(0f, spec.Lamp.y + 0.15f, spec.Half.z + 0.1f);
            beam.transform.localRotation = Quaternion.Euler(7f + spec.Lamp.y * 2f, 0f, 0f);
        }

        private MeshRenderer View(string label, Mesh mesh)
        {
            GameObject go = new GameObject(label);
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer view = go.AddComponent<MeshRenderer>();
            view.sharedMaterial = CityKit.LoadMaterial("Beacon");
            view.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            view.receiveShadows = false;
            view.enabled = false;
            return view;
        }

        private void BuildPools()
        {
            List<Vector3> points = new List<Vector3>();
            List<int> triangles = new List<int>();
            foreach (SmashProp prop in FindObjectsByType<SmashProp>())
            {
                if (prop.DisplayName != "LAMP POST" || WorldMap.FromHome(prop.transform.position.x, prop.transform.position.z) > WorldMap.HomeHalf) continue;
                Bounds arm = prop.GetComponent<MeshFilter>().sharedMesh.bounds;
                // The arm reaches out over the road; the light falls below its end.
                Vector3 end = new Vector3(Mathf.Abs(arm.max.x) > Mathf.Abs(arm.min.x) ? arm.max.x : arm.min.x, 0f, Mathf.Abs(arm.max.z) > Mathf.Abs(arm.min.z) ? arm.max.z : arm.min.z);
                Vector3 middle = prop.transform.TransformPoint(end * 0.85f);
                middle.y = 0.2f;
                poolOf[prop] = points.Count;
                points.Add(middle);
                for (int i = 0; i < Rim; i++)
                {
                    float a = i * Mathf.PI * 2f / Rim;
                    points.Add(middle + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * 6.5f);
                    triangles.Add(points.Count - 2 - i);
                    triangles.Add(points.Count - 1);
                    triangles.Add(points.Count - 1 - i + (i + 1) % Rim);
                }
            }
            poolMesh = new Mesh { name = "Lamp Pools", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            poolMesh.SetVertices(points);
            poolMesh.SetTriangles(triangles, 0);
            poolColors = new Color[points.Count];
            pools = View("Lamp Pools", poolMesh);
        }

        private void LateUpdate()
        {
            bool dark = Strength > 0.02f;
            beam.enabled = dark && !car.Destroyed && !car.Empty;
            beam.intensity = Strength * 900f;
            bool home = WorldMap.FromHome(car.Place.x, car.Place.z) < WorldMap.HomeHalf + 500f;
            pools.enabled = dark && home;
            lamps.enabled = dark;
            DrawBlinkers();
            if (!dark) return;
            if (home && (Time.time > nextPools || Time.time < nextPools - 2f))
            {
                nextPools = Time.time + 0.4f; // broken lamps are dark until they stand again
                Color warm = new Color(1f, 0.74f, 0.4f).linear * (0.3f * Strength);
                foreach (KeyValuePair<SmashProp, int> pool in poolOf)
                    poolColors[pool.Value] = pool.Key == null || pool.Key.Loose ? Color.clear : new Color(warm.r, warm.g, warm.b, 1f);
                poolMesh.colors = poolColors;
            }
            DrawCars();
        }

        private readonly List<Vector3> v = new List<Vector3>();
        private readonly List<Color> c = new List<Color>();
        private readonly List<int> t = new List<int>();

        private void DrawBlinkers()
        {
            v.Clear();
            c.Clear();
            t.Clear();
            Vector3 eye = car.Place;
            foreach (TrafficCar other in traffic.Cars)
            {
                int way = other.gameObject.activeSelf ? other.Blinker : 0;
                if (way == 0 || !other.BlinkerLit || (other.transform.position - eye).sqrMagnitude > 130f * 130f) continue;
                float end = other.HalfLength + 0.09f;
                // Right on the lights of the models, which sit between 0.42 and 0.82 m from the middle and 0.62 and 0.8 m up.
                Lamp(other.transform, new Vector3(way * 0.62f, 0.71f, end), 0.17f, Color.white);
                Lamp(other.transform, new Vector3(way * 0.62f, 0.71f, -end), 0.17f, Color.white);
            }
            blinkers.enabled = v.Count > 0;
            if (v.Count == 0) return;
            blinkMesh.Clear();
            blinkMesh.SetVertices(v);
            blinkMesh.SetTriangles(t, 0, false);
            blinkMesh.bounds = new Bounds(eye, Vector3.one * 300f);
        }

        private void DrawCars()
        {
            v.Clear();
            c.Clear();
            t.Clear();
            Vector3 eye = car.Place;
            Color white = new Color(1f, 0.9f, 0.7f).linear * Strength, red = new Color(1f, 0.12f, 0.06f).linear * Strength, road = white * 0.2f;
            foreach (TrafficCar other in traffic.Cars)
            {
                if (!other.gameObject.activeSelf || other.Wrecked || (other.transform.position - eye).sqrMagnitude > 230f * 230f) continue;
                Add(other.transform, 0.78f, 2.12f, 0.62f, white, red, road);
            }
            foreach (Transform other in Extra) if (other != null) Add(other, 0.78f, 2.12f, 0.62f, white, red, road);
            if (!car.Destroyed && !car.Empty)
            {
                // The far end of the player's own beam, which gets thin that far out.
                float nose = car.Spec.Half.z;
                int first = v.Count;
                Transform own = car.transform;
                v.Add(own.TransformPoint(new Vector3(-0.8f, 0.12f, nose + 1f))); v.Add(own.TransformPoint(new Vector3(0.8f, 0.12f, nose + 1f)));
                v.Add(own.TransformPoint(new Vector3(-3.2f, 0.16f, nose + 13f))); v.Add(own.TransformPoint(new Vector3(3.2f, 0.16f, nose + 13f)));
                v.Add(own.TransformPoint(new Vector3(-6f, 0.25f, nose + 32f))); v.Add(own.TransformPoint(new Vector3(6f, 0.25f, nose + 32f)));
                c.Add(Color.clear); c.Add(Color.clear); c.Add(road * 1.1f); c.Add(road * 1.1f); c.Add(Color.clear); c.Add(Color.clear);
                for (int i = 0; i < 4; i += 2) { t.Add(first + i); t.Add(first + i + 2); t.Add(first + i + 3); t.Add(first + i); t.Add(first + i + 3); t.Add(first + i + 1); }
            }
            lampMesh.Clear();
            lampMesh.SetVertices(v);
            lampMesh.SetColors(c);
            lampMesh.SetTriangles(t, 0, false);
            lampMesh.bounds = new Bounds(eye, Vector3.one * 900f);
        }

        private void Add(Transform body, float side, float end, float up, Color white, Color red, Color road)
        {
            for (int s = -1; s <= 1; s += 2)
            {
                Lamp(body, new Vector3(side * s * 0.8f, up, end), 0.2f, white);
                Lamp(body, new Vector3(side * s * 0.8f, up + 0.08f, -end), 0.16f, red);
            }
            // The light that falls on the road in front.
            int first = v.Count;
            v.Add(body.TransformPoint(new Vector3(-0.7f, 0.1f, end))); v.Add(body.TransformPoint(new Vector3(0.7f, 0.1f, end)));
            v.Add(body.TransformPoint(new Vector3(-2.6f, 0.14f, end + 9f))); v.Add(body.TransformPoint(new Vector3(2.6f, 0.14f, end + 9f)));
            c.Add(road); c.Add(road); c.Add(Color.clear); c.Add(Color.clear);
            t.Add(first); t.Add(first + 2); t.Add(first + 3); t.Add(first); t.Add(first + 3); t.Add(first + 1);
        }

        private void Lamp(Transform body, Vector3 at, float half, Color color)
        {
            int first = v.Count;
            v.Add(body.TransformPoint(at + new Vector3(-half, -half * 0.7f, 0f))); v.Add(body.TransformPoint(at + new Vector3(-half, half * 0.7f, 0f)));
            v.Add(body.TransformPoint(at + new Vector3(half, half * 0.7f, 0f))); v.Add(body.TransformPoint(at + new Vector3(half, -half * 0.7f, 0f)));
            for (int i = 0; i < 4; i++) c.Add(color);
            bool front = at.z > 0f;
            t.Add(first); t.Add(first + (front ? 2 : 1)); t.Add(first + (front ? 1 : 2));
            t.Add(first); t.Add(first + (front ? 3 : 2)); t.Add(first + (front ? 2 : 3));
        }
    }
}
