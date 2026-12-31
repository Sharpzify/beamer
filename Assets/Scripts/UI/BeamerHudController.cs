using UnityEngine;
using UnityEngine.UIElements;

namespace Beamer.UI
{
    /// <summary>Updates the compact speed, RPM, gear, temperature and fuel HUD.</summary>
    public sealed class BeamerHudController : MonoBehaviour
    {
        private const int GearPipCount = 6;
        private const int ArcSegmentCount = 64;
        private const int CapSegmentCount = 12;
        private const int TickCount = 11;
        private const int VignetteSegments = 48;
        private const int VignetteRings = 4;
        private const float ArcStartDegrees = 175f;
        private const float ArcSweepDegrees = 145f;
        private const float ArcCenterX = 261f;
        private const float ArcCenterY = 161f;
        private const float ArcRadius = 126f;
        private const float ArcLineWidth = 10.5f;

        private readonly VisualElement[] gearPips = new VisualElement[GearPipCount];
        private Beamer.Vehicle.CubeCarController car;
        private Label speedLabel;
        private VisualElement hudCluster;
        private VisualElement temperatureFill;
        private VisualElement fuelFill;
        private Label unitLabel;
        private Label temperatureLabel;
        private Label fuelLabel;
        private float rpmNormalized;
        private float nitro;
        private float drawnRpm = -1f;
        private float drawnNitro = -1f;
        private int drawnStage;
        private float refreshTimer;

        public void Initialize(Beamer.Vehicle.CubeCarController vehicle)
        {
            car = vehicle;
        }

        private void Start()
        {
            UIDocument document = GetComponent<UIDocument>();
            if (document == null || document.rootVisualElement == null)
            {
                Debug.LogError("Beamer HUD needs an active UIDocument.", this);
                enabled = false;
                return;
            }

            VisualElement root = document.rootVisualElement;
            hudCluster = root.Q<VisualElement>("hud-cluster");
            speedLabel = root.Q<Label>("speed-value");
            temperatureFill = root.Q<VisualElement>("temp-fill");
            fuelFill = root.Q<VisualElement>("gas-fill");
            unitLabel = root.Q<Label>("speed-unit");
            temperatureLabel = root.Q<Label>("temp-value");
            fuelLabel = root.Q<Label>("gas-value");

            for (int i = 0; i < gearPips.Length; i++)
                gearPips[i] = root.Q<VisualElement>("gear-pip-" + (i + 1));

            if (hudCluster != null)
            {
                hudCluster.generateVisualContent += DrawHudGraphics;
                hudCluster.MarkDirtyRepaint();
            }

            if (speedLabel == null || temperatureFill == null || fuelFill == null || hudCluster == null)
                Debug.LogError("BeamerHud.uxml is missing a required HUD element.", this);
        }

        private void OnDestroy()
        {
            if (hudCluster != null)
                hudCluster.generateVisualContent -= DrawHudGraphics;
        }

        private void Update()
        {
            if (car == null) return;

            // The arc follows the engine every frame; text only needs ten updates a second.
            rpmNormalized = Mathf.Lerp(rpmNormalized, car.RpmNormalized, 1f - Mathf.Exp(-18f * Time.unscaledDeltaTime));
            nitro = Mathf.Lerp(nitro, car.NitroFraction, 1f - Mathf.Exp(-12f * Time.unscaledDeltaTime));
            if (hudCluster != null && (Mathf.Abs(rpmNormalized - drawnRpm) > 0.002f || Mathf.Abs(nitro - drawnNitro) > 0.002f || car.NitroStage != drawnStage || car.NitroStage > 0 || nitro > 0.985f))
            {
                drawnRpm = rpmNormalized;
                drawnNitro = nitro;
                drawnStage = car.NitroStage;
                hudCluster.MarkDirtyRepaint();
            }

            refreshTimer += Time.unscaledDeltaTime;
            if (refreshTimer < 0.1f) return;
            refreshTimer = 0f;

            float speedMph = (car.Tricking ? car.Body.linearVelocity.magnitude : Mathf.Abs(car.Speed)) * (Beamer.Core.GameSettings.Metric ? 3.6f : 2.2369363f);
            if (unitLabel != null) unitLabel.text = Beamer.Core.GameSettings.Units.Text;
            UpdateTelemetry(speedMph, car.Gear, car.IsReverse,
                car.EngineTemperatureC, car.FuelFraction);
        }

        private float neon, lastFuel = 1f;

        public void UpdateTelemetry(float speedMph, int gear, bool isReverse,
            float temperatureC, float fuelFraction)
        {
            if (speedLabel == null) return;

            speedLabel.text = Mathf.RoundToInt(Mathf.Max(0f, speedMph)).ToString();

            float temperatureNormalized = Mathf.Clamp01(Mathf.InverseLerp(50f, 130f, temperatureC));
            temperatureFill.style.width = Length.Percent(temperatureNormalized * 100f);
            if (temperatureLabel != null)
                temperatureLabel.text = Beamer.Core.GameSettings.Metric
                    ? Mathf.RoundToInt(temperatureC) + "\u00B0C" : Mathf.RoundToInt(temperatureC * 1.8f + 32f) + "\u00B0F";
            bool hot = temperatureC > Beamer.Vehicle.CubeCarController.HotC;
            temperatureFill.EnableInClassList("temp-fill--hot", hot && Mathf.Repeat(Time.unscaledTime, 0.5f) < 0.3f);

            fuelFill.style.width = Length.Percent(Mathf.Clamp01(fuelFraction) * 100f);
            fuelFill.EnableInClassList("gas-fill--low", fuelFraction < 0.15f);
            // Filling it up makes it glow like a neon sign for a few seconds; after that it is a quiet gauge again.
            float poured = fuelFraction - lastFuel;
            lastFuel = fuelFraction;
            if (poured > 0.0001f && poured < 0.2f && fuelFraction > 0.97f) neon = 5f;
            neon -= 0.1f;
            bool full = neon > 0f && fuelFraction > 0.9f;
            fuelFill.EnableInClassList("gas-fill--full", full);
            fuelFill.parent.EnableInClassList("gas-track--full", full);
            fuelFill.style.opacity = full ? 0.9f + 0.1f * Mathf.Sin(Time.unscaledTime * 4f) : 1f;
            if (fuelLabel != null)
                fuelLabel.text = Mathf.RoundToInt(Mathf.Clamp01(fuelFraction) * 100f) + "%";
            for (int i = 0; i < gearPips.Length; i++)
            {
                VisualElement pip = gearPips[i];
                if (pip == null) continue;

                bool active = isReverse ? i == 0 : i < Mathf.Clamp(gear, 0, GearPipCount);
                pip.EnableInClassList("gear-pip--active", active && !isReverse);
                pip.EnableInClassList("gear-pip--reverse", active && isReverse);
            }
        }

        private void DrawHudGraphics(MeshGenerationContext context)
        {
            DrawVignette(context);
            DrawArcMesh(context, 1f, false);
            if (rpmNormalized > 0.001f)
                DrawArcMesh(context, rpmNormalized, true);
            DrawTickMarks(context);
            DrawBand(context, 0f, 1f, 0f, _ => new Color(0.88f, 0.93f, 1f, 0.17f));
            if (nitro <= 0.01f) return;
            DrawBand(context, 0f, nitro, 2.5f, at => { Color c = NitroColor(at); c.a *= 0.28f; return c; }); // glow
            DrawBand(context, 0f, nitro, 0f, NitroColor);
        }

        /// <summary>
        /// Deep blue at the start, brighter towards the tip. Boosting runs through the stages up to orange, a full tank shimmers,
        /// and while there is not enough to boost it stays dull.
        /// </summary>
        private Color NitroColor(float at)
        {
            float along = at / Mathf.Max(0.01f, nitro), time = Time.unscaledTime;
            Color start = new Color(0.12f, 0.28f, 0.95f), end = new Color(0.25f, 0.95f, 1f);
            if (car.NitroStage > 0)
            {
                start = car.NitroStage == 1 ? start : Beamer.Effects.CarEffects.StageColors[car.NitroStage - 2];
                end = Beamer.Effects.CarEffects.StageColors[car.NitroStage - 1];
            }
            else if (!car.NitroReady) { start = new Color(0.3f, 0.35f, 0.45f); end = new Color(0.62f, 0.68f, 0.78f); }
            Color color = Color.Lerp(start, end, along);
            bool lively = car.NitroStage > 0 || nitro > 0.985f;
            if (lively)
            {
                // A streak of light runs along it.
                float streak = Mathf.Repeat(time * (car.NitroStage > 0 ? 1.8f : 0.55f), 1.5f) - 0.25f;
                color = Color.Lerp(color, Color.white, 0.75f * Mathf.Clamp01(1f - Mathf.Abs(along - streak) * 7f));
            }
            // Points are running in: light travels along it.
            if (car.NitroCharging) color = Color.Lerp(color, Color.white, 0.55f * Mathf.Pow(0.5f + 0.5f * Mathf.Sin(at * 26f - time * 11f), 3f));
            // The tip is the brightest spot, so the level can be read at a glance.
            return Color.Lerp(color, Color.white, 0.65f * Mathf.Clamp01(1f - (nitro - at) * 28f));
        }

        /// <summary>The thin inner arc that shows nitro, with round ends.</summary>
        private static void DrawBand(MeshGenerationContext context, float from, float to, float grow, System.Func<float, Color> paint)
        {
            float innerScale = (ArcRadius - 15.5f - grow) / ArcRadius, outerScale = (ArcRadius - 9f + grow) / ArcRadius;
            int steps = Mathf.Max(2, Mathf.CeilToInt(60 * (to - from)));
            MeshWriteData mesh = context.Allocate((steps + 1) * 2 + (CapSteps + 2) * 2, steps * 6 + CapSteps * 6, null);
            Vector2 center = new Vector2(ArcCenterX, ArcCenterY);
            for (int i = 0; i <= steps; i++)
            {
                float at = Mathf.Lerp(from, to, i / (float)steps);
                Vector2 offset = ArcPoint(at) - center;
                Color color = paint(at);
                WriteVertex(mesh, center + offset * innerScale, color);
                WriteVertex(mesh, center + offset * outerScale, color);
            }
            for (int i = 0; i < steps; i++)
            {
                int v = i * 2;
                mesh.SetNextIndex((ushort)v); mesh.SetNextIndex((ushort)(v + 1)); mesh.SetNextIndex((ushort)(v + 2));
                mesh.SetNextIndex((ushort)(v + 2)); mesh.SetNextIndex((ushort)(v + 1)); mesh.SetNextIndex((ushort)(v + 3));
            }
            for (int end = 0; end < 2; end++)
            {
                float at = end == 0 ? from : to, half = (outerScale - innerScale) * 0.5f * ArcRadius;
                Vector2 offset = ArcPoint(at) - center, out_ = offset.normalized, away = ArcTangent(at) * (end == 0 ? -1f : 1f), middle = center + offset * ((innerScale + outerScale) * 0.5f);
                Color color = paint(at);
                int first = (steps + 1) * 2 + end * (CapSteps + 2);
                WriteVertex(mesh, middle, color);
                for (int i = 0; i <= CapSteps; i++)
                {
                    float angle = Mathf.PI * i / CapSteps;
                    WriteVertex(mesh, middle + (out_ * Mathf.Cos(angle) + away * Mathf.Sin(angle)) * half, color);
                }
                for (int i = 0; i < CapSteps; i++)
                {
                    // Only clockwise triangles are drawn, and the two ends turn opposite ways.
                    mesh.SetNextIndex((ushort)first); mesh.SetNextIndex((ushort)(first + (end == 0 ? i + 2 : i + 1))); mesh.SetNextIndex((ushort)(first + (end == 0 ? i + 1 : i + 2)));
                }
            }
        }

        private const int CapSteps = 8;

        private static void DrawVignette(MeshGenerationContext context)
        {
            const float radiusX = 150f;
            const float radiusY = 128f;
            int vertexCount = 1 + VignetteRings * (VignetteSegments + 1);
            // Must match exactly what is written below: leftover indices draw stray triangles across the screen.
            int indexCount = VignetteSegments * 3 + (VignetteRings - 1) * VignetteSegments * 6;
            MeshWriteData mesh = context.Allocate(vertexCount, indexCount, null);
            Vector2 center = new Vector2(261f, 159f);
            WriteVertex(mesh, center, new Color(0.015f, 0.022f, 0.035f, 0.5f));

            for (int ring = 1; ring <= VignetteRings; ring++)
            {
                float radius = ring / (float)VignetteRings;
                float alpha = 0.5f * (1f - radius * radius);
                Color tint = new Color(0.015f, 0.022f, 0.035f, alpha);
                for (int segment = 0; segment <= VignetteSegments; segment++)
                {
                    float angle = segment * Mathf.PI * 2f / VignetteSegments;
                    Vector2 point = center + new Vector2(Mathf.Cos(angle) * radiusX * radius,
                        Mathf.Sin(angle) * radiusY * radius);
                    WriteVertex(mesh, point, tint);
                }
            }

            for (int segment = 0; segment < VignetteSegments; segment++)
            {
                mesh.SetNextIndex(0);
                mesh.SetNextIndex((ushort)(1 + segment));
                mesh.SetNextIndex((ushort)(2 + segment));
            }

            for (int ring = 1; ring < VignetteRings; ring++)
            {
                int innerStart = 1 + (ring - 1) * (VignetteSegments + 1);
                int outerStart = innerStart + VignetteSegments + 1;
                for (int segment = 0; segment < VignetteSegments; segment++)
                {
                    ushort a = (ushort)(innerStart + segment);
                    ushort b = (ushort)(outerStart + segment);
                    ushort c = (ushort)(innerStart + segment + 1);
                    ushort d = (ushort)(outerStart + segment + 1);
                    mesh.SetNextIndex(a); mesh.SetNextIndex(b); mesh.SetNextIndex(c);
                    mesh.SetNextIndex(c); mesh.SetNextIndex(b); mesh.SetNextIndex(d);
                }
            }
        }

        private void DrawArcMesh(MeshGenerationContext context, float fraction, bool roundedCaps)
        {
            fraction = Mathf.Clamp01(fraction);
            int steps = Mathf.Max(1, Mathf.CeilToInt(ArcSegmentCount * fraction));
            int stripVertexCount = (steps + 1) * 2;
            int capVertexCount = roundedCaps ? (CapSegmentCount + 2) * 2 : 0;
            int vertexCount = stripVertexCount + capVertexCount;
            int indexCount = steps * 6 + (roundedCaps ? CapSegmentCount * 6 : 0);
            MeshWriteData mesh = context.Allocate(vertexCount, indexCount, null);
            float halfWidth = ArcLineWidth * 0.5f;

            for (int i = 0; i <= steps; i++)
            {
                float pathFraction = fraction * i / steps;
                Vector2 point = ArcPoint(pathFraction);
                Vector2 tangent = ArcTangent(pathFraction);
                Vector2 normal = new Vector2(-tangent.y, tangent.x);
                Color color = roundedCaps
                    ? EvaluateRpmColor(pathFraction)
                    : pathFraction >= 0.85f
                        ? new Color(1f, 0.24f, 0.19f, rpmNormalized >= 0.9f ? 0.24f : 0.1f)
                        : new Color(0.88f, 0.93f, 1f, 0.34f);
                WriteVertex(mesh, point + normal * halfWidth, color);
                WriteVertex(mesh, point - normal * halfWidth, color);
            }

            for (int i = 0; i < steps; i++)
            {
                ushort first = (ushort)(i * 2);
                ushort next = (ushort)(first + 2);
                mesh.SetNextIndex(first);
                mesh.SetNextIndex((ushort)(first + 1));
                mesh.SetNextIndex(next);
                mesh.SetNextIndex(next);
                mesh.SetNextIndex((ushort)(first + 1));
                mesh.SetNextIndex((ushort)(next + 1));
            }

            if (!roundedCaps) return;

            int startCapIndex = stripVertexCount;
            WriteCapVertices(mesh, ArcPoint(0f), ArcTangent(0f) * -1f, EvaluateRpmColor(0f));
            int endCapIndex = stripVertexCount + CapSegmentCount + 2;
            WriteCapVertices(mesh, ArcPoint(fraction), ArcTangent(fraction), EvaluateRpmColor(fraction));
            WriteCapIndices(mesh, startCapIndex);
            WriteCapIndices(mesh, endCapIndex);
        }

        private static void DrawTickMarks(MeshGenerationContext context)
        {
            const float tickWidth = 1f;
            int vertexCount = TickCount * 4;
            int indexCount = TickCount * 6;
            MeshWriteData mesh = context.Allocate(vertexCount, indexCount, null);

            for (int i = 0; i < TickCount; i++)
            {
                float progress = i / (float)(TickCount - 1);
                Vector2 radial = (ArcPoint(progress) - new Vector2(ArcCenterX, ArcCenterY)).normalized;
                float innerRadius = ArcRadius + ArcLineWidth * 0.5f + 2f;
                float length = i % 5 == 0 ? 9.8f : 5.6f;
                Vector2 start = new Vector2(ArcCenterX, ArcCenterY) + radial * innerRadius;
                Vector2 end = start + radial * length;
                Vector2 side = new Vector2(-radial.y, radial.x) * (tickWidth * 0.7f);
                Color color = new Color(0.9f, 0.94f, 1f, i % 5 == 0 ? 0.58f : 0.31f);
                int vertex = i * 4;
                WriteVertex(mesh, start - side, color);
                WriteVertex(mesh, start + side, color);
                WriteVertex(mesh, end - side, color);
                WriteVertex(mesh, end + side, color);
                ushort first = (ushort)vertex;
                mesh.SetNextIndex(first); mesh.SetNextIndex((ushort)(first + 1)); mesh.SetNextIndex((ushort)(first + 2));
                mesh.SetNextIndex((ushort)(first + 2)); mesh.SetNextIndex((ushort)(first + 1)); mesh.SetNextIndex((ushort)(first + 3));
            }
        }

        private static void WriteCapVertices(MeshWriteData mesh, Vector2 center, Vector2 outward, Color color)
        {
            Vector2 side = new Vector2(-outward.y, outward.x);
            float radius = ArcLineWidth * 0.5f;
            WriteVertex(mesh, center, color);
            for (int i = 0; i <= CapSegmentCount; i++)
            {
                float angle = Mathf.Lerp(-90f, 90f, i / (float)CapSegmentCount) * Mathf.Deg2Rad;
                Vector2 radial = outward * Mathf.Cos(angle) + side * Mathf.Sin(angle);
                WriteVertex(mesh, center + radial * radius, color);
            }
        }

        private static void WriteCapIndices(MeshWriteData mesh, int firstVertex)
        {
            ushort centerIndex = (ushort)firstVertex;
            for (int i = 0; i < CapSegmentCount; i++)
            {
                mesh.SetNextIndex(centerIndex);
                mesh.SetNextIndex((ushort)(firstVertex + i + 1));
                mesh.SetNextIndex((ushort)(firstVertex + i + 2));
            }
        }

        private static void WriteVertex(MeshWriteData mesh, Vector2 position, Color color)
        {
            Vertex vertex = new Vertex
            {
                position = new Vector3(position.x, position.y, Vertex.nearZ),
                tint = (Color32)color,
                uv = Vector2.zero
            };
            mesh.SetNextVertex(vertex);
        }

        private static Color EvaluateRpmColor(float progress)
        {
            Color white = new Color(0.98f, 0.99f, 1f, 1f);
            Color amber = new Color(1f, 0.62f, 0.18f, 1f);
            Color red = new Color(1f, 0.22f, 0.18f, 1f);
            if (progress < 0.75f)
                return Color.Lerp(white, amber, progress / 0.75f);

            float redlineBlend = Mathf.SmoothStep(0f, 1f, (progress - 0.75f) / 0.2f);
            return Color.Lerp(amber, red, redlineBlend);
        }

        private static Vector2 ArcPoint(float progress)
        {
            float angle = (ArcStartDegrees + ArcSweepDegrees * progress) * Mathf.Deg2Rad;
            return new Vector2(ArcCenterX + Mathf.Cos(angle) * ArcRadius,
                ArcCenterY + Mathf.Sin(angle) * ArcRadius);
        }

        private static Vector2 ArcTangent(float progress)
        {
            float angle = (ArcStartDegrees + ArcSweepDegrees * progress) * Mathf.Deg2Rad;
            return new Vector2(-Mathf.Sin(angle), Mathf.Cos(angle));
        }
    }
}
