namespace Beamer.Game
{
    /// <summary>Titles you earn with your score during one run.</summary>
    public static class ScoreRanks
    {
        private static readonly string[] Names =
            { "ROOKIE", "STREET RACER", "TROUBLEMAKER", "MENACE", "PUBLIC ENEMY", "CITY LEGEND", "UNSTOPPABLE" };
        private static readonly int[] From = { 0, 2500, 7500, 15000, 30000, 60000, 120000 };

        public static int IndexOf(int score)
        {
            int rank = 0;
            while (rank + 1 < From.Length && score >= From[rank + 1]) rank++;
            return rank;
        }

        public static string Name(int rank) => Names[rank];
        /// <summary>Points where the next title starts, or 0 at the top.</summary>
        public static int NextAt(int rank) => rank + 1 < From.Length ? From[rank + 1] : 0;

        /// <summary>How far the score is on the way to the next title, 0 to 1.</summary>
        public static float Progress(float score, int rank)
        {
            int next = NextAt(rank);
            return next == 0 ? 1f : UnityEngine.Mathf.Clamp01((score - From[rank]) / (next - From[rank]));
        }
    }
}
