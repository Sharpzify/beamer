using System.Collections.Generic;
using Beamer.Game;
using Beamer.World;
using UnityEngine;

namespace Beamer.Vehicle
{
    /// <summary>What can be seen through the windows: a dark floor, seats, a dashboard, a wheel, and the driver, who moves with the car.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // only shared meshes that are made again when they are gone
    public sealed class CarCabin : MonoBehaviour
    {
        private static readonly Dictionary<string, Mesh> Insides = new Dictionary<string, Mesh>();

        private CubeCarController car;
        private Figure figure;
        private float lean, turn, nod, cheer;
        private Vector3 lastVelocity;

        /// <summary>The inside belongs to the body, so it dents with it.</summary>
        public static void Furnish(CarSpec spec, Transform model)
        {
            GameObject go = new GameObject("Car_Inside");
            go.transform.SetParent(model, false);
            // The model may have been turned when it was imported.
            go.transform.SetPositionAndRotation(model.parent != null ? model.parent.position : model.position, model.parent != null ? model.parent.rotation : model.rotation);
            if (!Insides.TryGetValue(spec.Id, out Mesh mesh) || mesh == null) Insides[spec.Id] = mesh = Inside(spec, model, go.transform);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer view = go.AddComponent<MeshRenderer>();
            view.sharedMaterial = CityKit.LoadMaterial("Palette");
            view.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <summary>
        /// The model's roof and pillars are thin sheets that only exist from outside. This gives them an inner side a little
        /// further in, and closes the gap around every window, so they look solid from below and through the glass.
        /// </summary>
        private static void Line(ChunkBuilder b, Transform model, Transform space)
        {
            MeshFilter shell = null;
            foreach (MeshFilter filter in model.GetComponentsInChildren<MeshFilter>()) if (filter.name == "Car_Cabin") shell = filter;
            if (shell == null) return;
            Mesh mesh = shell.sharedMesh;
            Material[] slots = shell.GetComponent<MeshRenderer>().sharedMaterials;
            Vector3[] raw = mesh.vertices;
            // Corners in the same place count as one, whatever their normals are.
            Dictionary<Vector3Int, int> known = new Dictionary<Vector3Int, int>();
            List<Vector3> at = new List<Vector3>();
            int[] same = new int[raw.Length];
            for (int i = 0; i < raw.Length; i++)
            {
                Vector3 p = space.InverseTransformPoint(shell.transform.TransformPoint(raw[i]));
                Vector3Int key = Vector3Int.RoundToInt(p * 1000f);
                if (!known.TryGetValue(key, out same[i])) { known[key] = same[i] = at.Count; at.Add(p); }
            }
            int[] group = new int[at.Count];
            for (int i = 0; i < group.Length; i++) group[i] = i;
            int Root(int i) { while (group[i] != i) i = group[i] = group[group[i]]; return i; }
            List<int> panels = new List<int>();
            int pane = -1;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                bool glass = s < slots.Length && slots[s] != null && slots[s].name.StartsWith("Glass");
                int[] t = mesh.GetTriangles(s);
                for (int i = 0; i < t.Length; i += 3)
                {
                    int x = same[t[i]], y = same[t[i + 1]], z = same[t[i + 2]];
                    group[Root(x)] = Root(y);
                    group[Root(y)] = Root(z);
                    if (glass) pane = x; else { panels.Add(x); panels.Add(y); panels.Add(z); }
                }
            }
            if (pane < 0) return;
            Vector3[] inner = new Vector3[at.Count];
            HashSet<(int, int)> edges = new HashSet<(int, int)>();
            // Only what hangs together with the windows: no roof rack and no lamps.
            for (int i = panels.Count - 3; i >= 0; i -= 3) if (Root(panels[i]) != Root(pane)) panels.RemoveRange(i, 3);
            for (int i = 0; i < panels.Count; i += 3)
            {
                int x = panels[i], y = panels[i + 1], z = panels[i + 2];
                Vector3 normal = Vector3.Cross(at[y] - at[x], at[z] - at[x]).normalized;
                inner[x] += normal; inner[y] += normal; inner[z] += normal;
                edges.Add((x, y)); edges.Add((y, z)); edges.Add((z, x));
            }
            const float thick = 0.035f;
            for (int i = 0; i < inner.Length; i++) inner[i] = at[i] - inner[i].normalized * thick;
            for (int i = 0; i < panels.Count; i += 3) b.Triangle(inner[panels[i]], inner[panels[i + 2]], inner[panels[i + 1]], Swatch.TrimDark);
            foreach ((int x, int y) in edges)
                if (!edges.Contains((y, x))) b.Quad(at[y], at[x], inner[x], inner[y], Swatch.TrimDark);
        }

        private static Mesh Inside(CarSpec spec, Transform model, Transform space)
        {
            ChunkBuilder b = new ChunkBuilder();
            Line(b, model, space);
            Cabin c = spec.Cabin;
            const int black = (int)Swatch.Black, dark = (int)Swatch.TrimDark, grey = (int)Swatch.Tyre;
            float y = c.Belt + c.Bulge;
            b.Quad(new Vector3(-c.HalfBack, y, c.Back), new Vector3(-c.HalfFront, y - 0.03f, c.Front), new Vector3(c.HalfFront, y - 0.03f, c.Front), new Vector3(c.HalfBack, y, c.Back), Swatch.Black);
            float s = c.Scale, seat = c.Seat.z - 0.24f * s, tall = c.Seat.y - c.Belt;
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 at = new Vector3(side * Mathf.Abs(c.Seat.x), c.Belt, seat);
                Figure.Block(b, at, new Vector2(0.42f, 0.13f) * s, new Vector2(0.36f, 0.09f) * s, 0.1f * s + tall, dark);
                Figure.Block(b, at + Vector3.up * (0.1f * s + tall), new Vector2(0.2f, 0.08f) * s, new Vector2(0.17f, 0.06f) * s, 0.14f * s, dark);
            }
            Figure.Block(b, new Vector3(0f, c.Belt - 0.02f, c.Front - 0.22f), new Vector2(c.HalfFront * 1.85f, 0.3f), new Vector2(c.HalfFront * 1.75f, 0.2f), 0.065f, dark);
            // The steering wheel: a ring of eight short pieces, tilted towards the driver.
            Vector3 hub = Wheel(c);
            Quaternion tilt = Quaternion.Euler(-62f, 0f, 0f);
            for (int i = 0; i < 8; i++)
            {
                Vector3 P(int k, float r, float up) { float a = k * Mathf.PI / 4f; return hub + tilt * new Vector3(Mathf.Cos(a) * r, up, Mathf.Sin(a) * r); }
                float outer = 0.16f * s, inner = 0.125f * s, thick = 0.02f * s;
                b.Quad(P(i + 1, inner, thick), P(i + 1, outer, thick), P(i, outer, thick), P(i, inner, thick), (Swatch)grey);
                b.Quad(P(i, inner, 0f), P(i, outer, 0f), P(i + 1, outer, 0f), P(i + 1, inner, 0f), (Swatch)grey);
                b.Quad(P(i, outer, 0f), P(i, outer, thick), P(i + 1, outer, thick), P(i + 1, outer, 0f), (Swatch)grey);
            }
            if (spec.Id != "titan") Figure.Block(b, new Vector3(0f, c.Belt, c.Back + 0.42f), new Vector2(c.HalfBack * 1.7f, 0.14f), new Vector2(c.HalfBack * 1.6f, 0.08f), 0.1f, black);
            return b.Build("Inside " + spec.Id);
        }

        private static Vector3 Wheel(Cabin c) => new Vector3(c.Seat.x, c.Belt + 0.08f * c.Scale, c.Seat.z + 0.44f * c.Scale);

        /// <summary>Puts the player's person behind the wheel.</summary>
        public static CarCabin Seat(CubeCarController car, Transform model)
        {
            GameObject go = new GameObject("Driver");
            go.transform.SetParent(model, false);
            go.transform.SetPositionAndRotation(car.transform.position, car.transform.rotation);
            CarCabin cabin = go.AddComponent<CarCabin>();
            cabin.car = car;
            cabin.empty = car.Empty;
            Profile.Changed += cabin.Rebuild;
            Beamer.Core.GameSettings.Changed += cabin.ShowOrHide;
            cabin.Rebuild();
            return cabin;
        }

        private void OnDestroy()
        {
            Profile.Changed -= Rebuild;
            Beamer.Core.GameSettings.Changed -= ShowOrHide;
        }

        private void Rebuild()
        {
            if (figure != null) Destroy(figure.gameObject);
            Cabin c = Garage.Car.Cabin;
            figure = Figure.Create(Profile.Look, transform, false);
            figure.transform.localScale = Vector3.one * c.Scale;
            figure.transform.localPosition = c.Seat - Vector3.up * (Figure.Shoulder * c.Scale);
            foreach (Renderer part in figure.GetComponentsInChildren<Renderer>()) part.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; // the roof covers it
            ShowOrHide();
            Pose();
        }

        private void ShowOrHide()
        {
            if (figure != null) figure.gameObject.SetActive(Beamer.Core.GameSettings.Driver.Value == 1 && !gone && !empty);
        }

        private bool gone, empty;

        /// <summary>The car blew up: whoever was in it leaves through the roof, cartoon style.</summary>
        public void Eject()
        {
            if (gone || empty || Beamer.Core.GameSettings.Driver.Value == 0) return;
            gone = true;
            ShowOrHide();
            Figure flying = Figure.Create(Profile.Look, null);
            flying.transform.SetPositionAndRotation(car.transform.position + Vector3.up * 1.4f, car.transform.rotation);
            flying.GoLimp(car.Body.linearVelocity * 0.3f + Vector3.up * 21f + car.transform.right * -4f, car.transform.right * -7f);
            flying.PassThrough(car.gameObject);
            Destroy(flying.gameObject, 14f);
        }

        private void LateUpdate()
        {
            if (figure == null) return;
            if (car.Empty != empty) { empty = car.Empty; ShowOrHide(); }
            if (Time.deltaTime <= 0f) return;
            if (gone && !car.Destroyed) { gone = false; ShowOrHide(); }
            if (!figure.gameObject.activeSelf) return;
            float dt = Time.deltaTime;
            Vector3 velocity = car.Body.linearVelocity, push = Vector3.ClampMagnitude((velocity - lastVelocity) / dt, 40f);
            lastVelocity = velocity;
            Vector3 local = transform.InverseTransformDirection(push);
            lean = Mathf.Lerp(lean, Mathf.Clamp(-local.x * 0.9f, -13f, 13f), 1f - Mathf.Exp(-6f * dt));
            nod = Mathf.Lerp(nod, Mathf.Clamp(-local.z * 0.9f, -12f, 16f), 1f - Mathf.Exp(-6f * dt));
            turn = Mathf.Lerp(turn, Beamer.Input.DriveInput.Steering, 1f - Mathf.Exp(-9f * dt));
            cheer = Mathf.MoveTowards(cheer, car.Tricking ? 1f : 0f, dt * 5f);
            Pose();
        }

        private void Pose()
        {
            figure.Body.localRotation = Quaternion.Euler(nod * 0.35f, 0f, lean * 0.6f);
            figure.Head.localRotation = Quaternion.Euler(nod * 0.6f - cheer * 12f, turn * 32f, lean * 0.5f);
            // Hands on the wheel, or up in the air during a trick.
            float up = Mathf.Lerp(-84f, -150f, cheer);
            figure.ArmL.localRotation = Quaternion.Euler(up + turn * 9f * (1f - cheer), 16f, 0f);
            figure.ArmR.localRotation = Quaternion.Euler(up - turn * 9f * (1f - cheer), -16f, 0f);
        }
    }
}
