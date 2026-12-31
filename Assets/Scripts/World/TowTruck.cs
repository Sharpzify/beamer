using UnityEngine;

namespace Beamer.World
{
    /// <summary>The tow truck on the road. It is only moved around, nothing can bump into it, and it is gone again after a few seconds.</summary>
    public sealed class TowTruck : MonoBehaviour
    {
        private readonly Transform[] wheels = new Transform[MoreModels.TowWheels.Length];
        private Light lamp;
        private float turned, height;
        private bool standing;

        public static TowTruck Create(Transform parent)
        {
            GameObject go = new GameObject("Tow Truck");
            go.transform.SetParent(parent, false);
            TowTruck truck = go.AddComponent<TowTruck>();
            CityKit.Spawn("V_TowTruck", 0, Vector3.zero, Quaternion.identity, go.transform);
            for (int i = 0; i < truck.wheels.Length; i++)
                truck.wheels[i] = CityKit.Spawn("V_TowWheel", 0, MoreModels.TowWheels[i], Quaternion.identity, go.transform).transform;
            GameObject bulb = new GameObject("Beacon");
            bulb.transform.SetParent(go.transform, false);
            bulb.transform.localPosition = MoreModels.TowLamp;
            truck.lamp = bulb.AddComponent<Light>();
            truck.lamp.type = LightType.Point;
            truck.lamp.color = new Color(1f, 0.62f, 0.12f);
            truck.lamp.range = 13f;
            truck.lamp.shadows = LightShadows.None;
            return truck;
        }

        /// <summary>Puts it on the ground at this place. The wheels turn by as much as it moved.</summary>
        public void Stand(Vector3 at, Vector3 facing)
        {
            facing.y = 0f;
            facing.Normalize();
            at.y = standing ? height : WorldMap.FromHome(at.x, at.z) < WorldMap.HomeHalf ? 0f : WorldMap.Surface(at.x, at.z);
            float front = Beamer.Game.PoliceCar.Ground(at + facing * 1.9f), back = Beamer.Game.PoliceCar.Ground(at - facing * 1.8f), middle = (front + back) * 0.5f;
            // No jumps where the ground has a step.
            height = standing ? Mathf.Lerp(height, middle, 1f - Mathf.Exp(-14f * Time.deltaTime)) : middle;
            at.y = height;
            if (standing) turned += Vector3.Dot(at - transform.position, facing) / MoreModels.TowWheel * Mathf.Rad2Deg;
            standing = true;
            transform.SetPositionAndRotation(at, Quaternion.LookRotation(new Vector3(facing.x, Mathf.Clamp((front - back) / 3.7f, -0.35f, 0.35f), facing.z)));
            foreach (Transform wheel in wheels) wheel.localRotation = Quaternion.Euler(turned, 0f, 0f);
        }

        private void Update() => lamp.intensity = Mathf.Repeat(Time.time * 2.2f, 1f) < 0.5f ? 14f : 1.5f;
    }
}
