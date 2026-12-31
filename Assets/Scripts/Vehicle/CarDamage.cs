using System;
using System.Collections.Generic;
using UnityEngine;

namespace Beamer.Vehicle
{
    /// <summary>Pushes mesh vertices in around an impact. Runs only on hits, so it is free while driving.</summary>
    public static class MeshDeformer
    {
        public static bool Dent(Vector3[] original, Vector3[] current, Matrix4x4 meshToBody, Vector3 point, Vector3 push,
            float depth, float radius, float maxOffset)
        {
            Matrix4x4 bodyToMesh = meshToBody.inverse;
            bool changed = false;
            for (int i = 0; i < current.Length; i++)
            {
                Vector3 position = meshToBody.MultiplyPoint3x4(current[i]);
                float distance = (position - point).magnitude;
                if (distance >= radius) continue;
                float falloff = 1f - distance / radius;
                falloff = falloff * falloff * (3f - 2f * falloff);
                // Crumple noise is based on position, so split vertices at the same spot stay together.
                Vector3 o = original[i];
                Vector3 noise = new Vector3(Hash(o.x, o.y, o.z), Hash(o.y, o.z, o.x), Hash(o.z, o.x, o.y)) * (depth * 0.3f);
                Vector3 moved = bodyToMesh.MultiplyPoint3x4(position + (push * depth + noise) * falloff);
                current[i] = o + Vector3.ClampMagnitude(moved - o, maxOffset);
                changed = true;
            }
            return changed;
        }

        private static float Hash(float a, float b, float c)
        {
            float v = Mathf.Sin(Mathf.Round(a * 50f) * 12.9898f + Mathf.Round(b * 50f) * 78.233f + Mathf.Round(c * 50f) * 37.719f) * 43758.547f;
            return (v - Mathf.Floor(v)) * 2f - 1f;
        }
    }

    /// <summary>Crash damage for the player: crumpling panels, parts that break off, bent wheels, a weaker engine.</summary>
    public sealed class CarDamage : MonoBehaviour
    {
        private sealed class Part
        {
            public string Name;
            public Transform Transform;
            public MeshFilter Filter;
            public Mesh Mesh;
            public Vector3[] Original;
            public Vector3[] Current;
            public Vector3 Centre;
            public float Strength; // total impact it survives; 0 means it never breaks off
            public float Stress;
        }

        private readonly List<Part> parts = new List<Part>();
        private readonly List<GameObject> debris = new List<GameObject>();
        private CubeCarController car;
        private float lastHit = -1f;
        private float safeUntil;

        /// <summary>Being put down on top of something is not a crash.</summary>
        private void Protect() => safeUntil = Time.time + 0.5f;

        /// <summary>Change of speed in m/s, world position, and what was hit.</summary>
        public event Action<float, Vector3, Collision> Crashed;
        public event Action<string> PartLost;

        public void Initialize(CubeCarController controller)
        {
            car = controller;
            car.Restored += Repair;
            car.Moved += Protect;
        }

        /// <summary>Another body was put on the car: forget the parts of the old one.</summary>
        public void Fit(Transform model)
        {
            foreach (GameObject loose in debris) if (loose != null) Destroy(loose);
            debris.Clear();
            foreach (Part part in parts) if (part.Mesh != null) Destroy(part.Mesh);
            parts.Clear();
            car.StraightenWheels();
            foreach (MeshFilter filter in model.GetComponentsInChildren<MeshFilter>())
            {
                if (filter.name.StartsWith("Car_Wheel")) continue;
                Part part = new Part
                {
                    Name = filter.name, Transform = filter.transform, Filter = filter,
                    Original = filter.sharedMesh.vertices, Current = filter.sharedMesh.vertices,
                    Mesh = Instantiate(filter.sharedMesh), Strength = StrengthOf(filter.name)
                };
                part.Mesh.MarkDynamic();
                filter.sharedMesh = part.Mesh;
                part.Centre = transform.InverseTransformPoint(filter.transform.TransformPoint(part.Mesh.bounds.center));
                parts.Add(part);
            }
        }

        private static float StrengthOf(string name)
        {
            if (name.Contains("Mirror")) return 4f;
            if (name.Contains("Bumper")) return 11f;
            if (name.Contains("Spoiler")) return 9f;
            if (name.Contains("Hood")) return 20f;
            if (name.Contains("Trunk")) return 18f;
            if (name.Contains("Door")) return 16f;
            return 0f;
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (car.Destroyed || Time.time < safeUntil) return;
            float change = collision.impulse.magnitude / car.Body.mass;
            if (change < 1.3f) return;
            // Rolling over the edge of the road, a kerb or a bump is not a crash. Only a really long fall still hurts.
            bool bump = OverGround(collision);
            if (bump)
            {
                float full = change;
                change *= Mathf.Lerp(0.18f, 0.4f, Mathf.InverseLerp(12f, 30f, full)) * (1f - 0.18f * Beamer.Game.Garage.Level(car.Spec, Beamer.Game.Upgrade.Suspension));
                if (change < 1.3f)
                {
                    if (full > 3f && Time.time - lastHit > 0.12f) { lastHit = Time.time; Crashed?.Invoke(full * 0.3f, collision.GetContact(0).point, collision); }
                    return;
                }
            }
            Vector3 average = Vector3.zero;
            int contacts = Mathf.Min(collision.contactCount, 4);
            for (int i = 0; i < contacts; i++) average += collision.GetContact(i).point;
            average /= Mathf.Max(1, contacts);

            for (int i = 0; i < contacts; i++)
            {
                ContactPoint contact = collision.GetContact(i);
                Vector3 point = transform.InverseTransformPoint(contact.point);
                Vector3 push = transform.InverseTransformDirection(contact.normal);
                if (Vector3.Dot(push, new Vector3(0f, car.Spec.Half.y, 0f) - point) < 0f) push = -push;
                Dent(point, push, Mathf.Min((change - 1f) * 0.048f, 0.58f) / Mathf.Sqrt(contacts), 0.75f + change * 0.045f);
            }
            Vector3 local = transform.InverseTransformPoint(average);
            StressParts(local, change);
            BendNearestWheel(local, change);

            float frontal = (local.z > car.Spec.Half.z * 0.38f ? 1.3f * FrontArmor : 0.8f) * car.Spec.Toughness;
            // The squared part makes motorway-speed hits far worse than parking bumps.
            float squared = change / 30f;
            float cost = (Mathf.Max(0f, change - 2.5f) * 0.016f + squared * squared * 0.25f) * frontal;
            if (HitBuilding(collision))
            {
                // Walls hurt less than half as much, and a car that was not already nearly done for survives one.
                float before = car.Health;
                LoseHealth(cost * 0.45f);
                if (before > 0.2f) car.Health = Mathf.Max(car.Health, 0.12f);
            }
            else LoseHealth(collision.collider.GetComponentInParent<Beamer.Game.PoliceCar>() != null ? cost * 0.42f : cost); // they want to stop the car, not end it
            Beamer.Effects.Fx.Sparks(average, car.Body.linearVelocity, Mathf.Clamp((int)(change * 3f), 5, 40));
            if (change > 6f) Beamer.Effects.Fx.Wreckage(average, car.Body.linearVelocity, change);
            if (Time.time - lastHit > 0.12f) Crashed?.Invoke(change, average, collision);
            lastHit = Time.time;
        }

        /// <summary>The road, the ground or a slope: nothing with a wall. Those have boxes, the ground has not.</summary>
        private static bool OverGround(Collision collision)
        {
            if (collision.rigidbody != null) return false;
            float up = 0f;
            int count = Mathf.Min(collision.contactCount, 4);
            for (int i = 0; i < count; i++) up += Mathf.Abs(collision.GetContact(i).normal.y);
            up /= Mathf.Max(1, count);
            return up > (collision.collider is MeshCollider ? 0.3f : 0.7f);
        }

        private static bool HitBuilding(Collision collision) => collision.rigidbody == null && collision.collider is BoxCollider
            && collision.collider.name.EndsWith(" Collider") && Mathf.Abs(collision.GetContact(0).normal.y) < 0.5f;

        /// <summary>The boiling engine throws the hood off.</summary>
        public void BlowHood()
        {
            foreach (Part part in parts)
                if (part.Name.Contains("Hood") && part.Transform.gameObject.activeSelf) Detach(part, Vector3.zero, 5f);
        }

        /// <summary>A bullet: a spark, a small dent and a little less health.</summary>
        public void Shot(Vector3 at, float cost)
        {
            LoseHealth(cost * Mathf.Lerp(0.5f, 1f, car.Spec.Toughness));
            Beamer.Effects.Fx.Sparks(at, car.Body.linearVelocity, 5);
            Vector3 point = transform.InverseTransformPoint(at);
            Dent(point, (new Vector3(0f, car.Spec.Half.y, 0f) - point).normalized, 0.035f, 0.3f);
        }

        private void LoseHealth(float amount)
        {
            if (!car.Protected) car.Health = Mathf.Clamp01(car.Health - amount * Beamer.Game.LevelPerks.Damage * Beamer.Core.GameSettings.DamageScale);
        }

        /// <summary>Street furniture snaps off instead of stopping the car, so its damage is worked out from speed and weight.</summary>
        public void HitProp(Vector3 position, Vector3 velocity, float mass)
        {
            float speed = velocity.magnitude;
            if (speed < 8f || mass < 30f) return;
            float weight = mass / 130f, fast = speed / 40f;
            Vector3 point = transform.InverseTransformPoint(position), half = car.Spec.Half;
            LoseHealth(fast * fast * weight * 0.11f * car.Spec.Toughness * (point.z > half.z * 0.38f ? FrontArmor : 1f));
            point = new Vector3(Mathf.Clamp(point.x, -half.x, half.x), half.y, Mathf.Clamp(point.z, -half.z, half.z));
            Vector3 push = -transform.InverseTransformDirection(velocity).normalized;
            Dent(point, push, Mathf.Min(0.2f * fast * weight, 0.25f), 0.6f);
            StressParts(point, speed * weight * 0.14f);
            Beamer.Effects.Fx.Sparks(transform.TransformPoint(point), velocity, (int)(6f + 12f * fast * weight));
        }

        /// <summary>Armor on the nose: 20 percent less damage from the front for every step.</summary>
        private float FrontArmor => car.Spec.TakesArmor ? 1f - 0.2f * Beamer.Game.Garage.Level(car.Spec, Beamer.Game.Upgrade.Armor) : 1f;

        private void Dent(Vector3 point, Vector3 push, float depth, float radius)
        {
            depth *= Mathf.Min(1f, Mathf.Lerp(0.5f, 1f, car.Spec.Toughness)) * (point.z > car.Spec.Half.z * 0.38f ? Mathf.Lerp(0.6f, 1f, FrontArmor) : 1f);
            foreach (Part part in parts)
            {
                if (!part.Transform.gameObject.activeSelf) continue;
                Matrix4x4 toBody = transform.worldToLocalMatrix * part.Transform.localToWorldMatrix;
                float limit = part.Name.Contains("Cabin") || part.Name.Contains("Stripe") ? 0.18f : 0.62f;
                if (!MeshDeformer.Dent(part.Original, part.Current, toBody, point, push, depth, radius, limit)) continue;
                part.Mesh.vertices = part.Current;
                part.Mesh.RecalculateNormals();
                part.Mesh.RecalculateBounds();
            }
        }

        private void StressParts(Vector3 point, float change)
        {
            foreach (Part part in parts)
            {
                if (part.Strength <= 0f || !part.Transform.gameObject.activeSelf) continue;
                float distance = (part.Centre - point).magnitude;
                if (distance > 1.7f) continue;
                part.Stress += change * (1f - distance / 2.2f);
                if (part.Stress > part.Strength) Detach(part, point);
            }
        }

        /// <summary>The end: crumples everything, throws every loose part off and kicks the shell into the air.</summary>
        public void BlowApart()
        {
            Dent(new Vector3(0f, car.Spec.Half.y * 0.5f, 0.4f), Vector3.up, 0.4f, 2.6f);
            foreach (Part part in parts)
                if (part.Strength > 0f && part.Transform.gameObject.activeSelf) Detach(part, Vector3.zero, 9f);
            for (int i = 0; i < 4; i++) car.BendWheel(i, i % 2 == 0 ? -16f : 16f);
            car.Body.linearVelocity = car.Body.linearVelocity * 0.3f + Vector3.up * 10f;
            car.Body.angularVelocity = transform.right * -3.5f + transform.forward * 2.5f;
        }

        private void Detach(Part part, Vector3 point, float blast = 0f)
        {
            GameObject loose = Instantiate(part.Transform.gameObject, part.Transform.position, part.Transform.rotation);
            loose.name = part.Name + " (loose)";
            loose.layer = Beamer.World.CityBuilder.PropLayer;
            Mesh mesh = Instantiate(part.Mesh);
            loose.GetComponent<MeshFilter>().sharedMesh = mesh;
            BoxCollider box = loose.AddComponent<BoxCollider>();
            foreach (Collider own in GetComponentsInChildren<Collider>())
                if (!(own is WheelCollider)) UnityEngine.Physics.IgnoreCollision(box, own);
            box.size = Vector3.Max(box.size, Vector3.one * 0.06f);
            Rigidbody body = loose.AddComponent<Rigidbody>();
            body.mass = 18f;
            Vector3 outward = transform.TransformDirection((part.Centre - new Vector3(0f, 0.5f, 0f)).normalized);
            body.linearVelocity = car.Body.linearVelocity * 0.8f + outward * (3f + blast) + Vector3.up * (2.5f + blast * 0.6f);
            body.angularVelocity = UnityEngine.Random.insideUnitSphere * 6f;
            part.Transform.gameObject.SetActive(false);
            debris.Add(loose);
            Destroy(mesh, 25f);
            Destroy(loose, 25f);
            if (blast <= 0f) PartLost?.Invoke(part.Name.Replace("Car_", "").Split('_')[0].ToUpperInvariant());
        }

        private void BendNearestWheel(Vector3 point, float change)
        {
            if (change < 5f) return;
            int index = (point.z > 0f ? 0 : 2) + (point.x > 0f ? 1 : 0);
            car.BendWheel(index, (point.x > 0f ? 1f : -1f) * (change - 4f) * 0.7f);
        }

        /// <summary>The dents and missing parts of a car, to give them back later.</summary>
        public sealed class Scars { internal readonly Dictionary<string, (Vector3[] Shape, float Stress, bool On)> Parts = new Dictionary<string, (Vector3[], float, bool)>(); }

        public Scars Remember()
        {
            Scars scars = new Scars();
            foreach (Part part in parts) scars.Parts[part.Name] = ((Vector3[])part.Current.Clone(), part.Stress, part.Transform.gameObject.activeSelf);
            return scars;
        }

        public void GiveBack(Scars scars)
        {
            foreach (Part part in parts)
            {
                if (!scars.Parts.TryGetValue(part.Name, out (Vector3[] Shape, float Stress, bool On) old) || old.Shape.Length != part.Current.Length) continue;
                Array.Copy(old.Shape, part.Current, old.Shape.Length);
                part.Mesh.vertices = part.Current;
                part.Mesh.RecalculateNormals();
                part.Mesh.RecalculateBounds();
                part.Stress = old.Stress;
                part.Transform.gameObject.SetActive(old.On);
            }
        }

        /// <summary>Something that a repair kit could fix.</summary>
        public bool Broken
        {
            get
            {
                if (car.Health < 0.985f) return true;
                foreach (Part part in parts) if (!part.Transform.gameObject.activeSelf || part.Stress > 1f) return true;
                return false;
            }
        }

        public void Repair()
        {
            foreach (Part part in parts)
            {
                Array.Copy(part.Original, part.Current, part.Original.Length);
                part.Mesh.vertices = part.Current;
                part.Mesh.RecalculateNormals();
                part.Mesh.RecalculateBounds();
                part.Stress = 0f;
                part.Transform.gameObject.SetActive(true);
            }
            foreach (GameObject loose in debris) if (loose != null) Destroy(loose);
            debris.Clear();
            car.Health = 1f;
            car.StraightenWheels();
        }

        private void OnDestroy()
        {
            if (car != null)
            {
                car.Restored -= Repair;
                car.Moved -= Protect;
            }
            foreach (Part part in parts) if (part.Mesh != null) Destroy(part.Mesh);
        }
    }
}
