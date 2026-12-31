using Beamer.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Beamer.Performance
{
    /// <summary>
    /// Applies the graphics and volume settings. Also lowers the 3D resolution when the frame rate drops,
    /// and raises it again when there is room. The HUD always stays sharp.
    /// </summary>
    public sealed class AdaptiveQuality : MonoBehaviour
    {
        private const float MinimumScale = 0.5f;
        private UniversalRenderPipelineAsset pipeline;
        private Light sun;
        private float originalScale, originalShadows;
        private int originalMapSize, originalSlices;
        private Vector2 originalSplit;
        private int originalMsaa, originalVSync, originalFrameRate;
        private float slowTime;
        private float fastTime;
        private float warmup = 4f;

        private void OnEnable()
        {
            pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (pipeline == null) return;
            originalScale = pipeline.renderScale;
            originalShadows = pipeline.shadowDistance;
            originalMapSize = pipeline.mainLightShadowmapResolution;
            originalSlices = pipeline.shadowCascadeCount;
            originalSplit = pipeline.cascade3Split;
            originalMsaa = pipeline.msaaSampleCount;
            originalVSync = QualitySettings.vSyncCount;
            originalFrameRate = Application.targetFrameRate;
            foreach (Light light in FindObjectsByType<Light>())
                if (light.type == LightType.Directional) sun = light;
            GameSettings.Changed += Apply;
            Apply();
        }

        private void OnDisable()
        {
            // These are project assets shared with the editor, so put back what was changed.
            GameSettings.Changed -= Apply;
            if (pipeline == null) return;
            pipeline.renderScale = originalScale;
            pipeline.shadowDistance = originalShadows;
            pipeline.mainLightShadowmapResolution = originalMapSize;
            pipeline.shadowCascadeCount = originalSlices;
            pipeline.cascade3Split = originalSplit;
            pipeline.msaaSampleCount = originalMsaa;
            QualitySettings.vSyncCount = originalVSync;
            Application.targetFrameRate = originalFrameRate;
            AudioListener.volume = 1f;
        }

        private void Apply()
        {
            // Assigning the same value again would still rebuild render textures, so only touch what differs.
            if (!Mathf.Approximately(pipeline.renderScale, GameSettings.RenderScale)) pipeline.renderScale = GameSettings.RenderScale;
            if (!Mathf.Approximately(pipeline.shadowDistance, GameSettings.ShadowDistance)) pipeline.shadowDistance = GameSettings.ShadowDistance;
            if (pipeline.mainLightShadowmapResolution != GameSettings.ShadowMapSize) pipeline.mainLightShadowmapResolution = GameSettings.ShadowMapSize;
            if (pipeline.shadowCascadeCount != GameSettings.ShadowSlices) pipeline.shadowCascadeCount = GameSettings.ShadowSlices;
            pipeline.cascade3Split = new Vector2(0.14f, 0.4f);
            if (pipeline.msaaSampleCount != GameSettings.Msaa) pipeline.msaaSampleCount = GameSettings.Msaa;
            if (sun != null) sun.shadows = GameSettings.Shadows.Value == 0 ? LightShadows.None : LightShadows.Hard;

            int limit = GameSettings.FrameLimit.Value;
            QualitySettings.vSyncCount = limit == 2 ? 1 : 0;
            Application.targetFrameRate = limit == 0 ? 30 : limit == 1 ? 60 : -1;
            AudioListener.volume = GameSettings.MasterVolume.Value / 10f;

            UnityEngine.Camera view = UnityEngine.Camera.main;
            if (view != null)
            {
                UniversalAdditionalCameraData extra = view.GetUniversalAdditionalCameraData();
                if (extra != null) extra.renderPostProcessing = GameSettings.ScreenEffects.Value == 1;
                float[] cull = view.layerCullDistances;
                cull[Beamer.World.CityBuilder.PropLayer] = GameSettings.PropDistance;
                view.layerCullDistances = cull;
            }
            Beamer.World.SmashProp.ApplySettings();
            slowTime = fastTime = 0f;
            warmup = 2f;
        }

        private void Update()
        {
            if (pipeline == null || Time.timeScale <= 0f || !Application.isFocused) return;
            // A 30 fps limit is not a slow computer.
            if (GameSettings.AutoResolution.Value == 0 || GameSettings.FrameLimit.Value == 0) return;
            warmup -= Time.unscaledDeltaTime;
            if (warmup > 0f) return;
            float fps = PerformanceOverlay.Fps;
            slowTime = fps < 50f ? slowTime + Time.unscaledDeltaTime : 0f;
            fastTime = fps > 57f ? fastTime + Time.unscaledDeltaTime : 0f;
            if (slowTime > 1.5f)
            {
                slowTime = 0f;
                pipeline.renderScale = Mathf.Max(Mathf.Min(MinimumScale, GameSettings.RenderScale), pipeline.renderScale - 0.1f);
                pipeline.shadowDistance = Mathf.Max(Mathf.Min(35f, GameSettings.ShadowDistance), pipeline.shadowDistance - 15f);
            }
            else if (fastTime > 12f && (pipeline.renderScale < GameSettings.RenderScale - 0.01f || pipeline.shadowDistance < GameSettings.ShadowDistance - 0.5f))
            {
                fastTime = 0f;
                pipeline.renderScale = Mathf.Min(GameSettings.RenderScale, pipeline.renderScale + 0.1f);
                pipeline.shadowDistance = Mathf.Min(GameSettings.ShadowDistance, pipeline.shadowDistance + 15f);
            }
        }
    }
}
