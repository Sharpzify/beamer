using System.Collections.Generic;
using UnityEngine;

namespace Beamer.World
{
    /// <summary>Colour columns in Resources/Textures/palette.png.</summary>
    public enum Swatch
    {
        Wall, Wall2, TrimLight, TrimDark, Glass, GlassLit, Roof, Accent, Concrete, Asphalt, White, Yellow, Grass, Leaf, Wood, Metal,
        Red, Orange, Sidewalk, CarPaint, Tyre, HeadLight, TailLight, Blue, Plaza, Dirt, Leaf2, Hub, GlassDark, Water, Green, Black,

        // Biome colours: 32 times the row, plus the column.
        Sand = 61, SandDark = 93, RedRock = 125, RedRockDark = 157, Ice = 189, Snow = 221, SnowShade = 253,
        Pine = 62, PineLight = 94, Moss = 126, MossDark = 158, Rock = 190, RockDark = 222, Bark = 254,
        Cactus = 63, CactusDark = 95, Gold = 127, Packed = 159, SignGreen = 191, Teal = 223, Adobe = 255,
        AsphaltDesertHalf = 41, AsphaltDesert = 73, AsphaltForestHalf = 105, AsphaltForest = 137, AsphaltSnowHalf = 169, AsphaltSnow = 201
    }

    /// <summary>Loads the Blender city kit and hands out meshes, recoloured by palette row.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // statics are reset by hand at start-up
    public static class CityKit
    {
        public const int Variants = 8;
        private static readonly Dictionary<string, Mesh> Meshes = new Dictionary<string, Mesh>();
        private static readonly Dictionary<(string, int), Mesh> Recoloured = new Dictionary<(string, int), Mesh>();
        public static Material Palette { get; private set; }
        private static Material fadePalette;
        /// <summary>Copies made for this session, so recolouring them never changes the project's files.</summary>
        public static Material[] PaletteMaterials => new[] { Palette, fadePalette };
        private static MaterialPropertyBlock fadeBlock;
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        /// <summary>Makes a city object see-through: 1 is solid, 0 is invisible.</summary>
        public static void Fade(Renderer view, float alpha)
        {
            if (alpha >= 1f)
            {
                view.sharedMaterial = Palette;
                view.SetPropertyBlock(null);
                bool shadow = view.gameObject.layer != CityBuilder.PropLayer || Beamer.Core.GameSettings.SmallShadows.Value == 1;
                view.shadowCastingMode = shadow ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
                return;
            }
            fadeBlock.SetColor(BaseColor, new Color(1f, 1f, 1f, Mathf.Clamp01(alpha)));
            view.sharedMaterial = fadePalette;
            view.SetPropertyBlock(fadeBlock);
            view.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        public static bool Load()
        {
            Meshes.Clear();
            Recoloured.Clear();
            Material plain = LoadMaterial("Palette"), fading = LoadMaterial("PaletteFade");
            Palette = plain != null ? new Material(plain) : null;
            fadePalette = fading != null ? new Material(fading) : null;
            fadeBlock = new MaterialPropertyBlock();
            GameObject kit = Resources.Load<GameObject>("City/CityKit");
            if (kit == null || Palette == null)
            {
                Debug.LogError("City kit is missing. Run the menu item Beamer > Set Up Materials and Graphics.");
                return false;
            }
            ChunkBuilder.Read.Clear();
            foreach (MeshFilter filter in kit.GetComponentsInChildren<MeshFilter>(true)) Meshes[filter.name] = filter.sharedMesh;
            GameObject wild = Resources.Load<GameObject>("City/WildKit");
            if (wild == null) { Debug.LogError("The wild kit is missing from Assets/Resources/City."); return false; }
            foreach (MeshFilter filter in wild.GetComponentsInChildren<MeshFilter>(true)) Meshes[filter.name] = filter.sharedMesh;
            Meshes["G_CurveLeft"] = Mirror(Meshes["G_Curve"]);
            RoundMeshes.Register();
            return true;
        }

        private static Mesh Mirror(Mesh mesh)
        {
            Mesh copy = Object.Instantiate(mesh);
            Vector3[] v = copy.vertices, n = copy.normals;
            for (int i = 0; i < v.Length; i++) { v[i].x = -v[i].x; n[i].x = -n[i].x; }
            int[] t = copy.triangles;
            System.Array.Reverse(t);
            copy.vertices = v;
            copy.normals = n;
            copy.triangles = t;
            return copy;
        }

        public static void Add(string name, Mesh mesh) => Meshes[name] = mesh;

        public static Material LoadMaterial(string name) => Resources.Load<Material>("Materials/" + name);

        public static Mesh Get(string name)
        {
            if (!Meshes.TryGetValue(name, out Mesh mesh)) Debug.LogError("City kit has no mesh called " + name);
            return mesh;
        }

        public static Mesh Get(string name, int variant)
        {
            variant = ((variant % Variants) + Variants) % Variants;
            if (variant == 0) return Get(name);
            if (Recoloured.TryGetValue((name, variant), out Mesh cached) && cached != null) return cached;
            Mesh copy = Object.Instantiate(Get(name));
            copy.name = name + " " + variant;
            Vector2[] uv = copy.uv;
            for (int i = 0; i < uv.Length; i++) uv[i].y += variant / (float)Variants;
            copy.uv = uv;
            Recoloured[(name, variant)] = copy;
            return copy;
        }

        public static GameObject Spawn(string name, int variant, Vector3 position, Quaternion rotation, Transform parent)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(position, rotation);
            go.AddComponent<MeshFilter>().sharedMesh = Get(name, variant);
            go.AddComponent<MeshRenderer>().sharedMaterial = Palette;
            return go;
        }
    }

    /// <summary>Collects many small pieces into a single mesh, so a whole block costs one draw call.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // only shared scratch data and constants
    public sealed class ChunkBuilder
    {
        internal static readonly Dictionary<Mesh, (Vector3[] V, Vector3[] N, Vector2[] U, int[] T)> Read = new Dictionary<Mesh, (Vector3[], Vector3[], Vector2[], int[])>();
        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<Vector3> normals = new List<Vector3>();
        private readonly List<Vector2> uvs = new List<Vector2>();
        private readonly List<int> triangles = new List<int>();

        public static Vector2 Uv(Swatch swatch) => new Vector2(((int)swatch % 32 + 0.5f) / 32f, ((int)swatch / 32 + 0.5f) / 8f);

        public void Add(Mesh mesh, Vector3 position, Quaternion rotation, int variant = 0, float size = 1f)
        {
            int first = vertices.Count;
            // Reading a mesh copies it, and the same few models are added again and again.
            if (!Read.TryGetValue(mesh, out (Vector3[] V, Vector3[] N, Vector2[] U, int[] T) data) || data.V == null)
                Read[mesh] = data = (mesh.vertices, mesh.normals, mesh.uv, mesh.triangles);
            Vector3[] v = data.V, n = data.N;
            Vector2[] u = data.U;
            for (int i = 0; i < v.Length; i++)
            {
                vertices.Add(position + rotation * v[i] * size);
                normals.Add(rotation * n[i]);
                uvs.Add(new Vector2(u[i].x, u[i].y + (variant % CityKit.Variants) / (float)CityKit.Variants));
            }
            foreach (int t in data.T) triangles.Add(first + t);
        }

        /// <summary>Adds a quad; corners go clockwise as seen from the visible side.</summary>
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Swatch swatch)
        {
            int first = vertices.Count;
            Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
            vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
            for (int i = 0; i < 4; i++) { normals.Add(normal); uvs.Add(Uv(swatch)); }
            triangles.Add(first); triangles.Add(first + 1); triangles.Add(first + 2);
            triangles.Add(first); triangles.Add(first + 2); triangles.Add(first + 3);
        }

        /// <summary>One triangle, clockwise from the visible side.</summary>
        public void Triangle(Vector3 a, Vector3 b, Vector3 c, Swatch swatch)
        {
            int first = vertices.Count;
            Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
            vertices.Add(a); vertices.Add(b); vertices.Add(c);
            for (int i = 0; i < 3; i++) { normals.Add(normal); uvs.Add(Uv(swatch)); triangles.Add(first + i); }
        }

        public void Flat(float x, float z, float width, float depth, float y, Swatch swatch)
        {
            float a = width * 0.5f, b = depth * 0.5f;
            Quad(new Vector3(x - a, y, z - b), new Vector3(x - a, y, z + b), new Vector3(x + a, y, z + b), new Vector3(x + a, y, z - b), swatch);
        }

        /// <summary>A kerb-height slab whose sides slope, so wheels roll up instead of slamming into a step.</summary>
        public void Slab(Vector3 centre, float half, float slope, float height, Swatch top)
        {
            Vector3 P(float sx, float sz, float h, float y) => centre + new Vector3(sx * h, y, sz * h);
            float inner = half - slope;
            Quad(P(-1, -1, inner, height), P(-1, 1, inner, height), P(1, 1, inner, height), P(1, -1, inner, height), top);
            int[,] corners = { { -1, -1 }, { -1, 1 }, { 1, 1 }, { 1, -1 } };
            for (int i = 0; i < 4; i++)
            {
                int j = (i + 1) % 4;
                Quad(P(corners[j, 0], corners[j, 1], half, 0f), P(corners[j, 0], corners[j, 1], inner, height),
                     P(corners[i, 0], corners[i, 1], inner, height), P(corners[i, 0], corners[i, 1], half, 0f), Swatch.Concrete);
            }
        }

        public Mesh Build(string name)
        {
            Mesh mesh = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        public GameObject Spawn(string name, Transform parent, bool shadows, bool collider)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            Mesh mesh = Build(name);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = CityKit.Palette;
            renderer.shadowCastingMode = shadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            if (collider) go.AddComponent<MeshCollider>().sharedMesh = mesh;
            return go;
        }
    }
}
