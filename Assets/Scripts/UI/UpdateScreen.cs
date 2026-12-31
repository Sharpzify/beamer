using Beamer.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace Beamer.UI
{
    /// <summary>
    /// Everything around an update: the neon glow of its button, the screen while it loads, which also says that the game
    /// restarts by itself, and a short note about what is new the first time the new version runs.
    /// </summary>
    public sealed class UpdateScreen
    {
        private const string SeenKey = "beamer.version";
        private const int Size = 96, Reach = 22; // the glow picture, and how far it shines beyond the button

        private readonly GameUpdate updater;
        private readonly VisualElement sheet, bar, glow, barGlow;
        private readonly Label title, percent, text;
        private readonly Texture2D shine;
        private VisualElement note;
        private int shownPercent = -1;
        private GameUpdate.Step shown = GameUpdate.Step.Checking;

        /// <summary>One of its screens is up, so the menu below must not react.</summary>
        public bool Open => updater.Busy || note != null;

        public UpdateScreen(VisualElement menu, Button button, GameUpdate updates)
        {
            updater = updates;
            shine = Shine();
            glow = Glow(button);

            sheet = Box(menu, "update-sheet");
            VisualElement card = Box(sheet, "update-card");
            Glow(card).style.opacity = 0.7f;
            title = Text(card, "", "update-title");
            percent = Text(card, "", "update-percent");
            VisualElement track = Box(card, "update-track");
            barGlow = Glow(track);
            bar = Box(track, "update-bar");
            text = Text(card, "", "update-text");
            Text(card, "The game closes and starts again by itself.\nThis can take 30 seconds. Please wait!", "update-wait");
            sheet.style.display = DisplayStyle.None;
            ShowNote(menu);
        }

        public void Dispose() => Object.Destroy(shine);

        public void Update()
        {
            float time = Time.unscaledTime, beat = 0.5f + 0.5f * Mathf.Sin(time * 2.6f);
            bool ready = updater.CanPress;
            glow.style.display = ready ? DisplayStyle.Flex : DisplayStyle.None;
            if (ready)
            {
                glow.style.opacity = Mathf.Lerp(0.55f, 1f, beat);
                glow.style.unityBackgroundImageTintColor = Color.Lerp(new Color(0.1f, 0.95f, 1f), new Color(1f, 0.2f, 0.85f), 0.5f + 0.5f * Mathf.Sin(time * 0.9f));
            }
            if (shown != updater.Now)
            {
                shown = updater.Now;
                shownPercent = -1;
                sheet.style.display = updater.Busy ? DisplayStyle.Flex : DisplayStyle.None;
                sheet.BringToFront();
                title.text = shown == GameUpdate.Step.Restarting ? "RESTARTING..." : "UPDATING TO V" + updater.Next;
                text.text = shown == GameUpdate.Step.Downloading ? "Downloading" : shown == GameUpdate.Step.Unpacking ? "Installing" : "See you in a moment!";
            }
            if (!updater.Busy) return;
            barGlow.style.opacity = Mathf.Lerp(0.5f, 1f, beat);
            int now = Mathf.RoundToInt(updater.Progress * 100f);
            if (now == shownPercent) return;
            shownPercent = now;
            percent.text = now + "%";
            bar.style.width = Length.Percent(now);
        }

        /// <summary>Only after an update: somebody who plays for the first time has nothing to compare it with.</summary>
        private void ShowNote(VisualElement menu)
        {
            string last = PlayerPrefs.GetString(SeenKey, "");
            if (last == Application.version) return;
            PlayerPrefs.SetString(SeenKey, Application.version);
            PlayerPrefs.Save();
            TextAsset news = Resources.Load<TextAsset>("UI/WhatsNew");
            if (last.Length == 0 && !Beamer.Game.Profile.Made || news == null || news.text.Trim().Length == 0) return;
            note = Box(menu, "update-sheet");
            VisualElement card = Box(note, "update-card");
            Glow(card).style.opacity = 0.7f;
            Text(card, "UPDATED TO V" + Application.version, "update-title");
            Text(card, "What is new", "update-text");
            foreach (string line in news.text.Split('\n'))
                if (line.Trim().Length > 0) Text(card, "\u2022  " + line.Trim().TrimStart('-', ' '), "update-line");
            Button close = new Button(CloseNote) { text = "Let's go!", name = "update-close" };
            close.AddToClassList("update-close");
            card.Add(close);
        }

        public void CloseNote()
        {
            if (note == null) return;
            note.RemoveFromHierarchy();
            note = null;
        }

        private static VisualElement Box(VisualElement parent, string style)
        {
            VisualElement box = new VisualElement();
            box.AddToClassList(style);
            parent.Add(box);
            return box;
        }

        private static Label Text(VisualElement parent, string words, string style)
        {
            Label label = new Label(words) { pickingMode = PickingMode.Ignore };
            label.AddToClassList(style);
            parent.Add(label);
            return label;
        }

        private VisualElement Glow(VisualElement on)
        {
            VisualElement light = Box(on, "update-glow");
            light.pickingMode = PickingMode.Ignore;
            light.style.left = light.style.right = light.style.top = light.style.bottom = -Reach;
            light.style.backgroundImage = Background.FromTexture2D(shine);
            light.style.unityBackgroundImageTintColor = new Color(0.1f, 0.95f, 1f);
            light.style.unitySliceLeft = light.style.unitySliceRight = light.style.unitySliceTop = light.style.unitySliceBottom = Size / 2 - 2;
            return light;
        }

        /// <summary>A soft ring of light around a rounded box, bright at its edge. Stretched in the middle, so it fits any size.</summary>
        private static Texture2D Shine()
        {
            Texture2D picture = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { name = "Neon", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            Color[] pixels = new Color[Size * Size];
            const float corner = 12f, half = Size * 0.5f - Reach - corner;
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    float dx = Mathf.Max(0f, Mathf.Abs(x + 0.5f - Size * 0.5f) - half), dy = Mathf.Max(0f, Mathf.Abs(y + 0.5f - Size * 0.5f) - half);
                    float away = Mathf.Sqrt(dx * dx + dy * dy) - corner; // below 0 inside the box
                    float light = away < 0f ? Mathf.Exp(away * 0.3f) * 0.5f : Mathf.Pow(Mathf.Clamp01(1f - away / Reach), 2.4f) * 0.75f;
                    pixels[y * Size + x] = new Color(1f, 1f, 1f, light);
                }
            picture.SetPixels(pixels);
            picture.Apply(false, true);
            return picture;
        }
    }
}
