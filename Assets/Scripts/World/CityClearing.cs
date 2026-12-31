using System;
using System.Collections.Generic;
using Beamer.Effects;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Beamer.World
{
    /// <summary>
    /// The show when a city is opened: the sandstorm is torn apart and blown away, or the road crew puts the road back together.
    /// Only something to look at, the way is free from the first moment. The avalanche has its own, see <see cref="SnowBurst"/>.
    /// </summary>
    public sealed class CityClearing : MonoBehaviour
    {
        /// <summary>One thing that moves. Gets its age in seconds; false when it is gone.</summary>
        private sealed class Actor { public Transform Body; public Func<float, float, bool> Play; }

        private readonly List<Actor> actors = new List<Actor>();
        private readonly Dictionary<Swatch, Mesh> blocks = new Dictionary<Swatch, Mesh>();
        private readonly List<Mesh> meshes = new List<Mesh>();
        private float age;

        private static CityClearing Begin(string label) => new GameObject(label).AddComponent<CityClearing>();

        private void Update()
        {
            float dt = Time.deltaTime;
            age += dt;
            for (int i = actors.Count - 1; i >= 0; i--)
            {
                if (actors[i].Play(age, dt)) continue;
                if (actors[i].Body != null) Destroy(actors[i].Body.gameObject);
                actors.RemoveAt(i);
            }
            if (actors.Count == 0) Destroy(gameObject);
        }

        private void OnDestroy()
        {
            foreach (Mesh mesh in blocks.Values) Destroy(mesh);
            foreach (Mesh mesh in meshes) Destroy(mesh);
        }

        private Transform Show(Mesh mesh, Vector3 at, Quaternion turn, Vector3 size, Transform parent = null)
        {
            GameObject go = new GameObject("Piece");
            go.transform.SetParent(parent != null ? parent : transform, false);
            go.transform.SetPositionAndRotation(at, turn);
            go.transform.localScale = size;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = CityKit.Palette;
            return go.transform;
        }

        private Transform Block(SnowBurst.Lump lump, Transform parent = null)
        {
            if (!blocks.TryGetValue(lump.Color, out Mesh mesh))
            {
                ChunkBuilder chunk = new ChunkBuilder();
                CityWall.Box(chunk, Vector3.zero, Vector3.one, Quaternion.identity, lump.Color);
                blocks[lump.Color] = mesh = chunk.Build("Block");
            }
            return Show(mesh, lump.Position, lump.Turn, lump.Size, parent);
        }

        private Mesh Built(ChunkBuilder chunk) { Mesh mesh = chunk.Build("Clearing"); meshes.Add(mesh); return mesh; }

        private void Add(Transform body, Func<float, float, bool> play) => actors.Add(new Actor { Body = body, Play = play });

        private static float Ease(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }

        private static void Fade(Transform body, float alpha)
        {
            if (alpha >= 0.97f) return;
            foreach (MeshRenderer view in body.GetComponentsInChildren<MeshRenderer>()) CityKit.Fade(view, alpha);
        }

        // ---- the sandstorm ----

        /// <summary>A gust takes the storm along: every block breaks into pieces that race off downwind, tumbling and crumbling to nothing.</summary>
        public static void BlowAway(List<(int Ring, SnowBurst.Lump Block)> sand, List<Transform> rings, Vector3 middle)
        {
            CityClearing show = Begin("Storm Blows Away");
            UnityEngine.Camera camera = UnityEngine.Camera.main;
            Vector3 eye = camera != null ? camera.transform.position : middle;
            int parts = Beamer.Core.GameSettings.BlastDetail.Value == 0 ? 1 : 3;
            foreach ((int ring, SnowBurst.Lump block) in sand)
            {
                SnowBurst.Lump lump = block;
                lump.Position = rings[ring].TransformPoint(block.Position);
                lump.Turn = rings[ring].rotation * block.Turn;
                float away = (lump.Position - eye).magnitude;
                Vector3 outward = lump.Position - middle;
                outward.y = 0f;
                outward.Normalize();
                Vector3 round = Vector3.Cross(Vector3.up, outward);
                int pieces = away < 170f ? parts : 1;
                for (int i = 0; i < pieces; i++)
                {
                    SnowBurst.Lump bit = lump;
                    if (pieces > 1) { bit.Position += lump.Turn * Vector3.Scale(Random.insideUnitSphere * 0.45f, lump.Size); bit.Size *= Random.Range(0.45f, 0.75f); }
                    Transform body = show.Block(bit);
                    Vector3 speed = round * Random.Range(6f, 12f), wind = round * Random.Range(26f, 46f) + outward * Random.Range(-4f, 16f) + Vector3.up * Random.Range(5f, 19f);
                    Vector3 spin = Random.insideUnitSphere * 210f, size = bit.Size;
                    float start = Mathf.Min(1.1f, away * 0.003f) + Random.Range(0f, 0.5f), life = Random.Range(2.2f, 3.9f);
                    bool dusty = away < 150f;
                    show.Add(body, (time, dt) =>
                    {
                        float t = (time - start) / life;
                        if (t >= 1f) return false;
                        speed = Vector3.Lerp(speed, wind, dt * (t > 0f ? 1.6f : 0.2f));
                        body.position += speed * dt;
                        body.rotation = Quaternion.Euler(spin * dt * (0.3f + Mathf.Max(0f, t))) * body.rotation;
                        if (t <= 0f) return true;
                        body.localScale = size * (1f - t * t);
                        if (dusty && Random.value < dt * 1.1f) Fx.Smoke(body.position, speed * 0.5f, 6f, new Color(0.83f, 0.64f, 0.4f, 0.35f));
                        return true;
                    });
                }
            }
            CarAudio.Splash(0.8f);
        }

        // ---- the blown up road ----

        private const float WorkSeconds = 6.6f;

        /// <summary>The crane lifts the wreck off the road, the slabs fall back into place, fresh asphalt rolls out, and the fence goes over.</summary>
        public static void Repair(CityWall.Site site, List<(Vector3 From, Vector3 To)> fence)
        {
            CityClearing show = Begin("Road Repair");
            Vector3 At(float x, float y, float z)
            {
                Vector3 p = site.Centre + site.Turn * new Vector3(x, 0f, z);
                p.y = WorldMap.Surface(p.x, p.z) + y;
                return p;
            }
            bool Last(Transform body, float time) { Fade(body, (WorkSeconds - time) / 1.1f); return time < WorkSeconds; }

            // The crane turns away from the road with the wreck on its hook.
            ChunkBuilder chunk = new ChunkBuilder();
            CityWall.Crane(chunk, Vector3.zero, Quaternion.identity);
            Transform crane = show.Show(show.Built(chunk), site.Crane, site.Turn, Vector3.one);
            show.Add(crane, (time, dt) =>
            {
                crane.rotation = site.Turn * Quaternion.Euler(0f, -100f * Ease((time - 1.5f) / 2f), 0f);
                return Last(crane, time);
            });
            foreach (SnowBurst.Lump lump in site.Wreck)
            {
                Transform part = show.Block(lump, crane);
                Vector3 from = part.localPosition, over = new Vector3(14f + (from.x - 15f) * 0.45f, from.y + 6.6f, (from.z + 5f) * 0.45f);
                Quaternion lay = part.localRotation;
                float late = Random.Range(0f, 0.25f);
                show.Add(part, (time, dt) =>
                {
                    float up = Ease((time - 0.3f - late) / 1.2f), down = Ease((time - 3.5f) / 0.9f);
                    part.localPosition = Vector3.Lerp(from, over, up) + Vector3.down * (6f * down);
                    part.localRotation = Quaternion.Euler(Mathf.Sin(time * 3f) * 5f * up * (1f - down), 0f, 0f) * lay;
                    return time < WorkSeconds;
                });
            }

            // The slabs hop back to where they came from, one after another.
            for (int i = 0; i < site.Slabs.Count; i++)
            {
                SnowBurst.Lump lump = site.Slabs[i];
                Transform slab = show.Block(lump);
                float angle = i * 360f / site.Slabs.Count, start = 0.25f + i * 0.13f;
                Vector3 to = At(Mathf.Sin(angle * Mathf.Deg2Rad) * 3.6f, -0.1f, Mathf.Cos(angle * Mathf.Deg2Rad) * 3.6f);
                Quaternion flat = site.Turn * Quaternion.Euler(0f, angle, 0f);
                bool landed = false;
                show.Add(slab, (time, dt) =>
                {
                    float t = Mathf.Clamp01((time - start) / 0.6f);
                    slab.position = Vector3.Lerp(lump.Position, to, t) + Vector3.up * (Mathf.Sin(t * Mathf.PI) * 3.2f);
                    slab.rotation = Quaternion.Slerp(lump.Turn, flat, t) * Quaternion.Euler(360f * Ease(t), 0f, 0f);
                    if (t >= 1f && !landed) { landed = true; Fx.Dust(to + Vector3.up * 0.3f, 2.2f); CarAudio.Thunk(0.35f); }
                    return time < 3.4f;
                });
            }

            // The burn, and the new asphalt that covers it from the middle outwards.
            Transform burn = show.Disc(site, 8.6f, 0.09f, Swatch.Black, false), tar = show.Disc(site, 9.6f, 0.16f, WorldMap.Road(site.Centre), true);
            show.Add(burn, (time, dt) => time < 3.2f);
            tar.localScale = Vector3.zero;
            show.Add(tar, (time, dt) =>
            {
                float t = Ease((time - 1.9f) / 1.2f);
                tar.localScale = new Vector3(t, 1f, t);
                if (t > 0f && t < 1f && Random.value < dt * 22f) { float a = Random.value * Mathf.PI * 2f; Fx.Smoke(site.Centre + new Vector3(Mathf.Cos(a), 0.05f, Mathf.Sin(a)) * (9.6f * t), Vector3.up * 1.6f, 1.6f, new Color(0.85f, 0.85f, 0.88f, 0.35f)); }
                return Last(tar, time);
            });

            foreach (SnowBurst.Lump lump in site.Heaps)
            {
                // The gravel is used up: it flies into the hole.
                for (int i = 0; i < 9; i++)
                {
                    SnowBurst.Lump bit = lump;
                    bit.Size = Vector3.one * Random.Range(0.6f, 1.3f);
                    bit.Position += lump.Turn * Vector3.Scale(Random.insideUnitSphere * 0.4f, lump.Size);
                    bit.Turn = Random.rotation;
                    Transform stone = show.Block(bit);
                    float start = 0.3f + i * 0.14f + Random.Range(0f, 0.1f);
                    Vector3 to = At(Random.Range(-3.5f, 3.5f), -0.3f, Random.Range(-3.5f, 3.5f));
                    show.Add(stone, (time, dt) =>
                    {
                        float t = Mathf.Clamp01((time - start) / 0.8f);
                        stone.position = Vector3.Lerp(bit.Position, to, t) + Vector3.up * (Mathf.Sin(t * Mathf.PI) * 4.5f);
                        stone.Rotate(300f * dt * t, 0f, 120f * dt * t);
                        return t < 1f;
                    });
                }
            }

            // The digger drives off to the side, barriers and cones jump out of the way.
            chunk = new ChunkBuilder();
            CityWall.Digger(chunk, Vector3.zero, Quaternion.identity);
            Transform digger = show.Show(show.Built(chunk), site.Digger, site.Turn * Quaternion.Euler(0f, -60f, 0f), Vector3.one);
            show.Add(digger, (time, dt) =>
            {
                float t = Ease((time - 0.4f) / 3.6f);
                Vector3 p = At(9.5f + 7.5f * t, 0f, -3f - 7f * t);
                p.y += Mathf.Abs(Mathf.Sin(time * 14f)) * 0.06f * (t > 0f && t < 1f ? 1f : 0f);
                digger.SetPositionAndRotation(p, site.Turn * Quaternion.Euler(0f, Mathf.Lerp(-60f, 125f, Ease((time - 0.3f) / 1.2f)), 0f));
                return Last(digger, time);
            });
            for (int i = 0; i < 12; i++)
            {
                bool cone = i >= 5;
                float x = cone ? (i - 8) * 1.9f : (i - 2) * 2.6f, z = cone ? -10.6f : -9.6f, side = x < 0f || x == 0f && cone ? -1f : 1f, wait = Mathf.Abs(x) < 0.1f ? 0.1f : 0.35f - Mathf.Abs(x) * 0.04f;
                Vector3 from = At(x, 0f, z), to = At(side * (10f + Mathf.Abs(x) * 0.5f), 0f, z + (cone ? 1.5f : -1f));
                Transform thing = CityKit.Spawn(cone ? "P_Cone" : "P_Barrier", 0, from, site.Turn, show.transform).transform;
                show.Add(thing, (time, dt) =>
                {
                    float t = Mathf.Clamp01((time - wait) / 0.75f);
                    thing.position = Vector3.Lerp(from, to, t) + Vector3.up * (Mathf.Sin(t * Mathf.PI) * 2.6f);
                    thing.rotation = site.Turn * Quaternion.Euler(0f, side * 80f * t, -side * 360f * Ease(t));
                    return Last(thing, time);
                });
            }

            // The fence goes over like dominoes, starting at the road.
            chunk = new ChunkBuilder();
            CityWall.Box(chunk, new Vector3(0f, 1.5f, 0.5f), new Vector3(0.1f, 1.7f, 1f), Quaternion.identity, Swatch.Orange);
            Mesh orange = show.Built(chunk);
            chunk = new ChunkBuilder();
            CityWall.Box(chunk, new Vector3(0f, 1.5f, 0.5f), new Vector3(0.1f, 1.7f, 1f), Quaternion.identity, Swatch.White);
            Mesh white = show.Built(chunk);
            for (int i = 0; i < fence.Count; i++)
            {
                (Vector3 a, Vector3 b) = fence[i];
                float away = ((a + b) * 0.5f - site.Centre).magnitude;
                if (away > 170f) continue;
                Quaternion turn = Quaternion.LookRotation(b - a);
                Transform panel = show.Show(i % 2 == 0 ? orange : white, a, turn, new Vector3(1f, 1f, (b - a).magnitude));
                float start = 0.15f + away * 0.017f;
                show.Add(panel, (time, dt) =>
                {
                    float t = Mathf.Max(0f, (time - start) / 0.7f);
                    float fall = t < 1f ? t * t : 1f - Mathf.Abs(Mathf.Sin((t - 1f) * 5f)) * 0.12f * Mathf.Exp(-(t - 1f) * 3f);
                    panel.rotation = turn * Quaternion.Euler(0f, 0f, 87f * fall);
                    return Last(panel, time);
                });
            }
            for (int i = 0; i < 14; i++) Fx.Smoke(site.Centre + site.Turn * new Vector3(Random.Range(-3f, 4f), 1.5f, 9f + Random.Range(-2f, 2f)), Vector3.up * Random.Range(2f, 5f), 4f, new Color(0.92f, 0.94f, 0.96f, 0.5f)); // the fire is out
            CarAudio.Thunk(0.7f);
        }

        /// <summary>A round patch on the road that follows its slope, with the yellow line across it if it is a new one.</summary>
        private Transform Disc(CityWall.Site site, float radius, float height, Swatch color, bool line)
        {
            ChunkBuilder chunk = new ChunkBuilder();
            Vector3 origin = site.Centre;
            origin.y = WorldMap.Surface(origin.x, origin.z);
            Vector3 P(float x, float z, float up)
            {
                Vector3 p = site.Centre + new Vector3(x, 0f, z);
                p.y = WorldMap.Surface(p.x, p.z) + up;
                return p - origin;
            }
            for (int i = 0; i < 20; i++)
                for (int ring = 0; ring < 2; ring++)
                {
                    float a = i * Mathf.PI / 10f, b = (i + 1) * Mathf.PI / 10f, r0 = ring * radius * 0.5f, r1 = r0 + radius * 0.5f;
                    chunk.Quad(P(Mathf.Cos(b) * r0, Mathf.Sin(b) * r0, height), P(Mathf.Cos(b) * r1, Mathf.Sin(b) * r1, height), P(Mathf.Cos(a) * r1, Mathf.Sin(a) * r1, height), P(Mathf.Cos(a) * r0, Mathf.Sin(a) * r0, height), color);
                }
            if (line)
                for (int side = -1; side <= 1; side += 2)
                    for (int i = -4; i < 4; i++)
                    {
                        Vector3 Q(float x, float z) { Vector3 p = site.Turn * new Vector3(x, 0f, z); return P(p.x, p.z, height + 0.03f); }
                        float x = side * 0.32f, z = i * 2.3f;
                        chunk.Quad(Q(x - 0.06f, z), Q(x - 0.06f, z + 2.3f), Q(x + 0.06f, z + 2.3f), Q(x + 0.06f, z), Swatch.Yellow);
                    }
            return Show(Built(chunk), origin, Quaternion.identity, Vector3.one);
        }
    }
}
