using UnityEngine;
using UnityEngine.UI;

namespace Beamer.Core
{
    public sealed class BeamerBootstrap : MonoBehaviour
    {
        private void Awake()
        {
            Material groundMaterial = MakeMaterial(new Color(0.24f, 0.29f, 0.24f));
            Material carMaterial = MakeMaterial(new Color(0.08f, 0.38f, 0.82f));
            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.localScale = new Vector3(20f, 1f, 20f);
            ground.GetComponent<Renderer>().sharedMaterial = groundMaterial;

            GameObject car = GameObject.CreatePrimitive(PrimitiveType.Cube);
            car.name = "Player Car";
            car.transform.position = new Vector3(0f, 0.75f, 0f);
            car.transform.localScale = new Vector3(1.7f, 0.8f, 3f);
            car.GetComponent<Renderer>().sharedMaterial = carMaterial;
            Destroy(car.GetComponent<BoxCollider>());
            CharacterController cc = car.AddComponent<CharacterController>();
            cc.height = 0.9f; cc.radius = 0.55f; cc.center = Vector3.zero;
            car.AddComponent<Beamer.Vehicle.CubeCarController>();
            car.AddComponent<Beamer.Input.DriveInput>();

            GameObject cameraObject = new GameObject("Main Camera");
            cameraObject.tag = "MainCamera";
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.fieldOfView = 65f;
            cameraObject.AddComponent<AudioListener>();
            Beamer.Camera.ChaseCamera chase = cameraObject.AddComponent<Beamer.Camera.ChaseCamera>();
            chase.SetTarget(car.transform);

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
            Performance.PerformanceOverlay overlay = labelObject.AddComponent<Beamer.Performance.PerformanceOverlay>();
            // Touch UI is created only on touch devices; controls are kept large for the first prototype.
            if (Application.isMobilePlatform) CreateTouchButtons(canvas.transform);
        }

        private static Material MakeMaterial(Color color)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            Material material = new Material(shader != null ? shader : Shader.Find("Standard"));
            material.color = color;
            return material;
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
            Image image = button.AddComponent<Image>(); image.color = new Color(1f, 1f, 1f, 0.38f);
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
