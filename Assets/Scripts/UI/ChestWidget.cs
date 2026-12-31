using Beamer.Game;
using UnityEngine;
using UnityEngine.UIElements;

namespace Beamer.UI
{
    /// <summary>A chest at the bottom right that fades in while a hidden one is close by. It does not say where.</summary>
    public sealed class ChestWidget
    {
        private readonly GameDirector director;
        private readonly VisualElement icon;
        private float shown;

        public ChestWidget(VisualElement root, GameDirector game)
        {
            director = game;
            icon = new VisualElement { pickingMode = PickingMode.Ignore };
            icon.AddToClassList("chest-icon");
            icon.AddToClassList("play-hud");
            icon.generateVisualContent += context => DrawChest(context.painter2D, icon.contentRect.center, icon.contentRect.width * 0.86f, 1f);
            icon.style.display = DisplayStyle.None;
            root.Insert(1, icon);
        }

        public void Update(float dt)
        {
            shown = Mathf.MoveTowards(shown, director.ChestNear ? 1f : 0f, dt * 2.5f);
            icon.style.display = shown > 0f ? DisplayStyle.Flex : DisplayStyle.None;
            if (shown <= 0f) return;
            icon.style.opacity = shown;
            icon.style.translate = new Translate(0f, (1f - shown) * 14f);
        }

        /// <summary>A white chest on a golden, rounded tile, like the gas pump on its red one.</summary>
        internal static void DrawChest(Painter2D p, Vector2 centre, float size, float alpha)
        {
            float u = size / 20f;
            Color tile = new Color(0.95f, 0.66f, 0.13f, alpha), white = new Color(1f, 1f, 1f, alpha), shade = new Color(1f, 0.9f, 0.68f, alpha);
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
            // The round lid, and the box below it.
            p.fillColor = white;
            p.BeginPath();
            p.MoveTo(P(-7.2f, -0.9f)); p.LineTo(P(-7.2f, -2.6f)); p.LineTo(P(-6.3f, -4.8f)); p.LineTo(P(-4.2f, -6f)); p.LineTo(P(4.2f, -6f)); p.LineTo(P(6.3f, -4.8f)); p.LineTo(P(7.2f, -2.6f)); p.LineTo(P(7.2f, -0.9f));
            p.ClosePath();
            p.Fill();
            Box(-7.2f, 0.3f, 7.2f, 6.4f, white);
            Box(-7.2f, 4.9f, 7.2f, 6.4f, shade);
            // Bands and the lock are cut out of it.
            for (int side = -1; side <= 1; side += 2) Box(side * 4.4f - 0.55f, -6.2f, side * 4.4f + 0.55f, 6.5f, tile);
            Box(-2.5f, -2.3f, 2.5f, 3.4f, tile);
            Box(-1.5f, -1.3f, 1.5f, 2.4f, white);
            Box(-0.5f, -0.2f, 0.5f, 1.3f, tile);
        }
    }
}
