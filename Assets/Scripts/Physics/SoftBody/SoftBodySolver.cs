using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace Beamer.Physics.SoftBody
{
    public sealed class SoftBodySolver : MonoBehaviour
    {
        [SerializeField] private Vector3[] initialNodes;
        [SerializeField] private int[] beamPairs;
        [SerializeField] private float stiffness = 850f;
        [SerializeField] private float damping = 14f;
        [SerializeField] private float deformationThreshold = 0.16f;
        [SerializeField] private float plasticity = 0.035f;
        [SerializeField] private float groundY = 0.05f;
        [SerializeField] private float nodeRadius = 0.06f;
        [SerializeField] private int substeps = 2;

        private NativeArray<float3> positions;
        private NativeArray<float3> velocities;
        private NativeArray<float> masses;
        private NativeArray<int2> beams;
        private NativeArray<float> restLengths;
        private NativeArray<float> originalLengths;
        private NativeArray<float3> beamForces;
        private NativeArray<float3> nodeForces;
        private bool initialized;
        private Transform pusher;
        private Bounds pusherBounds;
        private Rigidbody pusherBody;

        public int NodeCount => initialized ? positions.Length : 0;
        public int BeamCount => initialized ? beams.Length : 0;
        public Vector3 GetNodePosition(int index) => initialized ? (Vector3)positions[index] : Vector3.zero;

        private void Awake() => Initialize();

        /// <summary>A box (the car) that shoves nodes out of its way.</summary>
        public void SetPusher(Rigidbody body, Bounds localBounds)
        {
            pusherBody = body;
            pusher = body.transform;
            pusherBounds = localBounds;
        }

        public void InitializeData(Vector3[] nodes, int[] pairs)
        {
            initialNodes = nodes;
            beamPairs = pairs;
            Initialize();
        }

        private void Initialize()
        {
            if (initialized || initialNodes == null || beamPairs == null || beamPairs.Length % 2 != 0)
                return;

            int nodeCount = initialNodes.Length;
            int beamCount = beamPairs.Length / 2;
            positions = new NativeArray<float3>(nodeCount, Allocator.Persistent);
            velocities = new NativeArray<float3>(nodeCount, Allocator.Persistent);
            masses = new NativeArray<float>(nodeCount, Allocator.Persistent);
            beams = new NativeArray<int2>(beamCount, Allocator.Persistent);
            restLengths = new NativeArray<float>(beamCount, Allocator.Persistent);
            originalLengths = new NativeArray<float>(beamCount, Allocator.Persistent);
            beamForces = new NativeArray<float3>(beamCount, Allocator.Persistent);
            nodeForces = new NativeArray<float3>(nodeCount, Allocator.Persistent);

            for (int i = 0; i < nodeCount; i++)
            {
                positions[i] = transform.TransformPoint(initialNodes[i]);
                masses[i] = 1f;
            }
            for (int i = 0; i < beamCount; i++)
            {
                int a = beamPairs[i * 2];
                int b = beamPairs[i * 2 + 1];
                if (a < 0 || a >= nodeCount || b < 0 || b >= nodeCount || a == b)
                {
                    DisposeArrays();
                    Debug.LogError("SoftBodySolver has an invalid beam endpoint.", this);
                    return;
                }
                beams[i] = new int2(a, b);
                restLengths[i] = originalLengths[i] = math.distance(positions[a], positions[b]);
            }
            initialized = true;
        }

        private void FixedUpdate()
        {
            if (!initialized) return;
            // Nobody can see a far-away crate settle, so skip the work.
            if (pusher != null && (pusher.position - (Vector3)positions[0]).sqrMagnitude > 90f * 90f) return;
            int count = math.max(1, substeps);
            float dt = Time.fixedDeltaTime / count;
            for (int step = 0; step < count; step++)
            {
                // These bodies are tiny: running the Burst jobs in place is much cheaper than waking worker threads.
                new BeamForceJob
                {
                    Positions = positions, Velocities = velocities, Beams = beams,
                    RestLengths = restLengths, OriginalLengths = originalLengths, Forces = beamForces,
                    Stiffness = stiffness, Damping = damping,
                    DeformationThreshold = deformationThreshold, Plasticity = plasticity
                }.Run(beams.Length);
                new IntegrateNodesJob
                {
                    Positions = positions, Velocities = velocities, Masses = masses,
                    Beams = beams, BeamForces = beamForces, Forces = nodeForces,
                    Dt = dt, GroundY = groundY, NodeRadius = nodeRadius
                }.Run();
            }
            PushNodes();
            KeepInShape();
        }

        /// <summary>A crate that got torn apart by a hard hit goes back to its first shape instead of trailing across the map.</summary>
        private void KeepInShape()
        {
            float3 middle = float3.zero;
            for (int i = 0; i < positions.Length; i++) middle += positions[i];
            middle /= positions.Length;
            for (int i = 0; i < positions.Length; i++)
            {
                if (math.lengthsq(positions[i] - middle) < 2.6f * 2.6f) continue; // false for NaN as well
                bool broken = !math.all(math.isfinite(middle));
                Vector3 centre = broken ? transform.position : new Vector3(middle.x, 1f, middle.z);
                for (int n = 0; n < positions.Length; n++)
                {
                    positions[n] = centre + initialNodes[n];
                    velocities[n] = float3.zero;
                }
                originalLengths.CopyTo(restLengths);
                return;
            }
        }

        private void PushNodes()
        {
            if (pusher == null) return;
            Vector3 extents = pusherBounds.extents + Vector3.one * nodeRadius;
            for (int i = 0; i < positions.Length; i++)
            {
                Vector3 local = pusher.InverseTransformPoint(positions[i]) - pusherBounds.center;
                Vector3 depth = new Vector3(extents.x - Mathf.Abs(local.x), extents.y - Mathf.Abs(local.y), extents.z - Mathf.Abs(local.z));
                if (depth.x <= 0f || depth.y <= 0f || depth.z <= 0f) continue;
                int axis = depth.x < depth.y ? (depth.x < depth.z ? 0 : 2) : (depth.y < depth.z ? 1 : 2);
                // Push back out through the face the node came in by; the nearest face would let the car slip inside the crate.
                Vector3 motion = pusher.InverseTransformDirection((Vector3)velocities[i] - pusherBody.GetPointVelocity(positions[i]));
                Vector3 before = local - motion * (Time.fixedDeltaTime * 1.5f);
                if (Mathf.Abs(before.z) >= extents.z) axis = 2;
                else if (Mathf.Abs(before.x) >= extents.x) axis = 0;
                Vector3 normal = Vector3.zero;
                normal[axis] = local[axis] >= 0f ? 1f : -1f;
                local[axis] = extents[axis] * normal[axis];
                Vector3 world = pusher.TransformPoint(local + pusherBounds.center);
                world.y = Mathf.Max(world.y, groundY + nodeRadius);
                float3 outward = pusher.TransformDirection(normal);
                float3 relative = velocities[i] - (float3)pusherBody.GetPointVelocity(world);
                float into = math.dot(relative, outward);
                if (into < 0f) velocities[i] -= outward * into;
                positions[i] = world;
            }
        }

        [BurstCompile]
        private struct BeamForceJob : IJobParallelFor
        {
            [ReadOnly] public NativeArray<float3> Positions;
            [ReadOnly] public NativeArray<float3> Velocities;
            [ReadOnly] public NativeArray<int2> Beams;
            [ReadOnly] public NativeArray<float> OriginalLengths;
            public NativeArray<float> RestLengths;
            [WriteOnly] public NativeArray<float3> Forces;
            public float Stiffness, Damping, DeformationThreshold, Plasticity;

            public void Execute(int index)
            {
                int2 beam = Beams[index];
                float3 delta = Positions[beam.y] - Positions[beam.x];
                float length = math.length(delta);
                if (length < 1e-6f) { Forces[index] = float3.zero; return; }
                float rest = RestLengths[index];
                float strain = (length - rest) / math.max(rest, 1e-5f);
                if (math.abs(strain) > DeformationThreshold)
                {
                    float change = math.clamp(length - rest, -Plasticity, Plasticity);
                    RestLengths[index] = math.clamp(rest + change, OriginalLengths[index] * 0.45f, OriginalLengths[index] * 1.35f);
                    rest = RestLengths[index];
                }
                float3 direction = delta / length;
                float relativeSpeed = math.dot(Velocities[beam.y] - Velocities[beam.x], direction);
                Forces[index] = direction * (Stiffness * (length - rest) + Damping * relativeSpeed);
            }
        }

        [BurstCompile]
        private struct IntegrateNodesJob : IJob
        {
            public NativeArray<float3> Positions;
            public NativeArray<float3> Velocities;
            [ReadOnly] public NativeArray<float> Masses;
            [ReadOnly] public NativeArray<int2> Beams;
            [ReadOnly] public NativeArray<float3> BeamForces;
            public NativeArray<float3> Forces;
            public float Dt, GroundY, NodeRadius;

            public void Execute()
            {
                for (int i = 0; i < Forces.Length; i++) Forces[i] = new float3(0f, -9.81f * Masses[i], 0f);
                // One pass over the beams. (This used to rescan every beam for every node.)
                for (int i = 0; i < Beams.Length; i++)
                {
                    int2 beam = Beams[i];
                    Forces[beam.x] += BeamForces[i];
                    Forces[beam.y] -= BeamForces[i];
                }
                for (int i = 0; i < Positions.Length; i++) Integrate(i);
            }

            private void Integrate(int index)
            {
                float3 velocity = Velocities[index] + Forces[index] / math.max(Masses[index], 1e-4f) * Dt;
                velocity *= 0.999f;
                float3 position = Positions[index] + velocity * Dt;
                if (position.y < GroundY + NodeRadius)
                {
                    position.y = GroundY + NodeRadius;
                    if (velocity.y < 0f) velocity.y *= -0.12f;
                    velocity.xz *= 0.82f;
                }
                Positions[index] = position;
                Velocities[index] = velocity;
            }
        }

        private void OnDestroy() => DisposeArrays();

        private void DisposeArrays()
        {
            if (positions.IsCreated) positions.Dispose();
            if (velocities.IsCreated) velocities.Dispose();
            if (masses.IsCreated) masses.Dispose();
            if (beams.IsCreated) beams.Dispose();
            if (restLengths.IsCreated) restLengths.Dispose();
            if (originalLengths.IsCreated) originalLengths.Dispose();
            if (beamForces.IsCreated) beamForces.Dispose();
            if (nodeForces.IsCreated) nodeForces.Dispose();
            initialized = false;
        }
    }
}
