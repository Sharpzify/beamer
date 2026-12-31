using System.Collections.Generic;
using Beamer.Effects;
using Beamer.Input;
using Beamer.World;
using UnityEngine;

namespace Beamer.Game
{
    /// <summary>Guns: bought in gun shops, drawn with the number keys, left mouse button shoots, right one aims. They stop cars and frighten people.</summary>
    public sealed partial class GameDirector
    {
        private struct GunSpec
        {
            public string Model;
            public int Rounds, Pellets;
            public float Pause, Reload, Spread, Power, Kick, Reach;
            public bool Auto, Long;
        }

        private static GunSpec SpecOf(Item gun)
        {
            switch (gun)
            {
                case Item.Pistol: return new GunSpec { Model = "I_Pistol", Rounds = 12, Pellets = 1, Pause = 0.2f, Reload = 1.3f, Spread = 1f, Power = 0.17f, Kick = 1f, Reach = 110f };
                case Item.Revolver: return new GunSpec { Model = "I_Revolver", Rounds = 6, Pellets = 1, Pause = 0.42f, Reload = 2.1f, Spread = 0.6f, Power = 0.4f, Kick = 2.4f, Reach = 140f };
                case Item.Shotgun: return new GunSpec { Model = "I_Shotgun", Rounds = 6, Pellets = 8, Pause = 0.8f, Reload = 2.6f, Spread = 4.2f, Power = 0.12f, Kick = 3.4f, Reach = 45f, Long = true };
                default: return new GunSpec { Model = "I_Rifle", Rounds = 30, Pellets = 1, Pause = 0.105f, Reload = 2f, Spread = 1.5f, Power = 0.16f, Kick = 0.75f, Reach = 180f, Auto = true, Long = true };
            }
        }

        public static bool IsGun(Item item) => item >= Item.Pistol && item <= Item.Rifle;

        private readonly Dictionary<Item, int> rounds = new Dictionary<Item, int>();
        private readonly RaycastHit[] shotHits = new RaycastHit[24];
        private float gunPause, reload, heat, toldShots = -99f, raised;

        /// <summary>The gun in the hand, or none.</summary>
        public Item Gun { get; private set; }
        public int RoundsLeft => Gun == Item.None ? 0 : rounds.TryGetValue(Gun, out int n) ? n : SpecOf(Gun).Rounds;
        public int RoundsMost => Gun == Item.None ? 0 : SpecOf(Gun).Rounds;
        /// <summary>0 to 1 while reloading, otherwise -1.</summary>
        public float Reloading => reload > 0f ? 1f - reload / SpecOf(Gun).Reload : -1f;
        public bool Aiming { get; private set; }
        /// <summary>How far apart the lines of the crosshair are.</summary>
        public float Spread => Gun == Item.None ? 0f : SpecOf(Gun).Spread * (Aiming ? 0.45f : 1f) + heat;

        private void DrawGun(Item gun)
        {
            if (Gun == gun) { PutGunAway(); CarAudio.Thunk(0.15f); return; }
            Gun = gun;
            reload = 0f;
            gunPause = 0.3f;
            walker.Carry(CityKit.Get(SpecOf(gun).Model), SpecOf(gun).Long);
            CarAudio.Thunk(0.3f);
        }

        private void PutGunAway()
        {
            Gun = Item.None;
            Aiming = false;
            reload = raised = 0f;
            chaseCamera.Aim = 0f;
            if (walker != null) walker.Carry(null, false);
        }

        private void UpdateGun(float dt)
        {
            if (Gun == Item.None) return;
            bool kept = false;
            foreach (Inventory.Slot slot in Inventory.Bag) kept |= slot.Count > 0 && slot.Item == Gun;
            if (!OnFoot || !kept || walker.Lying || walker.Held) { PutGunAway(); return; }
            GunSpec spec = SpecOf(Gun);
            gunPause -= dt;
            heat = Mathf.MoveTowards(heat, 0f, dt * 9f);
            raised -= dt;
            Aiming = DriveInput.Aim && !walker.Busy;
            if (Aiming) raised = 0.2f;
            chaseCamera.Aim = Mathf.MoveTowards(chaseCamera.Aim, Aiming ? 1f : 0f, dt * 5f);
            Transform view = chaseCamera.transform;
            walker.Aim(raised > 0f && reload <= 0f, view.forward);
            if (reload > 0f)
            {
                reload -= dt;
                if (reload <= 0f) { reload = 0f; rounds[Gun] = spec.Rounds; CarAudio.Thunk(0.35f); }
                return;
            }
            if (walker.Busy) return;
            if (DriveInput.RecoverPressed && RoundsLeft < spec.Rounds || RoundsLeft <= 0) { reload = spec.Reload; CarAudio.Thunk(0.2f); return; }
            if (gunPause > 0f || !(spec.Auto ? DriveInput.FireHeld : DriveInput.FirePressed)) return;
            Fire(spec, view);
        }

        private void Fire(GunSpec spec, Transform view)
        {
            gunPause = spec.Pause;
            raised = 1.1f;
            rounds[Gun] = RoundsLeft - 1;
            walker.Aim(true, view.forward);
            Vector3 muzzle = walker.Muzzle(view.forward);
            CarAudio.Gunshot(0f);
            if (spec.Power > 0.3f || spec.Pellets > 1) CarAudio.Boom(0.12f);
            Fx.Fire(muzzle, view.forward * 3f, spec.Pellets > 1 ? 0.4f : 0.24f);
            bool officer = false, struck = false;
            for (int i = 0; i < spec.Pellets; i++)
            {
                Vector2 off = Random.insideUnitCircle * Spread;
                officer |= Bullet(view.position, view.rotation * Quaternion.Euler(off.y, off.x, 0f) * Vector3.forward, muzzle, spec, ref struck);
            }
            if (struck) hitMark = Time.time;
            heat = Mathf.Min(4.5f, heat + spec.Kick * 0.8f);
            chaseCamera.Recoil(spec.Kick * (Aiming ? 0.6f : 1f));
            Vector3 me = walker.transform.position;
            if (Time.time - toldShots > 4f)
            {
                toldShots = Time.time;
                bool heard = false;
                foreach (PoliceCar one in police.Cars) heard |= !one.Wrecked && (one.transform.position - me).sqrMagnitude < 80f * 80f;
                police.Report("Shots fired", 1.05f, "Shots were fired.", false, heard);
            }
            People.Scare(me, 38f);
            Shopkeeper.Scare(me);
        }

        private float hitMark = -9f;
        /// <summary>Seconds since a bullet found something that counts.</summary>
        public float SinceHit => Time.time - hitMark;

        /// <summary>True when an officer was hit.</summary>
        private bool Bullet(Vector3 from, Vector3 way, Vector3 muzzle, GunSpec spec, ref bool struck)
        {
            // Nothing between the camera and the player counts.
            float skip = Mathf.Max(0f, Vector3.Dot(walker.transform.position + Vector3.up * 1.3f - from, way)) + 0.3f, best = spec.Reach + skip;
            RaycastHit found = default;
            bool any = false;
            int count = UnityEngine.Physics.RaycastNonAlloc(from + way * skip, way, shotHits, spec.Reach, ~(1 << Walker.Layer), QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = shotHits[i];
                if (hit.distance <= 0f || hit.distance + skip >= best) continue;
                if (hit.collider.isTrigger && hit.collider.GetComponentInParent<SmashProp>() == null) continue;
                best = hit.distance + skip;
                found = hit;
                any = true;
            }
            foreach (PoliceOfficer one in police.Officers)
            {
                if (one.Finished) continue;
                Vector3 chest = one.transform.position + Vector3.up * 1f - from;
                float along = Vector3.Dot(chest, way);
                Vector3 gap = chest - way * along;
                if (along < skip || along > best || Mathf.Abs(gap.y) > 0.9f || gap.x * gap.x + gap.z * gap.z > 0.4f * 0.4f) continue;
                police.Trace(muzzle, from + way * along);
                one.Shot(way * (4f + spec.Power * 14f));
                struck = true;
                return true;
            }
            foreach (Shopkeeper one in Shopkeeper.All)
            {
                if (one.Down) continue;
                Vector3 chest = one.transform.position + Vector3.up - from;
                float along = Vector3.Dot(chest, way);
                Vector3 gap = chest - way * along;
                if (along < skip || along > best || Mathf.Abs(gap.y) > 0.9f || gap.x * gap.x + gap.z * gap.z > 0.4f * 0.4f) continue;
                police.Trace(muzzle, from + way * along);
                one.Shot(way * (3f + spec.Power * 12f));
                OnKeeperShot(one);
                struck = true;
                return true;
            }
            Vector3 end = any ? found.point : from + way * best;
            police.Trace(muzzle, end);
            if (!any) return false;
            TrafficCar traffic = found.collider.GetComponentInParent<TrafficCar>();
            PoliceCar cruiser = traffic == null ? found.collider.GetComponentInParent<PoliceCar>() : null;
            SmashProp prop = found.collider.GetComponentInParent<SmashProp>();
            if (traffic != null)
            {
                bool before = traffic.Wrecked;
                traffic.Shot(end, way * 7f, spec.Power);
                if (!before && traffic.Wrecked) AddToChain("ENGINE SHOT", 120f, true);
                struck = true;
            }
            else if (cruiser != null)
            {
                cruiser.Shot(end, spec.Power);
                if (Time.time - toldPolice > 4f) { toldPolice = Time.time; police.Report("Shots at police cars", 1f, "You shot at the police.", false, true); }
                struck = true;
            }
            else if (prop != null) { prop.Shot(end, way * (6f + spec.Power * 24f)); struck = true; }
            else
            {
                if (found.rigidbody != null && !found.rigidbody.isKinematic) found.rigidbody.AddForceAtPosition(way * (60f + spec.Power * 400f), end, ForceMode.Impulse);
                Fx.Sparks(end, found.normal * 2.5f, 3);
                if (found.rigidbody == null) Fx.Dust(end + found.normal * 0.1f, 0.35f);
            }
            return false;
        }

        private float toldPolice = -99f;

        /// <summary>The alarm goes off, the police come, and the shop is shut for a while.</summary>
        private void OnKeeperShot(Shopkeeper one)
        {
            CarAudio.Alarm(0.5f);
            if (one.Law) police.Report("Officers shot", 2f, "You shot an officer.", false, true);
            else police.Report("People shot", 1.6f, "Somebody in a shop was shot.", false, true);
            foreach (Shop shop in shops)
            {
                bool inside = hall != null && (shop.At - hall.transform.position).sqrMagnitude < 4f;
                if (inside || (shop.Door - one.transform.position).sqrMagnitude < 3f * 3f) shop.ShutUntil = Time.time + 150f;
            }
            if (hall != null && !hall.Law && hall.Model != "B_Chop") hall.Locked = true;
        }
    }
}
