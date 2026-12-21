using System;
using Unity.AppUI.MVVM;
using Unity.AppUI.Redux;
using UnityEngine;

#if UNITY_EDITOR
using Unity.AppUI.Redux.DevTools;
#endif



namespace eu.foodmission.platform
{
    /// <summary>
    /// Store service implementation with local persistence integration.
    /// Manages the global application state (AppState) directly for better DevTools visibility.
    /// </summary>
    public class StoreService : IStoreService, IDisposable
    {
        private readonly ILocalStorageService _localStorageService;
        private IDisposableSubscription _appStateSubscription;

        // localStorage key
        public const string APP_STATE_KEY = "app_state";
        /// <summary>Last user signed in on this device: another user signing in means the local caches are not theirs.</summary>
        public const string LastUserKey = "last_user_id";

        private string _currentUserId;

        public IStore<AppState> store { get; }

        public StoreService(ILocalStorageService localStorageService)
        {
            _localStorageService = localStorageService;

            // Restore persisted state before creating the store
            AppState persistedAppState = LoadPersistedAppState();

            // Create reducer using SliceReducerSwitchBuilder
            var reducerBuilder = new SliceReducerSwitchBuilder<AppState>("app");
            reducerBuilder
                // Preferences
                .AddCase(AppActions.setTheme, AppReducers.SetThemeReducer)
                .AddCase(AppActions.setLanguage, AppReducers.SetLanguageReducer)
                .AddCase(AppActions.setScale, AppReducers.SetScaleReducer)
                .AddCase(AppActions.setFont, AppReducers.SetFontReducer)
                .AddCase(AppActions.setSound, AppReducers.SetSoundReducer)
                .AddCase(AppActions.setMusic, AppReducers.SetMusicReducer)
                .AddCase(AppActions.setPushNotifications, AppReducers.SetPushNotificationsReducer)
                .AddCase(AppActions.setNotificationPreferredTime, AppReducers.SetNotificationPreferredTimeReducer)
                .AddCase(AppActions.setDevicePushRegistration, AppReducers.SetDevicePushRegistrationReducer)
                .AddCase(AppActions.setBackgroundPattern, AppReducers.SetBackgroundPatternReducer)
                .AddCase(AppActions.completeOnboarding, AppReducers.CompleteOnboardingReducer)
                .AddCase(AppActions.setUser, AppReducers.SetUserReducer)
                .AddCase(AppActions.logout, AppReducers.LogoutReducer)
                .AddCase(AppActions.updateSessionTimestamp, AppReducers.UpdateSessionTimestampReducer)
                .AddCase(AppActions.restoreState, AppReducers.RestoreStateReducer)
                // Auth
                .AddCase(AppActions.loginRequest, AppReducers.LoginRequestReducer)
                .AddCase(AppActions.loginSuccess, AppReducers.LoginSuccessReducer)
                .AddCase(AppActions.loginFailure, AppReducers.LoginFailureReducer)
                .AddCase(AppActions.tokenRefreshed, AppReducers.TokenRefreshedReducer)
                .AddCase(AppActions.registerRequest, AppReducers.RegisterRequestReducer)
                .AddCase(AppActions.registerSuccess, AppReducers.RegisterSuccessReducer)
                .AddCase(AppActions.registerFailure, AppReducers.RegisterFailureReducer)
                // Extended profile
                .AddCase(AppActions.setExtendedProfile, AppReducers.SetExtendedProfileReducer)
                .AddCase(AppActions.setSkippedExtendedProfile, AppReducers.SetSkippedExtendedProfileReducer)
                .AddCase(AppActions.setOnboardingSurvey, AppReducers.SetOnboardingSurveyReducer)
                .AddCase(AppActions.setUserGoals, AppReducers.SetUserGoalsReducer)
                .AddCase(AppActions.setDimensionLevels, AppReducers.SetDimensionLevelsReducer)
                .AddCase(AppActions.setAvatar, AppReducers.SetAvatarReducer)
                .AddCase(AppActions.setPilotCycleState, AppReducers.SetPilotCycleStateReducer)
                .AddCase(AppActions.setPilotConsent, AppReducers.SetPilotConsentReducer)
                .AddCase(AppActions.setCurrentQuest, AppReducers.SetCurrentQuestReducer)
                // Profile sync
                .AddCase(AppActions.profileSynced, AppReducers.ProfileSyncedReducer)
                // Gamification / Wallet
                .AddCase(AppActions.setWalletBalance, AppReducers.SetWalletBalanceReducer)
                .AddCase(AppActions.addWalletReward, AppReducers.AddWalletRewardReducer)
                .AddCase(AppActions.setProgressIndicators, AppReducers.SetProgressIndicatorsReducer)
                .AddCase(AppActions.setBadges, AppReducers.SetBadgesReducer)
                .AddCase(AppActions.setUserSegment, AppReducers.SetUserSegmentReducer)
                .AddCase(AppActions.setProgressWheels, AppReducers.SetProgressWheelsReducer)
                .AddCase(AppActions.setKnowledgeProgress, AppReducers.SetKnowledgeProgressReducer)
                .AddCase(AppActions.setHiddenProgressWheels, AppReducers.SetHiddenProgressWheelsReducer)
                .AddCase(AppActions.markHiddenProgressWheelsSynced, AppReducers.MarkHiddenProgressWheelsSyncedReducer)
                .AddCase(AppActions.markTutorialSeen, AppReducers.MarkTutorialSeenReducer)
                .AddCase(AppActions.markSeenTutorialsSynced, AppReducers.MarkSeenTutorialsSyncedReducer)
                .AddCase(AppActions.markInAppNotificationsMigrated, AppReducers.MarkInAppNotificationsMigratedReducer)
                .AddCase(AppActions.markInAppNotificationsMigratedSynced, AppReducers.MarkInAppNotificationsMigratedSyncedReducer)
                .AddCase(AppActions.rememberCheckInAnswers, AppReducers.RememberCheckInAnswersReducer)
                .AddCase(AppActions.markCheckInAnswersSynced, AppReducers.MarkCheckInAnswersSyncedReducer)
                // Food Info
                .AddCase(AppActions.foodInfoAddRequested, AppReducers.FoodInfoAddRequestedReducer)
                .AddCase(AppActions.foodInfoAddRequestConsumed, AppReducers.FoodInfoAddRequestConsumedReducer);

            var reducer = reducerBuilder.GetReducer();

#if UNITY_EDITOR
            // Create store with DevTools enhancer in editor
            var enhancerConfig = new DefaultEnhancerConfiguration
            {
                devTools = new DevToolsConfiguration
                {
                    enabled = true,
                    name = "Foodmission Store"
                }
            };
            var enhancer = StoreFactory.DefaultEnhancer<AppState>(enhancerConfig);
            store = StoreFactory.CreateStore(reducer, persistedAppState, enhancer);
#else
            store = StoreFactory.CreateStore(reducer, persistedAppState);
#endif

            _currentUserId = store.GetState()?.userId ?? "";

            // Subscribe to AppState changes for auto-save
            _appStateSubscription = store.Subscribe(
                state => state,
                OnAppStateChanged
            );
        }

        /// <summary>
        /// Loads persisted state from localStorage
        /// </summary>
        private AppState LoadPersistedAppState()
        {
            try
            {
                return _localStorageService.GetValue<AppState>(APP_STATE_KEY, new AppState());
            }
            catch (Exception)
            {
                // Return default state if loading fails
                return new AppState();
            }
        }

        /// <summary>
        /// Callback when AppState changes - auto-persists
        /// </summary>
        private void OnAppStateChanged(AppState state)
        {
            ClearUserDataWhenUserChanges(state?.userId ?? "");
            SaveAppState();
        }

        /// <summary>
        /// Device caches belong to one user. Here, not only in AuthService.Logout, so every path that ends a session
        /// (logout dispatched directly, session expired, app killed mid-logout) wipes them.
        /// </summary>
        private void ClearUserDataWhenUserChanges(string userId)
        {
            if (userId == _currentUserId)
            {
                return;
            }

            try
            {
                string lastUser = _localStorageService.GetValue<string>(LastUserKey);
                bool sessionEnded = !string.IsNullOrEmpty(_currentUserId);
                bool anotherUserSignedIn = !string.IsNullOrEmpty(userId) && userId != lastUser;
                if (sessionEnded || anotherUserSignedIn)
                {
                    UserLocalData.Clear(_localStorageService);
                    // Scheduled reminders (pantry expiry, daily meal) were built from the previous user's data
                    App.current?.services?.GetService<INotificationService>()?.CancelAllNotifications();
                }
                if (!string.IsNullOrEmpty(userId))
                {
                    _localStorageService.SetValue(LastUserKey, userId);
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"[StoreService] Clearing user data failed: {ex.Message}");
            }
            _currentUserId = userId;
        }

        // ==================== IStoreService Implementation ====================

        public AppState GetAppState() => store.GetState();

        public void SaveAppState()
        {
            var state = GetAppState();
            _localStorageService.SetValue(APP_STATE_KEY, state);
        }

        public void RestoreAppState()
        {
            var persistedState = LoadPersistedAppState();
            store.Dispatch(AppActions.restoreState, persistedState);
        }

        // ==================== IDisposable ====================

        public void Dispose()
        {
            _appStateSubscription?.Dispose();
            _appStateSubscription = null;
        }
    }
}
