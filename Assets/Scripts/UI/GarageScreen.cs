using System;
using Beamer.Effects;
using Beamer.Game;
using UnityEngine;
using UnityEngine.UIElements;

namespace Beamer.UI
{
    /// <summary>The garage (G): pick or buy a car on the left, upgrades on the right. The car turns on a little stage far below the world.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // only constants
    public sealed class GarageScreen
    {
        private static readonly Color Gold = new Color(1f, 0.8f, 0.35f), Pale = new Color(0.86f, 0.9f, 0.95f), Blue = new Color(0.45f, 0.75f, 1f);
        private static readonly (Upgrade Kind, string Name, string What)[] Rows =
        {
            (Upgrade.Engine, "Engine", "+13% power"), (Upgrade.Tank, "Fuel tank", "+35% fuel"), (Upgrade.Suspension, "Suspension", "Softer landings, faster air tricks"),
            (Upgrade.Tyres, "Tyres", "+6% grip"), (Upgrade.Nitro, "Nitro", "Lasts 25% longer"), (Upgrade.Armor, "Front armor", "-20% damage from the front")
        };
        private static readonly string[] MapWhat = { "Zooms out further (= key), shows every building", "Zooms out further, points to new places", "Zooms out furthest, shows hidden chests", "The best map there is" };
        private static readonly Vector3 Stage = new Vector3(0f, -900f, 0f);

        private readonly GameDirector director;
        private readonly Beamer.Vehicle.CubeCarController car;
        private readonly VisualElement screen, view, bars, dots, rows;
        private readonly Label points, name, line, lockText;
        private readonly Button main, done;
        private readonly RenderTexture picture;
        private int index;
        private UnityEngine.Camera camera;
        private GameObject model;
        private Material tail;
        private float spin = 215f;

        public bool Open { get; private set; }

        public GarageScreen(VisualElement root, GameDirector game, Beamer.Vehicle.CubeCarController vehicle, Action close)
        {
            director = game;
            car = vehicle;
            screen = Box(root, "world-map");
            VisualElement card = Box(screen, "garage-card"), top = Box(card, "garage-top"), body = Box(card, "garage-body"), left = Box(body, "garage-left");
            Text(top, "GARAGE", "garage-title");
            points = Text(top, "", "garage-points");

            picture = new RenderTexture(1040, 600, 24) { name = "Garage View", antiAliasing = 4 };
            view = Box(left, "garage-view");
            view.style.backgroundImage = Background.FromRenderTexture(picture);
            Button previous = Press(view, "<", "garage-arrow", () => Turn(-1)), next = Press(view, ">", "garage-arrow", () => Turn(1));
            previous.name = "garage-previous";
            next.name = "garage-next";
            next.AddToClassList("garage-arrow--right");
            dots = Box(view, "garage-dots");
            name = Text(left, "", "garage-name");
            line = Text(left, "", "garage-line");
            bars = Box(left, "garage-bars");
            lockText = Text(left, "", "garage-lock");
            main = Press(left, "", "pause-button", Main);
            main.name = "garage-main";
            main.AddToClassList("garage-main");

            VisualElement right = Box(body, "garage-right");
            rows = Box(right, "garage-rows");
            done = Press(right, "Back to driving", "pause-button", close);
            done.AddToClassList("pause-button--main");
            done.name = "garage-done";
            screen.style.display = DisplayStyle.None;
        }

        public void Dispose()
        {
            Clear();
            if (tail != null) UnityEngine.Object.Destroy(tail);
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

        public void Show(bool visible, bool fromMenu = false)
        {
            done.text = fromMenu ? "Back to the menu" : "Back to driving";
            Open = visible;
            screen.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!visible) { Clear(); return; }
            index = Mathf.Max(0, Array.IndexOf(Garage.Cars, Garage.Car));
            camera = new GameObject("Garage Camera").AddComponent<UnityEngine.Camera>();
            camera.targetTexture = picture;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.115f, 0.15f, 0.2f);
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 40f;
            camera.fieldOfView = 30f;
            Refresh(true);
        }

        private void Clear()
        {
            if (camera != null) { camera.targetTexture = null; UnityEngine.Object.Destroy(camera.gameObject); }
            if (model != null) UnityEngine.Object.Destroy(model);
            camera = null;
            model = null;
        }

        /// <summary>Turns the car slowly. Runs while the game is paused.</summary>
        public void Update(float dt)
        {
            if (!Open || camera == null) return;
            spin += dt * 22f;
            CarSpec spec = Garage.Cars[index];
            float far = spec.Half.z * 3.1f + 2.4f;
            Vector3 focus = Stage + Vector3.up * (spec.Half.y * 1.02f);
            Quaternion turn = Quaternion.Euler(13f, spin, 0f);
            camera.transform.SetPositionAndRotation(focus - turn * Vector3.forward * far, turn);
        }

        /// <summary>What the player owns changed from outside.</summary>
        public void Reload()
        {
            if (!Open) return;
            index = Mathf.Max(0, Array.IndexOf(Garage.Cars, Garage.Car));
            Refresh(true);
        }

        private void Turn(int by)
        {
            index = (index + by + Garage.Cars.Length) % Garage.Cars.Length;
            CarAudio.Beep();
            Refresh(true);
        }

        private void Main()
        {
            CarSpec spec = Garage.Cars[index];
            if (!Garage.Owned(spec))
            {
                if (Garage.Missing(spec) != null || !director.Spend(spec.Price)) return;
                Garage.Own(spec);
                CarAudio.Fanfare();
            }
            else if (spec == Garage.Car && !director.CarAway) return;
            Garage.Choose(spec);
            director.FitCar(true);
            Refresh(false);
        }

        private void Buy(Upgrade kind)
        {
            CarSpec spec = Garage.Cars[index];
            int level = Garage.Level(spec, kind);
            if (!Garage.Owned(spec) || level >= Garage.MaxLevel || !Garage.Unlocked(Garage.BlueprintFor(kind), level) || !director.Spend(Garage.Price(spec, level))) return;
            Garage.Improve(spec, kind);
            CarAudio.Chime();
            if (spec == Garage.Car) director.FitCar(false);
            Refresh(kind == Upgrade.Armor);
        }

        private void BuyMap()
        {
            if (Garage.MapLevel >= Garage.MaxLevel || !Garage.Unlocked("map", Garage.MapLevel) || !director.Spend(Garage.MapPrice(Garage.MapLevel))) return;
            Garage.ImproveMap();
            CarAudio.Chime();
            Refresh(false);
        }

        // ---- filling it in ----

        private void Refresh(bool newModel)
        {
            CarSpec spec = Garage.Cars[index];
            bool owned = Garage.Owned(spec);
            if (newModel)
            {
                if (model != null) UnityEngine.Object.Destroy(model);
                model = Beamer.Vehicle.CarBuilder.Model(spec, spec.TakesArmor ? Garage.Level(spec, Upgrade.Armor) : 0, null);
                model.transform.position = Stage;
                if (tail == null) tail = new Material(Beamer.World.CityKit.LoadMaterial("TailLamp"));
                CarEffects.Dress(model.transform, car.GetComponent<CarEffects>().Paint, tail);
                Update(0f);
            }
            points.text = director.WalletText + " points";
            name.text = spec.Name;
            line.text = spec.Line;
            dots.Clear();
            for (int i = 0; i < Garage.Cars.Length; i++) Box(dots, "garage-dot").style.backgroundColor = i == index ? Gold : new Color(1f, 1f, 1f, 0.3f);

            bars.Clear();
            Bar("Speed", spec.Bars[0] + 0.03f * Garage.Level(spec, Upgrade.Engine));
            Bar("Power", spec.Bars[1] + 0.05f * Garage.Level(spec, Upgrade.Engine));
            Bar("Handling", spec.Bars[2] + 0.05f * Garage.Level(spec, Upgrade.Tyres));
            Bar("Toughness", spec.Bars[3] + (spec.TakesArmor ? 0.1f * Garage.Level(spec, Upgrade.Armor) : 0f));

            string missing = owned ? null : Garage.Missing(spec);
            int have = 0;
            foreach (string id in spec.Needs) if (Garage.HasBlueprint(id)) have++;
            lockText.text = missing == null ? "" : (spec.Needs.Length > 1 ? "Blueprints " + have + " of " + spec.Needs.Length + ".  Next: " : "Needs a blueprint: ") + director.Clue(missing);
            main.text = owned ? spec == Garage.Car ? director.CarAway ? "Bring it here" : "Driving this one" : "Drive this car" : spec.Price.ToString("N0") + " points";
            bool can = owned ? spec != Garage.Car || director.CarAway : missing == null && director.CanPay(spec.Price);
            main.SetEnabled(can);
            main.EnableInClassList("pause-button--main", can);

            rows.Clear();
            Text(rows, owned ? spec.Name + " UPGRADES" : "BUY THE CAR TO UPGRADE IT", "garage-heading");
            foreach ((Upgrade kind, string title, string what) in Rows)
            {
                if (kind == Upgrade.Armor && !spec.TakesArmor) continue;
                int level = Garage.Level(spec, kind);
                Row("up-" + kind, title, what + (kind == Upgrade.Armor || kind == Upgrade.Suspension ? "" : " per step"), level, Garage.BlueprintFor(kind), level < Garage.MaxLevel ? Garage.Price(spec, level) : 0, owned, () => Buy(kind));
            }
            Text(rows, "FOR EVERY CAR", "garage-heading");
            Row("up-map", "Minimap", MapWhat[Garage.MapLevel], Garage.MapLevel, "map", Garage.MapLevel < Garage.MaxLevel ? Garage.MapPrice(Garage.MapLevel) : 0, true, BuyMap);
        }

        private void Bar(string title, float value)
        {
            VisualElement box = Box(bars, "garage-bar");
            Text(box, title, "garage-bar-name");
            Box(Box(box, "garage-track"), "garage-fill").style.width = Length.Percent(100f * Mathf.Clamp01(value));
        }

        private void Row(string id, string title, string what, int level, string blueprint, int price, bool owned, Action buy)
        {
            VisualElement row = Box(rows, "garage-row"), words = Box(row, "garage-words");
            bool open = Garage.Unlocked(blueprint, level) || level >= Garage.MaxLevel;
            Text(words, title, "garage-row-name");
            Label detail = Text(words, open || !owned ? what : "Blueprint: " + director.Clue(blueprint), "garage-row-what");
            if (!open && owned) detail.style.color = Blue;
            VisualElement pips = Box(row, "garage-pips");
            for (int i = 0; i < Garage.MaxLevel; i++) Box(pips, "garage-pip").style.backgroundColor = i < level ? Gold : new Color(1f, 1f, 1f, 0.16f);
            Button button = Press(row, level >= Garage.MaxLevel ? "MAX" : !open ? "LOCKED" : price.ToString("N0"), "garage-buy", buy);
            button.name = id;
            bool can = owned && open && level < Garage.MaxLevel && director.CanPay(price);
            button.SetEnabled(can);
            button.style.color = can ? new Color(0.09f, 0.07f, 0.02f) : Pale;
            if (can) button.style.backgroundColor = Gold;
        }
    }
}
