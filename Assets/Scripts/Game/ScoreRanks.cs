namespace Beamer.Game
{
    /// <summary>Titles for the most points the player ever had at once. Spending points does not take one away. Levels are something else, see LevelPerks.</summary>
    public static class ScoreRanks
    {
        private static readonly string[] Names =
        {
            "NEW IN TOWN", "LEARNER", "STREET RACER", "TROUBLEMAKER", "MENACE", "PUBLIC ENEMY", "CITY LEGEND", "UNSTOPPABLE",
            "MILLIONAIRE", "ROAD KING", "SUPERSTAR", "MASTERMIND", "MYTH", "BEAMER GOD"
        };
        private static readonly int[] From =
            { 0, 3000, 10000, 25000, 50000, 100000, 250000, 500000, 1000000, 2500000, 5000000, 10000000, 25000000, 100000000 };

        public static int IndexOf(int points)
        {
            int rank = 0;
            while (rank + 1 < From.Length && points >= From[rank + 1]) rank++;
            return rank;
        }

        public static string Name(int rank) => Names[rank];
        /// <summary>Points where the next title starts, or 0 at the top.</summary>
        public static int NextAt(int rank) => rank + 1 < From.Length ? From[rank + 1] : 0;
    }
}
