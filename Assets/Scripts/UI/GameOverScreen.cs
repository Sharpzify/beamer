using System;
using Beamer.Game;
using UnityEngine;
using UnityEngine.UIElements;

namespace Beamer.UI
{
    /// <summary>After the big explosion: a cheeky line, the score, and Retry or Exit.</summary>
    public sealed class GameOverScreen
    {
        /// <summary>Time to enjoy the explosion before the text covers it.</summary>
        private const float Delay = 4.9f;

        private static readonly string[] Titles =
        {
            "Try Again?", "Do Better LOL", "Skill Issue", "Well, That Escalated", "You Had ONE Car", "Insurance Said No",
            "Was That The Brake?", "Nice Parking Job", "Wasted Gas, Wasted City", "10/10 Landing", "My Grandma Drives Better", "Oops.",
            "Certified Menace", "Brakes Are Free", "That Was A Choice", "Airbag? What Airbag?", "The City Has Left The Chat",
            "GPS: Recalculating...", "Speedrun Complete", "Car.exe Stopped Working"
        };
        private static readonly string[] Lines =
        {
            "The city would like a word with you.", "Nobody saw that. Except everyone.", "Your license has been revoked. Twice.",
            "The mayor is crying.", "At least the pizza is well done now.", "Good news: no more traffic.", "Repairs are free at the gas station, you know.",
            "The street lamps send their regards.", "Have you tried not hitting things?", "That will not buff out.",
            "Somewhere, a driving instructor just quit.", "Google Maps has marked this area as gone.", "Great job. The pigeons are homeless now.",
            "You turned a car into modern art.", "The tow truck driver said no.", "Even the crash test dummies looked away.",
            "On the bright side, plenty of free parking.", "Your insurance company has blocked your number."
        };

        private readonly GameDirector director;
        private readonly VisualElement screen, card;
        private readonly VisualElement[] hidden;
        private readonly Label title, line, score, rank;
        private bool wasOver, shown, counted;
        private float age;
        private int lastTitle = -1, lastLine = -1;

        public GameOverScreen(VisualElement root, GameDirector game, Action exit)
        {
            director = game;
            screen = root.Q("gameover");
            card = root.Q("gameover-card");
            title = root.Q<Label>("gameover-title");
            line = root.Q<Label>("gameover-line");
            score = root.Q<Label>("gameover-score");
            rank = root.Q<Label>("gameover-rank");
            hidden = root.Query(className: "play-hud").ToList().ToArray();
            root.Q<Button>("gameover-retry").clicked += Retry;
            root.Q<Button>("gameover-exit").clicked += exit;
            screen.style.display = DisplayStyle.None;
        }

        private void Retry()
        {
            if (director.GameOver && !director.Busted) director.Retry();
        }

        public void Update(float dt)
        {
            if (director.GameOver != wasOver)
            {
                wasOver = director.GameOver;
                shown = false;
                screen.style.display = DisplayStyle.None;
                foreach (VisualElement part in hidden) part.style.visibility = wasOver ? Visibility.Hidden : Visibility.Visible;
            }
            if (!wasOver || director.Busted) return; // an arrest has its own screen
            if (!shown)
            {
                if (director.GameOverTime < Delay) return;
                shown = true;
                age = 0f;
                title.text = Pick(Titles, ref lastTitle);
                title.style.fontSize = title.text.Length > 16 ? 62f : 84f;
                line.text = Pick(Lines, ref lastLine);
                bool best = director.Score > 0 && director.Score >= director.BestScore;
                rank.text = "RANK: " + ScoreRanks.Name(ScoreRanks.IndexOf(director.Score)) + (best ? "  /  NEW BEST!" : "  /  BEST " + director.BestScore.ToString("N0"));
                counted = false;
                screen.style.display = DisplayStyle.Flex;
            }
            age += dt;
            // The score counts up, and lands with a bump.
            float count = Mathf.Clamp01((age - 0.3f) / 1.3f), bump = Mathf.Clamp01(1f - (age - 1.6f) * 3f);
            score.text = Mathf.RoundToInt(director.Score * (1f - Mathf.Pow(1f - count, 3f))).ToString("N0");
            score.style.scale = new Scale(Vector2.one * (count < 1f ? 1f : 1f + bump * bump * 0.35f));
            if (count >= 1f && !counted) { counted = true; Beamer.Effects.CarAudio.Chime(); }
            float t = Mathf.Clamp01(age / 0.4f), back = t - 1f;
            screen.style.opacity = t;
            card.style.scale = new Scale(Vector2.one * Mathf.Lerp(0.6f, 1f, 1f + back * back * (2.7f * back + 1.7f)));
            title.style.rotate = new Rotate(new Angle(-2f + Mathf.Sin(age * 2.2f) * 1.5f));
            // The gamepad and keyboard work too.
            if (age > 0.5f && (Beamer.Input.DriveInput.ActionPressed || Beamer.Input.DriveInput.RecoverPressed)) Retry();
        }

        private static string Pick(string[] from, ref int last)
        {
            int next = UnityEngine.Random.Range(0, from.Length);
            if (next == last) next = (next + 1) % from.Length;
            last = next;
            return from[next];
        }
    }
}
