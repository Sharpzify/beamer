using Beamer.Game;
using UnityEngine;
using UnityEngine.UIElements;

namespace Beamer.UI
{
    /// <summary>Crosshair and ammunition, the trash that is left to pick up, and the dark moment at a shop door.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // only constants
    public sealed class FootWidget
    {
        private readonly GameDirector director;
        private readonly VisualElement cross, ammo, service, curtain;
        private readonly Label count, most, serviceText;
        private int shownRounds = -1, shownLeft = -1;
        private float shownSpread;
        private bool dark;

        public FootWidget(VisualElement root, GameDirector game)
        {
            director = game;
            cross = Box(root, 1, "crosshair");
            ammo = Box(root, 1, "ammo");
            count = Text(ammo, "ammo-count");
            most = Text(ammo, "ammo-most");
            service = Box(root, 1, "service");
            VisualElement icon = new VisualElement { pickingMode = PickingMode.Ignore };
            icon.style.width = 18f;
            icon.style.height = 20f;
            icon.style.marginRight = 8f;
            icon.generateVisualContent += DrawBag;
            service.Add(icon);
            serviceText = Text(service, "service-text");
            curtain = Box(root, root.childCount, "curtain");
            curtain.RemoveFromClassList("play-hud");
            curtain.style.display = DisplayStyle.None;
            cross.generateVisualContent += DrawCross;
        }

        private static VisualElement Box(VisualElement root, int at, string style)
        {
            VisualElement box = new VisualElement { pickingMode = PickingMode.Ignore };
            box.AddToClassList(style);
            box.AddToClassList("play-hud");
            root.Insert(at, box);
            return box;
        }

        private static Label Text(VisualElement parent, string style)
        {
            Label label = new Label { pickingMode = PickingMode.Ignore };
            label.AddToClassList(style);
            parent.Add(label);
            return label;
        }

        private static void Show(VisualElement element, bool on)
        {
            DisplayStyle wanted = on ? DisplayStyle.Flex : DisplayStyle.None;
            if (element.style.display != wanted) element.style.display = wanted;
        }

        public void Update()
        {
            bool armed = director.Gun != Item.None && !director.GameOver;
            Show(cross, armed);
            Show(ammo, armed);
            Show(service, director.ServiceLeft > 0 && !director.GameOver && !director.Indoors);
            if (shownLeft != director.ServiceLeft)
            {
                shownLeft = director.ServiceLeft;
                serviceText.text = "TRASH  " + (director.ServiceSize - shownLeft) + " / " + director.ServiceSize + "   NO NITRO";
            }
            bool black = director.Curtain > 0.001f;
            if (black || dark)
            {
                dark = black;
                Show(curtain, black);
                curtain.style.opacity = director.Curtain;
            }
            if (!armed) return;
            float loading = director.Reloading;
            int rounds = loading >= 0f ? -2 : director.RoundsLeft;
            if (rounds != shownRounds)
            {
                shownRounds = rounds;
                count.text = rounds < 0 ? "..." : rounds.ToString();
                most.text = "/ " + director.RoundsMost;
                count.style.color = rounds >= 0 && rounds * 4 <= director.RoundsMost ? new Color(1f, 0.42f, 0.36f) : new Color(0.98f, 0.99f, 1f);
            }
            float spread = director.Spread + (director.SinceHit < 0.2f ? 100f : 0f);
            if (Mathf.Abs(spread - shownSpread) < 0.05f) return;
            shownSpread = spread;
            cross.MarkDirtyRepaint();
        }

        private void DrawCross(MeshGenerationContext context)
        {
            Painter2D p = context.painter2D;
            Vector2 o = cross.contentRect.size * 0.5f;
            bool hit = director.SinceHit < 0.2f;
            float gap = 4f + director.Spread * 3f;
            for (int pass = 0; pass < 2; pass++)
            {
                p.strokeColor = pass == 0 ? new Color(0.03f, 0.05f, 0.08f) : hit ? new Color(1f, 0.38f, 0.3f) : Color.white;
                p.lineWidth = pass == 0 ? 4f : 2f;
                float more = pass == 0 ? 1f : 0f;
                foreach (Vector2 way in new[] { Vector2.up, Vector2.down, Vector2.left, Vector2.right })
                {
                    p.BeginPath();
                    p.MoveTo(o + way * (gap - more));
                    p.LineTo(o + way * (gap + 7f + more));
                    p.Stroke();
                }
            }
        }

        private static void DrawBag(MeshGenerationContext context)
        {
            Painter2D p = context.painter2D;
            p.fillColor = new Color(1f, 0.67f, 0.33f);
            p.BeginPath(); p.MoveTo(new Vector2(7f, 5f)); p.LineTo(new Vector2(11f, 5f)); p.LineTo(new Vector2(17f, 13f)); p.LineTo(new Vector2(15f, 20f)); p.LineTo(new Vector2(3f, 20f)); p.LineTo(new Vector2(1f, 13f)); p.ClosePath(); p.Fill();
            p.BeginPath(); p.MoveTo(new Vector2(8f, 4f)); p.LineTo(new Vector2(4f, 0f)); p.LineTo(new Vector2(14f, 0f)); p.LineTo(new Vector2(10f, 4f)); p.ClosePath(); p.Fill();
        }
    }
}
