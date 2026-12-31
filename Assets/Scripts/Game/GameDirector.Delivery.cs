using System.Collections.Generic;
using Beamer.Effects;
using Beamer.World;
using UnityEngine;

namespace Beamer.Game
{
    /// <summary>
    /// The pizza job: five addresses, each with its own clock. Crashes and hard landings wreck the pizza,
    /// and the star rating mixes how fast it came with what state it is in.
    /// </summary>
    public sealed partial class GameDirector
    {
        private const string BestTipsKey = "beamer.bestTips";
        private const int StopCount = 5;
        private const float HandoverSeconds = 0.7f;

        private static readonly string[] Praise = { "Still sizzling!", "Best pizza in town!", "Wow, that was quick!", "Keep the change!" };
        private static readonly string[] Fine = { "Thanks, looks good.", "Not bad at all.", "Dinner is saved." };
        private static readonly string[] Grumble = { "Is this... a calzone?", "It slid to one side.", "I ordered it warm.", "Did you drift with this?" };

        private readonly List<Address> stops = new List<Address>();
        private readonly Customer[] customers = new Customer[2];
        private GameObject roofSign, doorBeacon;
        private int stop, tips, stars, streak;
        private float stopSeconds, handover;

        /// <summary>1 is perfect, 0 is all over the box.</summary>
        public float PizzaCondition { get; private set; }

        private void CreateDeliveryObjects()
        {
            for (int i = 0; i < customers.Length; i++) customers[i] = Customer.Create(car.transform, transform);
            roofSign = CityKit.Spawn("S_PizzaSign", 0, Vector3.zero, Quaternion.identity, car.transform);
            PlaceRoofSign();
            roofSign.transform.localScale = Vector3.one * 1.25f;
            roofSign.SetActive(false);
            doorBeacon = MissionMarker.Create(transform, "Delivery", "M_Pizza", Vector3.zero, 4.5f, 4.4f, 0.95f, 30f, new Color(1f, 0.5f, 0.12f));
            doorBeacon.SetActive(false);
            CreateTwistObjects();
        }

        private void PlaceRoofSign() => roofSign.transform.SetLocalPositionAndRotation(new Vector3(0f, RoofHeight(), -0.35f), Quaternion.Euler(0f, 90f, 0f));

        private float RoofHeight()
        {
            float top = 1.2f;
            foreach (MeshRenderer part in car.GetComponentsInChildren<MeshRenderer>())
                if (part.name.Contains("Cabin")) top = car.transform.InverseTransformPoint(new Vector3(part.bounds.center.x, part.bounds.max.y, part.bounds.center.z)).y;
            return top - 0.02f;
        }

        private void BeginDelivery()
        {
            stops.Clear();
            Vector3 from = CityBuilder.Pizzeria;
            for (int i = 0; i < StopCount; i++)
            {
                Address next = PickAddress(from, i == 2 || i == 4);
                stops.Add(next);
                from = next.Stop;
            }
            stop = tips = stars = streak = 0;
            roofSign.SetActive(true);
            ShuffleTwists();
            NextPizza(CityBuilder.Pizzeria);
        }

        private Address PickAddress(Vector3 from, bool country)
        {
            // Widen the search until something fits, so this always finds an address.
            List<Address> fits = new List<Address>();
            for (float reach = 330f; fits.Count == 0; reach += 150f)
                foreach (Address address in CityBuilder.Addresses)
                {
                    float distance = Blocks(from, address.Stop);
                    if (distance < 110f || distance > reach || (reach < 700f && address.Country != country)) continue;
                    if (!stops.Exists(s => s.Name == address.Name)) fits.Add(address);
                }
            return fits[UnityEngine.Random.Range(0, fits.Count)];
        }

        /// <summary>Driving distance along the grid.</summary>
        private static float Blocks(Vector3 a, Vector3 b) => Mathf.Abs(a.x - b.x) + Mathf.Abs(a.z - b.z);

        private void NextPizza(Vector3 from)
        {
            Address address = stops[stop];
            float distance = Blocks(from, address.Stop) * (address.Country ? 1.2f : 1f);
            // Later stops leave a little less slack.
            stopSeconds = 9f + distance / Mathf.Lerp(13f, 15.5f, stop / (StopCount - 1f));
            ActivityTime = stopSeconds;
            PizzaCondition = 1f;
            handover = 0f;
            lastCount = -1;
            doorBeacon.SetActive(true);
            doorBeacon.transform.position = address.Stop;
            customers[stop % 2].Wait(address.Door, stop * 3 + address.Name.Length);
            PrepareTwist();
            ActivityInfo = stopInfo = "STOP " + (stop + 1) + " / " + StopCount + "   " + address.Name.ToUpperInvariant();
        }

        private void ShakePizza(float amount)
        {
            if (Current == Activity.Delivery && !CountingDown) PizzaCondition = Mathf.Clamp01(PizzaCondition - amount);
        }

        private void UpdateDelivery(float dt)
        {
            ActivityTime -= dt;
            TickClock();
            if (PizzaCondition <= 0f) { LoseStop("PIZZA RUINED", "That is more of a soup now."); return; }
            if (ActivityTime <= 0f) { LoseStop("TOO LATE", "They ordered burgers instead."); return; }

            UpdateTwist(dt);
            ActivityInfo = stopInfo + TwistInfo();
            Vector3 offset = car.transform.position - Target;
            offset.y = 0f;
            if (offset.sqrMagnitude > 6f * 6f) { handover = 0f; return; }
            if (Mathf.Abs(car.Speed) > 2.5f) { Prompt = "Stop here to hand over the pizza"; handover = 0f; return; }
            handover += dt;
            Prompt = "Handing over the pizza...";
            if (handover >= HandoverSeconds) Deliver();
        }

        private void Deliver()
        {
            float quick = Mathf.Clamp01(ActivityTime / (stopSeconds * 0.35f));
            int rating = Mathf.Clamp(Mathf.RoundToInt(1f + 4f * (quick * 0.5f + PizzaCondition * 0.5f)), 1, 5);
            streak = rating >= 4 ? streak + 1 : 0;
            int tip = Mathf.RoundToInt((3f + stopSeconds * 0.25f) * rating / 5f) + Mathf.Max(0, streak - 1) * 2;
            bool doubled = twist == Twist.DoubleTip && twistStarted && ActivityTime >= doubleUntil;
            if (doubled) tip *= 2;
            tips += tip;
            stars += rating;
            Score += rating * 150;
            Earn(rating * 150);
            Banked?.Invoke(rating * 150);
            car.AddNitro(0.1f + rating * 0.06f);
            CarAudio.Fanfare();
            string[] lines = rating >= 5 ? Praise : rating >= 3 ? Fine : Grumble;
            ShowBanner((doubled ? "DOUBLE  +$" : "+$") + tip + " TIP", "\"" + lines[UnityEngine.Random.Range(0, lines.Length)] + "\""
                + (streak > 1 ? "   Happy streak x" + streak : ""), 3.2f, Say.Normal, null, rating);
            customers[stop % 2].Leave(true);
            Advance();
        }

        private void LoseStop(string title, string detail)
        {
            streak = 0;
            CarAudio.Thunk();
            ShowBanner(title, detail, 3.2f, Say.Now);
            customers[stop % 2].Leave(false);
            Advance();
        }

        private void Advance()
        {
            EndTwist();
            Vector3 from = car.transform.position;
            if (stop == StopCount - 1) { Finish(true); return; }
            stop++;
            NextPizza(from);
        }

        private void EndDelivery()
        {
            roofSign.SetActive(false);
            doorBeacon.SetActive(false);
            EndTwist();
            foreach (Customer customer in customers) if (customer.gameObject.activeSelf && !customer.Leaving) customer.Leave(false);
        }

        private void AwardTips()
        {
            int best = PlayerPrefs.GetInt(BestTipsKey, 0);
            if (tips > best) PlayerPrefs.SetInt(BestTipsKey, tips);
            int medal = stars >= 21 ? 3 : stars >= 15 ? 2 : stars >= 8 ? 1 : 0;
            Award(medal, "$" + tips + " in tips, " + stars + " of " + StopCount * 5 + " stars" + (tips > best ? "  NEW BEST" : "  best $" + best));
            if (medal > 0) GiveBlueprint("coupe", "", false);
        }
    }
}
