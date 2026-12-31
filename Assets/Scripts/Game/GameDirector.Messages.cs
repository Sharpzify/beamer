using System;
using System.Collections.Generic;
using Beamer.Effects;
using UnityEngine;

namespace Beamer.Game
{
    /// <summary>
    /// The messages in the middle of the screen take turns. Urgent ones come first, important ones wait in line
    /// and small ones are dropped when their moment has passed.
    /// </summary>
    public sealed partial class GameDirector
    {
        private enum Say { Small, Normal, Now }

        private sealed class Message
        {
            public string Title, Detail, Key;
            public float Seconds, Least, Patience;
            public int Stars;
            public Say Say;
            public Find Find;
            public Action Shown;
        }

        private readonly List<Message> waiting = new List<Message>();
        private Message message;
        private float messageAge;

        /// <summary>A message is up or about to come.</summary>
        private bool Talking => BannerTime > 0.3f || waiting.Count > 0;

        /// <summary>Nothing may slip in between the numbers of a countdown or while somebody explains a job.</summary>
        private bool MessagesHeld => countdown > 0f || mission != null && missionTalk > 0f;

        /// <summary>The clock passed midnight and the land looks different.</summary>
        public void SeasonBegins(World.Season season)
        {
            string text = season == World.Season.Spring ? "The trees are in bloom." : season == World.Season.Summer ? "Long days and dry roads." : season == World.Season.Autumn ? "The leaves turn. Expect rain." : "Snow on the grass. Roads can be slippery.";
            ShowBanner(season.ToString().ToUpperInvariant(), text, 4f, Say.Small);
        }

        private void ShowBanner(string title, string detail, float seconds, Say say = Say.Normal, string key = null, int stars = 0, Find find = null, Action shown = null)
        {
            Message next = new Message
            {
                Title = title, Detail = detail, Seconds = seconds, Say = say, Key = key, Stars = stars, Find = find, Shown = shown,
                Least = Mathf.Min(seconds, find != null ? 2.8f : say == Say.Small ? 1.3f : 2f), Patience = say == Say.Small ? 3.5f : 1000f
            };
            if (say == Say.Now)
            {
                // Something important that was hardly up yet gets another turn afterwards.
                if (message != null && message.Say == Say.Normal && BannerTime > 0.35f && messageAge < message.Least * 0.7f) { message.Shown = null; waiting.Insert(0, message); }
                Present(next);
                return;
            }
            // Two levels at once are one message.
            if (key != null) waiting.RemoveAll(m => m.Key == key);
            if (BannerTime <= 0f && waiting.Count == 0 && !MessagesHeld) Present(next);
            else if (key == "result") waiting.Insert(0, next); // how the race went comes before everything it earned
            else waiting.Add(next);
        }

        private void Present(Message next)
        {
            message = next;
            messageAge = 0f;
            Banner = next.Title;
            BannerDetail = next.Detail;
            BannerTime = next.Seconds;
            BannerStars = next.Stars;
            BannerFind = next.Find;
            if (next.Find != null && Current != Activity.None)
            {
                // The big band would block the view during an event.
                BannerFind = null;
                BannerTime = 2.5f;
                BannerDetail = next.Find.Heading + "   +" + next.Find.Points + " XP";
            }
            next.Shown?.Invoke();
        }

        private void UpdateMessages(float dt)
        {
            BannerTime = Mathf.Max(0f, BannerTime - dt);
            messageAge += dt;
            for (int i = waiting.Count - 1; i >= 0; i--)
                if ((waiting[i].Patience -= dt) <= 0f) waiting.RemoveAt(i);
            if (waiting.Count == 0 || MessagesHeld) return;
            // With others in line, a message leaves as soon as it could be read.
            if (BannerTime > 0.35f && message != null && messageAge > message.Least) BannerTime = 0.35f;
            if (BannerTime > 0f) return;
            Message next = waiting[0];
            waiting.RemoveAt(0);
            if (next.Key == "rank" || next.Key == "level")
            {
                // A new title and a new level share one message.
                int other = waiting.FindIndex(m => m.Key == (next.Key == "rank" ? "level" : "rank"));
                if (other >= 0)
                {
                    next.Detail = next.Key == "rank" ? "And level " + (Level + 1) + ": " + waiting[other].Detail : next.Detail + "   New title: " + ScoreRanks.Name(rank);
                    waiting.RemoveAt(other);
                }
            }
            Present(next);
        }

        /// <summary>The car blew up: small talk is forgotten, real news waits for the next round.</summary>
        private void HushMessages()
        {
            BannerTime = 0f;
            message = null;
            waiting.RemoveAll(m => m.Say == Say.Small || m.Key == "rank" || m.Key == "worth" || m.Key == "police"); // the stolen car and the chase are over
        }
    }
}
