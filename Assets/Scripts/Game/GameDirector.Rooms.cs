using Beamer.Effects;
using Beamer.Input;
using Beamer.World;
using UnityEngine;

namespace Beamer.Game
{
    /// <summary>Everything that can be done inside a shop or Rico's garage. The rooms themselves come and go with <see cref="ShopFront"/>.</summary>
    public sealed partial class GameDirector
    {
        private ShopFront hall;

        /// <summary>On foot in a shop or in Rico's garage.</summary>
        public bool Indoors => hall != null;
        /// <summary>In a police station or a sheriff's office, where the officer at the desk sees everybody.</summary>
        public bool AtTheStation => hall != null && hall.Law;
        /// <summary>How dark the screen is, 0 to 1.</summary>
        public float Curtain { get; private set; }

        private System.Collections.IEnumerator Draw(float to)
        {
            while (!Mathf.Approximately(Curtain, to)) { Curtain = Mathf.MoveTowards(Curtain, to, Time.unscaledDeltaTime * 4f); yield return null; }
        }

        private void FindRoom()
        {
            ShopFront now = OnFoot ? ShopFront.At(walker.transform.position) : null;
            if (now == hall) return;
            if (now != null && hall == null && now.Model != "B_Chop" && !now.Law) CarAudio.Chime(); // the bell over the door
            hall = now;
            WorldMood.Indoors = now != null;
        }

        /// <summary>The counter and the shelves. True if there is something to do here.</summary>
        private bool Browse(Vector3 me)
        {
            float Away(Vector3 p) { p -= me; p.y = 0f; return p.magnitude; }
            bool counter = Away(hall.Counter) < 1.9f, shelf = false;
            foreach (Vector3 spot in hall.Shelves) shelf |= Away(hall.World(spot)) < 1.35f;
            if (!counter && !shelf) return false;
            if (hall.KeeperDown) { if (counter && !AtTheStation) Prompt = "Nobody is left behind the counter"; return counter; }
            if (AtTheStation)
            {
                if (police.Stars > 0 || police.Known) return false; // they have other plans
                if (ServiceLeft > 0) OfferToPay(); else Prompt = "Officer: no trouble today? Good. Drive carefully";
                return true;
            }
            Shop shop = shops.Find(s => s.Inside && (s.At - hall.transform.position).sqrMagnitude < 4f);
            if (shop == null)
            {
                string wish = Order == "C_Van" ? "van" : Order == "C_Hatch" ? "hatchback" : "sedan";
                Prompt = Garage.Borrowed != null ? "Rico: drive it in here and I will buy it" : "Rico: bring me a stolen car. A " + wish + " pays double today";
                return true;
            }
            if (Time.time < shop.ShutUntil) Prompt = "They want you to leave";
            else if (police.Stars > 0 && police.Spotted) Prompt = "Not while the police can see you";
            else if (shop.Guns && ServiceLeft > 0) Prompt = "No guns before your community service is done";
            else
            {
                Prompt = counter ? "Press E: buy something" : "Press E: look at the shelf";
                if (DriveInput.ActionPressed) Visit = shop;
            }
            return true;
        }
    }
}
