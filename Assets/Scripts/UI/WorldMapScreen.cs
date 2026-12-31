using System.Collections.Generic;
using Beamer.Game;
using Beamer.World;
using UnityEngine;
using UnityEngine.UIElements;

namespace Beamer.UI
{
    /// <summary>The big map (M): fog over everything that has not been driven yet, found places, and a waypoint on click.</summary>
    public sealed class WorldMapScreen
    {
        private const float Wide = 800f, Tall = Wide * (WorldMap.MaxZ - WorldMap.MinZ) / (WorldMap.MaxX - WorldMap.MinX);
        private const int Columns = 720, Rows = 520;
        private const float Closest = 7f;
        private static readonly Color Gold = new Color(1f, 0.8f, 0.35f), Pale = new Color(0.86f, 0.9f, 0.95f);

        private readonly GameDirector director;
        private readonly Beamer.Vehicle.CubeCarController car;
        private readonly VisualElement screen, marks, side, names;
        private readonly Texture2D land, fog;
        private readonly Color32[] pixels = new Color32[Columns * Rows];
        private readonly float[] above = new float[Columns];
        private int row, fogVersion = -1;
        private const int Soft = 5; // fog pixels per square, for round edges

        public bool Open { get; private set; }

        public WorldMapScreen(VisualElement root, GameDirector game, Beamer.Vehicle.CubeCarController vehicle, System.Action close)
        {
            director = game;
            car = vehicle;
            land = new Texture2D(Columns, Rows, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            fog = new Texture2D(GameDirector.SeenWidth * Soft, GameDirector.SeenHeight * Soft, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };

            screen = Box(root, "world-map");
            VisualElement card = Box(screen, "world-card"), chart = Box(card, "world-chart");
            chart.style.width = Wide;
            chart.style.height = Tall;
            sheet = Fill(chart);
            sheet.pickingMode = PickingMode.Position;
            sheet.style.transformOrigin = new TransformOrigin(0f, 0f);
            Picture(sheet, land);
            roads = Fill(sheet);
            roads.generateVisualContent += DrawRoads;
            cover = Picture(sheet, fog);
            FrostedGlass.Mask = fog;
            marks = Fill(sheet);
            marks.generateVisualContent += DrawMarks;
            names = Fill(sheet);
            chart.RegisterCallback<PointerDownEvent>(Down);
            chart.RegisterCallback<PointerMoveEvent>(Drag);
            chart.RegisterCallback<PointerUpEvent>(Up);
            chart.RegisterCallback<WheelEvent>(Wheel);
            chart.RegisterCallback<PointerLeaveEvent>(_ => held = false);
            FrostedGlass.Attach(card, 26f, true);
            side = Box(card, "world-side");
            Button done = new Button(close) { text = "Back to driving" };
            done.AddToClassList("pause-button");
            done.AddToClassList("pause-button--main");
            side.parent.Add(done);
            done.AddToClassList("world-done");
        }

        public void Dispose()
        {
            Object.Destroy(land);
            Object.Destroy(fog);
        }

        // ---- closer and further ----

        private readonly VisualElement sheet, roads;
        private float zoom = 1f;
        private Vector2 shift, grabbed;
        private bool held, dragged;

        /// <summary>The mouse wheel goes closer to whatever is under the mouse; dragging moves the map.</summary>
        private void Wheel(WheelEvent wheel)
        {
            float before = zoom;
            zoom = Mathf.Clamp(zoom * (wheel.delta.y > 0f ? 0.8f : 1.25f), 1f, Closest);
            Vector2 at = wheel.localMousePosition;
            shift = at - (at - shift) * (zoom / before);
            Arrange();
            wheel.StopPropagation();
        }

        private void Down(PointerDownEvent press) { held = true; dragged = false; grabbed = press.localPosition; }

        private void Drag(PointerMoveEvent move)
        {
            if (!held) return;
            if ((move.pressedButtons & 1) == 0) { held = false; return; }
            Vector2 at = move.localPosition;
            if (!dragged && (at - grabbed).magnitude < 6f) return;
            if (dragged) shift += at - grabbed;
            dragged = true;
            grabbed = at;
            Arrange();
        }

        private void Up(PointerUpEvent release)
        {
            if (held && !dragged) Click(((Vector2)release.localPosition - shift) / zoom);
            held = false;
        }

        private void Arrange()
        {
            shift = new Vector2(Mathf.Clamp(shift.x, Wide * (1f - zoom), 0f), Mathf.Clamp(shift.y, Tall * (1f - zoom), 0f));
            sheet.style.translate = new Translate(shift.x, shift.y);
            sheet.style.scale = new Scale(new Vector2(zoom, zoom));
            foreach (VisualElement label in names.Children()) label.style.scale = new Scale(Vector2.one * (Mathf.Pow(zoom, 0.12f) / zoom));
            roads.MarkDirtyRepaint();
            marks.MarkDirtyRepaint();
        }

        private static VisualElement Box(VisualElement parent, string style)
        {
            VisualElement element = new VisualElement();
            element.AddToClassList(style);
            parent.Add(element);
            return element;
        }

        private static VisualElement Fill(VisualElement parent)
        {
            VisualElement element = Box(parent, "world-layer");
            element.pickingMode = PickingMode.Ignore;
            return element;
        }

        private readonly Image cover;

        private static Image Picture(VisualElement parent, Texture2D texture)
        {
            Image image = new Image { image = texture, scaleMode = ScaleMode.StretchToFill, pickingMode = PickingMode.Ignore };
            image.AddToClassList("world-layer");
            parent.Add(image);
            return image;
        }

        public void Show(bool visible)
        {
            Open = visible;
            screen.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!visible) return;
            while (row < Rows) PaintRow();
            UpdateFog();
            cover.image = FrostedGlass.Cover;
            zoom = 1f;
            shift = Vector2.zero;
            held = false;
            Fill();
            Arrange();
        }

        /// <summary>The picture of the land is painted a row per frame while driving, so opening the map does not stutter.</summary>
        public void Bake() { if (row < Rows) PaintRow(); }

        private static readonly Color Water = new Color(0.24f, 0.7f, 0.98f), Shore = new Color(0.13f, 0.5f, 0.82f);

        /// <summary>The same picture as the minimap: height lines, shaded hills and water, in the colours of the land.</summary>
        private void PaintRow()
        {
            const float step = (WorldMap.MaxX - WorldMap.MinX) / Columns, lines = 10f;
            float z = WorldMap.MinZ + (row + 0.5f) * step, last = 0f;
            for (int x = 0; x < Columns; x++)
            {
                float wx = WorldMap.MinX + (x + 0.5f) * step, height = WorldMap.Height(wx, z);
                float slopeX = x > 0 ? (height - last) / step : 0f, slopeZ = row > 0 ? (height - above[x]) / step : 0f;
                last = height;
                above[x] = height;
                float water = WorldMap.Water(wx, z), depth = water == WorldMap.NoWater ? 4f : height - water;
                Color color;
                if (depth < 0f) color = Color.Lerp(Shore, Water, -depth * 1.6f);
                else
                {
                    WorldMap.Weights(wx, z, out float desert, out float forest, out float snow);
                    color = Color.Lerp(new Color(0.56f, 0.83f, 0.4f), new Color(0.32f, 0.68f, 0.38f), forest);
                    color = Color.Lerp(color, new Color(0.99f, 0.77f, 0.42f), desert);
                    color = Color.Lerp(color, new Color(0.7f, 0.84f, 0.97f), snow) * Mathf.Clamp(0.96f + (slopeX - slopeZ) * 0.55f + height * 0.0022f, 0.62f, 1.24f);
                    float slope = Mathf.Sqrt(slopeX * slopeX + slopeZ * slopeZ);
                    if (slope > 0.03f && Mathf.Abs(height) > 1f)
                    {
                        float line = height / lines, nearest = Mathf.Round(line), away = Mathf.Abs(line - nearest) * lines / slope / step;
                        bool thick = Mathf.RoundToInt(nearest) % 5 == 0;
                        float ink = (thick ? Mathf.Clamp01(1.3f - away) * 0.4f : Mathf.Clamp01(1.1f - away) * 0.22f * Mathf.Clamp01(2.2f - slope * 2f)) * Mathf.Clamp01(slope * 25f - 0.5f);
                        color = Color.Lerp(color, new Color(color.r * 0.42f, color.g * 0.36f, color.b * 0.32f), ink);
                    }
                }
                pixels[row * Columns + x] = new Color(color.r, color.g, color.b, 1f);
            }
            if (++row < Rows) return;
            land.SetPixels32(pixels);
            land.Apply(false);
        }

        private void UpdateFog()
        {
            if (fogVersion == director.SeenVersion) return;
            fogVersion = director.SeenVersion;
            // Solid, so it is the same grey everywhere: dark forest used to shine through at the top of the map.
            float Seen(int x, int z) => director.Seen(x, z) ? 1f : 0f;
            for (int x = 0; x < fog.width; x++)
                for (int z = 0; z < fog.height; z++)
                {
                    float u = (x + 0.5f) / Soft - 0.5f, v = (z + 0.5f) / Soft - 0.5f;
                    int i = Mathf.FloorToInt(u), k = Mathf.FloorToInt(v);
                    float t = Mathf.Lerp(Mathf.Lerp(Seen(i, k), Seen(i + 1, k), u - i), Mathf.Lerp(Seen(i, k + 1), Seen(i + 1, k + 1), u - i), v - k);
                    fog.SetPixel(x, z, new Color(0.15f, 0.165f, 0.19f, 1f - Mathf.SmoothStep(0f, 1f, t * 1.6f - 0.2f)));
                }
            fog.Apply(false);
        }

        private static Vector2 At(Vector3 p) => new Vector2((p.x - WorldMap.MinX) / (WorldMap.MaxX - WorldMap.MinX) * Wide, (WorldMap.MaxZ - p.z) / (WorldMap.MaxZ - WorldMap.MinZ) * Tall);

        private void Click(Vector2 at)
        {
            Vector3 world = new Vector3(WorldMap.MinX + at.x / Wide * (WorldMap.MaxX - WorldMap.MinX), 0f, WorldMap.MaxZ - at.y / Tall * (WorldMap.MaxZ - WorldMap.MinZ));
            if (director.Waypoint.HasValue && (At(director.Waypoint.Value) - at).magnitude * zoom < 16f) director.ClearWaypoint();
            else
            {
                string name = "";
                float best = 24f / zoom;
                foreach (Place place in WorldMap.Places)
                {
                    if (!Visible(place)) continue;
                    float away = (At(place.Position) - at).magnitude;
                    if (away >= best) continue;
                    best = away;
                    world = place.Position;
                    name = place.Kind == PlaceKind.City || director.Found(place) ? place.Name : "?";
                }
                director.SetWaypoint(world, name);
            }
            Fill();
            Arrange();
        }

        /// <summary>Cities are always marked: there has to be something to drive to. The rest shows up once the area is known.</summary>
        private bool Visible(Place place) => (!place.Quiet || director.Found(place)) && (place.Kind == PlaceKind.City || (place.Kind == PlaceKind.Treasure ? director.Found(place) : director.Seen(place.Position)));

        // ---- drawing ----

        private static void Line(Painter2D p, List<Vector3> points, float width, Color color, int step)
        {
            p.strokeColor = color;
            p.lineWidth = width;
            p.lineJoin = LineJoin.Round;
            p.lineCap = LineCap.Round;
            p.BeginPath();
            p.MoveTo(At(points[0]));
            for (int i = step; i < points.Count - 1; i += step) p.LineTo(At(points[i]));
            p.LineTo(At(points[points.Count - 1]));
            p.Stroke();
        }

        private readonly List<Vector2> stretch = new List<Vector2>();

        /// <summary>One road as wide as on the minimap. Up close it gets wider, but not as fast as the map gets bigger.</summary>
        private void Road(MeshGenerationContext context, List<Vector3> points, float width, Color color, int step)
        {
            stretch.Clear();
            for (int i = 0; i < points.Count - 1; i += step) stretch.Add(At(points[i]));
            stretch.Add(At(points[points.Count - 1]));
            Ribbon.Draw(context, stretch, width * Mathf.Pow(zoom, 0.55f) / zoom, color);
        }

        private static void Tile(MeshGenerationContext context, Vector3 centre, float halfX, float halfZ, Color color)
        {
            Ribbon.Quad(context, At(centre + new Vector3(-halfX, 0f, halfZ)), At(centre + new Vector3(halfX, 0f, halfZ)), At(centre + new Vector3(halfX, 0f, -halfZ)), At(centre + new Vector3(-halfX, 0f, -halfZ)), color);
        }

        private void DrawRoads(MeshGenerationContext context)
        {
            Ribbon.Edge = 0f;
            int step = zoom > 2f ? 1 : 2;
            for (int pass = 0; pass < 2; pass++)
            {
                foreach (WildRoad road in WorldMap.Roads)
                {
                    float width = road.Highway ? 4.6f : road.Dirt ? 2f : 3f;
                    Road(context, road.Points, pass == 0 ? width + 1.5f : width, pass == 0 ? MapWidget.Casing : road.Highway ? MapWidget.HighwayColor : road.Dirt ? MapWidget.TrackColor : Color.white, step);
                }
                foreach (SideRoad road in SideRoads.All) if (road.Country) Road(context, road.Points, pass == 0 ? 3f : 1.8f, pass == 0 ? MapWidget.Casing : Color.white, step);
            }
            // The city: light streets with the blocks on top, in the colours of their neighbourhoods.
            Ribbon.Begin();
            float h = CityBuilder.HalfCity + 6f;
            Tile(context, Vector3.zero, h + 7f, h + 7f, MapWidget.Casing);
            Tile(context, Vector3.zero, h, h, new Color(0.97f, 0.98f, 1f));
            for (int i = 0; i < CityBuilder.Blocks; i++)
                for (int j = 0; j < CityBuilder.Blocks; j++) Tile(context, CityBuilder.BlockCentre(i, j), CityBuilder.Pitch * 0.5f - 6.5f, CityBuilder.Pitch * 0.5f - 6.5f, MapWidget.BlockColor(i, j));
            if (zoom > 1.9f)
            {
                // Close enough for single houses.
                void House(string model, Vector3 position, float yaw)
                {
                    Bounds b = CityKit.Get(model).bounds;
                    Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
                    Vector2 Corner(float x, float z) => At(position + turn * new Vector3(b.center.x + b.extents.x * 0.85f * x, 0f, b.center.z + b.extents.z * 0.85f * z));
                    Ribbon.Quad(context, Corner(-1f, 1f), Corner(1f, 1f), Corner(1f, -1f), Corner(-1f, -1f), Color.Lerp(new Color(0.74f, 0.78f, 0.86f), Color.white, b.size.y / 34f));
                }
                foreach (CityBuilder.BuildingGroup group in CityBuilder.Groups) foreach (CityBuilder.Building house in group.Buildings) if (!group.Scenery) House(house.Name, house.Position, house.Yaw);
                foreach (WildHouse house in WorldMap.Houses) House(house.Model, house.Position, house.Yaw);
            }
            Ribbon.End(context);
            foreach (SideRoad road in SideRoads.All) if (!road.Country) Road(context, road.Points, 1.1f, new Color(0.97f, 0.98f, 1f), 1);
        }

        private void DrawMarks(MeshGenerationContext context)
        {
            Painter2D p = context.painter2D;
            float k = Mathf.Pow(zoom, 0.25f) / zoom; // marks keep about the same size on the screen
            if (director.Waypoint.HasValue && director.RoutePoints.Count > 1 && director.Current == GameDirector.Activity.None)
            {
                List<Vector3> way = new List<Vector3>(director.RoutePoints);
                Line(p, way, 6f * k, Color.black, 1);
                Line(p, way, 3.5f * k, new Color(1f, 0.93f, 0.15f), 1);
            }
            foreach (Vector3 pump in CityBuilder.Pumps) if (director.Seen(pump)) AlertWidget.DrawPump(p, At(pump), 11f * k, new Color(0.9f, 0.24f, 0.22f));
            MapWidget.Badge(p, At(director.StationDoor), 8f * k, new Color(0.3f, 0.55f, 1f));
            MapWidget.Wrench(p, At(director.Rico), 8f * k, 1f);
            foreach (Vector3 office in WorldMap.Offices) if (director.Seen(office)) MapWidget.Badge(p, At(office), 8f * k, new Color(0.3f, 0.55f, 1f));
            foreach (GameDirector.Shop shop in director.Shops) if (shop.Pizza) MapWidget.Slice(p, At(shop.At), 8.5f * k, 1f);
            foreach (GameDirector.Shop shop in director.Shops) if (shop.Guns && (WorldMap.FromHome(shop.Door.x, shop.Door.z) < WorldMap.HomeHalf || director.Seen(shop.Door))) MapWidget.Gun(p, At(shop.Door), 8.5f * k, 1f);
            foreach (Place place in WorldMap.Places)
            {
                if (!Visible(place)) continue;
                Vector2 at = At(place.Position);
                bool found = place.Kind == PlaceKind.SpeedTrap ? director.TrapRecord(place) > 0 : director.Found(place);
                if (place.Kind == PlaceKind.City) { Dot(p, at, 9f * k, Color.black); Dot(p, at, 7f * k, found ? Gold : Color.white); Dot(p, at, 3f * k, Color.black); continue; }
                if (!found) { Dot(p, at, 8f * k, new Color(0.05f, 0.07f, 0.1f, 0.85f)); MapWidget.Question(p, at, 5.5f * k, Color.white); continue; }
                Dot(p, at, place.Kind == PlaceKind.Landmark ? 5.5f * k : 4.5f * k, Color.black);
                Dot(p, at, place.Kind == PlaceKind.Landmark ? 4f * k : 3f * k, place.Kind == PlaceKind.Treasure ? Gold : place.Kind == PlaceKind.SpeedTrap ? new Color(1f, 0.36f, 0.33f) : new Color(0.35f, 0.9f, 0.5f));
            }
            if (director.Waypoint.HasValue)
            {
                Vector2 at = At(director.Waypoint.Value);
                Dot(p, at, 9f * k, Color.black); Dot(p, at, 7f * k, new Color(1f, 0.93f, 0.15f)); Dot(p, at, 3f * k, Color.black);
            }
            Vector2 self = At(car.Place);
            float angle = car.Me.eulerAngles.y * Mathf.Deg2Rad;
            Vector2 forward = new Vector2(Mathf.Sin(angle), -Mathf.Cos(angle)), right = new Vector2(-forward.y, forward.x);
            p.fillColor = new Color(1f, 0.3f, 0.25f);
            p.strokeColor = Color.white;
            p.lineWidth = 2.5f * k;
            p.BeginPath();
            p.MoveTo(self + forward * (13f * k)); p.LineTo(self - forward * (8f * k) + right * (8f * k)); p.LineTo(self - forward * (4f * k)); p.LineTo(self - forward * (8f * k) - right * (8f * k));
            p.ClosePath();
            p.Fill();
            p.Stroke();
        }

        private static void Dot(Painter2D p, Vector2 at, float radius, Color color)
        {
            p.fillColor = color;
            p.BeginPath();
            p.Arc(at, radius, 0f, 360f);
            p.Fill();
        }

        // ---- names and progress ----

        private Label Text(VisualElement parent, string text, string style)
        {
            Label label = new Label(text) { pickingMode = PickingMode.Ignore };
            label.AddToClassList(style);
            parent.Add(label);
            return label;
        }

        private void Fill()
        {
            names.Clear();
            foreach (WildRoad road in WorldMap.Roads) if (road.Highway && WorldMap.Number(road.Name) > 0) Shield(road);
            Name("BEAMER CITY", new Vector3(0f, 0f, -270f), "world-city");
            foreach (Place place in WorldMap.Places)
                if (place.Kind == PlaceKind.City)
                {
                    Town town = WorldMap.Towns.Find(t => t.Id == place.Id);
                    Vector3 at = CityName(town);
                    Name(place.Name, at, "world-city");
                    if (!director.CityOpen(town)) Name((town.Id == "mesa" ? "SANDSTORM" : town.Id == "bay" ? "ROAD BLOWN UP" : "AVALANCHE") + ": level " + town.NeedLevel + ", " + town.Price.ToString("N0") + " points", at + new Vector3(0f, 0f, -100f), "world-lock");
                }
                else if (place.Kind == PlaceKind.Landmark && place.Biome != Biome.Home && director.Found(place)) Name(place.Name, place.Position + new Vector3(0f, 0f, -85f), "world-place");

            side.Clear();
            int level = director.Level, from = GameDirector.XpFor(level), to = GameDirector.XpFor(level + 1);
            VisualElement head = Box(side, "world-tile");
            Text(head, "LEVEL " + (level + 1), "world-level");
            Text(head, director.Title, "world-title");
            Bar(head, (director.Xp - from) / (float)(to - from), Gold, "world-track");
            Text(head, director.Xp.ToString("N0") + " / " + to.ToString("N0") + " XP", "world-small");
            string bonus = LevelPerks.Summary(level + 1), gain = LevelPerks.Gain(level + 2);
            if (bonus.Length > 0) Text(head, "Bonuses: " + bonus, "world-tip");
            Text(head, "Next: +" + LevelPerks.Gift(level + 2).ToString("N0") + " points" + (gain.Length > 0 ? ", " + gain : ""), "world-tip");

            VisualElement finds = Box(side, "world-tile");
            Progress(finds, "Cities", PlaceKind.City, Color.white);
            Progress(finds, "Places", PlaceKind.Landmark, new Color(0.35f, 0.9f, 0.5f));
            Progress(finds, "Hidden chests", PlaceKind.Treasure, Gold);
            Progress(finds, "Speed traps", PlaceKind.SpeedTrap, new Color(1f, 0.4f, 0.36f));
            Line(finds, "Blueprints", Garage.BlueprintsFound, Garage.Blueprints.Length, new Color(0.35f, 0.7f, 1f));

            VisualElement tip = Box(side, "world-tile");
            Text(tip, director.Waypoint.HasValue ? "Going to " + (director.WaypointName.Length > 1 ? director.WaypointName : "your marker") : "Where to?", "world-tip-title");
            Text(tip, director.Waypoint.HasValue ? "Click the marker again to remove it." : "Click anywhere to set a marker. Mouse wheel: closer. Drag: move.", "world-tip");
            string rumor = director.Rumor(0);
            if (rumor != null)
            {
                VisualElement talk = Box(side, "world-tile");
                Text(talk, "They say...", "world-tip-title");
                Text(talk, rumor, "world-tip");
            }
        }

        private void Progress(VisualElement parent, string title, PlaceKind kind, Color color)
        {
            director.Count(kind, out int have, out int all);
            Line(parent, title, have, all, color);
        }

        /// <summary>One thing to collect: its colour on the map, its name, how many, and a thin bar.</summary>
        private void Line(VisualElement parent, string title, int have, int all, Color color)
        {
            VisualElement line = Box(parent, "world-line");
            Box(line, "world-dot").style.backgroundColor = color;
            Text(line, title, "world-line-name");
            Text(line, have + " / " + all, "world-line-value").style.color = have == all ? Gold : Pale;
            Bar(parent, all > 0 ? have / (float)all : 0f, color, "world-thin");
        }

        private static void Bar(VisualElement parent, float share, Color color, string style)
        {
            VisualElement fill = Box(Box(parent, style), "world-fill");
            fill.style.width = Length.Percent(100f * Mathf.Clamp01(share));
            fill.style.backgroundColor = color;
        }

        /// <summary>Where the name of a city is written.</summary>
        private static Vector3 CityName(Town town) => town.Centre + new Vector3(0f, 0f, town.Biome == Biome.Snow ? -town.Radius - 110f : town.Radius + 120f);

        /// <summary>The point nearest to the middle of a road where its shield does not cover the name of a place.</summary>
        private Vector2 FreeSpot(WildRoad road)
        {
            int half = road.Points.Count / 2, reach = road.Points.Count * 2 / 5;
            for (int off = 0; off <= reach; off++)
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector2 at = At(road.Points[half + off * side]);
                    bool free = true;
                    foreach (Place place in WorldMap.Places)
                    {
                        bool city = place.Kind == PlaceKind.City;
                        if (!city && (place.Kind != PlaceKind.Landmark || place.Biome == Biome.Home || !director.Found(place))) continue;
                        Vector2 name = At(city ? CityName(WorldMap.Towns.Find(t => t.Id == place.Id)) : place.Position + new Vector3(0f, 0f, -85f)) - at;
                        if (Mathf.Abs(name.x) < 105f && name.y > (city ? -44f : -24f) && name.y < 37f) { free = false; break; }
                    }
                    if (free) return at;
                }
            return At(road.Points[half]);
        }

        /// <summary>The number of a highway on its shield, with the name below, about halfway along the road.</summary>
        private void Shield(WildRoad road)
        {
            VisualElement box = Box(names, "world-road");
            box.pickingMode = PickingMode.Ignore;
            VisualElement shield = Box(box, "world-shield");
            shield.pickingMode = PickingMode.Ignore;
            shield.generateVisualContent += DrawShield;
            Text(shield, WorldMap.Number(road.Name).ToString(), "world-shield-number");
            Text(box, road.Name, "world-road-name");
            Vector2 at = FreeSpot(road);
            box.style.left = at.x - 85f;
            box.style.top = at.y - 14f;
        }

        private static void DrawShield(MeshGenerationContext context)
        {
            Vector2 size = context.visualElement.contentRect.size;
            Painter2D p = context.painter2D;
            for (int pass = 0; pass < 2; pass++)
            {
                float edge = pass * 2f, l = edge, r = size.x - edge, t = edge, b = size.y + 1f - edge, m = size.x * 0.5f;
                p.fillColor = pass == 0 ? Color.white : new Color(0.13f, 0.32f, 0.72f);
                p.BeginPath();
                p.MoveTo(new Vector2(l + 3f, t));
                p.QuadraticCurveTo(new Vector2(m, t + 3f), new Vector2(r - 3f, t));
                p.QuadraticCurveTo(new Vector2(r + 1f, b * 0.62f), new Vector2(m, b));
                p.QuadraticCurveTo(new Vector2(l - 1f, b * 0.62f), new Vector2(l + 3f, t));
                p.ClosePath();
                p.Fill();
            }
        }

        private void Name(string text, Vector3 position, string style)
        {
            Label label = Text(names, text, style);
            Vector2 at = At(position);
            label.style.left = at.x - 110f;
            label.style.top = at.y - 12f;
        }
    }

    /// <summary>A small bar above the minimap that shows up for a moment when explorer points come in.</summary>
    public sealed class ExplorerWidget
    {
        private readonly GameDirector director;
        private readonly VisualElement box, fill;
        private readonly Label gain, level;
        private float shown, time;
        private int sum;

        public ExplorerWidget(VisualElement root, GameDirector game)
        {
            director = game;
            box = new VisualElement { pickingMode = PickingMode.Ignore };
            box.AddToClassList("explorer");
            box.AddToClassList("play-hud");
            root.Insert(1, box);
            VisualElement line = new VisualElement();
            line.AddToClassList("explorer-line");
            box.Add(line);
            line.Add(level = new Label());
            level.AddToClassList("explorer-level");
            line.Add(gain = new Label());
            gain.AddToClassList("explorer-gain");
            VisualElement track = new VisualElement();
            track.AddToClassList("explorer-track");
            box.Add(track);
            track.Add(fill = new VisualElement());
            fill.AddToClassList("explorer-fill");
            Place();
            Garage.Changed += Place;
            shown = Fraction(out _);
            box.style.opacity = 0f;
            director.XpGained += Gained;
        }

        private void Place() => box.style.bottom = MapWidget.Top + 10f;

        public void Dispose()
        {
            director.XpGained -= Gained;
            Garage.Changed -= Place;
        }

        private void Gained(int amount)
        {
            sum = time > 0f ? sum + amount : amount;
            time = 3f;
            gain.text = "+" + sum + " XP";
        }

        private float Fraction(out int at)
        {
            at = director.Level;
            float from = GameDirector.XpFor(at), to = GameDirector.XpFor(at + 1);
            return at + (director.Xp - from) / (to - from);
        }

        public void Update(float dt)
        {
            if (time <= 0f) return;
            time -= dt;
            float goal = Fraction(out _);
            shown = Mathf.Lerp(shown, goal, 1f - Mathf.Exp(-5f * dt));
            if (goal - shown < 0.004f) shown = goal;
            level.text = "LEVEL " + (Mathf.FloorToInt(shown) + 1);
            fill.style.width = Length.Percent(100f * (shown - Mathf.Floor(shown)));
            box.style.opacity = Mathf.Clamp01(time / 0.5f);
            gain.style.scale = new Scale(Vector2.one * (1f + 0.35f * Mathf.Clamp01((time - 2.8f) / 0.2f)));
        }
    }
}
