using UnityEngine;
using UnityEngine.SceneManagement;

namespace Beamer.Core
{
    /// <summary>Back to the first day: everything saved is deleted and the game starts over.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // reset by hand at start-up
    public static class FactoryReset
    {
        private static bool pending;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => pending = false;

        /// <summary>The old scene still saves things while it closes, so the deleting waits until the new one opens.</summary>
        public static void Begin()
        {
            pending = true;
            Time.timeScale = 1f;
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        public static void Finish()
        {
            if (!pending) return;
            pending = false;
            PlayerPrefs.DeleteAll();
            Beamer.Input.DriveInput.OnFoot = false;
            Beamer.World.WorldMood.Indoors = false;
            Beamer.World.TrafficCar.RushHour = false;
            GameSettings.Reload();
            Beamer.Game.Garage.Reload();
            Beamer.Game.Inventory.Reload();
            Beamer.Game.Profile.Load();
            PlayerPrefs.Save();
        }
    }
}
