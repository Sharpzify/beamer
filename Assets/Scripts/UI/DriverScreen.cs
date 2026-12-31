using System;
using System.Collections.Generic;
using Beamer.Effects;
using Beamer.Game;
using Beamer.World;
using UnityEngine;
using UnityEngine.UIElements;

namespace Beamer.UI
{
    /// <summary>Who is driving: name, hair, clothes. Opens by itself the first time, later from the home menu.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // only constants
    public sealed class DriverScreen
    {
        private static readonly Vector3 Stage = new Vector3(60f, -900f, 0f);

        private readonly VisualElement screen, rows;
        private readonly RenderTexture picture;
        private readonly TextField name;
        private readonly Label title;
        private readonly Button back;
        private readonly List<Action> refreshers = new List<Action>();
        private readonly Action closed;
        private Look look;
        private UnityEngine.Camera camera;
        private Figure figure;
        private float age, hop;

        public bool Open { get; private set; }

        public DriverScreen(VisualElement root, Action close)
        {
            closed = close;
            screen = Box(root, "world-map");
            VisualElement card = Box(screen, "driver-card");
            title = Text(card, "", "garage-title");
            VisualElement body = Box(card, "garage-body");
            picture = new RenderTexture(720, 920, 24) { name = "Driver View", antiAliasing = 4 };
            Box(body, "driver-view").style.backgroundImage = Background.FromRenderTexture(picture);
            VisualElement right = Box(body, "driver-right");
            Text(right, "NAME", "garage-heading");
            name = new TextField { maxLength = 14, name = "driver-name" };
            name.AddToClassList("driver-name");
            name.RegisterCallback<FocusInEvent>(_ => Beamer.Input.DriveInput.Typing = true);
            name.RegisterCallback<FocusOutEvent>(_ => Beamer.Input.DriveInput.Typing = false);
            right.Add(name);
            rows = Box(right, "driver-rows");
            Row("Skin", "skin", Figure.Skins, () => look.Skin, v => look.Skin = v, null, Figure.SkinColor);
            Row("Hair or hat", "hair", Figure.Hairs.Length, () => look.Hair, v => look.Hair = v, i => Figure.Hairs[i], null);
            Row("Hair color", "haircolor", Figure.HairColors, () => look.HairColor, v => look.HairColor = v, null, Figure.HairColor);
            Row("Face", "extra", Figure.Extras.Length, () => look.Extra, v => look.Extra = v, i => Figure.Extras[i], null);
            Row("Shirt", "shirt", Figure.Shirts, () => look.Shirt, v => look.Shirt = v, null, Figure.ShirtColor);
            Row("Trousers", "trousers", Figure.TrouserColors, () => look.Trousers, v => look.Trousers = v, null, Figure.TrouserColor);
            VisualElement buttons = Box(right, "settings-footer");
            Button random = Press(buttons, "Surprise me", "pause-button", () => { look = Figure.Anybody(); CarAudio.Beep(); Rebuild(true); });
            random.AddToClassList("settings-reset");
            random.name = "driver-random";
            back = Press(buttons, "That's me", "pause-button", Done);
            back.AddToClassList("pause-button--main");
            back.AddToClassList("settings-back");
            back.name = "driver-done";
            screen.style.display = DisplayStyle.None;
        }

        public void Dispose()
        {
            Beamer.Input.DriveInput.Typing = false;
            Clear();
            picture.Release();
            UnityEngine.Object.Destroy(picture);
        }

        private static VisualElement Box(VisualElement parent, string style)
        {
            VisualElement element = new VisualElement();
            element.AddToClassList(style);
            parent.Add(element);
            return element;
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

        private void Row(string label, string id, int count, Func<int> get, Action<int> set, Func<int, string> words, Func<int, Color> color)
        {
            VisualElement row = Box(rows, "driver-row");
            Text(row, label, "settings-label");
            void Step(int by)
            {
                set((get() + by + count) % count);
                CarAudio.Beep();
                Rebuild(false);
            }
            Press(row, "<", "settings-step", () => Step(-1)).name = "driver-" + id + "-less";
            VisualElement middle = Box(row, "driver-value");
            Label value = Text(middle, "", "driver-word");
            VisualElement chip = Box(middle, "driver-chip");
            Press(row, ">", "settings-step", () => Step(1)).name = "driver-" + id + "-more";
            refreshers.Add(() =>
            {
                value.text = words != null ? words(get()) : "";
                value.style.display = words != null ? DisplayStyle.Flex : DisplayStyle.None;
                chip.style.display = color != null ? DisplayStyle.Flex : DisplayStyle.None;
                if (color != null) chip.style.backgroundColor = color(get());
            });
        }

        public void Show()
        {
            Open = true;
            look = Profile.Look;
            title.text = Profile.Made ? "YOUR DRIVER" : "WELCOME! WHO IS DRIVING?";
            name.SetValueWithoutNotify(Profile.Name);
            screen.style.display = DisplayStyle.Flex;
            camera = new GameObject("Studio Camera").AddComponent<UnityEngine.Camera>();
            camera.targetTexture = picture;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.115f, 0.15f, 0.2f);
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 20f;
            camera.fieldOfView = 24f;
            camera.transform.position = Stage + new Vector3(0f, 1.12f, -4.6f); // on the sunny side
            camera.transform.rotation = Quaternion.LookRotation(Stage + Vector3.up * 0.93f - camera.transform.position);
            Rebuild(true);
        }

        private void Rebuild(bool jump)
        {
            if (figure != null) UnityEngine.Object.Destroy(figure.gameObject);
            figure = Figure.Create(look, null);
            figure.transform.position = Stage;
            if (jump) hop = 0f;
            foreach (Action refresh in refreshers) refresh();
            Update(0f);
        }

        private void Done()
        {
            Profile.Save(look, name.value ?? "");
            Close();
        }

        /// <summary>Leaves without keeping the changes. The very first time there is nothing to go back to, so it counts as done.</summary>
        public void Cancel()
        {
            if (Profile.Made) Close(); else Done();
        }

        private void Close()
        {
            Open = false;
            Beamer.Input.DriveInput.Typing = false;
            name.Blur();
            screen.style.display = DisplayStyle.None;
            Clear();
            closed();
        }

        private void Clear()
        {
            if (camera != null) { camera.targetTexture = null; UnityEngine.Object.Destroy(camera.gameObject); }
            if (figure != null) UnityEngine.Object.Destroy(figure.gameObject);
            camera = null;
            figure = null;
        }

        /// <summary>Looks around, breathes, and jumps when something new is put on. Runs while the game is paused.</summary>
        public void Update(float dt)
        {
            if (!Open || figure == null) return;
            age += dt;
            hop += dt;
            float jump = hop < 0.42f ? Mathf.Sin(hop / 0.42f * Mathf.PI) * 0.16f : 0f;
            figure.transform.SetPositionAndRotation(Stage + Vector3.up * jump, Quaternion.Euler(0f, 180f + Mathf.Sin(age * 0.7f) * 38f, 0f));
            figure.Head.localRotation = Quaternion.Euler(Mathf.Sin(age * 1.3f) * 3f, Mathf.Sin(age * 0.9f + 1f) * 9f, 0f);
            float breath = Mathf.Sin(age * 2.2f) * 1.5f;
            figure.ArmL.localRotation = Quaternion.Euler(0f, 0f, -7f - breath - jump * 300f);
            // Now and then a wave.
            float wave = Mathf.Clamp01(Mathf.Sin(age * 0.8f) * 4f - 2.6f);
            figure.ArmR.localRotation = Quaternion.Euler(0f, 0f, 7f + breath + jump * 300f + wave * (140f + Mathf.Sin(age * 11f) * 14f));
        }
    }
}
