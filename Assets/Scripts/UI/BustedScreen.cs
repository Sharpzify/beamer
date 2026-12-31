using System;
using Beamer.Effects;
using Beamer.Game;
using Beamer.World;
using UnityEngine;
using UnityEngine.UIElements;

namespace Beamer.UI
{
    /// <summary>After an arrest: BUSTED across the screen, a camera flash, then the mugshot with the charges.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // only constants
    public sealed class BustedScreen
    {
        private const float FlashAt = 3.4f, CardAt = 3.55f;
        private static readonly Vector3 Stage = new Vector3(140f, -900f, 0f);
        private static readonly string[] Lines =
        {
            "Smile for the camera.", "This one is going on the fridge.", "Your mother has been informed.", "Anything you honk can be used against you.",
            "The parking ticket was the last straw.", "You have the right to remain parked.", "Best behaved car in the whole prison.", "The judge drives a Pip too. Did not help."
        };

        private readonly GameDirector director;
        private readonly VisualElement screen, flash, card, charges, lamps;
        private readonly Button skip;
        private readonly Label word, title, line, fine;
        private readonly RenderTexture picture;
        private UnityEngine.Camera camera;
        private GameObject set;
        private Mesh setMesh;
        private bool active, flashed;
        private float age;

        public BustedScreen(VisualElement root, GameDirector game, Action exit)
        {
            director = game;
            screen = Box(root, "busted");
            lamps = Box(screen, "busted-lamps");
            word = Text(screen, "BUSTED", "busted-word");
            card = Box(screen, "busted-card");
            picture = new RenderTexture(1080, 720, 24) { name = "Mugshot", antiAliasing = 4 };
            VisualElement photo = Box(card, "busted-photo");
            photo.style.backgroundImage = Background.FromRenderTexture(picture);
            VisualElement right = Box(card, "busted-right");
            title = Text(right, "", "busted-title");
            line = Text(right, "", "busted-line");
            Text(right, "CHARGES", "garage-heading");
            charges = Box(right, "busted-charges");
            fine = Text(right, "", "busted-fine");
            VisualElement buttons = Box(right, "settings-footer");
            Button leave = new Button(exit) { text = "Exit", name = "busted-exit" };
            leave.AddToClassList("pause-button");
            leave.AddToClassList("settings-reset");
            Button again = new Button(Retry) { text = "Walk out", name = "busted-retry" };
            again.AddToClassList("pause-button");
            again.AddToClassList("pause-button--main");
            again.AddToClassList("settings-back");
            buttons.Add(leave);
            buttons.Add(again);
            skip = new Button(() => { if (director.Busted && director.BuyOff()) director.Retry(); }) { name = "busted-skip" };
            skip.AddToClassList("pause-button");
            skip.AddToClassList("busted-skip");
            right.Add(skip);
            flash = Box(screen, "busted-flash");
            flash.pickingMode = PickingMode.Ignore;
            screen.style.display = DisplayStyle.None;
        }

        public void Dispose()
        {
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

        private void Retry() { if (director.Busted) director.Retry(); }

        public void Update(float dt)
        {
            if (director.Busted != active)
            {
                active = director.Busted;
                age = 0f;
                flashed = false;
                screen.style.display = active ? DisplayStyle.Flex : DisplayStyle.None;
                card.style.display = DisplayStyle.None;
                word.style.display = DisplayStyle.Flex;
                if (active) TakePicture(); else Clear();
            }
            if (!active) return;
            age += dt;
            // The word slams down.
            float t = Mathf.Clamp01((age - 0.35f) / 0.22f);
            word.style.opacity = t;
            word.style.scale = new Scale(Vector2.one * Mathf.Lerp(3.2f, 1f, 1f - (1f - t) * (1f - t)));
            word.style.rotate = new Rotate(new Angle(-4f));
            float beat = Mathf.Repeat(age * 1.9f, 1f);
            lamps.style.backgroundColor = beat < 0.5f ? new Color(0.9f, 0.05f, 0.05f, 0.1f) : new Color(0.05f, 0.2f, 1f, 0.1f);
            lamps.style.opacity = age < FlashAt ? Mathf.Clamp01(age * 2f) : 0.35f;
            if (age > FlashAt && !flashed) { flashed = true; CarAudio.Shutter(); }
            flash.style.opacity = age < FlashAt ? 0f : Mathf.Clamp01(1f - (age - FlashAt - 0.1f) * 1.6f);
            if (age < CardAt) return;
            word.style.display = DisplayStyle.None;
            card.style.display = DisplayStyle.Flex;
            float back = Mathf.Clamp01((age - CardAt) / 0.4f) - 1f;
            card.style.scale = new Scale(Vector2.one * Mathf.Lerp(0.8f, 1f, 1f + back * back * (2.7f * back + 1.7f)));
            if (age > CardAt + 0.7f && (Beamer.Input.DriveInput.ActionPressed || Beamer.Input.DriveInput.RecoverPressed)) Retry();
        }

        private void TakePicture()
        {
            string who = Profile.Name.Length > 0 ? Profile.Name.ToUpperInvariant() : "JOHN DOE";
            title.text = who;
            line.text = Lines[UnityEngine.Random.Range(0, Lines.Length)];
            charges.Clear();
            for (int i = 0; i < director.Charges.Count && i < 7; i++) Text(charges, director.Charges[i], "busted-charge");
            fine.text = director.Bail > 0 ? "Bail paid: " + director.Bail.ToString("N0") + " points" : "Let go with a warning";
            if (!Garage.Testing) fine.text += "\nSentence: pick up " + director.BagsAfterArrest + " trash bags";
            int price = director.BuyOffPrice(director.BagsAfterArrest);
            skip.style.display = director.BagsAfterArrest > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            skip.SetEnabled(director.CanPay(price));
            skip.text = director.CanPay(price) ? "Skip the trash for " + price.ToString("N0") + " points" : "Skipping the trash costs " + price.ToString("N0") + " points";

            Clear();
            // A wall with lines for the height, and the same person from the front and from the side.
            ChunkBuilder b = new ChunkBuilder();
            b.Quad(new Vector3(-3f, -0.5f, 0.5f), new Vector3(-3f, 3f, 0.5f), new Vector3(3f, 3f, 0.5f), new Vector3(3f, -0.5f, 0.5f), Swatch.Concrete);
            for (int i = 0; i < 9; i++)
            {
                float y = 1f + i * 0.125f;
                float thick = i % 2 == 0 ? 0.014f : 0.007f;
                b.Quad(new Vector3(-3f, y, 0.49f), new Vector3(-3f, y + thick, 0.49f), new Vector3(3f, y + thick, 0.49f), new Vector3(3f, y, 0.49f), Swatch.TrimDark);
                if (i % 2 == 0) for (int s = -1; s <= 1; s++) PixelText.Write(b, (100 + i * 125 / 10).ToString(), new Vector3(s * 1.12f, y + 0.05f, 0.485f), Vector3.right, Vector3.up, 0.05f, (int)Swatch.TrimDark);
            }
            // The board in the hands.
            Vector3 board = new Vector3(-0.56f, 1.12f, -0.36f);
            Figure.Block(b, board + new Vector3(0f, -0.14f, 0f), new Vector2(0.86f, 0.02f), new Vector2(0.86f, 0.02f), 0.28f, (int)Swatch.Black);
            float ink = board.z - 0.013f;
            PixelText.Write(b, "BEAMER POLICE", new Vector3(board.x, board.y + 0.09f, ink), Vector3.right, Vector3.up, 0.032f, (int)Swatch.White);
            float size = Mathf.Min(0.062f, 0.54f / Mathf.Max(0.01f, PixelText.Width(who, 1f)));
            PixelText.Write(b, who, new Vector3(board.x, board.y + 0.01f, ink), Vector3.right, Vector3.up, size, (int)Swatch.White);
            PixelText.Write(b, UnityEngine.Random.Range(100000, 999999).ToString(), new Vector3(board.x, board.y - 0.085f, ink), Vector3.right, Vector3.up, 0.045f, (int)Swatch.White);
            set = new GameObject("Mugshot Studio");
            set.transform.position = Stage;
            setMesh = b.Build("Mugshot Wall");
            set.AddComponent<MeshFilter>().sharedMesh = setMesh;
            set.AddComponent<MeshRenderer>().sharedMaterial = CityKit.Palette;
            for (int i = 0; i < 2; i++)
            {
                Figure figure = Figure.Create(Profile.Look, set.transform);
                figure.transform.localPosition = new Vector3(i == 0 ? -0.56f : 0.56f, 0f, 0f);
                figure.transform.localRotation = Quaternion.Euler(0f, i == 0 ? 180f : 90f, 0f);
                if (i == 1) { figure.ArmL.localRotation = Quaternion.Euler(0f, 0f, -4f); figure.ArmR.localRotation = Quaternion.Euler(0f, 0f, 4f); continue; }
                figure.ArmL.localRotation = Quaternion.Euler(-50f, -10f, 0f);
                figure.ArmR.localRotation = Quaternion.Euler(-50f, 10f, 0f);
                figure.Head.localRotation = Quaternion.Euler(4f, 0f, UnityEngine.Random.Range(-5f, 5f));
            }
            camera = new GameObject("Studio Mugshot").AddComponent<UnityEngine.Camera>();
            camera.transform.position = Stage + new Vector3(0f, 1.42f, -3.4f);
            camera.targetTexture = picture;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.gray;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 12f;
            camera.fieldOfView = 24f;
        }

        private void Clear()
        {
            if (camera != null) { camera.targetTexture = null; UnityEngine.Object.Destroy(camera.gameObject); }
            if (set != null) UnityEngine.Object.Destroy(set);
            if (setMesh != null) UnityEngine.Object.Destroy(setMesh);
            camera = null;
            set = null;
        }
    }
}
