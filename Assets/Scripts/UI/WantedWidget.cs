using Beamer.Game;
using UnityEngine;
using UnityEngine.UIElements;

namespace Beamer.UI
{
    /// <summary>Three stars in the top left corner while the police are after the player. While hidden they run out like a clock.</summary>
    public sealed class WantedWidget
    {
        private readonly GameDirector director;
        private readonly VisualElement box, stars, fill, track;
        private readonly Label text;
        private readonly VisualElement[] each = new VisualElement[3];
        private readonly int[] shown = { -1, -1, -1 };
        private float pop, show;
        private int last, fresh;

        public WantedWidget(VisualElement root, GameDirector game)
        {
            director = game;
            box = new VisualElement { pickingMode = PickingMode.Ignore };
            box.AddToClassList("wanted");
            box.AddToClassList("play-hud");
            root.Insert(1, box);
            stars = new VisualElement { pickingMode = PickingMode.Ignore };
            stars.AddToClassList("wanted-stars");
            for (int i = 0; i < each.Length; i++)
            {
                each[i] = new VisualElement { pickingMode = PickingMode.Ignore };
                each[i].AddToClassList("wanted-star");
                each[i].generateVisualContent += DrawClock;
                stars.Add(each[i]);
            }
            box.Add(stars);
            text = new Label { pickingMode = PickingMode.Ignore };
            text.AddToClassList("wanted-text");
            box.Add(text);
            track = new VisualElement { pickingMode = PickingMode.Ignore };
            track.AddToClassList("wanted-track");
            fill = new VisualElement { pickingMode = PickingMode.Ignore };
            fill.AddToClassList("wanted-fill");
            track.Add(fill);
            box.Add(track);
            box.style.display = DisplayStyle.None;
        }

        public void Update(float dt)
        {
            Police police = director.Police;
            int now = police.Known ? police.KnownStars : police.Stars;
            if (now > last) { pop = 1f; fresh = last; }
            if (now > 0) last = now;
            show = Mathf.MoveTowards(show, now > 0 ? 1f : 0f, dt * 3f);
            if (show <= 0f) last = 0;
            box.style.display = show > 0f ? DisplayStyle.Flex : DisplayStyle.None;
            if (show <= 0f) return;
            pop = Mathf.MoveTowards(pop, 0f, dt * 2.5f);
            box.style.opacity = show;
            // While nobody can see the player, the gold drains out of them around the clock.
            bool clock = police.HideLeft > 0f;
            left = clock ? police.HideShare : 0f;
            for (int i = 0; i < each.Length; i++)
            {
                int look = i >= last ? 0 : clock ? 1 : 2;
                if (shown[i] != look)
                {
                    shown[i] = look;
                    each[i].style.backgroundImage = look == 2 ? StarArt.Lit : StarArt.Empty;
                    each[i].MarkDirtyRepaint();
                }
                else if (look == 1) each[i].MarkDirtyRepaint();
                each[i].style.scale = new Scale(Vector2.one * (i >= fresh && i < last ? 1f + pop * pop * 0.6f : 1f)); // the new one jumps
            }
            bool caught = police.Arrest > 0.02f;
            text.text = caught ? director.OnFoot ? "BUSTED?  RUN!" : "BUSTED?  DRIVE!" : "";
            track.style.display = caught ? DisplayStyle.Flex : DisplayStyle.None;
            fill.style.width = Length.Percent(police.Arrest * 100f);
        }

        private float left;

        /// <summary>What is left of the time, as a slice of the star, and a hand at its edge.</summary>
        private void DrawClock(MeshGenerationContext context)
        {
            int index = System.Array.IndexOf(each, context.visualElement);
            if (index < 0 || shown[index] != 1) return;
            Vector2 size = context.visualElement.contentRect.size, middle = StarArt.Middle(size);
            if (!(size.x > 1f)) return;
            // Clockwise from the top: what has gone by is dark, the rest is gold.
            float from = (1f - left) * 360f;
            Painter2D p = context.painter2D;
            p.fillColor = new Color(1f, 0.8f, 0.38f);
            p.BeginPath();
            p.MoveTo(middle);
            p.LineTo(StarArt.Rim(size, from));
            for (float a = Mathf.Floor(from / 4f) * 4f + 4f; a < 360f; a += 4f) p.LineTo(StarArt.Rim(size, a));
            p.LineTo(StarArt.Rim(size, 360f));
            p.ClosePath();
            p.Fill();
            p.strokeColor = Color.white;
            p.lineWidth = 2f;
            p.lineCap = LineCap.Round;
            p.BeginPath();
            p.MoveTo(middle);
            p.LineTo(Vector2.Lerp(middle, StarArt.Rim(size, from), 0.92f));
            p.Stroke();
        }
    }
}
