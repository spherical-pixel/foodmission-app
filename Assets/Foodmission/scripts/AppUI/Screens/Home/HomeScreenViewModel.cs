using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Unity.AppUI.MVVM;
using Unity.AppUI.Redux;
using UnityEngine;

namespace eu.foodmission.platform
{
    public enum PendingOnboardingType
    {
        None,
        Profile,
        Survey,
        Goals
    }

    [ObservableObject]
    public partial class HomeScreenViewModel : ViewModelBase
    {
        [ObservableProperty]
        private TimePeriod _selectedTimePeriod = TimePeriod.TODAY;

        [ObservableProperty]
        private UserScope _selectedUserScope = UserScope.ME;

        [ObservableProperty]
        private float _healthProgress;

        [ObservableProperty]
        private float _foodChoicesProgress;

        [ObservableProperty]
        private float _foodWasteProgress;

        [ObservableProperty]
        private int _caloriesConsumed = 1850;

        [ObservableProperty]
        private int _caloriesLeft = 350;

        [ObservableProperty]
        private bool _hasActiveQuest;

        /// <summary>The quest card's quick meal log button: only while a running mission is reported with meal logs.</summary>
        [ObservableProperty]
        private bool _showQuickMealLog;

        [ObservableProperty]
        private string _currentQuestTitle = "";

        [ObservableProperty]
        private string _currentQuestCode = "";

        [ObservableProperty]
        private string _currentQuestId = "";

        [ObservableProperty]
        private bool[] _currentQuestActivityStates = System.Array.Empty<bool>();

        /// <summary>What to do now in the current quest (missions, next item).</summary>
        [ObservableProperty]
        private HomeQuestAgenda _questAgenda = HomeQuestAgenda.Empty;

        /// <summary>Whether today's check-in is still to be done; loaded after the quest.</summary>
        [ObservableProperty]
        private HomeCheckInState _checkInState;

        private readonly ICheckInService _checkInService;
        private bool _loadingCheckIn;

        private readonly System.Threading.Tasks.TaskCompletionSource<bool> _questLoaded =
            new System.Threading.Tasks.TaskCompletionSource<bool>(System.Threading.Tasks.TaskCreationOptions.RunContinuationsAsynchronously);
        /// <summary>Ends when the active quest was loaded for the first time, whatever the result.</summary>
        public System.Threading.Tasks.Task QuestLoaded => _questLoaded.Task;

        // Static: this view model is created again on every visit to Home
        private static (string key, int completed) s_lastSeenProgress;

        /// <summary>Content type of each activity of the current quest, in the order of its states.</summary>
        public string[] CurrentQuestActivityTypes { get; private set; } = System.Array.Empty<string>();

        private readonly INotificationService _notificationService;
        private readonly ILegalService _legalService;
        private readonly IPilotSurveyService _pilotSurveyService;
        private readonly IOnboardingRun _onboardingRun;
        private readonly IMissionNudgeService _missionNudgeService;
        private readonly IMissionLastDayService _missionLastDayService;
        private readonly IDailyReminderService _dailyReminderService;
        private readonly IMissionFailureService _missionFailureService;
        private readonly IMissionInputsService _missionInputsService;
        private readonly IDailyFoodFactService _dailyFoodFactService;
        private readonly IAuthService _authService;
        private readonly ICatalogService _catalogService;
        private readonly IQuestService _questService;
        private readonly IDimensionService _dimensionService;
        private readonly IQuizService _quizService;
        private readonly IMissionService _missionService;
        private readonly IChallengeService _challengeService;
        private readonly IFoodFactService _foodFactService;
        private readonly IGamificationService _gamificationService;
        private readonly IBadgeService _badgeService;
        private readonly IInAppNotificationService _inAppNotificationService;
        private readonly IQuestProgressionService _questProgressionService;
        private readonly IProgressWheelService _progressWheelService;
        private IDisposableSubscription _wheelsSubscription;
        private readonly IKnowledgeProgressService _knowledgeProgressService;
        private IDisposableSubscription _knowledgeSubscription;
        private bool _isCheckingRewards;

        public HomeScreenViewModel(
            IStoreService storeService,
            IAudioService audioService,
            INotificationService notificationService = null,
            ILegalService legalService = null,
            IPilotSurveyService pilotSurveyService = null,
            ICatalogService catalogService = null,
            IQuestService questService = null,
            IQuizService quizService = null,
            IMissionService missionService = null,
            IChallengeService challengeService = null,
            IFoodFactService foodFactService = null,
            IGamificationService gamificationService = null,
            IQuestProgressionService questProgressionService = null,
            IMissionNudgeService missionNudgeService = null,
            IAuthService authService = null,
            IBadgeService badgeService = null,
            IProgressWheelService progressWheelService = null,
            IMissionFailureService missionFailureService = null,
            IDailyFoodFactService dailyFoodFactService = null,
            IDimensionService dimensionService = null,
            IMissionLastDayService missionLastDayService = null,
            IKnowledgeProgressService knowledgeProgressService = null,
            IMissionInputsService missionInputsService = null,
            IOnboardingRun onboardingRun = null,
            IDailyReminderService dailyReminderService = null,
            ICheckInService checkInService = null,
            IInAppNotificationService inAppNotificationService = null) : base(storeService)
        {
            _inAppNotificationService = inAppNotificationService ?? App.current?.services?.GetService<IInAppNotificationService>();
            _checkInService = checkInService ?? App.current?.services?.GetService<ICheckInService>();
            _dailyReminderService = dailyReminderService ?? App.current?.services?.GetService<IDailyReminderService>();
            _onboardingRun = onboardingRun ?? App.current?.services?.GetService<IOnboardingRun>();
            _notificationService = notificationService;
            _legalService = legalService ?? App.current?.services?.GetService<ILegalService>();
            _pilotSurveyService = pilotSurveyService ?? App.current?.services?.GetService<IPilotSurveyService>();
            _catalogService = catalogService ?? App.current?.services?.GetService<ICatalogService>();
            _questService = questService ?? App.current?.services?.GetService<IQuestService>();
            _dimensionService = dimensionService ?? App.current?.services?.GetService<IDimensionService>();
            _quizService = quizService ?? App.current?.services?.GetService<IQuizService>();
            _missionService = missionService ?? App.current?.services?.GetService<IMissionService>();
            _challengeService = challengeService ?? App.current?.services?.GetService<IChallengeService>();
            _foodFactService = foodFactService ?? App.current?.services?.GetService<IFoodFactService>();
            _gamificationService = gamificationService ?? App.current?.services?.GetService<IGamificationService>();
            _questProgressionService = questProgressionService ?? App.current?.services?.GetService<IQuestProgressionService>() ?? new QuestProgressionService();
            _missionNudgeService = missionNudgeService ?? App.current?.services?.GetService<IMissionNudgeService>();
            _missionLastDayService = missionLastDayService ?? App.current?.services?.GetService<IMissionLastDayService>();
            _missionFailureService = missionFailureService ?? App.current?.services?.GetService<IMissionFailureService>();
            _missionInputsService = missionInputsService ?? App.current?.services?.GetService<IMissionInputsService>();
            _dailyFoodFactService = dailyFoodFactService ?? App.current?.services?.GetService<IDailyFoodFactService>();
            _authService = authService ?? App.current?.services?.GetService<IAuthService>();
            _badgeService = badgeService ?? App.current?.services?.GetService<IBadgeService>();
            _progressWheelService = progressWheelService ?? App.current?.services?.GetService<IProgressWheelService>();
            _knowledgeProgressService = knowledgeProgressService ?? App.current?.services?.GetService<IKnowledgeProgressService>();
            if (_progressWheelService != null)
            {
                _progressWheelService.LoadingChanged += OnProgressWheelsLoadingChanged;
            }

            // Get initial state
            AppState state = _storeService?.GetAppState();

            // Subscribe to user state changes
            if (_store != null)
            {
                _storeSubscription = _store.Subscribe(
                    SelectUserState,
                    OnUserStateChanged
                );
                _wheelsSubscription = _store.Subscribe(ProgressWheelSection.Signature, _ => ProgressWheelsChanged?.Invoke());
                _knowledgeSubscription = _store.Subscribe(KnowledgeBars.Signature, _ => ApplyKnowledgeBars(_storeService.GetAppState()));
            }
            ApplyKnowledgeBars(state);

            _ = LoadActiveQuestAsync();
        }

        private (string userId, string lang, string currentQuestId) SelectUserState(AppState state)
        {
            return (state.userId, state.lang, state.userCurrentQuestId);
        }

        private void OnUserStateChanged((string userId, string lang, string currentQuestId) userState)
        {
            _ = LoadActiveQuestAsync();
        }

        public void SetTimePeriod(TimePeriod period)
        {
            SelectedTimePeriod = period;
            // TODO: Update progress and stats based on selected period
        }

        public void SetUserScope(UserScope scope)
        {
            SelectedUserScope = scope;
            // TODO: Update progress and stats based on selected scope
        }

        public bool ShouldPromptForNotifications()
        {
            return _notificationService?.ShouldPromptForNotifications() ?? false;
        }

        public async System.Threading.Tasks.Task<bool> AcceptNotificationsAsync()
        {
            if (_notificationService != null)
            {
                return await _notificationService.AcceptNotificationsAsync();
            }
            return false;
        }

        public void DeclineNotifications()
        {
            _notificationService?.DeclineNotifications();
        }

        public async System.Threading.Tasks.Task<LegalConsentStatus> CheckPendingLegalConsentAsync()
        {
            if (_legalService == null) return null;
            var (status, error) = await _legalService.GetConsentStatusAsync();
            return status;
        }

        public async System.Threading.Tasks.Task<LegalDocument> GetLegalDocumentAsync(string docType)
        {
            if (_legalService == null) return null;
            var (doc, error) = await _legalService.GetLatestDocumentAsync(docType);
            return doc;
        }

        public async System.Threading.Tasks.Task<bool> AcceptLegalConsentAsync(string documentKey)
        {
            if (_legalService == null) return false;
            var (res, error) = await _legalService.AcceptConsentAsync(documentKey);
            return res != null && res.accepted;
        }

        public PendingOnboardingType GetPendingOnboardingType()
        {
            var state = _storeService.GetAppState();
            if (!state.hasCompletedExtendedProfile)
            {
                return PendingOnboardingType.Profile;
            }

            // Skipped goals are not reminded (issue #31): after the profile comes the survey
            // bool goalsSet = state.userGoals != null && state.userGoals.Length > 0;
            // if (!goalsSet)
            // {
            //     return PendingOnboardingType.Goals;
            // }

            bool surveyAnswered = state.userOnboardingSurvey != null && state.userOnboardingSurvey.HasAnswers();
            if (!surveyAnswered)
            {
                return PendingOnboardingType.Survey;
            }

            return PendingOnboardingType.None;
        }

        /// <summary>Profile reminder: starts an onboarding run, so the progress screen shows what is left.</summary>
        public void NavigateToOnboardingProfile()
        {
            _onboardingRun?.Start();
            RaiseNavigationRequested(Unity.AppUI.Navigation.Generated.Actions.go_to_onboarding_progress);
        }

        /// <summary>Reaching Home ends any onboarding run (finished, skipped or left with the ✕).</summary>
        public void EndOnboardingRun()
        {
            _onboardingRun?.End();
        }

        public event System.Action ProgressWheelsChanged;

        public ProgressWheelSectionModel GetProgressWheelSection()
        {
            return ProgressWheelSection.Build(_storeService?.GetAppState(), _progressWheelService?.IsLoading ?? false);
        }

        public void RefreshProgressWheels()
        {
            if (_progressWheelService != null)
            {
                _ = _progressWheelService.RefreshAsync();
            }
        }

        public Task SaveHiddenWheelsAsync(IReadOnlyCollection<string> hiddenKinds)
        {
            return _progressWheelService != null ? _progressWheelService.SetHiddenAsync(hiddenKinds) : Task.CompletedTask;
        }

        private void OnProgressWheelsLoadingChanged()
        {
            ProgressWheelsChanged?.Invoke();
        }

        private void ApplyKnowledgeBars(AppState state)
        {
            HealthProgress = KnowledgeBars.Value(state, KnowledgeKind.Health);
            FoodChoicesProgress = KnowledgeBars.Value(state, KnowledgeKind.FoodChoices);
            FoodWasteProgress = KnowledgeBars.Value(state, KnowledgeKind.FoodWaste);
        }

        /// <summary>Bar value as a whole percentage, for screen-reader labels.</summary>
        public int KnowledgeBarPercent(string kind)
        {
            return Mathf.RoundToInt(KnowledgeBars.Value(_storeService?.GetAppState(), kind) * 100f);
        }

        public void RefreshKnowledgeProgress()
        {
            if (_knowledgeProgressService != null)
            {
                _ = _knowledgeProgressService.RefreshAsync();
            }
        }

        public void OpenKnowledgeBar(string kind)
        {
            RaiseNavigationRequested(
                Unity.AppUI.Navigation.Generated.Actions.open_knowledge_bar,
                new Unity.AppUI.Navigation.Argument("kind", kind));
        }

        public void OpenProgressWheelInfo(string kind)
        {
            RaiseNavigationRequested(
                Unity.AppUI.Navigation.Generated.Actions.open_progress_wheel_info,
                new Unity.AppUI.Navigation.Argument("kind", kind));
        }

        protected override void OnDispose()
        {
            _wheelsSubscription?.Dispose();
            _wheelsSubscription = null;
            _knowledgeSubscription?.Dispose();
            _knowledgeSubscription = null;
            if (_progressWheelService != null)
            {
                _progressWheelService.LoadingChanged -= OnProgressWheelsLoadingChanged;
            }
            base.OnDispose();
        }

        public void NavigateToOnboardingSurvey()
        {
            RaiseNavigationRequested(
                Unity.AppUI.Navigation.Generated.Actions.onboardingprofile_to_onboarding_survey,
                new Unity.AppUI.Navigation.Argument("fromHome", "true")
            );
        }

        public void NavigateToOnboardingGoals()
        {
            // fromHome=true → on completion, OnboardingGoalsViewModel returns to Home
            RaiseNavigationRequested(
                Unity.AppUI.Navigation.Generated.Actions.go_to_onboarding_goals,
                new Unity.AppUI.Navigation.Argument("fromHome", "true"),
                new Unity.AppUI.Navigation.Argument("fromEditProfile", "false")
            );
        }

        public async System.Threading.Tasks.Task<SurveyDto> CheckPendingPilotSurveyAsync()
        {
            if (_pilotSurveyService == null) return null;
            return await _pilotSurveyService.GetPendingPilotSurveyAsync();
        }

        /// <summary>Counts today as an active survey day and retries a failed cycle sync. Call on every Home entry.</summary>
        public void RecordPilotHomeEntry()
        {
            _pilotSurveyService?.OnHomeEntered();
        }

        public void PostponePilotSurvey(string slug)
        {
            _pilotSurveyService?.PostponeSurvey(slug);
        }

        public void SkipPilotSurvey(string slug)
        {
            _pilotSurveyService?.SkipSurvey(slug);
        }

        public System.Threading.Tasks.Task<MissionNudge> CheckMissionNudgeAsync()
        {
            return _missionNudgeService != null
                ? _missionNudgeService.GetNudgeAsync()
                : System.Threading.Tasks.Task.FromResult<MissionNudge>(null);
        }

        public System.Threading.Tasks.Task<MissionDeadlines.LastDay> CheckMissionLastDayAsync()
        {
            return _missionLastDayService != null
                ? _missionLastDayService.GetTodayAsync()
                : System.Threading.Tasks.Task.FromResult<MissionDeadlines.LastDay>(null);
        }

        public System.Threading.Tasks.Task<MissionDeadlines.ActiveMission> CheckMissionSecuredAsync()
        {
            return _missionLastDayService != null
                ? _missionLastDayService.GetSecuredToAnnounceAsync()
                : System.Threading.Tasks.Task.FromResult<MissionDeadlines.ActiveMission>(null);
        }

        public void MarkMissionSecuredAnnounced(MissionDeadlines.ActiveMission mission)
        {
            _missionLastDayService?.MarkSecuredAnnounced(mission);
        }

        public void MarkMissionLastDayShown()
        {
            _missionLastDayService?.MarkShown();
        }

        public bool IsMissionLastDayShownToday => _missionLastDayService?.ShownToday ?? false;

        /// <summary>Reschedules the reminders (daily, mission last day, inactivity) from the current missions, meals and preferred time.</summary>
        public void SyncReminders()
        {
            _ = _dailyReminderService?.SyncAsync();
        }

        /// <summary>Code of today's food fact for the active quest, or null.</summary>
        public void MarkNudgeShown(MissionNudge nudge)
        {
            _missionNudgeService?.MarkShown(nudge);
        }

        public void MarkDailyFoodFactShown(string code)
        {
            _dailyFoodFactService?.MarkShown(code);
        }

        public System.Threading.Tasks.Task<string> CheckDailyFoodFactAsync()
        {
            return _dailyFoodFactService != null
                ? _dailyFoodFactService.GetFactToShowAsync()
                : System.Threading.Tasks.Task.FromResult<string>(null);
        }

        /// <summary>
        /// What Nutri can remind about the quest: no current quest, or a current quest with missions waiting to start
        /// and none running. Null when there is nothing to remind or the current quest can't be loaded.
        /// </summary>
        public async System.Threading.Tasks.Task<QuestStartReminder> CheckQuestStartReminderAsync()
        {
            if (string.IsNullOrEmpty(_storeService?.GetAppState()?.userCurrentQuestId))
            {
                return QuestStartReminder.NoQuest();
            }
            if (_gamificationService == null)
            {
                return null;
            }

            var (quest, error) = await _gamificationService.GetCurrentQuestAsync();
            if (error != null)
            {
                return null;
            }
            if (quest == null)
            {
                // The stored quest is gone on the server (Home hides the card too)
                return QuestStartReminder.NoQuest();
            }
            return CurrentQuestView.MissionsWaitingToStart(quest) > 0 ? QuestStartReminder.MissionsToStart(quest) : null;
        }

        public void OpenFoodFact(string code)
        {
            if (string.IsNullOrEmpty(code))
            {
                return;
            }
            RaiseNavigationRequested(Unity.AppUI.Navigation.Generated.Actions.open_food_fact, new Unity.AppUI.Navigation.Argument("code", code));
        }

        /// <summary>Failed missions of the current quest the user hasn't been told about yet.</summary>
        public System.Threading.Tasks.Task<System.Collections.Generic.IReadOnlyList<MissionProgress>> CheckFailedMissionsAsync()
        {
            return _missionFailureService != null
                ? _missionFailureService.GetUnacknowledgedFailuresAsync()
                : System.Threading.Tasks.Task.FromResult<System.Collections.Generic.IReadOnlyList<MissionProgress>>(Array.Empty<MissionProgress>());
        }

        public void AcknowledgeFailedMission(MissionProgress failed)
        {
            _missionFailureService?.Acknowledge(failed);
        }

        /// <summary>Restarts a failed mission; M.B1.3 sends the meals with meat of last week for the new attempt.</summary>
        public async System.Threading.Tasks.Task<(MissionProgress Result, ApiErrorResponse Error)> RestartFailedMissionAsync(MissionProgress failed, int? previousMeatMeals = null)
        {
            if (_missionFailureService == null)
            {
                return (null, null);
            }

            return await _missionFailureService.RestartAsync(failed, MissionInputs.For(failed?.missionCode, previousMeatMeals));
        }

        /// <summary>Initial value of Nutri's "meals with meat last week" question.</summary>
        public System.Threading.Tasks.Task<int> SuggestPreviousMeatMealsAsync()
        {
            return _missionInputsService != null ? _missionInputsService.SuggestPreviousMeatMealsAsync() : System.Threading.Tasks.Task.FromResult(0);
        }

        /// <summary>Opens the Nutri check-in: the same one from everywhere, with every active mission.</summary>
        public void OpenCheckIn()
        {
            RaiseNavigationRequested(Unity.AppUI.Navigation.Generated.Actions.open_mission_checkin);
        }

        public void OpenMissionModule(MissionModuleLink module)
        {
            if (module == null || string.IsNullOrEmpty(module.Action))
            {
                return;
            }
            RaiseNavigationRequested(QuickMealLogFeature.Route(module.Action));
        }

        public void NavigateToPilotSurvey(string slugOrId)
        {
            RaiseNavigationRequested(Unity.AppUI.Navigation.Generated.Actions.open_pilot_survey, new Unity.AppUI.Navigation.Argument[]
            {
                new Unity.AppUI.Navigation.Argument("slugOrId", slugOrId)
            });
        }

        public PilotSurveyCycleState GetPilotCycleState()
        {
            return _pilotSurveyService?.GetCurrentCycleState();
        }

        public int GetPilotActiveDays()
        {
            return _pilotSurveyService?.GetActiveDaysCountInCurrentCycle() ?? 0;
        }

        public int GetPilotDaysSinceStart()
        {
            return _pilotSurveyService?.GetDaysSinceCurrentCycleStart() ?? 0;
        }

        public bool IsUserInPilotCountry()
        {
            return _pilotSurveyService?.IsPilotCountry() ?? false;
        }

        public bool DebugBypassEligibility
        {
            get => _pilotSurveyService?.DebugBypassEligibility ?? false;
            set
            {
                if (_pilotSurveyService != null)
                {
                    _pilotSurveyService.DebugBypassEligibility = value;
                }
            }
        }

        public string GetCurrentUserCountry()
        {
            return _storeService?.GetAppState()?.userCountry ?? "";
        }

        public async System.Threading.Tasks.Task<bool> HasAcceptedPilotConsentAsync()
        {
            return _pilotSurveyService != null && await _pilotSurveyService.HasAcceptedPilotConsentAsync();
        }

        public async System.Threading.Tasks.Task AcceptPilotConsentAsync()
        {
            if (_pilotSurveyService != null)
            {
                await _pilotSurveyService.AcceptPilotConsentAsync();
            }
        }

        public async System.Threading.Tasks.Task<(string content, ApiErrorResponse error)> GetPilotConsentFormAsync()
        {
            string countryCode = _storeService?.GetAppState()?.userCountry;
            if (string.IsNullOrEmpty(countryCode)) return (null, null);

            string lang = _storeService?.GetAppState()?.lang ?? "en";
            var catalog = _catalogService ?? App.current?.services?.GetService<ICatalogService>();
            if (catalog == null) return (null, null);

            var (data, error) = await catalog.GetConsentFormAsync(countryCode, lang);
            return (data?.content, error);
        }

        public void SetDebugUserCountry(string countryCode)
        {
            _pilotSurveyService?.SetDebugUserCountry(countryCode);
        }

        public void SetPilotDebugDays(int activeDays, int daysSinceStart)
        {
            _pilotSurveyService?.SetDebugDays(activeDays, daysSinceStart);
        }

        public void ResetPilotCycleSurveys()
        {
            _pilotSurveyService?.ResetCycleSurveysOnly();
        }

        /// <summary>
        /// The active quest card from GET current-quest: one call with the quest and each item's status
        /// (no per-type progress lists). No current quest on the server, or an error, hides the card.
        /// </summary>
        public async System.Threading.Tasks.Task LoadActiveQuestAsync()
        {
            AppState state = _storeService?.GetAppState();
            string questId = state?.userCurrentQuestId;

            if (string.IsNullOrEmpty(questId) || _gamificationService == null)
            {
                ClearActiveQuest();
                return;
            }

            try
            {
                var (quest, error) = await _gamificationService.GetCurrentQuestAsync();
                if (error != null || quest == null)
                {
                    ClearActiveQuest();
                    return;
                }

                CurrentQuestTitle = quest.name ?? quest.questCode ?? "";
                CurrentQuestCode = quest.questCode ?? "";
                CurrentQuestId = quest.questId ?? questId;
                // Before the states, whose change draws the card
                CurrentQuestItem[] timeline = CurrentQuestView.Timeline(quest,
                    QuestCompletionOrder.Update(_storeService?.GetAppState()?.userId, CurrentQuestId, CurrentQuestView.CompletedKeys(quest)));
                CurrentQuestActivityTypes = timeline.Select(it => it.contentType).ToArray();
                CurrentQuestActivityStates = timeline.Select(it => CurrentQuestView.IsDone(quest, it)).ToArray();
                ShowQuickMealLog = QuickMealLogFeature.Enabled && CurrentQuestView.NeedsQuickMealLog(quest);
                QuestAgenda = HomeQuestAgenda.For(quest, DateTime.Now);
                HasActiveQuest = true;
                _questLoaded.TrySetResult(true);
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[{GetType().Name}] LoadActiveQuestAsync exception: {ex.Message}");
                HasActiveQuest = false;
                _questLoaded.TrySetResult(true);
                return;
            }

            await LoadCheckInStateAsync();
        }

        /// <summary>
        /// Several requests: only with a running mission, and one load at a time (entering Home asks for the quest
        /// more than once). The last known state stays while it loads.
        /// </summary>
        private async System.Threading.Tasks.Task LoadCheckInStateAsync()
        {
            if (QuestAgenda.Running.Count == 0 || _checkInService == null)
            {
                CheckInState = HomeCheckInState.Unknown;
                return;
            }
            if (_loadingCheckIn)
            {
                return;
            }

            _loadingCheckIn = true;
            try
            {
                var (plan, error) = await _checkInService.LoadPlanAsync();
                // The quest may have changed meanwhile. On error the check-in stays reachable
                bool running = QuestAgenda.Running.Count > 0;
                CheckInState = !running ? HomeCheckInState.Unknown : error != null ? HomeCheckInState.Pending : HomeQuestAgenda.CheckInState(plan);
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[{GetType().Name}] LoadCheckInStateAsync exception: {ex.Message}");
                CheckInState = HomeCheckInState.Pending;
            }
            finally
            {
                _loadingCheckIn = false;
            }
        }

        /// <summary>Opens a mission or the next item of the current quest.</summary>
        public void OpenQuestItem(string contentType, string code)
        {
            string action = contentType?.ToUpperInvariant() switch
            {
                QuestContentType.Mission => Unity.AppUI.Navigation.Generated.Actions.open_mission,
                QuestContentType.Quiz => Unity.AppUI.Navigation.Generated.Actions.open_quiz,
                QuestContentType.FoodFact => Unity.AppUI.Navigation.Generated.Actions.open_food_fact,
                QuestContentType.Challenge => Unity.AppUI.Navigation.Generated.Actions.open_challenge,
                _ => null,
            };
            if (action == null || string.IsNullOrEmpty(code))
            {
                return;
            }
            RaiseNavigationRequested(action, new Unity.AppUI.Navigation.Argument("code", code));
        }

        private void ClearActiveQuest()
        {
            QuestAgenda = HomeQuestAgenda.Empty;
            CheckInState = HomeCheckInState.Unknown;
            HasActiveQuest = false;
            CurrentQuestTitle = "";
            CurrentQuestCode = "";
            CurrentQuestId = "";
            CurrentQuestActivityTypes = System.Array.Empty<string>();
            CurrentQuestActivityStates = System.Array.Empty<bool>();
            ShowQuickMealLog = false;
            _questLoaded.TrySetResult(true);
        }

        /// <summary>
        /// Completed items of the current quest when Home last showed it (this session), and remembers the current ones.
        /// Null for a quest not shown yet: there is no progress to animate.
        /// </summary>
        public int? TakeLastSeenCompleted()
        {
            string key = $"{_storeService?.GetAppState()?.userId}|{CurrentQuestId}";
            int? seen = s_lastSeenProgress.key == key ? s_lastSeenProgress.completed : (int?)null;
            s_lastSeenProgress = (key, CurrentQuestActivityStates?.Count(s => s) ?? 0);
            return seen;
        }

        public void OpenCurrentQuest()
        {
            if (!HasActiveQuest) return;

            var args = new System.Collections.Generic.List<Unity.AppUI.Navigation.Argument>();
            if (!string.IsNullOrEmpty(CurrentQuestCode))
                args.Add(new Unity.AppUI.Navigation.Argument("code", CurrentQuestCode));
            if (!string.IsNullOrEmpty(CurrentQuestId))
                args.Add(new Unity.AppUI.Navigation.Argument("id", CurrentQuestId));

            RaiseNavigationRequested(Unity.AppUI.Navigation.Generated.Actions.open_quest, args.ToArray());
        }

        public void OpenQuest(Quest quest)
        {
            if (quest == null)
            {
                return;
            }

            var args = new System.Collections.Generic.List<Unity.AppUI.Navigation.Argument>();
            if (!string.IsNullOrEmpty(quest.code))
            {
                args.Add(new Unity.AppUI.Navigation.Argument("code", quest.code));
            }
            if (!string.IsNullOrEmpty(quest.id))
            {
                args.Add(new Unity.AppUI.Navigation.Argument("id", quest.id));
            }
            RaiseNavigationRequested(Unity.AppUI.Navigation.Generated.Actions.open_quest, args.ToArray());
        }

        public string GetCurrentQuestIdFromStore() => _storeService?.GetAppState()?.userCurrentQuestId;

        public void NavigateToQuests()
        {
            RaiseNavigationRequested(Unity.AppUI.Navigation.Generated.Actions.go_to_quests);
        }

        public void NavigateToQuickMealLog()
        {
            RaiseNavigationRequested(Unity.AppUI.Navigation.Generated.Actions.open_quick_meal_log);
        }

        public void NavigateToFoodComparison(string mode = "proteins", string source = "shopping_list")
        {
            var args = new[]
            {
                new Unity.AppUI.Navigation.Argument("challengeCode", "CH.B1.1"),
                new Unity.AppUI.Navigation.Argument("mode", mode),
                new Unity.AppUI.Navigation.Argument("source", source)
            };
            RaiseNavigationRequested(Unity.AppUI.Navigation.Generated.Actions.go_to_food_comparison, args);
        }

        public void SetCurrentQuestForTesting(string title, string code, string id, bool[] states)
        {
            CurrentQuestTitle = title;
            CurrentQuestCode = code;
            CurrentQuestId = id;
            CurrentQuestActivityStates = states ?? System.Array.Empty<bool>();
            HasActiveQuest = !string.IsNullOrEmpty(title);
        }

        /// <summary>
        /// Safety net for a completed quest whose QUEST_COMPLETED was never celebrated (e.g. it was completed while the app was
        /// closed and the reward check missed it): returns its celebration, offers the next quest and clears the current quest.
        /// </summary>
        public async System.Threading.Tasks.Task<PendingRewardCelebration> CheckCompletedActiveQuestAsync()
        {
            AppState state = _storeService?.GetAppState();
            string questId = state?.userCurrentQuestId;
            if (string.IsNullOrEmpty(questId) || string.IsNullOrEmpty(state.userId) || _questService == null)
            {
                return null;
            }

            try
            {
                var (progress, error) = await _questService.GetQuestProgressAsync(questId);
                if (error != null || progress == null || !(progress.completed || progress.progress >= 100f))
                {
                    return null;
                }

                if (CelebrationHistory.IsQuestCelebrated(state.userId, questId, progress.questCode))
                {
                    // Nothing to show: just stop treating the completed quest as the active one
                    await ClearCurrentQuestIfAsync(questId, progress.questCode);
                    return null;
                }

                string code = !string.IsNullOrEmpty(progress.questCode) ? progress.questCode : questId;
                var celebration = new PendingRewardCelebration
                {
                    Reward = new ContentReward
                    {
                        xp = progress.reward?.xp ?? 100,
                        points = progress.reward?.points
                    },
                    ContextTitle = "@UI:QUEST_REWARD_TITLE",
                    ContextSubtitle = progress.questTitle,
                    Code = code,
                    QuestId = questId,
                    IsQuest = true
                };
                var (allQuests, _) = await _questService.GetQuestsAsync();
                Quest completedQuest = allQuests != null ? FindQuest(allQuests, questId) ?? FindQuest(allQuests, code) : null;
                if (!string.IsNullOrEmpty(completedQuest?.name) || string.IsNullOrEmpty(celebration.ContextSubtitle))
                {
                    celebration.ContextSubtitle = completedQuest?.GetDisplayName();
                }
                if (_questProgressionService != null)
                {
                    await ResolveQuestFollowUpAsync(celebration, allQuests);
                }
                return celebration;
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[{GetType().Name}] CheckCompletedActiveQuestAsync error: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// What follows a completed quest: the next quest of its level. When it was the last one, the backend's
        /// DIMENSION_LEVEL_UP (celebrated on its own) offers the first quest of the new level; when every quest of the
        /// dimension is completed, the dimension is celebrated as completed.
        /// </summary>
        private async System.Threading.Tasks.Task ResolveQuestFollowUpAsync(PendingRewardCelebration celebration, Quest[] allQuests)
        {
            if (allQuests == null || allQuests.Length == 0 || _questProgressionService == null)
            {
                return;
            }

            Quest completed = FindQuest(allQuests, celebration.QuestId) ?? FindQuest(allQuests, celebration.Code);
            if (completed == null)
            {
                return;
            }

            Quest next = _questProgressionService.GetNextQuest(!string.IsNullOrEmpty(completed.id) ? completed.id : completed.code, allQuests);
            if (next != null)
            {
                celebration.UnlockedQuest = UnlessAboveUserLevel(next);
                return;
            }

            if (_questService == null)
            {
                return;
            }

            var (progress, error) = await _questService.GetUserProgressListAsync();
            if (error != null || progress == null)
            {
                Debug.LogWarning($"[{GetType().Name}] Quest progress unavailable, no level up checked: {error?.message}");
                return;
            }

            var gate = new LevelGate(_storeService?.GetAppState(), _dimensionService);
            Dimension dimension = gate.DimensionById(completed.dimensionId);

            // Unknown dimension (catalog not loaded): no card rather than an id as its name
            if (_questProgressionService.IsDimensionCompleted(completed, allQuests, progress))
            {
                celebration.CompletedDimensionName = DimensionDisplayName(dimension);
            }
        }

        /// <summary>
        /// The celebration of a DIMENSION_LEVEL_UP notification (data { dimensionCode, from, to }): the level card and the
        /// first quest of the new level. Null for an unknown dimension or level, so it is retried once the catalog is loaded.
        /// </summary>
        private PendingRewardCelebration BuildLevelUpCelebration(InAppNotification notification, Quest[] allQuests)
        {
            string code = notification.Get("dimensionCode");
            string level = ContentLevel.Normalize(notification.Get("to"));
            Dimension dimension = !string.IsNullOrEmpty(code) ? _dimensionService?.GetDimension(code) : null;
            if (dimension == null || level == null)
            {
                return null;
            }

            var celebration = new PendingRewardCelebration
            {
                ContextTitle = "@UI:DIMENSION_LEVEL_UP_TITLE",
                NotificationId = notification.id,
                LevelUp = new DimensionLevelUp
                {
                    DimensionCode = dimension.code,
                    DimensionName = DimensionDisplayName(dimension),
                    Level = level
                }
            };
            if (allQuests != null && _questProgressionService != null)
            {
                // Not filtered by the stored level: it is the new level, even if the refresh failed
                celebration.UnlockedQuest = _questProgressionService.GetFirstQuest(dimension.id, level, allQuests);
            }
            return celebration;
        }

        private static string DimensionDisplayName(Dimension dimension)
        {
            if (dimension == null)
            {
                return null;
            }
            return !string.IsNullOrEmpty(dimension.name) ? dimension.name : dimension.code;
        }

        private static Quest FindQuest(Quest[] quests, string codeOrId)
        {
            if (string.IsNullOrEmpty(codeOrId))
            {
                return null;
            }
            return quests.FirstOrDefault(q => q != null &&
                                              (string.Equals(q.id, codeOrId, System.StringComparison.OrdinalIgnoreCase) ||
                                               string.Equals(q.code, codeOrId, System.StringComparison.OrdinalIgnoreCase)));
        }

        /// <summary>
        /// Null when the quest is above the user's level in its dimension: completing a quest the user started above
        /// their level must not offer (and open) the next one, which is locked in the Quests list.
        /// </summary>
        private Quest UnlessAboveUserLevel(Quest quest)
        {
            if (quest == null)
            {
                return null;
            }
            var gate = new LevelGate(_storeService?.GetAppState(), _dimensionService);
            return gate.GetLock(gate.DimensionById(quest.dimensionId), quest.level, started: false) == null ? quest : null;
        }

        /// <summary>A completed quest stops being the active one: the user picks the next quest (offered after the celebration).</summary>
        private async System.Threading.Tasks.Task ClearCurrentQuestIfAsync(string questId, string questCode)
        {
            string current = _storeService?.GetAppState()?.userCurrentQuestId;
            bool isCurrent = !string.IsNullOrEmpty(current) &&
                             (string.Equals(current, questId, System.StringComparison.OrdinalIgnoreCase) ||
                              string.Equals(current, questCode, System.StringComparison.OrdinalIgnoreCase));
            if (!isCurrent)
            {
                return;
            }

            if (_authService != null)
            {
                var (success, error) = await _authService.UpdateProfileAsync(new ProfileUpdateRequest { clearCurrentQuest = true });
                if (!success)
                {
                    Debug.LogWarning($"[{GetType().Name}] Clearing the completed current quest failed: {error?.message}");
                }
            }
            _storeService?.store?.Dispatch(AppActions.setCurrentQuest.Invoke(string.Empty));
        }

        /// <summary>
        /// Call when a celebration is shown: only then is its notification marked as read (and a completed current quest
        /// cleared), so leaving Home before it shows never loses it.
        /// </summary>
        public async System.Threading.Tasks.Task MarkCelebrationShownAsync(PendingRewardCelebration celebration)
        {
            string userId = _storeService?.GetAppState()?.userId;
            if (celebration == null || string.IsNullOrEmpty(userId))
            {
                return;
            }

            try
            {
                System.Threading.Tasks.Task read = MarkNotificationsReadAsync(celebration.NotificationId);
                if (celebration.IsQuest)
                {
                    CelebrationHistory.MarkQuest(userId, celebration.QuestId, celebration.Code);
                    await ClearCurrentQuestIfAsync(celebration.QuestId, celebration.Code);
                }
                await read;
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[{GetType().Name}] MarkCelebrationShownAsync error: {ex.Message}");
            }
        }

        private System.Threading.Tasks.Task MarkNotificationsReadAsync(params string[] ids)
        {
            return _inAppNotificationService?.MarkReadAsync(ids) ?? System.Threading.Tasks.Task.CompletedTask;
        }

        /// <summary>Back from the background: is there anything new to tell? False when it can't be known.</summary>
        public async System.Threading.Tasks.Task<bool> HasUnreadNotificationsAsync()
        {
            if (_inAppNotificationService == null || string.IsNullOrEmpty(_storeService?.GetAppState()?.accessToken))
            {
                return false;
            }
            var (summary, error) = await _inAppNotificationService.GetSummaryAsync();
            return error == null && summary?.unreadCount > 0;
        }

        /// <summary>Sum of the wallet entries of one completion, credited as "Mission|Quest|Badge {CODE} completed" (CompletionRewardService).</summary>
        private static (int Xp, int Points) SumWalletEntries(WalletEntry[] entries, string label, string code)
        {
            int xp = 0;
            int points = 0;
            string reason = $"{label} {code} completed";
            foreach (var w in entries ?? new WalletEntry[0])
            {
                if (string.IsNullOrEmpty(code) || w == null || w.amount <= 0 || string.IsNullOrEmpty(w.currency) ||
                    !string.Equals(w.reason, reason, System.StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                if (w.currency.Equals("XP", System.StringComparison.OrdinalIgnoreCase))
                {
                    xp += w.amount;
                }
                else if (w.currency.Equals("POINTS", System.StringComparison.OrdinalIgnoreCase))
                {
                    points += w.amount;
                }
            }
            return (xp, points);
        }

        // Only read once per user, to compare what earlier versions celebrated with the notifications
        private static readonly string[] CelebrationEventTypes =
        {
            InAppNotificationTypes.MissionCompleted, InAppNotificationTypes.QuestCompleted, InAppNotificationTypes.DimensionLevelUp
        };

        /// <summary>
        /// Celebrations of the unread notifications: missions, quests, level ups and badges, in that order (oldest first).
        /// Also syncs the wallet and the badges. Nothing is marked as read here except what must not be shown.
        /// </summary>
        public async System.Threading.Tasks.Task<System.Collections.Generic.List<PendingRewardCelebration>> CheckPendingGamificationRewardsAsync()
        {
            if (_isCheckingRewards || _gamificationService == null || _inAppNotificationService == null)
            {
                return null;
            }

            _isCheckingRewards = true;
            try
            {
                AppState state = _storeService?.GetAppState();
                if (state == null || string.IsNullOrEmpty(state.userId) || string.IsNullOrEmpty(state.accessToken))
                {
                    return null;
                }

                string userId = state.userId;
                bool isMigrated = state.inAppNotificationsMigrated;
                bool isMigrationKnown = isMigrated;
                if (!isMigrated && _authService != null)
                {
                    // It may have been done on another device: opening the app with an expired token doesn't load the profile
                    isMigrationKnown = await _authService.RefreshProfileAsync();
                    isMigrated = _storeService.GetAppState().inAppNotificationsMigrated;
                }

                // Notifications first: the wallet read afterwards has their rewards
                var (unread, unreadError) = await _inAppNotificationService.GetUnreadAsync();
                var (profile, profileError) = isMigrated
                    ? await _gamificationService.GetGamificationProfileAsync(1, 100)
                    : await _gamificationService.GetGamificationProfileAsync(100, 100, CelebrationEventTypes);
                // Another account may have signed in while the requests were running
                if (profile == null || profileError != null || _storeService.GetAppState().userId != userId)
                {
                    return null;
                }

                if (profile.wallet != null)
                {
                    _storeService?.store?.Dispatch(AppActions.setWalletBalance.Invoke(
                        new AppActions.WalletPayload(profile.wallet.xp, profile.wallet.points)));
                }
                _storeService?.store?.Dispatch(AppActions.setBadges.Invoke(profile.badges ?? new string[0]));

                if (unread == null || unreadError != null || !isMigrationKnown)
                {
                    // Not known what was already told: everything stays unread for the next check
                    return null;
                }

                var pending = isMigrated
                    ? SkipAlreadyTold(userId, unread)
                    : await CleanUpEarlierNotificationsAsync(userId, unread, profile.recentEvents);
                var missions = pending.Where(n => n.type == InAppNotificationTypes.MissionCompleted).ToList();
                var quests = pending.Where(n => n.type == InAppNotificationTypes.QuestCompleted).ToList();
                var levelUps = pending.Where(n => n.type == InAppNotificationTypes.DimensionLevelUp).ToList();
                var badges = pending.Where(n => n.type == InAppNotificationTypes.BadgeEarned).ToList();

                Quest[] allQuests = null;
                if (levelUps.Count > 0)
                {
                    // The backend already raised the level: refresh the stored levels (gate, locks, "Tu nivel")
                    await DimensionLevels.RefreshAsync(_gamificationService, _storeService);
                }
                if (quests.Count + levelUps.Count > 0 && _questService != null)
                {
                    (allQuests, _) = await _questService.GetQuestsAsync();
                }

                // Individual activities first, then quest completion, then the level up it caused, then badges
                var results = new System.Collections.Generic.List<PendingRewardCelebration>();
                foreach (InAppNotification notification in missions)
                {
                    results.Add(await BuildMissionCelebrationAsync(notification, profile.recentWalletEntries));
                }
                foreach (InAppNotification notification in quests)
                {
                    results.Add(await BuildQuestCelebrationAsync(notification, profile.recentWalletEntries, allQuests));
                }
                results.AddRange(levelUps.Select(n => BuildLevelUpCelebration(n, allQuests)).Where(c => c != null));
                results.AddRange(await BuildBadgeCelebrationsAsync(badges, profile.recentWalletEntries));
                return results.Count > 0 ? results : null;
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[{GetType().Name}] CheckPendingGamificationRewardsAsync error: {ex.Message}");
                return null;
            }
            finally
            {
                _isCheckingRewards = false;
            }
        }

        /// <summary>
        /// Leaves out, and marks as read, what the user already knows: challenges (their reward is shown when the app completes
        /// them) and quests celebrated without their notification.
        /// </summary>
        private System.Collections.Generic.List<InAppNotification> SkipAlreadyTold(string userId, System.Collections.Generic.IEnumerable<InAppNotification> unread)
        {
            var told = unread.Where(n =>
                n.type == InAppNotificationTypes.ChallengeCompleted ||
                n.type == InAppNotificationTypes.ChallengeFailed ||
                (n.type == InAppNotificationTypes.QuestCompleted && CelebrationHistory.IsQuestCelebrated(userId, n.Get("questId"), n.Get("questCode")))).ToList();
            if (told.Count > 0)
            {
                _ = MarkNotificationsReadAsync(told.Select(n => n.id).ToArray());
            }
            return unread.Except(told).ToList();
        }

        /// <summary>
        /// Once per account: the backend was creating notifications while earlier versions, which never marked them, told the
        /// user the same things. Marks everything as read except the failures and the celebrations those versions had not shown yet.
        /// </summary>
        private async System.Threading.Tasks.Task<System.Collections.Generic.List<InAppNotification>> CleanUpEarlierNotificationsAsync(string userId, InAppNotification[] unread, UserEvent[] recentEvents)
        {
            System.DateTime now = System.DateTime.UtcNow;
            // Failures stay unread: MissionFailureService knows which ones were told
            var pending = unread.Where(n => n.type == InAppNotificationTypes.MissionFailed ||
                ((n.type == InAppNotificationTypes.BadgeEarned || CelebrationEventTypes.Contains(n.type)) &&
                !(n.type == InAppNotificationTypes.QuestCompleted && CelebrationHistory.IsQuestCelebrated(userId, n.Get("questId"), n.Get("questCode"))) &&
                !CelebrationHistory.WasTold(userId, n, recentEvents, now))).ToList();
            if (unread.Length == 0)
            {
                RememberMigrated();
                return pending;
            }

            // One request for everything before the first pending one (also what didn't fit in the list), then the ones in between
            System.DateTime upTo = pending.Count > 0 ? pending[0].createdAt.AddMilliseconds(-1) : unread[unread.Length - 1].createdAt;
            bool cleaned = await _inAppNotificationService.MarkAllReadAsync(upTo);
            string[] inBetween = unread.Except(pending).Where(n => n.createdAt > upTo).Select(n => n.id).ToArray();
            if (inBetween.Length > 0)
            {
                _ = MarkNotificationsReadAsync(inBetween);
            }
            if (cleaned && _storeService.GetAppState().userId == userId)
            {
                RememberMigrated();
            }
            return pending;
        }

        /// <summary>Kept in the account settings, so no other device cleans up again what is really pending.</summary>
        private void RememberMigrated()
        {
            _storeService.store.Dispatch(AppActions.markInAppNotificationsMigrated.Invoke());
            // When it fails it stays pending and is sent when the app opens
            _ = _authService?.SyncSettingsAsync();
        }

        private async System.Threading.Tasks.Task<PendingRewardCelebration> BuildMissionCelebrationAsync(InAppNotification notification, WalletEntry[] walletEntries)
        {
            string code = notification.Get("missionCode");
            ContentReward progressReward = null;
            var (xp, points) = SumWalletEntries(walletEntries, "Mission", code);
            string title = null;
            if (!string.IsNullOrEmpty(code) && _missionService != null)
            {
                if (xp == 0 && points == 0)
                {
                    var (progress, _) = await _missionService.GetMissionProgressAsync(code);
                    progressReward = progress?.reward;
                }
                var (mission, _) = await _missionService.GetMissionAsync(code);
                title = mission?.title;
            }

            return new PendingRewardCelebration
            {
                NotificationId = notification.id,
                Reward = CompletionReward(xp, points, progressReward, 50),
                ContextTitle = "@UI:MISSION_REWARD_TITLE",
                ContextSubtitle = title,
                Code = code
            };
        }

        private async System.Threading.Tasks.Task<PendingRewardCelebration> BuildQuestCelebrationAsync(InAppNotification notification, WalletEntry[] walletEntries, Quest[] allQuests)
        {
            string code = notification.Get("questCode");
            string questId = notification.Get("questId");
            ContentReward progressReward = null;
            var (xp, points) = SumWalletEntries(walletEntries, "Quest", code);
            if (xp == 0 && points == 0 && !string.IsNullOrEmpty(code) && _questService != null)
            {
                var (progress, _) = await _questService.GetQuestProgressAsync(code);
                progressReward = progress?.reward;
            }

            var celebration = new PendingRewardCelebration
            {
                NotificationId = notification.id,
                Reward = CompletionReward(xp, points, progressReward, 100),
                ContextTitle = "@UI:QUEST_REWARD_TITLE",
                QuestId = questId,
                Code = code,
                IsQuest = true
            };
            if (allQuests != null)
            {
                celebration.ContextSubtitle = (FindQuest(allQuests, questId) ?? FindQuest(allQuests, code))?.GetDisplayName();
                // The next quest unlocked in sequence, or the dimension completed when it was the last one
                await ResolveQuestFollowUpAsync(celebration, allQuests);
            }
            return celebration;
        }

        /// <summary>What the wallet credited, else the reward in the progress, else the usual XP of that kind of content.</summary>
        private static ContentReward CompletionReward(int xp, int points, ContentReward progressReward, int defaultXp)
        {
            if (xp == 0 && points == 0)
            {
                xp = progressReward?.xp ?? 0;
                points = progressReward?.points ?? 0;
            }
            if (xp <= 0 && points <= 0)
            {
                xp = defaultXp;
            }
            return new ContentReward
            {
                xp = xp > 0 ? (int?)xp : null,
                points = points > 0 ? (int?)points : null
            };
        }

        /// <summary>Badge names come from /badges/me; when it fails the notifications stay unread for the next check.</summary>
        private async System.Threading.Tasks.Task<System.Collections.Generic.List<PendingRewardCelebration>> BuildBadgeCelebrationsAsync(
            System.Collections.Generic.List<InAppNotification> notifications, WalletEntry[] walletEntries)
        {
            var results = new System.Collections.Generic.List<PendingRewardCelebration>();
            if (notifications.Count == 0 || _badgeService == null)
            {
                return results;
            }

            var (response, error) = await _badgeService.GetMyBadgesAsync();
            if (response == null || error != null)
            {
                return results;
            }

            foreach (InAppNotification notification in notifications)
            {
                string code = notification.Get("badgeCode");
                if (string.IsNullOrEmpty(code))
                {
                    continue;
                }

                UserBadge badge = response.badges?.FirstOrDefault(b => b != null && b.code == code);
                var (xp, points) = SumWalletEntries(walletEntries, "Badge", code);
                results.Add(new PendingRewardCelebration
                {
                    NotificationId = notification.id,
                    Reward = new ContentReward
                    {
                        badgeId = code,
                        badgeName = string.IsNullOrEmpty(badge?.name) ? code : badge.name,
                        xp = xp > 0 ? (int?)xp : null,
                        points = points > 0 ? (int?)points : null
                    },
                    ContextTitle = "@UI:BADGE_EARNED_TITLE",
                    Code = code
                });
            }
            return results;
        }
    }

    public class PendingRewardCelebration
    {
        public ContentReward Reward { get; set; }
        public string ContextTitle { get; set; }
        /// <summary>Name of the completed quest or mission, shown under the title.</summary>
        public string ContextSubtitle { get; set; }
        /// <summary>The notification to mark as read when shown; empty for the completed active quest safety net.</summary>
        public string NotificationId { get; set; }
        public string QuestId { get; set; }
        public string Code { get; set; }
        public bool IsQuest { get; set; }
        public Quest UnlockedQuest { get; set; }
        /// <summary>Set when the backend raised the user's level in the quest's dimension (the quest completed that level).</summary>
        public DimensionLevelUp LevelUp { get; set; }
        /// <summary>Set when the quest was the last one left in its dimension (every level) and no other quest is offered.</summary>
        public string CompletedDimensionName { get; set; }
    }

    public class DimensionLevelUp
    {
        public string DimensionCode { get; set; }
        public string DimensionName { get; set; }
        /// <summary>The new level (ContentLevel).</summary>
        public string Level { get; set; }
    }
}
