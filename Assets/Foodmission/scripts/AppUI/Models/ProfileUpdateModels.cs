using System;
using Newtonsoft.Json;

namespace eu.foodmission.platform
{
    /// <summary>
    /// App settings synced with the server as free-form JSON.
    /// Used both for writing (via Newtonsoft in ProfileUpdateRequest)
    /// and reading (via JsonUtility in ProfileResponse).
    /// </summary>
    [Serializable]
    public class UserSettingsDto
    {
        public string theme;
        public string scale;
        public string font;
        public int? soundVolume;
        public int? musicVolume;
        public bool? pushNotificationsEnabled;
        public bool? backgroundPattern;
        public string notificationPreferredTime;
        public DevicePushRegistration devicePushRegistration;
        /// <summary>Progress wheel kinds hidden on Home. Null = not sent (server keeps its value).</summary>
        public string[] hiddenProgressWheels;
        /// <summary>Section tutorials already shown. Null = not sent (server keeps its value).</summary>
        public string[] seenTutorials;
        /// <summary>Check-in days already answered. Null = not sent (server keeps its value).</summary>
        public string[] checkInAnswers;
        /// <summary>The notifications from before the app used them were already cleaned up. Null = not sent.</summary>
        public bool? inAppNotificationsMigrated;
    }

    /// <summary>
    /// Request body for PATCH /api/v1/users/me — extended profile update.
    /// Only non-null fields are serialized (NullValueHandling.Ignore).
    /// </summary>
    public class ProfileUpdateRequest
    {
        [JsonProperty("language", NullValueHandling = NullValueHandling.Ignore)]
        public string language;

        [JsonProperty("gender", NullValueHandling = NullValueHandling.Ignore)]
        public string gender;

        [JsonProperty("activityLevel", NullValueHandling = NullValueHandling.Ignore)]
        public string activityLevel;

        [JsonProperty("educationLevel", NullValueHandling = NullValueHandling.Ignore)]
        public string educationLevel;

        [JsonProperty("annualIncome", NullValueHandling = NullValueHandling.Ignore)]
        public string annualIncome;

        [JsonProperty("segment", NullValueHandling = NullValueHandling.Ignore)]
        public string segment;

        [JsonProperty("currentQuestId", NullValueHandling = NullValueHandling.Ignore)]
        public string currentQuestId;

        /// <summary>Root `dimensionLevels` of PATCH /users/me: sets the listed levels (any level, up or down).</summary>
        [JsonProperty("dimensionLevels", NullValueHandling = NullValueHandling.Ignore)]
        public DimensionLevelEntry[] dimensionLevels;

        /// <summary>Sends <c>"currentQuestId": null</c> (nulls are otherwise omitted) to leave the user without an active quest.</summary>
        [JsonIgnore]
        public bool clearCurrentQuest;

        /// <summary>Sends <c>"annualIncome": null</c> to remove the stored income ("Prefer not to say").</summary>
        [JsonIgnore]
        public bool clearAnnualIncome;

        [JsonProperty("healthGoals", NullValueHandling = NullValueHandling.Ignore)]
        public object healthGoals;

        [JsonProperty("nutritionTargets", NullValueHandling = NullValueHandling.Ignore)]
        public object nutritionTargets;

        [JsonProperty("preferences", NullValueHandling = NullValueHandling.Ignore)]
        public ProfileUpdatePreferences preferences;

        [JsonProperty("settings", NullValueHandling = NullValueHandling.Ignore)]
        public UserSettingsDto settings;

        [JsonProperty("yearOfBirth", NullValueHandling = NullValueHandling.Ignore)]
        public int? yearOfBirth;

        [JsonProperty("country", NullValueHandling = NullValueHandling.Ignore)]
        public string country;

        [JsonProperty("region", NullValueHandling = NullValueHandling.Ignore)]
        public string region;

        [JsonProperty("zip", NullValueHandling = NullValueHandling.Ignore)]
        public string zip;

        public string ToJson()
        {
            string json = JsonConvert.SerializeObject(this, new JsonSerializerSettings
            {
                NullValueHandling = NullValueHandling.Ignore
            });
            if (!clearCurrentQuest && !clearAnnualIncome)
            {
                return json;
            }

            var obj = Newtonsoft.Json.Linq.JObject.Parse(json);
            if (clearCurrentQuest)
            {
                obj["currentQuestId"] = Newtonsoft.Json.Linq.JValue.CreateNull();
            }
            if (clearAnnualIncome)
            {
                obj["annualIncome"] = Newtonsoft.Json.Linq.JValue.CreateNull();
            }
            return obj.ToString(Formatting.None);
        }
    }

    /// <summary>
    /// Nested preferences object for dietary and shopping data.
    /// dietaryPreference is an array to support multi-select.
    /// </summary>
    public class ProfileUpdatePreferences
    {
        [JsonProperty("dietaryPreference", NullValueHandling = NullValueHandling.Ignore)]
        public string[] dietaryPreference;

        [JsonProperty("allergies", NullValueHandling = NullValueHandling.Ignore)]
        public string[] allergies;

        [JsonProperty("preferredCategories", NullValueHandling = NullValueHandling.Ignore)]
        public string[] preferredCategories;

        [JsonProperty("foodExclusions", NullValueHandling = NullValueHandling.Ignore)]
        public string[] foodExclusions;

        [JsonProperty("motivation", NullValueHandling = NullValueHandling.Ignore)]
        public string motivation;

        [JsonProperty("dailyTimeCommitmentMinutes", NullValueHandling = NullValueHandling.Ignore)]
        public int? dailyTimeCommitmentMinutes;

        [JsonProperty("showNutriScore", NullValueHandling = NullValueHandling.Ignore)]
        public bool? showNutriScore;

        [JsonProperty("avoidUpf", NullValueHandling = NullValueHandling.Ignore)]
        public bool? avoidUpf;

        [JsonProperty("shoppingResponsibility", NullValueHandling = NullValueHandling.Ignore)]
        public string shoppingResponsibility;

        [JsonProperty("onboardingSurvey", NullValueHandling = NullValueHandling.Ignore)]
        public OnboardingSurveyData onboardingSurvey;

        [JsonProperty("lastShoppingListId", NullValueHandling = NullValueHandling.Ignore)]
        public string lastShoppingListId;

        [JsonProperty("autoAddToPantry", NullValueHandling = NullValueHandling.Ignore)]
        public bool autoAddToPantry;

        [JsonProperty("avatarConfig", NullValueHandling = NullValueHandling.Ignore)]
        public AvatarConfig avatarConfig;

        [JsonProperty("hasAvatar", NullValueHandling = NullValueHandling.Ignore)]
        public bool? hasAvatar;

        [JsonProperty("onboardingProfileCompleted", NullValueHandling = NullValueHandling.Ignore)]
        public bool? onboardingProfileCompleted;

        [JsonProperty("onboardingProfileSkippedAt", NullValueHandling = NullValueHandling.Ignore)]
        public string onboardingProfileSkippedAt;

        [JsonProperty("pilotSurveyCycleState", NullValueHandling = NullValueHandling.Ignore)]
        public PilotSurveyCycleState pilotSurveyCycleState;

        [JsonProperty("pilotConsentAccepted", NullValueHandling = NullValueHandling.Ignore)]
        public bool? pilotConsentAccepted;

        [JsonProperty("goals", NullValueHandling = NullValueHandling.Ignore)]
        public string[] goals;
    }
}
