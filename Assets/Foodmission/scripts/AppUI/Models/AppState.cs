using System;

namespace eu.foodmission.platform
{
    /// <summary>
    /// Global app state that persists between sessions.
    /// Uses regular properties instead of init-only to support JsonUtility serialization.
    /// </summary>
    [Serializable]
    public class AppState
    {
        // ==================== Persisted fields ====================

        /// <summary>
        /// Código de idioma: "es", "en", "ca", etc.
        /// </summary>
        public string lang = "none";

        /// <summary>
        /// Visual theme: "light", "dark", "system"
        /// </summary>
        public string theme = "system";// "system";

        /// <summary>
        /// UI scale: "small", "medium", "large"
        /// </summary>
        public string scale = "medium";

        /// <summary>
        /// Font family preference: "roboto", "open-sans", or "open-dyslexic"
        /// </summary>
        public string font = "roboto";

        /// <summary>
        /// Sound effects volume: 0–100 in steps of 5
        /// </summary>
        public int soundVolume = 100;

        /// <summary>
        /// Music volume: 0–100 in steps of 5
        /// </summary>
        public int musicVolume = 100;

        /// <summary>
        /// Whether push notifications are enabled
        /// </summary>
        public bool pushNotificationsEnabled = false;

        /// <summary>
        /// Preferred local notification time (HH:mm 24h format, e.g. "20:00")
        /// </summary>
        public string notificationPreferredTime = NotificationTime.Default;

        /// <summary>
        /// Local device push registration info (FCM token, platform, etc.)
        /// </summary>
        public DevicePushRegistration devicePushRegistration = new DevicePushRegistration();

        /// <summary>
        /// Whether the tile background pattern is shown (false = plain color)
        /// </summary>
        public bool backgroundPattern = true;

        /// <summary>
        /// OnBoarding completed
        /// </summary>
        public bool hasCompletedOnboarding = false;

        /// <summary>
        /// Whether the user has completed the extended profile (onboarding)
        /// </summary>
        public bool hasCompletedExtendedProfile = false;

        /// <summary>
        /// Whether the user explicitly skipped the extended profile step
        /// </summary>
        public bool hasSkippedExtendedProfile = false;

        /// <summary>
        /// ID of logged user (empty if no session)
        /// </summary>
        public string userId = "";

        /// <summary>
        /// Username (display name, from profile API)
        /// </summary>
        public string userName = "";

        /// <summary>
        /// User email (from profile API, not the login input)
        /// </summary>
        public string userEmail = "";

        /// <summary>
        /// JWT access Token
        /// </summary>
        public string accessToken = "";

        /// <summary>
        /// Token type (Bearer)
        /// </summary>
        public string tokenType = "";

        /// <summary>
        /// Token expiration timestamp (Unix seconds as int)
        /// </summary>
        public int tokenExpiresAt = 0;

        /// <summary>
        /// OAuth2 refresh token (persisted — used to obtain new access tokens)
        /// </summary>
        public string refreshToken = "";

        /// <summary>
        /// Refresh token expiration timestamp (Unix seconds). 0 = unknown.
        /// </summary>
        public int refreshTokenExpiresAt = 0;

        /// <summary>
        /// Last session timestamp (Unix seconds as int)
        /// </summary>
        public int lastSessionTimestamp = 0;

        // ==================== User profile (synced from server) ====================

        public int userYearOfBirth = 0;
        public string userCountry = "";
        public string userRegion = "";
        public string userZip = "";
        public string userGender = "";
        public string userAnnualIncome = "";
        public string userEducationLevel = "";
        public string userActivityLevel = "";
        public string[] userDietaryPreference = new string[0];
        public string userShoppingResponsibility = "";
        public OnboardingSurveyData userOnboardingSurvey = new OnboardingSurveyData();
        public string userLastShoppingListId = "";
        public bool userAutoAddToPantry = false;
        public AvatarConfig userAvatarConfig;
        public bool userHasAvatar = false;
        public string userMotivation = "";
        public int userDailyTimeCommitmentMinutes = 0;
        public string userSegment = "";
        public string userCurrentQuestId = "";
        public int userXp = 0;
        public int userPoints = 0;
        public PilotSurveyCycleState pilotSurveyCycleState;
        public bool pilotConsentAccepted = false;
        public ProgressIndicator[] userProgressIndicators = new ProgressIndicator[0];
        public string[] userBadges = new string[0];
        /// <summary>Last progress wheels received from the backend (cache shown on Home before refreshing).</summary>
        public ProgressWheel[] progressWheels = new ProgressWheel[0];
        /// <summary>Wheel kinds the user hid on Home; synced as settings.hiddenProgressWheels.</summary>
        public string[] hiddenProgressWheels = new string[0];
        /// <summary>True while a local hide/show change has not reached the server; only then is the list sent and kept over the server value.</summary>
        public bool hiddenProgressWheelsPendingSync;
        /// <summary>Section tutorial ids already shown to the user; synced as settings.seenTutorials.</summary>
        public string[] seenTutorials = new string[0];
        /// <summary>True while a newly seen tutorial has not reached the server; only then is the list sent.</summary>
        public bool seenTutorialsPendingSync;
        /// <summary>Check-in days already answered (<see cref="CheckInDayEntries"/>); synced as settings.checkInAnswers.</summary>
        public string[] checkInAnswers = new string[0];
        /// <summary>True while an answered day has not reached the server; only then is the list sent.</summary>
        public bool checkInAnswersPendingSync;
        /// <summary>
        /// This account's notifications from before the app used them were already cleaned up (once per account, on any
        /// device); synced as settings.inAppNotificationsMigrated.
        /// </summary>
        public bool inAppNotificationsMigrated;
        /// <summary>True while the clean-up has not reached the server settings; only then is it sent.</summary>
        public bool inAppNotificationsMigratedPendingSync;
        /// <summary>Last knowledge bars from GET …/gamification/knowledge-progress (cache shown on Home before refreshing; no items).</summary>
        public KnowledgeProgress[] knowledgeProgress = new KnowledgeProgress[0];
        public string[] userGoals = new string[0];
        /// <summary>The user's level per dimension, loaded from GET …/gamification/dimensions (see DimensionLevels.RefreshAsync). Missing dimensions resolve to BEGINNER.</summary>
        public DimensionLevelEntry[] dimensionLevels = new DimensionLevelEntry[0];

        // ==================== Temporal data (not persisted) ====================

        /// <summary>
        /// Is there any authentication operation in progress
        /// </summary>
        public bool isAuthenticating = false;

        /// <summary>
        /// Authentication error message if any
        /// </summary>
        public string authError = "";

        public AddToContextRequestedAction foodInfoAddRequest;

        /// <summary>
        /// Default constructor for JsonUtility
        /// </summary>
        public AppState() { }

        /// <summary>
        /// Creates a copy of this state
        /// </summary>
        public AppState Copy()
        {
            return new AppState
            {
                lang = this.lang,
                theme = this.theme,
                scale = this.scale,
                font = this.font,
                soundVolume = this.soundVolume,
                musicVolume = this.musicVolume,
                pushNotificationsEnabled = this.pushNotificationsEnabled,
                notificationPreferredTime = this.notificationPreferredTime,
                devicePushRegistration = this.devicePushRegistration?.Copy() ?? new DevicePushRegistration(),
                backgroundPattern = this.backgroundPattern,
                hasCompletedOnboarding = this.hasCompletedOnboarding,
                hasCompletedExtendedProfile = this.hasCompletedExtendedProfile,
                hasSkippedExtendedProfile = this.hasSkippedExtendedProfile,
                userId = this.userId,
                userName = this.userName,
                userEmail = this.userEmail,
                accessToken = this.accessToken,
                tokenType = this.tokenType,
                tokenExpiresAt = this.tokenExpiresAt,
                refreshToken = this.refreshToken,
                refreshTokenExpiresAt = this.refreshTokenExpiresAt,
                lastSessionTimestamp = this.lastSessionTimestamp,
                userYearOfBirth = this.userYearOfBirth,
                userCountry = this.userCountry,
                userRegion = this.userRegion,
                userZip = this.userZip,
                userGender = this.userGender,
                userAnnualIncome = this.userAnnualIncome,
                userEducationLevel = this.userEducationLevel,
                userActivityLevel = this.userActivityLevel,
                userDietaryPreference = this.userDietaryPreference != null ? (string[])this.userDietaryPreference.Clone() : new string[0],
                userShoppingResponsibility = this.userShoppingResponsibility,
                userOnboardingSurvey = this.userOnboardingSurvey?.Copy(),
                userLastShoppingListId = this.userLastShoppingListId,
                userAutoAddToPantry = this.userAutoAddToPantry,
                userAvatarConfig = this.userAvatarConfig?.Copy(),
                userHasAvatar = this.userHasAvatar,
                userMotivation = this.userMotivation,
                userDailyTimeCommitmentMinutes = this.userDailyTimeCommitmentMinutes,
                userSegment = this.userSegment,
                userCurrentQuestId = this.userCurrentQuestId,
                userXp = this.userXp,
                userPoints = this.userPoints,
                pilotSurveyCycleState = this.pilotSurveyCycleState?.Copy(),
                pilotConsentAccepted = this.pilotConsentAccepted,
                userProgressIndicators = this.userProgressIndicators != null ? Array.ConvertAll(this.userProgressIndicators, p => p?.Copy()) : new ProgressIndicator[0],
                userBadges = this.userBadges != null ? (string[])this.userBadges.Clone() : new string[0],
                progressWheels = this.progressWheels != null ? Array.ConvertAll(this.progressWheels, w => w?.Copy()) : new ProgressWheel[0],
                hiddenProgressWheels = this.hiddenProgressWheels != null ? (string[])this.hiddenProgressWheels.Clone() : new string[0],
                hiddenProgressWheelsPendingSync = this.hiddenProgressWheelsPendingSync,
                seenTutorials = this.seenTutorials != null ? (string[])this.seenTutorials.Clone() : new string[0],
                seenTutorialsPendingSync = this.seenTutorialsPendingSync,
                checkInAnswers = this.checkInAnswers != null ? (string[])this.checkInAnswers.Clone() : new string[0],
                checkInAnswersPendingSync = this.checkInAnswersPendingSync,
                inAppNotificationsMigrated = this.inAppNotificationsMigrated,
                inAppNotificationsMigratedPendingSync = this.inAppNotificationsMigratedPendingSync,
                knowledgeProgress = this.knowledgeProgress != null ? Array.ConvertAll(this.knowledgeProgress, k => k?.Copy()) : new KnowledgeProgress[0],
                userGoals = this.userGoals != null ? (string[])this.userGoals.Clone() : new string[0],
                dimensionLevels = this.dimensionLevels != null ? Array.ConvertAll(this.dimensionLevels, e => e?.Copy()) : new DimensionLevelEntry[0],
                isAuthenticating = this.isAuthenticating,
                authError = this.authError,
                foodInfoAddRequest = this.foodInfoAddRequest?.Copy()
            };
        }
    }
}
