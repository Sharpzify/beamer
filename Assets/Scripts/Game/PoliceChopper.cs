using Beamer.World;
using UnityEngine;

namespace Beamer.Game
{
    /// <summary>The helicopter: a scout. It looks for the player with its light, stays above them, and tells the cars where to go. It has to refuel after a while.</summary>
    public sealed class PoliceChopper : MonoBehaviour
    {
        private Police force;
        private Transform rotor;
        private Vector3 velocity;
        private float height, yaw, lookIn, spin;

        public bool Leaving { get; set; }
        public bool Gone { get; private set; }
        public bool Sees { get; private set; }
        public Vector3 Lamp => transform.TransformPoint(0f, -0.1f, 1.9f);

        public static PoliceChopper Create(Police owner)
        {
            GameObject go = new GameObject("Police Helicopter");
            go.transform.SetParent(owner.transform, false);
            PoliceChopper chopper = go.AddComponent<PoliceChopper>();
            chopper.force = owner;
            go.AddComponent<MeshFilter>().sharedMesh = PoliceModels.Chopper;
            go.AddComponent<MeshRenderer>().sharedMaterial = CityKit.Palette;
            GameObject blades = new GameObject("Rotor");
            blades.transform.SetParent(go.transform, false);
            blades.transform.localPosition = new Vector3(0f, 2.2f, -0.3f);
            blades.AddComponent<MeshFilter>().sharedMesh = PoliceModels.Rotor;
            blades.AddComponent<MeshRenderer>().sharedMaterial = CityKit.Palette;
            chopper.rotor = blades.transform;
            Transform player = owner.Car.Me;
            go.transform.position = player.position - player.forward * 150f + Vector3.up * 60f;
            chopper.height = go.transform.position.y;
            return chopper;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            spin += dt * 1300f;
            rotor.localRotation = Quaternion.Euler(0f, spin, 0f);
            Transform player = force.Car.Me; // whoever is outside the car, never the empty car
            Vector3 travel = force.Car.Motion;
            travel.y = 0f;
            Vector3 ahead = force.Spotted && travel.sqrMagnitude > 25f ? travel.normalized : Quaternion.Euler(0f, Time.time * 14f, 0f) * Vector3.forward; // circles over a car that stands still
            Vector3 centre = force.Spotted ? player.position + travel * 0.5f : force.Searchlight;
            Vector3 goal = Leaving ? transform.position + transform.forward * 60f : centre - ahead * 17f + Vector3.Cross(Vector3.up, ahead) * 6f;
            Vector3 to = goal - transform.position;
            to.y = 0f;
            Vector3 wanted = Vector3.ClampMagnitude(to * 0.9f, 44f);
            Vector3 before = velocity;
            velocity = Vector3.Lerp(velocity, wanted, 1f - Mathf.Exp(-1.7f * dt));

            // Over the roofs.
            lookIn -= dt;
            if (lookIn <= 0f)
            {
                lookIn = 0.25f;
                Vector3 next = transform.position + velocity * 0.9f;
                float under = centre.y;
                for (int i = 0; i < 2; i++)
                {
                    Vector3 p = i == 0 ? transform.position : next;
                    if (UnityEngine.Physics.SphereCast(new Vector3(p.x, centre.y + 160f, p.z), 4f, Vector3.down, out RaycastHit hit, 200f, 1, QueryTriggerInteraction.Ignore)) under = Mathf.Max(under, hit.point.y);
                }
                roof = under;
                Vector3 from = transform.position - Vector3.up, target = player.position + Vector3.up;
                // Once it has lost them, only what the searchlight falls on counts.
                Sees = !Leaving && (target - from).sqrMagnitude < 75f * 75f && (force.Spotted || (target - force.Searchlight).sqrMagnitude < 17f * 17f) && !(UnityEngine.Physics.Linecast(from, target, out RaycastHit wall, 1, QueryTriggerInteraction.Ignore) && wall.rigidbody == null);
            }
            float level = Leaving ? roof + 70f : Mathf.Max(centre.y + 21f, roof + 11f);
            height = Mathf.Lerp(height, level, 1f - Mathf.Exp(-1.4f * dt));
            Vector3 position = transform.position + velocity * dt;
            position.y = height + Mathf.Sin(Time.time * 1.3f) * 0.4f;

            Vector3 face = Leaving || velocity.magnitude > 14f ? velocity : centre - transform.position;
            face.y = 0f;
            if (face.sqrMagnitude > 1f) yaw = Mathf.LerpAngle(yaw, Quaternion.LookRotation(face).eulerAngles.y, 1f - Mathf.Exp(-2.2f * dt));
            Vector3 local = Quaternion.Euler(0f, -yaw, 0f) * (velocity * 0.45f + (velocity - before) / dt * 0.5f);
            Quaternion tilt = Quaternion.Euler(Mathf.Clamp(local.z, -14f, 20f), yaw, Mathf.Clamp(-local.x, -18f, 18f));
            transform.SetPositionAndRotation(position, Quaternion.Slerp(transform.rotation, tilt, 1f - Mathf.Exp(-4f * dt)));
            if (Leaving && (position - player.position).sqrMagnitude > 260f * 260f) Gone = true;
        }

        private float roof;
    }
}
