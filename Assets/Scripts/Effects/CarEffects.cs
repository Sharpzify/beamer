using UnityEngine;

namespace Beamer.Effects
{
    /// <summary>Tyre smoke, skid marks, nitro flames, engine smoke and brake lights for the player car.</summary>
    public sealed class CarEffects : MonoBehaviour
    {
        private static readonly Color[] Paints =
        {
            new Color(0.86f, 0.10f, 0.06f), new Color(0.07f, 0.36f, 0.85f), new Color(0.96f, 0.68f, 0.08f),
            new Color(0.10f, 0.55f, 0.32f), new Color(0.93f, 0.93f, 0.90f), new Color(0.10f, 0.11f, 0.13f), new Color(0.45f, 0.16f, 0.65f)
        };
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

        private TyreMarks marks;
        private readonly Transform[] flames = new Transform[2];
        private Beamer.Vehicle.CubeCarController car;
        private Material paint;
        private Material tailLamp;
        private float smokeTimer;
        private int paintIndex;
        private bool burnt;

        /// <summary>0 to 1: how hard the tyres are sliding. Drives the squeal sound.</summary>
        public float SkidAmount { get; private set; }

        public void Initialize(Beamer.Vehicle.CubeCarController controller)
        {
            car = controller;
            car.Moved += EndSkids;
            car.NitroKicked += OnNitroKick;
            car.NitroEnded += OnNitroEnd;
            // Private copies, so changing colour in play mode never edits the material files.
            paint = new Material(Beamer.World.CityKit.LoadMaterial("Paint"));
            tailLamp = new Material(Beamer.World.CityKit.LoadMaterial("TailLamp"));
            paintIndex = Mathf.Clamp(PlayerPrefs.GetInt("beamer.paint", 0), 0, Paints.Length - 1);
            paint.SetColor(BaseColor, Paints[paintIndex]);

            marks = TyreMarks.Create(Beamer.World.CityKit.LoadMaterial("Skid"));

            for (int i = 0; i < 3; i++) flameMeshes[i] = FlameMesh(StageColors[i]);
            ribbonMaterial = new Material(Beamer.World.CityKit.LoadMaterial("Beacon"));
            for (int i = 0; i < 2; i++) ribbons[i] = CreateRibbon();
            Material glow = Beamer.World.CityKit.LoadMaterial("Beacon");
            for (int i = 0; i < 2; i++)
            {
                GameObject flame = new GameObject("Nitro Flame");
                flame.transform.SetParent(transform, false);
                flame.AddComponent<MeshFilter>().sharedMesh = flameMeshes[0];
                MeshRenderer view = flame.AddComponent<MeshRenderer>();
                view.sharedMaterial = glow;
                view.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                flame.SetActive(false);
                flames[i] = flame.transform;
            }
        }

        /// <summary>Dresses a new body and moves the flames and lights to where its exhaust and tail lamps are.</summary>
        public void Fit(Transform model)
        {
            Dress(model, paint, tailLamp);
            Beamer.Game.CarSpec spec = Beamer.Game.Garage.Car;
            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? -1f : 1f;
                flames[i].localPosition = Vector3.Scale(spec.Exhaust, new Vector3(side, 1f, 1f));
                ribbons[i].transform.localPosition = Vector3.Scale(spec.Lamp, new Vector3(side, 1f, 1f));
                ribbons[i].Clear();
            }
            EndSkids();
        }

        public Material Paint => paint;

        /// <summary>Swaps the materials that came with a model for the ones of the game.</summary>
        public static void Dress(Transform model, Material paint, Material tailLamp)
        {
            foreach (Renderer part in model.GetComponentsInChildren<Renderer>(true))
            {
                Material[] materials = part.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    string slot = materials[i] != null ? materials[i].name.Split('.')[0].Split(' ')[0] : "Trim";
                    materials[i] = slot == "Paint" ? paint : slot == "TailLamp" ? tailLamp : slot == "Armor" ? Beamer.Vehicle.CarBuilder.ArmorMaterial : slot == "Glass" ? Beamer.Vehicle.CarBuilder.GlassMaterial : Beamer.World.CityKit.LoadMaterial(slot);
                }
                part.sharedMaterials = materials;
            }
        }

        private Vector3 Exhaust => car.Spec.Exhaust;
        private Vector3 EngineBay => car.Spec.Engine;

        // ---- boost ----

        /// <summary>Blue, then violet, then white-hot orange.</summary>
        public static readonly Color[] StageColors = { new Color(0.25f, 0.7f, 1f), new Color(0.75f, 0.35f, 1f), new Color(1f, 0.55f, 0.12f) };
        private readonly Mesh[] flameMeshes = new Mesh[3];
        private readonly TrailRenderer[] ribbons = new TrailRenderer[2];
        private Material ribbonMaterial;
        private float burst;
        private int pops;
        private float popTimer;

        /// <summary>Ribbons of light that the tail lamps draw behind the car while boosting.</summary>
        private TrailRenderer CreateRibbon()
        {
            GameObject go = new GameObject("Boost Ribbon");
            go.transform.SetParent(transform, false);
            TrailRenderer trail = go.AddComponent<TrailRenderer>();
            trail.sharedMaterial = ribbonMaterial;
            trail.time = 0.3f;
            trail.minVertexDistance = 0.4f;
            trail.startWidth = 0.13f;
            trail.endWidth = 0.03f;
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            trail.emitting = false;
            return trail;
        }

        private void OnNitroKick(int stage)
        {
            CarAudio.Kick(stage);
            burst = 1f;
            Color color = StageColors[stage - 1];
            foreach (TrailRenderer ribbon in ribbons)
            {
                ribbon.startColor = WithAlpha(color, 0.75f);
                ribbon.endColor = WithAlpha(color, 0f);
            }
            for (int i = 0; i < 2; i++) flames[i].GetComponent<MeshFilter>().sharedMesh = flameMeshes[stage - 1];
            Vector3 back = transform.TransformPoint(0f, Exhaust.y + 0.04f, Exhaust.z - 0.3f), away = car.Body.linearVelocity * 0.5f - transform.forward * 5f;
            for (int i = 0; i < 4 + stage * 2; i++)
                Fx.Smoke(back + Random.insideUnitSphere * 0.4f, away + Random.insideUnitSphere * 3f, 0.9f + stage * 0.35f, new Color(0.85f, 0.88f, 0.95f, 0.3f));
            Fx.Sparks(back, away, 8 * stage);
            if (stage == 3) Fx.Explosion(back, 0.55f);
        }

        /// <summary>Letting go makes the exhaust bang, more often after a long boost.</summary>
        private void OnNitroEnd(int stage)
        {
            pops = stage;
            popTimer = 0.05f;
        }

        private void UpdateBoost(bool puff)
        {
            burst = Mathf.MoveTowards(burst, 0f, Time.deltaTime * 3.2f);
            for (int i = 0; i < 2; i++)
            {
                ribbons[i].emitting = car.NitroActive;
                flames[i].gameObject.SetActive(car.NitroActive);
                float wide = 1.1f + car.NitroStage * 0.25f + burst * 0.9f;
                if (car.NitroActive) flames[i].localScale = new Vector3(wide, wide, Random.Range(0.75f, 1.15f) * (0.6f + car.NitroStage * 0.55f + burst * 1.6f));
            }
            if (puff && car.NitroStage == 3)
                for (int i = 2; i < 4; i++) // the last stage sets the road on fire
                    if (car.GetWheelContact(i, out WheelHit hit)) Fx.Fire(hit.point + Vector3.up * 0.12f, Vector3.up * 0.8f, 0.55f);
            if (pops <= 0) return;
            popTimer -= Time.deltaTime;
            if (popTimer > 0f) return;
            pops--;
            popTimer = Random.Range(0.1f, 0.2f);
            CarAudio.Thunk(0.35f);
            Fx.Fire(transform.TransformPoint(pops % 2 == 0 ? -Exhaust.x : Exhaust.x, Exhaust.y + 0.02f, Exhaust.z - 0.2f), car.Body.linearVelocity * 0.8f - transform.forward * 3f, 0.8f);
        }

        private static Mesh FlameMesh(Color tint)
        {
            const int sides = 6;
            Vector3[] vertices = new Vector3[sides + 1];
            Color[] colors = new Color[sides + 1];
            int[] triangles = new int[sides * 3];
            for (int i = 0; i < sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides;
                vertices[i] = new Vector3(Mathf.Cos(a) * 0.09f, Mathf.Sin(a) * 0.09f, 0f);
                colors[i] = Color.Lerp(tint, Color.white, 0.35f);
                triangles[i * 3] = i; triangles[i * 3 + 1] = (i + 1) % sides; triangles[i * 3 + 2] = sides;
            }
            vertices[sides] = new Vector3(0f, 0f, -1f);
            colors[sides] = new Color(tint.r, tint.g, tint.b, 0f);
            Mesh mesh = new Mesh { name = "Nitro Flame", vertices = vertices, colors = colors, uv = new Vector2[sides + 1], triangles = triangles };
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Marks look different on every kind of ground, and slow ones lighter than fast ones.</summary>
        private static Color MarkColor(Vector3 p, bool road, float speed)
        {
            Color slow, fast;
            Beamer.World.Swatch ground;
            bool home = Beamer.World.WorldMap.FromHome(p.x, p.z) < Beamer.World.WorldMap.HomeHalf;
            // The ground itself knows best: verges and shoulders are part of the road's mesh, but they are not asphalt.
            if (!Under(p, out ground))
            {
                if (home) ground = Beamer.World.CityBuilder.SurfaceAt(p);
                else if (road) ground = Beamer.World.WorldMap.Road(p);
                else
                {
                    Beamer.World.WorldMap.Weights(p.x, p.z, out float desert, out float forest, out float snow);
                    ground = desert > 0.5f ? Beamer.World.Swatch.Sand : snow > 0.5f ? Beamer.World.Swatch.Snow : forest > 0.5f ? Beamer.World.Swatch.Moss : Beamer.World.Swatch.Grass;
                }
            }
            switch (ground)
            {
                case Beamer.World.Swatch.Ice: slow = new Color(0.8f, 0.93f, 0.98f); fast = new Color(0.97f, 1f, 1f); break; // scratches
                case Beamer.World.Swatch.Snow: case Beamer.World.Swatch.SnowShade: slow = new Color(0.76f, 0.83f, 0.9f); fast = new Color(0.5f, 0.59f, 0.7f); break; // packed snow, then slush
                case Beamer.World.Swatch.Sand: case Beamer.World.Swatch.SandDark: slow = new Color(0.75f, 0.61f, 0.41f); fast = new Color(0.58f, 0.38f, 0.22f); break; // the darker sand below
                case Beamer.World.Swatch.Dirt: slow = new Color(0.47f, 0.34f, 0.22f); fast = new Color(0.33f, 0.22f, 0.13f); break; // the wet earth below
                case Beamer.World.Swatch.RedRock: case Beamer.World.Swatch.RedRockDark: slow = new Color(0.6f, 0.32f, 0.2f); fast = new Color(0.42f, 0.2f, 0.12f); break;
                case Beamer.World.Swatch.Rock: case Beamer.World.Swatch.RockDark: slow = new Color(0.4f, 0.41f, 0.43f); fast = new Color(0.27f, 0.27f, 0.29f); break;
                case Beamer.World.Swatch.Moss: case Beamer.World.Swatch.MossDark: slow = new Color(0.27f, 0.41f, 0.23f); fast = new Color(0.36f, 0.26f, 0.16f); break; // flattened, then torn up
                case Beamer.World.Swatch.Grass: case Beamer.World.Swatch.Leaf: case Beamer.World.Swatch.Leaf2: slow = new Color(0.4f, 0.54f, 0.26f); fast = new Color(0.45f, 0.32f, 0.19f); break;
                case Beamer.World.Swatch.Sidewalk: case Beamer.World.Swatch.Plaza: case Beamer.World.Swatch.Concrete: slow = new Color(0.56f, 0.54f, 0.52f); fast = new Color(0.36f, 0.33f, 0.32f); break;
                case Beamer.World.Swatch.AsphaltSnow: case Beamer.World.Swatch.AsphaltSnowHalf: slow = new Color(0.32f, 0.35f, 0.4f); fast = new Color(0.2f, 0.2f, 0.23f); break;
                default: slow = new Color(0.245f, 0.245f, 0.25f); fast = new Color(0.185f, 0.145f, 0.125f); break; // rubber gets hot and brown
            }
            return Color.Lerp(slow, fast, speed);
        }

        /// <summary>Reads the colour of the triangle under a spot. Only meshes have one.</summary>
        private static bool Under(Vector3 p, out Beamer.World.Swatch ground)
        {
            ground = Beamer.World.Swatch.Asphalt;
            if (!UnityEngine.Physics.Raycast(p + Vector3.up * 0.4f, Vector3.down, out RaycastHit hit, 0.8f, 1, QueryTriggerInteraction.Ignore) || !(hit.collider is MeshCollider) || hit.collider.name == "Kerb Collider") return false;
            Vector2 uv = hit.textureCoord;
            ground = (Beamer.World.Swatch)(Mathf.Clamp((int)(uv.x * 32f), 0, 31) + 32 * Mathf.Clamp((int)(uv.y * 8f), 0, 7));
            return true;
        }

        /// <summary>The car was put somewhere else, so its marks end where they are.</summary>
        private void EndSkids()
        {
            for (int i = 0; i < 4; i++) marks.Lift(i);
        }

        private void LateUpdate()
        {
            if (car == null || Time.timeScale <= 0f) return;
            if (car.Destroyed != burnt)
            {
                burnt = car.Destroyed;
                paint.SetColor(BaseColor, burnt ? new Color(0.05f, 0.045f, 0.04f) : Paints[paintIndex]);
            }
            if (!burnt && Beamer.Input.DriveInput.PaintPressed)
            {
                paintIndex = (paintIndex + 1) % Paints.Length;
                paint.SetColor(BaseColor, Paints[paintIndex]);
                PlayerPrefs.SetInt("beamer.paint", paintIndex);
            }

            tailLamp.SetColor(EmissionColor, car.Braking ? new Color(1.6f, 0.05f, 0.03f) : new Color(0.3f, 0.01f, 0.01f));
            smokeTimer += Time.deltaTime;
            bool puff = smokeTimer > 0.035f;
            if (puff) smokeTimer = 0f;

            // Long drifts turn the smoke from white to warm orange.
            Color tint = Color.Lerp(new Color(0.92f, 0.92f, 0.94f), new Color(1f, 0.6f, 0.32f), car.DriftHeat * 0.8f);
            float strongest = 0f;
            for (int i = 0; i < 4; i++)
            {
                bool touching = car.GetWheelContact(i, out WheelHit hit);
                float slide = touching ? Mathf.Max(Mathf.Abs(hit.sidewaysSlip) * 2.2f - 0.45f, Mathf.Abs(hit.forwardSlip) - 0.55f) : 0f;
                slide = car.Body.linearVelocity.sqrMagnitude < 4f && car.EngineLoad < 0.5f ? 0f : Mathf.Clamp01(slide);
                if (slide > 0.04f && car.WaterDepth > 0.02f && Beamer.World.WaterLook.Covers(hit.point)) slide = 0f; // no smoke, no squeal and no marks under water
                strongest = Mathf.Max(strongest, slide);
                Vector3 mark = hit.point + hit.normal * 0.065f; // above the painted lines, which would cut it in pieces
                bool marking = Beamer.Core.GameSettings.SkidMarks.Value == 1 && slide > (marks.Marking(i) ? 0.04f : 0.08f); // the gap keeps a mark from flickering on and off
                if (!marking) marks.Lift(i);
                else marks.Press(i, mark, hit.normal, MarkColor(hit.point, hit.collider.name != "Ground", Mathf.InverseLerp(5f, 38f, car.Body.linearVelocity.magnitude)));
                // Braking in a straight line; in a drift the smoke stays thick.
                float thick = car.Braking && Mathf.Abs(car.SlipAngle) < 13f ? car.Spec.BrakeSmoke : 1f;
                if (puff && slide > 0.25f && Random.value < thick)
                    Fx.Smoke(hit.point + Vector3.up * 0.05f, car.Body.linearVelocity * 0.2f + Vector3.up * 0.8f, (1f + slide * 1.4f) * Mathf.Lerp(0.6f, 1f, thick),
                        WithAlpha(tint, (0.12f + slide * 0.22f) * Mathf.Lerp(0.6f, 1f, thick)));
                if (puff && i >= 2 && slide > 0.3f && car.DriftHeat > 0.45f)
                    Fx.Sparks(hit.point + Vector3.up * 0.08f, car.Body.linearVelocity * 0.6f, 1 + (int)(car.DriftHeat * 2f));
            }
            SkidAmount = Mathf.MoveTowards(SkidAmount, strongest, Time.deltaTime * 6f);

            if (puff && car.Health < 0.6f)
            {
                float bad = 1f - car.Health / 0.6f;
                float shade = Mathf.Lerp(0.7f, 0.08f, bad);
                if (Random.value < 0.25f + bad * 0.75f)
                    Fx.Smoke(transform.TransformPoint(EngineBay), car.Body.linearVelocity * 0.45f + Vector3.up * 1.6f, 0.8f + bad * 1.2f,
                        new Color(shade, shade, shade, 0.25f + bad * 0.35f));
            }

            // White steam from an overheating engine.
            if (puff && car.Overheat > 0f && Random.value < 0.35f + car.Overheat * 0.65f)
                Fx.Smoke(transform.TransformPoint(EngineBay + new Vector3(Random.Range(-0.5f, 0.5f), 0f, 0.1f)), car.Body.linearVelocity * 0.55f + Vector3.up * 2.6f,
                    0.7f + car.Overheat * 0.9f, new Color(0.95f, 0.97f, 1f, 0.25f + car.Overheat * 0.35f));

            // Nearly dead or already burning: flames from the engine bay.
            if (puff && (car.Destroyed || car.Stalled || car.Health < 0.2f) && Random.value < 0.6f)
                Fx.Fire(transform.TransformPoint(EngineBay + new Vector3(Random.Range(-0.4f, 0.4f), -0.05f, Random.Range(-0.6f, 0.1f))), car.Body.linearVelocity * 0.7f + Vector3.up * 2f, car.Destroyed ? 1.5f : car.Stalled ? 1.1f : 0.7f);

            UpdateBoost(puff);
        }

        private static Color WithAlpha(Color color, float alpha) => new Color(color.r, color.g, color.b, alpha);

        private void OnDestroy()
        {
            if (car != null) { car.Moved -= EndSkids; car.NitroKicked -= OnNitroKick; car.NitroEnded -= OnNitroEnd; }
            if (ribbonMaterial != null) Destroy(ribbonMaterial);
            if (paint != null) Destroy(paint);
            if (tailLamp != null) Destroy(tailLamp);
        }
    }
}
