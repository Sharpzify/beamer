using UnityEngine;

namespace Beamer.Physics.SoftBody
{
    [RequireComponent(typeof(SoftBodySolver))]
    public sealed class SoftBodyTestBox : MonoBehaviour
    {
        private static readonly Vector3[] Nodes =
        {
            new Vector3(-0.8f,-0.8f,-0.8f), new Vector3(0.8f,-0.8f,-0.8f),
            new Vector3(-0.8f,0.8f,-0.8f), new Vector3(0.8f,0.8f,-0.8f),
            new Vector3(-0.8f,-0.8f,0.8f), new Vector3(0.8f,-0.8f,0.8f),
            new Vector3(-0.8f,0.8f,0.8f), new Vector3(0.8f,0.8f,0.8f)
        };
        private static readonly int[] Pairs =
        {
            0,1, 0,2, 0,4, 1,3, 1,5, 2,3, 2,6, 3,7,
            4,5, 4,6, 5,7, 6,7,
            0,3, 1,2, 4,7, 5,6, 0,5, 1,4, 2,7, 3,6,
            0,6, 1,7, 2,4, 3,5
        };
        private SoftBodySolver solver;
        // Corners of each side, clockwise from outside.
        private static readonly int[] Sides = { 0,2,3,1, 5,7,6,4, 4,6,2,0, 1,3,7,5, 2,6,7,3, 4,0,1,5 };
        private Mesh mesh;
        private const int VertexCount = 48;
        private readonly Vector3[] corners = new Vector3[VertexCount];

        private void Awake()
        {
            solver = GetComponent<SoftBodySolver>();
            CreateVisuals();
        }

        private void LateUpdate()
        {
            if (solver == null || solver.NodeCount != Nodes.Length) return;
            // Each side is an orange panel with a smaller dark one on top, so the crate reads as solid and still squashes.
            for (int side = 0; side < 6; side++)
            {
                Vector3 middle = Vector3.zero;
                for (int i = 0; i < 4; i++) middle += solver.GetNodePosition(Sides[side * 4 + i]) * 0.25f;
                Vector3 a = solver.GetNodePosition(Sides[side * 4]), b = solver.GetNodePosition(Sides[side * 4 + 1]), c = solver.GetNodePosition(Sides[side * 4 + 2]);
                Vector3 lift = Vector3.Cross(b - a, c - a).normalized * 0.015f;
                for (int i = 0; i < 4; i++)
                {
                    Vector3 corner = solver.GetNodePosition(Sides[side * 4 + i]);
                    corners[side * 8 + i] = transform.InverseTransformPoint(corner);
                    corners[side * 8 + 4 + i] = transform.InverseTransformPoint(Vector3.Lerp(corner, middle, 0.24f) + lift);
                }
            }
            mesh.vertices = corners;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
        }

        private void CreateVisuals()
        {
            Vector2[] uv = new Vector2[VertexCount];
            int[] triangles = new int[72];
            for (int quad = 0; quad < 12; quad++)
            {
                int v = quad * 4, t = quad * 6;
                Beamer.World.Swatch colour = quad % 2 == 0 ? Beamer.World.Swatch.Orange : Beamer.World.Swatch.TrimDark;
                for (int i = 0; i < 4; i++) uv[v + i] = new Vector2(((int)colour + 0.5f) / 32f, 0.0625f);
                triangles[t] = v; triangles[t + 1] = v + 1; triangles[t + 2] = v + 2;
                triangles[t + 3] = v; triangles[t + 4] = v + 2; triangles[t + 5] = v + 3;
            }
            mesh = new Mesh { name = "Soft Body Crate", vertices = corners, uv = uv, triangles = triangles };
            mesh.MarkDynamic();
            gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            gameObject.AddComponent<MeshRenderer>().sharedMaterial = Beamer.World.CityKit.Palette;
        }

        private void OnDestroy()
        {
            if (mesh != null) Destroy(mesh);
        }

        public static Vector3[] CreateNodes() => (Vector3[])Nodes.Clone();
        public static int[] CreatePairs() => (int[])Pairs.Clone();
    }
}
