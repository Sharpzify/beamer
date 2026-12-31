using System.Collections.Generic;
using UnityEngine;

namespace Beamer.World
{
    /// <summary>A road that does not follow the grid: a country loop outside the city, or a neighborhood street through a block.</summary>
    public sealed class SideRoad
    {
        public string Name;
        public float Width;
        public bool Country;
        public readonly List<Vector3> Points = new List<Vector3>();

        /// <summary>Half the width at each point; country roads get wider where they meet the city.</summary>
        public readonly List<float> Halves = new List<float>();
        public float HalfAt(int i) => i < Halves.Count ? Halves[i] : Width * 0.5f;

        /// <summary>Unit vector to the right of the road at a sample.</summary>
        public Vector3 Right(int i)
        {
            Vector3 along = Points[Mathf.Min(i + 1, Points.Count - 1)] - Points[Mathf.Max(i - 1, 0)];
            along.y = 0f;
            return Vector3.Cross(Vector3.up, along.normalized);
        }
    }

    /// <summary>Winding country roads around the city and neighborhood streets through some blocks, so the map is not just a grid.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // statics are reset by hand at start-up
    public static class SideRoads
    {
        public struct Lot { public Vector3 Position, Stop, Door; public float Yaw; public string Address; }

        /// <summary>A neighborhood street through block X, Z. From and To are the sides of the block it comes out on.</summary>
        public struct Alley { public int X, Z; public Vector2Int From, To; }

        public static readonly Alley[] Alleys =
        {
            Straight(1, 1, true), Straight(0, 4, false), Straight(4, 4, true), Straight(5, 2, false), Straight(3, 5, true),
            Bend(5, 0, -1, 1), Bend(1, 4, 1, -1), Bend(0, 1, 1, 1), Bend(4, 1, 1, -1)
        };

        public const float LakeX = -262f, LakeZ = 8f;
        public static readonly List<SideRoad> All = new List<SideRoad>();
        public static readonly List<Lot> Lots = new List<Lot>();

        private static Alley Straight(int x, int z, bool northSouth) => new Alley
            { X = x, Z = z, From = northSouth ? Vector2Int.down : Vector2Int.left, To = northSouth ? Vector2Int.up : Vector2Int.right };
        private static Alley Bend(int x, int z, int sideX, int sideZ) => new Alley
            { X = x, Z = z, From = new Vector2Int(0, sideZ), To = new Vector2Int(sideX, 0) };

        /// <summary>Which neighborhood street runs through a block, or -1.</summary>
        public static int StreetIn(int blockX, int blockZ) => System.Array.FindIndex(Alleys, a => a.X == blockX && a.Z == blockZ);

        /// <summary>True if a spot is on a side road, a house plot or the lake.</summary>
        public static bool Blocked(Vector3 p, float margin)
        {
            foreach (SideRoad road in All)
            {
                for (int i = 0; i < road.Points.Count; i++)
                {
                    float reach = road.HalfAt(i) + margin;
                    if (Flat(road.Points[i] - p).sqrMagnitude < reach * reach) return true;
                }
            }
            foreach (Lot lot in Lots) if (Flat(lot.Position - p).sqrMagnitude < 81f) return true;
            return LakeRadius(p) < 1.12f || WorldMap.RoadGap(p.x, p.z) < margin + 1f;
        }

        private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        /// <summary>Below 1 is water.</summary>
        private static float LakeRadius(Vector3 p) => new Vector2((p.x - LakeX) / 22f, (p.z - LakeZ) / 34f).magnitude;

        public static void Plan()
        {
            All.Clear();
            Lots.Clear();
            Loop("Meadow Rd", new Vector2(224f, -144f), new Vector2(250f, -145f), new Vector2(284f, -108f), new Vector2(300f, -44f),
                new Vector2(268f, 8f), new Vector2(294f, 62f), new Vector2(274f, 116f), new Vector2(248f, 143f), new Vector2(224f, 144f));
            Loop("Lakeside Rd", new Vector2(-224f, 144f), new Vector2(-250f, 143f), new Vector2(-280f, 112f), new Vector2(-303f, 52f),
                new Vector2(-300f, -24f), new Vector2(-272f, -62f), new Vector2(-246f, -72f), new Vector2(-224f, -72f));
            Loop("Pinewood Rd", new Vector2(-72f, 224f), new Vector2(-73f, 250f), new Vector2(-40f, 288f), new Vector2(18f, 270f),
                new Vector2(62f, 300f), new Vector2(118f, 282f), new Vector2(143f, 248f), new Vector2(144f, 224f));
            Loop("Skyline Rd", new Vector2(72f, -224f), new Vector2(73f, -250f), new Vector2(30f, -292f), new Vector2(-28f, -304f),
                new Vector2(-66f, -264f), new Vector2(-112f, -278f), new Vector2(-143f, -248f), new Vector2(-144f, -224f));
            foreach (Alley alley in Alleys) AddAlley(alley);
        }

        private static void Loop(string name, params Vector2[] corners)
        {
            SideRoad road = new SideRoad { Name = name, Width = 11f, Country = true };
            for (int i = 0; i < corners.Length - 1; i++)
            {
                Vector2 a = corners[Mathf.Max(i - 1, 0)], b = corners[i], c = corners[i + 1], d = corners[Mathf.Min(i + 2, corners.Length - 1)];
                int steps = Mathf.Max(2, Mathf.RoundToInt((c - b).magnitude / 4f));
                for (int s = 0; s < steps; s++) road.Points.Add(Curve(a, b, c, d, s / (float)steps));
            }
            Vector2 last = corners[corners.Length - 1];
            road.Points.Add(new Vector3(last.x, 0f, last.y));

            LeaveStraight(road, road.Points[0]);
            LeaveStraight(road, road.Points[road.Points.Count - 1]);

            float length = 0f;
            for (int i = 1; i < road.Points.Count; i++) length += (road.Points[i] - road.Points[i - 1]).magnitude;
            const float flatEnds = 40f;
            int hills = Mathf.Max(1, Mathf.FloorToInt((length - flatEnds * 2f) / 58f));
            float hillLength = (length - flatEnds * 2f) / hills, travelled = 0f, sinceHouse = 0f;
            int side = 1;
            Vector3 before = road.Points[0];
            for (int i = 0; i < road.Points.Count; i++)
            {
                float step = Flat(road.Points[i] - before).magnitude;
                before = road.Points[i];
                travelled += step;
                sinceHouse += step;
                // As wide as a city street at the junction, then slowly narrower.
                float fromCity = Mathf.Min(travelled, length - travelled);
                road.Halves.Add(Mathf.Lerp(CityBuilder.RoadWidth * 0.5f, road.Width * 0.5f, Mathf.SmoothStep(0f, 1f, (fromCity - 12f) / 40f)));
                float t = (travelled - flatEnds) / hillLength;
                float rise = 0f;
                if (t > 0f && t < hills && (int)t % 2 == 0)
                {
                    // Crests on every other stretch: enough to go light over, or airborne when flat out.
                    float wave = Mathf.Sin(Mathf.PI * (t - (int)t));
                    rise = ((int)t % 4 == 0 ? 2f : 1.5f) * wave * wave;
                }
                road.Points[i] = new Vector3(before.x, 0.03f + rise, before.z);
                if (rise > 0.06f || sinceHouse < 24f || travelled < 22f || travelled > length - 22f) continue;
                if (AddLot(road, i, side)) { sinceHouse = 0f; side = -side; }
            }
            All.Add(road);
        }

        /// <summary>The way out of the city at a point on its edge: exactly north, east, south or west.</summary>
        private static Vector3 WayOut(Vector3 edge) => Mathf.Abs(edge.x) > Mathf.Abs(edge.z)
            ? new Vector3(Mathf.Sign(edge.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(edge.z));

        /// <summary>Makes the first metres run square to the city street, so the junction lines up; the bend starts after that.</summary>
        private static void LeaveStraight(SideRoad road, Vector3 edge)
        {
            Vector3 outward = WayOut(edge), aside = Vector3.Cross(Vector3.up, outward);
            for (int i = 0; i < road.Points.Count; i++)
            {
                Vector3 offset = road.Points[i] - edge;
                float along = Vector3.Dot(offset, outward), lateral = Vector3.Dot(offset, aside);
                if (along > 24f || Mathf.Abs(lateral) > 12f) continue;
                road.Points[i] -= aside * (lateral * (1f - Mathf.SmoothStep(0f, 1f, (along - 8f) / 16f)));
            }
        }

        private static bool AddLot(SideRoad road, int i, int side)
        {
            Vector3 centre = Flat(road.Points[i]);
            Vector3 along = Flat(road.Points[Mathf.Min(i + 1, road.Points.Count - 1)] - road.Points[i - 1]).normalized;
            Vector3 out_ = Vector3.Cross(Vector3.up, along) * side;
            Vector3 position = centre + out_ * 17f;
            if (Mathf.Max(Mathf.Abs(position.x), Mathf.Abs(position.z)) < CityBuilder.HalfCity + 19f) return false;
            if (position.magnitude > 322f || LakeRadius(position) < 1.5f) return false;
            foreach (Vector3 point in road.Points) if (Flat(point - position).sqrMagnitude < 13f * 13f) return false;
            Lots.Add(new Lot
            {
                Position = position, Yaw = Quaternion.LookRotation(-out_).eulerAngles.y,
                Stop = centre + out_ * 3f, Door = centre + out_ * 8f,
                Address = (Lots.Count * 4 + 3) + " " + road.Name
            });
            return true;
        }

        private static Vector3 Curve(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float t)
        {
            Vector2 p = 0.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * (t * t) + (3f * b - a - 3f * c + d) * (t * t * t));
            return new Vector3(p.x, 0f, p.y);
        }

        private static void AddAlley(Alley alley)
        {
            const float mouth = 28.4f, kerb = 27.4f, bend = 11f, top = 0.175f;
            Vector3 centre = CityBuilder.BlockCentre(alley.X, alley.Z);
            Vector3 from = new Vector3(alley.From.x, 0f, alley.From.y), to = new Vector3(alley.To.x, 0f, alley.To.y);
            SideRoad road = new SideRoad { Name = "Neighborhood Street", Width = 8f };
            road.Points.Add(centre + from * mouth + Vector3.up * 0.025f);
            for (float d = kerb; d > bend; d -= 4f) road.Points.Add(centre + from * d + Vector3.up * top);
            for (int i = 0; i <= 8; i++)
            {
                float t = i / 8f;
                road.Points.Add(centre + Vector3.Lerp(Vector3.Lerp(from * bend, Vector3.zero, t), Vector3.Lerp(Vector3.zero, to * bend, t), t)
                                + Vector3.up * top);
            }
            for (float d = kerb - 16f; d < kerb - 0.1f; d += 4f) if (d > bend + 0.1f) road.Points.Add(centre + to * d + Vector3.up * top);
            road.Points.Add(centre + to * kerb + Vector3.up * top);
            road.Points.Add(centre + to * mouth + Vector3.up * 0.025f);
            All.Add(road);
        }

        public static void Build(Transform root)
        {
            ChunkBuilder shore = new ChunkBuilder();
            WaterLook.Surface water = new WaterLook.Surface();
            for (int ring = 0; ring < 2; ring++)
                for (int i = 0; i < 20; i++)
                {
                    float size = ring == 0 ? 1.1f : 1f, y = ring == 0 ? 0.03f : 0.1f;
                    Vector3 Shore(int n)
                    {
                        float a = n * Mathf.PI * 2f / 20f, r = size * (0.93f + 0.07f * Mathf.Sin(n * Mathf.PI * 0.6f));
                        return new Vector3(LakeX + Mathf.Cos(a) * 22f * r, y, LakeZ + Mathf.Sin(a) * 34f * r);
                    }
                    Vector3 middle = new Vector3(LakeX, y, LakeZ);
                    if (ring == 0) shore.Quad(middle, Shore(i + 1), Shore(i), middle, Swatch.Dirt);
                    else water.Triangle(middle, Shore(i + 1), Shore(i), 1.9f, 0f, 0f, new Vector2(0.12f, 0.08f), true);
                }
            shore.Spawn("Shore", root, false, false);
            water.Spawn("Lake", root);

            foreach (SideRoad road in All)
            {
                ChunkBuilder surface = new ChunkBuilder(), paint = new ChunkBuilder();
                float dash = 0f, length = 0f, along = 0f;
                for (int i = 1; i < road.Points.Count; i++) length += (road.Points[i] - road.Points[i - 1]).magnitude;
                for (int i = 0; i < road.Points.Count - 1; i++)
                {
                    Vector3 a = road.Points[i], b = road.Points[i + 1], ra = road.Right(i), rb = road.Right(i + 1);
                    float half = road.HalfAt(i), halfB = road.HalfAt(i + 1), step = (b - a).magnitude;
                    surface.Quad(a - ra * half, b - rb * halfB, b + rb * halfB, a + ra * half, Swatch.Asphalt);
                    if (!road.Country)
                    {
                        if (i == 0 || i == road.Points.Count - 2) continue; // the ends cross the city sidewalk
                        const float walk = 1.8f;
                        Vector3 lift = Vector3.up * 0.02f;
                        const float lip = 0.12f; // overlaps the road, so no grass shows through the step
                        surface.Quad(a - ra * (half + walk) + lift, b - rb * (half + walk) + lift, b - rb * (half - lip) + lift, a - ra * (half - lip) + lift, Swatch.Sidewalk);
                        surface.Quad(a + ra * (half - lip) + lift, b + rb * (half - lip) + lift, b + rb * (half + walk) + lift, a + ra * (half + walk) + lift, Swatch.Sidewalk);
                        continue;
                    }
                    // Sloping verges, so leaving the road on a crest is a roll down and not a cliff.
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Vector3 ea = a + ra * (half * side), eb = b + rb * (halfB * side);
                        Vector3 ga = Ground(ea + ra * (side * (1.1f + a.y * 2.4f))), gb = Ground(eb + rb * (side * (1.1f + b.y * 2.4f)));
                        if (side < 0) surface.Quad(ga, gb, eb, ea, Swatch.Dirt); else surface.Quad(ea, eb, gb, ga, Swatch.Dirt);
                        if (along < MouthRadius - 0.5f || along + step > length - MouthRadius + 0.5f) continue; // the junction has its own curved lines
                        Vector3 up = Vector3.up * 0.03f;
                        Vector3 la = a + ra * ((half - 0.4f) * side) + up, lb = b + rb * ((halfB - 0.4f) * side) + up;
                        paint.Quad(la - ra * 0.08f, lb - rb * 0.08f, lb + rb * 0.08f, la + ra * 0.08f, Swatch.White);
                    }
                    along += step;
                    dash += step;
                    if (dash % 8f < 4f && along > 13f && along < length - 9f)
                    {
                        Vector3 up = Vector3.up * 0.03f;
                        paint.Quad(a - ra * 0.09f + up, b - rb * 0.09f + up, b + rb * 0.09f + up, a + ra * 0.09f + up, Swatch.Yellow);
                    }
                }
                if (road.Country)
                {
                    int last = road.Points.Count - 1;
                    Mouth(surface, paint, road.Points[0], WayOut(road.Points[0]));
                    Mouth(surface, paint, road.Points[last], WayOut(road.Points[last]));
                }
                surface.Spawn(road.Name, root, false, road.Country);
                if (road.Country) paint.Spawn(road.Name + " Markings", root, false, false);
            }
        }

        private const float MouthRadius = 7f;

        /// <summary>
        /// Where a country road leaves the city: rounded corners, a crosswalk, a stop line and a stop sign,
        /// so the junction looks like every other one.
        /// </summary>
        public static void Mouth(ChunkBuilder surface, ChunkBuilder paint, Vector3 edge, Vector3 outward, Transform parent = null)
        {
            Vector3 right = Vector3.Cross(Vector3.up, outward), up = Vector3.up * 0.03f;
            const float half = CityBuilder.RoadWidth * 0.5f;
            Vector3 P(float x, float along) => edge + right * x + outward * along;
            void Paint(float x, float along, float width, float depth, Swatch swatch) =>
                Up(paint, P(x - width * 0.5f, along - depth * 0.5f) + up, P(x - width * 0.5f, along + depth * 0.5f) + up,
                    P(x + width * 0.5f, along + depth * 0.5f) + up, P(x + width * 0.5f, along - depth * 0.5f) + up, swatch);

            // Reaches a little into the city street and down to it, so no seam shows where they meet.
            Vector3 low = Vector3.down * 0.022f;
            const float reach = half + MouthRadius;
            // At a corner of the city there is no street on one side to turn into, so no curve either.
            bool Street(int side) { Vector3 end = P(side * reach, 0f); return Mathf.Max(Mathf.Abs(end.x), Mathf.Abs(end.z)) < CityBuilder.HalfCity + half + 1f; }
            float left = Street(-1) ? -reach : -half, wide = Street(1) ? reach : half;
            Up(surface, P(left, -0.9f) + low, P(left, 0.02f), P(wide, 0.02f), P(wide, -0.9f) + low, Swatch.Asphalt);

            for (int side = -1; side <= 1; side += 2)
            {
                if (!Street(side)) continue;
                Vector3 corner = P(side * half, 0f) + Vector3.up * 0.006f;
                Vector3 Arc(int n, float radius)
                {
                    float a = n * Mathf.PI * 0.5f / 8f;
                    return P(side * (half + MouthRadius - Mathf.Cos(a) * radius), MouthRadius - Mathf.Sin(a) * radius) + Vector3.up * 0.006f;
                }
                for (int n = 0; n < 8; n++)
                {
                    Up(surface, corner, Arc(n, MouthRadius), Arc(n + 1, MouthRadius), corner, Swatch.Asphalt);
                    Up(paint, Arc(n, MouthRadius + 0.32f) + up, Arc(n + 1, MouthRadius + 0.32f) + up,
                        Arc(n + 1, MouthRadius + 0.48f) + up, Arc(n, MouthRadius + 0.48f) + up, Swatch.White);
                }
            }
            for (float x = -6.6f; x < 7f; x += 1.65f) Paint(x, 2.2f, 0.8f, 3f, Swatch.White);
            Paint(-4f, 4.8f, 7f, 0.4f, Swatch.White); // only on the lane that arrives at the city
            CityBuilder.PlaceStopSign(new Vector3(edge.x, 0f, edge.z) + outward * 7.6f - right * (half + 1.9f), outward, parent);
        }

        /// <summary>A quad that always faces up, whichever way round the corners are given.</summary>
        private static void Up(ChunkBuilder chunk, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Swatch swatch)
        {
            if (Vector3.Cross(b - a, c - a).y >= 0f) chunk.Quad(a, b, c, d, swatch);
            else chunk.Quad(d, c, b, a, swatch);
        }

        private static Vector3 Ground(Vector3 p) => new Vector3(p.x, -0.03f, p.z);
    }
}
