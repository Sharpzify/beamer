using System.Collections.Generic;
using UnityEngine;

namespace Beamer.World
{
    /// <summary>Something that lies around at a lonely house.</summary>
    public struct WildThing { public string Model; public Vector3 Position; public float Yaw, Size; public bool Smash; }

    /// <summary>A house at the end of a dirt road, with somebody or nobody living in it.</summary>
    public sealed class Homestead
    {
        public string Id;
        public WildRoad Track;
        /// <summary>The middle of the yard, where the dirt road ends, and the way the road arrives there.</summary>
        public Vector3 Yard, Ahead;
        public Vector3 Chimney;
        public Vector3 Right => Vector3.Cross(Vector3.up, Ahead);
    }

    /// <summary>The countryside: dirt roads that leave the highways and end at a house in the middle of nowhere.</summary>
    public static partial class WorldMap
    {
        public static readonly List<Homestead> Homes = new List<Homestead>();
        public static readonly List<WildThing> Things = new List<WildThing>();
        public const float YardRadius = 9.5f;
        private const float DirtHalf = 3.3f;

        /// <summary>Only the roads. They have to exist before anything is put on the ground, because they change its height.</summary>
        private static void PlanTracks()
        {
            Homes.Clear();
            Things.Clear();
            Track("gus", "Mesa Highway", 470f, -195f, 190f);
            Track("tess", "Sunrise Highway", 330f, -474f, 170f);
            Track("finn", "Evergreen Highway", -150f, 510f, 200f);
            Track("rosa", "Frostpeak Pass", -480f, -255f, 180f);
            Track("hank", "Sunrise Highway", 690f, -622f, 170f);
            Track("dusty", "Timberline Highway", 1190f, 400f, 250f);
            Track("ivy", "Evergreen Highway", -60f, 1010f, 210f);
            Track("bjorn", "Glacier Rd", -1500f, 120f, 230f);
            Track("empty1", "Avalanche Highway", -800f, 580f, 240f);
            Track("guns", "Mesa Highway", 930f, -160f, 260f);
            Track("empty2", "Timberline Highway", 690f, 615f, 220f);
        }

        /// <summary>Looks for the best way for a dirt road that leaves a highway near a spot: dry, not too steep and away from other roads.</summary>
        private static void Track(string id, string highway, float nearX, float nearZ, float length)
        {
            WildRoad way = null;
            int middle = 0;
            float closest = float.MaxValue;
            foreach (WildRoad road in Roads)
            {
                if (road.Name != highway) continue;
                for (int i = 0; i < road.Points.Count; i++)
                {
                    float square = (road.Points[i].x - nearX) * (road.Points[i].x - nearX) + (road.Points[i].z - nearZ) * (road.Points[i].z - nearZ);
                    if (square < closest) { closest = square; middle = i; way = road; }
                }
            }
            const float step = 26f;
            int steps = Mathf.RoundToInt(length / step);
            float best = float.MaxValue;
            List<Vector2> path = new List<Vector2>();
            Vector3 from = Vector3.zero;
            bool ending = way.To >= 0 && middle >= way.Points.Count - 2 && !way.Highway;
            for (int shift = -10; shift <= 10; shift += 2)
                for (int side = -1; side <= 1; side += 2)
                    for (int bend = -2; bend <= 2; bend++)
                    {
                        int at = ending ? way.Points.Count - 1 : Mathf.Clamp(middle + shift * 2, 8, way.Points.Count - 9);
                        if (way.Bridge[at] || way.Bridge[Mathf.Max(0, at - 4)] || way.Bridge[Mathf.Min(way.Points.Count - 1, at + 4)]) continue;
                        Vector3 aim = ending ? Quaternion.Euler(0f, shift * 9f, 0f) * way.Along(at) : way.Right(at) * side;
                        Vector3 start = way.Points[at] + aim * (ending ? 9.5f : way.Half - 0.1f), p = start;
                        float score = Mathf.Abs(shift) * 0.05f + Mathf.Abs(bend) * 0.05f, last = start.y, turn = 0f;
                        List<Vector2> tried = new List<Vector2>();
                        for (int k = 1; k <= steps && score < best; k++)
                        {
                            // Straight out of the highway, then in a bow with a little wiggle.
                            if (k > 1) turn += bend * 7f + Mathf.Sin(k * 1.9f + nearX) * 13f;
                            p += Quaternion.Euler(0f, turn, 0f) * aim * step;
                            float gap = RoadGap(p.x, p.z), height = Land(p.x, p.z, true);
                            if (FromHome(p.x, p.z) < HomeHalf + 45f || gap < (k == 1 ? 14f : 34f) || Water(p.x, p.z) != NoWater || OnIce(p.x, p.z)
                                || new Vector2(p.x - iceCentre.x, p.z - iceCentre.z).magnitude < IceRadius + 16f) score += 1000f;
                            score += Mathf.Max(0f, Mathf.Abs(height - last) / step - 0.08f) * 4f;
                            last = height;
                            tried.Add(new Vector2(p.x, p.z));
                        }
                        // The house wants level ground.
                        float level = Land(p.x, p.z, true);
                        for (int n = 0; n < 6; n++)
                            score += Mathf.Abs(Land(p.x + Mathf.Cos(n * 1.047f) * 30f, p.z + Mathf.Sin(n * 1.047f) * 30f, true) - level) * 0.05f;
                        if (score >= best) continue;
                        best = score;
                        path = tried;
                        from = start;
                    }
            if (path.Count == 0 || best > 900f) { Debug.LogWarning("No room for the dirt road to " + id); return; }
            Vector2 end = path[path.Count - 1];
            path.RemoveAt(path.Count - 1);
            Vector3 yard = new Vector3(end.x, Land(end.x, end.y, false) + 0.3f, end.y);
            WildRoad track = new WildRoad { Name = "Dirt Road", Dirt = true, Biome = BiomeAt(yard), Half = DirtHalf, From = -2, To = -1 };
            Add(track, from + Vector3.down * 0.02f, yard, path.ToArray());
            Homes.Add(new Homestead { Id = id, Track = track, Yard = track.Points[track.Points.Count - 1], Ahead = track.Along(track.Points.Count - 1) });
        }

        /// <summary>The houses, what lies around them, and their names.</summary>
        private static void PlanHomes()
        {
            foreach (Homestead home in Homes)
            {
                float facing = Quaternion.LookRotation(home.Ahead).eulerAngles.y;
                Vector3 Spot(float right, float ahead)
                {
                    Vector3 p = home.Yard + home.Right * right + home.Ahead * ahead;
                    p.y = right * right + ahead * ahead < YardRadius * YardRadius ? home.Yard.y : Built(p.x, p.z);
                    return p;
                }
                void House(string model, int look, float right = 0f, float ahead = 20f, float turn = 180f)
                {
                    Vector3 at = Spot(right, ahead);
                    Houses.Add(new WildHouse { Model = model, Position = at, Yaw = facing + turn, Variant = look });
                    home.Chimney = at + Vector3.up * (CityKit.Get(model).bounds.max.y - 0.5f);
                }
                void Put(string model, float right, float ahead, float turn = 0f, float size = 1f) =>
                    Things.Add(new WildThing { Model = model, Position = Spot(right, ahead), Yaw = facing + turn, Size = size, Smash = model.StartsWith("P_") && model != "P_CowSkull" || model == "Y_Swing" || model == "Y_Trampoline" });
                void Named(string name, string line) => Places.Add(new Place
                    { Id = "home_" + home.Id, Name = name, Line = line, Kind = PlaceKind.Landmark, Biome = home.Track.Biome, Position = home.Yard, Yaw = facing, Reach = 24f, Clear = 27f, Quiet = true });
                void Chest(float right, float ahead) => Places.Add(new Place
                    { Id = "chest_" + home.Id, Name = "FORGOTTEN CHEST", Line = "They will not be back for it", Kind = PlaceKind.Treasure, Biome = home.Track.Biome, Position = Spot(right, ahead), Yaw = facing + 200f, Reach = 5.5f, Clear = 6f, Quiet = true });

                switch (home.Id)
                {
                    case "gus":
                        Named("RUST AND SONS", "There was never a son");
                        House("B_House", 3);
                        Put("Y_Shed", 17f, 8f, -90f); Put("C_Sedan", 13f, -5f, 35f); Put("C_Van", -15f, 9f, 100f);
                        Put("P_Tyres", 11f, 3f); Put("P_Tyres", 12.4f, 2.4f); Put("P_Barrel", -10f, 12f); Put("P_Barrel", -11.4f, 12.8f); Put("P_Crate", 13f, 13f, 20f);
                        break;
                    case "tess":
                        Named("TESS'S TYRE HILL", "She can tell them apart");
                        House("W_Cabin", 0);
                        for (int n = 0; n < 14; n++) Put("P_Tyres", (n % 2 == 0 ? 12f : -12f) + (n % 3) * 1.3f, -7f + n * 1.35f);
                        Put("C_Van", -17f, 8f, 160f);
                        break;
                    case "finn":
                        Named("THE MAP MAKER'S CABIN", "He has drawn every road but this one");
                        House("W_Cabin", 0);
                        Put("P_Bench", 7f, 12.5f, 180f); Put("L_LogPile", -15f, 13f, 70f); Put("P_Mailbox", -10f, -3f, 90f); Put("T_Stump", 12f, 4f); Put("L_Camp", 16f, -1f, 200f);
                        break;
                    case "rosa":
                        Named("THE LEFTOVERS", "He said he would pick it up on Sunday. In 1998.");
                        House("B_House2", 5);
                        string[] junk = { "P_Crate", "P_Trash", "P_Barrel", "P_Tyres", "P_Bench", "P_Crate", "P_Grill", "P_Barrier", "P_Dumpster", "P_Crate", "P_Pin", "P_Trash" };
                        for (int n = 0; n < 48; n++)
                        {
                            // Heaps on both sides of the yard and along the last bit of the road.
                            float right = (n % 2 == 0 ? 1f : -1f) * (5.6f + (n / 2 % 4) * 2.1f), ahead = 9f - (n / 8) * 4.6f + Hash(n, 3f);
                            Put(junk[n % junk.Length], right, ahead, Hash(n, 7f) * 360f);
                        }
                        break;
                    case "hank":
                        Named("HANK'S LAST STOP", "The pump has been dry since spring");
                        House("W_Adobe", 0);
                        Put("P_GasSign", 13f, -3f, 180f); Put("P_Barrel", 10.5f, 5f); Put("P_Barrel", 11.6f, 5.7f); Put("P_Barrel", 11f, 6.9f); Put("L_WindPump", -18f, 10f, 30f); Put("C_Van", -13f, -4f, 20f);
                        break;
                    case "dusty":
                        Named("THE LONELY ADOBE", "Nearest neighbor: the moon");
                        House("W_Adobe", 0);
                        Put("P_CowSkull", -11f, -6f, 200f, 0.8f); Put("L_WindPump", 18f, 12f, 200f); Put("P_Bench", -6.5f, 13f, 180f); Put("P_Barrel", 8f, 13f); Put("T_DeadTree", -16f, 6f); Put("C_Sedan", 13f, -2f, 140f);
                        break;
                    case "ivy":
                        Named("HONEY HOLLOW", "Do not wear yellow");
                        House("W_Cabin", 0);
                        for (int n = 0; n < 10; n++) Put("P_Crate", (n % 2 == 0 ? 12f : 15f), -7f + n * 2f, 90f); // her beehives
                        Put("T_GreatOak", -18f, 4f); Put("Y_Swing", -11f, 9f, 60f); Put("P_Mailbox", -10f, -4f, 90f);
                        break;
                    case "bjorn":
                        Named("THE FISHING HUT", "The fish moved out years ago");
                        House("W_Chalet", 0);
                        Put("L_LogPile", 15f, 12f, 100f); Put("P_Barrel", -9f, 11f); Put("P_Bench", 7f, 12f, 180f); Put("T_FrostTree", -15f, 3f); Put("P_Crate", -10.6f, 11.6f, 30f);
                        break;
                    case "guns":
                        Named("LAST CHANCE GUNS", "The next shop is a very long walk away");
                        House("W_Guns", 0);
                        Put("P_Target", -14f, 14f, 160f); Put("P_Target", -16.5f, 13f, 150f); Put("P_Target", -19f, 11.5f, 140f); Put("P_Barrel", 8.5f, 12.5f); Put("P_Barrel", 9.7f, 13.1f);
                        Put("P_Crate", 11f, 12f, 15f); Put("P_CowSkull", -9f, 1f, 190f, 0.8f); Put("L_WindPump", 18f, 13f, 160f); Put("C_Van", 14f, -1f, 115f); Put("T_DeadTree", -15f, -3f); Put("P_Tyres", 11.5f, 5f);
                        break;
                    case "empty1":
                        Named("NOBODY'S HOUSE", "The porch light still comes on");
                        House("W_Chalet", 0);
                        Put("P_Mailbox", 10f, -3f, -90f); Put("Y_Swing", 12f, 7f, 30f); Put("C_Sedan", -13f, 1f, 80f); Put("T_DeadTree", -16f, 11f);
                        Chest(3f, 32f);
                        break;
                    case "empty2":
                        Named("THE LONG GOODBYE", "Two chairs. One cup.");
                        House("W_Cabin", 0);
                        Put("P_Bench", 5f, 12.5f, 180f); Put("P_Bench", 7.6f, 12.5f, 165f); Put("T_Stump", 12f, 2f); Put("L_LogPile", -15f, 9f, 80f); Put("P_Mailbox", -10f, -3f, 90f);
                        Chest(-4f, 32f);
                        break;
                }
                // A trail sign and a letter box where the dirt road leaves the asphalt, and a bit of fence near the house.
                Vector3 out_ = home.Track.Along(0), across = Vector3.Cross(Vector3.up, out_), mouth = home.Track.Points[0];
                Vector3 On(float right, float ahead) { Vector3 p = mouth + across * right + out_ * ahead; p.y = Built(p.x, p.z); return p; }
                float back = Quaternion.LookRotation(-out_).eulerAngles.y;
                if (home.Id == "guns") Signs.Add(new WildSign { Model = "S_GunSign", Position = On(13f, 9f), Yaw = back });
                Signs.Add(new WildSign { Model = "G_Trail", Position = On(9.5f, 7f), Yaw = back });
                Things.Add(new WildThing { Model = "P_Mailbox", Position = On(-7.5f, 7f), Yaw = back, Size = 1f, Smash = true });
                int count = home.Track.Points.Count;
                for (int i = count - 9; i < count - 3; i++)
                {
                    if (i < 4 || i % 4 == 3) continue; // a gap here and there
                    Vector3 p = home.Track.Points[i] - home.Track.Right(i) * (DirtHalf + 3.4f);
                    p.y = Built(p.x, p.z);
                    Things.Add(new WildThing { Model = "P_Fence", Position = p, Yaw = Quaternion.LookRotation(home.Track.Right(i)).eulerAngles.y, Size = 1f, Smash = true });
                }
            }
            // No billboard or arrow in the way of a dirt road.
            Signs.RemoveAll(sign => sign.Model != "G_Trail" && sign.Model != "S_GunSign" && !sign.Model.StartsWith("G_To") && sign.Model != "G_SpeedTrap" && Homes.Exists(home => home.Track.Points.Exists(p => (new Vector2(p.x - sign.Position.x, p.z - sign.Position.z)).sqrMagnitude < 8.5f * 8.5f)));
        }

        /// <summary>Colour of a dirt road and of the ruts in it.</summary>
        public static Swatch DirtRoad(Vector3 p, bool rut)
        {
            Biome biome = BiomeAt(p);
            return biome == Biome.Desert ? rut ? Swatch.Adobe : Swatch.SandDark : biome == Biome.Snow ? rut ? Swatch.Packed : Swatch.SnowShade : rut ? Swatch.Bark : Swatch.Dirt;
        }
    }
}
