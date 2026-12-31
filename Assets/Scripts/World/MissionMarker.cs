using UnityEngine;

namespace Beamer.World
{
    /// <summary>A low glowing ring on the road with something floating and turning above it: a pizza, a flag, a hammer...</summary>
    public sealed class MissionMarker : MonoBehaviour
    {
        private Transform icon, pulse;
        private float height, size, radius;

        /// <param name="beam">Height of the thin light beam that makes it visible from far away; 0 for none.</param>
        public static GameObject Create(Transform parent, string label, string mesh, Vector3 position, float radius, float iconHeight, float iconSize, float beam, Color color)
        {
            GameObject go = new GameObject(label + " Marker");
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            MissionMarker marker = go.AddComponent<MissionMarker>();
            marker.height = iconHeight;
            marker.size = iconSize;
            marker.radius = radius;
            // A soft wall of light standing on a bright rim.
            Glow(go.transform, "Wall", Band(radius, radius, 0.05f, 1.5f, Alpha(color, 0.4f), Alpha(color, 0f)));
            Glow(go.transform, "Rim", Band(radius - 0.3f, radius, 0.06f, 0.06f, Alpha(color, 0.9f), Alpha(color, 0.9f)));
            marker.pulse = Glow(go.transform, "Pulse", Band(0.82f, 1f, 0.05f, 0.05f, Alpha(color, 0f), Alpha(color, 0.7f)));
            if (beam > 0f) Glow(go.transform, "Beam", Band(0.3f, 0.3f, iconHeight + 1.4f, beam, Alpha(color, 0.5f), Alpha(color, 0f)));
            if (beam > 50f)
            {
                // Something worth a detour: a wide, soft column that shows over the roofs, and a second ring.
                Glow(go.transform, "Column", Band(radius * 0.42f, radius * 0.5f, 0.1f, beam * 0.8f, Alpha(color, 0.3f), Alpha(color, 0f)));
                Glow(go.transform, "Outer Rim", Band(radius + 0.5f, radius + 0.7f, 0.06f, 0.06f, Alpha(color, 0.7f), Alpha(color, 0.7f)));
            }
            marker.icon = CityKit.Spawn(mesh, 0, position, Quaternion.identity, go.transform).transform;
            marker.icon.localPosition = Vector3.up * iconHeight;
            marker.Update();
            return go;
        }

        private static Color Alpha(Color c, float a) => new Color(c.r, c.g, c.b, a);

        private static Transform Glow(Transform parent, string name, Mesh mesh)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer view = go.AddComponent<MeshRenderer>();
            view.sharedMaterial = CityKit.LoadMaterial("Beacon");
            view.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        /// <summary>A round band between two circles.</summary>
        private static Mesh Band(float r0, float r1, float y0, float y1, Color c0, Color c1)
        {
            const int sides = 32;
            Vector3[] vertices = new Vector3[(sides + 1) * 2];
            Color[] colors = new Color[vertices.Length];
            int[] triangles = new int[sides * 6];
            for (int i = 0; i <= sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides, x = Mathf.Cos(a), z = Mathf.Sin(a);
                vertices[i * 2] = new Vector3(x * r0, y0, z * r0);
                vertices[i * 2 + 1] = new Vector3(x * r1, y1, z * r1);
                colors[i * 2] = c0;
                colors[i * 2 + 1] = c1;
                if (i == sides) break;
                int t = i * 6, v = i * 2;
                triangles[t] = v; triangles[t + 1] = v + 1; triangles[t + 2] = v + 2;
                triangles[t + 3] = v + 2; triangles[t + 4] = v + 1; triangles[t + 5] = v + 3;
            }
            Mesh mesh = new Mesh { name = "Glow Band", vertices = vertices, colors = colors, uv = new Vector2[vertices.Length], triangles = triangles };
            mesh.RecalculateBounds();
            return mesh;
        }

        private void Update()
        {
            float t = Time.time;
            icon.localPosition = Vector3.up * (height + Mathf.Sin(t * 2.1f) * 0.22f);
            // Tipped towards the viewer a little, so flat things like a pizza show their top.
            icon.localRotation = Quaternion.Euler(0f, t * 70f, 0f) * Quaternion.Euler(24f, 0f, 0f);
            icon.localScale = Vector3.one * (size * (1f + Mathf.Sin(t * 4.2f) * 0.04f));
            float wave = Mathf.Repeat(t * 0.7f, 1f);
            pulse.localScale = new Vector3(radius * (0.15f + wave * 0.85f), 1f, radius * (0.15f + wave * 0.85f));
        }
    }
}
