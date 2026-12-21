using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace eu.foodmission.platform
{
    public enum DailyReminderKind
    {
        /// <summary>Log your meals.</summary>
        Meal,
        /// <summary>Tell Foody about the running missions.</summary>
        CheckIn
    }

    /// <summary>
    /// Which daily reminders to schedule: at most one per day, by priority mission last day (scheduled by
    /// <see cref="MissionLastDayService"/>) → check-in → meals. Local notifications don't repeat (a repeating one couldn't
    /// skip a day), so the next <see cref="WindowDays"/> days are scheduled and the window is renewed whenever the app opens.
    /// </summary>
    public static class DailyReminderPlan
    {
        public const int WindowDays = 7;
        /// <summary>Days without opening the app after which the user is invited back. Nothing after the last one.
        /// The first one is the day after the daily reminders end.</summary>
        public static readonly IReadOnlyList<int> InactivityDays = new[] { WindowDays, 15, 30 };

        public const string MealIdPrefix = "daily_meal_reminder_";
        public const string CheckInIdPrefix = "daily_checkin_reminder_";
        public const string InactivityIdPrefix = "inactivity_reminder_";
        /// <summary>Id of the single reminder scheduled before 0.1.1; cancelled on every sync.</summary>
        public const string LegacyId = "daily_meal_reminder";
        private const string DayFormat = "yyyy-MM-dd";

        /// <summary>
        /// Reminders (local times) from today on: never in the past, not today when <paramref name="toldToday"/>, and not on
        /// a day with a mission last-day reminder (it fires at the same time).
        /// </summary>
        public static List<(DateTime At, DailyReminderKind Kind)> Build(DateTime nowLocal, TimeSpan preferredTime,
            IReadOnlyCollection<MissionDeadlines.ActiveMission> running, ICollection<DateTime> missionReminderDays, bool toldToday)
        {
            var reminders = new List<(DateTime, DailyReminderKind)>(WindowDays);
            for (int i = 0; i < WindowDays; i++)
            {
                DateTime day = nowLocal.Date.AddDays(i);
                DateTime at = day.Add(preferredTime);
                if (at <= nowLocal || (i == 0 && toldToday) || (missionReminderDays != null && missionReminderDays.Contains(day)))
                {
                    continue;
                }
                reminders.Add((at, KindAt(at, running)));
            }
            return reminders;
        }

        /// <summary>The check-in while a mission still runs at that time, the meals otherwise.</summary>
        public static DailyReminderKind KindAt(DateTime atLocal, IEnumerable<MissionDeadlines.ActiveMission> running)
        {
            bool anyRunning = running != null &&
                running.Any(m => m?.StartLocal != null && atLocal < MissionDeadlines.DeadlineLocal(m.StartLocal.Value));
            return anyRunning ? DailyReminderKind.CheckIn : DailyReminderKind.Meal;
        }

        public static DateTime InactivityAt(DateTime nowLocal, TimeSpan preferredTime, int days) => nowLocal.Date.AddDays(days).Add(preferredTime);

        public static string IdFor(DailyReminderKind kind, DateTime dayLocal) =>
            (kind == DailyReminderKind.CheckIn ? CheckInIdPrefix : MealIdPrefix) + dayLocal.ToString(DayFormat, CultureInfo.InvariantCulture);

        public static string InactivityIdFor(int days) => InactivityIdPrefix + days.ToString(CultureInfo.InvariantCulture);
    }
}
