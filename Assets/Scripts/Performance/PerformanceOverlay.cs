using System.Text;
using Beamer.Core;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Beamer.Performance
{
    /// <summary>FPS, frame time and visible triangles. F3 shows or hides it.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // statics are reset by hand at start-up
    public sealed class PerformanceOverlay : MonoBehaviour
    {
        [SerializeField] private Text output;
        private readonly StringBuilder text = new StringBuilder(96);
        private ProfilerRecorder triangles;
        private float elapsed;
        private int frames;

        public static float Fps { get; private set; }

        private void Awake()
        {
            if (output == null) output = GetComponent<Text>();
        }

        // The renderer already counts triangles, so there is no need to search the scene for them.
        private void OnEnable() => triangles = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
        private void OnDisable() => triangles.Dispose();

        private void Update()
        {
            if (Keyboard.current != null && Keyboard.current.f3Key.wasPressedThisFrame)
                GameSettings.Set(GameSettings.FpsCounter, 1 - GameSettings.FpsCounter.Value);
            output.enabled = GameSettings.FpsCounter.Value == 1;
            frames++;
            elapsed += Time.unscaledDeltaTime;
            if (elapsed < 0.5f) return;
            Fps = frames / elapsed;
            frames = 0;
            elapsed = 0f;
            if (!output.enabled) return;
            text.Clear();
            text.Append("FPS: ").Append(Mathf.RoundToInt(Fps)).Append("  Frame: ").Append((1000f / Mathf.Max(1f, Fps)).ToString("F1"));
            text.Append(" ms\nVisible triangles: ").Append(triangles.Valid ? triangles.LastValue : 0L);
            output.text = text.ToString();
        }
    }
}
