using UnityEngine;

namespace Beamer.Camera
{
    public sealed class ChaseCamera : MonoBehaviour
    {
        [SerializeField] private Transform target;
        [SerializeField] private Vector3 offset = new Vector3(0f, 3f, -7f);
        private void LateUpdate()
        {
            if (target == null) return;
            Vector3 desired = target.TransformPoint(offset);
            transform.position = Vector3.Lerp(transform.position, desired, 1f - Mathf.Exp(-6f * Time.deltaTime));
            Quaternion rotation = Quaternion.LookRotation(target.position + target.forward * 2f - transform.position);
            transform.rotation = Quaternion.Slerp(transform.rotation, rotation, 1f - Mathf.Exp(-8f * Time.deltaTime));
        }
        public void SetTarget(Transform value) => target = value;
    }
}
