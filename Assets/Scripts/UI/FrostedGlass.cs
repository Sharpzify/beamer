using System.Collections.Generic;
using Beamer.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;

namespace Beamer.UI
{
    /// <summary>
    /// Frosted glass for the interface: keeps a tiny blurred copy of the picture and draws panels that show it.
    /// The copy is only made while something on screen uses it.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // reset by hand at start-up
    public sealed class FrostedGlass : MonoBehaviour
    {
        private const int Width = 240, Height = 136;
        private static FrostedGlass instance;
        private static readonly List<VisualElement> panels = new List<VisualElement>();

        private Material blur, flow;
        private RenderTexture frosted, water, cover;
        private RTHandle target;
        private Grab grab;
        private float clock;

        /// <summary>A menu with glass is open.</summary>
        public static bool MenuOpen { get; set; }
        /// <summary>The map with its flowing water is open.</summary>
        public static bool WaterOpen { get; set; }
        /// <summary>A small glass element is showing while driving.</summary>
        public static bool HudShown { get; set; }

        private static bool Menus => instance != null && instance.blur != null && GameSettings.Glass.Value >= 1;
        private static bool Hud => Menus && GameSettings.Glass.Value == 2;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            instance = null;
            panels.Clear();
            Mask = null;
            MenuOpen = WaterOpen = HudShown = false;
        }

        private void Awake()
        {
            Shader shader = Resources.Load<Shader>("Shaders/BeamerBlur"), running = Resources.Load<Shader>("Shaders/BeamerFlow");
            if (shader == null || running == null || !shader.isSupported || !running.isSupported) return; // plain panels are drawn instead
            blur = new Material(shader);
            flow = new Material(running);
            frosted = new RenderTexture(Width, Height, 0, RenderTextureFormat.ARGB32) { name = "Frosted", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            frosted.Create();
            water = new RenderTexture(640, 360, 0, RenderTextureFormat.ARGB32) { name = "Flowing Glass", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            water.Create();
            cover = new RenderTexture(600, 434, 0, RenderTextureFormat.ARGB32) { name = "Map Cover", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            cover.Create();
            target = RTHandles.Alloc(frosted);
            grab = new Grab(blur, target);
            instance = this;
            RenderPipelineManager.beginCameraRendering += AddPass;
            GameSettings.Changed += Repaint;
        }

        private void OnDestroy()
        {
            RenderPipelineManager.beginCameraRendering -= AddPass;
            GameSettings.Changed -= Repaint;
            if (instance == this) instance = null;
            target?.Release();
            if (frosted != null) Destroy(frosted);
            if (water != null) Destroy(water);
            if (cover != null) Destroy(cover);
            if (blur != null) Destroy(blur);
            if (flow != null) Destroy(flow);
        }

        private void AddPass(ScriptableRenderContext context, UnityEngine.Camera camera)
        {
            if (camera.cameraType != CameraType.Game || camera != UnityEngine.Camera.main) return;
            bool wanted = MenuOpen && Menus || HudShown && Hud && Time.frameCount % 2 == 0; // every other frame is enough for something this blurry
            if (wanted) camera.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(grab);
        }

        private void Update()
        {
            if (!WaterOpen || !Menus) return;
            clock = (clock + Mathf.Min(Time.unscaledDeltaTime, 0.05f)) % 2000f;
            flow.SetFloat("_Clock", GameSettings.Water.Value == 0 ? 3f : clock); // plain water stands still here as well
            Graphics.Blit(frosted, water, flow, 0);
            if (Mask == null) return;
            flow.SetTexture("_Mask", Mask);
            Graphics.Blit(water, cover, flow, 1);
        }

        /// <summary>The fog of the map: its colour, and how much of the land it hides.</summary>
        public static Texture Mask { get; set; }
        /// <summary>The same fog with water moving in it, or the plain one while glass is switched off.</summary>
        public static Texture Cover => Menus ? instance.cover : Mask;

        public static void Repaint() { foreach (VisualElement panel in panels) panel.MarkDirtyRepaint(); }

        // ---- panels ----

        /// <summary>Turns an element into a sheet of glass with round corners.</summary>
        public static void Attach(VisualElement element, float radius, bool flowing = false)
        {
            element.style.backgroundColor = Color.clear;
            element.generateVisualContent += context => Panel(context, element, radius, flowing);
            element.RegisterCallback<GeometryChangedEvent>(_ => element.MarkDirtyRepaint());
            panels.Add(element);
        }

        private static void Panel(MeshGenerationContext context, VisualElement element, float radius, bool flowing)
        {
            Rect r = new Rect(0f, 0f, element.layout.width, element.layout.height);
            if (float.IsNaN(r.width) || r.width < 2f) return;
            bool glass = Menus;
            Texture picture = !glass ? null : flowing ? instance.water : instance.frosted;
            Color top = glass ? flowing ? new Color(0.62f, 0.7f, 0.78f) : new Color(0.44f, 0.5f, 0.58f) : new Color(0.08f, 0.106f, 0.15f);
            Color bottom = glass ? flowing ? new Color(0.4f, 0.48f, 0.57f) : new Color(0.3f, 0.35f, 0.43f) : new Color(0.08f, 0.106f, 0.15f);
            Rounded(context, element, r, radius, picture, top, bottom, 0.8f);
        }

        private static readonly List<Vector2> outline = new List<Vector2>();

        /// <summary>
        /// A pane of coloured glass in any shape whose outline can be seen from <paramref name="centre"/>. The corners are rounded and the
        /// edge has no rim. Corners go clockwise on the screen.
        /// </summary>
        public static void Shape(MeshGenerationContext context, VisualElement element, Vector2 centre, Vector2[] corners, float round, Color light, Color deep)
        {
            outline.Clear();
            for (int i = 0; i < corners.Length; i++)
            {
                Vector2 at = corners[i], before = corners[(i + corners.Length - 1) % corners.Length] - at, after = corners[(i + 1) % corners.Length] - at;
                Vector2 from = at + before.normalized * Mathf.Min(round, before.magnitude * 0.45f), to = at + after.normalized * Mathf.Min(round, after.magnitude * 0.45f);
                for (int s = 0; s <= 6; s++) { float t = s / 6f; outline.Add(Vector2.Lerp(Vector2.Lerp(from, at, t), Vector2.Lerp(at, to, t), t)); }
            }
            Color shade = new Color(0.02f, 0.03f, 0.06f, 0.3f);
            Fan(context, element, centre, new Vector2(0f, 1.5f), 5f, null, shade, shade);
            bool glass = Hud;
            if (glass) Fan(context, element, centre, Vector2.zero, 1.3f, instance.frosted, Color.Lerp(light, Color.white, 0.25f), Color.Lerp(deep, Color.white, 0.25f));
            light.a = glass ? 0.68f : 0.94f; // the film of colour on the glass
            deep.a = glass ? 0.82f : 0.94f;
            Fan(context, element, centre, Vector2.zero, 1.3f, null, light, deep);
        }

        private static void Fan(MeshGenerationContext context, VisualElement element, Vector2 centre, Vector2 shift, float soft, Texture picture, Color top, Color bottom)
        {
            Vector2 screen = element.panel.visualTree.layout.size;
            int n = outline.Count;
            float low = float.MaxValue, high = float.MinValue;
            foreach (Vector2 p in outline) { low = Mathf.Min(low, p.y); high = Mathf.Max(high, p.y); }
            MeshWriteData mesh = context.Allocate(1 + n * 2, n * 9, picture);
            void Put(Vector2 p, float alpha)
            {
                Vector2 on = element.LocalToWorld(p);
                Color tint = Color.Lerp(top, bottom, Mathf.InverseLerp(low, high, p.y));
                tint.a *= alpha;
                p += shift;
                mesh.SetNextVertex(new Vertex { position = new Vector3(p.x, p.y, Vertex.nearZ), tint = tint, uv = new Vector2(on.x / screen.x, 1f - on.y / screen.y) });
            }
            Put(centre, 1f);
            foreach (Vector2 p in outline) Put(p, 1f);
            for (int i = 0; i < n; i++)
            {
                Vector2 along = outline[(i + 1) % n] - outline[(i + n - 1) % n];
                Put(outline[i] + new Vector2(along.y, -along.x).normalized * soft, 0f);
            }
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n, a = 1 + i, b = 1 + j, c = a + n, d = b + n;
                mesh.SetNextIndex(0); mesh.SetNextIndex((ushort)a); mesh.SetNextIndex((ushort)b);
                mesh.SetNextIndex((ushort)a); mesh.SetNextIndex((ushort)c); mesh.SetNextIndex((ushort)d);
                mesh.SetNextIndex((ushort)a); mesh.SetNextIndex((ushort)d); mesh.SetNextIndex((ushort)b);
            }
        }

        private const int Corner = 12;

        private static void Rounded(MeshGenerationContext context, VisualElement element, Rect r, float radius, Texture picture, Color top, Color bottom, float soft)
        {
            Vector2 screen = element.panel.visualTree.layout.size;
            const int rim = (Corner + 1) * 4;
            MeshWriteData mesh = context.Allocate(1 + rim * 2, rim * 9, picture);
            void Put(Vector2 p, float alpha)
            {
                Vector2 on = element.LocalToWorld(p);
                Color tint = Color.Lerp(top, bottom, Mathf.Clamp01((p.y - r.y) / r.height));
                tint.a *= alpha;
                mesh.SetNextVertex(new Vertex { position = new Vector3(p.x, p.y, Vertex.nearZ), tint = tint, uv = new Vector2(on.x / screen.x, 1f - on.y / screen.y) });
            }
            Put(r.center, 1f);
            for (int ring = 0; ring < 2; ring++)
                for (int c = 0; c < 4; c++)
                    for (int i = 0; i <= Corner; i++)
                    {
                        float a = (c + i / (float)Corner) * Mathf.PI * 0.5f, size = ring == 0 ? radius - soft : radius;
                        Vector2 middle = new Vector2(c == 1 || c == 2 ? r.xMin + radius : r.xMax - radius, c < 2 ? r.yMax - radius : r.yMin + radius);
                        Put(middle + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * size, ring == 0 ? 1f : 0f);
                    }
            for (int i = 0; i < rim; i++)
            {
                int j = (i + 1) % rim, a = 1 + i, b = 1 + j, c = a + rim, d = b + rim;
                mesh.SetNextIndex(0); mesh.SetNextIndex((ushort)a); mesh.SetNextIndex((ushort)b);
                mesh.SetNextIndex((ushort)a); mesh.SetNextIndex((ushort)c); mesh.SetNextIndex((ushort)d);
                mesh.SetNextIndex((ushort)a); mesh.SetNextIndex((ushort)d); mesh.SetNextIndex((ushort)b);
            }
        }

        // ---- the blurred copy ----

        private sealed class Grab : ScriptableRenderPass
        {
            private readonly Material material;
            private readonly RTHandle output;

            public Grab(Material blurring, RTHandle into)
            {
                material = blurring;
                output = into;
                renderPassEvent = RenderPassEvent.AfterRenderingTransparents;
                requiresIntermediateTexture = true;
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                UniversalResourceData resources = frame.Get<UniversalResourceData>();
                if (resources.isActiveTargetBackBuffer) return;
                TextureHandle last = resources.activeColorTexture;
                TextureDesc size = graph.GetTextureDesc(last);
                size.msaaSamples = MSAASamples.None;
                size.bindTextureMS = false;
                size.clearBuffer = false;
                size.filterMode = FilterMode.Bilinear;
                size.wrapMode = TextureWrapMode.Clamp;
                for (int step = 0; step < 4; step++)
                {
                    size.width = Mathf.Max(1, step < 3 ? Width * 2 >> step : Width / 2);
                    size.height = Mathf.Max(1, step < 3 ? Height * 2 >> step : Height / 2);
                    size.name = "Glass " + step;
                    TextureHandle next = graph.CreateTexture(size);
                    graph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(last, next, material, step < 3 ? 0 : 1), "Frosted Glass");
                    last = next;
                }
                graph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(last, graph.ImportTexture(output), material, 2), "Frosted Glass");
            }
        }
    }
}
