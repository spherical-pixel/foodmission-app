using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Moq;
using NUnit.Framework;

namespace eu.foodmission.platform.Tests
{
    [TestFixture]
    public class MissionsViewModelTests
    {
        private Mock<IMissionService> _mockMissionService;
        private Mock<IDimensionService> _mockDimensionService;
        private TestStoreService _storeService;
        private MissionsViewModel _vm;
        private Func<bool> _originalOverride;
        private bool _originalDevUnlocks;

        private Dimension[] _mockDimensions;
        private Mission[] _mockMissions;
        private MissionProgress[] _mockProgress;

        [SetUp]
        public void SetUp()
        {
            _originalOverride = FoodProductFlow.UseDirectClientOverride;
            _originalDevUnlocks = DevUnlocks.All;
            DevUnlocks.All = false;
            FoodProductFlow.UseDirectClientOverride = () => false;

            _mockMissionService = new Mock<IMissionService>();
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

            _mockMissions = new[]
            {
                new Mission
                {
                    id = "m-1",
                    code = "M.B1.1",
                    dimensionId = "dim-1",
                    topicId = "top-1",
                    level = MissionLevel.Beginner,
                    title = "Meatless Monday",
                    duration = "1 day",
                    goal = "Eat vegetarian on Monday",
                    whyItMatters = "Reduces carbon footprint",
                    available = true
                },
                new Mission
                {
                    id = "m-2",
                    code = "M.I1.1",
                    dimensionId = "dim-1",
                    topicId = "top-1",
                    level = MissionLevel.Intermediate,
                    title = "Try Legumes",
                    duration = "3 days",
                    goal = "Cook with lentils",
                    whyItMatters = "Plant proteins have lower impact",
                    available = true
                },
                new Mission
                {
                    id = "m-3",
                    code = "M.A1.1",
                    dimensionId = "dim-1",
                    topicId = "top-2",
                    level = MissionLevel.Advanced,
                    title = "Zero Plastic Week",
                    duration = "1 week",
                    goal = "Avoid single use plastic",
                    whyItMatters = "Protects oceans",
                    available = true
                },
                new Mission
                {
                    id = "m-4",
                    code = "M.B2.1",
                    dimensionId = "dim-2",
                    topicId = "top-3",
                    level = MissionLevel.Beginner,
                    title = "Pantry Check",
                    duration = "1 day",
                    goal = "Review expirations",
                    whyItMatters = "Prevents waste",
                    available = true
                }
            };

            _mockProgress = new[]
            {
                new MissionProgress
                {
                    missionId = "m-1",
                    userId = "user-1",
                    completed = true,
                    progress = 100f,
                    missionTitle = "Meatless Monday"
                }
            };

            _mockDimensionService.Setup(d => d.IsLoaded).Returns(true);
            _mockDimensionService.Setup(d => d.GetAllDimensions()).Returns(_mockDimensions);

            _vm = new MissionsViewModel(_storeService, _mockMissionService.Object, _mockDimensionService.Object);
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
            Assert.AreEqual(MissionFilterLevel.All, _vm.SelectedLevel);
            Assert.AreEqual(MissionFilterStatus.All, _vm.SelectedStatus);
            Assert.IsEmpty(_vm.DisplayGroups);
            Assert.AreEqual(0, _vm.TotalMissionsCount);
            Assert.AreEqual(0, _vm.CompletedMissionsCount);
        }

        [Test]
        public async Task LoadDataAsync_PopulatesDisplayGroupsAndCounts()
        {
            _mockMissionService.Setup(s => s.GetMissionsAsync(It.IsAny<MissionFilterParams>(), It.IsAny<string>()))
                .ReturnsAsync((_mockMissions, null));
            _mockMissionService.Setup(s => s.GetUserProgressListAsync(It.IsAny<string>()))
                .ReturnsAsync((_mockProgress, null));

            await _vm.LoadDataAsync();

            Assert.IsFalse(_vm.IsLoading);
            Assert.IsNull(_vm.ErrorMessage);
            Assert.AreEqual(4, _vm.TotalMissionsCount);
            Assert.AreEqual(1, _vm.CompletedMissionsCount);
            Assert.AreEqual(2, _vm.DisplayGroups.Count);

            var dim1 = _vm.DisplayGroups.FirstOrDefault(g => g.Dimension.code == "DIET_CHANGES");
            Assert.IsNotNull(dim1);
            Assert.AreEqual(1, dim1.TotalCount, "only the user's level");
            Assert.AreEqual(1, dim1.CompletedCount);
            Assert.AreEqual(3, dim1.Missions.Count);
            Assert.IsTrue(dim1.Missions[0].IsCompleted); // m-1
            Assert.IsFalse(dim1.Missions[1].IsCompleted); // m-2
        }

        [Test]
        public async Task LoadDataAsync_WhenServiceFails_SetsErrorMessage()
        {
            _mockMissionService.Setup(s => s.GetMissionsAsync(It.IsAny<MissionFilterParams>(), It.IsAny<string>()))
                .ReturnsAsync((null, new ApiErrorResponse { message = "Network Error" }));
            _mockMissionService.Setup(s => s.GetUserProgressListAsync(It.IsAny<string>()))
                .ReturnsAsync((null, null));

            await _vm.LoadDataAsync();

            Assert.IsFalse(_vm.IsLoading);
            Assert.AreEqual("Network Error", _vm.ErrorMessage);
            Assert.IsNotNull(_vm.ErrorDetail);
        }

        [Test]
        public void SetLevelFilter_FiltersCorrectly()
        {
            _vm.SetRawDataForTesting(_mockMissions, _mockProgress);

            Assert.AreEqual(4, _vm.TotalMissionsCount);

            _vm.SetLevelFilter(MissionLevel.Beginner);
            Assert.AreEqual(MissionLevel.Beginner, _vm.SelectedLevel);
            Assert.AreEqual(2, _vm.TotalMissionsCount);
            Assert.AreEqual(1, _vm.CompletedMissionsCount);

            _vm.SetLevelFilter(MissionLevel.Advanced);
            Assert.AreEqual(1, _vm.TotalMissionsCount);
            Assert.AreEqual(0, _vm.CompletedMissionsCount);

            _vm.SetLevelFilter(MissionFilterLevel.All);
            Assert.AreEqual(4, _vm.TotalMissionsCount);
        }

        [Test]
        public void SetStatusFilter_FiltersCorrectly()
        {
            _vm.SetRawDataForTesting(_mockMissions, _mockProgress);

            _vm.SetStatusFilter(MissionFilterStatus.Completed);
            Assert.AreEqual(1, _vm.DisplayGroups.Sum(g => g.Missions.Count));

            _vm.SetStatusFilter(MissionFilterStatus.Pending);
            Assert.AreEqual(3, _vm.DisplayGroups.Sum(g => g.Missions.Count));

            _vm.SetStatusFilter(MissionFilterStatus.All);
            Assert.AreEqual(4, _vm.DisplayGroups.Sum(g => g.Missions.Count));
        }

        [Test]
        public void ToggleDimensionExpanded_TogglesState()
        {
            _vm.SetRawDataForTesting(_mockMissions, _mockProgress);

            var dim1 = _vm.DisplayGroups.First(g => g.Dimension.code == "DIET_CHANGES");
            Assert.IsFalse(dim1.IsExpanded);

            _vm.ToggleDimensionExpanded("DIET_CHANGES");
            Assert.IsTrue(dim1.IsExpanded);

            _vm.ToggleDimensionExpanded("DIET_CHANGES");
            Assert.IsFalse(dim1.IsExpanded);
        }

        [Test]
        public void OpenMission_InvokesOnMissionSelectedEvent()
        {
            Mission selected = null;
            _vm.OnMissionSelected += m => selected = m;

            var testMission = _mockMissions[0];
            _vm.OpenMission(testMission);

            Assert.AreEqual(testMission, selected);
        }

        [Test]
        public void OpenMission_NavigatesToItsDetail()
        {
            string requestedAction = null;
            Unity.AppUI.Navigation.Argument[] requestedArgs = null;
            _vm.NavigationRequested += (action, args) => { requestedAction = action; requestedArgs = args; };

            var testMission = _mockMissions[0];
            _vm.OpenMission(testMission);

            Assert.AreEqual(Unity.AppUI.Navigation.Generated.Actions.open_mission, requestedAction);
            Assert.AreEqual(testMission.code, requestedArgs.Single(a => a.name == "code").value);
        }

        [Test]
        public void RebuildDisplayGroups_WithNullTopicId_GroupsUnderDimensionDirectly()
        {
            var directMissions = new[]
            {
                new Mission
                {
                    id = "m-10",
                    code = "M.I3.1",
                    dimensionId = "dim-1",
                    topicId = null,
                    level = MissionLevel.Intermediate,
                    title = "Mission without topic",
                    available = true
                }
            };

            _vm.SetRawDataForTesting(directMissions, null);

            Assert.AreEqual(1, _vm.DisplayGroups.Count);
            var group = _vm.DisplayGroups[0];
            Assert.AreEqual("DIET_CHANGES", group.Dimension.code);
            Assert.AreEqual(1, group.TotalCount);
            Assert.AreEqual(1, group.Missions.Count);
            Assert.AreEqual("M.I3.1", group.Missions[0].Mission.code);
        }

        [Test]
        public void RebuildDisplayGroups_SortsByLevelThenCode()
        {
            var unsortedMissions = new[]
            {
                new Mission { id = "1", code = "M.A1.2", dimensionId = "dim-1", level = MissionLevel.Advanced, available = true },
                new Mission { id = "2", code = "M.B1.1", dimensionId = "dim-1", level = MissionLevel.Beginner, available = true },
                new Mission { id = "3", code = "M.I1.1", dimensionId = "dim-1", level = MissionLevel.Intermediate, available = true },
                new Mission { id = "4", code = "M.B1.2", dimensionId = "dim-1", level = MissionLevel.Beginner, available = true },
                new Mission { id = "5", code = "M.A1.1", dimensionId = "dim-1", level = MissionLevel.Advanced, available = true },
            };

            _vm.SetRawDataForTesting(unsortedMissions, null);

            Assert.AreEqual(1, _vm.DisplayGroups.Count);
            var missions = _vm.DisplayGroups[0].Missions.Select(m => m.Mission.code).ToList();

            // Expected order: Beginner (M.B1.1, M.B1.2) -> Intermediate (M.I1.1) -> Advanced (M.A1.1, M.A1.2)
            Assert.AreEqual(new[] { "M.B1.1", "M.B1.2", "M.I1.1", "M.A1.1", "M.A1.2" }, missions);
        }

        [Test]
        public void FallbackGrouping_WhenDimensionsNotLoaded_GroupsDirectly()
        {
            _mockDimensionService.Setup(d => d.GetAllDimensions()).Returns((IReadOnlyList<Dimension>)null);

            _vm.SetRawDataForTesting(_mockMissions, _mockProgress);

            Assert.AreEqual(1, _vm.DisplayGroups.Count);
            Assert.AreEqual("ALL_MISSIONS", _vm.DisplayGroups[0].Dimension.code);
            Assert.AreEqual(4, _vm.DisplayGroups[0].TotalCount);
        }

        [Test]
        public void FailedMission_IsNotCompleted_AndIsMarkedFailed()
        {
            var progress = new[]
            {
                new MissionProgress { missionId = "m-1", status = ProgressStatus.Failed, progress = 100f, completed = false }
            };
            _vm.SetRawDataForTesting(_mockMissions, progress);

            Assert.AreEqual(0, _vm.CompletedMissionsCount);
            MissionDisplayItem item = _vm.DisplayGroups.SelectMany(g => g.Missions).First(m => m.Mission.id == "m-1");
            Assert.IsFalse(item.IsCompleted);
            Assert.IsTrue(item.IsFailed);
        }

        [Test]
        public void Missions_AboveUserLevel_AreLockedAndSortedLast()
        {
            _mockDimensionService.Setup(d => d.GetDimension("dim-1")).Returns(_mockDimensions[0]);
            _mockDimensionService.Setup(d => d.GetAllDimensions()).Returns(_mockDimensions);
            _storeService.SetAppState(new AppState { accessToken = "t", lang = "es", userSegment = "BEGINNER" });
            var missions = new[]
            {
                new Mission { id = "a", code = "M.I1.1", dimensionId = "dim-1", level = MissionLevel.Intermediate },
                new Mission { id = "b", code = "M.B1.1", dimensionId = "dim-1", level = MissionLevel.Beginner }
            };

            _vm.SetRawDataForTesting(missions, new MissionProgress[0]);

            var items = _vm.DisplayGroups.First().Missions;
            Assert.AreEqual("b", items[0].Mission.id);
            Assert.IsFalse(items[0].IsLocked);
            Assert.AreEqual("a", items[1].Mission.id);
            Assert.IsTrue(items[1].IsLocked);
            Assert.AreEqual("INTERMEDIATE", items[1].LevelLock.ItemLevel);
            Assert.AreEqual("BEGINNER", items[1].LevelLock.UserLevel);
            CollectionAssert.AreEqual(new[] { "INTERMEDIATE" }, _vm.DisplayGroups.First().UpperLevels);

            _vm.SetUpperLevelOpened(_vm.DisplayGroups.First().Dimension.code, "INTERMEDIATE", true);
            _vm.SetStatusFilter(MissionFilterStatus.Pending);
            CollectionAssert.AreEqual(new[] { "INTERMEDIATE" }, _vm.DisplayGroups.First().OpenedUpperLevels, "kept in the next rebuild");
        }

        [Test]
        public void Missions_StartedAboveLevel_StaysUnlocked()
        {
            _mockDimensionService.Setup(d => d.GetDimension("dim-1")).Returns(_mockDimensions[0]);
            _mockDimensionService.Setup(d => d.GetAllDimensions()).Returns(_mockDimensions);
            var missions = new[] { new Mission { id = "a", code = "M.A1.1", dimensionId = "dim-1", level = MissionLevel.Advanced } };
            var progress = new[] { new MissionProgress { missionId = "a", progress = 10f } };

            _vm.SetRawDataForTesting(missions, progress);

            Assert.IsFalse(_vm.DisplayGroups.First().Missions[0].IsLocked);
        }

        [Test]
        public void Missions_DimensionsNotLoaded_NothingLocked()
        {
            _mockDimensionService.Setup(d => d.GetDimension(It.IsAny<string>())).Returns((Dimension)null);
            _mockDimensionService.Setup(d => d.GetAllDimensions()).Returns(new Dimension[0]);
            var missions = new[] { new Mission { id = "a", code = "M.A1.1", dimensionId = "dim-1", level = MissionLevel.Advanced } };

            _vm.SetRawDataForTesting(missions, new MissionProgress[0]);

            Assert.IsFalse(_vm.DisplayGroups.SelectMany(g => g.Missions).Single().IsLocked);
        }

        [Test]
        public void OpenDimensionLevels_NavigatesInEditMode()
        {
            string action = null;
            Unity.AppUI.Navigation.Argument[] args = null;
            _vm.NavigationRequested += (a, ar) => { action = a; args = ar; };

            _vm.OpenDimensionLevels();

            Assert.AreEqual(Unity.AppUI.Navigation.Generated.Actions.go_to_dimension_levels, action);
            Assert.AreEqual("edit", args[0].value);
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

            _vm.SetRawDataForTesting(_mockMissions, _mockProgress);

            var diet = _vm.DisplayGroups.First(g => g.Dimension?.code == DimensionCode.DietChanges);
            Assert.AreEqual(ContentLevel.Advanced, diet.UserLevel);
        }

        // ── Previous levels hidden (2026-10-12) ─────────────────

        private Mission[] PreviousLevelMissions() => new[]
        {
            new Mission { id = "b-new", code = "M.B1.1", dimensionId = "dim-1", level = MissionLevel.Beginner },
            new Mission { id = "b-run", code = "M.B1.2", dimensionId = "dim-1", level = MissionLevel.Beginner },
            new Mission { id = "i-done", code = "M.I1.1", dimensionId = "dim-1", level = MissionLevel.Intermediate },
            new Mission { id = "a-1", code = "M.A1.1", dimensionId = "dim-1", level = MissionLevel.Advanced }
        };

        private static MissionProgress[] PreviousLevelProgress() => new[]
        {
            new MissionProgress { missionId = "b-run", progress = 30f },
            new MissionProgress { missionId = "i-done", progress = 100f, completed = true, status = ProgressStatus.Completed }
        };

        private void SetDietLevel(string level)
        {
            _mockDimensionService.Setup(d => d.GetDimension("dim-1")).Returns(_mockDimensions[0]);
            _mockDimensionService.Setup(d => d.GetAllDimensions()).Returns(_mockDimensions);
            _storeService.SetAppState(new AppState
            {
                accessToken = "t",
                lang = "es",
                dimensionLevels = new[] { new DimensionLevelEntry(DimensionCode.DietChanges, level) }
            });
        }

        [Test]
        public void PreviousLevels_HiddenByDefault_InProgressKept_AndNotCounted()
        {
            SetDietLevel(ContentLevel.Advanced);

            _vm.SetRawDataForTesting(PreviousLevelMissions(), PreviousLevelProgress());

            MissionDisplayGroup diet = _vm.DisplayGroups.Single();
            CollectionAssert.AreEqual(new[] { "b-run", "a-1" }, diet.Missions.Select(m => m.Mission.id).ToArray());
            Assert.AreEqual(2, diet.PreviousLevelsCount);
            Assert.IsFalse(diet.ShowsPreviousLevels);
            Assert.AreEqual(1, diet.TotalCount, "only the user's level");
            Assert.AreEqual(0, diet.CompletedCount);
        }

        [Test]
        public void TogglePreviousLevels_ShowsThemAndHidesThemAgain()
        {
            SetDietLevel(ContentLevel.Advanced);
            _vm.SetRawDataForTesting(PreviousLevelMissions(), PreviousLevelProgress());

            _vm.TogglePreviousLevels(DimensionCode.DietChanges);

            MissionDisplayGroup diet = _vm.DisplayGroups.Single();
            Assert.AreEqual(4, diet.Missions.Count);
            Assert.IsTrue(diet.ShowsPreviousLevels);
            Assert.AreEqual(2, diet.PreviousLevelsCount);

            _vm.TogglePreviousLevels(DimensionCode.DietChanges);

            Assert.AreEqual(2, _vm.DisplayGroups.Single().Missions.Count);
        }

        [Test]
        public void PreviousLevels_ExplicitLevelFilter_ShowsThatLevel()
        {
            SetDietLevel(ContentLevel.Advanced);
            _vm.SetRawDataForTesting(PreviousLevelMissions(), PreviousLevelProgress());

            _vm.SetLevelFilter(MissionLevel.Beginner);

            MissionDisplayGroup diet = _vm.DisplayGroups.Single();
            CollectionAssert.AreEquivalent(new[] { "b-new", "b-run" }, diet.Missions.Select(m => m.Mission.id).ToArray());
            Assert.AreEqual(0, diet.PreviousLevelsCount);
        }

        [Test]
        public void PreviousLevels_OnlyPreviousContent_KeepsTheGroupWithItsRow()
        {
            SetDietLevel(ContentLevel.Advanced);
            var missions = new[] { new Mission { id = "b-new", code = "M.B1.1", dimensionId = "dim-1", level = MissionLevel.Beginner } };

            _vm.SetRawDataForTesting(missions, new MissionProgress[0]);

            MissionDisplayGroup diet = _vm.DisplayGroups.Single();
            Assert.AreEqual(0, diet.Missions.Count);
            Assert.AreEqual(1, diet.PreviousLevelsCount);
        }
    }
}
