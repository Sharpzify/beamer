using System;
using System.Collections.Generic;
using Beamer.Effects;
using Beamer.Game;
using Beamer.World;
using UnityEngine;
using UnityEngine.UIElements;

namespace Beamer.UI
{
    /// <summary>
    /// The first screen: start, pick a city and a car. The camera goes slowly around the car where it stands,
    /// and a sunset gradient lies over the picture.
    /// </summary>
    public sealed class HomeMenu
    {
        private sealed class Spot { public string Name, Line; public Town Town; public bool Here; }

        private readonly GameDirector director;
        private readonly Beamer.Vehicle.CubeCarController car;
        private readonly VisualElement screen;
        private readonly Label mapName, mapLine, carName, carLine, wallet;
        private readonly Button start, update;
        private readonly Beamer.Core.GameUpdate updater;
        private readonly UpdateScreen news;
        private string shownUpdate = "";
        private readonly Texture2D sunset;
        private readonly Action play;
        private readonly List<Spot> spots = new List<Spot>();
        private int spot, pick;
        private float settle, spin;
        private Beamer.Camera.ChaseCamera chase;

        public bool Open { get; private set; }

        public HomeMenu(VisualElement root, GameDirector game, Beamer.Vehicle.CubeCarController vehicle, Beamer.Core.GameUpdate updates, Action begin, Action garage, Action driver, Action settings, Action quit)
        {
            director = game;
            car = vehicle;
            updater = updates;
            play = begin;
            screen = Box(root, "home");
            screen.PlaceBehind(root.Q("pause"));
            sunset = Sunset();
            screen.style.backgroundImage = Background.FromTexture2D(sunset);
            VisualElement side = Box(screen, "home-side");
            Text(side, "BEAMER", "home-title");
            Text(side, "Drive it like you borrowed it", "home-tag");
            start = Press(side, "START", "home-start", Begin);
            start.name = "home-start";
            Picker(side, "MAP", "home-map", out mapName, out mapLine, ChangeMap);
            Picker(side, "CAR", "home-car", out carName, out carLine, ChangeCar);
            VisualElement row = Box(side, "home-row");
            Press(row, "Garage", "home-button", garage).name = "home-garage";
            Press(row, "Driver", "home-button", driver).name = "home-driver";
            Press(row, "Settings", "home-button", settings).name = "home-settings";
            Press(row, "Quit", "home-button", quit).name = "home-quit";
            VisualElement web = Box(side, "home-row");
            web.AddToClassList("home-row--web");
            Press(web, "GitHub", "home-button", Beamer.Core.GameUpdate.OpenPage).name = "home-github";
            update = Press(web, "", "home-button", updater.Install);
            update.name = "home-update";
            update.AddToClassList("home-update");
            wallet = Text(side, "", "home-wallet");
            news = new UpdateScreen(screen, update, updater);
            screen.style.display = DisplayStyle.None;
        }

        public void Dispose()
        {
            UnityEngine.Object.Destroy(sunset);
            news.Dispose();
        }

        private static VisualElement Box(VisualElement parent, string style)
        {
            VisualElement box = new VisualElement();
            box.AddToClassList(style);
            parent.Add(box);
            return box;
        }

        private static Label Text(VisualElement parent, string text, string style)
        {
            Label label = new Label(text) { pickingMode = PickingMode.Ignore };
            label.AddToClassList(style);
            parent.Add(label);
            return label;
        }

        private static Button Press(VisualElement parent, string text, string style, Action action)
        {
            Button button = new Button(action) { text = text };
            button.AddToClassList(style);
            parent.Add(button);
            return button;
        }

        private static void Picker(VisualElement parent, string title, string id, out Label name, out Label line, Action<int> change)
        {
            VisualElement box = Box(parent, "home-picker");
            Text(box, title, "home-label");
            VisualElement row = Box(box, "home-choice");
            Press(row, "<", "home-arrow", () => change(-1)).name = id + "-previous";
            VisualElement words = Box(row, "home-words");
            name = Text(words, "", "home-name");
            line = Text(words, "", "home-line");
            Press(row, ">", "home-arrow", () => change(1)).name = id + "-next";
        }

        /// <summary>Violet at the top, pink in the middle, orange at the bottom, and clear on the right where the car is.</summary>
        private static Texture2D Sunset()
        {
            const int w = 128, h = 72;
            Texture2D picture = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = "Sunset", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            Color low = new Color(1f, 0.55f, 0.2f), middle = new Color(0.9f, 0.24f, 0.46f), high = new Color(0.24f, 0.12f, 0.5f);
            Color[] pixels = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float u = x / (w - 1f), v = y / (h - 1f), t = Mathf.Clamp01(v * 0.92f + u * 0.16f);
                    Color color = t < 0.45f ? Color.Lerp(low, middle, t / 0.45f) : Color.Lerp(middle, high, (t - 0.45f) / 0.55f);
                    color.a = Mathf.Lerp(0.94f, 0.1f, Mathf.SmoothStep(0f, 1f, (u - 0.2f) / 0.5f));
                    pixels[y * w + x] = color;
                }
            picture.SetPixels(pixels);
            picture.Apply(false, true);
            return picture;
        }

        /// <param name="playing">Coming back from a drive: the first choice is to go on from here.</param>
        public void Show(bool playing)
        {
            Open = true;
            screen.style.display = DisplayStyle.Flex;
            chase = UnityEngine.Camera.main.GetComponent<Beamer.Camera.ChaseCamera>();
            chase.enabled = false;
            spots.Clear();
            if (playing) spots.Add(new Spot { Name = "RIGHT HERE", Line = "Go on where you stopped", Here = true });
            spots.Add(new Spot { Name = "BEAMER CITY", Line = "Where it all starts" });
            foreach (Town town in WorldMap.Towns)
            {
                spots.Add(new Spot { Name = town.Name, Line = town.Line, Town = town });
            }
            spot = 0;
            if (!playing) settle = 1f;
            Refresh();
        }

        /// <summary>Something may have been bought in the garage.</summary>
        public void Refresh()
        {
            pick = Mathf.Max(0, Array.IndexOf(Garage.Cars, Garage.Car));
            Write();
        }

        private void Write()
        {
            Spot place = spots[spot];
            CarSpec spec = Garage.Cars[pick];
            bool owned = Garage.Owned(spec);
            mapName.text = place.Name;
            bool locked = place.Town != null && !director.CityOpen(place.Town);
            mapLine.text = locked ? (place.Town.Id == "mesa" ? "Lost in a sandstorm. " : place.Town.Id == "bay" ? "The roads are blown up. " : "Buried by an avalanche. ") + director.CityPrice(place.Town) : place.Line;
            carName.text = spec.Name;
            carLine.text = owned ? spec.Line : "Not yours yet. " + (Garage.Missing(spec) != null ? "Find its blueprints first." : "Buy it in the garage.");
            mapName.style.opacity = locked ? 0.55f : 1f;
            carName.style.opacity = owned ? 1f : 0.55f;
            // A city can be opened right here as well.
            bool open = locked && director.LevelFor(place.Town) && director.CanPay(place.Town.Price);
            start.SetEnabled(open || owned && !locked);
            start.text = open ? "UNLOCK" : owned && !locked ? "START" : "LOCKED";
            wallet.text = "Level " + (director.Level + 1) + "  \u2022  " + director.Title + "     " + director.WalletText + " points";
        }

        private void ChangeMap(int by)
        {
            spot = (spot + by + spots.Count) % spots.Count;
            CarAudio.Beep();
            Write();
            Stand();
        }

        /// <summary>Puts the car where the drive would begin.</summary>
        private void Stand()
        {
            Spot place = spots[spot];
            if (place.Here || place.Town != null && !director.CityOpen(place.Town)) return;
            Vector3 at;
            Quaternion turn;
            if (place.Town == null) RoadGraph.RandomStart(out at, out turn);
            else
            {
                // On the highway, a little before the first junction, looking into the city.
                WildRoad way = WorldMap.Roads.Find(r => r.Highway && r.Biome == place.Town.Biome);
                at = way.At(way.Length - 45f, out Vector3 along);
                at += Vector3.Cross(Vector3.up, along) * 5.7f + Vector3.up * 0.15f;
                turn = Quaternion.LookRotation(along);
            }
            director.ComeAlong();
            car.StartAt(at, turn);
            settle = 1f;
        }

        private void ChangeCar(int by)
        {
            pick = (pick + by + Garage.Cars.Length) % Garage.Cars.Length;
            CarAudio.Beep();
            CarSpec spec = Garage.Cars[pick];
            if (Garage.Owned(spec) && spec != Garage.Car)
            {
                Garage.Choose(spec);
                director.FitCar(true);
                settle = Mathf.Max(settle, 0.7f);
            }
            Write();
        }

        private void Begin()
        {
            if (!Open || !start.enabledSelf || news.Open) return;
            Town town = spots[spot].Town;
            if (town != null && !director.CityOpen(town))
            {
                if (director.UnlockCity(town)) { Write(); Stand(); }
                return;
            }
            Open = false;
            screen.style.display = DisplayStyle.None;
            if (chase != null) chase.enabled = true;
            CarAudio.Chime();
            play();
        }

        private void ShowUpdate()
        {
            news.Update();
            string text = updater.Text;
            if (text == shownUpdate) return;
            update.text = shownUpdate = text;
            update.SetEnabled(updater.CanPress);
            update.EnableInClassList("home-update--ready", updater.CanPress);
        }

        /// <summary>Time runs for a moment after the car was put down, so it settles on its springs; then the world stands still.</summary>
        public void Update(float dt, bool covered)
        {
            if (!Open) return;
            ShowUpdate();
            settle -= dt;
            Time.timeScale = settle > 0f && !covered ? 1f : 0f;
            if (!covered && Beamer.Input.DriveInput.ActionPressed) { if (news.Open) { news.CloseNote(); return; } Begin(); return; }
            UnityEngine.Camera camera = UnityEngine.Camera.main;
            if (camera == null) return;
            spin += dt * 9f;
            float far = car.Spec.Half.z * 1.9f + 3.6f;
            Quaternion around = Quaternion.Euler(0f, car.transform.eulerAngles.y + 205f + 38f * Mathf.Sin(spin * Mathf.Deg2Rad * 1.7f), 0f);
            Vector3 focus = car.transform.position + Vector3.up * (car.Spec.Half.y * 1.1f), eye = focus + around * Vector3.back * far + Vector3.up * (0.7f + car.Spec.Half.y * 0.9f);
            Quaternion look = Quaternion.LookRotation(focus - eye);
            // Turned a little to the left, which moves the car to the right of the menu.
            camera.transform.SetPositionAndRotation(eye, look * Quaternion.Euler(-4f, -15f, 0f));
            camera.fieldOfView = 46f;
        }
    }
}
