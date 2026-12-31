using System.Collections.Generic;
using UnityEngine;

namespace Beamer.World
{
    /// <summary>The gas stations, the doors, and the openings in the walls of everything that can be walked into.</summary>
    public static partial class MoreModels
    {
        public static Mesh GlassDoorMesh { get; private set; }
        public static Mesh HeavyDoorMesh { get; private set; }
        public static Mesh GateMesh { get; private set; }
        private static readonly Dictionary<string, Mesh> whole = new Dictionary<string, Mesh>();

        /// <summary>The model without its doorway. What is hidden behind a house is worked out from this one.</summary>
        public static Mesh Whole(string name) => whole.TryGetValue(name, out Mesh mesh) ? mesh : CityKit.Get(name);

        private static void RegisterShops()
        {
            whole.Clear();
            GlassDoorMesh = Leaf(Swatch.TrimDark, Swatch.Glass);
            HeavyDoorMesh = Leaf(Swatch.Bark, Swatch.GlassDark);
            GateMesh = Gate();
            CityKit.Add("S_GasStation", GasStation(true));
            CityKit.Add("S_GasSmall", GasStation(false));
            CityKit.Add("P_Crate", Crate());
            foreach (string model in ShopPlan.Models)
            {
                Mesh mesh = CityKit.Get(model);
                whole[model] = mesh;
                CityKit.Add(model, Cut(mesh, ShopPlan.Of(model)));
            }
        }

        // ---- the doorway ----

        /// <summary>Takes the room and the doorway out of a model: every face that reaches into them is cut off at their edge.</summary>
        private static Mesh Cut(Mesh mesh, ShopPlan plan)
        {
            Bounds Box(float x0, float x1, float y0, float y1, float z0, float z1) { Bounds box = new Bounds(); box.SetMinMax(new Vector3(x0, y0, z0), new Vector3(x1, y1, z1)); return box; }
            float half = plan.DoorWide * 0.5f, inner = plan.Front - ShopPlan.Skin;
            Bounds door = Box(plan.DoorX - half, plan.DoorX + half, plan.Floor - 0.02f, plan.Floor + plan.DoorTall, inner - 0.02f, plan.Front + plan.Entry);
            Bounds room = Box(-plan.HalfX - 0.02f, plan.HalfX + 0.02f, plan.Floor - 0.02f, plan.Floor + plan.Tall + 0.02f, inner - plan.HalfZ * 2f - 0.02f, inner + 0.02f);
            Vector3[] v = mesh.vertices, n = mesh.normals;
            Vector2[] u = mesh.uv;
            int[] t = mesh.triangles;
            List<Vector3> points = new List<Vector3>(), normals = new List<Vector3>();
            List<Vector2> uvs = new List<Vector2>();
            List<int> triangles = new List<int>();
            // A shape minus a box: one side after the other, what lies beyond it is kept and the rest goes on to the next side.
            List<List<Vector3>> Carve(List<Vector3> shape, Bounds box)
            {
                List<List<Vector3>> kept = new List<List<Vector3>>();
                Vector3 low = shape[0], high = shape[0];
                foreach (Vector3 p in shape) { low = Vector3.Min(low, p); high = Vector3.Max(high, p); }
                bool touches = low.x < box.max.x && high.x > box.min.x && low.y < box.max.y && high.y > box.min.y && low.z < box.max.z && high.z > box.min.z;
                if (!touches) { kept.Add(shape); return kept; }
                for (int side = 0; side < 6 && shape.Count > 2; side++)
                {
                    int axis = side / 2;
                    bool below = side % 2 == 0;
                    float at = below ? box.min[axis] : box.max[axis];
                    List<Vector3> off = new List<Vector3>(), rest = new List<Vector3>();
                    for (int i = 0; i < shape.Count; i++)
                    {
                        Vector3 a = shape[i], b = shape[(i + 1) % shape.Count];
                        float da = below ? at - a[axis] : a[axis] - at, db = below ? at - b[axis] : b[axis] - at;
                        if (da >= 0f) off.Add(a);
                        if (da <= 0f) rest.Add(a);
                        if (da * db >= 0f) continue;
                        Vector3 p = Vector3.Lerp(a, b, da / (da - db));
                        off.Add(p);
                        rest.Add(p);
                    }
                    if (off.Count > 2) kept.Add(off);
                    shape = rest;
                }
                return kept;
            }
            for (int i = 0; i < t.Length; i += 3)
                foreach (List<Vector3> part in Carve(new List<Vector3> { v[t[i]], v[t[i + 1]], v[t[i + 2]] }, room))
                    foreach (List<Vector3> shape in Carve(part, door))
                    {
                        int first = points.Count;
                        foreach (Vector3 p in shape) { points.Add(p); normals.Add(n[t[i]]); uvs.Add(u[t[i]]); }
                        for (int k = 2; k < shape.Count; k++) { triangles.Add(first); triangles.Add(first + k - 1); triangles.Add(first + k); }
                    }
            // The sides of the doorway, so that nobody looks into the hollow walls past the shut door.
            Vector2 paint = ChunkBuilder.Uv(plan.Roller ? Swatch.Yellow : plan.Timber || plan.Kind == ShopPlan.Style.Guns ? Swatch.Bark : plan.Kind == ShopPlan.Style.Police ? Swatch.White : Swatch.TrimDark);
            void Side(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 out_)
            {
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), out_) < 0f) (b, d) = (d, b);
                int first = points.Count;
                foreach (Vector3 p in new[] { a, b, c, d }) { points.Add(p); normals.Add(out_); uvs.Add(paint); }
                foreach (int k in new[] { 0, 1, 2, 0, 2, 3 }) triangles.Add(first + k);
            }
            const float gap = 0.004f;
            float low = plan.Floor - gap, high = plan.Floor + plan.DoorTall + gap, x0 = plan.DoorX - half - gap, x1 = plan.DoorX + half + gap, z0 = inner - 0.02f, z1 = plan.Front;
            Side(new Vector3(x0, low, z0), new Vector3(x0, high, z0), new Vector3(x0, high, z1), new Vector3(x0, low, z1), Vector3.right);
            Side(new Vector3(x1, low, z0), new Vector3(x1, high, z0), new Vector3(x1, high, z1), new Vector3(x1, low, z1), Vector3.left);
            Side(new Vector3(x0, high, z0), new Vector3(x1, high, z0), new Vector3(x1, high, z1), new Vector3(x0, high, z1), Vector3.down);
            Side(new Vector3(x0, low, z0), new Vector3(x1, low, z0), new Vector3(x1, low, z1), new Vector3(x0, low, z1), Vector3.up);
            Mesh cut = new Mesh { name = mesh.name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            cut.SetVertices(points);
            cut.SetNormals(normals);
            cut.SetUVs(0, uvs);
            cut.SetTriangles(triangles, 0);
            cut.RecalculateBounds();
            return cut;
        }

        /// <summary>One wing of a sliding door, one metre wide and high; the handle is on the side of +x.</summary>
        private static Mesh Leaf(Swatch frame, Swatch glass)
        {
            ChunkBuilder b = new ChunkBuilder();
            Box(b, 0f, 0f, 0f, 1f, 1f, 0.05f, frame);
            for (int side = -1; side <= 1; side += 2)
            {
                Box(b, 0f, 0.36f, side * 0.012f, 0.82f, 0.59f, 0.04f, glass);
                Box(b, 0f, 0.05f, side * 0.012f, 0.82f, 0.26f, 0.04f, glass);
                Box(b, 0.42f, 0.36f, side * 0.05f, 0.05f, 0.2f, 0.05f, Swatch.White);
            }
            return b.Build("Door Leaf");
        }

        /// <summary>A roller shutter that hangs down from its upper edge.</summary>
        private static Mesh Gate()
        {
            ChunkBuilder b = new ChunkBuilder();
            for (int i = 0; i < 16; i++) Box(b, 0f, -(i + 1) / 16f, i % 2 == 0 ? 0f : -0.02f, 1f, 1f / 16f, 0.06f, i > 13 ? Swatch.Yellow : i % 2 == 0 ? Swatch.TrimLight : Swatch.Metal);
            return b.Build("Roller Gate");
        }

        // ---- the stations ----

        private static Mesh GasStation(bool big)
        {
            ChunkBuilder b = new ChunkBuilder();
            ShopPlan plan = ShopPlan.Of(big ? "S_GasStation" : "S_GasSmall");
            Swatch main = big ? Swatch.Red : Swatch.Green, second = big ? Swatch.Yellow : Swatch.White;
            float front = plan.Front, wide = plan.OutX * 2f, deep = front - plan.Back, middle = (front + plan.Back) * 0.5f, high = plan.High;

            // The house: painted base, white walls, corner posts and a parapet around a roof with machines on it.
            Box(b, 0f, 0f, middle, wide, high, deep, Swatch.White);
            Box(b, 0f, 0f, middle, wide + 0.12f, 0.5f, deep + 0.12f, main);
            Box(b, 0f, 0.5f, middle, wide + 0.08f, 0.09f, deep + 0.08f, second);
            for (int side = -1; side <= 1; side += 2)
                for (int end = -1; end <= 1; end += 2) Box(b, side * wide * 0.5f, 0f, middle + end * deep * 0.5f, 0.34f, high, 0.34f, Swatch.TrimLight);
            for (int side = -1; side <= 1; side += 2)
            {
                Box(b, side * (wide * 0.5f + 0.02f), high - 0.25f, middle, 0.3f, 0.95f, deep + 0.34f, main);
                Box(b, side * (wide * 0.5f + 0.02f), high + 0.7f, middle, 0.38f, 0.09f, deep + 0.42f, Swatch.White);
                Box(b, 0f, high - 0.25f, middle + side * (deep * 0.5f + 0.02f), wide + 0.34f, 0.95f, 0.3f, main);
                Box(b, 0f, high + 0.7f, middle + side * (deep * 0.5f + 0.02f), wide + 0.42f, 0.09f, 0.38f, Swatch.White);
                Box(b, 0f, high - 0.12f, middle + side * (deep * 0.5f + 0.05f), wide + 0.38f, 0.12f, 0.3f, second);
            }
            Box(b, 0f, high, middle, wide - 0.2f, 0.03f, deep - 0.2f, Swatch.Roof);
            Box(b, -wide * 0.22f, high, middle - 0.8f, 1.9f, 0.95f, 1.4f, Swatch.Metal);
            for (int i = 0; i < 5; i++) Box(b, -wide * 0.22f, high + 0.15f + i * 0.15f, middle - 0.8f, 1.94f, 0.05f, 1.44f, Swatch.TrimDark);
            Pipe(b, new Vector3(-wide * 0.22f, high + 0.95f, middle - 0.8f), new Vector3(-wide * 0.22f, high + 1.02f, middle - 0.8f), 0.5f, 0.5f, Swatch.TrimDark, 10);
            for (int i = 0; i < 2; i++) { Pipe(b, new Vector3(wide * 0.2f + i * 1.1f, high, middle - 1.6f), new Vector3(wide * 0.2f + i * 1.1f, high + 0.8f, middle - 1.6f), 0.14f, 0.14f, Swatch.Metal); Pipe(b, new Vector3(wide * 0.2f + i * 1.1f, high + 0.8f, middle - 1.6f), new Vector3(wide * 0.2f + i * 1.1f, high + 0.95f, middle - 1.6f), 0.24f, 0.1f, Swatch.TrimDark); }
            Pipe(b, new Vector3(-wide * 0.5f - 0.06f, 0f, front - 1.1f), new Vector3(-wide * 0.5f - 0.06f, high - 0.2f, front - 1.1f), 0.06f, 0.06f, Swatch.TrimDark, 6);

            // The sign over the door.
            float board = high + 0.02f;
            Box(b, 0f, board - 0.4f, front + 0.2f, big ? 6.4f : 4.6f, 1.35f, 0.22f, Swatch.TrimDark);
            Box(b, 0f, board - 0.32f, front + 0.24f, big ? 6.24f : 4.44f, 1.19f, 0.22f, second);
            Write(b, big ? "BEAMER MART" : "MINI MART", 0f, board + 0.28f, front + 0.36f, big ? 0.46f : 0.4f, big ? Swatch.Red : Swatch.Green);

            // Shop windows in four panes, full of offers, and an awning.
            float inner = 1.35f, outer = plan.OutX - 0.6f;
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * (inner + outer) * 0.5f, w = outer - inner;
                Window(b, x, 0.85f, front + 0.02f, w, 1.75f, Swatch.TrimDark, Swatch.GlassLit);
                for (int i = 1; i < 3; i++) Box(b, x - w * 0.5f + w * i / 3f, 0.85f, front + 0.11f, 0.07f, 1.75f, 0.06f, Swatch.TrimDark);
                Box(b, x, 0.68f, front + 0.16f, w + 0.3f, 0.08f, 0.24f, Swatch.White);
                Box(b, x - side * w * 0.33f, 1.7f, front + 0.1f, 0.78f, 0.62f, 0.05f, side < 0 ? Swatch.Red : Swatch.Yellow);
                Write(b, side < 0 ? "SALE" : "OPEN", x - side * w * 0.33f, 2.01f, front + 0.135f, 0.15f, side < 0 ? Swatch.White : Swatch.TrimDark);
                int stripes = big ? 8 : 6;
                for (int i = 0; i < stripes; i++) Tilted(b, new Vector3(x - w * 0.5f - 0.1f + (i + 0.5f) * (w + 0.2f) / stripes, 2.9f, front + 0.42f), new Vector3((w + 0.2f) / stripes, 0.07f, 0.85f), new Vector3(24f, 0f, 0f), i % 2 == 0 ? main : Swatch.White);
            }
            // Around the door: frame, step, and a lamp on both sides.
            for (int side = -1; side <= 1; side += 2)
            {
                Box(b, side * 0.98f, 0f, front + 0.04f, 0.16f, plan.DoorTall + 0.2f, 0.2f, Swatch.TrimDark);
                Box(b, side * 1.16f, 2.15f, front + 0.12f, 0.14f, 0.26f, 0.2f, Swatch.GlassLit);
            }
            Box(b, 0f, plan.DoorTall + 0.06f, front + 0.04f, 2.12f, 0.16f, 0.2f, Swatch.TrimDark);

            // Outside stand the ice box, gas bottles in their cage, newspapers and a trash can.
            float yard = front + 0.42f, far = plan.OutX - 0.75f;
            Box(b, far, 0.05f, yard, 1.3f, 1.35f, 0.7f, Swatch.White);
            Box(b, far, 0.9f, yard + 0.02f, 1.2f, 0.4f, 0.7f, Swatch.Blue);
            Write(b, "ICE", far, 1.1f, yard + 0.385f, 0.26f, Swatch.White);
            for (int side = -1; side <= 1; side += 2) Box(b, far + side * 0.31f, 0.12f, yard + 0.02f, 0.55f, 0.7f, 0.7f, Swatch.TrimLight);
            Box(b, -far, 0.05f, yard, 1.4f, 0.1f, 0.7f, Swatch.TrimDark);
            Box(b, -far, 1.4f, yard, 1.4f, 0.08f, 0.7f, Swatch.TrimDark);
            for (int i = 0; i < 3; i++) for (int k = 0; k < 2; k++) Pipe(b, new Vector3(-far - 0.44f + i * 0.44f, 0.16f + k * 0.62f, yard), new Vector3(-far - 0.44f + i * 0.44f, 0.6f + k * 0.62f, yard), 0.18f, 0.16f, k == 0 ? Swatch.White : Swatch.Orange, 8);
            for (int i = 0; i < 6; i++) Box(b, -far - 0.68f + i * 0.272f, 0.1f, yard + 0.34f, 0.03f, 1.32f, 0.03f, Swatch.Metal);
            Box(b, 1.75f, 0.05f, yard - 0.12f, 0.42f, 0.95f, 0.4f, Swatch.Yellow);
            Box(b, 1.75f, 0.55f, yard - 0.1f, 0.32f, 0.32f, 0.4f, Swatch.White);
            // The back door and a meter on the side wall.
            float left = -wide * 0.5f - 0.02f;
            Box(b, left, 0.05f, middle - 1.5f, 0.12f, 2.2f, 1.1f, Swatch.TrimDark);
            Box(b, left - 0.03f, 0.1f, middle - 1.5f, 0.12f, 2.05f, 0.92f, Swatch.Metal);
            Box(b, wide * 0.5f + 0.08f, 1.1f, middle, 0.24f, 0.7f, 0.5f, Swatch.TrimLight);
            Box(b, wide * 0.5f + 0.06f, 0f, middle, 0.08f, 1.1f, 0.08f, Swatch.Metal);

            Canopy(b, big, main, second);
            return b.Build(big ? "S_GasStation" : "S_GasSmall");
        }

        /// <summary>The roof over the pumps, and the pumps.</summary>
        private static void Canopy(ChunkBuilder b, bool big, Swatch main, Swatch second)
        {
            float z = big ? 0.75f : 1f, half = big ? 6.6f : 4.1f, deep = big ? 4f : 2.3f, y = big ? 4.55f : 3.75f, tall = big ? 0.85f : 0.7f;
            Box(b, 0f, y, z, half * 2f, tall, deep * 2f, Swatch.White);
            Box(b, 0f, y + tall * 0.3f, z, half * 2f + 0.1f, tall * 0.5f, deep * 2f + 0.1f, main);
            Box(b, 0f, y + tall * 0.12f, z, half * 2f + 0.06f, 0.1f, deep * 2f + 0.06f, second);
            Box(b, 0f, y + tall, z, half * 2f - 0.4f, 0.06f, deep * 2f - 0.4f, Swatch.Roof);
            Write(b, "GAS", 0f, y + tall * 0.55f, z + deep + 0.07f, tall * 0.42f, Swatch.White);
            // Light panels underneath.
            for (int i = 0; i < (big ? 4 : 2); i++) for (int k = -1; k <= 1; k += 2) Box(b, (i - (big ? 1.5f : 0.5f)) * 3f, y - 0.04f, z + k * deep * 0.45f, 1.5f, 0.06f, 0.55f, Swatch.GlassLit);
            for (int side = -1; side <= 1; side += 2)
            {
                if (big)
                {
                    for (int end = -1; end <= 1; end += 2) Pillar(b, new Vector3(side * 4.5f, 0f, z + end * 2.25f), y, main);
                    Island(b, new Vector3(side * 3f, 0f, z), main, true);
                }
                else Pillar(b, new Vector3(side * 1.9f, 0f, z), y, main);
            }
            if (!big) Island(b, new Vector3(0f, 0f, z), main, false);
        }

        private static void Pillar(ChunkBuilder b, Vector3 at, float high, Swatch main)
        {
            Box(b, at.x, 0f, at.z, 0.34f, high, 0.34f, Swatch.White);
            Box(b, at.x, 0f, at.z, 0.52f, 0.7f, 0.52f, Swatch.Yellow, 0.94f);
            Box(b, at.x, 0.24f, at.z, 0.55f, 0.18f, 0.55f, Swatch.Black, 0.98f);
            Box(b, at.x, 0.7f, at.z, 0.38f, 0.16f, 0.38f, main);
            Box(b, at.x, high - 0.3f, at.z, 0.5f, 0.3f, 0.5f, main);
        }

        /// <summary>A raised strip with two pumps back to back.</summary>
        private static void Island(ChunkBuilder b, Vector3 at, Swatch main, bool ends)
        {
            Box(b, at.x, 0f, at.z, 1.1f, 0.13f, 2.7f, Swatch.Concrete, 0.96f);
            for (int side = -1; side <= 1; side += 2)
            {
                Box(b, at.x, 0f, at.z + side * 1.36f, 1.12f, 0.14f, 0.14f, Swatch.Yellow, 0.96f);
                // Bollards.
                if (ends) Pipe(b, new Vector3(at.x, 0.1f, at.z + side * 1.1f), new Vector3(at.x, 0.8f, at.z + side * 1.1f), 0.08f, 0.08f, Swatch.Yellow, 7);
            }
            Box(b, at.x, 0.13f, at.z, 0.62f, 1.62f, 0.95f, main);
            Box(b, at.x, 1.75f, at.z, 0.72f, 0.3f, 1.08f, Swatch.White);
            Box(b, at.x, 1.79f, at.z, 0.74f, 0.2f, 0.98f, Swatch.Yellow);
            for (int side = -1; side <= 1; side += 2)
            {
                float x = at.x + side * 0.3f;
                Box(b, x, 0.35f, at.z, 0.06f, 0.5f, 0.8f, Swatch.TrimLight);
                Box(b, x, 0.98f, at.z, 0.07f, 0.66f, 0.8f, Swatch.TrimDark);
                Box(b, x + side * 0.012f, 1.3f, at.z, 0.07f, 0.26f, 0.62f, Swatch.GlassLit);
                for (int i = 0; i < 3; i++) Box(b, x + side * 0.014f, 1.06f, at.z - 0.24f + i * 0.24f, 0.07f, 0.13f, 0.16f, i == 0 ? Swatch.Green : i == 1 ? Swatch.White : Swatch.Yellow);
                // Hose and nozzle.
                float end = at.z + side * 0.53f, hang = x + side * 0.02f;
                Box(b, hang, 0.95f, end, 0.12f, 0.3f, 0.12f, Swatch.Black);
                Tilted(b, new Vector3(hang, 1.26f, end), new Vector3(0.07f, 0.2f, 0.07f), new Vector3(30f * side, 0f, 0f), Swatch.Metal);
                Pipe(b, new Vector3(hang, 1f, end), new Vector3(hang, 0.4f, end + side * 0.1f), 0.028f, 0.028f, Swatch.Black, 5);
                Pipe(b, new Vector3(hang, 0.4f, end + side * 0.1f), new Vector3(at.x, 0.32f, end + side * 0.02f), 0.028f, 0.028f, Swatch.Black, 5);
            }
        }

        /// <summary>A wooden crate with light laths along all twelve edges, also underneath.</summary>
        private static Mesh Crate()
        {
            ChunkBuilder b = new ChunkBuilder();
            const float size = 0.98f, tall = 0.94f, lath = 0.13f;
            Box(b, 0f, 0.03f, 0f, size - 0.08f, tall - 0.06f, size - 0.08f, Swatch.Wood);
            float edge = (size - lath) * 0.5f, inside = size - lath * 2f;
            for (int i = -1; i <= 1; i += 2)
                for (int k = -1; k <= 1; k += 2)
                {
                    Box(b, i * edge, 0f, k * edge, lath, tall, lath, Swatch.Dirt);
                    float y = k < 0 ? 0f : tall - lath;
                    Box(b, 0f, y, i * edge, inside, lath, lath, Swatch.Dirt);
                    Box(b, i * edge, y, 0f, lath, lath, inside, Swatch.Dirt);
                }
            return b.Build("P_Crate");
        }
    }
}
