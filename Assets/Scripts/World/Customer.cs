using UnityEngine;

namespace Beamer.World
{
    /// <summary>Someone waiting for a pizza. Waves, dodges careless drivers and jumps for joy.</summary>
    public sealed class Customer : MonoBehaviour
    {
        private Transform car;
        private Vector3 home;
        private float cheerTime, leaveTime;
        private bool happy;

        public bool Leaving => leaveTime > 0f;

        public static Customer Create(Transform player, Transform parent)
        {
            GameObject go = CityKit.Spawn("S_Person", 0, Vector3.zero, Quaternion.identity, parent);
            go.name = "Customer";
            Customer customer = go.AddComponent<Customer>();
            customer.car = player;
            go.SetActive(false);
            return customer;
        }

        public void Wait(Vector3 position, int look)
        {
            home = position;
            transform.position = position;
            happy = false;
            leaveTime = 0f;
            GetComponent<MeshFilter>().sharedMesh = CityKit.Get("S_Person", look);
            gameObject.SetActive(true);
        }

        /// <summary>Jumps for joy, and stays.</summary>
        public void Cheer() => happy = true;

        /// <summary>Reacts to the pizza, then goes inside a moment later.</summary>
        public void Leave(bool gotPizza)
        {
            happy = gotPizza;
            cheerTime = 0f;
            leaveTime = 3.5f;
        }

        private void Update()
        {
            Vector3 toCar = car.position - home;
            toCar.y = 0f;
            float distance = toCar.magnitude;
            // Step back when the car gets too close.
            Vector3 dodge = distance < 3.2f && distance > 0.01f ? toCar / distance * (distance - 3.2f) : Vector3.zero;
            cheerTime += Time.deltaTime;
            float hop = happy ? Mathf.Abs(Mathf.Sin(cheerTime * 9f)) * 0.55f : distance < 40f ? Mathf.Abs(Mathf.Sin(cheerTime * 5f)) * 0.16f : 0f;
            transform.position = Vector3.MoveTowards(transform.position, home + dodge, 9f * Time.deltaTime);
            transform.position = new Vector3(transform.position.x, home.y + hop, transform.position.z);
            float sway = Mathf.Sin(cheerTime * (happy ? 14f : 4f)) * (happy ? 12f : 5f);
            if (distance > 0.5f) transform.rotation = Quaternion.LookRotation(toCar) * Quaternion.Euler(0f, 0f, sway);
            if (leaveTime <= 0f) return;
            leaveTime -= Time.deltaTime;
            if (leaveTime <= 0f) gameObject.SetActive(false);
        }
    }
}
