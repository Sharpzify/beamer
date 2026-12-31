using UnityEngine;

namespace Beamer.UI
{
    /// <summary>The wanted star as a small picture: rounded points, a faint shadow and a quiet gradient, no rim. Drawn once, by distance.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // two pictures that are made again when they are gone
    internal static class StarArt
    {
        private const int Size = 128;
        private static Texture2D lit, empty;

        public static Texture2D Lit => lit != null ? lit : lit = Draw(true);
        public static Texture2D Empty => empty != null ? empty : empty = Draw(false);

        /// <summary>Distance to a five-pointed star, negative inside.</summary>
        private static float Star(Vector2 p, float radius, float inner)
        {
            Vector2 k1 = new Vector2(0.809016994f, -0.587785252f), k2 = new Vector2(-k1.x, k1.y);
            p.x = Mathf.Abs(p.x);
            p -= 2f * Mathf.Max(Vector2.Dot(k1, p), 0f) * k1;
            p -= 2f * Mathf.Max(Vector2.Dot(k2, p), 0f) * k2;
            p.x = Mathf.Abs(p.x);
            p.y -= radius;
            Vector2 ba = inner * new Vector2(-k1.y, k1.x) - Vector2.up;
            float h = Mathf.Clamp(Vector2.Dot(p, ba) / Vector2.Dot(ba, ba), 0f, radius);
            return (p - ba * h).magnitude * Mathf.Sign(p.y * ba.x - p.x * ba.y);
        }

        private static float[] rim;

        public static Vector2 Middle(Vector2 size) => new Vector2(size.x * 0.5f, size.y * 0.52f);

        /// <summary>Where the edge of the picture's star is, clockwise from the top, for a star of this size on the screen.</summary>
        public static Vector2 Rim(Vector2 size, float degrees)
        {
            if (rim == null)
            {
                rim = new float[90];
                for (int i = 0; i < rim.Length; i++)
                {
                    float angle = i * 4f * Mathf.Deg2Rad, far = 0f;
                    Vector2 way = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle));
                    while (far < 1f && Star(way * far, 0.6f, 0.52f) - 0.15f < 0f) far += 0.01f;
                    rim[i] = far;
                }
            }
            float at = Mathf.Repeat(degrees, 360f) / 4f;
            int low = (int)at % 90;
            float reach = Mathf.Lerp(rim[low], rim[(low + 1) % 90], at - (int)at), a = degrees * Mathf.Deg2Rad;
            return Middle(size) + new Vector2(Mathf.Sin(a) * size.x, -Mathf.Cos(a) * size.y) * (reach * 0.5f);
        }

        private static Color Over(Color under, Color over, float amount)
        {
            float a = over.a * Mathf.Clamp01(amount), all = a + under.a * (1f - a);
            if (all <= 0f) return Color.clear;
            Color mixed = (over * a + under * (under.a * (1f - a))) / all;
            mixed.a = all;
            return mixed;
        }

        private static Texture2D Draw(bool on)
        {
            Texture2D picture = new Texture2D(Size, Size, TextureFormat.RGBA32, true) { name = "Wanted Star", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, hideFlags = HideFlags.DontSave };
            Color32[] pixels = new Color32[Size * Size];
            const float soft = 1.2f / Size * 2f;
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    Vector2 p = new Vector2(x + 0.5f, y + 0.5f) / Size * 2f - Vector2.one;
                    p.y += 0.04f;
                    float d = Star(p, 0.6f, 0.52f) - 0.15f; // the rounding grows the shape
                    float shadow = Star(p + new Vector2(0f, 0.06f), 0.6f, 0.52f) - 0.15f;
                    Color c = new Color(0f, 0f, 0f, on ? 0.22f * Mathf.Pow(Mathf.Clamp01(1f - shadow / 0.14f), 2f) : 0f);
                    float up = Mathf.InverseLerp(-0.62f, 0.62f, p.y);
                    Color fill = on ? Color.Lerp(new Color(1f, 0.765f, 0.31f), new Color(1f, 0.85f, 0.46f), up) : new Color(0.04f, 0.06f, 0.09f, 0.6f); // the gold and the dark of the other widgets
                    pixels[y * Size + x] = Over(c, fill, 0.5f - d / soft);
                }
            picture.SetPixels32(pixels);
            picture.Apply(true, true);
            return picture;
        }
    }
}
