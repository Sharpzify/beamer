using UnityEngine;

namespace Beamer.Effects
{
    /// <summary>
    /// The marks the tyres leave behind: one mesh of short pieces that share their edges, so a mark can change colour
    /// along the way without a seam. The oldest pieces make room for new ones.
    /// </summary>
    public sealed class TyreMarks : MonoBehaviour
    {
        private const int Pieces = 1400;
        private const float HalfWidth = 0.115f, PieceLength = 0.4f, Seconds = 10f;

        private struct Wheel { public bool Down, Edge; public int Piece; public Vector3 From, Left, Right; public Color Color; }

        private readonly Vector3[] vertices = new Vector3[Pieces * 4];
        private readonly Color[] colors = new Color[Pieces * 4];
        private readonly float[] born = new float[Pieces];
        private readonly Wheel[] wheels = new Wheel[4];
        private Mesh mesh;
        private int next;
        private float tidy;
        private bool changed;

        public static TyreMarks Create(Material material)
        {
            GameObject go = new GameObject("Tyre Marks");
            TyreMarks marks = go.AddComponent<TyreMarks>();
            int[] triangles = new int[Pieces * 6];
            for (int i = 0; i < Pieces; i++)
            {
                int v = i * 4, t = i * 6;
                triangles[t] = v; triangles[t + 1] = v + 1; triangles[t + 2] = v + 2;
                triangles[t + 3] = v; triangles[t + 4] = v + 2; triangles[t + 5] = v + 3;
            }
            marks.mesh = new Mesh { name = "Tyre Marks" };
            marks.mesh.MarkDynamic();
            marks.mesh.vertices = marks.vertices;
            marks.mesh.colors = marks.colors;
            marks.mesh.uv = new Vector2[Pieces * 4];
            marks.mesh.triangles = triangles;
            marks.mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 10000f);
            go.AddComponent<MeshFilter>().sharedMesh = marks.mesh;
            MeshRenderer view = go.AddComponent<MeshRenderer>();
            view.sharedMaterial = material;
            view.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            view.receiveShadows = false;
            return marks;
        }

        public bool Marking(int wheel) => wheels[wheel].Down;

        public void Lift(int wheel) => wheels[wheel].Down = false;

        public void Press(int index, Vector3 at, Vector3 normal, Color color)
        {
            color = color.linear; // colours in a mesh are used as they are
            ref Wheel wheel = ref wheels[index];
            if (wheel.Down && (at - wheel.From).sqrMagnitude > 36f) wheel.Down = false;
            if (!wheel.Down)
            {
                wheel = new Wheel { Down = true, From = at, Color = color, Piece = -1 };
                return;
            }
            Vector3 way = at - wheel.From;
            if (way.sqrMagnitude < 0.0025f) return;
            Vector3 side = Vector3.Cross(normal, way).normalized * HalfWidth;
            if (!wheel.Edge)
            {
                wheel.Left = wheel.From - side;
                wheel.Right = wheel.From + side;
                wheel.Edge = true;
            }
            if (wheel.Piece < 0)
            {
                wheel.Piece = next;
                next = (next + 1) % Pieces;
            }
            // The newest piece reaches to the tyre and is stretched until it is long enough.
            int v = wheel.Piece * 4;
            vertices[v] = wheel.Left;
            vertices[v + 1] = at - side;
            vertices[v + 2] = at + side;
            vertices[v + 3] = wheel.Right;
            colors[v] = colors[v + 3] = wheel.Color;
            colors[v + 1] = colors[v + 2] = color;
            born[wheel.Piece] = Time.time;
            changed = true;
            if (way.sqrMagnitude < PieceLength * PieceLength) return;
            wheel.From = at;
            wheel.Left = at - side;
            wheel.Right = at + side;
            wheel.Color = color;
            wheel.Piece = -1;
        }

        private void LateUpdate()
        {
            tidy += Time.deltaTime;
            if (tidy > 0.1f)
            {
                tidy = 0f;
                for (int i = 0; i < Pieces; i++)
                {
                    if (born[i] <= 0f || Time.time - born[i] < Seconds) continue;
                    born[i] = 0f;
                    for (int k = 0; k < 4; k++) vertices[i * 4 + k] = Vector3.zero;
                    changed = true;
                }
            }
            if (!changed) return;
            changed = false;
            mesh.SetVertices(vertices, 0, vertices.Length, UnityEngine.Rendering.MeshUpdateFlags.DontRecalculateBounds);
            mesh.SetColors(colors);
        }

        private void OnDestroy() => Destroy(mesh);
    }
}
