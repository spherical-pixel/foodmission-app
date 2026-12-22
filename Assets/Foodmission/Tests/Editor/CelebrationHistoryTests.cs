using System;

using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

namespace eu.foodmission.platform.Tests
{
    [TestFixture]
    public class CelebrationHistoryTests
    {
        private const string User = "history-user";
        private static readonly DateTime Now = new DateTime(2026, 12, 21, 12, 0, 0, DateTimeKind.Utc);

        [SetUp]
        [TearDown]
        public void ClearKeys()
        {
            PlayerPrefs.DeleteKey(CelebrationHistory.QuestsKey(User));
            PlayerPrefs.DeleteKey(CelebrationHistory.LegacyCursorKey(User));
            PlayerPrefs.DeleteKey(CelebrationHistory.LegacyEventsKey(User));
            PlayerPrefs.DeleteKey(CelebrationHistory.LegacyBadgesKey(User));
        }

        private static InAppNotification Notification(string type, object data, double hoursAgo) =>
            new InAppNotification { id = "n", type = type, data = JObject.FromObject(data), createdAt = Now.AddHours(-hoursAgo) };

        private static bool WasTold(InAppNotification notification, params UserEvent[] events) =>
            CelebrationHistory.WasTold(User, notification, events, Now);

        [Test]
        public void NoEarlierRecords_OnlyRecentIsPending()
        {
            Assert.IsTrue(WasTold(Notification("MISSION_COMPLETED", new { missionCode = "M.1" }, 1)));
            Assert.IsFalse(WasTold(Notification("MISSION_COMPLETED", new { missionCode = "M.1" }, 0.1)));
            Assert.IsTrue(WasTold(Notification("BADGE_EARNED", new { badgeCode = "CHEF" }, 1)));
            Assert.IsFalse(WasTold(Notification("BADGE_EARNED", new { badgeCode = "CHEF" }, 0.1)));
        }

        [Test]
        public void EarlierRecords_OnlyCelebratedEventsWereTold()
        {
            PlayerPrefs.SetString(CelebrationHistory.LegacyCursorKey(User), "2026-12-01T00:00:00.000Z");
            PlayerPrefs.SetString(CelebrationHistory.LegacyEventsKey(User), "ev-1,ev-2");
            var mission = new UserEvent { id = "ev-1", eventType = "MISSION_COMPLETED", metadata = JObject.FromObject(new { missionCode = "M.1" }) };
            var level = new UserEvent { id = "ev-2", eventType = "DIMENSION_LEVEL_UP", metadata = JObject.FromObject(new { dimensionCode = "D", to = "INTERMEDIATE" }) };
            var notCelebrated = new UserEvent { id = "ev-3", eventType = "MISSION_COMPLETED", metadata = JObject.FromObject(new { missionCode = "M.2" }) };

            Assert.IsTrue(WasTold(Notification("MISSION_COMPLETED", new { missionCode = "M.1" }, 48), mission, level, notCelebrated));
            Assert.IsFalse(WasTold(Notification("MISSION_COMPLETED", new { missionCode = "M.2" }, 48), mission, level, notCelebrated));
            Assert.IsTrue(WasTold(Notification("DIMENSION_LEVEL_UP", new { dimensionCode = "D", to = "INTERMEDIATE" }, 48), mission, level));
            Assert.IsFalse(WasTold(Notification("DIMENSION_LEVEL_UP", new { dimensionCode = "D", to = "ADVANCED" }, 48), mission, level));
        }

        [Test]
        public void BeforeTheFirstRunOfTheEarlierVersion_IsHistory()
        {
            PlayerPrefs.SetString(CelebrationHistory.LegacyCursorKey(User), "2026-12-20T00:00:00.000Z");

            Assert.IsTrue(WasTold(Notification("QUEST_COMPLETED", new { questCode = "Q.1" }, 48)));
            Assert.IsFalse(WasTold(Notification("QUEST_COMPLETED", new { questCode = "Q.1" }, 5)));
        }

        [Test]
        public void EarlierBadges_AreComparedByCode()
        {
            PlayerPrefs.SetString(CelebrationHistory.LegacyBadgesKey(User), "CHEF");

            Assert.IsTrue(WasTold(Notification("BADGE_EARNED", new { badgeCode = "CHEF" }, 0.1)));
            Assert.IsFalse(WasTold(Notification("BADGE_EARNED", new { badgeCode = "STYLISH" }, 48)));
        }

        [Test]
        public void MarkQuest_IsFoundByIdOrCode()
        {
            CelebrationHistory.MarkQuest(User, "q1", "QUEST.1");

            Assert.IsTrue(CelebrationHistory.IsQuestCelebrated(User, "q1", null));
            Assert.IsTrue(CelebrationHistory.IsQuestCelebrated(User, null, "quest.1"));
            Assert.IsFalse(CelebrationHistory.IsQuestCelebrated(User, "q2", null));
        }
    }
}
