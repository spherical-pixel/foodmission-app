using System;
using System.Linq;

using Unity.AppUI.MVVM;
using Unity.AppUI.Redux;
using UnityEngine;

namespace eu.foodmission.platform
{
    // ==================== App Actions ====================

    /// <summary>
    /// Actions for application state
    /// </summary>
    public static class AppActions
    {
        // Preferences
        public static readonly ActionCreator<string> setTheme = "app/setTheme";
        public static readonly ActionCreator<string> setLanguage = "app/setLanguage";
        public static readonly ActionCreator<string> setScale = "app/setScale";
        public static readonly ActionCreator<string> setFont = "app/setFont";
        public static readonly ActionCreator<int> setSound = "app/setSound";
        public static readonly ActionCreator<int> setMusic = "app/setMusic";
        public static readonly ActionCreator<bool> setPushNotifications = "app/setPushNotifications";
        public static readonly ActionCreator<string> setNotificationPreferredTime = "app/setNotificationPreferredTime";
        public static readonly ActionCreator<DevicePushRegistration> setDevicePushRegistration = "app/setDevicePushRegistration";
        public static readonly ActionCreator<bool> setBackgroundPattern = "app/setBackgroundPattern";
        public static readonly ActionCreator completeOnboarding = "app/completeOnboarding";
        public static readonly ActionCreator<string> setUser = "app/setUser";
        public static readonly ActionCreator logout = "app/logout";
        public static readonly ActionCreator<int> updateSessionTimestamp = "app/updateSessionTimestamp";
        public static readonly ActionCreator<AppState> restoreState = "app/restoreState";

        // Gamification / Wallet
        public static readonly ActionCreator<WalletPayload> setWalletBalance = "app/setWalletBalance";
        public static readonly ActionCreator<WalletPayload> addWalletReward = "app/addWalletReward";
        public static readonly ActionCreator<ProgressIndicator[]> setProgressIndicators = "app/setProgressIndicators";
        public static readonly ActionCreator<string[]> setBadges = "app/setBadges";
        public static readonly ActionCreator<string> setUserSegment = "app/setUserSegment";
        public static readonly ActionCreator<ProgressWheel[]> setProgressWheels = "app/setProgressWheels";
        public static readonly ActionCreator<KnowledgeProgress[]> setKnowledgeProgress = "app/setKnowledgeProgress";
        public static readonly ActionCreator<string[]> setHiddenProgressWheels = "app/setHiddenProgressWheels";
        public static readonly ActionCreator<DimensionLevelEntry[]> setDimensionLevels = "app/setDimensionLevels";
        public static readonly ActionCreator<string[]> markHiddenProgressWheelsSynced = "app/markHiddenProgressWheelsSynced";
        public static readonly ActionCreator<string> markTutorialSeen = "app/markTutorialSeen";
        public static readonly ActionCreator<string[]> markSeenTutorialsSynced = "app/markSeenTutorialsSynced";
        public static readonly ActionCreator markInAppNotificationsMigrated = "app/markInAppNotificationsMigrated";
        public static readonly ActionCreator markInAppNotificationsMigratedSynced = "app/markInAppNotificationsMigratedSynced";
        public static readonly ActionCreator<string[]> rememberCheckInAnswers = "app/rememberCheckInAnswers";
        public static readonly ActionCreator<string[]> markCheckInAnswersSynced = "app/markCheckInAnswersSynced";

        public readonly struct WalletPayload
        {
            public readonly int xp;
            public readonly int points;

            public WalletPayload(int xp, int points)
            {
                this.xp = xp;
                this.points = points;
            }
        }


        // Auth
        public static readonly ActionCreator<string> loginRequest = "app/loginRequest";
        public static readonly ActionCreator<LoginPayload> loginSuccess = "app/loginSuccess";
        public static readonly ActionCreator<string> loginFailure = "app/loginFailure";

        /// <summary>
        /// Payload for successful login with all session data
        /// </summary>
        public readonly struct LoginPayload
        {
            public readonly string userId;
            public readonly string userName;
            public readonly string email;
            public readonly string accessToken;
            public readonly string tokenType;
            public readonly int expiresAt;
            public readonly string refreshToken;
            public readonly int refreshTokenExpiresAt;

            public LoginPayload(string userId, string userName, string email,
                string accessToken, string tokenType, int expiresAt, string refreshToken,
                int refreshTokenExpiresAt = 0)
            {
                this.userId = userId;
                this.userName = userName;
                this.email = email;
                this.accessToken = accessToken;
                this.tokenType = tokenType;
                this.expiresAt = expiresAt;
                this.refreshToken = refreshToken;
                this.refreshTokenExpiresAt = refreshTokenExpiresAt;
            }
        }

        public static readonly ActionCreator<TokenRefreshPayload> tokenRefreshed = "app/tokenRefreshed";

        /// <summary>
        /// Payload for token refresh — accessToken is always updated; refreshToken is optional (rotation)
        /// </summary>
        public readonly struct TokenRefreshPayload
        {
            public readonly string accessToken;
            public readonly string tokenType;
            public readonly int expiresAt;
            public readonly string refreshToken;
            public readonly int refreshTokenExpiresAt;

            public TokenRefreshPayload(string accessToken, string tokenType, int expiresAt, string refreshToken,
                int refreshTokenExpiresAt = 0)
            {
                this.accessToken = accessToken;
                this.tokenType = tokenType;
                this.expiresAt = expiresAt;
                this.refreshToken = refreshToken;
                this.refreshTokenExpiresAt = refreshTokenExpiresAt;
            }
        }

        public static readonly ActionCreator registerRequest = "app/registerRequest";
        public static readonly ActionCreator<string> registerSuccess = "app/registerSuccess";
        public static readonly ActionCreator<string> registerFailure = "app/registerFailure";

        // Extended profile
        public static readonly ActionCreator setExtendedProfile = "app/setExtendedProfile";
        public static readonly ActionCreator setSkippedExtendedProfile = "app/setSkippedExtendedProfile";
        public static readonly ActionCreator<OnboardingSurveyData> setOnboardingSurvey = "app/setOnboardingSurvey";
        public static readonly ActionCreator<AvatarPayload> setAvatar = "app/setAvatar";
        public static readonly ActionCreator<PilotSurveyCycleState> setPilotCycleState = "app/setPilotCycleState";
        public static readonly ActionCreator<bool> setPilotConsent = "app/setPilotConsent";
        public static readonly ActionCreator<string> setCurrentQuest = "app/setCurrentQuest";
        public static readonly ActionCreator<string[]> setUserGoals = "app/setUserGoals";

        // Profile sync
        public static readonly ActionCreator<ProfilePayload> profileSynced = "app/profileSynced";

        // Food Info
        public static readonly ActionCreator<AddToContextRequestedAction> foodInfoAddRequested = "app/foodInfo/addRequested";
        public static readonly ActionCreator foodInfoAddRequestConsumed = "app/foodInfo/addRequestConsumed";

        public readonly struct AvatarPayload
        {
            public readonly AvatarConfig avatarConfig;
            public readonly bool hasAvatar;

            public AvatarPayload(AvatarConfig avatarConfig, bool hasAvatar = true)
            {
                this.avatarConfig = avatarConfig;
                this.hasAvatar = hasAvatar;
            }
        }

        public readonly struct ProfilePayload
        {
            public readonly int yearOfBirth;
            public readonly string country;
            public readonly string region;
            public readonly string zip;
            public readonly string gender;
            public readonly string annualIncome;
            public readonly string educationLevel;
            public readonly string activityLevel;
            public readonly string language;
            public readonly UserSettingsDto settings;
            public readonly string[] dietaryPreference;
            public readonly string shoppingResponsibility;
            public readonly OnboardingSurveyData onboardingSurvey;
            public readonly string lastShoppingListId;
            public readonly bool autoAddToPantry;
            public readonly AvatarConfig avatarConfig;
            public readonly bool hasAvatar;
            public readonly string motivation;
            public readonly int dailyTimeCommitmentMinutes;
            public readonly string segment;
            public readonly string currentQuestId;
            public readonly bool onboardingProfileCompleted;
            public readonly string onboardingProfileSkippedAt;
            public readonly PilotSurveyCycleState pilotSurveyCycleState;
            public readonly bool pilotConsentAccepted;
            public readonly string[] goals;

            public ProfilePayload(int yearOfBirth,
                string country, string region, string zip, string gender,
                string annualIncome, string educationLevel, string activityLevel,
                string language = null,
                UserSettingsDto settings = null,
                string[] dietaryPreference = null,
                string shoppingResponsibility = "",
                OnboardingSurveyData onboardingSurvey = null,
                string lastShoppingListId = "",
                bool autoAddToPantry = false,
                AvatarConfig avatarConfig = null,
                bool hasAvatar = false,
                string motivation = "",
                int dailyTimeCommitmentMinutes = 0,
                string segment = "",
                string currentQuestId = "",
                bool onboardingProfileCompleted = false,
                string onboardingProfileSkippedAt = null,
                PilotSurveyCycleState pilotSurveyCycleState = null,
                bool pilotConsentAccepted = false,
                string[] goals = null)
            {
                this.yearOfBirth = yearOfBirth;
                this.country = country;
                this.region = region;
                this.zip = zip;
                this.gender = gender;
                this.annualIncome = annualIncome;
                this.educationLevel = educationLevel;
                this.activityLevel = activityLevel;
                this.language = language;
                this.settings = settings;
                this.dietaryPreference = dietaryPreference;
                this.shoppingResponsibility = shoppingResponsibility;
                this.onboardingSurvey = onboardingSurvey;
                this.lastShoppingListId = lastShoppingListId;
                this.autoAddToPantry = autoAddToPantry;
                this.avatarConfig = avatarConfig;
                this.hasAvatar = hasAvatar;
                this.motivation = motivation;
                this.dailyTimeCommitmentMinutes = dailyTimeCommitmentMinutes;
                this.segment = segment;
                this.currentQuestId = currentQuestId;
                this.onboardingProfileCompleted = onboardingProfileCompleted;
                this.onboardingProfileSkippedAt = onboardingProfileSkippedAt;
                this.pilotSurveyCycleState = pilotSurveyCycleState;
                this.pilotConsentAccepted = pilotConsentAccepted;
                this.goals = goals;
            }
        }
    }

    // ==================== App Reducers ====================

    /// <summary>
    /// Reducers for application state
    /// </summary>
    public static class AppReducers
    {
        // Preferences

        public static AppState SetThemeReducer(AppState state, IAction<string> action)
        {
            var newState = state.Copy();
            newState.theme = action.payload;
            return newState;
        }

        public static AppState SetLanguageReducer(AppState state, IAction<string> action)
        {
            Components.FMSearchOrCategoryField.ClearSessionCache();
            var newState = state.Copy();
            newState.lang = action.payload;
            return newState;
        }

        public static AppState SetScaleReducer(AppState state, IAction<string> action)
        {
            var newState = state.Copy();
            newState.scale = action.payload;
            return newState;
        }

        public static AppState SetFontReducer(AppState state, IAction<string> action)
        {
            var newState = state.Copy();
            newState.font = action.payload;
            return newState;
        }

        public static AppState SetSoundReducer(AppState state, IAction<int> action)
        {
            var newState = state.Copy();
            newState.soundVolume = action.payload;
            return newState;
        }

        public static AppState SetMusicReducer(AppState state, IAction<int> action)
        {
            var newState = state.Copy();
            newState.musicVolume = action.payload;
            return newState;
        }

        public static AppState SetPushNotificationsReducer(AppState state, IAction<bool> action)
        {
            var newState = state.Copy();
            newState.pushNotificationsEnabled = action.payload;
            return newState;
        }

        public static AppState SetNotificationPreferredTimeReducer(AppState state, IAction<string> action)
        {
            var newState = state.Copy();
            newState.notificationPreferredTime = action.payload ?? NotificationTime.Default;
            return newState;
        }

        public static AppState SetDevicePushRegistrationReducer(AppState state, IAction<DevicePushRegistration> action)
        {
            var newState = state.Copy();
            newState.devicePushRegistration = action.payload?.Copy() ?? new DevicePushRegistration();
            return newState;
        }

        public static AppState SetBackgroundPatternReducer(AppState state, IAction<bool> action)
        {
            var newState = state.Copy();
            newState.backgroundPattern = action.payload;
            return newState;
        }

        public static AppState CompleteOnboardingReducer(AppState state, IAction action)
        {
            var newState = state.Copy();
            newState.hasCompletedOnboarding = true;
            return newState;
        }

        public static AppState SetUserReducer(AppState state, IAction<string> action)
        {
            var newState = state.Copy();
            newState.userId = action.payload;
            return newState;
        }

        public static AppState LogoutReducer(AppState state, IAction action)
        {
            var newState = state.Copy();
            // Clear session data
            newState.lang = "none";
            newState.userId = "";
            newState.userName = "";
            newState.userEmail = "";
            newState.accessToken = "";
            newState.tokenType = "";
            newState.tokenExpiresAt = 0;
            newState.refreshToken = "";
            newState.refreshTokenExpiresAt = 0;
            newState.lastSessionTimestamp = 0;

            // Clear onboarding flags & survey answers
            newState.hasCompletedOnboarding = false;
            newState.hasCompletedExtendedProfile = false;
            newState.hasSkippedExtendedProfile = false;
            newState.userOnboardingSurvey = new OnboardingSurveyData();

            // Clear profile data
            newState.userYearOfBirth = 0;
            newState.userCountry = "";
            newState.userRegion = "";
            newState.userZip = "";
            newState.userGender = "";
            newState.userAnnualIncome = "";
            newState.userEducationLevel = "";
            newState.userActivityLevel = "";
            newState.userDietaryPreference = new string[0];
            newState.userShoppingResponsibility = "";
            newState.userMotivation = "";
            newState.userDailyTimeCommitmentMinutes = 0;
            newState.userSegment = "";
            newState.userCurrentQuestId = "";
            newState.userLastShoppingListId = "";
            newState.userAutoAddToPantry = false;
            // Per user: the merge in PilotSurveyService would hand them to the next user on this device
            newState.pilotSurveyCycleState = null;
            newState.pilotConsentAccepted = false;
            newState.userAvatarConfig = null;
            newState.userHasAvatar = false;
            newState.userXp = 0;
            newState.userPoints = 0;
            newState.userProgressIndicators = new ProgressIndicator[0];
            newState.userBadges = new string[0];
            newState.progressWheels = new ProgressWheel[0];
            newState.hiddenProgressWheels = new string[0];
            newState.hiddenProgressWheelsPendingSync = false;
            newState.seenTutorials = new string[0];
            newState.seenTutorialsPendingSync = false;
            newState.checkInAnswers = new string[0];
            newState.checkInAnswersPendingSync = false;
            newState.inAppNotificationsMigrated = false;
            newState.inAppNotificationsMigratedPendingSync = false;
            newState.knowledgeProgress = new KnowledgeProgress[0];
            newState.userGoals = new string[0];
            newState.dimensionLevels = new DimensionLevelEntry[0];

            // Clear temporal data
            newState.isAuthenticating = false;
            newState.authError = "";
            newState.foodInfoAddRequest = null;

            // Reset preferences to defaults
            newState.theme = "system";
            newState.scale = "medium";
            newState.font = "roboto";
            newState.soundVolume = 100;
            newState.musicVolume = 100;
            newState.pushNotificationsEnabled = false;
            newState.notificationPreferredTime = new AppState().notificationPreferredTime;
            newState.backgroundPattern = true;

            // Reducers stay pure: device-side cleanup (avatar files and prefs, caches, notifications) lives in AuthService.Logout
            return newState;
        }

        public static AppState UpdateSessionTimestampReducer(AppState state, IAction<int> action)
        {
            var newState = state.Copy();
            newState.lastSessionTimestamp = action.payload;
            return newState;
        }

        public static AppState RestoreStateReducer(AppState state, IAction<AppState> action)
        {
            return action.payload;
        }


        // Auth

        public static AppState LoginRequestReducer(AppState state, IAction<string> action)
        {
            var newState = state.Copy();
            newState.isAuthenticating = true;
            newState.authError = "";
            newState.userId = "";
            return newState;
        }

        public static AppState LoginSuccessReducer(AppState state, IAction<AppActions.LoginPayload> action)
        {
            var newState = state.Copy();
            newState.isAuthenticating = false;
            newState.authError = "";
            newState.userId = action.payload.userId;
            newState.userName = action.payload.userName;
            newState.userEmail = action.payload.email;
            newState.accessToken = action.payload.accessToken;
            newState.tokenType = action.payload.tokenType;
            newState.tokenExpiresAt = action.payload.expiresAt;
            newState.refreshToken = action.payload.refreshToken;
            newState.refreshTokenExpiresAt = action.payload.refreshTokenExpiresAt;
            return newState;
        }

        public static AppState LoginFailureReducer(AppState state, IAction<string> action)
        {
            var newState = state.Copy();
            newState.isAuthenticating = false;
            newState.authError = action.payload;
            return newState;
        }

        public static AppState TokenRefreshedReducer(AppState state, IAction<AppActions.TokenRefreshPayload> action)
        {
            var newState = state.Copy();
            newState.accessToken = action.payload.accessToken;
            newState.tokenType = action.payload.tokenType;
            newState.tokenExpiresAt = action.payload.expiresAt;
            if (!string.IsNullOrEmpty(action.payload.refreshToken))
            {
                newState.refreshToken = action.payload.refreshToken;
            }
            if (action.payload.refreshTokenExpiresAt > 0)
            {
                newState.refreshTokenExpiresAt = action.payload.refreshTokenExpiresAt;
            }
            return newState;
        }

        public static AppState RegisterRequestReducer(AppState state, IAction action)
        {
            var newState = state.Copy();
            newState.isAuthenticating = true;
            newState.authError = "";
            return newState;
        }

        public static AppState RegisterSuccessReducer(AppState state, IAction<string> action)
        {
            var newState = state.Copy();
            newState.isAuthenticating = false;
            newState.userId = action.payload;
            newState.authError = "";
            return newState;
        }

        public static AppState RegisterFailureReducer(AppState state, IAction<string> action)
        {
            var newState = state.Copy();
            newState.isAuthenticating = false;
            newState.authError = action.payload;
            return newState;
        }

        public static AppState SetExtendedProfileReducer(AppState state, IAction action)
        {
            var newState = state.Copy();
            newState.hasCompletedExtendedProfile = true;
            newState.hasSkippedExtendedProfile = false;
            return newState;
        }

        public static AppState SetSkippedExtendedProfileReducer(AppState state, IAction action)
        {
            var newState = state.Copy();
            newState.hasSkippedExtendedProfile = true;
            return newState;
        }

        public static AppState ProfileSyncedReducer(AppState state, IAction<AppActions.ProfilePayload> action)
        {
            var newState = state.Copy();
            newState.userYearOfBirth = action.payload.yearOfBirth;
            newState.userCountry = action.payload.country ?? "";
            newState.userRegion = action.payload.region ?? "";
            newState.userZip = action.payload.zip ?? "";
            newState.userGender = action.payload.gender ?? "";
            newState.userAnnualIncome = action.payload.annualIncome ?? "";
            newState.userEducationLevel = action.payload.educationLevel ?? "";
            newState.userActivityLevel = action.payload.activityLevel ?? "";
            newState.userDietaryPreference = action.payload.dietaryPreference != null
                ? (string[])action.payload.dietaryPreference.Clone()
                : new string[0];
            newState.userShoppingResponsibility = action.payload.shoppingResponsibility ?? "";
            newState.userLastShoppingListId = action.payload.lastShoppingListId ?? "";
            newState.userAutoAddToPantry = action.payload.autoAddToPantry;
            newState.userAvatarConfig = action.payload.avatarConfig?.Copy();
            newState.userHasAvatar = action.payload.hasAvatar;

            newState.userMotivation = action.payload.motivation ?? "";
            newState.userDailyTimeCommitmentMinutes = action.payload.dailyTimeCommitmentMinutes;
            newState.userSegment = action.payload.segment ?? "";
            newState.userCurrentQuestId = action.payload.currentQuestId ?? "";
            newState.hasCompletedExtendedProfile = action.payload.onboardingProfileCompleted;
            newState.hasSkippedExtendedProfile = !action.payload.onboardingProfileCompleted && !string.IsNullOrEmpty(action.payload.onboardingProfileSkippedAt);

            if (action.payload.onboardingSurvey != null)
            {
                newState.userOnboardingSurvey = action.payload.onboardingSurvey;
            }

            if (!string.IsNullOrEmpty(action.payload.language))
            {
                newState.lang = action.payload.language;
            }

            // Only apply server settings if the server has stored them
            var s = action.payload.settings;
            if (s != null)
            {
                if (!string.IsNullOrEmpty(s.theme)) newState.theme = s.theme;
                if (!string.IsNullOrEmpty(s.scale)) newState.scale = s.scale;
                if (!string.IsNullOrEmpty(s.font)) newState.font = s.font;
                if (s.soundVolume.HasValue && s.soundVolume.Value >= 0) newState.soundVolume = s.soundVolume.Value;
                if (s.musicVolume.HasValue && s.musicVolume.Value >= 0) newState.musicVolume = s.musicVolume.Value;
                if (s.pushNotificationsEnabled.HasValue) newState.pushNotificationsEnabled = s.pushNotificationsEnabled.Value;
                if (!string.IsNullOrEmpty(s.notificationPreferredTime)) newState.notificationPreferredTime = s.notificationPreferredTime;
                if (s.backgroundPattern.HasValue) newState.backgroundPattern = s.backgroundPattern.Value;
                if (s.devicePushRegistration != null && !string.IsNullOrEmpty(s.devicePushRegistration.token))
                {
                    newState.devicePushRegistration = s.devicePushRegistration.Copy();
                }
                if (s.hiddenProgressWheels != null && !state.hiddenProgressWheelsPendingSync)
                {
                    newState.hiddenProgressWheels = (string[])s.hiddenProgressWheels.Clone();
                }
                if (s.seenTutorials != null)
                {
                    // The list only grows, so local and server ids are merged. Another device may have replaced the
                    // server array (settings merge per key, not inside it): local ids it lacks are sent again on the next sync.
                    newState.seenTutorials = (state.seenTutorials ?? new string[0]).Union(s.seenTutorials.Where(id => !string.IsNullOrEmpty(id))).ToArray();
                    if (newState.seenTutorials.Except(s.seenTutorials).Any())
                    {
                        newState.seenTutorialsPendingSync = true;
                    }
                }
                // Never goes back: what this device did and the server lacks is sent on the next sync
                newState.inAppNotificationsMigrated = state.inAppNotificationsMigrated || s.inAppNotificationsMigrated == true;
                newState.inAppNotificationsMigratedPendingSync = newState.inAppNotificationsMigrated && s.inAppNotificationsMigrated != true;
                if (s.checkInAnswers != null)
                {
                    // Same rule as the tutorials; entries too old to matter never set pending
                    newState.checkInAnswers = CheckInDayEntries.Merge(state.checkInAnswers, s.checkInAnswers, DateTime.Today);
                    if (newState.checkInAnswers.Except(s.checkInAnswers, StringComparer.OrdinalIgnoreCase).Any())
                    {
                        newState.checkInAnswersPendingSync = true;
                    }
                }
            }

            if (action.payload.pilotSurveyCycleState != null)
            {
                newState.pilotSurveyCycleState = action.payload.pilotSurveyCycleState.Copy();
            }

            if (action.payload.pilotConsentAccepted)
            {
                newState.pilotConsentAccepted = true;
            }

            if (action.payload.goals != null)
            {
                newState.userGoals = (string[])action.payload.goals.Clone();
            }

            return newState;
        }

        public static AppState SetAvatarReducer(AppState state, IAction<AppActions.AvatarPayload> action)
        {
            var newState = state.Copy();
            newState.userAvatarConfig = action.payload.avatarConfig?.Copy();
            newState.userHasAvatar = action.payload.hasAvatar;
            return newState;
        }

        public static AppState SetPilotCycleStateReducer(AppState state, IAction<PilotSurveyCycleState> action)
        {
            var newState = state.Copy();
            newState.pilotSurveyCycleState = action.payload?.Copy();
            return newState;
        }

        public static AppState SetPilotConsentReducer(AppState state, IAction<bool> action)
        {
            var newState = state.Copy();
            newState.pilotConsentAccepted = action.payload;
            return newState;
        }

        public static AppState FoodInfoAddRequestedReducer(AppState state, IAction<AddToContextRequestedAction> action)
        {
            var newState = state.Copy();
            newState.foodInfoAddRequest = action.payload;
            return newState;
        }

        public static AppState FoodInfoAddRequestConsumedReducer(AppState state, IAction action)
        {
            var newState = state.Copy();
            newState.foodInfoAddRequest = null;
            return newState;
        }

        public static AppState SetOnboardingSurveyReducer(AppState state, IAction<OnboardingSurveyData> action)
        {
            var newState = state.Copy();
            newState.userOnboardingSurvey = action.payload;
            return newState;
        }

        public static AppState SetUserGoalsReducer(AppState state, IAction<string[]> action)
        {
            var newState = state.Copy();
            newState.userGoals = action.payload != null ? (string[])action.payload.Clone() : new string[0];
            return newState;
        }

        public static AppState SetDimensionLevelsReducer(AppState state, IAction<DimensionLevelEntry[]> action)
        {
            var newState = state.Copy();
            newState.dimensionLevels = action.payload != null ? Array.ConvertAll(action.payload, e => e?.Copy()) : new DimensionLevelEntry[0];
            return newState;
        }

        public static AppState SetCurrentQuestReducer(AppState state, IAction<string> action)
        {
            var newState = state.Copy();
            newState.userCurrentQuestId = action.payload ?? "";
            return newState;
        }

        // Gamification / Wallet
        public static AppState SetWalletBalanceReducer(AppState state, IAction<AppActions.WalletPayload> action)
        {
            var newState = state.Copy();
            newState.userXp = action.payload.xp;
            newState.userPoints = action.payload.points;
            return newState;
        }

        public static AppState AddWalletRewardReducer(AppState state, IAction<AppActions.WalletPayload> action)
        {
            var newState = state.Copy();
            newState.userXp += action.payload.xp;
            newState.userPoints += action.payload.points;
            return newState;
        }

        public static AppState SetProgressIndicatorsReducer(AppState state, IAction<ProgressIndicator[]> action)
        {
            var newState = state.Copy();
            newState.userProgressIndicators = action.payload != null ? (ProgressIndicator[])action.payload.Clone() : new ProgressIndicator[0];
            return newState;
        }

        public static AppState SetUserSegmentReducer(AppState state, IAction<string> action)
        {
            var newState = state.Copy();
            newState.userSegment = action.payload ?? "";
            return newState;
        }

        public static AppState SetProgressWheelsReducer(AppState state, IAction<ProgressWheel[]> action)
        {
            var newState = state.Copy();
            newState.progressWheels = action.payload != null ? Array.ConvertAll(action.payload, w => w?.Copy()) : new ProgressWheel[0];
            return newState;
        }

        public static AppState SetKnowledgeProgressReducer(AppState state, IAction<KnowledgeProgress[]> action)
        {
            var newState = state.Copy();
            newState.knowledgeProgress = action.payload != null ? Array.ConvertAll(action.payload, k => k?.Copy()) : new KnowledgeProgress[0];
            return newState;
        }

        public static AppState SetHiddenProgressWheelsReducer(AppState state, IAction<string[]> action)
        {
            var newState = state.Copy();
            newState.hiddenProgressWheels = action.payload != null ? (string[])action.payload.Clone() : new string[0];
            newState.hiddenProgressWheelsPendingSync = true;
            return newState;
        }

        /// <summary>Payload = the list the PATCH sent; clears the pending flag only if the user did not change it meanwhile.</summary>
        public static AppState MarkHiddenProgressWheelsSyncedReducer(AppState state, IAction<string[]> action)
        {
            var newState = state.Copy();
            string[] sent = action.payload ?? new string[0];
            string[] current = state.hiddenProgressWheels ?? new string[0];
            if (sent.Length == current.Length && System.Linq.Enumerable.SequenceEqual(sent, current))
            {
                newState.hiddenProgressWheelsPendingSync = false;
            }
            return newState;
        }

        public static AppState MarkTutorialSeenReducer(AppState state, IAction<string> action)
        {
            var newState = state.Copy();
            string id = action.payload;
            string[] current = state.seenTutorials ?? new string[0];
            if (string.IsNullOrEmpty(id) || Array.IndexOf(current, id) >= 0)
            {
                return newState;
            }

            newState.seenTutorials = current.Append(id).ToArray();
            newState.seenTutorialsPendingSync = true;
            return newState;
        }

        /// <summary>Payload = the list the PATCH sent; clears the pending flag only if no tutorial was marked meanwhile.</summary>
        public static AppState MarkSeenTutorialsSyncedReducer(AppState state, IAction<string[]> action)
        {
            var newState = state.Copy();
            string[] sent = action.payload ?? new string[0];
            string[] current = state.seenTutorials ?? new string[0];
            if (sent.SequenceEqual(current))
            {
                newState.seenTutorialsPendingSync = false;
            }
            return newState;
        }

        public static AppState MarkInAppNotificationsMigratedReducer(AppState state, IAction action)
        {
            var newState = state.Copy();
            newState.inAppNotificationsMigrated = true;
            newState.inAppNotificationsMigratedPendingSync = true;
            return newState;
        }

        public static AppState MarkInAppNotificationsMigratedSyncedReducer(AppState state, IAction action)
        {
            var newState = state.Copy();
            newState.inAppNotificationsMigratedPendingSync = false;
            return newState;
        }

        /// <summary>Payload = the whole list, already merged (<see cref="CheckInDayEntries.Merge"/>).</summary>
        public static AppState RememberCheckInAnswersReducer(AppState state, IAction<string[]> action)
        {
            var newState = state.Copy();
            newState.checkInAnswers = action.payload != null ? (string[])action.payload.Clone() : new string[0];
            newState.checkInAnswersPendingSync = true;
            return newState;
        }

        /// <summary>Payload = the list the PATCH sent; clears the pending flag only if no day was answered meanwhile.</summary>
        public static AppState MarkCheckInAnswersSyncedReducer(AppState state, IAction<string[]> action)
        {
            var newState = state.Copy();
            if ((action.payload ?? new string[0]).SequenceEqual(state.checkInAnswers ?? new string[0]))
            {
                newState.checkInAnswersPendingSync = false;
            }
            return newState;
        }

        public static AppState SetBadgesReducer(AppState state, IAction<string[]> action)
        {
            var newState = state.Copy();
            newState.userBadges = action.payload != null ? (string[])action.payload.Clone() : new string[0];
            return newState;
        }
    }
}
