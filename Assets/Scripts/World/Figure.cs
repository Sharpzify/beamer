using System.Collections.Generic;
using UnityEngine;

namespace Beamer.World
{
    /// <summary>What a person looks like: numbers into the lists of <see cref="Figure"/>.</summary>
    public struct Look
    {
        public int Skin, Hair, HairColor, Shirt, Trousers, Extra;
        /// <summary>0 for everybody, 1 police, 2 SWAT.</summary>
        public int Uniform;
    }

    /// <summary>
    /// A blocky person of six stiff parts: body, head, arms and legs. The driver, the officers and the mugshot are all made of it.
    /// The feet are at the origin, and it looks along +z. When it gets hit it falls apart into a ragdoll.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // only a material that is made again when it is gone, and constants
    public sealed class Figure : MonoBehaviour
    {
        public static readonly string[] Hairs = { "Bald", "Short", "Spiky", "Long", "Bun", "Mohawk", "Curly", "Cap", "Beanie", "Racing helmet" };
        public static readonly string[] Extras = { "Nothing", "Glasses", "Shades", "Moustache", "Beard", "Shades and beard" };
        public const int Skins = 6, HairColors = 8, Shirts = 10, TrouserColors = 5;
        public const float Shoulder = 1.38f, Height = 1.76f;
        private const int HairAt = 6, ShirtAt = 14, TrousersAt = 24, Navy = 29, Badge = 30, Dark = 31;

        private static readonly Color32[] Colors =
        {
            Rgb(0xf6d3b3), Rgb(0xe9b88f), Rgb(0xcf9468), Rgb(0xa86f45), Rgb(0x7b4c2d), Rgb(0x54331f),
            Rgb(0x2a2422), Rgb(0x553522), Rgb(0x946034), Rgb(0xe0b45c), Rgb(0xb8451f), Rgb(0xb9bcc2), Rgb(0xe65fa6), Rgb(0x3a8fe0),
            Rgb(0xd8392f), Rgb(0xf08a24), Rgb(0xf5c93a), Rgb(0x3fa45b), Rgb(0x2aa7a0), Rgb(0x2f6fd6), Rgb(0x7c4bc4), Rgb(0xf07fb0), Rgb(0xf2f3f5), Rgb(0x2b2f36),
            Rgb(0x35517c), Rgb(0xb59a6b), Rgb(0x23262b), Rgb(0x6a717c), Rgb(0x566338),
            Rgb(0x24407c), Rgb(0xf0b93a), Rgb(0x17181b)
        };

        private static Material material;
        private static Texture2D colors;
        public Transform Body { get; private set; }
        public Transform Head { get; private set; }
        public Transform ArmL { get; private set; }
        public Transform ArmR { get; private set; }
        public Transform LegL { get; private set; }
        public Transform LegR { get; private set; }
        public bool Limp { get; private set; }
        public Rigidbody BodyRigid { get; private set; }
        private readonly List<Mesh> meshes = new List<Mesh>();

        private static Color32 Rgb(int hex) => new Color32((byte)(hex >> 16), (byte)(hex >> 8), (byte)hex, 255);
        public static Color SkinColor(int i) => Colors[i];
        public static Color HairColor(int i) => Colors[HairAt + i];
        public static Color ShirtColor(int i) => Colors[ShirtAt + i];
        public static Color TrouserColor(int i) => Colors[TrousersAt + i];

        private static Material Material
        {
            get
            {
                if (material != null) return material;
                colors = new Texture2D(32, 8, TextureFormat.RGBA32, false) { name = "Figure Colors", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                Color32[] pixels = new Color32[32 * 8];
                for (int i = 0; i < pixels.Length; i++) pixels[i] = Colors[i % 32];
                colors.SetPixels32(pixels);
                colors.Apply(false, true);
                material = new Material(CityKit.LoadMaterial("Trim")) { name = "Figure" };
                material.SetTexture("_BaseMap", colors);
                material.SetColor("_BaseColor", Color.white);
                material.SetFloat("_Smoothness", 0.12f);
                material.SetFloat("_Metallic", 0f);
                return material;
            }
        }

        public static Look Officer(bool swat) => new Look
        {
            Skin = Random.Range(0, Skins), Hair = swat ? 9 : 7, HairColor = Random.Range(0, 6), Uniform = swat ? 2 : 1,
            Extra = swat ? 2 : Random.Range(0, Extras.Length)
        };

        public static Look Anybody() => new Look
        {
            Skin = Random.Range(0, Skins), Hair = Random.Range(0, Hairs.Length), HairColor = Random.Range(0, HairColors),
            Shirt = Random.Range(0, Shirts), Trousers = Random.Range(0, TrouserColors), Extra = Random.Range(0, Extras.Length)
        };

        public static Figure Create(Look look, Transform parent, bool legs = true)
        {
            GameObject go = new GameObject("Figure");
            go.transform.SetParent(parent, false);
            Figure figure = go.AddComponent<Figure>();
            int shirt = look.Uniform == 1 ? Navy : look.Uniform == 2 ? Dark : ShirtAt + look.Shirt;
            int trousers = look.Uniform > 0 ? Dark : TrousersAt + look.Trousers;

            ChunkBuilder body = new ChunkBuilder();
            Block(body, new Vector3(0f, 0f, 0f), new Vector2(0.36f, 0.22f), new Vector2(0.37f, 0.22f), 0.1f, trousers);
            Block(body, new Vector3(0f, 0.1f, 0f), new Vector2(0.37f, 0.23f), new Vector2(0.45f, 0.26f), 0.4f, shirt);
            Block(body, new Vector3(0f, 0.5f, 0f), new Vector2(0.45f, 0.26f), new Vector2(0.2f, 0.17f), 0.07f, shirt);
            if (look.Uniform == 1)
            {
                Block(body, new Vector3(-0.11f, 0.36f, 0.125f), new Vector2(0.07f, 0.03f), new Vector2(0.07f, 0.03f), 0.08f, Badge);
                Block(body, new Vector3(0f, 0.09f, 0f), new Vector2(0.4f, 0.26f), new Vector2(0.4f, 0.26f), 0.05f, Dark);
            }
            if (look.Uniform == 2)
            {
                Block(body, new Vector3(0f, 0.13f, 0f), new Vector2(0.44f, 0.34f), new Vector2(0.48f, 0.34f), 0.34f, Navy);
                Block(body, new Vector3(0f, 0.34f, 0.165f), new Vector2(0.26f, 0.02f), new Vector2(0.26f, 0.02f), 0.07f, ShirtAt + 8);
            }
            figure.Body = figure.Part("Body", body, go.transform, new Vector3(0f, 0.86f, 0f));
            figure.Head = figure.Part("Head", HeadOf(look), figure.Body, new Vector3(0f, 0.57f, 0f));
            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? -1f : 1f;
                ChunkBuilder arm = new ChunkBuilder();
                Block(arm, new Vector3(0f, -0.24f, 0f), new Vector2(0.115f, 0.125f), new Vector2(0.14f, 0.15f), 0.29f, shirt);
                Block(arm, new Vector3(0f, -0.5f, 0f), new Vector2(0.09f, 0.1f), new Vector2(0.105f, 0.115f), 0.26f, look.Uniform > 0 ? shirt : look.Skin);
                Block(arm, new Vector3(0f, -0.6f, 0f), new Vector2(0.1f, 0.1f), new Vector2(0.11f, 0.11f), 0.1f, look.Uniform == 2 ? Dark : look.Skin);
                Transform made = figure.Part(i == 0 ? "Arm L" : "Arm R", arm, figure.Body, new Vector3(side * 0.29f, 0.51f, 0f));
                if (i == 0) figure.ArmL = made; else figure.ArmR = made;
                if (!legs) continue;
                ChunkBuilder leg = new ChunkBuilder();
                Block(leg, new Vector3(0f, -0.78f, 0f), new Vector2(0.13f, 0.14f), new Vector2(0.17f, 0.19f), 0.8f, trousers);
                Block(leg, new Vector3(0f, -0.86f, 0.03f), new Vector2(0.15f, 0.27f), new Vector2(0.14f, 0.22f), 0.09f, Dark);
                made = figure.Part(i == 0 ? "Leg L" : "Leg R", leg, figure.Body, new Vector3(side * 0.1f, 0f, 0f));
                if (i == 0) figure.LegL = made; else figure.LegR = made;
            }
            return figure;
        }

        private Transform Part(string title, ChunkBuilder shape, Transform parent, Vector3 at)
        {
            GameObject go = new GameObject(title);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            Mesh mesh = shape.Build("Figure " + title);
            meshes.Add(mesh);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = Material;
            return go.transform;
        }

        private static ChunkBuilder HeadOf(Look look)
        {
            ChunkBuilder head = new ChunkBuilder();
            int hair = HairAt + look.HairColor, skin = look.Skin;
            Block(head, new Vector3(0f, -0.03f, 0f), new Vector2(0.12f, 0.12f), new Vector2(0.12f, 0.12f), 0.08f, skin);
            Block(head, new Vector3(0f, 0.03f, 0f), new Vector2(0.2f, 0.21f), new Vector2(0.25f, 0.25f), 0.08f, skin);
            Block(head, new Vector3(0f, 0.11f, 0f), new Vector2(0.25f, 0.25f), new Vector2(0.24f, 0.24f), 0.17f, skin);
            Block(head, new Vector3(0f, 0.12f, 0.13f), new Vector2(0.045f, 0.05f), new Vector2(0.03f, 0.02f), 0.06f, skin); // nose
            for (int side = -1; side <= 1; side += 2)
            {
                Block(head, new Vector3(side * 0.06f, 0.17f, 0.122f), new Vector2(0.036f, 0.012f), new Vector2(0.036f, 0.012f), 0.042f, Dark);
                Block(head, new Vector3(side * 0.06f, 0.225f, 0.122f), new Vector2(0.06f, 0.016f), new Vector2(0.06f, 0.016f), 0.014f, look.Hair == 0 ? HairAt : hair);
            }
            Block(head, new Vector3(0f, 0.078f, 0.118f), new Vector2(0.08f, 0.012f), new Vector2(0.09f, 0.012f), 0.012f, HairAt + 1); // mouth

            bool shades = look.Extra == 2 || look.Extra == 5;
            if (look.Extra == 1 || shades)
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 at = new Vector3(side * 0.062f, 0.155f, 0.134f);
                    if (shades) Block(head, at, new Vector2(0.1f, 0.016f), new Vector2(0.11f, 0.016f), 0.065f, Dark);
                    else
                    {
                        Block(head, at, new Vector2(0.1f, 0.014f), new Vector2(0.1f, 0.014f), 0.012f, Dark);
                        Block(head, at + Vector3.up * 0.06f, new Vector2(0.1f, 0.014f), new Vector2(0.1f, 0.014f), 0.012f, Dark);
                        for (int e = -1; e <= 1; e += 2) Block(head, at + new Vector3(e * 0.046f, 0f, 0f), new Vector2(0.01f, 0.014f), new Vector2(0.01f, 0.014f), 0.07f, Dark);
                    }
                    Block(head, new Vector3(side * 0.13f, 0.195f, 0.05f), new Vector2(0.012f, 0.17f), new Vector2(0.012f, 0.17f), 0.016f, Dark);
                }
            if (look.Extra == 3) Block(head, new Vector3(0f, 0.093f, 0.128f), new Vector2(0.14f, 0.03f), new Vector2(0.09f, 0.03f), 0.028f, hair);
            if (look.Extra >= 4)
            {
                Block(head, new Vector3(0f, -0.01f, 0.06f), new Vector2(0.16f, 0.13f), new Vector2(0.24f, 0.16f), 0.08f, hair);
                Block(head, new Vector3(0f, 0.093f, 0.128f), new Vector2(0.15f, 0.03f), new Vector2(0.1f, 0.03f), 0.026f, hair);
                for (int side = -1; side <= 1; side += 2) Block(head, new Vector3(side * 0.118f, 0.06f, 0.06f), new Vector2(0.02f, 0.13f), new Vector2(0.02f, 0.09f), 0.12f, hair);
            }

            const float top = 0.28f;
            switch (look.Hair)
            {
                case 1: Cover(head, hair, 0.035f, 0.13f); break;
                case 2:
                    Cover(head, hair, 0.02f, 0.15f);
                    for (int x = -1; x <= 1; x++)
                        for (int z = -1; z <= 1; z++) Block(head, new Vector3(x * 0.075f, top + 0.01f, z * 0.075f), new Vector2(0.075f, 0.075f), new Vector2(0.012f, 0.012f), 0.07f, hair);
                    break;
                case 3:
                    Cover(head, hair, 0.035f, 0.02f);
                    Block(head, new Vector3(0f, -0.13f, -0.115f), new Vector2(0.24f, 0.05f), new Vector2(0.28f, 0.08f), 0.3f, hair);
                    break;
                case 4:
                    Cover(head, hair, 0.03f, 0.1f);
                    Block(head, new Vector3(0f, 0.22f, -0.17f), new Vector2(0.09f, 0.08f), new Vector2(0.12f, 0.11f), 0.05f, hair);
                    Block(head, new Vector3(0f, 0.27f, -0.17f), new Vector2(0.12f, 0.11f), new Vector2(0.07f, 0.06f), 0.05f, hair);
                    break;
                case 5:
                    for (int i = 0; i < 4; i++) Block(head, new Vector3(0f, top - 0.02f - i * i * 0.012f, 0.09f - i * 0.065f), new Vector2(0.05f, 0.07f), new Vector2(0.025f, 0.05f), 0.11f, hair);
                    break;
                case 6:
                    Block(head, new Vector3(0f, 0.14f, -0.03f), new Vector2(0.33f, 0.27f), new Vector2(0.37f, 0.33f), 0.1f, hair);
                    Block(head, new Vector3(0f, 0.24f, -0.015f), new Vector2(0.37f, 0.33f), new Vector2(0.24f, 0.22f), 0.11f, hair);
                    break;
                case 7:
                {
                    int cloth = look.Uniform == 1 ? Navy : ShirtAt + look.Shirt;
                    Under(head, hair, 0.09f);
                    if (look.Uniform == 1)
                    {
                        // A dark band, a wide flat top and a short peak.
                        Block(head, new Vector3(0f, 0.234f, -0.003f), new Vector2(0.296f, 0.306f), new Vector2(0.3f, 0.31f), 0.042f, Dark);
                        Block(head, new Vector3(0f, 0.276f, 0f), new Vector2(0.3f, 0.31f), new Vector2(0.37f, 0.37f), 0.05f, cloth);
                        Block(head, new Vector3(0f, 0.326f, 0f), new Vector2(0.37f, 0.37f), new Vector2(0.29f, 0.29f), 0.028f, cloth);
                        Block(head, new Vector3(0f, 0.228f, 0.19f), new Vector2(0.25f, 0.13f), new Vector2(0.24f, 0.12f), 0.016f, Dark);
                        Block(head, new Vector3(0f, 0.262f, 0.166f), new Vector2(0.05f, 0.025f), new Vector2(0.055f, 0.03f), 0.045f, Badge);
                        break;
                    }
                    Block(head, new Vector3(0f, 0.234f, -0.003f), new Vector2(0.296f, 0.306f), new Vector2(0.29f, 0.3f), 0.06f, cloth);
                    Block(head, new Vector3(0f, 0.294f, -0.003f), new Vector2(0.29f, 0.3f), new Vector2(0.23f, 0.235f), 0.038f, cloth);
                    Block(head, new Vector3(0f, 0.332f, -0.003f), new Vector2(0.23f, 0.235f), new Vector2(0.11f, 0.11f), 0.02f, cloth);
                    Block(head, new Vector3(0f, 0.351f, -0.003f), new Vector2(0.036f, 0.036f), new Vector2(0.03f, 0.03f), 0.012f, cloth);
                    Block(head, new Vector3(0f, 0.23f, 0.21f), new Vector2(0.25f, 0.17f), new Vector2(0.24f, 0.16f), 0.018f, cloth);
                    break;
                }
                case 8:
                    Under(head, hair, 0.09f);
                    Block(head, new Vector3(0f, 0.234f, -0.003f), new Vector2(0.31f, 0.32f), new Vector2(0.31f, 0.32f), 0.05f, ShirtAt + (look.Shirt + 8) % Shirts);
                    Block(head, new Vector3(0f, 0.284f, -0.003f), new Vector2(0.296f, 0.306f), new Vector2(0.26f, 0.265f), 0.05f, ShirtAt + look.Shirt);
                    Block(head, new Vector3(0f, 0.334f, -0.003f), new Vector2(0.26f, 0.265f), new Vector2(0.13f, 0.13f), 0.04f, ShirtAt + look.Shirt);
                    break;
                case 9:
                {
                    int shell = look.Uniform == 2 ? Dark : ShirtAt + look.Shirt;
                    Block(head, new Vector3(0f, 0.22f, 0f), new Vector2(0.31f, 0.32f), new Vector2(0.31f, 0.32f), 0.05f, shell);
                    Block(head, new Vector3(0f, 0.27f, 0f), new Vector2(0.31f, 0.32f), new Vector2(0.18f, 0.18f), 0.08f, shell);
                    Block(head, new Vector3(0f, 0.02f, -0.06f), new Vector2(0.29f, 0.19f), new Vector2(0.31f, 0.2f), 0.2f, shell);
                    if (look.Uniform == 2) break;
                    Block(head, new Vector3(0f, 0.0f, 0.02f), new Vector2(0.27f, 0.29f), new Vector2(0.31f, 0.32f), 0.09f, shell);
                    Block(head, new Vector3(0f, 0.275f, 0.0f), new Vector2(0.06f, 0.325f), new Vector2(0.05f, 0.185f), 0.08f, ShirtAt + (look.Shirt == 8 ? 0 : 8)); // racing stripe
                    break;
                }
            }
            return head;
        }

        /// <summary>Hair over the top, the back and the sides, down to a height.</summary>
        private static void Cover(ChunkBuilder head, int hair, float thick, float down, float top = 0.27f)
        {
            Block(head, new Vector3(0f, top, -0.005f), new Vector2(0.275f, 0.28f), new Vector2(0.2f, 0.2f), 0.02f + thick, hair);
            Block(head, new Vector3(0f, down, -0.12f), new Vector2(0.24f, 0.05f), new Vector2(0.275f, 0.05f), top - down, hair);
            for (int side = -1; side <= 1; side += 2) Block(head, new Vector3(side * 0.127f, down + 0.04f, -0.04f), new Vector2(0.022f, 0.16f), new Vector2(0.022f, 0.2f), top - down - 0.04f, hair);
        }

        /// <summary>What shows of the hair under a hat: the back and the sides, ending inside the hat.</summary>
        private static void Under(ChunkBuilder head, int hair, float down)
        {
            const float top = 0.25f;
            Block(head, new Vector3(0f, down, -0.125f), new Vector2(0.23f, 0.03f), new Vector2(0.262f, 0.034f), top - down, hair);
            for (int side = -1; side <= 1; side += 2) Block(head, new Vector3(side * 0.126f, down + 0.05f, -0.055f), new Vector2(0.018f, 0.13f), new Vector2(0.022f, 0.16f), top - down - 0.05f, hair);
        }

        /// <summary>A box whose top may be smaller than its bottom. <paramref name="at"/> is the middle of the bottom.</summary>
        internal static void Block(ChunkBuilder b, Vector3 at, Vector2 bottom, Vector2 top, float height, int color)
        {
            Vector3 P(Vector2 size, float x, float z, float y) => at + new Vector3(size.x * 0.5f * x, y, size.y * 0.5f * z);
            Vector3 a0 = P(bottom, -1, -1, 0), b0 = P(bottom, -1, 1, 0), c0 = P(bottom, 1, 1, 0), d0 = P(bottom, 1, -1, 0);
            Vector3 a1 = P(top, -1, -1, height), b1 = P(top, -1, 1, height), c1 = P(top, 1, 1, height), d1 = P(top, 1, -1, height);
            Swatch s = (Swatch)color;
            b.Quad(a1, b1, c1, d1, s);
            b.Quad(a0, d0, c0, b0, s);
            b.Quad(a0, a1, d1, d0, s);
            b.Quad(c0, c1, b1, b0, s);
            b.Quad(b0, b1, a1, a0, s);
            b.Quad(d0, d1, c1, c0, s);
        }

        /// <summary>Puts something dark in the right hand.</summary>
        public void GiveGun(bool rifle)
        {
            ChunkBuilder gun = new ChunkBuilder();
            // The arm hangs down, so "forward" for the gun is further down the arm.
            Block(gun, new Vector3(0f, -0.74f, 0.05f), new Vector2(0.035f, 0.05f), new Vector2(0.035f, 0.05f), 0.2f, Dark);
            Block(gun, new Vector3(0f, -0.62f, -0.01f), new Vector2(0.03f, 0.1f), new Vector2(0.03f, 0.1f), 0.06f, Dark);
            if (rifle)
            {
                Block(gun, new Vector3(0f, -0.98f, 0.05f), new Vector2(0.03f, 0.03f), new Vector2(0.04f, 0.05f), 0.3f, Dark);
                Block(gun, new Vector3(0f, -0.56f, 0.05f), new Vector2(0.05f, 0.07f), new Vector2(0.05f, 0.09f), 0.26f, Dark);
            }
            Part("Gun", gun, ArmR, Vector3.zero);
        }

        // ---- moving ----

        /// <summary>Arms and legs swing; 0 stands still.</summary>
        public void Walk(float phase, float amount)
        {
            if (Limp) return;
            float swing = Mathf.Sin(phase) * 42f * amount;
            if (LegL != null) LegL.localRotation = Quaternion.Euler(swing, 0f, 0f);
            if (LegR != null) LegR.localRotation = Quaternion.Euler(-swing, 0f, 0f);
            ArmL.localRotation = Quaternion.Euler(-swing * 0.8f, 0f, -4f);
            ArmR.localRotation = Quaternion.Euler(swing * 0.8f, 0f, 4f);
            Body.localPosition = new Vector3(0f, 0.86f + Mathf.Abs(Mathf.Cos(phase)) * 0.04f * amount - 0.03f * amount, 0f);
            Body.localRotation = Quaternion.Euler(7f * amount, 0f, 0f);
        }

        /// <summary>0 stands, 1 sits in a car. In between: a leg goes first, the head ducks.</summary>
        public void Sit(float amount)
        {
            if (Limp) return;
            float bend = Mathf.Sin(amount * Mathf.PI);
            if (LegL != null) LegL.localRotation = Quaternion.Euler(-84f * Mathf.Clamp01(amount * 1.5f), 0f, 0f);
            if (LegR != null) LegR.localRotation = Quaternion.Euler(-84f * Mathf.Clamp01(amount * 1.5f - 0.5f), 0f, 0f);
            ArmL.localRotation = Quaternion.Euler(-70f * amount - 25f * bend, 0f, -4f - 20f * bend);
            ArmR.localRotation = Quaternion.Euler(-70f * amount - 45f * bend, 0f, 4f + 12f * bend);
            Body.localPosition = new Vector3(0f, 0.86f, 0f);
            Body.localRotation = Quaternion.Euler(24f * bend, 0f, 0f);
            Head.localRotation = Quaternion.Euler(20f * bend, 0f, 0f);
        }

        /// <summary>Stands around: breathes and looks about.</summary>
        public void Idle(float time)
        {
            if (Limp) return;
            float breath = Mathf.Sin(time * 2.1f);
            ArmL.localRotation = Quaternion.Euler(breath * 2f, 0f, -5f - breath);
            ArmR.localRotation = Quaternion.Euler(-breath * 2f, 0f, 5f + breath);
            Body.localPosition = new Vector3(0f, 0.86f + breath * 0.004f, 0f);
            Head.localRotation = Quaternion.Euler(breath * 1.5f, Mathf.Sin(time * 0.53f) * Mathf.Abs(Mathf.Sin(time * 0.21f)) * 38f, 0f);
        }

        /// <summary>From now on physics moves every part; they hang together by joints.</summary>
        public void GoLimp(Vector3 velocity, Vector3 spin)
        {
            if (Limp) return;
            Limp = true;
            Transform[] parts = { Body, Head, ArmL, ArmR, LegL, LegR };
            float[] weights = { 34f, 6f, 5f, 5f, 11f, 11f };
            for (int i = 0; i < parts.Length; i++)
            {
                Transform part = parts[i];
                if (part == null) continue;
                part.gameObject.layer = CityBuilder.PropLayer;
                BoxCollider box = part.gameObject.AddComponent<BoxCollider>();
                box.size *= 0.86f; // so neighbours do not push each other away
                Rigidbody body = part.gameObject.AddComponent<Rigidbody>();
                body.mass = weights[i];
                body.linearDamping = 0.08f;
                body.angularDamping = 0.6f;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                body.linearVelocity = velocity * Random.Range(0.92f, 1.08f);
                body.angularVelocity = spin + Random.insideUnitSphere * 3f;
                body.maxAngularVelocity = 18f;
                if (i == 0) { BodyRigid = body; continue; }
                CharacterJoint joint = part.gameObject.AddComponent<CharacterJoint>();
                joint.connectedBody = BodyRigid;
                joint.anchor = Vector3.zero;
                joint.axis = Vector3.right;
                joint.swingAxis = Vector3.forward;
                bool head = i == 1;
                joint.lowTwistLimit = new SoftJointLimit { limit = head ? -35f : -85f };
                joint.highTwistLimit = new SoftJointLimit { limit = head ? 35f : 75f };
                joint.swing1Limit = new SoftJointLimit { limit = head ? 25f : 60f };
                joint.swing2Limit = new SoftJointLimit { limit = 20f };
                joint.enableProjection = true;
            }
            foreach (Transform part in parts) if (part != null) part.SetParent(transform, true);
        }

        /// <summary>The car that hit it should not bump over it again and again.</summary>
        public void PassThrough(GameObject other)
        {
            foreach (Collider mine in GetComponentsInChildren<Collider>())
                foreach (Collider theirs in other.GetComponentsInChildren<Collider>(true)) UnityEngine.Physics.IgnoreCollision(mine, theirs);
        }

        private void OnDestroy() { foreach (Mesh mesh in meshes) Destroy(mesh); }
    }
}
