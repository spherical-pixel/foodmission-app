using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Moq;
using NUnit.Framework;
using Unity.AppUI.Navigation;
using Unity.AppUI.Navigation.Generated;
using UnityEngine.TestTools;
using UnityEngine;
using System.Linq;

namespace eu.foodmission.platform.Tests
{
    [TestFixture]
    public class QuizzesViewModelTests
    {
        private Mock<IQuizService> _mockQuizService;
        private Mock<IDimensionService> _mockDimensionService;
        private TestStoreService _storeService;
        private QuizzesViewModel _vm;
        private Func<bool> _originalOverride;
        private bool _originalDevUnlocks;

        private Dimension[] _mockDimensions;
        private Quiz[] _mockQuizzes;
        private QuizProgress[] _mockProgress;

        [SetUp]
        public void SetUp()
        {
            _originalOverride = FoodProductFlow.UseDirectClientOverride;
            _originalDevUnlocks = DevUnlocks.All;
            DevUnlocks.All = false;
            FoodProductFlow.UseDirectClientOverride = () => false;

            _mockQuizService = new Mock<IQuizService>();
            _mockDimensionService = new Mock<IDimensionService>();
            _storeService = new TestStoreService();
            _storeService.SetAppState(new AppState
            {
                accessToken = "test-token",
                tokenType = "Bearer",
                lang = "es"
            });

            _mockDimensions = new[]
            {
                new Dimension
                {
                    id = "dim-1",
                    code = "DIET_CHANGES",
                    name = "Cambios en la dieta",
                    sortOrder = 1,
                    topics = new[]
                    {
                        new Topic { id = "top-1", code = "REDUCING_MEAT_CONSUMPTION", name = "Reducción de carne", dimensionId = "dim-1", sortOrder = 1 },
                        new Topic { id = "top-2", code = "ALTERNATIVE_STAPLE_FOODS", name = "Alimentos básicos alternativos", dimensionId = "dim-1", sortOrder = 2 }
                    }
                },
                new Dimension
                {
                    id = "dim-2",
                    code = "FOOD_WASTE",
                    name = "Desperdicio de comida",
                    sortOrder = 2,
                    topics = new[]
                    {
                        new Topic { id = "top-3", code = "PLATE_WASTE", name = "Restos del plato", dimensionId = "dim-2", sortOrder = 1 }
                    }
                }
            };

            _mockQuizzes = new[]
            {
                new Quiz
                {
                    id = "q-1",
                    code = "Q1.1.2",
                    topicId = "top-1",
                    question = "¿Segunda pregunta?",
                    level = QuizLevel.Beginner
                },
                new Quiz
                {
                    id = "q-2",
                    code = "Q1.1.1",
                    topicId = "top-1",
                    question = "¿Primera pregunta?",
                    level = QuizLevel.Intermediate
                },
                new Quiz
                {
                    id = "q-3",
                    code = "Q1.2.1",
                    topicId = "top-2",
                    question = "¿Pregunta staples?",
                    level = QuizLevel.Advanced
                },
                new Quiz
                {
                    id = "q-4",
                    code = "Q5.1.1",
                    topicId = "top-3",
                    question = "¿Pregunta desperdicio?",
                    level = QuizLevel.Beginner
                }
            };

            _mockProgress = new[]
            {
                new QuizProgress
                {
                    quizId = "q-2",
                    quizCode = "Q1.1.1",
                    completed = true,
                    isCorrect = true
                }
            };

            _mockDimensionService.Setup(d => d.IsLoaded).Returns(true);
            _mockDimensionService.Setup(d => d.GetAllDimensions()).Returns(_mockDimensions);
            _mockDimensionService.Setup(d => d.GetTopicsForDimension("DIET_CHANGES")).Returns(_mockDimensions[0].topics);
            _mockDimensionService.Setup(d => d.GetTopicsForDimension("FOOD_WASTE")).Returns(_mockDimensions[1].topics);

            _mockQuizService.Setup(q => q.GetQuizzesAsync(It.IsAny<QuizFilterParams>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>()))
                .ReturnsAsync((new PaginatedQuizResponse { data = _mockQuizzes, meta = new PaginationMeta { total = 4 } }, null));

            _mockQuizService.Setup(q => q.GetUserProgressListAsync(It.IsAny<string>()))
                .ReturnsAsync((_mockProgress, null));

            _vm = new QuizzesViewModel(_storeService, _mockQuizService.Object, _mockDimensionService.Object);
        }

        [TearDown]
        public void TearDown()
        {
            FoodProductFlow.UseDirectClientOverride = _originalOverride;
            DevUnlocks.All = _originalDevUnlocks;
            _vm?.Dispose();
            _storeService?.Dispose();
        }

        [Test]
        public void Constructor_InitializesWithDefaults()
        {
            Assert.IsFalse(_vm.IsLoading);
            Assert.AreEqual(QuizFilterLevel.All, _vm.SelectedLevel);
            Assert.AreEqual(QuizFilterStatus.All, _vm.SelectedStatus);
            Assert.IsNull(_vm.ErrorDetail);
            Assert.IsNull(_vm.ErrorMessage);
            Assert.AreEqual(0, _vm.DisplayGroups.Count);
        }

        [Test]
        public async Task LoadDataAsync_PopulatesGroups_AndSortsQuizzesByCode()
        {
            await _vm.LoadDataAsync();

            Assert.IsFalse(_vm.IsLoading);
            Assert.AreEqual(4, _vm.TotalQuizzesCount);
            Assert.AreEqual(1, _vm.CompletedQuizzesCount);
            Assert.AreEqual(2, _vm.DisplayGroups.Count);

            // First Dimension: DIET_CHANGES
            var dim1Group = _vm.DisplayGroups[0];
            Assert.AreEqual("DIET_CHANGES", dim1Group.Dimension.code);
            Assert.AreEqual(1, dim1Group.TotalCount, "only the user's level");
            Assert.AreEqual(0, dim1Group.CompletedCount, "the completed quiz is of another level");
            Assert.AreEqual(2, dim1Group.Topics.Count);

            // First Topic under DIET_CHANGES: REDUCING_MEAT_CONSUMPTION
            var topic1 = dim1Group.Topics[0];
            Assert.AreEqual("REDUCING_MEAT_CONSUMPTION", topic1.Topic.code);
            Assert.AreEqual(2, topic1.Quizzes.Count);

            // Verifies sort order: Q1.1.1 should precede Q1.1.2
            Assert.AreEqual("Q1.1.1", topic1.Quizzes[0].Quiz.code);
            Assert.IsTrue(topic1.Quizzes[0].IsCompleted);
            Assert.AreEqual(true, topic1.Quizzes[0].IsCorrect);

            Assert.AreEqual("Q1.1.2", topic1.Quizzes[1].Quiz.code);
            Assert.IsFalse(topic1.Quizzes[1].IsCompleted);

            // Second Dimension: FOOD_WASTE
            var dim2Group = _vm.DisplayGroups[1];
            Assert.AreEqual("FOOD_WASTE", dim2Group.Dimension.code);
            Assert.AreEqual(1, dim2Group.TotalCount);
            Assert.AreEqual(0, dim2Group.CompletedCount);
        }

        [Test]
        public async Task LoadDataAsync_OnApiError_SetsErrorDetail()
        {
            _mockQuizService.Setup(q => q.GetQuizzesAsync(It.IsAny<QuizFilterParams>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>()))
                .ReturnsAsync((null, new ApiErrorResponse { message = "Failed to load quizzes" }));

            await _vm.LoadDataAsync();

            Assert.IsFalse(_vm.IsLoading);
            Assert.IsNotNull(_vm.ErrorDetail);
            Assert.AreEqual("Failed to load quizzes", _vm.ErrorMessage);
            Assert.AreEqual(0, _vm.DisplayGroups.Count);
        }

        [Test]
        public async Task SetLevelFilter_FiltersQuizzesByLevel()
        {
            await _vm.LoadDataAsync();

            // Filter by BEGINNER
            _vm.SetLevelFilter(QuizLevel.Beginner);
            Assert.AreEqual(QuizLevel.Beginner, _vm.SelectedLevel);
            Assert.AreEqual(2, _vm.TotalQuizzesCount); // Q1.1.2 and Q5.1.1
            Assert.AreEqual(0, _vm.CompletedQuizzesCount);

            // Filter by ADVANCED
            _vm.SetLevelFilter(QuizLevel.Advanced);
            Assert.AreEqual(QuizLevel.Advanced, _vm.SelectedLevel);
            Assert.AreEqual(1, _vm.TotalQuizzesCount); // Q1.2.1
            Assert.AreEqual(1, _vm.DisplayGroups.Count);
            Assert.AreEqual("DIET_CHANGES", _vm.DisplayGroups[0].Dimension.code);

            // Reset to ALL
            _vm.SetLevelFilter(QuizFilterLevel.All);
            Assert.AreEqual(4, _vm.TotalQuizzesCount);
        }

        [Test]
        public async Task SetStatusFilter_FiltersQuizzesByCompletion()
        {
            await _vm.LoadDataAsync();

            // Completed filter
            _vm.SetStatusFilter(QuizFilterStatus.Completed);
            Assert.AreEqual(QuizFilterStatus.Completed, _vm.SelectedStatus);
            Assert.AreEqual(1, _vm.DisplayGroups.Count);
            Assert.AreEqual(1, _vm.DisplayGroups[0].Topics[0].Quizzes.Count);
            Assert.AreEqual("Q1.1.1", _vm.DisplayGroups[0].Topics[0].Quizzes[0].Quiz.code);

            // Pending filter
            _vm.SetStatusFilter(QuizFilterStatus.Pending);
            Assert.AreEqual(QuizFilterStatus.Pending, _vm.SelectedStatus);
            Assert.AreEqual(2, _vm.DisplayGroups.Count);
            Assert.AreEqual(3, _vm.TotalQuizzesCount - _vm.CompletedQuizzesCount);
        }

        [Test]
        public async Task ToggleDimensionExpanded_TogglesExpandedState()
        {
            await _vm.LoadDataAsync();

            Assert.IsFalse(_vm.DisplayGroups[0].IsExpanded);

            _vm.ToggleDimensionExpanded("DIET_CHANGES");
            Assert.IsTrue(_vm.DisplayGroups[0].IsExpanded);

            _vm.ToggleDimensionExpanded("DIET_CHANGES");
            Assert.IsFalse(_vm.DisplayGroups[0].IsExpanded);
        }

        [Test]
        public void OpenQuiz_RaisesNavigationRequested_WithQuizCodeAndId()
        {
            string requestedAction = null;
            Argument[] requestedArgs = null;

            _vm.NavigationRequested += (action, args) =>
            {
                requestedAction = action;
                requestedArgs = args;
            };

            var quiz = new Quiz { id = "quiz-123", code = "Q1.1.1" };
            _vm.OpenQuiz(quiz);

            Assert.AreEqual(Actions.open_quiz, requestedAction);
            Assert.IsNotNull(requestedArgs);
            Assert.AreEqual(2, requestedArgs.Length);
            Assert.AreEqual("code", requestedArgs[0].name);
            Assert.AreEqual("Q1.1.1", requestedArgs[0].value);
            Assert.AreEqual("id", requestedArgs[1].name);
            Assert.AreEqual("quiz-123", requestedArgs[1].value);
        }

        [Test]
        public async Task LanguageChange_TriggersReload()
        {
            await _vm.LoadDataAsync();

            _mockQuizService.Invocations.Clear();

            _storeService.store.Dispatch(AppActions.setLanguage.Invoke("en"));

            // Allow async handler to run
            await Task.Yield();

            _mockQuizService.Verify(q => q.GetQuizzesAsync(It.IsAny<QuizFilterParams>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>()), Times.AtLeastOnce());
        }

        [Test]
        public async Task LoadDataAsync_QuizWithIncorrectAnswer_IsNotMarkedCompleted()
        {
            var progressWithIncorrect = new[]
            {
                new QuizProgress
                {
                    quizId = "q-2",
                    quizCode = "Q1.1.1",
                    completed = true,
                    isCorrect = false // Answered but incorrect
                }
            };

            _mockQuizService.Setup(q => q.GetUserProgressListAsync(It.IsAny<string>()))
                .ReturnsAsync((progressWithIncorrect, null));

            await _vm.LoadDataAsync();

            Assert.AreEqual(0, _vm.CompletedQuizzesCount);
            Assert.AreEqual(4, _vm.TotalQuizzesCount);

            var quizItem = _vm.DisplayGroups[0].Topics[0].Quizzes.First(q => q.Quiz.code == "Q1.1.1");
            Assert.IsFalse(quizItem.IsCompleted);
            Assert.AreEqual(false, quizItem.IsCorrect);
        }

        [Test]
        public async Task OpenRandomQuizFallback_SelectsPendingQuiz_WhenAvailable()
        {
            await _vm.LoadDataAsync();

            string requestedAction = null;
            Argument[] requestedArgs = null;
            _vm.NavigationRequested += (action, args) =>
            {
                requestedAction = action;
                requestedArgs = args;
            };

            // Selected level Beginner: pending are Q1.1.2 and Q5.1.1
            _vm.SetLevelFilter(QuizLevel.Beginner);
            _vm.OpenRandomQuizFallback();

            Assert.AreEqual(Actions.open_quiz, requestedAction);
            Assert.IsNotNull(requestedArgs);
            string chosenCode = requestedArgs.First(a => a.name == "code").value;
            Assert.IsTrue(chosenCode == "Q1.1.2" || chosenCode == "Q5.1.1");
        }

        [Test]
        public async Task OpenRandomQuizFallback_SelectsAnyQuiz_WhenAllMatchingCompleted()
        {
            // All beginner quizzes completed
            var progressAllBeginner = new[]
            {
                new QuizProgress { quizId = "q-1", quizCode = "Q1.1.2", completed = true, isCorrect = true },
                new QuizProgress { quizId = "q-4", quizCode = "Q5.1.1", completed = true, isCorrect = true }
            };

            _mockQuizService.Setup(q => q.GetUserProgressListAsync(It.IsAny<string>()))
                .ReturnsAsync((progressAllBeginner, null));

            await _vm.LoadDataAsync();

            string requestedAction = null;
            Argument[] requestedArgs = null;
            _vm.NavigationRequested += (action, args) =>
            {
                requestedAction = action;
                requestedArgs = args;
            };

            _vm.SetLevelFilter(QuizLevel.Beginner);
            _vm.OpenRandomQuizFallback();

            Assert.AreEqual(Actions.open_quiz, requestedAction);
            Assert.IsNotNull(requestedArgs);
            string chosenCode = requestedArgs.First(a => a.name == "code").value;
            Assert.IsTrue(chosenCode == "Q1.1.2" || chosenCode == "Q5.1.1");
        }

        [Test]
        public void OpenRandomQuizFallback_DoesNothing_WhenNoQuizzesLoaded()
        {
            string requestedAction = null;
            _vm.NavigationRequested += (action, args) => requestedAction = action;

            _vm.OpenRandomQuizFallback();

            Assert.IsNull(requestedAction);
        }

        // --- OpenRandomQuizAsync tests ---

        [Test]
        public async Task OpenRandomQuizAsync_WhenBackendReturnsQuiz_NavigatesToIt()
        {
            var randomQuiz = new Quiz { id = "q-rand", code = "Q9.9.9", level = QuizLevel.Beginner };
            _mockQuizService.Setup(q => q.GetRandomQuizAsync(It.IsAny<QuizFilterParams>(), It.IsAny<string>()))
                .ReturnsAsync((randomQuiz, (ApiErrorResponse)null));

            string requestedAction = null;
            Argument[] requestedArgs = null;
            _vm.NavigationRequested += (action, args) =>
            {
                requestedAction = action;
                requestedArgs = args;
            };

            await _vm.OpenRandomQuizAsync();

            Assert.AreEqual(Actions.open_quiz, requestedAction);
            Assert.IsNotNull(requestedArgs);
            Assert.AreEqual("Q9.9.9", requestedArgs.First(a => a.name == "code").value);
            Assert.AreEqual("q-rand", requestedArgs.First(a => a.name == "id").value);
            Assert.IsFalse(_vm.IsLoading);
        }

        [Test]
        public async Task OpenRandomQuizAsync_When404_FallsBackToClientSide()
        {
            // Backend returns (null, null) -> 404 no unseen quiz
            _mockQuizService.Setup(q => q.GetRandomQuizAsync(It.IsAny<QuizFilterParams>(), It.IsAny<string>()))
                .ReturnsAsync(((Quiz)null, (ApiErrorResponse)null));

            await _vm.LoadDataAsync();

            string requestedAction = null;
            Argument[] requestedArgs = null;
            _vm.NavigationRequested += (action, args) =>
            {
                requestedAction = action;
                requestedArgs = args;
            };

            await _vm.OpenRandomQuizAsync();

            // Should fallback to client-side and still navigate
            Assert.AreEqual(Actions.open_quiz, requestedAction);
            Assert.IsNotNull(requestedArgs);
            Assert.IsFalse(_vm.IsLoading);
        }

        [Test]
        public async Task OpenRandomQuizAsync_WhenError_FallsBackToClientSide()
        {
            // Backend returns an error
            _mockQuizService.Setup(q => q.GetRandomQuizAsync(It.IsAny<QuizFilterParams>(), It.IsAny<string>()))
                .ReturnsAsync(((Quiz)null, new ApiErrorResponse { message = "Server error" }));

            await _vm.LoadDataAsync();

            await _vm.OpenRandomQuizAsync();

            Assert.IsNotNull(_vm.ErrorDetail);
            Assert.AreEqual("Server error", _vm.ErrorMessage);
            Assert.IsFalse(_vm.IsLoading);
        }

        [Test]
        public async Task OpenRandomQuizAsync_PassesLevelFilter()
        {
            var randomQuiz = new Quiz { id = "q-beg", code = "Q1.1.2", level = QuizLevel.Beginner };
            QuizFilterParams capturedFilters = null;

            _mockQuizService.Setup(q => q.GetRandomQuizAsync(It.IsAny<QuizFilterParams>(), It.IsAny<string>()))
                .Callback<QuizFilterParams, string>((f, l) => capturedFilters = f)
                .ReturnsAsync((randomQuiz, (ApiErrorResponse)null));

            _vm.SetLevelFilter(QuizLevel.Beginner);
            await _vm.OpenRandomQuizAsync();

            Assert.IsNotNull(capturedFilters);
            Assert.AreEqual(QuizLevel.Beginner, capturedFilters.level);
        }

        [Test]
        public async Task OpenRandomQuizAsync_PassesNoFilter_WhenLevelIsAll()
        {
            var randomQuiz = new Quiz { id = "q-any", code = "Q2.1.1", level = QuizLevel.Intermediate };
            QuizFilterParams capturedFilters = null;

            _mockQuizService.Setup(q => q.GetRandomQuizAsync(It.IsAny<QuizFilterParams>(), It.IsAny<string>()))
                .Callback<QuizFilterParams, string>((f, l) => capturedFilters = f)
                .ReturnsAsync((randomQuiz, (ApiErrorResponse)null));

            _vm.SetLevelFilter(QuizFilterLevel.All);
            await _vm.OpenRandomQuizAsync();

            Assert.IsNull(capturedFilters);
        }

        [Test]
        public async Task OpenRandomQuizAsync_WhenException_FallsBackToClientSide()
        {
            _mockQuizService.Setup(q => q.GetRandomQuizAsync(It.IsAny<QuizFilterParams>(), It.IsAny<string>()))
                .ThrowsAsync(new Exception("Network timeout"));
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Error, new System.Text.RegularExpressions.Regex(@"\[QuizzesViewModel\] OpenRandomQuizAsync failed"));

            await _vm.LoadDataAsync();

            string requestedAction = null;
            _vm.NavigationRequested += (action, args) => requestedAction = action;

            await _vm.OpenRandomQuizAsync();

            // Should fallback to client-side and still navigate
            Assert.AreEqual(Actions.open_quiz, requestedAction);
            Assert.IsFalse(_vm.IsLoading);
        }
    
        [Test]
        public void Goals_HideOtherDimensions_ButKeepAnsweredQuizzes()
        {
            GoalContentFilter.Enabled = true;
            try
            {
                _storeService.SetAppState(new AppState { accessToken = "test-token", lang = "es", userGoals = new[] { "PLATE_WASTE" } });
                _mockDimensionService.Setup(d => d.GetDimensionForTopic("top-1")).Returns(_mockDimensions[0]);
                _mockDimensionService.Setup(d => d.GetDimensionForTopic("top-2")).Returns(_mockDimensions[0]);
                _mockDimensionService.Setup(d => d.GetDimensionForTopic("top-3")).Returns(_mockDimensions[1]);

                _vm.SetRawDataForTesting(_mockQuizzes, _mockProgress);

                var codes = _vm.DisplayGroups.SelectMany(g => g.Topics).SelectMany(t => t.Quizzes).Select(i => i.Quiz.code).ToList();
                CollectionAssert.AreEquivalent(new[] { "Q1.1.1", "Q5.1.1" }, codes);
                Assert.AreEqual(2, _vm.TotalQuizzesCount);
                Assert.IsTrue(_vm.HasGoalHiddenContent);
            }
            finally
            {
                GoalContentFilter.Enabled = false;
            }
        }

        [Test]
        public void Goals_FilterSwitchedOff_NothingHidden()
        {
            _storeService.SetAppState(new AppState { accessToken = "test-token", lang = "es", userGoals = new[] { "PLATE_WASTE" } });
            _mockDimensionService.Setup(d => d.GetDimensionForTopic(It.IsAny<string>())).Returns(_mockDimensions[0]);

            _vm.SetRawDataForTesting(_mockQuizzes, _mockProgress);

            Assert.AreEqual(4, _vm.TotalQuizzesCount);
            Assert.IsFalse(_vm.HasGoalHiddenContent);
        }

        [Test]
        public void Goals_NotStored_NothingHidden()
        {
            _mockDimensionService.Setup(d => d.GetDimensionForTopic(It.IsAny<string>())).Returns(_mockDimensions[0]);

            _vm.SetRawDataForTesting(_mockQuizzes, _mockProgress);

            Assert.AreEqual(4, _vm.TotalQuizzesCount);
            Assert.IsFalse(_vm.HasGoalHiddenContent);
        }

        [Test]
        public void Quizzes_AboveLevel_AreLockedAndSortedLastInTopic()
        {
            _mockDimensionService.Setup(d => d.GetDimensionForTopic("top-1")).Returns(new Dimension { id = "dim-1", code = DimensionCode.DietChanges, name = "Diet" });
            _storeService.SetAppState(new AppState { accessToken = "t", lang = "es", userSegment = "BEGINNER" });
            var quizzes = new[]
            {
                new Quiz { id = "a", code = "A", topicId = "top-1", level = "ADVANCED" },
                new Quiz { id = "b", code = "B", topicId = "top-1", level = "BEGINNER" }
            };

            _vm.SetRawDataForTesting(quizzes, new QuizProgress[0]);

            var items = _vm.DisplayGroups.SelectMany(g => g.Topics).SelectMany(t => t.Quizzes).ToList();
            Assert.AreEqual("b", items[0].Quiz.id);
            Assert.IsTrue(items[1].IsLocked);
            CollectionAssert.AreEqual(new[] { "ADVANCED" }, _vm.DisplayGroups.First().UpperLevels);
        }

        [Test]
        public void RandomQuizFallback_NeverPicksLockedQuiz()
        {
            _mockDimensionService.Setup(d => d.GetDimensionForTopic("top-1")).Returns(new Dimension { id = "dim-1", code = DimensionCode.DietChanges, name = "Diet" });
            _storeService.SetAppState(new AppState { accessToken = "t", lang = "es", userSegment = "BEGINNER" });
            _vm.SetRawDataForTesting(new[]
            {
                new Quiz { id = "a", code = "A", topicId = "top-1", level = "ADVANCED" },
                new Quiz { id = "b", code = "B", topicId = "top-1", level = "BEGINNER" }
            }, new QuizProgress[0]);
            var opened = new System.Collections.Generic.List<string>();
            _vm.NavigationRequested += (a, args) => opened.Add((string)args.First(x => x.name == "id").value);

            for (int i = 0; i < 20; i++)
            {
                _vm.OpenRandomQuizFallback();
            }

            CollectionAssert.DoesNotContain(opened, "a");
        }

        [Test]
        public async Task RandomQuiz_ServerReturnsLockedQuiz_FallsBackToUnlocked()
        {
            _mockDimensionService.Setup(d => d.GetDimensionForTopic("top-1")).Returns(new Dimension { id = "dim-1", code = DimensionCode.DietChanges, name = "Diet" });
            _storeService.SetAppState(new AppState { accessToken = "t", lang = "es", userSegment = "BEGINNER" });
            var locked = new Quiz { id = "a", code = "A", topicId = "top-1", level = "ADVANCED" };
            _vm.SetRawDataForTesting(new[] { locked, new Quiz { id = "b", code = "B", topicId = "top-1", level = "BEGINNER" } }, new QuizProgress[0]);
            _mockQuizService.Setup(s => s.GetRandomQuizAsync(It.IsAny<QuizFilterParams>(), It.IsAny<string>())).ReturnsAsync((locked, (ApiErrorResponse)null));
            string openedId = null;
            _vm.NavigationRequested += (a, args) => openedId = (string)args.First(x => x.name == "id").value;

            await _vm.OpenRandomQuizAsync();

            Assert.AreEqual("b", openedId);
        }

        [Test]
        public void DisplayGroups_ShowTheUserLevelOfEachDimension()
        {
            _storeService.SetAppState(new AppState
            {
                accessToken = "t",
                lang = "es",
                userSegment = "BEGINNER",
                dimensionLevels = new[] { new DimensionLevelEntry(DimensionCode.DietChanges, ContentLevel.Advanced) }
            });

            _vm.SetRawDataForTesting(_mockQuizzes, _mockProgress);

            var diet = _vm.DisplayGroups.First(g => g.Dimension?.code == DimensionCode.DietChanges);
            Assert.AreEqual(ContentLevel.Advanced, diet.UserLevel);
        }

        // ── Previous levels hidden (2026-10-12) ─────────────────

        [Test]
        public void PreviousLevels_HiddenPerDimensionAcrossTopics_WrongAnswersKept_ExplicitFilterShowsThem()
        {
            var diet = _mockDimensions[0];
            _mockDimensionService.Setup(d => d.GetDimensionForTopic("top-1")).Returns(diet);
            _mockDimensionService.Setup(d => d.GetDimensionForTopic("top-2")).Returns(diet);
            _storeService.SetAppState(new AppState
            {
                accessToken = "t",
                lang = "es",
                dimensionLevels = new[] { new DimensionLevelEntry(DimensionCode.DietChanges, ContentLevel.Advanced) }
            });
            var quizzes = new[]
            {
                new Quiz { id = "b-new", code = "Q1.1.1", topicId = "top-1", level = "BEGINNER" },
                new Quiz { id = "b-wrong", code = "Q1.1.2", topicId = "top-1", level = "BEGINNER" },
                new Quiz { id = "i-new", code = "Q1.2.1", topicId = "top-2", level = "INTERMEDIATE" },
                new Quiz { id = "a-1", code = "Q1.1.3", topicId = "top-1", level = "ADVANCED" }
            };
            var progress = new[] { new QuizProgress { quizId = "b-wrong", quizCode = "Q1.1.2", completed = true, isCorrect = false } };

            _vm.SetRawDataForTesting(quizzes, progress);

            QuizDisplayGroup group = _vm.DisplayGroups.Single(g => g.Dimension.code == DimensionCode.DietChanges);
            CollectionAssert.AreEquivalent(new[] { "b-wrong", "a-1" }, group.Topics.SelectMany(t => t.Quizzes).Select(q => q.Quiz.id).ToArray(),
                "a wrong answer can be retried, so it stays");
            Assert.AreEqual(1, group.Topics.Count, "a topic left without visible quizzes is not listed");
            Assert.AreEqual(2, group.PreviousLevelsCount);
            Assert.AreEqual(1, group.TotalCount, "only the user's level");

            _vm.TogglePreviousLevels(DimensionCode.DietChanges);
            group = _vm.DisplayGroups.Single(g => g.Dimension.code == DimensionCode.DietChanges);
            Assert.AreEqual(4, group.Topics.SelectMany(t => t.Quizzes).Count());
            Assert.AreEqual(2, group.Topics.Count);

            _vm.TogglePreviousLevels(DimensionCode.DietChanges);
            _vm.SetLevelFilter("BEGINNER");
            group = _vm.DisplayGroups.Single(g => g.Dimension.code == DimensionCode.DietChanges);
            Assert.AreEqual(2, group.Topics.SelectMany(t => t.Quizzes).Count());
            Assert.AreEqual(0, group.PreviousLevelsCount);
        }

        [Test]
        public void PreviousLevels_DimensionWithOnlyPreviousQuizzes_KeepsTheGroup()
        {
            var diet = _mockDimensions[0];
            _mockDimensionService.Setup(d => d.GetDimensionForTopic("top-1")).Returns(diet);
            _storeService.SetAppState(new AppState
            {
                accessToken = "t",
                lang = "es",
                dimensionLevels = new[] { new DimensionLevelEntry(DimensionCode.DietChanges, ContentLevel.Advanced) }
            });

            _vm.SetRawDataForTesting(new[] { new Quiz { id = "b-new", code = "Q1.1.1", topicId = "top-1", level = "BEGINNER" } }, new QuizProgress[0]);

            QuizDisplayGroup group = _vm.DisplayGroups.Single(g => g.Dimension.code == DimensionCode.DietChanges);
            Assert.AreEqual(0, group.Topics.Count);
            Assert.AreEqual(1, group.PreviousLevelsCount);
        }
    }
}
