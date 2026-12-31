using UnityEngine;

namespace Beamer.World
{
    /// <summary>The tow truck that fetches a car without gas. The middle of the truck is at the origin, the hook hangs at the back.</summary>
    public static partial class MoreModels
    {
        /// <summary>Half the length of the truck without its hook, and where its wheels and the lamps on its roof are.</summary>
        public const float TowHalf = 3.3f, TowWheel = 0.5f;
        public static readonly Vector3[] TowWheels = { new Vector3(-0.98f, TowWheel, 1.95f), new Vector3(0.98f, TowWheel, 1.95f), new Vector3(-0.98f, TowWheel, -1.75f), new Vector3(0.98f, TowWheel, -1.75f) };
        public static readonly Vector3 TowLamp = new Vector3(0f, 2.62f, 1.05f), TowHook = new Vector3(0f, 0.72f, -3.75f);

        private static Mesh TowTruckBody()
        {
            ChunkBuilder b = new ChunkBuilder();
            // Frame, bumpers and the hood.
            Box(b, 0f, 0.42f, -0.1f, 1.5f, 0.24f, 6.3f, Swatch.TrimDark);
            Box(b, 0f, 0.4f, 3.2f, 2.16f, 0.34f, 0.24f, Swatch.Metal);
            Box(b, 0f, 0.62f, 2.42f, 1.9f, 0.76f, 1.5f, Swatch.Orange, 0.94f);
            Box(b, 0f, 0.78f, 3.14f, 1.2f, 0.42f, 0.08f, Swatch.TrimDark);
            for (int side = -1; side <= 1; side += 2)
            {
                Box(b, side * 0.76f, 0.88f, 3.14f, 0.3f, 0.24f, 0.1f, Swatch.HeadLight);
                Box(b, side * 0.99f, 1.02f, 1.95f, 0.26f, 0.1f, 1.24f, Swatch.TrimDark); // fenders
                Box(b, side * 0.99f, 1.02f, -1.75f, 0.3f, 0.1f, 1.3f, Swatch.TrimDark);
                Box(b, side * 0.9f, 0.6f, -3.2f, 0.26f, 0.2f, 0.08f, Swatch.TailLight);
                Pipe(b, new Vector3(side * 1.02f, 0.9f, 0.22f), new Vector3(side * 1.02f, 2.75f, 0.22f), 0.07f, 0.07f, Swatch.Metal, 6); // exhausts
                Box(b, side * 1.2f, 1.62f, 1.72f, 0.1f, 0.34f, 0.18f, Swatch.TrimDark); // mirrors
            }
            // The cab.
            Box(b, 0f, 0.62f, 0.98f, 2f, 0.86f, 1.42f, Swatch.Orange);
            Box(b, 0f, 1.48f, 0.98f, 1.9f, 0.7f, 1.34f, Swatch.GlassDark, 0.9f);
            Box(b, 0f, 2.18f, 0.94f, 1.8f, 0.14f, 1.3f, Swatch.Orange, 0.94f);
            for (int side = -1; side <= 1; side += 2) Box(b, side * 0.88f, 1.48f, 0.4f, 0.12f, 0.72f, 0.16f, Swatch.Orange);
            Box(b, 0f, 2.32f, 1.05f, 1.3f, 0.07f, 0.28f, Swatch.TrimDark);
            Box(b, -0.36f, 2.39f, 1.05f, 0.5f, 0.17f, 0.24f, Swatch.Yellow, 0.86f);
            Box(b, 0.36f, 2.39f, 1.05f, 0.5f, 0.17f, 0.24f, Swatch.Yellow, 0.86f);
            // The bed with its tool boxes.
            Box(b, 0f, 0.66f, -1.5f, 2.1f, 0.3f, 3.3f, Swatch.White);
            Box(b, 0f, 0.96f, -0.25f, 2.1f, 0.62f, 0.6f, Swatch.Orange);
            for (int side = -1; side <= 1; side += 2)
            {
                Box(b, side * 0.94f, 1.12f, -1.75f, 0.24f, 0.36f, 2.4f, Swatch.White);
                for (int i = 0; i < 6; i++) Box(b, side * 1.065f, 1.16f, -2.75f + i * 0.4f, 0.012f, 0.24f, 0.2f, i % 2 == 0 ? Swatch.Orange : Swatch.TrimDark);
            }
            PixelText.Write(b, "TOW", new Vector3(1.012f, 1.02f, 0.98f), Vector3.forward, Vector3.up, 0.34f, (int)Swatch.White);
            PixelText.Write(b, "TOW", new Vector3(-1.012f, 1.02f, 0.98f), Vector3.back, Vector3.up, 0.34f, (int)Swatch.White);
            // The crane: two arms that meet above the end of the bed, a winch and the hook on its cable.
            Box(b, 0f, 0.96f, -1.2f, 0.7f, 0.4f, 0.5f, Swatch.TrimDark);
            Pipe(b, new Vector3(-0.42f, 1.2f, -1.2f), new Vector3(0.42f, 1.2f, -1.2f), 0.2f, 0.2f, Swatch.Metal);
            for (int side = -1; side <= 1; side += 2)
            {
                Pipe(b, new Vector3(side * 0.62f, 0.96f, -1.05f), new Vector3(side * 0.1f, 2.34f, -3.45f), 0.09f, 0.07f, Swatch.Yellow, 6);
                Pipe(b, new Vector3(side * 0.62f, 0.96f, -2.6f), new Vector3(side * 0.2f, 2.04f, -2.9f), 0.06f, 0.06f, Swatch.TrimDark, 6);
            }
            Pipe(b, new Vector3(-0.16f, 2.36f, -3.5f), new Vector3(0.16f, 2.36f, -3.5f), 0.12f, 0.12f, Swatch.TrimDark);
            Pipe(b, new Vector3(0f, 1.36f, -1.3f), new Vector3(0f, 2.44f, -3.5f), 0.022f, 0.022f, Swatch.Metal, 4);
            Pipe(b, new Vector3(0f, 2.36f, -3.62f), new Vector3(0f, 0.86f, -3.72f), 0.022f, 0.022f, Swatch.Metal, 4);
            Box(b, 0f, 0.66f, -3.74f, 0.5f, 0.2f, 0.16f, Swatch.TrimDark);
            Pipe(b, new Vector3(-0.72f, 0.6f, -3.78f), new Vector3(0.72f, 0.6f, -3.78f), 0.07f, 0.07f, Swatch.Yellow, 6);
            return b.Build("V_TowTruck");
        }

        private static Mesh TowTruckWheel()
        {
            ChunkBuilder b = new ChunkBuilder();
            Pipe(b, new Vector3(-0.17f, 0f, 0f), new Vector3(0.17f, 0f, 0f), TowWheel, TowWheel, Swatch.Tyre, 12);
            for (int side = -1; side <= 1; side += 2)
            {
                Pipe(b, new Vector3(side * 0.16f, 0f, 0f), new Vector3(side * 0.185f, 0f, 0f), 0.27f, 0.25f, Swatch.Metal, 8);
                for (int i = 0; i < 4; i++)
                {
                    float a = i * Mathf.PI * 0.5f;
                    Box(b, side * 0.19f, Mathf.Sin(a) * 0.15f - 0.03f, Mathf.Cos(a) * 0.15f, 0.02f, 0.06f, 0.06f, Swatch.TrimDark);
                }
            }
            return b.Build("V_TowWheel");
        }
    }
}
