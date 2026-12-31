using System.Collections.Generic;
using Beamer.Game;
using UnityEngine;
using UnityEngine.UIElements;

namespace Beamer.UI
{
    /// <summary>
    /// The live trick counter. Points roll up while sliding, the number grows, heats up and leans into the drift,
    /// single tricks pop out below it, and a finished chain flies into the total.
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
        private readonly VisualElement root, box, compass, activity, chain, fill, feed, rankFill;
        private readonly Label score, best, points, multiplier, name, flyer, rank;
        private readonly List<Pop> pops = new List<Pop>();
        private float shownPoints, shownScore, chainOpacity, pointPunch, multiplierPunch, scorePunch, lean, flyTime = FlySeconds;
        private int lastMultiplier = 1, scoreHeld, lastPointText = -1, lastScoreText = -1, lastBest = -1;
        private Vector2 flyFrom, flyTo;
        private int lastRank = -1;
        private float bankSize, rankPunch;

        public ScoreWidget(VisualElement panel, GameDirector game, Beamer.Vehicle.CubeCarController vehicle)
        {
            root = panel;
            director = game;
            car = vehicle;
            score = panel.Q<Label>("score-value");
            best = panel.Q<Label>("score-best");
            rank = panel.Q<Label>("score-rank");
            rankFill = panel.Q("score-fill");
            // Slightly deeper on the left, full colour at the tip. The colour of the rank is laid over it.
            shine = new Texture2D(32, 1, TextureFormat.RGBA32, false) { name = "Score Gradient", wrapMode = TextureWrapMode.Clamp };
            for (int i = 0; i < 32; i++) shine.SetPixel(i, 0, Color.Lerp(new Color(0.92f, 0.62f, 0.55f), Color.white, i / 31f));
            shine.Apply();
            rankFill.style.backgroundImage = Background.FromTexture2D(shine);
            chain = panel.Q("chain");
            box = panel.Q("chain-box");
            compass = panel.Q("compass");
            activity = panel.Q("activity");
            points = panel.Q<Label>("chain-points");
            multiplier = panel.Q<Label>("chain-multiplier");
            name = panel.Q<Label>("chain-label");
            fill = panel.Q("chain-fill");
            feed = panel.Q("chain-feed");
            flyer = panel.Q<Label>("score-flyer");
            flyer.style.display = DisplayStyle.None;
            for (int i = 0; i < 4; i++)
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
            pointPunch = 1f;
            // Reuse the oldest pop-up and move it to the top of the list.
            Pop pop = pops[pops.Count - 1];
            pops.RemoveAt(pops.Count - 1);
            pops.Insert(0, pop);
            pop.Label.SendToBack();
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
            flyFrom = chain.resolvedStyle.display == DisplayStyle.None ? new Vector2(root.layout.width - 155f, AsideTop + 60f) : root.WorldToLocal(points.worldBound.center);
            flyTo = root.WorldToLocal(score.worldBound.center);
            flyTime = 0f;
            // On the way up from below the score there is no room for the single tricks as well.
            flySize = movedAside ? 0.66f : 1f;
            if (movedAside) foreach (Pop pop in pops) pop.Age = Mathf.Max(pop.Age, PopSeconds - 0.12f);
        }

        public void Update(float dt)
        {
            PlaceChain(dt);
            UpdateChain(dt);
            UpdatePops(dt);
            UpdateTotal(dt);
        }

        private const float AsideTop = 156f;
        private float aside, middleTop, flySize = 1f;
        private bool movedAside;

        /// <summary>
        /// Tricks count up in the middle of the screen. As soon as a message needs that spot the counter slides over
        /// below the score, and it stays there until the chain is finished, so it does not go back and forth.
        /// </summary>
        private void PlaceChain(float dt)
        {
            bool idle = chainOpacity <= 0f && pops[0].Age >= PopSeconds;
            if (director.BannerTime > 0f) movedAside = true; else if (idle) movedAside = false;
            aside = idle ? movedAside ? 1f : 0f : Mathf.MoveTowards(aside, movedAside ? 1f : 0f, dt * 4f);
            float goal = 66f;
            if (compass.resolvedStyle.display != DisplayStyle.None) goal += 110f;
            if (activity.resolvedStyle.display != DisplayStyle.None) goal += activity.layout.height + 10f;
            middleTop = idle ? goal : Mathf.Lerp(middleTop, goal, 1f - Mathf.Exp(-10f * dt));
            float width = root.layout.width;
            if (!(width > 1f)) return;
            float t = aside * aside * (3f - 2f * aside);
            box.style.left = Mathf.Lerp(width * 0.5f - 115f, width - 270f, t);
            box.style.top = Mathf.Lerp(middleTop, AsideTop, t);
            box.style.scale = new Scale(Vector2.one * Mathf.Lerp(1f, 0.85f, t));
        }

        private void UpdateChain(float dt)
        {
            bool active = director.ChainPoints >= 5f;
            chainOpacity = Mathf.MoveTowards(chainOpacity, active ? 1f : 0f, dt * (active ? 9f : 7f));
            chain.style.display = chainOpacity > 0f ? DisplayStyle.Flex : DisplayStyle.None;
            if (!active) { shownPoints = 0f; lastMultiplier = 1; }
            if (chainOpacity <= 0f) return;
            chain.style.opacity = chainOpacity;
            if (!active) return;

            shownPoints = Mathf.Lerp(shownPoints, director.ChainPoints, 1f - Mathf.Exp(-13f * dt));
            int rounded = Mathf.RoundToInt(shownPoints);
            if (rounded != lastPointText)
            {
                lastPointText = rounded;
                points.text = rounded.ToString("N0");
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

            bool drifting = director.Drifting;
            name.text = drifting ? "DRIFT  " + Mathf.RoundToInt(Mathf.Abs(car.SlipAngle)) + "\u00B0" : director.ChainLabel;
            lean = Mathf.Lerp(lean, drifting ? Mathf.Clamp(car.SlipAngle * -0.16f, -7f, 7f) : 0f, 1f - Mathf.Exp(-7f * dt));
            pointPunch = Mathf.MoveTowards(pointPunch, 0f, dt * 4f);
            multiplierPunch = Mathf.MoveTowards(multiplierPunch, 0f, dt * 2.6f);

            float size = 1f + Mathf.Clamp01(director.ChainPoints / 1500f) * 0.4f + pointPunch * pointPunch * 0.3f;
            size = Mathf.Lerp(size, 0.9f, aside * 0.75f); // less room at the side
            float buzz = drifting ? 1f + car.DriftHeat * 2f : 0f; // trembles harder the longer the slide
            float t = Time.unscaledTime;
            points.style.scale = new Scale(Vector2.one * size);
            points.style.rotate = new Rotate(new Angle(lean));
            points.style.translate = new Translate(Mathf.Sin(t * 47f) * buzz, Mathf.Cos(t * 39f) * buzz);
            multiplier.style.scale = new Scale(Vector2.one * (1f + multiplierPunch * multiplierPunch * 0.8f));
            multiplier.style.rotate = new Rotate(new Angle(-6f + multiplierPunch * 14f));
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
                flyer.style.scale = new Scale(Vector2.one * (flySize * (1f + Mathf.Sin(t * Mathf.PI) * 0.35f)));
                flyer.style.opacity = Mathf.Clamp01((1f - t) * 5f);
                if (flyTime >= FlySeconds)
                {
                    scoreHeld = 0;
                    scorePunch = 1f;
                    flyer.style.display = DisplayStyle.None;
                }
            }

            float target = director.Score - scoreHeld;
            shownScore = Mathf.Abs(target - shownScore) < 1f ? target : Mathf.Lerp(shownScore, target, 1f - Mathf.Exp(-7f * dt));
            int rounded = Mathf.RoundToInt(shownScore);
            if (rounded != lastScoreText)
            {
                lastScoreText = rounded;
                score.text = rounded.ToString("N0");
            }
            scorePunch = Mathf.MoveTowards(scorePunch, 0f, dt * 2.4f);
            score.style.scale = new Scale(Vector2.one * (1f + scorePunch * scorePunch * (0.2f + bankSize * 0.35f)));
            float shake = scorePunch * scorePunch * bankSize * 7f;
            score.style.translate = new Translate(Mathf.Sin(Time.unscaledTime * 67f) * shake, Mathf.Cos(Time.unscaledTime * 59f) * shake);
            UpdateRank(dt);
            score.style.color = Color.Lerp(new Color(0.98f, 0.99f, 1f), new Color(1f, 0.8f, 0.35f), scorePunch);
            // Beating the record is shown the whole time it is happening.
            bool record = director.Score > 0 && director.Score >= director.BestScore;
            int shownBest = record ? -2 : director.BestScore;
            if (shownBest == lastBest) return;
            lastBest = shownBest;
            best.text = record ? "NEW BEST!" : "BEST " + shownBest.ToString("N0");
            best.style.color = record ? new Color(1f, 0.8f, 0.36f) : new Color(0.89f, 0.92f, 0.95f);
        }

        private void UpdateRank(float dt)
        {
            int now = ScoreRanks.IndexOf(Mathf.RoundToInt(shownScore));
            if (now != lastRank)
            {
                if (now > lastRank && lastRank >= 0) rankPunch = 1f;
                lastRank = now;
                rank.text = ScoreRanks.Name(now);
                rank.style.color = rankFill.style.unityBackgroundImageTintColor = Heat[Mathf.Min(now + 1, Heat.Length - 1)];
            }
            rankFill.style.width = Length.Percent(ScoreRanks.Progress(shownScore, now) * 100f);
            if (rankPunch <= 0f) return;
            rankPunch = Mathf.MoveTowards(rankPunch, 0f, dt * 1.4f);
            rank.style.scale = new Scale(Vector2.one * (1f + rankPunch * rankPunch * 0.6f));
        }
    }
}
