using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

using UnityEngine;

namespace eu.foodmission.platform
{
    /// <summary>
    /// What this device remembers about celebrations. The backend notifications hold the read state; this only keeps the
    /// celebrated quests (a completed quest can also be celebrated without its notification, by the Home safety net) and the
    /// records of the versions before the notifications, read once per account (AppState.inAppNotificationsMigrated).
    /// </summary>
    public static class CelebrationHistory
    {
        /// <summary>Without earlier records (reinstall, new device), only what happened this recently is celebrated.</summary>
        public static readonly TimeSpan RecentWindow = TimeSpan.FromMinutes(10);

        private const int MaxQuests = 50;

        // PlayerPrefs, without the FM_ prefix
        public static string QuestsKey(string userId) => $"celebrated_quest_ids_{userId}";

        // Written only by the versions before the notifications
        public static string LegacyCursorKey(string userId) => $"last_seen_gamif_ts_{userId}";
        public static string LegacyEventsKey(string userId) => $"celebrated_gamif_ids_{userId}";
        public static string LegacyBadgesKey(string userId) => $"celebrated_badges_{userId}";

        public static bool IsQuestCelebrated(string userId, string questId, string questCode)
        {
            HashSet<string> quests = Load(QuestsKey(userId));
            return (!string.IsNullOrEmpty(questId) && quests.Contains(questId)) ||
                   (!string.IsNullOrEmpty(questCode) && quests.Contains(questCode));
        }

        public static void MarkQuest(string userId, string questId, string questCode)
        {
            if (string.IsNullOrEmpty(userId))
            {
                return;
            }

            HashSet<string> quests = Load(QuestsKey(userId));
            foreach (string key in new[] { questId, questCode })
            {
                if (!string.IsNullOrEmpty(key))
                {
                    quests.Add(key);
                }
            }
            PlayerPrefs.SetString(QuestsKey(userId), string.Join(",", quests.TakeLast(MaxQuests)));
            PlayerPrefs.Save();
        }

        /// <summary>
        /// Unread celebrations the user was already told about by an earlier version, or too old when nothing was recorded.
        /// <paramref name="recentEvents"/> gives the code of each celebrated event: the notifications don't carry the event id.
        /// </summary>
        public static bool WasTold(string userId, InAppNotification notification, IReadOnlyCollection<UserEvent> recentEvents, DateTime nowUtc)
        {
            bool isOld = nowUtc - notification.createdAt.ToUniversalTime() > RecentWindow;
            if (notification.type == InAppNotificationTypes.BadgeEarned)
            {
                string badgesKey = LegacyBadgesKey(userId);
                return PlayerPrefs.HasKey(badgesKey) ? Load(badgesKey).Contains(notification.Get("badgeCode") ?? "") : isOld;
            }

            string cursor = PlayerPrefs.GetString(LegacyCursorKey(userId), "");
            if (string.IsNullOrEmpty(cursor))
            {
                return isOld;
            }
            // The cursor is when that version ran first: everything before was history for it
            if (DateTime.TryParse(cursor, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTime firstRun) &&
                notification.createdAt.ToUniversalTime() <= firstRun)
            {
                return true;
            }

            HashSet<string> celebrated = Load(LegacyEventsKey(userId));
            return (recentEvents ?? Array.Empty<UserEvent>()).Any(e =>
                e != null && !string.IsNullOrEmpty(e.id) && celebrated.Contains(e.id) && IsSameOutcome(e, notification));
        }

        private static bool IsSameOutcome(UserEvent evt, InAppNotification notification)
        {
            if (evt.eventType != notification.type)
            {
                return false;
            }

            string[] keys = notification.type switch
            {
                InAppNotificationTypes.MissionCompleted => new[] { "missionCode" },
                InAppNotificationTypes.QuestCompleted => new[] { "questCode" },
                InAppNotificationTypes.DimensionLevelUp => new[] { "dimensionCode", "to" },
                _ => null
            };
            return keys != null && keys.All(key =>
                notification.Get(key) != null &&
                string.Equals(evt.metadata?[key]?.ToString(), notification.Get(key), StringComparison.OrdinalIgnoreCase));
        }

        private static HashSet<string> Load(string key) =>
            new HashSet<string>(
                PlayerPrefs.GetString(key, "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries),
                StringComparer.OrdinalIgnoreCase);
    }
}
