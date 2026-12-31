using UnityEngine;

namespace Beamer.World
{
    /// <summary>
    /// The crash zone: three lanes to drive through. A jump over parked cars, a kicker into a crate wall, and giant bowling pins,
    /// with exploding barrels in between.
    /// </summary>
    public static partial class CityBuilder
    {
        /// <summary>The cars under the big jump.</summary>
        public static readonly Pose[] JunkCars =
        {
            Junk(2.7f), Junk(0f), Junk(-2.7f), Junk(-5.4f)
        };
        private static Pose Junk(float x) => new Pose(StuntLot + new Vector3(x, 0.04f, 14f), Quaternion.identity);

        private static void BuildStuntLot(ChunkBuilder chunk, Vector3 centre, Transform root)
        {
            chunk.Flat(centre.x, centre.z, 55f, 55f, 0.015f, Swatch.TrimDark);
            Vector3 At(float x, float z, float y = 0.03f) => centre + new Vector3(x, y, z);
            // Hazard stripes all around, and a painted lane for each attraction.
            for (int n = 0; n < 18; n++)
            {
                Swatch stripe = n % 2 == 0 ? Swatch.Orange : Swatch.White;
                float d = -25.5f + n * 3f;
                for (int side = -1; side <= 1; side += 2)
                {
                    chunk.Flat(centre.x + d, centre.z + side * 27f, 3f, 0.7f, 0.03f, stripe);
                    chunk.Flat(centre.x + side * 27f, centre.z + d, 0.7f, 3f, 0.03f, stripe);
                }
            }
            foreach (float z in new[] { 14f, -4f, -21f })
                for (int side = -1; side <= 1; side += 2)
                    for (float x = -24f; x < 25f; x += 4f) chunk.Flat(centre.x + x, centre.z + z + side * 4.4f, 2.2f, 0.16f, 0.03f, Swatch.Yellow);
            chunk.Flat(centre.x - 17.5f, centre.z - 4f, 8f, 7.6f, 0.025f, Swatch.Wood); // bowling lane
            for (int n = 0; n < 3; n++)
            {
                Chevron(chunk, At(22f - n * 1.7f, 14f));
                Chevron(chunk, At(16f - n * 1.7f, -21f));
                Chevron(chunk, At(7f - n * 1.7f, -4f));
            }

            // Lane 1: over the cars and down the other side.
            Ramp(root, At(16f, 14f, 0f), -90f, 10f, 7f, 2.5f);
            Ramp(root, At(-19.5f, 14f, 0f), 90f, 10f, 7f, 2.3f);

            // Lane 2: a kicker into a wall of crates, with a barrel on either side.
            Ramp(root, At(11f, -21f, 0f), -90f, 6f, 5f, 1.15f);
            for (int level = 0; level < 4; level++)
                for (int n = 0; n < 5; n++) Prop("P_Crate", At(-8f, -23.1f + n * 1.05f, level * 0.94f), 90f);
            Prop("P_Barrel", At(-8f, -17.2f, 0f), 0f);
            Prop("P_Barrel", At(-8f, -24.9f, 0f), 0f);
            Prop("P_Barrel", At(-10f, -21f, 0f), 0f);

            // Lane 3: ten pins. The pyramid stands next to it.
            for (int row = 0; row < 4; row++)
                for (int n = 0; n <= row; n++) Prop("P_Pin", At(-15f - row * 1.25f, -4f + (n - row * 0.5f) * 1.45f), 0f);
            for (int level = 0; level < 3; level++)
                for (int n = 0; n < 4 - level; n++) Prop("P_Crate", At(-14f, -14f + (n + level * 0.5f) * 1.05f, level * 0.94f), 90f);

            // Things that go bang.
            foreach (Vector2 spot in new[] { new Vector2(-23f, -4f), new Vector2(-23f, 5f), new Vector2(-21.8f, 5.6f), new Vector2(3f, 4.5f), new Vector2(4.1f, 5f), new Vector2(3.4f, 5.7f), new Vector2(20f, -11.5f), new Vector2(-24f, 22f) })
                Prop("P_Barrel", At(spot.x, spot.y, 0f), spot.x * 31f);
            // Tyre walls and cones around the lanes.
            for (int n = 0; n < 6; n++)
            {
                Prop("P_Tyres", At(-12f + n * 1.15f, 23.4f, 0f), n * 40f);
                Prop("P_Tyres", At(6f + n * 1.15f, 23.4f, 0f), n * 40f);
                Prop("P_Tyres", At(-24.6f, -13f + n * 1.15f, 0f), n * 40f);
            }
            for (int n = 0; n < 8; n++) Prop("P_Cone", At(12f - n * 3f, -12.5f + (n % 2) * 1.8f, 0f), 0f);
            for (int n = 0; n < 5; n++) Prop("P_Barrier", At(-19f + n * 9.5f, 26f, 0f), 0f);
        }

        /// <summary>An arrow head pointing west, the way all lanes are driven.</summary>
        private static void Chevron(ChunkBuilder chunk, Vector3 tip)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 a = tip, b = tip + new Vector3(1.3f, 0f, side * 1.5f), wide = Vector3.right * 0.6f;
                if (side > 0) chunk.Quad(a, b, b + wide, a + wide, Swatch.White); else chunk.Quad(a, a + wide, b + wide, b, Swatch.White);
            }
        }

        /// <summary>A solid ramp that stands on the ground: a curved, striped deck on closed walls. Yaw is the uphill direction, position its lower edge.</summary>
        private static void Ramp(Transform root, Vector3 position, float yaw, float length, float width, float height)
        {
            const int steps = 10;
            ChunkBuilder mesh = new ChunkBuilder();
            float half = width * 0.5f;
            // Starts flat and gets steeper, so the bumper rolls onto it instead of hitting an edge.
            Vector3 Deck(int n, float x) { float t = n / (float)steps; return new Vector3(x, 0.015f + height * (0.35f * t + 0.65f * t * t), t * length); }
            Vector3 Foot(int n, float x) => new Vector3(x, -0.1f, n / (float)steps * length);
            for (int n = 0; n < steps; n++)
            {
                mesh.Quad(Deck(n, -half), Deck(n + 1, -half), Deck(n + 1, half), Deck(n, half), n % 2 == 0 ? Swatch.Orange : Swatch.White);
                mesh.Quad(Foot(n, half), Deck(n, half), Deck(n + 1, half), Foot(n + 1, half), Swatch.Blue);
                mesh.Quad(Foot(n + 1, -half), Deck(n + 1, -half), Deck(n, -half), Foot(n, -half), Swatch.Blue);
            }
            // The high end: a wall with warning panels.
            for (int n = 0; n < 6; n++)
            {
                float a = -half + width * n / 6f, b = -half + width * (n + 1) / 6f;
                mesh.Quad(Foot(steps, b), Deck(steps, b), Deck(steps, a), Foot(steps, a), n % 2 == 0 ? Swatch.Yellow : Swatch.Black);
            }
            GameObject ramp = mesh.Spawn("Ramp", root, true, true);
            ramp.transform.SetPositionAndRotation(position, Yaw(yaw));
        }
    }

    /// <summary>Simple round props that are easier to describe in code than to model.</summary>
    public static class RoundMeshes
    {
        /// <summary>A blue sheet with white lines, both sides the same: the sign of a neighbor with a blueprint.</summary>
        private static Mesh Blueprint()
        {
            ChunkBuilder mesh = new ChunkBuilder();
            void Plate(float x0, float y0, float x1, float y1, float depth, Swatch color)
            {
                mesh.Quad(new Vector3(x0, y0, -depth), new Vector3(x0, y1, -depth), new Vector3(x1, y1, -depth), new Vector3(x1, y0, -depth), color);
                mesh.Quad(new Vector3(-x0, y0, depth), new Vector3(-x0, y1, depth), new Vector3(-x1, y1, depth), new Vector3(-x1, y0, depth), color);
            }
            Plate(-0.72f, -0.92f, 0.72f, 0.92f, 0.03f, Swatch.White);
            Plate(-0.63f, -0.83f, 0.63f, 0.83f, 0.05f, Swatch.Blue);
            // A little car seen from the side.
            Plate(-0.45f, -0.12f, 0.45f, 0.06f, 0.07f, Swatch.White);
            Plate(-0.24f, 0.06f, 0.2f, 0.24f, 0.07f, Swatch.White);
            Plate(-0.34f, -0.24f, -0.16f, -0.12f, 0.07f, Swatch.White);
            Plate(0.16f, -0.24f, 0.34f, -0.12f, 0.07f, Swatch.White);
            Plate(-0.45f, 0.5f, 0.45f, 0.56f, 0.07f, Swatch.White);
            Plate(-0.45f, -0.5f, 0.1f, -0.44f, 0.07f, Swatch.White);
            Plate(-0.45f, -0.65f, 0.3f, -0.59f, 0.07f, Swatch.White);
            return mesh.Build("M_Blueprint");
        }

        /// <summary>A white marker post with a red band, for the side of a highway.</summary>
        private static Mesh Marker()
        {
            ChunkBuilder mesh = new ChunkBuilder();
            void Part(float low, float high, Swatch color) => CityWall.Box(mesh, new Vector3(0f, (low + high) * 0.5f, 0f), new Vector3(0.15f, high - low, 0.15f), Quaternion.identity, color);
            Part(0f, 0.95f, Swatch.White);
            Part(0.95f, 1.13f, Swatch.Red);
            Part(1.13f, 1.27f, Swatch.White);
            return mesh.Build("P_Marker");
        }

        /// <summary>A golden padlock, both sides the same: the way into a locked city.</summary>
        private static Mesh Lock()
        {
            ChunkBuilder mesh = new ChunkBuilder();
            void Plate(float x0, float y0, float x1, float y1, float depth, Swatch color)
            {
                mesh.Quad(new Vector3(x0, y0, -depth), new Vector3(x0, y1, -depth), new Vector3(x1, y1, -depth), new Vector3(x1, y0, -depth), color);
                mesh.Quad(new Vector3(-x0, y0, depth), new Vector3(-x0, y1, depth), new Vector3(-x1, y1, depth), new Vector3(-x1, y0, depth), color);
                mesh.Quad(new Vector3(x0, y0, depth), new Vector3(x0, y1, depth), new Vector3(x0, y1, -depth), new Vector3(x0, y0, -depth), color);
                mesh.Quad(new Vector3(x1, y0, -depth), new Vector3(x1, y1, -depth), new Vector3(x1, y1, depth), new Vector3(x1, y0, depth), color);
                mesh.Quad(new Vector3(x0, y1, -depth), new Vector3(x0, y1, depth), new Vector3(x1, y1, depth), new Vector3(x1, y1, -depth), color);
            }
            Plate(-0.42f, 0.1f, -0.26f, 0.62f, 0.09f, Swatch.Metal);
            Plate(0.26f, 0.1f, 0.42f, 0.62f, 0.09f, Swatch.Metal);
            Plate(-0.42f, 0.56f, 0.42f, 0.74f, 0.09f, Swatch.Metal);
            Plate(-0.6f, -0.7f, 0.6f, 0.2f, 0.18f, Swatch.Yellow);
            Plate(-0.1f, -0.2f, 0.1f, 0f, 0.2f, Swatch.Black);
            Plate(-0.05f, -0.45f, 0.05f, -0.2f, 0.2f, Swatch.Black);
            return mesh.Build("M_Lock");
        }

        public static void Register()
        {
            CityKit.Add("M_Blueprint", Blueprint());
            CityKit.Add("M_Lock", Lock());
            CityKit.Add("P_Marker", Marker());
            MoreModels.Register();
            CityKit.Add("P_Barrel", Lathe("P_Barrel", 10, (0.4f, 0f, Swatch.Red), (0.42f, 0.04f, Swatch.Red), (0.42f, 0.4f, Swatch.White), (0.42f, 0.72f, Swatch.Red),
                (0.42f, 1.08f, Swatch.Red), (0.36f, 1.12f, Swatch.Metal), (0f, 1.09f, Swatch.Metal)));
            CityKit.Add("P_Pin", Lathe("P_Pin", 10, (0.2f, 0f, Swatch.White), (0.32f, 0.35f, Swatch.White), (0.34f, 0.6f, Swatch.White), (0.24f, 1f, Swatch.White),
                (0.13f, 1.28f, Swatch.Red), (0.13f, 1.4f, Swatch.White), (0.19f, 1.62f, Swatch.White), (0.13f, 1.8f, Swatch.White), (0f, 1.86f, Swatch.White)));
            CityKit.Add("P_Tyres", Lathe("P_Tyres", 10, (0.44f, 0f, Swatch.Tyre), (0.52f, 0.15f, Swatch.Tyre), (0.44f, 0.3f, Swatch.Tyre), (0.52f, 0.45f, Swatch.White), (0.44f, 0.6f, Swatch.Tyre),
                (0.52f, 0.75f, Swatch.Tyre), (0.44f, 0.9f, Swatch.Tyre), (0.24f, 0.9f, Swatch.Black), (0f, 0.7f, Swatch.Black)));
        }

        /// <summary>Turns an outline of radius, height and colour around the middle axis.</summary>
        private static Mesh Lathe(string name, int sides, params (float R, float Y, Swatch Color)[] outline)
        {
            ChunkBuilder mesh = new ChunkBuilder();
            Vector3 P(int ring, int n)
            {
                float a = n % sides * Mathf.PI * 2f / sides;
                return new Vector3(Mathf.Cos(a) * outline[ring].R, outline[ring].Y, Mathf.Sin(a) * outline[ring].R);
            }
            for (int ring = 0; ring + 1 < outline.Length; ring++)
                for (int n = 0; n < sides; n++)
                    if (outline[ring + 1].R <= 0f) mesh.Quad(P(ring, n), P(ring + 1, n), P(ring, n + 1), P(ring, n + 1), outline[ring].Color);
                    else mesh.Quad(P(ring, n), P(ring + 1, n), P(ring + 1, n + 1), P(ring, n + 1), outline[ring].Color);
            return mesh.Build(name);
        }
    }
}
