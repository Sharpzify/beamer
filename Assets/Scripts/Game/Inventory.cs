using System;
using System.Collections.Generic;
using UnityEngine;

namespace Beamer.Game
{
    public enum Item { None, Candy, Sandwich, Energy, RepairKit, FuelCan, Phone, Watch, Laptop, Pistol, Revolver, Shotgun, Rifle, Slice, Pizza }

    /// <summary>What the player carries, and what lies in the trunk of their car. Saved like everything else.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // reset by hand at start-up
    public static class Inventory
    {
        public const int Slots = 8;
        private const string BagKey = "beamer.bag", TrunkKey = "beamer.trunk";

        public struct Slot { public Item Item; public int Count; }

        public sealed class Kind
        {
            public string Name, What;
            /// <summary>What it costs in a shop; 0 is not for sale there.</summary>
            public int Price;
            /// <summary>What a shop pays for it, no questions asked.</summary>
            public int Worth;
            public int Stack;
            public Color Color;
        }

        private static readonly Kind[] Kinds =
        {
            new Kind { Name = "" },
            new Kind { Name = "Candy bar", What = "+20% health", Price = 50, Stack = 5, Color = new Color(0.86f, 0.3f, 0.36f) },
            new Kind { Name = "Sandwich", What = "+60% health", Price = 140, Stack = 5, Color = new Color(0.93f, 0.7f, 0.36f) },
            new Kind { Name = "Energy drink", What = "Run faster for 40 seconds", Price = 120, Stack = 5, Color = new Color(0.3f, 0.78f, 1f) },
            new Kind { Name = "Repair kit", What = "Fixes your car completely", Price = 900, Stack = 2, Color = new Color(0.9f, 0.27f, 0.24f) },
            new Kind { Name = "Fuel can", What = "+40% of a tank", Price = 350, Stack = 2, Color = new Color(0.95f, 0.5f, 0.16f) },
            new Kind { Name = "Phone", What = "Somebody will miss it. Sell it at a shop", Worth = 180, Stack = 4, Color = new Color(0.5f, 0.56f, 0.66f) },
            new Kind { Name = "Gold watch", What = "Shiny. Sell it at a shop", Worth = 420, Stack = 4, Color = new Color(1f, 0.8f, 0.35f) },
            new Kind { Name = "Laptop", What = "Full of cat pictures. Sell it at a shop", Worth = 650, Stack = 2, Color = new Color(0.62f, 0.66f, 0.74f) },
            new Kind { Name = "Pistol", What = "12 rounds. Small, quick and polite", Price = 1500, Stack = 1, Color = new Color(0.66f, 0.72f, 0.8f) },
            new Kind { Name = "Revolver", What = "6 rounds. Slow, but cars notice", Price = 3000, Stack = 1, Color = new Color(0.86f, 0.62f, 0.38f) },
            new Kind { Name = "Shotgun", What = "6 shells. Best from close by", Price = 5500, Stack = 1, Color = new Color(0.78f, 0.46f, 0.27f) },
            new Kind { Name = "Rifle", What = "30 rounds. Hold to keep shooting", Price = 9000, Stack = 1, Color = new Color(0.5f, 0.62f, 0.48f) },
            new Kind { Name = "Pizza slice", What = "+40% health", Price = 90, Stack = 5, Color = new Color(0.98f, 0.8f, 0.3f) },
            new Kind { Name = "Whole pizza", What = "Back to 100% health", Price = 220, Stack = 3, Color = new Color(0.98f, 0.8f, 0.3f) }
        };

        public static readonly Item[] ForSale = { Item.Candy, Item.Sandwich, Item.Energy, Item.FuelCan, Item.RepairKit };
        public static readonly Item[] PizzaForSale = { Item.Slice, Item.Pizza, Item.Energy };
        public static readonly Item[] GunsForSale = { Item.Pistol, Item.Revolver, Item.Shotgun, Item.Rifle };

        public static readonly Slot[] Bag = new Slot[Slots], Trunk = new Slot[Slots];
        /// <summary>Goes up with every change.</summary>
        public static int Version { get; private set; }

        public static Kind Of(Item item) => Kinds[(int)item];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Reload()
        {
            Read(BagKey, Bag);
            Read(TrunkKey, Trunk);
            Version++;
        }

        private static void Read(string key, Slot[] slots)
        {
            string[] parts = PlayerPrefs.GetString(key, "").Split(',');
            for (int i = 0; i < Slots; i++)
            {
                slots[i] = default;
                if (i >= parts.Length) continue;
                string[] pair = parts[i].Split(':');
                if (pair.Length != 2 || !Enum.TryParse(pair[0], out Item item) || item == Item.None || (int)item >= Kinds.Length || !int.TryParse(pair[1], out int count) || count <= 0) continue;
                slots[i] = new Slot { Item = item, Count = Mathf.Min(count, Of(item).Stack) };
            }
        }

        private static void Save()
        {
            Version++;
            if (Garage.Testing) return; // nothing from the test mode is kept
            PlayerPrefs.SetString(BagKey, Write(Bag));
            PlayerPrefs.SetString(TrunkKey, Write(Trunk));
        }

        private static string Write(Slot[] slots)
        {
            List<string> parts = new List<string>();
            foreach (Slot slot in slots) parts.Add(slot.Count > 0 ? slot.Item + ":" + slot.Count : "");
            return string.Join(",", parts);
        }

        private static int Room(Slot[] slots, Item item)
        {
            for (int i = 0; i < Slots; i++) if (slots[i].Item == item && slots[i].Count > 0 && slots[i].Count < Of(item).Stack) return i;
            for (int i = 0; i < Slots; i++) if (slots[i].Count == 0) return i;
            return -1;
        }

        public static bool HasRoom(Item item) => Room(Bag, item) >= 0;

        private static bool Put(Slot[] slots, Item item)
        {
            int at = Room(slots, item);
            if (at < 0) return false;
            slots[at] = new Slot { Item = item, Count = slots[at].Count + 1 };
            return true;
        }

        private static void Take(Slot[] slots, int at)
        {
            slots[at].Count--;
            if (slots[at].Count <= 0) slots[at] = default;
        }

        /// <summary>Puts one into the bag. False when it is full.</summary>
        public static bool Add(Item item)
        {
            if (!Put(Bag, item)) return false;
            Save();
            return true;
        }

        public static void Remove(bool trunk, int slot)
        {
            Take(trunk ? Trunk : Bag, slot);
            Save();
        }

        /// <summary>One from the bag to the trunk, or back. False when there is no room.</summary>
        public static bool Move(bool fromTrunk, int slot)
        {
            Slot[] from = fromTrunk ? Trunk : Bag, to = fromTrunk ? Bag : Trunk;
            if (from[slot].Count <= 0 || !Put(to, from[slot].Item)) return false;
            Take(from, slot);
            Save();
            return true;
        }

        /// <summary>The police keep whatever does not belong to the player.</summary>
        public static bool LoseLoot(bool guns)
        {
            bool any = false;
            for (int i = 0; i < Slots; i++) if (Bag[i].Count > 0 && (Of(Bag[i].Item).Worth > 0 || guns && GameDirector.IsGun(Bag[i].Item))) { Bag[i] = default; any = true; }
            if (any) Save();
            return any;
        }
    }
}
