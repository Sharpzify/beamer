using System.Collections.Generic;
using Beamer.World;
using UnityEngine;

namespace Beamer.Game
{
    /// <summary>Turns a car from the street into one that can be driven: the four wheels are cut out of its model, and it gets numbers of its own.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // only meshes that are made again when they are gone
    public static class StolenCars
    {
        private sealed class Pieces { public Mesh Body; public readonly Mesh[] Wheels = new Mesh[4]; public readonly Vector3[] At = new Vector3[4]; }

        private static readonly Dictionary<Mesh, Pieces> cut = new Dictionary<Mesh, Pieces>();
        private static readonly string[] Labels = { "FL", "FR", "RL", "RR" };

        /// <param name="kind">Name of the model in the city kit.</param>
        /// <param name="shape">What it looks like: a colour of that model, or a police car.</param>
        public static CarSpec Make(string kind, Mesh shape, Swatch paint, bool police)
        {
            bool van = kind == "C_Van", hatch = kind == "C_Hatch";
            float half = van ? 2.4f : hatch ? 1.9f : 2.2f;
            CarSpec spec = new CarSpec
            {
                Id = "street", Kind = kind, Shape = shape, Paint = paint, Cost = 1f, Price = 0,
                Name = police ? van ? "SWAT VAN" : "POLICE CAR" : van ? "VAN" : hatch ? "HATCHBACK" : "SEDAN", Line = "Not yours.", Model = "",
                Mass = van ? 1900f : hatch ? 950f : 1250f, WheelRadius = 0.305f, Travel = 0.2f, AntiRoll = van ? 11000f : 7000f, WheelMass = 20f,
                Spring = van ? 66000f : hatch ? 33500f : 43500f, Damper = van ? 6500f : hatch ? 3300f : 4300f,
                Torque = van ? police ? 760f : 520f : hatch ? 290f : police ? 560f : 370f, FinalDrive = van ? 4.6f : 4.3f, Grip = police ? 1.75f : van ? 1.5f : 1.65f,
                SteerLow = 35f, SteerHigh = 7f, Nitro = van ? 9500f : police ? 9500f : hatch ? 5000f : 6500f, Fuel = 50f, Thirst = van ? 1.2f : 0.8f, Drag = van ? 1.7f : 1.05f, Downforce = 1f,
                Toughness = van ? 0.65f : police ? 0.7f : 1.05f, CentreOfMass = new Vector3(0f, van ? 0.42f : 0.35f, 0.04f), Exhaust = new Vector3(0.45f, 0.28f, -half - 0.1f), Lamp = new Vector3(0.62f, 0.71f, -half),
                Engine = new Vector3(0f, 0.95f, half - 0.7f), Eye = new Vector3(0f, van ? 1.75f : 1.3f, van ? 1.9f : 0.75f), Half = new Vector3(van ? 0.92f : 0.87f, van ? 0.95f : 0.62f, half),
                CameraDistance = van ? 1.18f : 1f, CameraHeight = van ? 1.6f : 1.2f,
                Boxes = van
                    ? new[] { (new Vector3(0f, 0.78f, 0f), new Vector3(1.84f, 0.76f, 4.75f)), (new Vector3(0f, 1.58f, -0.25f), new Vector3(1.8f, 0.9f, 4.05f)) }
                    : new[] { (new Vector3(0f, 0.62f, 0f), new Vector3(1.76f, 0.54f, half * 2f)), (new Vector3(0f, 1.12f, hatch ? -0.45f : -0.15f), new Vector3(1.34f, 0.5f, 2.1f)) },
                Bars = new[] { 0.6f, 0.5f, 0.6f, 0.5f }
            };
            // The lower part is wide enough to carry the car along a wall, but the wheels stand out of it.
            return spec;
        }

        public static GameObject Model(CarSpec spec, Transform parent, string title)
        {
            Pieces pieces = Cut(spec.Shape);
            GameObject model = new GameObject(title);
            model.transform.SetParent(parent, false);
            Add(model.transform, "Car_Body", pieces.Body, Vector3.zero);
            for (int i = 0; i < 4; i++) if (pieces.Wheels[i] != null) Add(model.transform, "Car_Wheel_" + Labels[i], pieces.Wheels[i], pieces.At[i]);
            return model;
        }

        private static void Add(Transform parent, string title, Mesh mesh, Vector3 at)
        {
            GameObject go = new GameObject(title);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = CityKit.Palette;
        }

        /// <summary>Finds the pieces of a model that hang together, and takes out the four that are as big as a wheel.</summary>
        private static Pieces Cut(Mesh mesh)
        {
            if (cut.TryGetValue(mesh, out Pieces done) && done.Body != null) return done;
            Vector3[] v = mesh.vertices, n = mesh.normals;
            Vector2[] u = mesh.uv;
            int[] t = mesh.triangles, corner = new int[v.Length];
            List<int> boss = new List<int>();
            Dictionary<Vector3Int, int> spots = new Dictionary<Vector3Int, int>();
            int Root(int i) { while (boss[i] != i) i = boss[i] = boss[boss[i]]; return i; }
            for (int i = 0; i < v.Length; i++)
            {
                Vector3Int spot = Vector3Int.RoundToInt(v[i] * 1000f);
                if (!spots.TryGetValue(spot, out corner[i])) { spots[spot] = corner[i] = boss.Count; boss.Add(corner[i]); }
            }
            for (int i = 0; i < t.Length; i += 3)
            {
                boss[Root(corner[t[i]])] = Root(corner[t[i + 1]]);
                boss[Root(corner[t[i + 1]])] = Root(corner[t[i + 2]]);
            }
            Dictionary<int, Bounds> sizes = new Dictionary<int, Bounds>();
            for (int i = 0; i < v.Length; i++)
            {
                int root = Root(corner[i]);
                if (sizes.TryGetValue(root, out Bounds b)) { b.Encapsulate(v[i]); sizes[root] = b; } else sizes[root] = new Bounds(v[i], Vector3.zero);
            }
            Pieces pieces = new Pieces();
            int Wheel(int vertex)
            {
                Bounds b = sizes[Root(corner[vertex])];
                if (b.size.x > 0.32f || b.size.y < 0.5f || b.size.y > 0.75f || b.size.z < 0.5f || b.size.z > 0.75f || b.center.y > 0.45f) return -1;
                int which = (b.center.z > 0f ? 0 : 2) + (b.center.x > 0f ? 1 : 0);
                pieces.At[which] = b.center;
                return which;
            }
            for (int part = -1; part < 4; part++)
            {
                List<Vector3> points = new List<Vector3>(), normals = new List<Vector3>();
                List<Vector2> uvs = new List<Vector2>();
                List<int> triangles = new List<int>();
                int[] moved = new int[v.Length];
                for (int i = 0; i < v.Length; i++)
                {
                    if (Wheel(i) != part) continue;
                    moved[i] = points.Count;
                    points.Add(part < 0 ? v[i] : v[i] - pieces.At[part]);
                    normals.Add(n[i]);
                    uvs.Add(u[i]);
                }
                for (int i = 0; i < t.Length; i++) if (Wheel(t[i / 3 * 3]) == part) triangles.Add(moved[t[i]]);
                Mesh piece = new Mesh { name = part < 0 ? "Street Body" : "Street Wheel" };
                piece.SetVertices(points);
                piece.SetNormals(normals);
                piece.SetUVs(0, uvs);
                piece.SetTriangles(triangles, 0);
                piece.RecalculateBounds();
                if (part < 0) pieces.Body = piece; else pieces.Wheels[part] = piece;
            }
            return cut[mesh] = pieces;
        }
    }

    /// <summary>A car the player got out of and left somewhere. It waits there, dents and all, until they come back.</summary>
    public sealed class LeftCar : MonoBehaviour
    {
        public CarSpec Spec { get; private set; }
        public float Health { get; private set; }
        public float Fuel { get; private set; }
        public Beamer.Vehicle.CarDamage.Scars Scars { get; private set; }
        /// <summary>The player's own, not a stolen one.</summary>
        public bool Mine => Spec.Shape == null;
        private readonly List<Mesh> copies = new List<Mesh>();

        public static LeftCar Leave(Beamer.Vehicle.CubeCarController car, Beamer.Vehicle.CarDamage damage)
        {
            GameObject go = new GameObject("Left " + car.Spec.Name);
            go.transform.SetPositionAndRotation(car.transform.position, car.transform.rotation);
            LeftCar left = go.AddComponent<LeftCar>();
            left.Spec = car.Spec;
            left.Health = car.Health;
            left.Fuel = car.FuelFraction;
            left.Scars = damage.Remember();
            Transform model = Instantiate(car.transform.Find(Beamer.Vehicle.CarBuilder.ModelName).gameObject, go.transform, false).transform;
            Beamer.Vehicle.CarCabin driver = model.GetComponentInChildren<Beamer.Vehicle.CarCabin>(true);
            if (driver != null) { driver.gameObject.SetActive(false); Destroy(driver.gameObject); }
            foreach (MeshFilter part in model.GetComponentsInChildren<MeshFilter>())
            {
                if (part.name.StartsWith("Car_Wheel")) continue;
                part.sharedMesh = Instantiate(part.sharedMesh); // the dented one goes away with the old body
                left.copies.Add(part.sharedMesh);
            }
            foreach ((Vector3 centre, Vector3 size) in car.Spec.Boxes)
            {
                BoxCollider box = go.AddComponent<BoxCollider>();
                box.center = centre;
                box.size = size;
            }
            Rigidbody body = go.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.mass = car.Spec.Mass;
            return left;
        }

        private void OnDestroy() { foreach (Mesh mesh in copies) if (mesh != null) Destroy(mesh); }
    }
}
