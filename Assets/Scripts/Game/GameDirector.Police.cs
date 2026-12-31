using System.Collections.Generic;
using Beamer.Effects;
using UnityEngine;

namespace Beamer.Game
{
    /// <summary>What the police mean for the score, and the arrest.</summary>
    public sealed partial class GameDirector
    {
        private Police police;
        public Police Police => police;
        /// <summary>The game is over because of an arrest, not an explosion.</summary>
        public bool Busted { get; private set; }
        /// <summary>Points taken as bail.</summary>
        public int Bail { get; private set; }
        public int ArrestStars { get; private set; }
        public readonly List<string> Charges = new List<string>();

        private void PreparePolice()
        {
            police = new GameObject("Police").AddComponent<Police>();
            police.Initialize(this, car, damage);
        }

        public void PoliceNews(string title, string detail, bool first)
        {
            if (first) CarAudio.Beep();
            ShowBanner(title, detail, 3.2f, first ? Say.Now : Say.Normal, "police");
        }

        public void PoliceScore(string label, float points) => AddToChain(label, points, true);

        public void PoliceEscaped(int stars, float seconds)
        {
            int points = stars == 1 ? 500 : stars == 2 ? 1500 : 4000;
            AddToChain("ESCAPED", points, true);
            ShowBanner("YOU LOST THEM", FormatTime(seconds) + " on the run   +" + Mathf.RoundToInt(points * Pay).ToString("N0"), 3.2f, Say.Normal, "police", stars, null, CarAudio.Fanfare);
        }

        /// <summary>A ticket was written: why, what it cost, and the how many-th in a row it is.</summary>
        public event System.Action<string, int, int> Ticketed;

        /// <summary>Something small: a few points and they let the player go. The slip itself is drawn by TicketWidget.</summary>
        public void Ticket(string why, int count)
        {
            int price = Mathf.Min(50, Wallet);
            if (price > 0) Spend(price);
            Ticketed?.Invoke(why, price, count);
        }

        /// <summary>Handcuffs. The car stays where it is, the officers stand around it, and it costs points.</summary>
        public void Arrest()
        {
            if (GameOver) return;
            ArrestStars = police.Stars;
            Charges.Clear();
            foreach (KeyValuePair<string, int> crime in police.Crimes) Charges.Add(crime.Key + "   x" + crime.Value);
            string top = Beamer.Core.GameSettings.Metric ? Mathf.RoundToInt(police.TopChaseSpeed * 3.6f) + " km/h" : Mathf.RoundToInt(police.TopChaseSpeed * 2.237f) + " mph";
            Charges.Add("Chase   " + FormatTime(police.ChaseSeconds) + ", up to " + top);
            GameOver = Busted = true;
            GameOverTime = 0f;
            BankChain();
            Bail = Mathf.Min(Wallet, Mathf.Max(ArrestStars * 125, Mathf.RoundToInt(Wallet * 0.025f * ArrestStars / 25f) * 25));
            if (Bail > 0) Spend(Bail);
            SaveExploration();
            PlayerPrefs.Save();
            Prompt = "";
            HushMessages();
            guideToRico = false;
            ClearWaypoint(); // whatever they were on the way to, it is over
            car.HoldBrakes = true;
            if (OnFoot) { walker.Held = walker.Caught = true; }
            PutGunAway();
            if (Inventory.LoseLoot(ArrestStars >= 2)) Charges.Add(ArrestStars >= 2 ? "Guns and stolen things   taken away" : "Stolen things   taken away");
            hitStop = 0f;
            Time.timeScale = 1f;
            chaseCamera.WatchArrest(car.Place);
            CarAudio.Thunk(0.9f);
            foreach (EventStart start in starts) start.Beacon.SetActive(false);
        }
    }
}
