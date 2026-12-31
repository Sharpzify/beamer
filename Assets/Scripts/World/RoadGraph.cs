using System.Collections.Generic;
using UnityEngine;

namespace Beamer.World
{
    /// <summary>All roads as connected points, so the map can show the way and rivals can find it.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // rebuilt with every new city
    public static class RoadGraph
    {
        private const int Parts = 4; // pieces per city block
        private static readonly List<Vector3> points = new List<Vector3>();
        private static readonly List<List<int>> links = new List<List<int>>();
        private static readonly List<float> lanes = new List<float>(); // distance from the middle of the road to the middle of the right lane
        private static float[] cost;
        private static int[] previous;
        private static bool[] done;
        private static readonly List<(float Cost, int Point)> heap = new List<(float, int)>();

        public static void Build()
        {
            points.Clear();
            links.Clear();
            lanes.Clear();
            int size = CityBuilder.Blocks + 1;
            for (int i = 0; i < size; i++)
                for (int j = 0; j < size; j++) Add(CityBuilder.Node(i, j));
            for (int i = 0; i < size; i++)
                for (int j = 0; j < size; j++)
                {
                    if (i + 1 < size) Street(i * size + j, (i + 1) * size + j);
                    if (j + 1 < size) Street(i * size + j, i * size + j + 1);
                }
            int city = points.Count;
            foreach (SideRoad road in SideRoads.All)
            {
                int last = Nearest(road.Points[0], city);
                for (int k = 1; k < road.Points.Count; k++)
                {
                    int next = Add(Flat(road.Points[k]));
                    lanes[next] = road.Width * 0.22f;
                    Link(last, next);
                    last = next;
                }
                Link(last, Nearest(road.Points[road.Points.Count - 1], city));
            }
            // The highways and far cities join on.
            int first = points.Count;
            foreach (Vector3 node in WorldMap.Nodes) Add(Flat(node));
            foreach (WildRoad road in WorldMap.Roads)
            {
                int last = road.Dirt ? Nearest(road.Points[0], points.Count) : road.From < 0 ? Nearest(road.Points[0], city) : first + road.From;
                for (int k = road.From < 0 ? 0 : 1; k < road.Points.Count - (road.Dirt ? 0 : 1); k++)
                {
                    int next = Add(Flat(road.Points[k]));
                    lanes[next] = road.Half * 0.5f;
                    Link(last, next);
                    last = next;
                }
                if (!road.Dirt) Link(last, first + road.To);
            }
            cost = new float[points.Count];
            previous = new int[points.Count];
            done = new bool[points.Count];
        }

        private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
        private static int Add(Vector3 point) { points.Add(point); links.Add(new List<int>()); lanes.Add(CityBuilder.LaneOffset); return points.Count - 1; }
        private static void Link(int a, int b) { links[a].Add(b); links[b].Add(a); }

        private static void Street(int a, int b)
        {
            int last = a;
            for (int k = 1; k < Parts; k++)
            {
                int next = Add(Vector3.Lerp(points[a], points[b], k / (float)Parts));
                Link(last, next);
                last = next;
            }
            Link(last, b);
        }

        private static int Nearest(Vector3 position, int count)
        {
            int best = 0;
            float distance = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                float d = Flat(points[i] - position).sqrMagnitude;
                if (d < distance) { distance = d; best = i; }
            }
            return best;
        }

        private static readonly System.Random dice = new System.Random();
        private static Vector3 lastStart = new Vector3(0f, 0f, float.MaxValue);

        /// <summary>A random place on a city street, between two junctions, well away from the last one.</summary>
        public static void RandomStart(out Vector3 spot, out Quaternion turn)
        {
            int size = CityBuilder.Blocks + 1;
            do
            {
                bool north = dice.Next(2) == 0;
                int line = dice.Next(size), block = dice.Next(CityBuilder.Blocks), way = dice.Next(2) * 2 - 1;
                float along = CityBuilder.RoadLine(block) + 22f + (float)dice.NextDouble() * 28f, across = CityBuilder.RoadLine(line);
                Vector3 forward = (north ? Vector3.forward : Vector3.right) * way;
                spot = (north ? new Vector3(across, 0.05f, along) : new Vector3(along, 0.05f, across)) + Vector3.Cross(Vector3.up, forward) * CityBuilder.LaneOffset;
                turn = Quaternion.LookRotation(forward);
            }
            while ((spot - lastStart).sqrMagnitude < 120f * 120f);
            lastStart = spot;
        }

        /// <summary>The closest spot in the middle of a right-hand lane.</summary>
        /// <param name="facing">Of the two directions, the one closer to this is taken.</param>
        /// <param name="shift">Moves the spot this many metres up or down the road.</param>
        public static void NearestLane(Vector3 position, Vector3 facing, float shift, out Vector3 spot, out Vector3 along)
        {
            position.y = 0f;
            float best = float.MaxValue;
            int a = 0, b = links[0][0];
            float at = 0f;
            for (int i = 0; i < points.Count; i++)
                foreach (int next in links[i])
                {
                    if (next < i) continue;
                    Vector3 piece = points[next] - points[i];
                    float t = Mathf.Clamp01(Vector3.Dot(position - points[i], piece) / Mathf.Max(0.01f, piece.sqrMagnitude));
                    float distance = (points[i] + piece * t - position).sqrMagnitude;
                    if (distance >= best) continue;
                    best = distance;
                    a = i;
                    b = next;
                    at = t;
                }
            if (Vector3.Dot(points[b] - points[a], facing) < 0f) { (a, b) = (b, a); at = 1f - at; }
            // Follow the road when the shift goes past the end of this piece.
            float metres = at * (points[b] - points[a]).magnitude + shift;
            for (int guard = 0; guard < 12; guard++)
            {
                float length = (points[b] - points[a]).magnitude;
                if (metres > length)
                {
                    int next = Onward(a, b);
                    if (next < 0) { metres = length; break; }
                    metres -= length;
                    a = b;
                    b = next;
                }
                else if (metres < 0f)
                {
                    int before = Onward(b, a);
                    if (before < 0) { metres = 0f; break; }
                    b = a;
                    a = before;
                    metres += (points[b] - points[a]).magnitude;
                }
                else break;
            }
            along = (points[b] - points[a]).normalized;
            spot = points[a] + along * metres + Vector3.Cross(Vector3.up, along) * Mathf.Min(lanes[a], lanes[b]);
        }

        /// <summary>The straightest way on from b when coming from a, or -1 at a dead end.</summary>
        private static int Onward(int a, int b)
        {
            Vector3 way = (points[b] - points[a]).normalized;
            float straightest = 0.3f;
            int found = -1;
            foreach (int next in links[b])
            {
                float dot = Vector3.Dot(way, (points[next] - points[b]).normalized);
                if (next == a || dot <= straightest) continue;
                straightest = dot;
                found = next;
            }
            return found;
        }

        /// <summary>Adds the shortest way along the roads to a list, starting at the given position and ending at the target.</summary>
        public static void Path(Vector3 start, Vector3 target, List<Vector3> into)
        {
            int first = Nearest(start, points.Count), goal = Nearest(target, points.Count);
            for (int i = 0; i < cost.Length; i++) { cost[i] = float.MaxValue; done[i] = false; previous[i] = -1; }
            heap.Clear();
            // Search from the goal, so the finished chain can be read off from the start.
            cost[goal] = 0f;
            Push(0f, goal);
            while (heap.Count > 0)
            {
                int point = Pop();
                if (done[point]) continue;
                done[point] = true;
                if (point == first) break;
                foreach (int next in links[point])
                {
                    float total = cost[point] + (points[next] - points[point]).magnitude;
                    if (total >= cost[next]) continue;
                    cost[next] = total;
                    previous[next] = point;
                    Push(total, next);
                }
            }
            into.Add(Flat(start));
            int at = first;
            // The nearest point may lie behind; skip it when the next one is on this side of it.
            if (previous[at] >= 0 && Flat(points[previous[at]] - start).magnitude < (points[previous[at]] - points[at]).magnitude) at = previous[at];
            while (at >= 0 && at != goal) { into.Add(points[at]); at = previous[at]; }
            Vector3 end = Flat(target);
            if (into.Count < 2 || (points[goal] - into[into.Count - 1]).magnitude < (end - into[into.Count - 1]).magnitude) into.Add(points[goal]);
            into.Add(end);
        }

        private static void Push(float value, int point)
        {
            heap.Add((value, point));
            int i = heap.Count - 1;
            while (i > 0 && heap[(i - 1) / 2].Cost > heap[i].Cost)
            {
                (heap[i], heap[(i - 1) / 2]) = (heap[(i - 1) / 2], heap[i]);
                i = (i - 1) / 2;
            }
        }

        private static int Pop()
        {
            int top = heap[0].Point, last = heap.Count - 1, i = 0;
            heap[0] = heap[last];
            heap.RemoveAt(last);
            while (true)
            {
                int child = i * 2 + 1;
                if (child >= last) break;
                if (child + 1 < last && heap[child + 1].Cost < heap[child].Cost) child++;
                if (heap[i].Cost <= heap[child].Cost) break;
                (heap[i], heap[child]) = (heap[child], heap[i]);
                i = child;
            }
            return top;
        }
    }
}
