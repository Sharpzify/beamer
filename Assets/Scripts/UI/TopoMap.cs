using Beamer.Game;
using Beamer.World;
using UnityEngine;
using UnityEngine.UIElements;

namespace Beamer.UI
{
    /// <summary>
    /// The land behind the minimap, drawn like a hiking map: height lines, shaded hills and water. It is a picture of a
    /// square around the car, a bit bigger than the map, and a new one is painted a few rows per frame before the car
    /// reaches the end of the old one. Heights are remembered, so only land that comes into view is worked out.
    /// </summary>
    public sealed class TopoMap
    {
        private const float Finest = 8f;
        private float cell = Finest;                   // metres between two measured heights: more when the map shows more
        private const int Half = 54, Cells = Half * 2, Fine = 4, Size = Cells * Fine, Store = 128; // Store is a power of two above Cells + 4
        private float wide;                            // metres across the finished picture
        private const int HeightsPerFrame = 260, RowsPerFrame = 13, Hurry = 3;
        private float step = 5f;                       // metres of height between two lines

        private struct Spot { public int X, Z; public float Height, Depth; public Color Land; }

        private static readonly Color Water = new Color(0.24f, 0.7f, 0.98f), Shore = new Color(0.13f, 0.5f, 0.82f);
        private readonly Spot[] spots = new Spot[Store * Store];
        private readonly Color32[] pixels = new Color32[Size * Size];
        private readonly float[] known = new float[(Cells + 1) * (Cells + 1)];
        private readonly GameDirector director;
        private readonly VisualElement image;
        private Vector2 centre;
        private float reach = 1f, strength = -1f;
        private readonly Texture2D picture;
        private int measuring, painting = -1, version = -1, nextVersion;
        private Vector2Int next;
        private Vector2 shown = new Vector2(99999f, 0f);

        public TopoMap(VisualElement parent, GameDirector game)
        {
            director = game;
            for (int i = 0; i < spots.Length; i++) spots[i].X = int.MinValue;
            Bend();
            picture = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            image = new VisualElement { pickingMode = PickingMode.Ignore };
            image.AddToClassList("map-land");
            image.generateVisualContent += Draw;
            parent.Insert(0, image);
        }

        /// <summary>A picture is being made, so the map should be drawn as often as possible.</summary>
        public bool Busy => painting >= 0;

        public void Dispose() => Object.Destroy(picture);

        private void Bend() { for (int i = 0; i < Fine; i++) Curve((i + 0.5f) / Fine, out curves[i], out tilts[i]); }

        /// <summary>Measures coarser or finer, so the picture is always somewhat bigger than a map of this reach.</summary>
        public void Fit(float distance)
        {
            float wanted = Finest * Mathf.Max(1f, distance / 300f);
            if (Mathf.Approximately(wanted, cell)) return;
            cell = wanted;
            step = wanted > 14f ? 10f : 5f;
            Bend();
            for (int i = 0; i < spots.Length; i++) spots[i].X = int.MinValue;
            painting = version = -1;
            hurry = true;
        }

        private bool hurry = true;

        /// <summary>True when the finished picture reaches past every edge of a map of this reach around a point.</summary>
        public bool Covers(Vector2 middle, float reach) => Mathf.Max(Mathf.Abs(middle.x - shown.x), Mathf.Abs(middle.y - shown.y)) <= wide * 0.5f - reach;

        public void Place(Vector2 middle, float distance, float visible)
        {
            if (middle == centre && distance == reach && Mathf.Approximately(visible, strength) && !fresh) return;
            centre = middle;
            reach = distance;
            strength = visible;
            fresh = false;
            image.MarkDirtyRepaint();
        }

        private const int Lines = 19;
        private static float Line(int i) // close together near the edges, where the picture fades out
        {
            if (i < 7) return i * 0.026f;
            return i > 11 ? 1f - (18 - i) * 0.026f : Mathf.Lerp(0.156f, 0.844f, (i - 6) / 6f);
        }

        private void Draw(MeshGenerationContext context)
        {
            float size = image.contentRect.width;
            if (!(size > 1f) || strength <= 0f) return;
            MeshWriteData mesh = context.Allocate(Lines * Lines, (Lines - 1) * (Lines - 1) * 6, picture);
            for (int j = 0; j < Lines; j++)
                for (int i = 0; i < Lines; i++)
                {
                    Vector2 at = new Vector2(Line(i), Line(j)) * size;
                    float u = 0.5f + (centre.x + (Line(i) * 2f - 1f) * reach - shown.x) / wide, v = 0.5f + (centre.y + (1f - Line(j) * 2f) * reach - shown.y) / wide;
                    mesh.SetNextVertex(new Vertex { position = new Vector3(at.x, at.y, Vertex.nearZ), tint = new Color(1f, 1f, 1f, strength * Ribbon.Fade(at, size)),
                        uv = new Vector2(u, v) });
                }
            for (int j = 0; j < Lines - 1; j++)
                for (int i = 0; i < Lines - 1; i++)
                {
                    int k = j * Lines + i;
                    mesh.SetNextIndex((ushort)k); mesh.SetNextIndex((ushort)(k + 1)); mesh.SetNextIndex((ushort)(k + Lines + 1));
                    mesh.SetNextIndex((ushort)k); mesh.SetNextIndex((ushort)(k + Lines + 1)); mesh.SetNextIndex((ushort)(k + Lines));
                }
        }

        /// <summary>Does a small piece of the work. Call it every time the map is drawn while the land is wanted.</summary>
        public void Work(Vector2 middle)
        {
            if (painting < 0)
            {
                if ((middle - shown).magnitude < cell * 3.25f && version == director.SeenVersion) return;
                next = new Vector2Int(Mathf.RoundToInt(middle.x / cell), Mathf.RoundToInt(middle.y / cell));
                nextVersion = director.SeenVersion;
                measuring = painting = 0;
            }
            else if ((middle - new Vector2(next.x, next.y) * cell).magnitude > cell * 20f) { painting = -1; return; } // put down somewhere else
            int added = 0;
            for (; measuring <= Cells + 2; measuring++)
            {
                if (added > HeightsPerFrame * (hurry ? Hurry : 1)) return;
                // One more row and column on every side: the smooth curves look at their neighbours.
                for (int x = -1; x <= Cells + 1; x++) if (Measure(next.x - Half + x, next.y - Half + measuring - 1)) added++;
                if (measuring <= Cells) for (int x = 0; x <= Cells; x++) known[measuring * (Cells + 1) + x] = Known((next.x - Half + x) * cell, (next.y - Half + measuring) * cell);
            }
            if (added > 0) return;
            for (int n = 0; n < RowsPerFrame * (hurry ? Hurry : 1) && painting < Size; n++) PaintRow(painting++);
            if (painting < Size) return;
            picture.SetPixels32(pixels);
            picture.Apply(false);
            shown = new Vector2(next.x, next.y) * cell;
            wide = Cells * cell;
            hurry = false;
            version = nextVersion;
            painting = -1;
            fresh = true;
        }

        private bool fresh;

        private static int Index(int x, int z) => (z & (Store - 1)) * Store + (x & (Store - 1));

        private bool Measure(int x, int z)
        {
            ref Spot spot = ref spots[Index(x, z)];
            if (spot.X == x && spot.Z == z) return false;
            float wx = x * cell, wz = z * cell, water = WorldMap.Water(wx, wz);
            spot.X = x;
            spot.Z = z;
            spot.Height = WorldMap.Height(wx, wz);
            spot.Depth = water == WorldMap.NoWater ? 4f : Mathf.Min(4f, spot.Height - water);
            WorldMap.Weights(wx, wz, out float desert, out float forest, out float snow);
            Color land = Color.Lerp(new Color(0.56f, 0.83f, 0.4f), new Color(0.32f, 0.68f, 0.38f), forest);
            land = Color.Lerp(land, new Color(0.99f, 0.77f, 0.42f), desert);
            spot.Land = Color.Lerp(land, new Color(0.7f, 0.84f, 0.97f), snow);
            return true;
        }

        /// <summary>1 where the land has been discovered, fading to 0 over the edge of the unknown.</summary>
        public float Known(float x, float z)
        {
            float u = (x - WorldMap.MinX) / GameDirector.SeenCell - 0.5f, v = (z - WorldMap.MinZ) / GameDirector.SeenCell - 0.5f;
            int i = Mathf.FloorToInt(u), k = Mathf.FloorToInt(v);
            float A(int a, int b) => director.Seen(a, b) ? 1f : 0f;
            float t = Mathf.Lerp(Mathf.Lerp(A(i, k), A(i + 1, k), u - i), Mathf.Lerp(A(i, k + 1), A(i + 1, k + 1), u - i), v - k);
            return Mathf.SmoothStep(0f, 1f, t * 1.6f - 0.3f);
        }

        // One row of the picture: heights, slopes, depth and colour already mixed in one direction.
        private readonly float[] rowHeight = new float[Cells + 3], rowSlope = new float[Cells + 3], rowDepth = new float[Cells + 3];
        private readonly Color[] rowLand = new Color[Cells + 3];

        /// <summary>
        /// Heights between the measured points follow smooth curves (cubic B-splines) instead of straight lines, so the
        /// height lines are round as well.
        /// </summary>
        private void Curve(float t, out Vector4 value, out Vector4 slope)
        {
            float s = 1f - t;
            value = new Vector4(s * s * s, 3f * t * t * t - 6f * t * t + 4f, -3f * t * t * t + 3f * t * t + 3f * t + 1f, t * t * t) / 6f;
            slope = new Vector4(-0.5f * s * s, 1.5f * t * t - 2f * t, -1.5f * t * t + t + 0.5f, 0.5f * t * t) / cell;
        }

        private void PaintRow(int row)
        {
            int j = row / Fine;
            float v = (row % Fine + 0.5f) / Fine;
            Curve(v, out Vector4 across, out Vector4 change);
            for (int c = 0; c < Cells + 3; c++)
            {
                float height = 0f, slope = 0f, depth = 0f;
                Color land = Color.clear;
                for (int k = 0; k < 4; k++)
                {
                    ref Spot spot = ref spots[Index(next.x - Half + c - 1, next.y - Half + j + k - 1)];
                    height += spot.Height * across[k];
                    slope += spot.Height * change[k];
                    depth += spot.Depth * across[k];
                    land += spot.Land * across[k];
                }
                rowHeight[c] = height; rowSlope[c] = slope; rowDepth[c] = depth; rowLand[c] = land;
            }
            for (int x = 0; x < Size; x++)
            {
                int i = x / Fine;
                float u = (x % Fine + 0.5f) / Fine;
                Vector4 along = curves[x % Fine], tilt = tilts[x % Fine];
                float height = rowHeight[i] * along.x + rowHeight[i + 1] * along.y + rowHeight[i + 2] * along.z + rowHeight[i + 3] * along.w;
                float slopeX = rowHeight[i] * tilt.x + rowHeight[i + 1] * tilt.y + rowHeight[i + 2] * tilt.z + rowHeight[i + 3] * tilt.w;
                float slopeZ = rowSlope[i] * along.x + rowSlope[i + 1] * along.y + rowSlope[i + 2] * along.z + rowSlope[i + 3] * along.w;
                float depth = rowDepth[i] * along.x + rowDepth[i + 1] * along.y + rowDepth[i + 2] * along.z + rowDepth[i + 3] * along.w;
                Color color;
                if (depth < 0f) color = Color.Lerp(Shore, Water, -depth * 2.2f);
                else
                {
                    // Light from the top left, and higher ground a little paler.
                    float light = Mathf.Clamp(0.96f + (slopeX - slopeZ) * 0.55f + height * 0.0022f, 0.62f, 1.24f), slope = Mathf.Sqrt(slopeX * slopeX + slopeZ * slopeZ);
                    color = Color.Lerp(rowLand[i + 1], rowLand[i + 2], u) * light;
                    if (slope > 0.02f && Mathf.Abs(height) > 1f)
                    {
                        float line = height / step, nearest = Mathf.Round(line), away = Mathf.Abs(line - nearest) * step / slope * (Finest / cell);
                        bool thick = Mathf.RoundToInt(nearest) % 5 == 0;
                        // On cliffs the thin lines would run together, so only every fifth is left there. On nearly flat land they fade away.
                        float ink = thick ? Mathf.Clamp01(1.6f - away / 2.4f) * 0.42f : Mathf.Clamp01(1.4f - away / 1.9f) * 0.24f * Mathf.Clamp01(2.2f - slope * 2f);
                        ink *= Mathf.Clamp01(slope * 25f - 0.5f);
                        color = Color.Lerp(color, new Color(color.r * 0.42f, color.g * 0.36f, color.b * 0.32f), ink);
                    }
                }
                int at = j * (Cells + 1) + i;
                float seen = Mathf.Lerp(Mathf.Lerp(known[at], known[at + 1], u), Mathf.Lerp(known[at + Cells + 1], known[at + Cells + 2], u), v);
                if (seen < 1f)
                {
                    float grey = 0.07f + (color.r * 0.3f + color.g * 0.59f + color.b * 0.11f) * 0.2f;
                    color = Color.Lerp(new Color(grey, grey * 1.02f, grey * 1.08f), color, seen);
                }
                pixels[row * Size + x] = new Color(color.r, color.g, color.b, 1f);
            }
        }

        private readonly Vector4[] curves = new Vector4[Fine], tilts = new Vector4[Fine];
    }
}
