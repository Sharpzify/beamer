using System.Collections.Generic;
using UnityEngine;

namespace Beamer.World
{
    /// <summary>Neighborhood streets with houses and backyards, the small gas station, and what stands at the junctions.</summary>
    public static partial class CityBuilder
    {
        public enum Junction { Open, Stop, Lights }

        private static readonly string[] Lanes =
            { "Willow Ln", "Clover Ct", "Juniper Ln", "Daisy Ct", "Acorn Way", "Robin Ln", "Cherry Ct", "Fern Way", "Poppy Ln" };

        /// <summary>Places where a parked car fits in front of a house.</summary>
        public static readonly List<Pose> Driveways = new List<Pose>();

        /// <summary>Traffic lights in the busy middle, stop signs further out. On the outer ring only the joining road stops.</summary>
        public static Junction JunctionAt(int i, int j)
        {
            bool edgeX = i == 0 || i == Blocks, edgeZ = j == 0 || j == Blocks;
            if (edgeX && edgeZ) return Junction.Open;
            if (edgeX || edgeZ) return Junction.Stop;
            bool middle = i >= 2 && i <= 4 && j >= 2 && j <= 4;
            return middle || (i + j) % 2 == 0 ? Junction.Lights : Junction.Stop;
        }

        /// <summary>Whether somebody driving in this direction has a stop sign at a junction.</summary>
        public static bool HasStopSign(int i, int j, Vector3 direction)
        {
            if (JunctionAt(i, j) != Junction.Stop) return false;
            if (i == 0 || i == Blocks) return direction.x * (i == 0 ? -1f : 1f) > 0.5f;
            if (j == 0 || j == Blocks) return direction.z * (j == 0 ? -1f : 1f) > 0.5f;
            return true;
        }

        private static void BuildJunctions(Transform root)
        {
            TrafficLights lights = new GameObject("Traffic Lights").AddComponent<TrafficLights>();
            lights.transform.SetParent(root, false);
            Vector3[] ways = { Vector3.forward, Vector3.right, Vector3.back, Vector3.left };
            for (int i = 0; i <= Blocks; i++)
                for (int j = 0; j <= Blocks; j++)
                {
                    Junction kind = JunctionAt(i, j);
                    for (int d = 0; d < 4; d++)
                    {
                        Vector3 along = ways[d], right = ways[(d + 1) % 4];
                        if (kind == Junction.Lights)
                        {
                            // On the far right corner, with the arm over the lane and the lamps looking at arriving drivers.
                            GameObject pole = Place("P_Signal", 0, Node(i, j) + (along + right) * 9.3f + Vector3.up * Kerb,
                                Quaternion.LookRotation(-right).eulerAngles.y);
                            lights.Add(pole, i, j, d % 2 == 0);
                        }
                        else if (HasStopSign(i, j, along))
                            Place("P_StopSign", 0, Node(i, j) - along * 13f + right * 8.9f + Vector3.up * Kerb, Quaternion.LookRotation(-along).eulerAngles.y);
                    }
                }
        }

        // ---- neighborhood streets ----

        private static void Patch(ChunkBuilder chunk, Vector3 origin, float yaw, float x, float z, float width, float depth, float y, Swatch swatch)
        {
            Quaternion turn = Yaw(yaw);
            Vector3 P(float sx, float sz) => origin + turn * new Vector3(x + sx * width * 0.5f, 0f, z + sz * depth * 0.5f) + Vector3.up * y;
            chunk.Quad(P(-1f, -1f), P(-1f, 1f), P(1f, 1f), P(1f, -1f), swatch);
        }

        private static void BuildNeighborhood(ChunkBuilder ground, ChunkBuilder buildings, Vector3 centre, Transform root, int number)
        {
            System.Random city = random;
            random = new System.Random(100 + number); // own dice, so the rest of the city does not shift
            SideRoads.Alley street = SideRoads.Alleys[number];
            Vector3 from = new Vector3(street.From.x, 0f, street.From.y), to = new Vector3(street.To.x, 0f, street.To.y);
            bool straight = street.From == -street.To;
            List<(Vector3 Spot, Vector3 Front)> plots = new List<(Vector3, Vector3)>();
            if (straight)
            {
                Vector3 across = Vector3.Cross(Vector3.up, to);
                for (int side = -1; side <= 1; side += 2)
                    for (int n = -1; n <= 1; n++) plots.Add((to * (n * 16f) + across * (side * 12f), across * -side));
            }
            else
            {
                plots.Add((to * -12f + from * 17f, to));
                plots.Add((to * -12f + from, to));
                plots.Add((to * 2f - from * 12f, from));
                plots.Add((to * 17f - from * 12f, from));
                plots.Add((to * 15f + from * 15f, -to));
            }
            for (int n = 0; n < plots.Count; n++)
                BuildPlot(ground, buildings, centre, root, plots[n].Spot, plots[n].Front, number, n, straight || n < 4);

            // Fence around the backyards, open where the street comes out.
            for (int side = 0; side < 4; side++)
            {
                Vector3 outward = Yaw(side * 90f) * Vector3.forward, right = Yaw(side * 90f) * Vector3.right;
                bool mouth = Vector3.Dot(outward, from) > 0.5f || Vector3.Dot(outward, to) > 0.5f;
                for (int k = 0; k < 12; k++)
                {
                    float offset = -22f + k * 4f;
                    if (mouth && Mathf.Abs(offset) < 17f) continue;
                    Place("P_Fence", 0, centre + outward * 24.1f + right * offset + Vector3.up * Kerb, side * 90f);
                }
            }
            foreach (Vector3 end in new[] { from, to })
            {
                Vector3 right = Vector3.Cross(Vector3.up, end);
                Place("P_StopSign", 0, centre + end * 25.6f + right * 5.6f + Vector3.up * Kerb, Quaternion.LookRotation(-end).eulerAngles.y);
                Place("P_Lamp", 0, centre + end * 8.2f + right * 5.5f + Vector3.up * Kerb, Quaternion.LookRotation(-right).eulerAngles.y);
            }
            random = city;
        }

        private static void BuildPlot(ChunkBuilder ground, ChunkBuilder buildings, Vector3 centre, Transform root, Vector3 spot, Vector3 front,
            int street, int n, bool deepYard)
        {
            float yaw = Quaternion.LookRotation(front).eulerAngles.y;
            Quaternion turn = Yaw(yaw);
            Vector3 origin = centre + spot + Vector3.up * Kerb;
            Vector3 At(float x, float z) => origin + turn * new Vector3(x, 0f, z);
            bool Inside(float x) { Vector3 p = At(x, 0f) - centre; return Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.z)) < 21f; }

            bool room = Inside(7.9f); // a driveway fits next to the house
            bool garage = !room || Chance(0.35f);
            Solid(buildings, root, garage ? "B_House2" : "B_House", origin, yaw, random.Next(CityKit.Variants));
            float drive = garage ? -3.65f : 7.9f, back = garage ? 2.2f : -3.4f;
            Patch(ground, origin, yaw, drive, (8f + back) * 0.5f, 3.2f, 8f - back, 0.06f, Swatch.Concrete);
            if (Chance(0.45f)) Driveways.Add(new Pose(At(drive, garage ? 4.9f : 1.5f) + Vector3.up * 0.08f, Yaw(yaw + (Chance(0.5f) ? 180f : 0f))));
            Addresses.Add(new Address { Name = (n * 2 + 1 + street * 10) + " " + Lanes[street], Stop = At(garage ? 1.9f : 0f, 10f) - Vector3.up * Kerb, Door = At(garage ? 1.9f : 0f, 5.8f) });

            Place("P_Mailbox", 0, At(garage ? -0.9f : 5.6f, 6.9f), yaw);
            if (!garage) { Place("P_Bush", 0, At(-3.4f, 4.1f), 0f); Place("P_Bush", 0, At(3.4f, 4.1f), 40f); }
            else Place("P_Bush", 0, At(4.6f, 4f), 20f);
            if (!deepYard) { Place("P_Bush", 0, At(3f, -6.6f), 0f); Place("P_Grill", 0, At(-2f, -6.6f), yaw); return; }

            // Every backyard has something different in it.
            switch ((n + street) % 5)
            {
                case 0:
                    ground.Add(CityKit.Get("Y_Pool"), At(0f, -8.7f), turn);
                    Place("P_Bush", 0, At(-5.4f, -9f), 0f);
                    break;
                case 1:
                    Place("Y_Trampoline", 0, At(-2.6f, -8.6f), yaw);
                    Solid(buildings, root, "Y_Shed", At(3.6f, -9.6f), yaw, random.Next(CityKit.Variants));
                    break;
                case 2:
                    Place("Y_Swing", 0, At(1.5f, -8.8f), yaw);
                    Place("P_Grill", 0, At(-3.4f, -6.6f), yaw);
                    break;
                case 3:
                    Place("P_Tree", random.Next(CityKit.Variants), At(-3f, -9f), Range(0f, 360f));
                    Solid(buildings, root, "Y_Shed", At(4f, -9.6f), yaw, random.Next(CityKit.Variants));
                    Place("P_Bush", 0, At(0.6f, -10.4f), 0f);
                    break;
                default:
                    Place("P_Tree", random.Next(CityKit.Variants), At(3.6f, -9f), Range(0f, 360f));
                    Place("P_Grill", 0, At(-0.4f, -7f), yaw);
                    Place("P_Bench", 0, At(-3f, -8.6f), yaw);
                    break;
            }
            if (!Inside(8f)) return;
            for (int k = 0; k < 2; k++) Place("P_Fence", 0, At(8f, -5.9f - k * 4f), yaw + 90f);
        }

        // ---- gas stations ----

        /// <summary>Dashed yellow border around the area where the car can refuel.</summary>
        private static void PaintPumpArea(ChunkBuilder ground, int station, float y)
        {
            Vector3 c = Pumps[station];
            Vector2 half = PumpAreas[station];
            for (int side = -1; side <= 1; side += 2)
            {
                for (float x = -half.x + 0.75f; x < half.x; x += 3f) ground.Flat(c.x + x, c.z + side * half.y, 1.5f, 0.22f, y, Swatch.Yellow);
                for (float z = -half.y + 0.75f; z < half.y; z += 3f) ground.Flat(c.x + side * half.x, c.z + z, 0.22f, 1.5f, y, Swatch.Yellow);
            }
        }

        /// <summary>Grass with a concrete border.</summary>
        private static void Bed(ChunkBuilder ground, Vector3 centre, float x0, float x1, float z0, float z1, float y)
        {
            float x = centre.x + (x0 + x1) * 0.5f, z = centre.z + (z0 + z1) * 0.5f;
            ground.Flat(x, z, x1 - x0, z1 - z0, y, Swatch.Concrete);
            ground.Flat(x, z, x1 - x0 - 0.7f, z1 - z0 - 0.7f, y + 0.02f, Swatch.Grass);
        }

        /// <summary>An arrow painted on the ground, pointing along +Z (way 1) or -Z (way -1).</summary>
        private static void Arrow(ChunkBuilder ground, Vector3 tail, float way)
        {
            ground.Flat(tail.x, tail.z + way * 1.3f, 0.35f, 2.6f, tail.y, Swatch.White);
            Vector3 tip = tail + Vector3.forward * (way * 4.4f), left = tail + new Vector3(-0.95f * way, 0f, way * 2.6f), right = tail + new Vector3(0.95f * way, 0f, way * 2.6f);
            ground.Quad(left, tip, right, left, Swatch.White);
        }

        /// <summary>The big station: planted corners, two drives up to the pumps, side exits and parking along both edges.</summary>
        private static void PaintStationLot(ChunkBuilder ground, Vector3 centre)
        {
            const float y = 0.07f, line = 0.09f;
            // Paved edge, open where the drives come in.
            ground.Flat(centre.x, centre.z - 26.3f, 5f, 2.4f, y, Swatch.Sidewalk);
            ground.Flat(centre.x, centre.z + 26.3f, 55f, 2.4f, y, Swatch.Sidewalk);
            Bed(ground, centre, -2.5f, 2.5f, -25f, -8.5f, y);
            Bed(ground, centre, -25f, 25f, 22.6f, 25f, y);
            for (int side = -1; side <= 1; side += 2)
            {
                ground.Flat(centre.x + side * 19.5f, centre.z - 26.3f, 16f, 2.4f, y, Swatch.Sidewalk);
                ground.Flat(centre.x + side * 26.3f, centre.z - 18.55f, 2.4f, 13.1f, y, Swatch.Sidewalk);
                ground.Flat(centre.x + side * 26.3f, centre.z + 11.55f, 2.4f, 27.1f, y, Swatch.Sidewalk);
                Bed(ground, centre, side > 0 ? 12f : -25f, side > 0 ? 25f : -12f, -25f, -12f, y);
                Bed(ground, centre, side > 0 ? 23.6f : -25f, side > 0 ? 25f : -23.6f, -1.5f, 20.4f, y);

                // Six parking bays with wheel stops.
                for (int n = 0; n <= 6; n++) ground.Flat(centre.x + side * 20.6f, centre.z + 1f + n * 3.1f, 5f, 0.14f, line, Swatch.White);
                for (int n = 0; n < 6; n++) ground.Flat(centre.x + side * 22.9f, centre.z + 2.55f + n * 3.1f, 0.3f, 1.9f, line, Swatch.Concrete);
                Place("P_Tree", side > 0 ? 3 : 1, centre + new Vector3(side * 21.5f, y, -21.5f), side * 40f);
                Place("P_Pine", side > 0 ? 2 : 0, centre + new Vector3(side * 15f, y, -15.2f), side * 70f);
                Place("P_Tree", 0, centre + new Vector3(side * 17f, y, 23.8f), side * 110f);
                Place("P_Bench", 0, centre + new Vector3(side * 17.5f, y, -14.4f), 0f);
                for (int n = 0; n < 5; n++) Place("P_Bush", 0, centre + new Vector3(side * (13.6f + n * 2.4f), y, -23.7f), n * 35f);
                for (int n = 0; n < 3; n++) Place("P_Bush", 0, centre + new Vector3(side * (3f + n * 4.4f), y, 23.8f), n * 50f);
                Place("P_Trash", 0, centre + new Vector3(side * 7.6f, 0.05f, 12.9f), 180f);
            }
            for (int n = 0; n < 4; n++) Place("P_Bush", 0, centre + new Vector3(n % 2 == 0 ? -0.9f : 0.9f, y, -18.6f + n * 2.6f), n * 40f);
            Arrow(ground, centre + new Vector3(7f, line, -21f), 1f);
            Arrow(ground, centre + new Vector3(7f, line, -12f), 1f);
            Arrow(ground, centre + new Vector3(-7f, line, -8f), -1f);
            Arrow(ground, centre + new Vector3(-7f, line, -17f), -1f);
            PaintPumpArea(ground, 0, line);
            foreach ((float x, float z) in new[] { (-20.6f, 5.65f), (-20.6f, 14.95f), (20.6f, 2.55f), (20.6f, 11.85f) })
                Driveways.Add(new Pose(centre + new Vector3(x, 0.09f, z), Yaw(x > 0f ? 90f : -90f)));
        }


        /// <summary>The public car park: planted edges and middle, two entrances, marked bays and walkways.</summary>
        private static void PaintParkingLot(ChunkBuilder ground, Vector3 centre)
        {
            const float y = 0.07f, line = 0.09f;
            for (int row = -1; row <= 1; row += 2)
            {
                // Sidewalk all around, open at the two entrances in the north and south.
                for (int side = -1; side <= 1; side += 2)
                {
                    ground.Flat(centre.x + side * 16.75f, centre.z + row * 26.3f, 21.5f, 2.4f, y, Swatch.Sidewalk);
                    ground.Flat(centre.x + side * 26.3f, centre.z + row * 12.55f, 2.4f, 25.1f, y, Swatch.Sidewalk);
                    // Hedge and trees along the street, a planted corner next to each row of cars.
                    float x0 = side > 0 ? 6.4f : -25f, x1 = side > 0 ? 25f : -6.4f, z0 = row > 0 ? 21.4f : -25f, z1 = row > 0 ? 25f : -21.4f;
                    Bed(ground, centre, x0, x1, z0, z1, y);
                    Bed(ground, centre, side > 0 ? 18.4f : -21.4f, side > 0 ? 21.4f : -18.4f, row > 0 ? 9f : -15f, row > 0 ? 15f : -9f, y);
                    Place("P_Tree", (side + row * 2 + 8) % 4, centre + new Vector3(side * 19.9f, y, row * 12f), side * 50f + row * 20f);
                    Place(row > 0 ? "P_Pine" : "P_Tree", side > 0 ? 1 : 2, centre + new Vector3(side * 21.5f, y, row * 23.2f), row * 80f);
                    Place("P_Tree", side > 0 ? 3 : 0, centre + new Vector3(side * 10.4f, y, row * 23.2f), row * 30f);
                    for (int n = 0; n < 3; n++) Place("P_Bush", 0, centre + new Vector3(side * (13.2f + n * 2.4f), y, row * 23.2f), n * 45f);
                    Bed(ground, centre, side > 0 ? 22.9f : -25f, side > 0 ? 25f : -22.9f, row > 0 ? 3.4f : -20.4f, row > 0 ? 20.4f : -3.4f, y);
                    for (int n = 0; n < 4; n++) Place("P_Bush", 0, centre + new Vector3(side * 23.95f, y, row * (5.6f + n * 4f)), n * 35f);
                    // Benches at the ends of the walkway.
                    Place("P_Bench", 0, centre + new Vector3(side * 24.1f, 0.07f, row * 1.7f), row > 0 ? 180f : 0f);
                }
                for (int n = 0; n <= 11; n++) ground.Flat(centre.x - 16.5f + n * 3f, centre.z + row * 12f, 0.14f, 5.4f, y, Swatch.White);
                for (int n = 0; n < 11; n++) ground.Flat(centre.x - 15f + n * 3f, centre.z + row * 14.9f, 1.9f, 0.3f, line, Swatch.Concrete);
                ground.Flat(centre.x, centre.z + row * 14.9f, 33f, 0.14f, y, Swatch.White);
                // Two bays by the walkway are for wheelchair users: blue with a white edge.
                ground.Flat(centre.x + row * 1.5f - 1.5f, centre.z + row * 12f, 2.6f, 5f, 0.062f, Swatch.Blue);
                Place("P_Trash", 0, centre + new Vector3(row * 5.6f, 0.05f, row * 20.8f), 0f);
                Arrow(ground, centre + new Vector3(3f, line, row > 0 ? 18.2f : -25.4f), 1f);
                Arrow(ground, centre + new Vector3(-3f, line, row > 0 ? 25.4f : -18.2f), -1f);
                for (float z = 16.6f; z < 26f; z += 2.6f) ground.Flat(centre.x, centre.z + row * z, 0.16f, 1.5f, line, Swatch.Yellow);
                // The green strip down the middle, split by a crossing.
                Bed(ground, centre, row > 0 ? 2.4f : -17f, row > 0 ? 17f : -2.4f, -2f, 2f, y);
                for (int n = 0; n < 3; n++) Place(n == 1 ? "P_Bush" : "P_Tree", n == 1 ? 0 : (n + row + 4) % 4, centre + new Vector3(row * (4.6f + n * 5f), y, 0f), n * 65f);
                for (int n = 0; n < 2; n++) Place("P_Bush", 0, centre + new Vector3(row * (7f + n * 5.2f), y, 0f), n * 30f);
            }
            for (float z = -7.6f; z < 8f; z += 1.5f) ground.Flat(centre.x, centre.z + z, 3.2f, 0.75f, line, Swatch.White);
        }

        private static void BuildSmallGasStation(ChunkBuilder ground, ChunkBuilder buildings, Vector3 centre, Transform root)
        {
            Vector3 position = centre + new Vector3(7.8f, Kerb + 0.02f, -19f);
            Quaternion rotation = Yaw(180f);
            ground.Flat(centre.x + 7.8f, centre.z - 17.6f, 26f, 19.8f, Kerb + 0.02f, Swatch.Asphalt);
            const float paint = Kerb + 0.06f;
            Bed(ground, centre, -5.2f, -2.2f, -27.3f, -7.8f, Kerb + 0.04f);
            Bed(ground, centre, 13.4f, 20.8f, -9.9f, -7.8f, Kerb + 0.04f);
            for (int n = 0; n < 5; n++) Place("P_Bush", 0, centre + new Vector3(-3.7f, Kerb + 0.04f, -19.6f + n * 2.6f), n * 35f);
            for (int n = 0; n < 3; n++) Place("P_Bush", 0, centre + new Vector3(14.6f + n * 2.4f, Kerb + 0.04f, -8.8f), n * 50f);
            // Two places to park along the side.
            ground.Flat(centre.x + 17.9f, centre.z - 19.5f, 0.14f, 12.6f, paint, Swatch.White);
            for (int n = 0; n < 3; n++) ground.Flat(centre.x + 19.3f, centre.z - 25.8f + n * 6.3f, 2.8f, 0.14f, paint, Swatch.White);
            Driveways.Add(new Pose(centre + new Vector3(19.3f, Kerb + 0.08f, -16.3f), Yaw(180f)));
            PaintPumpArea(ground, 1, paint);
            buildings.Add(CityKit.Get("S_GasSmall"), position, rotation);
            group.Buildings.Add(new Building { Name = "S_GasSmall", Position = position, Yaw = 180f, Collider = StationWalls(root, "S_GasSmall", position) });
            AddBox(root, position, rotation, new Vector3(0f, 0.9f, 1f), new Vector3(0.9f, 1.8f, 1.1f));
            for (int side = -1; side <= 1; side += 2) AddBox(root, position, rotation, new Vector3(side * 1.9f, 1.9f, 1f), new Vector3(0.35f, 3.8f, 0.35f));
            Place("P_GasSign", 0, centre + new Vector3(-3.6f, Kerb, -23.4f), 180f);
            Place("P_Trash", 0, centre + new Vector3(14f, Kerb + 0.02f, -13f), 0f);
        }
    }

    /// <summary>The park pond and its ducks.</summary>
    public sealed class Pond : MonoBehaviour
    {
        private readonly Transform[] ducks = new Transform[3];

        public static void Create(Vector3 position, Transform parent)
        {
            GameObject water = CityKit.Spawn("S_Pond", 0, position, Quaternion.identity, parent);
            Pond pond = water.AddComponent<Pond>();
            for (int i = 0; i < pond.ducks.Length; i++)
            {
                pond.ducks[i] = CityKit.Spawn("S_Duck", 0, position, Quaternion.identity, water.transform).transform;
                pond.ducks[i].localScale = Vector3.one * (i == 0 ? 1.5f : 1.1f);
                pond.ducks[i].gameObject.layer = CityBuilder.PropLayer;
            }
        }

        private void Update()
        {
            for (int i = 0; i < ducks.Length; i++)
            {
                // A line of ducks swimming a lazy loop.
                float t = Time.time * 0.16f - i * 0.24f;
                Vector3 At(float a) => new Vector3(Mathf.Cos(a) * 4.6f, 0.06f, Mathf.Sin(a) * 2.6f + Mathf.Sin(a * 2f) * 0.6f);
                Vector3 here = At(t), next = At(t + 0.02f);
                ducks[i].localPosition = here + Vector3.up * (Mathf.Sin(Time.time * 2.2f + i) * 0.02f);
                ducks[i].localRotation = Quaternion.LookRotation(next - here);
            }
        }
    }
}
