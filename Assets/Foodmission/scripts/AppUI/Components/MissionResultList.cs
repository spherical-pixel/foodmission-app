using System.Collections.Generic;

using Unity.AppUI.UI;

using UnityEngine.Localization.Settings;
using UnityEngine.UIElements;

namespace eu.foodmission.platform.Components
{
    /// <summary>One card per active mission after a check-in: title, progress bar, concrete progress and day of its week.</summary>
    public sealed class MissionResultList : VisualElement
    {
        public MissionResultList(IReadOnlyList<CheckInMissionResult> missions)
        {
            foreach (CheckInMissionResult mission in missions)
            {
                Add(Card(mission));
            }
        }

        private static VisualElement Card(CheckInMissionResult mission)
        {
            var card = new VisualElement();
            card.AddToClassList("fm-mission-result__card");
            card.EnableInClassList("fm-mission-result__card--failed", mission.State == CheckInMissionState.Failed);
            card.Add(Label(mission.Title, "fm-mission-result__title"));
            AddProgress(card, mission, Localize(mission.Line.Key, mission.Line.Args));
            return card;
        }

        /// <summary>Progress bar, concrete progress and day of its week; without <paramref name="progressText"/>, only the day.</summary>
        internal static void AddProgress(VisualElement parent, CheckInMissionResult mission, string progressText)
        {
            var row = new VisualElement();
            row.AddToClassList("fm-mission-result__row");
            if (progressText != null)
            {
                parent.Add(Bar(mission.Fraction));
                row.Add(Label(progressText, "fm-mission-result__progress"));
            }
            if (mission.ScheduleDay.HasValue)
            {
                bool isLastDay = mission.ScheduleDay == MissionDeadlines.WindowDays;
                Text day = Label(isLastDay ? Localize("MISSION_SCHEDULE_LAST_DAY") : Localize("MISSION_SCHEDULE_DAY", mission.ScheduleDay.Value, MissionDeadlines.WindowDays),
                    "fm-mission-result__day");
                day.EnableInClassList("fm-mission-result__day--last", isLastDay);
                row.Add(day);
            }
            parent.Add(row);
        }

        private static VisualElement Bar(float fraction)
        {
            var bar = new LinearProgress { variant = Progress.Variant.Determinate, value = fraction };
            bar.AddToClassList("appui-progress--rounded-corners");
            bar.AddToClassList("fm-mission-result__bar");
            return bar;
        }

        internal static Text Label(string text, string className)
        {
            var label = new Text { text = text };
            label.AddToClassList(className);
            return label;
        }

        internal static string Localize(string key, params object[] args) => LocalizationSettings.StringDatabase.GetLocalizedString("UI", key, args);
    }
}
