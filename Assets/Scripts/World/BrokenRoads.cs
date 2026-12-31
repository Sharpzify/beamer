using System.Collections.Generic;
using UnityEngine;

namespace Beamer.World
{
    /// <summary>What the explosion does to the streets: cracks, holes and slabs of asphalt that heave up as the shockwave passes.</summary>
    public sealed class BrokenRoads : MonoBehaviour
    {
        private const float BandWidth = 28f, RiseSeconds = 0.35f, Reach = 330f;

        private readonly List<(GameObject View, float Start)> bands = new List<(GameObject, float)>();
        private readonly List<float> ages = new List<float>();

        public static BrokenRoads Create(Vector3 origin)
        {
            float far = Beamer.Core.GameSettings.BlastDetail.Value == 1 ? Reach : 85f;
            BrokenRoads broken = new GameObject("Broken Roads").AddComponent<BrokenRoads>();
            ChunkBuilder[] chunks = new ChunkBuilder[Mathf.CeilToInt(far / BandWidth)];
            float city = CityBuilder.HalfCity;
            for (int line = 0; line <= CityBuilder.Blocks; line++)
                for (float d = -city; d < city; d += 5f)
                    for (int way = 0; way < 2; way++)
                    {
                        float across = CityBuilder.RoadLine(line) + Random.Range(-5.5f, 5.5f), along = d + Random.Range(0f, 5f);
                        Damage(chunks, origin, way == 0 ? new Vector3(across, 0f, along) : new Vector3(along, 0f, across));
                    }
            foreach (SideRoad road in SideRoads.All)
                for (int i = 2; i < road.Points.Count - 2; i += road.Country ? 3 : 4)
                    Damage(chunks, origin, road.Points[i] + road.Right(i) * Random.Range(-0.6f, 0.6f) * road.HalfAt(i));
            foreach (WildRoad road in WorldMap.Roads)
                for (int i = 1; i + 1 < road.Points.Count; i++)
                    if (!road.Bridge[i] && (road.Points[i] - origin).sqrMagnitude < far * far) Damage(chunks, origin, road.Points[i] + road.Right(i) * (Random.Range(-0.6f, 0.6f) * road.Half) + Vector3.up * 0.05f);
            for (int i = 0; i < chunks.Length; i++)
            {
                if (chunks[i] == null) continue;
                GameObject view = chunks[i].Spawn("Broken Road " + i, broken.transform, i < 3, false);
                view.SetActive(false);
                broken.bands.Add((view, i * BandWidth));
                broken.ages.Add(0f);
            }
            return broken;
        }

        private static void Damage(ChunkBuilder[] chunks, Vector3 origin, Vector3 at)
        {
            Vector3 offset = at - origin;
            offset.y = 0f;
            float distance = offset.magnitude;
            int band = (int)(distance / BandWidth);
            if (band >= chunks.Length) return;
            // Hardly a square metre is left near the car; far away only the big pieces are worth drawing.
            float chance = Mathf.Lerp(1f, 0.4f, distance / 220f);
            if (Random.value > chance) return;
            ChunkBuilder chunk = chunks[band] ??= new ChunkBuilder();
            float size = Mathf.Lerp(1.25f, 0.9f, distance / 150f);
            if (distance < 170f) Crack(chunk, at, size);
            float roll = Random.value;
            if (roll < 0.5f) Slab(chunk, at, size, offset);
            else if (roll < 0.68f) Hole(chunk, at, size);
        }

        /// <summary>A jagged black line with a branch.</summary>
        private static void Crack(ChunkBuilder chunk, Vector3 at, float size)
        {
            float heading = Random.Range(0f, 360f);
            at.y += 0.045f;
            for (int piece = 0; piece < 4; piece++)
            {
                Vector3 way = Quaternion.Euler(0f, heading, 0f) * Vector3.forward, side = Vector3.Cross(Vector3.up, way);
                Vector3 to = at + way * (Random.Range(1.4f, 2.6f) * size);
                float w0 = (0.24f - piece * 0.05f) * size, w1 = (0.19f - piece * 0.05f) * size;
                chunk.Quad(at - side * w0, to - side * w1, to + side * w1, at + side * w0, Swatch.Black);
                if (piece == 1)
                {
                    Vector3 branch = Quaternion.Euler(0f, heading + (Random.value < 0.5f ? 55f : -55f), 0f) * Vector3.forward, b = Vector3.Cross(Vector3.up, branch);
                    chunk.Quad(to - b * 0.13f, to + branch * (1.8f * size), to + b * 0.13f, to - b * 0.13f, Swatch.Black);
                }
                at = to;
                heading += Random.Range(-50f, 50f);
            }
        }

        private static void Hole(ChunkBuilder chunk, Vector3 at, float size)
        {
            const int sides = 7;
            Vector3 Rim(int n, float r, float y)
            {
                float a = n % sides * Mathf.PI * 2f / sides;
                float wobble = 0.8f + 0.2f * Mathf.Sin(n % sides * 2.7f + at.x);
                return at + new Vector3(Mathf.Cos(a) * r * wobble, y, Mathf.Sin(a) * r * wobble);
            }
            float radius = Random.Range(1.2f, 2f) * size;
            for (int n = 0; n < sides; n++)
            {
                chunk.Quad(Rim(n + 1, radius * 1.25f, 0.05f), Rim(n, radius * 1.25f, 0.05f), Rim(n, radius, 0.2f), Rim(n + 1, radius, 0.2f), Swatch.Concrete);
                chunk.Quad(Rim(n + 1, radius, 0.2f), Rim(n, radius, 0.2f), Rim(n, radius * 0.6f, 0.06f), Rim(n + 1, radius * 0.6f, 0.06f), Swatch.Dirt);
                chunk.Quad(at + Vector3.up * 0.06f, Rim(n + 1, radius * 0.6f, 0.06f), Rim(n, radius * 0.6f, 0.06f), at + Vector3.up * 0.06f, Swatch.Black);
            }
        }

        /// <summary>A thick piece of road, tipped up on the side facing the blast.</summary>
        private static void Slab(ChunkBuilder chunk, Vector3 at, float size, Vector3 away)
        {
            Quaternion turn = Quaternion.LookRotation(away.sqrMagnitude > 1f ? away : Vector3.forward) * Quaternion.Euler(Random.Range(7f, 24f), 0f, Random.Range(-9f, 9f));
            turn = Quaternion.Euler(0f, Random.Range(-40f, 40f), 0f) * turn;
            float x = Random.Range(1.1f, 2.1f) * size, z = Random.Range(1.1f, 2f) * size, thick = 0.38f;
            Vector3 centre = at + Vector3.up * Random.Range(0.1f, 0.4f);
            Vector3 P(float sx, float sy, float sz) => centre + turn * new Vector3(sx * x * (sz > 0f ? 0.75f : 1f), sy * thick, sz * z);
            chunk.Quad(P(-1, 1, -1), P(-1, 1, 1), P(1, 1, 1), P(1, 1, -1), Swatch.Asphalt);
            chunk.Quad(P(-1, -1, -1), P(-1, 1, -1), P(1, 1, -1), P(1, -1, -1), Swatch.Concrete);
            chunk.Quad(P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1), P(-1, -1, 1), Swatch.Concrete);
            chunk.Quad(P(-1, -1, 1), P(-1, 1, 1), P(-1, 1, -1), P(-1, -1, -1), Swatch.Dirt);
            chunk.Quad(P(1, -1, -1), P(1, 1, -1), P(1, 1, 1), P(1, -1, 1), Swatch.Dirt);
        }

        /// <summary>Called while the wave spreads: every band pops up when it is reached.</summary>
        public void Advance(float wave, float dt)
        {
            for (int i = 0; i < bands.Count; i++)
            {
                if (bands[i].Start > wave || ages[i] >= RiseSeconds) continue;
                ages[i] = Mathf.Min(RiseSeconds, ages[i] + dt);
                float t = ages[i] / RiseSeconds, over = t < 0.6f ? t / 0.6f * 1.7f : Mathf.Lerp(1.7f, 1f, (t - 0.6f) / 0.4f); // jumps too far, falls back
                bands[i].View.SetActive(true);
                bands[i].View.transform.localScale = new Vector3(1f, Mathf.Max(0.05f, over), 1f);
            }
        }

        private void OnDestroy()
        {
            foreach ((GameObject view, float _) in bands) if (view != null) Destroy(view.GetComponent<MeshFilter>().sharedMesh);
        }
    }
}
