using System;

using Newtonsoft.Json.Linq;

namespace eu.foodmission.platform
{
    /// <summary>Types of the backend in-app notifications (the event type they come from).</summary>
    public static class InAppNotificationTypes
    {
        public const string MissionCompleted = "MISSION_COMPLETED";
        public const string MissionFailed = "MISSION_FAILED";
        public const string ChallengeCompleted = "CHALLENGE_COMPLETED";
        public const string ChallengeFailed = "CHALLENGE_FAILED";
        public const string QuestCompleted = "QUEST_COMPLETED";
        public const string BadgeEarned = "BADGE_EARNED";
        public const string DimensionLevelUp = "DIMENSION_LEVEL_UP";
    }

    /// <summary>One backend in-app notification; <see cref="data"/> only has ids and codes.</summary>
    [Serializable]
    public class InAppNotification
    {
        public string id;
        public string type;
        public JObject data;
        public DateTime createdAt;
        public DateTime? readAt;

        /// <summary>A value of <see cref="data"/>, or null when missing.</summary>
        public string Get(string key)
        {
            string value = data?[key]?.ToString();
            return string.IsNullOrEmpty(value) ? null : value;
        }
    }

    [Serializable]
    public class InAppNotificationList
    {
        public InAppNotification[] data;
        public int total;
        public int page;
        public int limit;
        public int totalPages;
    }

    [Serializable]
    public class InAppNotificationSummary
    {
        public int unreadCount;
        public DateTime? latestCreatedAt;
    }
}
