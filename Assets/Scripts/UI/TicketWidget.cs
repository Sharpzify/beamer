using Beamer.Effects;
using Beamer.Game;
using UnityEngine;
using UnityEngine.UIElements;

namespace Beamer.UI
{
    /// <summary>
    /// A ticket from the police: a big slip of paper slapped onto the screen between red and blue lights, with what it was for,
    /// what it cost, and how many are left before they come after the player.
    /// </summary>
    public sealed class TicketWidget
    {
        private const float Seconds = 5.2f, BoxAt = 0.75f, AsideAt = 1.9f;
        private readonly GameDirector director;
        private readonly VisualElement slip, flash;
        private readonly Label why, fine, warning;
        private readonly Label[] boxes = new Label[3];
        private float age = Seconds;
        private int count, crossed;

        public TicketWidget(VisualElement root, GameDirector game)
        {
            director = game;
            flash = Box(root, "ticket-flash");
            slip = Box(root, "ticket");
            flash.AddToClassList("play-hud");
            slip.AddToClassList("play-hud");
            flash.SendToBack();
            VisualElement head = Box(slip, "ticket-head");
            Text(head, "TICKET", "ticket-title");
            Text(head, "BEAMER CITY POLICE", "ticket-police");
            why = Text(Row("REASON"), "", "ticket-value");
            fine = Text(Row("FINE"), "", "ticket-value");
            fine.AddToClassList("ticket-fine");
            VisualElement row = Box(Row("TICKETS IN A ROW"), "ticket-boxes");
            for (int i = 0; i < boxes.Length; i++) boxes[i] = Text(row, "", "ticket-box");
            warning = Text(slip, "", "ticket-warning");
            director.Ticketed += OnTicket;
        }

        public void Dispose() => director.Ticketed -= OnTicket;

        private static VisualElement Box(VisualElement parent, string style)
        {
            VisualElement box = new VisualElement { pickingMode = PickingMode.Ignore };
            box.AddToClassList(style);
            parent.Add(box);
            return box;
        }

        private static Label Text(VisualElement parent, string text, string style)
        {
            Label label = new Label(text) { pickingMode = PickingMode.Ignore };
            label.AddToClassList(style);
            parent.Add(label);
            return label;
        }

        private VisualElement Row(string key)
        {
            VisualElement row = Box(slip, "ticket-row");
            Text(row, key, "ticket-key");
            return row;
        }

        private void OnTicket(string reason, int price, int number)
        {
            age = 0f;
            count = Mathf.Clamp(number, 1, boxes.Length);
            crossed = count - 1;
            for (int i = 0; i < boxes.Length; i++) boxes[i].text = i < crossed ? "X" : "";
            why.text = reason.TrimEnd('.').ToUpperInvariant();
            fine.text = price > 0 ? "-" + price.ToString("N0") + " POINTS" : "WARNING";
            bool last = count == boxes.Length;
            warning.text = last ? "LAST ONE! With the next ticket they come after you." : "Slow down. " + (boxes.Length + 1 - count) + " more and they come after you.";
            warning.EnableInClassList("ticket-warning--last", last);
            CarAudio.Alarm(0.35f);
            CarAudio.Thunk(0.9f);
        }

        public void Update(float dt)
        {
            bool on = age < Seconds && !director.GameOver;
            DisplayStyle wanted = on ? DisplayStyle.Flex : DisplayStyle.None;
            if (slip.style.display != wanted) slip.style.display = flash.style.display = wanted;
            if (!on) { age = Seconds; return; }
            age += dt;
            // Slapped on from close up, a bit crooked, and pulled off at the end.
            float land = Mathf.Clamp01(age / 0.16f), leave = Mathf.Clamp01((age - Seconds + 0.45f) / 0.45f), stamp = Mathf.Clamp01(1f - (age - BoxAt) / 0.25f);
            if (age < BoxAt) stamp = 0f;
            // Everybody has seen it by then: it moves over to the left, so the road is free again.
            float aside = Mathf.SmoothStep(0f, 1f, (age - AsideAt) / 0.4f), room = slip.parent.layout.width * 0.5f - 175f;
            slip.style.scale = new Scale(Vector2.one * (Mathf.Lerp(Mathf.Lerp(1.9f, 1f, land * land), 0.74f, aside) + stamp * 0.04f));
            slip.style.rotate = new Rotate(new Angle(Mathf.Lerp(-14f, -2.5f, land) + leave * leave * 16f));
            slip.style.translate = new Translate(-aside * room, leave * leave * -520f);
            slip.style.opacity = Mathf.Min(land * 2f, 1f - leave * leave);
            if (crossed < count && age >= BoxAt)
            {
                boxes[crossed++].text = "X";
                CarAudio.Thunk(0.7f);
            }
            // Red and blue light on the screen for the first moment.
            float light = Mathf.Clamp01(1f - age / 1.6f);
            flash.style.backgroundColor = Mathf.Repeat(age * 4.5f, 1f) < 0.5f ? new Color(1f, 0.12f, 0.1f, 0.3f * light) : new Color(0.12f, 0.3f, 1f, 0.3f * light);
        }
    }
}
