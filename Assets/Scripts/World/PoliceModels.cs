using UnityEngine;

namespace Beamer.World
{
    /// <summary>Patrol cars and vans are repainted traffic cars; the helicopter and the spike strip are put together here.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // only shared meshes that are made again when they are gone
    public static class PoliceModels
    {
        private static Mesh car, van, chopper, rotor, spikes;
        /// <summary>Where the lamps on the roof are; the left one is mirrored.</summary>
        public static Vector3 CarLamp { get; private set; }
        public static Vector3 VanLamp { get; private set; }

        public static Mesh Car { get { if (car == null) { car = Paint("C_Sedan", false, out Vector3 lamp); CarLamp = lamp; } return car; } }
        public static Mesh Van { get { if (van == null) { van = Paint("C_Van", true, out Vector3 lamp); VanLamp = lamp; } return van; } }
        public static Mesh Chopper => chopper != null ? chopper : chopper = BuildChopper();
        public static Mesh Rotor => rotor != null ? rotor : rotor = BuildRotor();
        public static Mesh Spikes => spikes != null ? spikes : spikes = BuildSpikes();

        private static Mesh Paint(string model, bool swat, out Vector3 lamp)
        {
            Mesh source = CityKit.Get(model);
            Vector3[] v = source.vertices;
            Vector2[] u = source.uv;
            int[] t = source.triangles;
            Bounds size = source.bounds;
            ChunkBuilder b = new ChunkBuilder();
            float roofZ = 0f, side = 0f;
            int roof = 0;
            foreach (Vector3 p in v)
            {
                if (p.y > size.max.y - 0.06f) { roofZ += p.z; roof++; }
                if (Mathf.Abs(p.z) < 1.1f && p.y > 0.45f && p.y < 0.85f) side = Mathf.Max(side, Mathf.Abs(p.x));
            }
            roofZ /= Mathf.Max(1, roof);
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 p = v[t[i]], q = v[t[i + 1]], r = v[t[i + 2]], middle = (p + q + r) / 3f;
                Vector2 uv = u[t[i]];
                int swatch = Mathf.FloorToInt(uv.x * 32f) + 32 * Mathf.FloorToInt(uv.y * 8f);
                if (swatch % 32 == (int)Swatch.CarPaint)
                    swatch = (int)(swat ? Swatch.Black : Mathf.Abs(middle.z) < 1.05f || middle.y > size.max.y - 0.2f ? Swatch.White : Swatch.Black);
                b.Triangle(p, q, r, (Swatch)swatch);
            }
            float top = size.max.y;
            lamp = new Vector3(0.36f, top + 0.09f, roofZ + (swat ? 0.9f : 0.1f));
            Figure.Block(b, new Vector3(0f, top - 0.02f, lamp.z), new Vector2(1.16f, 0.24f), new Vector2(1.16f, 0.24f), 0.05f, (int)Swatch.TrimDark);
            Figure.Block(b, new Vector3(-0.32f, top + 0.03f, lamp.z), new Vector2(0.48f, 0.2f), new Vector2(0.42f, 0.14f), 0.11f, (int)Swatch.Red);
            Figure.Block(b, new Vector3(0.32f, top + 0.03f, lamp.z), new Vector2(0.48f, 0.2f), new Vector2(0.42f, 0.14f), 0.11f, (int)Swatch.Blue);
            string word = swat ? "SWAT" : "POLICE";
            float high = swat ? 0.4f : 0.2f, at = swat ? 1.05f : 0.62f, z = swat ? -0.5f : -0.05f;
            int ink = (int)(swat ? Swatch.White : Swatch.Blue);
            if (swat) { side = 0f; foreach (Vector3 p in v) if (p.y > 0.8f && p.y < 1.3f && p.z < 0.3f) side = Mathf.Max(side, Mathf.Abs(p.x)); }
            PixelText.Write(b, word, new Vector3(side + 0.015f, at, z), Vector3.forward, Vector3.up, high, ink);
            PixelText.Write(b, word, new Vector3(-side - 0.015f, at, z), Vector3.back, Vector3.up, high, ink);
            // A push bar in front.
            float nose = size.max.z;
            for (int s = -1; s <= 1; s += 2) Figure.Block(b, new Vector3(s * 0.38f, 0.3f, nose + 0.06f), new Vector2(0.09f, 0.12f), new Vector2(0.09f, 0.12f), 0.46f, (int)Swatch.TrimDark);
            Figure.Block(b, new Vector3(0f, 0.42f, nose + 0.1f), new Vector2(1.2f, 0.08f), new Vector2(1.2f, 0.08f), 0.09f, (int)Swatch.TrimDark);
            Figure.Block(b, new Vector3(0f, 0.62f, nose + 0.1f), new Vector2(1.2f, 0.08f), new Vector2(1.2f, 0.08f), 0.09f, (int)Swatch.TrimDark);
            return b.Build(swat ? "SWAT Van" : "Police Car");
        }

        private static Mesh BuildChopper()
        {
            ChunkBuilder b = new ChunkBuilder();
            const int navy = (int)Swatch.Blue, white = (int)Swatch.White, glass = (int)Swatch.Glass, dark = (int)Swatch.TrimDark;
            Figure.Block(b, new Vector3(0f, 0f, 0f), new Vector2(1.5f, 3.4f), new Vector2(1.9f, 4f), 0.7f, navy);
            Figure.Block(b, new Vector3(0f, 0.7f, -0.3f), new Vector2(1.9f, 3.4f), new Vector2(1.5f, 2.6f), 0.9f, white);
            Figure.Block(b, new Vector3(0f, 0.5f, 1.75f), new Vector2(1.6f, 0.9f), new Vector2(1.3f, 0.3f), 0.95f, glass);
            Figure.Block(b, new Vector3(0f, 1.6f, -0.3f), new Vector2(0.7f, 1.5f), new Vector2(0.4f, 0.8f), 0.3f, navy);
            Figure.Block(b, new Vector3(0f, 1.9f, -0.3f), new Vector2(0.14f, 0.14f), new Vector2(0.14f, 0.14f), 0.3f, dark);
            // The tail gets thinner towards the end.
            for (int i = 0; i < 3; i++) Figure.Block(b, new Vector3(0f, 0.75f + i * 0.1f, -2.4f - i * 1.15f), new Vector2(0.55f - i * 0.12f, 1.2f), new Vector2(0.45f - i * 0.12f, 1.2f), 0.5f - i * 0.1f, i == 1 ? white : navy);
            Figure.Block(b, new Vector3(0f, 0.9f, -5.2f), new Vector2(0.14f, 0.8f), new Vector2(0.1f, 0.45f), 1.3f, white);
            for (int s = -1; s <= 1; s += 2)
            {
                Figure.Block(b, new Vector3(s * 1.0f, -0.62f, 0.1f), new Vector2(0.12f, 3.4f), new Vector2(0.12f, 3.6f), 0.1f, dark);
                for (int z = -1; z <= 1; z += 2) Figure.Block(b, new Vector3(s * 0.85f, -0.55f, z * 0.9f), new Vector2(0.1f, 0.1f), new Vector2(0.1f, 0.1f), 0.6f, dark);
            }
            PixelText.Write(b, "POLICE", new Vector3(0.97f, 0.98f, -0.4f), new Vector3(0f, 0f, 1f), new Vector3(-0.2f, 1f, 0f).normalized, 0.4f, navy);
            PixelText.Write(b, "POLICE", new Vector3(-0.97f, 0.98f, -0.4f), new Vector3(0f, 0f, -1f), new Vector3(0.2f, 1f, 0f).normalized, 0.4f, navy);
            return b.Build("Police Helicopter");
        }

        private static Mesh BuildRotor()
        {
            ChunkBuilder b = new ChunkBuilder();
            for (int i = 0; i < 2; i++)
            {
                Vector2 blade = i == 0 ? new Vector2(9.4f, 0.26f) : new Vector2(0.26f, 9.4f);
                Figure.Block(b, Vector3.zero, blade, blade, 0.05f, (int)Swatch.TrimDark);
            }
            return b.Build("Rotor");
        }

        private static Mesh BuildSpikes()
        {
            ChunkBuilder b = new ChunkBuilder();
            Figure.Block(b, Vector3.zero, new Vector2(6.4f, 0.7f), new Vector2(6.2f, 0.6f), 0.04f, (int)Swatch.Yellow);
            for (int i = 0; i < 22; i++)
                for (int k = -1; k <= 1; k += 2) Figure.Block(b, new Vector3(-3f + i * 0.286f, 0.04f, k * 0.16f), new Vector2(0.12f, 0.12f), new Vector2(0.01f, 0.01f), 0.17f, (int)Swatch.Metal);
            return b.Build("Spike Strip");
        }
    }
}
