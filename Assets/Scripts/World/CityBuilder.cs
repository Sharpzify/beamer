using System.Collections.Generic;
using UnityEngine;

namespace Beamer.World
{
    /// <summary>What kind of neighbourhood a block is, for the map.</summary>
    public enum District { Offices, Downtown, Homes, Works, Shops }

    /// <summary>A front door that pizzas can be delivered to.</summary>
    public struct Address
    {
        public string Name;
        /// <summary>Where the car stops, and where the customer waits.</summary>
        public Vector3 Stop, Door;
        public bool Country;
    }

    /// <summary>Lays out the city: a 6 x 6 grid of blocks with a downtown core, park, stunt lot and gas station.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // statics are reset by hand at start-up
    public static partial class CityBuilder
    {
        public const int Blocks = 6;
        public const float Pitch = 72f;
        public const float RoadWidth = 16f;
        public const float LaneOffset = 3.2f;
        public const float HalfCity = Blocks * Pitch * 0.5f;
        /// <summary>Layer for small props, so the camera can stop drawing them early.</summary>
        public const int PropLayer = 8;
        /// <summary>Layer for the player's wheels, which roll through loose debris instead of being thrown by it.</summary>
        public const int WheelLayer = 9;
        private const float BlockHalf = (Pitch - RoadWidth) * 0.5f;
        private const float Kerb = 0.14f;

        public static readonly Vector3 StartPosition = new Vector3(LaneOffset, 0.05f, -36f);
        public static Vector3 GasStation => BlockCentre(3, 1);
        public static Vector3 StuntLot => BlockCentre(4, 3);
        public static Vector3 Park => BlockCentre(1, 3);
        public static Vector3 ParkingLot => BlockCentre(2, 4);

        /// <summary>The pizzeria is one block up the road from the start.</summary>
        private const int PizzaX = 3, PizzaZ = 3;
        public static Vector3 Pizzeria => BlockCentre(PizzaX, PizzaZ) + new Vector3(-31f, 0f, 0f);

        private static readonly string[] Streets = { "Maple St", "Oak St", "Cedar St", "Main St", "Birch St", "Elm St", "Pine St" };
        private static readonly string[] Avenues = { "Harbor Ave", "Union Ave", "Sunset Ave", "Park Ave", "River Ave", "Hill Ave", "Lake Ave" };
        public static readonly List<Address> Addresses = new List<Address>();

        /// <summary>Where the car stops to refuel: the big station, then the small one.</summary>
        public static readonly List<Vector3> Pumps = new List<Vector3> { BlockCentre(3, 1) + new Vector3(0f, 0f, 4.2f), BlockCentre(0, 5) + new Vector3(7.8f, 0f, -20.6f) };
        /// <summary>Half the size of the painted refuelling area around each pump.</summary>
        private static readonly Vector2[] PumpAreas = { new Vector2(13.5f, 8f), new Vector2(9f, 6f) };

        /// <summary>True anywhere inside the painted refuelling area of a station.</summary>
        public static bool AtPump(Vector3 p)
        {
            for (int i = 0; i < Pumps.Count; i++)
                if (Mathf.Abs(p.x - Pumps[i].x) < PumpAreas[Mathf.Min(i, 1)].x + 0.8f && Mathf.Abs(p.z - Pumps[i].z) < PumpAreas[Mathf.Min(i, 1)].y + 0.8f) return true;
            return false;
        }

        public static void PlaceStopSign(Vector3 position, Vector3 facing, Transform parent = null)
        {
            GameObject sign = Place("P_StopSign", 0, position, Quaternion.LookRotation(facing).eulerAngles.y);
            if (parent != null) sign.transform.SetParent(parent, true);
        }

        /// <summary>One building, remembered so it can be thrown around when the city blows up.</summary>
        public struct Building { public float Size; public string Name; public Vector3 Position; public float Yaw; public int Variant; public GameObject Collider; }

        /// <summary>Buildings drawn as one mesh.</summary>
        public sealed class BuildingGroup { /// <summary>Trees and rocks: thrown further, and only close to the explosion.</summary>
            public bool Scenery; public GameObject View; public readonly List<Building> Buildings = new List<Building>(); }

        public static readonly List<BuildingGroup> Groups = new List<BuildingGroup>();
        private static BuildingGroup group;
        /// <summary>Areas with something special on them, kept free of trees and street furniture.</summary>
        private static readonly List<Rect> reserved = new List<Rect>();

        private static System.Random random;
        private static Transform props;

        public static float RoadLine(int i) => (i - Blocks / 2) * Pitch;
        public static Vector3 Node(int i, int j) => new Vector3(RoadLine(i), 0f, RoadLine(j));
        public static Vector3 BlockCentre(int i, int j) => new Vector3(RoadLine(i) + Pitch * 0.5f, 0f, RoadLine(j) + Pitch * 0.5f);

        public static void Build(Transform root)
        {
            UnityEngine.Physics.IgnoreLayerCollision(PropLayer, WheelLayer);
            random = new System.Random(7); // fixed seed: the city is the same every time
            Addresses.Clear();
            Driveways.Clear();
            Groups.Clear();
            reserved.Clear();
            Vector3 corner = BlockCentre(0, 5);
            reserved.Add(new Rect(corner.x - 6f, corner.z - 28f, 27f, 21f));
            reserved.Add(new Rect(Park.x + 1.6f, Park.z + 3f, 24f, 19f));
            Vector3 rico = BlockCentre(0, 2);
            reserved.Add(new Rect(rico.x - 29f, rico.z - 2.2f, 7.4f, 7.6f)); // people drive in there
            SideRoads.Plan();
            WorldMap.Plan();
            Pumps.RemoveRange(2, Pumps.Count - 2);
            Pumps.AddRange(WorldMap.Pumps);
            props = new GameObject("Props").transform;
            props.SetParent(root, false);
            BuildGround(root);
            for (int i = 0; i < Blocks; i++)
                for (int j = 0; j < Blocks; j++) BuildBlock(root, i, j);
            BuildRoadMarkings(root);
            BuildJunctions(root);
            SideRoads.Build(root);
            BuildCountryside(root);
        }

        private static float Range(float a, float b) => a + (float)random.NextDouble() * (b - a);
        private static bool Chance(float p) => random.NextDouble() < p;
        private static Quaternion Yaw(float degrees) => Quaternion.Euler(0f, degrees, 0f);

        private static void BuildGround(Transform root)
        {
            GameObject floor = new GameObject("Ground Collider");
            floor.transform.SetParent(root, false);
            BoxCollider box = floor.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, -2f, 0f);
            box.size = new Vector3(WorldMap.HomeHalf * 2f, 4f, WorldMap.HomeHalf * 2f);

            const float edge = HalfCity + 8f;
            ChunkBuilder ground = new ChunkBuilder();
            ground.Flat(0f, 0f, edge * 2f, edge * 2f, 0f, Swatch.Asphalt);
            // Grass up to where the hills of WorldStreamer begin.
            const float outer = WorldMap.HomeHalf, middle = (outer + edge) * 0.5f, width = outer - edge;
            ground.Flat(0f, middle, outer * 2f, width, 0f, Swatch.Grass);
            ground.Flat(0f, -middle, outer * 2f, width, 0f, Swatch.Grass);
            ground.Flat(middle, 0f, width, edge * 2f, 0f, Swatch.Grass);
            ground.Flat(-middle, 0f, width, edge * 2f, 0f, Swatch.Grass);
            ground.Spawn("Ground", root, false, false);

            for (int i = 0; i < 110; i++)
            {
                float angle = Range(0f, Mathf.PI * 2f), radius = Range(245f, 325f);
                Vector3 p = new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                if (Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.z)) > edge + 5f) Prop(Chance(0.65f) ? "P_Pine" : "P_Tree", p, Range(0f, 360f));
            }
        }

        private static void BuildCountryside(Transform root)
        {
            ChunkBuilder chunk = new ChunkBuilder();
            group = new BuildingGroup();
            int number = 0;
            foreach (SideRoads.Lot lot in SideRoads.Lots)
            {
                Solid(chunk, root, number % 3 == 1 ? "B_House2" : "B_House", lot.Position, lot.Yaw, number++);
                Addresses.Add(new Address { Name = lot.Address, Stop = lot.Stop, Door = lot.Door, Country = true });
            }
            group.View = chunk.Spawn("Country Houses", root, true, false);
            Groups.Add(group);
            for (int i = 0; i < 90; i++)
            {
                float angle = Range(0f, Mathf.PI * 2f), radius = Range(240f, 325f);
                Vector3 p = new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                if (Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.z)) > HalfCity + 13f) Prop(Chance(0.5f) ? "P_Pine" : "P_Tree", p, Range(0f, 360f));
            }
        }

        private static void BuildRoadMarkings(Transform root)
        {
            for (int line = 0; line <= Blocks; line++)
            {
                ChunkBuilder along = new ChunkBuilder(), across = new ChunkBuilder();
                float fixedLine = RoadLine(line);
                for (int s = 0; s < Blocks; s++)
                {
                    float start = RoadLine(s) + RoadWidth * 0.5f, end = RoadLine(s + 1) - RoadWidth * 0.5f;
                    for (float d = start + 8f; d < end - 6f; d += 6f)
                    {
                        along.Flat(fixedLine, d + 1.5f, 0.18f, 3f, 0.02f, Swatch.Yellow);
                        across.Flat(d + 1.5f, fixedLine, 3f, 0.18f, 0.02f, Swatch.Yellow);
                    }
                    for (int side = 0; side < 2; side++)
                    {
                        float z = side == 0 ? start + 2.2f : end - 2.2f;
                        float stop = side == 0 ? z + 2.6f : z - 2.6f;
                        float lane = side == 0 ? -4f : 4f; // stop line only on the lane that is arriving
                        along.Flat(fixedLine + lane, stop, 7f, 0.4f, 0.02f, Swatch.White);
                        across.Flat(stop, fixedLine - lane, 0.4f, 7f, 0.02f, Swatch.White);
                        for (float x = -6.6f; x < 7f; x += 1.65f)
                        {
                            along.Flat(fixedLine + x, z, 0.8f, 3f, 0.02f, Swatch.White);
                            across.Flat(z, fixedLine + x, 3f, 0.8f, 0.02f, Swatch.White);
                        }
                    }
                }
                along.Spawn("Markings NS " + line, root, false, false);
                across.Spawn("Markings EW " + line, root, false, false);
            }
        }

        private static void BuildBlock(Transform root, int i, int j)
        {
            Vector3 centre = BlockCentre(i, j);
            ChunkBuilder chunk = new ChunkBuilder(), buildings = new ChunkBuilder();
            group = new BuildingGroup();
            if (centre == StuntLot)
            {
                BuildStuntLot(chunk, centre, root);
                chunk.Spawn("Stunt Lot", root, true, false);
                return;
            }

            bool lot = centre == GasStation || centre == ParkingLot;
            chunk.Slab(centre, BlockHalf, 0.45f, lot ? 0.05f : Kerb, lot ? Swatch.Asphalt : Swatch.Sidewalk);
            GameObject slab = new GameObject("Kerb Collider");
            slab.transform.SetParent(root, false);
            ChunkBuilder slabMesh = new ChunkBuilder();
            slabMesh.Slab(centre, BlockHalf, 0.45f, lot ? 0.05f : Kerb, Swatch.Sidewalk);
            slab.AddComponent<MeshCollider>().sharedMesh = slabMesh.Build("Kerb");

            if (centre == Park) BuildPark(chunk, centre);
            else if (centre == GasStation) BuildGasStation(chunk, buildings, centre, root);
            else if (centre == ParkingLot) BuildParkingLot(chunk, centre);
            else BuildBuildings(chunk, buildings, centre, root, i, j);

            BuildSidewalkProps(centre, lot);
            chunk.Spawn("Block " + i + "," + j, root, false, false);
            if (group.Buildings.Count == 0) return;
            group.View = buildings.Spawn("Buildings " + i + "," + j, root, true, false);
            Groups.Add(group);
        }

        private static readonly bool[] lawns = new bool[Blocks * Blocks];
        private static readonly District[] districts = new District[Blocks * Blocks];
        public static District DistrictAt(int i, int j) => districts[i * Blocks + j];
        /// <summary>What a tyre stands on in or around Beamer City.</summary>
        public static Swatch SurfaceAt(Vector3 p)
        {
            for (int i = 0; i <= Blocks; i++)
            {
                if (Mathf.Abs(p.x - RoadLine(i)) < 8f && Mathf.Abs(p.z) < HalfCity + 8f || Mathf.Abs(p.z - RoadLine(i)) < 8f && Mathf.Abs(p.x) < HalfCity + 8f) return Swatch.Asphalt;
            }
            foreach (SideRoad road in SideRoads.All)
                for (int i = 1; i < road.Points.Count; i++)
                {
                    Vector3 a = road.Points[i - 1], way = road.Points[i] - a, to = p - a;
                    way.y = to.y = 0f;
                    float t = Mathf.Clamp01(Vector3.Dot(to, way) / Mathf.Max(0.01f, way.sqrMagnitude));
                    if ((to - way * t).sqrMagnitude < road.HalfAt(i) * road.HalfAt(i)) return Swatch.Asphalt;
                }
            int x = Mathf.FloorToInt((p.x + HalfCity) / Pitch), z = Mathf.FloorToInt((p.z + HalfCity) / Pitch);
            if (x < 0 || z < 0 || x >= Blocks || z >= Blocks) return Swatch.Grass;
            Vector3 centre = BlockCentre(x, z);
            if (centre == StuntLot || centre == GasStation || centre == ParkingLot) return Swatch.Asphalt;
            bool inside = Mathf.Max(Mathf.Abs(p.x - centre.x), Mathf.Abs(p.z - centre.z)) < 23.5f;
            return inside && (centre == Park || lawns[x * Blocks + z]) ? Swatch.Grass : Swatch.Sidewalk;
        }

        /// <summary>Houses that always stand at the same place: block, side of the block, model.</summary>
        private static readonly (int I, int J, int X, int Z, string Model)[] specials =
        {
            (PizzaX, PizzaZ, -1, 0, "B_Pizza"), (2, 2, 0, -1, "B_Police"), (1, 2, -1, 0, "B_Guns"), (0, 2, -1, 0, "B_Chop")
        };

        private static string SpecialAt(int i, int j, int x, int z)
        {
            foreach ((int I, int J, int X, int Z, string Model) in specials) if (I == i && J == j && X == x && Z == z) return Model;
            return null;
        }

        /// <summary>Where one of them stands, and which way its front looks.</summary>
        public static Vector3 Special(string model, out Vector3 front)
        {
            (int i, int j, int x, int z, _) = System.Array.Find(specials, s => s.Model == model);
            front = z != 0 ? new Vector3(0f, 0f, z) : new Vector3(x, 0f, 0f);
            return BlockCentre(i, j) + new Vector3(x * 15.6f, Kerb, z * 15.6f);
        }

        private static void BuildBuildings(ChunkBuilder chunk, ChunkBuilder buildings, Vector3 centre, Transform root, int i, int j)
        {
            float ring = Mathf.Max(Mathf.Abs(i - 2.5f), Mathf.Abs(j - 2.5f)); // 0.5 downtown, 2.5 at the edge
            bool houses = ring > 2f && Chance(0.6f);
            bool industrial = ring > 2f && !houses && Chance(0.5f);
            int street = SideRoads.StreetIn(i, j);
            lawns[i * Blocks + j] = houses || street >= 0;
            districts[i * Blocks + j] = houses || street >= 0 ? District.Homes : industrial ? District.Works : ring < 1f ? District.Downtown : ring < 2f ? District.Offices : District.Shops;
            float inside = street >= 0 ? 49f : 46.5f;
            chunk.Flat(centre.x, centre.z, inside, inside, Kerb + 0.015f, houses || street >= 0 ? Swatch.Grass : Swatch.Plaza);

            string[] choices = houses ? new[] { "B_House" }
                : industrial ? new[] { "B_Warehouse", "B_Warehouse", "B_Shop", "B_Brick" }
                : ring < 1f ? new[] { "B_Tower", "B_Office", "B_Office", "B_Apartment", "B_Tower" }
                : ring < 2f ? new[] { "B_Brick", "B_Apartment", "B_Office", "B_Shop", "B_Brick" }
                : new[] { "B_Shop", "B_Brick", "B_Diner", "B_Shop", "B_Apartment" };

            for (int x = -1; x <= 1; x++)
                for (int z = -1; z <= 1; z++)
                {
                    if (x == 0 && z == 0) continue;
                    float yaw = z != 0 ? (z > 0 ? 0f : 180f) : (x > 0 ? 90f : -90f);
                    Vector3 position = centre + new Vector3(x * 15.6f, Kerb, z * 15.6f);
                    string special = SpecialAt(i, j, x, z);
                    if (!houses && Chance(0.07f) && special == null)
                    {
                        if (street >= 0) random.Next(CityKit.Variants);
                        else Prop("P_Tree", position, Range(0f, 360f)); // leave a small gap in the row
                        continue;
                    }
                    string name = choices[random.Next(choices.Length)];
                    int variant = random.Next(CityKit.Variants);
                    if (street >= 0 || Reserved(position, 5f)) continue; // still rolled the dice above, so the rest of the city stays put
                    if (special != null) { name = special; variant = 0; }
                    else if (houses && (variant + x + z) % 3 == 0) name = "B_House2";
                    Solid(buildings, root, name, position, yaw, variant);
                    if (special == null && (houses || name == "B_Apartment")) AddAddress(centre, i, j, x, z, name == "B_Apartment");
                }
            if (houses || Chance(0.5f)) Prop("P_Tree", centre + Vector3.up * Kerb, Range(0f, 360f));
            if (street >= 0) BuildNeighborhood(chunk, buildings, centre, root, street);
            if (i == 0 && j == 5) BuildSmallGasStation(chunk, buildings, centre, root);
        }

        private static void AddAddress(Vector3 centre, int i, int j, int x, int z, bool apartment)
        {
            Vector3 outward = z != 0 ? new Vector3(0f, 0f, z) : new Vector3(x, 0f, 0f);
            Vector3 along = (z != 0 ? new Vector3(x, 0f, 0f) : Vector3.zero) * 15.6f;
            int block = z != 0 ? i : j;
            string street = z != 0 ? Avenues[z > 0 ? j + 1 : j] : Streets[x > 0 ? i + 1 : i];
            string name = (block + 1) * 100 + (z != 0 ? x + 1 : 1) * 8 + (outward.x + outward.z > 0f ? 2 : 1) + " " + street;
            if (apartment) name += ", Apt " + (1 + (i * 3 + j * 5 + x + z + 2) % 6) + (char)('A' + (i + j * 2 + x + 1) % 4);
            Addresses.Add(new Address { Name = name, Stop = centre + along + outward * 31f, Door = centre + along + outward * 26.3f + Vector3.up * Kerb });
        }

        private static void Solid(ChunkBuilder chunk, Transform root, string name, Vector3 position, float yaw, int variant)
        {
            Mesh mesh = CityKit.Get(name);
            chunk.Add(mesh, position, Yaw(yaw), variant);
            bool house = name.StartsWith("B_House");
            GameObject go = new GameObject(name + " Collider");
            go.transform.SetParent(root, false);
            go.transform.SetPositionAndRotation(position, Yaw(yaw));
            if (ShopFront.Attach(go, name, position, yaw)) { group.Buildings.Add(new Building { Name = name, Position = position, Yaw = yaw, Variant = variant, Collider = go }); return; }
            BoxCollider box = go.AddComponent<BoxCollider>();
            Bounds b = mesh.bounds;
            // Ignore awnings and porch roofs: the solid part is slightly smaller than the visual bounds.
            box.center = new Vector3(b.center.x, b.center.y, house ? -1f : 0f);
            box.size = new Vector3(b.size.x - (house ? 0.9f : 0.5f), b.size.y, house ? 8f : Mathf.Min(b.size.z - 0.5f, 13.4f));
            group.Buildings.Add(new Building { Name = name, Position = position, Yaw = yaw, Variant = variant, Collider = go });
        }

        private static void BuildPark(ChunkBuilder chunk, Vector3 centre)
        {
            chunk.Flat(centre.x, centre.z, 48f, 48f, Kerb + 0.015f, Swatch.Grass);
            chunk.Flat(centre.x, centre.z, 3f, 48f, Kerb + 0.03f, Swatch.Dirt);
            chunk.Flat(centre.x, centre.z, 48f, 3f, Kerb + 0.03f, Swatch.Dirt);
            Pond.Create(centre + new Vector3(13f, Kerb + 0.02f, 12.4f), props);
            Vector3 up = Vector3.up * Kerb;
            for (int n = 0; n < 34; n++)
            {
                Vector3 p = new Vector3(Range(-22f, 22f), 0f, Range(-22f, 22f));
                if (Mathf.Abs(p.x) < 3f || Mathf.Abs(p.z) < 3f || (p.x > 4f && p.z > 5f && p.x < 20f && p.z < 19f)) continue;
                Prop(Chance(0.3f) ? "P_Pine" : "P_Tree", centre + p + up, Range(0f, 360f));
            }
            for (int n = -2; n <= 2; n++) if (n != 0) Prop("P_Bench", centre + new Vector3(2.6f, 0f, n * 9f) + up, 90f);
        }

        private static void BuildGasStation(ChunkBuilder chunk, ChunkBuilder buildings, Vector3 centre, Transform root)
        {
            Mesh mesh = CityKit.Get("S_GasStation");
            Vector3 position = centre + new Vector3(0f, 0.05f, 6f);
            Quaternion rotation = Yaw(180f);
            buildings.Add(mesh, position, rotation);
            group.Buildings.Add(new Building { Name = "S_GasStation", Position = position, Yaw = 180f, Collider = StationWalls(root, "S_GasStation", position) });
            Prop("P_GasSign", centre + new Vector3(0f, 0.05f, -21.5f), 180f);
            for (int side = -1; side <= 1; side += 2)
            {
                AddBox(root, position, rotation, new Vector3(side * 3f, 0.9f, 0.75f), new Vector3(0.9f, 1.8f, 1.2f));
                AddBox(root, position, rotation, new Vector3(side * 4.5f, 2.3f, 3f), new Vector3(0.4f, 4.6f, 0.4f));
                AddBox(root, position, rotation, new Vector3(side * 4.5f, 2.3f, -1.5f), new Vector3(0.4f, 4.6f, 0.4f));
            }
            AddBox(root, position, rotation, new Vector3(0f, 5f, 0.75f), new Vector3(13f, 0.8f, 8f));
            PaintStationLot(chunk, centre);
            for (int n = 0; n < 5; n++) Prop("P_Crate", centre + new Vector3(-12f + n * 1.1f, 0.05f, 17f), Range(-15f, 15f));
            Prop("P_Dumpster", centre + new Vector3(13f, 0.05f, 18f), 180f);
        }

        private static GameObject StationWalls(Transform root, string model, Vector3 position)
        {
            GameObject walls = new GameObject(model + " Collider");
            walls.transform.SetParent(root, false);
            ShopFront.Attach(walls, model, position, 180f);
            return walls;
        }

        private static GameObject AddBox(Transform root, Vector3 position, Quaternion rotation, Vector3 centre, Vector3 size)
        {
            GameObject go = new GameObject("Gas Station Collider") { layer = PropLayer }; // the camera ignores pumps and pillars
            go.transform.SetParent(root, false);
            go.transform.SetPositionAndRotation(position, rotation);
            BoxCollider box = go.AddComponent<BoxCollider>();
            box.center = centre;
            box.size = size;
            return go;
        }

        private static void BuildParkingLot(ChunkBuilder chunk, Vector3 centre)
        {
            PaintParkingLot(chunk, centre);
        }

        private static void BuildSidewalkProps(Vector3 centre, bool lot)
        {
            float y = lot ? 0.05f : Kerb;
            for (int side = 0; side < 4; side++)
            {
                Quaternion turn = Yaw(side * 90f); // +Z of each side faces the road
                Vector3 At(float x, float z) => centre + turn * new Vector3(x, 0f, z) + Vector3.up * y;
                float yaw = side * 90f;
                Prop("P_Lamp", At(-13f, 26.6f), yaw);
                Prop("P_Lamp", At(13f, 26.6f), yaw);
                if (lot) continue;
                if (Chance(0.75f)) Prop("P_Tree", At(-20f, 25.4f), Range(0f, 360f));
                if (Chance(0.75f)) Prop("P_Tree", At(6.5f, 25.4f), Range(0f, 360f));
                if (Chance(0.45f)) Prop("P_Hydrant", At(Range(-10f, -7f), 26.5f), yaw);
                if (Chance(0.5f)) Prop("P_Trash", At(Range(9f, 11f), 26.2f), yaw);
                if (Chance(0.4f)) Prop("P_Bench", At(Range(-3f, 2f), 25.2f), yaw);
                if (Chance(0.3f)) Prop("P_Mailbox", At(Range(16f, 18f), 26.4f), yaw);
                if (Chance(0.12f))
                    for (int n = 0; n < 4; n++) Prop("P_Cone", centre + turn * new Vector3(-6f + n * 2.4f, 0f, 29.6f), yaw);
            }
        }

        private static void Prop(string name, Vector3 position, float yaw)
        {
            bool tree = name == "P_Tree" || name == "P_Pine";
            int variant = tree ? random.Next(CityKit.Variants) : 0;
            if (SideRoads.Blocked(position, tree ? 2.2f : 0.8f) || (name != "P_GasSign" && Reserved(position, tree ? 1f : 0f))) return;
            Place(name, variant, position, yaw);
        }

        private static bool Reserved(Vector3 p, float margin)
        {
            foreach (Rect area in reserved)
                if (p.x > area.xMin - margin && p.x < area.xMax + margin && p.z > area.yMin - margin && p.z < area.yMax + margin) return true;
            return false;
        }

        private static GameObject Place(string name, int variant, Vector3 position, float yaw)
        {
            GameObject go = CityKit.Spawn(name, variant, position, Yaw(yaw), props);
            go.layer = PropLayer;
            go.AddComponent<SmashProp>().Setup(name);
            return go;
        }
    }
}
