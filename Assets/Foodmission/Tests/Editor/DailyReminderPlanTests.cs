using System;
using System.Collections.Generic;
using System.Linq;

using NUnit.Framework;

namespace eu.foodmission.platform.Tests
{
    public class DailyReminderPlanTests
    {
        private static readonly TimeSpan Ten = TimeSpan.FromHours(10);
        private static readonly DateTime Morning = new DateTime(2026, 11, 12, 8, 0, 0);

        [Test]
        public void Build_BeforePreferredTime_SchedulesTodayAndTheNextSixDays()
        {
            var reminders = DailyReminderPlan.Build(Morning, Ten, null, null, false);

            Assert.AreEqual(7, reminders.Count);
            Assert.AreEqual(new DateTime(2026, 11, 12, 10, 0, 0), reminders.First().At);
            Assert.AreEqual(new DateTime(2026, 11, 18, 10, 0, 0), reminders.Last().At);
            Assert.IsTrue(reminders.All(r => r.Kind == DailyReminderKind.Meal));
        }

        [Test]
        public void Build_AfterPreferredTime_SkipsToday()
        {
            var reminders = DailyReminderPlan.Build(Morning.Date.AddHours(10), Ten, null, null, false);

            Assert.AreEqual(6, reminders.Count);
            Assert.AreEqual(new DateTime(2026, 11, 13, 10, 0, 0), reminders.First().At);
        }

        [Test]
        public void Build_ToldToday_SkipsTodayOnly()
        {
            var reminders = DailyReminderPlan.Build(Morning, Ten, null, null, true);

            Assert.AreEqual(6, reminders.Count);
            Assert.AreEqual(new DateTime(2026, 11, 13, 10, 0, 0), reminders.First().At);
        }

        [Test]
        public void Build_MissionLastDayReminder_SkipsThatDay()
        {
            var missionDays = new HashSet<DateTime> { new DateTime(2026, 11, 14) };

            var reminders = DailyReminderPlan.Build(Morning, Ten, null, missionDays, false);

            Assert.AreEqual(6, reminders.Count);
            Assert.IsFalse(reminders.Any(r => r.At.Date == new DateTime(2026, 11, 14)));
        }

        [Test]
        public void Build_CheckInWhileAMissionRuns_MealsAfterItsDeadline()
        {
            // Ends on the 14th at 09:00: at 10:00 that day it no longer runs
            var running = new[] { new MissionDeadlines.ActiveMission("M.A1.1", "Green zone", new DateTime(2026, 11, 7, 9, 0, 0)) };

            var reminders = DailyReminderPlan.Build(Morning, Ten, running, null, false);

            CollectionAssert.AreEqual(
                new[] { DailyReminderKind.CheckIn, DailyReminderKind.CheckIn, DailyReminderKind.Meal, DailyReminderKind.Meal },
                reminders.Take(4).Select(r => r.Kind).ToArray());
        }

        [Test]
        public void IdFor_UsesTheKindAndTheLocalDay()
        {
            var at = new DateTime(2026, 11, 12, 10, 0, 0);

            Assert.AreEqual("daily_meal_reminder_2026-11-12", DailyReminderPlan.IdFor(DailyReminderKind.Meal, at));
            Assert.AreEqual("daily_checkin_reminder_2026-11-12", DailyReminderPlan.IdFor(DailyReminderKind.CheckIn, at));
        }

        [Test]
        public void InactivityDays_StartAfterTheDailyReminders()
        {
            CollectionAssert.AreEqual(new[] { 7, 15, 30 }, DailyReminderPlan.InactivityDays);

            DateTime lastDaily = DailyReminderPlan.Build(Morning, Ten, null, null, false).Last().At;
            Assert.AreEqual(lastDaily.AddDays(1), DailyReminderPlan.InactivityAt(Morning, Ten, 7));
        }

        [Test]
        public void InactivityAt_CountsFromToday()
        {
            Assert.AreEqual(new DateTime(2026, 11, 27, 10, 0, 0), DailyReminderPlan.InactivityAt(Morning, Ten, 15));
        }
    }
}
