using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Moq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

using Unity.AppUI.Navigation;
using Unity.AppUI.Navigation.Generated;

namespace eu.foodmission.platform.Tests
{
    [TestFixture]
    public class HomeScreenViewModelTests
    {
        private TestStoreService _storeService;
        private Mock<IAudioService> _mockAudioService;
        private Mock<INotificationService> _mockNotificationService;
        private Mock<ILegalService> _mockLegalService;
        private HomeScreenViewModel _vm;
        private FakeInAppNotificationService _inbox;

        [SetUp]
        public void SetUp()
        {
            _storeService = new TestStoreService();
            _inbox = new FakeInAppNotificationService();
            _mockAudioService = new Mock<IAudioService>();
            _mockNotificationService = new Mock<INotificationService>();
            _mockLegalService = new Mock<ILegalService>();

            _vm = new HomeScreenViewModel(
                _storeService,
                _mockAudioService.Object,
                _mockNotificationService.Object,
                _mockLegalService.Object
            );
        }

        [TearDown]
        public void TearDown()
        {
            _vm?.Dispose();
            _storeService?.Dispose();
            PlayerPrefs.DeleteKey("last_seen_gamif_ts_test-user");
            PlayerPrefs.DeleteKey("celebrated_gamif_ids_test-user");
            PlayerPrefs.DeleteKey("celebrated_quest_ids_test-user");
            PlayerPrefs.DeleteKey("celebrated_badges_test-user");
        }

        /// <summary>The profile for both reads (first one after an update and the usual one), with its events as unread notifications.</summary>
        private void SetupProfile(Mock<IGamificationService> gamification, GamificationProfileResponse profile)
        {
            gamification.Setup(g => g.GetGamificationProfileAsync(It.IsAny<int>(), It.IsAny<int>())).ReturnsAsync((profile, (ApiErrorResponse)null));
            gamification.Setup(g => g.GetGamificationProfileAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<IReadOnlyCollection<string>>())).ReturnsAsync((profile, (ApiErrorResponse)null));
            foreach (UserEvent evt in profile.recentEvents ?? new UserEvent[0])
            {
                _inbox.Add(evt.id, evt.eventType, evt.metadata ?? new JObject(), System.DateTime.Parse(evt.timestamp, null, System.Globalization.DateTimeStyles.RoundtripKind));
            }
        }

        [Test]
        public async Task CheckPendingLegalConsentAsync_ReturnsStatusFromService()
        {
            var expectedStatus = new LegalConsentStatus
            {
                mustAccept = true,
                documents = new[]
                {
                    new PendingLegalConsent
                    {
                        docType = LegalDocType.TermsOfService,
                        documentKey = "TERMS_OF_SERVICE:1.0:es",
                        accepted = false
                    }
                }
            };

            _mockLegalService.Setup(s => s.GetConsentStatusAsync(It.IsAny<string>()))
                .ReturnsAsync((expectedStatus, (ApiErrorResponse)null));

            var result = await _vm.CheckPendingLegalConsentAsync();

            Assert.IsNotNull(result);
            Assert.IsTrue(result.mustAccept);
            Assert.AreEqual(1, result.documents.Length);
            Assert.IsFalse(result.documents[0].accepted);
        }

        [Test]
        public async Task AcceptLegalConsentAsync_ReturnsTrueOnSuccess()
        {
            _mockLegalService.Setup(s => s.AcceptConsentAsync("TERMS_OF_SERVICE:1.0:es"))
                .ReturnsAsync((new AcceptLegalConsentResponse { accepted = true }, (ApiErrorResponse)null));

            bool success = await _vm.AcceptLegalConsentAsync("TERMS_OF_SERVICE:1.0:es");

            Assert.IsTrue(success);
        }

        [Test]
        public async Task GetPilotConsentFormAsync_LoadsFromCatalogService()
        {
            var mockCatalog = new Mock<ICatalogService>();
            var mockPilot = new Mock<IPilotSurveyService>();

            mockCatalog.Setup(c => c.GetConsentFormAsync("de", It.IsAny<string>()))
                .ReturnsAsync((new ConsentFormData { countryCode = "de", content = "# Pilot Consent MD" }, (ApiErrorResponse)null));

            _storeService.SetAppState(new AppState { userCountry = "de", lang = "de" });

            var vm = new HomeScreenViewModel(
                _storeService,
                _mockAudioService.Object,
                _mockNotificationService.Object,
                _mockLegalService.Object,
                mockPilot.Object,
                mockCatalog.Object
            );

            var (content, error) = await vm.GetPilotConsentFormAsync();
            Assert.IsNull(error);
            Assert.AreEqual("# Pilot Consent MD", content);
        }

        [Test]
        public async Task LoadActiveQuestAsync_WithoutQuestId_SetsHasActiveQuestFalse()
        {
            _storeService.SetAppState(new AppState { userCurrentQuestId = "" });

            await _vm.LoadActiveQuestAsync();

            Assert.IsFalse(_vm.HasActiveQuest);
            Assert.IsEmpty(_vm.CurrentQuestTitle);
            Assert.IsEmpty(_vm.CurrentQuestActivityStates);
        }

        [Test]
        public async Task LoadActiveQuestAsync_UsesCurrentQuestEndpoint_Only()
        {
            var mockQuestService = new Mock<IQuestService>();
            var mockGamification = new Mock<IGamificationService>();
            mockGamification.Setup(g => g.GetCurrentQuestAsync()).ReturnsAsync((new CurrentQuest
            {
                questId = "quest-1",
                questCode = "HEALTHY_BREAKFAST",
                name = "Healthy Breakfast",
                items = new[]
                {
                    new CurrentQuestItem { contentType = QuestContentType.Mission, contentCode = "M1", status = CurrentQuestItemStatus.InProgress, sortOrder = 3 },
                    new CurrentQuestItem { contentType = QuestContentType.Quiz, contentCode = "Q1", status = CurrentQuestItemStatus.Completed, sortOrder = 1 },
                    new CurrentQuestItem { contentType = QuestContentType.FoodFact, contentCode = "FF1.1.1", status = CurrentQuestItemStatus.Completed, sortOrder = 2 },
                },
            }, (ApiErrorResponse)null));
            _storeService.SetAppState(new AppState { userCurrentQuestId = "quest-1" });

            var vm = new HomeScreenViewModel(_storeService, _mockAudioService.Object, _mockNotificationService.Object, _mockLegalService.Object,
                questService: mockQuestService.Object, gamificationService: mockGamification.Object, inAppNotificationService: _inbox);

            await vm.LoadActiveQuestAsync();

            Assert.IsTrue(vm.HasActiveQuest);
            Assert.AreEqual("Healthy Breakfast", vm.CurrentQuestTitle);
            Assert.AreEqual("HEALTHY_BREAKFAST", vm.CurrentQuestCode);
            Assert.AreEqual("quest-1", vm.CurrentQuestId);
            CollectionAssert.AreEqual(new[] { true, true, false }, vm.CurrentQuestActivityStates);
            mockQuestService.Verify(q => q.GetQuestAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
            mockQuestService.Verify(q => q.GetQuestProgressAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
            vm.Dispose();
        }

        [Test]
        public async Task LoadActiveQuestAsync_QuickMealLogOnlyWhileAMealMissionRuns()
        {
            CurrentQuest current = null;
            var mockGamification = new Mock<IGamificationService>();
            mockGamification.Setup(g => g.GetCurrentQuestAsync()).ReturnsAsync(() => (current, (ApiErrorResponse)null));
            _storeService.SetAppState(new AppState { userCurrentQuestId = "quest-1" });
            var vm = new HomeScreenViewModel(_storeService, _mockAudioService.Object, _mockNotificationService.Object, _mockLegalService.Object,
                questService: new Mock<IQuestService>().Object, gamificationService: mockGamification.Object, inAppNotificationService: _inbox);

            // M.A1.3 is reported with meal logs; M.A5.5 is a manual Yes/No mission
            current = new CurrentQuest
            {
                questId = "quest-1",
                name = "Q",
                items = new[]
                {
                    new CurrentQuestItem { contentType = QuestContentType.Mission, contentCode = "M.A1.3", status = CurrentQuestItemStatus.InProgress, startedAt = System.DateTime.UtcNow },
                },
            };
            await vm.LoadActiveQuestAsync();
            Assert.IsFalse(vm.ShowQuickMealLog, "quick meal log switched off");

            QuickMealLogFeature.Enabled = true;
            try
            {
                await vm.LoadActiveQuestAsync();
            }
            finally
            {
                QuickMealLogFeature.Enabled = false;
            }
            Assert.IsTrue(vm.ShowQuickMealLog, "running meal mission");

            current = new CurrentQuest
            {
                questId = "quest-1",
                name = "Q",
                items = new[]
                {
                    new CurrentQuestItem { contentType = QuestContentType.Mission, contentCode = "M.A5.5", status = CurrentQuestItemStatus.InProgress, startedAt = System.DateTime.UtcNow },
                },
            };
            await vm.LoadActiveQuestAsync();
            Assert.IsTrue(vm.HasActiveQuest);
            Assert.IsFalse(vm.ShowQuickMealLog, "only a manual mission");

            current = null;
            await vm.LoadActiveQuestAsync();
            Assert.IsFalse(vm.ShowQuickMealLog, "no current quest");
            vm.Dispose();
        }

        [Test]
        public async Task LoadActiveQuestAsync_NoCurrentQuestOnServer_HasNoActiveQuest()
        {
            // e.g. the stored quest was removed from the catalog
            var mockGamification = new Mock<IGamificationService>();
            mockGamification.Setup(g => g.GetCurrentQuestAsync()).ReturnsAsync(((CurrentQuest)null, (ApiErrorResponse)null));
            _storeService.SetAppState(new AppState { userCurrentQuestId = "quest-gone" });

            var vm = new HomeScreenViewModel(_storeService, _mockAudioService.Object, _mockNotificationService.Object, _mockLegalService.Object,
                questService: new Mock<IQuestService>().Object, gamificationService: mockGamification.Object, inAppNotificationService: _inbox);

            await vm.LoadActiveQuestAsync();

            Assert.IsFalse(vm.HasActiveQuest);
            Assert.IsEmpty(vm.CurrentQuestActivityStates);
            vm.Dispose();
        }

        [Test]
        public async Task LoadActiveQuestAsync_Error_HasNoActiveQuest()
        {
            var mockGamification = new Mock<IGamificationService>();
            mockGamification.Setup(g => g.GetCurrentQuestAsync()).ReturnsAsync(((CurrentQuest)null, new ApiErrorResponse { statusCode = 500 }));
            _storeService.SetAppState(new AppState { userCurrentQuestId = "quest-1" });

            var vm = new HomeScreenViewModel(_storeService, _mockAudioService.Object, _mockNotificationService.Object, _mockLegalService.Object,
                questService: new Mock<IQuestService>().Object, gamificationService: mockGamification.Object, inAppNotificationService: _inbox);

            await vm.LoadActiveQuestAsync();

            Assert.IsFalse(vm.HasActiveQuest);
            vm.Dispose();
        }

        [Test]
        public void OpenCurrentQuest_RequestsNavigationToQuestDetail()
        {
            string requestedAction = null;
            _vm.NavigationRequested += (action, args) => requestedAction = action;

            _vm.SetCurrentQuestForTesting("Healthy Breakfast", "HEALTHY_BREAKFAST", "quest-1", new[] { true, false });
            _vm.OpenCurrentQuest();

            Assert.AreEqual(Unity.AppUI.Navigation.Generated.Actions.open_quest, requestedAction);
        }

        [Test]
        public void NavigateToQuests_RequestsNavigationToQuests()
        {
            string requestedAction = null;
            _vm.NavigationRequested += (action, args) => requestedAction = action;

            _vm.NavigateToQuests();

            Assert.AreEqual(Unity.AppUI.Navigation.Generated.Actions.go_to_quests, requestedAction);
        }

        [Test]
        public async Task CheckPendingGamificationRewardsAsync_WhenNoUserOrToken_ReturnsNull()
        {
            var mockGamification = new Mock<IGamificationService>();
            var vm = new HomeScreenViewModel(
                _storeService,
                _mockAudioService.Object,
                gamificationService: mockGamification.Object, inAppNotificationService: _inbox
            );

            _storeService.SetAppState(new AppState { userId = null, accessToken = null });

            var result = await vm.CheckPendingGamificationRewardsAsync();
            Assert.IsNull(result);
            mockGamification.VerifyNoOtherCalls();
        }

        [Test]
        public async Task CheckPendingGamificationRewardsAsync_WhenMissionCompleted_ReturnsCelebration()
        {
            var mockGamification = new Mock<IGamificationService>();
            var profile = new GamificationProfileResponse
            {
                userId = "test-user",
                recentEvents = new[]
                {
                    new UserEvent
                    {
                        id = "ev-mission-1",
                        eventType = "MISSION_COMPLETED",
                        timestamp = "2026-09-23T10:05:00Z",
                        metadata = JObject.FromObject(new { missionCode = "M.B1.1" })
                    }
                },
                recentWalletEntries = new[]
                {
                    new WalletEntry
                    {
                        id = "w-1",
                        currency = "XP",
                        amount = 50,
                        reason = "Mission M.B1.1 completed"
                    },
                    new WalletEntry
                    {
                        id = "w-2",
                        currency = "POINTS",
                        amount = 10,
                        reason = "Mission M.B1.1 completed"
                    }
                }
            };

            SetupProfile(mockGamification, profile);

            _storeService.SetAppState(new AppState { userId = "test-user", accessToken = "token-123", inAppNotificationsMigrated = true });

            var vm = new HomeScreenViewModel(
                _storeService,
                _mockAudioService.Object,
                gamificationService: mockGamification.Object, inAppNotificationService: _inbox
            );

            var result = await vm.CheckPendingGamificationRewardsAsync();

            Assert.IsNotNull(result);
            Assert.AreEqual(1, result.Count);
            Assert.AreEqual("@UI:MISSION_REWARD_TITLE", result[0].ContextTitle);
            Assert.AreEqual(50, result[0].Reward.xp);
            Assert.AreEqual(10, result[0].Reward.points);
            Assert.AreEqual("M.B1.1", result[0].Code);
            Assert.IsFalse(result[0].IsQuest);
        }

        [Test]
        public async Task CheckPendingGamificationRewardsAsync_WhenMissionCompleted_SubtitleIsTheMissionTitle()
        {
            var mockGamification = new Mock<IGamificationService>();
            var mockMissions = new Mock<IMissionService>();
            mockMissions.Setup(m => m.GetMissionAsync("M.B1.1", null))
                .ReturnsAsync((new Mission { code = "M.B1.1", title = "Eat more legumes" }, (ApiErrorResponse)null));
            SetupProfile(mockGamification, new GamificationProfileResponse
                {
                    userId = "test-user",
                    recentEvents = new[]
                    {
                        new UserEvent
                        {
                            id = "ev-mission-1",
                            eventType = "MISSION_COMPLETED",
                            timestamp = "2026-09-23T10:05:00Z",
                            metadata = JObject.FromObject(new { missionCode = "M.B1.1" })
                        }
                    }
                });
            _storeService.SetAppState(new AppState { userId = "test-user", accessToken = "token-123", inAppNotificationsMigrated = true });
            var vm = new HomeScreenViewModel(_storeService, _mockAudioService.Object, missionService: mockMissions.Object, gamificationService: mockGamification.Object, inAppNotificationService: _inbox);

            var result = await vm.CheckPendingGamificationRewardsAsync();

            Assert.AreEqual("Eat more legumes", result?.Single().ContextSubtitle);
        }

        [Test]
        public async Task CheckPendingGamificationRewardsAsync_WhenChainedEvents_OrdersActivitiesBeforeQuest()
        {
            var mockGamification = new Mock<IGamificationService>();
            var profile = new GamificationProfileResponse
            {
                userId = "test-user",
                recentEvents = new[]
                {
                    new UserEvent
                    {
                        id = "ev-quest",
                        eventType = "QUEST_COMPLETED",
                        timestamp = "2026-09-23T10:05:02Z",
                        metadata = JObject.FromObject(new { questCode = "QUEST.1" })
                    },
                    new UserEvent
                    {
                        id = "ev-mission",
                        eventType = "MISSION_COMPLETED",
                        timestamp = "2026-09-23T10:05:00Z",
                        metadata = JObject.FromObject(new { missionCode = "M.1" })
                    },
                    new UserEvent
                    {
                        id = "ev-challenge",
                        eventType = "CHALLENGE_COMPLETED",
                        timestamp = "2026-09-23T10:05:01Z",
                        metadata = JObject.FromObject(new { challengeCode = "CH.1" })
                    }
                }
            };

            SetupProfile(mockGamification, profile);

            _storeService.SetAppState(new AppState { userId = "test-user", accessToken = "token-123", inAppNotificationsMigrated = true });

            var vm = new HomeScreenViewModel(
                _storeService,
                _mockAudioService.Object,
                gamificationService: mockGamification.Object, inAppNotificationService: _inbox
            );

            var result = await vm.CheckPendingGamificationRewardsAsync();

            Assert.IsNotNull(result);
            // Challenge events are no longer tracked via gamification events (now handled directly via PATCH progress)
            Assert.AreEqual(2, result.Count);
            // First is Mission
            Assert.IsFalse(result[0].IsQuest);
            Assert.AreEqual("@UI:MISSION_REWARD_TITLE", result[0].ContextTitle);
            // Second is Quest
            Assert.IsTrue(result[1].IsQuest);
            Assert.AreEqual("@UI:QUEST_REWARD_TITLE", result[1].ContextTitle);
        }

        [Test]
        public async Task CheckPendingGamificationRewardsAsync_WhenAlreadyCelebrated_PreventsDuplicate()
        {
            var mockGamification = new Mock<IGamificationService>();
            var profile = new GamificationProfileResponse
            {
                userId = "test-user",
                recentEvents = new[]
                {
                    new UserEvent
                    {
                        id = "ev-mission-dup",
                        eventType = "MISSION_COMPLETED",
                        timestamp = "2026-09-23T10:05:00Z",
                        metadata = JObject.FromObject(new { missionCode = "M.1" })
                    }
                }
            };

            SetupProfile(mockGamification, profile);

            _storeService.SetAppState(new AppState { userId = "test-user", accessToken = "token-123", inAppNotificationsMigrated = true });

            var vm = new HomeScreenViewModel(
                _storeService,
                _mockAudioService.Object,
                gamificationService: mockGamification.Object, inAppNotificationService: _inbox
            );

            // First call -> celebrates
            var firstResult = await vm.CheckPendingGamificationRewardsAsync();
            Assert.IsNotNull(firstResult);
            Assert.AreEqual(1, firstResult.Count);
            await vm.MarkCelebrationShownAsync(firstResult[0]);

            // Second call -> ID is in celebratedIds, must return null (no duplicate!)
            var secondResult = await vm.CheckPendingGamificationRewardsAsync();
            Assert.IsNull(secondResult);
        }

        [Test]
        public async Task CheckPendingGamificationRewardsAsync_NotMarkedUntilShown_IsReturnedAgain()
        {
            var mockGamification = new Mock<IGamificationService>();
            SetupProfile(mockGamification, new GamificationProfileResponse
            {
                userId = "test-user",
                recentEvents = new[]
                {
                    new UserEvent
                    {
                        id = "ev-mission-left",
                        eventType = "MISSION_COMPLETED",
                        timestamp = "2026-09-23T10:05:00Z",
                        metadata = JObject.FromObject(new { missionCode = "M.1" })
                    }
                }
            });
            _storeService.SetAppState(new AppState { userId = "test-user", accessToken = "token-123", inAppNotificationsMigrated = true });
            var vm = new HomeScreenViewModel(_storeService, _mockAudioService.Object, gamificationService: mockGamification.Object, inAppNotificationService: _inbox);

            Assert.IsNotNull(await vm.CheckPendingGamificationRewardsAsync());
            // The user left Home before the celebration was shown: it must come back
            var again = await vm.CheckPendingGamificationRewardsAsync();

            Assert.IsNotNull(again);
            Assert.AreEqual("ev-mission-left", again[0].NotificationId);
            CollectionAssert.IsEmpty(_inbox.Read);
        }

        [Test]
        public void NavigateToQuickMealLog_RequestsQuickMealLogNavigation()
        {
            string requestedAction = null;
            _vm.NavigationRequested += (action, args) => requestedAction = action;

            _vm.NavigateToQuickMealLog();

            Assert.AreEqual(Unity.AppUI.Navigation.Generated.Actions.open_quick_meal_log, requestedAction);
        }

        [Test]
        public void OpenCurrentQuest_WhenActiveQuestPresent_RequestsOpenQuestNavigation()
        {
            _vm.SetCurrentQuestForTesting("Title", "Q.1", "q-1", new[] { true, false });
            string requestedAction = null;
            _vm.NavigationRequested += (action, args) => requestedAction = action;

            _vm.OpenCurrentQuest();

            Assert.AreEqual(Unity.AppUI.Navigation.Generated.Actions.open_quest, requestedAction);
        }

        [Test]
        public void GetPendingOnboardingType_WhenProfileSkippedAndNotCompleted_ReturnsProfile()
        {
            _storeService.SetAppState(new AppState
            {
                hasCompletedExtendedProfile = false,
                hasSkippedExtendedProfile = true,
                userOnboardingSurvey = new OnboardingSurveyData()
            });

            var result = _vm.GetPendingOnboardingType();

            Assert.AreEqual(PendingOnboardingType.Profile, result);
        }

        [Test]
        public void GetPendingOnboardingType_WhenProfileAndGoalsDoneAndSurveyNotAnswered_ReturnsSurvey()
        {
            _storeService.SetAppState(new AppState
            {
                hasCompletedExtendedProfile = true,
                hasSkippedExtendedProfile = false,
                userOnboardingSurvey = new OnboardingSurveyData(),
                userGoals = new[] { TopicCode.ReducingMeatConsumption }
            });

            var result = _vm.GetPendingOnboardingType();

            Assert.AreEqual(PendingOnboardingType.Survey, result);
        }

        [Test]
        public void GetPendingOnboardingType_WhenBothCompleted_ReturnsNone()
        {
            _storeService.SetAppState(new AppState
            {
                hasCompletedExtendedProfile = true,
                hasSkippedExtendedProfile = false,
                userOnboardingSurvey = OnboardingSurveyData.Of(("weeklyMeatConsumption", "ZERO_TO_FOUR")),
                userGoals = new[] { TopicCode.ReducingMeatConsumption }
            });

            var result = _vm.GetPendingOnboardingType();

            Assert.AreEqual(PendingOnboardingType.None, result);
        }

        [Test]
        public void GetPendingOnboardingType_WhenProfileNotCompleted_ReturnsProfile()
        {
            _storeService.SetAppState(new AppState
            {
                hasCompletedExtendedProfile = false,
                hasSkippedExtendedProfile = false,
                userOnboardingSurvey = new OnboardingSurveyData()
            });

            var result = _vm.GetPendingOnboardingType();

            Assert.AreEqual(PendingOnboardingType.Profile, result);
        }

        [Test]
        public void GetPendingOnboardingType_WhenProfileAndSurveyDoneButNoGoals_ReturnsNone()
        {
            _storeService.SetAppState(new AppState
            {
                hasCompletedExtendedProfile = true,
                hasSkippedExtendedProfile = false,
                userOnboardingSurvey = OnboardingSurveyData.Of(("weeklyMeatConsumption", "ZERO_TO_FOUR")),
                userGoals = null
            });

            var result = _vm.GetPendingOnboardingType();

            Assert.AreEqual(PendingOnboardingType.None, result, "skipped goals are not reminded (issue #31)");
        }

        [Test]
        public void GetPendingOnboardingType_WhenProfileAndSurveyDoneAndGoalsEmpty_ReturnsNone()
        {
            _storeService.SetAppState(new AppState
            {
                hasCompletedExtendedProfile = true,
                hasSkippedExtendedProfile = false,
                userOnboardingSurvey = OnboardingSurveyData.Of(("weeklyMeatConsumption", "ZERO_TO_FOUR")),
                userGoals = System.Array.Empty<string>()
            });

            var result = _vm.GetPendingOnboardingType();

            Assert.AreEqual(PendingOnboardingType.None, result, "skipped goals are not reminded (issue #31)");
        }

        [Test]
        public void NavigateToOnboardingSurvey_RaisesNavigationWithFromHome()
        {
            string requestedAction = null;
            Unity.AppUI.Navigation.Argument[] requestedArgs = null;
            _vm.NavigationRequested += (action, args) =>
            {
                requestedAction = action;
                requestedArgs = args;
            };

            _vm.NavigateToOnboardingSurvey();

            Assert.AreEqual(Unity.AppUI.Navigation.Generated.Actions.onboardingprofile_to_onboarding_survey, requestedAction);
            Assert.IsNotNull(requestedArgs);
            Assert.AreEqual(1, requestedArgs.Length);
            Assert.AreEqual("fromHome", requestedArgs[0].name);
            Assert.AreEqual("true", requestedArgs[0].value?.ToString());
        }

        [Test]
        public void NavigateToOnboardingGoals_RaisesNavigationWithFromHomeTrue()
        {
            string requestedAction = null;
            Unity.AppUI.Navigation.Argument[] requestedArgs = null;
            _vm.NavigationRequested += (action, args) =>
            {
                requestedAction = action;
                requestedArgs = args;
            };

            _vm.NavigateToOnboardingGoals();

            Assert.AreEqual(Unity.AppUI.Navigation.Generated.Actions.go_to_onboarding_goals, requestedAction);
            Assert.IsNotNull(requestedArgs);
            Assert.AreEqual(2, requestedArgs.Length);
            Assert.IsTrue(requestedArgs.Any(a => a.name == "fromHome" && a.value?.ToString() == "true"));
            Assert.IsTrue(requestedArgs.Any(a => a.name == "fromEditProfile" && a.value?.ToString() == "false"));
        }

        [Test]
        public void NavigateToFoodComparison_RaisesNavigationToGoToFoodComparison_WithArgs()
        {
            string requestedAction = null;
            Unity.AppUI.Navigation.Argument[] requestedArgs = null;
            _vm.NavigationRequested += (action, args) =>
            {
                requestedAction = action;
                requestedArgs = args;
            };

            _vm.NavigateToFoodComparison(mode: "sample", source: "sample");

            Assert.AreEqual(Unity.AppUI.Navigation.Generated.Actions.go_to_food_comparison, requestedAction);
            Assert.IsNotNull(requestedArgs);
            Assert.IsTrue(requestedArgs.Any(a => a.name == "challengeCode" && a.value?.ToString() == "CH.B1.1"));
            Assert.IsTrue(requestedArgs.Any(a => a.name == "mode" && a.value?.ToString() == "sample"));
            Assert.IsTrue(requestedArgs.Any(a => a.name == "source" && a.value?.ToString() == "sample"));
        }

        [Test]
        public async Task CheckPendingGamificationRewardsAsync_WhenQuestCompleted_ResolvesNextUnlockedQuest()
        {
            var mockGamification = new Mock<IGamificationService>();
            var mockQuest = new Mock<IQuestService>();
            var questProgression = new QuestProgressionService();

            var q1 = new Quest { id = "q1", code = "QUEST.HEALTH.BEGINNER.1", title = "Health Quest 1", dimensionId = "HEALTH", level = "BEGINNER" };
            var q2 = new Quest { id = "q2", code = "QUEST.HEALTH.BEGINNER.2", title = "Health Quest 2", dimensionId = "HEALTH", level = "BEGINNER" };
            var allQuests = new[] { q1, q2 };

            mockQuest.Setup(q => q.GetQuestsAsync(null, null, null))
                .ReturnsAsync((allQuests, (ApiErrorResponse)null));

            var profile = new GamificationProfileResponse
            {
                userId = "test-user",
                recentEvents = new[]
                {
                    new UserEvent
                    {
                        id = "ev-quest-1",
                        eventType = "QUEST_COMPLETED",
                        timestamp = "2026-09-23T10:05:00Z",
                        metadata = JObject.FromObject(new { questCode = "QUEST.HEALTH.BEGINNER.1" })
                    }
                }
            };

            SetupProfile(mockGamification, profile);

            _storeService.SetAppState(new AppState { userId = "test-user", accessToken = "token-123", inAppNotificationsMigrated = true });

            var vm = new HomeScreenViewModel(
                _storeService,
                _mockAudioService.Object,
                questService: mockQuest.Object,
                gamificationService: mockGamification.Object, inAppNotificationService: _inbox,
                questProgressionService: questProgression
            );

            var result = await vm.CheckPendingGamificationRewardsAsync();

            Assert.IsNotNull(result);
            Assert.AreEqual(1, result.Count);
            Assert.IsTrue(result[0].IsQuest);
            Assert.IsNotNull(result[0].UnlockedQuest);
            Assert.AreEqual("QUEST.HEALTH.BEGINNER.2", result[0].UnlockedQuest.code);
            Assert.AreEqual("Health Quest 2", result[0].UnlockedQuest.title);
            Assert.AreEqual("Health Quest 1", result[0].ContextSubtitle);
        }

        [Test]
        public async Task CheckPendingGamificationRewardsAsync_WhenLastQuestCompleted_UnlockedQuestIsNull()
        {
            var mockGamification = new Mock<IGamificationService>();
            var mockQuest = new Mock<IQuestService>();
            var questProgression = new QuestProgressionService();

            var q1 = new Quest { id = "q1", code = "QUEST.HEALTH.ADVANCED.10", title = "Last Health Quest", dimensionId = "HEALTH", level = "ADVANCED" };
            var allQuests = new[] { q1 };

            mockQuest.Setup(q => q.GetQuestsAsync(null, null, null))
                .ReturnsAsync((allQuests, (ApiErrorResponse)null));

            var profile = new GamificationProfileResponse
            {
                userId = "test-user",
                recentEvents = new[]
                {
                    new UserEvent
                    {
                        id = "ev-quest-last",
                        eventType = "QUEST_COMPLETED",
                        timestamp = "2026-09-23T10:05:00Z",
                        metadata = JObject.FromObject(new { questCode = "QUEST.HEALTH.ADVANCED.10" })
                    }
                }
            };

            SetupProfile(mockGamification, profile);

            _storeService.SetAppState(new AppState { userId = "test-user", accessToken = "token-123", inAppNotificationsMigrated = true });

            var vm = new HomeScreenViewModel(
                _storeService,
                _mockAudioService.Object,
                questService: mockQuest.Object,
                gamificationService: mockGamification.Object, inAppNotificationService: _inbox,
                questProgressionService: questProgression
            );

            var result = await vm.CheckPendingGamificationRewardsAsync();

            Assert.IsNotNull(result);
            Assert.AreEqual(1, result.Count);
            Assert.IsTrue(result[0].IsQuest);
            Assert.IsNull(result[0].UnlockedQuest);
        }

        [Test]
        public async Task CheckMissionNudgeAsync_ReturnsServiceNudge()
        {
            var nudge = MissionNudge.ForStalledMission("M.B1.4", "Swap", MissionInteractionCatalog.QuickMealLog);
            var service = new Mock<IMissionNudgeService>();
            service.Setup(s => s.GetNudgeAsync()).ReturnsAsync(nudge);
            var vm = new HomeScreenViewModel(_storeService, _mockAudioService.Object, _mockNotificationService.Object, _mockLegalService.Object,
                missionNudgeService: service.Object);

            Assert.AreSame(nudge, await vm.CheckMissionNudgeAsync());
            vm.Dispose();
        }

        [Test]
        public void MarkNudgeShown_And_MarkDailyFoodFactShown_ForwardToServices()
        {
            var nudge = MissionNudge.ForMissingDays(3);
            var nudges = new Mock<IMissionNudgeService>();
            var facts = new Mock<IDailyFoodFactService>();
            var vm = new HomeScreenViewModel(_storeService, _mockAudioService.Object, _mockNotificationService.Object, _mockLegalService.Object,
                missionNudgeService: nudges.Object, dailyFoodFactService: facts.Object);

            vm.MarkNudgeShown(nudge);
            vm.MarkDailyFoodFactShown("FF1");

            nudges.Verify(s => s.MarkShown(nudge), Times.Once);
            facts.Verify(s => s.MarkShown("FF1"), Times.Once);
            vm.Dispose();
        }

        [Test]
        public void OpenCheckIn_And_OpenMissionModule_Navigate()
        {
            string action = null;
            Argument[] args = null;
            _vm.NavigationRequested += (a, ar) => { action = a; args = ar; };

            _vm.OpenCheckIn();
            Assert.AreEqual(Actions.open_mission_checkin, action);
            Assert.AreEqual(0, args.Length);

            _vm.OpenMissionModule(MissionInteractionCatalog.QuickMealLog);
            Assert.AreEqual(Actions.go_to_meallog, action, "quick meal log switched off: full meal log");

            QuickMealLogFeature.Enabled = true;
            try
            {
                _vm.OpenMissionModule(MissionInteractionCatalog.QuickMealLog);
            }
            finally
            {
                QuickMealLogFeature.Enabled = false;
            }
            Assert.AreEqual(Actions.open_quick_meal_log, action);
        }

        // ── Completed quests that were never celebrated (2026-10-01) ─────────────────

        private static UserEvent QuestCompletedEvent(string id, string questId, string timestamp) => new UserEvent
        {
            id = id,
            eventType = "QUEST_COMPLETED",
            timestamp = timestamp,
            metadata = JObject.FromObject(new { questId, questCode = "QUEST.A.BEGINNER.1" })
        };

        private static Quest[] TwoQuests() => new[]
        {
            new Quest { id = "q1", code = "QUEST.A.BEGINNER.1", level = QuestLevel.Beginner, dimensionId = "A" },
            new Quest { id = "q2", code = "QUEST.A.BEGINNER.2", level = QuestLevel.Beginner, dimensionId = "A" }
        };

        [Test]
        public async Task CheckPendingGamificationRewardsAsync_WhenProcessingFails_DoesNotLoseTheEventsForTheNextCheck()
        {
            var mockGamification = new Mock<IGamificationService>();
            var mockQuests = new Mock<IQuestService>();
            SetupProfile(mockGamification, new GamificationProfileResponse
            {
                userId = "test-user",
                recentEvents = new[]
                {
                    new UserEvent { id = "ev-session", eventType = "APP_SESSION_OPENED", timestamp = "2026-10-01T16:32:54.495Z" },
                    QuestCompletedEvent("ev-quest", "q1", "2026-10-01T16:06:05.533Z")
                }
            });
            mockQuests.SetupSequence(q => q.GetQuestsAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .ThrowsAsync(new System.Exception("network"))
                .ReturnsAsync((TwoQuests(), (ApiErrorResponse)null));
            mockQuests.Setup(q => q.GetQuestProgressAsync(It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync(((QuestProgress)null, (ApiErrorResponse)null));
            _storeService.SetAppState(new AppState { userId = "test-user", accessToken = "token-123", inAppNotificationsMigrated = true });
            var vm = new HomeScreenViewModel(_storeService, _mockAudioService.Object, questService: mockQuests.Object, gamificationService: mockGamification.Object, inAppNotificationService: _inbox);

            UnityEngine.TestTools.LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("network"));
            Assert.IsNull(await vm.CheckPendingGamificationRewardsAsync());
            var result = await vm.CheckPendingGamificationRewardsAsync();

            Assert.IsNotNull(result);
            Assert.AreEqual(1, result.Count);
            Assert.IsTrue(result[0].IsQuest);
            Assert.AreEqual("q2", result[0].UnlockedQuest?.id);
        }

        [Test]
        public async Task CheckPendingGamificationRewardsAsync_QuestCompletedForCurrentQuest_ClearsCurrentQuestWhenShown()
        {
            var mockGamification = new Mock<IGamificationService>();
            var mockQuests = new Mock<IQuestService>();
            var mockAuth = new Mock<IAuthService>();
            SetupProfile(mockGamification, new GamificationProfileResponse
            {
                userId = "test-user",
                recentEvents = new[] { QuestCompletedEvent("ev-quest", "q1", "2026-10-01T16:06:05.533Z") }
            });
            mockQuests.Setup(q => q.GetQuestsAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync((TwoQuests(), (ApiErrorResponse)null));
            mockQuests.Setup(q => q.GetQuestProgressAsync(It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync(((QuestProgress)null, (ApiErrorResponse)null));
            mockAuth.Setup(a => a.UpdateProfileAsync(It.IsAny<ProfileUpdateRequest>())).ReturnsAsync((true, (ApiErrorResponse)null));
            _storeService.SetAppState(new AppState { userId = "test-user", accessToken = "token-123", inAppNotificationsMigrated = true, userCurrentQuestId = "q1" });
            var vm = new HomeScreenViewModel(_storeService, _mockAudioService.Object, questService: mockQuests.Object, gamificationService: mockGamification.Object, inAppNotificationService: _inbox, authService: mockAuth.Object);

            var result = await vm.CheckPendingGamificationRewardsAsync();
            Assert.AreEqual("q1", _storeService.GetAppState().userCurrentQuestId, "nothing changes until the celebration is shown");
            mockAuth.Verify(a => a.UpdateProfileAsync(It.IsAny<ProfileUpdateRequest>()), Times.Never);
            Assert.AreEqual("q1", result[0].QuestId);

            await vm.MarkCelebrationShownAsync(result[0]);

            Assert.IsTrue(string.IsNullOrEmpty(_storeService.GetAppState().userCurrentQuestId));
            mockAuth.Verify(a => a.UpdateProfileAsync(It.Is<ProfileUpdateRequest>(r => r.clearCurrentQuest)), Times.Once);
        }

        [Test]
        public async Task CheckCompletedActiveQuestAsync_ActiveQuestAlreadyCompleted_CelebratesClearsAndOffersNext()
        {
            var mockQuests = new Mock<IQuestService>();
            var mockAuth = new Mock<IAuthService>();
            var mockGamification = new Mock<IGamificationService>();
            mockQuests.Setup(q => q.GetQuestProgressAsync("q1", It.IsAny<string>())).ReturnsAsync((new QuestProgress
            {
                questId = "q1",
                questCode = "QUEST.A.BEGINNER.1",
                questTitle = "Quest A",
                completed = true,
                progress = 100,
                reward = new ContentReward { xp = 30, points = 30 }
            }, (ApiErrorResponse)null));
            mockQuests.Setup(q => q.GetQuestsAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync((TwoQuests(), (ApiErrorResponse)null));
            mockAuth.Setup(a => a.UpdateProfileAsync(It.IsAny<ProfileUpdateRequest>())).ReturnsAsync((true, (ApiErrorResponse)null));
            _storeService.SetAppState(new AppState { userId = "test-user", accessToken = "token-123", inAppNotificationsMigrated = true, userCurrentQuestId = "q1" });
            var vm = new HomeScreenViewModel(_storeService, _mockAudioService.Object, questService: mockQuests.Object, gamificationService: mockGamification.Object, inAppNotificationService: _inbox, authService: mockAuth.Object);

            PendingRewardCelebration celebration = await vm.CheckCompletedActiveQuestAsync();

            Assert.IsNotNull(celebration);
            Assert.IsTrue(celebration.IsQuest);
            Assert.AreEqual(30, celebration.Reward.xp);
            Assert.AreEqual("Quest A", celebration.ContextSubtitle, "questTitle when the listed quest has no name");
            Assert.AreEqual("q2", celebration.UnlockedQuest?.id);
            Assert.AreEqual("q1", _storeService.GetAppState().userCurrentQuestId, "cleared only when shown");

            await vm.MarkCelebrationShownAsync(celebration);

            Assert.IsTrue(string.IsNullOrEmpty(_storeService.GetAppState().userCurrentQuestId));
            mockAuth.Verify(a => a.UpdateProfileAsync(It.Is<ProfileUpdateRequest>(r => r.clearCurrentQuest)), Times.Once);

            // The QUEST_COMPLETED event showing up later must not celebrate the same quest again
            SetupProfile(mockGamification, new GamificationProfileResponse
            {
                userId = "test-user",
                recentEvents = new[] { QuestCompletedEvent("ev-quest", "q1", "2026-10-01T16:06:05.533Z") }
            });
            Assert.IsNull(await vm.CheckPendingGamificationRewardsAsync());
        }

        [Test]
        public async Task CheckCompletedActiveQuestAsync_ActiveQuestInProgress_DoesNothing()
        {
            var mockQuests = new Mock<IQuestService>();
            var mockAuth = new Mock<IAuthService>();
            mockQuests.Setup(q => q.GetQuestProgressAsync("q1", It.IsAny<string>())).ReturnsAsync((new QuestProgress { questId = "q1", completed = false, progress = 50 }, (ApiErrorResponse)null));
            _storeService.SetAppState(new AppState { userId = "test-user", accessToken = "token-123", inAppNotificationsMigrated = true, userCurrentQuestId = "q1" });
            var vm = new HomeScreenViewModel(_storeService, _mockAudioService.Object, questService: mockQuests.Object, authService: mockAuth.Object);

            Assert.IsNull(await vm.CheckCompletedActiveQuestAsync());
            Assert.AreEqual("q1", _storeService.GetAppState().userCurrentQuestId);
            mockAuth.Verify(a => a.UpdateProfileAsync(It.IsAny<ProfileUpdateRequest>()), Times.Never);
        }

        [Test]
        public void ProfileUpdateRequest_ClearCurrentQuest_SendsExplicitNull()
        {
            string json = new ProfileUpdateRequest { clearCurrentQuest = true }.ToJson();

            Assert.IsTrue(JObject.Parse(json).TryGetValue("currentQuestId", out JToken value));
            Assert.AreEqual(JTokenType.Null, value.Type);
            Assert.IsFalse(json.Contains("clearCurrentQuest"));
        }

        private static UserBadgesResponse BadgesResponse(params UserBadge[] badges)
        {
            return new UserBadgesResponse { badges = badges, earnedCount = badges.Length, totalCount = 10 };
        }

        private HomeScreenViewModel CreateVmWithBadges(Mock<IGamificationService> gamification, Mock<IBadgeService> badges)
        {
            _storeService.SetAppState(new AppState { userId = "test-user", accessToken = "token-123", inAppNotificationsMigrated = true });
            return new HomeScreenViewModel(
                _storeService,
                _mockAudioService.Object,
                gamificationService: gamification.Object, inAppNotificationService: _inbox,
                badgeService: badges.Object
            );
        }

        [Test]
        public async Task CheckPendingGamificationRewardsAsync_WhenNewBadge_ReturnsBadgeCelebrationWithWalletReward()
        {
            var gamification = new Mock<IGamificationService>();
            SetupProfile(gamification, new GamificationProfileResponse
                {
                    userId = "test-user",
                    badges = new[] { "FIRST_STEP", "CHEF" },
                    recentEvents = new UserEvent[0],
                    recentWalletEntries = new[]
                    {
                        new WalletEntry { id = "w-1", currency = "XP", amount = 30, reason = "Badge CHEF completed" },
                        new WalletEntry { id = "w-2", currency = "POINTS", amount = 5, reason = "Badge CHEF completed" },
                        new WalletEntry { id = "w-3", currency = "XP", amount = 99, reason = "Mission M.B1.1 completed" }
                    }
                });

            var badges = new Mock<IBadgeService>();
            badges.Setup(b => b.GetMyBadgesAsync())
                .ReturnsAsync((BadgesResponse(new UserBadge { code = "CHEF", name = "Chef", earned = true }), (ApiErrorResponse)null));

            _inbox.Add("n-CHEF", "BADGE_EARNED", new { badgeCode = "CHEF" });
            var vm = CreateVmWithBadges(gamification, badges);

            var result = await vm.CheckPendingGamificationRewardsAsync();

            Assert.IsNotNull(result);
            Assert.AreEqual(1, result.Count);
            Assert.AreEqual("n-CHEF", result[0].NotificationId);
            Assert.AreEqual("@UI:BADGE_EARNED_TITLE", result[0].ContextTitle);
            Assert.AreEqual("CHEF", result[0].Code);
            Assert.AreEqual("CHEF", result[0].Reward.badgeId);
            Assert.AreEqual("Chef", result[0].Reward.badgeName);
            Assert.AreEqual(30, result[0].Reward.xp);
            Assert.AreEqual(5, result[0].Reward.points);
            CollectionAssert.AreEqual(new[] { "FIRST_STEP", "CHEF" }, _storeService.GetAppState().userBadges);
        }

        [Test]
        public async Task CheckPendingGamificationRewardsAsync_WhenNewBadgeWithoutWallet_HasNoXpFallback()
        {
            var gamification = new Mock<IGamificationService>();
            SetupProfile(gamification, new GamificationProfileResponse
                {
                    userId = "test-user",
                    badges = new[] { "STYLISH" },
                    recentEvents = new UserEvent[0],
                    recentWalletEntries = new WalletEntry[0]
                });

            var badges = new Mock<IBadgeService>();
            badges.Setup(b => b.GetMyBadgesAsync())
                .ReturnsAsync((BadgesResponse(new UserBadge { code = "STYLISH", name = "Stylish", earned = true }), (ApiErrorResponse)null));

            _inbox.Add("n-STYLISH", "BADGE_EARNED", new { badgeCode = "STYLISH" });
            var vm = CreateVmWithBadges(gamification, badges);

            var result = await vm.CheckPendingGamificationRewardsAsync();

            Assert.AreEqual(1, result.Count);
            Assert.IsNull(result[0].Reward.xp);
            Assert.IsNull(result[0].Reward.points);
        }

        [Test]
        public async Task CheckPendingGamificationRewardsAsync_WhenMissionAndBadge_OrdersBadgeLast()
        {
            var gamification = new Mock<IGamificationService>();
            SetupProfile(gamification, new GamificationProfileResponse
                {
                    userId = "test-user",
                    badges = new[] { "MISSIONARY" },
                    recentEvents = new[]
                    {
                        new UserEvent
                        {
                            id = "ev-mission-9",
                            eventType = "MISSION_COMPLETED",
                            timestamp = "2026-09-23T10:05:00Z",
                            metadata = JObject.FromObject(new { missionCode = "M.B1.9" })
                        }
                    },
                    recentWalletEntries = new[]
                    {
                        new WalletEntry { id = "w-1", currency = "XP", amount = 50, reason = "Mission M.B1.9 completed" }
                    }
                });

            var badges = new Mock<IBadgeService>();
            badges.Setup(b => b.GetMyBadgesAsync())
                .ReturnsAsync((BadgesResponse(new UserBadge { code = "MISSIONARY", name = "Missionary", earned = true }), (ApiErrorResponse)null));

            _inbox.Add("n-MISSIONARY", "BADGE_EARNED", new { badgeCode = "MISSIONARY" });
            var vm = CreateVmWithBadges(gamification, badges);

            var result = await vm.CheckPendingGamificationRewardsAsync();

            Assert.AreEqual(2, result.Count);
            Assert.AreEqual("@UI:MISSION_REWARD_TITLE", result[0].ContextTitle);
            Assert.AreEqual("@UI:BADGE_EARNED_TITLE", result[1].ContextTitle);
        }

        [Test]
        public async Task CheckPendingGamificationRewardsAsync_NewBadge_NotMarkedUntilShown()
        {
            var gamification = new Mock<IGamificationService>();
            SetupProfile(gamification, new GamificationProfileResponse
                {
                    userId = "test-user",
                    badges = new[] { "CHEF" },
                    recentEvents = new UserEvent[0],
                    recentWalletEntries = new WalletEntry[0]
                });
            var badges = new Mock<IBadgeService>();
            badges.Setup(b => b.GetMyBadgesAsync())
                .ReturnsAsync((BadgesResponse(new UserBadge { code = "CHEF", name = "Chef", earned = true }), (ApiErrorResponse)null));
            _inbox.Add("n-CHEF", "BADGE_EARNED", new { badgeCode = "CHEF" });
            var vm = CreateVmWithBadges(gamification, badges);

            var first = await vm.CheckPendingGamificationRewardsAsync();
            var second = await vm.CheckPendingGamificationRewardsAsync();
            Assert.AreEqual("CHEF", second?[0].Code, "not shown yet: still pending");

            await vm.MarkCelebrationShownAsync(first[0]);

            Assert.IsNull(await vm.CheckPendingGamificationRewardsAsync());
        }

        [Test]
        public async Task CheckPendingGamificationRewardsAsync_WhenBadgeDetailsFail_DoesNotMarkCelebrated()
        {
            var gamification = new Mock<IGamificationService>();
            SetupProfile(gamification, new GamificationProfileResponse
                {
                    userId = "test-user",
                    badges = new[] { "CHEF" },
                    recentEvents = new UserEvent[0],
                    recentWalletEntries = new WalletEntry[0]
                });

            var badges = new Mock<IBadgeService>();
            badges.Setup(b => b.GetMyBadgesAsync())
                .ReturnsAsync(((UserBadgesResponse)null, new ApiErrorResponse { message = "boom" }));

            _inbox.Add("n-CHEF", "BADGE_EARNED", new { badgeCode = "CHEF" });
            var vm = CreateVmWithBadges(gamification, badges);

            var result = await vm.CheckPendingGamificationRewardsAsync();

            Assert.IsNull(result);
            CollectionAssert.IsEmpty(_inbox.Read);
        }

        [Test]
        public void ProgressWheels_StoreChangeRaisesEvent_AndRefreshCallsService()
        {
            var wheels = new Mock<IProgressWheelService>();
            wheels.Setup(w => w.RefreshAsync()).Returns(System.Threading.Tasks.Task.CompletedTask);
            var vm = new HomeScreenViewModel(_storeService, _mockAudioService.Object, _mockNotificationService.Object, _mockLegalService.Object,
                progressWheelService: wheels.Object);
            int raised = 0;
            vm.ProgressWheelsChanged += () => raised++;

            _storeService.store.Dispatch(AppActions.setProgressWheels.Invoke(new[] { new ProgressWheel { kind = "CO2_REDUCTION" } }));
            _storeService.store.Dispatch(AppActions.setWalletBalance.Invoke(new AppActions.WalletPayload(5, 5)));
            vm.RefreshProgressWheels();

            Assert.AreEqual(1, raised);
            Assert.AreEqual(1, vm.GetProgressWheelSection().Visible.Count);
            wheels.Verify(w => w.RefreshAsync(), Times.Once);
            vm.Dispose();
        }

        [Test]
        public void ProgressWheels_LoadingChangeRaisesEvent_AndDisposeUnhooks()
        {
            var wheels = new Mock<IProgressWheelService>();
            var vm = new HomeScreenViewModel(_storeService, _mockAudioService.Object, _mockNotificationService.Object, _mockLegalService.Object,
                progressWheelService: wheels.Object);
            int raised = 0;
            vm.ProgressWheelsChanged += () => raised++;

            wheels.Raise(w => w.LoadingChanged += null);
            vm.Dispose();
            wheels.Raise(w => w.LoadingChanged += null);

            Assert.AreEqual(1, raised);
        }

        private HomeScreenViewModel CreateWithFailures(IMissionFailureService failures)
        {
            return new HomeScreenViewModel(
                _storeService,
                _mockAudioService.Object,
                _mockNotificationService.Object,
                _mockLegalService.Object,
                missionFailureService: failures);
        }

        [Test]
        public async Task CheckFailedMissions_ReturnsServiceFailures()
        {
            var failures = new Mock<IMissionFailureService>();
            var failed = new MissionProgress { missionCode = "M.A1.1", status = ProgressStatus.Failed };
            failures.Setup(f => f.GetUnacknowledgedFailuresAsync()).ReturnsAsync(new[] { failed });
            var vm = CreateWithFailures(failures.Object);

            var result = await vm.CheckFailedMissionsAsync();

            CollectionAssert.AreEqual(new[] { failed }, result);
            vm.Dispose();
        }

        [Test]
        public async Task RestartFailedMission_PassesTheMeatCount()
        {
            var failures = new Mock<IMissionFailureService>();
            var failed = new MissionProgress { missionCode = "M.B1.3", status = ProgressStatus.Failed };
            var restarted = new MissionProgress { missionCode = "M.B1.3", status = ProgressStatus.InProgress };
            failures.Setup(f => f.RestartAsync(failed, 4)).ReturnsAsync((restarted, (ApiErrorResponse)null));
            var vm = CreateWithFailures(failures.Object);

            var (result, error) = await vm.RestartFailedMissionAsync(failed, 4);
            Assert.IsNull(error);
            Assert.AreSame(restarted, result);
            failures.Verify(f => f.RestartAsync(failed, 4), Times.Once);
            vm.Dispose();
        }

        [Test]
        public async Task RestartFailedMission_RestartsThroughService_AndReturnsError()
        {
            var failures = new Mock<IMissionFailureService>();
            var failed = new MissionProgress { missionCode = "M.A1.1", status = ProgressStatus.Failed };
            var error = new ApiErrorResponse { message = "x" };
            failures.Setup(f => f.RestartAsync(failed, null)).ReturnsAsync(((MissionProgress)null, error));
            var vm = CreateWithFailures(failures.Object);

            Assert.AreSame(error, (await vm.RestartFailedMissionAsync(failed)).Error);
            vm.Dispose();
        }

        [Test]
        public void AcknowledgeFailedMission_AcknowledgesThroughService()
        {
            var failures = new Mock<IMissionFailureService>();
            var failed = new MissionProgress { missionCode = "M.A1.1", status = ProgressStatus.Failed };
            var vm = CreateWithFailures(failures.Object);

            vm.AcknowledgeFailedMission(failed);

            failures.Verify(f => f.Acknowledge(failed), Times.Once);
            vm.Dispose();
        }

        [Test]
        public async Task CheckPendingGamificationRewardsAsync_NextQuestAboveLevel_IsNotOffered()
        {
            bool originalDevUnlocks = DevUnlocks.All;
            DevUnlocks.All = false;
            try
            {
                var mockGamification = new Mock<IGamificationService>();
                var mockQuest = new Mock<IQuestService>();
                var mockDimensions = new Mock<IDimensionService>();
                mockDimensions.Setup(d => d.GetDimension("HEALTH")).Returns(new Dimension { id = "HEALTH", code = DimensionCode.NutritionValues, name = "Nutrition" });

                // Existing user: completed an ADVANCED quest although their level is BEGINNER
                var q1 = new Quest { id = "q1", code = "QUEST.HEALTH.ADVANCED.1", title = "A1", dimensionId = "HEALTH", level = "ADVANCED" };
                var q2 = new Quest { id = "q2", code = "QUEST.HEALTH.ADVANCED.2", title = "A2", dimensionId = "HEALTH", level = "ADVANCED" };
                mockQuest.Setup(q => q.GetQuestsAsync(null, null, null)).ReturnsAsync((new[] { q1, q2 }, (ApiErrorResponse)null));

                var profile = new GamificationProfileResponse
                {
                    userId = "test-user",
                    recentEvents = new[]
                    {
                        new UserEvent
                        {
                            id = "ev-quest-adv",
                            eventType = "QUEST_COMPLETED",
                            timestamp = "2026-09-23T10:05:00Z",
                            metadata = JObject.FromObject(new { questCode = "QUEST.HEALTH.ADVANCED.1" })
                        }
                    }
                };
                SetupProfile(mockGamification, profile);

                _storeService.SetAppState(new AppState { userId = "test-user", accessToken = "token-123", inAppNotificationsMigrated = true, userSegment = "BEGINNER" });

                var vm = new HomeScreenViewModel(
                    _storeService,
                    _mockAudioService.Object,
                    questService: mockQuest.Object,
                    gamificationService: mockGamification.Object, inAppNotificationService: _inbox,
                    questProgressionService: new QuestProgressionService { UnlockAllQuests = false },
                    dimensionService: mockDimensions.Object
                );

                var result = await vm.CheckPendingGamificationRewardsAsync();

                Assert.AreEqual(1, result.Count);
                Assert.IsNull(result[0].UnlockedQuest, "A next quest above the user's level must not be offered");
            }
            finally
            {
                DevUnlocks.All = originalDevUnlocks;
            }
        }

        // ── Level up after the last quest of the user's level (2026-10-08) ─────────────────

        private static Quest[] LevelUpQuests() => new[]
        {
            new Quest { id = "b1", code = "QUEST.DIET.BEGINNER.1", dimensionId = "DIM", level = QuestLevel.Beginner },
            new Quest { id = "b2", code = "QUEST.DIET.BEGINNER.2", dimensionId = "DIM", level = QuestLevel.Beginner },
            new Quest { id = "i1", code = "QUEST.DIET.INTERMEDIATE.1", dimensionId = "DIM", level = QuestLevel.Intermediate, title = "Intermediate 1" },
            new Quest { id = "i2", code = "QUEST.DIET.INTERMEDIATE.2", dimensionId = "DIM", level = QuestLevel.Intermediate }
        };

        private static DimensionLevelEntry[] Diet(string level) => new[] { new DimensionLevelEntry(DimensionCode.DietChanges, level) };

        private static UserEvent LevelUpEvent(string from, string to) => new UserEvent
        {
            id = "ev-level",
            eventType = "DIMENSION_LEVEL_UP",
            timestamp = "2026-10-08T10:05:01Z",
            metadata = JObject.FromObject(new { dimensionCode = DimensionCode.DietChanges, from, to })
        };

        private HomeScreenViewModel CreateLevelUpVm(Mock<IAuthService> auth, DimensionLevelEntry[] backendLevels, UserEvent levelUpEvent, params QuestProgress[] progress)
        {
            var gamification = new Mock<IGamificationService>();
            SetupProfile(gamification, new GamificationProfileResponse
            {
                userId = "test-user",
                recentEvents = new[]
                {
                    new UserEvent
                    {
                        id = "ev-b2",
                        eventType = "QUEST_COMPLETED",
                        timestamp = "2026-10-08T10:05:00Z",
                        metadata = JObject.FromObject(new { questId = "b2", questCode = "QUEST.DIET.BEGINNER.2" })
                    },
                    levelUpEvent
                }.Where(e => e != null).ToArray()
            });
            gamification.Setup(g => g.GetDimensionLevelsAsync()).ReturnsAsync(backendLevels != null
                ? (backendLevels, (ApiErrorResponse)null)
                : ((DimensionLevelEntry[])null, new ApiErrorResponse { statusCode = 500 }));
            var quests = new Mock<IQuestService>();
            quests.Setup(q => q.GetQuestsAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync((LevelUpQuests(), (ApiErrorResponse)null));
            quests.Setup(q => q.GetQuestProgressAsync(It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync(((QuestProgress)null, (ApiErrorResponse)null));
            quests.Setup(q => q.GetUserProgressListAsync(It.IsAny<string>())).ReturnsAsync((progress, (ApiErrorResponse)null));
            var dimensions = new Mock<IDimensionService>();
            var diet = new Dimension { id = "DIM", code = DimensionCode.DietChanges, name = "Diet" };
            dimensions.Setup(d => d.GetDimension("DIM")).Returns(diet);
            dimensions.Setup(d => d.GetDimension(DimensionCode.DietChanges)).Returns(diet);
            auth.Setup(a => a.UpdateProfileAsync(It.IsAny<ProfileUpdateRequest>())).ReturnsAsync((true, (ApiErrorResponse)null));

            _storeService.SetAppState(new AppState { userId = "test-user", accessToken = "token-123", inAppNotificationsMigrated = true, userAutoAddToPantry = true });
            return new HomeScreenViewModel(_storeService, _mockAudioService.Object,
                questService: quests.Object,
                gamificationService: gamification.Object, inAppNotificationService: _inbox,
                questProgressionService: new QuestProgressionService { UnlockAllQuests = false },
                authService: auth.Object,
                dimensionService: dimensions.Object);
        }

        [Test]
        public async Task CheckPendingGamificationRewardsAsync_BackendRaisedTheLevel_CelebratesTheEventAfterTheQuest()
        {
            bool originalDevUnlocks = DevUnlocks.All;
            DevUnlocks.All = false;
            try
            {
                var auth = new Mock<IAuthService>();
                var vm = CreateLevelUpVm(auth, Diet(ContentLevel.Intermediate), LevelUpEvent(ContentLevel.Beginner, ContentLevel.Intermediate), new QuestProgress { questId = "b1", completed = true });

                var result = await vm.CheckPendingGamificationRewardsAsync();

                Assert.AreEqual(2, result.Count);
                Assert.IsTrue(result[0].IsQuest);
                Assert.IsNull(result[0].LevelUp, "the level up is its own celebration");
                Assert.IsNull(result[0].UnlockedQuest, "b2 was the last quest of its level: the level up offers the next one");
                Assert.AreEqual("ev-level", result[1].NotificationId);
                Assert.AreEqual(QuestLevel.Intermediate, result[1].LevelUp?.Level);
                Assert.AreEqual(DimensionCode.DietChanges, result[1].LevelUp.DimensionCode);
                Assert.AreEqual("Diet", result[1].LevelUp.DimensionName);
                Assert.AreEqual("i1", result[1].UnlockedQuest?.id);
                Assert.AreEqual(ContentLevel.Intermediate, DimensionLevels.GetLevel(_storeService.GetAppState(), DimensionCode.DietChanges), "levels refreshed from the backend");

                await vm.MarkCelebrationShownAsync(result[0]);
                await vm.MarkCelebrationShownAsync(result[1]);

                // Only the current-quest clear may PATCH; nothing saves the level any more
                auth.Verify(a => a.UpdateProfileAsync(It.Is<ProfileUpdateRequest>(r => !r.clearCurrentQuest)), Times.Never, "the backend already raised the level");
                vm.Dispose();
            }
            finally
            {
                DevUnlocks.All = originalDevUnlocks;
            }
        }

        [Test]
        public async Task CheckPendingGamificationRewardsAsync_LevelAlreadyRefreshedBeforeHome_StillCelebrates()
        {
            bool originalDevUnlocks = DevUnlocks.All;
            DevUnlocks.All = false;
            try
            {
                var auth = new Mock<IAuthService>();
                var vm = CreateLevelUpVm(auth, Diet(ContentLevel.Intermediate), LevelUpEvent(ContentLevel.Beginner, ContentLevel.Intermediate), new QuestProgress { questId = "b1", completed = true });
                // Quest completed while the app was closed: the profile sync stored the raised level first
                _storeService.store.Dispatch(AppActions.setDimensionLevels.Invoke(Diet(ContentLevel.Intermediate)));

                var result = await vm.CheckPendingGamificationRewardsAsync();

                Assert.AreEqual(QuestLevel.Intermediate, result.Last().LevelUp?.Level);
                vm.Dispose();
            }
            finally
            {
                DevUnlocks.All = originalDevUnlocks;
            }
        }

        [Test]
        public async Task CheckPendingGamificationRewardsAsync_HigherLevelSetByHand_NoLevelUpWithoutBackendEvent()
        {
            bool originalDevUnlocks = DevUnlocks.All;
            DevUnlocks.All = false;
            try
            {
                var auth = new Mock<IAuthService>();
                // The user chose INTERMEDIATE and then finished the last BEGINNER quest: no DIMENSION_LEVEL_UP was recorded
                var vm = CreateLevelUpVm(auth, Diet(ContentLevel.Intermediate), null, new QuestProgress { questId = "b1", completed = true });

                var result = await vm.CheckPendingGamificationRewardsAsync();

                Assert.AreEqual(1, result.Count);
                Assert.IsNull(result[0].LevelUp);
                vm.Dispose();
            }
            finally
            {
                DevUnlocks.All = originalDevUnlocks;
            }
        }

        [Test]
        public async Task CheckPendingGamificationRewardsAsync_LevelRefreshFails_StillCelebratesAndKeepsStoredLevels()
        {
            bool originalDevUnlocks = DevUnlocks.All;
            DevUnlocks.All = false;
            try
            {
                var auth = new Mock<IAuthService>();
                var vm = CreateLevelUpVm(auth, null, LevelUpEvent(ContentLevel.Beginner, ContentLevel.Intermediate), new QuestProgress { questId = "b1", completed = true });
                _storeService.store.Dispatch(AppActions.setDimensionLevels.Invoke(Diet(ContentLevel.Beginner)));

                var result = await vm.CheckPendingGamificationRewardsAsync();

                Assert.AreEqual(QuestLevel.Intermediate, result.Last().LevelUp?.Level, "the event is the source of truth for the card");
                Assert.AreEqual(ContentLevel.Beginner, DimensionLevels.GetLevel(_storeService.GetAppState(), DimensionCode.DietChanges), "stored levels kept on a failed refresh");
                vm.Dispose();
            }
            finally
            {
                DevUnlocks.All = originalDevUnlocks;
            }
        }

        [Test]
        public async Task CheckPendingGamificationRewardsAsync_LevelUpShown_IsNotCelebratedAgain()
        {
            bool originalDevUnlocks = DevUnlocks.All;
            DevUnlocks.All = false;
            try
            {
                var auth = new Mock<IAuthService>();
                var vm = CreateLevelUpVm(auth, Diet(ContentLevel.Intermediate), LevelUpEvent(ContentLevel.Beginner, ContentLevel.Intermediate), new QuestProgress { questId = "b1", completed = true });
                var first = await vm.CheckPendingGamificationRewardsAsync();
                await vm.MarkCelebrationShownAsync(first.Single(r => r.LevelUp != null));

                var again = await vm.CheckPendingGamificationRewardsAsync();

                Assert.IsFalse(again?.Any(r => r.LevelUp != null) ?? false, "celebrated once, by its event id");
                vm.Dispose();
            }
            finally
            {
                DevUnlocks.All = originalDevUnlocks;
            }
        }

        [Test]
        public async Task CheckPendingGamificationRewardsAsync_QuestAlreadyCelebrated_LevelUpStillShown()
        {
            bool originalDevUnlocks = DevUnlocks.All;
            DevUnlocks.All = false;
            try
            {
                var auth = new Mock<IAuthService>();
                var vm = CreateLevelUpVm(auth, Diet(ContentLevel.Intermediate), LevelUpEvent(ContentLevel.Beginner, ContentLevel.Intermediate), new QuestProgress { questId = "b1", completed = true });
                // e.g. the quest was celebrated by the completed-active-quest safety net, which reads no events
                var first = await vm.CheckPendingGamificationRewardsAsync();
                await vm.MarkCelebrationShownAsync(first.Single(r => r.IsQuest));

                var again = await vm.CheckPendingGamificationRewardsAsync();

                Assert.AreEqual(1, again.Count);
                Assert.AreEqual(QuestLevel.Intermediate, again[0].LevelUp?.Level);
                Assert.AreEqual("i1", again[0].UnlockedQuest?.id);
                vm.Dispose();
            }
            finally
            {
                DevUnlocks.All = originalDevUnlocks;
            }
        }

        [Test]
        public async Task CheckPendingGamificationRewardsAsync_LastQuestButAnotherOfTheLevelPending_NoLevelUp()
        {
            bool originalDevUnlocks = DevUnlocks.All;
            DevUnlocks.All = false;
            try
            {
                var auth = new Mock<IAuthService>();
                var vm = CreateLevelUpVm(auth, Diet(ContentLevel.Beginner), null, new QuestProgress { questId = "b1", completed = false, progress = 50f });

                var result = await vm.CheckPendingGamificationRewardsAsync();

                Assert.AreEqual(1, result.Count);
                Assert.IsNull(result[0].LevelUp);
                Assert.IsNull(result[0].UnlockedQuest);
                Assert.IsNull(result[0].CompletedDimensionName);
                vm.Dispose();
            }
            finally
            {
                DevUnlocks.All = originalDevUnlocks;
            }
        }

        [Test]
        public async Task CheckPendingGamificationRewardsAsync_LastQuestOfTheDimension_CelebratesTheDimensionCompleted()
        {
            bool originalDevUnlocks = DevUnlocks.All;
            DevUnlocks.All = false;
            try
            {
                var auth = new Mock<IAuthService>();
                var vm = CreateLevelUpVm(auth, Diet(ContentLevel.Advanced), null,
                    new QuestProgress { questId = "b1", completed = true },
                    new QuestProgress { questId = "i1", completed = true },
                    new QuestProgress { questId = "i2", completed = true });
                // Already at the top level: no level up and nothing left to offer
                AppState state = _storeService.GetAppState();
                state.dimensionLevels = new[] { new DimensionLevelEntry(DimensionCode.DietChanges, ContentLevel.Advanced) };
                _storeService.SetAppState(state);

                var result = await vm.CheckPendingGamificationRewardsAsync();

                Assert.AreEqual(1, result.Count);
                Assert.IsNull(result[0].LevelUp);
                Assert.IsNull(result[0].UnlockedQuest);
                Assert.AreEqual("Diet", result[0].CompletedDimensionName);
                vm.Dispose();
            }
            finally
            {
                DevUnlocks.All = originalDevUnlocks;
            }
        }

        [Test]
        public async Task CheckPendingGamificationRewardsAsync_LastQuestOfALevelWithOthersPending_NoDimensionCompleted()
        {
            bool originalDevUnlocks = DevUnlocks.All;
            DevUnlocks.All = false;
            try
            {
                var auth = new Mock<IAuthService>();
                var vm = CreateLevelUpVm(auth, Diet(ContentLevel.Advanced), null,
                    new QuestProgress { questId = "b1", completed = true },
                    new QuestProgress { questId = "i1", completed = true });
                AppState state = _storeService.GetAppState();
                state.dimensionLevels = new[] { new DimensionLevelEntry(DimensionCode.DietChanges, ContentLevel.Advanced) };
                _storeService.SetAppState(state);

                var result = await vm.CheckPendingGamificationRewardsAsync();

                Assert.AreEqual(1, result.Count);
                Assert.IsNull(result[0].CompletedDimensionName, "i2 is still pending");
                vm.Dispose();
            }
            finally
            {
                DevUnlocks.All = originalDevUnlocks;
            }
        }
    
        [Test]
        public void KnowledgeBars_FollowTheStore()
        {
            _storeService.store.Dispatch(AppActions.setKnowledgeProgress.Invoke(new[]
            {
                new KnowledgeProgress { kind = KnowledgeKind.Health, percentComplete = 50f },
                new KnowledgeProgress { kind = KnowledgeKind.FoodChoices, percentComplete = 25f },
                new KnowledgeProgress { kind = KnowledgeKind.FoodWaste, percentComplete = 10f },
            }));

            Assert.AreEqual(0.5f, _vm.HealthProgress, 0.0001f);
            Assert.AreEqual(0.25f, _vm.FoodChoicesProgress, 0.0001f);
            Assert.AreEqual(0.1f, _vm.FoodWasteProgress, 0.0001f);
        }

        [Test]
        public void KnowledgeBars_StartAtZeroWithoutCache()
        {
            Assert.AreEqual(0f, _vm.HealthProgress);
            Assert.AreEqual(0f, _vm.FoodChoicesProgress);
            Assert.AreEqual(0f, _vm.FoodWasteProgress);
        }

        [Test]
        public void RefreshKnowledgeProgress_CallsService()
        {
            var knowledge = new Mock<IKnowledgeProgressService>();
            knowledge.Setup(k => k.RefreshAsync()).Returns(System.Threading.Tasks.Task.CompletedTask);
            var vm = new HomeScreenViewModel(_storeService, _mockAudioService.Object, _mockNotificationService.Object, _mockLegalService.Object,
                knowledgeProgressService: knowledge.Object);

            vm.RefreshKnowledgeProgress();

            knowledge.Verify(k => k.RefreshAsync(), Times.Once);
            vm.Dispose();
        }

        [Test]
        public void OpenKnowledgeBar_NavigatesWithKind()
        {
            string action = null;
            Unity.AppUI.Navigation.Argument[] args = null;
            _vm.NavigationRequested += (a, ar) => { action = a; args = ar; };

            _vm.OpenKnowledgeBar(KnowledgeKind.FoodWaste);

            Assert.AreEqual(Unity.AppUI.Navigation.Generated.Actions.open_knowledge_bar, action);
            Assert.AreEqual("kind", args[0].name);
            Assert.AreEqual(KnowledgeKind.FoodWaste, args[0].value);
        }

        [Test]
        public void OpenProgressWheelInfo_NavigatesWithKind()
        {
            string action = null;
            Unity.AppUI.Navigation.Argument[] args = null;
            _vm.NavigationRequested += (a, ar) => { action = a; args = ar; };

            _vm.OpenProgressWheelInfo("WATER_SAVINGS");

            Assert.AreEqual(Unity.AppUI.Navigation.Generated.Actions.open_progress_wheel_info, action);
            Assert.AreEqual("kind", args[0].name);
            Assert.AreEqual("WATER_SAVINGS", args[0].value);
        }
    
        [Test]
        public void KnowledgeBarPercent_FollowsTheStore()
        {
            Assert.AreEqual(0, _vm.KnowledgeBarPercent(KnowledgeKind.Health));

            _storeService.store.Dispatch(AppActions.setKnowledgeProgress.Invoke(new[]
            {
                new KnowledgeProgress { kind = KnowledgeKind.Health, percentComplete = 34.6f },
            }));

            Assert.AreEqual(35, _vm.KnowledgeBarPercent(KnowledgeKind.Health));
        }

        // ── Onboarding run (issue #31) ──

        [Test]
        public void GetPendingOnboardingType_GoalsMissing_SurveyMissing_ReturnsSurvey()
        {
            _storeService.SetAppState(new AppState
            {
                hasCompletedExtendedProfile = true,
                userOnboardingSurvey = new OnboardingSurveyData(),
                userGoals = new string[0]
            });

            Assert.AreEqual(PendingOnboardingType.Survey, _vm.GetPendingOnboardingType());
        }

        [Test]
        public void NavigateToOnboardingProfile_StartsRun_GoesToProgress()
        {
            var run = new OnboardingRun();
            var vm = new HomeScreenViewModel(_storeService, _mockAudioService.Object, onboardingRun: run);
            string action = null;
            vm.NavigationRequested += (a, args) => action = a;

            vm.NavigateToOnboardingProfile();

            Assert.AreEqual(Unity.AppUI.Navigation.Generated.Actions.go_to_onboarding_progress, action);
            Assert.IsTrue(run.IsActive);
            vm.Dispose();
        }

        [Test]
        public void EndOnboardingRun_EndsRun()
        {
            var run = new OnboardingRun();
            run.Start();
            var vm = new HomeScreenViewModel(_storeService, _mockAudioService.Object, onboardingRun: run);

            vm.EndOnboardingRun();

            Assert.IsFalse(run.IsActive);
            vm.Dispose();
        }

        [Test]
        public void TakeLastSeenCompleted_RemembersAcrossVisits_PerQuest()
        {
            string id = System.Guid.NewGuid().ToString();
            HomeScreenViewModel Visit(string questId, params bool[] states)
            {
                var vm = new HomeScreenViewModel(_storeService, _mockAudioService.Object);
                vm.SetCurrentQuestForTesting("Quest", "Q", questId, states);
                return vm;
            }

            Assert.IsNull(Visit(id, true, false, false).TakeLastSeenCompleted(), "first time: nothing to animate");
            HomeScreenViewModel back = Visit(id, true, true, false);
            Assert.AreEqual(1, back.TakeLastSeenCompleted());
            Assert.AreEqual(2, back.TakeLastSeenCompleted(), "only animated once");
            Assert.IsNull(Visit(id + "-other", true, true, true).TakeLastSeenCompleted());
        }

        [Test]
        public void QuestLoaded_EndsWithoutAnActiveQuest()
        {
            _storeService.SetAppState(new AppState());
            Assert.IsTrue(new HomeScreenViewModel(_storeService, _mockAudioService.Object).QuestLoaded.IsCompleted);
        }

        // ── Backend in-app notifications (2026-12-21) ─────────────────

        private HomeScreenViewModel CreateInboxVm(GamificationProfileResponse profile, bool migrated = true, IAuthService auth = null)
        {
            var gamification = new Mock<IGamificationService>();
            SetupProfile(gamification, profile);
            _storeService.SetAppState(new AppState { userId = "test-user", accessToken = "token-123", inAppNotificationsMigrated = migrated });
            return new HomeScreenViewModel(_storeService, _mockAudioService.Object, gamificationService: gamification.Object, authService: auth ?? OnlineAuth().Object, inAppNotificationService: _inbox);
        }

        [Test]
        public async Task CheckPendingGamificationRewardsAsync_Challenges_AreMarkedReadWithoutCelebration()
        {
            _inbox.Add("n-done", "CHALLENGE_COMPLETED", new { challengeCode = "CH.1" });
            _inbox.Add("n-failed", "CHALLENGE_FAILED", new { challengeCode = "CH.2" });
            HomeScreenViewModel vm = CreateInboxVm(new GamificationProfileResponse());

            Assert.IsNull(await vm.CheckPendingGamificationRewardsAsync());
            CollectionAssert.AreEquivalent(new[] { "n-done", "n-failed" }, _inbox.Read);
        }

        [Test]
        public async Task CheckPendingGamificationRewardsAsync_UnknownTypesAndFailures_StayUnread()
        {
            _inbox.Add("n-new", "SOMETHING_NEW", new { }, System.DateTime.UtcNow.AddDays(-2));
            _inbox.Add("n-failed", "MISSION_FAILED", new { missionCode = "M.1" }, System.DateTime.UtcNow.AddDays(-2));
            HomeScreenViewModel vm = CreateInboxVm(new GamificationProfileResponse());

            Assert.IsNull(await vm.CheckPendingGamificationRewardsAsync());
            CollectionAssert.IsEmpty(_inbox.Read);
        }

        [Test]
        public async Task CheckPendingGamificationRewardsAsync_OnlyCountsTheWalletEntriesOfThatMission()
        {
            _inbox.Add("n1", "MISSION_COMPLETED", new { missionCode = "M.B1.1" });
            HomeScreenViewModel vm = CreateInboxVm(new GamificationProfileResponse
            {
                recentWalletEntries = new[]
                {
                    new WalletEntry { currency = "XP", amount = 30, reason = "Mission M.B1.1 completed" },
                    new WalletEntry { currency = "XP", amount = 40, reason = "Mission M.B1.10 completed" },
                    new WalletEntry { currency = "XP", amount = 50, reason = "Mission M.A1.2 completed" }
                }
            });

            var result = await vm.CheckPendingGamificationRewardsAsync();

            Assert.AreEqual(30, result.Single().Reward.xp);
        }

        [Test]
        public async Task CheckPendingGamificationRewardsAsync_FirstRun_ComparesOnceWithEarlierVersions()
        {
            PlayerPrefs.SetString(CelebrationHistory.LegacyCursorKey("test-user"), "2026-12-01T00:00:00.000Z");
            PlayerPrefs.SetString(CelebrationHistory.LegacyEventsKey("test-user"), "ev-told");
            HomeScreenViewModel vm = CreateInboxVm(new GamificationProfileResponse
            {
                recentEvents = new[]
                {
                    new UserEvent { id = "ev-told", eventType = "MISSION_COMPLETED", timestamp = "2026-12-15T10:00:00Z", metadata = JObject.FromObject(new { missionCode = "M.1" }) },
                    new UserEvent { id = "ev-new", eventType = "MISSION_COMPLETED", timestamp = "2026-12-15T11:00:00Z", metadata = JObject.FromObject(new { missionCode = "M.2" }) }
                }
            }, migrated: false);

            var result = await vm.CheckPendingGamificationRewardsAsync();

            Assert.AreEqual("M.2", result.Single().Code);
            CollectionAssert.AreEqual(new[] { "ev-told" }, _inbox.Read);
            Assert.IsTrue(_storeService.GetAppState().inAppNotificationsMigrated);

            // Later ones are the server's word, however old they are
            _inbox.Add("n-late", "MISSION_COMPLETED", new { missionCode = "M.3" }, new System.DateTime(2026, 11, 1, 0, 0, 0, System.DateTimeKind.Utc));
            Assert.AreEqual(2, (await vm.CheckPendingGamificationRewardsAsync()).Count);
        }

        [Test]
        public async Task CheckPendingGamificationRewardsAsync_NotificationsFail_StillSyncsWallet_AndComparesLater()
        {
            _inbox.Error = new ApiErrorResponse { statusCode = 500 };
            HomeScreenViewModel vm = CreateInboxVm(new GamificationProfileResponse { wallet = new WalletBalance { xp = 70, points = 5 }, badges = new[] { "CHEF" } }, migrated: false);

            Assert.IsNull(await vm.CheckPendingGamificationRewardsAsync());

            Assert.AreEqual(70, _storeService.GetAppState().userXp);
            CollectionAssert.AreEqual(new[] { "CHEF" }, _storeService.GetAppState().userBadges);
            Assert.IsFalse(_storeService.GetAppState().inAppNotificationsMigrated);
            Assert.IsFalse(await vm.HasUnreadNotificationsAsync());
        }

        [Test]
        public async Task CheckPendingGamificationRewardsAsync_FirstRun_NothingPending_MarksEverythingAsRead()
        {
            System.DateTime now = System.DateTime.UtcNow;
            _inbox.Add("n1", "MISSION_COMPLETED", new { missionCode = "M.1" }, now.AddDays(-5));
            _inbox.Add("n2", "CHALLENGE_FAILED", new { challengeCode = "CH.2" }, now.AddDays(-4));
            _inbox.Add("n3", "BADGE_EARNED", new { badgeCode = "CHEF" }, now.AddDays(-3));
            HomeScreenViewModel vm = CreateInboxVm(new GamificationProfileResponse(), migrated: false);

            Assert.IsNull(await vm.CheckPendingGamificationRewardsAsync());

            CollectionAssert.AreEquivalent(new[] { "n1", "n2", "n3" }, _inbox.Read);
            Assert.AreEqual(now.AddDays(-3), _inbox.AllReadUpTo);
            Assert.IsTrue(_storeService.GetAppState().inAppNotificationsMigrated);
        }

        [Test]
        public async Task CheckPendingGamificationRewardsAsync_FirstRun_KeepsThePendingOneAndCleansAroundIt()
        {
            System.DateTime now = System.DateTime.UtcNow;
            _inbox.Add("n-old", "MISSION_COMPLETED", new { missionCode = "M.1" }, now.AddDays(-5));
            _inbox.Add("n-pending", "MISSION_COMPLETED", new { missionCode = "M.2" }, now.AddMinutes(-3));
            _inbox.Add("n-challenge", "CHALLENGE_COMPLETED", new { challengeCode = "CH.1" }, now.AddMinutes(-2));
            HomeScreenViewModel vm = CreateInboxVm(new GamificationProfileResponse(), migrated: false);

            var result = await vm.CheckPendingGamificationRewardsAsync();

            Assert.AreEqual("n-pending", result.Single().NotificationId);
            CollectionAssert.AreEquivalent(new[] { "n-old", "n-challenge" }, _inbox.Read);
        }

        [Test]
        public async Task CheckPendingGamificationRewardsAsync_FirstRun_LeavesTheFailuresUnread()
        {
            System.DateTime now = System.DateTime.UtcNow;
            _inbox.Add("n1", "MISSION_COMPLETED", new { missionCode = "M.1" }, now.AddDays(-5));
            _inbox.Add("n-failed", "MISSION_FAILED", new { missionCode = "M.2" }, now.AddDays(-4));
            _inbox.Add("n3", "BADGE_EARNED", new { badgeCode = "CHEF" }, now.AddDays(-3));
            HomeScreenViewModel vm = CreateInboxVm(new GamificationProfileResponse(), migrated: false);

            Assert.IsNull(await vm.CheckPendingGamificationRewardsAsync());

            CollectionAssert.AreEquivalent(new[] { "n1", "n3" }, _inbox.Read);
            Assert.IsTrue(_storeService.GetAppState().inAppNotificationsMigrated);
        }

        [Test]
        public async Task CheckPendingGamificationRewardsAsync_FirstRun_CleanUpFails_IsRepeatedNextTime()
        {
            _inbox.Add("n1", "MISSION_COMPLETED", new { missionCode = "M.1" }, System.DateTime.UtcNow.AddDays(-5));
            _inbox.FailMarkAll = true;
            HomeScreenViewModel vm = CreateInboxVm(new GamificationProfileResponse(), migrated: false);

            Assert.IsNull(await vm.CheckPendingGamificationRewardsAsync());
            Assert.IsFalse(_storeService.GetAppState().inAppNotificationsMigrated);

            _inbox.FailMarkAll = false;
            Assert.IsNull(await vm.CheckPendingGamificationRewardsAsync());
            Assert.IsTrue(_storeService.GetAppState().inAppNotificationsMigrated);
        }

        /// <summary>The profile loads but the account was not migrated on any device.</summary>
        private static Mock<IAuthService> OnlineAuth()
        {
            var auth = new Mock<IAuthService>();
            auth.Setup(a => a.RefreshProfileAsync()).ReturnsAsync(true);
            auth.Setup(a => a.SyncSettingsAsync()).Returns(Task.CompletedTask);
            return auth;
        }

        [Test]
        public async Task CheckPendingGamificationRewardsAsync_MigratedOnAnotherDevice_CelebratesWhateverIsUnread()
        {
            _inbox.Add("n1", "MISSION_COMPLETED", new { missionCode = "M.1" }, System.DateTime.UtcNow.AddDays(-2));
            Mock<IAuthService> auth = OnlineAuth();
            auth.Setup(a => a.RefreshProfileAsync()).ReturnsAsync(() =>
            {
                _storeService.store.Dispatch(AppActions.markInAppNotificationsMigrated.Invoke());
                return true;
            });
            HomeScreenViewModel vm = CreateInboxVm(new GamificationProfileResponse(), migrated: false, auth: auth.Object);

            var result = await vm.CheckPendingGamificationRewardsAsync();

            Assert.AreEqual("n1", result.Single().NotificationId);
            Assert.IsNull(_inbox.AllReadUpTo);
        }

        [Test]
        public async Task CheckPendingGamificationRewardsAsync_ProfileNotLoaded_LeavesEverythingForLater()
        {
            _inbox.Add("n1", "MISSION_COMPLETED", new { missionCode = "M.1" }, System.DateTime.UtcNow.AddDays(-2));
            Mock<IAuthService> auth = OnlineAuth();
            auth.Setup(a => a.RefreshProfileAsync()).ReturnsAsync(false);
            HomeScreenViewModel vm = CreateInboxVm(new GamificationProfileResponse(), migrated: false, auth: auth.Object);

            Assert.IsNull(await vm.CheckPendingGamificationRewardsAsync());

            CollectionAssert.IsEmpty(_inbox.Read);
            Assert.IsFalse(_storeService.GetAppState().inAppNotificationsMigrated);
        }

        [Test]
        public async Task CheckPendingGamificationRewardsAsync_Migration_IsSavedInTheAccountOnce()
        {
            Mock<IAuthService> auth = OnlineAuth();
            HomeScreenViewModel vm = CreateInboxVm(new GamificationProfileResponse(), migrated: false, auth: auth.Object);

            await vm.CheckPendingGamificationRewardsAsync();
            await vm.CheckPendingGamificationRewardsAsync();

            Assert.IsTrue(_storeService.GetAppState().inAppNotificationsMigrated);
            auth.Verify(a => a.SyncSettingsAsync(), Times.Once);
            auth.Verify(a => a.RefreshProfileAsync(), Times.Once);
        }

        [Test]
        public async Task HasUnreadNotifications_FollowsTheSummary()
        {
            HomeScreenViewModel vm = CreateInboxVm(new GamificationProfileResponse());
            Assert.IsFalse(await vm.HasUnreadNotificationsAsync());

            _inbox.Add("n1", "MISSION_COMPLETED", new { missionCode = "M.1" });
            Assert.IsTrue(await vm.HasUnreadNotificationsAsync());
        }
    }
}
