using System.Collections.Generic;
using UnityEngine;

namespace Beamer.World
{
    /// <summary>
    /// What keeps the player out of a far city at first: a sandstorm, a blown up road or an avalanche. Only something to look at,
    /// the director keeps the car out.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // statics are reset by hand at start-up
    public sealed class CityWall : MonoBehaviour
    {
        /// <summary>Where a road runs into the wall, on the outside and facing the city.</summary>
        public readonly struct Gate
        {
            public readonly Vector3 Position;
            public readonly Quaternion Turn;
            public Gate(Vector3 position, Quaternion turn) { Position = position; Turn = turn; }
        }

        private const float Outside = 15f;

        private static readonly List<CityWall> all = new List<CityWall>();

        /// <summary>Metres outside the ring where the obstacle begins: the snow lies in front of it.</summary>
        public float Edge => Town.Id == "peak" ? 9f : 0f;
        /// <summary>Set by the director: nobody gets through at the moment.</summary>
        public bool Shut { get; set; }

        /// <summary>Whether somebody driving from one spot to the other would run into a closed wall, from either side.</summary>
        public static bool Between(Vector3 from, Vector3 to)
        {
            foreach (CityWall wall in all)
            {
                if (!wall.Shut) continue;
                float a = wall.Away(from) - wall.Radius, b = wall.Away(to) - wall.Radius, outer = wall.Edge + 9f;
                if (a >= outer && b < outer || a <= -14f && b > -14f) return true;
            }
            return false;
        }

        /// <summary>True for a spot in the snow, the storm or the crater itself.</summary>
        public static bool Buried(Vector3 p)
        {
            foreach (CityWall wall in all)
            {
                float away = wall.Away(p) - wall.Radius;
                if (wall.Shut && away > -16f && away < wall.Edge + 12f) return true;
            }
            return false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => all.Clear();

        private readonly List<Mesh> meshes = new List<Mesh>();
        private readonly List<(Transform Part, float Speed)> storm = new List<(Transform, float)>();
        private readonly List<Vector3> fires = new List<Vector3>();
        private Transform look;
        private float fireTimer, blastTimer;

        /// <summary>1 while the way is blocked, going down to 0 while it is being cleared.</summary>
        public float Block { get; private set; } = 1f;
        public bool Clearing { get; private set; }
        /// <summary>What happened to this city: headline, story, who can help, and the news when it is over.</summary>
        public (string Title, string Story, string Help, string Over) Tale => Town.Id == "mesa"
            ? ("THE GREAT SANDSTORM", "Nobody has seen " + Town.Name + " for weeks. The storm has to pass first.", "call the storm chasers", "The storm is gone. The town is digging itself out.")
            : Town.Id == "bay"
            ? ("THE TANKER BLAST", "A fuel truck blew up and took the roads to " + Town.Name + " with it.", "pay the road crew", "The road crew is done. Fresh asphalt all the way in.")
            : ("THE AVALANCHE", "Half a mountain came down around " + Town.Name + ".", "send in the blasting team", "The snow is blown away. The pass is open.");

        public Town Town { get; private set; }
        public float Radius { get; private set; }
        public readonly List<Gate> Gates = new List<Gate>();

        public static CityWall Create(Transform parent, Town town)
        {
            CityWall wall = new GameObject(town.Name + " Wall").AddComponent<CityWall>();
            wall.transform.SetParent(parent, false);
            wall.Town = town;
            wall.Radius = town.Wall;
            all.Add(wall);
            foreach (WildRoad road in WorldMap.Roads) wall.FindGates(road);
            return wall;
        }

        private float Away(Vector3 p) => new Vector2(p.x - Town.Centre.x, p.z - Town.Centre.z).magnitude;

        private void FindGates(WildRoad road)
        {
            for (int i = 0; i + 1 < road.Points.Count; i++)
            {
                float a = Away(road.Points[i]) - Radius, b = Away(road.Points[i + 1]) - Radius;
                if (a > 0f == b > 0f) continue;
                Vector3 inward = (a > 0f ? 1f : -1f) * road.Along(i);
                Vector3 p = Vector3.Lerp(road.Points[i], road.Points[i + 1], a / (a - b)) - inward * Outside + Vector3.Cross(Vector3.up, inward) * road.Half * 0.5f;
                p.y = WorldMap.Surface(p.x, p.z) + 0.15f;
                Gates.Add(new Gate(p, Quaternion.LookRotation(inward)));
            }
        }

        /// <summary>The way in that is closest to a spot.</summary>
        public Gate Nearest(Vector3 p)
        {
            Gate best = Gates[0];
            foreach (Gate gate in Gates) if ((gate.Position - p).sqrMagnitude < (best.Position - p).sqrMagnitude) best = gate;
            return best;
        }

        public void Show(bool visible)
        {
            if (visible && look == null) Build();
            if (look != null && gameObject.activeSelf != visible) gameObject.SetActive(visible);
        }

        /// <summary>Help is on its way: the storm dies down, the crew fills the crater, the snow is blown up.</summary>
        public void Clear(Vector3 player)
        {
            if (look == null) Build();
            Clearing = true;
            blastTimer = 0.9f;
            beeps = 0;
            if (Town.Id == "peak") return; // the charges go off first
            if (Town.Id == "mesa") CityClearing.BlowAway(sand, storm.ConvertAll(s => s.Part), look.position);
            else
            {
                Site best = sites[0];
                foreach (Site site in sites) if ((site.Centre - player).sqrMagnitude < (best.Centre - player).sqrMagnitude) best = site;
                CityClearing.Repair(best, panels);
                Block = 0f;
            }
            look.gameObject.SetActive(false);
        }

        /// <summary>Everything at one crater, so that it can be taken apart piece by piece.</summary>
        public sealed class Site
        {
            public Vector3 Centre, Crane, Digger;
            public Quaternion Turn;
            public readonly List<SnowBurst.Lump> Slabs = new List<SnowBurst.Lump>(), Wreck = new List<SnowBurst.Lump>(), Heaps = new List<SnowBurst.Lump>();
        }

        private readonly List<Site> sites = new List<Site>();
        /// <summary>The fence: the foot of every panel, and where the next one stands.</summary>
        private readonly List<(Vector3 From, Vector3 To)> panels = new List<(Vector3, Vector3)>();
        private readonly List<(int Ring, SnowBurst.Lump Block)> sand = new List<(int, SnowBurst.Lump)>();

        private int beeps;
        private readonly List<SnowBurst.Lump> lumps = new List<SnowBurst.Lump>();

        private void Update()
        {
            float dt = Time.deltaTime;
            if (Clearing && Block > 0f && Town.Id == "peak") { Detonate(dt); return; }
            foreach ((Transform part, float speed) in storm) part.Rotate(0f, speed * dt, 0f, Space.World);
            if (Clearing && Block > 0f)
            {
                Block = Mathf.Max(0f, Block - dt / 4.5f); // only the dust in the air
                return;
            }
            UnityEngine.Camera camera = UnityEngine.Camera.main;
            if (camera == null || fires.Count == 0) return;
            Vector3 eye = camera.transform.position;
            fireTimer -= dt;
            if (fireTimer <= 0f)
            {
                fireTimer = 0.13f;
                foreach (Vector3 spot in fires)
                {
                    if ((spot - eye).sqrMagnitude > 200f * 200f) continue;
                    if (Town.Id == "bay")
                    {
                        Beamer.Effects.Fx.Fire(spot + Random.insideUnitSphere * 1.2f, Vector3.up * 3f, 1.6f);
                        Beamer.Effects.Fx.Smoke(spot + Vector3.up * 3f, new Vector3(1.4f, 5f, 0.4f), 4.6f, new Color(0.13f, 0.13f, 0.14f, 0.5f));
                    }
                }
            }
        }

        /// <summary>Two beeps, one bang, and the way is free: all of the snow goes up at once.</summary>
        private void Detonate(float dt)
        {
            blastTimer -= dt;
            if (beeps < 2 && blastTimer < 0.6f - beeps * 0.3f) { beeps++; Beamer.Effects.CarAudio.Beep(); }
            if (blastTimer > 0f) return;
            Block = 0f;
            UnityEngine.Camera camera = UnityEngine.Camera.main;
            Vector3 eye = camera != null ? camera.transform.position : Town.Centre;
            SnowBurst.Create(lumps, eye, fires);
            foreach (Vector3 spot in fires)
            {
                if ((spot - eye).sqrMagnitude > 320f * 320f) continue;
                for (int i = 0; i < 5; i++)
                {
                    Vector3 at = spot + new Vector3(Random.Range(-11f, 11f), 1f, Random.Range(-9f, 9f));
                    Beamer.Effects.Fx.Explosion(at, 1.8f);
                    Beamer.Effects.Fx.Chips(at, Vector3.up * 14f, new Color(0.93f, 0.96f, 1f), 30);
                    Beamer.Effects.Fx.Smoke(at + Vector3.up * 2f, Random.insideUnitSphere * 7f + Vector3.up * 5f, 7f, new Color(0.95f, 0.97f, 1f, 0.6f));
                }
                Beamer.Effects.CarAudio.Boom(Mathf.Clamp01(1.1f - (spot - eye).magnitude / 260f));
            }
        }

        // ---- what it looks like ----

        private static float Luck(int n, int salt) => Mathf.Repeat(Mathf.Sin(n * 12.9898f + salt * 78.233f) * 43758.547f, 1f);

        private Vector3 Ring(float degrees, float radius)
        {
            float a = degrees * Mathf.Deg2Rad, x = Town.Centre.x + Mathf.Cos(a) * radius, z = Town.Centre.z + Mathf.Sin(a) * radius;
            return new Vector3(x, WorldMap.Surface(x, z), z);
        }

        private void Build()
        {
            look = new GameObject("Look").transform;
            look.SetParent(transform, false);
            look.position = new Vector3(Town.Centre.x, Town.Level, Town.Centre.z);
            if (Town.Id == "mesa") BuildStorm();
            else if (Town.Id == "bay") BuildBlast();
            else BuildAvalanche();
        }

        private Transform Part(ChunkBuilder chunk, string label)
        {
            Mesh mesh = chunk.Build(label);
            meshes.Add(mesh);
            GameObject go = new GameObject(label);
            go.transform.SetParent(look, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = CityKit.Palette;
            return go.transform;
        }

        /// <summary>A box out of six quads. The last value tapers its top.</summary>
        internal static void Box(ChunkBuilder chunk, Vector3 middle, Vector3 size, Quaternion turn, Swatch color, float top = 1f)
        {
            Vector3 P(int x, int y, int z) => middle + turn * new Vector3(x * size.x * 0.5f * (y > 0 ? top : 1f), y * size.y * 0.5f, z * size.z * 0.5f * (y > 0 ? top : 1f));
            chunk.Quad(P(-1, 1, -1), P(-1, 1, 1), P(1, 1, 1), P(1, 1, -1), color);
            chunk.Quad(P(-1, -1, 1), P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), color);
            chunk.Quad(P(-1, -1, -1), P(-1, 1, -1), P(1, 1, -1), P(1, -1, -1), color);
            chunk.Quad(P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1), P(-1, -1, 1), color);
            chunk.Quad(P(-1, -1, 1), P(-1, 1, 1), P(-1, 1, -1), P(-1, -1, -1), color);
            chunk.Quad(P(1, -1, -1), P(1, 1, -1), P(1, 1, 1), P(1, -1, 1), color);
        }

        /// <summary>Four rings of tumbling blocks of sand that chase each other around the town.</summary>
        private void BuildStorm()
        {
            for (int ring = 0; ring < 4; ring++)
            {
                ChunkBuilder chunk = new ChunkBuilder();
                int count = 64 - ring * 6;
                for (int i = 0; i < count; i++)
                {
                    float a = (i + Luck(i, ring) * 0.8f) * 360f / count * Mathf.Deg2Rad, size = 13f + Luck(i, ring + 9) * 13f;
                    // Nothing low reaches out over the road where the car stops; higher up the wall of sand leans outwards.
                    float far = Radius - 4f - size - Luck(i, ring + 20) * 5f + ring * 5f, high = ring * 14f + Luck(i, ring + 31) * 12f;
                    Swatch color = Luck(i, ring + 40) < 0.4f ? Swatch.SandDark : Luck(i, ring + 41) < 0.8f ? Swatch.Sand : Swatch.Adobe;
                    SnowBurst.Lump block = new SnowBurst.Lump { Position = new Vector3(Mathf.Cos(a) * far, high, Mathf.Sin(a) * far), Size = new Vector3(size * 1.5f, size, size), Turn = Quaternion.Euler(Luck(i, 5) * 40f, -a * Mathf.Rad2Deg + 90f + Luck(i, 6) * 30f, Luck(i, 7) * 30f), Color = color };
                    Box(chunk, block.Position, block.Size, block.Turn, color);
                    sand.Add((ring, block));
                }
                storm.Add((Part(chunk, "Storm " + ring), 5f + ring * 2.6f));
            }
        }

        /// <summary>A building fence around the town, and at every road a crater with the wreck of the tanker, rubble and machines.</summary>
        private void BuildBlast()
        {
            Vector3 origin = look.position;
            ChunkBuilder fence = new ChunkBuilder();
            int count = Mathf.RoundToInt(Radius * Mathf.PI * 2f / 6f / 2f) * 2;
            for (int i = 0; i < count; i++)
            {
                Vector3 a = Ring(i * 360f / count, Radius) - origin, b = Ring((i + 1) * 360f / count, Radius) - origin, middle = (a + b) * 0.5f;
                panels.Add((a + origin, b + origin));
                Quaternion turn = Quaternion.LookRotation(b - a);
                float length = (b - a).magnitude;
                Box(fence, middle + Vector3.up * 1.5f, new Vector3(0.1f, 1.7f, length), turn, i % 2 == 0 ? Swatch.Orange : Swatch.White);
                Box(fence, a + Vector3.up * 1f, new Vector3(0.22f, 3.4f, 0.22f), turn, Swatch.Metal);
            }
            Part(fence, "Fence");
            foreach (Gate gate in Gates)
            {
                ChunkBuilder c = new ChunkBuilder();
                Vector3 centre = gate.Position + gate.Turn * new Vector3(-4f, 0f, Outside + 11f);
                Site site = new Site { Centre = centre, Turn = gate.Turn };
                sites.Add(site);
                void Put(List<SnowBurst.Lump> list, Vector3 at, Vector3 size, Quaternion turn, Swatch color, float top = 1f)
                {
                    Box(c, at, size, turn, color, top);
                    list.Add(new SnowBurst.Lump { Position = at + origin, Size = size, Turn = turn, Color = color });
                }
                Vector3 At(float x, float y, float z)
                {
                    Vector3 p = centre + gate.Turn * new Vector3(x, 0f, z);
                    p.y = WorldMap.Surface(p.x, p.z) + y;
                    return p - origin;
                }
                // The crater: a burnt star on the road, broken slabs of asphalt standing up around it.
                for (int i = 0; i < 12; i++)
                {
                    float a = i * 30f, r1 = 7f + Luck(i, 3) * 3f, r2 = 7f + Luck((i + 1) % 12, 3) * 3f;
                    Vector3 A(float deg, float r, float y) => At(Mathf.Sin(deg * Mathf.Deg2Rad) * r, y, Mathf.Cos(deg * Mathf.Deg2Rad) * r);
                    c.Quad(At(0f, 0.1f, 0f), A(a, r1, 0.09f), A(a + 30f, r2, 0.09f), At(0f, 0.1f, 0f), Swatch.Black);
                    c.Quad(At(0f, 0.13f, 0f), A(a, r1 * 0.55f, 0.12f), A(a + 30f, r2 * 0.55f, 0.12f), At(0f, 0.13f, 0f), Swatch.Bark);
                    Put(site.Slabs, A(a + 9f, 6.4f + Luck(i, 8) * 1.5f, 0.5f), new Vector3(2.6f + Luck(i, 4), 0.35f, 2f), gate.Turn * Quaternion.Euler(-38f - Luck(i, 5) * 25f, a + 9f, Luck(i, 6) * 24f - 12f), i % 3 == 0 ? Swatch.Concrete : Swatch.AsphaltForest);
                }
                // The burnt-out tanker lies across the road behind it.
                Quaternion wreck = gate.Turn * Quaternion.Euler(4f, 74f, 58f);
                Put(site.Wreck, At(1f, 1.7f, 9f), new Vector3(2.5f, 2.3f, 8f), wreck, Swatch.TrimDark, 0.82f);
                Put(site.Wreck, At(1f, 1.8f, 9f), new Vector3(2.56f, 0.5f, 8.1f), wreck, Swatch.Orange);
                Put(site.Wreck, At(-5.6f, 1.3f, 7.4f), new Vector3(2.4f, 2.5f, 2.3f), gate.Turn * Quaternion.Euler(0f, 40f, 82f), Swatch.Tyre, 0.8f);
                for (int i = 0; i < 4; i++) Put(site.Wreck, At(-1.4f + i * 1.9f, 0.5f, 6.5f + i * 0.4f), new Vector3(0.4f, 1f, 1f), gate.Turn * Quaternion.Euler(0f, 74f + i * 20f, i * 25f), Swatch.Black);
                // The road crew: an excavator, a crane, heaps of gravel, and barriers across the road.
                Digger(c, At(9.5f, 0f, -3f), gate.Turn * Quaternion.Euler(0f, -60f, 0f));
                Crane(c, At(-14f, 0f, 14f), gate.Turn);
                site.Digger = At(9.5f, 0f, -3f) + origin;
                site.Crane = At(-14f, 0f, 14f) + origin;
                Put(site.Heaps, At(-10f, 0.8f, -4f), new Vector3(5f, 2.2f, 4f), gate.Turn * Quaternion.Euler(0f, 20f, 0f), Swatch.RockDark, 0.25f);
                Put(site.Heaps, At(12f, 0.9f, 6f), new Vector3(6f, 2.6f, 5f), gate.Turn, Swatch.Dirt, 0.2f);
                Row(c, At, gate);
                Part(c, "Blast");
                fires.Add(centre + gate.Turn * new Vector3(1f, 1.5f, 9f));
            }
        }

        /// <summary>Barriers and cones in front of the mess.</summary>
        private static void Row(ChunkBuilder c, System.Func<float, float, float, Vector3> at, Gate gate)
        {
            for (int i = -2; i <= 2; i++) c.Add(CityKit.Get("P_Barrier"), at(i * 2.6f, 0f, -9.6f), gate.Turn);
            for (int i = -3; i <= 3; i++) c.Add(CityKit.Get("P_Cone"), at(i * 1.9f, 0f, -10.6f), gate.Turn);
        }

        internal static void Digger(ChunkBuilder c, Vector3 at, Quaternion turn)
        {
            void B(float x, float y, float z, float sx, float sy, float sz, float pitch, Swatch color, float top = 1f) => Box(c, at + turn * new Vector3(x, y, z), new Vector3(sx, sy, sz), turn * Quaternion.Euler(pitch, 0f, 0f), color, top);
            B(-1.1f, 0.45f, 0f, 0.6f, 0.9f, 3.6f, 0f, Swatch.Tyre, 0.85f);
            B(1.1f, 0.45f, 0f, 0.6f, 0.9f, 3.6f, 0f, Swatch.Tyre, 0.85f);
            B(0f, 1.5f, -0.5f, 2.4f, 1.2f, 2.8f, 0f, Swatch.Yellow);
            B(-0.55f, 2.6f, 0.2f, 1.2f, 1.3f, 1.3f, 0f, Swatch.Glass, 0.9f);
            B(-0.55f, 3.32f, 0.2f, 1.3f, 0.14f, 1.4f, 0f, Swatch.Yellow);
            B(0.5f, 3f, 2.3f, 0.42f, 0.5f, 3.6f, -38f, Swatch.Yellow);
            B(0.5f, 3f, 4.6f, 0.36f, 0.42f, 2.8f, 48f, Swatch.Yellow);
            B(0.5f, 1.6f, 5.4f, 1.1f, 0.9f, 0.9f, 20f, Swatch.TrimDark, 1.25f);
        }

        internal static void Crane(ChunkBuilder c, Vector3 at, Quaternion turn)
        {
            for (int i = 0; i < 9; i++) Box(c, at + Vector3.up * (1.2f + i * 2.4f), new Vector3(1.3f, 2.2f, 1.3f), turn, i % 2 == 0 ? Swatch.Yellow : Swatch.TrimDark);
            Box(c, at + turn * new Vector3(6f, 22.6f, 0f), new Vector3(22f, 0.9f, 0.9f), turn, Swatch.Yellow);
            Box(c, at + turn * new Vector3(-4.4f, 21.6f, 0f), new Vector3(2.4f, 2f, 1.6f), turn, Swatch.Concrete);
            Box(c, at + turn * new Vector3(0.9f, 21f, 0f), new Vector3(1.6f, 1.6f, 1.5f), turn, Swatch.Glass);
            Box(c, at + turn * new Vector3(14f, 16.5f, 0f), new Vector3(0.08f, 11.5f, 0.08f), turn, Swatch.Black);
            Box(c, at + turn * new Vector3(14f, 10.4f, 0f), new Vector3(3f, 0.7f, 2f), turn, Swatch.Concrete);
        }

        /// <summary>A long heap of snow, rock and broken trees, highest where the roads lead in.</summary>
        private void BuildAvalanche()
        {
            Vector3 origin = look.position;
            int parts = 8, each = 34;
            void Lump(ChunkBuilder c, Vector3 at, Vector3 size, Quaternion turn, Swatch color, float top)
            {
                Box(c, at, size, turn, color, top);
                lumps.Add(new SnowBurst.Lump { Position = at + origin, Size = size, Turn = turn, Color = color });
            }
            for (int part = 0; part < parts; part++)
            {
                ChunkBuilder c = new ChunkBuilder();
                for (int i = 0; i < each; i++)
                {
                    int n = part * each + i;
                    float a = (n + 0.5f) * 360f / (parts * each), size = 4.6f + Luck(n, 1) * 3.4f;
                    Vector3 p = Ring(a, Radius + 2.4f + Luck(n, 2) * 2.5f) - origin;
                    Quaternion turn = Quaternion.Euler(Luck(n, 3) * 24f - 12f, Luck(n, 4) * 360f, Luck(n, 5) * 24f - 12f);
                    Lump(c, p + Vector3.up * (size * 0.22f), new Vector3(size * 1.25f, size, size), turn, n % 4 == 0 ? Swatch.SnowShade : Swatch.Snow, 0.5f);
                    if (n % 3 == 0) Lump(c, p + new Vector3(Luck(n, 6) * 3f - 1.5f, size * 0.75f, 0f), Vector3.one * (size * 0.6f), Quaternion.Euler(Luck(n, 7) * 90f, Luck(n, 8) * 90f, 20f), n % 2 == 0 ? Swatch.Snow : Swatch.Ice, 0.7f);
                    if (n % 5 == 0) Lump(c, p + new Vector3(0f, 1.2f, 0f) + (p - new Vector3(0f, p.y, 0f)).normalized * 3f, Vector3.one * 2.2f, Quaternion.Euler(Luck(n, 9) * 90f, Luck(n, 10) * 90f, 0f), Swatch.Rock, 0.7f);
                    if (n % 7 != 0) continue;
                    Quaternion fallen = Quaternion.Euler(70f + Luck(n, 11) * 40f, Luck(n, 12) * 360f, 0f);
                    c.Add(CityKit.Get("T_SnowPine"), p + Vector3.up * 2.4f, fallen, 0, 0.8f);
                    lumps.Add(new SnowBurst.Lump { Position = p + origin + Vector3.up * 2.4f, Size = Vector3.one, Turn = fallen, Model = "T_SnowPine" });
                }
                Part(c, "Avalanche " + part);
            }
            foreach (Gate gate in Gates)
            {
                ChunkBuilder c = new ChunkBuilder();
                Vector3 centre = gate.Position + gate.Turn * new Vector3(-4f, 0f, Outside + 6f);
                Vector3 At(float x, float y, float z)
                {
                    Vector3 p = centre + gate.Turn * new Vector3(x, 0f, z);
                    p.y = WorldMap.Surface(p.x, p.z) + y;
                    return p - origin;
                }
                for (int i = 0; i < 16; i++)
                {
                    float size = 4f + Luck(i, 21) * 4f;
                    Lump(c, At(Luck(i, 22) * 22f - 11f, size * 0.25f, Luck(i, 23) * 11f - 2f), new Vector3(size * 1.3f, size, size * 1.1f), Quaternion.Euler(Luck(i, 24) * 30f, Luck(i, 25) * 360f, Luck(i, 26) * 20f), i % 4 == 0 ? Swatch.SnowShade : Swatch.Snow, 0.55f);
                }
                Digger(c, At(9.5f, 0f, -4.6f), gate.Turn * Quaternion.Euler(0f, -40f, 0f));
                for (int i = -2; i <= 2; i++) c.Add(CityKit.Get("P_Barrier"), At(i * 2.6f, 0f, -5.4f), gate.Turn);
                Part(c, "Snow Gate");
                fires.Add(centre);
            }
        }

        private void OnDestroy() { all.Remove(this); foreach (Mesh mesh in meshes) Destroy(mesh); }
    }
}
