using System;
using System.Collections.Generic;
using Beamer.Core;
using UnityEngine.UIElements;

namespace Beamer.UI
{
    /// <summary>Builds the settings pages from GameSettings: one row per setting, with buttons to step through its choices.</summary>
    public sealed class SettingsMenu
    {
        private readonly VisualElement panel, rows;
        private readonly List<Button> tabs = new List<Button>();
        private readonly Setting[][] pages = { GameSettings.GraphicsPage, GameSettings.PerformancePage, GameSettings.GamePage, GameSettings.WorldPage, GameSettings.SoundPage };
        private readonly List<Action> refreshers = new List<Action>();

        public bool Open { get; private set; }

        public SettingsMenu(VisualElement root, Action closed)
        {
            panel = root.Q("settings");
            rows = root.Q("settings-rows");
            VisualElement bar = root.Q("settings-tabs");
            string[] names = { "Graphics", "Performance", "Game", "World", "Sound" };
            for (int i = 0; i < names.Length; i++)
            {
                int page = i;
                Button tab = new Button(() => ShowPage(page)) { text = names[i], name = "settings-tab-" + i };
                tab.AddToClassList("settings-tab");
                bar.Add(tab);
                tabs.Add(tab);
            }
            root.Q<Button>("settings-back").clicked += closed;
            root.Q<Button>("settings-reset").clicked += () => { GameSettings.ResetAll(); Refresh(); };
            // Two steps, because nothing brings a deleted game back.
            sure = root.Q("settings-sure");
            footer = root.Q("settings-footer");
            root.Q<Button>("settings-factory").clicked += () => Ask(true);
            root.Q<Button>("settings-keep").clicked += () => Ask(false);
            root.Q<Button>("settings-erase").clicked += FactoryReset.Begin;
            root.Q<Button>("settings-github").clicked += GameUpdate.OpenPage;
            Show(false);
        }

        private readonly VisualElement sure, footer;

        private void Ask(bool visible)
        {
            sure.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            rows.style.display = footer.style.display = visible ? DisplayStyle.None : DisplayStyle.Flex;
        }

        public void Show(bool visible)
        {
            Open = visible;
            panel.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            Ask(false);
            if (visible) ShowPage(0);
        }

        private void ShowPage(int page)
        {
            Ask(false);
            for (int i = 0; i < tabs.Count; i++) tabs[i].EnableInClassList("settings-tab--active", i == page);
            rows.Clear();
            refreshers.Clear();
            foreach (Setting setting in pages[page]) rows.Add(CreateRow(setting));
            Refresh();
        }

        private void Refresh()
        {
            foreach (Action refresh in refreshers) refresh();
        }

        private VisualElement CreateRow(Setting setting)
        {
            VisualElement row = new VisualElement();
            row.AddToClassList("settings-row");
            Label label = new Label(setting.Label);
            label.AddToClassList("settings-label");
            Button less = new Button(() => Step(setting, -1)) { text = "-", name = setting.Key + ".less" };
            Button more = new Button(() => Step(setting, 1)) { text = "+", name = setting.Key + ".more" };
            less.AddToClassList("settings-step");
            more.AddToClassList("settings-step");
            VisualElement middle = new VisualElement();
            middle.AddToClassList("settings-value-box");
            Label value = new Label();
            value.AddToClassList("settings-value");
            VisualElement track = new VisualElement(), fill = new VisualElement();
            track.AddToClassList("settings-track");
            fill.AddToClassList("settings-fill");
            track.Add(fill);
            middle.Add(value);
            middle.Add(track);
            row.Add(label);
            row.Add(less);
            row.Add(middle);
            row.Add(more);
            refreshers.Add(() =>
            {
                int last = setting.Choices.Length - 1, top = setting == GameSettings.Preset ? last - 1 : last;
                value.text = setting.Text;
                fill.style.width = Length.Percent(setting.Value > top ? 0f : top > 0 ? setting.Value * 100f / top : 100f);
                less.SetEnabled(setting.Value > 0);
                // "Custom" is a result of changing other rows, not something to pick.
                more.SetEnabled(setting.Value < top);
            });
            return row;
        }

        private void Step(Setting setting, int by)
        {
            int value = setting.Value + by;
            if (setting == GameSettings.Preset && setting.Value == setting.Choices.Length - 1) value = 2;
            GameSettings.Set(setting, value);
            Refresh();
        }
    }
}
