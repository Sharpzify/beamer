using Beamer.Effects;
using Beamer.Input;
using Beamer.World;
using UnityEngine;

namespace Beamer.Game
{
    /// <summary>What stolen cars are good for: Rico in the city and the gun shop in the desert pay for them, and every day one kind is worth double.</summary>
    public sealed partial class GameDirector
    {
        private const string SoldKey = "beamer.carsSold", ToldKey = "beamer.chopTold";
        private static readonly string[] Orders = { "C_Sedan", "C_Hatch", "C_Van" };
        private Vector3 ricoAt, desertAt;
        private bool desertBuys;

        public Vector3 Rico => ricoAt;
        /// <summary>The kind of car that Rico pays double for today.</summary>
        public string Order => Orders[(Mathf.FloorToInt(WorldMood.Current != null ? WorldMood.Current.Clock / 24f : 0f) % 3 + 3) % 3];

        private void PrepareChop()
        {
            ricoAt = CityBuilder.Special("B_Chop", out Vector3 front) + front * 11f;
            foreach (WildHouse house in WorldMap.Houses) if (house.Model == "W_Guns") { desertAt = house.Position + Quaternion.Euler(0f, house.Yaw, 0f) * new Vector3(0f, 0f, 10f); desertBuys = true; }
        }

        private static bool PoliceKind(CarSpec spec) => spec.Name == "POLICE CAR" || spec.Name == "SWAT VAN";

        /// <summary>What they pay for a stolen car as it is now.</summary>
        public int WorthOf(CarSpec spec, float health)
        {
            float worth = spec.Name == "SWAT VAN" ? 6000f : spec.Name == "POLICE CAR" ? 3500f : spec.Kind == "C_Van" ? 1300f : spec.Kind == "C_Hatch" ? 700f : 900f;
            if (!PoliceKind(spec) && spec.Kind == Order) worth *= 2f;
            worth *= 1f + Mathf.Min(0.5f, PlayerPrefs.GetInt(SoldKey, 0) * 0.05f);
            return Mathf.RoundToInt(worth * Mathf.Lerp(0.35f, 1f, health) / 10f) * 10;
        }

        private void TellWorth(CarSpec spec, float health)
        {
            int told = PlayerPrefs.GetInt(ToldKey, 0);
            bool order = !PoliceKind(spec) && spec.Kind == Order;
            ShowBanner(spec.Name + (order ? "   WANTED TODAY" : ""), "Rico pays " + WorthOf(spec, health).ToString("N0") + " points. Keep it in one piece" + (told < 3 ? ", his garage is on your map." : "."), 3.6f, Say.Normal, "worth");
            if (told >= 3 || HasTarget || Waypoint.HasValue) return;
            PlayerPrefs.SetInt(ToldKey, told + 1);
            SetWaypoint(ricoAt, "Rico's garage");
            guideToRico = true;
        }

        /// <summary>The marker at Rico's was set by the game and not by the player.</summary>
        private bool guideToRico;

        private void UpdateChop()
        {
            // No stolen car any more, sold or taken away by the police: nothing to do at Rico's.
            if (guideToRico && Garage.Borrowed == null) { guideToRico = false; ClearWaypoint(); }
            if (OnFoot || Garage.Borrowed == null || Current != Activity.None || changing) return;
            Vector3 me = car.Place;
            ShopFront hall = ShopFront.At(car.transform.position);
            bool city = (me - ricoAt).sqrMagnitude < 9f * 9f || hall != null && hall.Model == "B_Chop", desert = desertBuys && (me - desertAt).sqrMagnitude < 9f * 9f;
            if (!city && !desert) return;
            if (police.Stars > 0) { Prompt = "Not with the police behind you!"; return; }
            if (car.Body.linearVelocity.sqrMagnitude > 9f) { Prompt = "Stop here to sell the car"; return; }
            int worth = WorthOf(Garage.Borrowed, car.Health);
            Prompt = "Press E: sell the " + Garage.Borrowed.Name.ToLowerInvariant() + " for " + worth.ToString("N0") + " points";
            if (!DriveInput.ActionPressed) return;
            string sold = Garage.Borrowed.Name;
            ReturnOwnCar();
            if (!Garage.Testing) { Earn(worth); PlayerPrefs.SetInt(SoldKey, PlayerPrefs.GetInt(SoldKey, 0) + 1); }
            CarAudio.Fanfare();
            int bonus = Mathf.Min(50, PlayerPrefs.GetInt(SoldKey, 0) * 5);
            ShowBanner("SOLD   +" + worth.ToString("N0"), "The " + sold.ToLowerInvariant() + " is gone and your own car is here. " + (bonus < 50 ? "Rico likes you: +" + bonus + "% next time." : "You are his best customer."), 4.5f, Say.Now);
        }

        /// <summary>The stolen car goes away and the own one stands in its place, as it was left.</summary>
        private void ReturnOwnCar()
        {
            LeftCar mine = null;
            foreach (LeftCar left in leftCars) if (left != null && left.Mine) mine = left;
            Vector3 at = car.transform.position;
            Quaternion turn = car.transform.rotation;
            float health = mine != null ? Mathf.Max(0.3f, mine.Health) : 1f, fuel = mine != null ? Mathf.Max(0.3f, mine.Fuel) : 1f;
            Beamer.Vehicle.CarDamage.Scars scars = mine?.Scars;
            if (mine != null) { leftCars.Remove(mine); mine.gameObject.SetActive(false); Destroy(mine.gameObject); }
            Garage.Borrow(null);
            Beamer.Vehicle.CarBuilder.Fit(car, damage, car.GetComponent<CarEffects>(), true);
            PlaceRoofSign();
            car.Become(at + Vector3.up * 0.25f, turn, health, fuel);
            if (scars != null) damage.GiveBack(scars);
        }
    }
}
