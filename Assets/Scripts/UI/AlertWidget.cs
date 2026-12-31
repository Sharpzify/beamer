using Beamer.Game;
using UnityEngine;
using UnityEngine.UIElements;

namespace Beamer.UI
{
    /// <summary>Red screen edges when the car takes damage or is nearly done for, and the marker that points at the nearest gas station.</summary>
    public sealed class AlertWidget
    {
        private readonly GameDirector director;
        private readonly Beamer.Vehicle.CubeCarController car;
        private readonly VisualElement root, edges, blastFlash, marker, icon, pointer;
        private readonly Label distance;
        private float lastHealth = 1f, flash, beat, alarmTimer, shownOpacity = -1f, shownDistance = -1f;

        private const float MarkerSize = 0.76f;
        /// <summary>What stays of the red glow while the car is nearly broken.</summary>
        private const float RestingGlow = 0.1f;
        private float settled;

        public AlertWidget(VisualElement panel, GameDirector game, Beamer.Vehicle.CubeCarController vehicle)
        {
            director = game;
            car = vehicle;
            edges = panel.Q("damage-edges");
            root = edges.parent;
            blastFlash = panel.Q("blast-flash");
            marker = panel.Q("gas-marker");
            icon = panel.Q("gas-marker-icon");
            pointer = panel.Q("gas-marker-pointer");
            distance = panel.Q<Label>("gas-marker-distance");
            edges.generateVisualContent += DrawEdges;
            icon.generateVisualContent += context => DrawPump(context.painter2D, icon.contentRect.center, icon.contentRect.width, new Color(0.9f, 0.24f, 0.22f));
            pointer.generateVisualContent += DrawPointer;
        }

        public void Update(float dt)
        {
            UpdateEdges(dt);
            UpdateMarker();
            UpdateBlastFlash();
        }

        /// <summary>One blinding flash when the car goes up, cooling down from white to orange.</summary>
        private void UpdateBlastFlash()
        {
            float left = director.GameOver && !director.Busted ? Mathf.Clamp01(1f - (director.GameOverTime - 0.1f) / 1.1f) : 0f;
            blastFlash.style.display = left > 0f ? DisplayStyle.Flex : DisplayStyle.None;
            if (left <= 0f) return;
            blastFlash.style.opacity = left * left;
            blastFlash.style.backgroundColor = Color.Lerp(new Color(1f, 0.45f, 0.12f), new Color(1f, 0.98f, 0.9f), left);
        }

        private bool wasOnFoot;

        private void UpdateEdges(float dt)
        {
            float health = Mathf.Clamp01(director.Vitality);
            // Getting in or out changes whose health this is. That is not a hit.
            if (director.OnFoot != wasOnFoot) { wasOnFoot = director.OnFoot; lastHealth = health; flash = 0f; }
            float lost = lastHealth - health;
            if (lost > 0.004f)
            {
                flash = Mathf.Clamp01(Mathf.Max(flash, 0.3f * Mathf.Clamp01(lost / 0.03f) + lost * 3f));
                if (lastHealth >= GameDirector.LowHealth && health < GameDirector.LowHealth) alarmTimer = 0f;
            }
            lastHealth = health;
            // New damage brings the glow back, then it calms down again.
            settled = lost > 0.004f || health >= GameDirector.LowHealth ? 0f : settled + dt;
            flash = Mathf.MoveTowards(flash, 0f, dt * 1.1f);
            float danger = director.GameOver ? 0f : Mathf.Clamp01(1f - health / GameDirector.LowHealth), pulse = 0f;
            if (danger > 0f)
            {
                // The closer to zero, the faster and stronger the edges beat.
                beat += dt * Mathf.Lerp(3.5f, 8f, danger);
                pulse = Mathf.Lerp(0.3f, 0.75f, danger) * (0.55f + 0.45f * Mathf.Sin(beat));
                pulse = Mathf.Lerp(Mathf.Max(pulse, RestingGlow), RestingGlow, Mathf.SmoothStep(0f, 1f, (settled - 1f) / 9f));
                alarmTimer -= dt;
                if (alarmTimer <= 0f)
                {
                    alarmTimer = Mathf.Lerp(7f, 2.6f, danger);
                    Beamer.Effects.CarAudio.Alarm(0.3f);
                }
            }
            float opacity = director.GameOver ? 0f : Mathf.Max(flash, pulse);
            if (Mathf.Abs(opacity - shownOpacity) < 0.004f) return;
            shownOpacity = opacity;
            edges.style.opacity = opacity;
        }

        private void UpdateMarker()
        {
            Vector3 station = director.NearestPump, offset = station - car.Place;
            offset.y = 0f;
            UnityEngine.Camera view = UnityEngine.Camera.main;
            float width = root.layout.width, height = root.layout.height;
            bool visible = director.NeedsStation && (director.BannerTime <= 0f || director.BannerFind == null) && !Beamer.World.CityBuilder.AtPump(car.Place) && view != null && width > 1f;
            marker.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!visible) return;

            Vector3 v = view.WorldToViewportPoint(station + Vector3.up * 9.5f);
            Vector2 at = new Vector2((v.z > 0f ? v.x : 1f - v.x) * width, (1f - v.y) * height);
            // Off screen: slide along the edge on the side where the player has to turn.
            float left = 70f, right = width - 70f, top = 130f, bottom = height * 0.6f;
            bool outside = v.z <= 0f || at.x < left || at.x > right;
            if (v.z <= 0f)
            {
                Vector3 local = view.transform.InverseTransformPoint(station);
                at = new Vector2(local.x < 0f ? left : right, height * 0.42f);
            }
            at = new Vector2(Mathf.Clamp(at.x, left, right), Mathf.Clamp(at.y, top, bottom));
            // In view, the tip of the arrow touches the spot above the roof at any distance; at the screen edge the icon itself sits there.
            float size = MarkerSize * (1f + Mathf.Sin(Time.unscaledTime * 5f) * 0.04f), tip = outside ? at.y + 41f * size : at.y - 6f;
            marker.style.translate = new Translate(at.x - 45f, tip - 86f);
            marker.style.scale = new Scale(Vector2.one * size);
            pointer.style.rotate = new Rotate(new Angle(!outside ? 0f : at.x < width * 0.5f ? 90f : -90f));

            float metres = Mathf.Round(offset.magnitude / 5f) * 5f;
            if (Mathf.Approximately(metres, shownDistance)) return;
            shownDistance = metres;
            distance.text = Beamer.Core.GameSettings.Metric ? metres + " m" : Mathf.RoundToInt(metres * 3.281f / 10f) * 10 + " ft";
        }

        /// <summary>A white gas pump on a coloured, rounded tile.</summary>
        public static void DrawPump(Painter2D p, Vector2 centre, float size, Color tile)
        {
            float u = size / 20f;
            Vector2 P(float x, float y) => centre + new Vector2(x, y) * u;
            void Box(float x0, float y0, float x1, float y1, Color color)
            {
                p.fillColor = color;
                p.BeginPath();
                p.MoveTo(P(x0, y0)); p.LineTo(P(x1, y0)); p.LineTo(P(x1, y1)); p.LineTo(P(x0, y1));
                p.ClosePath();
                p.Fill();
            }
            p.fillColor = p.strokeColor = tile;
            p.lineJoin = LineJoin.Round;
            p.lineWidth = 4f * u;
            p.BeginPath();
            p.MoveTo(P(-8f, -8f)); p.LineTo(P(8f, -8f)); p.LineTo(P(8f, 8f)); p.LineTo(P(-8f, 8f));
            p.ClosePath();
            p.Fill();
            p.Stroke();
            Box(-5.5f, -6f, 1.5f, 6f, Color.white);
            Box(-7f, 5f, 3f, 7f, Color.white);
            Box(-4f, -4.5f, 0f, -1f, tile);
            p.strokeColor = Color.white;
            p.lineWidth = 1.5f * u;
            p.BeginPath();
            p.MoveTo(P(1.5f, 0f)); p.LineTo(P(4f, 0f)); p.LineTo(P(4f, 4f)); p.LineTo(P(6.4f, 4f)); p.LineTo(P(6.4f, -2.5f)); p.LineTo(P(4f, -5.5f));
            p.Stroke();
        }

        private static void DrawPointer(MeshGenerationContext context)
        {
            // Drawn at the bottom of a square around the icon, so turning the square moves it around the icon.
            Painter2D p = context.painter2D;
            p.fillColor = new Color(0.9f, 0.24f, 0.22f);
            p.strokeColor = Color.white; // so it also shows in front of a red roof
            p.lineWidth = 2.5f;
            p.lineJoin = LineJoin.Round;
            p.BeginPath();
            p.MoveTo(new Vector2(31f, 72f)); p.LineTo(new Vector2(59f, 72f)); p.LineTo(new Vector2(45f, 87f));
            p.ClosePath();
            p.Fill();
            p.Stroke();
        }

        /// <summary>Red bands that fade out towards the middle of the screen.</summary>
        private void DrawEdges(MeshGenerationContext context)
        {
            Rect r = edges.contentRect;
            if (!(r.width > 1f)) return;
            const int around = 32;
            Color solid = new Color(1f, 0.06f, 0.04f, 0.85f), clear = new Color(1f, 0.06f, 0.04f, 0f);
            MeshWriteData mesh = context.Allocate((around + 1) * 2, around * 6);
            for (int i = 0; i <= around; i++)
            {
                float a = i * Mathf.PI * 2f / around, x = Mathf.Cos(a), y = Mathf.Sin(a);
                float reach = 1f / Mathf.Max(Mathf.Abs(x), Mathf.Abs(y)); // out to the border of the rectangle
                Vector2 outer = r.center + new Vector2(x * reach * r.width * 0.5f, y * reach * r.height * 0.5f);
                Vector2 inner = r.center + new Vector2(x * r.width * 0.43f, y * r.height * 0.43f);
                mesh.SetNextVertex(new Vertex { position = new Vector3(outer.x, outer.y, Vertex.nearZ), tint = solid });
                mesh.SetNextVertex(new Vertex { position = new Vector3(inner.x, inner.y, Vertex.nearZ), tint = clear });
            }
            for (int i = 0; i < around; i++)
            {
                int v = i * 2;
                mesh.SetNextIndex((ushort)v); mesh.SetNextIndex((ushort)(v + 2)); mesh.SetNextIndex((ushort)(v + 1));
                mesh.SetNextIndex((ushort)(v + 1)); mesh.SetNextIndex((ushort)(v + 2)); mesh.SetNextIndex((ushort)(v + 3));
            }
        }
    }
}
