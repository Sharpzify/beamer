using Beamer.Game;
using UnityEngine;
using UnityEngine.UIElements;

namespace Beamer.UI
{
    /// <summary>
    /// The show for a discovery: a dark band sweeps open, the name slams into it, the points count up and
    /// a row of dots shows how many there still are to find. Also stamps the damage report on a flattened city.
    /// </summary>
    public sealed class DiscoveryWidget
    {
        private readonly GameDirector director;
        private readonly VisualElement band, top, bottom, dots, flash;
        private readonly Label heading, title, line, points, report, count;
        private GameDirector.Find shown;
        private float age, over;
        private int landed = -1;
        private bool aside;
        private const float Small = 0.7f;

        public DiscoveryWidget(VisualElement root, GameDirector game)
        {
            director = game;
            flash = Box(root, "blast-flash");
            report = Text(root, "blast-title");
            count = Text(root, "blast-count");
            band = Box(root, "find");
            band.AddToClassList("play-hud"); // hidden behind menus
            top = Box(band, "find-edge");
            heading = Text(band, "find-heading");
            title = Text(band, "find-title");
            VisualElement row = Box(band, "find-row");
            line = Text(row, "find-line");
            points = Text(row, "find-points");
            dots = Box(band, "find-dots");
            dots.generateVisualContent += DrawDots;
            bottom = Box(band, "find-edge");
            // Below the menus, above the rest of the screen.
            foreach (VisualElement part in new[] { band, count, report, flash }) part.PlaceBehind(root.Q("gameover"));
            Hide(band); Hide(report); Hide(count); Hide(flash);
        }

        private static VisualElement Box(VisualElement parent, string style)
        {
            VisualElement box = new VisualElement { pickingMode = PickingMode.Ignore };
            box.AddToClassList(style);
            parent.Add(box);
            return box;
        }

        private static Label Text(VisualElement parent, string style)
        {
            Label label = new Label { pickingMode = PickingMode.Ignore };
            label.AddToClassList(style);
            parent.Add(label);
            return label;
        }

        private static void Hide(VisualElement part) => part.style.display = DisplayStyle.None;
        private static void Show(VisualElement part) => part.style.display = DisplayStyle.Flex;

        /// <summary>Overshoots a little, then settles at 1.</summary>
        private static float Pop(float t) { t = Mathf.Clamp01(t) - 1f; return 1f + t * t * (2.7f * t + 1.7f); }

        public void Update(float dt)
        {
            UpdateBlast();
            GameDirector.Find find = director.BannerTime > 0f && !director.GameOver ? director.BannerFind : null;
            if (find != shown)
            {
                shown = find;
                if (find == null) { Hide(band); return; }
                age = 0f;
                landed = -1;
                heading.text = find.Heading + (find.Streak > 1 ? "     STREAK x" + find.Streak : "");
                title.text = director.Banner;
                line.text = director.BannerDetail;
                title.style.fontSize = Mathf.Min(find.Big ? 34f : 29f, 470f / Mathf.Max(1, director.Banner.Length));
                title.style.color = Color.Lerp(find.Color, Color.white, 0.25f);
                heading.style.color = points.style.color = find.Color;
                top.style.backgroundColor = bottom.style.backgroundColor = find.Color;
                // With a way to follow it goes to the top left corner; otherwise it stays in the middle. Small in both places.
                aside = director.HasTarget;
                band.EnableInClassList("find--aside", aside);
                Show(band);
            }
            if (find == null) return;
            age += dt;
            float open = 1f - Mathf.Pow(1f - Mathf.Clamp01(age / 0.35f), 3f), slam = Mathf.Clamp01((age - 0.22f) / 0.3f);
            band.style.scale = new Scale(new Vector2(Small, Small * Mathf.Max(0.02f, open)));
            band.style.opacity = Mathf.Clamp01(Mathf.Min(age * 8f, director.BannerTime / 0.4f));
            top.style.scale = bottom.style.scale = new Scale(new Vector2(open, 1f));
            title.style.opacity = slam;
            // The name comes down from large, hits, and then drifts very slowly larger.
            title.style.scale = new Scale(Vector2.one * (slam < 1f ? Mathf.Lerp(1.7f, 1f, slam * slam) : 1f + 0.05f * Mathf.Sin(Mathf.Clamp01((age - 0.52f) / 0.2f) * Mathf.PI) + (age - 0.52f) * 0.008f));
            heading.style.opacity = Mathf.Clamp01((age - 0.45f) / 0.2f);
            line.style.opacity = Mathf.Clamp01((age - 0.65f) / 0.25f);
            float counted = Mathf.Clamp01((age - 0.8f) / 0.8f);
            points.style.opacity = Mathf.Clamp01((age - 0.75f) / 0.15f);
            points.text = "+" + Mathf.RoundToInt(find.Points * counted) + " XP";
            points.style.scale = new Scale(Vector2.one * (1f + 0.4f * Mathf.Clamp01(1f - Mathf.Abs(age - 1.62f) * 6f)));
            int now = age < 1.1f ? find.Have - 1 : find.Have;
            if (now != landed)
            {
                if (landed >= 0 && now == find.Have) Beamer.Effects.CarAudio.Tick(6);
                landed = now;
                dots.MarkDirtyRepaint();
            }
        }

        private void DrawDots(MeshGenerationContext context)
        {
            if (shown == null) return;
            Painter2D p = context.painter2D;
            float gap = Mathf.Min(13f, 320f / Mathf.Max(1, shown.All)), size = gap * 0.3f, left = 180f - (shown.All - 1) * gap * 0.5f;
            for (int i = 0; i < shown.All; i++)
            {
                bool have = i < landed;
                p.fillColor = have ? shown.Color : new Color(1f, 1f, 1f, 0.2f);
                p.BeginPath();
                p.Arc(new Vector2(left + i * gap, 7f), have && i == landed - 1 ? size * 1.45f : size, 0f, 360f);
                p.Fill();
            }
        }

        /// <summary>A flash, and then a big stamp with the bill while the city comes down.</summary>
        private void UpdateBlast()
        {
            if (!director.GameOver) { if (over > 0f) { over = 0f; Hide(report); Hide(count); Hide(flash); } return; }
            if (over <= 0f) { Show(flash); report.text = ""; }
            over = Mathf.Max(0.001f, director.GameOverTime);
            float glare = 1f - Mathf.Clamp01((over - 0.05f) / 0.7f);
            flash.style.opacity = glare * glare * 0.85f;
            if (glare <= 0f) Hide(flash);
            int fallen = director.Flattened;
            bool visible = over > 1.7f && over < 4.85f && fallen > 3;
            if (!visible) { Hide(report); Hide(count); return; }
            if (report.text.Length == 0) report.text = "TOTAL DESTRUCTION";
            Show(report);
            Show(count);
            float t = Mathf.Clamp01((over - 1.7f) / 0.22f), leave = Mathf.Clamp01((4.85f - over) / 0.25f), rattle = Mathf.Clamp01(1f - (over - 1.9f) / 2.6f) * 7f;
            report.style.scale = new Scale(Vector2.one * Mathf.Lerp(3.2f, 1f, t * t));
            report.style.opacity = Mathf.Min(t, leave);
            report.style.translate = new Translate(Mathf.Sin(over * 71f) * rattle, Mathf.Cos(over * 59f) * rattle);
            report.style.rotate = new Rotate(new Angle(-3f));
            count.text = fallen + (fallen == 1 ? " BUILDING FLATTENED" : " BUILDINGS FLATTENED");
            count.style.opacity = Mathf.Min(Mathf.Clamp01((over - 2.05f) / 0.2f), leave);
            count.style.translate = new Translate(Mathf.Cos(over * 63f) * rattle * 0.5f, Mathf.Sin(over * 67f) * rattle * 0.5f);
        }
    }
}
