using System.Collections.Generic;
using Beamer.Game;
using UnityEngine;
using UnityEngine.UIElements;

namespace Beamer.UI
{
    /// <summary>
    /// The live trick counter, right above the health bar. The number stays upright and in its place while it counts up and changes
    /// colour, single tricks pop out above it, and a finished chain flies into the total: all the points the player has.
    /// </summary>
    public sealed class ScoreWidget
    {
        private const float FlySeconds = 0.6f, PopSeconds = 1.3f;
        private static readonly Color[] Heat =
        {
            new Color(1f, 1f, 1f), new Color(1f, 0.88f, 0.45f), new Color(1f, 0.74f, 0.25f), new Color(1f, 0.58f, 0.18f),
            new Color(1f, 0.42f, 0.2f), new Color(1f, 0.3f, 0.35f), new Color(1f, 0.3f, 0.62f), new Color(0.85f, 0.4f, 1f)
        };

        private sealed class Pop { public Label Label; public float Age = PopSeconds; }

        private readonly GameDirector director;
        private readonly Beamer.Vehicle.CubeCarController car;
        private readonly VisualElement root, chain, fill, feed, rankFill;
        private readonly Label score, points, flat, multiplier, name, flyer, rank;
        private readonly List<Pop> pops = new List<Pop>();
        private float shownPoints, shownScore = -1f, chainOpacity, multiplierPunch, scorePunch, flyTime = FlySeconds;
        private int lastMultiplier = 1, scoreHeld, lastPointText = -1, lastScoreText = -1, lastFlat = -1, lastTitle = -1;
        private Vector2 flyFrom, flyTo;
        private int lastRank = -1, lastXp = -1;
        private float bankSize, rankPunch;

        public ScoreWidget(VisualElement panel, GameDirector game, Beamer.Vehicle.CubeCarController vehicle)
        {
            root = panel;
            director = game;
            car = vehicle;
            score = panel.Q<Label>("score-value");
            rank = panel.Q<Label>("score-rank");
            rankFill = panel.Q("score-fill");
            // Slightly deeper on the left, full colour at the tip. The bar is the way to the next level; its colour is laid over it.
            shine = new Texture2D(32, 1, TextureFormat.RGBA32, false) { name = "Score Gradient", wrapMode = TextureWrapMode.Clamp };
            for (int i = 0; i < 32; i++) shine.SetPixel(i, 0, Color.Lerp(new Color(0.92f, 0.62f, 0.55f), Color.white, i / 31f));
            shine.Apply();
            rankFill.style.backgroundImage = Background.FromTexture2D(shine);
            chain = panel.Q("chain");
            points = panel.Q<Label>("chain-points");
            flat = panel.Q<Label>("chain-flat");
            multiplier = panel.Q<Label>("chain-multiplier");
            name = panel.Q<Label>("chain-label");
            fill = panel.Q("chain-fill");
            feed = panel.Q("chain-feed");
            flyer = panel.Q<Label>("score-flyer");
            flyer.style.display = DisplayStyle.None;
            for (int i = 0; i < 3; i++)
            {
                Label label = new Label { pickingMode = PickingMode.Ignore };
                label.AddToClassList("chain-pop");
                label.style.display = DisplayStyle.None;
                feed.Add(label);
                pops.Add(new Pop { Label = label });
            }
            director.Scored += OnScored;
            director.Banked += OnBanked;
        }

        private readonly Texture2D shine;

        public void Dispose()
        {
            Object.Destroy(shine);
            director.Scored -= OnScored;
            director.Banked -= OnBanked;
        }

        private void OnScored(string trick, int value)
        {
            // Reuse the oldest pop-up and move it to the bottom of the list, next to the number.
            Pop pop = pops[pops.Count - 1];
            pops.RemoveAt(pops.Count - 1);
            pops.Insert(0, pop);
            pop.Label.BringToFront();
            pop.Label.text = trick + "  +" + value;
            pop.Label.style.display = DisplayStyle.Flex;
            pop.Age = 0f;
        }

        private void OnBanked(int value)
        {
            // The total waits for the flying number to land before it counts up.
            if (flyTime >= FlySeconds) scoreHeld = value; else scoreHeld += value;
            bankSize = Mathf.Clamp01(scoreHeld / 3000f); // a big catch lands harder
            flyer.text = "+" + value.ToString("N0");
            flyer.style.color = Heat[Mathf.Clamp(lastMultiplier - 1, 0, Heat.Length - 1)];
            flyer.style.display = DisplayStyle.Flex;
            flyFrom = chain.resolvedStyle.display == DisplayStyle.None ? new Vector2(root.layout.width * 0.5f, root.layout.height - 100f) : root.WorldToLocal(points.worldBound.center);
            flyTo = root.WorldToLocal(score.worldBound.center);
            flyTime = 0f;
        }

        public void Update(float dt)
        {
            UpdateChain(dt);
            UpdatePops(dt);
            UpdateTotal(dt);
        }

        /// <summary>Whether the counter needs its place above the health bar right now.</summary>
        public bool Counting => chainOpacity > 0f || pops[0].Age < PopSeconds;

        private void UpdateChain(float dt)
        {
            // Points that the multiplier touches are the big number; with nothing but crashes it is theirs.
            float tricks = director.ChainPoints, crashes = director.FlatPoints, main = tricks >= 1f ? tricks : crashes;
            bool active = main >= 2f;
            chainOpacity = Mathf.MoveTowards(chainOpacity, active ? 1f : 0f, dt * (active ? 9f : 7f));
            chain.style.display = chainOpacity > 0f ? DisplayStyle.Flex : DisplayStyle.None;
            if (!active) { shownPoints = 0f; lastMultiplier = 1; }
            if (chainOpacity <= 0f) return;
            chain.style.opacity = chainOpacity;
            if (!active) return;

            shownPoints = Mathf.Lerp(shownPoints, main, 1f - Mathf.Exp(-13f * dt));
            int rounded = Mathf.RoundToInt(shownPoints);
            if (rounded != lastPointText)
            {
                lastPointText = rounded;
                points.text = rounded.ToString("N0");
            }

            int beside = tricks >= 1f ? Mathf.RoundToInt(crashes) : 0;
            if (beside != lastFlat)
            {
                lastFlat = beside;
                flat.text = beside > 0 ? "+" + beside.ToString("N0") : "";
            }

            int times = director.Multiplier;
            if (times > lastMultiplier) multiplierPunch = 1f;
            lastMultiplier = times;
            multiplier.text = "x" + times;
            multiplier.style.display = times > 1 ? DisplayStyle.Flex : DisplayStyle.None;
            Color heat = Heat[Mathf.Clamp(times - 1, 0, Heat.Length - 1)];
            points.style.color = heat;
            multiplier.style.backgroundColor = heat;
            fill.style.backgroundColor = heat;
            fill.style.width = Length.Percent(Mathf.Clamp01(director.ChainTime01) * 100f);

            // The single tricks above the number already say what it was for.
            bool drifting = director.Drifting;
            name.style.visibility = drifting || pops[0].Age >= PopSeconds ? StyleKeyword.Null : Visibility.Hidden;
            name.text = drifting ? "DRIFT  " + Mathf.RoundToInt(Mathf.Abs(car.SlipAngle)) + "\u00B0" : director.ChainLabel;
            multiplierPunch = Mathf.MoveTowards(multiplierPunch, 0f, dt * 2.6f);

            multiplier.style.scale = new Scale(Vector2.one * (1f + multiplierPunch * multiplierPunch * 0.5f));
        }

        private void UpdatePops(float dt)
        {
            foreach (Pop pop in pops)
            {
                if (pop.Age >= PopSeconds) continue;
                pop.Age += dt;
                if (pop.Age >= PopSeconds) { pop.Label.style.display = DisplayStyle.None; continue; }
                float enter = Mathf.Clamp01(pop.Age / 0.14f);
                pop.Label.style.opacity = Mathf.Min(enter, (PopSeconds - pop.Age) / 0.4f);
                pop.Label.style.scale = new Scale(Vector2.one * (1f + (1f - enter) * 0.7f));
            }
        }

        private void UpdateTotal(float dt)
        {
            if (flyTime < FlySeconds)
            {
                flyTime += dt;
                float t = Mathf.Clamp01(flyTime / FlySeconds), eased = t * t * (3f - 2f * t);
                Vector2 at = Vector2.Lerp(flyFrom, flyTo, eased) + Vector2.up * (Mathf.Sin(t * Mathf.PI) * 40f);
                flyer.style.left = at.x - 150f;
                flyer.style.top = at.y - 35f;
                flyer.style.scale = new Scale(Vector2.one * (0.8f * (1f + Mathf.Sin(t * Mathf.PI) * 0.35f)));
                flyer.style.opacity = Mathf.Clamp01((1f - t) * 5f);
                if (flyTime >= FlySeconds)
                {
                    scoreHeld = 0;
                    scorePunch = 1f;
                    flyer.style.display = DisplayStyle.None;
                }
            }

            float target = director.Wallet - scoreHeld;
            if (shownScore < 0f) shownScore = target; // no counting up from zero when the game starts
            shownScore = Mathf.Abs(target - shownScore) < Mathf.Max(1f, target * 0.000001f) ? target : Mathf.Lerp(shownScore, target, 1f - Mathf.Exp(-7f * dt));
            int rounded = shownScore == target ? director.Wallet - scoreHeld : Mathf.RoundToInt(shownScore); // a float is not exact with many millions
            if (rounded != lastScoreText)
            {
                lastScoreText = rounded;
                score.text = rounded.ToString("N0");
                score.style.fontSize = rounded >= 100000000 ? 44f : rounded >= 1000000 ? 56f : 72f; // millions stay clear of the messages
                score.style.marginTop = rounded >= 100000000 ? -1f : rounded >= 1000000 ? -4f : -8f;
            }
            scorePunch = Mathf.MoveTowards(scorePunch, 0f, dt * 2.4f);
            score.style.scale = new Scale(Vector2.one * (1f + scorePunch * scorePunch * (0.2f + bankSize * 0.35f)));
            float shake = scorePunch * scorePunch * bankSize * 7f;
            score.style.translate = new Translate(Mathf.Sin(Time.unscaledTime * 67f) * shake, Mathf.Cos(Time.unscaledTime * 59f) * shake);
            UpdateRank(dt);
            score.style.color = Color.Lerp(new Color(0.98f, 0.99f, 1f), new Color(1f, 0.8f, 0.35f), scorePunch);
        }

        private void UpdateRank(float dt)
        {
            // The level comes from exploring, the title from the points. They have nothing to do with each other.
            int level = director.Level, title = director.Rank;
            if (level != lastRank || title != lastTitle)
            {
                if (lastRank >= 0 && (level > lastRank || title > lastTitle)) rankPunch = 1f;
                lastRank = level;
                lastTitle = title;
                rank.text = "LV " + (level + 1) + " \u2022 " + ScoreRanks.Name(title);
                rank.style.color = rankFill.style.unityBackgroundImageTintColor = Heat[Mathf.Min(title / 2 + 1, Heat.Length - 1)];
            }
            if (director.Xp != lastXp)
            {
                lastXp = director.Xp;
                float from = GameDirector.XpFor(level), to = GameDirector.XpFor(level + 1);
                rankFill.style.width = Length.Percent(Mathf.Clamp01((lastXp - from) / (to - from)) * 100f);
            }
            if (rankPunch <= 0f) return;
            rankPunch = Mathf.MoveTowards(rankPunch, 0f, dt * 1.4f);
            rank.style.scale = new Scale(Vector2.one * (1f + rankPunch * rankPunch * 0.6f));
        }
    }
}
