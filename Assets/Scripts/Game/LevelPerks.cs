using UnityEngine;

namespace Beamer.Game
{
    /// <summary>
    /// What a level is good for besides opening cities: every new one pays points and makes one thing better for good,
    /// in turn gas, nitro, damage and tricks. Each of them can grow ten times.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // set again whenever the game is built
    public static class LevelPerks
    {
        private const int Kinds = 4, Most = 10;

        /// <summary>The level the player sees; the first one is 1.</summary>
        public static int Level { get; set; } = 1;

        private static int Steps(int kind, int level) => level < kind + 2 ? 0 : Mathf.Min(Most, (level - 2 - kind) / Kinds + 1);

        /// <summary>Gas burnt, compared with level 1.</summary>
        public static float Thirst => 1f / (1f + 0.05f * Steps(0, Level));
        /// <summary>How fast nitro comes back.</summary>
        public static float Nitro => 1f + 0.05f * Steps(1, Level);
        /// <summary>Damage the car takes.</summary>
        public static float Damage => 1f - 0.03f * Steps(2, Level);
        /// <summary>Points for tricks.</summary>
        public static float Tricks => 1f + 0.02f * Steps(3, Level);

        /// <summary>Points paid once for reaching a level.</summary>
        public static int Gift(int level) => 250 * level;

        /// <summary>What gets better with this level, or nothing once it is all at its best.</summary>
        public static string Gain(int level)
        {
            int kind = (level - 2) % Kinds;
            if (level < 2 || (level - 2) / Kinds >= Most) return "";
            return kind == 0 ? "gas lasts 5% longer" : kind == 1 ? "nitro refills 5% faster" : kind == 2 ? "3% less damage" : "2% more trick points";
        }

        /// <summary>Everything gained so far, in a few words.</summary>
        public static string Summary(int level)
        {
            string text = "";
            void Add(int kind, int percent, string sign, string what) { int all = Steps(kind, level) * percent; if (all > 0) text += (text.Length > 0 ? ", " : "") + sign + all + "% " + what; }
            Add(0, 5, "+", "gas");
            Add(1, 5, "+", "nitro");
            Add(2, 3, "-", "damage");
            Add(3, 2, "+", "trick points");
            return text;
        }
    }
}
