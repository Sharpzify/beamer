using System.Collections.Generic;
using UnityEngine;

namespace Beamer.World
{
    /// <summary>
    /// Builds the world around the car in square tiles, a small step per frame, and removes the tiles that are left behind.
    /// Beamer City itself is switched off while the car is far out of sight of it, so only one city costs anything at a time.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // only shared scratch data and constants
    public sealed class WorldStreamer : MonoBehaviour
    {
        public const float TileSize = 240f;
        private const int CellsPerTile = (int)(TileSize / WorldMap.Cell);
        private const int Done = 5;
        private const float GroundReach = 660f, DropExtra = 130f;
        private static float DetailReach => Beamer.Core.GameSettings.SceneryReach;
        private const float HideHome = 960f, ShowHome = 900f; // distance from the middle of the city; the fog is closed at 620 from its edge

        private sealed class Tile
        {
            public int X, Z, Stage; // 1 ground, 2 roads, 3 buildings and signs, then plants and rocks in two helpings
            public System.Random Dice;
            public List<Vector3> Taken;
            public GameObject Go;
            public readonly List<Mesh> Meshes = new List<Mesh>();
            public CityBuilder.BuildingGroup Houses;
            public readonly List<CityBuilder.BuildingGroup> Woods = new List<CityBuilder.BuildingGroup>();
        }

        /// <summary>The houses of the far towns that are standing right now, one group per tile, for the big explosion.</summary>
        public static readonly List<CityBuilder.BuildingGroup> Towns = new List<CityBuilder.BuildingGroup>();

        private readonly Dictionary<Vector2Int, Tile> tiles = new Dictionary<Vector2Int, Tile>();
        private readonly List<Vector2Int> gone = new List<Vector2Int>();
        private Beamer.Vehicle.CubeCarController car;
        private TrafficManager traffic;
        private GameObject home;
        private bool homeShown = true;

        public int TileCount => tiles.Count;
        public bool HomeShown => homeShown;

        public void Initialize(Beamer.Vehicle.CubeCarController player, GameObject city)
        {
            car = player;
            home = city;
            Towns.Clear();
            car.Moved += Arrive;
            // The hills around the city have to be there in the first frame.
            Vector3 p = car.transform.position;
            for (int guard = 0; guard < 400 && Step(p, false); guard++) { }
        }

        public void SetTraffic(TrafficManager manager) => traffic = manager;

        private void OnDestroy() { if (car != null) car.Moved -= Arrive; }

        /// <summary>The car was put down somewhere: the ground there must exist before physics runs again.</summary>
        private void Arrive()
        {
            if (car.Swapping) return;
            Vector3 p = car.transform.position;
            Ensure(p, 60f, Done);
            ShowHomeIfNear(p);
        }

        private void Update()
        {
            if (car == null) return;
            Vector3 p = car.Place, ahead = p + car.Motion * 1.5f;
            Ensure(ahead, 20f, 2);
            // Look where the car is going, so the view fills in ahead of it first.
            Step(p + Vector3.ClampMagnitude(car.Motion * 2.5f, 120f), true);
            Drop(p);
            ShowHomeIfNear(p);
        }

        private void ShowHomeIfNear(Vector3 p)
        {
            float d = WorldMap.FromHome(p.x, p.z);
            bool show = homeShown ? d < HideHome : d < ShowHome;
            if (show == homeShown) return;
            homeShown = show;
            home.SetActive(show);
            if (traffic != null) traffic.SetAway(!show);
        }

        private static float Gap(Vector3 p, int x, int z)
        {
            float dx = Mathf.Max(0f, Mathf.Max(x * TileSize - p.x, p.x - (x + 1) * TileSize)), dz = Mathf.Max(0f, Mathf.Max(z * TileSize - p.z, p.z - (z + 1) * TileSize));
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        private static bool Inside(int x, int z) => (x + 1) * TileSize > WorldMap.MinX && x * TileSize < WorldMap.MaxX && (z + 1) * TileSize > WorldMap.MinZ && z * TileSize < WorldMap.MaxZ;

        /// <summary>Does the most urgent piece of work. False when there is nothing left to do.</summary>
        private bool Step(Vector3 p, bool detail)
        {
            int cx = Mathf.FloorToInt(p.x / TileSize), cz = Mathf.FloorToInt(p.z / TileSize), bestX = 0, bestZ = 0;
            float best = float.MaxValue;
            for (int x = cx - 3; x <= cx + 3; x++)
                for (int z = cz - 3; z <= cz + 3; z++)
                {
                    if (!Inside(x, z)) continue;
                    float gap = Gap(p, x, z);
                    if (gap > GroundReach) continue;
                    int stage = tiles.TryGetValue(new Vector2Int(x, z), out Tile tile) ? tile.Stage : 0;
                    if (stage == Done || stage >= 2 && (gap > DetailReach || !detail)) continue;
                    float urgency = gap + Mathf.Min(stage, 2) * 170f - stage;
                    if (urgency >= best) continue;
                    best = urgency;
                    bestX = x;
                    bestZ = z;
                }
            if (best == float.MaxValue) return false;
            Advance(bestX, bestZ);
            return true;
        }

        private void Ensure(Vector3 p, float reach, int stage)
        {
            int x0 = Mathf.FloorToInt((p.x - reach) / TileSize), x1 = Mathf.FloorToInt((p.x + reach) / TileSize);
            int z0 = Mathf.FloorToInt((p.z - reach) / TileSize), z1 = Mathf.FloorToInt((p.z + reach) / TileSize);
            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                    while (Inside(x, z) && (!tiles.TryGetValue(new Vector2Int(x, z), out Tile tile) || tile.Stage < stage)) Advance(x, z);
        }

        private void Drop(Vector3 p)
        {
            gone.Clear();
            foreach (KeyValuePair<Vector2Int, Tile> pair in tiles) if (Gap(p, pair.Key.x, pair.Key.y) > GroundReach + DropExtra) gone.Add(pair.Key);
            if (gone.Count == 0) return;
            // One per frame is plenty.
            Tile tile = tiles[gone[0]];
            tiles.Remove(gone[0]);
            foreach (Mesh mesh in tile.Meshes) Destroy(mesh);
            if (tile.Houses != null) Towns.Remove(tile.Houses);
            foreach (CityBuilder.BuildingGroup wood in tile.Woods) Towns.Remove(wood);
            Destroy(tile.Go);
        }

        private void Advance(int x, int z)
        {
            Vector2Int key = new Vector2Int(x, z);
            if (!tiles.TryGetValue(key, out Tile tile))
            {
                tiles[key] = tile = new Tile { X = x, Z = z, Go = new GameObject("Tile " + x + "," + z) };
                tile.Go.transform.SetParent(transform, false);
            }
            if (tile.Stage == 0) BuildGround(tile);
            else if (tile.Stage == 1) BuildRoads(tile);
            else if (tile.Stage == 2) BuildDetail(tile);
            else BuildNature(tile);
            tile.Stage++;
        }

        // ---- ground ----

        private static readonly float[,] heights = new float[CellsPerTile + 1, CellsPerTile + 1];
        private static readonly List<Vector3> vertices = new List<Vector3>(), normals = new List<Vector3>();
        private static readonly List<Vector2> uvs = new List<Vector2>();
        private static readonly List<int> triangles = new List<int>();

        private void BuildGround(Tile tile)
        {
            float x0 = tile.X * TileSize, z0 = tile.Z * TileSize;
            for (int i = 0; i <= CellsPerTile; i++)
                for (int j = 0; j <= CellsPerTile; j++) heights[i, j] = WorldMap.Height(x0 + i * WorldMap.Cell, z0 + j * WorldMap.Cell);
            vertices.Clear(); normals.Clear(); uvs.Clear(); triangles.Clear();
            WaterLook.Surface water = null;
            for (int i = 0; i < CellsPerTile; i++)
                for (int j = 0; j < CellsPerTile; j++)
                {
                    float x = x0 + i * WorldMap.Cell, z = z0 + j * WorldMap.Cell, mx = x + WorldMap.Cell * 0.5f, mz = z + WorldMap.Cell * 0.5f;
                    if (WorldMap.FromHome(mx, mz) < WorldMap.HomeHalf) continue;
                    Vector3 a = new Vector3(x, heights[i, j], z), b = new Vector3(x, heights[i, j + 1], z + WorldMap.Cell),
                        c = new Vector3(x + WorldMap.Cell, heights[i + 1, j + 1], z + WorldMap.Cell), d = new Vector3(x + WorldMap.Cell, heights[i + 1, j], z);
                    if ((i + j) % 2 == 0) { Triangle(a, b, c); Triangle(a, c, d); }
                    else { Triangle(a, b, d); Triangle(b, c, d); }
                    float level = WorldMap.Water(mx, mz);
                    if (level == WorldMap.NoWater || Mathf.Min(Mathf.Min(a.y, b.y), Mathf.Min(c.y, d.y)) >= level) continue;
                    // Cut the same way as the ground below, so the depth at the shore is exact.
                    water ??= new WaterLook.Surface();
                    Vector2 flow = WorldMap.Flow(mx, mz);
                    Vector3 Top(Vector3 p) => new Vector3(p.x, level, p.z);
                    void Wet(Vector3 p, Vector3 q, Vector3 r) { if (Mathf.Min(p.y, Mathf.Min(q.y, r.y)) < level) water.Triangle(Top(p), Top(q), Top(r), level - p.y, level - q.y, level - r.y, flow); }
                    if ((i + j) % 2 == 0) { Wet(a, b, c); Wet(a, c, d); }
                    else { Wet(a, b, d); Wet(b, c, d); }
                }
            if (triangles.Count == 0) return;
            Mesh mesh = new Mesh { name = "Ground" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            tile.Meshes.Add(mesh);
            GameObject go = new GameObject("Ground");
            go.transform.SetParent(tile.Go.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer view = go.AddComponent<MeshRenderer>();
            view.sharedMaterial = CityKit.Palette;
            view.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Occlusion.Watch(go);
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            if (water != null) Keep(tile, water.Spawn("Water", tile.Go.transform));
        }

        private static void Triangle(Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 normal = Vector3.Cross(b - a, c - a).normalized, middle = (a + b + c) / 3f;
            float steep = Mathf.Sqrt(1f - normal.y * normal.y) / Mathf.Max(0.05f, normal.y);
            Vector2 uv = ChunkBuilder.Uv(WorldMap.Ground(middle.x, middle.z, middle.y, steep));
            int first = vertices.Count;
            vertices.Add(a); vertices.Add(b); vertices.Add(c);
            for (int i = 0; i < 3; i++) { normals.Add(normal); uvs.Add(uv); triangles.Add(first + i); }
        }

        private static GameObject Keep(Tile tile, GameObject go)
        {
            tile.Meshes.Add(go.GetComponent<MeshFilter>().sharedMesh);
            if (go.name != "Water") Occlusion.Watch(go);
            return go;
        }

        private static bool Owns(Tile tile, Vector3 p) => Mathf.FloorToInt(p.x / TileSize) == tile.X && Mathf.FloorToInt(p.z / TileSize) == tile.Z;

        // ---- roads ----

        private void BuildRoads(Tile tile)
        {
            ChunkBuilder surface = null, paint = null, solid = null, walls = null;
            foreach (WildRoad road in WorldMap.Roads)
            {
                float travelled = 0f;
                for (int i = 0; i + 1 < road.Points.Count; i++)
                {
                    Vector3 a = road.Points[i], b = road.Points[i + 1];
                    float before = travelled;
                    travelled += (b - a).magnitude;
                    if (!Owns(tile, a)) continue;
                    surface ??= new ChunkBuilder();
                    paint ??= new ChunkBuilder();
                    if (road.Dirt) { DirtPiece(road, i, a, b, before, surface, paint); continue; }
                    Piece(road, i, a, b, before, surface, paint);
                    if (road.Bridge[i] || road.Bridge[i + 1]) BridgePiece(road, i, a, b, solid ??= new ChunkBuilder(), walls ??= new ChunkBuilder());
                }
                if (road.From < 0 && !road.Dirt && Owns(tile, road.Points[0]))
                {
                    surface ??= new ChunkBuilder();
                    SideRoads.Mouth(surface, paint ??= new ChunkBuilder(), road.Points[0], road.Along(0), tile.Go.transform);
                }
            }
            foreach (Homestead home in WorldMap.Homes) if (Owns(tile, home.Yard)) Yard(home, surface ??= new ChunkBuilder());
            foreach (Place place in WorldMap.Places)
                if (place.Kind == PlaceKind.SpeedTrap && Owns(tile, place.Position)) TrapLane(place, paint ??= new ChunkBuilder());
            // A round plate makes every junction one clean piece of asphalt.
            for (int index = 0; index < WorldMap.Nodes.Count; index++)
            {
                Vector3 node = WorldMap.Nodes[index];
                if (!Owns(tile, node)) continue;
                surface ??= new ChunkBuilder();
                if (Corners(index, surface)) continue;
                Vector3 centre = node + Vector3.up * 0.015f;
                for (int n = 0; n < 16; n++)
                {
                    Vector3 Rim(int k) => centre + new Vector3(Mathf.Cos(k * Mathf.PI / 8f), 0f, Mathf.Sin(k * Mathf.PI / 8f)) * 10.5f;
                    surface.Quad(centre, Rim(n + 1), Rim(n), centre, WorldMap.Road(node));
                }
            }
            if (surface == null) return;
            Keep(tile, surface.Spawn("Roads", tile.Go.transform, false, true));
            if (paint != null) Keep(tile, paint.Spawn("Markings", tile.Go.transform, false, false));
            if (solid == null) return;
            Keep(tile, solid.Spawn("Bridge", tile.Go.transform, true, false));
            // Cars slide along a plain wall; all the posts and beams are only there to look at.
            GameObject stop = new GameObject("Bridge Rail");
            stop.transform.SetParent(tile.Go.transform, false);
            Mesh wall = walls.Build("Bridge Rail");
            tile.Meshes.Add(wall);
            stop.AddComponent<MeshCollider>().sharedMesh = wall;
        }

        /// <summary>One road as seen from a junction: where its pavements begin, and which way it leaves.</summary>
        private struct Arm { public Vector3 Middle, Way, Right; public float Half, Angle; public bool Street; public List<Vector3> Line; }

        /// <summary>Junctions with at least one street get pavements around their corners, and dead ends one around the end.</summary>
        private static bool Cornered(int node)
        {
            if (node < 0) return false;
            foreach (WildRoad road in WorldMap.Roads) if (!road.Dirt && !road.Highway && (road.From == node || road.To == node)) return true;
            return false;
        }

        /// <summary>
        /// Between two roads that meet, the pavement goes around the corner. Where one of them is a highway, which has none,
        /// it follows the bend and then runs out alongside.
        /// </summary>
        private static bool Corners(int node, ChunkBuilder surface)
        {
            Vector3 centre = WorldMap.Nodes[node];
            List<Arm> arms = new List<Arm>();
            bool any = false;
            foreach (WildRoad road in WorldMap.Roads)
                for (int end = 0; end < 2; end++)
                {
                    if (road.Dirt || (end == 0 ? road.From : road.To) != node) continue;
                    // The first point that already has a pavement, see Piece.
                    int last = road.Points.Count - 1, at = end == 0 ? 0 : last, step = end == 0 ? 1 : -1;
                    float gone = 0f;
                    List<Vector3> way_ = new List<Vector3> { road.Points[at] };
                    while (gone <= 17f && at + step > 0 && at + step < last) { gone += (road.Points[at + step] - road.Points[at]).magnitude; at += step; way_.Add(road.Points[at]); }
                    Vector3 way = road.Along(at) * step;
                    arms.Add(new Arm { Middle = road.Points[at], Way = way, Right = Vector3.Cross(Vector3.up, way), Half = road.Half, Street = !road.Highway, Line = way_, Angle = Mathf.Atan2(road.Points[at].x - centre.x, road.Points[at].z - centre.z) });
                    any |= !road.Highway;
                }
            if (!any) return false;
            arms.Sort((p, q) => p.Angle.CompareTo(q.Angle));
            Swatch tar = WorldMap.Road(centre);
            Biome biome = WorldMap.BiomeAt(centre);
            Swatch verge = biome == Biome.Desert ? Swatch.SandDark : biome == Biome.Snow ? Swatch.SnowShade : Swatch.Dirt;
            Vector3 lift = Vector3.up * 0.035f, thin = Vector3.up * 0.018f;
            // Roads climb and drop towards the junction; whatever lies between two of them follows both.
            float Level(Vector3 p, Arm one, Arm two)
            {
                float sum = 0f, total = 0f;
                for (int which = 0; which < 2; which++)
                {
                    List<Vector3> path = which == 0 ? one.Line : two.Line;
                    float best = float.MaxValue, y = centre.y;
                    for (int i = 0; i + 1 < path.Count; i++)
                    {
                        Vector2 u = new Vector2(path[i].x, path[i].z), v = new Vector2(path[i + 1].x, path[i + 1].z) - u, q = new Vector2(p.x, p.z) - u;
                        float f = Mathf.Clamp01(Vector2.Dot(q, v) / Mathf.Max(0.001f, v.sqrMagnitude)), d = (q - v * f).sqrMagnitude;
                        if (d >= best) continue;
                        best = d;
                        y = Mathf.Lerp(path[i].y, path[i + 1].y, f);
                    }
                    best = Mathf.Max(0f, Mathf.Sqrt(best) - (which == 0 ? one.Half : two.Half));
                    float weight = 1f / (best * best + 0.02f);
                    sum += y * weight;
                    total += weight;
                }
                return sum / total;
            }
            for (int n = 0; n < arms.Count; n++)
            {
                // Clockwise: the right edge of this one and the left edge of the next.
                Arm a = arms[n], b = arms[(n + 1) % arms.Count];
                Vector3 p0 = a.Middle + a.Right * a.Half, p2 = b.Middle - b.Right * b.Half;
                float cross = a.Way.x * b.Way.z - a.Way.z * b.Way.x;
                List<Vector3> line = new List<Vector3> { p0 };
                // Where the two edges would meet.
                float s = Mathf.Abs(cross) < 0.3f ? -1f : ((p2.x - p0.x) * b.Way.z - (p2.z - p0.z) * b.Way.x) / cross;
                float t = Mathf.Abs(cross) < 0.3f ? -1f : ((p2.x - p0.x) * a.Way.z - (p2.z - p0.z) * a.Way.x) / cross;
                int bend = 0;
                bool tight = false;
                if (arms.Count == 1)
                {
                    // A dead end: all the way around the turning place.
                    for (int k = 0; k <= 16; k++) { float turn = a.Angle + Mathf.Lerp(0.85f, Mathf.PI * 2f - 0.85f, k / 16f); line.Add(centre + new Vector3(Mathf.Sin(turn), 0f, Mathf.Cos(turn)) * 10.5f); }
                }
                else if (s < -0.5f && t < -0.5f && s > -40f && t > -40f)
                {
                    Vector3 x = p0 + a.Way * s;
                    x.y = (p0.y + p2.y) * 0.5f;
                    float round = Mathf.Min(6.5f, Mathf.Min(-s, -t));
                    Vector3 q0 = Vector3.Lerp(x, p0, round / -s), q2 = Vector3.Lerp(x, p2, round / -t);
                    for (int k = 0; k <= 7; k++) { float u = k / 7f; line.Add((1f - u) * (1f - u) * q0 + 2f * u * (1f - u) * x + u * u * q2); }
                    bend = 8;
                    tight = Vector3.Dot(x - centre, a.Way) > 0f && Vector3.Dot(x - centre, b.Way) > 0f;
                }
                else
                {
                    // Straight on, past a road that only joins on the other side.
                    Vector3 pull0 = p0 - a.Way * 8f, pull2 = p2 - b.Way * 8f;
                    for (int k = 1; k < 8; k++) { float u = k / 8f, w = 1f - u; line.Add(w * w * w * p0 + 3f * w * w * u * pull0 + 3f * w * u * u * pull2 + u * u * u * p2); }
                    bend = 4;
                }
                line.Add(p2);
                for (int k = 1; k + 1 < line.Count; k++) { Vector3 p = line[k]; p.y = Level(p, a, b); line[k] = p; }
                // In rings, because the roads do not climb in a straight line: one flat piece from the middle to the edge would stick out of them.
                float climb = 0f;
                foreach (Vector3 p in line) climb = Mathf.Max(climb, Mathf.Abs(p.y - centre.y));
                int rings = climb < 0.12f ? 1 : climb < 0.5f ? 3 : 5;
                Vector3 Ring(int k, int ring)
                {
                    if (ring == 0) return centre + thin;
                    Vector3 p = Vector3.Lerp(centre, line[k], ring / (float)rings);
                    if (ring < rings) p.y = Level(p, a, b);
                    return p + thin;
                }
                for (int k = 0; k + 1 < line.Count; k++)
                    for (int ring = 0; ring < rings; ring++) surface.Quad(Ring(k, ring), Ring(k, ring + 1), Ring(k + 1, ring + 1), Ring(k + 1, ring), tar);
                float Wide(int k)
                {
                    if (a.Street && b.Street) return Walk;
                    if (!a.Street && !b.Street) return 0.05f;
                    // Along the highway it gets narrower, down to nothing.
                    float left = a.Street ? (line[k] - p2).magnitude / Mathf.Max(1f, (line[bend] - p2).magnitude) : (line[k] - p0).magnitude / Mathf.Max(1f, (line[line.Count - 1 - bend] - p0).magnitude);
                    return Mathf.Max(0.05f, Walk * Mathf.Clamp01(left));
                }
                Vector3 Out(int k)
                {
                    if (k == 0) return a.Right;
                    if (k == line.Count - 1) return -b.Right;
                    Vector3 way = line[k + 1] - line[k - 1];
                    way.y = 0f;
                    way.Normalize();
                    Vector3 side = new Vector3(-way.z, 0f, way.x);
                    return Vector3.Dot(side, line[k] - centre) < 0f ? -side : side;
                }
                for (int k = 0; k + 1 < line.Count; k++)
                {
                    if ((line[k + 1] - line[k]).sqrMagnitude < 0.0004f) continue;
                    Vector3 i0 = line[k] + lift, i1 = line[k + 1] + lift, o0 = i0 + Out(k) * Wide(k), o1 = i1 + Out(k + 1) * Wide(k + 1);
                    surface.Quad(i0, o0, o1, i1, (k & 1) == 0 ? Swatch.Sidewalk : Swatch.Plaza);
                    // Inside a tight corner there is no room for a long slope.
                    float r0 = tight && k > 0 ? 1f : 3.4f, r1 = tight && k + 2 < line.Count ? 1f : 3.4f;
                    Vector3 g0 = o0 + Out(k) * r0 + Vector3.down * 1.4f, g1 = o1 + Out(k + 1) * r1 + Vector3.down * 1.4f;
                    surface.Quad(o0, g0, g1, o1, verge);
                }
            }
            return true;
        }

        private static void Piece(WildRoad road, int i, Vector3 a, Vector3 b, float before, ChunkBuilder surface, ChunkBuilder paint)
        {
            Vector3 ra = road.Right(i), rb = road.Right(i + 1);
            float half = road.Half;
            surface.Quad(a - ra * half, b - rb * half, b + rb * half, a + ra * half, WorldMap.Road((a + b) * 0.5f));
            bool city = road.From < 0 && WorldMap.FromHome(a.x, a.z) <= WorldMap.HomeHalf;
            Biome biome = WorldMap.BiomeAt(a);
            Swatch verge = biome == Biome.Desert ? Swatch.SandDark : biome == Biome.Snow ? Swatch.SnowShade : Swatch.Dirt;
            bool street = !road.Highway && before > 17f && before + (b - a).magnitude < road.Length - 17f; // clear of the junctions
            bool corner = !street && (before <= 17f && Cornered(road.From) || before + (b - a).magnitude >= road.Length - 17f && Cornered(road.To)); // Corners sees to those
            if (!road.Bridge[i] && !corner)
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 ea = a + ra * (half * side), eb = b + rb * (half * side);
                    if (street)
                    {
                        // Streets in the towns have a place to walk.
                        Vector3 wa = ea + ra * (side * Walk), wb = eb + rb * (side * Walk);
                        Swatch slab = (i & 1) == 0 ? Swatch.Sidewalk : Swatch.Plaza;
                        if (side < 0) surface.Quad(wa, wb, eb, ea, slab); else surface.Quad(ea, eb, wb, wa, slab);
                        ea = wa;
                        eb = wb;
                    }
                    Vector3 down = Vector3.down * (city ? 0.06f : 1.7f);
                    Vector3 ga = ea + ra * (side * (city ? 1.1f : 4.2f)) + down, gb = eb + rb * (side * (city ? 1.1f : 4.2f)) + down;
                    if (side < 0) surface.Quad(ga, gb, eb, ea, verge); else surface.Quad(ea, eb, gb, ga, verge);
                }
            Vector3 up = Vector3.up * 0.035f;
            if (!road.Highway) Crossing(road, a, b, before, paint);
            if (before < 12f || before > road.Length - 13f) return;
            if (road.Highway)
            {
                Strip(paint, a + up, b + up, ra, rb, -0.32f, 0.12f, Swatch.Yellow);
                Strip(paint, a + up, b + up, ra, rb, 0.32f, 0.12f, Swatch.Yellow);
                Strip(paint, a + up, b + up, ra, rb, -half + 0.6f, 0.16f, Swatch.White);
                Strip(paint, a + up, b + up, ra, rb, half - 0.6f, 0.16f, Swatch.White);
                if (i % 2 == 0)
                {
                    Strip(paint, a + up, b + up, ra, rb, -half * 0.48f, 0.14f, Swatch.White);
                    Strip(paint, a + up, b + up, ra, rb, half * 0.48f, 0.14f, Swatch.White);
                }
            }
            else if (i % 2 == 0) Strip(paint, a + up, b + up, ra, rb, 0f, 0.18f, Swatch.Yellow);
        }

        /// <summary>A dirt road: narrow, two ruts, and wider where it leaves the highway.</summary>
        private static void DirtPiece(WildRoad road, int i, Vector3 a, Vector3 b, float before, ChunkBuilder surface, ChunkBuilder paint)
        {
            Vector3 ra = road.Right(i), rb = road.Right(i + 1), middle = (a + b) * 0.5f, up = Vector3.up * 0.03f;
            float Wide(int k, float from) => road.Half * (1f + Mathf.Clamp01(1f - from / 13f) * 1.1f) + (WorldMap.Hash(road.Points[k].x, road.Points[k].z) - 0.5f) * 0.7f;
            float ha = Wide(i, before), hb = Wide(i + 1, before + (b - a).magnitude);
            surface.Quad(a - ra * ha, b - rb * hb, b + rb * hb, a + ra * ha, WorldMap.DirtRoad(middle, false));
            Biome biome = WorldMap.BiomeAt(a);
            Swatch verge = biome == Biome.Desert ? Swatch.Sand : biome == Biome.Snow ? Swatch.Snow : biome == Biome.Forest ? Swatch.Moss : Swatch.Leaf2;
            Vector3 down = Vector3.down * 1.5f;
            surface.Quad(a - ra * (ha + 3.6f) + down, b - rb * (hb + 3.6f) + down, b - rb * hb, a - ra * ha, verge);
            surface.Quad(a + ra * ha, b + rb * hb, b + rb * (hb + 3.6f) + down, a + ra * (ha + 3.6f) + down, verge);
            Swatch rut = WorldMap.DirtRoad(middle, true);
            Strip(paint, a + up, b + up, ra, rb, -0.95f, 0.5f, rut);
            Strip(paint, a + up, b + up, ra, rb, 0.95f, 0.5f, rut);
        }

        /// <summary>The round place in front of a lonely house.</summary>
        private static void Yard(Homestead home, ChunkBuilder surface)
        {
            Biome biome = home.Track.Biome;
            Swatch verge = biome == Biome.Desert ? Swatch.Sand : biome == Biome.Snow ? Swatch.Snow : biome == Biome.Forest ? Swatch.Moss : Swatch.Leaf2;
            Vector3 centre = home.Yard + Vector3.up * 0.012f;
            for (int n = 0; n < 14; n++)
            {
                Vector3 Rim(int k, float radius, float drop) => centre + new Vector3(Mathf.Cos(k * Mathf.PI / 7f) * radius, -drop, Mathf.Sin(k * Mathf.PI / 7f) * radius);
                surface.Quad(centre, Rim(n + 1, WorldMap.YardRadius, 0f), Rim(n, WorldMap.YardRadius, 0f), centre, WorldMap.DirtRoad(centre, false));
                surface.Quad(Rim(n + 1, WorldMap.YardRadius, 0f), Rim(n + 1, WorldMap.YardRadius + 4f, 1.6f), Rim(n, WorldMap.YardRadius + 4f, 1.6f), Rim(n, WorldMap.YardRadius, 0f), verge);
            }
        }

        private const float Walk = 2.2f;

        /// <summary>Zebra stripes where a street meets a junction.</summary>
        private static void Crossing(WildRoad road, Vector3 a, Vector3 b, float before, ChunkBuilder paint)
        {
            float length = (b - a).magnitude;
            foreach (float at in new[] { 13.5f, road.Length - 13.5f })
            {
                if (at < before || at >= before + length) continue;
                Vector3 way = (b - a) / length, right = Vector3.Cross(Vector3.up, way).normalized, middle = a + way * (at - before) + Vector3.up * 0.075f;
                for (float x = -road.Half + 1f; x < road.Half - 0.4f; x += 1.7f)
                    paint.Quad(middle + right * (x - 0.4f) - way * 1.4f, middle + right * (x - 0.4f) + way * 1.4f, middle + right * (x + 0.4f) + way * 1.4f, middle + right * (x + 0.4f) - way * 1.4f, Swatch.White);
            }
        }

        /// <summary>The lane the speed camera watches is marked, so everybody knows where to put their foot down.</summary>
        private static void TrapLane(Place trap, ChunkBuilder paint)
        {
            Quaternion turn = Quaternion.Euler(0f, trap.Yaw, 0f);
            WildRoad road = WorldMap.Roads.Find(r => r.Points.Exists(p => (p - trap.Position).sqrMagnitude < 49f));
            if (road == null) return;
            Vector3 At(float x, float z)
            {
                Vector3 flat = trap.Position + turn * new Vector3(x, 0f, z);
                // On a slope the paint has to follow the road.
                int near = 0;
                for (int i = 1; i + 1 < road.Points.Count; i++) if ((road.Points[i] - flat).sqrMagnitude < (road.Points[near] - flat).sqrMagnitude) near = i;
                int other = Vector3.Dot(flat - road.Points[near], road.Along(near)) > 0f ? near + 1 : near - 1;
                Vector3 p = road.Points[near], piece = road.Points[Mathf.Clamp(other, 0, road.Points.Count - 1)] - p;
                float t = piece.sqrMagnitude < 0.01f ? 0f : Mathf.Clamp01(Vector3.Dot(flat - p, piece) / piece.sqrMagnitude);
                return new Vector3(flat.x, p.y + piece.y * t + 0.05f, flat.z);
            }
            const float inner = WorldMap.TrapInner + 0.15f, outer = WorldMap.TrapOuter - 0.75f;
            for (float z = -16f; z <= 0.1f; z += 4f) paint.Quad(At(inner, z - 0.45f), At(inner, z + 0.45f), At(outer, z + 0.45f), At(outer, z - 0.45f), z > -1f ? Swatch.Red : Swatch.White);
        }

        private static void Strip(ChunkBuilder paint, Vector3 a, Vector3 b, Vector3 ra, Vector3 rb, float offset, float width, Swatch colour) =>
            paint.Quad(a + ra * (offset - width * 0.5f), b + rb * (offset - width * 0.5f), b + rb * (offset + width * 0.5f), a + ra * (offset + width * 0.5f), colour);

        private static readonly float[] BeamHeights = { 0.42f, 0.84f };
        /// <summary>The front of a crash barrier, from the bottom up.</summary>
        private static readonly Vector2[] Fold = { new Vector2(0.1f, 0.4f), new Vector2(0f, 0.47f), new Vector2(0f, 0.55f), new Vector2(0.1f, 0.63f), new Vector2(0f, 0.71f), new Vector2(0f, 0.79f), new Vector2(0.1f, 0.86f) };

        /// <summary>Deck, railings and pillars. The desert gets red steel, the forest gets timber.</summary>
        private static void BridgePiece(WildRoad road, int i, Vector3 a, Vector3 b, ChunkBuilder solid, ChunkBuilder walls)
        {
            Vector3 ra = road.Right(i), rb = road.Right(i + 1);
            Biome biome = WorldMap.BiomeAt(a);
            Swatch rail = biome == Biome.Desert ? Swatch.RedRock : biome == Biome.Home ? Swatch.Accent : Swatch.Wood, deck = biome == Biome.Desert || biome == Biome.Home ? Swatch.Concrete : Swatch.Bark;
            float half = road.Half;
            Vector3 low = Vector3.down * 1.3f;
            solid.Quad(a + ra * half + low, b + rb * half + low, b - rb * half + low, a - ra * half + low, deck);
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 ea = a + ra * (half * side), eb = b + rb * (half * side);
                // A strip along the bridge between two spots of its cross-section: metres outwards and metres up.
                void Strip(ChunkBuilder into, float x0, float y0, float x1, float y1, Swatch colour)
                {
                    Vector3 p0 = ea + ra * (x0 * side) + Vector3.up * y0, q0 = eb + rb * (x0 * side) + Vector3.up * y0;
                    Vector3 p1 = ea + ra * (x1 * side) + Vector3.up * y1, q1 = eb + rb * (x1 * side) + Vector3.up * y1;
                    if (side < 0) into.Quad(p0, p1, q1, q0, colour); else into.Quad(q0, q1, p1, p0, colour);
                }
                Strip(walls, 0f, -0.1f, 0f, 1.15f, rail);
                Strip(walls, 0f, 1.15f, 0.45f, 1.15f, rail);
                Strip(walls, 0.45f, 1.15f, 0.45f, -1.3f, rail);
                Swatch shade = biome == Biome.Desert ? Swatch.RedRockDark : biome == Biome.Home ? Swatch.TrimDark : Swatch.Bark;
                // A concrete kerb carries everything.
                Strip(solid, 0f, 0f, 0.05f, 0.24f, Swatch.Concrete);
                Strip(solid, 0.05f, 0.24f, 0.45f, 0.24f, Swatch.TrimLight);
                Strip(solid, 0.45f, 0.24f, 0.45f, -1.3f, deck);
                if (biome == Biome.Forest || biome == Biome.Snow)
                {
                    // Two timber beams, with a light upper edge.
                    foreach (float y in BeamHeights)
                    {
                        Strip(solid, 0.04f, y, 0.04f, y + 0.24f, rail);
                        Strip(solid, 0.04f, y + 0.24f, 0.2f, y + 0.24f, biome == Biome.Snow ? Swatch.Snow : Swatch.Packed);
                        Strip(solid, 0.2f, y + 0.24f, 0.2f, y, shade);
                    }
                }
                else
                {
                    // Steel crash barrier: the folded W shape catches the light in stripes, front and back.
                    for (int k = 0; k + 1 < Fold.Length; k++) Strip(solid, Fold[k].x, Fold[k].y, Fold[k + 1].x, Fold[k + 1].y, k % 2 == 0 ? Swatch.Metal : k == 3 ? Swatch.Concrete : Swatch.TrimLight);
                    Strip(solid, 0.17f, 0.86f, 0.17f, 0.4f, shade);
                    Strip(solid, 0.1f, 1.0f, 0.1f, 1.1f, rail); // painted handrail on top
                    Strip(solid, 0.1f, 1.1f, 0.24f, 1.1f, rail);
                    Strip(solid, 0.24f, 1.1f, 0.24f, 1.0f, shade);
                }
                float length = (b - a).magnitude;
                int posts = Mathf.Max(1, Mathf.RoundToInt(length / 3.2f));
                Vector3 way = (b - a) / length;
                for (int k = 0; k < posts; k++)
                {
                    Vector3 foot0 = Vector3.Lerp(ea, eb, (k + 0.5f) / posts) + ra * (0.29f * side);
                    Vector3 w = way * 0.09f, o = ra * (0.11f * side), tall = Vector3.up * 1.16f, low0 = Vector3.up * 0.22f;
                    void Face(Vector3 p, Vector3 q, Swatch colour) { if (side < 0) solid.Quad(p + low0, p + tall, q + tall, q + low0, colour); else solid.Quad(q + low0, q + tall, p + tall, p + low0, colour); }
                    Face(foot0 - w - o, foot0 + w - o, shade);
                    Face(foot0 + w - o, foot0 + w + o, rail);
                    Face(foot0 + w + o, foot0 - w + o, shade);
                    Face(foot0 - w + o, foot0 - w - o, rail);
                    // Every second post has a reflector for the driver.
                    if (k % 2 != 0) continue;
                    Vector3 lamp = Vector3.Lerp(ea, eb, (k + 0.5f) / posts) + ra * (0.03f * side) + Vector3.up * 0.9f, lw = way * 0.09f, lh = Vector3.up * 0.12f;
                    if (side < 0) solid.Quad(lamp - lw, lamp - lw + lh, lamp + lw + lh, lamp + lw, Swatch.Orange); else solid.Quad(lamp + lw, lamp + lw + lh, lamp - lw + lh, lamp - lw, Swatch.Orange);
                }
                if (i % 4 != 0) continue;
                // A pillar down to the ground.
                Vector3 foot = a + ra * ((half - 1.6f) * side);
                float ground = WorldMap.Height(foot.x, foot.z) - 1f, drop = foot.y - 1.3f - ground;
                if (drop < 1f) continue;
                Vector3 along = road.Along(i) * 0.7f, across = ra * 0.7f, bottom = new Vector3(foot.x, ground, foot.z), head = foot + low;
                Vector3[] ring = { -along - across, along - across, along + across, -along + across };
                for (int k = 0; k < 4; k++)
                {
                    Vector3 u = ring[k], v = ring[(k + 1) % 4];
                    solid.Quad(bottom + v, head + v, head + u, bottom + u, deck);
                }
            }
        }

        // ---- things on the ground ----

        private sealed class Kind { public string Mesh; public float Weight, Radius, Height, Room; public bool Smash; public float Low = 0.8f, High = 1.25f; }

        private static readonly Kind[] DesertThings =
        {
            new Kind { Mesh = "P_Saguaro", Weight = 5, Smash = true, Room = 2 }, new Kind { Mesh = "P_SaguaroTall", Weight = 3, Smash = true, Room = 2 }, new Kind { Mesh = "P_SaguaroYoung", Weight = 3, Smash = true, Room = 1 },
            new Kind { Mesh = "P_BarrelCactus", Weight = 4, Smash = true, Room = 1 }, new Kind { Mesh = "P_PricklyPear", Weight = 3, Smash = true, Room = 1 }, new Kind { Mesh = "P_Agave", Weight = 3, Smash = true, Room = 1 },
            new Kind { Mesh = "P_Tumbleweed", Weight = 2, Smash = true, Room = 1 }, new Kind { Mesh = "R_RedBoulder", Weight = 4, Radius = 1.2f, Height = 2, Room = 3, High = 2.2f }, new Kind { Mesh = "T_DeadTree", Weight = 1.5f, Radius = 0.4f, Height = 5, Room = 2 },
            new Kind { Mesh = "R_Hoodoo", Weight = 0.7f, Radius = 2.2f, Height = 11, Room = 9, High = 1.6f }, new Kind { Mesh = "R_HoodooShort", Weight = 0.8f, Radius = 2.2f, Height = 6, Room = 7, High = 1.5f }
        };
        private static readonly Kind[] ForestThings =
        {
            new Kind { Mesh = "T_BigPine", Weight = 9, Radius = 0.5f, Height = 7, Room = 3, High = 1.4f }, new Kind { Mesh = "T_Spruce", Weight = 7, Radius = 0.4f, Height = 5, Room = 2.5f }, new Kind { Mesh = "T_Redwood", Weight = 1.6f, Radius = 1.5f, Height = 14, Room = 5, Low = 0.75f, High = 1.1f },
            new Kind { Mesh = "T_GreatOak", Weight = 2.5f, Radius = 0.9f, Height = 5, Room = 5 }, new Kind { Mesh = "T_Birch", Weight = 3, Radius = 0.4f, Height = 5, Room = 2 }, new Kind { Mesh = "T_AutumnBirch", Weight = 2, Radius = 0.4f, Height = 5, Room = 2 },
            new Kind { Mesh = "R_Boulder", Weight = 2, Radius = 1.2f, Height = 2, Room = 3, High = 1.8f }, new Kind { Mesh = "T_Stump", Weight = 1.5f, Radius = 0.6f, Height = 1, Room = 1 }, new Kind { Mesh = "P_Bush", Weight = 3, Smash = true, Room = 1 }
        };
        private static readonly Kind[] SnowThings =
        {
            new Kind { Mesh = "T_SnowPine", Weight = 8, Radius = 0.5f, Height = 7, Room = 3, High = 1.35f }, new Kind { Mesh = "T_SnowSpruce", Weight = 7, Radius = 0.4f, Height = 5, Room = 2.5f }, new Kind { Mesh = "T_FrostTree", Weight = 1.5f, Radius = 0.4f, Height = 5, Room = 2 },
            new Kind { Mesh = "R_SnowBoulder", Weight = 3, Radius = 1.2f, Height = 2, Room = 3, High = 2.2f }, new Kind { Mesh = "R_IceCrystals", Weight = 0.9f, Radius = 1.4f, Height = 3, Room = 3 }
        };
        private static readonly Kind[] HomeThings =
        {
            new Kind { Mesh = "T_BigPine", Weight = 3, Radius = 0.5f, Height = 7, Room = 3 }, new Kind { Mesh = "T_GreatOak", Weight = 2, Radius = 0.9f, Height = 5, Room = 5 }, new Kind { Mesh = "T_Birch", Weight = 3, Radius = 0.4f, Height = 5, Room = 2 },
            new Kind { Mesh = "R_Boulder", Weight = 1.5f, Radius = 1.2f, Height = 2, Room = 3 }, new Kind { Mesh = "P_Bush", Weight = 2, Smash = true, Room = 1 }
        };

        private void BuildDetail(Tile tile)
        {
            ChunkBuilder big = new ChunkBuilder(), houses = null;
            bool any = false;
            // Everything that can be blown away has its own colliders and shares a mesh with the others of its kind.
            GameObject Standing(string model, Vector3 position, float yaw, int variant)
            {
                houses ??= new ChunkBuilder();
                tile.Houses ??= new CityBuilder.BuildingGroup();
                houses.Add(CityKit.Get(model), position, Quaternion.Euler(0f, yaw, 0f), variant);
                GameObject walls = new GameObject(model);
                walls.transform.SetParent(tile.Go.transform, false);
                tile.Houses.Buildings.Add(new CityBuilder.Building { Name = model, Position = position, Yaw = yaw, Variant = variant, Collider = walls });
                return walls;
            }
            GameObject solid = new GameObject("Solid");
            solid.transform.SetParent(tile.Go.transform, false);

            foreach (WildHouse house in WorldMap.Houses)
            {
                if (!Owns(tile, house.Position)) continue;
                Mesh mesh = CityKit.Get(house.Model);
                bool kit = house.Model[0] == 'B';
                GameObject walls = Standing(house.Model, house.Position, house.Yaw, kit ? house.Variant : 0);
                if (ShopFront.Attach(walls, house.Model, house.Position, house.Yaw)) continue;
                if (MoreModels.Hull(house.Model) is Bounds hull) { Box(walls, house.Position, house.Yaw, hull.center, hull.size); continue; }
                Box(walls, house.Position, house.Yaw, new Vector3(mesh.bounds.center.x, mesh.bounds.center.y, kit ? -0.5f : 0f),
                    new Vector3(mesh.bounds.size.x - 0.8f, mesh.bounds.size.y, Mathf.Min(mesh.bounds.size.z - 1f, kit ? 9f : 9.4f)));
            }
            foreach (WildSign sign in WorldMap.Signs)
            {
                if (!Owns(tile, sign.Position)) continue;
                if (sign.Model.StartsWith("G_Welcome"))
                {
                    Box(Standing(sign.Model, sign.Position, sign.Yaw, 0), sign.Position, sign.Yaw, new Vector3(0f, 1.5f, 0f), new Vector3(11f, 5f, 1.2f));
                    continue;
                }
                any = true;
                Quaternion turn = Quaternion.Euler(0f, sign.Yaw, 0f);
                big.Add(CityKit.Get(sign.Model), sign.Position, turn);
                if (sign.Model.StartsWith("G_To")) for (int side = -1; side <= 1; side += 2) Box(solid, sign.Position, sign.Yaw, new Vector3(side * 10.2f, 3f, 0f), new Vector3(0.6f, 8f, 0.6f));
            }
            foreach (WildThing thing in WorldMap.Things)
            {
                if (!Owns(tile, thing.Position)) continue;
                if (thing.Smash) { Put(tile, thing.Model, thing.Position, Quaternion.Euler(0f, thing.Yaw, 0f) * Vector3.forward); continue; }
                any = true;
                Mesh mesh = CityKit.Get(thing.Model);
                big.Add(mesh, thing.Position + Vector3.down * 0.05f, Quaternion.Euler(0f, thing.Yaw, 0f), 0, thing.Size);
                bool tree = thing.Model.StartsWith("T_") && thing.Model != "T_Stump";
                Box(solid, thing.Position, thing.Yaw, tree ? Vector3.up * 2f : mesh.bounds.center * thing.Size, tree ? new Vector3(1f, 4f, 1f) : mesh.bounds.size * (thing.Size * 0.85f));
            }
            foreach (Vector3 pump in WorldMap.Pumps)
            {
                if (!Owns(tile, pump)) continue;
                any = true;
                GameObject station = Standing("S_GasSmall", pump + Vector3.up * 0.05f, WorldMap.PumpYaw(pump), 0);
                float face = WorldMap.PumpYaw(pump) > 0f ? -1f : 1f;
                for (int side = -1; side <= 1; side += 2)
                    for (float d = -9f; d < 9f; d += 3f)
                    {
                        if (d < 6f) big.Flat(pump.x + side * 9f, pump.z + face * (d * 0.66f + 1.5f), 0.22f, 1.4f, pump.y + 0.05f, Swatch.Yellow);
                        big.Flat(pump.x + d + 1.5f, pump.z + side * 6f, 1.5f, 0.22f, pump.y + 0.05f, Swatch.Yellow);
                    }
                ShopFront.Attach(station, "S_GasSmall", pump + Vector3.up * 0.05f, WorldMap.PumpYaw(pump));
                Box(station, pump, WorldMap.PumpYaw(pump), new Vector3(0f, 1f, 1f), new Vector3(0.8f, 1.8f, 1f));
            }
            foreach (Place place in WorldMap.Places)
            {
                if (place.Model == null || !Owns(tile, place.Position)) continue;
                GameObject go = CityKit.Spawn(place.Model, 0, place.Position, Quaternion.Euler(0f, place.Yaw, 0f), tile.Go.transform);
                go.name = place.Name;
                if (place.Id == "giant") go.transform.localScale = Vector3.one * 1.7f;
                if (place.Id == "canyon") go.transform.localScale = Vector3.one * 1.6f;
                go.AddComponent<MeshCollider>();
                if (place.Id == "hoodoo")
                    for (int n = -1; n <= 1; n += 2)
                    {
                        Vector3 at = place.Position + new Vector3(n * 9f, 0f, 5f);
                        CityKit.Spawn(n < 0 ? "R_HoodooShort" : "R_Hoodoo", 0, new Vector3(at.x, WorldMap.Built(at.x, at.z), at.z), Quaternion.Euler(0f, n * 70f, 0f), tile.Go.transform).AddComponent<MeshCollider>();
                    }
            }

            if (houses != null)
            {
                tile.Houses.View = Keep(tile, houses.Spawn("Houses", tile.Go.transform, true, false));
                Towns.Add(tile.Houses);
            }
            if (any) Keep(tile, big.Spawn("Buildings", tile.Go.transform, true, false));
            Furnish(tile);
        }

        /// <summary>Lamps, benches, bins and parked cars along the streets of the towns, and marker posts along the highways.</summary>
        private void Furnish(Tile tile)
        {
            List<MarkerPosts.Post> posts = null;
            int items = Beamer.Core.GameSettings.StreetItems.Value;
            foreach (WildRoad road in WorldMap.Roads)
            {
                bool loose = road.Name == "Coyote Loop" || road.Name == "Timber Trail" || road.Name == "Glacier Rd";
                if (road.Dirt) continue;
                float travelled = 0f;
                for (int i = 0; i + 1 < road.Points.Count; i++)
                {
                    Vector3 a = road.Points[i];
                    float step = (road.Points[i + 1] - a).magnitude, before = travelled;
                    travelled += step;
                    if (!Owns(tile, a) || road.Bridge[i] || WorldMap.FromHome(a.x, a.z) < WorldMap.HomeHalf + 4f) continue;
                    Vector3 right = road.Right(i), along = road.Points[i + 1] - a;
                    if (road.Highway)
                    {
                        if (i % 4 != 0 || before < 16f || before > road.Length - 16f) continue;
                        for (int side = -1; side <= 1; side += 2)
                        {
                            Vector3 foot = a + right * (side * (road.Half + 1f));
                            if (WorldMap.RoadGap(foot.x, foot.z, road) > 4.5f) (posts ??= new List<MarkerPosts.Post>()).Add(new MarkerPosts.Post { Foot = foot + Vector3.down * 0.35f, Along = new Vector3(along.x, 0f, along.z).normalized }); // none in the mouth of a dirt road
                        }
                        continue;
                    }
                    if (before < 22f || before > road.Length - 24f) continue;
                    float dice = WorldMap.Hash(a.x, a.z), kerb = road.Half + Walk * 0.55f;
                    if (i % (loose ? 14 : 7) == 3)
                    {
                        float side = (i / 7) % 2 == 0 ? 1f : -1f;
                        Put(tile, "P_Lamp", a + right * (side * (road.Half + 0.5f)), -right * side);
                    }
                    else if (items > 0 && !loose && i % 3 == 1)
                    {
                        float side = dice < 0.5f ? 1f : -1f;
                        string[] things = road.Biome == Biome.Desert ? new[] { "P_Barrel", "P_Bench", "P_Crate", "P_Trash", "P_SaguaroYoung", "P_Mailbox" }
                            : road.Biome == Biome.Forest ? new[] { "P_Bench", "P_Mailbox", "P_Trash", "P_Bush", "P_Hydrant" } : new[] { "P_Trash", "P_Mailbox", "P_Bench", "P_Hydrant" };
                        Put(tile, things[(int)(WorldMap.Hash(a.z, a.x + 3f) * 0.999f * things.Length)], a + right * (side * kerb), -right * side);
                    }
                    if (traffic != null && !loose && i % 5 == 0 && dice > 0.45f && Beamer.Core.GameSettings.ParkedCars.Value == 1)
                    {
                        float side = WorldMap.Hash(a.x + 11f, a.z) < 0.5f ? 1f : -1f;
                        traffic.ParkInTown(a + along * 0.5f + right * (side * (road.Half - 0.7f)) + Vector3.up * 0.06f, Quaternion.LookRotation(along * side), tile.Go.transform);
                    }
                }
            }
            if (posts == null) return;
            GameObject row = new GameObject("Posts");
            row.transform.SetParent(tile.Go.transform, false);
            row.AddComponent<MarkerPosts>().Initialize(posts, car);
            Occlusion.Watch(row);
        }

        private static void Put(Tile tile, string model, Vector3 at, Vector3 facing)
        {
            facing.y = 0f;
            GameObject go = CityKit.Spawn(model, 0, at, Quaternion.LookRotation(facing), tile.Go.transform);
            go.layer = CityBuilder.PropLayer;
            go.AddComponent<SmashProp>().Setup(model);
        }

        private readonly List<Vector3> near = new List<Vector3>();

        /// <summary>Everything that plants have to keep clear of around this tile; Y is the room it needs.</summary>
        private void FindNeighbours(Tile tile)
        {
            near.Clear();
            void Add(Vector3 p, float room)
            {
                if (room > 0f && Gap(p, tile.X, tile.Z) < 40f) near.Add(new Vector3(p.x, room, p.z));
            }
            foreach (WildHouse house in WorldMap.Houses) Add(house.Position, 9f);
            foreach (Place place in WorldMap.Places) Add(place.Position, place.Clear);
            foreach (Vector3 pump in WorldMap.Pumps) Add(pump, 18f);
            foreach (WildSign sign in WorldMap.Signs) Add(sign.Position, 4f);
        }

        private void BuildNature(Tile tile)
        {
            // One mesh per quarter, so the camera can leave out the quarters it does not see.
            ChunkBuilder[] quarters = new ChunkBuilder[4];
            CityBuilder.BuildingGroup[] woods = new CityBuilder.BuildingGroup[4];
            GameObject solid = new GameObject("Trunks");
            solid.transform.SetParent(tile.Go.transform, false);
            FindNeighbours(tile);
            System.Random dice = tile.Dice ??= new System.Random(tile.X * 7919 + tile.Z * 104729 + 5);
            float R(float a, float b) => a + (float)dice.NextDouble() * (b - a);
            int items = Beamer.Core.GameSettings.StreetItems.Value, tries = items == 0 ? 22 : items == 1 ? 42 : 62; // in each helping
            List<Vector3> taken = tile.Taken ??= new List<Vector3>();
            for (int n = 0; n < tries; n++)
            {
                float x = (tile.X + (float)dice.NextDouble()) * TileSize, z = (tile.Z + (float)dice.NextDouble()) * TileSize;
                if (WorldMap.FromHome(x, z) < WorldMap.HomeHalf + 8f) continue;
                WorldMap.Weights(x, z, out float desert, out float forest, out float snow);
                float roll = (float)dice.NextDouble();
                Kind[] things = roll < desert ? DesertThings : roll < desert + forest ? ForestThings : roll < desert + forest + snow ? SnowThings : HomeThings;
                if ((things == DesertThings || things == HomeThings) && dice.NextDouble() < 0.42) continue; // open country
                float total = 0f;
                foreach (Kind k in things) total += k.Weight;
                float pick = (float)dice.NextDouble() * total;
                Kind kind = things[0];
                foreach (Kind k in things) { kind = k; pick -= k.Weight; if (pick <= 0f) break; }
                float gap = WorldMap.RoadGap(x, z);
                if (gap < 5f + kind.Room) continue;
                if (kind.Smash && gap > 90f && dice.NextDouble() < 0.6) continue; // small things matter most where people drive
                if (WorldMap.Water(x, z) != WorldMap.NoWater || WorldMap.BiomeAt(new Vector3(x, 0f, z)) == Biome.Snow && WorldMap.Ground(x, z, 0f, 0f) is Swatch.Ice) continue;
                Vector3 at = new Vector3(x, 0f, z);
                if (Crowded(at, kind.Room, taken)) continue;
                if (WorldMap.Steep(x, z) > 0.62f) continue;
                at.y = WorldMap.Built(x, z) - 0.12f;
                taken.Add(new Vector3(x, kind.Room, z));
                float size = R(kind.Low, kind.High), yaw = R(0f, 360f);
                if (kind.Smash)
                {
                    GameObject go = CityKit.Spawn(kind.Mesh, 0, at, Quaternion.Euler(0f, yaw, 0f), tile.Go.transform);
                    go.layer = CityBuilder.PropLayer;
                    go.AddComponent<SmashProp>().Setup(kind.Mesh);
                    continue;
                }
                int quarter = (x > (tile.X + 0.5f) * TileSize ? 1 : 0) + (z > (tile.Z + 0.5f) * TileSize ? 2 : 0);
                (quarters[quarter] ??= new ChunkBuilder()).Add(CityKit.Get(kind.Mesh), at, Quaternion.Euler(0f, yaw, 0f), 0, size);
                (woods[quarter] ??= new CityBuilder.BuildingGroup { Scenery = true }).Buildings.Add(new CityBuilder.Building { Name = kind.Mesh, Position = at, Yaw = yaw, Size = size });
                CapsuleCollider trunk = solid.AddComponent<CapsuleCollider>();
                trunk.radius = kind.Radius * size;
                trunk.height = Mathf.Max(kind.Height * size, trunk.radius * 2f);
                trunk.center = at + Vector3.up * (trunk.height * 0.5f - 0.4f);
            }
            for (int i = 0; i < quarters.Length; i++)
            {
                if (quarters[i] == null) continue;
                woods[i].View = Keep(tile, quarters[i].Spawn("Scenery", tile.Go.transform, true, false));
                tile.Woods.Add(woods[i]);
                Towns.Add(woods[i]);
            }
        }

        private bool Crowded(Vector3 at, float room, List<Vector3> taken)
        {
            float Square(Vector3 p) => (p.x - at.x) * (p.x - at.x) + (p.z - at.z) * (p.z - at.z);
            foreach (Vector3 other in taken) if (Square(other) < (other.y + room) * (other.y + room)) return true;
            foreach (Vector3 other in near) if (Square(other) < (other.y + room) * (other.y + room)) return true;
            return false;
        }

        private static void Box(GameObject parent, Vector3 position, float yaw, Vector3 centre, Vector3 size)
        {
            GameObject go = new GameObject("Box");
            go.transform.SetParent(parent.transform, false);
            go.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            BoxCollider box = go.AddComponent<BoxCollider>();
            box.center = centre;
            box.size = size;
        }
    }
}
