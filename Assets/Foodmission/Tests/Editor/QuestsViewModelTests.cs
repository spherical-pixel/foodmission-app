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
    public class QuestsViewModelTests
    {
        private Mock<IQuestService> _mockQuestService;
        private Mock<IDimensionService> _mockDimensionService;
        private TestStoreService _storeService;
        private QuestsViewModel _vm;
        private Func<bool> _originalOverride;
        private bool _originalDevUnlocks;

        private Dimension[] _mockDimensions;
        private Quest[] _mockQuests;
        private QuestProgress[] _mockProgress;

        [SetUp]
        public void SetUp()
        {
            _originalOverride = FoodProductFlow.UseDirectClientOverride;
            _originalDevUnlocks = DevUnlocks.All;
            DevUnlocks.All = false;
            FoodProductFlow.UseDirectClientOverride = () => false;

            _mockQuestService = new Mock<IQuestService>();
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
                    sortOrder = 1
                },
                new Dimension
                {
                    id = "dim-2",
                    code = "FOOD_WASTE",
                    name = "Desperdicio de comida",
                    sortOrder = 2
                }
            };

            _mockQuests = new[]
            {
                new Quest
                {
                    id = "q-1",
                    code = "QUEST.DIET.BEGINNER.1",
                    dimensionId = "dim-1",
                    level = QuestLevel.Beginner,
                    title = "Learn to Log Your Food",
                    available = true,
                    items = new[]
                    {
                        new QuestItem { id = "item-1", contentType = QuestContentType.Mission, contentCode = "M.1", label = "Log lunch" },
                        new QuestItem { id = "item-2", contentType = QuestContentType.Quiz, contentCode = "Q.1", label = "Diet quiz" }
                    }
                },
                new Quest
                {
                    id = "q-2",
                    code = "QUEST.DIET.INTERMEDIATE.1",
                    dimensionId = "dim-1",
                    level = QuestLevel.Intermediate,
                    title = "Plant-Based Week",
                    available = true,
                    items = new[]
                    {
                        new QuestItem { id = "item-3", contentType = QuestContentType.Mission, contentCode = "M.2", label = "Plant meal" }
                    }
                },
                new Quest
                {
                    id = "q-3",
                    code = "QUEST.DIET.ADVANCED.1",
                    dimensionId = "dim-1",
                    level = QuestLevel.Advanced,
                    title = "Zero UPF Mastery",
                    available = true
                },
                new Quest
                {
                    id = "q-4",
                    code = "QUEST.WASTE.BEGINNER.1",
                    dimensionId = "dim-2",
                    level = QuestLevel.Beginner,
                    title = "Pantry Inventory",
                    available = true
                }
            };

            _mockProgress = new[]
            {
                new QuestProgress
                {
                    questId = "q-1",
                    questCode = "QUEST.DIET.BEGINNER.1",
                    userId = "user-1",
                    completed = true,
                    progress = 100f,
                    questTitle = "Learn to Log Your Food"
                }
            };

            _mockDimensionService.Setup(d => d.IsLoaded).Returns(true);
            _mockDimensionService.Setup(d => d.GetAllDimensions()).Returns(_mockDimensions);

            // Pin the flag so these tests don't depend on FM_UNLOCK_ALL_QUESTS being defined
            _vm = new QuestsViewModel(_storeService, _mockQuestService.Object, _mockDimensionService.Object,
                questProgressionService: new QuestProgressionService { UnlockAllQuests = false });
        }

        [TearDown]
        public void TearDown()
        {
            FoodProductFlow.UseDirectClientOverride = _originalOverride;
            DevUnlocks.All = _originalDevUnlocks;
            _vm?.Dispose();
        }

        [Test]
        public void Constructor_InitializesDefaultState()
        {
            Assert.IsFalse(_vm.IsLoading);
            Assert.AreEqual(QuestFilterLevel.All, _vm.SelectedLevel);
            Assert.AreEqual(QuestFilterStatus.All, _vm.SelectedStatus);
            Assert.IsEmpty(_vm.DisplayGroups);
            Assert.AreEqual(0, _vm.TotalQuestsCount);
            Assert.AreEqual(0, _vm.CompletedQuestsCount);
        }

        [Test]
        public async Task LoadDataAsync_PopulatesDisplayGroupsAndCounts()
        {
            _mockQuestService.Setup(s => s.GetQuestsAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .ReturnsAsync((_mockQuests, null));
            _mockQuestService.Setup(s => s.GetUserProgressListAsync(It.IsAny<string>()))
                .ReturnsAsync((_mockProgress, null));

            await _vm.LoadDataAsync();

            Assert.IsFalse(_vm.IsLoading);
            Assert.IsNull(_vm.ErrorMessage);
            Assert.AreEqual(4, _vm.TotalQuestsCount);
            Assert.AreEqual(1, _vm.CompletedQuestsCount);
            Assert.AreEqual(2, _vm.DisplayGroups.Count);

            var dim1 = _vm.DisplayGroups.FirstOrDefault(g => g.Dimension.code == "DIET_CHANGES");
            Assert.IsNotNull(dim1);
            Assert.AreEqual(1, dim1.TotalCount, "only the user's level");
            Assert.AreEqual(1, dim1.CompletedCount);
            Assert.AreEqual(3, dim1.Quests.Count);
            Assert.IsTrue(dim1.Quests[0].IsCompleted); // q-1
            Assert.IsFalse(dim1.Quests[1].IsCompleted); // q-2
        }

        [Test]
        public async Task LoadDataAsync_WhenServiceFails_SetsErrorMessage()
        {
            _mockQuestService.Setup(s => s.GetQuestsAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .ReturnsAsync((null, new ApiErrorResponse { message = "Network Error" }));
            _mockQuestService.Setup(s => s.GetUserProgressListAsync(It.IsAny<string>()))
                .ReturnsAsync((null, null));

            await _vm.LoadDataAsync();

            Assert.IsFalse(_vm.IsLoading);
            Assert.AreEqual("Network Error", _vm.ErrorMessage);
            Assert.IsNotNull(_vm.ErrorDetail);
        }

        [Test]
        public void SetLevelFilter_FiltersCorrectly()
        {
            _vm.SetRawDataForTesting(_mockQuests, _mockProgress);

            Assert.AreEqual(4, _vm.TotalQuestsCount);

            _vm.SetLevelFilter(QuestLevel.Beginner);
            Assert.AreEqual(QuestLevel.Beginner, _vm.SelectedLevel);
            Assert.AreEqual(2, _vm.TotalQuestsCount);
            Assert.AreEqual(1, _vm.CompletedQuestsCount);

            _vm.SetLevelFilter(QuestLevel.Advanced);
            Assert.AreEqual(1, _vm.TotalQuestsCount);
            Assert.AreEqual(0, _vm.CompletedQuestsCount);

            _vm.SetLevelFilter(QuestFilterLevel.All);
            Assert.AreEqual(4, _vm.TotalQuestsCount);
        }

        [Test]
        public void SetStatusFilter_FiltersCorrectly()
        {
            _vm.SetRawDataForTesting(_mockQuests, _mockProgress);

            _vm.SetStatusFilter(QuestFilterStatus.Completed);
            Assert.AreEqual(1, _vm.DisplayGroups.Sum(g => g.Quests.Count));

            _vm.SetStatusFilter(QuestFilterStatus.Pending);
            Assert.AreEqual(3, _vm.DisplayGroups.Sum(g => g.Quests.Count));

            _vm.SetStatusFilter(QuestFilterStatus.All);
            Assert.AreEqual(4, _vm.DisplayGroups.Sum(g => g.Quests.Count));
        }

        [Test]
        public void ToggleDimensionExpanded_TogglesState()
        {
            _vm.SetRawDataForTesting(_mockQuests, _mockProgress);

            var dim1 = _vm.DisplayGroups.First(g => g.Dimension.code == "DIET_CHANGES");
            Assert.IsFalse(dim1.IsExpanded);

            _vm.ToggleDimensionExpanded("DIET_CHANGES");
            Assert.IsTrue(dim1.IsExpanded);

            _vm.ToggleDimensionExpanded("DIET_CHANGES");
            Assert.IsFalse(dim1.IsExpanded);
        }

        [Test]
        public void ToggleDimensionExpanded_ClosesTheOthers()
        {
            _vm.SetRawDataForTesting(_mockQuests, _mockProgress);

            _vm.ToggleDimensionExpanded("DIET_CHANGES");
            _vm.ToggleDimensionExpanded("FOOD_WASTE");
            CollectionAssert.AreEqual(new[] { "FOOD_WASTE" }, _vm.DisplayGroups.Where(g => g.IsExpanded).Select(g => g.Dimension.code).ToArray());

            _vm.SetStatusFilter(QuestFilterStatus.Pending);
            CollectionAssert.AreEqual(new[] { "FOOD_WASTE" }, _vm.DisplayGroups.Where(g => g.IsExpanded).Select(g => g.Dimension.code).ToArray(), "also after a rebuild");

            _vm.ToggleDimensionExpanded("FOOD_WASTE");
            Assert.IsFalse(_vm.DisplayGroups.Any(g => g.IsExpanded));
        }

        [Test]
        public void OpenQuest_InvokesOnQuestSelectedEvent()
        {
            Quest selected = null;
            string requestedAction = null;
            Argument[] requestedArgs = null;

            _vm.OnQuestSelected += q => selected = q;
            _vm.NavigationRequested += (action, args) =>
            {
                requestedAction = action;
                requestedArgs = args;
            };

            var testQuest = _mockQuests[0];
            _vm.OpenQuest(testQuest);

            Assert.AreEqual(testQuest, selected);
            Assert.AreEqual(Actions.open_quest, requestedAction);
            Assert.IsNotNull(requestedArgs);
            Assert.AreEqual(testQuest.code, requestedArgs.FirstOrDefault(a => a.name == "code")?.value);
        }

        [Test]
        public void RebuildDisplayGroups_SortsByLevelThenCode()
        {
            var unsortedQuests = new[]
            {
                new Quest { id = "1", code = "QUEST.DIET.ADVANCED.2", dimensionId = "dim-1", level = QuestLevel.Advanced, available = true },
                new Quest { id = "2", code = "QUEST.DIET.BEGINNER.1", dimensionId = "dim-1", level = QuestLevel.Beginner, available = true },
                new Quest { id = "3", code = "QUEST.DIET.INTERMEDIATE.1", dimensionId = "dim-1", level = QuestLevel.Intermediate, available = true },
                new Quest { id = "4", code = "QUEST.DIET.BEGINNER.2", dimensionId = "dim-1", level = QuestLevel.Beginner, available = true },
                new Quest { id = "5", code = "QUEST.DIET.ADVANCED.1", dimensionId = "dim-1", level = QuestLevel.Advanced, available = true },
            };

            _vm.SetRawDataForTesting(unsortedQuests, null);

            Assert.AreEqual(1, _vm.DisplayGroups.Count);
            var quests = _vm.DisplayGroups[0].Quests.Select(q => q.Quest.code).ToList();

            // Expected order: Beginner (BEGINNER.1, BEGINNER.2) -> Intermediate (INTERMEDIATE.1) -> Advanced (ADVANCED.1, ADVANCED.2)
            Assert.AreEqual(new[] { "QUEST.DIET.BEGINNER.1", "QUEST.DIET.BEGINNER.2", "QUEST.DIET.INTERMEDIATE.1", "QUEST.DIET.ADVANCED.1", "QUEST.DIET.ADVANCED.2" }, quests);
        }

        [Test]
        public void FallbackGrouping_WhenDimensionsNotLoaded_GroupsDirectly()
        {
            _mockDimensionService.Setup(d => d.GetAllDimensions()).Returns((IReadOnlyList<Dimension>)null);

            _vm.SetRawDataForTesting(_mockQuests, _mockProgress);

            Assert.AreEqual(1, _vm.DisplayGroups.Count);
            Assert.AreEqual("ALL_QUESTS", _vm.DisplayGroups[0].Dimension.code);
            Assert.AreEqual(4, _vm.DisplayGroups[0].TotalCount);
        }

        // ── Active quest marked in the list (2026-12-22) ─────────────────

        private static CurrentQuest CurrentQuestQ2() => new CurrentQuest
        {
            questId = "q-2",
            questCode = "QUEST.DIET.INTERMEDIATE.1",
            items = new[]
            {
                new CurrentQuestItem { contentType = QuestContentType.FoodFact, contentCode = "F.1", status = CurrentQuestItemStatus.Completed },
                new CurrentQuestItem { contentType = QuestContentType.Mission, contentCode = "M.2" },
                new CurrentQuestItem { contentType = QuestContentType.Quiz, contentCode = "Q.2", status = CurrentQuestItemStatus.Failed },
                new CurrentQuestItem { contentType = QuestContentType.Mission, contentCode = "M.3" }
            }
        };

        [Test]
        public void ActiveQuest_IsMarkedWithItsProgress()
        {
            _storeService.SetAppState(new AppState { userCurrentQuestId = "q-2" });

            _vm.SetRawDataForTesting(_mockQuests, _mockProgress, CurrentQuestQ2());

            QuestDisplayItem active = _vm.DisplayGroups.SelectMany(g => g.Quests).Single(q => q.IsActive);
            Assert.AreEqual("q-2", active.Quest.id);
            Assert.AreEqual(0.25f, active.ActiveProgress);
        }

        [Test]
        public void ActiveQuest_WithoutCurrentQuestData_IsMarkedWithoutProgress()
        {
            _storeService.SetAppState(new AppState { userCurrentQuestId = "q-2" });

            _vm.SetRawDataForTesting(_mockQuests, _mockProgress);

            Assert.IsNull(_vm.DisplayGroups.SelectMany(g => g.Quests).Single(q => q.IsActive).ActiveProgress);
        }

        [Test]
        public void CompletedQuest_IsNotMarkedAsActive()
        {
            _storeService.SetAppState(new AppState { userCurrentQuestId = "q-1" });

            _vm.SetRawDataForTesting(_mockQuests, _mockProgress);

            Assert.IsFalse(_vm.DisplayGroups.SelectMany(g => g.Quests).Any(q => q.IsActive));
        }

        [TestCase(true)]
        [TestCase(false)]
        public async Task LoadDataAsync_ExpandsTheActiveQuestDimension_OnlyWhenAsked(bool expand)
        {
            _storeService.SetAppState(new AppState { accessToken = "t", lang = "es", userCurrentQuestId = "q-2" });
            _mockDimensionService.Setup(d => d.GetDimension("dim-1")).Returns(_mockDimensions[0]);
            _mockQuestService.Setup(s => s.GetQuestsAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .ReturnsAsync((_mockQuests, null));
            _mockQuestService.Setup(s => s.GetUserProgressListAsync(It.IsAny<string>()))
                .ReturnsAsync((_mockProgress, null));

            await _vm.LoadDataAsync(expandActiveQuest: expand);

            Assert.AreEqual(expand, _vm.DisplayGroups.First(g => g.Dimension.id == "dim-1").IsExpanded);
            Assert.IsFalse(_vm.DisplayGroups.First(g => g.Dimension.id == "dim-2").IsExpanded);
        }

        [Test]
        public void UpperLevels_AreFolded_UnlessOneOfTheirQuestsCanBeOpened()
        {
            _mockDimensionService.Setup(d => d.GetDimension("dim-1")).Returns(_mockDimensions[0]);
            _storeService.SetAppState(new AppState { userCurrentQuestId = "q-3" });

            _vm.SetRawDataForTesting(_mockQuests, _mockProgress);
            QuestDisplayGroup diet = _vm.DisplayGroups.First(g => g.Dimension.id == "dim-1");
            CollectionAssert.AreEqual(new[] { QuestLevel.Intermediate }, diet.UpperLevels, "the advanced one is active");
            Assert.IsEmpty(diet.OpenedUpperLevels);

            _vm.SetUpperLevelOpened("DIET_CHANGES", QuestLevel.Intermediate, true);
            _vm.SetStatusFilter(QuestFilterStatus.Pending);
            CollectionAssert.AreEqual(new[] { QuestLevel.Intermediate }, _vm.DisplayGroups.First(g => g.Dimension.id == "dim-1").OpenedUpperLevels);

            _vm.SetLevelFilter(QuestLevel.Intermediate);
            Assert.IsEmpty(_vm.DisplayGroups.Single().UpperLevels, "a level chosen in the filter is shown as asked");
        }

        [Test]
        public void Position_IsRestoredInANewViewModel()
        {
            _vm.SetRawDataForTesting(_mockQuests, _mockProgress);
            _vm.SetStatusFilter(QuestFilterStatus.Pending);
            _vm.ToggleDimensionExpanded("FOOD_WASTE");
            ContentListPosition position = _vm.CapturePosition(420f);

            using var other = new QuestsViewModel(_storeService, _mockQuestService.Object, _mockDimensionService.Object,
                questProgressionService: new QuestProgressionService { UnlockAllQuests = false });
            other.RestorePosition(position);
            other.SetRawDataForTesting(_mockQuests, _mockProgress);

            Assert.AreEqual(420f, position.ScrollY);
            Assert.AreEqual(QuestFilterStatus.Pending, other.SelectedStatus);
            Assert.IsTrue(other.DisplayGroups.First(g => g.Dimension.code == "FOOD_WASTE").IsExpanded);
            Assert.IsFalse(other.DisplayGroups.First(g => g.Dimension.code == "DIET_CHANGES").IsExpanded);
        }

        private static Quest[] SameDifficultyChain() => new[]
        {
            new Quest { id = "q-1", code = "QUEST.DIET.BEGINNER.1", dimensionId = "dim-1", level = QuestLevel.Beginner, title = "Learn to Log Your Food", available = true },
            new Quest { id = "q-2", code = "QUEST.DIET.BEGINNER.2", dimensionId = "dim-1", level = QuestLevel.Beginner, title = "Plant-Based Week", available = true },
            new Quest { id = "q-3", code = "QUEST.DIET.BEGINNER.3", dimensionId = "dim-1", level = QuestLevel.Beginner, title = "Zero UPF Mastery", available = true }
        };

        [Test]
        public void RebuildDisplayGroups_EvaluatesSequentialUnlocking()
        {
            // The sequential chain is per difficulty, so the three quests share one
            _vm.SetRawDataForTesting(SameDifficultyChain(), _mockProgress);

            var dietGroup = _vm.DisplayGroups.FirstOrDefault(g => g.Dimension?.id == "dim-1");
            Assert.IsNotNull(dietGroup);
            Assert.AreEqual(3, dietGroup.Quests.Count);

            // q-1: completed and unlocked
            var itemQ1 = dietGroup.Quests.FirstOrDefault(q => q.Quest.id == "q-1");
            Assert.IsNotNull(itemQ1);
            Assert.IsTrue(itemQ1.IsCompleted);
            Assert.IsFalse(itemQ1.IsLocked);

            // q-2: unlocked (since q-1 is completed), but not completed
            var itemQ2 = dietGroup.Quests.FirstOrDefault(q => q.Quest.id == "q-2");
            Assert.IsNotNull(itemQ2);
            Assert.IsFalse(itemQ2.IsCompleted);
            Assert.IsFalse(itemQ2.IsLocked);

            // q-3: locked (since q-2 is not completed)
            var itemQ3 = dietGroup.Quests.FirstOrDefault(q => q.Quest.id == "q-3");
            Assert.IsNotNull(itemQ3);
            Assert.IsFalse(itemQ3.IsCompleted);
            Assert.IsTrue(itemQ3.IsLocked);
            Assert.AreEqual("Plant-Based Week", itemQ3.PreviousQuestTitle);
        }

        [Test]
        public void SetStatusFilter_Pending_IncludesBothUnlockedPendingAndLockedQuests()
        {
            _vm.SetRawDataForTesting(SameDifficultyChain(), _mockProgress);

            _vm.SetStatusFilter(QuestFilterStatus.Pending);

            var dietGroup = _vm.DisplayGroups.FirstOrDefault(g => g.Dimension?.id == "dim-1");
            Assert.IsNotNull(dietGroup);
            // q-1 was completed so it should be excluded; q-2 and q-3 should be included
            Assert.AreEqual(2, dietGroup.Quests.Count);
            Assert.IsTrue(dietGroup.Quests.Any(q => q.Quest.id == "q-2" && !q.IsLocked));
            Assert.IsTrue(dietGroup.Quests.Any(q => q.Quest.id == "q-3" && q.IsLocked));
        }

        [Test]
        public void SetStatusFilter_Completed_ExcludesLockedQuests()
        {
            _vm.SetRawDataForTesting(_mockQuests, _mockProgress);

            _vm.SetStatusFilter(QuestFilterStatus.Completed);

            var dietGroup = _vm.DisplayGroups.FirstOrDefault(g => g.Dimension?.id == "dim-1");
            Assert.IsNotNull(dietGroup);
            Assert.AreEqual(1, dietGroup.Quests.Count);
            Assert.AreEqual("q-1", dietGroup.Quests[0].Quest.id);
            Assert.IsFalse(dietGroup.Quests[0].IsLocked);
        }
    
        [Test]
        public void Goals_HideOtherDimensions_ButKeepCompletedAndActiveQuests()
        {
            GoalContentFilter.Enabled = true;
            try
            {
                _storeService.SetAppState(new AppState
                {
                    accessToken = "test-token",
                    lang = "es",
                    userGoals = new[] { "PLATE_WASTE" },
                    userCurrentQuestId = "q-2"
                });
                _mockDimensionService.Setup(d => d.GetDimension("dim-1")).Returns(_mockDimensions[0]);
                _mockDimensionService.Setup(d => d.GetDimension("dim-2")).Returns(_mockDimensions[1]);

                _vm.SetRawDataForTesting(_mockQuests, _mockProgress);

                var ids = _vm.DisplayGroups.SelectMany(g => g.Quests).Select(i => i.Quest.id).ToList();
                CollectionAssert.AreEquivalent(new[] { "q-1", "q-2", "q-4" }, ids);
                Assert.AreEqual(3, _vm.TotalQuestsCount);
                Assert.IsTrue(_vm.HasGoalHiddenContent);
            }
            finally
            {
                GoalContentFilter.Enabled = false;
            }
        }

        [Test]
        public void Quests_AboveLevel_HaveLevelLockAndGoLast()
        {
            _storeService.SetAppState(new AppState { accessToken = "t", lang = "es", userSegment = "BEGINNER" });
            var quests = new[]
            {
                new Quest { id = "qi", code = "QUEST.DIET.INTERMEDIATE.1", dimensionId = "dim-1", level = "INTERMEDIATE" },
                new Quest { id = "qb", code = "QUEST.DIET.BEGINNER.1", dimensionId = "dim-1", level = "BEGINNER" }
            };

            _mockDimensionService.Setup(d => d.GetDimension("dim-1")).Returns(_mockDimensions[0]);
            _vm.SetRawDataForTesting(quests, new QuestProgress[0]);

            var items = _vm.DisplayGroups.SelectMany(g => g.Quests).ToList();
            Assert.AreEqual("qb", items[0].Quest.id);
            Assert.AreEqual(ContentLockReason.None, items[0].LockReason);
            Assert.AreEqual(ContentLockReason.Level, items[1].LockReason);
            Assert.AreEqual("BEGINNER", items[1].LevelLock.UserLevel);
        }

        [Test]
        public void ActiveQuestAboveLevel_IsNotLocked()
        {
            _storeService.SetAppState(new AppState { accessToken = "t", lang = "es", userSegment = "BEGINNER", userCurrentQuestId = "qa" });
            var quests = new[] { new Quest { id = "qa", code = "QUEST.DIET.ADVANCED.1", dimensionId = "dim-1", level = "ADVANCED" } };

            _mockDimensionService.Setup(d => d.GetDimension("dim-1")).Returns(_mockDimensions[0]);
            _vm.SetRawDataForTesting(quests, new QuestProgress[0]);

            Assert.AreEqual(ContentLockReason.None, _vm.DisplayGroups.SelectMany(g => g.Quests).Single().LockReason);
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

            _vm.SetRawDataForTesting(_mockQuests, _mockProgress);

            var diet = _vm.DisplayGroups.First(g => g.Dimension?.code == DimensionCode.DietChanges);
            Assert.AreEqual(ContentLevel.Advanced, diet.UserLevel);
        }

        // ── Previous levels hidden (2026-10-12) ─────────────────

        [Test]
        public void PreviousLevels_HiddenUntilShown_ActiveQuestKept_ExplicitFilterShowsThem()
        {
            _mockDimensionService.Setup(d => d.GetDimension("dim-1")).Returns(_mockDimensions[0]);
            _storeService.SetAppState(new AppState
            {
                userCurrentQuestId = "b2",
                dimensionLevels = new[] { new DimensionLevelEntry(DimensionCode.DietChanges, ContentLevel.Advanced) }
            });
            var quests = new[]
            {
                new Quest { id = "b1", code = "QUEST.DIET.BEGINNER.1", dimensionId = "dim-1", level = QuestLevel.Beginner, available = true },
                new Quest { id = "b2", code = "QUEST.DIET.BEGINNER.2", dimensionId = "dim-1", level = QuestLevel.Beginner, available = true },
                new Quest { id = "a1", code = "QUEST.DIET.ADVANCED.1", dimensionId = "dim-1", level = QuestLevel.Advanced, available = true }
            };

            _vm.SetRawDataForTesting(quests, new QuestProgress[0]);

            QuestDisplayGroup diet = _vm.DisplayGroups.Single();
            CollectionAssert.AreEquivalent(new[] { "b2", "a1" }, diet.Quests.Select(q => q.Quest.id).ToArray(), "the active quest stays");
            Assert.AreEqual(1, diet.PreviousLevelsCount);
            Assert.AreEqual(1, diet.TotalCount, "only the user's level");

            _vm.TogglePreviousLevels(DimensionCode.DietChanges);
            Assert.AreEqual(3, _vm.DisplayGroups.Single().Quests.Count);
            Assert.IsTrue(_vm.DisplayGroups.Single().ShowsPreviousLevels);

            _vm.TogglePreviousLevels(DimensionCode.DietChanges);
            _vm.SetLevelFilter(QuestLevel.Beginner);
            Assert.AreEqual(2, _vm.DisplayGroups.Single().Quests.Count);
            Assert.AreEqual(0, _vm.DisplayGroups.Single().PreviousLevelsCount);
        }
    }
}
