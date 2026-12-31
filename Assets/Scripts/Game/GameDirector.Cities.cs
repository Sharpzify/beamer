using System.Collections.Generic;
using Beamer.Effects;
using Beamer.World;
using UnityEngine;

namespace Beamer.Game
{
    /// <summary>Far cities are locked until the player has the explorer level and the points for them. The country around them is always open.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // only constants
    public sealed partial class GameDirector
    {
        private const string CitiesKey = "beamer.cities";
        private readonly List<CityWall> walls = new List<CityWall>();
        private CityWall inside;
        private bool turningBack;
        private float wallRest;

        public bool CityOpen(Town town) => Garage.CityOpen(town.Id);
        public bool LevelFor(Town town) => Level + 1 >= town.NeedLevel;
        /// <summary>What it takes to get in, for signs and menus.</summary>
        public string CityPrice(Town town) => LevelFor(town) ? town.Price.ToString("N0") + " points" : "Explorer level " + town.NeedLevel + " and " + town.Price.ToString("N0") + " points";

        private void PrepareCities()
        {
            if (PlayerPrefs.GetInt(CitiesKey, 0) == 0)
            {
                // Once: whoever found a city before there were locks may keep going there.
                foreach (Town town in WorldMap.Towns) if (found.TryGetValue(town.Id, out bool known) && known) Garage.OpenCity(town.Id);
                PlayerPrefs.SetInt(CitiesKey, 1);
                PlayerPrefs.Save();
            }
            foreach (Town town in WorldMap.Towns) walls.Add(CityWall.Create(transform, town));
            car.Moved += OnCarMoved;
        }

        /// <summary>Not behind the wall of a city that is still locked.</summary>
        public bool Reachable(Vector3 p)
        {
            foreach (CityWall wall in walls) if (FromWall(wall, p) < 0f && FromWall(wall, car.Place) > 0f && Blocked(wall)) return false;
            return true;
        }

        private float FromWall(CityWall wall, Vector3 p) => new Vector2(p.x - wall.Town.Centre.x, p.z - wall.Town.Centre.z).magnitude - wall.Radius;

        /// <summary>Pays for a city. False when it is too early or too expensive.</summary>
        public bool UnlockCity(Town town)
        {
            if (CityOpen(town) || !LevelFor(town) || !Spend(town.Price)) return false;
            Garage.OpenCity(town.Id);
            PlayerPrefs.Save();
            CityWall wall = walls.Find(w => w.Town == town);
            if (FromWall(wall, car.Place) < 300f)
            {
                // The way is free at once; the rest is only to look at.
                wall.Clear(car.Place);
                CarAudio.Chime();
            }
            Freed(wall);
            return true;
        }

        private void Freed(CityWall wall) => ShowBanner(wall.Town.Name + " IS OPEN!", wall.Tale.Over, 4.5f, Say.Now, null, 0, null, PartyForBlueprint);

        private const string StormKey = "beamer.storm";
        private const float StormMinutes = 12f;
        private readonly HashSet<string> told = new HashSet<string>();
        private float storm = -1f, stormSaved;

        /// <summary>The sandstorm also passes by itself, after some driving with the right level.</summary>
        private void WaitForStorm(CityWall wall, float dt)
        {
            if (wall.Town.Id != "mesa" || CityOpen(wall.Town) || !LevelFor(wall.Town)) return;
            if (storm < 0f) storm = PlayerPrefs.GetFloat(StormKey, StormMinutes * 60f);
            storm -= dt;
            stormSaved += dt;
            if (stormSaved > 10f || storm <= 0f) { stormSaved = 0f; PlayerPrefs.SetFloat(StormKey, storm); }
            if (storm > 0f) return;
            Garage.OpenCity(wall.Town.Id);
            PlayerPrefs.Save();
            if (FromWall(wall, car.Place) < 300f) wall.Clear(car.Place);
            Freed(wall);
        }

        private bool Blocked(CityWall wall) => !Guest(wall) && !CityOpen(wall.Town);

        /// <summary>Somebody who has to deliver something in a locked city is let in.</summary>
        private bool Guest(CityWall wall) => mission != null && MissionDrives && FromWall(wall, Target) < 0f;

        private void UpdateCities(float dt)
        {
            wallRest -= dt;
            Vector3 p = car.Place;
            float dust = 0f;
            foreach (CityWall wall in walls)
            {
                WaitForStorm(wall, dt);
                wall.Shut = !CityOpen(wall.Town);
                bool open = CityOpen(wall.Town), shut = Blocked(wall) || wall.Clearing && wall.Block > 0f;
                float away = FromWall(wall, p);
                wall.Show(shut && Mathf.Abs(away) < 480f);
                if (shut && wall.Town.Id == "mesa") dust = Mathf.Clamp01(1f - away / 210f) * 0.9f * wall.Block;
                if (shut && !wall.Clearing && away < 130f && Current == Activity.None && told.Add(wall.Town.Id)) ShowBanner(wall.Tale.Title, wall.Tale.Story, 5f);
                if (open || Current != Activity.None || Prompt.Length > 0 || away < 0f || away > 24f) continue;
                bool ready = LevelFor(wall.Town) && CanPay(wall.Town.Price);
                Prompt = ready ? "Press E: " + wall.Tale.Help + " for " + wall.Town.Price.ToString("N0") + " points" : "No way through to " + wall.Town.Name + ".   " + CityPrice(wall.Town);
                if (wall.Town.Id == "mesa" && LevelFor(wall.Town)) Prompt += "   or wait " + Mathf.FloorToInt(storm / 60f) + ":" + (Mathf.FloorToInt(storm) % 60).ToString("00");
                if (ready && Beamer.Input.DriveInput.ActionPressed) { UnlockCity(wall.Town); Prompt = ""; }
            }
            if (WorldMood.Current != null) WorldMood.Current.Dust = dust;
        }

        /// <summary>The wall itself. It only works from the outside, so nobody can be locked in.</summary>
        private void FixedUpdate()
        {
            if (car == null || GameOver) return;
            Vector3 p = car.Body.position;
            if (inside != null && FromWall(inside, p) > 6f) inside = null;
            foreach (CityWall wall in walls)
            {
                float away = FromWall(wall, p), front = car.Spec.Half.z + wall.Edge;
                if (away > front || inside == wall) continue;
                if (!Blocked(wall)) { if (away < 0f) inside = wall; continue; }
                Vector3 outward = new Vector3(p.x - wall.Town.Centre.x, 0f, p.z - wall.Town.Centre.z).normalized;
                float speed = -Vector3.Dot(car.Body.linearVelocity, outward);
                if (wall.Town.Id == "peak") { Plough(front - away, speed, outward); continue; }
                if (speed > 0f) car.Body.linearVelocity += outward * (speed * 1.25f);
                car.Body.position = p + outward * Mathf.Min(front - away, 0.5f);
                if (speed < 6f || wallRest > 0f) continue;
                wallRest = 0.8f;
                CarAudio.Thunk(0.6f);
                chaseCamera.Jolt(Mathf.Min(speed, 30f) * 0.03f);
            }
        }

        private const float SnowDepth = 2.2f;
        private float ploughed;

        /// <summary>
        /// Into the snow: it grabs the car and stops it before it gets deep. Backing out is free, nothing pushes or pulls.
        /// </summary>
        private void Plough(float depth, float speed, Vector3 outward)
        {
            float left = SnowDepth - depth;
            Rigidbody body = car.Body;
            if (speed > 0f)
            {
                float most = left > 0f ? Mathf.Sqrt(2f * 110f * left) : 0f;
                float after = Mathf.Min(Mathf.Max(0f, speed - (18f + depth * 26f) * Time.fixedDeltaTime), most);
                body.linearVelocity += outward * (speed - after);
                Vector3 across = Vector3.ProjectOnPlane(body.linearVelocity, outward);
                across.y = 0f;
                body.linearVelocity -= across * (1f - Mathf.Exp(-3.5f * Time.fixedDeltaTime)); // no sliding along inside it
            }
            if (left < -0.4f) body.position += outward * Mathf.Min(-0.4f - left, 0.25f);
            if (speed < 4f || Time.time < ploughed) return;
            ploughed = Time.time + 0.07f;
            Vector3 nose = body.position - outward * (car.Spec.Half.z * 0.9f) + Vector3.up * 0.7f;
            Fx.Chips(nose, outward * speed * 0.6f + Vector3.up * 6f, new Color(0.93f, 0.96f, 1f), 14);
            Fx.Smoke(nose, outward * 3f + Vector3.up * 2.5f, 3.4f, new Color(0.95f, 0.97f, 1f, 0.6f));
            if (wallRest > 0f) return;
            wallRest = 1f;
            CarAudio.Splash(Mathf.Min(1f, speed * 0.04f));
            CarAudio.Thunk(0.45f);
            chaseCamera.Jolt(Mathf.Min(speed, 30f) * 0.018f);
        }

        /// <summary>Put down somewhere else, for example on the nearest road: never behind a wall the car could not drive through.</summary>
        private void OnCarMoved()
        {
            if (turningBack || car.Swapping) return;
            Vector3 p = car.transform.position;
            CityWall now = walls.Find(w => FromWall(w, p) < car.Spec.Half.z + (Blocked(w) ? w.Edge : 0f));
            if (now == null) { inside = null; return; }
            if (now == inside) return;
            if (!Blocked(now)) { inside = now; return; }
            inside = null;
            CityWall.Gate gate = now.Nearest(p);
            turningBack = true;
            car.PlaceAt(gate.Position, gate.Turn);
            turningBack = false;
        }
    }
}
