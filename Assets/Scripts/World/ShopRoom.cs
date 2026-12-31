using System.Collections.Generic;
using UnityEngine;

namespace Beamer.World
{
    /// <summary>What stands behind the door of a building: how big the room is and where the way in is. Lengths are measured from the middle of the model, whose front looks along +z.</summary>
    public sealed class ShopPlan
    {
        public enum Style { Shop, Small, Guns, Garage, Police, Pizza }
        /// <summary>Everything that can be walked into.</summary>
        public static readonly string[] Models = { "S_GasStation", "S_GasSmall", "B_Shop", "B_Guns", "W_Guns", "B_Chop", "B_Police", "B_Pizza", "W_Sheriff", "W_Ranger", "W_Patrol" };
        public Style Kind;
        /// <summary>Half the room inside, and how high it is.</summary>
        public float HalfX = 5.6f, HalfZ = 4.6f, Tall = 3.1f;
        /// <summary>The outside: where the front wall stands, half the width, the back wall, and the height.</summary>
        public float Front, OutX, Back, High;
        public float Floor = 0.03f, DoorX, DoorWide = 1.8f, DoorTall = 2.4f;
        public bool Roller => Kind == Style.Garage;
        /// <summary>Wooden walls and a wooden door instead of plaster and glass.</summary>
        public bool Timber;
        /// <summary>How far in front of the wall the doorway is cut free.</summary>
        public float Entry = 0.7f;
        /// <summary>Solid things beside the door.</summary>
        public Bounds[] Posts;
        /// <summary>A raised floor in front of the door.</summary>
        public Bounds? Porch;
        public const float Skin = 0.3f;
        /// <summary>The middle of the room. Rooms are turned around: they look from the door inwards.</summary>
        public Vector3 Middle => new Vector3(0f, Floor, Front - Skin - HalfZ);

        private static Bounds Post(float x, float z) => new Bounds(new Vector3(x, 1.5f, z), new Vector3(0.35f, 3f, 0.35f));

        public static ShopPlan Of(string model)
        {
            switch (model)
            {
                case "S_GasStation": return new ShopPlan { Kind = Style.Shop, Front = -6.4f, OutX = 6.1f, Back = -16.2f, High = 4.1f, Floor = 0.06f };
                case "S_GasSmall": return new ShopPlan { Kind = Style.Small, HalfX = 4.6f, HalfZ = 3.1f, Tall = 2.9f, Front = -4.3f, OutX = 5f, Back = -11.1f, High = 3.6f, Floor = 0.06f };
                case "B_Shop": return new ShopPlan { Kind = Style.Shop, Front = 6f, OutX = 6.8f, Back = -6f, High = 7.2f };
                case "B_Guns": return new ShopPlan { Kind = Style.Guns, Front = 5.8f, OutX = 6.6f, Back = -5.8f, High = 5.6f };
                case "W_Guns": return new ShopPlan { Kind = Style.Guns, Front = 3.4f, OutX = 5.9f, Back = -6.4f, High = 3.7f, Floor = 0.24f, Porch = new Bounds(new Vector3(0f, 0.11f, 4.4f), new Vector3(11.2f, 0.22f, 2.2f)) };
                case "B_Chop": return new ShopPlan { Kind = Style.Garage, HalfX = 6.2f, HalfZ = 5.2f, Tall = 4.7f, Front = 5.2f, OutX = 6.6f, Back = -6f, High = 6f, DoorX = 1.6f, DoorWide = 6f, DoorTall = 4f };
                case "B_Police": return new ShopPlan
                {
                    Kind = Style.Police, HalfX = 6.2f, HalfZ = 5.3f, Tall = 3.4f, Front = 6f, OutX = 6.8f, Back = -6f, High = 7.4f, Floor = 0.06f, DoorWide = 3f, DoorTall = 2.85f, Entry = 0.95f,
                    Posts = new[] { new Bounds(new Vector3(-1.87f, 1.75f, 6.4f), new Vector3(0.66f, 3.5f, 0.8f)), new Bounds(new Vector3(1.87f, 1.75f, 6.4f), new Vector3(0.66f, 3.5f, 0.8f)) }
                };
                case "B_Pizza": return new ShopPlan { Kind = Style.Pizza, Front = 6f, OutX = 6.8f, Back = -6f, High = 5.4f };
                case "W_Sheriff": return new ShopPlan { Kind = Style.Police, HalfX = 6.2f, HalfZ = 5.3f, Tall = 3.4f, Front = 6f, OutX = 6.8f, Back = -6f, High = 4.2f, Floor = 0.06f, DoorTall = 2.5f, Entry = 0.9f, Timber = true, Posts = new[] { Post(-6.2f, 8f), Post(-2.4f, 8f), Post(2.4f, 8f), Post(6.2f, 8f), new Bounds(new Vector3(-4.3f, 0.5f, 8f), new Vector3(3.6f, 1f, 0.2f)), new Bounds(new Vector3(4.3f, 0.5f, 8f), new Vector3(3.6f, 1f, 0.2f)) } };
                case "W_Ranger": return new ShopPlan { Kind = Style.Police, HalfX = 6.2f, HalfZ = 5.3f, Tall = 3.4f, Front = 6f, OutX = 6.8f, Back = -6f, High = 4.2f, Floor = 0.06f, DoorTall = 2.5f, Entry = 0.9f, Timber = true, Posts = new[] { Post(-2.4f, 8.3f), Post(2.4f, 8.3f) } };
                case "W_Patrol": return new ShopPlan { Kind = Style.Police, HalfX = 6.2f, HalfZ = 5.3f, Tall = 3.4f, Front = 6f, OutX = 6.8f, Back = -6f, High = 4.2f, Floor = 0.06f, DoorTall = 2.5f, Entry = 0.9f, Timber = true };
                default: return null;
            }
        }
    }

    /// <summary>
    /// The inside of a shop, drawn once for every kind of building and shared by all of them. The room stands with its door at -z.
    /// <see cref="ShopFront"/> puts it into the building when somebody comes close.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // statics are reset by hand
    public sealed class ShopRoom
    {
        private const int Cell = 128, Across = 8;

        private enum Tile
        {
            Floor, Wall, Ceiling, Lamp, Packs, Cans, Fridge, CounterFront, CounterTop, Door, Window, PosterFood, PosterCoffee, Magazines, Coffee, Till,
            Slush, Steel, Dark, Planks, Pegs, WoodFloor, AmmoBoxes, TargetPoster, GlassCase, Carton, Ice, PosterCar, Mat, Freezer, Plain, Boards,
            Concrete, Sheeting, Tools, Hazard, RicoSign, Bench,
            PoliceWall, PoliceDesk, PoliceSign, Wanted, Screen, Cabinet, Donuts, CellWall, Map, Barred,
            Oven, Brick, PizzaMenu, PizzaCase, PizzaWall, PizzaFloor, Table, PizzaBox, SheriffSign, RangerSign, PatrolSign
        }

        private static readonly Dictionary<string, ShopRoom> known = new Dictionary<string, ShopRoom>();
        private static Texture2D picture;
        public static Material Look { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { known.Clear(); picture = null; Look = null; View = null; }

        /// <summary>What is seen through the windows; it gets dark with the street.</summary>
        public static Material View { get; private set; }

        public static void Dusk(float night)
        {
            Color tint = Color.Lerp(Color.white, new Color(0.1f, 0.13f, 0.24f), night);
            View.SetColor("_BaseColor", tint * 0.4f);
            View.SetColor("_EmissionColor", tint * 0.55f);
        }

        /// <summary>Paints the walls and builds every kind of room while the game is loading, so nothing stutters later.</summary>
        public static void Prepare()
        {
            foreach (ShopRoom room in known.Values) { Object.Destroy(room.Room); if (room.Kit != null) Object.Destroy(room.Kit); }
            known.Clear();
            if (Look != null) { Object.Destroy(picture); Object.Destroy(Look); Object.Destroy(View); }
            new ShopRoom().Paint();
            foreach (string model in ShopPlan.Models) Of(model);
        }

        public static ShopRoom Of(string model)
        {
            if (known.TryGetValue(model, out ShopRoom room)) return room;
            room = new ShopRoom { Plan = ShopPlan.Of(model), dice = new System.Random(model.Length * 7 + model[0]), name = model };
            room.Build();
            return known[model] = room;
        }

        public ShopPlan Plan { get; private set; }
        public Mesh Room { get; private set; }
        /// <summary>The things from the city kit: guns on the wall, a car on the lift.</summary>
        public Mesh Kit { get; private set; }
        /// <summary>Everything one can bump into: middle, size and turn.</summary>
        public readonly List<(Vector3 Middle, Vector3 Size, float Turn)> Solids = new List<(Vector3, Vector3, float)>();
        /// <summary>Where the customer stands to pay, and where the shopkeeper stands.</summary>
        public Vector3 Counter { get; private set; }
        public Vector3 Keeper { get; private set; }
        /// <summary>Somebody else who is in here, if anybody is, and what they look at.</summary>
        public Vector3? Guest { get; private set; }
        /// <summary>Where the things are that can be bought.</summary>
        public readonly List<Vector3> Shelves = new List<Vector3>();

        private readonly List<Vector3> points = new List<Vector3>(), normals = new List<Vector3>();
        private readonly List<Vector2> uvs = new List<Vector2>();
        private readonly List<int> triangles = new List<int>(), panes = new List<int>();
        private readonly ChunkBuilder kit = new ChunkBuilder();
        private Color32[] pixels;
        private System.Random dice = new System.Random(5);
        private float HalfX => Plan.HalfX;
        private float HalfZ => Plan.HalfZ;
        private float Tall => Plan.Tall;
        private string name;
        private bool pizza => Plan.Kind == ShopPlan.Style.Pizza;
        private bool guns => Plan.Kind == ShopPlan.Style.Guns;
        private bool police => Plan.Kind == ShopPlan.Style.Police;

        // ---- the room ----

        private void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Rect uv)
        {
            int v = points.Count;
            Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
            points.Add(a); points.Add(b); points.Add(c); points.Add(d);
            for (int i = 0; i < 4; i++) normals.Add(normal);
            uvs.Add(new Vector2(uv.xMin, uv.yMax)); uvs.Add(new Vector2(uv.xMax, uv.yMax)); uvs.Add(new Vector2(uv.xMax, uv.yMin)); uvs.Add(new Vector2(uv.xMin, uv.yMin));
            triangles.Add(v); triangles.Add(v + 1); triangles.Add(v + 2);
            triangles.Add(v); triangles.Add(v + 2); triangles.Add(v + 3);
        }

        private static Rect Of(Tile tile, float x = 0f, float y = 0f, float wide = 1f, float tall = 1f)
        {
            const float size = 1f / Across, edge = 1.5f / (Cell * Across);
            Rect all = new Rect((int)tile % Across * size + edge, (int)tile / Across * size + edge, size - edge * 2f, size - edge * 2f);
            return new Rect(all.x + all.width * x, all.y + all.height * y, all.width * wide, all.height * tall);
        }

        /// <summary>A flat sheet of tiles: from the upper left corner along <paramref name="right"/> and <paramref name="down"/>, as seen by whoever looks at it.</summary>
        private void Sheet(Vector3 corner, Vector3 right, Vector3 down, int columns, int rows, Tile tile)
        {
            for (int i = 0; i < columns; i++)
                for (int k = 0; k < rows; k++)
                {
                    Vector3 a = corner + right * (i / (float)columns) + down * (k / (float)rows), r = right / columns, d = down / rows;
                    Quad(a, a + r, a + r + d, a + d, Of(tile));
                }
        }

        /// <summary>A box; the front looks along <paramref name="turn"/> times +z.</summary>
        private void Block(Vector3 bottom, Vector3 size, float turn, Tile front, Tile sides, Tile top, int repeat = 1, bool solid = true)
        {
            Quaternion q = Quaternion.Euler(0f, turn, 0f);
            Vector3 P(float x, float y, float z) => bottom + q * new Vector3(x * size.x * 0.5f, y * size.y, z * size.z * 0.5f);
            Vector3 down = Vector3.down * size.y;
            Sheet(P(1, 1, 1), P(-1, 1, 1) - P(1, 1, 1), down, repeat, 1, front);
            Sheet(P(-1, 1, 1), P(-1, 1, -1) - P(-1, 1, 1), down, 1, 1, sides);
            Sheet(P(1, 1, -1), P(1, 1, 1) - P(1, 1, -1), down, 1, 1, sides);
            Sheet(P(-1, 1, -1), P(1, 1, -1) - P(-1, 1, -1), down, repeat, 1, sides);
            Sheet(P(-1, 1, 1), P(1, 1, 1) - P(-1, 1, 1), P(-1, 1, -1) - P(-1, 1, 1), repeat, 1, top);
            if (solid) Solid(bottom + Vector3.up * size.y * 0.5f, size, turn);
        }

        private void Solid(Vector3 middle, Vector3 size, float turn = 0f) => Solids.Add((middle, size, turn));

        private float Roll(float low, float high) => low + (float)dice.NextDouble() * (high - low);

        /// <summary>A little box with a printed front.</summary>
        private void Pack(Vector3 bottom, Vector3 size, float turn, Tile sort, bool back = false)
        {
            Quaternion q = Quaternion.Euler(0f, turn + Roll(-4f, 4f), 0f);
            int pick = dice.Next(16);
            Rect print = Of(sort, pick % 4 * 0.25f + 0.01f, pick / 4 * 0.25f + 0.01f, 0.23f, 0.23f), plain = new Rect(print.x + print.width * 0.05f, print.y + print.height * 0.05f, print.width * 0.05f, print.height * 0.05f);
            Vector3 P(float x, float y, float z) => bottom + q * new Vector3(x * size.x * 0.5f, y * size.y, z * size.z * 0.5f);
            Quad(P(1, 1, 1), P(-1, 1, 1), P(-1, 0, 1), P(1, 0, 1), print);
            Quad(P(-1, 1, 1), P(-1, 1, -1), P(-1, 0, -1), P(-1, 0, 1), plain);
            Quad(P(1, 1, -1), P(1, 1, 1), P(1, 0, 1), P(1, 0, -1), plain);
            Quad(P(-1, 1, 1), P(1, 1, 1), P(1, 1, -1), P(-1, 1, -1), plain);
            if (back) Quad(P(-1, 1, -1), P(1, 1, -1), P(1, 0, -1), P(-1, 0, -1), print);
        }

        /// <summary>Shelves with things in them. The front looks along the turn; double ones have a second front at the back.</summary>
        private void Rack(Vector3 at, float wide, float turn, bool both, Tile sort, float high = 1.5f)
        {
            Quaternion q = Quaternion.Euler(0f, turn, 0f);
            float deep = both ? 0.9f : 0.45f;
            Tile frame = guns ? Tile.Planks : Tile.Steel;
            Block(at, new Vector3(wide, 0.14f, deep), turn, frame, frame, frame, 2, false);
            Block(at + q * new Vector3(0f, 0f, both ? 0f : -deep * 0.5f + 0.03f), new Vector3(wide, high, 0.05f), turn, frame, frame, frame, 2, false);
            for (int side = -1; side <= 1; side += 2) Block(at + q * new Vector3(side * (wide * 0.5f), 0f, 0f), new Vector3(0.05f, high + 0.06f, deep), turn, frame, frame, frame, 1, false);
            Solid(at + Vector3.up * high * 0.5f, new Vector3(wide + 0.06f, high, deep), turn);
            int levels = Mathf.RoundToInt(high / 0.42f);
            for (int face = 0; face < (both ? 2 : 1); face++)
            {
                Quaternion way = q * Quaternion.Euler(0f, face * 180f, 0f);
                float middle = both ? 0.24f : 0.02f;
                for (int level = 0; level < levels; level++)
                {
                    float y = 0.14f + level * 0.4f;
                    if (level > 0) Block(at + way * new Vector3(0f, y - 0.03f, middle), new Vector3(wide - 0.06f, 0.03f, 0.4f), turn + face * 180f, Tile.Till, frame, frame, Mathf.CeilToInt(wide), false);
                    float x = -wide * 0.5f + 0.12f;
                    while (x < wide * 0.5f - 0.1f)
                    {
                        // The same thing a few times next to each other, and now and then a gap.
                        bool can = sort == Tile.Cans;
                        Vector3 size = can ? new Vector3(0.1f, 0.15f, 0.1f) : sort == Tile.AmmoBoxes ? new Vector3(0.17f, 0.1f, 0.13f) : new Vector3(Roll(0.13f, 0.2f), Roll(0.18f, 0.29f), 0.09f);
                        if (dice.NextDouble() < 0.07) { x += size.x + 0.03f; continue; }
                        int high_ = sort == Tile.AmmoBoxes ? 1 + dice.Next(3) : can ? 1 + dice.Next(2) : 1;
                        for (int n = 0; n < high_; n++) Pack(at + way * new Vector3(x + size.x * 0.5f, y + n * size.y, middle + 0.1f), size, turn + face * 180f, sort);
                        x += size.x + 0.025f;
                    }
                }
                Shelves.Add(at + way * new Vector3(0f, 0f, deep * 0.5f + 0.6f));
            }
        }

        /// <summary>A picture on a wall.</summary>
        private void Poster(Vector3 middle, float wide, float tall, float turn, Tile tile)
        {
            Quaternion q = Quaternion.Euler(0f, turn, 0f);
            Vector3 r = q * Vector3.left * wide, u = Vector3.up * tall;
            Quad(middle - r * 0.5f + u * 0.5f, middle + r * 0.5f + u * 0.5f, middle + r * 0.5f - u * 0.5f, middle - r * 0.5f - u * 0.5f, Of(tile));
        }

        /// <summary>Part of a wall, with the picture cut to size. Left and right as seen by whoever looks at it; heights from the floor.</summary>
        private void Wall(Vector3 left, Vector3 right, float low, float high, Tile tile)
        {
            int count = Mathf.Max(1, Mathf.RoundToInt((right - left).magnitude / 2f));
            for (int i = 0; i < count; i++)
            {
                Vector3 a = Vector3.Lerp(left, right, i / (float)count), b = Vector3.Lerp(left, right, (i + 1f) / count);
                Quad(a + Vector3.up * high, b + Vector3.up * high, b + Vector3.up * low, a + Vector3.up * low, Of(tile, 0f, low / Tall, 1f, (high - low) / Tall));
            }
        }

        private void Build()
        {
            bool garage = Plan.Roller;
            Tile wall = garage ? Tile.Sheeting : guns || Plan.Timber ? Tile.Planks : police ? Tile.PoliceWall : pizza ? Tile.PizzaWall : Tile.Wall, floor = garage ? Tile.Concrete : guns || Plan.Timber ? Tile.WoodFloor : pizza ? Tile.PizzaFloor : Tile.Floor, roof = garage ? Tile.Sheeting : guns || Plan.Timber ? Tile.Boards : Tile.Ceiling;
            Vector3 X = Vector3.right * HalfX * 2f, Z = Vector3.forward * HalfZ * 2f;
            Vector3 P(float x, float y, float z) => new Vector3(x * HalfX, y, z * HalfZ);
            int wide = Mathf.RoundToInt(HalfX), deep = Mathf.RoundToInt(HalfZ);
            Sheet(P(-1, 0, 1), X, -Z, wide, deep, floor);
            Sheet(P(-1, Tall, -1), X, Z, wide, deep, roof);
            Wall(P(-1, 0, 1), P(1, 0, 1), 0f, Tall, wall);
            Wall(P(1, 0, 1), P(1, 0, -1), 0f, Tall, wall);
            Wall(P(-1, 0, -1), P(-1, 0, 1), 0f, Tall, wall);
            // The front wall leaves the door open; its sides reach through to the street.
            float front = -HalfZ, door = -Plan.DoorX, half = Plan.DoorWide * 0.5f, over = Plan.DoorTall, outer = front - ShopPlan.Skin - 0.01f;
            Wall(new Vector3(HalfX, 0f, front), new Vector3(door + half, 0f, front), 0f, Tall, wall);
            Wall(new Vector3(door - half, 0f, front), new Vector3(-HalfX, 0f, front), 0f, Tall, wall);
            Wall(new Vector3(door + half, 0f, front), new Vector3(door - half, 0f, front), over, Tall, wall);
            Tile frame = garage ? Tile.Hazard : guns || Plan.Timber ? Tile.Boards : Tile.Steel;
            Wall(new Vector3(door + half, 0f, front), new Vector3(door + half, 0f, outer), 0f, over, frame);
            Wall(new Vector3(door - half, 0f, outer), new Vector3(door - half, 0f, front), 0f, over, frame);
            Sheet(new Vector3(door - half, over, outer), Vector3.right * half * 2f, Vector3.forward * (front - outer), 2, 1, frame);
            Sheet(new Vector3(door - half, 0.004f, front), Vector3.right * half * 2f, Vector3.forward * (outer - front), 2, 1, garage ? Tile.Concrete : Tile.Mat);

            Vector3 at = Plan.Middle;
            float back = at.z - Plan.Back, side = Plan.OutX, high = Plan.High - Plan.Floor;
            Solid(new Vector3(0f, -0.2f, (back + front) * 0.5f), new Vector3(side * 2f, 0.4f, back - front + 0.6f));
            Solid(new Vector3(0f, (Tall + high) * 0.5f, (back + outer) * 0.5f), new Vector3(side * 2f, high - Tall, back - outer));
            Solid(new Vector3(0f, high * 0.5f, (back + HalfZ) * 0.5f), new Vector3(side * 2f, high, back - HalfZ));
            for (int s = -1; s <= 1; s += 2)
            {
                Solid(new Vector3(s * (side + HalfX) * 0.5f, high * 0.5f, (back + outer) * 0.5f), new Vector3(side - HalfX, high, back - outer));
                float jamb = door + s * half, end = s * side;
                Solid(new Vector3((jamb + end) * 0.5f, high * 0.5f, (front + outer) * 0.5f), new Vector3(Mathf.Abs(end - jamb), high, front - outer));
            }
            Solid(new Vector3(door, (over + high) * 0.5f, (front + outer) * 0.5f), new Vector3(half * 2f, high - over, front - outer));

            // Lamps in the ceiling.
            int across = Plan.Kind == ShopPlan.Style.Small ? 2 : 3;
            for (int i = 0; i < across; i++)
                for (int k = 0; k < 2; k++)
                {
                    Vector3 a = new Vector3((i - (across - 1) * 0.5f) * 3.5f - 0.75f, Tall - 0.02f, (k - 0.5f) * HalfZ - 0.25f);
                    Quad(a, a + Vector3.right * 1.5f, a + new Vector3(1.5f, 0f, 0.5f), a + Vector3.forward * 0.5f, Of(Tile.Lamp));
                }
            if (garage) Keeper = FurnishGarage();
            else
            {
                float inner = front + 0.02f;
                Quad(new Vector3(-0.9f, 0.015f, front + 1.4f), new Vector3(0.9f, 0.015f, front + 1.4f), new Vector3(0.9f, 0.015f, front + 0.2f), new Vector3(-0.9f, 0.015f, front + 0.2f), Of(Tile.Mat));
                Quad(new Vector3(0.45f, over + 0.42f, inner), new Vector3(-0.45f, over + 0.42f, inner), new Vector3(-0.45f, over + 0.15f, inner), new Vector3(0.45f, over + 0.15f, inner), Of(Tile.Door, 0.27f, 0.78f, 0.46f, 0.11f));
                float window = (HalfX + 0.9f) * 0.5f;
                Poster(new Vector3(-window, 1.65f, inner), HalfX - 2.1f - (police ? 0.8f : 0f), 1.6f, 0f, police ? Tile.Barred : Tile.Window);
                Poster(new Vector3(window, 1.65f, inner), HalfX - 2.1f - (police ? 0.8f : 0f), 1.6f, 0f, police ? Tile.Barred : Tile.Window);
                panes.AddRange(triangles.GetRange(triangles.Count - 12, 12)); // the two windows are drawn on their own
                triangles.RemoveRange(triangles.Count - 12, 12);
                Keeper = guns ? FurnishGuns() : police ? FurnishPolice() : pizza ? FurnishPizza() : Plan.Kind == ShopPlan.Style.Small ? FurnishSmall() : FurnishShop();
            }

            Room = new Mesh { name = "Shop Inside" };
            Room.SetVertices(points);
            Room.SetNormals(normals);
            Room.SetUVs(0, uvs);
            Room.subMeshCount = panes.Count > 0 ? 2 : 1;
            Room.SetTriangles(triangles, 0);
            if (panes.Count > 0) Room.SetTriangles(panes, 1);
            Room.RecalculateBounds();
            if (guns || garage || police) Kit = kit.Build("Shop Things");
            points.Clear(); normals.Clear(); uvs.Clear(); triangles.Clear(); panes.Clear();
        }

        /// <summary>The little shop of a village station: the same things, closer together.</summary>
        private Vector3 FurnishSmall()
        {
            Block(new Vector3(-2.75f, 0f, -0.7f), new Vector3(3f, 1f, 0.7f), 90f, Tile.CounterFront, Tile.CounterFront, Tile.CounterTop, 3);
            Block(new Vector3(-2.8f, 1f, -0.4f), new Vector3(0.5f, 0.34f, 0.4f), -90f, Tile.Till, Tile.Dark, Tile.Dark, 1, false);
            for (int i = 0; i < 5; i++) Pack(new Vector3(-2.55f, 1f, -1.9f + i * 0.17f), new Vector3(0.13f, 0.2f, 0.08f), 90f, Tile.Packs, true);
            Rack(new Vector3(-4.3f, 0.9f, -0.9f), 2.4f, 90f, false, Tile.Packs, 1.35f);
            Poster(new Vector3(-HalfX + 0.02f, 2.5f, -0.9f), 2.1f, 0.65f, 90f, Tile.PosterCoffee);
            Block(new Vector3(-3.3f, 0f, HalfZ - 0.4f), new Vector3(2.4f, 0.95f, 0.75f), 180f, Tile.CounterFront, Tile.CounterFront, Tile.CounterTop, 2);
            Block(new Vector3(-3.85f, 0.95f, HalfZ - 0.35f), new Vector3(0.8f, 0.85f, 0.5f), 180f, Tile.Coffee, Tile.Steel, Tile.Steel, 1, false);
            Block(new Vector3(-2.75f, 0.95f, HalfZ - 0.35f), new Vector3(1f, 0.8f, 0.5f), 180f, Tile.Slush, Tile.Steel, Tile.Steel, 1, false);
            for (int i = 0; i < 5; i++) Block(new Vector3(-1.4f + i * 1.28f, 0f, HalfZ - 0.4f), new Vector3(1.24f, 2.15f, 0.8f), 180f, Tile.Fridge, Tile.Steel, Tile.Steel);
            Block(new Vector3(1.16f, 2.15f, HalfZ - 0.4f), new Vector3(6.4f, 0.4f, 0.75f), 180f, Tile.CounterFront, Tile.Steel, Tile.Steel, 5, false);
            Shelves.Add(new Vector3(1f, 0f, HalfZ - 1.4f));
            Rack(new Vector3(1.6f, 0f, -0.35f), 2.6f, 90f, true, Tile.Cans);
            Rack(new Vector3(HalfX - 0.24f, 0f, 0f), 3.2f, -90f, false, Tile.Packs, 1.95f);
            Block(new Vector3(3.2f, 0f, -HalfZ + 0.4f), new Vector3(1.1f, 0.95f, 0.7f), 0f, Tile.Ice, Tile.Freezer, Tile.Freezer);
            Block(new Vector3(-4.1f, 0f, -2.6f), new Vector3(0.7f, 0.55f, 0.7f), 12f, Tile.Carton, Tile.Carton, Tile.Carton);
            Poster(new Vector3(HalfX - 0.02f, 2.45f, 0f), 1.4f, 0.8f, -90f, Tile.PosterFood);
            Counter = new Vector3(-1.9f, 0f, -0.6f);
            return new Vector3(-3.5f, 0f, -0.5f);
        }

        /// <summary>Rico's: a bay to drive into on the left, a car on the lift on the right, and tools everywhere.</summary>
        private Vector3 FurnishGarage()
        {
            float back = HalfZ;
            // The bay, marked on the floor.
            for (int side = -1; side <= 1; side += 2)
                Quad(new Vector3(-1.6f + side * 1.75f - 0.07f, 0.012f, back - 1.6f), new Vector3(-1.6f + side * 1.75f + 0.07f, 0.012f, back - 1.6f), new Vector3(-1.6f + side * 1.75f + 0.07f, 0.012f, -back + 0.4f), new Vector3(-1.6f + side * 1.75f - 0.07f, 0.012f, -back + 0.4f), Of(Tile.Hazard));
            // Workbenches and the wall of tools.
            Block(new Vector3(-2.4f, 0f, back - 0.4f), new Vector3(5.4f, 0.95f, 0.75f), 180f, Tile.Bench, Tile.Bench, Tile.Planks, 4);
            Sheet(new Vector3(-5f, 2.75f, back - 0.03f), Vector3.right * 5.6f, Vector3.down * 1.55f, 3, 1, Tile.Tools);
            Poster(new Vector3(-2.2f, 3.65f, back - 0.03f), 4.6f, 1.1f, 180f, Tile.RicoSign);
            Block(new Vector3(-0.6f, 0.95f, back - 0.4f), new Vector3(0.9f, 0.4f, 0.4f), 180f, Tile.CounterFront, Tile.CounterFront, Tile.CounterFront, 1, false);
            for (int i = 0; i < 6; i++) Pack(new Vector3(-3.1f + i * 0.2f, 0.95f, back - 0.35f), new Vector3(0.12f, 0.2f, 0.12f), 180f, Tile.Cans);
            // The lift with somebody's car on it.
            for (int side = -1; side <= 1; side += 2)
            {
                MoreModels.Box(kit, 3.9f + side * 1.45f, 0f, 0.6f, 0.34f, 3.3f, 0.34f, Swatch.Blue);
                MoreModels.Box(kit, 3.9f + side * 1.45f, 0f, 0.6f, 0.6f, 0.12f, 0.8f, Swatch.TrimDark);
                MoreModels.Box(kit, 3.9f + side * 1.02f, 1.72f, 0.6f, 0.7f, 0.12f, 0.24f, Swatch.Yellow);
                MoreModels.Box(kit, 3.9f + side * 0.72f, 1.8f, 0.6f, 0.16f, 0.1f, 2.9f, Swatch.Yellow);
                Solid(new Vector3(3.9f + side * 1.45f, 1.65f, 0.6f), new Vector3(0.5f, 3.3f, 0.5f));
            }
            MoreModels.Box(kit, 3.9f, 3.3f, 0.6f, 3.24f, 0.2f, 0.34f, Swatch.Blue);
            kit.Add(CityKit.Get("C_Hatch"), new Vector3(3.9f, 1.86f, 0.6f), Quaternion.Euler(0f, 180f, 0f), 3);
            Solid(new Vector3(3.9f, 2.5f, 0.6f), new Vector3(1.8f, 1.2f, 4f));
            // Tyres, drums, a red tool chest, boxes of parts.
            for (int i = 0; i < 3; i++) kit.Add(CityKit.Get("P_Tyres"), new Vector3(2.2f + i * 1.12f, 0f, back - 0.65f), Quaternion.Euler(0f, i * 40f, 0f));
            Solid(new Vector3(3.3f, 0.5f, back - 0.65f), new Vector3(3.4f, 1f, 1f));
            for (int i = 0; i < 2; i++) { kit.Add(CityKit.Get("P_Barrel"), new Vector3(5.6f, 0f, back - 0.6f - i * 0.95f), Quaternion.identity); Solid(new Vector3(5.6f, 0.55f, back - 0.6f - i * 0.95f), new Vector3(0.8f, 1.1f, 0.8f)); }
            Block(new Vector3(HalfX - 0.35f, 0f, -2.6f), new Vector3(1.3f, 1.25f, 0.6f), -90f, Tile.CounterFront, Tile.CounterFront, Tile.Dark);
            Block(new Vector3(HalfX - 0.45f, 0f, -4.2f), new Vector3(0.8f, 0.7f, 0.8f), 8f, Tile.Carton, Tile.Carton, Tile.Carton);
            Block(new Vector3(HalfX - 0.5f, 0.7f, -4.2f), new Vector3(0.6f, 0.5f, 0.6f), -12f, Tile.Carton, Tile.Carton, Tile.Carton, 1, false);
            Poster(new Vector3(HalfX - 0.02f, 2.5f, -2.6f), 1.5f, 1.2f, -90f, Tile.PosterCar);
            // His desk by the wall.
            Block(new Vector3(-5.35f, 0f, 1.5f), new Vector3(1.8f, 0.85f, 0.8f), 90f, Tile.Bench, Tile.Bench, Tile.Planks, 2);
            Block(new Vector3(-5.45f, 0.85f, 1.2f), new Vector3(0.45f, 0.34f, 0.4f), 90f, Tile.Till, Tile.Dark, Tile.Dark, 1, false);
            Poster(new Vector3(-HalfX + 0.02f, 2.5f, 1.5f), 1.3f, 1f, 90f, Tile.PosterCoffee);
            Counter = new Vector3(-4.2f, 0f, 2.6f);
            return new Vector3(-5.3f, 0f, 3.1f);
        }

        private Vector3 FurnishShop()
        {
            // The counter on the left, with everything that stands on one.
            Block(new Vector3(-3.55f, 0f, -0.9f), new Vector3(3.6f, 1f, 0.75f), 90f, Tile.CounterFront, Tile.CounterFront, Tile.CounterTop, 3);
            Block(new Vector3(-4.6f, 0f, 1.25f), new Vector3(0.7f, 1f, 1.9f), 0f, Tile.CounterFront, Tile.CounterFront, Tile.CounterTop);
            Block(new Vector3(-3.6f, 1f, -0.7f), new Vector3(0.5f, 0.34f, 0.4f), -90f, Tile.Till, Tile.Dark, Tile.Dark, 1, false);
            for (int i = 0; i < 6; i++) Pack(new Vector3(-3.35f, 1f, -2.4f + i * 0.16f), new Vector3(0.13f, 0.2f, 0.08f), 90f, Tile.Packs, true);
            for (int i = 0; i < 5; i++) Pack(new Vector3(-3.3f, 1f, 0.1f + i * 0.13f), new Vector3(0.1f, 0.15f, 0.1f), 90f, Tile.Cans, true);
            // Behind it: cigarettes would be here, but this shop has more coffee.
            Rack(new Vector3(-5.3f, 0.9f, -1.6f), 2.6f, 90f, false, Tile.Packs, 1.35f);
            Poster(new Vector3(-HalfX + 0.02f, 2.55f, -1.4f), 2.4f, 0.75f, 90f, Tile.PosterCoffee);
            // Coffee and slush along the back left.
            Block(new Vector3(-4.05f, 0f, HalfZ - 0.4f), new Vector3(2.7f, 0.95f, 0.75f), 180f, Tile.CounterFront, Tile.CounterFront, Tile.CounterTop, 2);
            Block(new Vector3(-4.75f, 0.95f, HalfZ - 0.35f), new Vector3(0.8f, 0.85f, 0.5f), 180f, Tile.Coffee, Tile.Steel, Tile.Steel, 1, false);
            Block(new Vector3(-3.55f, 0.95f, HalfZ - 0.35f), new Vector3(1f, 0.8f, 0.5f), 180f, Tile.Slush, Tile.Steel, Tile.Steel, 1, false);
            Poster(new Vector3(-4.05f, 2.45f, HalfZ - 0.02f), 2.2f, 0.9f, 180f, Tile.PosterCoffee);
            // Fridges along the back.
            for (int i = 0; i < 6; i++) Block(new Vector3(-1.95f + i * 1.28f, 0f, HalfZ - 0.4f), new Vector3(1.24f, 2.25f, 0.8f), 180f, Tile.Fridge, Tile.Steel, Tile.Steel);
            Block(new Vector3(1.25f, 2.25f, HalfZ - 0.4f), new Vector3(7.7f, 0.4f, 0.75f), 180f, Tile.CounterFront, Tile.Steel, Tile.Steel, 6, false);
            Shelves.Add(new Vector3(1.2f, 0f, HalfZ - 1.4f));
            // Two double shelves to walk around, and one on the wall.
            Rack(new Vector3(0.55f, 0f, 0.55f), 3.5f, 90f, true, Tile.Packs);
            Rack(new Vector3(3f, 0f, 0.55f), 3.5f, 90f, true, Tile.Cans);
            Rack(new Vector3(HalfX - 0.24f, 0f, 0.6f), 4.4f, -90f, false, Tile.Packs, 1.95f);
            // Magazines, an ice box, boxes nobody has unpacked, posters.
            Block(new Vector3(HalfX - 0.3f, 0f, -3.1f), new Vector3(1.7f, 1.7f, 0.5f), -90f, Tile.Magazines, Tile.Steel, Tile.Steel);
            Block(new Vector3(1.75f, 0f, -HalfZ + 0.45f), new Vector3(1.1f, 0.95f, 0.75f), 0f, Tile.Ice, Tile.Freezer, Tile.Freezer);
            Block(new Vector3(-5f, 0f, -3.9f), new Vector3(0.75f, 0.6f, 0.75f), 10f, Tile.Carton, Tile.Carton, Tile.Carton);
            Block(new Vector3(-4.95f, 0.6f, -3.95f), new Vector3(0.55f, 0.45f, 0.55f), -14f, Tile.Carton, Tile.Carton, Tile.Carton, 1, false);
            Block(new Vector3(-4.2f, 0f, -4.05f), new Vector3(0.6f, 0.5f, 0.6f), 24f, Tile.Carton, Tile.Carton, Tile.Carton);
            Poster(new Vector3(HalfX - 0.02f, 2.5f, 0.4f), 1.5f, 0.95f, -90f, Tile.PosterFood);
            Poster(new Vector3(HalfX - 0.02f, 2.45f, -2.9f), 1.3f, 0.9f, -90f, Tile.PosterCar);
            Counter = new Vector3(-2.65f, 0f, -0.9f);
            return new Vector3(-4.35f, 0f, -0.75f);
        }

        private Vector3 FurnishGuns()
        {
            // A long glass case across the room, and the wall of guns behind it.
            Block(new Vector3(-0.6f, 0f, 1.9f), new Vector3(6.6f, 0.75f, 0.8f), 180f, Tile.Planks, Tile.Planks, Tile.Boards, 4);
            Block(new Vector3(-0.6f, 0.75f, 1.9f), new Vector3(6.6f, 0.3f, 0.8f), 180f, Tile.GlassCase, Tile.GlassCase, Tile.GlassCase, 5);
            Block(new Vector3(1.9f, 1.05f, 1.95f), new Vector3(0.5f, 0.34f, 0.4f), 180f, Tile.Till, Tile.Dark, Tile.Dark, 1, false);
            Sheet(new Vector3(-HalfX + 0.7f, 2.75f, HalfZ - 0.04f), Vector3.right * 9.8f, Vector3.down * 1.95f, 5, 1, Tile.Pegs);
            Sheet(new Vector3(-HalfX + 0.04f, 2.65f, -2.6f), Vector3.forward * 5.4f, Vector3.down * 1.7f, 3, 1, Tile.Pegs);
            void Hang(string model, float x, float y, float size) => kit.Add(CityKit.Get(model), new Vector3(x, y, HalfZ - 0.12f), Quaternion.Euler(0f, 90f, 0f), 0, size);
            void Side(string model, float z, float y, float size) => kit.Add(CityKit.Get(model), new Vector3(-HalfX + 0.12f, y, z), Quaternion.Euler(0f, 0f, 0f), 0, size);
            for (int i = 0; i < 6; i++)
            {
                Hang(i % 2 == 0 ? "I_Shotgun" : "I_Rifle", -4.1f + i * 1.55f, 2.4f, 1.35f);
                Hang(i % 2 == 0 ? "I_Rifle" : "I_Shotgun", -4.1f + i * 1.55f, 1.92f, 1.35f);
            }
            for (int i = 0; i < 12; i++) Hang(i % 3 == 0 ? "I_Revolver" : "I_Pistol", -4.35f + i * 0.78f, 1.4f, 1.6f);
            for (int i = 0; i < 3; i++) { Side(i == 1 ? "I_Shotgun" : "I_Rifle", -1.9f + i * 1.7f, 2.25f, 1.5f); Side(i == 1 ? "I_Rifle" : "I_Shotgun", -1.9f + i * 1.7f, 1.7f, 1.5f); Side("I_Revolver", -1.9f + i * 1.7f, 1.25f, 1.7f); }
            // In the case, lying on felt.
            for (int i = 0; i < 9; i++) kit.Add(CityKit.Get(i % 2 == 0 ? "I_Pistol" : "I_Revolver"), new Vector3(-3.4f + i * 0.62f, 1.075f, 1.9f), Quaternion.Euler(0f, 90f, 90f), 0, 1.25f);
            // Targets, crates and a mounted cow.
            kit.Add(CityKit.Get("P_Target"), new Vector3(4.6f, 0f, 3.6f), Quaternion.Euler(0f, 205f, 0f), 0, 0.95f);
            kit.Add(CityKit.Get("P_Barrel"), new Vector3(4.9f, 0f, -3.9f), Quaternion.identity, 0, 0.8f);
            Solid(new Vector3(4.6f, 0.9f, 3.6f), new Vector3(1f, 1.8f, 0.5f), 25f);
            // Ammunition to walk along.
            Rack(new Vector3(HalfX - 0.24f, 0f, 0.1f), 4f, -90f, false, Tile.AmmoBoxes, 1.9f);
            Rack(new Vector3(1.7f, 0f, -1.4f), 2.6f, 0f, true, Tile.AmmoBoxes, 1.1f);
            for (int i = 0; i < 4; i++) Block(new Vector3(-4.8f + i * 0.8f, 0f, -4.1f), new Vector3(0.75f, 0.5f, 0.6f), i * 3f, Tile.Carton, Tile.Carton, Tile.Carton);
            Block(new Vector3(-4.4f, 0.5f, -4.1f), new Vector3(0.75f, 0.5f, 0.6f), -6f, Tile.Carton, Tile.Carton, Tile.Carton, 1, false);
            Poster(new Vector3(HalfX - 0.02f, 2.5f, 0.2f), 0.95f, 0.95f, -90f, Tile.TargetPoster);
            Poster(new Vector3(HalfX - 0.02f, 2.5f, 1.5f), 0.95f, 0.95f, -90f, Tile.TargetPoster);
            Poster(new Vector3(HalfX - 0.02f, 2.4f, -2.7f), 1.4f, 1f, -90f, Tile.PosterCar);
            Shelves.Add(new Vector3(-4.6f, 0f, 0f));
            Counter = new Vector3(-0.6f, 0f, 1f);
            return new Vector3(-0.4f, 0f, 3.1f);
        }

        /// <summary>The police station: a desk to talk to, chairs to wait on, offices behind it and two cells.</summary>
        private Vector3 FurnishPolice()
        {
            float back = HalfZ;
            // The front desk, with a computer, a till for bail and what the officer lives on.
            Block(new Vector3(-0.9f, 0f, -0.2f), new Vector3(4.8f, 1.05f, 0.8f), 180f, Tile.PoliceDesk, Tile.PoliceDesk, Tile.CounterTop, 3);
            Block(new Vector3(-2.3f, 1.05f, -0.1f), new Vector3(0.62f, 0.44f, 0.12f), 0f, Tile.Screen, Tile.Dark, Tile.Dark, 1, false);
            Block(new Vector3(0.7f, 1.05f, -0.15f), new Vector3(0.6f, 0.1f, 0.45f), 172f, Tile.Carton, Tile.Carton, Tile.Donuts, 1, false);
            for (int i = 0; i < 2; i++) Pack(new Vector3(0.1f + i * 0.2f, 1.05f, -0.3f), new Vector3(0.1f, 0.14f, 0.1f), 180f, Tile.Cans, true);
            // Two offices behind it.
            for (int i = 0; i < 2; i++)
            {
                float x = -4.6f + i * 2.8f;
                Block(new Vector3(x, 0f, 3.2f), new Vector3(1.9f, 0.76f, 0.9f), 180f, Tile.PoliceDesk, Tile.PoliceDesk, Tile.Planks);
                Block(new Vector3(x - 0.3f, 0.76f, 3.3f), new Vector3(0.66f, 0.46f, 0.1f), 0f, Tile.Screen, Tile.Dark, Tile.Dark, 1, false);
                Block(new Vector3(x + 0.55f, 0.76f, 3.15f), new Vector3(0.3f, 0.16f, 0.4f), 8f, Tile.Freezer, Tile.Freezer, Tile.Freezer, 1, false);
                Block(new Vector3(x, 0f, 4.15f), new Vector3(0.55f, 0.48f, 0.55f), 0f, Tile.Dark, Tile.Dark, Tile.Dark);
                Block(new Vector3(x, 0.48f, 4.4f), new Vector3(0.55f, 0.6f, 0.08f), 0f, Tile.Dark, Tile.Dark, Tile.Dark, 1, false);
            }
            for (int i = 0; i < 3; i++) Block(new Vector3(-HalfX + 0.36f, 0f, 0.6f + i * 0.74f), new Vector3(0.72f, 1.45f, 0.65f), 90f, Tile.Cabinet, Tile.Steel, Tile.Steel);
            Poster(new Vector3(-3.2f, 2.3f, back - 0.03f), 3.6f, 1.5f, 180f, Tile.Map);
            Poster(new Vector3(0.6f, 2.3f, back - 0.03f), 1.6f, 1.6f, 180f, name == "W_Sheriff" ? Tile.SheriffSign : name == "W_Ranger" ? Tile.RangerSign : name == "W_Patrol" ? Tile.PatrolSign : Tile.PoliceSign);
            // Two cells along the right, closed off with bars.
            const float cell = 2.5f, start = -0.2f;
            float middle = (start + back) * 0.5f;
            void Bars(Vector3 from, Vector3 to)
            {
                Vector3 way = to - from;
                int count = Mathf.RoundToInt(way.magnitude / 0.2f);
                for (int i = 0; i <= count; i++) { Vector3 p = from + way * (i / (float)count); MoreModels.Box(kit, p.x, 0f, p.z, 0.05f, Tall, 0.05f, Swatch.Metal); }
                foreach (float y in new[] { 0.05f, 1.15f, 2.35f }) MoreModels.Box(kit, (from.x + to.x) * 0.5f, y, (from.z + to.z) * 0.5f, Mathf.Abs(way.x) + 0.08f, 0.08f, Mathf.Abs(way.z) + 0.08f, Swatch.TrimDark);
                Solid((from + to) * 0.5f + Vector3.up * Tall * 0.5f, new Vector3(Mathf.Abs(way.x) + 0.12f, Tall, Mathf.Abs(way.z) + 0.12f));
            }
            Bars(new Vector3(cell, 0f, start), new Vector3(cell, 0f, back));
            Bars(new Vector3(cell, 0f, start), new Vector3(HalfX, 0f, start));
            Block(new Vector3((cell + HalfX) * 0.5f, 0f, middle), new Vector3(HalfX - cell - 0.1f, Tall - 0.02f, 0.14f), 180f, Tile.CellWall, Tile.CellWall, Tile.CellWall, 2);
            for (int i = 0; i < 2; i++)
            {
                float z = start + (back - start) * (0.25f + i * 0.5f);
                Poster(new Vector3(HalfX - 0.02f, Tall * 0.5f, z), 2.5f, Tall - 0.04f, -90f, Tile.CellWall);
                Block(new Vector3(HalfX - 0.45f, 0.35f, z), new Vector3(2f, 0.14f, 0.8f), -90f, Tile.Steel, Tile.Steel, Tile.Freezer, 1, false);
                Block(new Vector3(HalfX - 0.45f, 0.49f, z + 0.75f), new Vector3(0.4f, 0.1f, 0.6f), -90f, Tile.Freezer, Tile.Freezer, Tile.Freezer, 1, false);
                // The door of the cell, with its lock.
                MoreModels.Box(kit, cell - 0.02f, 0f, z - 0.5f, 0.09f, 2.35f, 0.09f, Swatch.Yellow);
                MoreModels.Box(kit, cell - 0.02f, 0f, z + 0.5f, 0.09f, 2.35f, 0.09f, Swatch.Yellow);
                MoreModels.Box(kit, cell - 0.04f, 0.95f, z - 0.36f, 0.12f, 0.24f, 0.2f, Swatch.Yellow);
            }
            Guest = new Vector3(3.7f, 0f, start + (back - start) * 0.25f);
            // Chairs to wait on, the faces everybody should know, and something to drink.
            for (int i = 0; i < 4; i++)
            {
                float z = -4.4f + i * 0.78f;
                Block(new Vector3(-HalfX + 0.42f, 0.2f, z), new Vector3(0.62f, 0.26f, 0.6f), 90f, Tile.PoliceDesk, Tile.PoliceDesk, Tile.PoliceDesk, 1, false);
                Block(new Vector3(-HalfX + 0.1f, 0.46f, z), new Vector3(0.62f, 0.55f, 0.1f), 90f, Tile.PoliceDesk, Tile.PoliceDesk, Tile.PoliceDesk, 1, false);
            }
            Solid(new Vector3(-HalfX + 0.4f, 0.4f, -3.23f), new Vector3(0.75f, 0.8f, 3f));
            Poster(new Vector3(-HalfX + 0.02f, 2.2f, -3.2f), 1.7f, 1.2f, 90f, Tile.PosterCar);
            Poster(new Vector3(HalfX - 0.02f, 2f, -1.9f), 2.4f, 1.7f, -90f, Tile.Wanted);
            Block(new Vector3(HalfX - 0.42f, 0f, -4.1f), new Vector3(1.24f, 2.1f, 0.8f), -90f, Tile.Fridge, Tile.Steel, Tile.Steel);
            Block(new Vector3(HalfX - 0.32f, 0f, -2.9f), new Vector3(0.6f, 0.9f, 0.6f), -90f, Tile.Freezer, Tile.Freezer, Tile.Freezer);
            Block(new Vector3(HalfX - 0.32f, 0.9f, -2.9f), new Vector3(0.5f, 0.55f, 0.42f), -90f, Tile.Coffee, Tile.Steel, Tile.Steel, 1, false);
            Counter = new Vector3(-0.9f, 0f, -1.25f);
            return new Vector3(-0.9f, 0f, 0.95f);
        }

        /// <summary>Tony's: the counter with the oven behind it on the left, tables to sit at on the right.</summary>
        private Vector3 FurnishPizza()
        {
            float back = HalfZ;
            // The counter, and the slices that are ready to take.
            Block(new Vector3(-1.45f, 0f, 0.9f), new Vector3(6.1f, 1f, 0.8f), 180f, Tile.CounterFront, Tile.CounterFront, Tile.CounterTop, 4);
            Block(new Vector3(-0.1f, 1f, 0.95f), new Vector3(2.6f, 0.42f, 0.6f), 180f, Tile.PizzaCase, Tile.Steel, Tile.Steel, 2, false);
            Block(new Vector3(-2.3f, 1f, 0.95f), new Vector3(0.5f, 0.34f, 0.4f), 0f, Tile.Till, Tile.Dark, Tile.Dark, 1, false);
            for (int i = 0; i < 5; i++) Block(new Vector3(-3.7f, 1f + i * 0.07f, 0.9f), new Vector3(0.62f, 0.065f, 0.62f), 180f + i * 5f % 11f, Tile.Carton, Tile.Carton, Tile.PizzaBox, 1, false);
            // The oven is built of bricks and never goes out.
            Block(new Vector3(-2.6f, 0f, back - 0.75f), new Vector3(2.8f, 2.1f, 1.4f), 180f, Tile.Oven, Tile.Brick, Tile.Brick);
            Block(new Vector3(-2.6f, 2.1f, back - 0.6f), new Vector3(1.4f, Tall - 2.1f, 1f), 180f, Tile.Brick, Tile.Brick, Tile.Brick, 1, false);
            // Dough on one side, a tower of boxes and drinks on the other.
            Block(new Vector3(-4.85f, 0f, back - 0.45f), new Vector3(1.4f, 0.95f, 0.8f), 180f, Tile.Steel, Tile.Steel, Tile.CounterTop);
            for (int i = 0; i < 3; i++) Block(new Vector3(-5.2f + i * 0.36f, 0.95f, back - 0.45f), new Vector3(0.24f, 0.12f, 0.24f), i * 30f, Tile.Freezer, Tile.Freezer, Tile.Freezer, 1, false);
            Block(new Vector3(0.35f, 0f, back - 0.45f), new Vector3(2.6f, 0.95f, 0.8f), 180f, Tile.Steel, Tile.Steel, Tile.CounterTop, 2);
            for (int n = 0; n < 3; n++) for (int i = 0; i < 9 - n * 3; i++) Block(new Vector3(-0.5f + n * 0.8f, 0.95f + i * 0.07f, back - 0.45f), new Vector3(0.62f, 0.065f, 0.62f), 180f + i * 7f % 9f, Tile.Carton, Tile.Carton, Tile.PizzaBox, 1, false);
            Poster(new Vector3(0.35f, 2.4f, back - 0.03f), 2.5f, 1.15f, 180f, Tile.PizzaMenu);
            Block(new Vector3(2.4f, 0f, back - 0.4f), new Vector3(1.24f, 2.15f, 0.8f), 180f, Tile.Fridge, Tile.Steel, Tile.Steel);
            Shelves.Add(new Vector3(2.4f, 0f, back - 1.4f));
            // Three tables with benches along the wall.
            for (int i = 0; i < 3; i++)
            {
                float z = -3.05f + i * 2.45f;
                Block(new Vector3(HalfX - 0.95f, 0.72f, z), new Vector3(1.8f, 0.07f, 0.85f), 180f, Tile.Steel, Tile.Steel, Tile.Table, 2, false);
                Block(new Vector3(HalfX - 0.95f, 0f, z), new Vector3(0.16f, 0.72f, 0.16f), 0f, Tile.Dark, Tile.Dark, Tile.Dark, 1, false);
                Solid(new Vector3(HalfX - 0.95f, 0.4f, z), new Vector3(1.8f, 0.8f, 0.85f));
                for (int side = -1; side <= 1; side += 2)
                {
                    Block(new Vector3(HalfX - 0.95f, 0f, z + side * 0.78f), new Vector3(1.8f, 0.46f, 0.5f), 90f - side * 90f, Tile.CounterFront, Tile.Planks, Tile.CounterFront, 1);
                    Block(new Vector3(HalfX - 0.95f, 0.46f, z + side * 1f), new Vector3(1.8f, 0.62f, 0.09f), 90f + side * 90f, Tile.CounterFront, Tile.Planks, Tile.Planks, 1, false);
                }
            }
            Poster(new Vector3(HalfX - 0.02f, 2.25f, -1.8f), 1.5f, 1f, -90f, Tile.PizzaBox);
            Poster(new Vector3(HalfX - 0.02f, 2.25f, 0.9f), 1.5f, 1f, -90f, Tile.PosterCar);
            // Two more tables by the window, and somebody who waits for a large one with everything.
            Block(new Vector3(-HalfX + 0.95f, 0.72f, -3f), new Vector3(1.7f, 0.07f, 0.85f), 180f, Tile.Steel, Tile.Steel, Tile.Table, 2, false);
            Block(new Vector3(-HalfX + 0.95f, 0f, -3f), new Vector3(0.16f, 0.72f, 0.16f), 0f, Tile.Dark, Tile.Dark, Tile.Dark, 1, false);
            Solid(new Vector3(-HalfX + 0.95f, 0.4f, -3f), new Vector3(1.7f, 0.8f, 0.85f));
            for (int side = -1; side <= 1; side += 2) Block(new Vector3(-HalfX + 0.95f, 0f, -3f + side * 0.85f), new Vector3(1.6f, 0.46f, 0.4f), 0f, Tile.Planks, Tile.Planks, Tile.Boards);
            Poster(new Vector3(-HalfX + 0.02f, 2.2f, -3f), 1.8f, 1.1f, 90f, Tile.PosterCoffee);
            Guest = new Vector3(-4.6f, 0f, -0.75f);
            Counter = new Vector3(-1.3f, 0f, -0.1f);
            return new Vector3(-1.5f, 0f, 1.95f);
        }

        // ---- the painter ----

        private int left, low;

        private void Go(Tile tile, uint color, float noise = 0f)
        {
            left = (int)tile % Across * Cell;
            low = (int)tile / Across * Cell;
            Fill(0, 0, Cell, Cell, color, noise);
        }

        private static Color32 Hex(uint c) => new Color32((byte)(c >> 16), (byte)(c >> 8), (byte)c, 255);

        /// <summary>Measured from the upper left corner of the tile.</summary>
        private void Fill(int x, int y, int wide, int tall, uint color, float noise = 0f)
        {
            Color32 c = Hex(color);
            for (int j = Mathf.Max(0, y); j < Mathf.Min(Cell, y + tall); j++)
                for (int i = Mathf.Max(0, x); i < Mathf.Min(Cell, x + wide); i++)
                {
                    float light = noise > 0f ? 1f + ((float)dice.NextDouble() - 0.5f) * noise : 1f;
                    pixels[(low + Cell - 1 - j) * Cell * Across + left + i] = noise > 0f ? new Color32((byte)Mathf.Clamp(c.r * light, 0f, 255f), (byte)Mathf.Clamp(c.g * light, 0f, 255f), (byte)Mathf.Clamp(c.b * light, 0f, 255f), 255) : c;
                }
        }

        private void Disc(float x, float y, float r, uint color)
        {
            Color32 c = Hex(color);
            for (int j = Mathf.Max(0, (int)(y - r)); j <= Mathf.Min(Cell - 1, (int)(y + r)); j++)
                for (int i = Mathf.Max(0, (int)(x - r)); i <= Mathf.Min(Cell - 1, (int)(x + r)); i++)
                    if ((i - x) * (i - x) + (j - y) * (j - y) <= r * r) pixels[(low + Cell - 1 - j) * Cell * Across + left + i] = c;
        }

        private void Star(float x, float y, float r, uint color)
        {
            Color32 c = Hex(color);
            for (int j = (int)(y - r); j <= y + r; j++)
                for (int i = (int)(x - r); i <= x + r; i++)
                {
                    float a = Mathf.Repeat(Mathf.Atan2(i - x, y - j) / (Mathf.PI * 0.4f) + 0.5f, 1f) - 0.5f;
                    float edge = 0.382f * r / Mathf.Lerp(0.382f, 1f, Mathf.Pow(Mathf.Abs(a) * 2f, 0.75f));
                    if (i >= 0 && j >= 0 && i < Cell && j < Cell && (i - x) * (i - x) + (j - y) * (j - y) <= edge * edge) pixels[(low + Cell - 1 - j) * Cell * Across + left + i] = c;
                }
        }

        private void Print(string text, int x, int y, int dot, uint color)
        {
            foreach (char letter in text)
            {
                for (int row = 0; row < 5; row++)
                    for (int column = 0; column < 5; column++)
                        if (PixelText.Dot(letter, column, row)) Fill(x + column * dot, y + row * dot, dot, dot, color);
                x += 6 * dot;
            }
        }

        private static readonly uint[] Bright = { 0xe8433a, 0xf5a623, 0x3fae5a, 0x2f7fd6, 0xf7d23e, 0x8e52c7, 0xf26fa5, 0x25b3b0, 0xffffff, 0x6b4a2f };
        private uint Any() => Bright[dice.Next(Bright.Length)];

        private void Paint()
        {
            pixels = new Color32[Cell * Across * Cell * Across];
            // Stone tiles with joints and a few specks.
            Go(Tile.Floor, 0xb9b4aa);
            for (int i = 0; i < 4; i++) for (int k = 0; k < 4; k++) Fill(i * 32 + 1, k * 32 + 1, 30, 30, (i + k) % 2 == 0 ? 0xe9e3d6u : 0xcfd8dcu, 0.05f);
            for (int i = 0; i < 26; i++) Fill(dice.Next(126), dice.Next(126), 2, 1, 0xa8a297);
            Go(Tile.Wall, 0xf4ecd8, 0.03f);
            Fill(0, 52, 128, 9, 0xe0413a); Fill(0, 63, 128, 3, 0xf0a63a); Fill(0, 118, 128, 10, 0x6a6e78);
            Go(Tile.Ceiling, 0xeceeee, 0.03f);
            Fill(0, 0, 128, 2, 0xc4c8ca); Fill(0, 0, 2, 128, 0xc4c8ca); Fill(0, 63, 128, 2, 0xc4c8ca); Fill(63, 0, 2, 128, 0xc4c8ca);
            Go(Tile.Lamp, 0xffffff); Fill(0, 0, 128, 6, 0xd9dcdc); Fill(0, 122, 128, 6, 0xd9dcdc); Fill(42, 0, 3, 128, 0xe6e9e9); Fill(84, 0, 3, 128, 0xe6e9e9);
            // Sixteen printed boxes, sixteen cans.
            Go(Tile.Packs, 0xffffff);
            for (int i = 0; i < 16; i++)
            {
                int x = i % 4 * 32, y = i / 4 * 32;
                uint main = Any(), other = Any();
                Fill(x, y, 32, 32, main); Fill(x, y + 4, 32, 3, other); Fill(x + 4, y + 9, 24, 9, 0xffffff);
                for (int n = 0; n < 5; n++) if (dice.NextDouble() < 0.85) Fill(x + 6 + n * 4, y + 11, 3, 5, main == 0xffffff ? 0x2f7fd6u : main);
                Disc(x + 16, y + 24, 5f, other == main ? 0xffffffu : other); Fill(x + 24, y + 26, 6, 4, 0xffe45c);
            }
            Go(Tile.Cans, 0xffffff);
            for (int i = 0; i < 16; i++)
            {
                int x = i % 4 * 32, y = i / 4 * 32;
                uint main = Any(), other = Any();
                Fill(x, y, 32, 32, main); Fill(x, y, 32, 4, 0xb8bec6); Fill(x, y + 28, 32, 4, 0xb8bec6); Fill(x, y + 12, 32, 8, other == main ? 0xffffffu : other); Fill(x + 5, y + 5, 3, 22, 0xffffff);
            }
            // Behind the glass of a fridge: bottles on five boards.
            Go(Tile.Fridge, 0x2c333d);
            Fill(6, 5, 116, 118, 0xd6ecf5);
            for (int s = 0; s < 5; s++)
            {
                int y = 5 + s * 23;
                uint main = Any();
                for (int n = 0; n < 11; n++)
                {
                    if (n % 4 == 0) main = Any();
                    Fill(9 + n * 10, y + 7, 7, 13, main); Fill(11 + n * 10, y + 2, 3, 5, main); Fill(11 + n * 10, y + 1, 3, 2, 0xffffff); Fill(9 + n * 10, y + 11, 7, 4, 0xffffff);
                }
                Fill(6, y + 20, 116, 3, 0x9fb4be);
            }
            for (int j = 0; j < 118; j += 1) { Fill(30 + j / 4, 5 + j, 5, 1, 0xf2fbff); }
            Fill(114, 44, 5, 40, 0xc9ced4); Fill(0, 0, 128, 5, 0xc0392f);
            Go(Tile.CounterFront, 0xe0413a, 0.03f);
            Fill(0, 0, 128, 12, 0xf7f3ea); Fill(0, 58, 128, 10, 0xf0a63a); Fill(0, 116, 128, 12, 0x4a4e58); Fill(0, 0, 2, 128, 0xb8322c);
            Go(Tile.CounterTop, 0xd9d2c4, 0.09f);
            // Glass doors, with the day behind them.
            Go(Tile.Door, 0x4a525e);
            uint sky = 0xa9dcf7u, land = 0x8d939cu;
            for (int side = 0; side < 2; side++)
            {
                int x = 6 + side * 60;
                Fill(x, 6, 56, 116, sky); Fill(x, 70, 56, 52, land); Fill(x, 66, 56, 6, 0x6fae5cu);
                Fill(x + (side == 0 ? 47 : 4), 56, 5, 30, 0xe6e9ed);
                for (int j = 0; j < 60; j++) Fill(x + 8 + j / 3, 8 + j, 4, 1, 0xd9f2ffu);
            }
            Fill(34, 14, 60, 15, 0x2e9e52); Print("EXIT", 41, 17, 2, 0xffffff);
            Go(Tile.Window, 0x4a525e);
            Fill(5, 5, 118, 118, sky); Fill(5, 78, 118, 45, land); Fill(5, 70, 118, 9, 0x6fae5cu);
            Fill(20, 86, 40, 3, 0xe8c840); Fill(74, 86, 40, 3, 0xe8c840);
            Disc(34, 28, 9f, 0xffffff); Disc(46, 31, 11f, 0xffffff); Disc(59, 29, 8f, 0xffffff);
            Fill(62, 5, 4, 118, 0x4a525e);
            Fill(74, 92, 34, 22, 0xe0413a); Print("OPEN", 79, 100, 1, 0xffffff);
            Go(Tile.PosterFood, 0xf7d23e);
            Fill(4, 4, 120, 120, 0xe8433a); Fill(8, 8, 112, 112, 0xffe9a8);
            Fill(24, 62, 80, 24, 0xd98f3a); Fill(20, 56, 88, 10, 0xb84a2c); for (int i = 0; i < 9; i++) Fill(24 + i * 9, 57 + i % 2 * 3, 6, 3, 0xf7d23e);
            Print("HOT DOG", 23, 20, 2, 0xc0392f); Print("2 FOR 1", 23, 98, 2, 0x2f7fd6);
            Go(Tile.PosterCoffee, 0x4b2f20);
            Fill(4, 4, 120, 120, 0x6b4430); Fill(42, 50, 40, 42, 0xffffff); Fill(82, 58, 10, 5, 0xffffff); Fill(88, 58, 5, 22, 0xffffff); Fill(82, 76, 10, 5, 0xffffff); Fill(46, 54, 32, 6, 0x3a2216);
            for (int i = 0; i < 3; i++) for (int j = 0; j < 14; j++) Fill(50 + i * 11 + (j / 4) % 2 * 2, 32 + j, 2, 1, 0xe8dccf);
            Print("COFFEE", 28, 12, 2, 0xffe45c); Print("FRESH ON MONDAY", 19, 104, 1, 0xffffff);
            Go(Tile.Magazines, 0x6f7782);
            for (int r = 0; r < 3; r++)
                for (int c = 0; c < 4; c++)
                {
                    int x = 4 + c * 31, y = 5 + r * 41;
                    uint main = Any();
                    Fill(x, y, 27, 34, main); Fill(x + 2, y + 2, 23, 7, 0xffffff); for (int n = 0; n < 4; n++) Fill(x + 4 + n * 5, y + 4, 4, 3, main == 0xffffff ? 0xe8433au : main);
                    Disc(x + 13, y + 18, 6f, 0xe9b88f); Fill(x + 6, y + 24, 15, 10, Any()); Fill(x, y + 34, 27, 3, 0x484e57);
                }
            Go(Tile.Coffee, 0xb8bec6, 0.04f);
            Fill(6, 6, 116, 20, 0x2b2f36); Print("COFFEE", 28, 11, 2, 0xffb04a);
            for (int i = 0; i < 3; i++) { Fill(12 + i * 36, 36, 30, 26, 0x2b2f36); Disc(27 + i * 36, 49, 6f, i == 0 ? 0xe8433au : i == 1 ? 0x3fae5au : 0xf5a623u); Fill(22 + i * 36, 62, 10, 12, 0x565c66); Fill(20 + i * 36, 86, 14, 20, 0xffffff); }
            Fill(4, 108, 120, 14, 0x2b2f36);
            Go(Tile.Till, 0x2b2f36);
            Fill(10, 8, 108, 60, 0x9fe3c0); Print("TOTAL", 18, 18, 2, 0x17402c); Print("0", 92, 40, 3, 0x17402c);
            for (int i = 0; i < 6; i++) for (int k = 0; k < 3; k++) Fill(12 + i * 18, 78 + k * 15, 13, 10, i == 5 ? 0x3fae5au : 0xe6e9edu);
            Go(Tile.Slush, 0xe6e9ed);
            Fill(6, 8, 54, 62, 0x59b8f2, 0.12f); Fill(68, 8, 54, 62, 0xf0506a, 0.12f); Disc(33, 40, 16f, 0x8fd2fa); Disc(95, 40, 16f, 0xf98b9d);
            Fill(26, 72, 14, 16, 0x2b2f36); Fill(88, 72, 14, 16, 0x2b2f36); Fill(4, 112, 120, 12, 0x565c66); Print("BRAIN FREEZE", 28, 98, 1, 0x2f7fd6);
            Go(Tile.Steel, 0xaab2bb, 0.05f); Fill(0, 0, 128, 2, 0x8b939d); Fill(0, 126, 128, 2, 0x8b939d);
            Go(Tile.Dark, 0x2b2f36, 0.08f);
            void Wood(Tile tile, uint main, uint line, bool across, int count)
            {
                Go(tile, main);
                int size = Cell / count;
                for (int n = 0; n < count; n++)
                {
                    float shade = 0.9f + (float)dice.NextDouble() * 0.2f;
                    Color32 c = Hex(main);
                    uint tone = (uint)Mathf.Clamp(c.r * shade, 0f, 255f) << 16 | (uint)Mathf.Clamp(c.g * shade, 0f, 255f) << 8 | (uint)Mathf.Clamp(c.b * shade, 0f, 255f);
                    if (across) { Fill(0, n * size, 128, size, tone, 0.07f); Fill(0, n * size, 128, 2, line); } else { Fill(n * size, 0, size, 128, tone, 0.07f); Fill(n * size, 0, 2, 128, line); }
                    for (int g = 0; g < 7; g++) { int at = n * size + 3 + dice.Next(size - 4), from = dice.Next(90), len = 14 + dice.Next(40); if (across) Fill(from, at, len, 1, line); else Fill(at, from, 1, len, line); }
                }
            }
            Wood(Tile.Planks, 0x9a6b42, 0x6b4527, false, 6);
            Wood(Tile.WoodFloor, 0x7d5636, 0x4f3420, true, 5);
            Wood(Tile.Boards, 0x5f4129, 0x3d2817, true, 4);
            Go(Tile.Pegs, 0xc9a273, 0.04f);
            for (int i = 0; i < 10; i++) for (int k = 0; k < 10; k++) Fill(6 + i * 13, 6 + k * 13, 3, 3, 0x7d5c38);
            Fill(0, 0, 128, 3, 0x6b4527); Fill(0, 125, 128, 3, 0x6b4527);
            Go(Tile.AmmoBoxes, 0xffffff);
            uint[] ammo = { 0x3d5b3a, 0xb8322c, 0xd9a441, 0x2f4a6e };
            for (int i = 0; i < 16; i++)
            {
                int x = i % 4 * 32, y = i / 4 * 32;
                Fill(x, y, 32, 32, ammo[(i + i / 4) % 4]); Fill(x, y + 3, 32, 2, 0xf4ecd8); Fill(x + 3, y + 8, 26, 9, 0xf4ecd8);
                Print(i % 3 == 0 ? "9MM" : i % 3 == 1 ? "357" : "12G", x + 7, y + 10, 1, 0x2b2f36);
                for (int n = 0; n < 5; n++) { Fill(x + 5 + n * 5, y + 21, 3, 8, 0xe0b45c); Fill(x + 5 + n * 5, y + 20, 3, 3, 0xb5703a); }
            }
            Go(Tile.TargetPoster, 0xf4ecd8);
            for (int i = 0; i < 5; i++) Disc(64, 64, 56f - i * 11f, i % 2 == 0 ? 0x2b2f36u : 0xf4ecd8u);
            Disc(64, 64, 6f, 0xe8433a); for (int i = 0; i < 6; i++) Disc(40 + dice.Next(48), 40 + dice.Next(48), 2.4f, 0xffffff);
            Go(Tile.GlassCase, 0x7f2630, 0.05f); Fill(0, 0, 128, 6, 0xd9b45c); Fill(0, 122, 128, 6, 0xd9b45c); for (int j = 0; j < 110; j++) Fill(20 + j / 3, 8 + j, 7, 1, 0xa8505a);
            Go(Tile.Carton, 0xc79a63, 0.05f); Fill(56, 0, 16, 128, 0xdcb985); Fill(12, 84, 32, 28, 0xa87c48); Print("UP", 17, 92, 2, 0x5c3f22);
            Go(Tile.Ice, 0xe9f6fc); Fill(8, 18, 112, 60, 0x59b8f2); Print("ICE", 28, 32, 4, 0xffffff); Fill(8, 92, 112, 6, 0x9fb4be);
            Go(Tile.Freezer, 0xe9f6fc, 0.03f);
            Go(Tile.PosterCar, 0x2f7fd6);
            Fill(5, 5, 118, 118, 0x59b8f2); Fill(5, 84, 118, 39, 0x565c66); Fill(24, 62, 82, 18, 0xe8433a); Fill(42, 48, 42, 16, 0xe8433a); Fill(46, 51, 16, 11, 0xd9f2ff); Fill(65, 51, 15, 11, 0xd9f2ff); Disc(42, 82, 9f, 0x23262b); Disc(88, 82, 9f, 0x23262b); Disc(42, 82, 4f, 0xb8bec6); Disc(88, 82, 4f, 0xb8bec6);
            Print("BEAMER CITY", 31, 16, 1, 0xffffff); Print("DRIVE NICELY", 28, 102, 1, 0xffe45c);
            Go(Tile.Mat, 0x3a3f49, 0.14f); Fill(4, 4, 120, 4, 0x6a7280); Fill(4, 120, 120, 4, 0x6a7280); Print("HELLO", 35, 57, 2, 0xc9ced4);

            // Rico's place.
            Go(Tile.Concrete, 0x9a9b98, 0.07f); Fill(0, 0, 128, 1, 0x7e7f7c); Fill(0, 0, 1, 128, 0x7e7f7c);
            for (int i = 0; i < 5; i++) Disc(20 + dice.Next(90), 20 + dice.Next(90), 2f + dice.Next(8), 0x878783);
            Go(Tile.Sheeting, 0xa9b3bd);
            for (int i = 0; i < 16; i++) { Fill(i * 8, 0, 3, 128, 0xbec7cf); Fill(i * 8 + 5, 0, 2, 128, 0x8d97a2); }
            Fill(0, 100, 128, 28, 0x4d6b8c); Fill(0, 97, 128, 4, 0xf0a63a);
            Go(Tile.Hazard, 0xf7c72e);
            for (int j = 0; j < 128; j++) for (int n = -4; n < 5; n++) Fill(n * 32 + j, j, 16, 1, 0x2b2f36);
            Go(Tile.Tools, 0xc9a273, 0.04f);
            for (int i = 0; i < 10; i++) for (int k = 0; k < 10; k++) Fill(6 + i * 13, 6 + k * 13, 2, 2, 0x7d5c38);
            for (int i = 0; i < 6; i++) { int tall = 26 + i * 5; Fill(8 + i * 10, 14, 4, tall, 0xd7dce2); Disc(10 + i * 10, 14, 5f, 0xd7dce2); Disc(10 + i * 10, 12, 2f, 0xc9a273); Disc(10 + i * 10, 14 + tall, 4f, 0xd7dce2); }
            for (int i = 0; i < 4; i++) { Fill(74 + i * 13, 12, 6, 16, i % 2 == 0 ? 0xe8433au : 0xf5a623u); Fill(76 + i * 13, 28, 2, 24, 0xd7dce2); }
            Fill(12, 84, 5, 32, 0x8a5a34); Fill(6, 78, 18, 9, 0x565c66); Fill(34, 80, 44, 13, 0xb8bec6); Fill(34, 78, 12, 24, 0xe8433a); Disc(100, 92, 17f, 0x2b2f36); Disc(100, 92, 10f, 0xc9a273);
            Go(Tile.RicoSign, 0x2b2f36);
            Fill(4, 4, 120, 120, 0xf08a24); Fill(8, 8, 112, 112, 0x23262b); Print("RICO", 17, 20, 4, 0xffe45c); Print("NO QUESTIONS ASKED", 10, 60, 1, 0xffffff); Print("CASH ONLY", 38, 78, 1, 0xf08a24); Fill(20, 94, 88, 4, 0xe8433a);
            Go(Tile.Bench, 0x4d6b8c, 0.03f);
            Fill(0, 0, 128, 10, 0x8a5a34); for (int i = 0; i < 2; i++) for (int k = 0; k < 3; k++) { Fill(5 + i * 62, 16 + k * 36, 56, 31, 0x5f80a4); Fill(22 + i * 62, 24 + k * 36, 22, 4, 0xd7dce2); }

            // The police station.
            Go(Tile.PoliceWall, 0xe3e9ee, 0.03f); Fill(0, 74, 128, 44, 0x3f6ea8, 0.03f); Fill(0, 70, 128, 4, 0xf7d23e); Fill(0, 118, 128, 10, 0x2b3a52);
            Go(Tile.PoliceDesk, 0x2f5f9e, 0.03f); Fill(0, 0, 128, 10, 0xe6e9ed); Fill(0, 116, 128, 12, 0x23314a); Fill(0, 0, 2, 128, 0x244c80); Fill(10, 22, 108, 3, 0xf7d23e); Fill(10, 100, 108, 3, 0xf7d23e);
            Star(64, 62, 26f, 0xf7d23e);
            Go(Tile.PoliceSign, 0x23314a); Disc(64, 64, 62f, 0xf7d23e); Disc(64, 64, 57f, 0x2f5f9e); Star(64, 66, 34f, 0xf7d23e); Print("BEAMER", 47, 18, 1, 0xffffff); Print("POLICE", 47, 106, 1, 0xffffff);
            Go(Tile.Wanted, 0xb98a5a, 0.08f); Fill(0, 0, 128, 4, 0x6b4527); Fill(0, 124, 128, 4, 0x6b4527); Fill(0, 0, 4, 128, 0x6b4527); Fill(124, 0, 4, 128, 0x6b4527);
            uint[] skins = { 0xe9b88f, 0x9a6540, 0xf2cfae }, hairs = { 0x2b2f36, 0xb8322c, 0xe8c840 };
            for (int i = 0; i < 3; i++)
            {
                int x = 9 + i * 38, y = i == 1 ? 34 : 20;
                Fill(x, y, 34, 66, 0xf7efd8); Print("WANTED", x - 0, y + 5, 1, 0xb8322c);
                Fill(x + 5, y + 15, 24, 30, 0xb8c4cc); Fill(x + 10, y + 21, 14, 16, skins[i]); Fill(x + 10, y + 18, 14, 5, hairs[i]); Fill(x + 13, y + 27, 2, 2, 0x2b2f36); Fill(x + 19, y + 27, 2, 2, 0x2b2f36); Fill(x + 14, y + 33, 6, 1, 0x7a3a2c); Fill(x + 7, y + 37, 20, 8, Any());
                Print(i == 0 ? "500" : i == 1 ? "900" : "50", x + (i == 2 ? 11 : 8), y + 52, 1, 0x2b2f36); Disc(x + 17, y + 1, 2f, 0xe8433a);
            }
            Go(Tile.Screen, 0x23262b); Fill(6, 6, 116, 104, 0x1d4f7a); Fill(12, 12, 50, 8, 0xf7d23e); for (int i = 0; i < 7; i++) Fill(12, 28 + i * 11, 30 + dice.Next(34), 5, 0x9fd8f5); Fill(80, 28, 34, 42, 0xb8c4cc); Disc(97, 44, 9f, 0xe9b88f); Fill(86, 56, 22, 14, 0xf08a24);
            Go(Tile.Cabinet, 0x7d8a99, 0.04f); for (int i = 0; i < 4; i++) { Fill(4, 4 + i * 31, 120, 28, 0x95a2b0); Fill(48, 12 + i * 31, 32, 5, 0x3a414c); Fill(52, 20 + i * 31, 24, 7, 0xffffff); }
            Go(Tile.Donuts, 0xf26fa5); Fill(4, 4, 120, 120, 0xffffff);
            for (int i = 0; i < 12; i++) { int x = 21 + i % 4 * 29, y = 24 + i / 4 * 39; Disc(x, y, 13f, 0xd98f3a); Disc(x, y, 11f, i % 3 == 0 ? 0xf26fa5u : i % 3 == 1 ? 0x6b4430u : 0xffe9a8u); Disc(x, y, 4f, 0xffffff); for (int n = 0; n < 5; n++) Fill(x + (int)(Mathf.Cos(n * 1.257f) * 7.5f), y + (int)(Mathf.Sin(n * 1.257f) * 7.5f), 2, 2, Any()); }
            Go(Tile.CellWall, 0x9ba3a8, 0.05f);
            for (int i = 0; i < 8; i++) { Fill(0, i * 16, 128, 1, 0x7f878c); for (int k = 0; k < 4; k++) Fill(k * 32 + i % 2 * 16, i * 16, 1, 16, 0x7f878c); }
            for (int i = 0; i < 9; i++) if (i % 5 != 4) Fill(24 + i * 5, 52, 1, 12, 0x565c66); for (int j = 0; j < 22; j++) Fill(23 + j, 63 - j / 2, 1, 1, 0x565c66);
            Go(Tile.Barred, 0xe6e9ed); Fill(6, 6, 116, 116, sky); Fill(6, 78, 116, 44, land); Fill(6, 70, 116, 9, 0x6fae5cu); Disc(40, 28, 9f, 0xffffff); Disc(52, 31, 11f, 0xffffff); for (int i = 0; i < 7; i++) Fill(16 + i * 15, 6, 4, 116, 0x3a414c);
            Go(Tile.Map, 0x6b4527); Fill(4, 4, 120, 120, 0x8fcf86); Fill(4, 88, 44, 36, 0x59b8f2);
            for (int i = 0; i < 6; i++) { Fill(12 + i * 21, 4, 4, 120, 0xffffff); Fill(4, 12 + i * 21, 120, 4, 0xffffff); }
            foreach ((int x, int y) in new[] { (35, 35), (77, 56), (98, 98), (56, 77) }) { Disc(x, y, 5f, 0xe8433a); Disc(x, y, 2f, 0xffffff); }

            // Tony's pizza.
            void Pizza(float x, float y, float r)
            {
                Disc(x, y, r, 0xd9963f); Disc(x, y, r * 0.86f, 0xe8432f); Disc(x, y, r * 0.8f, 0xf9cf4a);
                for (int i = 0; i < 6; i++) Disc(x + Mathf.Cos(i * 1.047f + 0.3f) * r * 0.5f, y + Mathf.Sin(i * 1.047f + 0.3f) * r * 0.5f, r * 0.15f, 0xc4392b);
                Disc(x, y, r * 0.13f, 0xc4392b);
                for (int i = 0; i < 6; i++) Fill((int)(x + Mathf.Cos(i * 1.047f + 0.85f) * r * 0.36f), (int)(y + Mathf.Sin(i * 1.047f + 0.85f) * r * 0.36f), Mathf.Max(2, (int)(r * 0.1f)), 2, 0x3f8f3a);
            }
            void Bricks(int from, int to)
            {
                for (int k = 0; k * 11 < to - from; k++) for (int i = -1; i < 5; i++) Fill(Mathf.Max(0, i * 28 + k % 2 * 14 + 1), from + k * 11 + 1, 26 + Mathf.Min(0, i * 28 + k % 2 * 14 + 1), 9, (i * 3 + k * 5) % 4 == 0 ? 0xa84a34u : (i + k) % 3 == 0 ? 0xc56245u : 0xb85540u, 0.08f);
            }
            Go(Tile.Brick, 0xd8c4ae); Bricks(0, 128);
            Go(Tile.Oven, 0xd8c4ae); Bricks(0, 128);
            Disc(64, 62, 46f, 0x7d3324); Fill(18, 62, 92, 34, 0x7d3324); Disc(64, 62, 39f, 0x2b1a14); Fill(25, 62, 78, 34, 0x2b1a14);
            for (int i = 0; i < 9; i++) { int tall = 14 + i * 13 % 17; for (int j = 0; j < tall; j++) { int w = Mathf.Max(1, (tall - j) / 2); Fill(33 + i * 7 - w / 2, 90 - j, w, 1, j < tall / 3 ? 0xffe45cu : j < tall * 2 / 3 ? 0xf5a623u : 0xe8433au); } }
            Fill(25, 90, 78, 6, 0x6b4527); Fill(14, 96, 100, 7, 0xb8bec6);
            Go(Tile.PizzaMenu, 0x6b4527); Fill(5, 5, 118, 118, 0x23262b); Print("TONYS", 34, 12, 2, 0xf7d23e); Fill(14, 28, 100, 2, 0xe8433a);
            string[] food = { "SLICE", "CHEESE", "SALAMI", "DEVIL", "EXTRA HOT" };
            for (int i = 0; i < 5; i++) { Print(food[i], 14, 36 + i * 13, 1, 0xffffff); Fill(74, 40 + i * 13, 14, 1, 0x8d939c); Print(i == 0 ? "90" : (200 + i * 20).ToString(), 94, 36 + i * 13, 1, 0xf7d23e); }
            Pizza(64, 112, 9f); Pizza(34, 112, 9f); Pizza(94, 112, 9f);
            Go(Tile.PizzaCase, 0xaab2bb); Fill(3, 8, 122, 112, 0xfff1c9); Fill(3, 62, 122, 5, 0xb8bec6);
            for (int i = 0; i < 3; i++) { Pizza(23 + i * 41, 38, 18f); Pizza(23 + i * 41, 93, 18f); }
            for (int j = 0; j < 108; j++) Fill(86 + j / 4, 10 + j, 5, 1, 0xffffff);
            Go(Tile.PizzaWall, 0xf8edd6, 0.03f); Fill(0, 78, 128, 40, 0x2f8f4e, 0.03f); Fill(0, 72, 128, 6, 0xe0413a); Fill(0, 118, 128, 10, 0x4a2f22); for (int i = 0; i < 8; i++) Fill(i * 16, 78, 1, 40, 0x277a42);
            Go(Tile.PizzaFloor, 0xb9b0a0); for (int i = 0; i < 4; i++) for (int k = 0; k < 4; k++) Fill(i * 32 + 1, k * 32 + 1, 30, 30, (i + k) % 2 == 0 ? 0xf2e8d4u : 0xc9473au, 0.05f);
            Go(Tile.Table, 0xffffff); for (int i = 0; i < 8; i++) for (int k = 0; k < 8; k++) if ((i + k) % 2 == 0) Fill(i * 16, k * 16, 16, 16, 0xe0413a);
            Disc(64, 64, 40f, 0xd7dce2); Disc(64, 64, 37f, 0xffffff); Pizza(64, 64, 33f);
            Go(Tile.PizzaBox, 0xffffff); Fill(3, 3, 122, 122, 0xe0413a); Fill(8, 8, 112, 112, 0xfff6e2); Pizza(64, 70, 34f); Print("TONYS PIZZA", 31, 14, 1, 0xe0413a); Print("HOT HOT HOT", 31, 110, 1, 0x2f8f4e);
            // The signs of the sheriff, the rangers and the snow patrol.
            Go(Tile.SheriffSign, 0x6b4527, 0.05f); Disc(64, 64, 60f, 0x3d2817); Star(64, 66, 54f, 0xf7d23e); Disc(64, 66, 17f, 0xc9962e); Print("SHERIFF", 44, 63, 1, 0x3d2817);
            Go(Tile.RangerSign, 0x5f4129, 0.05f); Disc(64, 64, 60f, 0xf7d23e); Disc(64, 64, 55f, 0x2f6b45);
            for (int n = 0; n < 3; n++) for (int j = 0; j < 40; j++) { int w = 3 + j % 14 + j / 3; Fill(38 + n * 26 - w / 2, 34 + (n == 1 ? 0 : 10) + j, w, 1, n == 1 ? 0xffffffu : 0x9fd0a0u); }
            Print("RANGERS", 44, 100, 1, 0xf7d23e);
            Go(Tile.PatrolSign, 0x5f4129, 0.05f); Disc(64, 64, 60f, 0xffffff); Disc(64, 64, 55f, 0x2f7fd6);
            for (int j = 0; j < 46; j++) { Fill(64 - j, 40 + j, j * 2, 1, 0xdff1fb); if (j < 16) Fill(64 - j, 40 + j, j * 2, 1, 0xffffff); }
            Star(64, 26, 11f, 0xf7d23e); Print("SNOW PATROL", 31, 92, 1, 0xffffff);

            picture = new Texture2D(Cell * Across, Cell * Across, TextureFormat.RGBA32, true) { name = "Shop Inside", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, anisoLevel = 4 };
            picture.SetPixels32(pixels);
            picture.Apply(true, true);
            pixels = null;
            // It shines a little by itself, so the lamps are on in here whatever the time of day.
            Look = new Material(CityKit.Palette) { name = "Shop Inside" };
            Look.SetTexture("_BaseMap", picture);
            Look.EnableKeyword("_EMISSION");
            Look.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            Look.SetTexture("_EmissionMap", picture);
            Look.SetColor("_BaseColor", new Color(0.4f, 0.4f, 0.4f));
            Look.SetColor("_EmissionColor", new Color(0.56f, 0.55f, 0.52f));
            Look.SetFloat("_Smoothness", 0f);
            View = new Material(Look) { name = "Shop Windows" };
        }
    }
}
