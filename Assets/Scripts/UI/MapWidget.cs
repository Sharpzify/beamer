using System.Collections.Generic;
using Beamer.Game;
using Beamer.World;
using UnityEngine;
using UnityEngine.UIElements;

namespace Beamer.UI
{
    /// <summary>
    /// The minimap: a small road atlas. The hills and rivers of TopoMap lie at the bottom, then the blocks of the city in the
    /// colours of their neighbourhoods, and the roads on top. It has no frame: everything gets see-through towards the edge.
    /// Better maps from the garage zoom out further and show more: buildings, the way to places nobody has found yet, and chests.
    /// </summary>
    public sealed class MapWidget
    {
        /// <summary>Metres from the car to the edge of the map, for every zoom. Every better map unlocks one more.</summary>
        private static readonly float[] Zooms = { 170f, 280f, 420f, 620f, 900f };
        private const string ZoomKey = "beamer.mapzoom";
        private int zoomStep;
        private float reach = 280f, noteTime;
        private readonly Label note;
        private static readonly Color RouteColor = new Color(1f, 0.93f, 0.15f);
        // Solid colours: parts of see-through shapes that lie on top of each other show up as blotches and seams.
        private static readonly Color Land = new Color(0.62f, 0.74f, 0.82f), LineColor = new Color(0.97f, 0.98f, 1f); internal static readonly Color Casing = new Color(0.27f, 0.33f, 0.42f);
        internal static readonly Color HighwayColor = new Color(1f, 0.6f, 0.16f), StreetColor = new Color(1f, 1f, 1f), TrackColor = new Color(0.85f, 0.62f, 0.36f);

        private readonly GameDirector director;
        private readonly Beamer.Vehicle.CubeCarController car;
        private readonly VisualElement box, land, live;
        private readonly TopoMap topo;

        public MapWidget(VisualElement root, GameDirector game, Beamer.Vehicle.CubeCarController vehicle)
        {
            director = game;
            car = vehicle;
            land = root.Q("map-land");
            live = root.Q("map-live");
            box = land.parent.parent;
            topo = new TopoMap(land.parent, game);
            note = new Label { pickingMode = PickingMode.Ignore };
            note.AddToClassList("map-note");
            box.Add(note);
            zoomStep = PlayerPrefs.GetInt(ZoomKey, 1);
            Garage.Changed += Upgraded;
            Upgraded();
            reach = Zooms[zoomStep];
            land.generateVisualContent += DrawLand;
            live.generateVisualContent += DrawLive;
        }

        public void Dispose()
        {
            Garage.Changed -= Upgraded;
            topo.Dispose();
        }

        private int level;
        /// <summary>How far the map reaches up from the bottom of the screen.</summary>
        public const float Top = 264f;
        private int LastZoom => Mathf.Min(Zooms.Length - 1, 1 + level);

        private void Upgraded()
        {
            level = Garage.MapLevel;
            zoomStep = Mathf.Clamp(zoomStep, 0, LastZoom);
            drawnAt = new Vector2(9999f, 0f);
        }

        /// <summary>The = key shows more of the land, the - key goes closer.</summary>
        public void Zoom(int by)
        {
            int wanted = zoomStep + by;
            bool locked = wanted > LastZoom && LastZoom < Zooms.Length - 1;
            note.text = locked ? "BETTER MAP NEEDED (G)" : "ZOOM " + (Mathf.Clamp(wanted, 0, LastZoom) + 1) + " / " + Zooms.Length;
            noteTime = 1.8f;
            if (wanted < 0 || wanted > LastZoom) { Beamer.Effects.CarAudio.Thunk(0.3f); return; }
            zoomStep = wanted;
            PlayerPrefs.SetInt(ZoomKey, zoomStep);
            Beamer.Effects.CarAudio.Beep();
        }

        /// <summary>The car is always in the middle.</summary>
        public void Repaint(float dt)
        {
            Vector3 p = car.Place;
            middle = new Vector2(p.x, p.z);
            float goal = Zooms[zoomStep];
            topo.Fit(goal);
            if (reach != goal)
            {
                reach = Mathf.Abs(reach - goal) < goal * 0.004f ? goal : Mathf.Lerp(reach, goal, 1f - Mathf.Exp(-14f * Mathf.Max(dt, 0.005f)));
                drawnAt = new Vector2(9999f, 0f);
            }
            noteTime -= dt;
            note.style.opacity = Mathf.Clamp01(noteTime / 0.4f);
            bool ready = Ready(land, out float size) && topo.Covers(middle, reach);
            topo.Work(middle);
            shown = ready ? Mathf.MoveTowards(shown, 1f, dt * 1.8f) : 0f;
            topo.Place(middle, reach, Mathf.SmoothStep(0f, 1f, shown));
            if ((middle - drawnAt).sqrMagnitude > 64f || director.SeenVersion != drawnVersion || size != drawnSize)
            {
                land.MarkDirtyRepaint();
                drawnAt = middle;
                drawnVersion = director.SeenVersion;
                drawnSize = size;
            }
            // Between two drawings the picture is only pushed along, so it glides instead of stepping.
            float scale = size > 1f ? size * 0.5f / reach : 0f;
            land.style.translate = new Translate((drawnAt.x - middle.x) * scale, (middle.y - drawnAt.y) * scale);
            live.MarkDirtyRepaint();
        }

        private float shown, drawnSize;
        private int drawnVersion = -1;
        private Vector2 drawnAt = new Vector2(9999f, 0f), middle;

        private static bool Ready(VisualElement element, out float size)
        {
            size = element.contentRect.width;
            return size > 1f; // also false for NaN
        }

        private Vector2 At(Vector3 world, float size) => new Vector2(size * 0.5f + (world.x - middle.x) * size * 0.5f / reach, size * 0.5f - (world.z - middle.y) * size * 0.5f / reach);

        private readonly List<Vector2> stretch = new List<Vector2>();
        private readonly List<Color> shades = new List<Color>();

        private void DrawLand(MeshGenerationContext context)
        {
            if (!Ready(land, out float size)) return;
            Vector2 now = middle;
            middle = drawnAt;
            Ribbon.Edge = size;
            float h = CityBuilder.HalfCity, zoom = Mathf.Pow(280f / reach, 0.4f);
            bool city = Mathf.Max(Mathf.Abs(middle.x), Mathf.Abs(middle.y)) < reach + 360f;
            if (city)
            {
                Ribbon.Begin();
                Lake(size, 1.13f, new Color(0.13f, 0.5f, 0.82f));
                Lake(size, 1f, new Color(0.24f, 0.7f, 0.98f));
                Ribbon.End(context);
            }
            // First the dark edges of all roads, then the roads: that way they join up at every junction.
            for (int pass = 0; pass < 2; pass++)
            {
                foreach (WildRoad road in WorldMap.Roads) Follow(context, road.Points, size, pass == 0, (road.Highway ? 4.6f : road.Dirt ? 2f : 3.2f) * zoom, road.Highway ? HighwayColor : road.Dirt ? TrackColor : StreetColor, road.From < 0);
                if (!city) continue;
                foreach (SideRoad road in SideRoads.All) if (road.Country) Side(context, road, size, (pass == 0 ? 4.4f : 3f) * zoom, pass == 0 ? Casing : StreetColor);
            }
            if (city) DrawCity(context, size, h, zoom);
            if (level >= 1 && reach < 450f) DrawHouses(context, size);
            Ribbon.Edge = 0f;
            middle = now;
        }

        private void Lake(float size, float scale, Color color)
        {
            stretch.Clear();
            for (int i = 0; i < 24; i++)
            {
                float a = i * Mathf.PI / 12f;
                stretch.Add(At(new Vector3(SideRoads.LakeX + Mathf.Cos(a) * 22f * scale, 0f, SideRoads.LakeZ + Mathf.Sin(a) * 34f * scale), size));
            }
            Ribbon.Fan(At(new Vector3(SideRoads.LakeX, 0f, SideRoads.LakeZ), size), stretch, color);
        }

        private void Side(MeshGenerationContext context, SideRoad road, float size, float width, Color color)
        {
            stretch.Clear();
            for (int i = 0; i < road.Points.Count; i += i == 0 ? 1 : 2) stretch.Add(At(road.Points[i], size));
            stretch.Add(At(road.Points[road.Points.Count - 1], size));
            Ribbon.Draw(context, stretch, width, color);
        }

        private void Box(MeshGenerationContext context, Vector3 centre, float halfX, float halfZ, float size, Color color, float push = 0f)
        {
            Vector2 by = new Vector2(push, push);
            Ribbon.Quad(context, At(centre + new Vector3(-halfX, 0f, halfZ), size) + by, At(centre + new Vector3(halfX, 0f, halfZ), size) + by,
                At(centre + new Vector3(halfX, 0f, -halfZ), size) + by, At(centre + new Vector3(-halfX, 0f, -halfZ), size) + by, color);
        }

        internal static Color BlockColor(int i, int j)
        {
            Vector3 centre = CityBuilder.BlockCentre(i, j);
            if (centre == CityBuilder.Park) return new Color(0.36f, 0.8f, 0.36f);
            if (centre == CityBuilder.StuntLot) return new Color(1f, 0.5f, 0.2f);
            if (centre == CityBuilder.GasStation) return new Color(0.95f, 0.45f, 0.42f);
            if (centre == CityBuilder.ParkingLot) return new Color(0.55f, 0.65f, 0.8f);
            Color color;
            switch (CityBuilder.DistrictAt(i, j))
            {
                case District.Downtown: color = new Color(0.4f, 0.62f, 0.95f); break;
                case District.Homes: color = new Color(0.56f, 0.83f, 0.5f); break;
                case District.Works: color = new Color(0.95f, 0.76f, 0.42f); break;
                case District.Shops: color = new Color(0.85f, 0.55f, 0.88f); break;
                default: color = Land; break;
            }
            return color * (0.95f + 0.1f * WorldMap.Hash(i * 3f, j * 5f)); // no two blocks exactly the same
        }

        private void DrawCity(MeshGenerationContext context, float size, float h, float zoom)
        {
            // The streets are one light sheet, and the blocks lie on it like tiles with a small shadow.
            Ribbon.Begin();
            Box(context, Vector3.zero, h + 5.5f, h + 5.5f, size, LineColor);
            for (int i = 0; i < CityBuilder.Blocks; i++)
                for (int j = 0; j < CityBuilder.Blocks; j++)
                {
                    Vector3 centre = CityBuilder.BlockCentre(i, j);
                    Color color = BlockColor(i, j);
                    float half = CityBuilder.Pitch * 0.5f - 5.5f;
                    Box(context, centre, half, half, size, new Color(0.6f, 0.68f, 0.78f), 0.7f * zoom);
                    Box(context, centre, half, half, size, Color.Lerp(color, Color.white, 0.3f));
                    Box(context, centre + new Vector3(1.2f, 0f, -1.2f), half - 1.2f, half - 1.2f, size, color);
                }
            Ribbon.End(context);
            foreach (SideRoad road in SideRoads.All) if (!road.Country) Side(context, road, size, 1.7f * zoom, LineColor);
        }

        /// <summary>Every building from above, the tall ones brighter.</summary>
        private void DrawHouses(MeshGenerationContext context, float size)
        {
            Ribbon.Begin();
            float limit = reach + 20f;
            void House(string model, Vector3 position, float yaw, int look, float known)
            {
                if (known < 0.3f || Mathf.Abs(position.x - middle.x) > limit || Mathf.Abs(position.z - middle.y) > limit) return;
                Bounds b = CityKit.Get(model).bounds;
                Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
                Vector2 Corner(float x, float z) => At(position + turn * new Vector3(b.center.x + b.extents.x * 0.88f * x, 0f, b.center.z + b.extents.z * 0.88f * z), size);
                Color roof = Color.Lerp(new Color(0.72f, 0.77f, 0.85f), new Color(0.97f, 0.98f, 1f), b.size.y / 34f);
                if (look % 3 == 1) roof = Color.Lerp(roof, new Color(0.85f, 0.58f, 0.44f), 0.45f); else if (look % 3 == 2) roof = Color.Lerp(roof, new Color(0.5f, 0.7f, 0.75f), 0.35f);
                Vector2 low = Vector2.one * (0.7f + b.size.y * 0.03f), p = Corner(-1f, 1f), q = Corner(1f, 1f), r = Corner(1f, -1f), s = Corner(-1f, -1f);
                Ribbon.Quad(context, p + low, q + low, r + low, s + low, new Color(0.32f, 0.37f, 0.46f));
                Ribbon.Quad(context, p, q, r, s, roof);
            }
            foreach (CityBuilder.BuildingGroup group in CityBuilder.Groups)
                foreach (CityBuilder.Building house in group.Buildings) House(house.Name, house.Position, house.Yaw, house.Variant, 1f);
            foreach (WildHouse house in WorldMap.Houses) House(house.Model, house.Position, house.Yaw, house.Variant, topo.Known(house.Position.x, house.Position.z));
            Ribbon.End(context);
        }

        private void DrawLive(MeshGenerationContext context)
        {
            if (car == null || !Ready(live, out float size)) return;
            Painter2D p = context.painter2D;
            foreach (Place place in WorldMap.Places)
            {
                if (place.Quiet || place.Kind == PlaceKind.Treasure || place.Kind == PlaceKind.SpeedTrap && director.TrapRecord(place) > 0 || place.Kind != PlaceKind.SpeedTrap && director.Found(place)) continue;
                Vector2 at = At(place.Position, size);
                float strong = Within(at, size, 0f) ? Ribbon.Fade(at, size) : 0f;
                if (strong < 0.05f) continue;
                Dot(p, at, 7.5f, new Color(0.05f, 0.07f, 0.1f, 0.9f * strong));
                Question(p, at, 5f, new Color(1f, 0.82f, 0.35f, strong));
            }
            DrawFinds(p, size);
            bool route = director.HasTarget;
            DrawRoute(context, size);
            foreach (TrafficCar other in director.Traffic.Cars)
            {
                if (!other.gameObject.activeSelf) continue;
                Vector2 at = At(other.transform.position, size);
                if (Within(at, size, 6f)) Dot(p, at, route ? 1.5f : 2f, new Color(0.8f, 0.82f, 0.84f, 0.8f * Ribbon.Fade(at, size)));
            }
            foreach (GameDirector.Shop shop in director.Shops)
            {
                Vector2 at = At(shop.Pizza ? shop.At : shop.Door, size);
                if (!Within(at, size, 4f) || !shop.Guns && !shop.Pizza && (shop.Door - car.Place).sqrMagnitude > 260f * 260f) continue;
                float strong = Ribbon.Fade(at, size);
                if (shop.Guns) { Gun(p, at, 7f, strong); continue; }
                if (shop.Pizza) { Slice(p, at, 7f, strong); continue; }
                if (director.OnFoot && reach < 260f) Bag(p, at, 5.5f, strong); else Dot(p, at, 2.4f, new Color(0.45f, 0.95f, 0.62f, 0.85f * strong));
            }
            // Trash to pick up, and where stolen cars are sold.
            foreach (GameObject bag in director.Litter) if (bag != null && Within(At(bag.transform.position, size), size, 5f)) { Dot(p, At(bag.transform.position, size), 4.4f, new Color(0.05f, 0.07f, 0.1f)); Dot(p, At(bag.transform.position, size), 3.1f, new Color(1f, 0.55f, 0.15f)); }
            if (Within(At(director.StationDoor, size), size, 8f)) Badge(p, At(director.StationDoor, size), 6f, new Color(0.3f, 0.55f, 1f, Ribbon.Fade(At(director.StationDoor, size), size)));
            foreach (Vector3 office in WorldMap.Offices) if (Within(At(office, size), size, 8f) && director.Seen(office)) Badge(p, At(office, size), 6f, new Color(0.3f, 0.55f, 1f, Ribbon.Fade(At(office, size), size)));
            if (Within(At(director.Rico, size), size, 8f)) Wrench(p, At(director.Rico, size), Garage.Borrowed != null ? 7.5f : 6f, Ribbon.Fade(At(director.Rico, size), size));
            foreach (LeftCar left in director.LeftCars) if (left != null && Within(At(left.transform.position, size), size, 6f)) Dot(p, At(left.transform.position, size), 3.4f, left.Mine ? new Color(1f, 0.82f, 0.35f) : new Color(0.9f, 0.93f, 0.96f));
            if (director.OnFoot && Within(At(car.transform.position, size), size, 6f)) { Dot(p, At(car.transform.position, size), 5f, new Color(0.05f, 0.07f, 0.1f)); Dot(p, At(car.transform.position, size), 3.8f, new Color(1f, 0.82f, 0.35f)); }
            // The police in red and blue, but only once they are after the player or close by.
            bool red = Mathf.Repeat(Time.unscaledTime * 1.9f, 1f) < 0.5f;
            foreach (PoliceCar other in director.Police.Cars)
            {
                Vector2 at = At(other.transform.position, size);
                if (other.Wrecked || !Within(at, size, 6f)) continue;
                Color color = director.Police.Stars > 0 && red ? new Color(1f, 0.25f, 0.22f) : new Color(0.3f, 0.55f, 1f);
                color.a = Ribbon.Fade(at, size);
                Dot(p, at, director.Police.Stars > 0 ? 4f : 2.8f, color);
            }
            foreach (PoliceOfficer other in director.Police.Officers)
            {
                Vector2 at = At(other.transform.position, size);
                if (Within(at, size, 6f)) Dot(p, at, 1.8f, new Color(0.45f, 0.65f, 1f));
            }
            if (director.Police.Chopper != null)
            {
                Vector2 at = At(director.Police.Chopper.transform.position, size);
                if (Within(at, size, 8f)) { Dot(p, at, 5.5f, new Color(0.05f, 0.07f, 0.1f)); Dot(p, at, 4f, red ? Color.white : new Color(0.3f, 0.55f, 1f)); }
            }
            if (director.Current == GameDirector.Activity.None)
                {
                foreach (GameDirector.EventStart start in director.Starts)
                {
                    Vector2 at = At(start.Position, size);
                    if (!Within(at, size, 16f)) continue;
                    Dot(p, at, 6f, new Color(0.05f, 0.07f, 0.1f));
                    Dot(p, at, 4.6f, start.Color);
                    Dot(p, at, 1.7f, Color.white);
                }
            }
            if (route)
            {
                Vector2 goal = At(director.Target, size);
                goal = new Vector2(Mathf.Clamp(goal.x, 9f, size - 9f), Mathf.Clamp(goal.y, 9f, size - 9f));
                float beat = Mathf.Repeat(Time.unscaledTime * 1.2f, 1f);
                Dot(p, goal, 6f + beat * 9f, new Color(1f, 0.93f, 0.15f, 0.55f * (1f - beat)));
                Dot(p, goal, 7.5f, Color.black);
                Dot(p, goal, 6f, RouteColor);
                Dot(p, goal, 2.5f, Color.black);
            }
            if (director.Opponent != null) Dot(p, At(director.Opponent.position, size), 5f, director.Current == GameDirector.Activity.Race ? new Color(0.45f, 1f, 0.3f) : new Color(1f, 0.3f, 0.3f));
            float pulse = director.NeedsStation ? 1.25f + Mathf.Sin(Time.unscaledTime * 7f) * 0.25f : 1f;
            foreach (Vector3 pump in CityBuilder.Pumps) if (Within(At(pump, size), size, 18f)) AlertWidget.DrawPump(p, At(pump, size), 13f * pulse, new Color(0.9f, 0.24f, 0.22f));

            Vector2 self = At(car.Place, size);
            self = new Vector2(Mathf.Clamp(self.x, 6f, size - 6f), Mathf.Clamp(self.y, 6f, size - 6f));
            float angle = car.Me.eulerAngles.y * Mathf.Deg2Rad;
            Vector2 forward = new Vector2(Mathf.Sin(angle), -Mathf.Cos(angle)), right = new Vector2(-forward.y, forward.x);
            p.fillColor = Color.white;
            p.BeginPath();
            p.MoveTo(self + forward * 9f); p.LineTo(self - forward * 6f + right * 6f); p.LineTo(self - forward * 3f); p.LineTo(self - forward * 6f - right * 6f);
            p.ClosePath();
            p.strokeColor = new Color(0.05f, 0.07f, 0.1f);
            p.lineWidth = 2.5f;
            p.lineJoin = LineJoin.Round;
            p.Stroke();
            p.Fill();
        }

        /// <summary>A little shopping bag.</summary>
        /// <summary>The police station.</summary>
        internal static void Badge(Painter2D p, Vector2 at, float r, Color color)
        {
            void Shield(float s) { p.BeginPath(); p.MoveTo(at + new Vector2(0f, -1f) * s); p.LineTo(at + new Vector2(0.85f, -0.65f) * s); p.LineTo(at + new Vector2(0.75f, 0.3f) * s); p.LineTo(at + new Vector2(0f, 1f) * s); p.LineTo(at + new Vector2(-0.75f, 0.3f) * s); p.LineTo(at + new Vector2(-0.85f, -0.65f) * s); p.ClosePath(); p.Fill(); }
            p.fillColor = new Color(0.05f, 0.07f, 0.1f, color.a);
            Shield(r * 1.35f);
            p.fillColor = color;
            Shield(r);
            Dot(p, at + new Vector2(0f, -r * 0.1f), r * 0.32f, new Color(1f, 1f, 1f, color.a));
        }

        /// <summary>A gun shop.</summary>
        internal static void Gun(Painter2D p, Vector2 at, float r, float alpha)
        {
            Dot(p, at, r * 1.3f, new Color(0.05f, 0.07f, 0.1f, alpha));
            Dot(p, at, r, new Color(0.93f, 0.27f, 0.25f, alpha));
            p.fillColor = new Color(1f, 1f, 1f, alpha);
            void Shape(params float[] v) { p.BeginPath(); p.MoveTo(at + new Vector2(v[0], v[1]) * r); for (int i = 2; i < v.Length; i += 2) p.LineTo(at + new Vector2(v[i], v[i + 1]) * r); p.ClosePath(); p.Fill(); }
            Shape(-0.62f, -0.42f, 0.7f, -0.42f, 0.7f, -0.08f, -0.62f, -0.08f);
            Shape(-0.62f, -0.12f, -0.16f, -0.12f, -0.3f, 0.6f, -0.7f, 0.6f);
            Shape(-0.12f, -0.1f, 0.2f, -0.1f, 0.12f, 0.18f, -0.16f, 0.18f);
        }

        /// <summary>Tony's pizza.</summary>
        internal static void Slice(Painter2D p, Vector2 at, float r, float alpha)
        {
            Dot(p, at, r * 1.3f, new Color(0.05f, 0.07f, 0.1f, alpha));
            Dot(p, at, r, new Color(0.2f, 0.62f, 0.34f, alpha));
            void Shape(Color color, params float[] v) { color.a = alpha; p.fillColor = color; p.BeginPath(); p.MoveTo(at + new Vector2(v[0], v[1]) * r); for (int i = 2; i < v.Length; i += 2) p.LineTo(at + new Vector2(v[i], v[i + 1]) * r); p.ClosePath(); p.Fill(); }
            Shape(new Color(1f, 0.84f, 0.36f), -0.62f, -0.4f, 0.62f, -0.4f, 0f, 0.78f);
            Shape(new Color(0.8f, 0.48f, 0.2f), -0.7f, -0.64f, 0.7f, -0.64f, 0.62f, -0.34f, -0.62f, -0.34f);
            Dot(p, at + new Vector2(-0.18f, -0.08f) * r, r * 0.17f, new Color(0.88f, 0.26f, 0.2f, alpha));
            Dot(p, at + new Vector2(0.18f, 0.14f) * r, r * 0.17f, new Color(0.88f, 0.26f, 0.2f, alpha));
        }

        /// <summary>Rico's garage.</summary>
        internal static void Wrench(Painter2D p, Vector2 at, float r, float alpha)
        {
            Dot(p, at, r * 1.35f, new Color(0.05f, 0.07f, 0.1f, alpha));
            Dot(p, at, r, new Color(1f, 0.6f, 0.2f, alpha));
            p.strokeColor = new Color(0.05f, 0.07f, 0.1f, alpha);
            p.lineWidth = r * 0.36f;
            p.BeginPath(); p.MoveTo(at + new Vector2(-0.5f, 0.5f) * r); p.LineTo(at + new Vector2(0.3f, -0.3f) * r); p.Stroke();
            p.BeginPath(); p.Arc(at + new Vector2(0.34f, -0.34f) * r, r * 0.3f, -10f, 280f); p.Stroke();
        }

        private static void Bag(Painter2D p, Vector2 at, float r, float alpha)
        {
            Dot(p, at, r + 2f, new Color(0.05f, 0.07f, 0.1f, 0.85f * alpha));
            p.fillColor = new Color(0.45f, 0.95f, 0.62f, alpha);
            p.BeginPath();
            p.MoveTo(at + new Vector2(-0.6f, -0.25f) * r); p.LineTo(at + new Vector2(0.6f, -0.25f) * r); p.LineTo(at + new Vector2(0.75f, 0.8f) * r); p.LineTo(at + new Vector2(-0.75f, 0.8f) * r);
            p.ClosePath();
            p.Fill();
            p.strokeColor = p.fillColor;
            p.lineWidth = 1.2f;
            p.BeginPath();
            p.Arc(at + new Vector2(0f, -0.25f) * r, r * 0.36f, 180f, 360f);
            p.Stroke();
        }

        /// <summary>What only the better maps know: which way to the nearest secret, and where the chests are.</summary>
        private void DrawFinds(Painter2D p, float size)
        {
            if (level < 2) return;
            Vector3 here = car.Place;
            Place nearest = null;
            float best = 1500f;
            foreach (Place place in WorldMap.Places)
            {
                if (place.Quiet || place.Kind == PlaceKind.SpeedTrap || director.Found(place)) continue;
                Vector2 at = At(place.Position, size);
                if (place.Kind == PlaceKind.Treasure)
                {
                    if (level >= 3 && Within(at, size, 14f)) ChestWidget.DrawChest(p, at, 13f, 1f);
                    continue;
                }
                float away = new Vector2(place.Position.x - here.x, place.Position.z - here.z).magnitude;
                if (away < best && !Within(at, size, size * 0.1f)) { best = away; nearest = place; }
            }
            if (nearest == null) return;
            Vector2 centre = Vector2.one * (size * 0.5f), way = (At(nearest.Position, size) - centre).normalized, side = new Vector2(-way.y, way.x);
            Vector2 tip = centre + way * (size * 0.43f / Mathf.Max(Mathf.Abs(way.x), Mathf.Abs(way.y), 0.78f));
            p.fillColor = new Color(1f, 0.82f, 0.35f);
            p.strokeColor = new Color(0.05f, 0.07f, 0.1f);
            p.lineWidth = 2.5f;
            p.lineJoin = LineJoin.Round;
            p.BeginPath();
            p.MoveTo(tip + way * 7f); p.LineTo(tip - way * 5f + side * 7f); p.LineTo(tip - way * 5f - side * 7f);
            p.ClosePath();
            p.Stroke();
            p.Fill();
        }

        private static bool Within(Vector2 at, float size, float margin) => at.x > margin && at.y > margin && at.x < size - margin && at.y < size - margin;

        /// <summary>Beamer City and the roads right around it always look the same.</summary>
        private float Known(Vector3 p) => Mathf.Max(topo.Known(p.x, p.z), Mathf.InverseLerp(426f, 356f, WorldMap.FromHome(p.x, p.z)));

        /// <summary>
        /// Draws the part of a road that is on the map. Lines are cut exactly at the edge instead of left out, roads that start
        /// at the city begin inside its streets, and the colour changes along the line: no gaps and no pieces.
        /// </summary>
        private void Follow(MeshGenerationContext context, List<Vector3> points, float size, bool casing, float width, Color color, bool join)
        {
            const float margin = -6f;
            int last = points.Count - 1;
            float wide = casing ? width + 1.5f : width;
            // Roads nobody has driven yet are not on the map at all.
            Color bright = casing ? Casing : color, dark = new Color(bright.r, bright.g, bright.b, 0f);
            void Finish() { if (stretch.Count > 1) Ribbon.Draw(context, stretch, wide, bright, false, shades); stretch.Clear(); shades.Clear(); }
            stretch.Clear();
            shades.Clear();
            Vector3 Point(int i) => i < 0 ? points[0] + (points[0] - points[1]).normalized * 8f : points[i];
            for (int i = join ? -1 : 0, next; i < last; i = next)
            {
                next = i < 0 ? 0 : Mathf.Min(i + 2, last);
                Vector3 a = Point(i), b = Point(next);
                Vector2 from = At(a, size), to = At(b, size);
                bool cutStart = !Within(from, size, margin), cutEnd = !Within(to, size, margin);
                if (!Clip(ref from, ref to, margin, size - margin))
                {
                    Finish();
                    continue;
                }
                if (cutStart) Finish();
                if (stretch.Count == 0) { stretch.Add(from); shades.Add(Color.Lerp(dark, bright, Known(a))); }
                stretch.Add(to);
                shades.Add(Color.Lerp(dark, bright, Known(b)));
                if (cutEnd) Finish();
            }
            Finish();
        }

        /// <summary>Cuts a line to the square between low and high. False when nothing of it is inside.</summary>
        private static bool Clip(ref Vector2 a, ref Vector2 b, float low, float high)
        {
            float from = 0f, to = 1f;
            Vector2 way = b - a;
            for (int axis = 0; axis < 2; axis++)
            {
                if (Mathf.Abs(way[axis]) < 0.0001f) { if (a[axis] < low || a[axis] > high) return false; continue; }
                float t0 = (low - a[axis]) / way[axis], t1 = (high - a[axis]) / way[axis];
                from = Mathf.Max(from, Mathf.Min(t0, t1));
                to = Mathf.Min(to, Mathf.Max(t0, t1));
            }
            if (from > to) return false;
            Vector2 start = a;
            a = start + way * from;
            b = start + way * to;
            return true;
        }

        /// <summary>The way to go: bright up to the next stop, fainter for the rest of the race.</summary>
        private void DrawRoute(MeshGenerationContext context, float size)
        {
            IReadOnlyList<Vector3> route = director.RoutePoints;
            int split = Mathf.Min(director.RouteToTarget, route.Count);
            if (route.Count < 2 || split < 1) return;
            Ribbon.Edge = size;
            void Line(int from, int to, float width, Color color)
            {
                if (to - from < 1) return;
                void Finish() { if (stretch.Count > 1) Ribbon.Draw(context, stretch, width, color); stretch.Clear(); }
                stretch.Clear();
                for (int i = from; i < to; i++)
                {
                    Vector2 a = At(route[i], size), b = At(route[i + 1], size);
                    bool cut = !Within(a, size, 0f), ends = !Within(b, size, 0f);
                    if (!Clip(ref a, ref b, 0f, size)) { Finish(); continue; }
                    if (cut) Finish();
                    if (stretch.Count == 0) stretch.Add(a);
                    stretch.Add(b);
                    if (ends) Finish();
                }
                Finish();
            }
            Line(split - 1, route.Count - 1, 7f, new Color(0f, 0f, 0f, 0.75f));
            Line(split - 1, route.Count - 1, 3.5f, new Color(1f, 0.62f, 0.12f, 0.85f));
            Line(0, split - 1, 10f, Color.black);
            Line(0, split - 1, 6.5f, RouteColor);
            Ribbon.Edge = 0f;
        }

        /// <summary>A question mark without text: letters in the same layer as shapes upset the other labels.</summary>
        internal static void Question(Painter2D p, Vector2 at, float size, Color color)
        {
            p.strokeColor = color;
            p.lineWidth = size * 0.3f;
            p.lineCap = LineCap.Round;
            p.lineJoin = LineJoin.Round;
            p.BeginPath();
            for (int i = 0; i <= 8; i++)
            {
                float a = (200f + i * 27f) * Mathf.Deg2Rad;
                Vector2 spot = at + new Vector2(Mathf.Cos(a) * 0.48f, Mathf.Sin(a) * 0.48f - 0.38f) * size;
                if (i == 0) p.MoveTo(spot); else p.LineTo(spot);
            }
            p.LineTo(at + new Vector2(0f, 0.32f) * size);
            p.Stroke();
            p.fillColor = color;
            p.BeginPath();
            p.Arc(at + new Vector2(0f, 0.8f) * size, size * 0.18f, 0f, 360f);
            p.Fill();
        }

        private static void Dot(Painter2D p, Vector2 at, float radius, Color color)
        {
            p.fillColor = color;
            p.BeginPath();
            p.Arc(at, radius, 0f, 360f);
            p.Fill();
        }
    }
}
