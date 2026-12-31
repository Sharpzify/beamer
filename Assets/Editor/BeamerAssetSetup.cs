using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Beamer.EditorTools
{
    /// <summary>Import rules for the city kit and palette, applied automatically on import.</summary>
    public sealed class BeamerImportRules : AssetPostprocessor
    {
        private void OnPreprocessModel()
        {
            if (!assetPath.Contains("/Resources/City/")) return;
            ModelImporter importer = (ModelImporter)assetImporter;
            importer.isReadable = true; // combined into chunks / dented at runtime
            importer.importAnimation = false;
            importer.animationType = ModelImporterAnimationType.None;
            importer.importCameras = false;
            importer.importLights = false;
            importer.meshCompression = ModelImporterMeshCompression.Off;
        }

        private void OnPreprocessTexture()
        {
            if (!assetPath.Contains("/Resources/Textures/")) return;
            TextureImporter importer = (TextureImporter)assetImporter;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.alphaIsTransparency = assetPath.Contains("soft");
            if (!assetPath.Contains("palette")) return;
            importer.filterMode = FilterMode.Point;
            importer.mipmapEnabled = false;
            importer.npotScale = TextureImporterNPOTScale.None;
        }
    }

    /// <summary>One-click creation of the materials and integrated-graphics settings the game needs.</summary>
    public static class BeamerAssetSetup
    {
        private const string MaterialFolder = "Assets/Resources/Materials";

        [MenuItem("Beamer/Set Up Materials and Graphics")]
        public static void Run()
        {
            Directory.CreateDirectory(MaterialFolder);
            AssetDatabase.Refresh();
            Texture2D palette = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/Textures/palette.png");
            Texture2D soft = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/Textures/soft.png");

            Material city = Get("Palette", "Universal Render Pipeline/Simple Lit");
            city.SetTexture("_BaseMap", palette);
            city.SetColor("_BaseColor", Color.white);
            city.SetFloat("_SpecularHighlights", 0f);
            city.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            city.enableInstancing = true;

            Lit("Paint", new Color(0.86f, 0.10f, 0.06f), 0.72f, 0.05f);
            Lit("Glass", new Color(0.05f, 0.09f, 0.12f), 0.92f, 0.1f);
            Lit("Trim", new Color(0.075f, 0.08f, 0.09f), 0.25f, 0f);
            Lit("Stripe", new Color(0.93f, 0.92f, 0.88f), 0.6f, 0f);
            Lit("Alloy", new Color(0.72f, 0.74f, 0.77f), 0.65f, 0.55f);
            Lit("Tire", new Color(0.055f, 0.055f, 0.06f), 0.1f, 0f);
            Emissive("HeadLamp", new Color(1f, 0.95f, 0.78f), new Color(1f, 0.9f, 0.65f) * 0.55f);
            Emissive("TailLamp", new Color(0.75f, 0.03f, 0.03f), new Color(0.55f, 0.01f, 0.01f));

            Unlit("SignalGreen", new Color(0.25f, 1f, 0.45f));
            Unlit("SignalYellow", new Color(1f, 0.82f, 0.2f));
            Unlit("SignalRed", new Color(1f, 0.22f, 0.18f));

            Transparent("Smoke", soft, false);
            Transparent("Glow", soft, true);
            Transparent("Beacon", null, true);
            Transparent("Skid", null, false);

            Material sky = Get("Sky", "Skybox/Procedural");
            sky.SetFloat("_SunDisk", 1f);
            sky.SetFloat("_SunSize", 0.035f);
            sky.SetFloat("_AtmosphereThickness", 0.72f);
            sky.SetColor("_SkyTint", new Color(0.42f, 0.52f, 0.62f));
            sky.SetColor("_GroundColor", new Color(0.62f, 0.72f, 0.80f));
            sky.SetFloat("_Exposure", 1.25f);

            ConfigurePipeline("Assets/Settings/PC_RPAsset.asset", 2048, 2, 85f, 2);
            ConfigurePipeline("Assets/Settings/Mobile_RPAsset.asset", 1024, 1, 45f, 1);
            foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath("Assets/Settings/PC_Renderer.asset"))
                if (asset is ScriptableRendererFeature feature && feature.name.Contains("AmbientOcclusion"))
                {
                    // SSAO costs several milliseconds on integrated GPUs and is barely visible on flat colours.
                    feature.SetActive(false);
                    EditorUtility.SetDirty(feature);
                }

            // Fog and sky live in the scene (not only in code) so player builds keep the fog shader variants.
            RenderSettings.skybox = sky;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.70f, 0.80f, 0.88f);
            RenderSettings.fogStartDistance = 140f;
            RenderSettings.fogEndDistance = 620f;
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
            AssetDatabase.SaveAssets();
            Debug.Log("Beamer materials and graphics settings are ready.");
        }

        private static void ConfigurePipeline(string path, int shadowResolution, int cascades, float distance, int msaa)
        {
            UniversalRenderPipelineAsset asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(path);
            if (asset == null) return;
            asset.supportsHDR = false;
            asset.msaaSampleCount = msaa;
            asset.shadowDistance = distance;
            asset.shadowCascadeCount = cascades;
            asset.supportsCameraDepthTexture = false;
            asset.supportsCameraOpaqueTexture = false;
            SerializedObject serialized = new SerializedObject(asset);
            Set(serialized, "m_MainLightShadowmapResolution", shadowResolution);
            Set(serialized, "m_SoftShadowsSupported", 0);
            Set(serialized, "m_AdditionalLightShadowsSupported", 0);
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);
        }

        private static void Set(SerializedObject target, string property, int value)
        {
            SerializedProperty p = target.FindProperty(property);
            if (p == null) return;
            if (p.propertyType == SerializedPropertyType.Boolean) p.boolValue = value != 0;
            else p.intValue = value;
        }

        private static Material Get(string name, string shaderName)
        {
            string path = MaterialFolder + "/" + name + ".mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader shader = Shader.Find(shaderName);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            else material.shader = shader;
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Material Lit(string name, Color color, float smoothness, float metallic)
        {
            Material m = Get(name, "Universal Render Pipeline/Lit");
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", metallic);
            return m;
        }

        private static void Unlit(string name, Color color) => Get(name, "Universal Render Pipeline/Unlit").SetColor("_BaseColor", color);

        private static void Emissive(string name, Color color, Color emission)
        {
            Material m = Lit(name, color, 0.6f, 0f);
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeIndirectEmission;
            m.SetColor("_EmissionColor", emission);
        }

        private static void Transparent(string name, Texture2D texture, bool additive)
        {
            Material m = Get(name, "Universal Render Pipeline/Particles/Unlit");
            if (texture != null) m.SetTexture("_BaseMap", texture);
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", additive ? 2f : 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            m.SetFloat("_ZWrite", 0f);
            m.SetFloat("_Cull", (float)CullMode.Off);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = (int)RenderQueue.Transparent;
        }
    }
}
