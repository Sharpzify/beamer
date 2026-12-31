using System.Collections.Generic;
using UnityEngine;

namespace Beamer.World
{
    public enum Biome { Home, Desert, Forest, Snow }

    /// <summary>A highway or a street of one of the far cities. Points carry their own height.</summary>
    public sealed class WildRoad
    {
        public string Name;
        public bool Highway;
        /// <summary>A narrow track that leaves a highway and ends at a lonely house. Nobody drives there but the player.</summary>
        public bool Dirt;
        public Biome Biome;
        public float Half;
        /// <summary>Index into WorldMap.Nodes, or -1 for the edge of Beamer City.</summary>
        public int From, To;
        public readonly List<Vector3> Points = new List<Vector3>();
        /// <summary>True where the road runs over a canyon or river instead of on the ground.</summary>
        public readonly List<bool> Bridge = new List<bool>();
        public float Length;

        public Vector3 Along(int i)
        {
            Vector3 way = Points[Mathf.Min(i + 1, Points.Count - 1)] - Points[Mathf.Max(i - 1, 0)];
            way.y = 0f;
            return way.normalized;
        }

        public Vector3 Right(int i) => Vector3.Cross(Vector3.up, Along(i));

        /// <summary>The spot this many metres down the road.</summary>
        public Vector3 At(float distance, out Vector3 along)
        {
            for (int i = 0; i + 1 < Points.Count; i++)
            {
                float step = (Points[i + 1] - Points[i]).magnitude;
                if (distance <= step || i + 2 == Points.Count)
                {
                    along = Along(i);
                    return Vector3.Lerp(Points[i], Points[i + 1], distance / step);
                }
                distance -= step;
            }
            along = Vector3.forward;
            return Points[0];
        }
    }

    public sealed class Town
    {
        public string Id, Name, Line;
        public Biome Biome;
        public Vector3 Centre;
        public float Radius, Level;
        /// <summary>What opens it: the explorer level the player sees, and points.</summary>
        public int NeedLevel, Price;
        /// <summary>Radius of the wall while it is locked. The lonely homes nearby stay outside.</summary>
        public float Wall;
    }

    public enum PlaceKind { City, Landmark, Treasure, SpeedTrap }

    /// <summary>Something to find out there.</summary>
    public sealed class Place
    {
        public string Id, Name, Line, Model;
        public PlaceKind Kind;
        public Biome Biome;
        public Vector3 Position;
        public float Yaw, Reach, Clear;
        /// <summary>Not marked on any map until it was found.</summary>
        public bool Quiet;
    }

    public sealed class WildHouse { public string Model; public Vector3 Position; public float Yaw; public int Variant; }
    public struct WildSign { public string Model; public Vector3 Position; public float Yaw; }

    /// <summary>
    /// The plan of the whole world: how high the ground is anywhere, which biome it belongs to, and where the highways,
    /// far cities and hidden places are. Nothing is built here; WorldStreamer builds the part around the car.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // planned again with every new session
    public static partial class WorldMap
    {
        public const float MinX = -2160f, MaxX = 2160f, MinZ = -960f, MaxZ = 2160f;
        /// <summary>Inside this square lies Beamer City, which has its own flat ground.</summary>
        public const float HomeHalf = 336f;
        public const float Cell = 12f;
        private const float RiverBed = -4.4f, River = -3.6f;
        public const float NoWater = -999f;
        /// <summary>Both lanes of one direction of a highway, from the middle of the road: what a speed trap measures.</summary>
        public const float TrapInner = 0.45f, TrapOuter = 8f;

        public static readonly List<Vector3> Nodes = new List<Vector3>();
        public static readonly List<WildRoad> Roads = new List<WildRoad>();
        public static readonly List<Town> Towns = new List<Town>();
        public static readonly List<Place> Places = new List<Place>();
        public static readonly List<WildHouse> Houses = new List<WildHouse>();
        public static readonly List<WildSign> Signs = new List<WildSign>();
        /// <summary>The doors of the sheriff, the rangers and the snow patrol.</summary>
        public static readonly List<Vector3> Offices = new List<Vector3>();
        public static readonly List<Vector3> Pumps = new List<Vector3>();
        /// <summary>Which way a station looks: towards its street. The one in the snow has it on the other side.</summary>
        public static float PumpYaw(Vector3 pump) => pump.x < -900f ? 180f : 0f;

        private struct Sample { public float X, Y, Z, Half; public WildRoad Road; public bool Bridge; }
        private static readonly List<Sample> samples = new List<Sample>();
        private static readonly Dictionary<int, List<int>> buckets = new Dictionary<int, List<int>>();
        private const float Bucket = 48f;

        // ---- noise and shape helpers ----

        private static float S(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }
        private static float N(float x, float z, float size, float seed) => Mathf.PerlinNoise((x + 5000f) / size + seed, (z + 5000f) / size + seed * 1.7f);
        public static float FromHome(float x, float z) => Mathf.Max(Mathf.Abs(x), Mathf.Abs(z));

        /// <summary>How much of each biome there is at a spot. What is left over is the green country around Beamer City.</summary>
        public static void Weights(float x, float z, out float desert, out float forest, out float snow)
        {
            float wobble = (N(x, z, 190f, 3f) - 0.5f) * 170f;
            desert = S((x - 380f - wobble) / 300f) * S(0.5f + (x - Mathf.Max(z, 0f) + wobble) / 420f);
            snow = S((-x - 380f - wobble) / 300f) * S(0.5f + (-x - Mathf.Max(z, 0f) + wobble) / 420f);
            forest = S((z - 380f - wobble) / 300f) * (1f - desert) * (1f - snow);
        }

        public static Biome BiomeAt(Vector3 p)
        {
            if (FromHome(p.x, p.z) < HomeHalf + 60f) return Biome.Home;
            Weights(p.x, p.z, out float d, out float f, out float s);
            return d > 0.5f ? Biome.Desert : s > 0.5f ? Biome.Snow : f > 0.5f ? Biome.Forest : Biome.Home;
        }

        private static float CanyonAt(float x, float z) => 862f + 42f * Mathf.Sin(z / 145f) + 14f * Mathf.Sin(z / 52f);
        private static float RiverAt(float x, float z) => 830f + 36f * Mathf.Sin(x / 125f) + 10f * Mathf.Sin(x / 47f);
        /// <summary>A second river, through the green hills south of Beamer City.</summary>
        private static float SouthRiverAt(float x) => -545f + 26f * Mathf.Sin(x / 110f) + 8f * Mathf.Sin(x / 43f);
        private const float CanyonWater = -25.2f;

        /// <summary>The land before roads were cut into it.</summary>
        private static float Land(float x, float z, bool water)
        {
            float d = FromHome(x, z);
            if (d <= HomeHalf) return 0f;
            Weights(x, z, out float desert, out float forest, out float snow);
            float home = Mathf.Clamp01(1f - desert - forest - snow), open = S((d - HomeHalf) / 150f);

            float mesaNoise = N(x, z, 210f, 11f);
            float dunes = 9f * N(x, z, 120f, 5f) + 2.2f * N(x, z, 38f, 6f) + 26f * S((mesaNoise - 0.6f) / 0.045f) + 20f * S((mesaNoise - 0.72f) / 0.035f);
            float woods = 30f * N(x, z, 185f, 21f) + 8f * N(x, z, 62f, 22f);
            float ridge = 1f - Mathf.Abs(2f * N(x, z, 205f, 31f) - 1f);
            float climb = 60f * S((-x - 430f) / 760f);
            float peaks = 58f * ridge * ridge * ridge + 6f * N(x, z, 55f, 32f);
            float hills = 12f * N(x, z, 150f, 41f);

            float level = climb * snow, rough = hills * home + dunes * desert + woods * forest + peaks * snow;
            // A ring of hills hides the edge of the city's flat land.
            rough += S((d - HomeHalf) / 95f) * (1f - S((d - 470f) / 120f)) * (10f + 40f * N(x, z, 88f, 43f));
            float height = open * (level + rough);

            foreach (Town town in Towns)
            {
                float away = new Vector2(x - town.Centre.x, z - town.Centre.z).magnitude, inside = 1f - S((away - town.Radius) / 150f);
                if (inside <= 0f) continue;
                float slope = town.Biome == Biome.Snow ? Mathf.Clamp((z - town.Centre.z) * 0.13f, -20f, 28f) : 0f;
                float bumps = town.Biome == Biome.Snow ? 0.05f : 0.14f;
                height = Mathf.Lerp(height, town.Level + slope + rough * bumps, inside);
            }

            // The end of the world is a mountain range.
            float edge = Mathf.Max(Mathf.Max(x - (MaxX - 300f), MinX + 300f - x), Mathf.Max(z - (MaxZ - 300f), MinZ + 300f - z)) / 300f;
            if (edge > 0f) height += S(edge) * (90f + 50f * N(x, z, 80f, 51f));
            if (!water) return height;

            float canyon = 1f - S((Mathf.Abs(x - CanyonAt(x, z)) - 15f) / 24f);
            if (canyon > 0f && desert > 0.2f) height = Mathf.Lerp(height, -26f, canyon * S((desert - 0.2f) / 0.4f));
            float river = 1f - S((Mathf.Abs(z - RiverAt(x, z)) - 9f) / 26f);
            if (river > 0f && forest > 0.15f) height = Mathf.Lerp(height, RiverBed, river * S((forest - 0.15f) / 0.3f));
            float south = z > -440f ? 0f : 1f - S((Mathf.Abs(z - SouthRiverAt(x)) - 9f) / 42f);
            if (south > 0f && home > 0.25f) height = Mathf.Lerp(height, RiverBed, south * S((home - 0.25f) / 0.3f));
            float lake = LakeMask(x, z);
            if (lake > 0f) height = Mathf.Lerp(height, lakeLevel - 1.15f, lake);
            return height;
        }

        private static Vector3 lakeCentre, iceCentre;
        private static float lakeLevel, iceLevel;
        private const float LakeRadius = 74f, IceRadius = 82f;
        private static float LakeMask(float x, float z)
        {
            float away = new Vector2(x - lakeCentre.x, z - lakeCentre.z).magnitude * (0.93f + 0.14f * N(x, z, 40f, 61f));
            return 1f - S((away - LakeRadius) / 16f);
        }
        public static bool OnIce(float x, float z) => new Vector2(x - iceCentre.x, z - iceCentre.z).sqrMagnitude < IceRadius * IceRadius;

        /// <summary>The level of the water at a spot, or NoWater.</summary>
        public static float Water(float x, float z)
        {
            if (new Vector2(x - lakeCentre.x, z - lakeCentre.z).sqrMagnitude < (LakeRadius + 22f) * (LakeRadius + 22f)) return lakeLevel - 0.45f;
            if (z > 740f && z < 920f && Mathf.Abs(z - RiverAt(x, z)) < 40f)
            {
                Weights(x, z, out _, out float forest, out _);
                if (forest > 0.3f) return River;
            }
            if (z < -440f && Mathf.Abs(z - SouthRiverAt(x)) < 46f)
            {
                Weights(x, z, out float d, out _, out float s);
                if (d + s < 0.6f) return River;
            }
            if (x > 760f && x < 970f && Mathf.Abs(x - CanyonAt(x, z)) < 34f)
            {
                Weights(x, z, out float dry, out _, out _);
                if (dry > 0.55f) return CanyonWater;
            }
            return NoWater;
        }

        /// <summary>Which way the water runs, in metres per second.</summary>
        public static Vector2 Flow(float x, float z) =>
            x > 760f && x < 970f && Mathf.Abs(x - CanyonAt(x, z)) < 34f ? new Vector2(0f, 1.1f)
            : z > 740f && Mathf.Abs(z - RiverAt(x, z)) < 40f || z < -440f && Mathf.Abs(z - SouthRiverAt(x)) < 46f ? new Vector2(1.2f, 0f) : new Vector2(0.12f, 0.08f);

        /// <summary>Height of the ground, with the roads cut into it.</summary>
        public static float Height(float x, float z)
        {
            float d = FromHome(x, z);
            if (d <= HomeHalf) return 0f;
            float height = OnIceEdge(x, z, Land(x, z, true));
            const float blend = 48f;
            float nearest = float.MaxValue, sum = 0f, total = 0f, deck = float.MaxValue, lowest = float.MaxValue;
            int bx = Mathf.FloorToInt(x / Bucket), bz = Mathf.FloorToInt(z / Bucket);
            for (int i = -2; i <= 2; i++)
                for (int j = -2; j <= 2; j++)
                {
                    if (!buckets.TryGetValue(Key(bx + i, bz + j), out List<int> bucket)) continue;
                    foreach (int index in bucket)
                    {
                        Sample s = samples[index];
                        float dx = s.X - x, dz = s.Z - z, square = dx * dx + dz * dz;
                        if (square < 19f * 19f && s.Y < lowest) lowest = s.Y;
                        if (s.Bridge) { if (square < 20f * 20f && s.Y < deck) deck = s.Y; continue; } // the ground stays where it is under a bridge
                        if (square > 92f * 92f) continue;
                        float gap = Mathf.Sqrt(square) - s.Half;
                        if (gap < nearest) nearest = gap;
                        float weight = 1f / (square + 9f);
                        weight *= weight * weight;
                        sum += weight * s.Y;
                        total += weight;
                    }
                }
            if (deck < float.MaxValue) height = Mathf.Min(height, deck - 2f); // as long as it stays below it
            if (total <= 0f || nearest > 17f + blend) return OnPad(x, z, height, nearest);
            float under = Mathf.Lerp(1f, 0.55f, Mathf.Clamp01((nearest + 1f) / 5f)) * S((d - HomeHalf) / 10f); // the road lies on top, except right where it meets the city's ground
            float level = sum / total;
            if (d < HomeHalf + 14f && lowest < level) level = lowest; // no lip in front of the first climb
            height = Mathf.Lerp(level - under, height, S((nearest - 17f) / blend));
            return deck < float.MaxValue ? Mathf.Min(height, deck - 1.4f) : OnPad(x, z, height, nearest);
        }

        /// <summary>Level ground for shops with a floor, so that no hill comes up through it. The third value is the height.</summary>
        private static readonly List<Vector3> pads = new List<Vector3>();

        private static float OnPad(float x, float z, float height, float road)
        {
            foreach (Vector3 pad in pads)
            {
                float away = new Vector2(x - pad.x, z - pad.z).magnitude;
                if (away < 30f) height = Mathf.Lerp(height, pad.y, (1f - S((away - 18f) / 12f)) * S(road / 5f));
            }
            return height;
        }

        /// <summary>Height of the ground as it is built: flat triangles between the points of the grid, the same way as in WorldStreamer.</summary>
        public static float Built(float x, float z)
        {
            int i = Mathf.FloorToInt(x / Cell), j = Mathf.FloorToInt(z / Cell);
            float u = x / Cell - i, v = z / Cell - j;
            float a = Height(i * Cell, j * Cell), b = Height(i * Cell, (j + 1) * Cell), c = Height((i + 1) * Cell, (j + 1) * Cell), d = Height((i + 1) * Cell, j * Cell);
            if (((i + j) & 1) == 0) return v > u ? a + v * (b - a) + u * (c - b) : a + u * (d - a) + v * (c - d);
            return u + v < 1f ? a + u * (d - a) + v * (b - a) : c + (1f - u) * (b - c) + (1f - v) * (d - c);
        }

        private static float OnIceEdge(float x, float z, float height)
        {
            float away = new Vector2(x - iceCentre.x, z - iceCentre.z).magnitude;
            return away > IceRadius + 50f ? height : Mathf.Lerp(iceLevel, height, S((away - IceRadius) / 50f));
        }

        private static int Key(int x, int z) => (x + 512) * 1024 + z + 512;

        /// <summary>Metres to the edge of the nearest road, or a large number.</summary>
        public static float RoadGap(float x, float z, WildRoad except = null)
        {
            float nearest = 999f;
            int bx = Mathf.FloorToInt(x / Bucket), bz = Mathf.FloorToInt(z / Bucket);
            for (int i = -1; i <= 1; i++)
                for (int j = -1; j <= 1; j++)
                    if (buckets.TryGetValue(Key(bx + i, bz + j), out List<int> bucket))
                        foreach (int index in bucket)
                        {
                            Sample s = samples[index];
                            if (s.Road == except) continue;
                            nearest = Mathf.Min(nearest, Mathf.Sqrt((s.X - x) * (s.X - x) + (s.Z - z) * (s.Z - z)) - s.Half);
                        }
            return nearest;
        }

        /// <summary>Height of the road surface if there is one here, otherwise of the ground.</summary>
        public static float Surface(float x, float z)
        {
            float best = float.MaxValue, y = 0f;
            foreach (WildRoad road in Roads)
                foreach (Vector3 p in road.Points)
                {
                    float square = (p.x - x) * (p.x - x) + (p.z - z) * (p.z - z);
                    if (square < best) { best = square; y = p.y; }
                }
            return best < 11f * 11f ? y : Built(x, z);
        }

        /// <summary>Colour of the ground for one triangle. The biomes mix like spilled paint where they meet.</summary>
        public static Swatch Ground(float x, float z, float height, float steep)
        {
            Weights(x, z, out float desert, out float forest, out float snow);
            float dice = Hash(x, z), pick = Hash(z + 31f, x), blend = 0.5f + (dice - 0.5f) * 0.55f;
            if (desert > blend)
                return steep > 0.75f || height < -4f && steep > 0.4f ? (int)(height / 5.5f + 100f) % 2 == 0 ? Swatch.RedRock : Swatch.RedRockDark : pick < 0.72f ? Swatch.Sand : Swatch.SandDark;
            if (snow > blend)
            {
                if (OnIce(x, z)) return pick < 0.85f ? Swatch.Ice : Swatch.SnowShade;
                return steep > 0.95f ? pick < 0.5f ? Swatch.Rock : Swatch.RockDark : pick < 0.7f ? Swatch.Snow : Swatch.SnowShade;
            }
            if (forest > blend)
            {
                float water = Water(x, z);
                if (water != NoWater && height < water + 0.7f) return Swatch.Dirt;
                return steep > 1.05f ? Swatch.Rock : pick < 0.62f ? Swatch.Moss : Swatch.MossDark;
            }
            float stream = Water(x, z);
            if (stream != NoWater && height < stream + 0.7f) return Swatch.Dirt;
            return steep > 1.1f ? Swatch.Rock : pick < 0.6f ? Swatch.Grass : pick < 0.85f ? Swatch.Leaf2 : Swatch.Leaf;
        }

        /// <summary>Asphalt takes on a little of the land it runs through: dusty, mossy or frosty.</summary>
        public static Swatch Road(Vector3 p)
        {
            if (FromHome(p.x, p.z) < HomeHalf) return Swatch.Asphalt;
            Weights(p.x, p.z, out float desert, out float forest, out float snow);
            if (desert > 0.35f) return desert > 0.75f ? Swatch.AsphaltDesert : Swatch.AsphaltDesertHalf;
            if (snow > 0.35f) return snow > 0.75f ? Swatch.AsphaltSnow : Swatch.AsphaltSnowHalf;
            return forest > 0.75f ? Swatch.AsphaltForest : forest > 0.35f ? Swatch.AsphaltForestHalf : Swatch.Asphalt;
        }

        /// <summary>A repeatable random number from 0 to 1 for a spot.</summary>
        public static float Hash(float x, float z)
        {
            float v = Mathf.Sin(x * 12.9898f + z * 78.233f) * 43758.547f;
            return v - Mathf.Floor(v);
        }

        // ---- planning ----

        public static void Plan()
        {
            Nodes.Clear(); Roads.Clear(); Towns.Clear(); Places.Clear(); Houses.Clear(); Signs.Clear(); Pumps.Clear(); Offices.Clear(); pads.Clear();
            samples.Clear(); buckets.Clear();
            Towns.Add(new Town { Id = "mesa", Name = "DUSTY MESA", Line = "Hot roads, cold drinks", Biome = Biome.Desert, Centre = new Vector3(1420f, 0f, -120f), Radius = 270f, Level = 7f, Wall = 270f, NeedLevel = 2, Price = 6000 });
            Towns.Add(new Town { Id = "bay", Name = "EVERGREEN BAY", Line = "Breathe in. Floor it.", Biome = Biome.Forest, Centre = new Vector3(-150f, 0f, 1450f), Radius = 285f, Level = 10f, Wall = 274f, NeedLevel = 4, Price = 16000 });
            Towns.Add(new Town { Id = "peak", Name = "FROSTPEAK", Line = "Brake early. Pray often.", Biome = Biome.Snow, Centre = new Vector3(-1340f, 0f, -110f), Radius = 230f, Level = 62f, Wall = 196f, NeedLevel = 6, Price = 30000 });
            lakeCentre = Towns[1].Centre;
            lakeLevel = Towns[1].Level;
            iceCentre = new Vector3(-1560f, 0f, 210f);
            iceLevel = 76f;

            PlanMesa();
            PlanBay();
            PlanPeak();
            PlanLinks();
            PlanTracks();
            foreach (Town town in Towns) Build(town);
            PlanPlaces();
            Furnish();
            PlanHomes();
        }

        /// <summary>The number on the shield of a highway, or 0.</summary>
        public static int Number(string road)
        {
            switch (road)
            {
                case "Mesa Highway": return 55;
                case "Sunrise Highway": return 10;
                case "Timberline Highway": return 21;
                case "Evergreen Highway": return 12;
                case "Avalanche Highway": return 88;
                case "Frostpeak Pass": return 90;
                case "Sundown Highway": return 66;
                case "South Gate": return 7;
                default: return 0;
            }
        }

        private static int Node(float x, float z)
        {
            Nodes.Add(new Vector3(x, Land(x, z, false) + 0.3f, z));
            return Nodes.Count - 1;
        }

        private static void PlanMesa()
        {
            // A loose grid of wide streets, with a loop that runs out past the mesas.
            int[,] n = new int[5, 3];
            for (int i = 0; i < 5; i++)
                for (int j = 0; j < 3; j++)
                {
                    n[i, j] = Node(1230f + i * 95f, -245f + j * 95f);
                    // The hills stay outside: a crossing up on a hump makes a wall next to every shop beside it.
                    Vector3 level = Nodes[n[i, j]];
                    level.y = Mathf.Lerp(8.8f, level.y, 0.3f);
                    Nodes[n[i, j]] = level;
                }
            Highway("Mesa Highway", Biome.Desert, new Vector2(224f, -216f), n[0, 1], new Vector2(336f, -216f), new Vector2(430f, -208f), new Vector2(530f, -150f),
                new Vector2(640f, -70f), new Vector2(745f, -95f), new Vector2(805f, -122f), new Vector2(925f, -122f), new Vector2(985f, -95f), new Vector2(1070f, -45f), new Vector2(1155f, -110f));
            string[] ns = { "First St", "Cactus St", "Mesa St", "Coyote St", "Last St" }, ew = { "Rattler Ave", "Main Strip", "Sunrise Ave" };
            for (int i = 0; i < 5; i++)
                for (int j = 0; j < 3; j++)
                {
                    if (i < 4) Street(ew[j], Biome.Desert, n[i, j], n[i + 1, j]);
                    if (j < 2 && !(i == 3 && j == 0)) Street(ns[i], Biome.Desert, n[i, j], n[i, j + 1]);
                }
            mesaSouth = n[0, 0];
            int far = Node(1560f, 95f), back = Node(1330f, 75f);
            Street("Coyote Loop", Biome.Desert, n[4, 2], far, new Vector2(1640f, 20f));
            Street("Coyote Loop", Biome.Desert, far, back, new Vector2(1500f, 150f), new Vector2(1410f, 130f));
            Street("Coyote Loop", Biome.Desert, back, n[1, 2]);
            mesaNorth = back;
        }

        private static void PlanBay()
        {
            // A ring around the lake, spokes into the woods and an outer road joining them.
            Vector3 c = Towns[1].Centre;
            int[] ring = new int[8];
            Vector2 On(float angle, float radius) => new Vector2(c.x + Mathf.Cos(angle * Mathf.Deg2Rad) * radius, c.z + Mathf.Sin(angle * Mathf.Deg2Rad) * radius);
            for (int i = 0; i < 8; i++) { Vector2 p = On(i * 45f, 128f); ring[i] = Node(p.x, p.y); }
            Highway("Evergreen Highway", Biome.Forest, new Vector2(-216f, 224f), ring[6], new Vector2(-216f, 336f), new Vector2(-206f, 430f), new Vector2(-135f, 530f), new Vector2(-85f, 640f),
                new Vector2(-140f, 730f), new Vector2(-155f, 780f), new Vector2(-155f, 885f), new Vector2(-110f, 965f), new Vector2(-45f, 1050f), new Vector2(-70f, 1160f), new Vector2(-138f, 1240f));
            for (int i = 0; i < 8; i++) Street("Lakefront Rd", Biome.Forest, ring[i], ring[(i + 1) % 8], On(i * 45f + 15f, 128f), On(i * 45f + 30f, 128f));
            int[] outer = new int[5];
            for (int i = 0; i < 5; i++)
            {
                Vector2 p = On(i * 45f, 236f + (i % 2) * 26f);
                outer[i] = Node(p.x, p.y);
                Street(new[] { "Fern Way", "Cedar Way", "Moose Way", "Birch Way", "Trout Way" }[i], Biome.Forest, ring[i], outer[i]);
                if (i > 0) Street("Timber Trail", Biome.Forest, outer[i - 1], outer[i], On(i * 45f - 30f, 262f), On(i * 45f - 15f, 246f));
            }
            bayEast = outer[0];
            bayWest = outer[4];
        }

        private static void PlanPeak()
        {
            // Terraces up the mountain: one steep street through the middle and switchbacks at the ends.
            int[,] n = new int[3, 4];
            for (int i = 0; i < 3; i++)
                for (int j = 0; j < 4; j++) n[i, j] = Node(-1200f - i * 140f, -225f + j * 78f);
            Highway("Frostpeak Pass", Biome.Snow, new Vector2(-224f, -216f), n[0, 1], new Vector2(-336f, -216f), new Vector2(-430f, -222f), new Vector2(-520f, -290f), new Vector2(-630f, -305f),
                new Vector2(-705f, -220f), new Vector2(-790f, -130f), new Vector2(-890f, -170f), new Vector2(-980f, -255f), new Vector2(-1080f, -225f), new Vector2(-1140f, -160f));
            string[] rows = { "Lower Row", "Icicle Row", "Chalet Row", "Summit Row" };
            for (int j = 0; j < 4; j++)
                for (int i = 0; i < 2; i++) Street(rows[j], Biome.Snow, n[i, j], n[i + 1, j]);
            for (int j = 0; j < 3; j++)
            {
                Street("Ski Street", Biome.Snow, n[1, j], n[1, j + 1]);
                if (j % 2 == 0) Street("Switchback", Biome.Snow, n[2, j], n[2, j + 1], new Vector2(-1510f, -225f + j * 78f + 39f));
                else Street("Switchback", Biome.Snow, n[0, j], n[0, j + 1], new Vector2(-1170f, -225f + j * 78f + 39f));
            }
            peakNorth = n[0, 3];
            peakSouth = n[1, 0];
            int pond = Node(-1500f, 120f);
            Street("Glacier Rd", Biome.Snow, n[2, 3], pond, new Vector2(-1508f, 55f));
        }

        private static int mesaNorth, mesaSouth, bayEast, bayWest, peakNorth, peakSouth;
        private static readonly List<WildRoad> links = new List<WildRoad>();

        /// <summary>Long roads from far city to far city, so nobody has to come back through Beamer City. They cross the canyon and both rivers.</summary>
        private static void PlanLinks()
        {
            links.Clear();
            int first = Roads.Count;
            void Link(string name, Biome biome, int from, int to, params Vector2[] through) =>
                Add(new WildRoad { Name = name, Highway = true, Biome = biome, Half = 8f, From = from, To = to }, Nodes[from], Nodes[to], through);
            Link("Timberline Highway", Biome.Desert, mesaNorth, bayEast, new Vector2(1328f, 180f), new Vector2(1270f, 330f), new Vector2(1130f, 450f), new Vector2(980f, 530f), new Vector2(900f, 560f),
                new Vector2(745f, 585f), new Vector2(640f, 650f), new Vector2(555f, 730f), new Vector2(520f, 800f), new Vector2(500f, 875f), new Vector2(450f, 975f), new Vector2(380f, 1090f),
                new Vector2(290f, 1210f), new Vector2(200f, 1330f), new Vector2(140f, 1405f));
            Link("Avalanche Highway", Biome.Snow, peakNorth, bayWest, new Vector2(-1130f, 60f), new Vector2(-1085f, 160f), new Vector2(-1055f, 290f), new Vector2(-980f, 420f), new Vector2(-860f, 525f),
                new Vector2(-760f, 620f), new Vector2(-690f, 725f), new Vector2(-660f, 800f), new Vector2(-645f, 900f), new Vector2(-600f, 1000f), new Vector2(-560f, 1110f), new Vector2(-500f, 1230f),
                new Vector2(-450f, 1340f), new Vector2(-415f, 1405f));
            int south = Node(150f, -470f);
            Nodes[south] = new Vector3(150f, 7f, -470f); // low enough for a gentle climb from the city
            Highway("South Gate", Biome.Home, new Vector2(144f, -224f), south, new Vector2(144f, -336f), new Vector2(146f, -400f));
            Link("Sundown Highway", Biome.Snow, peakSouth, south, new Vector2(-1335f, -310f), new Vector2(-1270f, -430f), new Vector2(-1130f, -510f), new Vector2(-960f, -560f), new Vector2(-800f, -600f),
                new Vector2(-690f, -622f), new Vector2(-540f, -628f), new Vector2(-380f, -632f), new Vector2(-265f, -640f), new Vector2(-200f, -605f), new Vector2(-180f, -545f), new Vector2(-150f, -495f), new Vector2(-40f, -470f));
            Link("Sunrise Highway", Biome.Desert, south, mesaSouth, new Vector2(290f, -472f), new Vector2(390f, -480f), new Vector2(442f, -520f), new Vector2(470f, -580f), new Vector2(525f, -632f), new Vector2(620f, -640f),
                new Vector2(730f, -610f), new Vector2(825f, -592f), new Vector2(995f, -588f), new Vector2(1110f, -545f), new Vector2(1190f, -440f), new Vector2(1226f, -335f));
            for (int i = first; i < Roads.Count; i++) if (Roads[i].From >= 0) links.Add(Roads[i]);
        }

        private static void Highway(string name, Biome biome, Vector2 start, int to, params Vector2[] through) =>
            Add(new WildRoad { Name = name, Highway = true, Biome = biome, Half = 8f, From = -1, To = to }, new Vector3(start.x, 0.03f, start.y), Nodes[to], through);

        private static void Street(string name, Biome biome, int from, int to, params Vector2[] through) =>
            Add(new WildRoad { Name = name, Biome = biome, Half = 7f, From = from, To = to }, Nodes[from], Nodes[to], through);

        private static void Add(WildRoad road, Vector3 from, Vector3 to, Vector2[] through)
        {
            List<Vector2> corners = new List<Vector2> { new Vector2(from.x, from.z) };
            corners.AddRange(through);
            corners.Add(new Vector2(to.x, to.z));
            List<Vector3> p = road.Points;
            for (int i = 0; i < corners.Count - 1; i++)
            {
                Vector2 a = corners[Mathf.Max(i - 1, 0)], b = corners[i], c = corners[i + 1], d = corners[Mathf.Min(i + 2, corners.Count - 1)];
                int steps = Mathf.Max(2, Mathf.RoundToInt((c - b).magnitude / 6f));
                for (int s = 0; s < steps; s++)
                {
                    float t = s / (float)steps;
                    Vector2 q = 0.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * (t * t) + (3f * b - a - 3f * c + d) * (t * t * t));
                    p.Add(new Vector3(q.x, 0f, q.y));
                }
            }
            p.Add(to);

            // Follow the land, then smooth it a few times. Both ends stay level, so junctions are flat.
            int count = p.Count, flat = road.Highway ? 3 : 2, reach = road.Highway ? 11 : 4;
            float[] y = new float[count], next = new float[count];
            for (int i = 0; i < count; i++) y[i] = FromHome(p[i].x, p[i].z) <= HomeHalf ? 0.03f : Land(p[i].x, p[i].z, false) + 0.3f;
            // The streets of the desert town hardly follow the hills, or they stand high above the shops next to them.
            bool grid = road.Biome == Biome.Desert && !road.Highway && !road.Dirt && road.From >= 0 && road.Name != "Coyote Loop";
            if (grid) for (int i = 0; i < count; i++) y[i] = Mathf.Lerp(Mathf.Lerp(from.y, to.y, i / (count - 1f)), y[i], 0.3f);
            for (int pass = 0; pass < 4; pass++)
            {
                for (int i = 0; i < count; i++)
                {
                    if (i <= flat || road.From < 0 && FromHome(p[i].x, p[i].z) <= HomeHalf + 14f) { next[i] = from.y; continue; }
                    if (i >= count - 1 - flat) { next[i] = to.y; continue; }
                    float sum = 0f;
                    for (int k = -reach; k <= reach; k++) sum += i + k <= 0 ? from.y : i + k >= count - 1 ? to.y : y[i + k];
                    next[i] = sum / (reach * 2 + 1);
                }
                (y, next) = (next, y);
            }
            // Never steeper than a car likes: cut through what is left of the hills. Then round off the corners that leaves.
            bool Fixed(int i) => i <= flat || i >= count - 1 - flat || road.From < 0 && FromHome(p[i].x, p[i].z) <= HomeHalf + 14f;
            float grade = road.Highway ? 0.115f : 0.2f; // dirt roads as well
            for (int pass = 0; pass < 6; pass++)
            {
                for (int i = 1; i < count; i++) if (!Fixed(i)) { float most = grade * (p[i] - p[i - 1]).magnitude; y[i] = Mathf.Clamp(y[i], y[i - 1] - most, y[i - 1] + most); }
                for (int i = count - 2; i >= 0; i--) if (!Fixed(i)) { float most = grade * (p[i] - p[i + 1]).magnitude; y[i] = Mathf.Clamp(y[i], y[i + 1] - most, y[i + 1] + most); }
            }
            for (int pass = 0; pass < (road.Highway ? 6 : 2); pass++)
            {
                for (int i = 0; i < count; i++) next[i] = Fixed(i) ? y[i] : (y[i - 1] + y[i] * 2f + y[i + 1]) * 0.25f;
                (y, next) = (next, y);
            }
            for (int i = 0; i < count; i++)
            {
                p[i] = new Vector3(p[i].x, y[i], p[i].z);
                float bed = Land(p[i].x, p[i].z, true);
                road.Bridge.Add(road.Highway && Land(p[i].x, p[i].z, false) - bed > 3.5f && y[i] - bed > 2.2f);
                if (i > 0) road.Length += (p[i] - p[i - 1]).magnitude;
            }
            // One bridge, not two with a bit of ground in between.
            for (int i = 1; i < count; i++)
                if (road.Bridge[i - 1] && !road.Bridge[i])
                    for (int k = 1; k <= 4 && i + k < count; k++) if (road.Bridge[i + k]) { for (int n = 0; n < k; n++) road.Bridge[i + n] = true; break; }
            for (int i = 0; i < count; i++)
            {
                int key = Key(Mathf.FloorToInt(p[i].x / Bucket), Mathf.FloorToInt(p[i].z / Bucket));
                if (!buckets.TryGetValue(key, out List<int> bucket)) buckets[key] = bucket = new List<int>();
                bucket.Add(samples.Count);
                samples.Add(new Sample { X = p[i].x, Y = p[i].y, Z = p[i].z, Half = road.Dirt && i >= count - 2 ? 12f : road.Half, Road = road, Bridge = road.Bridge[i] });
            }
            Roads.Add(road);
        }

        /// <summary>Lines the streets of a town with simple buildings and puts up the signs on the way to it.</summary>
        private static void Build(Town town)
        {
            System.Random dice = new System.Random(town.Name.Length * 31 + (int)town.Biome);
            string[] models = town.Biome == Biome.Desert ? new[] { "W_Adobe", "W_Adobe", "W_Saloon", "W_Adobe", "B_Diner" }
                : town.Biome == Biome.Forest ? new[] { "W_Cabin", "W_Cabin", "B_House", "W_Cabin", "B_House2" } : new[] { "W_Chalet", "W_Chalet", "W_Cabin", "W_Chalet" };
            Vector2[] stations = { new Vector2(1290f, -174f), new Vector2(-112f, 1294f), new Vector2(-1265f, -121f) };
            Vector2 pump = stations[(int)town.Biome - 1];
            Vector3 station = new Vector3(pump.x, 0f, pump.y);
            station.y = Built(station.x, station.z);
            Pumps.Add(station);
            pads.Add(new Vector3(station.x, station.y - 0.06f, station.z - 7.7f * (PumpYaw(station) > 0f ? -1f : 1f)));
            int first = Houses.Count;
            foreach (WildRoad road in Roads)
            {
                if (road.Biome != town.Biome || road.Highway || road.Dirt || road.Name == "Glacier Rd") continue;
                bool loose = road.Name == "Coyote Loop" || road.Name == "Timber Trail";
                for (float d = 27f; d < road.Length - 26f; d += loose ? 41f : 21f)
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Vector3 middle = road.At(d + (float)dice.NextDouble() * 3f, out Vector3 along), out_ = Vector3.Cross(Vector3.up, along) * side;
                        Vector3 spot = middle + out_ * (road.Half + 12f);
                        if (dice.NextDouble() < 0.12 || RoadGap(spot.x, spot.z, road) < 10f || Mathf.Abs(spot.x - station.x) < 21f && Mathf.Abs(spot.z - station.z) < 21f) continue;
                        if (Water(spot.x, spot.z) != NoWater && LakeMask(spot.x, spot.z) > 0f) continue;
                        bool free = true;
                        foreach (WildHouse other in Houses) if ((new Vector2(other.Position.x, other.Position.z) - new Vector2(spot.x, spot.z)).sqrMagnitude < 17f * 17f) { free = false; break; }
                        if (!free) continue;
                        spot.y = Built(spot.x, spot.z);
                        Houses.Add(new WildHouse { Model = models[dice.Next(models.Length)], Position = spot, Yaw = Quaternion.LookRotation(-out_).eulerAngles.y, Variant = dice.Next(CityKit.Variants) });
                    }
            }

            WildRoad way = Roads.Find(r => r.Highway && r.Biome == town.Biome);
            Settle(town, first, way.Points[way.Points.Count - 1], station);
            void Sign(string model, float distance, float side, bool facingBack = false)
            {
                Vector3 at = way.At(distance, out Vector3 along), right = Vector3.Cross(Vector3.up, along);
                at += right * side;
                Signs.Add(new WildSign { Model = model, Position = new Vector3(at.x, side == 0f ? at.y : Built(at.x, at.z), at.z), Yaw = Quaternion.LookRotation(facingBack ? along : -along).eulerAngles.y });
            }
            string there = town.Biome == Biome.Desert ? "Mesa" : town.Biome == Biome.Forest ? "Bay" : "Peak";
            Sign("G_To" + there, 175f, 0f);
            Sign("G_ToBeamer", way.Length - 190f, 0f, true);
            Sign("G_Welcome" + there, way.Length - 62f, 17f);
            Sign("G_BillPizza", way.Length * 0.55f, -19f, true);
            Sign("G_BillMotel", way.Length * 0.36f, 19f);
            Sign("G_Gas", way.Length - 120f, 12f);
            Sign(town.Biome == Biome.Desert ? "G_Canyon" : town.Biome == Biome.Forest ? "G_Moose" : "G_Ice", way.Length * 0.46f, 12f);
            Sign("G_Scenic", way.Length * 0.68f, 12f);
            Arrows(way);
            Places.Add(new Place { Id = town.Id, Name = town.Name, Line = town.Line, Kind = PlaceKind.City, Biome = town.Biome, Position = way.Points[way.Points.Count - 1], Reach = 62f });
            for (int k = 0; k < 2; k++) Trap(way, town.Id + "_trap" + k, way.Name + (k == 0 ? " trap" : " final trap"), way.Length * (k == 0 ? 0.27f : 0.79f));
        }

        /// <summary>
        /// Some of the houses become what only this town has: one office of the law on level ground close to where the highway comes in,
        /// and two of each of the other places, spread out over the streets.
        /// </summary>
        private static void Settle(Town town, int first, Vector3 entrance, Vector3 station)
        {
            float Away(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;
            string[] models = MoreModels.TownModels(town.Biome);
            List<WildHouse> used = new List<WildHouse>();
            for (int n = 0; n < 7; n++)
            {
                WildHouse best = null;
                float least = float.MaxValue;
                for (int i = first; i < Houses.Count; i++)
                {
                    WildHouse house = Houses[i];
                    if (used.Contains(house) || Away(house.Position, station) < 42f) continue;
                    float score = Uneven(house.Position.x, house.Position.z, 9f) * (n == 0 ? 9f : 5f) + Away(house.Position, entrance) / 110f;
                    foreach (WildHouse other in used)
                    {
                        float gap = Away(house.Position, other.Position);
                        if (gap < 40f) score += 6f;
                        if (n > 3 && other.Model == models[(n - 1) % 3 + 1] && gap < 150f) score += 4f; // not two of the same next to each other
                    }
                    if (score < least) { least = score; best = house; }
                }
                if (best == null) return;
                used.Add(best);
                best.Model = models[n == 0 ? 0 : (n - 1) % 3 + 1];
                best.Variant = 0;
                if (n > 0) continue;
                pads.Add(new Vector3(best.Position.x, best.Position.y, best.Position.z));
                Offices.Add(best.Position + Quaternion.Euler(0f, best.Yaw, 0f) * new Vector3(0f, 0f, 7f));
            }
            // The level ground under the office has moved what stands next to it.
            for (int i = first; i < Houses.Count; i++) { Vector3 p = Houses[i].Position; p.y = Built(p.x, p.z) + (Houses[i] == used[0] ? 0.03f : 0f); Houses[i].Position = p; }
        }

        private static void Arrows(WildRoad way)
        {
            // Arrows on the outside of sharp bends.
            for (int i = 4; i < way.Points.Count - 6; i += 3)
            {
                float turn = Vector3.SignedAngle(way.Along(i - 2), way.Along(i + 4), Vector3.up);
                if (Mathf.Abs(turn) < 17f || way.Bridge[i] || FromHome(way.Points[i].x, way.Points[i].z) < HomeHalf + 10f) continue;
                Vector3 at = way.Points[i + 1] - way.Right(i + 1) * (Mathf.Sign(turn) * (way.Half + 3.2f));
                // The arrow on the sign points right; turned around it points left.
                Signs.Add(new WildSign { Model = turn > 0f ? "G_Curve" : "G_CurveLeft", Position = new Vector3(at.x, Built(at.x, at.z), at.z), Yaw = Quaternion.LookRotation(-way.Along(i - 1)).eulerAngles.y });
            }
        }

        /// <summary>The camera looks at the back of the cars, because that is where the plates are, and watches both lanes of that direction.</summary>
        private static void Trap(WildRoad way, string id, string name, float distance)
        {
            Vector3 at = way.At(distance, out Vector3 along);
            Places.Add(new Place { Id = id, Name = name, Kind = PlaceKind.SpeedTrap, Biome = way.Biome, Position = at, Yaw = Quaternion.LookRotation(along).eulerAngles.y });
            Vector3 pole = at + Vector3.Cross(Vector3.up, along) * (way.Half + 2.4f);
            Signs.Add(new WildSign { Model = "G_SpeedTrap", Position = new Vector3(pole.x, Built(pole.x, pole.z), pole.z), Yaw = Quaternion.LookRotation(along).eulerAngles.y });
        }

        /// <summary>Signs, a speed trap, named bridges and two chests for each of the roads between the far cities.</summary>
        private static void Furnish()
        {
            string[] ahead = { "G_ToBay", "G_ToBay", null, "G_ToMesa" }, back = { "G_ToMesa", "G_ToPeak", "G_ToPeak", null };
            string[] names = { "DEVIL'S SPAN", "TIMBER TRESTLE", "WHITEWATER BRIDGE", "SILVER BRIDGE", "SUNSET BRIDGE", "VULTURE CROSSING" };
            string[] lines = { "Do not look down", "It creaks because it cares", "Best jump in the woods, says nobody", "The fish are watching", "Golden hour, every hour", "They circle for a reason" };
            int named = 0;
            System.Random dice = new System.Random(131);
            float R(float a, float b) => a + (float)dice.NextDouble() * (b - a);
            for (int k = 0; k < links.Count; k++)
            {
                WildRoad way = links[k];
                void Sign(string model, float distance, float side, bool facingBack = false)
                {
                    if (model == null) return;
                    Vector3 at = way.At(distance, out Vector3 along);
                    int near = Mathf.Clamp(Mathf.RoundToInt(distance / way.Length * way.Points.Count), 3, way.Points.Count - 4);
                    if (way.Bridge[near - 3] || way.Bridge[near] || way.Bridge[near + 3]) return;
                    at += Vector3.Cross(Vector3.up, along) * side;
                    Signs.Add(new WildSign { Model = model, Position = new Vector3(at.x, side == 0f ? at.y : Built(at.x, at.z), at.z), Yaw = Quaternion.LookRotation(facingBack ? along : -along).eulerAngles.y });
                }
                Sign(ahead[k], 90f, 0f);
                Sign(back[k], way.Length - 90f, 0f, true);
                Sign("G_BillMotel", way.Length * 0.3f, 19f);
                Sign("G_BillPizza", way.Length * 0.62f, -19f, true);
                Sign("G_Scenic", way.Length * 0.2f, 12f);
                Arrows(way);
                // The trap goes on the straightest dry stretch in the middle of the road.
                float bestAt = way.Length * 0.5f, best = float.MaxValue;
                for (float d = way.Length * 0.36f; d < way.Length * 0.72f; d += 12f)
                {
                    int i = Mathf.Clamp(Mathf.RoundToInt(d / way.Length * way.Points.Count), 8, way.Points.Count - 9);
                    float bent = Vector3.Angle(way.Along(i - 7), way.Along(i + 7));
                    for (int n = -4; n <= 4; n++) if (way.Bridge[i + n]) bent += 90f;
                    if (bent < best) { best = bent; bestAt = d; }
                }
                Trap(way, "link_trap" + k, way.Name + " trap", bestAt);
                for (int i = 1; i < way.Points.Count && named < names.Length; i++)
                {
                    if (!way.Bridge[i] || way.Bridge[i - 1]) continue;
                    int end = i;
                    while (end + 1 < way.Points.Count && way.Bridge[end + 1]) end++;
                    Vector3 middle = way.Points[(i + end) / 2];
                    if (end - i > 1) { Places.Add(new Place { Id = "bridge" + named, Name = names[named], Line = lines[named], Kind = PlaceKind.Landmark, Biome = BiomeAt(middle), Position = middle, Reach = 24f }); named++; }
                    i = end;
                }
                for (int n = 0, guard = 0; n < 2 && guard < 400; guard++)
                {
                    Vector3 at = way.At(way.Length * R(0.15f + n * 0.4f, 0.45f + n * 0.4f), out Vector3 along);
                    at += Vector3.Cross(Vector3.up, along) * (R(50f, 130f) * (dice.Next(2) * 2 - 1));
                    if (!ChestFits(ref at)) continue;
                    Places.Add(new Place { Id = "chestlink" + k + n, Name = "HIDDEN CHEST", Line = "Somebody will miss this", Kind = PlaceKind.Treasure, Biome = BiomeAt(at), Position = at, Yaw = R(0f, 360f), Reach = 5.5f, Clear = 6f });
                    n++;
                }
            }
        }

        private static bool ChestFits(ref Vector3 at)
        {
            Vector3 p = at;
            if (FromHome(p.x, p.z) < HomeHalf + 30f || RoadGap(p.x, p.z) < 30f || Water(p.x, p.z) != NoWater) return false;
            at.y = p.y = Built(p.x, p.z);
            return p.y >= 0f && Steep(p.x, p.z) <= 0.32f && !Places.Exists(q => (new Vector2(q.Position.x, q.Position.z) - new Vector2(p.x, p.z)).sqrMagnitude < 60f * 60f)
                && !Houses.Exists(h => (h.Position - p).sqrMagnitude < 18f * 18f);
        }

        private static void PlanPlaces()
        {
            void Mark(string id, string name, string line, Biome biome, string model, float x, float z, float yaw, float reach, float clear = 14f)
            {
                // Step aside to a level spot nearby if this one is on a cliff.
                float bx = x, bz = z, best = model == null || Water(x, z) != NoWater ? 0f : Uneven(x, z, clear);
                for (int n = 1; n < 60 && best > 0.14f; n++)
                {
                    float tx = x + Mathf.Cos(n * 2.4f) * n * 1.6f, tz = z + Mathf.Sin(n * 2.4f) * n * 1.6f, steep = Uneven(tx, tz, clear);
                    if (steep < best && Water(tx, tz) == NoWater && RoadGap(tx, tz) > clear + 4f) { best = steep; bx = tx; bz = tz; }
                }
                x = bx; z = bz;
                Places.Add(new Place { Id = id, Name = name, Line = line, Kind = PlaceKind.Landmark, Biome = biome, Model = model, Position = new Vector3(x, Built(x, z), z), Yaw = yaw, Reach = reach, Clear = clear });
            }
            Mark("arch", "THE GREAT ARCH", "Yes, you can drive through it", Biome.Desert, "L_GreatArch", 1090f, 70f, 25f, 34f, 24f);
            Mark("pump", "OLD MILLER'S WELL", "Still turning, nobody knows why", Biome.Desert, "L_WindPump", 700f, -190f, 160f, 30f);
            Mark("tower", "MESA WATER TOWER", "Best view of the strip", Biome.Desert, "L_WaterTower", 1470f, -340f, 0f, 34f);
            Mark("hoodoo", "THE THREE SISTERS", "They have been standing here a while", Biome.Desert, "R_Hoodoo", 1010f, -330f, 0f, 34f, 20f);
            Mark("canyon", "RATTLESNAKE CANYON", "Long way down", Biome.Desert, "P_CowSkull", 800f, 130f, 200f, 36f, 8f);
            Mark("lookout", "RANGER LOOKOUT", "You can see your house from here", Biome.Forest, "L_Lookout", 60f, 720f, 200f, 32f);
            Mark("camp", "CAMP WANDERLUST", "The marshmallows are gone", Biome.Forest, "L_Camp", -290f, 1010f, 60f, 28f);
            Mark("giant", "OLD GRANDPA", "The biggest tree in the woods", Biome.Forest, "T_Redwood", 120f, 1180f, 0f, 30f);
            Mark("logs", "SAWDUST YARD", "Mind the splinters", Biome.Forest, "L_LogPile", -430f, 1360f, 30f, 28f);
            Mark("ford", "SILVER FORD", "Shallow enough. Probably.", Biome.Forest, "G_Trail", 170f, 872f, 180f, 32f, 8f);
            Mark("snowman", "BIG FROSTY", "He sees you when you're drifting", Biome.Snow, "L_Snowman", -1000f, -60f, 150f, 34f, 18f);
            Mark("ice", "MIRROR LAKE", "Frozen solid. Go on, drift it.", Biome.Snow, null, iceCentre.x, iceCentre.z, 0f, 78f, 0f);
            Mark("lift", "THE LAST CHAIR", "The lift closed in 1987", Biome.Snow, "L_SkiLift", -1330f, 130f, 20f, 32f);
            Mark("crystal", "CRYSTAL GARDEN", "Do not lick", Biome.Snow, "R_IceCrystals", -760f, 30f, 0f, 30f);
            Mark("pass", "WIDOW'S PASS", "The wind never stops up here", Biome.Snow, "T_FrostTree", -690f, -410f, 0f, 34f, 8f);
            Mark("lake", "LAKESIDE", "The ducks have the right of way", Biome.Home, null, SideRoads.LakeX, SideRoads.LakeZ, 0f, 48f, 0f);
            Mark("crash", "THE CRASH ZONE", "Insurance not included", Biome.Home, null, CityBuilder.StuntLot.x, CityBuilder.StuntLot.z, 0f, 30f, 0f);
            Mark("slice", "TONY'S PIZZA", "Home of the hot slice", Biome.Home, null, CityBuilder.Pizzeria.x, CityBuilder.Pizzeria.z, 0f, 16f, 0f);

            // Hidden chests: off the road, never on a cliff or in the water. The same places every time.
            System.Random dice = new System.Random(77);
            float R(float a, float b) => a + (float)dice.NextDouble() * (b - a);
            for (int biome = 1; biome <= 3; biome++)
                for (int n = 0, guard = 0; n < 5 && guard < 900; guard++)
                {
                    WildRoad way = Roads.Find(r => r.Highway && (int)r.Biome == biome);
                    Vector3 at = way.At(way.Length * R(0.2f + n * 0.16f, 0.36f + n * 0.16f), out Vector3 along);
                    at += Vector3.Cross(Vector3.up, along) * (R(55f, 150f) * (dice.Next(2) * 2 - 1));
                    if ((int)BiomeAt(at) != biome || !ChestFits(ref at)) continue;
                    Places.Add(new Place { Id = "chest" + biome + n, Name = "HIDDEN CHEST", Line = "Somebody will miss this", Kind = PlaceKind.Treasure, Biome = (Biome)biome, Position = at, Yaw = R(0f, 360f), Reach = 5.5f, Clear = 6f });
                    n++;
                }
        }

        /// <summary>The biggest height difference around a spot, per metre.</summary>
        private static float Uneven(float x, float z, float radius)
        {
            float level = Height(x, z), worst = 0f;
            for (int i = 0; i < 8; i++)
                worst = Mathf.Max(worst, Mathf.Abs(Height(x + Mathf.Cos(i * 0.785f) * radius, z + Mathf.Sin(i * 0.785f) * radius) - level));
            return worst / radius;
        }

        /// <summary>How steep the ground is: 1 is 45 degrees.</summary>
        public static float Steep(float x, float z)
        {
            const float e = 5f;
            float dx = Height(x + e, z) - Height(x - e, z), dz = Height(x, z + e) - Height(x, z - e);
            return Mathf.Sqrt(dx * dx + dz * dz) / (2f * e);
        }
    }
}
