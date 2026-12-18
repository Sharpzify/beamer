using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace Beamer.Performance
{
    public sealed class PerformanceOverlay : MonoBehaviour
    {
        [SerializeField] private Text output;
        private readonly StringBuilder text = new StringBuilder(96);
        private float elapsed;
        private int frames;
        private void Update()
        {
            frames++;
            elapsed += Time.unscaledDeltaTime;
            if (elapsed < 0.5f) return;
            float fps = frames / elapsed;
            frames = 0;
            elapsed = 0f;
            Camera camera = UnityEngine.Camera.main;
            int triangles = 0;
            if (camera != null)
            {
                Plane[] planes = GeometryUtility.CalculateFrustumPlanes(camera);
                Renderer[] renderers = FindObjectsByType<Renderer>(FindObjectsSortMode.None);
                for (int i = 0; i < renderers.Length; i++)
                {
                    Renderer r = renderers[i];
                    if (!r.enabled || !GeometryUtility.TestPlanesAABB(planes, r.bounds)) continue;
                    MeshFilter filter = r.GetComponent<MeshFilter>();
                    if (filter != null && filter.sharedMesh != null) triangles += filter.sharedMesh.triangles.Length / 3;
                }
            }
            text.Clear();
            text.Append("FPS: ").Append(fps.ToString("F0"));
            text.Append("  Frame: ").Append((1000f / Mathf.Max(1f, fps)).ToString("F1")).Append(" ms\nVisible triangles: ").Append(triangles);
            if (output != null) output.text = text.ToString();
        }
    }
}
