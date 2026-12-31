using System.Collections.Generic;
using Beamer.Core;
using Beamer.Game;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.Rendering;

namespace Beamer.World
{
    /// <summary>
    /// Does not draw what is completely hidden behind the buildings of Beamer City. Every frame the solid part of each building is
    /// drawn into a tiny depth picture on the processor, and everything whose box lies behind it is left out.
    /// It only ever counts picture cells that a building covers entirely, so nothing that could be seen goes missing.
    /// Hidden things nearby still throw their shadows.
    /// </summary>
    [DefaultExecutionOrder(5000)] // after the camera has moved
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // statics are reset by hand
    public sealed class Occlusion : MonoBehaviour
    {
        private struct Item
        {
            public Renderer View;
            public SmashProp Prop;
            public bool Moves;
            public Bounds Box;
            public ShadowCastingMode Shadows;
            public byte State; // 0 drawn, 1 only its shadow, 2 nothing
        }

        private const int Width = 192, Height = 108;

        private static Occlusion instance;
        private readonly List<Item> items = new List<Item>();
        private GameObject city;
        private GameDirector director;
        private NativeArray<Vector3> corners, lows, highs;
        private NativeArray<float> depth;
        private NativeArray<byte> hidden;
        private byte[] results = new byte[0];
        private bool showing = true;
        private int sent; // boxes up to here are already in the arrays

        /// <summary>How many things were left out of the last picture.</summary>
        public int Hidden { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => instance = null;

        public void Initialize(GameObject home, TrafficManager traffic, GameDirector game)
        {
            instance = this;
            city = home;
            director = game;
            FindWalls();
            depth = new NativeArray<float>(Width * Height, Allocator.Persistent);
            foreach (MeshRenderer view in home.GetComponentsInChildren<MeshRenderer>(true)) Add(view);
            foreach (TrafficCar car in traffic.Cars) Add(car.GetComponent<MeshRenderer>());
            foreach (WorldStreamer world in FindObjectsByType<WorldStreamer>())
                foreach (MeshRenderer view in world.GetComponentsInChildren<MeshRenderer>(true)) if (view.name != "Water") Add(view);
        }

        /// <summary>A piece of the wide world was built. It drops out by itself when it is taken down.</summary>
        public static void Watch(GameObject piece) { if (instance != null) instance.Add(piece.GetComponent<MeshRenderer>()); }

        private void Add(Renderer view)
        {
            if (view == null) return;
            Bounds box = view.bounds;
            if (box.size.x > 400f || box.size.z > 400f) return; // roads and ground right through the city are always in view
            box.Expand(0.3f);
            items.Add(new Item { View = view, Prop = view.GetComponent<SmashProp>(), Moves = view.GetComponent<TrafficCar>() != null, Box = box });
        }

        private void OnDestroy()
        {
            if (corners.IsCreated) corners.Dispose();
            if (depth.IsCreated) depth.Dispose();
            Free();
            if (instance == this) instance = null;
        }

        private void Free()
        {
            if (!lows.IsCreated) return;
            lows.Dispose();
            highs.Dispose();
            hidden.Dispose();
        }

        // ---- every frame ----

        private void LateUpdate()
        {
            UnityEngine.Camera view = UnityEngine.Camera.main;
            // During the big explosion the buildings are flying about.
            bool use = GameSettings.SkipHidden.Value == 1 && view != null && city.activeInHierarchy && !(director.GameOver && !director.Busted);
            if (!use)
            {
                if (!showing) ShowAll();
                return;
            }
            showing = false;
            // What was taken down leaves the list now and then; until then it is skipped below.
            if (Time.frameCount % 60 == 0)
                for (int i = items.Count - 1; i >= 0; i--)
                {
                    if (items[i].View != null) continue;
                    items[i] = items[items.Count - 1];
                    items.RemoveAt(items.Count - 1);
                    sent = Mathf.Min(sent, i);
                }

            int count = items.Count;
            if (!lows.IsCreated || lows.Length < count)
            {
                Free();
                int room = count + 256;
                lows = new NativeArray<Vector3>(room, Allocator.Persistent);
                highs = new NativeArray<Vector3>(room, Allocator.Persistent);
                hidden = new NativeArray<byte>(room, Allocator.Persistent);
                results = new byte[room];
                sent = 0;
            }
            for (; sent < count; sent++)
            {
                lows[sent] = items[sent].Box.min;
                highs[sent] = items[sent].Box.max;
            }
            for (int i = 0; i < count; i++)
            {
                Item item = items[i];
                if (!item.Moves || item.View == null) continue;
                item.Box = item.View.bounds;
                item.Box.Expand(1f);
                items[i] = item;
                lows[i] = item.Box.min;
                highs[i] = item.Box.max;
            }
            Matrix4x4 lens = view.projectionMatrix;
            new Look
            {
                Eye = view.worldToCameraMatrix, ScaleX = lens.m00, ScaleY = lens.m11, ShiftX = lens.m02, ShiftY = lens.m12,
                Corners = corners, Lows = lows, Highs = highs, Count = count, Depth = depth, Hidden = hidden
            }.Run();

            hidden.CopyTo(results);
            Vector3 eye = view.transform.position;
            float reach = GameSettings.Shadows.Value == 0 ? 0f : GameSettings.ShadowDistance;
            Hidden = 0;
            for (int i = 0; i < count; i++)
            {
                byte state = 0;
                Item item = items[i];
                if (results[i] == 0 && item.State == 0 || item.View == null) continue;
                if (results[i] == 1 && (item.Prop == null || !item.Prop.Loose))
                {
                    Hidden++;
                    // The shadow of something behind a corner can still fall onto the street.
                    bool shadow = (item.State == 1 || item.View.shadowCastingMode != ShadowCastingMode.Off) && reach > 0f && item.Box.SqrDistance(eye) < Square(reach + item.Box.size.y * 2f);
                    state = shadow ? (byte)1 : (byte)2;
                }
                if (state == item.State) continue;
                Show(ref item, state);
                items[i] = item;
            }
        }

        private static float Square(float x) => x * x;

        private static void Show(ref Item item, byte state)
        {
            Renderer view = item.View;
            // Fading and the settings change shadows too. If that happened in the meantime, theirs is the right value.
            if (item.State == 1 && view.shadowCastingMode == ShadowCastingMode.ShadowsOnly) view.shadowCastingMode = item.Shadows;
            item.State = state;
            view.forceRenderingOff = state == 2;
            if (state != 1) return;
            item.Shadows = view.shadowCastingMode;
            view.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
        }

        private void ShowAll()
        {
            showing = true;
            Hidden = 0;
            for (int i = 0; i < items.Count; i++)
            {
                Item item = items[i];
                if (item.State == 0 || item.View == null) continue;
                Show(ref item, 0);
                items[i] = item;
            }
        }

        // ---- the solid part of every building ----

        private readonly List<(Vector3 At, int First, int Count)> ranges = new List<(Vector3, int, int)>();
        private Vector3[] solid;

        /// <summary>A shop that can be looked into hides nothing while it is open.</summary>
        public static void Gap(Vector3 house, bool gap)
        {
            if (instance == null || !instance.corners.IsCreated) return;
            foreach ((Vector3 at, int first, int count) in instance.ranges)
            {
                if ((at - house).sqrMagnitude > 0.01f) continue;
                for (int i = first; i < first + count; i++) instance.corners[i] = gap ? new Vector3(at.x, -500f, at.z) : instance.solid[i];
            }
        }

        private void FindWalls()
        {
            Dictionary<string, List<Bounds>> known = new Dictionary<string, List<Bounds>>();
            List<Vector3> found = new List<Vector3>();
            foreach (CityBuilder.BuildingGroup group in CityBuilder.Groups)
                foreach (CityBuilder.Building house in group.Buildings)
                {
                    if (!known.TryGetValue(house.Name, out List<Bounds> cores)) known[house.Name] = cores = Cores(MoreModels.Whole(house.Name));
                    Quaternion turn = Quaternion.Euler(0f, house.Yaw, 0f);
                    ranges.Add((house.Position, found.Count, cores.Count * 8));
                    foreach (Bounds core in cores)
                        for (int c = 0; c < 8; c++)
                            found.Add(house.Position + turn * (core.center + Vector3.Scale(core.extents, new Vector3((c & 1) == 0 ? -1f : 1f, (c & 2) == 0 ? -1f : 1f, (c & 4) == 0 ? -1f : 1f))));
                }
            solid = found.ToArray();
            corners = new NativeArray<Vector3>(solid, Allocator.Persistent);
        }

        private const int Fine = 40;

        /// <summary>
        /// Up to three boxes that are certainly full, one on top of the other for stepped towers. Looks at the roof from above, finds the biggest
        /// rectangle at every height, and then checks from all four sides that there really is a wall. Porches, awnings and pointed roofs stay outside.
        /// </summary>
        private static List<Bounds> Cores(Mesh mesh)
        {
            Vector3[] v = mesh.vertices;
            int[] t = mesh.triangles;
            Vector3 low = mesh.bounds.min, high = mesh.bounds.max;
            float[] roof = Outside(v, t, 1, 1f, low, high); // rows along x, columns along z
            List<float> heights = new List<float>();
            foreach (float h in roof)
            {
                if (h < 2.5f) continue;
                float level = Mathf.Floor(h * 2f) * 0.5f;
                if (!heights.Contains(level)) heights.Add(level);
            }
            heights.Sort();
            List<Bounds> all = new List<Bounds>();
            foreach (float level in heights)
            {
                if (!Biggest(roof, level, out int x0, out int x1, out int z0, out int z1)) continue;
                Vector3 a = new Vector3(Mathf.Lerp(low.x, high.x, x0 / (float)Fine), 0.1f, Mathf.Lerp(low.z, high.z, z0 / (float)Fine));
                Vector3 b = new Vector3(Mathf.Lerp(low.x, high.x, x1 / (float)Fine), level - 0.1f, Mathf.Lerp(low.z, high.z, z1 / (float)Fine));
                float left = -Deepest(v, t, 0, -1f, a, b), right = Deepest(v, t, 0, 1f, a, b), back = -Deepest(v, t, 2, -1f, a, b), front = Deepest(v, t, 2, 1f, a, b);
                a.x = Mathf.Max(a.x, left) + 0.05f; b.x = Mathf.Min(b.x, right) - 0.05f;
                a.z = Mathf.Max(a.z, back) + 0.05f; b.z = Mathf.Min(b.z, front) - 0.05f;
                if (b.x - a.x < 3f || b.z - a.z < 3f) continue;
                a.y = Mathf.Min(0f, low.y); // down into the ground
                Bounds box = new Bounds();
                box.SetMinMax(a, b);
                all.Add(box);
            }
            // The three that fill the most together.
            List<Bounds> best = new List<Bounds>();
            float most = 0f;
            float Area(Bounds box) => box.size.x * box.size.z;
            for (int i = 0; i < all.Count; i++)
                for (int j = i; j < all.Count; j++)
                    for (int k = j; k < all.Count; k++)
                    {
                        float full = Area(all[i]) * all[i].max.y + Area(all[j]) * (all[j].max.y - all[i].max.y) + Area(all[k]) * (all[k].max.y - all[j].max.y);
                        if (full <= most * 1.03f) continue;
                        most = full;
                        best.Clear();
                        best.Add(all[i]);
                        if (j != i) best.Add(all[j]);
                        if (k != j) best.Add(all[k]);
                    }
            for (int i = best.Count - 2; i >= 0; i--) if (Area(best[i]) < Area(best[i + 1]) * 1.02f) best.RemoveAt(i); // lies inside the next one
            return best;
        }

        /// <summary>The biggest rectangle of the roof that is nowhere lower than this.</summary>
        private static bool Biggest(float[] roof, float level, out int x0, out int x1, out int z0, out int z1)
        {
            x0 = x1 = z0 = z1 = 0;
            int best = 0;
            int[] run = new int[Fine]; // how many good cells lie in a row up to here
            for (int x = 0; x < Fine; x++)
                for (int z = 0; z < Fine; z++)
                {
                    run[z] = roof[x * Fine + z] >= level ? run[z] + 1 : 0;
                    int thin = Fine;
                    for (int back = z; back >= 0 && run[back] > 0; back--)
                    {
                        thin = Mathf.Min(thin, run[back]);
                        int area = thin * (z - back + 1);
                        if (area <= best) continue;
                        best = area;
                        x0 = x + 1 - thin; x1 = x + 1; z0 = back; z1 = z + 1;
                    }
                }
            // Heights are measured in the middle of a cell, so stay half a cell inside.
            x0++; z0++; x1--; z1--;
            return x1 > x0 && z1 > z0;
        }

        private static float Deepest(Vector3[] v, int[] t, int axis, float sign, Vector3 low, Vector3 high)
        {
            float deepest = float.MaxValue;
            foreach (float far in Outside(v, t, axis, sign, low, high)) deepest = Mathf.Min(deepest, far);
            return deepest;
        }

        /// <summary>Looks at a box of the model along one axis and returns how far out the surface is, cell by cell.</summary>
        private static float[] Outside(Vector3[] v, int[] t, int axis, float sign, Vector3 low, Vector3 high)
        {
            int a = axis == 0 ? 1 : 0, b = axis == 2 ? 1 : 2;
            float[] far = new float[Fine * Fine];
            System.Array.Fill(far, -1000f);
            float stepA = (high[a] - low[a]) / Fine, stepB = (high[b] - low[b]) / Fine;
            for (int k = 0; k < t.Length; k += 3)
            {
                Vector3 p = v[t[k]], q = v[t[k + 1]], r = v[t[k + 2]];
                float d = (q[b] - r[b]) * (p[a] - r[a]) + (r[a] - q[a]) * (p[b] - r[b]);
                if (Mathf.Abs(d) < 1e-6f) continue;
                int i0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(p[a], Mathf.Min(q[a], r[a])) - low[a]) / stepA - 0.5f)), i1 = Mathf.Min(Fine - 1, Mathf.CeilToInt((Mathf.Max(p[a], Mathf.Max(q[a], r[a])) - low[a]) / stepA));
                int j0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(p[b], Mathf.Min(q[b], r[b])) - low[b]) / stepB - 0.5f)), j1 = Mathf.Min(Fine - 1, Mathf.CeilToInt((Mathf.Max(p[b], Mathf.Max(q[b], r[b])) - low[b]) / stepB));
                for (int i = i0; i <= i1; i++)
                    for (int j = j0; j <= j1; j++)
                    {
                        float x = low[a] + (i + 0.5f) * stepA, y = low[b] + (j + 0.5f) * stepB;
                        float w1 = ((q[b] - r[b]) * (x - r[a]) + (r[a] - q[a]) * (y - r[b])) / d, w2 = ((r[b] - p[b]) * (x - r[a]) + (p[a] - r[a]) * (y - r[b])) / d, w3 = 1f - w1 - w2;
                        if (w1 < -1e-4f || w2 < -1e-4f || w3 < -1e-4f) continue;
                        far[i * Fine + j] = Mathf.Max(far[i * Fine + j], sign * (w1 * p[axis] + w2 * q[axis] + w3 * r[axis]));
                    }
            }
            return far;
        }

        // ---- the depth picture ----

        [BurstCompile]
        private struct Look : IJob
        {
            private const float Near = 0.3f;

            public Matrix4x4 Eye;
            public float ScaleX, ScaleY, ShiftX, ShiftY;
            [ReadOnly] public NativeArray<Vector3> Corners, Lows, Highs;
            public int Count;
            public NativeArray<float> Depth;
            [WriteOnly] public NativeArray<byte> Hidden;

            private Vector3 See(Vector3 p)
            {
                Vector3 q = Eye.MultiplyPoint3x4(p);
                q.z = -q.z;
                return q;
            }

            private Vector2 Cell(Vector3 p) =>
                new Vector2(((p.x * ScaleX / p.z - ShiftX) * 0.5f + 0.5f) * Width, ((p.y * ScaleY / p.z - ShiftY) * 0.5f + 0.5f) * Height);

            public void Execute()
            {
                for (int i = 0; i < Depth.Length; i++) Depth[i] = float.MaxValue;
                NativeArray<Vector3> box = new NativeArray<Vector3>(8, Allocator.Temp);
                NativeArray<Vector2> flat = new NativeArray<Vector2>(24, Allocator.Temp), hull = new NativeArray<Vector2>(50, Allocator.Temp);
                for (int i = 0; i < Corners.Length; i += 8) Wall(i, box, flat, hull);
                for (int i = 0; i < Count; i++) Hidden[i] = Covered(Lows[i], Highs[i]) ? (byte)1 : (byte)0;
            }

            private void Wall(int first, NativeArray<Vector3> box, NativeArray<Vector2> flat, NativeArray<Vector2> hull)
            {
                float far = 0f, near = float.MaxValue;
                for (int c = 0; c < 8; c++)
                {
                    box[c] = See(Corners[first + c]);
                    far = Mathf.Max(far, box[c].z);
                    near = Mathf.Min(near, box[c].z);
                }
                if (far <= Near) return;
                int count = 0;
                for (int c = 0; c < 8; c++) if (box[c].z >= Near) flat[count++] = Cell(box[c]);
                if (near < Near)
                    for (int c = 0; c < 8; c++)
                        for (int bit = 1; bit < 8; bit <<= 1)
                        {
                            int o = c | bit;
                            if (o == c || box[c].z >= Near == box[o].z >= Near) continue;
                            flat[count++] = Cell(Vector3.Lerp(box[c], box[o], (Near - box[c].z) / (box[o].z - box[c].z)));
                        }
                if (count < 3) return;

                // The outline, anticlockwise.
                for (int i = 1; i < count; i++)
                {
                    Vector2 p = flat[i];
                    int j = i - 1;
                    while (j >= 0 && (flat[j].x > p.x || flat[j].x == p.x && flat[j].y > p.y)) { flat[j + 1] = flat[j]; j--; }
                    flat[j + 1] = p;
                }
                int size = 0;
                for (int i = 0; i < count; i++)
                {
                    while (size >= 2 && Turn(hull[size - 2], hull[size - 1], flat[i]) <= 0f) size--;
                    hull[size++] = flat[i];
                }
                for (int i = count - 2, lower = size + 1; i >= 0; i--)
                {
                    while (size >= lower && Turn(hull[size - 2], hull[size - 1], flat[i]) <= 0f) size--;
                    hull[size++] = flat[i];
                }
                size--;
                if (size < 3) return;

                float bottom = float.MaxValue, top = float.MinValue;
                for (int i = 0; i < size; i++) { bottom = Mathf.Min(bottom, hull[i].y); top = Mathf.Max(top, hull[i].y); }
                int y0 = Mathf.CeilToInt(Mathf.Max(0f, bottom)), y1 = Mathf.FloorToInt(Mathf.Min(Height, top)) - 1;
                for (int y = y0; y <= y1; y++)
                {
                    // Only cells that are inside with all four corners.
                    float left = 0f, right = Width;
                    for (int i = 0; i < size && left < right; i++)
                    {
                        Vector2 p = hull[i], q = hull[i + 1 == size ? 0 : i + 1];
                        float nx = p.y - q.y, ny = q.x - p.x, rest = ny * ((ny > 0f ? y : y + 1) - p.y) - nx * p.x;
                        if (nx > 1e-5f) left = Mathf.Max(left, -rest / nx);
                        else if (nx < -1e-5f) right = Mathf.Min(right, -rest / nx);
                        else if (rest < 0f) right = -1f;
                    }
                    int x0 = Mathf.CeilToInt(left), x1 = Mathf.FloorToInt(right), row = y * Width;
                    for (int x = x0; x < x1; x++) if (Depth[row + x] > far) Depth[row + x] = far;
                }
            }

            private static float Turn(Vector2 a, Vector2 b, Vector2 c) => (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);

            private bool Covered(Vector3 low, Vector3 high)
            {
                float near = float.MaxValue, left = float.MaxValue, right = float.MinValue, bottom = float.MaxValue, top = float.MinValue;
                for (int c = 0; c < 8; c++)
                {
                    Vector3 p = See(new Vector3((c & 1) == 0 ? low.x : high.x, (c & 2) == 0 ? low.y : high.y, (c & 4) == 0 ? low.z : high.z));
                    if (p.z < Near) return false;
                    near = Mathf.Min(near, p.z);
                    Vector2 cell = Cell(p);
                    left = Mathf.Min(left, cell.x); right = Mathf.Max(right, cell.x);
                    bottom = Mathf.Min(bottom, cell.y); top = Mathf.Max(top, cell.y);
                }
                int x0 = Mathf.FloorToInt(Mathf.Max(0f, left)), x1 = Mathf.CeilToInt(Mathf.Min(Width, right)), y0 = Mathf.FloorToInt(Mathf.Max(0f, bottom)), y1 = Mathf.CeilToInt(Mathf.Min(Height, top));
                if (x0 >= x1 || y0 >= y1) return false; // out of the picture: Unity already leaves it out
                for (int y = y0; y < y1; y++)
                    for (int x = x0; x < x1; x++) if (Depth[y * Width + x] >= near) return false;
                return true;
            }
        }
    }
}
