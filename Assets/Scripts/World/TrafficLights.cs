using System.Collections.Generic;
using UnityEngine;

namespace Beamer.World
{
    /// <summary>Runs every traffic light from one clock, so nothing needs to be stored per junction.</summary>
    public sealed class TrafficLights : MonoBehaviour
    {
        public enum Lamp { Green, Yellow, Red }

        private const float Green = 8f, Yellow = 2f, AllRed = 1.2f, Half = Green + Yellow + AllRed;

        private sealed class Signal { public int I, J; public bool NorthSouth; public MeshRenderer Pole, View; public MeshFilter Lens; public int Shown = -1; }

        private readonly List<Signal> signals = new List<Signal>();
        private readonly Mesh[] meshes = new Mesh[3];
        private readonly Material[] materials = new Material[3];
        private float timer;

        private void Awake()
        {
            string[] names = { "Green", "Yellow", "Red" };
            for (int i = 0; i < 3; i++)
            {
                meshes[i] = CityKit.Get("L_" + names[i]);
                materials[i] = CityKit.LoadMaterial("Signal" + names[i]);
            }
        }

        public static Lamp At(int i, int j, bool northSouth)
        {
            // Neighbouring junctions are shifted, so a steady drive catches some greens in a row.
            float t = Mathf.Repeat(Time.time + (i + j) * 4.7f + (northSouth ? 0f : Half), Half * 2f);
            return t < Green ? Lamp.Green : t < Green + Yellow ? Lamp.Yellow : Lamp.Red;
        }

        public void Add(GameObject pole, int i, int j, bool northSouth)
        {
            GameObject lens = new GameObject("Lit Lamp") { layer = CityBuilder.PropLayer };
            lens.transform.SetParent(pole.transform, false);
            Signal signal = new Signal { I = i, J = j, NorthSouth = northSouth, Pole = pole.GetComponent<MeshRenderer>() };
            signal.Lens = lens.AddComponent<MeshFilter>();
            signal.View = lens.AddComponent<MeshRenderer>();
            signal.View.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            signals.Add(signal);
        }

        private void Update()
        {
            timer += Time.deltaTime;
            if (timer < 0.1f) return;
            timer = 0f;
            foreach (Signal signal in signals)
            {
                if (signal.View.enabled != signal.Pole.enabled) signal.View.enabled = signal.Pole.enabled;
                int lamp = (int)At(signal.I, signal.J, signal.NorthSouth);
                if (lamp == signal.Shown) continue;
                signal.Shown = lamp;
                signal.Lens.sharedMesh = meshes[lamp];
                signal.View.sharedMaterial = materials[lamp];
            }
        }
    }
}
