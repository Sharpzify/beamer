using UnityEngine;

namespace Beamer.World
{
    /// <summary>Block letters as geometry, for doors, roofs and signs. Capital letters and digits, five by five.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // only constants
    public static class PixelText
    {
        private const string Order = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
        private static readonly string[] Shapes =
        {
            ".###.#...#######...##...#", "####.#...#####.#...#####.", ".#####....#....#.....####", "####.#...##...##...#####.", "######....####.#....#####", "######....####.#....#....",
            ".#####....#..###...#.####", "#...##...#######...##...#", "#####..#....#....#..#####", "..###...#....#.#..#..##..", "#...##..#.###..#..#.#...#", "#....#....#....#....#####",
            "#...###.###.#.##...##...#", "#...###..##.#.##..###...#", ".###.#...##...##...#.###.", "####.#...#####.#....#....", ".###.#...##.#.##..#..##.#", "####.#...#####.#..#.#...#",
            ".#####.....###.....#####.", "#####..#....#....#....#..", "#...##...##...##...#.###.", "#...##...##...#.#.#...#..", "#...##...##.#.###.###...#", "#...#.#.#...#...#.#.#...#",
            "#...#.#.#...#....#....#..", "#####...#...#...#...#####",
            ".###.#..###.#.###..#.###.", "..#...##....#....#...###.", "####.....#.###.#....#####", "####.....#.###.....#####.", "#...##...#.####....#....#", "######....####.....#####.",
            ".###.#....####.#...#.###.", "#####...#...#...#....#...", ".###.#...#.###.#...#.###.", ".###.#...#.####....#.###."
        };

        /// <summary>Whether a letter has a dot at this place, counted from its upper left corner.</summary>
        internal static bool Dot(char letter, int column, int row)
        {
            int index = Order.IndexOf(char.ToUpperInvariant(letter));
            return index >= 0 && Shapes[index][row * 5 + column] == '#';
        }

        /// <summary>How wide a text of this height becomes.</summary>
        public static float Width(string text, float height) => (text.Length * 6 - 1) * height / 5f;

        /// <summary>Writes centred on a point. Right and up are seen by the reader.</summary>
        public static void Write(ChunkBuilder into, string text, Vector3 centre, Vector3 right, Vector3 up, float height, int color)
        {
            float dot = height / 5f;
            Vector3 start = centre - right * (Width(text, height) * 0.5f) + up * (height * 0.5f);
            for (int n = 0; n < text.Length; n++)
            {
                int index = Order.IndexOf(char.ToUpperInvariant(text[n]));
                if (index < 0) continue;
                for (int row = 0; row < 5; row++)
                    for (int x = 0; x < 5; x++)
                    {
                        if (Shapes[index][row * 5 + x] != '#') continue;
                        int end = x;
                        while (end < 4 && Shapes[index][row * 5 + end + 1] == '#') end++;
                        Vector3 a = start + right * ((n * 6 + x) * dot) - up * (row * dot), b = right * ((end - x + 1) * dot), c = -up * dot;
                        into.Quad(a, a + b, a + b + c, a + c, (Swatch)color);
                        x = end;
                    }
            }
        }
    }
}
