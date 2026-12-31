using Beamer.Effects;
using Beamer.Game;
using Beamer.World;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using UnityEngine.UIElements;

namespace Beamer.Core
{
    /// <summary>Builds the whole game at start-up: city, car, traffic, camera and HUD.</summary>
    public sealed class BeamerBootstrap : MonoBehaviour
    {
        private void Awake()
        {
            FactoryReset.Finish();
            Time.timeScale = 1f; // stays at 0 if the last play session ended on the pause menu
            ApplyStylizedLighting();
            if (!CityKit.Load()) return;

            Transform city = new GameObject("City").transform;
            ShopRoom.Prepare();
            CityBuilder.Build(city);
            RoadGraph.Build();
            new GameObject("Effects").AddComponent<Fx>();

            Beamer.Vehicle.CubeCarController car = CreateCar(out Beamer.Vehicle.CarDamage damage, out Bounds shell);
            if (car == null) return;
            for (int i = 0; i < 3; i++)
                CreateSoftBodyBox(CityBuilder.StuntLot + new Vector3(i == 1 ? 15f : 18f + i, 1.2f, 3f + i * 1.8f), car.Body, shell);

            WorldStreamer world = new GameObject("World").AddComponent<WorldStreamer>();
            world.Initialize(car, city.gameObject);
            TrafficManager traffic = new GameObject("Traffic").AddComponent<TrafficManager>();
            traffic.Initialize(car);
            world.SetTraffic(traffic);
            new GameObject("Water").AddComponent<WaterLook>().Initialize(car);
            Random.InitState(System.Environment.TickCount); // the city is always the same, what happens in it is not
            Beamer.Camera.ChaseCamera chase = CreateCamera(car.transform);
            GameDirector director = new GameObject("Game Director").AddComponent<GameDirector>();
            director.Initialize(car, damage, traffic, chase);
            new GameObject("Mood").AddComponent<WorldMood>().Initialize(car, director);
            new GameObject("Route Arrows").AddComponent<RouteArrows>().Initialize(director, car.transform);
            new GameObject("Frosted Glass").AddComponent<Beamer.UI.FrostedGlass>();
            new GameObject("Occlusion").AddComponent<Occlusion>().Initialize(city.gameObject, traffic, director);
            CreateHud(car, director);
            gameObject.AddComponent<Beamer.Performance.AdaptiveQuality>();
        }

        private static Beamer.Vehicle.CubeCarController CreateCar(out Beamer.Vehicle.CarDamage damage, out Bounds shell)
        {
            damage = null;
            shell = new Bounds(new Vector3(0f, 0.75f, 0f), new Vector3(1.8f, 1f, 4.4f));
            GameObject car = new GameObject("Player Car");
            RoadGraph.RandomStart(out Vector3 start, out Quaternion turn);
            car.transform.SetPositionAndRotation(start, turn);
            Beamer.Vehicle.CubeCarController controller = car.AddComponent<Beamer.Vehicle.CubeCarController>();
            car.AddComponent<Beamer.Input.DriveInput>();
            CarEffects effects = car.AddComponent<CarEffects>();
            effects.Initialize(controller);
            damage = car.AddComponent<Beamer.Vehicle.CarDamage>();
            damage.Initialize(controller);
            Beamer.Vehicle.CarBuilder.Fit(controller, damage, effects, true);
            car.AddComponent<CarAudio>().Initialize(controller, effects);
            return controller;
        }

        private static Beamer.Camera.ChaseCamera CreateCamera(Transform target)
        {
            UnityEngine.Camera camera = UnityEngine.Camera.main;
            if (camera == null)
            {
                camera = new GameObject("Main Camera").AddComponent<UnityEngine.Camera>();
                camera.tag = "MainCamera";
            }
            if (camera.GetComponent<AudioListener>() == null) camera.gameObject.AddComponent<AudioListener>();
            camera.nearClipPlane = 0.2f;
            camera.farClipPlane = 900f;
            float[] cull = new float[32];
            cull[CityBuilder.PropLayer] = GameSettings.PropDistance; // small props vanish before they are big enough to notice
            camera.layerCullDistances = cull;
            Beamer.Camera.ChaseCamera chase = camera.gameObject.AddComponent<Beamer.Camera.ChaseCamera>();
            chase.SetTarget(target);
            return chase;
        }

        private static void CreateHud(Beamer.Vehicle.CubeCarController car, GameDirector director)
        {
            Canvas canvas = new GameObject("Stage 1 HUD").AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.gameObject.AddComponent<CanvasScaler>();
            canvas.gameObject.AddComponent<GraphicRaycaster>();
            GameObject labelObject = new GameObject("Performance Stats");
            labelObject.transform.SetParent(canvas.transform, false);
            Text label = labelObject.AddComponent<Text>();
            label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize = 18; label.color = Color.white; label.alignment = TextAnchor.UpperLeft;
            RectTransform rect = label.rectTransform;
            rect.anchorMin = new Vector2(0f, 1f); rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f); rect.anchoredPosition = new Vector2(12f, -12f); rect.sizeDelta = new Vector2(420f, 64f);
            labelObject.AddComponent<UnityEngine.UI.Shadow>().effectColor = new Color(0f, 0f, 0f, 0.7f);
            labelObject.AddComponent<Beamer.Performance.PerformanceOverlay>();

            GameObject hudObject = new GameObject("Beamer Driving HUD");
            hudObject.SetActive(false);
            UIDocument hudDocument = hudObject.AddComponent<UIDocument>();
            hudDocument.panelSettings = Resources.Load<PanelSettings>("UI/BeamerHudPanelSettings");
            hudDocument.visualTreeAsset = Resources.Load<VisualTreeAsset>("UI/BeamerHud");
            if (hudDocument.panelSettings == null || hudDocument.visualTreeAsset == null)
                Debug.LogError("Beamer HUD assets are missing from Assets/Resources/UI.");
            hudObject.AddComponent<Beamer.UI.BeamerHudController>().Initialize(car);
            hudObject.AddComponent<Beamer.UI.GameHud>().Initialize(car, director);
            hudObject.SetActive(true);

            if (!Application.isMobilePlatform) return;
            // Without an EventSystem the on-screen buttons never receive a touch.
            if (EventSystem.current == null)
                new GameObject("Event System", typeof(EventSystem), typeof(InputSystemUIInputModule));
            CreateTouchButtons(canvas.transform);
        }

        private static void ApplyStylizedLighting()
        {
            // Coloured ambient fill keeps the low-poly facets readable; one warm sun gives crisp cartoon shadows.
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.60f, 0.70f, 0.82f);
            RenderSettings.ambientEquatorColor = new Color(0.56f, 0.58f, 0.62f);
            RenderSettings.ambientGroundColor = new Color(0.36f, 0.34f, 0.33f);

            foreach (Light light in FindObjectsByType<Light>())
            {
                if (light.type != LightType.Directional) continue;
                light.color = new Color(1f, 0.93f, 0.80f);
                light.intensity = 1.35f;
                light.shadows = LightShadows.Hard;
                light.shadowStrength = 0.72f;
                light.transform.rotation = Quaternion.Euler(42f, 38f, 0f);
                break;
            }
        }

        private static void CreateSoftBodyBox(Vector3 position, Rigidbody pusher, Bounds bounds)
        {
            GameObject box = new GameObject("Soft Body Crate");
            box.transform.position = position;
            Beamer.Physics.SoftBody.SoftBodySolver solver = box.AddComponent<Beamer.Physics.SoftBody.SoftBodySolver>();
            solver.InitializeData(Beamer.Physics.SoftBody.SoftBodyTestBox.CreateNodes(), Beamer.Physics.SoftBody.SoftBodyTestBox.CreatePairs());
            solver.SetPusher(pusher, bounds);
            box.AddComponent<Beamer.Physics.SoftBody.SoftBodyTestBox>();
        }

        private static void CreateTouchButtons(Transform parent)
        {
            CreateTouchButton(parent, "Steer ◀", new Vector2(0.13f, 0.14f), -1, 0, 0);
            CreateTouchButton(parent, "Steer ▶", new Vector2(0.28f, 0.14f), 1, 0, 0);
            CreateTouchButton(parent, "Throttle", new Vector2(0.84f, 0.18f), 0, 1, 0);
            CreateTouchButton(parent, "Brake", new Vector2(0.84f, 0.08f), 0, 0, 1);
        }

        private static void CreateTouchButton(Transform parent, string title, Vector2 anchor, float steer, float throttle, float brake)
        {
            GameObject button = new GameObject(title);
            button.transform.SetParent(parent, false);
            UnityEngine.UI.Image image = button.AddComponent<UnityEngine.UI.Image>(); image.color = new Color(1f, 1f, 1f, 0.38f);
            RectTransform rect = button.GetComponent<RectTransform>();
            rect.anchorMin = anchor; rect.anchorMax = anchor; rect.sizeDelta = new Vector2(100f, 72f);
            Text text = new GameObject("Label").AddComponent<Text>();
            text.transform.SetParent(button.transform, false); text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.text = title; text.alignment = TextAnchor.MiddleCenter; text.color = Color.black;
            RectTransform tr = text.rectTransform; tr.anchorMin = Vector2.zero; tr.anchorMax = Vector2.one; tr.offsetMin = Vector2.zero; tr.offsetMax = Vector2.zero;
            Beamer.Input.TouchDriveButton touch = button.AddComponent<Beamer.Input.TouchDriveButton>();
            touch.SetValues(steer, throttle, brake);
        }
    }
}
