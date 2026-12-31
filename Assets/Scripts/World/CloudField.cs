using System.Collections.Generic;
using UnityEngine;

namespace Beamer.World
{
    /// <summary>One mesh with all cloud blocks. The shader decides which of them are there, so the weather can change without rebuilding it.</summary>
    public static class CloudField
    {
        private const int Cells = 44;
        private const float Cell = 36f;

        public static GameObject Create(Transform parent)
        {
            Shader shader = Resources.Load<Shader>("Shaders/BeamerCloud");
            if (shader == null || !shader.isSupported) return null;
            List<Vector3> corners = new List<Vector3>(), normals = new List<Vector3>();
            List<Vector4> blocks = new List<Vector4>();
            List<int> triangles = new List<int>();
            for (int x = 0; x < Cells; x++)
                for (int z = 0; z < Cells; z++)
                {
                    float needed = 1f - Puff(x, z);
                    if (needed > 0.93f) continue; // never cloudy enough
                    int luck = (x * 73856093 ^ z * 19349663) & 1023;
                    Vector4 block = new Vector4((x + 0.5f) * Cell, (z + 0.5f) * Cell, needed, luck % 3 * 3f);
                    Box(corners, normals, blocks, triangles, block, Cell * 0.5f + 0.4f, 13f);
                    // The thick middle of a cloud gets a second, smaller block on its belly or its back.
                    if (needed < 0.5f && luck % 2 == 0)
                        Box(corners, normals, blocks, triangles, new Vector4(block.x, block.y, needed + 0.16f, block.w + (luck % 4 == 0 ? -7f : 12f)), Cell * 0.36f, 9f);
                }
            Mesh mesh = new Mesh { name = "Clouds", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(corners);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, blocks);
            mesh.SetTriangles(triangles, 0);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 100000f); // the shader moves everything around
            GameObject go = new GameObject("Clouds");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer view = go.AddComponent<MeshRenderer>();
            view.sharedMaterial = new Material(shader) { name = "Clouds" };
            view.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            view.receiveShadows = false;
            view.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            return go;
        }

        /// <summary>Soft hills of cloud that repeat at the edge of the field.</summary>
        private static float Puff(int x, int z)
        {
            float a = Smooth(x, z, 11, 1), b = Smooth(x, z, 22, 2), c = Smooth(x, z, 44, 3);
            return Mathf.Clamp01((a * 0.55f + b * 0.3f + c * 0.15f - 0.22f) * 1.75f);
        }

        private static float Smooth(int x, int z, int waves, int seed)
        {
            float u = x / (float)Cells * waves, v = z / (float)Cells * waves;
            int i = (int)u, j = (int)v;
            float s = u - i, t = v - j;
            s = s * s * (3f - 2f * s);
            t = t * t * (3f - 2f * t);
            float At(int p, int q)
            {
                int n = (p % waves * 374761393 + q % waves * 668265263 + seed * 982451653);
                n = (n ^ (n >> 13)) * 1274126177;
                return ((n ^ (n >> 16)) & 1023) / 1023f;
            }
            return Mathf.Lerp(Mathf.Lerp(At(i, j), At(i + 1, j), s), Mathf.Lerp(At(i, j + 1), At(i + 1, j + 1), s), t);
        }

        private static void Box(List<Vector3> corners, List<Vector3> normals, List<Vector4> blocks, List<int> triangles, Vector4 block, float half, float tall)
        {
            // Nobody ever sees the top.
            foreach (Vector3 n in new[] { Vector3.down, Vector3.right, Vector3.left, Vector3.forward, Vector3.back })
            {
                Vector3 a = n == Vector3.down ? Vector3.right : Vector3.Cross(Vector3.up, n), b = Vector3.Cross(n, a);
                int first = corners.Count;
                for (int i = 0; i < 4; i++)
                {
                    Vector3 p = n + a * (i == 0 || i == 1 ? -1f : 1f) + b * (i == 0 || i == 3 ? -1f : 1f);
                    corners.Add(new Vector3(p.x * half, p.y * tall, p.z * half));
                    normals.Add(n);
                    blocks.Add(block);
                }
                // Clockwise seen from outside.
                Vector3 turn = Vector3.Cross(corners[first + 1] - corners[first], corners[first + 2] - corners[first]);
                bool right = Vector3.Dot(turn, n) > 0f;
                triangles.Add(first); triangles.Add(first + (right ? 1 : 2)); triangles.Add(first + (right ? 2 : 1));
                triangles.Add(first); triangles.Add(first + (right ? 2 : 3)); triangles.Add(first + (right ? 3 : 2));
            }
        }
    }
}
