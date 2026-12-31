using System.Collections.Generic;
using Beamer.Effects;
using UnityEngine;

namespace Beamer.World
{
    /// <summary>
    /// Game over: a shockwave leaves the car and every building it reaches is thrown into the air.
    /// Buildings are moved by hand instead of by the physics engine, so hundreds of them stay cheap.
    /// </summary>
    public sealed class CityBlast : MonoBehaviour
    {
        private const float WaveSpeed = 95f, WaveDelay = 0.55f, Reach = 420f;

        private sealed class Piece
        {
            public Transform Body;
            public Vector3 Velocity, Spin;
            public float Start, Rest; // Rest is measured from the ground where it comes down
            public bool Tree;
            public int State; // 0 waiting, 1 flying, 2 lying still
        }

        private readonly List<Piece> pieces = new List<Piece>();
        private readonly HashSet<CityBuilder.BuildingGroup> broken = new HashSet<CityBuilder.BuildingGroup>();
        private TrafficManager traffic;
        private Transform ring;
        private BrokenRoads roads;
        private Vector3 origin;
        private Color fog;
        private float age, wave, fireTimer, burnTimer;
        private float openTimer;
        private int bangs;
        private bool running;

        /// <summary>How many buildings have been thrown into the air so far.</summary>
        public int Flattened { get; private set; }
        /// <summary>Another bang, 0 to 1.</summary>
        public event System.Action<float> Shook;

        public static CityBlast Create(TrafficManager cars, GameObject ringObject)
        {
            CityBlast blast = new GameObject("City Blast").AddComponent<CityBlast>();
            blast.traffic = cars;
            blast.ring = ringObject.transform;
            ringObject.SetActive(false);
            return blast;
        }

        public void Begin(Vector3 position)
        {
            origin = new Vector3(position.x, WorldMap.FromHome(position.x, position.z) < WorldMap.HomeHalf ? 0f : WorldMap.Height(position.x, position.z), position.z);
            fog = RenderSettings.fogColor;
            age = wave = fireTimer = openTimer = 0f;
            bangs = Flattened = 0;
            running = true;
            traffic.Frozen = true;
            roads = BrokenRoads.Create(origin);
            Fx.Explosion(position + Vector3.up, 2.2f);
            Fx.Explosion(position + Vector3.up * 3f, 3.2f);
            Fx.Explosion(position + Vector3.up * 6f, 4.5f);
            Fx.FireRing(position + Vector3.up * 0.4f, 24f, 5f);
            Fx.Sparks(position + Vector3.up * 2f, Vector3.up * 55f, 90);
        }

        /// <summary>Puts the whole city back.</summary>
        public void Restore()
        {
            if (!running) return;
            running = false;
            RenderSettings.fogColor = fog;
            ring.gameObject.SetActive(false);
            foreach (Piece piece in pieces) Destroy(piece.Body.gameObject);
            pieces.Clear();
            if (roads != null) Destroy(roads.gameObject);
            foreach (CityBuilder.BuildingGroup group in broken)
            {
                if (group.View == null) continue; // a town that was left behind and taken down
                group.View.SetActive(true);
                foreach (CityBuilder.Building building in group.Buildings) if (building.Collider != null) building.Collider.SetActive(true);
            }
            broken.Clear();
            SmashProp.RestoreAll();
            traffic.Frozen = false;
            traffic.ResetCars();
        }

        private void Update()
        {
            if (!running || Time.timeScale <= 0f) return;
            float dt = Time.deltaTime;
            age += dt;
            float before = wave;
            wave = Mathf.Min(Reach, Mathf.Max(0f, age - WaveDelay) * WaveSpeed);
            RenderSettings.fogColor = Color.Lerp(fog, new Color(0.86f, 0.47f, 0.26f), Mathf.Clamp01(age / 3f) * 0.75f);
            roads.Advance(wave, dt);
            if (wave > before)
            {
                ring.gameObject.SetActive(wave < Reach);
                ring.position = origin;
                ring.localScale = new Vector3(wave, 1f + wave * 0.02f, wave);
                foreach (CityBuilder.BuildingGroup group in CityBuilder.Groups) if (!broken.Contains(group) && Touches(group)) Break(group);
                foreach (CityBuilder.BuildingGroup group in WorldStreamer.Towns) if (!broken.Contains(group) && Touches(group)) Break(group);
                SmashProp.BlastAll(origin, before, wave, Uproot);
                traffic.Blast(origin, before, wave);
            }
            Fireball(dt);
            fireTimer -= dt;
            foreach (Piece piece in pieces) Move(piece, dt);
            // The rubble keeps burning.
            burnTimer -= dt;
            if (burnTimer > 0f || pieces.Count == 0 || Beamer.Core.GameSettings.BlastDetail.Value == 0) return;
            burnTimer = 0.05f;
            Piece burning = pieces[Random.Range(0, pieces.Count)];
            if (burning.State != 2 || burning.Start > 260f) return;
            float size = 3f + burning.Start * 0.015f;
            for (int i = 0; i < 3; i++) Fx.Fire(burning.Body.position + Vector3.up * size * 0.6f, Vector3.up * 4f, size);
            Fx.Smoke(burning.Body.position + Vector3.up * size * 1.5f, Vector3.up * 6f, size * 1.8f, new Color(0.12f, 0.1f, 0.1f, 0.55f));
        }

        /// <summary>The first seconds belong to the car: a column of fire that rolls up into a mushroom, with more bangs going off around it.</summary>
        private void Fireball(float dt)
        {
            if (age > 3.4f) return;
            if (bangs < 4 && age > 0.22f + bangs * 0.33f)
            {
                bangs++;
                Vector2 aside = Random.insideUnitCircle.normalized * Random.Range(5f, 11f);
                Fx.Explosion(origin + new Vector3(aside.x, 1.5f, aside.y), Random.Range(2.6f, 3.6f));
                Fx.FireRing(origin + Vector3.up * 0.4f, 20f + bangs * 9f, 4.5f + bangs);
                CarAudio.Boom(0.55f);
                Shook?.Invoke(0.45f);
            }
            openTimer -= dt;
            if (openTimer > 0f) return;
            openTimer = 0.025f;
            float top = 3f + age * 6.5f, wide = 2f + age * 3.2f; // rises as fast as the camera pulls back
            Fx.Fire(origin + Vector3.up * Random.Range(0.5f, top) + Random.insideUnitSphere * 1.6f, Vector3.up * 8f, 4.2f + age * 1.2f);
            for (int i = 0; i < 3; i++)
            {
                Vector2 around = Random.insideUnitCircle * wide;
                Vector3 cap = origin + new Vector3(around.x, top + Random.Range(-1.5f, 2.5f), around.y);
                Vector3 roll = new Vector3(around.x, 0f, around.y).normalized * 5f + Vector3.up * 7f;
                Fx.Fire(cap, roll, 5f + age * 3.2f);
                if (i == 0 && age > 0.8f) Fx.Smoke(cap + Vector3.up * 2f, roll, 5f + age * 3.5f, new Color(0.12f, 0.09f, 0.08f, 0.7f));
            }
        }

        private bool Touches(CityBuilder.BuildingGroup group)
        {
            if (group.Scenery && wave > WoodReach + 60f) return false;
            foreach (CityBuilder.Building building in group.Buildings)
                if (new Vector2(building.Position.x - origin.x, building.Position.z - origin.z).sqrMagnitude < wave * wave) return true;
            return false;
        }

        /// <summary>Swaps the shared mesh of a block for one object per building.</summary>
        private void Break(CityBuilder.BuildingGroup group)
        {
            broken.Add(group);
            group.View.SetActive(false);
            foreach (CityBuilder.Building building in group.Buildings)
            {
                if (building.Collider != null) building.Collider.SetActive(false);
                Quaternion turn = Quaternion.Euler(0f, building.Yaw, 0f);
                GameObject go = CityKit.Spawn(building.Name, building.Variant, building.Position, turn, transform);
                go.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (building.Size > 0f) go.transform.localScale = Vector3.one * building.Size;
                if (group.Scenery) { Fling(go, building.Name[0] == 'T'); continue; }
                Vector3 away = building.Position - origin;
                away.y = 0f;
                float distance = away.magnitude;
                float height = go.GetComponent<MeshFilter>().sharedMesh.bounds.size.y;
                float power = Mathf.Lerp(1f, 0.6f, distance / Reach) * Random.Range(0.75f, 1.2f);
                Vector3 direction = distance > 1f ? away / distance : Vector3.forward;
                pieces.Add(new Piece
                {
                    Body = go.transform, Start = distance,
                    Velocity = (direction * 13f + Vector3.up * Mathf.Lerp(27f, 17f, height / 45f)) * power,
                    Spin = (Vector3.Cross(Vector3.up, direction) * Random.Range(25f, 70f) + Random.insideUnitSphere * 35f) * power,
                    Rest = -Mathf.Min(1.5f, height * 0.12f)
                });
            }
        }

        private const float WoodReach = 200f;

        private void Uproot(Vector3 at, Quaternion turn, Mesh mesh)
        {
            GameObject go = new GameObject("Flying Tree");
            go.transform.SetParent(transform, false);
            go.transform.SetPositionAndRotation(at, turn);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer view = go.AddComponent<MeshRenderer>();
            view.sharedMaterial = CityKit.Palette;
            view.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Fling(go, true);
        }

        /// <summary>A tree is light: it goes up high, tumbling end over end, and lands far away.</summary>
        private void Fling(GameObject go, bool tree)
        {
            Vector3 away = go.transform.position - origin;
            away.y = 0f;
            float distance = away.magnitude, power = Mathf.Lerp(1.15f, 0.65f, distance / WoodReach) * Random.Range(0.75f, 1.25f);
            Vector3 direction = distance > 1f ? away / distance : Vector3.forward;
            pieces.Add(new Piece
            {
                Body = go.transform, Start = distance, Tree = true, Rest = tree ? 0.3f : -0.2f,
                Velocity = (direction * (tree ? 24f : 12f) + Vector3.up * (tree ? 27f : 15f) + Random.insideUnitSphere * 5f) * power,
                Spin = (Vector3.Cross(Vector3.up, direction) * Random.Range(90f, 210f) + Random.insideUnitSphere * 70f) * power
            });
        }

        private static float Ground(Vector3 p) => WorldMap.FromHome(p.x, p.z) < WorldMap.HomeHalf ? 0f : WorldMap.Built(p.x, p.z);

        private void Move(Piece piece, float dt)
        {
            if (piece.State == 2) return;
            if (piece.State == 0)
            {
                if (piece.Start > wave) return;
                piece.State = 1;
                if (piece.Tree) { if (Random.value < 0.3f) Fx.Chips(piece.Body.position + Vector3.up * 2f, piece.Velocity * 0.5f, new Color(0.35f, 0.6f, 0.25f), 8); return; }
                Flattened++;
                Shook?.Invoke(Mathf.Lerp(0.05f, 0.012f, piece.Start / 250f));
                if (fireTimer <= 0f)
                {
                    fireTimer = 0.04f;
                    // The camera is far away by the time the outskirts go, so those fireballs are bigger.
                    Fx.Explosion(piece.Body.position + Vector3.up * 4f, Random.Range(3.5f, 5f) + piece.Start * 0.016f);
                    if (piece.Start < 160f && Random.value < 0.3f) CarAudio.Boom(0.25f);
                }
            }
            piece.Velocity += Vector3.down * (15f * dt);
            piece.Body.position += piece.Velocity * dt;
            piece.Body.rotation = Quaternion.Euler(piece.Spin * dt) * piece.Body.rotation;
            if (piece.Velocity.y > 0f || piece.Body.position.y > piece.Rest + Ground(piece.Body.position)) return;
            if (piece.Velocity.y < -9f)
            {
                // One heavy bounce, then it stays where it fell.
                piece.Velocity = new Vector3(piece.Velocity.x * 0.4f, -piece.Velocity.y * 0.22f, piece.Velocity.z * 0.4f);
                piece.Spin *= 0.35f;
                Fx.Dust(piece.Body.position + Vector3.up, 4f);
                return;
            }
            piece.State = 2;
        }
    }
}
