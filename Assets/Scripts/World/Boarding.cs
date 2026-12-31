using System;
using Beamer.Effects;
using UnityEngine;

namespace Beamer.World
{
    /// <summary>One door of a car: where to stand, where it hinges and where the seat behind it is. Everything is measured in the car's own space.</summary>
    public struct DoorWay
    {
        public Transform Car, Real;
        /// <summary>-1 for the left side, 1 for the right.</summary>
        public float Side;
        public float Hinge, Length, Wide, Low, Belt, High, RoofWide;
        /// <summary>Between the shoulders of whoever sits there.</summary>
        public Vector3 Seat;
        public float Scale;
        public Swatch Paint;

        /// <summary>The place on the ground next to the door.</summary>
        public Vector3 Outside
        {
            get
            {
                Vector3 at = Car.TransformPoint(new Vector3(Side * (Wide + 0.6f), 0.3f, Hinge - Length * 0.6f));
                at.y = Beamer.Game.PoliceCar.Ground(at);
                return at;
            }
        }

        /// <summary>The three kinds of cars in traffic. Row 0 is the front.</summary>
        public static DoorWay Of(Transform car, string kind, float side, Swatch paint, int row = 0)
        {
            bool van = kind == "C_Van", hatch = kind == "C_Hatch";
            DoorWay door = new DoorWay
            {
                Car = car, Side = side, Paint = paint, Length = 1f, Hinge = van ? 1.62f : hatch ? 0.84f : 1.02f, Wide = van ? 0.935f : 0.885f, Low = 0.36f, Belt = van ? 1.08f : 0.9f,
                High = van ? 1.84f : 1.38f, RoofWide = van ? 0.93f : 0.69f, Seat = new Vector3(side * 0.38f, van ? 1.45f : 1.08f, van ? 1.0f : hatch ? 0.2f : 0.38f), Scale = van ? 1f : 0.85f
            };
            if (row > 0) { door.Hinge -= van ? 1.7f : 1.15f; door.Seat.z -= van ? 1.7f : 1.15f; }
            return door;
        }

        /// <summary>The front door of the player's car, with the real door if it is still on.</summary>
        public static DoorWay Player(Beamer.Vehicle.CubeCarController car, float side) => Of(car.transform, car.Spec, side);

        public static DoorWay Of(Transform car, Beamer.Game.CarSpec spec, float side)
        {
            if (spec.Kind != null) return Of(car, spec.Kind, side, spec.Paint);
            Beamer.Game.Cabin c = spec.Cabin;
            DoorWay door = new DoorWay
            {
                Car = car, Side = side, Paint = Swatch.TrimDark, Length = 1.05f, Hinge = c.Seat.z + 0.75f, Wide = spec.Half.x + 0.03f, Low = c.Belt - 0.55f, Belt = c.Belt,
                High = c.Belt, RoofWide = spec.Half.x, Seat = c.Seat, Scale = c.Scale
            };
            foreach (MeshFilter part in car.GetComponentsInChildren<MeshFilter>())
            {
                if (!part.name.StartsWith("Car_Door")) continue;
                Bounds b = part.sharedMesh.bounds;
                Vector3 middle = car.InverseTransformPoint(part.transform.TransformPoint(b.center));
                if (middle.x * side < 0f) continue;
                Vector3 size = car.InverseTransformVector(part.transform.TransformVector(b.size));
                door.Real = part.transform;
                door.Length = Mathf.Abs(size.z);
                door.Hinge = middle.z + door.Length * 0.5f;
                door.Low = middle.y - Mathf.Abs(size.y) * 0.5f;
                door.Belt = door.High = middle.y + Mathf.Abs(size.y) * 0.5f;
                door.Wide = Mathf.Abs(middle.x);
            }
            return door;
        }
    }

    /// <summary>Somebody gets into or out of a car: the door swings open, they fold themselves in or out, and it shuts.</summary>
    public sealed class Boarding : MonoBehaviour
    {
        private Figure figure;
        private DoorWay door;
        private Action done;
        private bool entering, opened, shut;
        private float time, seconds;
        private Vector3 outside, realAt;
        private Quaternion realTurn;
        private Transform leaf;
        private readonly Mesh[] made = new Mesh[2];

        public static Boarding Begin(Figure who, DoorWay way, bool enter, float seconds, Action finished)
        {
            GameObject go = new GameObject("Boarding");
            go.transform.SetParent(way.Car, false);
            Boarding boarding = go.AddComponent<Boarding>();
            boarding.figure = who;
            boarding.door = way;
            boarding.entering = enter;
            boarding.seconds = seconds;
            boarding.done = finished;
            boarding.outside = way.Outside;
            boarding.Build();
            boarding.Apply(0f);
            return boarding;
        }

        private void Build()
        {
            float s = door.Side, x = door.Wide + 0.008f, z0 = door.Hinge - door.Length, z1 = door.Hinge;
            // What is behind the door: just darkness.
            ChunkBuilder hole = new ChunkBuilder();
            Side(hole, new Vector3(s * x, door.Low, 0f), new Vector3(s * x, door.Belt, 0f), z0, z1, Swatch.Black);
            if (door.High > door.Belt + 0.05f) Side(hole, new Vector3(s * (door.Wide - 0.055f), door.Belt, 0f), new Vector3(s * (door.RoofWide + 0.012f), door.High, 0f), z0 + 0.06f, z1 - 0.22f, Swatch.Black);
            made[0] = hole.Build("Door Hole");
            View("Hole", transform, made[0]);
            if (door.Real != null)
            {
                realAt = door.Real.localPosition;
                realTurn = door.Real.localRotation;
                return;
            }
            ChunkBuilder panel = new ChunkBuilder();
            Figure.Block(panel, new Vector3(s * 0.02f, door.Low, -door.Length * 0.5f), new Vector2(0.05f, door.Length), new Vector2(0.05f, door.Length), door.Belt - door.Low, (int)door.Paint);
            if (door.High > door.Belt + 0.05f)
            {
                float lean = (door.RoofWide - door.Wide) * s, tall = door.High - door.Belt;
                Vector3 P(float z, float up) => new Vector3(s * 0.0f + lean * up, door.Belt - 0f + tall * up, z);
                float a = -door.Length + 0.06f, b = -0.02f, c = -0.24f;
                panel.Quad(P(a, 0f), P(a, 1f), P(c, 1f), P(b, 0f), Swatch.GlassDark);
                panel.Quad(P(b, 0f), P(c, 1f), P(a, 1f), P(a, 0f), Swatch.GlassDark);
            }
            made[1] = panel.Build("Door");
            leaf = View("Door", transform, made[1]);
            leaf.localPosition = new Vector3(s * x, 0f, z1);
        }

        /// <summary>A flat piece of the side of the car that is seen from outside.</summary>
        private void Side(ChunkBuilder b, Vector3 low, Vector3 high, float z0, float z1, Swatch color)
        {
            Vector3 At(Vector3 p, float z) => new Vector3(p.x, p.y, z);
            if (door.Side > 0f) b.Quad(At(low, z0), At(high, z0), At(high, z1), At(low, z1), color);
            else b.Quad(At(low, z1), At(high, z1), At(high, z0), At(low, z0), color);
        }

        private static Transform View(string title, Transform parent, Mesh mesh)
        {
            GameObject go = new GameObject(title);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer view = go.AddComponent<MeshRenderer>();
            view.sharedMaterial = CityKit.Palette;
            view.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        private static float Smooth(float t) => Mathf.SmoothStep(0f, 1f, t);

        private void Apply(float t)
        {
            float open = Smooth(t / 0.28f) * (1f - Smooth((t - 0.76f) / 0.24f)), into = Smooth((t - 0.2f) / 0.54f);
            if (!entering) into = 1f - Smooth((t - 0.18f) / 0.56f);
            float angle = -door.Side * 68f * open;
            if (leaf != null) leaf.localRotation = Quaternion.Euler(0f, angle, 0f);
            else if (door.Real != null)
            {
                door.Real.localPosition = realAt;
                door.Real.localRotation = realTurn;
                door.Real.RotateAround(door.Car.TransformPoint(new Vector3(door.Side * door.Wide, 0f, door.Hinge)), door.Car.up, angle);
            }
            if (figure == null || figure.Limp) return;
            Vector3 seat = door.Car.TransformPoint(door.Seat - Vector3.up * (Figure.Shoulder * door.Scale)), out3 = door.Car.right * door.Side;
            Vector3 at = Vector3.Lerp(outside, seat, into);
            at.y = Mathf.Lerp(outside.y, seat.y, Smooth(into)) + Mathf.Sin(into * Mathf.PI) * 0.1f;
            Quaternion facing = Quaternion.LookRotation(Vector3.ProjectOnPlane(entering ? -out3 : out3, Vector3.up)), ahead = door.Car.rotation;
            figure.transform.SetPositionAndRotation(at, Quaternion.Slerp(facing, ahead, Smooth(into * 1.15f)));
            figure.transform.localScale = Vector3.one * Mathf.Lerp(1f, door.Scale, into);
            figure.Sit(into);
        }

        private void LateUpdate()
        {
            if (door.Car == null) { Finish(); return; }
            time += Time.deltaTime / seconds;
            if (!opened) { opened = true; CarAudio.Thunk(0.16f); }
            if (!shut && time > 0.94f) { shut = true; CarAudio.Thunk(0.32f); }
            Apply(Mathf.Clamp01(time));
            if (time >= 1f) Finish();
        }

        private void Finish()
        {
            if (done == null) return;
            Restore();
            Action call = done;
            done = null;
            if (figure != null && !entering && !figure.Limp)
            {
                figure.transform.localPosition = Vector3.zero;
                figure.transform.localRotation = Quaternion.identity;
                figure.transform.localScale = Vector3.one;
            }
            call();
            Destroy(gameObject);
        }

        private void Restore()
        {
            if (door.Real == null) return;
            door.Real.localPosition = realAt;
            door.Real.localRotation = realTurn;
            door.Real = null;
        }

        private void OnDestroy()
        {
            Restore();
            foreach (Mesh mesh in made) if (mesh != null) Destroy(mesh);
            // The car is gone, and whoever was getting in or out must not hang there forever.
            Action call = done;
            done = null;
            call?.Invoke();
        }
    }
}
