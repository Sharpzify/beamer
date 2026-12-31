using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Beamer.UI
{
    /// <summary>
    /// A thick line for the maps in one piece. The built-in pen puts every bit of a line down on its own, which leaves
    /// hairline cracks across a road at every point it is made of. Here the bits share their corners.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // only scratch lists, emptied before every use
    internal static class Ribbon
    {
        private const float Soft = 0.6f; // half the width of the faded edge
        private const int Cap = 7;
        /// <summary>Size of the map being drawn: everything gets see-through towards its edge. 0 draws at full strength.</summary>
        public static float Edge;
        /// <summary>1 inside the map, going down to 0 over the last stretch before the edge of a rounded square.</summary>
        public static float Fade(Vector2 at, float size)
        {
            float half = size * 0.5f, round = size * 0.2f, x = Mathf.Abs(at.x - half) - half + round, y = Mathf.Abs(at.y - half) - half + round;
            float outer = new Vector2(Mathf.Max(x, 0f), Mathf.Max(y, 0f)).magnitude, inside = round - outer - Mathf.Min(Mathf.Max(x, y), 0f);
            float t = Mathf.Clamp01(inside / (size * 0.13f));
            return t * t * (3f - 2f * t);
        }
        private static readonly List<Vector2> points = new List<Vector2>();
        private static readonly List<Color> colors = new List<Color>();
        private static readonly List<Vertex> vertices = new List<Vertex>();
        private static readonly List<ushort> indices = new List<ushort>();

        public static void Draw(MeshGenerationContext context, List<Vector2> line, float width, Color color, bool closed = false, List<Color> shades = null)
        {
            points.Clear();
            colors.Clear();
            for (int i = 0; i < line.Count; i++)
            {
                if (points.Count > 0 && (line[i] - points[points.Count - 1]).sqrMagnitude <= 0.04f) continue;
                if (Edge > 0f && points.Count > 0)
                {
                    // Long pieces are divided, so they can fade along the way.
                    Vector2 from = points[points.Count - 1];
                    Color shade = colors[colors.Count - 1];
                    int parts = Mathf.CeilToInt((line[i] - from).magnitude / 9f);
                    for (int k = 1; k < parts; k++)
                    {
                        points.Add(Vector2.Lerp(from, line[i], k / (float)parts));
                        colors.Add(Color.Lerp(shade, shades != null ? shades[i] : color, k / (float)parts));
                    }
                }
                points.Add(line[i]);
                colors.Add(shades != null ? shades[i] : color);
            }
            if (closed && points.Count > 2 && (points[0] - points[points.Count - 1]).sqrMagnitude < 0.04f) points.RemoveAt(points.Count - 1);
            int count = points.Count;
            if (count < 2) return;
            vertices.Clear();
            indices.Clear();
            float half = width * 0.5f;
            for (int i = 0; i < count; i++)
            {
                Vector2 before = (points[i] - points[i > 0 ? i - 1 : closed ? count - 1 : 0]).normalized, after = (points[i < count - 1 ? i + 1 : closed ? 0 : i] - points[i]).normalized;
                if (before == Vector2.zero) before = after;
                if (after == Vector2.zero) after = before;
                Vector2 way = before + after;
                way = way.sqrMagnitude < 0.01f ? after : way.normalized;
                Vector2 side = new Vector2(-way.y, way.x);
                float stretch = Mathf.Min(1.5f, 1f / Mathf.Max(0.5f, Vector2.Dot(way, after))); // keeps the width around corners
                Color32 full = colors[i], none = Clear(colors[i]);
                Add(points[i] - side * ((half + Soft) * stretch), none);
                Add(points[i] - side * ((half - Soft) * stretch), full);
                Add(points[i] + side * ((half - Soft) * stretch), full);
                Add(points[i] + side * ((half + Soft) * stretch), none);
            }
            for (int i = 0; i < (closed ? count : count - 1); i++)
            {
                int a = i * 4, b = (i + 1) % count * 4;
                for (int k = 0; k < 3; k++) { Triangle(a + k, a + k + 1, b + k + 1); Triangle(a + k, b + k + 1, b + k); }
            }
            // Round ends, and round outsides for sharp corners.
            if (!closed) { Round(points[0], half, colors[0]); Round(points[count - 1], half, colors[count - 1]); }
            for (int i = closed ? 0 : 1; i < (closed ? count : count - 1); i++)
            {
                Vector2 before = points[i] - points[(i + count - 1) % count], after = points[(i + 1) % count] - points[i];
                if (Vector2.Angle(before, after) > 40f) Round(points[i], half, colors[i]);
            }
            if (vertices.Count > 65000) return;
            Send(context);
        }

        private static void Send(MeshGenerationContext context)
        {
            if (indices.Count == 0) return;
            MeshWriteData mesh = context.Allocate(vertices.Count, indices.Count);
            foreach (Vertex vertex in vertices) mesh.SetNextVertex(vertex);
            foreach (ushort index in indices) mesh.SetNextIndex(index);
        }

        /// <summary>Starts a set of filled shapes that are sent in one go.</summary>
        public static void Begin() { vertices.Clear(); indices.Clear(); }

        /// <summary>A filled shape with four corners, divided so it can fade at the edge of the map.</summary>
        public static void Quad(MeshGenerationContext context, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color32 color)
        {
            float low = Mathf.Min(Mathf.Min(a.x, b.x), Mathf.Min(c.x, d.x)), high = Mathf.Max(Mathf.Max(a.x, b.x), Mathf.Max(c.x, d.x));
            float top = Mathf.Min(Mathf.Min(a.y, b.y), Mathf.Min(c.y, d.y)), bottom = Mathf.Max(Mathf.Max(a.y, b.y), Mathf.Max(c.y, d.y));
            if (Edge > 0f && (high < 0f || bottom < 0f || low > Edge || top > Edge)) return;
            float band = Edge * 0.2f;
            bool near = Edge > 0f && (low < band || top < band || high > Edge - band || bottom > Edge - band);
            int u = near ? Mathf.Clamp(Mathf.CeilToInt((b - a).magnitude / 9f), 1, 40) : 1, v = near ? Mathf.Clamp(Mathf.CeilToInt((d - a).magnitude / 9f), 1, 40) : 1;
            if (vertices.Count + (u + 1) * (v + 1) > 60000) { Send(context); Begin(); }
            int first = vertices.Count;
            for (int j = 0; j <= v; j++)
                for (int i = 0; i <= u; i++) Add(Vector2.Lerp(Vector2.Lerp(a, b, i / (float)u), Vector2.Lerp(d, c, i / (float)u), j / (float)v), color);
            for (int j = 0; j < v; j++)
                for (int i = 0; i < u; i++)
                {
                    int k = first + j * (u + 1) + i;
                    Triangle(k, k + 1, k + u + 2);
                    Triangle(k, k + u + 2, k + u + 1);
                }
        }

        /// <summary>A round shape: the corners go around the middle.</summary>
        public static void Fan(Vector2 middle, List<Vector2> rim, Color32 color)
        {
            int first = vertices.Count;
            Add(middle, color);
            foreach (Vector2 at in rim) Add(at, color);
            for (int i = 0; i < rim.Count; i++) Triangle(first, first + 1 + i, first + 1 + (i + 1) % rim.Count);
        }

        public static void End(MeshGenerationContext context) => Send(context);

        private static Color32 Clear(Color color) => new Color(color.r, color.g, color.b, 0f);

        private static void Round(Vector2 at, float half, Color color)
        {
            Color32 full = color, none = Clear(color);
            int middle = vertices.Count, steps = Cap * 2;
            Add(at, full);
            for (int i = 0; i < steps; i++)
            {
                float angle = i * Mathf.PI * 2f / steps;
                Vector2 way = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                Add(at + way * (half - Soft), full);
                Add(at + way * (half + Soft), none);
            }
            for (int i = 0; i < steps; i++)
            {
                int a = middle + 1 + i * 2, b = middle + 1 + (i + 1) % steps * 2;
                Triangle(middle, a, b);
                Triangle(a, a + 1, b + 1);
                Triangle(a, b + 1, b);
            }
        }

        private static void Add(Vector2 at, Color32 color)
        {
            if (Edge > 0f) color.a = (byte)(color.a * Fade(at, Edge));
            vertices.Add(new Vertex { position = new Vector3(at.x, at.y, Vertex.nearZ), tint = color });
        }

        /// <summary>Only triangles that run clockwise are drawn, and the inside of a tight bend can fold over.</summary>
        private static void Triangle(int a, int b, int c)
        {
            Vector3 u = vertices[b].position - vertices[a].position, v = vertices[c].position - vertices[a].position;
            bool clockwise = u.x * v.y - u.y * v.x > 0f;
            indices.Add((ushort)a);
            indices.Add((ushort)(clockwise ? b : c));
            indices.Add((ushort)(clockwise ? c : b));
        }
    }
}
