using UnityEngine;

namespace Beamer.World
{
    /// <summary>The police station, the gun shops, Rico's garage, the guns and a few small things. All made of boxes and pipes in the colours of the city kit.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // only constants
    public static partial class MoreModels
    {
        public static readonly string[] Guns = { "I_Pistol", "I_Revolver", "I_Shotgun", "I_Rifle" };

        public static void Register()
        {
            CityKit.Add("I_Pistol", Pistol());
            CityKit.Add("I_Revolver", Revolver());
            CityKit.Add("I_Shotgun", Shotgun());
            CityKit.Add("I_Rifle", Rifle());
            CityKit.Add("P_TrashBag", TrashBag());
            CityKit.Add("P_Target", Target());
            CityKit.Add("B_Police", Station());
            CityKit.Add("B_Guns", CityGuns());
            CityKit.Add("W_Guns", DesertGuns());
            CityKit.Add("B_Chop", Rico());
            CityKit.Add("S_GunSign", RoadSign());
            CityKit.Add("V_TowTruck", TowTruckBody());
            CityKit.Add("V_TowWheel", TowTruckWheel());
            RegisterTowns();
            RegisterShops();
        }

        // ---- pieces ----

        internal static void Box(ChunkBuilder b, float x, float y, float z, float wide, float tall, float deep, Swatch color, float top = 1f) =>
            CityWall.Box(b, new Vector3(x, y + tall * 0.5f, z), new Vector3(wide, tall, deep), Quaternion.identity, color, top);

        private static void Tilted(ChunkBuilder b, Vector3 middle, Vector3 size, Vector3 turn, Swatch color, float top = 1f) =>
            CityWall.Box(b, middle, size, Quaternion.Euler(turn), color, top);

        /// <summary>A pipe with closed ends.</summary>
        internal static void Pipe(ChunkBuilder b, Vector3 from, Vector3 to, float r0, float r1, Swatch color, int sides = 8)
        {
            Vector3 way = (to - from).normalized, u = Vector3.Cross(way, Mathf.Abs(way.y) > 0.9f ? Vector3.right : Vector3.up).normalized, v = Vector3.Cross(way, u);
            Vector3 Rim(int i) { float a = (i + 0.5f) * Mathf.PI * 2f / sides; return u * Mathf.Cos(a) + v * Mathf.Sin(a); }
            for (int i = 0; i < sides; i++)
            {
                Vector3 p = Rim(i), q = Rim(i + 1);
                Vector3 a0 = from + p * r0, a1 = from + q * r0, b0 = to + p * r1, b1 = to + q * r1;
                if (Vector3.Dot(Vector3.Cross(b0 - a0, b1 - a0), p + q) >= 0f) b.Quad(a0, b0, b1, a1, color); else b.Quad(a1, b1, b0, a0, color);
                Cap(b, from, a0, a1, -way, color);
                Cap(b, to, b0, b1, way, color);
            }
        }

        private static void Cap(ChunkBuilder b, Vector3 middle, Vector3 p, Vector3 q, Vector3 face, Swatch color)
        {
            if (Vector3.Dot(Vector3.Cross(p - middle, q - middle), face) >= 0f) b.Triangle(middle, p, q, color); else b.Triangle(middle, q, p, color);
        }

        /// <summary>Letters on a wall that looks along +z.</summary>
        private static void Write(ChunkBuilder b, string text, float x, float y, float z, float height, Swatch color) =>
            PixelText.Write(b, text, new Vector3(x, y, z), Vector3.left, Vector3.up, height, (int)color);

        private static void Window(ChunkBuilder b, float x, float y, float z, float wide, float tall, Swatch frame, Swatch glass = Swatch.Glass)
        {
            Box(b, x, y - 0.12f, z, wide + 0.24f, tall + 0.24f, 0.12f, frame);
            Box(b, x, y, z + 0.03f, wide, tall, 0.12f, glass);
        }

        // ---- guns: the grip is at the origin, they point along +z ----

        private static Mesh Pistol()
        {
            ChunkBuilder b = new ChunkBuilder();
            Tilted(b, new Vector3(0f, -0.045f, -0.012f), new Vector3(0.03f, 0.115f, 0.052f), new Vector3(14f, 0f, 0f), Swatch.TrimDark);
            Tilted(b, new Vector3(0f, -0.045f, -0.012f), new Vector3(0.034f, 0.085f, 0.034f), new Vector3(14f, 0f, 0f), Swatch.Black);
            Box(b, 0f, 0.008f, 0.075f, 0.028f, 0.022f, 0.19f, Swatch.TrimDark);
            Box(b, 0f, 0.03f, 0.07f, 0.034f, 0.036f, 0.215f, Swatch.Metal, 0.92f);
            for (int i = 0; i < 4; i++) Box(b, 0f, 0.033f, -0.024f + i * 0.011f, 0.0355f, 0.026f, 0.005f, Swatch.TrimDark);
            Box(b, 0.0095f, 0.04f, 0.075f, 0.018f, 0.018f, 0.045f, Swatch.Black);
            Pipe(b, new Vector3(0f, 0.045f, 0.17f), new Vector3(0f, 0.045f, 0.186f), 0.011f, 0.011f, Swatch.Black);
            Box(b, 0f, 0.064f, -0.026f, 0.022f, 0.01f, 0.01f, Swatch.Black);
            Box(b, 0f, 0.064f, 0.166f, 0.006f, 0.011f, 0.012f, Swatch.Yellow);
            Guard(b, 0.04f);
            return b.Build("I_Pistol");
        }

        private static void Guard(ChunkBuilder b, float z)
        {
            Box(b, 0f, -0.034f, z + 0.012f, 0.012f, 0.007f, 0.058f, Swatch.TrimDark);
            Box(b, 0f, -0.034f, z + 0.042f, 0.012f, 0.045f, 0.007f, Swatch.TrimDark);
            Tilted(b, new Vector3(0f, -0.008f, z + 0.008f), new Vector3(0.008f, 0.03f, 0.008f), new Vector3(-16f, 0f, 0f), Swatch.Metal);
        }

        private static Mesh Revolver()
        {
            ChunkBuilder b = new ChunkBuilder();
            Tilted(b, new Vector3(0f, -0.045f, -0.028f), new Vector3(0.032f, 0.11f, 0.05f), new Vector3(24f, 0f, 0f), Swatch.Wood, 0.85f);
            Tilted(b, new Vector3(0f, -0.093f, -0.05f), new Vector3(0.036f, 0.016f, 0.062f), new Vector3(24f, 0f, 0f), Swatch.Wood);
            Box(b, 0f, 0.004f, 0.045f, 0.026f, 0.016f, 0.11f, Swatch.Metal);
            Box(b, 0f, 0.074f, 0.045f, 0.022f, 0.011f, 0.11f, Swatch.Metal);
            Box(b, 0f, 0.005f, -0.008f, 0.028f, 0.075f, 0.022f, Swatch.Metal);
            Pipe(b, new Vector3(0f, 0.046f, 0.008f), new Vector3(0f, 0.046f, 0.082f), 0.032f, 0.032f, Swatch.Metal, 6);
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.PI / 3f;
                Pipe(b, new Vector3(Mathf.Cos(a) * 0.028f, 0.046f + Mathf.Sin(a) * 0.028f, 0.03f), new Vector3(Mathf.Cos(a) * 0.028f, 0.046f + Mathf.Sin(a) * 0.028f, 0.0835f), 0.007f, 0.007f, Swatch.TrimDark, 5);
            }
            Pipe(b, new Vector3(0f, 0.062f, 0.085f), new Vector3(0f, 0.062f, 0.27f), 0.014f, 0.014f, Swatch.Metal);
            Pipe(b, new Vector3(0f, 0.062f, 0.262f), new Vector3(0f, 0.062f, 0.272f), 0.009f, 0.009f, Swatch.Black);
            Pipe(b, new Vector3(0f, 0.036f, 0.085f), new Vector3(0f, 0.036f, 0.2f), 0.008f, 0.008f, Swatch.TrimDark, 6);
            Box(b, 0f, 0.075f, 0.258f, 0.005f, 0.016f, 0.02f, Swatch.TrimDark);
            Tilted(b, new Vector3(0f, 0.09f, -0.022f), new Vector3(0.01f, 0.036f, 0.012f), new Vector3(-38f, 0f, 0f), Swatch.TrimDark);
            Guard(b, 0.022f);
            return b.Build("I_Revolver");
        }

        private static Mesh Shotgun()
        {
            ChunkBuilder b = new ChunkBuilder();
            Tilted(b, new Vector3(0f, -0.045f, -0.2f), new Vector3(0.034f, 0.09f, 0.26f), new Vector3(-11f, 0f, 0f), Swatch.Wood);
            Tilted(b, new Vector3(0f, -0.071f, -0.332f), new Vector3(0.04f, 0.13f, 0.022f), new Vector3(-11f, 0f, 0f), Swatch.Black);
            Tilted(b, new Vector3(0f, -0.03f, -0.045f), new Vector3(0.032f, 0.055f, 0.09f), new Vector3(-24f, 0f, 0f), Swatch.Wood);
            Box(b, 0f, -0.004f, 0.075f, 0.04f, 0.066f, 0.21f, Swatch.TrimDark, 0.94f);
            Box(b, 0.012f, 0.02f, 0.085f, 0.022f, 0.02f, 0.07f, Swatch.Black);
            Pipe(b, new Vector3(0f, 0.045f, 0.17f), new Vector3(0f, 0.045f, 0.68f), 0.014f, 0.014f, Swatch.TrimDark);
            Pipe(b, new Vector3(0f, 0.045f, 0.672f), new Vector3(0f, 0.045f, 0.682f), 0.01f, 0.01f, Swatch.Black);
            Pipe(b, new Vector3(0f, 0.014f, 0.17f), new Vector3(0f, 0.014f, 0.58f), 0.012f, 0.012f, Swatch.Metal);
            Pipe(b, new Vector3(0f, 0.014f, 0.3f), new Vector3(0f, 0.014f, 0.46f), 0.026f, 0.026f, Swatch.Wood);
            for (int i = 0; i < 5; i++) Pipe(b, new Vector3(0f, 0.014f, 0.315f + i * 0.03f), new Vector3(0f, 0.014f, 0.323f + i * 0.03f), 0.0275f, 0.0275f, Swatch.Bark);
            Box(b, 0f, 0.058f, 0.665f, 0.007f, 0.01f, 0.01f, Swatch.Yellow);
            for (int i = 0; i < 4; i++) Pipe(b, new Vector3(-0.024f, 0.006f, 0.0f + i * 0.026f), new Vector3(-0.024f, 0.05f, 0.0f + i * 0.026f), 0.009f, 0.009f, Swatch.Red, 6);
            Guard(b, 0.002f);
            return b.Build("I_Shotgun");
        }

        private static Mesh Rifle()
        {
            ChunkBuilder b = new ChunkBuilder();
            Tilted(b, new Vector3(0f, -0.055f, -0.012f), new Vector3(0.03f, 0.1f, 0.042f), new Vector3(18f, 0f, 0f), Swatch.Black);
            Box(b, 0f, 0f, 0.06f, 0.038f, 0.062f, 0.24f, Swatch.TrimDark, 0.92f);
            Box(b, 0f, 0.0f, -0.12f, 0.026f, 0.034f, 0.14f, Swatch.Black);
            Box(b, 0f, -0.045f, -0.225f, 0.034f, 0.1f, 0.1f, Swatch.TrimDark, 0.9f);
            Box(b, 0f, -0.05f, -0.278f, 0.038f, 0.11f, 0.014f, Swatch.Black);
            Tilted(b, new Vector3(0f, -0.075f, 0.105f), new Vector3(0.026f, 0.15f, 0.052f), new Vector3(-9f, 0f, 0f), Swatch.Black);
            Tilted(b, new Vector3(0f, -0.152f, 0.12f), new Vector3(0.03f, 0.014f, 0.058f), new Vector3(-9f, 0f, 0f), Swatch.Metal);
            Box(b, 0f, 0.002f, 0.27f, 0.044f, 0.052f, 0.2f, Swatch.TrimDark, 0.86f);
            for (int i = 0; i < 4; i++) Box(b, 0f, 0.018f, 0.2f + i * 0.045f, 0.046f, 0.014f, 0.024f, Swatch.Black);
            Pipe(b, new Vector3(0f, 0.032f, 0.36f), new Vector3(0f, 0.032f, 0.5f), 0.01f, 0.01f, Swatch.Metal);
            Pipe(b, new Vector3(0f, 0.032f, 0.49f), new Vector3(0f, 0.032f, 0.545f), 0.016f, 0.016f, Swatch.Black);
            Box(b, 0f, 0.062f, 0.075f, 0.014f, 0.018f, 0.1f, Swatch.Metal);
            Pipe(b, new Vector3(0f, 0.1f, -0.01f), new Vector3(0f, 0.1f, 0.17f), 0.018f, 0.018f, Swatch.Black);
            Pipe(b, new Vector3(0f, 0.1f, 0.165f), new Vector3(0f, 0.1f, 0.205f), 0.018f, 0.026f, Swatch.Black);
            Pipe(b, new Vector3(0f, 0.1f, 0.2f), new Vector3(0f, 0.1f, 0.2065f), 0.021f, 0.021f, Swatch.Water);
            Guard(b, 0.022f);
            return b.Build("I_Rifle");
        }

        // ---- small things ----

        private static Mesh TrashBag()
        {
            ChunkBuilder b = new ChunkBuilder();
            Pipe(b, new Vector3(0f, 0f, 0f), new Vector3(0f, 0.3f, 0f), 0.3f, 0.38f, Swatch.Black, 7);
            Pipe(b, new Vector3(0f, 0.3f, 0f), new Vector3(0f, 0.6f, 0f), 0.38f, 0.1f, Swatch.Black, 7);
            Pipe(b, new Vector3(0f, 0.58f, 0f), new Vector3(0f, 0.64f, 0f), 0.09f, 0.09f, Swatch.Orange, 6);
            Pipe(b, new Vector3(0f, 0.63f, 0f), new Vector3(0.03f, 0.78f, 0f), 0.05f, 0.15f, Swatch.Black, 6);
            Box(b, 0.32f, 0f, 0.3f, 0.14f, 0.12f, 0.12f, Swatch.Red);
            Tilted(b, new Vector3(-0.38f, 0.04f, 0.22f), new Vector3(0.09f, 0.07f, 0.2f), new Vector3(0f, 35f, 0f), Swatch.White);
            return b.Build("P_TrashBag");
        }

        private static Mesh Target()
        {
            ChunkBuilder b = new ChunkBuilder();
            Box(b, -0.35f, 0f, 0f, 0.08f, 1.75f, 0.08f, Swatch.Wood);
            Box(b, 0.35f, 0f, 0f, 0.08f, 1.75f, 0.08f, Swatch.Wood);
            Box(b, 0f, 0.75f, 0.06f, 1f, 1f, 0.05f, Swatch.White);
            Swatch[] rings = { Swatch.Red, Swatch.White, Swatch.Red };
            for (int i = 0; i < 3; i++)
                for (int side = -1; side <= 1; side += 2) Pipe(b, new Vector3(0f, 1.25f, 0.06f), new Vector3(0f, 1.25f, 0.06f + side * (0.03f + i * 0.006f)), 0.42f - i * 0.14f, 0.42f - i * 0.14f, rings[i], 12);
            return b.Build("P_Target");
        }

        private static Mesh RoadSign()
        {
            ChunkBuilder b = new ChunkBuilder();
            Box(b, -1.9f, 0f, 0f, 0.22f, 4.6f, 0.22f, Swatch.Wood);
            Box(b, 1.9f, 0f, 0f, 0.22f, 4.6f, 0.22f, Swatch.Wood);
            Box(b, 0f, 2.3f, 0.05f, 4.8f, 1.5f, 0.16f, Swatch.Bark);
            Box(b, 0f, 2.42f, 0.08f, 4.5f, 1.26f, 0.16f, Swatch.Yellow);
            Write(b, "GUNS", 0f, 3.05f, 0.17f, 0.95f, Swatch.Black);
            Box(b, 0f, 1.5f, 0.05f, 3.6f, 0.62f, 0.12f, Swatch.White);
            Write(b, "LAST CHANCE", 0f, 1.81f, 0.12f, 0.27f, Swatch.Red);
            b.Add(Revolver(), new Vector3(1.6f, 4.1f, 0.05f), Quaternion.Euler(0f, -90f, 0f), 0, 9f);
            return b.Build("S_GunSign");
        }

        // ---- houses: the front looks along +z ----

        private static Mesh Station()
        {
            ChunkBuilder b = new ChunkBuilder();
            Box(b, 0f, 0f, 0f, 13.6f, 7.4f, 12f, Swatch.Concrete);
            Box(b, 0f, 0f, 0f, 13.76f, 1f, 12.16f, Swatch.Blue);
            Box(b, 0f, 3.7f, 0f, 13.8f, 0.28f, 12.2f, Swatch.White);
            // A parapet and what stands on the roof.
            Box(b, 0f, 7.4f, 5.8f, 13.9f, 0.7f, 0.4f, Swatch.White);
            Box(b, 0f, 7.4f, -5.8f, 13.9f, 0.7f, 0.4f, Swatch.White);
            Box(b, -6.75f, 7.4f, 0f, 0.4f, 0.7f, 12f, Swatch.White);
            Box(b, 6.75f, 7.4f, 0f, 0.4f, 0.7f, 12f, Swatch.White);
            Box(b, 0f, 7.4f, 0f, 13.1f, 0.05f, 11.2f, Swatch.TrimDark);
            Box(b, 3.6f, 7.4f, -2.6f, 2.6f, 1.4f, 2.2f, Swatch.Metal);
            Box(b, -4.4f, 7.4f, -3f, 1.7f, 0.9f, 1.7f, Swatch.Metal);
            Pipe(b, new Vector3(-2f, 7.4f, -3.6f), new Vector3(-2f, 12.6f, -3.6f), 0.09f, 0.04f, Swatch.TrimDark, 6);
            for (int i = 0; i < 3; i++) Box(b, -2f, 9.6f + i, -3.6f, 1.5f - i * 0.35f, 0.07f, 0.07f, Swatch.TrimDark);
            // The entrance.
            Box(b, 0f, 0f, 6.35f, 4.4f, 3.5f, 0.9f, Swatch.White);
            Box(b, 0f, 0.3f, 6.5f, 3.3f, 2.75f, 0.7f, Swatch.TrimDark);
            // The sides and the top of the doorway, right where it is cut free.
            for (int side = -1; side <= 1; side += 2) Box(b, side * 1.58f, 0f, 6.42f, 0.16f, 3.05f, 0.9f, Swatch.White);
            Box(b, 0f, 2.91f, 6.42f, 3.16f, 0.14f, 0.9f, Swatch.White);
            for (int side = -1; side <= 1; side += 2)
            {
                // The blue lamps.
                Pipe(b, new Vector3(side * 2.75f, 1.9f, 6.35f), new Vector3(side * 2.75f, 2.05f, 6.35f), 0.2f, 0.2f, Swatch.TrimDark);
                Pipe(b, new Vector3(side * 2.75f, 2.05f, 6.35f), new Vector3(side * 2.75f, 2.75f, 6.35f), 0.24f, 0.3f, Swatch.Blue);
                Pipe(b, new Vector3(side * 2.75f, 2.75f, 6.35f), new Vector3(side * 2.75f, 2.92f, 6.35f), 0.34f, 0.1f, Swatch.TrimDark);
                Box(b, side * 2.75f, 1.75f, 6.2f, 0.1f, 0.14f, 0.5f, Swatch.TrimDark);
            }
            Box(b, 0f, 0f, 6.7f, 4f, 0.035f, 1.4f, Swatch.Sidewalk); // flat, the doorway is cut free above it
            Box(b, 0f, 3.5f, 6.4f, 7.2f, 1.5f, 0.7f, Swatch.Blue);
            Box(b, 0f, 3.62f, 6.44f, 6.94f, 1.26f, 0.7f, Swatch.White);
            Box(b, 0f, 3.7f, 6.47f, 6.78f, 1.1f, 0.7f, Swatch.Blue);
            Write(b, "POLICE", 0f, 4.25f, 6.83f, 0.8f, Swatch.White);
            // A golden star above the sign.
            for (int i = 0; i < 5; i++)
            {
                float a = i * Mathf.PI * 0.4f + Mathf.PI * 0.5f, c = a + Mathf.PI * 0.2f, e = a - Mathf.PI * 0.2f;
                Vector3 o = new Vector3(0f, 6.1f, 6.2f);
                Vector3 P(float t, float r) => o + new Vector3(Mathf.Cos(t) * r, Mathf.Sin(t) * r, -0.12f);
                b.Triangle(o, P(a, 0.85f), P(c, 0.36f), Swatch.Gold);
                b.Triangle(o, P(e, 0.36f), P(a, 0.85f), Swatch.Gold);
                b.Triangle(o, P(c, 0.36f), P(a, 0.85f), Swatch.Gold);
                b.Triangle(o, P(a, 0.85f), P(e, 0.36f), Swatch.Gold);
            }
            for (int side = -1; side <= 1; side += 2)
            {
                Window(b, side * 4.9f, 1.45f, 6.02f, 2.4f, 1.5f, Swatch.White);
                for (int i = 0; i < 5; i++) Box(b, side * 4.9f - 0.96f + i * 0.48f, 1.4f, 6.16f, 0.06f, 1.6f, 0.06f, Swatch.TrimDark); // bars
                Window(b, side * 5f, 4.8f, 6.02f, 1.9f, 1.5f, Swatch.White);
                Window(b, side * 2.4f, 5.4f, 6.02f, 1.3f, 1.1f, Swatch.White);
                for (int n = 0; n < 4; n++)
                    for (int up = 0; up < 2; up++)
                    {
                        float z = -4.2f + n * 2.8f, y = 1.5f + up * 3.3f;
                        Box(b, side * 6.82f, y - 0.1f, z, 0.1f, 1.5f, 1.5f, Swatch.White);
                        Box(b, side * 6.86f, y, z, 0.1f, 1.3f, 1.3f, Swatch.Glass);
                    }
            }
            // The flag.
            Pipe(b, new Vector3(5.7f, 0f, 6.95f), new Vector3(5.7f, 8.6f, 6.95f), 0.06f, 0.045f, Swatch.Metal, 6);
            for (int i = 0; i < 3; i++) Box(b, 4.75f, 7.1f + i * 0.42f, 6.95f, 1.8f, 0.42f, 0.05f, i == 1 ? Swatch.White : Swatch.Blue);
            return b.Build("B_Police");
        }

        private static Mesh CityGuns()
        {
            ChunkBuilder b = new ChunkBuilder();
            Box(b, 0f, 0f, 0f, 13.2f, 5.6f, 11.6f, Swatch.RedRockDark);
            Box(b, 0f, 0f, 0f, 13.36f, 0.7f, 11.76f, Swatch.TrimDark);
            Box(b, 0f, 5.6f, 0f, 13.5f, 0.45f, 11.9f, Swatch.TrimDark);
            Box(b, 0f, 6.05f, 0f, 12.6f, 0.05f, 11f, Swatch.Roof);
            Box(b, -4f, 6.05f, -2.5f, 2f, 1f, 1.8f, Swatch.Metal);
            // The shop window behind bars, with something to look at.
            for (int side = -1; side <= 1; side += 2)
            {
                Window(b, side * 4.1f, 0.95f, 5.82f, 3.6f, 2f, Swatch.TrimDark, Swatch.GlassLit);
                for (int i = 0; i < 9; i++) Box(b, side * 4.1f - 1.68f + i * 0.42f, 0.9f, 6.02f, 0.05f, 2.1f, 0.05f, Swatch.Black);
                b.Add(side < 0 ? Rifle() : Shotgun(), new Vector3(side * 4.1f + 0.75f, 2.2f, 5.94f), Quaternion.Euler(0f, -90f, 0f), 0, 2.2f);
                b.Add(side < 0 ? Pistol() : Revolver(), new Vector3(side * 4.1f + 0.2f, 1.4f, 5.94f), Quaternion.Euler(0f, -90f, 0f), 0, 2.4f);
            }
            Box(b, 0f, 0f, 5.86f, 2.2f, 3.1f, 0.3f, Swatch.TrimDark);
            Tilted(b, new Vector3(0f, 3.45f, 6.35f), new Vector3(12.4f, 0.1f, 1.3f), new Vector3(20f, 0f, 0f), Swatch.Yellow);
            for (int i = 0; i < 8; i++) Tilted(b, new Vector3(-5.43f + i * 1.55f, 3.47f, 6.35f), new Vector3(0.77f, 0.1f, 1.32f), new Vector3(20f, 0f, 0f), Swatch.Black);
            Box(b, 0f, 3.95f, 5.92f, 8.8f, 1.5f, 0.3f, Swatch.Yellow);
            Box(b, 0f, 4.06f, 5.96f, 8.58f, 1.28f, 0.3f, Swatch.Black);
            Write(b, "GUNS", 0f, 4.7f, 6.125f, 0.95f, Swatch.Yellow);
            // A revolver as long as a car on the roof.
            Box(b, 1.2f, 6.05f, 2.4f, 0.3f, 1.5f, 0.3f, Swatch.TrimDark);
            Box(b, -1.6f, 6.05f, 2.4f, 0.3f, 1.9f, 0.3f, Swatch.TrimDark);
            b.Add(Revolver(), new Vector3(2f, 7.7f, 2.4f), Quaternion.Euler(0f, -90f, 0f), 0, 17f);
            return b.Build("B_Guns");
        }

        private static Mesh DesertGuns()
        {
            ChunkBuilder b = new ChunkBuilder();
            Box(b, 0f, 0f, -1.5f, 11.8f, 3.7f, 9.8f, Swatch.Wood);
            for (int i = 0; i < 20; i++) Box(b, -5.7f + i * 0.6f, 0f, -1.5f, 0.07f, 3.72f, 9.88f, Swatch.Bark);
            // The false front of a western town.
            Box(b, 0f, 3.2f, 3.35f, 11.6f, 3f, 0.3f, Swatch.Wood);
            Box(b, 0f, 6.1f, 3.35f, 12f, 0.24f, 0.5f, Swatch.Bark);
            Box(b, 0f, 5.2f, 3.35f, 6f, 1.6f, 0.34f, Swatch.Wood);
            Box(b, 0f, 6.75f, 3.35f, 6.4f, 0.22f, 0.5f, Swatch.Bark);
            Tilted(b, new Vector3(0f, 4.02f, -1.7f), new Vector3(12.2f, 0.16f, 10.2f), new Vector3(-4f, 0f, 0f), Swatch.Metal);
            Box(b, 0f, 4.25f, 3.5f, 7f, 1.75f, 0.2f, Swatch.Black);
            Write(b, "GUNS", 0f, 5.3f, 3.62f, 1f, Swatch.Yellow);
            Write(b, "LAST CHANCE", 0f, 4.52f, 3.62f, 0.32f, Swatch.White);
            // The porch.
            Box(b, 0f, 0f, 4.4f, 11.2f, 0.22f, 2.2f, Swatch.Bark);
            Tilted(b, new Vector3(0f, 3.1f, 4.5f), new Vector3(11.4f, 0.12f, 2.4f), new Vector3(10f, 0f, 0f), Swatch.RedRockDark);
            for (int i = 0; i < 4; i++) Box(b, -5.3f + i * 3.533f, 0.2f, 5.3f, 0.2f, 2.8f, 0.2f, Swatch.Bark);
            Box(b, 0f, 0.2f, 3.5f, 2.2f, 2.62f, 0.16f, Swatch.Bark);
            for (int side = -1; side <= 1; side += 2)
            {
                Window(b, side * 3.4f, 1.1f, 3.44f, 1.9f, 1.3f, Swatch.Bark);
                for (int n = 0; n < 4; n++) Box(b, side * 3.4f - 0.72f + n * 0.48f, 1.1f, 3.58f, 0.05f, 1.3f, 0.05f, Swatch.Black);
                Pipe(b, new Vector3(side * 4.7f, 0.22f, 4.3f), new Vector3(side * 4.7f, 1.1f, 4.3f), 0.34f, 0.34f, Swatch.Wood, 9);
                Pipe(b, new Vector3(side * 4.7f, 0.5f, 4.3f), new Vector3(side * 4.7f, 0.58f, 4.3f), 0.36f, 0.36f, Swatch.Metal, 9);
            }
            Box(b, 2.2f, 0.22f, 4f, 0.7f, 0.5f, 0.5f, Swatch.MossDark);
            Box(b, 2.2f, 0.72f, 4f, 0.6f, 0.4f, 0.45f, Swatch.MossDark);
            b.Add(Revolver(), new Vector3(2.3f, 7.9f, 3.3f), Quaternion.Euler(0f, -90f, 0f), 0, 17f);
            Box(b, 0.9f, 6.9f, 3.3f, 0.2f, 1.3f, 0.2f, Swatch.Bark);
            Box(b, -1.4f, 6.9f, 3.3f, 0.2f, 1.9f, 0.2f, Swatch.Bark);
            return b.Build("W_Guns");
        }

        private static Mesh Rico()
        {
            ChunkBuilder b = new ChunkBuilder();
            Box(b, 0f, 0f, -0.4f, 13.2f, 6f, 11.2f, Swatch.Metal);
            for (int i = 0; i < 17; i++) Box(b, -6.4f + i * 0.8f, 0f, -0.4f, 0.12f, 6.02f, 11.3f, Swatch.TrimLight);
            Box(b, 0f, 0f, -0.4f, 13.36f, 0.8f, 11.36f, Swatch.TrimDark);
            Box(b, 0f, 6f, -0.4f, 13.5f, 0.3f, 11.5f, Swatch.TrimDark);
            for (int i = 0; i < 3; i++) Pipe(b, new Vector3(-4f + i * 4f, 6.3f, -2f), new Vector3(-4f + i * 4f, 7.1f, -2f), 0.5f, 0.6f, Swatch.TrimDark);
            // The frame of the gate.
            Box(b, 1.6f, 0f, 5.25f, 6.6f, 4.3f, 0.3f, Swatch.Yellow);
            for (int i = 0; i < 8; i++) Tilted(b, new Vector3(-1.36f + i * 0.85f, 4.18f, 5.42f), new Vector3(0.36f, 0.3f, 0.06f), new Vector3(0f, 0f, 30f), Swatch.Black);
            // The office has a window and no door: everybody goes in through the gate.
            Window(b, -4.4f, 1.3f, 5.22f, 2.4f, 1.7f, Swatch.TrimDark, Swatch.GlassLit);
            Window(b, -4.4f, 3.6f, 5.22f, 1.8f, 0.8f, Swatch.TrimDark);
            Box(b, 0f, 4.55f, 5.34f, 11.6f, 1.35f, 0.3f, Swatch.Black);
            Box(b, 0f, 4.65f, 5.38f, 11.4f, 1.15f, 0.3f, Swatch.Orange);
            Write(b, "RICOS GARAGE", 0f, 5.22f, 5.545f, 0.72f, Swatch.White);
            // Tyres, barrels and spare parts.
            for (int i = 0; i < 4; i++) Pipe(b, new Vector3(-2.6f, i * 0.24f, 5.9f), new Vector3(-2.6f, i * 0.24f + 0.21f, 5.9f), 0.4f, 0.4f, Swatch.Tyre, 10);
            for (int i = 0; i < 3; i++) Pipe(b, new Vector3(-6f, i * 0.24f, 5.9f), new Vector3(-6f, i * 0.24f + 0.21f, 5.9f), 0.4f, 0.4f, Swatch.Tyre, 10);
            Pipe(b, new Vector3(5.8f, 0f, 5.8f), new Vector3(5.8f, 1f, 5.8f), 0.34f, 0.34f, Swatch.Blue, 9);
            Pipe(b, new Vector3(5.8f, 1f, 5.8f), new Vector3(5.8f, 1.05f, 5.8f), 0.3f, 0.3f, Swatch.TrimDark, 9);
            return b.Build("B_Chop");
        }
    }
}
