using System;
using System.Collections.Generic;
using Beamer.Effects;
using Beamer.World;
using UnityEngine;

namespace Beamer.Game
{
    /// <summary>
    /// Everything that makes driving away from the city worth it: speed traps, places to discover and hidden
    /// chests. They give explorer points, which are kept forever, unlike the score.
    /// </summary>
    public sealed partial class GameDirector
    {
        private const string XpKey = "beamer.xp", FoundKey = "beamer.found.", TrapKey = "beamer.trap.", SeenKey = "beamer.seen";
        private const float ChestSense = 75f, StreakSeconds = 240f;
        private static readonly string[] Titles = { "TOURIST", "SUNDAY DRIVER", "ROAD TRIPPER", "WANDERER", "TRAILBLAZER", "PATHFINDER", "ROAD LEGEND" };

        /// <summary>One square of the fog on the world map.</summary>
        public const float SeenCell = 120f;
        public const int SeenWidth = (int)((WorldMap.MaxX - WorldMap.MinX) / SeenCell), SeenHeight = (int)((WorldMap.MaxZ - WorldMap.MinZ) / SeenCell);

        private readonly Dictionary<string, bool> found = new Dictionary<string, bool>();
        private readonly Dictionary<string, GameObject> chests = new Dictionary<string, GameObject>();
        private readonly bool[] seen = new bool[SeenWidth * SeenHeight];
        private readonly Dictionary<string, float> trapSide = new Dictionary<string, float>();
        private int shownLevel, findStreak, rockets;
        private float exploreSave, trapRest, streakTime, rocketTime;
        private Color rocketColor;
        private string region = "";
        private bool exploreDirty;

        public int Xp { get; private set; }
        /// <summary>Goes up when the fog on the world map changes.</summary>
        public int SeenVersion { get; private set; }
        public event Action<int> XpGained;

        public static int XpFor(int level) => level <= 0 ? 0 : Mathf.RoundToInt(350f * level + 175f * level * (level - 1));
        public static int LevelOf(int xp) { int level = 0; while (xp >= XpFor(level + 1)) level++; return level; }
        public int Level => LevelOf(Xp);
        public string Title => Titles[Mathf.Min(Level / 2, Titles.Length - 1)];
        public bool Found(Place place) => found.TryGetValue(place.Id, out bool value) && value;
        /// <summary>A hidden chest is somewhere around here.</summary>
        public bool ChestNear { get; private set; }
        public int TrapRecord(Place place) => PlayerPrefs.GetInt(TrapKey + place.Id, 0);
        public bool Seen(int x, int z) => x >= 0 && z >= 0 && x < SeenWidth && z < SeenHeight && seen[z * SeenWidth + x];
        public bool Seen(Vector3 p) => Seen(Mathf.FloorToInt((p.x - WorldMap.MinX) / SeenCell), Mathf.FloorToInt((p.z - WorldMap.MinZ) / SeenCell));

        public void Count(PlaceKind kind, out int have, out int all)
        {
            have = all = 0;
            foreach (Place place in WorldMap.Places)
            {
                if (place.Kind != kind) continue;
                all++;
                if (kind == PlaceKind.SpeedTrap ? TrapRecord(place) > 0 : Found(place)) have++;
            }
        }

        // ---- waypoint ----

        public Vector3? Waypoint { get; private set; }
        public string WaypointName { get; private set; } = "";
        /// <summary>True while following a marker set on the big map.</summary>
        public bool Guided => Current == Activity.None && Waypoint.HasValue && !GameOver;

        public void SetWaypoint(Vector3 position, string name)
        {
            guideToRico = false;
            Waypoint = position;
            WaypointName = name;
            RefreshRoute();
            CarAudio.Beep();
        }

        public void ClearWaypoint()
        {
            Waypoint = null;
            RefreshRoute();
        }

        // ---- setting up ----

        private void PrepareExploration()
        {
            Xp = PlayerPrefs.GetInt(XpKey, 0);
            shownLevel = Level;
            foreach (Place place in WorldMap.Places) if (place.Kind != PlaceKind.SpeedTrap) found[place.Id] = PlayerPrefs.GetInt(FoundKey + place.Id, 0) == 1;
            string saved = PlayerPrefs.GetString(SeenKey, "");
            for (int i = 0; i < seen.Length && i / 4 < saved.Length; i++) seen[i] = (Convert.ToInt32(saved[i / 4].ToString(), 16) >> (i % 4) & 1) == 1;
            // Beamer City is known from the start.
            for (int x = 0; x < SeenWidth; x++)
                for (int z = 0; z < SeenHeight; z++)
                    if (WorldMap.FromHome(WorldMap.MinX + (x + 0.5f) * SeenCell, WorldMap.MinZ + (z + 0.5f) * SeenCell) < WorldMap.HomeHalf) seen[z * SeenWidth + x] = true;
            SeenVersion++;

            Wallet = PlayerPrefs.GetInt(WalletKey, 0);
            for (int i = 1; i <= 3; i++) found["land" + i] = PlayerPrefs.GetInt(FoundKey + "land" + i, 0) == 1;
        }

        private void AddXp(int amount)
        {
            Xp += amount;
            exploreDirty = true;
            XpGained?.Invoke(amount);
        }

        private void SaveExploration()
        {
            if (!exploreDirty) return;
            exploreDirty = false;
            PlayerPrefs.SetInt(XpKey, Xp);
            System.Text.StringBuilder text = new System.Text.StringBuilder();
            for (int i = 0; i < seen.Length; i += 4)
            {
                int digit = 0;
                for (int k = 0; k < 4 && i + k < seen.Length; k++) if (seen[i + k]) digit |= 1 << k;
                text.Append(digit.ToString("x"));
            }
            PlayerPrefs.SetString(SeenKey, text.ToString());
        }

        // ---- every frame ----

        private void UpdateExploration(float dt)
        {
            Vector3 p = car.Place;
            Reveal(p);
            trapRest -= dt;
            ChestNear = false;
            foreach (Place place in WorldMap.Places)
            {
                if (place.Kind == PlaceKind.SpeedTrap) { UpdateTrap(place, p); continue; }
                if (place.Kind == PlaceKind.Treasure) { UpdateChest(place, p, dt); continue; }
                if (Found(place) || place.Kind == PlaceKind.City && !Garage.CityOpen(place.Id)) continue;
                Vector2 away = new Vector2(p.x - place.Position.x, p.z - place.Position.z);
                if (away.sqrMagnitude < place.Reach * place.Reach) Discover(place);
            }
            UpdateLand(p);
            UpdateRockets(dt);
            UpdateRegion(p);
            if (Guided && new Vector2(p.x - Waypoint.Value.x, p.z - Waypoint.Value.z).sqrMagnitude < 26f * 26f) { ClearWaypoint(); CarAudio.Chime(); }

            if (Level > shownLevel)
            {
                shownLevel = Level;
                car.AddNitro(1f);
                ShowBanner("EXPLORER LEVEL " + (Level + 1), Title + "   nitro refilled", 3f, Say.Normal, "level", 0, null, CarAudio.Fanfare);
            }
            exploreSave += dt;
            if (exploreSave < 5f) return;
            exploreSave = 0f;
            SaveExploration();
        }

        /// <summary>
        /// N: copies where the player is, so a problem with a road can be reported exactly. In the editor every spot is also
        /// added to road-spots.txt in the project folder.
        /// </summary>
        public void NoteSpot()
        {
            Vector3 p = car.Place;
            string F(float v) => v.ToString("F1", System.Globalization.CultureInfo.InvariantCulture);
            RoadGraph.NearestLane(p, car.Me.forward, 0f, out Vector3 lane, out _);
            string road = "off road", land = WorldMap.FromHome(p.x, p.z) < WorldMap.HomeHalf ? "Beamer City" : WorldMap.BiomeAt(p).ToString();
            float best = 14f;
            foreach (WildRoad wild in WorldMap.Roads)
                foreach (Vector3 point in wild.Points)
                {
                    float away = new Vector2(point.x - p.x, point.z - p.z).magnitude;
                    if (away >= best) continue;
                    best = away;
                    road = string.IsNullOrEmpty(wild.Name) ? wild.Highway ? "highway" : wild.Dirt ? "dirt track" : "road" : wild.Name;
                }
            if (road == "off road" && new Vector2(lane.x - p.x, lane.z - p.z).magnitude < 8f) road = "street";
            string text = "x " + F(p.x) + "  y " + F(p.y) + "  z " + F(p.z) + "  heading " + F(car.Me.eulerAngles.y) + "  (" + land + ", " + road + ")";
            GUIUtility.systemCopyBuffer = text;
            string file = System.IO.Path.Combine(Application.isEditor ? System.IO.Path.GetDirectoryName(Application.dataPath) : Application.persistentDataPath, "road-spots.txt");
            try { System.IO.File.AppendAllText(file, System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "  " + text + System.Environment.NewLine); }
            catch (System.IO.IOException) { } // still on the clipboard
            CarAudio.Beep();
            ShowBanner("SPOT COPIED", text, 3.5f, Say.Small, "spot");
        }

        private void Reveal(Vector3 p)
        {
            int cx = Mathf.FloorToInt((p.x - WorldMap.MinX) / SeenCell), cz = Mathf.FloorToInt((p.z - WorldMap.MinZ) / SeenCell), fresh = 0;
            for (int x = cx - 1; x <= cx + 1; x++)
                for (int z = cz - 1; z <= cz + 1; z++)
                {
                    if (x < 0 || z < 0 || x >= SeenWidth || z >= SeenHeight || seen[z * SeenWidth + x]) continue;
                    seen[z * SeenWidth + x] = true;
                    fresh++;
                }
            if (fresh == 0) return;
            SeenVersion++;
            AddXp(fresh * 5);
        }

        private void UpdateTrap(Place trap, Vector3 p)
        {
            Vector3 local = Quaternion.Euler(0f, -trap.Yaw, 0f) * (p - trap.Position);
            float side = Mathf.Sign(local.z);
            bool known = trapSide.TryGetValue(trap.Id, out float before);
            trapSide[trap.Id] = side;
            if (!known || side == before || side < before || local.x < WorldMap.TrapInner - 0.5f || local.x > WorldMap.TrapOuter + 0.5f || Mathf.Abs(local.z) > 8f || trapRest > 0f) return;
            trapRest = 2f;
            int kph = Mathf.RoundToInt(Mathf.Abs(car.Speed) * 3.6f), best = TrapRecord(trap);
            if (kph < 40) return;
            bool metric = Beamer.Core.GameSettings.Metric;
            string Text(int value) => metric ? value + " KM/H" : Mathf.RoundToInt(value * 0.6214f) + " MPH";
            int stars = kph >= 215 ? 5 : kph >= 185 ? 4 : kph >= 155 ? 3 : kph >= 120 ? 2 : 1;
            chaseCamera.AddShake(0.25f);
            bool record = kph > best;
            ShowBanner(Text(kph), record && best > 0 ? "NEW RECORD!   was " + Text(best) : record ? "Speed trap set. Come back faster!" : "Your record: " + Text(best), 2.8f, Say.Small, null, stars);
            AddToChain("SPEED TRAP", kph * 1.5f, true);
            if (!record) { AddXp(10); return; }
            PlayerPrefs.SetInt(TrapKey + trap.Id, kph);
            CarAudio.Fanfare();
            AddXp(30 * stars);
        }

        /// <summary>What the big discovery banner shows.</summary>
        public sealed class Find { public string Heading; public int Points, Have, All, Streak; public Color Color; public bool Big; }

        private static readonly Color[] LandColors = { new Color(0.55f, 0.95f, 0.45f), new Color(1f, 0.62f, 0.22f), new Color(0.35f, 0.95f, 0.6f), new Color(0.55f, 0.86f, 1f) };

        private void Discover(Place place)
        {
            bool city = place.Kind == PlaceKind.City;
            if (city) { car.AddNitro(1f); region = place.Id; }
            found[place.Id] = true;
            Count(place.Kind, out int have, out int all);
            Celebrate(place.Id, place.Name, place.Line, city ? "NEW CITY DISCOVERED" : "PLACE DISCOVERED", city ? 500 : 150, have, all, place.Biome, city);
            RevealAround(place.Position, city ? 3 : 2);
        }

        /// <summary>The first time in a new kind of country is an event as well.</summary>
        private void UpdateLand(Vector3 p)
        {
            if (Current != Activity.None) return;
            Biome land = WorldMap.BiomeAt(p);
            if (land == Biome.Home || found["land" + (int)land]) return;
            string id = "land" + (int)land;
            found[id] = true;
            int have = 0;
            for (int i = 1; i <= 3; i++) if (found["land" + i]) have++;
            Celebrate(id, land == Biome.Desert ? "THE RED DESERT" : land == Biome.Forest ? "THE GREAT WOODS" : "THE FROZEN PEAKS",
                land == Biome.Desert ? "Sun, sand and no speed limit" : land == Biome.Forest ? "Something moved between the trees" : "Hope you brought winter tyres", "NEW LAND DISCOVERED", 300, have, 3, land, true);
        }

        /// <summary>Fireworks, a fanfare, the camera opens up, and finding several places in a row pays more and more.</summary>
        private void Celebrate(string id, string title, string line, string heading, int points, int have, int all, Biome land, bool big)
        {
            PlayerPrefs.SetInt(FoundKey + id, 1);
            findStreak = Time.time < streakTime ? Mathf.Min(findStreak + 1, 5) : 1;
            streakTime = Time.time + StreakSeconds;
            points = Mathf.RoundToInt(points * (1f + (findStreak - 1) * 0.25f));
            Find find = new Find { Heading = heading, Points = points, Have = have, All = all, Streak = findStreak, Color = LandColors[(int)land], Big = big };
            // The party starts when the name comes up, not while another message is still being read.
            ShowBanner(title, line, big ? 5f : 4f, Say.Normal, null, 0, find, () =>
            {
                CarAudio.Fanfare();
                if (Current != Activity.None) return;
                if (big) CarAudio.Boom(0.35f);
                chaseCamera.Celebrate(big ? 1.5f : 1f);
                rockets = big ? 9 : 5;
                rocketTime = 0.25f;
                rocketColor = find.Color;
            });
            AddXp(points);
            AddToChain(big ? "NEW DISCOVERY" : "DISCOVERY", big ? 1000f : 400f, true);
            SaveExploration();
            PlayerPrefs.Save();
        }

        private void UpdateRockets(float dt)
        {
            if (rockets <= 0) return;
            rocketTime -= dt;
            if (rocketTime > 0f) return;
            rockets--;
            rocketTime = UnityEngine.Random.Range(0.18f, 0.38f);
            // In front of the car, where the player is looking.
            Vector3 ahead = Vector3.ProjectOnPlane(chaseCamera.transform.forward, Vector3.up).normalized, right = Vector3.Cross(Vector3.up, ahead);
            Vector3 at = car.Place + car.Motion * 0.6f + ahead * UnityEngine.Random.Range(24f, 38f) + right * UnityEngine.Random.Range(-17f, 17f) + Vector3.up * UnityEngine.Random.Range(8f, 16f);
            Fx.Firework(at, rockets % 3 == 0 ? new Color(1f, 0.82f, 0.35f) : rocketColor, UnityEngine.Random.Range(10f, 16f));
            CarAudio.Thunk(0.22f);
        }

        /// <summary>A discovery also lifts the fog around it.</summary>
        private void RevealAround(Vector3 p, int reach)
        {
            int cx = Mathf.FloorToInt((p.x - WorldMap.MinX) / SeenCell), cz = Mathf.FloorToInt((p.z - WorldMap.MinZ) / SeenCell);
            for (int x = Mathf.Max(0, cx - reach); x <= Mathf.Min(SeenWidth - 1, cx + reach); x++)
                for (int z = Mathf.Max(0, cz - reach); z <= Mathf.Min(SeenHeight - 1, cz + reach); z++)
                    if ((x - cx) * (x - cx) + (z - cz) * (z - cz) <= reach * reach + 1) seen[z * SeenWidth + x] = true;
            SeenVersion++;
        }

        /// <summary>Hidden chests give nothing away, except that there is one around here somewhere.</summary>
        private void UpdateChest(Place chest, Vector3 p, float dt)
        {
            if (Found(chest)) return;
            float away = new Vector2(p.x - chest.Position.x, p.z - chest.Position.z).magnitude;
            chests.TryGetValue(chest.Id, out GameObject go);
            if (away < 230f && go == null)
            {
                chests[chest.Id] = go = CityKit.Spawn("X_Chest", 0, chest.Position, Quaternion.Euler(0f, chest.Yaw, 0f), transform);
                go.transform.localScale = Vector3.one * 1.5f;
            }
            else if (away > 300f && go != null) { Destroy(go); chests.Remove(chest.Id); }
            if (away > ChestSense || Current != Activity.None) return;
            if (away < chest.Reach)
            {
                found[chest.Id] = true;
                PlayerPrefs.SetInt(FoundKey + chest.Id, 1);
                Destroy(go);
                chests.Remove(chest.Id);
                for (int i = 0; i < 5; i++) Fx.Chips(chest.Position + Vector3.up * (0.6f + i * 0.3f), car.Motion * 0.3f + Vector3.up * (4f + i * 1.5f), new Color(1f, 0.8f, 0.25f), 12);
                Count(PlaceKind.Treasure, out int have, out int all);
                CarAudio.Fanfare();
                car.AddNitro(1f);
                ShowBanner(chest.Name + "!", chest.Line + "    +250 XP    " + have + " of " + all + " chests", 3.5f);
                AddXp(250);
                AddToChain("TREASURE", 800f, true);
                string print = Array.Find(Barns, b => "chest_" + b.Home == chest.Id).Blueprint;
                if (print != null) GiveBlueprint(print, "", false);
                SaveExploration();
                PlayerPrefs.Save();
                return;
            }
            ChestNear = true;
        }

        /// <summary>Says hello when the car rolls into a town it has been to before.</summary>
        private void UpdateRegion(Vector3 p)
        {
            if (region.Length > 0)
            {
                Vector3 centre = Vector3.zero;
                float reach = WorldMap.HomeHalf + 150f;
                foreach (Town town in WorldMap.Towns) if (town.Id == region) { centre = town.Centre; reach = town.Radius + 160f; }
                if (new Vector2(p.x - centre.x, p.z - centre.z).magnitude > reach) region = "";
                return;
            }
            if (Talking || BannerTime > 0f || Current != Activity.None) return;
            if (WorldMap.FromHome(p.x, p.z) < CityBuilder.HalfCity) { region = "home"; if (Time.timeSinceLevelLoad > 20f) ShowBanner("BEAMER CITY", "Home sweet home", 2.5f, Say.Small); return; }
            foreach (Town town in WorldMap.Towns)
                if (new Vector2(p.x - town.Centre.x, p.z - town.Centre.z).magnitude < town.Radius - 40f && found.TryGetValue(town.Id, out bool known) && known)
                {
                    region = town.Id;
                    ShowBanner(town.Name, town.Line, 2.5f, Say.Small);
                    return;
                }
        }
    }
}
