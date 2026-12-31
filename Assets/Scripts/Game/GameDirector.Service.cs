using System.Collections;
using System.Collections.Generic;
using Beamer.Effects;
using Beamer.Input;
using Beamer.World;
using UnityEngine;

namespace Beamer.Game
{
    /// <summary>
    /// After an arrest: out of the front door of the police station, and community service. Until the streets around it are clean there is
    /// no nitro, no gun shop lets the player in, and the police are stricter.
    /// </summary>
    public sealed partial class GameDirector
    {
        private const string ServiceKey = "beamer.service", ServiceSizeKey = "beamer.serviceSize";
        private readonly List<GameObject> litter = new List<GameObject>();
        private Vector3 stationDoor, stationFront;
        private GameObject stationCars;
        private float litterIn;

        public People People { get; private set; }
        /// <summary>Bags of trash that still have to be picked up.</summary>
        public int ServiceLeft { get; private set; }
        public int ServiceSize { get; private set; }
        public IReadOnlyList<GameObject> Litter => litter;
        public Vector3 StationDoor => stationDoor;

        private const int MostBags = 7;
        /// <summary>What the last arrest adds, and what then lies around in all.</summary>
        public int SentenceBags => Garage.Testing ? 0 : ArrestStars >= 3 ? 5 : ArrestStars == 2 ? 3 : 2;
        public int BagsAfterArrest => Garage.Testing ? 0 : Mathf.Min(MostBags, ServiceLeft + SentenceBags);
        private bool boughtOff;

        /// <summary>What it costs to let somebody else pick up this many bags: a little more than the bail.</summary>
        public int BuyOffPrice(int bags) => bags * Mathf.Max(100, Mathf.RoundToInt(Wallet * 0.015f / 25f) * 25);

        /// <summary>On the arrest screen: pays instead of doing community service.</summary>
        public bool BuyOff()
        {
            if (!Busted || BagsAfterArrest == 0 || !Spend(BuyOffPrice(BagsAfterArrest))) return false;
            boughtOff = true;
            return true;
        }

        private void PrepareService()
        {
            People = People.Create(car, traffic);
            People.RunOver += () => police.Report("People knocked over", 1.1f, "You ran somebody over.");
            Vector3 middle = CityBuilder.Special("B_Police", out stationFront);
            stationDoor = middle + stationFront * 7.6f;
            ServiceLeft = Mathf.Min(MostBags, PlayerPrefs.GetInt(ServiceKey, 0));
            ServiceSize = Mathf.Clamp(PlayerPrefs.GetInt(ServiceSizeKey, 0), ServiceLeft, MostBags);
            // Two police cars always stand in front of it.
            stationCars = new GameObject("Station Cars");
            Vector3 side = Vector3.Cross(Vector3.up, stationFront);
            for (int i = 0; i < 2; i++)
            {
                GameObject one = new GameObject("Police Car At The Station");
                one.transform.SetParent(stationCars.transform, false);
                Vector3 at = Kerbside(-side * (8.5f + i * 6f));
                one.transform.SetPositionAndRotation(at, Quaternion.LookRotation(-side));
                one.AddComponent<MeshFilter>().sharedMesh = PoliceModels.Car;
                one.AddComponent<MeshRenderer>().sharedMaterial = CityKit.Palette;
                BoxCollider box = one.AddComponent<BoxCollider>();
                box.center = new Vector3(0f, 0.75f, 0f);
                box.size = new Vector3(1.8f, 1.3f, 4.4f);
            }
            ClearStreet();
        }

        /// <summary>At the side of the street in front of the station.</summary>
        private Vector3 Kerbside(Vector3 along)
        {
            Vector3 middle = CityBuilder.Special("B_Police", out _);
            Vector3 at = middle + stationFront * (29.4f - 15.6f) + along;
            at.y = 0.02f;
            return at;
        }

        private void ClearStreet()
        {
            Vector3 middle = Kerbside(Vector3.zero);
            foreach (TrafficCar other in traffic.Parked) if (other != null && Mathf.Abs(Vector3.Dot(other.transform.position - middle, stationFront)) < 4f && (other.transform.position - middle).sqrMagnitude < 20f * 20f) other.gameObject.SetActive(false);
        }

        /// <summary>Free again: the door opens, and the car waits at the side of the road.</summary>
        private void WalkFree()
        {
            Vector3 side = Vector3.Cross(Vector3.up, stationFront);
            ClearStreet();
            car.StartAt(Kerbside(side * 9f) + Vector3.up * 0.4f, Quaternion.LookRotation(-side));
            car.Empty = true;
            DriveInput.OnFoot = true;
            Vector3 door = stationDoor;
            door.y = PoliceCar.Ground(door + stationFront * 0.6f) + 0.05f;
            walker.Appear(door, Quaternion.LookRotation(stationFront));
            car.Walker = walker.transform;
            car.WalkerVelocity = Vector3.zero;
            chaseCamera.LookAlong(Quaternion.LookRotation(-stationFront).eulerAngles.y + 28f, 8f); // sees them come out
            StartCoroutine(ComeOut(door));
            if (!Garage.Testing) { ServiceLeft = boughtOff ? 0 : BagsAfterArrest; ServiceSize = ServiceLeft; SaveService(); }
            boughtOff = false;
            litterIn = 0f;
        }

        private IEnumerator ComeOut(Vector3 door)
        {
            changing = true;
            walker.Held = true;
            Vector3 goal = door + stationFront * 3.2f;
            goal.y = PoliceCar.Ground(goal) + 0.03f;
            float limit = 3f;
            Curtain = 1f;
            while (limit > 0f && !GameOver)
            {
                Curtain = Mathf.MoveTowards(Curtain, 0f, Time.deltaTime * 2f);
                limit -= Time.deltaTime;
                if (Time.deltaTime > 0f && walker.StepTo(goal, Time.deltaTime * 0.45f)) break;
                yield return null;
            }
            walker.StandStraight();
            walker.Held = false;
            changing = false;
            yield return Draw(0f);
            if (ServiceLeft > 0) ShowBanner("COMMUNITY SERVICE", "Pick up " + ServiceLeft + " trash bags around the station, or pay at its door. No nitro and no gun shop until then.", 6f, Say.Now);
        }

        private void SaveService()
        {
            PlayerPrefs.SetInt(ServiceKey, ServiceLeft);
            PlayerPrefs.SetInt(ServiceSizeKey, ServiceSize);
        }

        private void UpdateService(float dt)
        {
            walker.Vest = ServiceLeft > 0;
            car.NoNitro = ServiceLeft > 0 && Current == Activity.None;
            litterIn -= dt;
            if (litterIn <= 0f)
            {
                litterIn = 1f;
                bool close = (stationDoor - car.Place).sqrMagnitude < 260f * 260f && ServiceLeft > 0;
                if (!close) { foreach (GameObject bag in litter) Destroy(bag); litter.Clear(); }
                else while (litter.Count < ServiceLeft) if (!DropLitter()) break;
            }
            if (!OnFoot || walker.Busy || Indoors || changing) return;
            Vector3 me = walker.transform.position;
            for (int i = litter.Count - 1; i >= 0; i--)
            {
                float away = (litter[i].transform.position - me).sqrMagnitude;
                if (away > 1.5f * 1.5f) continue;
                Prompt = "Press E: pick up the trash";
                if (!DriveInput.ActionPressed) return;
                GameObject bag = litter[i];
                walker.Act(Item.None, 0.7f, false, bag.transform.position, () => Collected(bag));
                return;
            }
            if (ServiceLeft > 0 && (stationDoor - me).sqrMagnitude < 2f * 2f && police.Stars == 0) OfferToPay();
        }

        /// <summary>At the door of the station or at its desk: money instead of work.</summary>
        private void OfferToPay()
        {
            int price = BuyOffPrice(ServiceLeft);
            Prompt = CanPay(price) ? "Press E: pay " + price.ToString("N0") + " points instead of picking up trash" : "Paying instead of trash costs " + price.ToString("N0") + " points";
            if (!DriveInput.ActionPressed || !Spend(price)) return;
            foreach (GameObject bag in litter) Destroy(bag);
            litter.Clear();
            ServiceLeft = 0;
            FinishService("Paid in full.");
        }

        private void Collected(GameObject bag)
        {
            if (GameOver || !litter.Remove(bag)) return;
            Fx.Dust(bag.transform.position, 0.5f);
            Destroy(bag);
            ServiceLeft = Mathf.Max(0, ServiceLeft - 1);
            SaveService();
            CarAudio.Tick(ServiceSize - ServiceLeft);
            if (ServiceLeft > 0) { ShowBanner("TRASH BAG " + (ServiceSize - ServiceLeft) + " / " + ServiceSize, "", 1.4f, Say.Small, "service"); return; }
            FinishService("The city thanks you.");
        }

        private void FinishService(string thanks)
        {
            ServiceSize = 0;
            SaveService();
            ShowBanner("SERVICE DONE", thanks + " Nitro and gun shops are yours again.", 4f, Say.Now, null, 0, null, CarAudio.Fanfare);
        }

        /// <summary>Somewhere on the pavements around the station, a few steps from the next one.</summary>
        private bool DropLitter()
        {
            for (int tries = 0; tries < 30; tries++)
            {
                int i = tries % 3 == 0 ? Random.Range(1, 4) : 2, j = Random.Range(1, 3);
                Vector3 centre = CityBuilder.BlockCentre(i, j);
                Passer.Path path = new Passer.Path { City = true, Centre = centre };
                Vector3 at = path.At(Random.Range(0f, path.Length));
                at += (at - centre).normalized * Random.Range(-0.6f, 1.4f);
                bool free = (at - stationDoor).sqrMagnitude > 36f && !UnityEngine.Physics.CheckSphere(at + Vector3.up * 0.7f, 0.45f, 1, QueryTriggerInteraction.Ignore);
                foreach (GameObject other in litter) free &= (other.transform.position - at).sqrMagnitude > 121f;
                if (!free) continue;
                at.y = PoliceCar.Ground(at);
                GameObject bag = CityKit.Spawn("P_TrashBag", 0, at, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f), transform);
                litter.Add(bag);
                return true;
            }
            return false;
        }

        // ---- witnesses ----

        private float nobodyAt = -99f;

        public void NobodySaw()
        {
            if (Time.time - nobodyAt < 30f) return;
            nobodyAt = Time.time;
            ShowBanner("NOBODY SAW IT", "No witness, no police.", 2f, Say.Small, "witness");
        }

        public void CallStarted() => ShowBanner("SOMEBODY SAW THAT", "They are calling 911. Stop them, or get away.", 3.4f, Say.Now, "witness");
        public void CallStopped() => ShowBanner("NO CALL", "The police know nothing.", 2f, Say.Small, "witness");

        /// <summary>Next to somebody who is on the phone: money makes people forget.</summary>
        private void UpdateWitness(Vector3 me)
        {
            Passer caller = People.Caller;
            if (caller == null || (caller.transform.position - me).sqrMagnitude > 2.6f * 2.6f) return;
            const int price = 300;
            Prompt = CanPay(price) ? "Press E: pay " + price + " points and they saw nothing" : "You cannot pay the " + price + " points they want";
            if (!DriveInput.ActionPressed || !Spend(price)) return;
            caller.Forget(true);
            CarAudio.Chime();
        }
    }
}
