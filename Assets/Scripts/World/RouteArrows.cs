using System.Collections.Generic;
using UnityEngine;

namespace Beamer.World
{
    /// <summary>
    /// Arrows painted on the road ahead that lead to the waypoint, the next checkpoint or the delivery. They glow up and fade
    /// away again one after the other. In front of a turn they bend to the side, and through the junction itself runs one big
    /// curved arrow.
    /// </summary>
    public sealed class RouteArrows : MonoBehaviour
    {
        private const float Spacing = 14f, First = 8f, Reach = 110f, Lift = 0.09f, Sharp = 32f, Warning = 40f;
        private const int Most = 9, Steps = 12;

        private sealed class Arrow
        {
            public bool Hidden;
            /// <summary>-1 or 1 in front of a left or right turn.</summary>
            public int Bend;
            public Vector3 At, Way, Up;
            public float Shown, Pulse, Wanted;
        }

        /// <summary>The curved arrow through one junction.</summary>
        private sealed class Turn
        {
            public Vector3 Corner;
            public readonly Vector3[] Line = new Vector3[Steps + 1];
            public float Shown, Wanted;
        }

        private Beamer.Game.GameDirector director;
        private Transform car;
        private MeshRenderer view;
        private Mesh mesh;
        private readonly List<Vector3> points = new List<Vector3>();
        private readonly List<Color> colors = new List<Color>();
        private readonly List<int> triangles = new List<int>();
        private readonly Dictionary<int, Arrow> placed = new Dictionary<int, Arrow>(); // by number, counted back from the target
        private readonly List<int> old = new List<int>();
        private readonly List<Turn> turns = new List<Turn>();
        private Vector3 target;

        public void Initialize(Beamer.Game.GameDirector game, Transform player)
        {
            director = game;
            car = player;
            mesh = new Mesh { name = "Route Arrows" };
            mesh.MarkDynamic();
            gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            view = gameObject.AddComponent<MeshRenderer>();
            view.sharedMaterial = CityKit.LoadMaterial("Beacon");
            view.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            view.receiveShadows = false;
        }

        private void OnDestroy() { if (mesh != null) Destroy(mesh); }

        private void LateUpdate()
        {
            IReadOnlyList<Vector3> route = director.RoutePoints;
            bool wanted = Beamer.Core.GameSettings.RoadArrows.Value == 1 && director.HasTarget && !director.GameOver && route.Count > 1;
            foreach (Arrow arrow in placed.Values) arrow.Wanted = 0f;
            foreach (Turn turn in turns) turn.Wanted = 0f;
            if (wanted)
            {
                if ((director.Target - target).sqrMagnitude > 1f)
                {
                    // A new goal: the old ones are not shown any more and fade out where they are.
                    target = director.Target;
                    placed.Clear();
                }
                Plan(route);
            }
            points.Clear();
            colors.Clear();
            triangles.Clear();
            float step = Time.deltaTime * 2.2f;
            old.Clear();
            foreach (KeyValuePair<int, Arrow> pair in placed)
            {
                Arrow arrow = pair.Value;
                arrow.Shown = Mathf.MoveTowards(arrow.Shown, arrow.Wanted, step);
                if (arrow.Shown <= 0f) { if (arrow.Wanted <= 0f) old.Add(pair.Key); continue; }
                if (arrow.Hidden) continue;
                float alpha = arrow.Shown * arrow.Pulse;
                if (arrow.Bend != 0) DrawBent(arrow, alpha * 1.25f); else DrawStraight(arrow, alpha);
            }
            foreach (int number in old) placed.Remove(number);
            for (int i = turns.Count - 1; i >= 0; i--)
            {
                Turn turn = turns[i];
                turn.Shown = Mathf.MoveTowards(turn.Shown, turn.Wanted, step);
                if (turn.Shown <= 0f) { if (turn.Wanted <= 0f) turns.RemoveAt(i); continue; }
                DrawTurn(turn);
            }
            view.enabled = points.Count > 0;
            if (points.Count == 0) return;
            mesh.Clear();
            mesh.SetVertices(points);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
        }

        /// <summary>Decides which arrows should be visible right now.</summary>
        private void Plan(IReadOnlyList<Vector3> route)
        {
            float total = 0f, firstPiece = Flat(route[1] - route[0]).magnitude;
            for (int i = 0; i + 1 < route.Count; i++) total += Flat(route[i + 1] - route[i]).magnitude;
            int number = Mathf.FloorToInt((total - First) / Spacing), piece = 0;
            float start = 0f;
            for (int n = 0; n < Most; n++, number--)
            {
                float along = total - number * Spacing;
                if (number < 1 || along > Reach) break;
                while (piece + 2 < route.Count && start + Flat(route[piece + 1] - route[piece]).magnitude < along) { start += Flat(route[piece + 1] - route[piece]).magnitude; piece++; }
                bool moving = along < firstPiece; // the piece that starts at the car changes all the time
                if (!placed.TryGetValue(number, out Arrow arrow)) { placed[number] = arrow = new Arrow(); Place(arrow, route, piece, along - start); }
                else if (moving) Place(arrow, route, piece, along - start);
                float near = Mathf.InverseLerp(4f, 14f, along), far = Mathf.InverseLerp(Reach, Reach * 0.45f, along);
                arrow.Wanted = near * far;
                // One after the other they come up and go away again, towards the goal.
                float light = 0.5f + 0.5f * Mathf.Cos((number + Time.time * 2.2f) * 1.05f);
                arrow.Pulse = Mathf.Lerp(0.07f, 0.6f, light * light * (3f - 2f * light));
            }

            float travelled = firstPiece;
            for (int i = 1; i + 1 < route.Count && travelled < Reach; i++)
            {
                Vector3 before = Flat(route[i] - route[i - 1]), after = Flat(route[i + 1] - route[i]);
                float distance = travelled;
                travelled += after.magnitude;
                Turn turn = turns.Find(t => (t.Corner - Flat(route[i])).sqrMagnitude < 16f);
                if (turn == null)
                {
                    if (before.magnitude < 12f || after.magnitude < 5f || Vector3.Angle(before, after) < Sharp) continue;
                    turn = Shape(Flat(route[i]), before.normalized, after.normalized, Mathf.Min(11f, after.magnitude));
                    turns.Add(turn);
                }
                turn.Wanted = Mathf.InverseLerp(Reach, Reach * 0.6f, distance);
            }
        }

        private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        private static Vector3 Lane(Vector3 at, Vector3 way)
        {
            RoadGraph.NearestLane(at, way, 0f, out Vector3 lane, out Vector3 heading);
            return (Flat(lane) - at).sqrMagnitude < 64f && Vector3.Dot(heading, way) > 0.75f ? Flat(lane) : at;
        }

        private static Vector3 Drop(Vector3 at, out Vector3 up)
        {
            float y = WorldMap.FromHome(at.x, at.z) < WorldMap.HomeHalf ? 0f : WorldMap.Surface(at.x, at.z);
            up = Vector3.up;
            if (UnityEngine.Physics.Raycast(new Vector3(at.x, y + 2.2f, at.z), Vector3.down, out RaycastHit ground, 6f, 1, QueryTriggerInteraction.Ignore) && ground.rigidbody == null)
            {
                y = ground.point.y;
                up = ground.normal;
            }
            return new Vector3(at.x, y, at.z);
        }

        private static Turn Shape(Vector3 corner, Vector3 into, Vector3 onward, float after)
        {
            Turn turn = new Turn { Corner = corner };
            Vector3 a = Lane(corner - into * 11f, into), b = Lane(corner + onward * after, onward);
            // Where the two lanes would meet.
            float cross = into.x * onward.z - into.z * onward.x;
            Vector3 middle = (a + b) * 0.5f;
            if (Mathf.Abs(cross) > 0.25f)
            {
                float t = ((b.x - a.x) * onward.z - (b.z - a.z) * onward.x) / cross;
                if (t > 0f && t < 34f) middle = a + into * t;
            }
            for (int i = 0; i <= Steps; i++)
            {
                float t = i / (float)Steps;
                turn.Line[i] = Drop(Vector3.Lerp(Vector3.Lerp(a, middle, t), Vector3.Lerp(middle, b, t), t), out _);
            }
            return turn;
        }

        /// <summary>Finds the lane and the ground for one arrow.</summary>
        private static void Place(Arrow arrow, IReadOnlyList<Vector3> route, int piece, float along)
        {
            Vector3 step = Flat(route[piece + 1] - route[piece]);
            float length = Mathf.Max(0.01f, step.magnitude);
            Vector3 way = step / length, at = Flat(route[piece]) + way * along;
            arrow.Bend = 0;
            // The junction itself belongs to the big curved one.
            arrow.Hidden = piece > 0 && along < 13f && Vector3.Angle(way, Flat(route[piece] - route[piece - 1])) > Sharp;
            float left = length - along;
            for (int i = piece; i + 2 < route.Count && left < Warning; i++)
            {
                Vector3 now = Flat(route[i + 1] - route[i]), next = Flat(route[i + 2] - route[i + 1]);
                if (Vector3.Angle(now, next) > Sharp)
                {
                    if (left < 13f) arrow.Hidden = true;
                    else arrow.Bend = Vector3.Cross(now, next).y > 0f ? 1 : -1;
                    break;
                }
                left += next.magnitude;
            }
            RoadGraph.NearestLane(at, way, 0f, out Vector3 lane, out Vector3 heading);
            // Only along the road; the last bit to a door or a hidden place goes straight there.
            if ((Flat(lane) - at).sqrMagnitude < 8f * 8f && Vector3.Dot(heading, way) > 0.75f) { at = Flat(lane); way = heading; }
            arrow.At = Drop(at, out arrow.Up);
            arrow.Way = Vector3.ProjectOnPlane(way, arrow.Up).normalized;
        }

        private static Color Shade(float alpha, float strong)
        {
            Color color = new Color(1f, 0.9f, 0.35f).linear;
            color.a = Mathf.Clamp01(alpha * strong);
            return color;
        }

        private void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color first, Color last)
        {
            int v = points.Count;
            points.Add(a); points.Add(b); points.Add(c); points.Add(d);
            colors.Add(first); colors.Add(last); colors.Add(last); colors.Add(first);
            triangles.Add(v); triangles.Add(v + 1); triangles.Add(v + 2);
            triangles.Add(v); triangles.Add(v + 2); triangles.Add(v + 3);
        }

        private void Tip(Vector3 left, Vector3 tip, Vector3 right, Color color)
        {
            int v = points.Count;
            points.Add(left); points.Add(tip); points.Add(right);
            for (int i = 0; i < 3; i++) colors.Add(color);
            triangles.Add(v); triangles.Add(v + 1); triangles.Add(v + 2);
        }

        /// <summary>Two slanted bars that meet at the tip. Wider than the car, so both ends stay in sight past it.</summary>
        private void DrawStraight(Arrow a, float alpha)
        {
            Vector3 right = Vector3.Cross(a.Up, a.Way), at = a.At + a.Up * Lift, low = at + a.Way, high = at + a.Way * 2.6f;
            Color strong = Shade(alpha, 1f), weak = Shade(alpha, 0.75f);
            Quad(at - right * 3f - a.Way * 2.2f, at - right * 3f - a.Way * 0.7f, high, low, weak, weak);
            Quad(low, high, at + right * 3f - a.Way * 0.7f, at + right * 3f - a.Way * 2.2f, strong, strong);
        }

        /// <summary>The arrow of a turning lane: straight on, and then off to the side.</summary>
        private void DrawBent(Arrow a, float alpha)
        {
            Vector3 side = Vector3.Cross(a.Up, a.Way) * a.Bend, at = a.At + a.Up * Lift - side * 1.2f;
            Color strong = Shade(alpha, 1f), weak = Shade(alpha, 0.55f);
            Vector3 P(float x, float z) => at + side * x + a.Way * z;
            void Bar(Vector3 p, Vector3 q, Vector3 r, Vector3 s, Color from, Color to) { if (a.Bend > 0) Quad(p, q, r, s, from, to); else Quad(s, r, q, p, from, to); }
            Bar(P(-0.45f, -4f), P(-0.45f, 1.1f), P(0.45f, 0.2f), P(0.45f, -4f), weak, strong);
            Bar(P(0.45f, 0.2f), P(-0.45f, 1.1f), P(0.35f, 2f), P(2f, 2f), strong, strong);
            Bar(P(0.45f, 0.2f), P(0.35f, 2f), P(2f, 2f), P(2f, 0.2f), strong, strong);
            if (a.Bend > 0) Tip(P(2f, 3.6f), P(4.1f, 1.1f), P(2f, -1.4f), strong); else Tip(P(2f, -1.4f), P(4.1f, 1.1f), P(2f, 3.6f), strong);
        }

        /// <summary>A broad band through the junction that ends in an arrowhead. A light runs along it.</summary>
        private void DrawTurn(Turn turn)
        {
            const float half = 0.85f;
            float pulse = Mathf.Repeat(Time.time * 0.85f, 1f);
            Color At(int i)
            {
                float t = i / (float)Steps, away = Mathf.Abs(Mathf.Repeat(t - pulse + 0.5f, 1f) - 0.5f);
                return Shade(turn.Shown * Mathf.Lerp(0.72f, 0.26f, Mathf.SmoothStep(0f, 1f, away * 2.6f)) * Mathf.Clamp01(0.15f + t * 4f), 1f);
            }
            Vector3 up = Vector3.up * (Lift + 0.01f);
            Vector3 Side(int i)
            {
                Vector3 way = Flat(turn.Line[Mathf.Min(i + 1, Steps)] - turn.Line[Mathf.Max(i - 1, 0)]).normalized;
                return Vector3.Cross(Vector3.up, way);
            }
            int last = Steps - 2;
            for (int i = 0; i < last; i++)
            {
                Vector3 s = Side(i) * half, e = Side(i + 1) * half, p = turn.Line[i] + up, q = turn.Line[i + 1] + up;
                Quad(p - s, q - e, q + e, p + s, At(i), At(i + 1));
            }
            Vector3 neck = turn.Line[last] + up, wide = Side(last) * 2.3f, ahead = Vector3.Cross(Side(last), Vector3.up) * 3.4f;
            Tip(neck - wide, neck + ahead, neck + wide, At(last));
        }
    }
}
