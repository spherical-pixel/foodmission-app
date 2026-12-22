using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Moq;
using NUnit.Framework;
using Unity.AppUI.Navigation;
using Unity.AppUI.Navigation.Generated;

namespace eu.foodmission.platform.Tests
{
    [TestFixture]
    public class QuestDetailViewModelTests
    {
        private Mock<IQuestService> _mockQuestService;
        private Mock<IDimensionService> _mockDimensionService;
        private Mock<IQuizService> _mockQuizService;
        private Mock<IMissionService> _mockMissionService;
        private Mock<IChallengeService> _mockChallengeService;
        private Mock<IFoodFactService> _mockFoodFactService;
        private Mock<IGamificationService> _mockGamification;
        private TestStoreService _storeService;
        private QuestDetailViewModel _vm;
        private Func<bool> _originalOverride;

        private Dimension _mockDimension;
        private Quest _mockQuest;
        private QuestProgress _mockProgress;

        [SetUp]
        public void SetUp()
        {
            _originalOverride = FoodProductFlow.UseDirectClientOverride;
            FoodProductFlow.UseDirectClientOverride = () => false;

            _mockQuestService = new Mock<IQuestService>();
            _mockDimensionService = new Mock<IDimensionService>();
            _mockQuizService = new Mock<IQuizService>();
            _mockMissionService = new Mock<IMissionService>();
            _mockChallengeService = new Mock<IChallengeService>();
            _mockFoodFactService = new Mock<IFoodFactService>();
            _mockGamification = new Mock<IGamificationService>();

            _storeService = new TestStoreService();
            _storeService.SetAppState(new AppState
            {
                accessToken = "test-token",
                tokenType = "Bearer",
                lang = "es",
                userOnboardingSurvey = OnboardingSurveyData.Of(("weeklyMeatConsumption", "FIVE_TO_NINE"))
            });

            _mockDimension = new Dimension
            {
                id = "dim-1",
                code = "DIET_CHANGES",
                name = "Cambios en la dieta"
            };

            _mockQuest = new Quest
            {
                id = "q-100",
                code = "QUEST.DIET.1",
                dimensionId = "dim-1",
                level = QuestLevel.Beginner,
                title = "Aventura de la Dieta Saludable",
                description = "Completa los pasos para mejorar tu dieta diaria.",
                available = true,
                items = new[]
                {
                    new QuestItem
                    {
                        id = "it-1",
                        contentType = QuestContentType.Quiz,
                        contentCode = "QUIZ_DIET_1",
                        label = "Quiz sobre verduras",
                        sortOrder = 1
                    },
                    new QuestItem
                    {
                        id = "it-2",
                        contentType = QuestContentType.FoodFact,
                        contentCode = "FACT_VEG_1",
                        label = "Dato sobre la fibra",
                        sortOrder = 2
                    },
                    new QuestItem
                    {
                        id = "it-3",
                        contentType = QuestContentType.Mission,
                        contentCode = "MISSION_MEAL_1",
                        label = "Registra un almuerzo saludable",
                        sortOrder = 3
                    },
                    new QuestItem
                    {
                        id = "it-4",
                        contentType = "CHALLENGE",
                        contentCode = "CHALLENGE_DAY_1",
                        label = "Reto del día sin carne",
                        sortOrder = 4
                    }
                }
            };

            _mockProgress = new QuestProgress
            {
                questId = "q-100",
                userId = "user-1",
                completed = false,
                progress = 25f
            };

            _mockDimensionService.Setup(d => d.IsLoaded).Returns(true);
            _mockDimensionService.Setup(d => d.GetDimension("dim-1")).Returns(_mockDimension);
            _mockFoodFactService.Setup(s => s.GetUserProgressListAsync())
                .ReturnsAsync((Array.Empty<FoodFactProgressResponse>(), null));

            _vm = new QuestDetailViewModel(
                _storeService,
                _mockQuestService.Object,
                _mockDimensionService.Object,
                _mockQuizService.Object,
                _mockMissionService.Object,
                _mockChallengeService.Object,
                foodFactService: _mockFoodFactService.Object,
                gamificationService: _mockGamification.Object);
        }

        [TearDown]
        public void TearDown()
        {
            FoodProductFlow.UseDirectClientOverride = _originalOverride;
            _vm?.Dispose();
        }

        [Test]
        public void Constructor_InitializesDefaultState()
        {
            Assert.IsFalse(_vm.IsLoading);
            Assert.AreEqual(string.Empty, _vm.QuestCode);
            Assert.AreEqual(string.Empty, _vm.QuestTitle);
            Assert.AreEqual(string.Empty, _vm.QuestDescription);
            Assert.AreEqual(QuestLevel.Beginner, _vm.QuestLevel);
            Assert.AreEqual(0f, _vm.ProgressPercent);
            Assert.IsFalse(_vm.IsCompleted);
            Assert.AreEqual(0, _vm.TotalActivitiesCount);
            Assert.AreEqual(0, _vm.CompletedActivitiesCount);
            Assert.IsEmpty(_vm.Activities);
        }

        [Test]
        public async Task LoadQuestAsync_PopulatesQuestAndActivities_CalculatesProgress()
        {
            _mockQuestService.Setup(s => s.GetQuestAsync("QUEST.DIET.1", It.IsAny<string>()))
                .ReturnsAsync((_mockQuest, null));
            _mockQuestService.Setup(s => s.GetQuestProgressAsync("QUEST.DIET.1", It.IsAny<string>()))
                .ReturnsAsync((_mockProgress, null));

            var completedQuizProgress = new[]
            {
                new QuizProgress
                {
                    quizCode = "QUIZ_DIET_1",
                    completed = true,
                    isCorrect = true
                }
            };

            _mockQuizService.Setup(s => s.GetUserProgressListAsync(It.IsAny<string>()))
                .ReturnsAsync((completedQuizProgress, null));
            _mockMissionService.Setup(s => s.GetUserProgressListAsync(It.IsAny<string>()))
                .ReturnsAsync((Array.Empty<MissionProgress>(), null));
            _mockChallengeService.Setup(s => s.GetUserProgressListAsync(It.IsAny<string>()))
                .ReturnsAsync((Array.Empty<ChallengeProgress>(), null));

            await _vm.LoadQuestAsync("QUEST.DIET.1");

            Assert.IsFalse(_vm.IsLoading);
            Assert.IsNull(_vm.ErrorMessage);
            Assert.AreEqual("QUEST.DIET.1", _vm.QuestCode);
            Assert.AreEqual("Aventura de la Dieta Saludable", _vm.QuestTitle);
            Assert.AreEqual("DIET_CHANGES", _vm.DimensionCode);
            Assert.AreEqual("Cambios en la dieta", _vm.DimensionName);
            Assert.AreEqual(4, _vm.TotalActivitiesCount);
            Assert.AreEqual(1, _vm.CompletedActivitiesCount);
            Assert.AreEqual(25f, _vm.ProgressPercent);
            Assert.IsFalse(_vm.IsCompleted);

            Assert.AreEqual(4, _vm.Activities.Count);
            Assert.IsTrue(_vm.Activities[0].IsCompleted);
            // Assert.AreEqual("Quiz", _vm.Activities[0].TypeLabel);
            Assert.IsFalse(_vm.Activities[1].IsCompleted);
            // Assert.AreEqual("Dato curioso", _vm.Activities[1].TypeLabel);
            Assert.IsFalse(_vm.Activities[2].IsCompleted);
            // Assert.AreEqual("Misión", _vm.Activities[2].TypeLabel);
            Assert.IsFalse(_vm.Activities[3].IsCompleted);
            // Assert.AreEqual("Desafío", _vm.Activities[3].TypeLabel);
        }

        [Test]
        public async Task LoadQuestAsync_WhenQuestCompleted_MarksAllActivitiesCompleted()
        {
            var completedProgress = new QuestProgress
            {
                questId = "q-100",
                questCode = "QUEST.DIET.1",
                completed = true,
                progress = 100f
            };

            _mockQuestService.Setup(s => s.GetQuestAsync("QUEST.DIET.1", It.IsAny<string>()))
                .ReturnsAsync((_mockQuest, null));
            _mockQuestService.Setup(s => s.GetQuestProgressAsync("QUEST.DIET.1", It.IsAny<string>()))
                .ReturnsAsync((completedProgress, null));
            _mockQuizService.Setup(s => s.GetUserProgressListAsync(It.IsAny<string>()))
                .ReturnsAsync((Array.Empty<QuizProgress>(), null));
            _mockMissionService.Setup(s => s.GetUserProgressListAsync(It.IsAny<string>()))
                .ReturnsAsync((Array.Empty<MissionProgress>(), null));
            _mockChallengeService.Setup(s => s.GetUserProgressListAsync(It.IsAny<string>()))
                .ReturnsAsync((Array.Empty<ChallengeProgress>(), null));

            await _vm.LoadQuestAsync("QUEST.DIET.1");

            Assert.IsTrue(_vm.IsCompleted);
            Assert.AreEqual(100f, _vm.ProgressPercent);
            Assert.AreEqual(4, _vm.CompletedActivitiesCount);
            Assert.IsTrue(_vm.Activities.All(a => a.IsCompleted));
        }

        [Test]
        public async Task LoadQuestAsync_WhenServiceReturnsError_SetsErrorDetail()
        {
            _mockQuestService.Setup(s => s.GetQuestAsync("QUEST.ERROR", It.IsAny<string>()))
                .ReturnsAsync((null, new ApiErrorResponse { message = "Quest not found", statusCode = 404 }));

            await _vm.LoadQuestAsync("QUEST.ERROR");

            Assert.IsFalse(_vm.IsLoading);
            Assert.IsNotNull(_vm.ErrorDetail);
            Assert.AreEqual("Quest not found", _vm.ErrorMessage);
            Assert.AreEqual(404, _vm.ErrorDetail.statusCode);
        }

        private void MakeQuestCurrent()
        {
            _storeService.SetAppState(new AppState { userCurrentQuestId = "q-100" });
            _vm.SetQuestForTesting(_mockQuest, _mockProgress);
        }

        [Test]
        public void OpenActivity_WhenQuestIsNotCurrent_DoesNotNavigate()
        {
            _storeService.SetAppState(new AppState { userCurrentQuestId = "other-quest-id" });
            _vm.SetQuestForTesting(_mockQuest, _mockProgress);

            string requestedRoute = null;
            _vm.NavigationRequested += (route, args) => requestedRoute = route;

            var quizActivity = new QuestActivityDisplayItem
            {
                Item = new QuestItem { contentType = QuestContentType.Quiz, contentCode = "QUIZ_1" }
            };

            _vm.OpenActivity(quizActivity);

            Assert.IsNull(requestedRoute);
        }

        [Test]
        public void OpenActivity_WhenQuiz_RequestsOpenQuizNavigation()
        {
            string requestedRoute = null;
            Argument[] capturedArgs = null;

            _vm.NavigationRequested += (route, args) =>
            {
                requestedRoute = route;
                capturedArgs = args;
            };

            var quizActivity = new QuestActivityDisplayItem
            {
                Item = new QuestItem { contentType = QuestContentType.Quiz, contentCode = "QUIZ_1" }
            };

            MakeQuestCurrent();
            _vm.OpenActivity(quizActivity);

            Assert.AreEqual(Actions.open_quiz, requestedRoute);
            Assert.IsNotNull(capturedArgs);
            Assert.AreEqual("code", capturedArgs[0].name);
            Assert.AreEqual("QUIZ_1", capturedArgs[0].value);
        }

        [Test]
        public void OpenActivity_WhenFoodFact_RequestsOpenFoodFactNavigation()
        {
            string requestedRoute = null;
            Argument[] capturedArgs = null;

            _vm.NavigationRequested += (route, args) =>
            {
                requestedRoute = route;
                capturedArgs = args;
            };

            var factActivity = new QuestActivityDisplayItem
            {
                Item = new QuestItem { contentType = QuestContentType.FoodFact, contentCode = "FACT_1" }
            };

            MakeQuestCurrent();
            _vm.OpenActivity(factActivity);

            Assert.AreEqual(Actions.open_food_fact, requestedRoute);
            Assert.IsNotNull(capturedArgs);
            Assert.AreEqual("code", capturedArgs[0].name);
            Assert.AreEqual("FACT_1", capturedArgs[0].value);
        }

        [Test]
        public void OpenActivity_WhenMission_RequestsOpenMissionNavigation()
        {
            string requestedRoute = null;
            Argument[] capturedArgs = null;

            _vm.NavigationRequested += (route, args) =>
            {
                requestedRoute = route;
                capturedArgs = args;
            };

            var missionActivity = new QuestActivityDisplayItem
            {
                Item = new QuestItem { contentType = QuestContentType.Mission, contentCode = "MISSION_1" }
            };

            MakeQuestCurrent();
            _vm.OpenActivity(missionActivity);

            Assert.AreEqual(Actions.open_mission, requestedRoute);
            Assert.IsNotNull(capturedArgs);
            Assert.AreEqual("code", capturedArgs[0].name);
            Assert.AreEqual("MISSION_1", capturedArgs[0].value);
        }

        [Test]
        public void OpenActivity_WhenChallenge_RequestsOpenChallengeNavigation()
        {
            string requestedRoute = null;
            Argument[] capturedArgs = null;

            _vm.NavigationRequested += (route, args) =>
            {
                requestedRoute = route;
                capturedArgs = args;
            };

            var challengeActivity = new QuestActivityDisplayItem
            {
                Item = new QuestItem { contentType = "CHALLENGE", contentCode = "CHALLENGE_1" }
            };

            MakeQuestCurrent();
            _vm.OpenActivity(challengeActivity);

            Assert.AreEqual(Actions.open_challenge, requestedRoute);
            Assert.IsNotNull(capturedArgs);
            Assert.AreEqual("code", capturedArgs[0].name);
            Assert.AreEqual("CHALLENGE_1", capturedArgs[0].value);
        }

        [Test]
        public void DisplayTitle_DropsTheTypeTheIconAlreadyTells()
        {
            string Title(string type, string label) => new QuestActivityDisplayItem
            {
                Item = new QuestItem { contentType = type, label = label, contentCode = "CODE_1" }
            }.DisplayTitle;

            Assert.AreEqual("Whole Grain Check", Title(QuestContentType.Challenge, "Challenge: Whole Grain Check"));
            Assert.AreEqual("Protein Every Day", Title(QuestContentType.Mission, "Protein Every Day"));
            Assert.AreEqual("CODE_1", Title(QuestContentType.Quiz, null));
        }

        [Test]
        public void IsCurrentQuest_MatchesUserCurrentQuestId()
        {
            _storeService.SetAppState(new AppState { userCurrentQuestId = "q-100" });

            _vm.SetQuestForTesting(_mockQuest, _mockProgress);

            Assert.IsTrue(_vm.IsCurrentQuest);

            _storeService.SetAppState(new AppState { userCurrentQuestId = "different-quest" });
            _vm.SetQuestForTesting(_mockQuest, _mockProgress);
            Assert.IsFalse(_vm.IsCurrentQuest);
        }

        [Test]
        public void HasOtherActiveQuest_WhenDifferentQuestActive_ReturnsTrue()
        {
            _vm.SetQuestForTesting(_mockQuest, _mockProgress);

            // 1. When no quest is active
            _storeService.SetAppState(new AppState { userCurrentQuestId = "" });
            Assert.IsFalse(_vm.HasOtherActiveQuest);

            // 2. When same quest is active (by ID)
            _storeService.SetAppState(new AppState { userCurrentQuestId = "q-100" });
            Assert.IsFalse(_vm.HasOtherActiveQuest);

            // 3. When same quest is active (by code)
            _storeService.SetAppState(new AppState { userCurrentQuestId = "QUEST.DIET.1" });
            Assert.IsFalse(_vm.HasOtherActiveQuest);

            // 4. When a different quest is active
            _storeService.SetAppState(new AppState { userCurrentQuestId = "other-quest-id" });
            Assert.IsTrue(_vm.HasOtherActiveQuest);
        }

        [Test]
        public async Task StartQuestAsync_UpdatesProfileAndDispatchesAction()
        {
            var mockAuthService = new Mock<IAuthService>();
            mockAuthService.Setup(a => a.UpdateProfileAsync(It.Is<ProfileUpdateRequest>(r => r.currentQuestId == "q-100")))
                .ReturnsAsync((true, (ApiErrorResponse)null));

            var vm = new QuestDetailViewModel(
                _storeService,
                _mockQuestService.Object,
                _mockDimensionService.Object,
                _mockQuizService.Object,
                _mockMissionService.Object,
                _mockChallengeService.Object,
                authService: mockAuthService.Object
            );

            vm.SetQuestForTesting(_mockQuest, _mockProgress);
            Assert.IsFalse(vm.IsCurrentQuest);

            bool success = await vm.StartQuestAsync();

            Assert.IsTrue(success);
            Assert.IsTrue(vm.IsCurrentQuest);
            mockAuthService.Verify(a => a.UpdateProfileAsync(It.Is<ProfileUpdateRequest>(r => r.currentQuestId == "q-100")), Times.Once);
            Assert.Contains("app/setCurrentQuest", _storeService.DispatchedActionTypes);
            Assert.AreEqual("q-100", _storeService.GetAppState().userCurrentQuestId);
        }

        [Test]
        public void PopulateFromQuest_WhenProgressHasReward_DispatchesWalletRewardAndSetsEarnedReward()
        {
            var expectedReward = new ContentReward { xp = 150, points = 50, badgeId = "MASTER_CHEF" };
            var progress = new QuestProgress
            {
                questId = "q-100",
                completed = true,
                progress = 100f,
                reward = expectedReward
            };

            _vm.SetQuestForTesting(_mockQuest, progress);

            Assert.IsNotNull(_vm.EarnedReward);
            Assert.AreSame(expectedReward, _vm.EarnedReward);
            Assert.Contains("app/addWalletReward", _storeService.DispatchedActionTypes);
            Assert.AreEqual(150, _storeService.GetAppState().userXp);
            Assert.AreEqual(50, _storeService.GetAppState().userPoints);
        }

        [Test]
        public void PopulateFromQuest_WhenProgressHasNoReward_DoesNotDispatchWalletReward()
        {
            var progress = new QuestProgress
            {
                questId = "q-100",
                completed = true,
                progress = 100f,
                reward = null
            };

            _vm.SetQuestForTesting(_mockQuest, progress);

            Assert.IsNull(_vm.EarnedReward);
            Assert.IsFalse(_storeService.DispatchedActionTypes.Contains("app/addWalletReward"));
        }

        [Test]
        public void PopulateFromQuest_WithCompletedFoodFact_MarksItemCompleted()
        {
            var foodFactProgress = new[]
            {
                new FoodFactProgressResponse
                {
                    foodFactCode = "FACT_VEG_1",
                    readAt = "2026-09-17T10:00:00Z"
                }
            };

            _vm.SetQuestForTesting(_mockQuest, _mockProgress, foodFactProgress: foodFactProgress);

            var factActivity = _vm.Activities.FirstOrDefault(a => a.Item.contentCode == "FACT_VEG_1");
            Assert.IsNotNull(factActivity);
            Assert.IsTrue(factActivity.IsCompleted);
            Assert.AreEqual(100f, factActivity.Progress);
        }

        [Test]
        public async Task StartQuestAsync_OnSuccess_GoesHome()
        {
            var mockAuthService = new Mock<IAuthService>();
            mockAuthService.Setup(a => a.UpdateProfileAsync(It.IsAny<ProfileUpdateRequest>())).ReturnsAsync((true, (ApiErrorResponse)null));
            var vm = new QuestDetailViewModel(
                _storeService,
                _mockQuestService.Object,
                _mockDimensionService.Object,
                _mockQuizService.Object,
                _mockMissionService.Object,
                _mockChallengeService.Object,
                authService: mockAuthService.Object
            );
            vm.SetQuestForTesting(_mockQuest, _mockProgress);
            string route = null;
            vm.NavigationRequested += (r, _) => route = r;

            Assert.IsTrue(await vm.StartQuestAsync());

            Assert.AreEqual(Actions.go_to_home, route);
        }

        [Test]
        public async Task StartQuestAsync_WithoutOnboardingSurvey_StartsTheQuest()
        {
            // Everyone starts at BEGINNER: the survey is optional and no longer blocks quests (2026-10-12)
            _storeService.SetAppState(new AppState { accessToken = "test-token", tokenType = "Bearer" });
            var mockAuthService = new Mock<IAuthService>();
            mockAuthService.Setup(a => a.UpdateProfileAsync(It.IsAny<ProfileUpdateRequest>())).ReturnsAsync((true, (ApiErrorResponse)null));
            var vm = new QuestDetailViewModel(
                _storeService,
                _mockQuestService.Object,
                _mockDimensionService.Object,
                _mockQuizService.Object,
                _mockMissionService.Object,
                _mockChallengeService.Object,
                authService: mockAuthService.Object
            );
            vm.SetQuestForTesting(_mockQuest, _mockProgress);

            Assert.IsTrue(await vm.StartQuestAsync());
            mockAuthService.Verify(a => a.UpdateProfileAsync(It.IsAny<ProfileUpdateRequest>()), Times.Once);
        }

        [Test]
        public async Task StartQuestAsync_WhenQuestAlreadyCompleted_DoesNotStartIt()
        {
            var mockAuthService = new Mock<IAuthService>();
            var vm = new QuestDetailViewModel(
                _storeService,
                _mockQuestService.Object,
                _mockDimensionService.Object,
                _mockQuizService.Object,
                _mockMissionService.Object,
                _mockChallengeService.Object,
                authService: mockAuthService.Object
            );
            vm.SetQuestForTesting(_mockQuest, new QuestProgress { questId = "q-100", userId = "user-1", completed = true, progress = 100f });

            Assert.IsFalse(vm.CanStartQuest);
            Assert.IsFalse(await vm.StartQuestAsync());
            mockAuthService.Verify(a => a.UpdateProfileAsync(It.IsAny<ProfileUpdateRequest>()), Times.Never);
            Assert.IsTrue(string.IsNullOrEmpty(_storeService.GetAppState().userCurrentQuestId));
        }

        [Test]
        public void CanStartQuest_OnlyForQuestsNotCompletedAndNotActive()
        {
            _storeService.SetAppState(new AppState { userCurrentQuestId = "" });
            _vm.SetQuestForTesting(_mockQuest, _mockProgress);
            Assert.IsTrue(_vm.CanStartQuest);

            _storeService.SetAppState(new AppState { userCurrentQuestId = "q-100" });
            _vm.SetQuestForTesting(_mockQuest, _mockProgress);
            Assert.IsFalse(_vm.CanStartQuest);
        }
            [Test]
        public void Activities_RunningMission_HasItsFraction()
        {
            var quest = new Quest
            {
                id = "q-200",
                items = new[]
                {
                    new QuestItem { contentType = QuestContentType.Mission, contentCode = "M.B1.1", label = "Mission one", sortOrder = 1 },
                    new QuestItem { contentType = QuestContentType.Mission, contentCode = "M.B1.2", label = "Mission two", sortOrder = 2 },
                    new QuestItem { contentType = QuestContentType.Mission, contentCode = "M.B1.3", label = "Mission three", sortOrder = 3 },
                    new QuestItem { contentType = QuestContentType.Quiz, contentCode = "QUIZ_1", sortOrder = 4 }
                }
            };
            var missionProgress = new[]
            {
                new MissionProgress { missionId = "id-1", missionCode = "M.B1.1", progress = 14.2857f },
                new MissionProgress { missionId = "id-2", missionCode = "M.B1.2", progress = 100f, completed = true }
            };

            _storeService.SetAppState(new AppState { userCurrentQuestId = "q-200" });
            _vm.SetQuestForTesting(quest, new QuestProgress { questId = "q-200", progress = 0f }, missionProgress: missionProgress);

            Dictionary<string, QuestActivityDisplayItem> byCode = _vm.Activities.ToDictionary(a => a.Item.contentCode);
            Assert.AreEqual(HomeQuestAgenda.FractionOf("M.B1.1", 14.2857f), byCode["M.B1.1"].MissionFraction);
            Assert.IsNull(byCode["M.B1.2"].MissionFraction, "completed missions already show the completed node");
            Assert.AreEqual(HomeQuestAgenda.FractionOf("M.B1.3", 0f), byCode["M.B1.3"].MissionFraction);
            Assert.IsNull(byCode["QUIZ_1"].MissionFraction);
        }

        [Test]
        public void Activities_OfAQuestThatIsNotActive_HaveNoProgress()
        {
            var quest = new Quest
            {
                id = "q-202",
                items = new[]
                {
                    new QuestItem { contentType = QuestContentType.Mission, contentCode = "M.B1.1", label = "Never started", sortOrder = 1 },
                    new QuestItem { contentType = QuestContentType.Mission, contentCode = "M.B1.2", label = "Left halfway", sortOrder = 2 }
                }
            };
            _storeService.SetAppState(new AppState { userCurrentQuestId = "other-quest-id" });

            _vm.SetQuestForTesting(quest, null, missionProgress: new[] { new MissionProgress { missionId = "id-2", missionCode = "M.B1.2", progress = 40f } });

            Assert.IsTrue(_vm.Activities.All(a => a.MissionFraction == null && a.ScheduleDay == null));
            Assert.IsFalse(_vm.Activities.Any(a => a.CanStart));
        }

        [Test]
        public void Activities_FailedMission_IsFailedNotCompleted_AndHasNoProgress()
        {
            var quest = new Quest
            {
                id = "q-201",
                items = new[]
                {
                    new QuestItem { contentType = QuestContentType.Mission, contentCode = "M.A1.2", label = "Protein", sortOrder = 1 }
                }
            };
            var missionProgress = new[]
            {
                new MissionProgress { missionId = "id-1", missionCode = "M.A1.2", progress = 100f, status = ProgressStatus.Failed }
            };

            _vm.SetQuestForTesting(quest, new QuestProgress { questId = "q-201", progress = 0f }, missionProgress: missionProgress);

            QuestActivityDisplayItem item = _vm.Activities.Single();
            Assert.IsFalse(item.IsCompleted);
            Assert.IsTrue(item.IsFailed);
            Assert.IsNull(item.MissionFraction, "a failed mission shows that it can be tried again, not a bar");
            Assert.AreEqual(0, _vm.CompletedActivitiesCount);
        }
    
        [Test]
        public async Task LoadQuestAsync_CurrentQuest_UsesCurrentQuestEndpoint_Only()
        {
            AppState state = _storeService.GetAppState();
            state.userCurrentQuestId = "q-100";
            _storeService.SetAppState(state);
            _mockDimensionService.Setup(s => s.GetDimension("DIET_CHANGES")).Returns(_mockDimension);
            _mockGamification.Setup(g => g.GetCurrentQuestAsync()).ReturnsAsync((new CurrentQuest
            {
                questId = "q-100",
                questCode = "QUEST.DIET.1",
                name = "Healthy diet",
                description = "Desc",
                dimensionCode = "DIET_CHANGES",
                level = "BEGINNER",
                progress = 25f,
                items = new[]
                {
                    new CurrentQuestItem { contentType = QuestContentType.Mission, contentCode = "M1", title = "Mission 1", status = CurrentQuestItemStatus.Failed, progress = 30f, sortOrder = 2 },
                    new CurrentQuestItem { contentType = QuestContentType.Quiz, contentCode = "Q1", title = "Quiz 1", status = CurrentQuestItemStatus.Completed, progress = 100f, sortOrder = 1 },
                    new CurrentQuestItem { contentType = QuestContentType.Mission, contentCode = "M2", title = "Mission 2", status = CurrentQuestItemStatus.InProgress, progress = 40f, sortOrder = 3 },
                },
            }, (ApiErrorResponse)null));

            await _vm.LoadQuestAsync("q-100");

            Assert.AreEqual("QUEST.DIET.1", _vm.QuestCode);
            Assert.AreEqual("Healthy diet", _vm.QuestTitle);
            Assert.AreEqual("DIET_CHANGES", _vm.DimensionCode);
            Assert.AreEqual(3, _vm.TotalActivitiesCount);
            Assert.AreEqual(1, _vm.CompletedActivitiesCount);
            Assert.AreEqual("Quiz 1", _vm.Activities[0].Title);
            Assert.IsTrue(_vm.Activities[0].IsCompleted);
            Assert.IsTrue(_vm.Activities[1].IsFailed);
            Assert.AreEqual(0.4f, _vm.Activities[2].MissionFraction);
            _mockQuestService.Verify(s => s.GetQuestAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
            _mockMissionService.Verify(s => s.GetUserProgressListAsync(It.IsAny<string>()), Times.Never);
        }

        [Test]
        public async Task LoadQuestAsync_OtherQuest_KeepsQuestEndpoints()
        {
            AppState state = _storeService.GetAppState();
            state.userCurrentQuestId = "another-quest";
            _storeService.SetAppState(state);
            _mockQuestService.Setup(s => s.GetQuestAsync("QUEST.DIET.1", It.IsAny<string>()))
                .ReturnsAsync((_mockQuest, null));

            await _vm.LoadQuestAsync("QUEST.DIET.1");

            _mockGamification.Verify(g => g.GetCurrentQuestAsync(), Times.Never);
            _mockQuestService.Verify(s => s.GetQuestAsync("QUEST.DIET.1", It.IsAny<string>()), Times.Once);
        }

        private void SetCurrentQuestWithMission(DateTime? startedAt, bool reportStart = true)
        {
            AppState state = _storeService.GetAppState();
            state.userCurrentQuestId = "q-100";
            _storeService.SetAppState(state);
            _mockDimensionService.Setup(s => s.GetDimension("DIET_CHANGES")).Returns(_mockDimension);
            var mission = new CurrentQuestItem
            {
                contentType = QuestContentType.Mission, contentCode = "M.B1.3", title = "Less meat",
                status = startedAt.HasValue ? CurrentQuestItemStatus.InProgress : CurrentQuestItemStatus.NotStarted,
                progress = 0f, sortOrder = 1
            };
            if (reportStart)
            {
                mission.startedAt = startedAt;
            }
            _mockGamification.Setup(g => g.GetCurrentQuestAsync()).ReturnsAsync((new CurrentQuest
            {
                questId = "q-100", questCode = "QUEST.DIET.1", name = "Diet", dimensionCode = "DIET_CHANGES", level = "BEGINNER",
                items = new[] { mission },
            }, (ApiErrorResponse)null));
        }

        [Test]
        public async Task CurrentQuest_MissionNotStarted_CanStartWithoutProgress()
        {
            SetCurrentQuestWithMission(null);

            await _vm.LoadQuestAsync("q-100");

            Assert.IsTrue(_vm.Activities[0].CanStart);
            Assert.IsNull(_vm.Activities[0].MissionFraction);
            Assert.IsNull(_vm.Activities[0].ScheduleDay);
        }

        [Test]
        public async Task CurrentQuest_MissionStarted_ShowsItsDay()
        {
            SetCurrentQuestWithMission(DateTime.UtcNow.AddDays(-2.5));

            await _vm.LoadQuestAsync("q-100");

            Assert.IsFalse(_vm.Activities[0].CanStart);
            Assert.AreEqual(3, _vm.Activities[0].ScheduleDay);
        }

        [Test]
        public async Task CurrentQuest_BackendWithoutStartTimes_NeverOffersStart()
        {
            SetCurrentQuestWithMission(null, reportStart: false);

            await _vm.LoadQuestAsync("q-100");

            Assert.IsFalse(_vm.Activities[0].CanStart);
        }

        [Test]
        public async Task StartMissionAsync_SendsTheMeatCount_AndReloads()
        {
            SetCurrentQuestWithMission(null);
            await _vm.LoadQuestAsync("q-100");
            var started = new MissionProgress { missionCode = "M.B1.3", status = ProgressStatus.InProgress, startedAt = DateTime.UtcNow };
            _mockMissionService.Setup(m => m.StartMissionProgressAsync("M.B1.3", 3, null)).ReturnsAsync((started, (ApiErrorResponse)null));

            Assert.AreSame(started, await _vm.StartMissionAsync(_vm.Activities[0], 3));

            _mockMissionService.Verify(m => m.StartMissionProgressAsync("M.B1.3", 3, null), Times.Once);
            _mockGamification.Verify(g => g.GetCurrentQuestAsync(), Times.Exactly(2));
        }

        [Test]
        public async Task StartMissionAsync_Error_IsKeptAfterTheReload()
        {
            SetCurrentQuestWithMission(null);
            await _vm.LoadQuestAsync("q-100");
            var error = new ApiErrorResponse { message = "x" };
            _mockMissionService.Setup(m => m.StartMissionProgressAsync("M.B1.3", null, null)).ReturnsAsync(((MissionProgress)null, error));

            Assert.IsNull(await _vm.StartMissionAsync(_vm.Activities[0], null));

            Assert.AreSame(error, _vm.ErrorDetail);
            _mockGamification.Verify(g => g.GetCurrentQuestAsync(), Times.Exactly(2));
        }

        [Test]
        public async Task CurrentQuest_CompletedSinceLastShown_IsNewOnce()
        {
            CurrentQuestItem Quiz(string code, bool done) => new CurrentQuestItem
            {
                contentType = QuestContentType.Quiz, contentCode = code,
                status = done ? CurrentQuestItemStatus.Completed : CurrentQuestItemStatus.NotStarted
            };
            async Task<string[]> NewOnes(params CurrentQuestItem[] items)
            {
                _mockGamification.Setup(g => g.GetCurrentQuestAsync()).ReturnsAsync((new CurrentQuest { questId = "q-100", items = items }, (ApiErrorResponse)null));
                await _vm.LoadQuestAsync("q-100");
                return _vm.Activities.Where(a => a.IsNew).Select(a => a.Item.contentCode).ToArray();
            }
            AppState state = _storeService.GetAppState();
            state.userCurrentQuestId = "q-100";
            string firstUser = Guid.NewGuid().ToString();
            state.userId = firstUser;
            _storeService.SetAppState(state);

            CollectionAssert.IsEmpty(await NewOnes(Quiz("Q1", false), Quiz("Q2", true)), "first time shown");
            CollectionAssert.AreEqual(new[] { "Q1" }, await NewOnes(Quiz("Q1", true), Quiz("Q2", true)));
            CollectionAssert.AreEqual(new[] { "Q2", "Q1" }, _vm.Activities.OrderBy(a => a.CompletedOrder).Select(a => a.Item.contentCode), "the newest goes last");
            CollectionAssert.IsEmpty(await NewOnes(Quiz("Q1", true), Quiz("Q2", true)), "already shown");

            // Another user on the same phone
            state = _storeService.GetAppState();
            state.userId = Guid.NewGuid().ToString();
            _storeService.SetAppState(state);
            CollectionAssert.IsEmpty(await NewOnes(Quiz("Q1", true), Quiz("Q2", true)));

            UnityEngine.PlayerPrefs.DeleteKey(QuestCompletionOrder.PrefsKey(firstUser));
            UnityEngine.PlayerPrefs.DeleteKey(QuestCompletionOrder.PrefsKey(state.userId));
        }

        private void SetCurrentQuest(bool completed, float progress)
        {
            AppState state = _storeService.GetAppState();
            state.userCurrentQuestId = "q-100";
            _storeService.SetAppState(state);
            _mockDimensionService.Setup(s => s.GetDimension("DIET_CHANGES")).Returns(_mockDimension);
            _mockGamification.Setup(g => g.GetCurrentQuestAsync()).ReturnsAsync((new CurrentQuest
            {
                questId = "q-100", questCode = "QUEST.DIET.1", name = "Diet", dimensionCode = "DIET_CHANGES", level = "BEGINNER",
                completed = completed, progress = progress,
                items = new[]
                {
                    new CurrentQuestItem { contentType = QuestContentType.Quiz, contentCode = "Q1", title = "Quiz 1", status = CurrentQuestItemStatus.Completed, progress = 100f, sortOrder = 1 },
                },
            }, (ApiErrorResponse)null));
        }

        [Test]
        public async Task LoadQuestAsync_CurrentQuestCompleted_GoesHomeForTheRewards()
        {
            SetCurrentQuest(completed: true, progress: 100f);
            var routes = new List<string>();
            _vm.NavigationRequested += (route, _) => routes.Add(route);

            await _vm.LoadQuestAsync("q-100");

            CollectionAssert.AreEqual(new[] { Actions.go_to_home }, routes);
        }

        [Test]
        public async Task LoadQuestAsync_CurrentQuestInProgress_StaysOnTheDetail()
        {
            SetCurrentQuest(completed: false, progress: 50f);
            var routes = new List<string>();
            _vm.NavigationRequested += (route, _) => routes.Add(route);

            await _vm.LoadQuestAsync("q-100");

            CollectionAssert.IsEmpty(routes);
        }

        [Test]
        public async Task LoadQuestAsync_OtherCompletedQuest_StaysOnTheDetail()
        {
            AppState state = _storeService.GetAppState();
            state.userCurrentQuestId = "another-quest";
            _storeService.SetAppState(state);
            _mockQuestService.Setup(s => s.GetQuestAsync("QUEST.DIET.1", It.IsAny<string>()))
                .ReturnsAsync((_mockQuest, null));
            _mockQuestService.Setup(s => s.GetQuestProgressAsync("QUEST.DIET.1", It.IsAny<string>()))
                .ReturnsAsync((new QuestProgress { questId = "q-100", completed = true, progress = 100f }, null));
            var routes = new List<string>();
            _vm.NavigationRequested += (route, _) => routes.Add(route);

            await _vm.LoadQuestAsync("QUEST.DIET.1");

            Assert.IsTrue(_vm.IsCompleted);
            CollectionAssert.IsEmpty(routes);
        }

        [Test]
        public async Task LoadQuestAsync_CurrentQuestCompletedWithoutCurrentQuestEndpoint_GoesHome()
        {
            // The server has no current quest any more, but the app still holds it: Home's safety net clears it
            AppState state = _storeService.GetAppState();
            state.userCurrentQuestId = "q-100";
            _storeService.SetAppState(state);
            _mockGamification.Setup(g => g.GetCurrentQuestAsync()).ReturnsAsync(((CurrentQuest)null, (ApiErrorResponse)null));
            _mockQuestService.Setup(s => s.GetQuestAsync("q-100", It.IsAny<string>()))
                .ReturnsAsync((_mockQuest, null));
            _mockQuestService.Setup(s => s.GetQuestProgressAsync("q-100", It.IsAny<string>()))
                .ReturnsAsync((new QuestProgress { questId = "q-100", completed = true, progress = 100f }, null));
            var routes = new List<string>();
            _vm.NavigationRequested += (route, _) => routes.Add(route);

            await _vm.LoadQuestAsync("q-100");

            CollectionAssert.AreEqual(new[] { Actions.go_to_home }, routes);
        }
    }
}
