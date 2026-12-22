using System;
using System.Collections.Generic;

using Unity.AppUI.UI;

using UnityEngine.Localization.Settings;
using UnityEngine.UIElements;

namespace eu.foodmission.platform.Components
{
    /// <summary>Body of the Home quest card: today's check-in, active missions (or the ones to choose from) and the next item.</summary>
    public class FMQuestAgenda : VisualElement
    {
        /// <summary>A row the user can press, for the screen reader.</summary>
        public readonly struct PressableRow
        {
            public VisualElement Element { get; }
            public string Label { get; }
            public Action Press { get; }

            public PressableRow(VisualElement element, string label, Action press)
            {
                Element = element;
                Label = label;
                Press = press;
            }
        }

        private readonly List<PressableRow> _rows = new List<PressableRow>();

        public IReadOnlyList<PressableRow> Rows => _rows;

        public event Action CheckInClicked;
        /// <summary>Content type and code of the pressed mission or item.</summary>
        public event Action<string, string> ItemClicked;

        public FMQuestAgenda()
        {
            // Presses between rows reach the card's own button below
            pickingMode = PickingMode.Ignore;
            AddToClassList("fm-quest-agenda");
        }

        public void Setup(HomeQuestAgenda agenda, HomeCheckInState checkIn)
        {
            Clear();
            _rows.Clear();
            if (agenda == null)
            {
                return;
            }

            if (agenda.Running.Count > 0)
            {
                AddToday(checkIn, agenda.AnyEndsToday);
            }
            // Also without missions: many quests have none
            if (agenda.Next.Count > 0)
            {
                AddNext(agenda.Next);
            }
            if (agenda.Running.Count > 0)
            {
                AddRunning(agenda);
            }
            else if (agenda.ToStart.Count > 0)
            {
                AddMissionsToChoose(agenda.ToStart);
            }
        }

        private void AddToday(HomeCheckInState checkIn, bool missionEndsToday)
        {
            if (checkIn == HomeCheckInState.Unknown)
            {
                return;
            }

            bool done = checkIn == HomeCheckInState.Done;
            string key = !done ? "HOME_QUEST_CHECKIN_BUTTON" : missionEndsToday ? "HOME_QUEST_TODAY_DONE_MISSION_ENDS" : "HOME_QUEST_TODAY_DONE";
            VisualElement row = Row(Section("TODAY"), Localize(key),
                done ? "check" : "chat-circle-dots", () => CheckInClicked?.Invoke());
            // The one thing to do every day: the only row with a solid color
            row.EnableInClassList("fm-quest-agenda__row--main", !done);
        }

        private void AddRunning(HomeQuestAgenda agenda)
        {
            VisualElement section = Section("HOME_QUEST_ACTIVE_MISSIONS");
            foreach (HomeQuestMission mission in agenda.Running)
            {
                string day = mission.ScheduleDay.HasValue ? DayText(mission.ScheduleDay.Value) : null;
                string a11y = day == null ? mission.Title : $"{mission.Title}, {day}";
                VisualElement row = Row(section, mission.Title, "target", () => ItemClicked?.Invoke(QuestContentType.Mission, mission.Code), a11y);
                VisualElement texts = row.Q(className: "fm-quest-agenda__texts");
                if (mission.Fraction.HasValue)
                {
                    var bar = new LinearProgress { variant = Progress.Variant.Determinate, value = mission.Fraction.Value };
                    bar.AddToClassList("appui-progress--rounded-corners");
                    bar.AddToClassList("fm-quest-agenda__bar");
                    texts.Add(bar);
                }
                if (day != null)
                {
                    Text dayText = Label(day, "fm-quest-agenda__meta", TextSize.S);
                    dayText.EnableInClassList("fm-quest-agenda__meta--last", mission.ScheduleDay == MissionDeadlines.WindowDays);
                    texts.Add(dayText);
                }
            }
        }

        private void AddMissionsToChoose(IReadOnlyList<HomeQuestMission> missions)
        {
            var box = new FMDashedBox { pickingMode = PickingMode.Ignore };
            box.AddToClassList("fm-quest-agenda__section");
            box.AddToClassList("fm-quest-agenda__empty");
            box.Add(Label(Localize("HOME_QUEST_NO_MISSION"), "fm-quest-agenda__empty-title", TextSize.M));
            box.Add(Label(Localize("HOME_QUEST_CHOOSE_MISSION"), "fm-quest-agenda__meta", TextSize.S));
            Add(box);

            foreach (HomeQuestMission mission in missions)
            {
                string retry = mission.Failed ? Localize("HOME_QUEST_TRY_AGAIN") : null;
                VisualElement row = Row(box, mission.Title, null, () => ItemClicked?.Invoke(QuestContentType.Mission, mission.Code),
                    retry == null ? mission.Title : $"{mission.Title}, {retry}");
                var circle = new VisualElement { pickingMode = PickingMode.Ignore };
                circle.AddToClassList("fm-quest-agenda__circle");
                row.Insert(0, circle);
                if (retry != null)
                {
                    row.Q(className: "fm-quest-agenda__texts").Add(Label(retry, "fm-quest-agenda__meta", TextSize.S));
                }
            }
        }

        /// <summary>One button per type with something pending; the item's title is only told by the screen reader.</summary>
        private void AddNext(IReadOnlyList<CurrentQuestItem> items)
        {
            var buttons = new VisualElement { pickingMode = PickingMode.Ignore };
            buttons.AddToClassList("fm-quest-agenda__types");
            Section("HOME_QUEST_NEXT").Add(buttons);
            foreach (CurrentQuestItem item in items)
            {
                string type = Localize(TypeKeyOf(item.contentType));
                Action press = () => ItemClicked?.Invoke(item.contentType, item.contentCode);
                var button = new VisualElement();
                button.AddToClassList("fm-quest-agenda__type");
                button.Add(Badge(IconOf(item.contentType)));
                button.Add(Label(type, "fm-quest-agenda__type-name", TextSize.XS));
                button.AddManipulator(new UnityEngine.UIElements.Clickable(press));
                buttons.Add(button);
                _rows.Add(new PressableRow(button, string.IsNullOrEmpty(item.title) ? type : $"{type}, {item.title}", press));
            }
        }

        private VisualElement Section(string titleKey)
        {
            var section = new VisualElement { pickingMode = PickingMode.Ignore };
            section.AddToClassList("fm-quest-agenda__section");
            section.Add(Label(Localize(titleKey), "fm-quest-agenda__heading", TextSize.S));
            Add(section);
            return section;
        }

        private VisualElement Row(VisualElement parent, string title, string badgeIcon, Action press, string a11yLabel = null)
        {
            var row = new VisualElement();
            row.AddToClassList("fm-quest-agenda__row");
            if (badgeIcon != null)
            {
                row.Add(Badge(badgeIcon));
            }
            var texts = new VisualElement { pickingMode = PickingMode.Ignore };
            texts.AddToClassList("fm-quest-agenda__texts");
            texts.Add(Label(title, "fm-quest-agenda__title", TextSize.M));
            row.Add(texts);
            row.Add(RowIcon("caret-right"));
            row.AddManipulator(new UnityEngine.UIElements.Clickable(press));
            parent.Add(row);
            _rows.Add(new PressableRow(row, a11yLabel ?? title, press));
            return row;
        }

        private static VisualElement Badge(string iconName)
        {
            var badge = new VisualElement { pickingMode = PickingMode.Ignore };
            badge.AddToClassList("fm-quest-agenda__badge");
            badge.Add(RowIcon(iconName));
            return badge;
        }

        /// <summary>The usual name of the food facts ("Did you know...?") doesn't fit in a button.</summary>
        private static string TypeKeyOf(string contentType) => string.Equals(contentType, QuestContentType.FoodFact, StringComparison.OrdinalIgnoreCase)
            ? "HOME_QUEST_NEXT_FACT"
            : "ACTIVITY_" + contentType.ToUpperInvariant();

        internal static string IconOf(string contentType) => contentType.ToUpperInvariant() switch
        {
            QuestContentType.Quiz => "question",
            QuestContentType.FoodFact => "lightbulb",
            QuestContentType.Mission => "target",
            _ => "trophy",
        };

        internal static Icon RowIcon(string iconName)
        {
            var icon = new Icon { iconName = iconName, pickingMode = PickingMode.Ignore };
            icon.AddToClassList("fm-quest-agenda__icon");
            return icon;
        }

        internal static Text Label(string text, string className, TextSize size)
        {
            var label = new Text { text = text, size = size, pickingMode = PickingMode.Ignore };
            label.AddToClassList("fm-quest-agenda__text");
            label.AddToClassList(className);
            return label;
        }

        internal static string DayText(int day) => day == MissionDeadlines.WindowDays
            ? Localize("MISSION_SCHEDULE_LAST_DAY")
            : Localize("MISSION_SCHEDULE_DAY", day, MissionDeadlines.WindowDays);

        private static string Localize(string key, params object[] args) => LocalizationSettings.StringDatabase.GetLocalizedString("UI", key, args);
    }
}
