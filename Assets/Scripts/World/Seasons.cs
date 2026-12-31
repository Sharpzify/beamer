using UnityEngine;

namespace Beamer.World
{
    public enum Season { Spring, Summer, Autumn, Winter }

    /// <summary>Repaints the shared palette, so grass and leaves of the whole world follow the season without touching a single model.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // reset by hand when a session starts
    public static class Seasons
    {
        private static Texture2D painted, glow;
        private static Color32[] original;
        private static int width, height;
        private static readonly int BaseMap = Shader.PropertyToID("_BaseMap"), EmissionMap = Shader.PropertyToID("_EmissionMap"), Emission = Shader.PropertyToID("_EmissionColor");

        public static Season Now { get; private set; } = Season.Summer;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { painted = glow = null; original = null; Now = Season.Summer; }

        public static void Apply(Season season)
        {
            if (CityKit.Palette != null && CityKit.Palette.GetTexture(BaseMap) != painted) Prepare(); // a new scene has new materials
            if (painted == null) return;
            Now = season;
            Color32[] cells = (Color32[])original.Clone();
            for (int row = 0; row < height; row++)
            {
                Tint(cells, (int)Swatch.Grass, row, season, false);
                Tint(cells, (int)Swatch.Leaf, row, season, true);
                Tint(cells, (int)Swatch.Leaf2, row, season, true);
            }
            foreach (Swatch moss in new[] { Swatch.Moss, Swatch.MossDark }) Tint(cells, (int)moss % 32, (int)moss / 32, season, false);
            if (season == Season.Winter)
                foreach (Swatch pine in new[] { Swatch.Pine, Swatch.PineLight })
                {
                    int at = (int)pine / 32 * width + (int)pine % 32;
                    cells[at] = Color.Lerp(cells[at], new Color(0.88f, 0.93f, 0.98f), pine == Swatch.Pine ? 0.3f : 0.62f);
                }
            painted.SetPixels32(cells);
            painted.Apply(false);
        }

        private static void Tint(Color32[] cells, int column, int row, Season season, bool leaf)
        {
            int at = row * width + column;
            Color was = cells[at], now = was;
            switch (season)
            {
                case Season.Spring:
                    now = leaf ? row % 4 == 1 ? new Color(0.96f, 0.66f, 0.78f) : row % 4 == 3 ? new Color(0.99f, 0.85f, 0.9f) : Color.Lerp(was, new Color(0.55f, 0.83f, 0.33f), 0.6f) : Color.Lerp(was, new Color(0.47f, 0.77f, 0.33f), 0.65f);
                    break;
                case Season.Autumn:
                    now = leaf ? Autumn[(row + column) % Autumn.Length] : Color.Lerp(was, new Color(0.7f, 0.62f, 0.3f), 0.7f);
                    break;
                case Season.Winter:
                    now = Color.Lerp(was, leaf ? new Color(0.84f, 0.9f, 0.95f) : new Color(0.9f, 0.94f, 0.98f), leaf ? 0.72f : 0.93f);
                    break;
            }
            cells[at] = now;
        }

        private static readonly Color[] Autumn = { new Color(0.86f, 0.53f, 0.17f), new Color(0.78f, 0.29f, 0.16f), new Color(0.9f, 0.7f, 0.22f), new Color(0.7f, 0.36f, 0.15f), new Color(0.93f, 0.6f, 0.2f) };

        /// <summary>The picture file cannot be read directly, so it goes through the graphics card once.</summary>
        private static void Prepare()
        {
            Texture source = CityKit.Palette != null ? CityKit.Palette.GetTexture(BaseMap) : null;
            if (source == null) return;
            width = source.width;
            height = source.height;
            RenderTexture copy = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB), before = RenderTexture.active;
            Graphics.Blit(source, copy);
            RenderTexture.active = copy;
            painted = new Texture2D(width, height, TextureFormat.RGBA32, false) { name = "Season Palette", filterMode = FilterMode.Point, wrapMode = source.wrapMode };
            painted.ReadPixels(new Rect(0f, 0f, width, height), 0, 0);
            painted.Apply(false);
            RenderTexture.active = before;
            RenderTexture.ReleaseTemporary(copy);
            original = painted.GetPixels32();
            // Only windows with somebody at home shine at night.
            glow = new Texture2D(width, height, TextureFormat.RGBA32, false) { name = "Window Glow", filterMode = FilterMode.Point, wrapMode = source.wrapMode };
            Color32[] dark = new Color32[width * height];
            for (int i = 0; i < dark.Length; i++) dark[i] = i % width == (int)Swatch.GlassLit ? new Color32(255, 205, 120, 255) : i % width == (int)Swatch.HeadLight ? new Color32(255, 240, 200, 255) : new Color32(0, 0, 0, 255);
            glow.SetPixels32(dark);
            glow.Apply(false);
            foreach (Material material in CityKit.PaletteMaterials)
            {
                material.SetTexture(BaseMap, painted);
                if (material != CityKit.Palette) continue;
                material.SetTexture(EmissionMap, glow);
                material.EnableKeyword("_EMISSION");
            }
        }

        /// <summary>0 by day, 1 at night.</summary>
        public static void LightWindows(float strength)
        {
            if (glow != null) CityKit.Palette.SetColor(Emission, new Color(strength, strength, strength) * 1.1f);
        }
    }
}
