using UnityEngine;

namespace Beamer.Vehicle
{
    [RequireComponent(typeof(CharacterController))]
    public sealed class CubeCarController : MonoBehaviour
    {
        [SerializeField] private float acceleration = 10f;
        [SerializeField] private float maxSpeed = 18f;
        [SerializeField] private float brakePower = 16f;
        [SerializeField] private float steeringRate = 90f;
        [SerializeField] private float gravity = 20f;
        private CharacterController controller;
        private float speed;
        private float verticalSpeed;
        public float Speed => speed;

        private void Awake() => controller = GetComponent<CharacterController>();

        private void Update()
        {
            float throttle = Beamer.Input.DriveInput.Throttle - Beamer.Input.DriveInput.Brake;
            speed += throttle * acceleration * Time.deltaTime;
            if (Mathf.Abs(throttle) < 0.01f) speed = Mathf.MoveTowards(speed, 0f, 1.5f * Time.deltaTime);
            speed = Mathf.MoveTowards(speed, 0f, Beamer.Input.DriveInput.Brake * brakePower * Time.deltaTime);
            speed = Mathf.Clamp(speed, -maxSpeed * 0.4f, maxSpeed);
            float steerScale = Mathf.Clamp01(Mathf.Abs(speed) / 2f);
            transform.Rotate(0f, Beamer.Input.DriveInput.Steering * steeringRate * steerScale * Time.deltaTime, 0f);
            verticalSpeed = controller.isGrounded ? -1f : verticalSpeed - gravity * Time.deltaTime;
            Vector3 velocity = transform.forward * speed;
            velocity.y = verticalSpeed;
            controller.Move(velocity * Time.deltaTime);
        }
    }
}
