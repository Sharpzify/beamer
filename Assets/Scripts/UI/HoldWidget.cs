using Beamer.Game;
using UnityEngine;
using UnityEngine.UIElements;

namespace Beamer.UI
{
    /// <summary>A line that runs around the edges of the screen, from the top in the middle, while R or E is held. When it is closed, it happens.</summary>
    public sealed class HoldWidget
    {
        private const float Inset = 7f, Thick = 7f;
        private readonly GameDirector director;
        private readonly VisualElement line;
        private readonly Vector2[] corners = new Vector2[6];
        private float share, show;

        public HoldWidget(VisualElement root, GameDirector game)
        {
            director = game;
            line = new VisualElement { pickingMode = PickingMode.Ignore };
            line.AddToClassList("hold");
            line.AddToClassList("play-hud");
            line.generateVisualContent += Draw;
            root.Insert(1, line);
        }

        public void Update(float dt)
        {
            float held = director.HoldShare;
            // Let go too early: it runs back quickly.
            share = held > 0f ? held : Mathf.MoveTowards(share, 0f, dt * 3.5f);
            show = Mathf.MoveTowards(show, share > 0.02f ? 1f : 0f, dt * 7f);
            line.style.display = show > 0f ? DisplayStyle.Flex : DisplayStyle.None;
            if (show <= 0f) return;
            line.style.opacity = show;
            line.MarkDirtyRepaint();
        }

        private void Draw(MeshGenerationContext context)
        {
            Vector2 size = line.contentRect.size;
            if (!(size.x > 1f)) return;
            float l = Inset, t = Inset, r = size.x - Inset, b = size.y - Inset, m = size.x * 0.5f;
            corners[0] = new Vector2(m, t); corners[1] = new Vector2(r, t); corners[2] = new Vector2(r, b);
            corners[3] = new Vector2(l, b); corners[4] = new Vector2(l, t); corners[5] = new Vector2(m, t);
            Run(context.painter2D, 1f, Thick + 4f, new Color(0.04f, 0.06f, 0.09f));
            if (share > 0.002f) Run(context.painter2D, share, Thick, Color.Lerp(new Color(1f, 0.8f, 0.36f), new Color(0.45f, 1f, 0.55f), Mathf.Clamp01(share * 4f - 3f)));
        }

        private void Run(Painter2D p, float part, float width, Color color)
        {
            float left = 0f;
            for (int i = 0; i < 5; i++) left += (corners[i + 1] - corners[i]).magnitude;
            left *= part;
            p.strokeColor = color;
            p.lineWidth = width;
            p.lineJoin = LineJoin.Miter;
            p.lineCap = LineCap.Butt;
            p.BeginPath();
            p.MoveTo(corners[0]);
            for (int i = 0; i < 5 && left > 0f; i++)
            {
                float piece = (corners[i + 1] - corners[i]).magnitude;
                p.LineTo(Vector2.Lerp(corners[i], corners[i + 1], Mathf.Clamp01(left / piece)));
                left -= piece;
            }
            p.Stroke();
        }
    }
}
