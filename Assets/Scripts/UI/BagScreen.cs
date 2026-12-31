using System;
using Beamer.Effects;
using Beamer.Game;
using UnityEngine;
using UnityEngine.UIElements;

namespace Beamer.UI
{
    /// <summary>The bag (I): on the left what the player carries, on the right the trunk of the car, or the shelves of a shop.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // only constants
    public sealed class BagScreen
    {
        private static readonly Color Empty = new Color(1f, 1f, 1f, 0.16f);
        private readonly GameDirector director;
        private readonly Action close;
        private readonly VisualElement screen, bag, other;
        private readonly Label title, points, otherTitle, note;
        private readonly Button done;
        private GameDirector.Shop shop;

        public bool Open { get; private set; }

        public BagScreen(VisualElement root, GameDirector game, Action whenClosed)
        {
            director = game;
            close = whenClosed;
            screen = Box(root, "world-map");
            VisualElement card = Box(screen, "garage-card"), top = Box(card, "garage-top"), body = Box(card, "garage-body"), left = Box(body, "garage-left"), right = Box(body, "garage-right");
            card.name = "bag-card";
            title = Text(top, "", "garage-title");
            points = Text(top, "", "garage-points");
            Text(left, "YOUR BAG", "garage-heading");
            bag = Box(left, "bag-list");
            VisualElement upper = Box(right, "bag-upper");
            otherTitle = Text(upper, "", "garage-heading");
            other = Box(upper, "bag-list");
            note = Text(upper, "", "garage-line");
            done = Press(right, "", "pause-button", close);
            done.name = "bag-done";
            done.AddToClassList("pause-button--main");
            FrostedGlass.Attach(card, 20f);
            screen.style.display = DisplayStyle.None;
        }

        public void Show(bool visible, GameDirector.Shop at = null)
        {
            Open = visible;
            shop = visible ? at : null;
            screen.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (visible) Refresh();
        }

        private void Refresh()
        {
            title.text = shop != null ? shop.Name : "BAG";
            points.text = director.WalletText + " points";
            done.text = shop != null ? shop.Inside ? "Back to the shop" : "Leave the shop" : "Close";
            bag.Clear();
            for (int i = 0; i < Inventory.Slots; i++) Slot(bag, i, false);
            other.Clear();
            if (shop != null)
            {
                otherTitle.text = "ON THE SHELVES";
                foreach (Item item in shop.Goods) Shelf(item);
                note.text = shop.Guns ? "Number keys draw a gun. Left mouse button shoots, right one aims, R reloads. The police take guns away from two stars on." : "Taking things without paying brings the police, and this shop will not let you in for a while.";
                return;
            }
            bool trunk = director.TrunkOpen;
            otherTitle.text = "TRUNK OF YOUR CAR";
            if (trunk) for (int i = 0; i < Inventory.Slots; i++) Slot(other, i, true);
            note.text = trunk ? "Keys 1 to 5 use the first five things in your bag. If they arrest you, the police take stolen things, and guns from two stars on." : "Go to your own car to open its trunk.";
        }

        private void Slot(VisualElement parent, int index, bool trunk)
        {
            Inventory.Slot thing = (trunk ? Inventory.Trunk : Inventory.Bag)[index];
            VisualElement row = Box(parent, "bag-row");
            if (!trunk && index < 5) Text(row, (index + 1).ToString(), "bag-key");
            Icon(row, thing.Count > 0 ? thing.Item : Item.None);
            if (thing.Count <= 0) { Text(row, "empty", "bag-empty"); return; }
            Inventory.Kind kind = Inventory.Of(thing.Item);
            VisualElement words = Box(row, "garage-words");
            Text(words, kind.Name + (thing.Count > 1 ? "  x" + thing.Count : ""), "garage-row-name");
            Text(words, kind.What, "garage-row-what");
            if (trunk) { Small(row, "Take", () => Move(true, index)); return; }
            if (shop != null)
            {
                if (kind.Worth > 0) Small(row, "Sell +" + kind.Worth, () => { director.Sell(index); Refresh(); });
                return;
            }
            if (kind.Worth == 0) Small(row, GameDirector.IsGun(thing.Item) ? "Draw" : "Use", () => { close(); director.UseItem(index); });
            if (director.TrunkOpen) Small(row, "To trunk", () => Move(false, index));
            Small(row, "Drop", () => { Inventory.Remove(false, index); CarAudio.Thunk(0.2f); Refresh(); });
        }

        private void Move(bool fromTrunk, int index)
        {
            CarAudio.Thunk(Inventory.Move(fromTrunk, index) ? 0.2f : 0.6f);
            Refresh();
        }

        private void Shelf(Item item)
        {
            Inventory.Kind kind = Inventory.Of(item);
            VisualElement row = Box(other, "garage-row");
            Icon(row, item);
            VisualElement words = Box(row, "garage-words");
            Text(words, kind.Name, "garage-row-name");
            Text(words, kind.What, "garage-row-what");
            bool room = Inventory.HasRoom(item);
            Button buy = Small(row, room ? "Buy " + kind.Price.ToString("N0") : "Bag full", () => { director.Buy(item); Refresh(); });
            buy.SetEnabled(room && director.CanPay(kind.Price));
            buy.AddToClassList("bag-buy");
            GameDirector.Shop from = shop;
            Button steal = Small(row, "Steal", () => { if (director.Shoplift(from, item)) close(); });
            steal.SetEnabled(room);
            steal.AddToClassList("bag-steal");
        }

        // ---- pieces ----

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
            Button button = new Button(action) { text = text, focusable = false };
            button.AddToClassList(style);
            parent.Add(button);
            return button;
        }

        private static Button Small(VisualElement parent, string text, Action action) => Press(parent, text, "bag-button", action);

        public static VisualElement Icon(VisualElement parent, Item item)
        {
            VisualElement icon = Box(parent, "bag-icon");
            icon.pickingMode = PickingMode.Ignore;
            icon.generateVisualContent += context => Draw(context.painter2D, item, icon.contentRect.size);
            return icon;
        }

        /// <summary>Simple flat pictures, the same style as the pump and the chest.</summary>
        public static void Draw(Painter2D p, Item item, Vector2 size) => DrawAt(p, item, size * 0.5f, Mathf.Min(size.x, size.y));

        internal static void DrawAt(Painter2D p, Item item, Vector2 o, float wide)
        {
            float s = wide / 32f;
            void Shape(Color color, params float[] at)
            {
                p.fillColor = color;
                p.BeginPath();
                for (int i = 0; i < at.Length; i += 2) { Vector2 q = o + new Vector2(at[i], at[i + 1]) * s; if (i == 0) p.MoveTo(q); else p.LineTo(q); }
                p.ClosePath();
                p.Fill();
            }
            void Block(Color color, float x, float y, float w, float h) => Shape(color, x, y, x + w, y, x + w, y + h, x, y + h);
            void Round(Color color, float x, float y, float r) { p.fillColor = color; p.BeginPath(); p.Arc(o + new Vector2(x, y) * s, r * s, 0f, 360f); p.Fill(); }
            if (item == Item.None) { Round(Empty, 0f, 0f, 3f); return; }
            Color main = Inventory.Of(item).Color, dark = Color.Lerp(main, Color.black, 0.35f), light = Color.Lerp(main, Color.white, 0.6f);
            switch (item)
            {
                case Item.Candy: Shape(dark, -14, -7, -9, 0, -14, 7); Shape(dark, 14, -7, 9, 0, 14, 7); Block(main, -10, -6, 20, 12); Block(light, -6, -2, 12, 3); break;
                case Item.Sandwich: Shape(main, -13, 2, 0, -11, 13, 2); Block(new Color(0.45f, 0.78f, 0.35f), -13, 2, 26, 3); Block(new Color(0.9f, 0.35f, 0.3f), -12, 5, 24, 2.5f); Block(main, -13, 7.5f, 26, 4); break;
                case Item.Slice: Shape(new Color(0.8f, 0.5f, 0.22f), -12, -11, 12, -11, 11, -6, -11, -6); Shape(main, -10.5f, -6, 10.5f, -6, 0, 14); Round(new Color(0.86f, 0.26f, 0.2f), -3.5f, -2, 2.8f); Round(new Color(0.86f, 0.26f, 0.2f), 4, -0.5f, 2.6f); Round(new Color(0.86f, 0.26f, 0.2f), 0, 5, 2.3f); break;
                case Item.Pizza: Round(new Color(0.8f, 0.5f, 0.22f), 0, 0, 14); Round(main, 0, 0, 11.4f); for (int i = 0; i < 6; i++) Round(new Color(0.86f, 0.26f, 0.2f), Mathf.Cos(i * 1.047f + 0.5f) * 7, Mathf.Sin(i * 1.047f + 0.5f) * 7, 2.3f); Round(new Color(0.86f, 0.26f, 0.2f), 0, 0, 2.3f); break;
                case Item.Energy: Block(dark, -6, -13, 12, 3); Block(main, -7, -10, 14, 22); Shape(new Color(1f, 0.9f, 0.3f), 2, -8, -4, 2, 0, 2, -2, 10, 4, -1, 0, -1); break;
                case Item.RepairKit: Block(dark, -5, -11, 10, 5); Block(main, -13, -7, 26, 18); Block(Color.white, -2, -4, 4, 12); Block(Color.white, -6, 0, 12, 4); break;
                case Item.FuelCan: Block(dark, -8, -13, 9, 4); Shape(dark, 5, -11, 11, -14, 12, -10, 8, -6); Block(main, -10, -9, 20, 21); Shape(light, -6, -4, -3, -4, 6, 7, 3, 7); Shape(light, 6, -4, 3, -4, -6, 7, -3, 7); break;
                case Item.Phone: Block(dark, -7, -13, 14, 26); Block(new Color(0.55f, 0.85f, 1f), -5, -10, 10, 18); break;
                case Item.Watch: Block(dark, -4, -14, 8, 28); Round(main, 0, 0, 8.5f); Round(Color.white, 0, 0, 6f); Block(dark, -0.8f, -4, 1.6f, 5); Block(dark, -0.8f, -0.8f, 4.5f, 1.6f); break;
                case Item.Pistol: Shape(dark, 5, 0, 11, 0, 13, 12, 7, 12); Block(main, -13, -7, 25, 7); Block(dark, -13, -1, 18, 3); Block(light, -9, -5, 6, 2); break;
                case Item.Revolver: Shape(main, 5, -1, 11, -2, 14, 11, 8, 12); Block(new Color(0.7f, 0.74f, 0.8f), -14, -6, 17, 4); Round(new Color(0.55f, 0.6f, 0.67f), 3, -1.5f, 5.5f); Round(dark, 3, -1.5f, 1.8f); break;
                case Item.Shotgun: Shape(main, 5, -3, 15, 1, 15, 7, 4, 2); Block(new Color(0.5f, 0.55f, 0.62f), -15, -4, 21, 3); Block(main, -10, -0.5f, 9, 3.5f); break;
                case Item.Rifle: Shape(main, 6, -3, 15, -1, 15, 5, 6, 2); Block(dark, -15, -3, 8, 2); Block(main, -9, -5, 16, 6); Shape(dark, -3, 1, 2, 1, 0, 11, -5, 10); Block(light, -5, -8, 9, 2.5f); break;
                case Item.Laptop: Block(dark, -11, -10, 22, 15); Block(new Color(0.55f, 0.85f, 1f), -9, -8, 18, 11); Shape(main, -11, 6, 11, 6, 14, 11, -14, 11); break;
            }
        }
    }

    /// <summary>On foot, where the gauges are in the car: the first five things in the bag, ready to use.</summary>
    public sealed class QuickBar
    {
        private readonly VisualElement bar;
        private int shown = -1;
        private Item inHand;
        private bool visible;

        public QuickBar(VisualElement root)
        {
            bar = new VisualElement { pickingMode = PickingMode.Ignore };
            bar.AddToClassList("quick-bar");
            bar.AddToClassList("play-hud");
            root.Insert(1, bar);
            bar.style.display = DisplayStyle.None;
        }

        public void Update(bool wanted, Item drawn)
        {
            if (wanted != visible) { visible = wanted; bar.style.display = wanted ? DisplayStyle.Flex : DisplayStyle.None; }
            if (!wanted || shown == Inventory.Version && inHand == drawn) return;
            inHand = drawn;
            shown = Inventory.Version;
            bar.Clear();
            for (int i = 0; i < 5; i++)
            {
                VisualElement cell = new VisualElement();
                cell.AddToClassList("quick-cell");
                bar.Add(cell);
                Inventory.Slot thing = Inventory.Bag[i];
                if (thing.Count > 0 && thing.Item == drawn) cell.AddToClassList("quick-cell--drawn");
                BagScreen.Icon(cell, thing.Count > 0 ? thing.Item : Item.None);
                Label key = new Label((i + 1).ToString());
                key.AddToClassList("quick-key");
                cell.Add(key);
                if (thing.Count < 2) continue;
                Label count = new Label("x" + thing.Count);
                count.AddToClassList("quick-count");
                cell.Add(count);
            }
        }
    }
}
