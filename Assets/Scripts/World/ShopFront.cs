using System.Collections.Generic;
using Beamer.Game;
using UnityEngine;

namespace Beamer.World
{
    /// <summary>
    /// A building that can be walked into. From far away it is a solid block with a shut door. When the player comes close, the room
    /// is put behind the door and the walls get a real opening; it is taken away again when they leave. Nobody is ever moved.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // statics are reset by hand
    public sealed class ShopFront : MonoBehaviour
    {
        /// <summary>Every shop front that stands in the world at the moment.</summary>
        public static readonly List<ShopFront> All = new List<ShopFront>();
        private const float Build = 16f, Remove = 23f; // 16 m is about 50 feet
        private const float Step = 0.3f;

        private static Beamer.Vehicle.CubeCarController player;
        private static Police police;

        private ShopPlan plan;
        private ShopRoom design;
        private BoxCollider body;
        private GameObject room;
        private BoxCollider gate;
        private Transform left, right;
        private float open;

        // Where people can walk inside: a grid over the room and the step in front of the door.
        private bool[] taken;
        private int[] steps;
        private int[] queue;
        private int columns, rows, goalCell = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { All.Clear(); player = null; police = null; }

        public static void Prepare(Beamer.Vehicle.CubeCarController car, Police law) { player = car; police = law; }

        /// <summary>Gives a building its walls and its door. False if it is not one of those that can be entered.</summary>
        public static bool Attach(GameObject walls, string model, Vector3 position, float yaw)
        {
            ShopPlan plan = ShopPlan.Of(model);
            if (plan == null) return false;
            GameObject go = new GameObject("Shop Front");
            go.SetActive(false);
            go.transform.SetParent(walls.transform, false);
            go.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            ShopFront front = go.AddComponent<ShopFront>();
            front.plan = plan;
            front.Model = model;
            front.body = go.AddComponent<BoxCollider>();
            front.body.center = new Vector3(0f, plan.High * 0.5f, (plan.Front + plan.Back) * 0.5f);
            front.body.size = new Vector3(plan.OutX * 2f, plan.High, plan.Front - plan.Back);
            if (plan.Porch.HasValue)
            {
                BoxCollider porch = go.AddComponent<BoxCollider>();
                porch.center = plan.Porch.Value.center;
                porch.size = plan.Porch.Value.size;
            }
            if (plan.Posts != null) foreach (Bounds post in plan.Posts)
            {
                BoxCollider one = go.AddComponent<BoxCollider>();
                one.center = post.center;
                one.size = post.size;
            }
            front.Hang();
            go.SetActive(true);
            return true;
        }

        public string Model { get; private set; }
        /// <summary>The shop has thrown the player out; its door stays shut.</summary>
        public bool Locked { get; set; }
        public bool Loaded => room != null;
        private Shopkeeper keeper;
        /// <summary>Whoever stood behind the counter was shot.</summary>
        public bool KeeperDown => keeper != null && keeper.Down;
        /// <summary>The police station, a sheriff, the rangers or the snow patrol: somebody of the law sits at the desk.</summary>
        public bool Law => plan.Kind == ShopPlan.Style.Police;
        /// <summary>In the doorway, on the floor.</summary>
        public Vector3 Doorway => transform.TransformPoint(plan.DoorX, plan.Floor, plan.Front);
        public Vector3 Counter => World(design.Counter);
        public Vector3 Keeper => World(design.Keeper);
        public IReadOnlyList<Vector3> Shelves => design.Shelves;
        public Vector3 World(Vector3 inRoom) => transform.TransformPoint(plan.Middle + new Vector3(-inRoom.x, inRoom.y, -inRoom.z));
        private Vector3 Local(Vector3 p) { p = transform.InverseTransformPoint(p) - plan.Middle; return new Vector3(-p.x, p.y, -p.z); }

        /// <summary>Whether a place is inside the room.</summary>
        public bool Holds(Vector3 p, float edge = 0f)
        {
            p = Local(p);
            return Mathf.Abs(p.x) < plan.HalfX + edge && p.z > -plan.HalfZ - edge && p.z < plan.HalfZ + edge && p.y > -1f && p.y < plan.Tall;
        }

        /// <summary>The room that somebody stands in, or null.</summary>
        public static ShopFront At(Vector3 p)
        {
            foreach (ShopFront front in All) if (front.Loaded && front.Holds(p)) return front;
            return null;
        }

        private void OnEnable() => All.Add(this);
        private void OnDisable() { All.Remove(this); Unload(); }

        // ---- the door ----

        private void Hang()
        {
            float half = plan.DoorWide * 0.5f, z = plan.Front - ShopPlan.Skin * 0.5f;
            if (plan.Roller)
            {
                left = Panel("Gate", MoreModels.GateMesh, new Vector3(plan.DoorX, plan.Floor + plan.DoorTall, z));
                left.localScale = new Vector3(plan.DoorWide, plan.DoorTall, 1f);
                return;
            }
            Mesh leaf = plan.Kind == ShopPlan.Style.Guns || plan.Timber ? MoreModels.HeavyDoorMesh : MoreModels.GlassDoorMesh;
            left = Panel("Door", leaf, new Vector3(plan.DoorX - half * 0.5f, plan.Floor, z));
            right = Panel("Door", leaf, new Vector3(plan.DoorX + half * 0.5f, plan.Floor, z));
            left.localScale = new Vector3(half, plan.DoorTall, 1f);
            right.localScale = new Vector3(-half, plan.DoorTall, -1f); // turned around, so both handles are in the middle
            right.localRotation = Quaternion.identity;
        }

        private Transform Panel(string name, Mesh mesh, Vector3 at)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = at;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer view = go.AddComponent<MeshRenderer>();
            view.sharedMaterial = CityKit.Palette;
            view.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        private void Update()
        {
            if (player == null) return;
            Vector3 me = player.Place, door = Doorway;
            float away = new Vector2(me.x - door.x, me.z - door.z).magnitude, more = plan.Roller ? 12f : 0f;
            if (Mathf.Abs(me.y - door.y) > 40f) away = 999f;
            if (room == null) { if (away < Build + more) Load(); else return; }
            else if (away > Remove + more && !Holds(me)) { Unload(); return; }

            if (WorldMood.Current != null) ShopRoom.Dusk(WorldMood.Current.Darkness);
            bool wanted = Near(me, plan.Roller ? player.OnFoot ? 11f : 13f : player.OnFoot ? 4.2f : 0f) && (!Locked || Holds(me, 1f));
            if (police != null && !wanted)
                foreach (PoliceOfficer officer in police.Officers) if (officer != null && Near(officer.transform.position, 2.8f)) { wanted = true; break; }
            if (!wanted && open <= 0f) return;
            float before = open;
            open = Mathf.MoveTowards(open, wanted ? 1f : 0f, Time.deltaTime * (plan.Roller ? 1.1f : 2.6f));
            if (open == before) return;
            if (before <= 0f) Beamer.Effects.CarAudio.Thunk(0.12f);
            gate.enabled = open < 0.55f;
            float slide = Mathf.SmoothStep(0f, 1f, open);
            if (plan.Roller) { left.localScale = new Vector3(plan.DoorWide, plan.DoorTall * Mathf.Lerp(1f, 0.05f, slide), 1f); return; }
            float half = plan.DoorWide * 0.5f;
            left.localPosition = new Vector3(plan.DoorX - half * (0.5f + slide * 0.98f), plan.Floor, left.localPosition.z);
            right.localPosition = new Vector3(plan.DoorX + half * (0.5f + slide * 0.98f), plan.Floor, right.localPosition.z);
        }

        private bool Near(Vector3 p, float reach)
        {
            p -= Doorway;
            return p.x * p.x + p.z * p.z < reach * reach && Mathf.Abs(p.y) < 4f;
        }

        // ---- the room ----

        private void Load()
        {
            design = ShopRoom.Of(Model);
            room = new GameObject("Room");
            room.transform.SetParent(transform, false);
            room.transform.localPosition = plan.Middle;
            room.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            Show(design.Room, ShopRoom.Look);
            if (design.Kit != null) Show(design.Kit, CityKit.Palette);
            foreach ((Vector3 middle, Vector3 size, float turn) in design.Solids) Solid(middle, size, turn);
            gate = Solid(new Vector3(-plan.DoorX, plan.DoorTall * 0.5f, -plan.HalfZ - ShopPlan.Skin * 0.5f), new Vector3(plan.DoorWide, plan.DoorTall, 0.2f), 0f);
            GameObject bulb = new GameObject("Lamp");
            bulb.transform.SetParent(room.transform, false);
            bulb.transform.localPosition = new Vector3(0f, plan.Tall * 0.6f, 0f);
            Light light = bulb.AddComponent<Light>();
            light.type = LightType.Point;
            light.range = plan.HalfX + 3f;
            light.intensity = plan.Roller ? 5f : 3f;
            light.color = new Color(1f, 0.95f, 0.86f);
            light.shadows = LightShadows.None;
            GameObject person = new GameObject("Shopkeeper");
            person.transform.SetParent(room.transform, false);
            person.transform.localPosition = design.Keeper;
            person.transform.localRotation = Quaternion.LookRotation(design.Counter - design.Keeper);
            bool station = plan.Kind == ShopPlan.Style.Police;
            keeper = person.AddComponent<Shopkeeper>();
            keeper.Initialize(player, station ? Figure.Officer(false) : Figure.Anybody(), station);
            if (design.Guest.HasValue)
            {
                GameObject guest = new GameObject("Guest");
                guest.transform.SetParent(room.transform, false);
                guest.transform.localPosition = design.Guest.Value;
                guest.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);
                guest.AddComponent<Shopkeeper>().Initialize(player, Figure.Anybody());
            }
            body.enabled = false;
            Occlusion.Gap(transform.position, true);
            if (taken == null) Survey();
        }

        private void Show(Mesh mesh, Material look)
        {
            GameObject go = new GameObject("View");
            go.transform.SetParent(room.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer view = go.AddComponent<MeshRenderer>();
            if (mesh.subMeshCount > 1) view.sharedMaterials = new[] { look, ShopRoom.View }; else view.sharedMaterial = look;
            view.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        private BoxCollider Solid(Vector3 middle, Vector3 size, float turn)
        {
            GameObject go = new GameObject("Solid");
            go.transform.SetParent(room.transform, false);
            go.transform.localPosition = middle;
            go.transform.localRotation = Quaternion.Euler(0f, turn, 0f);
            BoxCollider box = go.AddComponent<BoxCollider>();
            box.size = size;
            return box;
        }

        private void Unload()
        {
            if (room == null) return;
            Destroy(room);
            room = null;
            gate = null;
            open = 0f;
            body.enabled = true;
            if (plan.Roller) left.localScale = new Vector3(plan.DoorWide, plan.DoorTall, 1f);
            else
            {
                left.localPosition = new Vector3(plan.DoorX - plan.DoorWide * 0.25f, plan.Floor, left.localPosition.z);
                right.localPosition = new Vector3(plan.DoorX + plan.DoorWide * 0.25f, plan.Floor, right.localPosition.z);
            }
            Occlusion.Gap(transform.position, false);
        }

        // ---- finding the way inside, for the police ----

        private const float Outside = 1.5f; // how far the grid reaches out of the door

        private void Survey()
        {
            columns = Mathf.CeilToInt(plan.HalfX * 2f / Step);
            rows = Mathf.CeilToInt((plan.HalfZ * 2f + Outside) / Step);
            taken = new bool[columns * rows];
            steps = new int[taken.Length];
            queue = new int[taken.Length];
            const float body = 0.27f;
            for (int i = 0; i < taken.Length; i++)
            {
                Vector3 p = Spot(i);
                bool shut = p.z < -plan.HalfZ + body ? Mathf.Abs(p.x + plan.DoorX) > plan.DoorWide * 0.5f - body : Mathf.Abs(p.x) > plan.HalfX - body || p.z > plan.HalfZ - body;
                foreach ((Vector3 middle, Vector3 size, float turn) in design.Solids)
                {
                    if (shut) break;
                    if (middle.y - size.y * 0.5f > 1.5f || middle.y + size.y * 0.5f < 0.3f) continue;
                    Vector3 q = Quaternion.Euler(0f, -turn, 0f) * (p - middle);
                    shut = Mathf.Abs(q.x) < size.x * 0.5f + body && Mathf.Abs(q.z) < size.z * 0.5f + body;
                }
                taken[i] = shut;
            }
        }

        private Vector3 Spot(int cell) => new Vector3(-plan.HalfX + (cell % columns + 0.5f) * Step, 0f, -plan.HalfZ - Outside + (cell / columns + 0.5f) * Step);

        /// <summary>The free square closest to a place in the room.</summary>
        private int CellAt(Vector3 p)
        {
            int x = Mathf.Clamp(Mathf.FloorToInt((p.x + plan.HalfX) / Step), 0, columns - 1), z = Mathf.Clamp(Mathf.FloorToInt((p.z + plan.HalfZ + Outside) / Step), 0, rows - 1);
            for (int ring = 0; ring < 8; ring++)
            {
                int best = -1;
                float closest = float.MaxValue;
                for (int i = -ring; i <= ring; i++)
                    for (int k = -ring; k <= ring; k++)
                    {
                        if (Mathf.Max(Mathf.Abs(i), Mathf.Abs(k)) != ring || x + i < 0 || z + k < 0 || x + i >= columns || z + k >= rows || taken[(z + k) * columns + x + i]) continue;
                        int cell = (z + k) * columns + x + i;
                        Vector3 to = Spot(cell) - p;
                        float far = to.x * to.x + to.z * to.z;
                        if (far < closest) { closest = far; best = cell; }
                    }
                if (best >= 0) return best;
            }
            return z * columns + x;
        }

        private bool OnGrid(Vector3 p) => Mathf.Abs(p.x) < plan.HalfX && p.z < plan.HalfZ && p.z > -plan.HalfZ - Outside && (p.z > -plan.HalfZ || Mathf.Abs(p.x + plan.DoorX) < plan.DoorWide * 0.5f) && p.y > -1.5f && p.y < plan.Tall;

        /// <summary>
        /// Where to go next for somebody who wants from one place to another when a shop is in the way: to the door, through it and
        /// around the shelves, or out again. False if no shop has anything to do with it.
        /// </summary>
        public static bool Guide(Vector3 from, Vector3 to, out Vector3 next)
        {
            next = to;
            foreach (ShopFront front in All)
            {
                if (!front.Loaded) continue;
                bool starts = front.Holds(from, 0.1f), ends = front.Holds(to, 0.1f);
                if (!starts && !ends || front.Locked && !starts) continue;
                next = front.Way(front.Local(from), front.Local(to), ends);
                next.y = from.y;
                return true;
            }
            return false;
        }

        private Vector3 Way(Vector3 from, Vector3 to, bool ends)
        {
            Vector3 step = new Vector3(-plan.DoorX, 0f, -plan.HalfZ - 1.2f);
            if (!OnGrid(from))
            {
                // Around the corner of the building first, if need be.
                float side = from.x < 0f ? -1f : 1f, wide = plan.OutX + 0.8f, front = -plan.HalfZ - ShopPlan.Skin - 0.5f;
                if (from.z > front && Mathf.Abs(from.x) < plan.OutX + 0.4f) return World(new Vector3(side * wide, 0f, from.z));
                if (from.z > front) return World(new Vector3(side * wide, 0f, front - 0.5f));
                return World(step);
            }
            int goal = CellAt(ends ? to : step), at = CellAt(from);
            if (goal != goalCell) Flood(goal);
            if (steps[at] <= 2) return ends ? World(to) : World(step + Vector3.back);
            for (int n = 0; n < 3; n++)
            {
                int best = at, x = at % columns, z = at / columns;
                for (int i = -1; i <= 1; i++)
                    for (int k = -1; k <= 1; k++)
                    {
                        if (x + i < 0 || z + k < 0 || x + i >= columns || z + k >= rows) continue;
                        int cell = (z + k) * columns + x + i;
                        if (taken[cell] || steps[cell] >= steps[best]) continue;
                        if (i != 0 && k != 0 && (taken[z * columns + x + i] || taken[(z + k) * columns + x])) continue;
                        best = cell;
                    }
                if (best == at) break;
                at = best;
            }
            return World(Spot(at));
        }

        /// <summary>Whether somebody can stand here without being in a shelf or a wall of a shop.</summary>
        public static bool Free(Vector3 p)
        {
            foreach (ShopFront front in All)
            {
                if (!front.Loaded) continue;
                Vector3 q = front.Local(p);
                if (!front.OnGrid(q)) { if (front.Holds(p, 0.5f)) return false; continue; }
                int x = Mathf.Clamp(Mathf.FloorToInt((q.x + front.plan.HalfX) / Step), 0, front.columns - 1), z = Mathf.Clamp(Mathf.FloorToInt((q.z + front.plan.HalfZ + Outside) / Step), 0, front.rows - 1);
                return !front.taken[z * front.columns + x];
            }
            return true;
        }

        /// <summary>A place to wait on the street in front of the door.</summary>
        public Vector3 Watch(float aside) => Doorway + transform.rotation * new Vector3(aside, 0f, 3.2f);

        /// <summary>Counts how many squares it is from everywhere to the goal.</summary>
        private void Flood(int goal)
        {
            goalCell = goal;
            for (int i = 0; i < steps.Length; i++) steps[i] = 9999;
            int first = 0, last = 0;
            queue[last++] = goal;
            steps[goal] = 0;
            while (first < last)
            {
                int at = queue[first++], x = at % columns, z = at / columns;
                void Try(int cell) { if (taken[cell] || steps[cell] != 9999) return; steps[cell] = steps[at] + 1; queue[last++] = cell; }
                if (x > 0) Try(at - 1);
                if (x < columns - 1) Try(at + 1);
                if (z > 0) Try(at - columns);
                if (z < rows - 1) Try(at + columns);
            }
        }

        /// <summary>The shop whose door is right where they lost somebody: worth a look inside.</summary>
        public static bool Beside(Vector3 seen, out Vector3 inside)
        {
            inside = seen;
            foreach (ShopFront front in All)
            {
                if (!front.Loaded || front.Locked) continue;
                bool within = front.Holds(seen);
                if (!within && (seen - front.Doorway).sqrMagnitude > 9f * 9f) continue;
                inside = front.World(front.Spot(front.CellAt(new Vector3(-front.plan.DoorX, 0f, -0.4f))));
                return true;
            }
            return false;
        }
    }
}
