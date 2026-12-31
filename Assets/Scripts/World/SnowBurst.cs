using System.Collections.Generic;
using Beamer.Effects;
using UnityEngine;

namespace Beamer.World
{
    /// <summary>
    /// The snow of the avalanche once the blasting team has pushed the button: every lump is thrown away in pieces that get
    /// more and more see-through on their way, until nothing is left. Moved by hand, so hundreds of them stay cheap.
    /// </summary>
    public sealed class SnowBurst : MonoBehaviour
    {
        public struct Lump { public Vector3 Position, Size; public Quaternion Turn; public Swatch Color; public string Model; }

        private sealed class Piece { public Transform Body; public MeshRenderer View; public Vector3 Velocity, Spin; public float Age, Life; }

        private readonly List<Piece> pieces = new List<Piece>();
        private readonly Dictionary<Swatch, Mesh> blocks = new Dictionary<Swatch, Mesh>();

        public static SnowBurst Create(List<Lump> lumps, Vector3 eye, List<Vector3> charges)
        {
            SnowBurst burst = new GameObject("Snow Burst").AddComponent<SnowBurst>();
            lumps.Sort((a, b) => (a.Position - eye).sqrMagnitude.CompareTo((b.Position - eye).sqrMagnitude));
            int most = Beamer.Core.GameSettings.BlastDetail.Value == 0 ? 90 : 260;
            foreach (Lump lump in lumps)
            {
                if (burst.pieces.Count >= most) break;
                Vector3 charge = lump.Position;
                float best = float.MaxValue;
                foreach (Vector3 spot in charges) if ((spot - lump.Position).sqrMagnitude < best) { best = (spot - lump.Position).sqrMagnitude; charge = spot; }
                int parts = lump.Model != null || lump.Size.x < 2.5f ? 1 : (lump.Position - eye).sqrMagnitude < 70f * 70f ? 4 : 2;
                for (int i = 0; i < parts; i++) burst.Throw(lump, charge, parts);
            }
            return burst;
        }

        private void Throw(Lump lump, Vector3 charge, int parts)
        {
            GameObject go;
            if (lump.Model != null) go = CityKit.Spawn(lump.Model, 0, lump.Position, lump.Turn, transform);
            else
            {
                if (!blocks.TryGetValue(lump.Color, out Mesh mesh))
                {
                    ChunkBuilder chunk = new ChunkBuilder();
                    CityWall.Box(chunk, Vector3.zero, Vector3.one, Quaternion.identity, lump.Color, 0.6f);
                    blocks[lump.Color] = mesh = chunk.Build("Snow Lump");
                }
                go = new GameObject("Lump");
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = CityKit.Palette;
                go.transform.SetPositionAndRotation(lump.Position + lump.Turn * Vector3.Scale(Random.insideUnitSphere * 0.5f, lump.Size), lump.Turn * Random.rotation);
                go.transform.localScale = lump.Size * (parts == 1 ? 0.9f : Random.Range(0.35f, 0.62f));
            }
            Vector3 away = go.transform.position - charge;
            away.y = 0f;
            float near = Mathf.InverseLerp(90f, 5f, away.magnitude);
            // Everywhere: away from the charge, but every piece with a mind of its own.
            Vector3 way = (away.normalized + Random.insideUnitSphere * 0.9f) * Random.Range(9f, 26f);
            way.y = Random.Range(11f, 21f) + near * 9f;
            pieces.Add(new Piece { Body = go.transform, View = go.GetComponent<MeshRenderer>(), Velocity = way, Spin = Random.insideUnitSphere * 260f, Life = Random.Range(1.9f, 3.4f) });
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            for (int i = pieces.Count - 1; i >= 0; i--)
            {
                Piece piece = pieces[i];
                piece.Age += dt;
                float left = 1f - piece.Age / piece.Life;
                if (left <= 0f)
                {
                    Destroy(piece.Body.gameObject);
                    pieces.RemoveAt(i);
                    continue;
                }
                piece.Velocity += Vector3.down * (15f * dt);
                piece.Body.position += piece.Velocity * dt;
                piece.Body.rotation = Quaternion.Euler(piece.Spin * dt) * piece.Body.rotation;
                CityKit.Fade(piece.View, Mathf.Min(0.96f, left * 1.15f));
                if (Random.value < dt * 0.35f) Fx.Smoke(piece.Body.position, piece.Velocity * 0.2f, 2.2f, new Color(0.94f, 0.97f, 1f, 0.4f));
            }
            if (pieces.Count == 0) Destroy(gameObject);
        }

        private void OnDestroy() { foreach (Mesh mesh in blocks.Values) Destroy(mesh); }
    }

    /// <summary>
    /// The marker posts of one tile. They share a mesh, so they cost next to nothing; the moment a car is about to hit one
    /// it steps out of that mesh and becomes a prop that can be knocked over.
    /// </summary>
    public sealed class MarkerPosts : MonoBehaviour
    {
        public struct Post { public Vector3 Foot, Along; }

        private readonly List<Post> posts = new List<Post>();
        private Beamer.Vehicle.CubeCarController car;
        private MeshFilter filter;
        private Bounds area;

        public void Initialize(List<Post> list, Beamer.Vehicle.CubeCarController player)
        {
            posts.AddRange(list);
            car = player;
            filter = gameObject.AddComponent<MeshFilter>();
            MeshRenderer view = gameObject.AddComponent<MeshRenderer>();
            view.sharedMaterial = CityKit.Palette;
            view.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Rebuild();
            area = filter.sharedMesh.bounds;
            area.Expand(30f);
        }

        private void Rebuild()
        {
            if (filter.sharedMesh != null) Destroy(filter.sharedMesh);
            ChunkBuilder chunk = new ChunkBuilder();
            foreach (Post post in posts) chunk.Add(CityKit.Get("P_Marker"), post.Foot, Quaternion.LookRotation(post.Along));
            filter.sharedMesh = chunk.Build("Posts");
        }

        private void FixedUpdate()
        {
            if (car == null || car.OnFoot || !area.Contains(car.transform.position)) return;
            Vector3 velocity = car.Body.linearVelocity;
            float speed = velocity.magnitude;
            if (speed < 1.5f) return;
            Vector3 way = velocity / speed, me = car.Body.position;
            float wide = Mathf.Max(car.Spec.Half.x, car.Spec.Half.z * 0.8f) + 0.6f, reach = car.Spec.Half.z + 1.5f + speed * 0.12f;
            bool changed = false;
            for (int i = posts.Count - 1; i >= 0; i--)
            {
                Vector3 to = posts[i].Foot - me;
                if (to.sqrMagnitude > reach * reach + wide * wide || Mathf.Abs(to.y) > 3f) continue;
                float along = Vector3.Dot(to, way);
                if (along < -car.Spec.Half.z || (to - way * along).sqrMagnitude > wide * wide + to.y * to.y) continue;
                GameObject go = CityKit.Spawn("P_Marker", 0, posts[i].Foot, Quaternion.LookRotation(posts[i].Along), transform);
                go.layer = CityBuilder.PropLayer;
                go.AddComponent<SmashProp>().Setup("P_Marker");
                posts.RemoveAt(i);
                changed = true;
            }
            if (changed) Rebuild();
        }

        private void OnDestroy() { if (filter != null && filter.sharedMesh != null) Destroy(filter.sharedMesh); }
    }
}
