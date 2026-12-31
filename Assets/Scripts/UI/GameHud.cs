using Beamer.Game;
using Beamer.World;
using UnityEngine;
using UnityEngine.UIElements;

namespace Beamer.UI
{
    /// <summary>Event timer, prompts, controls help and the pause menu. Score, health, map, warnings, settings and game over have their own classes.</summary>
    public sealed class GameHud : MonoBehaviour
    {
        private Beamer.Vehicle.CubeCarController car;
        private GameDirector director;
        private Label prompt, banner, bannerDetail, activityTime, activityInfo, pizzaValue;
        private VisualElement bannerBox, bannerStars, activity, help, pause, pauseCard, compass, pizza, pizzaFill;
        private ScoreWidget scoreWidget;
        private HealthWidget healthWidget;
        private SettingsMenu settings;
        private MapWidget map;
        private WorldMapScreen worldMap;
        private ExplorerWidget explorer;
        private DiscoveryWidget discovery;
        private GarageScreen garage;
        private ChestWidget chest;
        private AlertWidget alerts;
        private GameOverScreen gameOver;
        private WantedWidget wanted;
        private BustedScreen busted;
        private HomeMenu home;
        private DriverScreen driver;
        private BagScreen bag;
        private QuickBar quick;
        private FootWidget foot;
        private VisualElement cluster;
        private bool locked;
        private string lastBanner = "";
        private float refresh, mapRefresh, helpTime = 14f, bannerAge, lastBannerTime, starAge;
        private int drawnStars = -1;
        private bool paused, filling;
        private Button pauseMenu, testButton;
        private Label testTag;
        private float fuelZoom = 1f, lastFuel = 1f;
        private VisualElement gas;
        private Label compassTurn;
        private System.Collections.Generic.List<VisualElement> playHud;
        private bool hudHidden;
        private float compassAngle;
        private Transform view;

        public void Initialize(Beamer.Vehicle.CubeCarController vehicle, GameDirector game)
        {
            car = vehicle;
            director = game;
            view = UnityEngine.Camera.main.transform;
        }

        private void Start()
        {
            VisualElement root = GetComponent<UIDocument>().rootVisualElement;
            // Name the font: with Unity's own fallback the letters were sometimes spaced wrongly for a whole session.
            root.style.unityFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            root.style.unityTextGenerator = TextGeneratorType.Standard;
            scoreWidget = new ScoreWidget(root, director, car);
            healthWidget = new HealthWidget(root);
            map = new MapWidget(root, director, car);
            alerts = new AlertWidget(root, director, car);
            wanted = new WantedWidget(root, director);
            gameOver = new GameOverScreen(root, director, Quit);
            busted = new BustedScreen(root, director, Quit);
            settings = new SettingsMenu(root, () => ShowSettings(false));
            prompt = root.Q<Label>("prompt");
            gas = root.Q("gas-widget");
            bannerBox = root.Q("banner");
            banner = root.Q<Label>("banner-title");
            bannerDetail = root.Q<Label>("banner-detail");
            activity = root.Q("activity");
            activityTime = root.Q<Label>("activity-time");
            activityInfo = root.Q<Label>("activity-info");
            compass = root.Q("compass");
            compassTurn = root.Q<Label>("compass-turn");
            pizza = root.Q("pizza");
            pizzaFill = root.Q("pizza-fill");
            pizzaValue = root.Q<Label>("pizza-value");
            pauseMenu = root.Q<Button>("pause-menu");
            testButton = root.Q<Button>("pause-test");
            testButton.clicked += ToggleTesting;
            bannerStars = root.Q("banner-stars");
            bannerStars.generateVisualContent += DrawStars;
            pauseCard = root.Q("pause-card");
            help = root.Q("help");
            pause = root.Q("pause");
            compass.generateVisualContent += DrawCompass;
            FrostedGlass.Attach(pauseCard, 20f);
            FrostedGlass.Attach(root.Q(className: "settings-card"), 20f);
            root.Q<Button>("pause-resume").clicked += () => SetPaused(false);
            root.Q<Button>("pause-settings").clicked += () => ShowSettings(true);
            root.Q<Button>("pause-home").clicked += () => { SetPaused(false); director.GoHome(); };
            root.Q<Button>("pause-quit").clicked += Quit;
            root.Q<Button>("pause-menu").clicked += () => { Show(pause, false); home.Show(true); };
            worldMap = new WorldMapScreen(root, director, car, () => ShowWorldMap(false));
            garage = new GarageScreen(root, director, car, () => ShowGarage(false));
            chest = new ChestWidget(root, director);
            explorer = new ExplorerWidget(root, director);
            root.Q<Button>("pause-garage").clicked += () => { SetPaused(false); if (director.GarageOpen) ShowGarage(true); };
            discovery = new DiscoveryWidget(root, director);
            bag = new BagScreen(root, director, () => ShowBag(false));
            quick = new QuickBar(root);
            foot = new FootWidget(root, director);
            cluster = root.Q("hud-cluster");
            playHud = root.Query(className: "play-hud").ToList();
            FrostedGlass.Attach(root.Q(className: "garage-card"), 20f);
            testTag = new Label("TEST MODE   Ctrl+F to leave") { pickingMode = PickingMode.Ignore };
            testTag.AddToClassList("test-tag");
            root.Add(testTag);
            Show(testTag, false);
            home = new HomeMenu(root, director, car, () => SetPaused(false), () => ShowGarage(true), () => driver.Show(), () => ShowSettings(true), Quit);
            driver = new DriverScreen(root, () => home.Refresh());
            FrostedGlass.Attach(root.Q(className: "driver-card"), 20f);
            SetPaused(true);
            Show(pause, false);
            home.Show(false);
            if (!Profile.Made) driver.Show();
        }

        private void OnDestroy()
        {
            Time.timeScale = 1f;
            LockMouse(false);
            scoreWidget?.Dispose();
            worldMap?.Dispose();
            garage?.Dispose();
            map?.Dispose();
            home?.Dispose();
            driver?.Dispose();
            busted?.Dispose();
            explorer?.Dispose();
        }

        private static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void SetPaused(bool value)
        {
            paused = value;
            Time.timeScale = value ? 0f : 1f;
            ShowSettings(false);
            Show(pause, value);
            pauseMenu.SetEnabled(director.Current == GameDirector.Activity.None);
            testButton.SetEnabled(director.GarageOpen);
        }

        /// <summary>The big map stops the game, like the pause menu.</summary>
        private void ShowWorldMap(bool visible)
        {
            paused = visible;
            Time.timeScale = visible ? 0f : 1f;
            worldMap.Show(visible);
        }

        private void ShowBag(bool visible, GameDirector.Shop shop = null)
        {
            paused = visible;
            Time.timeScale = visible ? 0f : 1f;
            bag.Show(visible, shop);
        }

        /// <summary>On foot the mouse looks around, so it must not leave the window.</summary>
        private void LockMouse(bool on)
        {
            if (on == locked) return;
            locked = on;
            UnityEngine.Cursor.lockState = on ? CursorLockMode.Locked : CursorLockMode.None;
            UnityEngine.Cursor.visible = !on;
        }

        private void ShowGarage(bool visible)
        {
            paused = visible || home.Open;
            Time.timeScale = paused ? 0f : 1f;
            garage.Show(visible, home.Open);
            if (home.Open) home.Refresh();
        }

        private void ShowSettings(bool visible)
        {
            settings.Show(visible);
            bool menu = home != null && home.Open;
            if (menu) Show(pause, visible); // the settings lie on the same sheet as the pause menu
            Show(pauseCard, !visible && !menu);
        }

        private static void Show(VisualElement element, bool visible) =>
            element.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;

        private void Update()
        {
            if (car == null || director == null) return;
            if (paused != hudHidden)
            {
                // Nothing of the driving display shines through a menu.
                hudHidden = paused;
                foreach (VisualElement part in playHud) part.style.visibility = paused ? Visibility.Hidden : StyleKeyword.Null;
            }
            FrostedGlass.MenuOpen = paused;
            FrostedGlass.WaterOpen = worldMap.Open;
            FrostedGlass.HudShown = !paused && director.HasTarget;
            if (Beamer.Input.DriveInput.PausePressed && !director.GameOver)
            {
                if (driver.Open) driver.Cancel();
                else if (garage.Open) ShowGarage(false);
                else if (bag.Open) ShowBag(false);
                else if (worldMap.Open) ShowWorldMap(false);
                else if (settings.Open) ShowSettings(false); else if (!home.Open) SetPaused(!paused);
            }
            if (director.Visit != null) { GameDirector.Shop shop = director.Visit; director.Visit = null; if (!paused) ShowBag(true, shop); }
            else if (Beamer.Input.DriveInput.BagPressed && !director.GameOver && (bag.Open || !paused)) ShowBag(!bag.Open);
            LockMouse(director.OnFoot && !paused && !director.GameOver);
            if (Beamer.Input.DriveInput.MapPressed && !director.GameOver && (worldMap.Open || !paused)) ShowWorldMap(!worldMap.Open);
            if (Beamer.Input.DriveInput.GaragePressed && !driver.Open && (garage.Open || !paused && director.GarageOpen)) ShowGarage(!garage.Open);
            if (Beamer.Input.DriveInput.MapZoom != 0 && !paused && !director.GameOver) map.Zoom(Beamer.Input.DriveInput.MapZoom);
            home.Update(Mathf.Min(Time.unscaledDeltaTime, 0.05f), garage.Open || settings.Open || driver.Open);
            driver.Update(Mathf.Min(Time.unscaledDeltaTime, 0.05f));
            garage.Update(Time.unscaledDeltaTime);
            worldMap.Bake();
            if (Beamer.Input.DriveInput.TestPressed && !director.GameOver) ToggleTesting();
            if (Beamer.Input.DriveInput.SpotPressed && !director.GameOver && !home.Open) director.NoteSpot();
            if (Beamer.Input.DriveInput.HelpPressed) helpTime = helpTime > 0f ? 0f : 60f;
            if (!home.Open) helpTime -= Time.unscaledDeltaTime;

            if (!paused)
            {
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                scoreWidget.Update(dt);
                healthWidget.Update(Mathf.Clamp01(director.Vitality), car.Protected && !director.OnFoot, dt);
                quick.Update(director.OnFoot && !director.GameOver, director.Gun);
                foot.Update();
                cluster.style.display = director.OnFoot ? DisplayStyle.None : DisplayStyle.Flex;
                alerts.Update(dt);
                explorer.Update(dt);
                chest.Update(dt);
                discovery.Update(dt);
                wanted.Update(dt);
                gameOver.Update(dt);
                busted.Update(dt);
                UpdateFuelZoom(dt);
                AnimateBanner(dt);
            }

            mapRefresh += Time.unscaledDeltaTime;
            if (mapRefresh > 0.015f)
            {
                map.Repaint(paused ? 0f : Mathf.Min(mapRefresh, 0.1f));
                mapRefresh = 0f;
            }
            if (director.HasTarget)
            {
                Vector3 local = director.OnFoot ? Quaternion.Euler(0f, -view.eulerAngles.y, 0f) * (director.Target - car.Place) : car.transform.InverseTransformPoint(director.Target);
                compassAngle = Mathf.LerpAngle(compassAngle, Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, 1f - Mathf.Exp(-9f * Time.unscaledDeltaTime));
                compass.MarkDirtyRepaint();
            }

            refresh += Time.unscaledDeltaTime;
            if (refresh < 0.06f) return;
            refresh = 0f;
            Show(help, helpTime > 0f && !paused && !director.GameOver);
            Show(prompt, director.Prompt.Length > 0);
            prompt.text = director.Prompt;

            Show(activity, director.Current != GameDirector.Activity.None);
            Show(compass, director.HasTarget);
            if (director.HasTarget) compassTurn.text = DistanceText();
            activityTime.text = GameDirector.FormatTime(director.ActivityTime);
            activityInfo.text = director.ActivityInfo;

            bool hurry = director.ClockRunsDown && !director.CountingDown && director.ActivityTime < 6f;
            activityTime.style.color = hurry ? new Color(1f, 0.36f, 0.33f) : new Color(0.98f, 0.99f, 1f);
            activityTime.style.scale = new Scale(Vector2.one * (hurry ? 1.12f + Mathf.Sin(Time.time * 12f) * 0.08f : 1f));

            bool delivering = director.Current == GameDirector.Activity.Delivery;
            Show(pizza, delivering);
            if (!delivering) return;
            pizzaFill.style.width = Length.Percent(director.PizzaCondition * 100f);
            pizzaFill.style.backgroundColor = Color.Lerp(new Color(1f, 0.33f, 0.28f), new Color(1f, 0.76f, 0.28f), director.PizzaCondition);
            pizzaValue.text = "PIZZA " + Mathf.RoundToInt(director.PizzaCondition * 100f) + "%";
        }

        /// <summary>The fuel gauge jumps out when the tank has just become full.</summary>
        /// <summary>Temporary: Ctrl+F or the button in the pause menu.</summary>
        private void ToggleTesting()
        {
            director.ToggleTesting();
            garage.Reload();
            if (home.Open) home.Refresh();
            if (worldMap.Open) worldMap.Show(true);
            Show(testTag, Garage.Testing);
            testButton.text = Garage.Testing ? "Test mode: on" : "Test mode: off";
#if UNITY_EDITOR
            // Ctrl+F is also "Find" in the editor, which takes the keyboard away from the game.
            UnityEditor.EditorApplication.delayCall += () => UnityEditor.EditorApplication.ExecuteMenuItem("Window/General/Game");
#endif
        }

        private void UpdateFuelZoom(float dt)
        {
            float fuel = car.FuelFraction;
            if (fuel > lastFuel + 0.0001f) filling = true;
            lastFuel = fuel;
            if (filling && fuel >= 0.999f) { filling = false; fuelZoom = 0f; }
            if (fuelZoom >= 1f) return;
            fuelZoom = Mathf.Min(1f, fuelZoom + dt / HealthWidget.ZoomSeconds);
            gas.style.scale = new Scale(Vector2.one * (1f + HealthWidget.Bump(fuelZoom) * 0.9f));
        }

        /// <summary>Banners pop in and fade out; delivery stars land one after another.</summary>
        private void AnimateBanner(float dt)
        {
            bool visible = director.BannerTime > 0f && director.BannerFind == null;
            Show(bannerBox, visible);
            if (!visible) { lastBanner = ""; lastBannerTime = 0f; return; }
            if (director.Banner != lastBanner || director.BannerTime > lastBannerTime + 0.01f)
            {
                lastBanner = director.Banner;
                bannerAge = 0f;
                starAge = 0f;
                drawnStars = -1;
                banner.text = director.Banner;
                PlaceBanner();
                bannerDetail.text = director.BannerDetail;
                Show(bannerDetail, director.BannerDetail.Length > 0);
                Show(bannerStars, director.BannerStars > 0);
            }
            else if (!aside && director.BannerTime > 0f && director.HasTarget && !director.CountingDown && director.Banner != "GO!") PlaceBanner(); // the way to follow came later
            lastBannerTime = director.BannerTime;
            bannerAge += dt;
            float t = Mathf.Clamp01(bannerAge / 0.28f), back = t - 1f;
            float pop = 1f + back * back * (2.7f * back + 1.7f); // overshoots a little, then settles
            bannerBox.style.scale = new Scale(Vector2.one * Mathf.Lerp(aside ? 0.75f : 0.5f, 1f, pop));
            bannerBox.style.opacity = Mathf.Min(t * 2f, director.BannerTime / 0.35f);
            if (director.BannerStars <= 0) return;
            starAge += dt;
            int landed = Mathf.Clamp((int)((starAge - 0.15f) / 0.16f), 0, director.BannerStars);
            if (landed == drawnStars) return;
            if (landed > 0) Beamer.Effects.CarAudio.Tick(landed);
            drawnStars = landed;
            bannerStars.MarkDirtyRepaint();
        }

        private bool aside;

        /// <summary>
        /// With a way to follow, messages go to the top left corner, out of the driver's view. Otherwise they stay in the
        /// middle, but small. Only the numbers of a countdown are as big as ever.
        /// </summary>
        private void PlaceBanner()
        {
            bool counting = director.CountingDown || director.Banner == "GO!";
            aside = director.HasTarget && !counting;
            bannerBox.EnableInClassList("banner--aside", aside);
            bannerBox.EnableInClassList("banner--small", !aside && !counting);
            banner.style.fontSize = aside ? Mathf.Min(26f, 400f / Mathf.Max(1, director.Banner.Length)) : Mathf.Min(46f, 960f / Mathf.Max(1, director.Banner.Length)) * (counting ? 1f : 0.7f);
        }

        private void DrawStars(MeshGenerationContext context)
        {
            Painter2D p = context.painter2D;
            for (int n = 0; n < 5; n++)
            {
                Vector2 centre = new Vector2(22f + n * 44f, 22f);
                p.fillColor = n < drawnStars ? new Color(1f, 0.8f, 0.25f) : new Color(0.04f, 0.06f, 0.09f, 0.6f);
                p.BeginPath();
                for (int i = 0; i < 10; i++)
                {
                    float angle = i * Mathf.PI / 5f - Mathf.PI * 0.5f, radius = i % 2 == 0 ? 19f : 8.5f;
                    Vector2 at = centre + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                    if (i == 0) p.MoveTo(at); else p.LineTo(at);
                }
                p.ClosePath();
                p.Fill();
            }
        }

        /// <summary>How far it still is along the roads, with the name of the place if it has one.</summary>
        private string DistanceText()
        {
            float metres = 0f;
            for (int i = 0; i + 1 < director.RouteToTarget && i + 1 < director.RoutePoints.Count; i++) metres += (director.RoutePoints[i + 1] - director.RoutePoints[i]).magnitude;
            string far = Beamer.Core.GameSettings.Metric ? metres < 950f ? Mathf.RoundToInt(metres / 10f) * 10 + " M" : (metres / 1000f).ToString("F1") + " KM"
                : metres < 300f ? Mathf.RoundToInt(metres * 3.281f / 20f) * 20 + " FT" : (metres / 1609f).ToString("F1") + " MI";
            return director.Guided && director.WaypointName.Length > 1 ? director.WaypointName + "  " + far : far;
        }

        private readonly Vector2[] arrow = new Vector2[4];

        /// <summary>An arrow of yellow frosted glass at the top of the screen that points straight at the target.</summary>
        private void DrawCompass(MeshGenerationContext context)
        {
            Vector2 centre = new Vector2(42f, 42f);
            float a = compassAngle * Mathf.Deg2Rad;
            Vector2 forward = new Vector2(Mathf.Sin(a), -Mathf.Cos(a)), right = new Vector2(-forward.y, forward.x);
            arrow[0] = centre + forward * 38f;
            arrow[1] = centre - forward * 25f + right * 27f;
            arrow[2] = centre - forward * 12f;
            arrow[3] = centre - forward * 25f - right * 27f;
            FrostedGlass.Shape(context, compass, centre, arrow, 8f, new Color(1f, 0.84f, 0.2f), new Color(1f, 0.68f, 0.03f));
        }
    }
}
