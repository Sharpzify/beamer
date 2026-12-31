using System;
using Beamer.World;
using UnityEngine;

namespace Beamer.Game
{
    /// <summary>The person behind the wheel: a name and a look, remembered between sessions.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // reset by hand at start-up
    public static class Profile
    {
        private const string Prefix = "beamer.me.";
        public static Look Look;
        public static string Name { get; private set; }
        /// <summary>False until the player has made somebody.</summary>
        public static bool Made { get; private set; }
        public static event Action Changed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            Changed = null;
            Load();
        }

        public static void Load()
        {
            Made = PlayerPrefs.GetInt(Prefix + "made", 0) == 1;
            Name = PlayerPrefs.GetString(Prefix + "name", "");
            Look = new Look
            {
                Skin = Get("skin", 1, Figure.Skins), Hair = Get("hair", 1, Figure.Hairs.Length), HairColor = Get("haircolor", 1, Figure.HairColors),
                Shirt = Get("shirt", 1, Figure.Shirts), Trousers = Get("trousers", 0, Figure.TrouserColors), Extra = Get("extra", 0, Figure.Extras.Length)
            };
        }

        private static int Get(string key, int standard, int count) => Mathf.Clamp(PlayerPrefs.GetInt(Prefix + key, standard), 0, count - 1);

        public static void Save(Look look, string name)
        {
            Look = look;
            Name = name.Trim();
            Made = true;
            PlayerPrefs.SetInt(Prefix + "made", 1);
            PlayerPrefs.SetString(Prefix + "name", Name);
            PlayerPrefs.SetInt(Prefix + "skin", look.Skin);
            PlayerPrefs.SetInt(Prefix + "hair", look.Hair);
            PlayerPrefs.SetInt(Prefix + "haircolor", look.HairColor);
            PlayerPrefs.SetInt(Prefix + "shirt", look.Shirt);
            PlayerPrefs.SetInt(Prefix + "trousers", look.Trousers);
            PlayerPrefs.SetInt(Prefix + "extra", look.Extra);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }
    }
}
