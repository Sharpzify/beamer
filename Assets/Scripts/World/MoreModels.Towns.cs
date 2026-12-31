using System.Collections.Generic;
using UnityEngine;

namespace Beamer.World
{
    /// <summary>What only one of the far cities has: its sheriff, rangers or snow patrol, and three places that belong to its landscape. All fronts look along +z.</summary>
    public static partial class MoreModels
    {
        private static readonly Dictionary<string, Bounds> solids = new Dictionary<string, Bounds>();

        /// <summary>The solid part of one of these buildings, without its porch and signs. Null for every other model.</summary>
        public static Bounds? Hull(string model) => solids.TryGetValue(model, out Bounds hull) ? hull : (Bounds?)null;

        /// <summary>The law first, then the places that belong to the landscape.</summary>
        public static string[] TownModels(Biome biome) =>
            biome == Biome.Desert ? new[] { "W_Sheriff", "W_Motel", "W_Mission", "W_Tacos" }
            : biome == Biome.Forest ? new[] { "W_Ranger", "W_Lodge", "W_Sawmill", "W_Bait" }
            : new[] { "W_Patrol", "W_Ski", "W_Cocoa", "W_Igloo" };

        private static void RegisterTowns()
        {
            solids.Clear();
            void Add(string name, Mesh mesh, float wide, float tall, float back, float front)
            {
                Bounds hull = new Bounds();
                hull.SetMinMax(new Vector3(-wide * 0.5f, -1.5f, back), new Vector3(wide * 0.5f, tall, front));
                solids[name] = hull;
                CityKit.Add(name, mesh);
            }
            CityKit.Add("W_Sheriff", Sheriff());
            CityKit.Add("W_Ranger", Ranger());
            CityKit.Add("W_Patrol", Patrol());
            Add("W_Motel", Motel(), 13f, 6.4f, -5.5f, 3f);
            Add("W_Mission", Mission(), 9f, 7f, -6f, 5f);
            Add("W_Tacos", Tacos(), 9f, 3.6f, -4f, 3.4f);
            Add("W_Lodge", Lodge(), 11f, 6f, -5.5f, 4.5f);
            Add("W_Sawmill", Sawmill(), 12f, 5f, -5f, 3f);
            Add("W_Bait", Bait(), 9f, 4f, -4.5f, 3.6f);
            Add("W_Ski", Ski(), 11f, 6f, -5f, 4f);
            Add("W_Cocoa", Cocoa(), 9f, 3.8f, -4.5f, 3.6f);
            Add("W_Igloo", Igloo(), 9f, 4.4f, -5f, 3f);
        }

        // ---- more pieces ----

        /// <summary>A four-sided face that is seen from outside, whichever way round its corners go.</summary>
        private static void Face(ChunkBuilder b, Vector3 p, Vector3 q, Vector3 r, Vector3 s, Vector3 out_, Swatch color)
        {
            if (Vector3.Dot(Vector3.Cross(q - p, r - p), out_) >= 0f) b.Quad(p, q, r, s, color); else b.Quad(s, r, q, p, color);
        }

        /// <summary>
        /// A roof with two slopes on a box of this size. The ridge runs to the front, or to the sides when turned; the walls below it are closed.
        /// </summary>
        private static void Gable(ChunkBuilder b, float y, float wide, float deep, float middle, float rise, bool turned, Swatch roof, Swatch wall, float over = 0.5f, Swatch? edge = null)
        {
            float half = (turned ? deep : wide) * 0.5f, length = (turned ? wide : deep) + over * 2f, slope = Mathf.Sqrt(half * half + rise * rise), angle = Mathf.Atan2(rise, half) * Mathf.Rad2Deg;
            Vector3 At(float across, float up, float along) => turned ? new Vector3(along, y + up, middle + across) : new Vector3(across, y + up, middle + along);
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 down = At(side * half, 0f, 0f) - At(0f, rise, 0f), centre = At(0f, rise, 0f) + down * (0.5f * (slope + over) / slope) + Vector3.up * 0.06f;
                Vector3 turn = turned ? new Vector3(side * angle, 0f, 0f) : new Vector3(0f, 0f, -side * angle);
                Tilted(b, centre, turned ? new Vector3(length, 0.24f, slope + over) : new Vector3(slope + over, 0.24f, length), turn, roof);
                for (int end = -1; end <= 1; end += 2)
                {
                    Vector3 out_ = turned ? new Vector3(end, 0f, 0f) : new Vector3(0f, 0f, end);
                    float at = end * ((turned ? wide : deep) * 0.5f);
                    if (side > 0) Cap(b, At(0f, rise, at), At(-half, 0f, at), At(half, 0f, at), out_, wall);
                    // The board along the end of the roof.
                    if (edge.HasValue) Tilted(b, centre + out_ * (length * 0.5f - 0.02f) + Vector3.down * 0.05f, turned ? new Vector3(0.14f, 0.32f, slope + over) : new Vector3(slope + over, 0.32f, 0.14f), turn, edge.Value);
                }
            }
        }

        /// <summary>Walls of round logs with their ends showing at the corners.</summary>
        private static void Logs(ChunkBuilder b, float wide, float tall, float back, float front, Swatch log, Swatch gap)
        {
            float deep = front - back, middle = (front + back) * 0.5f;
            Box(b, 0f, 0f, middle, wide - 0.16f, tall, deep - 0.16f, gap);
            int rows = Mathf.RoundToInt(tall / 0.46f);
            float high = tall / rows;
            for (int i = 0; i < rows; i++)
            {
                Box(b, 0f, i * high + 0.03f, middle, wide, high - 0.07f, deep, log, 0.985f);
                float reach = i % 2 == 0 ? 0.35f : 0f, other = 0.35f - reach;
                for (int x = -1; x <= 1; x += 2)
                    for (int z = -1; z <= 1; z += 2)
                    {
                        if (reach > 0f) Box(b, x * (wide * 0.5f + 0.16f), i * high + 0.05f, middle + z * (deep * 0.5f - 0.2f), 0.34f, high - 0.11f, 0.34f, Swatch.Packed);
                        if (other > 0f) Box(b, x * (wide * 0.5f - 0.2f), i * high + 0.05f, middle + z * (deep * 0.5f + 0.16f), 0.34f, high - 0.11f, 0.34f, Swatch.Packed);
                    }
            }
        }

        /// <summary>The part that reaches into the ground, where that is not level.</summary>
        private static void Footing(ChunkBuilder b, float wide, float back, float front, Swatch color) => Box(b, 0f, -1.5f, (front + back) * 0.5f, wide, 1.62f, front - back, color);

        private static void GoldStar(ChunkBuilder b, Vector3 o, float size)
        {
            for (int i = 0; i < 5; i++)
            {
                float a = i * Mathf.PI * 0.4f + Mathf.PI * 0.5f, c = a + Mathf.PI * 0.2f, e = a - Mathf.PI * 0.2f;
                Vector3 P(float t, float r) => o + new Vector3(Mathf.Cos(t) * r * size, Mathf.Sin(t) * r * size, -0.12f);
                Cap(b, o, P(a, 1f), P(c, 0.42f), Vector3.forward, Swatch.Gold);
                Cap(b, o, P(e, 0.42f), P(a, 1f), Vector3.forward, Swatch.Gold);
            }
        }

        /// <summary>A plain door with a frame, a window and a knob, for the houses that stay shut.</summary>
        private static void ShutDoor(ChunkBuilder b, float x, float y, float z, Swatch door, Swatch frame, float wide = 1.2f, float tall = 2.3f)
        {
            Box(b, x, y, z, wide + 0.26f, tall + 0.13f, 0.12f, frame);
            Box(b, x, y, z + 0.04f, wide, tall, 0.12f, door);
            Box(b, x, y + tall * 0.55f, z + 0.07f, wide * 0.6f, tall * 0.3f, 0.12f, Swatch.GlassDark);
            Box(b, x - wide * 0.36f, y + tall * 0.42f, z + 0.12f, 0.09f, 0.09f, 0.09f, Swatch.Gold);
        }

        /// <summary>The open door of an office of the law: posts and a beam around it, right where the way in is cut free.</summary>
        private static void OpenDoor(ChunkBuilder b, ShopPlan plan, Swatch frame)
        {
            for (int side = -1; side <= 1; side += 2) Box(b, side * (plan.DoorWide * 0.5f + 0.1f), 0f, plan.Front + 0.05f, 0.2f, plan.DoorTall + 0.2f, 0.24f, frame);
            Box(b, 0f, plan.DoorTall + 0.06f, plan.Front + 0.05f, plan.DoorWide + 0.4f, 0.2f, 0.24f, frame);
        }

        private static void Bars(ChunkBuilder b, float x, float y, float z, float wide, float tall, int count)
        {
            for (int i = 0; i < count; i++) Box(b, x + wide * ((i + 0.5f) / count - 0.5f), y, z, 0.06f, tall, 0.06f, Swatch.Black);
        }

        private static void Flag(ChunkBuilder b, float x, float z, float high, Swatch one, Swatch two)
        {
            Pipe(b, new Vector3(x, -1f, z), new Vector3(x, high, z), 0.07f, 0.045f, Swatch.Metal, 6);
            for (int i = 0; i < 3; i++) Box(b, x - 0.95f, high - 1.4f + i * 0.42f, z, 1.8f, 0.42f, 0.05f, i == 1 ? two : one);
        }

        // ---- the law ----

        private static Mesh Sheriff()
        {
            ChunkBuilder b = new ChunkBuilder();
            ShopPlan plan = ShopPlan.Of("W_Sheriff");
            Footing(b, 13.7f, -6.05f, 6.05f, Swatch.SandDark);
            Box(b, 0f, 0f, 0f, 13.6f, 4.3f, 12f, Swatch.Wood);
            for (int i = 0; i < 20; i++) Box(b, -6.46f + i * 0.68f, 0.12f, 0f, 0.07f, 4.18f, 12.06f, Swatch.Bark);
            for (int i = 0; i < 17; i++) Box(b, 0f, 0.12f, -5.6f + i * 0.7f, 13.66f, 4.18f, 0.07f, Swatch.Bark);
            Tilted(b, new Vector3(0f, 4.6f, -0.5f), new Vector3(14f, 0.16f, 12.2f), new Vector3(-3f, 0f, 0f), Swatch.Metal);
            // The false front with its steps, the sign and the star.
            Box(b, 0f, 4.1f, 5.95f, 13.8f, 1.5f, 0.3f, Swatch.Packed);
            Box(b, 0f, 5.6f, 5.95f, 14.1f, 0.2f, 0.5f, Swatch.Bark);
            Box(b, 0f, 5.6f, 5.95f, 8.6f, 1.9f, 0.3f, Swatch.Packed);
            Box(b, 0f, 7.4f, 5.95f, 9f, 0.22f, 0.5f, Swatch.Bark);
            Box(b, 0f, 7.6f, 5.95f, 3.4f, 1.1f, 0.3f, Swatch.Packed);
            Box(b, 0f, 8.65f, 5.95f, 3.8f, 0.2f, 0.5f, Swatch.Bark);
            Box(b, 0f, 4.35f, 6.1f, 8.2f, 1.5f, 0.2f, Swatch.Gold);
            Box(b, 0f, 4.45f, 6.14f, 8f, 1.3f, 0.2f, Swatch.Bark);
            Write(b, "SHERIFF", 0f, 5.1f, 6.255f, 0.86f, Swatch.Gold);
            GoldStar(b, new Vector3(0f, 7.05f, 6.32f), 0.95f);
            // The porch.
            Box(b, 0f, 0f, 7.1f, 13.2f, 0.035f, 2.2f, Swatch.Packed);
            for (int i = 0; i < 22; i++) Box(b, -6.3f + i * 0.6f, 0f, 7.1f, 0.04f, 0.042f, 2.2f, Swatch.Bark);
            Tilted(b, new Vector3(0f, 3.55f, 7.15f), new Vector3(13.8f, 0.14f, 2.7f), new Vector3(11f, 0f, 0f), Swatch.RedRockDark);
            foreach (float x in new[] { -6.2f, -2.4f, 2.4f, 6.2f })
            {
                Box(b, x, -1f, 8f, 0.24f, 4.3f, 0.24f, Swatch.Bark);
                for (int side = -1; side <= 1; side += 2) Tilted(b, new Vector3(x + side * 0.32f, 2.95f, 8f), new Vector3(0.12f, 0.8f, 0.12f), new Vector3(0f, 0f, side * -45f), Swatch.Bark);
            }
            for (int side = -1; side <= 1; side += 2)
            {
                Box(b, side * 4.3f, 0.85f, 8f, 3.6f, 0.1f, 0.14f, Swatch.Bark);
                for (int i = 0; i < 6; i++) Box(b, side * 4.3f - 1.5f + i * 0.6f, 0.03f, 8f, 0.09f, 0.85f, 0.09f, Swatch.Bark);
                Window(b, side * 4f, 1.25f, 6.02f, 2.4f, 1.4f, Swatch.Bark, Swatch.GlassLit);
                Bars(b, side * 4f, 1.25f, 6.2f, 2.4f, 1.4f, 6);
                // Lanterns, and the faces everybody is looking for.
                Box(b, side * 1.5f, 2.2f, 6.2f, 0.24f, 0.36f, 0.24f, Swatch.GlassLit);
                Box(b, side * 1.5f, 2.56f, 6.2f, 0.32f, 0.08f, 0.32f, Swatch.Black);
                Box(b, side * 1.85f, 1.1f, 6.1f, 0.6f, 0.8f, 0.05f, Swatch.Sand);
                Box(b, side * 1.85f, 1.25f, 6.12f, 0.3f, 0.34f, 0.05f, Swatch.TrimDark);
                Box(b, side * 1.85f, 1.72f, 6.12f, 0.44f, 0.08f, 0.05f, Swatch.Red);
                // The cells are at the back: small windows, thick bars.
                for (int n = 0; n < 2; n++)
                {
                    float z = -3.6f + n * 3.4f;
                    Box(b, side * 6.85f, 1.9f, z, 0.12f, 1f, 1.3f, Swatch.TrimLight);
                    Box(b, side * 6.88f, 2f, z, 0.12f, 0.8f, 1.1f, Swatch.GlassDark);
                    for (int i = 0; i < 4; i++) Box(b, side * 6.96f, 2f, z - 0.42f + i * 0.28f, 0.06f, 0.8f, 0.06f, Swatch.Black);
                }
            }
            OpenDoor(b, plan, Swatch.Bark);
            // A bench, a barrel, a trough for horses that left long ago.
            Box(b, 4.4f, 0.4f, 6.55f, 2f, 0.1f, 0.5f, Swatch.Packed);
            for (int side = -1; side <= 1; side += 2) Box(b, 4.4f + side * 0.85f, 0.03f, 6.55f, 0.1f, 0.4f, 0.45f, Swatch.Bark);
            Pipe(b, new Vector3(-5.7f, 0.03f, 6.65f), new Vector3(-5.7f, 0.95f, 6.65f), 0.36f, 0.36f, Swatch.Wood, 9);
            Pipe(b, new Vector3(-5.7f, 0.4f, 6.65f), new Vector3(-5.7f, 0.5f, 6.65f), 0.38f, 0.38f, Swatch.Metal, 9);
            Pipe(b, new Vector3(4.6f, 4.4f, -3.4f), new Vector3(4.6f, 6f, -3.4f), 0.24f, 0.24f, Swatch.TrimDark);
            Pipe(b, new Vector3(4.6f, 6f, -3.4f), new Vector3(4.6f, 6.2f, -3.4f), 0.4f, 0.2f, Swatch.TrimDark);
            Flag(b, 6.4f, 8.6f, 8f, Swatch.Bark, Swatch.Gold);
            return b.Build("W_Sheriff");
        }

        private static Mesh Ranger()
        {
            ChunkBuilder b = new ChunkBuilder();
            ShopPlan plan = ShopPlan.Of("W_Ranger");
            Footing(b, 13.8f, -6.1f, 6.1f, Swatch.Rock);
            Logs(b, 13.6f, 4.1f, -6f, 6f, Swatch.Wood, Swatch.Bark);
            Gable(b, 4.1f, 13.6f, 12f, 0f, 3f, true, Swatch.Pine, Swatch.Wood, 0.6f, Swatch.Bark);
            // A smaller roof over the entrance, on two tree trunks.
            Gable(b, 3.35f, 5.6f, 3f, 7.2f, 1.7f, false, Swatch.Pine, Swatch.Packed, 0.35f, Swatch.Bark);
            for (int side = -1; side <= 1; side += 2)
            {
                Pipe(b, new Vector3(side * 2.4f, -1f, 8.3f), new Vector3(side * 2.4f, 3.4f, 8.3f), 0.2f, 0.17f, Swatch.Bark, 7);
                Box(b, side * 2.4f, 3.2f, 7.2f, 0.24f, 0.24f, 2.8f, Swatch.Bark);
                Window(b, side * 4.4f, 1.2f, 6.06f, 2.3f, 1.4f, Swatch.SignGreen, Swatch.GlassLit);
                Box(b, side * 4.4f, 1.2f, 6.2f, 0.08f, 1.4f, 0.08f, Swatch.SignGreen);
                Box(b, side * 4.4f, 1.86f, 6.2f, 2.3f, 0.08f, 0.08f, Swatch.SignGreen);
                // A flower box.
                Box(b, side * 4.4f, 0.75f, 6.3f, 2.4f, 0.28f, 0.4f, Swatch.Bark);
                for (int i = 0; i < 6; i++) Box(b, side * 4.4f - 1f + i * 0.4f, 1f, 6.3f, 0.26f, 0.2f, 0.26f, i % 3 == 0 ? Swatch.Red : i % 3 == 1 ? Swatch.Yellow : Swatch.Leaf);
                for (int n = 0; n < 2; n++) { Box(b, side * 6.86f, 1.2f, -3f + n * 4f, 0.12f, 1.4f, 1.7f, Swatch.SignGreen); Box(b, side * 6.89f, 1.32f, -3f + n * 4f, 0.12f, 1.16f, 1.46f, Swatch.Glass); }
            }
            Box(b, 0f, 3.3f, 8.55f, 5.4f, 0.26f, 0.26f, Swatch.Bark);
            GoldStar(b, new Vector3(0f, 4.15f, 8.86f), 0.5f);
            Box(b, 0f, 2.5f, 8.62f, 4.5f, 0.86f, 0.14f, Swatch.SignGreen);
            Write(b, "RANGERS", 0f, 2.93f, 8.7f, 0.5f, Swatch.Yellow);
            Box(b, 0f, 0f, 7.35f, 5.4f, 0.035f, 2.6f, Swatch.Packed);
            OpenDoor(b, plan, Swatch.SignGreen);
            // The chimney of river stones, and the mast of the radio.
            Box(b, -4.6f, -1f, -2f, 1.5f, 9.4f, 1.5f, Swatch.Rock, 0.86f);
            for (int i = 0; i < 6; i++) Box(b, -4.6f + (i % 2) * 0.3f - 0.15f, 5.5f + i * 0.45f, -2f, 1.5f - i * 0.03f, 0.18f, 1.5f - i * 0.03f, Swatch.RockDark);
            Pipe(b, new Vector3(5f, 5f, -2f), new Vector3(5f, 11.4f, -2f), 0.1f, 0.05f, Swatch.Metal, 6);
            for (int i = 0; i < 3; i++) Box(b, 5f, 8.6f + i * 0.9f, -2f, 1.5f - i * 0.35f, 0.07f, 0.07f, Swatch.Metal);
            Box(b, 5f, 11.4f, -2f, 0.18f, 0.18f, 0.18f, Swatch.Red);
            // Firewood along the wall, and the board that says how dry the woods are.
            for (int i = 0; i < 5; i++) for (int k = 0; k < 3 - i % 2; k++) Pipe(b, new Vector3(7.1f + k * 0.36f, 0.16f + i % 3 * 0.32f, -4.6f + i / 3 * 1.6f), new Vector3(7.1f + k * 0.36f, 0.16f + i % 3 * 0.32f, -3.2f + i / 3 * 1.6f), 0.16f, 0.16f, Swatch.Packed, 6);
            Box(b, -5.6f, -1f, 8.6f, 0.16f, 2.9f, 0.16f, Swatch.Bark);
            Box(b, -5.6f, 1.2f, 8.7f, 2.2f, 1.1f, 0.12f, Swatch.Bark);
            for (int i = 0; i < 4; i++) Box(b, -4.88f - i * 0.48f, 1.3f, 8.74f, 0.44f, 0.5f, 0.12f, i == 0 ? Swatch.Green : i == 1 ? Swatch.Yellow : i == 2 ? Swatch.Orange : Swatch.Red);
            Write(b, "FIRE RISK", -5.6f, 2.03f, 8.77f, 0.2f, Swatch.White);
            Tilted(b, new Vector3(-5.36f, 1.7f, 8.84f), new Vector3(0.07f, 0.5f, 0.05f), new Vector3(0f, 0f, 20f), Swatch.Black);
            Flag(b, 6f, 8.4f, 7.6f, Swatch.Green, Swatch.White);
            return b.Build("W_Ranger");
        }

        private static Mesh Patrol()
        {
            ChunkBuilder b = new ChunkBuilder();
            ShopPlan plan = ShopPlan.Of("W_Patrol");
            Footing(b, 13.9f, -6.15f, 6.15f, Swatch.RockDark);
            Box(b, 0f, 0f, 0f, 13.6f, 4.2f, 12f, Swatch.Red);
            Box(b, 0f, 0f, 0f, 13.76f, 1f, 12.16f, Swatch.Rock);
            for (int i = 0; i < 9; i++) Box(b, 0f, 1.25f + i * 0.33f, 0f, 13.64f, 0.05f, 12.04f, Swatch.RedRockDark);
            for (int x = -1; x <= 1; x += 2) for (int z = -1; z <= 1; z += 2) Box(b, x * 6.75f, 1f, z * 5.95f, 0.36f, 3.2f, 0.36f, Swatch.White);
            Gable(b, 4.2f, 13.6f, 12f, 0f, 4.4f, false, Swatch.Snow, Swatch.Red, 0.7f, Swatch.White);
            // Icicles along the eaves.
            for (int side = -1; side <= 1; side += 2)
                for (int i = 0; i < 13; i++) Pipe(b, new Vector3(side * 7.35f, 3.95f, -6f + i), new Vector3(side * 7.35f, 3.95f - 0.35f - i * 7 % 5 * 0.13f, -6f + i), 0.09f, 0.005f, Swatch.Ice, 5);
            // The sign in the gable, with its star, and a round window above.
            Box(b, 0f, 3.55f, 6.1f, 9.2f, 1.25f, 0.2f, Swatch.White);
            Box(b, 0f, 3.65f, 6.14f, 9f, 1.05f, 0.2f, Swatch.Blue);
            Write(b, "SNOW PATROL", 0f, 4.17f, 6.255f, 0.62f, Swatch.White);
            GoldStar(b, new Vector3(0f, 6.05f, 6.3f), 0.95f);
            for (int side = -1; side <= 1; side += 2)
            {
                Window(b, side * 4.1f, 1.3f, 6.02f, 2.4f, 1.4f, Swatch.White, Swatch.GlassLit);
                Box(b, side * 4.1f, 1.3f, 6.16f, 0.08f, 1.4f, 0.08f, Swatch.White);
                Box(b, side * 4.1f, 1.1f, 6.24f, 2.7f, 0.14f, 0.4f, Swatch.Snow);
                for (int n = 0; n < 3; n++) { Box(b, side * 6.86f, 1.4f, -3.6f + n * 3.6f, 0.12f, 1.4f, 1.6f, Swatch.White); Box(b, side * 6.89f, 1.52f, -3.6f + n * 3.6f, 0.12f, 1.16f, 1.36f, Swatch.Glass); }
                // Lamps, and drifts that nobody has shovelled away.
                Box(b, side * 1.7f, 2.2f, 6.14f, 0.24f, 0.34f, 0.26f, Swatch.GlassLit);
                Box(b, side * 1.7f, 2.54f, 6.16f, 0.36f, 0.12f, 0.36f, Swatch.Snow);
                Box(b, side * 5.2f, -0.2f, 6.7f, 3.2f, 0.6f, 1.2f, Swatch.Snow, 0.6f);
            }
            OpenDoor(b, plan, Swatch.White);
            Box(b, 0f, 0f, 6.9f, 3f, 0.035f, 1.6f, Swatch.RockDark);
            Tilted(b, new Vector3(0f, 2.98f, 6.75f), new Vector3(3.4f, 0.12f, 1.4f), new Vector3(14f, 0f, 0f), Swatch.White);
            // Skis and a rescue sled against the wall.
            for (int i = 0; i < 4; i++) Tilted(b, new Vector3(2.2f + i * 0.22f, 1.1f, 6.32f), new Vector3(0.12f, 2.1f, 0.05f), new Vector3(-9f, 0f, 0f), i % 2 == 0 ? Swatch.Yellow : Swatch.Teal);
            Tilted(b, new Vector3(-2.5f, 1.05f, 6.4f), new Vector3(0.75f, 2f, 0.14f), new Vector3(-10f, 0f, 0f), Swatch.Orange);
            Tilted(b, new Vector3(-2.5f, 1.05f, 6.5f), new Vector3(0.5f, 1.7f, 0.1f), new Vector3(-10f, 0f, 0f), Swatch.TrimDark);
            // The mast and its siren, a chimney with a cap of snow.
            Pipe(b, new Vector3(-3.6f, 5f, -3f), new Vector3(-3.6f, 12f, -3f), 0.11f, 0.06f, Swatch.Metal, 6);
            for (int i = 0; i < 3; i++) Box(b, -3.6f, 9.4f + i * 0.8f, -3f, 1.5f - i * 0.35f, 0.07f, 0.07f, Swatch.Metal);
            Pipe(b, new Vector3(-3.6f, 8.4f, -3f), new Vector3(-3.6f, 8.4f, -2.2f), 0.12f, 0.4f, Swatch.Yellow);
            Box(b, 3.8f, 5f, -2.5f, 1.2f, 4f, 1.2f, Swatch.Rock);
            Box(b, 3.8f, 9f, -2.5f, 1.4f, 0.3f, 1.4f, Swatch.Snow, 0.8f);
            Flag(b, 6.5f, 8.2f, 8f, Swatch.Blue, Swatch.White);
            return b.Build("W_Patrol");
        }

        // ---- the desert ----

        private static Mesh Motel()
        {
            ChunkBuilder b = new ChunkBuilder();
            Footing(b, 13.1f, -5.55f, 3.05f, Swatch.SandDark);
            Box(b, 0f, 0f, -1.25f, 13f, 6f, 8.5f, Swatch.Adobe);
            Box(b, 0f, 6f, -1.25f, 13.3f, 0.5f, 8.8f, Swatch.Teal);
            Box(b, 0f, 6.5f, -1.25f, 12.6f, 0.04f, 8.1f, Swatch.SandDark);
            Box(b, 0f, 0f, -1.25f, 13.06f, 0.5f, 8.56f, Swatch.Teal);
            // The gallery upstairs.
            Box(b, 0f, 2.9f, 3.9f, 13.2f, 0.2f, 1.8f, Swatch.TrimLight);
            Box(b, 0f, 5.9f, 3.9f, 13.4f, 0.18f, 2f, Swatch.Teal);
            for (int i = 0; i < 5; i++) Box(b, -6.4f + i * 3.2f, -1f, 4.7f, 0.2f, 7f, 0.2f, Swatch.White);
            Box(b, 0f, 4.05f, 4.75f, 13f, 0.1f, 0.1f, Swatch.White);
            Box(b, 0f, 3.35f, 4.75f, 13f, 0.07f, 0.07f, Swatch.White);
            for (int i = 0; i < 27; i++) Box(b, -6.5f + i * 0.5f, 3.1f, 4.75f, 0.05f, 1f, 0.05f, Swatch.White);
            Swatch[] doors = { Swatch.Red, Swatch.Yellow, Swatch.Blue, Swatch.Orange };
            for (int up = 0; up < 2; up++)
                for (int i = 0; i < 4; i++)
                {
                    float x = -5.4f + i * 3.2f, y = up * 3.1f;
                    ShutDoor(b, x, y, 3.02f, doors[(i + up) % 4], Swatch.White, 0.95f, 2.1f);
                    Window(b, x + 1.45f, y + 0.95f, 3.02f, 1f, 1.1f, Swatch.White, (i + up) % 3 == 0 ? Swatch.GlassLit : Swatch.Glass);
                    Box(b, x + 1.45f, y + 0.4f, 3.2f, 0.9f, 0.36f, 0.35f, Swatch.TrimLight); // the air conditioner
                }
            // Stairs up the side.
            for (int i = 0; i < 12; i++) Box(b, 7f, i * 0.25f, 4.4f - i * 0.4f + 0.2f, 1f, 0.12f, 0.42f, Swatch.TrimLight);
            // The sign that can be seen from the highway.
            for (int side = -1; side <= 1; side += 2) Box(b, -4.6f + side * 0.9f, 6f, 1.4f, 0.24f, 3.6f, 0.24f, Swatch.TrimDark);
            Box(b, -4.6f, 7.2f, 1.6f, 5.2f, 1.7f, 0.3f, Swatch.Red);
            Box(b, -4.6f, 7.32f, 1.64f, 4.96f, 1.46f, 0.3f, Swatch.TrimDark);
            Write(b, "MOTEL", -4.6f, 8.05f, 1.805f, 0.84f, Swatch.Yellow);
            Box(b, -4.6f, 9f, 1.6f, 3f, 0.7f, 0.3f, Swatch.Teal);
            Write(b, "VACANCY", -4.6f, 9.35f, 1.765f, 0.32f, Swatch.White);
            for (int i = 0; i < 9; i++) Box(b, -6.9f + i * 0.575f, 8.92f, 1.7f, 0.16f, 0.16f, 0.2f, Swatch.GlassLit);
            return b.Build("W_Motel");
        }

        private static Mesh Mission()
        {
            ChunkBuilder b = new ChunkBuilder();
            Footing(b, 9.2f, -6.1f, 5.1f, Swatch.SandDark);
            Box(b, 0f, 0f, -0.5f, 9f, 5.6f, 11f, Swatch.Adobe, 0.97f);
            Gable(b, 5.5f, 8.8f, 10.6f, -0.6f, 2f, false, Swatch.RedRock, Swatch.Adobe, 0.35f);
            // The curved front, as steps that get narrower.
            float[] wide = { 9.6f, 7.8f, 6f, 4.6f }, high = { 5.9f, 0.9f, 0.9f, 2.7f };
            float y = 0f;
            for (int i = 0; i < 4; i++) { Box(b, 0f, y, 5f, wide[i], high[i], 0.7f, Swatch.Wall2); y += high[i]; Box(b, 0f, y - 0.08f, 5f, wide[i] + 0.3f, 0.16f, 0.9f, Swatch.RedRock); }
            // The bell in its opening.
            Box(b, 0f, 7.95f, 5.02f, 1.9f, 1.8f, 0.74f, Swatch.TrimDark);
            Pipe(b, new Vector3(0f, 8.35f, 5.42f), new Vector3(0f, 9.1f, 5.42f), 0.56f, 0.3f, Swatch.Gold, 10);
            Pipe(b, new Vector3(0f, 9.1f, 5.42f), new Vector3(0f, 9.4f, 5.42f), 0.3f, 0.1f, Swatch.Gold, 10);
            Box(b, 0f, 8.15f, 5.42f, 0.16f, 0.24f, 0.16f, Swatch.Black);
            Box(b, 0f, 10.45f, 5f, 0.16f, 1.3f, 0.16f, Swatch.Bark);
            Box(b, 0f, 11.1f, 5f, 0.8f, 0.16f, 0.16f, Swatch.Bark);
            // An arched door in deep shade and a round window.
            Pipe(b, new Vector3(0f, 2.5f, 5.2f), new Vector3(0f, 2.5f, 5.42f), 1.45f, 1.45f, Swatch.RedRock, 16);
            Box(b, 0f, 0f, 5.31f, 2.9f, 2.5f, 0.22f, Swatch.RedRock);
            Pipe(b, new Vector3(0f, 2.5f, 5.3f), new Vector3(0f, 2.5f, 5.46f), 1.15f, 1.15f, Swatch.Bark, 16);
            Box(b, 0f, 0f, 5.38f, 2.3f, 2.5f, 0.16f, Swatch.Bark);
            Box(b, 0f, 0.05f, 5.43f, 0.06f, 3.5f, 0.1f, Swatch.Black);
            for (int side = -1; side <= 1; side += 2) { Box(b, side * 0.22f, 1.35f, 5.5f, 0.1f, 0.34f, 0.1f, Swatch.Gold); for (int i = 0; i < 2; i++) Box(b, side * 0.7f, 0.7f + i * 1.3f, 5.46f, 0.8f, 0.1f, 0.06f, Swatch.Black); }
            Pipe(b, new Vector3(0f, 5.1f, 5.2f), new Vector3(0f, 5.1f, 5.42f), 0.85f, 0.85f, Swatch.RedRock, 12);
            Pipe(b, new Vector3(0f, 5.1f, 5.3f), new Vector3(0f, 5.1f, 5.46f), 0.65f, 0.65f, Swatch.GlassLit, 12);
            for (int side = -1; side <= 1; side += 2)
            {
                // Buttresses, tall windows, beam ends, and a cactus in a pot.
                for (int n = 0; n < 4; n++)
                {
                    float z = -5f + n * 2.9f;
                    Box(b, side * 4.6f, -1f, z, 0.9f, 5.2f, 0.8f, Swatch.Adobe, 0.75f);
                    if (n < 3) { Box(b, side * 4.46f, 1.8f, z + 1.45f, 0.14f, 2.2f, 0.9f, Swatch.RedRock); Box(b, side * 4.5f, 1.95f, z + 1.45f, 0.14f, 1.9f, 0.62f, Swatch.GlassLit); }
                    Box(b, side * 4.6f, 4.9f, z + 1.45f, 0.7f, 0.22f, 0.22f, Swatch.Bark);
                }
                Pipe(b, new Vector3(side * 2.7f, 0f, 6.1f), new Vector3(side * 2.7f, 0.6f, 6.1f), 0.3f, 0.42f, Swatch.RedRock, 9);
                Pipe(b, new Vector3(side * 2.7f, 0.55f, 6.1f), new Vector3(side * 2.7f, 1.8f, 6.1f), 0.22f, 0.18f, Swatch.Cactus, 7);
                Box(b, side * 2.7f + 0.32f, 1.05f, 6.1f, 0.4f, 0.18f, 0.18f, Swatch.Cactus);
                Box(b, side * 2.7f + 0.46f, 1.05f, 6.1f, 0.18f, 0.55f, 0.18f, Swatch.Cactus);
            }
            return b.Build("W_Mission");
        }

        private static Mesh Tacos()
        {
            ChunkBuilder b = new ChunkBuilder();
            Footing(b, 9.1f, -4.05f, 3.45f, Swatch.SandDark);
            Box(b, 0f, 0f, -0.3f, 9f, 3.5f, 7.4f, Swatch.Teal);
            Box(b, 0f, 0f, -0.3f, 9.08f, 0.9f, 7.48f, Swatch.Orange);
            Box(b, 0f, 0.9f, -0.3f, 9.12f, 0.12f, 7.52f, Swatch.White);
            Box(b, 0f, 3.5f, -0.3f, 9.4f, 0.4f, 7.8f, Swatch.Orange);
            Box(b, 0f, 3.9f, -0.3f, 8.8f, 0.04f, 7.2f, Swatch.SandDark);
            // The window where the orders go in and the tacos come out.
            Window(b, -1.3f, 1.25f, 3.42f, 4.4f, 1.5f, Swatch.White, Swatch.GlassLit);
            Box(b, -1.3f, 1.06f, 3.85f, 4.8f, 0.12f, 0.9f, Swatch.Wood);
            for (int i = 0; i < 8; i++) Tilted(b, new Vector3(-3.8f + i * 0.714f, 3.05f, 4.1f), new Vector3(0.714f, 0.08f, 1.5f), new Vector3(20f, 0f, 0f), i % 2 == 0 ? Swatch.Red : Swatch.White);
            for (int i = 0; i < 3; i++) Pipe(b, new Vector3(-2.9f + i * 0.3f, 1.18f, 3.75f), new Vector3(-2.9f + i * 0.3f, 1.48f, 3.75f), 0.08f, 0.05f, i == 0 ? Swatch.Red : i == 1 ? Swatch.Green : Swatch.Yellow, 6);
            ShutDoor(b, 3.1f, 0f, 3.42f, Swatch.Yellow, Swatch.White);
            // The menu board, two tables with parasols.
            Box(b, 1.75f, 1.3f, 3.46f, 0.9f, 1.4f, 0.1f, Swatch.Black);
            for (int i = 0; i < 5; i++) Box(b, 1.75f, 1.42f + i * 0.24f, 3.5f, 0.66f - i % 2 * 0.16f, 0.07f, 0.06f, i % 2 == 0 ? Swatch.White : Swatch.Yellow);
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * 2.9f, z = 6.2f;
                Pipe(b, new Vector3(x, -1f, z), new Vector3(x, 2.4f, z), 0.05f, 0.05f, Swatch.White, 6);
                Pipe(b, new Vector3(x, 0.74f, z), new Vector3(x, 0.82f, z), 0.7f, 0.7f, Swatch.Wood, 10);
                Pipe(b, new Vector3(x, 2.1f, z), new Vector3(x, 2.7f, z), 1.35f, 0.04f, side < 0 ? Swatch.Red : Swatch.Yellow, 8);
                for (int i = 0; i < 3; i++) { float a = i * 2.1f + 0.5f; Pipe(b, new Vector3(x + Mathf.Cos(a) * 1.15f, -1f, z + Mathf.Sin(a) * 1.15f), new Vector3(x + Mathf.Cos(a) * 1.15f, 0.48f, z + Mathf.Sin(a) * 1.15f), 0.2f, 0.24f, Swatch.TrimDark, 7); }
            }
            // The biggest taco for three hundred miles.
            void Shell(float z, float lean) { for (int i = 0; i < 1; i++) Pipe(b, new Vector3(0f, 4.1f, z), new Vector3(0f, 4.1f + lean, z + 0.22f), 2.5f, 2.5f, Swatch.Gold, 22); }
            Shell(0.35f, 0f);
            Shell(1.45f, 0f);
            Pipe(b, new Vector3(0f, 4.1f, 0.6f), new Vector3(0f, 4.1f, 1.42f), 2.3f, 2.3f, Swatch.Bark, 18);
            for (int i = 0; i < 9; i++)
            {
                float a = (i + 0.5f) * Mathf.PI / 9f;
                Vector3 p = new Vector3(Mathf.Cos(a) * 2.5f, 4.1f + Mathf.Sin(a) * 2.5f, 1f);
                Tilted(b, p, new Vector3(0.95f, 0.5f, 0.7f), new Vector3(0f, 0f, a * Mathf.Rad2Deg - 90f + (i % 2 * 24f - 12f)), i % 3 == 1 ? Swatch.Red : Swatch.Leaf);
                if (i % 2 == 0) Tilted(b, p * 1.0f + new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * 0.25f, new Vector3(0.6f, 0.16f, 0.5f), new Vector3(0f, 20f, a * Mathf.Rad2Deg - 60f), Swatch.Yellow);
            }
            Box(b, 0f, 4f, 3.1f, 4.4f, 1.1f, 0.24f, Swatch.Red);
            Write(b, "TACOS", 0f, 4.55f, 3.235f, 0.72f, Swatch.White);
            return b.Build("W_Tacos");
        }

        // ---- the forest ----

        private static Mesh Lodge()
        {
            ChunkBuilder b = new ChunkBuilder();
            Footing(b, 11.2f, -5.6f, 4.6f, Swatch.Rock);
            Logs(b, 11f, 2.3f, -5.5f, 4.5f, Swatch.Wood, Swatch.Bark);
            // One roof that nearly reaches the ground, with a wall of windows below it.
            Gable(b, 2.3f, 11f, 10f, -0.5f, 7.4f, false, Swatch.MossDark, Swatch.Packed, 0.8f, Swatch.Bark);
            for (int row = 0; row < 3; row++)
            {
                float y = 2.75f + row * 1.75f, room = 5.5f * (1f - (y + 1.4f - 2.3f) / 7.4f) - 0.35f;
                int count = row == 0 ? 4 : row == 1 ? 3 : 1;
                float each = Mathf.Min(1.7f, room * 2f / count);
                for (int i = 0; i < count; i++) Window(b, (i - (count - 1) * 0.5f) * each, y, 4.52f, each - 0.3f, 1.35f, Swatch.Bark, (i + row) % 3 == 0 ? Swatch.Glass : Swatch.GlassLit);
            }
            // The balcony, the entrance below, and antlers over it.
            Box(b, 0f, 2.35f, 5.3f, 8f, 0.2f, 1.6f, Swatch.Packed);
            Box(b, 0f, 3.35f, 6f, 8f, 0.12f, 0.14f, Swatch.Bark);
            for (int i = 0; i < 14; i++) Box(b, -3.9f + i * 0.6f, 2.5f, 6f, 0.09f, 0.9f, 0.09f, Swatch.Bark);
            for (int side = -1; side <= 1; side += 2)
            {
                Pipe(b, new Vector3(side * 3.8f, -1f, 5.95f), new Vector3(side * 3.8f, 2.4f, 5.95f), 0.2f, 0.18f, Swatch.Bark, 7);
                ShutDoor(b, side * 0.62f, 0f, 4.54f, Swatch.SignGreen, Swatch.Bark, 1.05f, 2.05f);
                Window(b, side * 3.2f, 0.75f, 4.54f, 1.8f, 1.1f, Swatch.Bark, Swatch.GlassLit);
                Vector3 root = new Vector3(side * 0.14f, 7.9f, 4.7f), bend = new Vector3(side * 1.1f, 8.35f, 4.95f), tip = new Vector3(side * 1.35f, 9.25f, 4.95f);
                Pipe(b, root, bend, 0.1f, 0.08f, Swatch.Sand, 6);
                Pipe(b, bend, tip, 0.08f, 0.02f, Swatch.Sand, 6);
                Pipe(b, Vector3.Lerp(root, bend, 0.55f), new Vector3(side * 0.62f, 9f, 4.95f), 0.07f, 0.02f, Swatch.Sand, 6);
                // Red chairs to watch the lake from.
                Box(b, side * 5.4f, 0.35f, 6.6f, 0.8f, 0.1f, 0.8f, Swatch.Red);
                Tilted(b, new Vector3(side * 5.4f, 0.85f, 6.2f), new Vector3(0.8f, 1.1f, 0.1f), new Vector3(-16f, 0f, 0f), Swatch.Red);
                for (int i = -1; i <= 1; i += 2) { Box(b, side * 5.4f + i * 0.46f, 0.65f, 6.6f, 0.16f, 0.07f, 0.9f, Swatch.Red); Box(b, side * 5.4f + i * 0.4f, -0.5f, 6.9f, 0.1f, 1.2f, 0.1f, Swatch.Red); }
            }
            Box(b, 0f, 1.95f + 0.55f, 6.1f, 4.2f, 0.75f, 0.12f, Swatch.Bark);
            Write(b, "LODGE", 0f, 2.88f, 6.17f, 0.5f, Swatch.Yellow);
            Box(b, 3.6f, -1f, -3.2f, 1.7f, 12f, 1.6f, Swatch.Rock, 0.88f);
            for (int i = 0; i < 8; i++) Box(b, 3.6f + (i % 2) * 0.36f - 0.18f, 5.6f + i * 0.6f, -3.2f, 1.55f, 0.22f, 1.5f, Swatch.RockDark, 0.98f);
            Box(b, 3.6f, 11f, -3.2f, 1.8f, 0.2f, 1.7f, Swatch.RockDark);
            return b.Build("W_Lodge");
        }

        private static Mesh Sawmill()
        {
            ChunkBuilder b = new ChunkBuilder();
            Footing(b, 12.1f, -5.05f, 3.05f, Swatch.Dirt);
            Box(b, 0f, 0f, -2.6f, 12f, 4.6f, 4.8f, Swatch.RedRock);
            for (int i = 0; i < 18; i++) Box(b, -5.8f + i * 0.682f, 0.12f, -2.6f, 0.08f, 4.5f, 4.88f, Swatch.RedRockDark);
            // An open hall in front of it, where the saw stands.
            for (int i = 0; i < 4; i++) Box(b, -5.8f + i * 3.867f, -1f, 2.8f, 0.3f, 5.4f, 0.3f, Swatch.Bark);
            Box(b, 0f, 4.2f, 2.8f, 12f, 0.35f, 0.3f, Swatch.Bark);
            Gable(b, 4.6f, 12f, 8f, -1f, 2.4f, true, Swatch.Metal, Swatch.RedRock, 0.6f, Swatch.TrimDark);
            Box(b, 0f, 0f, 0.9f, 7f, 0.9f, 1.4f, Swatch.Wood);
            Box(b, 0f, 0.9f, 0.9f, 7.2f, 0.1f, 1.6f, Swatch.TrimLight);
            Pipe(b, new Vector3(-3.4f, 1.4f, 0.9f), new Vector3(1.8f, 1.4f, 0.9f), 0.44f, 0.4f, Swatch.Bark, 9);
            Pipe(b, new Vector3(1.8f, 1.4f, 0.9f), new Vector3(1.84f, 1.4f, 0.9f), 0.38f, 0.38f, Swatch.Sand, 9);
            void Blade(Vector3 at, float r, int teeth)
            {
                Pipe(b, at, at + Vector3.forward * 0.1f, r, r, Swatch.TrimLight, 20);
                Pipe(b, at - Vector3.forward * 0.04f, at + Vector3.forward * 0.14f, r * 0.22f, r * 0.22f, Swatch.Red, 10);
                for (int i = 0; i < teeth; i++) { float a = i * Mathf.PI * 2f / teeth; Tilted(b, at + new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0.05f), new Vector3(r * 0.2f, r * 0.2f, 0.08f), new Vector3(0f, 0f, a * Mathf.Rad2Deg + 20f), Swatch.TrimLight); }
            }
            Blade(new Vector3(2.6f, 1.5f, 0.9f), 0.8f, 14);
            // The old blade is the sign.
            Blade(new Vector3(-3.6f, 6.7f, 3.3f), 1.6f, 18);
            Box(b, 1.6f, 4.75f, 3.5f, 6.8f, 1.2f, 0.2f, Swatch.Bark);
            Box(b, 1.6f, 4.83f, 3.54f, 6.62f, 1.04f, 0.2f, Swatch.Packed);
            Write(b, "SAWMILL", 1.6f, 5.35f, 3.645f, 0.72f, Swatch.White);
            for (int i = 0; i < 4; i++) Box(b, -3.6f, 4.4f + i * 0.2f, 3.2f, 0.3f, 0.2f, 0.2f, Swatch.TrimDark);
            // Logs on one side, boards on the other, sawdust everywhere.
            for (int row = 0; row < 3; row++) for (int i = 0; i < 4 - row; i++) { Vector3 p = new Vector3(-3.6f + i * 0.92f + row * 0.46f, 0.44f + row * 0.78f, 4f); Pipe(b, p, p + Vector3.forward * 3f, 0.45f, 0.43f, Swatch.Bark, 9); Pipe(b, p + Vector3.forward * 3f, p + Vector3.forward * 3.03f, 0.37f, 0.37f, Swatch.Sand, 9); }
            for (int i = 0; i < 6; i++) Box(b, 3.4f + i % 2 * 0.08f, i * 0.2f, 5.2f, 2.6f, 0.14f, 1.5f, i % 2 == 0 ? Swatch.Sand : Swatch.Wood);
            Pipe(b, new Vector3(5.2f, -0.6f, 1.2f), new Vector3(5.2f, 0.9f, 1.2f), 1.5f, 0.1f, Swatch.Sand, 9);
            return b.Build("W_Sawmill");
        }

        private static Mesh Bait()
        {
            ChunkBuilder b = new ChunkBuilder();
            Footing(b, 9.1f, -4.55f, 3.65f, Swatch.RockDark);
            Box(b, 0f, 0f, -0.45f, 9f, 3.6f, 8.1f, Swatch.Blue);
            for (int i = 0; i < 9; i++) Box(b, 0f, 0.3f + i * 0.37f, -0.45f, 9.05f, 0.05f, 8.15f, Swatch.TrimDark);
            for (int x = -1; x <= 1; x += 2) for (int z = -1; z <= 1; z += 2) Box(b, x * 4.5f, 0f, -0.45f + z * 4.05f, 0.26f, 3.6f, 0.26f, Swatch.White);
            Gable(b, 3.6f, 9f, 8.1f, -0.45f, 1.9f, true, Swatch.Packed, Swatch.Blue, 0.6f, Swatch.White);
            ShutDoor(b, -2.8f, 0f, 3.62f, Swatch.Red, Swatch.White);
            Window(b, 1.5f, 0.95f, 3.62f, 4f, 1.5f, Swatch.White, Swatch.GlassLit);
            for (int i = 1; i < 3; i++) Box(b, -0.5f + i * 1.333f, 0.95f, 3.76f, 0.08f, 1.5f, 0.08f, Swatch.White);
            // Fishing rods and buoys on the wall, a net over the rail.
            for (int i = 0; i < 4; i++) Tilted(b, new Vector3(3.8f + i * 0.14f, 1.4f, 3.8f), new Vector3(0.05f, 2.7f, 0.05f), new Vector3(-6f, 0f, 4f - i * 3f), i % 2 == 0 ? Swatch.Bark : Swatch.Yellow);
            for (int i = 0; i < 3; i++) Pipe(b, new Vector3(-1.6f - (i == 2 ? 2.2f : 0f), 1.4f + i % 2 * 0.7f, 3.85f), new Vector3(-1.6f - (i == 2 ? 2.2f : 0f), 1.9f + i % 2 * 0.7f, 3.85f), 0.2f, 0.12f, i == 0 ? Swatch.Red : i == 1 ? Swatch.Yellow : Swatch.Orange);
            // The catch of the century on the roof.
            Vector3 F(float x, float y) => new Vector3(x, 6.9f + y, 0.6f);
            Pipe(b, F(3f, 0.25f), F(2f, 0.1f), 0.28f, 0.75f, Swatch.Teal, 10);
            Pipe(b, F(2f, 0.1f), F(0.2f, 0f), 0.75f, 1f, Swatch.Teal, 10);
            Pipe(b, F(0.2f, 0f), F(-1.9f, 0.1f), 1f, 0.45f, Swatch.Teal, 10);
            Pipe(b, F(-1.9f, 0.1f), F(-2.9f, 0.3f), 0.45f, 0.2f, Swatch.Teal, 10);
            Tilted(b, F(-3.3f, 0.85f), new Vector3(0.6f, 1.4f, 0.16f), new Vector3(0f, 0f, 35f), Swatch.Orange);
            Tilted(b, F(-3.3f, -0.2f), new Vector3(0.6f, 1.2f, 0.16f), new Vector3(0f, 0f, -35f), Swatch.Orange);
            Tilted(b, F(0f, 1.15f), new Vector3(1.8f, 0.7f, 0.14f), new Vector3(0f, 0f, 8f), Swatch.Orange);
            for (int side = -1; side <= 1; side += 2)
            {
                Pipe(b, F(2.1f, 0.35f) + Vector3.forward * (side * 0.62f), F(2.1f, 0.35f) + Vector3.forward * (side * 0.8f), 0.24f, 0.2f, Swatch.White, 9);
                Pipe(b, F(2.12f, 0.35f) + Vector3.forward * (side * 0.8f), F(2.12f, 0.35f) + Vector3.forward * (side * 0.84f), 0.11f, 0.11f, Swatch.Black, 7);
                Tilted(b, F(0.7f, -0.3f) + Vector3.forward * (side * 1f), new Vector3(0.8f, 0.1f, 0.5f), new Vector3(side * 30f, 0f, 14f), Swatch.Orange);
                Box(b, side * 1.2f, 4.6f, 0.6f, 0.18f, 1.7f, 0.18f, Swatch.TrimDark);
            }
            Box(b, 0f, 3.25f, 4.2f, 5.6f, 1.15f, 0.2f, Swatch.White);
            Box(b, 0f, 3.33f, 4.24f, 5.42f, 0.99f, 0.2f, Swatch.Red);
            Write(b, "BAIT SHOP", 0f, 3.83f, 4.345f, 0.5f, Swatch.White);
            // A rowing boat waiting for its owner.
            for (int side = -1; side <= 1; side += 2) Tilted(b, new Vector3(2.2f, 0.42f, 6f + side * 0.55f), new Vector3(3.2f, 0.62f, 0.09f), new Vector3(side * 18f, 0f, 0f), Swatch.Green);
            Box(b, 2.2f, 0.1f, 6f, 3.1f, 0.09f, 0.95f, Swatch.Wood);
            Box(b, 0.62f, 0.12f, 6f, 0.1f, 0.6f, 1.15f, Swatch.Green);
            Box(b, 3.78f, 0.12f, 6f, 0.1f, 0.6f, 1.15f, Swatch.Green);
            for (int i = 0; i < 2; i++) Box(b, 1.6f + i * 1.2f, 0.42f, 6f, 0.3f, 0.07f, 1.1f, Swatch.Wood);
            Tilted(b, new Vector3(2.2f, 0.75f, 6.2f), new Vector3(2.9f, 0.07f, 0.09f), new Vector3(0f, 14f, 3f), Swatch.Sand);
            return b.Build("W_Bait");
        }

        // ---- the snow ----

        private static Mesh Ski()
        {
            ChunkBuilder b = new ChunkBuilder();
            Footing(b, 11.2f, -5.1f, 4.1f, Swatch.RockDark);
            Box(b, 0f, 0f, -0.5f, 11f, 4.6f, 9f, Swatch.Wall2);
            Box(b, 0f, 0f, -0.5f, 11.12f, 1f, 9.12f, Swatch.Rock);
            foreach (float x in new[] { -5.45f, -1.9f, 1.9f, 5.45f }) Box(b, x, 1f, 4f, 0.28f, 3.6f, 0.14f, Swatch.Bark);
            for (int side = -1; side <= 1; side += 2) Tilted(b, new Vector3(side * 3.7f, 3.6f, 4f), new Vector3(0.22f, 3.6f, 0.13f), new Vector3(0f, 0f, side * 62f), Swatch.Bark);
            Gable(b, 4.6f, 11f, 9f, -0.5f, 3.8f, false, Swatch.Snow, Swatch.Bark, 0.9f, Swatch.Teal);
            ShutDoor(b, 0f, 0f, 4.02f, Swatch.Teal, Swatch.Bark, 1.5f, 2.4f);
            for (int side = -1; side <= 1; side += 2)
            {
                Window(b, side * 3.7f, 1.2f, 4.02f, 2.3f, 1.4f, Swatch.Bark, Swatch.GlassLit);
                Box(b, side * 3.7f, 1f, 4.25f, 2.6f, 0.16f, 0.4f, Swatch.Snow);
                Window(b, side * 1f, 5.3f, 4.02f, 1f, 1.1f, Swatch.Teal, Swatch.GlassLit);
                // A rack of skis and boards on each side.
                Box(b, side * 3.9f, 0.9f, 5.2f, 2.8f, 0.1f, 0.12f, Swatch.Bark);
                for (int end = -1; end <= 1; end += 2) Box(b, side * 3.9f + end * 1.35f, -0.8f, 5.2f, 0.12f, 1.9f, 0.12f, Swatch.Bark);
                Swatch[] paint = { Swatch.Red, Swatch.Yellow, Swatch.Blue, Swatch.Green, Swatch.Orange, Swatch.Teal };
                for (int i = 0; i < 9; i++)
                {
                    float x = side * 3.9f - 1.16f + i * 0.29f;
                    bool board = side > 0 && i % 2 == 0;
                    if (side > 0 && !board) continue;
                    Tilted(b, new Vector3(x, 0.95f, 5.36f), new Vector3(board ? 0.34f : 0.13f, 1.9f, 0.05f), new Vector3(-9f, 0f, 0f), paint[(i / 2 + (side > 0 ? 1 : 0)) % 6]);
                }
                // Two giant skis crossed over the sign.
                Tilted(b, new Vector3(0f, 9.4f, 4.4f + side * 0.09f), new Vector3(0.5f, 5.4f, 0.14f), new Vector3(0f, 0f, side * 38f), side < 0 ? Swatch.Red : Swatch.Yellow);
                Tilted(b, new Vector3(side * -1.83f, 11.75f, 4.55f + side * 0.09f), new Vector3(0.5f, 0.6f, 0.14f), new Vector3(28f, 0f, side * 38f), side < 0 ? Swatch.Red : Swatch.Yellow);
            }
            Box(b, 0f, 3.25f, 4.2f, 6.6f, 1.2f, 0.2f, Swatch.Teal);
            Box(b, 0f, 4.45f, 4.2f, 6.8f, 0.16f, 0.4f, Swatch.Snow);
            Write(b, "SKI RENTAL", 0f, 3.85f, 4.305f, 0.5f, Swatch.White);
            Box(b, 3.2f, 5f, -2.6f, 1.1f, 3.8f, 1.1f, Swatch.Rock);
            Box(b, 3.2f, 8.8f, -2.6f, 1.3f, 0.3f, 1.3f, Swatch.Snow, 0.8f);
            return b.Build("W_Ski");
        }

        private static Mesh Cocoa()
        {
            ChunkBuilder b = new ChunkBuilder();
            Footing(b, 9.1f, -4.55f, 3.65f, Swatch.RockDark);
            Box(b, 0f, 0f, -0.45f, 9f, 3.7f, 8.1f, Swatch.Bark);
            for (int i = 0; i < 8; i++) Box(b, 0f, 0.35f + i * 0.44f, -0.45f, 9.06f, 0.06f, 8.16f, Swatch.Wood);
            Box(b, 0f, 3.7f, -0.45f, 9.6f, 0.34f, 8.7f, Swatch.White);
            Box(b, 0f, 4.04f, -0.45f, 9.5f, 0.4f, 8.6f, Swatch.Snow, 0.93f);
            Window(b, -1.5f, 1f, 3.62f, 4f, 1.6f, Swatch.White, Swatch.GlassLit);
            for (int i = 1; i < 4; i++) Box(b, -3.5f + i, 1f, 3.76f, 0.07f, 1.6f, 0.07f, Swatch.White);
            Box(b, -1.5f, 0.78f, 3.85f, 4.4f, 0.14f, 0.45f, Swatch.Snow);
            ShutDoor(b, 2.6f, 0f, 3.62f, Swatch.Red, Swatch.White);
            for (int i = 0; i < 10; i++) Tilted(b, new Vector3(-4.05f + i * 0.9f, 3.05f, 4.2f), new Vector3(0.9f, 0.08f, 1.3f), new Vector3(20f, 0f, 0f), i % 2 == 0 ? Swatch.Red : Swatch.White);
            // Fairy lights.
            for (int i = 0; i < 16; i++) Box(b, -4.5f + i * 0.6f, 3.58f - (i % 4 == 0 ? 0f : i % 2 == 0 ? 0.16f : 0.1f), 4f, 0.12f, 0.14f, 0.12f, i % 3 == 0 ? Swatch.Red : i % 3 == 1 ? Swatch.Yellow : Swatch.Green);
            // A mug that would keep the whole town warm.
            Vector3 mug = new Vector3(0f, 4.3f, -0.3f);
            Pipe(b, mug, mug + Vector3.up * 3.2f, 1.6f, 1.8f, Swatch.Red, 16);
            Pipe(b, mug + Vector3.up * 1.1f, mug + Vector3.up * 1.9f, 1.72f, 1.76f, Swatch.White, 16);
            Pipe(b, mug + Vector3.up * 3.15f, mug + Vector3.up * 3.36f, 1.88f, 1.88f, Swatch.White, 16);
            Pipe(b, mug + Vector3.up * 3.3f, mug + Vector3.up * 3.39f, 1.62f, 1.62f, Swatch.Bark, 16);
            Box(b, 2.35f, 6.7f, -0.3f, 1.3f, 0.36f, 0.4f, Swatch.Red);
            Box(b, 2.35f, 5f, -0.3f, 1.3f, 0.36f, 0.4f, Swatch.Red);
            Box(b, 2.85f, 5f, -0.3f, 0.36f, 2f, 0.4f, Swatch.Red);
            Tilted(b, mug + new Vector3(-0.5f, 3.6f, 0.4f), new Vector3(0.75f, 0.6f, 0.75f), new Vector3(10f, 24f, 6f), Swatch.White);
            Tilted(b, mug + new Vector3(0.6f, 3.55f, 0.5f), new Vector3(0.7f, 0.55f, 0.7f), new Vector3(-8f, 50f, -8f), Swatch.White);
            Tilted(b, mug + new Vector3(0.1f, 3.58f, -0.6f), new Vector3(0.75f, 0.6f, 0.75f), new Vector3(6f, 10f, 12f), Swatch.White);
            Tilted(b, mug + new Vector3(-1f, 4.4f, -0.4f), new Vector3(0.24f, 3f, 0.24f), new Vector3(0f, 0f, 24f), Swatch.White);
            for (int i = 0; i < 4; i++) Tilted(b, mug + new Vector3(-1.45f + i * 0.28f, 5.4f - i * 0.62f, -0.4f), new Vector3(0.27f, 0.26f, 0.27f), new Vector3(0f, 0f, 24f), Swatch.Red);
            Box(b, 0f, 4.35f, 3.4f, 6.8f, 1.15f, 0.22f, Swatch.White);
            Box(b, 0f, 4.44f, 3.44f, 6.62f, 0.97f, 0.22f, Swatch.Bark);
            Write(b, "HOT COCOA", 0f, 4.93f, 3.56f, 0.55f, Swatch.White);
            Box(b, 0f, 5.5f, 3.4f, 6.9f, 0.16f, 0.4f, Swatch.Snow);
            return b.Build("W_Cocoa");
        }

        private static Mesh Igloo()
        {
            ChunkBuilder b = new ChunkBuilder();
            // Rings of ice blocks, every second one a shade darker.
            void Dome(Vector3 o, float r, int rings, int blocks, float squash)
            {
                for (int ring = 0; ring < rings; ring++)
                    for (int i = 0; i < blocks; i++)
                    {
                        float shift = ring % 2 * 0.5f, e0 = ring * Mathf.PI * 0.5f / rings, e1 = (ring + 1) * Mathf.PI * 0.5f / rings;
                        float a0 = (i + shift) * Mathf.PI * 2f / blocks, a1 = (i + 1 + shift) * Mathf.PI * 2f / blocks;
                        Vector3 P(float a, float e) => new Vector3(Mathf.Cos(a) * Mathf.Cos(e), Mathf.Sin(e) * squash, Mathf.Sin(a) * Mathf.Cos(e)) * r;
                        Vector3 p = P(a0, e0), q = P(a1, e0), s = P(a1, e1), t = P(a0, e1), out_ = p + q + s + t;
                        Swatch color = (i + ring) % 3 == 0 ? Swatch.Ice : (i + ring) % 3 == 1 ? Swatch.Snow : Swatch.SnowShade;
                        if (ring < rings - 1) Face(b, o + p, o + q, o + s, o + t, out_, color); else Cap(b, o + p, o + q, o + s, out_, color);
                    }
            }
            Pipe(b, new Vector3(0f, -1.5f, -1f), new Vector3(0f, 0.3f, -1f), 5.1f, 4.9f, Swatch.SnowShade, 18);
            Dome(new Vector3(0f, 0.2f, -1f), 4.8f, 6, 16, 1f);
            // Two small ones for guests who booked early.
            for (int side = -1; side <= 1; side += 2)
            {
                Pipe(b, new Vector3(side * 5f, -1.5f, 0.8f), new Vector3(side * 5f, 0.3f, 0.8f), 2.2f, 2.1f, Swatch.SnowShade, 12);
                Dome(new Vector3(side * 5f, 0.2f, 0.8f), 2f, 4, 10, 1.05f);
                Pipe(b, new Vector3(side * 5f, 1f, 2.4f), new Vector3(side * 5f, 1f, 2.85f), 0.62f, 0.62f, Swatch.Ice, 10);
                Pipe(b, new Vector3(side * 5f, 1f, 2.6f), new Vector3(side * 5f, 1f, 2.88f), 0.48f, 0.48f, Swatch.GlassLit, 10);
                // Torches along the path.
                Pipe(b, new Vector3(side * 2.1f, -1f, 6.2f), new Vector3(side * 2.1f, 1.7f, 6.2f), 0.08f, 0.1f, Swatch.Bark, 6);
                Pipe(b, new Vector3(side * 2.1f, 1.7f, 6.2f), new Vector3(side * 2.1f, 2.2f, 6.2f), 0.2f, 0.02f, Swatch.Orange, 6);
            }
            // The tunnel, its arch and the door inside.
            Pipe(b, new Vector3(0f, 0.9f, 2.5f), new Vector3(0f, 0.9f, 5.2f), 1.9f, 1.9f, Swatch.Snow, 14);
            Box(b, 0f, -1.5f, 3.85f, 3.8f, 2.4f, 2.7f, Swatch.Snow);
            for (int i = 0; i < 9; i++)
            {
                float a = i * Mathf.PI / 8f;
                Tilted(b, new Vector3(Mathf.Cos(a) * 1.8f, 0.95f + Mathf.Sin(a) * 1.8f, 5.25f), new Vector3(0.72f, 0.62f, 0.5f), new Vector3(0f, 0f, a * Mathf.Rad2Deg - 90f), i % 2 == 0 ? Swatch.Ice : Swatch.SnowShade);
            }
            for (int side = -1; side <= 1; side += 2) Box(b, side * 1.8f, -1f, 5.25f, 0.6f, 1.75f, 0.5f, Swatch.Ice);
            Pipe(b, new Vector3(0f, 1.2f, 5.18f), new Vector3(0f, 1.2f, 5.26f), 1.15f, 1.15f, Swatch.Blue, 14);
            Box(b, 0f, 0f, 5.22f, 2.3f, 1.2f, 0.08f, Swatch.Blue);
            Box(b, 0f, 1.35f, 5.24f, 1f, 0.5f, 0.08f, Swatch.GlassLit);
            Box(b, 0.7f, 0.95f, 5.3f, 0.12f, 0.12f, 0.1f, Swatch.Gold);
            // The sign stands on two posts of ice.
            for (int side = -1; side <= 1; side += 2) Box(b, side * 2.6f, 2.6f, 4.6f, 0.3f, 1.6f, 0.3f, Swatch.Ice);
            for (int side = -1; side <= 1; side += 2) Box(b, side * 2.6f, -1f, 4.6f, 0.3f, 3.8f, 0.3f, Swatch.Ice);
            Box(b, 0f, 3.4f, 4.7f, 6.4f, 1.2f, 0.24f, Swatch.Ice);
            Box(b, 0f, 3.49f, 4.74f, 6.22f, 1.02f, 0.24f, Swatch.Blue);
            Write(b, "ICE HOTEL", 0f, 4f, 4.865f, 0.54f, Swatch.White);
            Box(b, 0f, 4.6f, 4.7f, 6.5f, 0.2f, 0.42f, Swatch.Snow);
            Flag(b, 0.95f, -1f, 7.4f, Swatch.Blue, Swatch.White);
            return b.Build("W_Igloo");
        }
    }
}
