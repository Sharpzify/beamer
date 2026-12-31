using Beamer.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace Beamer.UI
{
    /// <summary>The health bar at the bottom of the screen. Bright after a hit, then it fades back; when the car is in bad shape it stays and flashes.</summary>
    public sealed class HealthWidget
    {
        private const float BrightSeconds = 3.5f;
        private const float FadedOpacity = 0.35f;
        private static readonly Color Good = new Color(0.25f, 0.88f, 0.56f), Worn = new Color(1f, 0.78f, 0.25f), Bad = new Color(1f, 0.3f, 0.3f);

        private readonly VisualElement row, fill, ghost;
        private float shown = 1f, trail = 1f, last = 1f;
        private float bright = BrightSeconds, opacity = 1f, punch, trailDelay, beat;
        private int lastPercent = -1;
        private Color color = Good;
        private bool wasSafe, wasLow, wasOnFoot, healing;
        private float zoom = 1f;

        public const float ZoomSeconds = 0.9f;

        /// <summary>Quickly up, a short hold, softly back: from 0 to 1 and back to 0 while t runs from 0 to 1.</summary>
        public static float Bump(float t) => Mathf.SmoothStep(0f, 1f, t / 0.18f) * (1f - Mathf.SmoothStep(0f, 1f, (t - 0.45f) / 0.55f));

        public HealthWidget(VisualElement root)
        {
            row = root.Q("health");
            fill = root.Q("health-fill");
            ghost = root.Q("health-ghost");
        }

        /// <param name="safe">Nothing can hurt the car right now: the bar turns blue.</param>
        /// <param name="onFoot">Whose health it is: the player's own or that of the car.</param>
        public void Update(float health, bool safe, bool onFoot, float dt)
        {
            if (onFoot != wasOnFoot)
            {
                wasOnFoot = onFoot;
                last = shown = trail = health;
                healing = false;
            }
            if (Mathf.Abs(health - last) > 0.0005f)
            {
                if (last - health > 0.004f) // a slowly boiling engine should not shake the bar
                {
                    punch = Mathf.Clamp01(punch + 0.35f + (last - health) * 3f);
                    trailDelay = 0.5f;
                }
                else if (health > last + 0.05f) healing = true;
                last = health;
                bright = BrightSeconds;
            }

            if (healing)
            {
                // After a repair the bar visibly fills up, then jumps out once it is full.
                shown = Mathf.MoveTowards(shown, health, dt * 1.6f);
                bright = BrightSeconds;
                if (shown >= health - 0.001f) { healing = false; zoom = 0f; }
            }
            else shown = Mathf.Lerp(shown, health, 1f - Mathf.Exp(-14f * dt));
            zoom = Mathf.MoveTowards(zoom, 1f, dt / ZoomSeconds);
            trailDelay -= dt;
            if (trail < shown) trail = shown;
            else if (trailDelay <= 0f) trail = Mathf.MoveTowards(trail, shown, dt * 0.55f);
            fill.style.width = Length.Percent(shown * 100f);
            ghost.style.width = Length.Percent(trail * 100f);

            Color wanted = health > 0.55f ? Color.Lerp(Worn, Good, (health - 0.55f) / 0.3f) : Color.Lerp(Bad, Worn, (health - 0.2f) / 0.35f);
            int percent = Mathf.RoundToInt(health * 100f);
            if (percent != lastPercent)
            {
                lastPercent = percent;
                color = wanted;
                fill.style.backgroundColor = safe ? new Color(0.3f, 0.72f, 1f) : color;
            }

            if (safe != wasSafe)
            {
                wasSafe = safe;
                fill.style.backgroundColor = safe ? new Color(0.3f, 0.72f, 1f) : color;
                punch = 0.6f;
            }
            if (safe) bright = 1f;
            bright -= dt;
            float target = bright > 0f || health < Beamer.Game.GameDirector.LowHealth || GameSettings.HealthBar.Value == 1 ? 1f : FadedOpacity;
            opacity = Mathf.MoveTowards(opacity, target, dt * (target > opacity ? 8f : 0.9f));
            row.style.opacity = opacity;

            punch = Mathf.MoveTowards(punch, 0f, dt * 2.2f);
            bool low = !safe && health < Beamer.Game.GameDirector.LowHealth;
            if (low || wasLow)
            {
                wasLow = low;
                beat += dt * Mathf.Lerp(14f, 7f, health / Beamer.Game.GameDirector.LowHealth);
                fill.style.backgroundColor = low ? Color.Lerp(color, new Color(1f, 0.85f, 0.8f), Mathf.Pow(Mathf.Max(0f, Mathf.Sin(beat)), 3f) * 0.8f) : color;
            }
            row.style.scale = new Scale(Vector2.one * (1f + punch * punch * 0.18f + Bump(zoom) * 0.5f));
            float shake = punch * punch * 9f;
            row.style.translate = new Translate(Mathf.Sin(Time.unscaledTime * 71f) * shake, Mathf.Sin(Time.unscaledTime * 53f) * shake * 0.5f);
        }
    }
}
