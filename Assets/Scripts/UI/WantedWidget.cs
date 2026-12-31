using Beamer.Game;
using UnityEngine;
using UnityEngine.UIElements;

namespace Beamer.UI
{
    /// <summary>Three stars in the top left corner while the police are after the player, and how long to stay hidden.</summary>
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
            // They blink while nobody can see the player.
            bool dim = police.HideLeft > 0f && Mathf.Repeat(Time.time * 2f, 1f) < 0.5f;
            for (int i = 0; i < each.Length; i++)
            {
                int look = i >= last ? 0 : dim ? 1 : 2;
                if (shown[i] != look)
                {
                    shown[i] = look;
                    each[i].style.backgroundImage = look == 0 ? StarArt.Empty : StarArt.Lit;
                    each[i].style.opacity = look == 1 ? 0.6f : 1f;
                }
                each[i].style.scale = new Scale(Vector2.one * (i >= fresh && i < last ? 1f + pop * pop * 0.6f : 1f)); // the new one jumps
            }
            bool caught = police.Arrest > 0.02f, hiding = police.HideLeft > 0f;
            text.text = caught ? director.OnFoot ? "BUSTED?  RUN!" : "BUSTED?  DRIVE!" : hiding ? "HIDE  " + Mathf.CeilToInt(police.HideLeft) : "";
            track.style.display = caught ? DisplayStyle.Flex : DisplayStyle.None;
            fill.style.width = Length.Percent(police.Arrest * 100f);
        }
    }
}
