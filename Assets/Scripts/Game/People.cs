using System;
using System.Collections.Generic;
using Beamer.Effects;
using Beamer.World;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Beamer.Game
{
    /// <summary>
    /// The people on the pavements. They stroll, look, run away, and when they see something they should not have seen, one of
    /// them takes out a phone, walks off and calls the police. Without a witness nobody comes.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // only constants
    public sealed class People : MonoBehaviour
    {
        private const float Hears = 52f;
        public readonly List<Passer> All = new List<Passer>();
        private Beamer.Vehicle.CubeCarController car;
        private TrafficManager traffic;
        private UnityEngine.Camera view;
        private float spawnIn = 1f;
        private readonly List<(TrafficCar Car, float Until, Action<Passer> Out)> victims = new List<(TrafficCar, float, Action<Passer>)>();

        public static People Create(Beamer.Vehicle.CubeCarController player, TrafficManager cars)
        {
            People people = new GameObject("People").AddComponent<People>();
            people.car = player;
            people.traffic = cars;
            people.view = UnityEngine.Camera.main;
            return people;
        }

        public Beamer.Vehicle.CubeCarController Car => car;

        /// <summary>The one who is on the phone, if anybody is.</summary>
        public Passer Caller { get { foreach (Passer passer in All) if (passer != null && passer.Calling) return passer; return null; } }

        private static bool Open(Vector3 from, Vector3 to) =>
            Police.Open(from, to);

        /// <summary>Somebody who could have seen what happened there: first those on foot, then drivers in other cars.</summary>
        public bool FindWitness(Vector3 place, out Passer passer, out TrafficCar driver)
        {
            passer = null;
            driver = null;
            float best = Hears * Hears;
            Vector3 at = place + Vector3.up;
            foreach (Passer one in All)
            {
                if (one == null || !one.Fit) continue;
                float away = (one.transform.position - place).sqrMagnitude;
                if (away >= best || !Open(one.transform.position + Vector3.up * 1.6f, at)) continue;
                best = away;
                passer = one;
            }
            if (passer != null) return true;
            best = 46f * 46f;
            void Look(List<TrafficCar> cars)
            {
                foreach (TrafficCar one in cars)
                {
                    if (one == null || !one.gameObject.activeSelf || !one.Driven || one.Wrecked || one.HeldUp || !one.Stealable || one.Body.linearVelocity.sqrMagnitude > 17f * 17f) continue;
                    float away = (one.transform.position - place).sqrMagnitude;
                    if (away >= best || !Open(one.transform.position + Vector3.up * 1.2f, at)) continue;
                    best = away;
                    found = one;
                }
            }
            found = null;
            Look(traffic.Cars);
            driver = found;
            found = null;
            return driver != null;
        }

        private TrafficCar found;

        /// <summary>A driver stops and gets out to make the call.</summary>
        public void StepOut(TrafficCar from, Action<Passer> ready)
        {
            from.HeldUp = true;
            victims.Add((from, Time.time + 5f, ready));
        }

        /// <summary>Somebody was knocked over by the player's car.</summary>
        public event Action RunOver;
        internal void Hurt(Rigidbody by) { if (by == car.Body && !car.Empty) RunOver?.Invoke(); }

        /// <summary>Somebody hears a shot or sees a crash: everybody close by runs.</summary>
        public void Scare(Vector3 from, float reach)
        {
            foreach (Passer passer in All) if (passer != null && (passer.transform.position - from).sqrMagnitude < reach * reach) passer.Scare(from);
        }

        public void Clear()
        {
            foreach (Passer passer in All) if (passer != null) Destroy(passer.gameObject);
            All.Clear();
            foreach ((TrafficCar one, _, _) in victims) if (one != null) one.HeldUp = false;
            victims.Clear();
            spawnIn = 1f;
        }

        public Passer Adopt(Figure figure, Vector3 position, Quaternion turn)
        {
            Passer passer = Passer.Create(this, figure, position, turn);
            All.Add(passer);
            return passer;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f || car == null) return;
            Vector3 me = car.Place;
            for (int i = victims.Count - 1; i >= 0; i--)
            {
                (TrafficCar one, float until, Action<Passer> ready) = victims[i];
                if (one == null || !one.gameObject.activeSelf || one.Wrecked || Time.time > until) { if (one != null) one.HeldUp = false; victims.RemoveAt(i); continue; }
                if (one.Body.linearVelocity.sqrMagnitude > 0.6f) continue;
                victims.RemoveAt(i);
                DoorWay door = DoorWay.Of(one.transform, one.Kind, -1f, one.PaintSwatch);
                Passer passer = Adopt(null, door.Outside, Quaternion.LookRotation(-one.transform.right));
                passer.LeaveCar(one, door);
                ready(passer);
            }
            for (int i = All.Count - 1; i >= 0; i--)
            {
                if (All[i] == null) { All.RemoveAt(i); continue; }
                if (!All[i].Gone && ((All[i].transform.position - me).sqrMagnitude < 95f * 95f || All[i].Calling)) continue;
                Destroy(All[i].gameObject);
                All.RemoveAt(i);
            }
            spawnIn -= dt;
            if (spawnIn > 0f) return;
            spawnIn = 0.35f;
            int most = Beamer.Core.GameSettings.StreetItems.Value == 0 ? 3 : Beamer.Core.GameSettings.StreetItems.Value == 1 ? 5 : 7;
            if (All.Count >= most || me.y < -100f || car.Motion.sqrMagnitude > 38f * 38f) return;
            if (!Passer.FindPath(me, car.Motion, out Passer.Path path, out float along, out Vector3 spot)) return;
            Vector3 screen = view.WorldToViewportPoint(spot + Vector3.up);
            bool seen = screen.z > 0f && screen.x > -0.05f && screen.x < 1.05f && Open(view.transform.position, spot + Vector3.up * 1.5f);
            if ((spot - me).magnitude < (seen ? 62f : 22f)) return;
            foreach (Passer other in All) if ((other.transform.position - spot).sqrMagnitude < 81f) return;
            Passer walker = Adopt(null, spot, Quaternion.identity);
            walker.Stroll(path, along);
        }
    }

    /// <summary>One of them.</summary>
    public sealed class Passer : MonoBehaviour
    {
        /// <summary>A way to walk: around a block of the city, or along a street of a town.</summary>
        public struct Path
        {
            public bool City;
            public Vector3 Centre;
            public WildRoad Road;
            public float Side;
            private const float Half = 24.1f;

            public float Length => City ? Half * 8f : Road.Points.Count - 1.01f;

            /// <summary>In the city measured in metres, on roads in points of their line.</summary>
            public Vector3 At(float s)
            {
                if (City)
                {
                    s = Mathf.Repeat(s, Half * 8f);
                    int side = (int)(s / (Half * 2f));
                    float along = s - side * Half * 2f - Half;
                    Vector3 local = side == 0 ? new Vector3(along, 0f, -Half) : side == 1 ? new Vector3(Half, 0f, along) : side == 2 ? new Vector3(-along, 0f, Half) : new Vector3(-Half, 0f, -along);
                    return Centre + local;
                }
                s = Mathf.Clamp(s, 0f, Road.Points.Count - 1.01f);
                int i = (int)s;
                return Vector3.Lerp(Road.Points[i], Road.Points[i + 1], s - i) + Road.Right(i) * (Side * (Road.Half + 1.9f));
            }

            public float Nearest(Vector3 p)
            {
                float best = float.MaxValue, at = 0f, step = City ? 4f : 1f;
                for (float s = 0f; s < Length; s += step)
                {
                    Vector3 q = At(s) - p;
                    q.y = 0f;
                    if (q.sqrMagnitude >= best) continue;
                    best = q.sqrMagnitude;
                    at = s;
                }
                return at;
            }

            public float Speed(float metres) => City ? metres : metres / Mathf.Max(0.5f, (Road.Points[1] - Road.Points[0]).magnitude);
        }

        private enum State { Stroll, Look, Dial, Call, Flee, Return, Down }

        private People people;
        private Figure figure;
        private State state;
        private Path path;
        private bool hasPath, leaving, shaded = true;
        private float along, way = 1f, pace, wish, phase, time, stateTime, height, groundIn, restIn, stopFor;
        private Vector3 threat, heading;
        private TrafficCar home;
        private Action<Passer, bool> done;
        private GameObject phone, sign, fill;
        private Mesh phoneMesh, signMesh, fillMesh;
        private float needed;

        public Figure Figure => figure;
        public bool Gone { get; private set; }
        /// <summary>Can see and walk.</summary>
        public bool Fit => state != State.Down && state != State.Flee && !leaving && !Calling;
        public bool Calling => state == State.Dial || state == State.Call || state == State.Look && done != null;
        public float Progress => state == State.Call ? Mathf.Clamp01(stateTime / needed) : 0f;

        public static Passer Create(People owner, Figure body, Vector3 position, Quaternion turn)
        {
            GameObject go = new GameObject("Passer");
            go.transform.SetParent(owner.transform, false);
            go.transform.SetPositionAndRotation(position, turn);
            Passer passer = go.AddComponent<Passer>();
            passer.people = owner;
            passer.height = position.y;
            passer.time = Random.Range(0f, 9f);
            if (body == null) passer.figure = Figure.Create(Figure.Anybody(), go.transform);
            else { passer.figure = body; body.transform.SetParent(go.transform, false); body.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity); }
            return passer;
        }

        private void OnDestroy()
        {
            if (home != null) home.HeldUp = home.DriverOut = false;
            Hide();
        }

        /// <summary>Looks for a pavement at some distance.</summary>
        public static bool FindPath(Vector3 me, Vector3 motion, out Path path, out float along, out Vector3 spot)
        {
            path = default;
            along = 0f;
            Vector3 around = me + Vector3.ClampMagnitude(motion * 2.5f, 50f) + Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward * Random.Range(18f, 72f);
            spot = around;
            if (WorldMap.FromHome(around.x, around.z) < CityBuilder.HalfCity)
            {
                int i = Mathf.Clamp(Mathf.FloorToInt((around.x + CityBuilder.HalfCity) / CityBuilder.Pitch), 0, CityBuilder.Blocks - 1), j = Mathf.Clamp(Mathf.FloorToInt((around.z + CityBuilder.HalfCity) / CityBuilder.Pitch), 0, CityBuilder.Blocks - 1);
                Vector3 centre = CityBuilder.BlockCentre(i, j);
                if (centre == CityBuilder.StuntLot || centre == CityBuilder.GasStation || centre == CityBuilder.ParkingLot) return false;
                path = new Path { City = true, Centre = centre };
            }
            else
            {
                bool town = false;
                foreach (Town one in WorldMap.Towns) town |= new Vector2(around.x - one.Centre.x, around.z - one.Centre.z).sqrMagnitude < one.Radius * one.Radius;
                if (!town) return false;
                WildRoad best = null;
                float closest = 40f * 40f;
                foreach (WildRoad road in WorldMap.Roads)
                {
                    if (road.Highway || road.Dirt || road.Points.Count < 6) continue;
                    foreach (Vector3 point in road.Points)
                    {
                        float away = (point.x - around.x) * (point.x - around.x) + (point.z - around.z) * (point.z - around.z);
                        if (away < closest) { closest = away; best = road; }
                    }
                }
                if (best == null) return false;
                path = new Path { Road = best, Side = Random.value < 0.5f ? -1f : 1f };
            }
            along = path.Nearest(around);
            spot = path.At(along);
            spot.y = WorldMap.FromHome(spot.x, spot.z) < WorldMap.HomeHalf ? 0f : WorldMap.Surface(spot.x, spot.z);
            spot.y = PoliceCar.Ground(spot);
            return !UnityEngine.Physics.CheckCapsule(spot + Vector3.up * 0.6f, spot + Vector3.up * 1.5f, 0.25f, 1, QueryTriggerInteraction.Ignore);
        }

        public void Stroll(Path road, float at)
        {
            path = road;
            hasPath = true;
            along = at;
            way = Random.value < 0.5f ? -1f : 1f;
            wish = Random.Range(1.15f, 1.75f);
            restIn = Random.Range(6f, 30f);
            Set(State.Stroll);
            Vector3 face = path.At(along + way * path.Speed(1f)) - path.At(along);
            face.y = 0f;
            if (face.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(face);
        }

        private void Set(State next) { state = next; stateTime = 0f; }

        /// <summary>Climbs out of a car first.</summary>
        public void LeaveCar(TrafficCar from, DoorWay door)
        {
            home = from;
            home.DriverOut = true;
            leaving = true;
            Boarding.Begin(figure, door, false, 0.8f, () => leaving = false);
        }

        /// <summary>Saw something: stares, takes out the phone, walks off and calls. True at the end if the call got through.</summary>
        public void Call(Vector3 from, float seconds, Action<Passer, bool> after)
        {
            threat = from;
            needed = seconds;
            done = after;
            Set(State.Look);
        }

        /// <summary>Hangs up and wants to know nothing.</summary>
        public void Forget(bool friendly)
        {
            Finish(false);
            if (friendly) { stopFor = 1.5f; Set(home != null ? State.Return : State.Stroll); if (!hasPath && home == null) Set(State.Flee); }
        }

        public void Scare(Vector3 from)
        {
            if (state == State.Down || leaving) return;
            threat = from;
            // Whoever is on the phone already runs and talks at the same time, unless it gets really close.
            if (Calling && (transform.position - from).sqrMagnitude > 64f) return;
            Finish(false);
            heading = Vector3.zero;
            Set(State.Flee);
        }

        private void Finish(bool through)
        {
            Hide();
            Action<Passer, bool> call = done;
            done = null;
            call?.Invoke(this, through);
        }

        private void Hide()
        {
            if (phone != null) Destroy(phone);
            if (sign != null) Destroy(sign);
            foreach (Mesh mesh in new[] { phoneMesh, signMesh, fillMesh }) if (mesh != null) Destroy(mesh);
            phoneMesh = signMesh = fillMesh = null;
            phone = sign = fill = null;
            if (figure != null && figure.ArmR != null) figure.ArmR.localScale = Vector3.one;
        }

        private void TakePhone()
        {
            ChunkBuilder b = new ChunkBuilder();
            Figure.Block(b, new Vector3(0f, -0.74f, 0.05f), new Vector2(0.1f, 0.025f), new Vector2(0.1f, 0.025f), 0.2f, (int)Swatch.Black);
            Figure.Block(b, new Vector3(0f, -0.725f, 0.064f), new Vector2(0.082f, 0.006f), new Vector2(0.082f, 0.006f), 0.17f, (int)Swatch.Water);
            phoneMesh = b.Build("Phone");
            phone = Part("Phone", figure.ArmR, phoneMesh, CityKit.Palette);
            // A small sign above the head shows how far the call is.
            sign = new GameObject("Call Sign");
            sign.transform.SetParent(transform, false);
            ChunkBuilder plate = new ChunkBuilder();
            Plate(plate, -0.48f, -0.22f, 0.48f, 0.22f, 0f, Swatch.Black);
            Plate(plate, -0.4f, -0.14f, -0.24f, 0.14f, -0.02f, Swatch.White);
            Plate(plate, -0.375f, -0.08f, -0.265f, 0.11f, -0.03f, Swatch.Water);
            Plate(plate, -0.17f, -0.07f, 0.4f, 0.07f, -0.02f, Swatch.TrimDark);
            signMesh = plate.Build("Call Sign");
            Part("Plate", sign.transform, signMesh, CityKit.Palette);
            ChunkBuilder bar = new ChunkBuilder();
            Plate(bar, 0f, -0.07f, 0.57f, 0.07f, 0f, Swatch.Red);
            fillMesh = bar.Build("Call Progress");
            fill = Part("Fill", sign.transform, fillMesh, CityKit.Palette);
            fill.transform.localPosition = new Vector3(-0.17f, 0f, -0.03f);
        }

        private static GameObject Part(string title, Transform parent, Mesh mesh, Material material)
        {
            GameObject go = new GameObject(title);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer look = go.AddComponent<MeshRenderer>();
            look.sharedMaterial = material;
            look.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        /// <summary>A flat plate that looks along -z.</summary>
        private static void Plate(ChunkBuilder b, float x0, float y0, float x1, float y1, float z, Swatch color) =>
            b.Quad(new Vector3(x0, y0, z), new Vector3(x0, y1, z), new Vector3(x1, y1, z), new Vector3(x1, y0, z), color);

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f || state == State.Down || leaving) return;
            time += dt;
            stateTime += dt;
            Vector3 me = transform.position, away = me - people.Car.Place;
            away.y = 0f;
            if (Feet.Hit(me, dt, out Rigidbody by)) { Fall(by); return; }
            if (home != null && (!home.gameObject.activeSelf || home.Wrecked || !home.HeldUp)) { home.DriverOut = false; home = null; if (state == State.Return) Set(State.Flee); }

            Vector3 goal = me;
            float quick = 0f;
            Vector3 face = Vector3.zero;
            switch (state)
            {
                case State.Stroll:
                {
                    if (stopFor > 0f) { stopFor -= dt; break; }
                    if (!hasPath) { Set(State.Flee); break; }
                    restIn -= dt;
                    if (restIn <= 0f) { restIn = Random.Range(12f, 40f); if (Random.value < 0.4f) way = -way; else stopFor = Random.Range(2f, 6f); }
                    if (!path.City && (along <= 0.05f || along >= path.Length - 0.05f)) way = along <= 0.05f ? 1f : -1f;
                    Vector3 on = path.At(along);
                    on.y = me.y;
                    float off = (on - me).magnitude;
                    if (off > 14f) along = path.Nearest(me);
                    if (off < 1.6f) along += path.Speed(wish * dt * 1.15f) * way;
                    goal = path.At(along + way * path.Speed(0.9f));
                    quick = wish;
                    break;
                }
                case State.Look:
                    face = threat - me;
                    if (stateTime > 0.9f) { TakePhone(); Set(State.Dial); }
                    break;
                case State.Dial:
                case State.Call:
                    // Away from the one they are talking about.
                    if (state == State.Dial && stateTime > 1.3f) Set(State.Call);
                    if (state == State.Call && stateTime > needed)
                    {
                        Finish(true);
                        Set(home != null ? State.Return : hasPath ? State.Stroll : State.Flee);
                        break;
                    }
                    quick = state == State.Dial ? 0.9f : away.sqrMagnitude < 100f ? 3f : 1.9f;
                    if (hasPath)
                    {
                        float ahead = (path.At(along + path.Speed(3f)) - people.Car.Place).sqrMagnitude, back = (path.At(along - path.Speed(3f)) - people.Car.Place).sqrMagnitude;
                        if (Mathf.Abs(ahead - back) > 8f) way = ahead > back ? 1f : -1f;
                        Vector3 on = path.At(along);
                        on.y = me.y;
                        if ((on - me).magnitude < 1.6f) along += path.Speed(quick * dt * 1.15f) * way;
                        goal = path.At(along + way * path.Speed(0.9f));
                    }
                    else goal = me + Free(me, away);
                    break;
                case State.Flee:
                {
                    quick = stateTime < 6f ? 5.2f : 3f;
                    Vector3 from = me - threat;
                    from.y = 0f;
                    goal = me + Free(me, from);
                    if (stateTime > 7f && hasPath) { along = path.Nearest(me); Set(State.Stroll); }
                    else if (stateTime > 9f && !hasPath) { if (home != null) Set(State.Return); else if (stateTime > 24f || away.magnitude > 60f) Gone = true; }
                    break;
                }
                case State.Return:
                {
                    DoorWay door = DoorWay.Of(home.transform, home.Kind, -1f, home.PaintSwatch);
                    goal = door.Outside;
                    quick = 2.6f;
                    if (new Vector2(goal.x - me.x, goal.z - me.z).sqrMagnitude < 0.25f)
                    {
                        leaving = true;
                        transform.position = goal;
                        Boarding.Begin(figure, door, true, 0.8f, () => Gone = true);
                        return;
                    }
                    if (stateTime > 25f) Gone = true;
                    break;
                }
            }

            Vector3 step = Feet.Steer(ref me, goal, dt) - me;
            step.y = 0f;
            pace = Mathf.MoveTowards(pace, step.sqrMagnitude > 0.02f ? quick : 0f, 9f * dt);
            if (step.sqrMagnitude > 0.0001f && pace > 0.05f) { me += Vector3.ClampMagnitude(step.normalized * (pace * dt), step.magnitude); face = step; }
            groundIn -= dt;
            if (groundIn <= 0f)
            {
                groundIn = 0.2f;
                height = PoliceCar.Ground(me);
                bool close = away.sqrMagnitude < 24f * 24f;
                if (close != shaded) { shaded = close; foreach (MeshRenderer part in figure.GetComponentsInChildren<MeshRenderer>()) part.shadowCastingMode = close ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off; }
            }
            me.y = Mathf.MoveTowards(me.y, height, 5f * dt);
            face.y = 0f;
            transform.SetPositionAndRotation(me, face.sqrMagnitude > 0.001f ? Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(face), 400f * dt) : transform.rotation);
            phase += pace * dt * 3.1f;
            figure.Head.localRotation = Quaternion.identity;
            figure.Walk(phase, Mathf.Clamp01(pace / 4f));
            if (pace < 0.1f) figure.Idle(time);
            Pose();
        }

        /// <summary>Straight away from something, along walls that are in the way.</summary>
        private Vector3 Free(Vector3 me, Vector3 from)
        {
            if (heading == Vector3.zero) heading = from.sqrMagnitude > 0.1f ? from.normalized : transform.forward;
            if (UnityEngine.Physics.Raycast(me + Vector3.up * 0.9f, heading, out RaycastHit wall, 1f, 1, QueryTriggerInteraction.Ignore) && wall.rigidbody == null)
            {
                Vector3 slide = Vector3.Cross(Vector3.up, wall.normal);
                heading = Vector3.Dot(slide, heading) >= 0f ? slide : -slide;
            }
            return heading * 5f;
        }

        private void Pose()
        {
            if (state == State.Flee && stateTime < 6f)
            {
                figure.ArmL.localRotation = Quaternion.Euler(-165f + Mathf.Sin(time * 13f) * 22f, 0f, -12f);
                figure.ArmR.localRotation = Quaternion.Euler(-165f - Mathf.Sin(time * 13f) * 22f, 0f, 12f);
                return;
            }
            if (state == State.Look && done != null)
            {
                // Both hands to the face.
                figure.ArmL.localRotation = Quaternion.Euler(-128f, 24f, 0f);
                figure.ArmR.localRotation = Quaternion.Euler(-128f, -24f, 0f);
                return;
            }
            if (state == State.Dial)
            {
                figure.ArmR.localRotation = Quaternion.Euler(-72f + Mathf.Sin(time * 17f) * 3f, -20f, 0f);
                figure.Head.localRotation = Quaternion.Euler(24f, 0f, 0f);
            }
            else if (state == State.Call)
            {
                // The arm is stiff, so it gets shorter instead of bending to the ear.
                figure.ArmR.localRotation = Quaternion.FromToRotation(Vector3.down, new Vector3(-0.1f, 0.3f, 0.13f).normalized);
                figure.ArmR.localScale = new Vector3(1f, 0.6f, 1f);
                figure.ArmL.localRotation = Quaternion.Euler(-40f + Mathf.Sin(time * 5f) * 30f, 0f, -14f);
                figure.Head.localRotation = Quaternion.Euler(0f, Mathf.Sin(time * 1.7f) * 26f, -6f);
            }
            if (sign == null) return;
            UnityEngine.Camera view = UnityEngine.Camera.main;
            sign.transform.position = transform.position + Vector3.up * 2.25f;
            sign.transform.rotation = view.transform.rotation;
            sign.transform.localScale = Vector3.one * Mathf.Clamp((view.transform.position - sign.transform.position).magnitude * 0.075f, 0.8f, 3.4f);
            fill.transform.localScale = new Vector3(Mathf.Max(0.001f, Progress), 1f, 1f);
        }

        private void Fall(Rigidbody by)
        {
            Vector3 v = by.linearVelocity;
            Finish(false);
            state = State.Down;
            figure.GoLimp(v + Vector3.up * Mathf.Min(9f, 2f + v.magnitude * 0.25f), Random.insideUnitSphere * 6f);
            figure.PassThrough(by.gameObject);
            CarAudio.Crash(HitKind.Wood, Mathf.Clamp(v.magnitude * 0.3f, 1.5f, 6f));
            people.Hurt(by); // first, or the same car would be asked for a witness
            if (home != null) { home.HeldUp = home.DriverOut = false; home = null; }
            Destroy(gameObject, 9f);
        }
    }
}
