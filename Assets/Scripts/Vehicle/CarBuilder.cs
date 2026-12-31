using Beamer.Game;
using UnityEngine;

namespace Beamer.Vehicle
{
    /// <summary>Puts the chosen car together: model, armor, solid boxes and wheels. Used at the start and again when the player swaps cars.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // only a texture that is made again when it is gone
    public static class CarBuilder
    {
        public const string ModelName = "Player Car Model";

        public static GameObject Model(CarSpec spec, int armor, Transform parent)
        {
            if (spec.Shape != null) return Beamer.Game.StolenCars.Model(spec, parent, ModelName);
            GameObject prefab = Resources.Load<GameObject>("City/" + spec.Model);
            if (prefab == null)
            {
                Debug.LogError(spec.Model + " is missing from Assets/Resources/City.");
                return null;
            }
            GameObject model = Object.Instantiate(prefab, parent, false);
            model.name = ModelName;
            CarCabin.Furnish(spec, model.transform);
            if (!spec.TakesArmor || armor <= 0) return model;
            GameObject kit = Resources.Load<GameObject>("City/CoupeArmor");
            if (kit == null) return model;
            // Every step adds a piece to the ones before it.
            GameObject all = Object.Instantiate(kit, parent, false);
            for (int i = 1; i <= armor; i++)
                foreach (Transform piece in all.GetComponentsInChildren<Transform>())
                    if (piece.name == "Car_Armor" + i) { piece.SetParent(model.transform, true); break; }
            all.SetActive(false);
            Object.Destroy(all);
            return model;
        }

        public static void Fit(CubeCarController car, CarDamage damage, Beamer.Effects.CarEffects effects, bool fresh)
        {
            CarSpec spec = Garage.Car;
            Transform old = car.transform.Find(ModelName);
            if (old != null)
            {
                old.SetParent(null, false);
                old.gameObject.SetActive(false);
                Object.Destroy(old.gameObject);
            }
            int armor = spec.TakesArmor ? Garage.Level(Upgrade.Armor) : 0;
            GameObject model = Model(spec, armor, car.transform);
            if (model == null) return;

            foreach (BoxCollider box in car.GetComponents<BoxCollider>()) Object.Destroy(box);
            // Slippery bodywork slides along walls instead of catching on them.
            PhysicsMaterial metal = new PhysicsMaterial("Bodywork")
                { dynamicFriction = 0.25f, staticFriction = 0.25f, bounciness = 0.05f, frictionCombine = PhysicsMaterialCombine.Minimum };
            for (int i = 0; i < spec.Boxes.Length; i++)
            {
                BoxCollider box = car.gameObject.AddComponent<BoxCollider>();
                float nose = i == 0 && armor > 0 ? 0.1f + armor * 0.07f : 0f;
                box.center = spec.Boxes[i].Centre + Vector3.forward * (nose * 0.5f);
                box.size = spec.Boxes[i].Size + Vector3.forward * nose;
                box.sharedMaterial = metal;
            }
            damage.Fit(model.transform);
            effects.Fit(model.transform);
            if (spec.Shape == null) CarCabin.Seat(car, model.transform); // nobody can look into the others
            car.Fit(spec, fresh);
        }

        private static Material armorMaterial, glassMaterial;

        /// <summary>Tinted glass that shows who is driving.</summary>
        public static Material GlassMaterial
        {
            get
            {
                if (glassMaterial != null) return glassMaterial;
                glassMaterial = new Material(Beamer.World.CityKit.LoadMaterial("PaletteFade")) { name = "Car Glass" };
                glassMaterial.SetTexture("_BaseMap", null);
                glassMaterial.SetColor("_BaseColor", new Color(0.07f, 0.13f, 0.18f, 0.42f));
                glassMaterial.SetFloat("_Smoothness", 0.9f);
                return glassMaterial;
            }
        }

        /// <summary>Worn steel tread plate with a warning stripe. Drawn by code, so it needs no picture file.</summary>
        public static Material ArmorMaterial
        {
            get
            {
                if (armorMaterial != null) return armorMaterial;
                const int size = 128;
                Texture2D plate = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "Armor Plate", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
                Color[] pixels = new Color[size * size];
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        float worn = Mathf.PerlinNoise(x * 0.06f, y * 0.06f) * 0.12f + Mathf.PerlinNoise(x * 0.31f + 9f, y * 0.09f) * 0.08f;
                        Color color = new Color(0.43f, 0.45f, 0.49f) * (0.88f + worn);
                        // Raised diamonds, every second one turned the other way.
                        int cx = x / 16, cy = y / 16;
                        float dx = x % 16 - 7.5f, dy = y % 16 - 7.5f, turn = (cx + cy) % 2 == 0 ? 1f : -1f;
                        float along = (dx + dy * turn) * 0.707f, across = (dx * turn - dy) * 0.707f, shape = Mathf.Abs(along) / 7.2f + Mathf.Abs(across) / 2.7f;
                        if (shape < 1f) color = new Color(0.72f, 0.75f, 0.8f) * (0.86f + (dy - dx) * 0.022f);
                        else if (shape < 1.45f) color *= dy < 0f ? 0.62f : 0.85f;
                        if (y < 22)
                        {
                            color = (x + y) % 32 < 16 ? new Color(0.98f, 0.76f, 0.1f) : new Color(0.1f, 0.1f, 0.11f);
                            if (worn > 0.125f) color = Color.Lerp(color, new Color(0.45f, 0.46f, 0.5f), 0.65f); // scratched
                        }
                        else if (y < 25 || y > 125) color *= 0.55f;
                        color.a = 1f;
                        pixels[y * size + x] = color;
                    }
                plate.SetPixels(pixels);
                plate.Apply(true, true);
                armorMaterial = new Material(Beamer.World.CityKit.LoadMaterial("Trim")) { name = "Armor" };
                armorMaterial.SetTexture("_BaseMap", plate);
                armorMaterial.SetColor("_BaseColor", Color.white);
                armorMaterial.SetFloat("_Smoothness", 0.35f);
                return armorMaterial;
            }
        }
    }
}
