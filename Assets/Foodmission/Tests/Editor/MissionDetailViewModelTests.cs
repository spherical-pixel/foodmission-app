using System;
using System.Threading.Tasks;

using Moq;
using NUnit.Framework;

using Unity.AppUI.Navigation;
using Unity.AppUI.Navigation.Generated;

namespace eu.foodmission.platform.Tests
{
    [TestFixture]
    public class MissionDetailViewModelTests
    {
        private Mock<IMissionService> _missions;
        private Mock<IDimensionService> _dimensions;
        private Mock<IQuestService> _quests;
        private Mock<IMissionFailureService> _failures;
        private TestStoreService _store;
        private MissionDetailViewModel _vm;
        private string _navAction;
        private Argument[] _navArgs;

        [SetUp]
        public void SetUp()
        {
            _navAction = null;
            _navArgs = null;
            _missions = new Mock<IMissionService>();
            _dimensions = new Mock<IDimensionService>();
            _dimensions.Setup(d => d.IsLoaded).Returns(true);
            _quests = new Mock<IQuestService>();
            _failures = new Mock<IMissionFailureService>();
            _store = new TestStoreService();
            _store.SetAppState(new AppState { userId = "u1", userCurrentQuestId = "q1", lang = "es" });
            _quests.Setup(q => q.GetQuestAsync("q1", null)).ReturnsAsync((new Quest
            {
                id = "q1",
                items = new[]
                {
                    new QuestItem { contentType = QuestContentType.Mission, contentCode = "M.B1.4" },
                    new QuestItem { contentType = QuestContentType.Mission, contentCode = "M.Z9.8" }
                }
            }, (ApiErrorResponse)null));
            _vm = new MissionDetailViewModel(_store, _missions.Object, _dimensions.Object, _quests.Object, _failures.Object);
            _vm.NavigationRequested += (action, args) => { _navAction = action; _navArgs = args; };
        }

        [TearDown]
        public void TearDown()
        {
            _vm?.Dispose();
        }

        private Task LoadAsync(string code, float progress = 0f, bool completed = false, string status = null, DateTime? startedLocal = null)
        {
            _missions.Setup(m => m.GetMissionAsync(code, null)).ReturnsAsync((new Mission { id = "id", code = code, title = "T", level = "BEGINNER" }, (ApiErrorResponse)null));
            _missions.Setup(m => m.GetMissionProgressAsync(code, null)).ReturnsAsync((new MissionProgress
            {
                missionCode = code, progress = progress, completed = completed, status = status, startedAt = startedLocal?.ToUniversalTime()
            }, (ApiErrorResponse)null));
            return _vm.LoadMissionAsync(code);
        }

        // Monday 15:00 local: the 7-day window ends next Monday 15:00
        private static readonly DateTime Started = new DateTime(2026, 10, 5, 15, 0, 0, DateTimeKind.Local);

        [Test]
        public async Task Schedule_ActiveMission_ShowsStartEndAndDay()
        {
            _vm.Clock = () => Started.AddDays(1).AddHours(19); // Wednesday 10:00
            await LoadAsync("M.B1.4", 40f, startedLocal: Started);

            Assert.IsTrue(_vm.ShowsSchedule);
            Assert.AreEqual(Started, _vm.StartLocal);
            Assert.AreEqual(Started.AddDays(7), _vm.DeadlineLocal);
            Assert.AreEqual(2, _vm.ScheduleDay, "days count from the start time, so the window has 7 of them");
            Assert.IsFalse(_vm.IsLastDay);
        }

        [Test]
        public async Task Schedule_DayBounds()
        {
            await LoadAsync("M.B1.4", startedLocal: Started);

            _vm.Clock = () => Started;
            Assert.AreEqual(1, _vm.ScheduleDay);

            _vm.Clock = () => Started.AddDays(6).AddHours(1);
            Assert.AreEqual(7, _vm.ScheduleDay);
            Assert.IsTrue(_vm.IsLastDay);
        }

        [Test]
        public async Task Schedule_HiddenWhenNotStartedOrResolved()
        {
            await LoadAsync("M.B1.4");
            Assert.IsFalse(_vm.ShowsSchedule, "not started");

            await LoadAsync("M.B1.4", 100f, completed: true, startedLocal: Started);
            Assert.IsFalse(_vm.ShowsSchedule, "completed");
        }

        [Test]
        public async Task Load_CurrentQuestMission_CanActWithCatalogModules()
        {
            await LoadAsync("M.B1.4", 40f);

            Assert.AreSame(MissionInteractionCatalog.Get("M.B1.4"), _vm.Interaction);
            Assert.IsTrue(_vm.IsCurrentQuestMission);
            Assert.IsTrue(_vm.CanAct);
            Assert.AreEqual(40, _vm.ProgressPercent);
            Assert.AreEqual(0, _vm.ModuleButtons.Count, "the meal diary is not offered here");
        }

        [Test]
        public async Task Load_MissionOutsideCurrentQuest_CannotAct()
        {
            await LoadAsync("M.B2.1");

            Assert.IsFalse(_vm.IsCurrentQuestMission);
            Assert.IsFalse(_vm.CanAct);
            Assert.IsTrue(_vm.ShowsNotCurrentQuest);
            Assert.AreEqual(0, _vm.ModuleButtons.Count);
        }

        [Test]
        public async Task Load_MissionOutsideCurrentQuest_OffersItsQuest()
        {
            _quests.Setup(q => q.GetQuestsAsync(null, null, null)).ReturnsAsync((new[]
            {
                new Quest { id = "q2", code = "Q2", available = false, items = new[] { new QuestItem { contentType = QuestContentType.Mission, contentCode = "M.B2.1" } } },
                new Quest { id = "q3", code = "Q3", available = true, items = new[] { new QuestItem { contentType = QuestContentType.Mission, contentCode = "M.B2.1" } } }
            }, (ApiErrorResponse)null));

            await LoadAsync("M.B2.1");
            _vm.OpenContainingQuest();

            Assert.AreEqual("q3", _vm.ContainingQuest?.id, "available quests first");
            Assert.IsTrue(_vm.ShowsGoToQuest);
            Assert.AreEqual(Actions.open_quest, _navAction);
            CollectionAssert.AreEquivalent(new[] { "code", "id" }, Array.ConvertAll(_navArgs, a => a.name));
        }

        [Test]
        public async Task Load_MissionOutsideCurrentQuest_LoadsTheDetailOfQuestsOfItsDimensionAndLevel()
        {
            // GET /quests has no items: only same dimension + level quests are opened
            _missions.Setup(m => m.GetMissionAsync("M.B2.1", null)).ReturnsAsync((new Mission { id = "id", code = "M.B2.1", title = "T", dimensionId = "d1", level = "BEGINNER" }, (ApiErrorResponse)null));
            _missions.Setup(m => m.GetMissionProgressAsync("M.B2.1", null)).ReturnsAsync((new MissionProgress { missionCode = "M.B2.1" }, (ApiErrorResponse)null));
            _quests.Setup(q => q.GetQuestsAsync(null, null, null)).ReturnsAsync((new[]
            {
                new Quest { id = "q1", code = "Q1", dimensionId = "d1", level = "BEGINNER", available = true },
                new Quest { id = "q2", code = "Q2", dimensionId = "d2", level = "BEGINNER", available = true },
                new Quest { id = "q3", code = "Q3", dimensionId = "d1", level = "ADVANCED", available = true },
                new Quest { id = "q4", code = "Q4", dimensionId = "d1", level = "BEGINNER", available = true }
            }, (ApiErrorResponse)null));
            _quests.Setup(q => q.GetQuestAsync("Q4", null)).ReturnsAsync((new Quest
            {
                id = "q4", code = "Q4", items = new[] { new QuestItem { contentType = QuestContentType.Mission, contentCode = "M.B2.1" } }
            }, (ApiErrorResponse)null));

            await _vm.LoadMissionAsync("M.B2.1");

            Assert.AreEqual("q4", _vm.ContainingQuest?.id);
            Assert.IsTrue(_vm.ShowsGoToQuest);
            _quests.Verify(q => q.GetQuestAsync("Q2", It.IsAny<string>()), Times.Never);
            _quests.Verify(q => q.GetQuestAsync("Q3", It.IsAny<string>()), Times.Never);
        }

        [Test]
        public async Task Load_MissionInNoQuest_DoesNotOfferAQuest()
        {
            await LoadAsync("M.B2.1");

            Assert.IsTrue(_vm.ShowsNotCurrentQuest);
            Assert.IsNull(_vm.ContainingQuest);
            Assert.IsFalse(_vm.ShowsGoToQuest);
        }

        [Test]
        public async Task Load_MissionInCurrentQuest_DoesNotOfferAQuest()
        {
            await LoadAsync("M.B1.4");

            Assert.AreEqual("q1", _vm.ContainingQuest?.id);
            Assert.IsFalse(_vm.ShowsGoToQuest);
            _quests.Verify(q => q.GetQuestsAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }

        [Test]
        public async Task Load_PendingRule_IsNotAvailable()
        {
            await LoadAsync("M.Z9.8");

            Assert.IsTrue(_vm.IsPendingRule);
            Assert.IsFalse(_vm.CanAct);
            Assert.IsFalse(_vm.ShowsNotCurrentQuest);
        }

        [Test]
        public async Task Load_Completed_CannotAct()
        {
            await LoadAsync("M.B1.4", 100f, true);

            Assert.IsTrue(_vm.IsCompleted);
            Assert.IsFalse(_vm.CanAct);
        }

        [Test]
        public async Task OpenCheckIn_OpensTheSameCheckInAsHome()
        {
            await LoadAsync("M.B1.4");

            _vm.OpenCheckIn();

            Assert.AreEqual(Actions.open_mission_checkin, _navAction);
            Assert.AreEqual(0, _navArgs.Length, "every active mission is asked, whatever the entry");
        }

        [Test]
        public async Task OpenCheckIn_WhenCannotAct_DoesNothing()
        {
            await LoadAsync("M.B2.1");

            _vm.OpenCheckIn();

            Assert.IsNull(_navAction);
        }

        [Test]
        public async Task OpenModule_NavigatesToModuleAction()
        {
            await LoadAsync("M.B1.4");

            _vm.OpenModule(MissionInteractionCatalog.FindProduct);

            Assert.AreEqual(Actions.go_to_quicksearch, _navAction);
        }

        [Test]
        public async Task ProgressLine_CountsSwaps_AndIsAPercentageWhenResolved()
        {
            int target = MissionInteractionCatalog.Get("M.B1.4").Steps[0].DaySwaps.Target;
            await LoadAsync("M.B1.4", 100f / target, startedLocal: Started);
            Assert.AreEqual(CheckInResultLines.SwapsKey, _vm.ProgressLine.Key);
            CollectionAssert.AreEqual(new object[] { 1, target }, _vm.ProgressLine.Args);

            await LoadAsync("M.B1.4", 100f, completed: true, startedLocal: Started);
            Assert.AreEqual(CheckInResultLines.PercentKey, _vm.ProgressLine.Key);
            CollectionAssert.AreEqual(new object[] { 100 }, _vm.ProgressLine.Args);
        }

        [Test]
        public async Task Load_MissionError_SetsErrorDetail()
        {
            var error = new ApiErrorResponse { message = "404" };
            _missions.Setup(m => m.GetMissionAsync("M.B1.4", null)).ReturnsAsync(((Mission)null, error));

            await _vm.LoadMissionAsync("M.B1.4");

            Assert.AreSame(error, _vm.ErrorDetail);
            Assert.IsFalse(_vm.IsLoading);
        }

        [Test]
        public async Task LoadMissionAsync_ById_FetchesProgressByMissionCode()
        {
            _missions.Setup(m => m.GetMissionAsync("mission-id", null)).ReturnsAsync((new Mission { id = "mission-id", code = "M.B2.1", title = "T", level = "BEGINNER" }, (ApiErrorResponse)null));
            _missions.Setup(m => m.GetMissionProgressAsync(It.IsAny<string>(), null)).ReturnsAsync((new MissionProgress { missionCode = "M.B2.1", progress = 10 }, (ApiErrorResponse)null));

            await _vm.LoadMissionAsync("mission-id");

            _missions.Verify(m => m.GetMissionProgressAsync("M.B2.1", null), Times.Once);
            _missions.Verify(m => m.GetMissionProgressAsync("mission-id", null), Times.Never);
        }

        [Test]
        public async Task Load_FailedMission_ShowsFailedState_AndCanRestart()
        {
            await LoadAsync("M.B1.4", 100f, status: ProgressStatus.Failed);

            Assert.IsTrue(_vm.IsFailed);
            Assert.IsFalse(_vm.IsCompleted);
            Assert.IsFalse(_vm.CanAct);
            Assert.IsFalse(_vm.ShowsNotCurrentQuest);
            Assert.IsTrue(_vm.CanRestartFailed);
            Assert.IsFalse(_vm.CanRestartActive);
            Assert.AreEqual(0, _vm.ProgressPercent);
            _failures.Verify(f => f.Acknowledge(It.Is<MissionProgress>(p => p.missionCode == "M.B1.4")), Times.Once);
        }

        [Test]
        public async Task Load_FailedMission_NotInCurrentQuest_CannotRestart()
        {
            await LoadAsync("M.Z9.9", 0f, status: ProgressStatus.Failed);

            Assert.IsTrue(_vm.IsFailed);
            Assert.IsFalse(_vm.CanRestartFailed);
        }

        [Test]
        public async Task Load_ActiveMission_CanRestartActive()
        {
            await LoadAsync("M.B1.4", 40f, status: ProgressStatus.InProgress);

            Assert.IsTrue(_vm.CanAct);
            Assert.IsTrue(_vm.CanRestartActive);
            Assert.IsFalse(_vm.CanRestartFailed);
        }

        [Test]
        public async Task RestartMission_WhenFailed_RestartsAndUpdatesProgress()
        {
            await LoadAsync("M.B1.4", 0f, status: ProgressStatus.Failed);
            var restarted = new MissionProgress { missionCode = "M.B1.4", status = ProgressStatus.InProgress, startedAt = DateTime.UtcNow };
            _failures.Setup(f => f.RestartAsync(It.IsAny<MissionProgress>(), It.IsAny<int?>())).ReturnsAsync((restarted, (ApiErrorResponse)null));

            await _vm.RestartMissionAsync();

            Assert.AreSame(restarted, _vm.MissionProgress);
            Assert.IsFalse(_vm.IsFailed);
            Assert.IsTrue(_vm.CanAct);
        }

        [Test]
        public async Task RestartMission_WhenActive_GivesUpAndRestarts()
        {
            await LoadAsync("M.B1.4", 40f, status: ProgressStatus.InProgress);
            _failures.Setup(f => f.GiveUpAndRestartAsync("M.B1.4", null))
                .ReturnsAsync((new MissionProgress { missionCode = "M.B1.4", status = ProgressStatus.InProgress, startedAt = DateTime.UtcNow }, (ApiErrorResponse)null));

            await _vm.RestartMissionAsync();

            _failures.Verify(f => f.GiveUpAndRestartAsync("M.B1.4", null), Times.Once);
            Assert.AreEqual(0, _vm.ProgressPercent);
        }

        [Test]
        public async Task RestartMission_WhenRestartFailsAfterGivingUp_ReloadsFailedState_AndShowsError()
        {
            await LoadAsync("M.B1.4", 40f, status: ProgressStatus.InProgress);
            var error = new ApiErrorResponse { message = "network" };
            _failures.Setup(f => f.GiveUpAndRestartAsync("M.B1.4", null)).ReturnsAsync(((MissionProgress)null, error));
            _missions.Setup(m => m.GetMissionProgressAsync("M.B1.4", null))
                .ReturnsAsync((new MissionProgress { missionCode = "M.B1.4", status = ProgressStatus.Failed }, (ApiErrorResponse)null));

            await _vm.RestartMissionAsync();

            Assert.AreSame(error, _vm.ErrorDetail);
            Assert.IsTrue(_vm.IsFailed);
            Assert.IsTrue(_vm.CanRestartFailed);
            Assert.IsFalse(_vm.IsLoading);
        }

        [Test]
        public async Task Load_ActiveMission_WithoutStatus_CannotRestartActive()
        {
            // Old backend (before pr-402): no status, no restart endpoint
            await LoadAsync("M.B1.4", 40f);

            Assert.IsTrue(_vm.CanAct);
            Assert.IsFalse(_vm.CanRestartActive);
        }

        [Test]
        public async Task NotStarted_CanStartButNotAct()
        {
            await LoadAsync("M.B1.4", status: ProgressStatus.NotStarted);

            Assert.IsFalse(_vm.IsStarted);
            Assert.IsTrue(_vm.CanStart);
            Assert.IsFalse(_vm.CanAct);
            Assert.IsFalse(_vm.ShowsSchedule);
            Assert.IsFalse(_vm.CanRestartActive);
            Assert.AreEqual(0, _vm.ModuleButtons.Count);
        }

        [Test]
        public async Task NotStarted_OutsideTheCurrentQuest_CannotStart()
        {
            await LoadAsync("M.A1.1", status: ProgressStatus.NotStarted);

            Assert.IsFalse(_vm.CanStart);
            Assert.IsTrue(_vm.ShowsNotCurrentQuest);
        }

        [Test]
        public async Task StartedAtZero_CanAct()
        {
            await LoadAsync("M.B1.4", status: ProgressStatus.InProgress, startedLocal: Started);

            Assert.IsTrue(_vm.IsStarted);
            Assert.IsFalse(_vm.CanStart);
            Assert.IsTrue(_vm.CanAct);
        }

        [Test]
        public async Task StartMissionAsync_Success_UsesTheReturnedProgress()
        {
            await LoadAsync("M.B1.4", status: ProgressStatus.NotStarted);
            var started = new MissionProgress { missionCode = "M.B1.4", status = ProgressStatus.InProgress, startedAt = DateTime.UtcNow };
            _missions.Setup(m => m.StartMissionProgressAsync("M.B1.4", null, null)).ReturnsAsync((started, (ApiErrorResponse)null));

            Assert.IsTrue(await _vm.StartMissionAsync(5));

            _missions.Verify(m => m.StartMissionProgressAsync("M.B1.4", null, null), Times.Once, "only M.B1.3 sends inputs");
            Assert.IsTrue(_vm.CanAct);
            Assert.IsFalse(_vm.CanStart);
        }

        [Test]
        public async Task StartMissionAsync_Error_ShowsItAndReloads()
        {
            await LoadAsync("M.B1.4", status: ProgressStatus.NotStarted);
            var error = new ApiErrorResponse { message = "x" };
            _missions.Setup(m => m.StartMissionProgressAsync("M.B1.4", null, null)).ReturnsAsync(((MissionProgress)null, error));

            Assert.IsFalse(await _vm.StartMissionAsync(null));
            Assert.AreSame(error, _vm.ErrorDetail);
            _missions.Verify(m => m.GetMissionProgressAsync("M.B1.4", null), Times.Exactly(2));
        }

        [Test]
        public async Task StartMissionAsync_WhileStarting_IsIgnored()
        {
            await LoadAsync("M.B1.4", status: ProgressStatus.NotStarted);
            var pending = new TaskCompletionSource<(MissionProgress, ApiErrorResponse)>();
            _missions.Setup(m => m.StartMissionProgressAsync("M.B1.4", null, null)).Returns(pending.Task);

            Task<bool> first = _vm.StartMissionAsync(null);
            bool second = await _vm.StartMissionAsync(null);
            pending.SetResult((new MissionProgress { status = ProgressStatus.InProgress, startedAt = DateTime.UtcNow }, null));
            await first;

            Assert.IsFalse(second);
            _missions.Verify(m => m.StartMissionProgressAsync("M.B1.4", null, null), Times.Once);
        }

        [Test]
        public async Task RestartMission_WhenFailed_PassesTheMeatCount()
        {
            _quests.Setup(q => q.GetQuestAsync("q1", null)).ReturnsAsync((new Quest
            {
                id = "q1",
                items = new[] { new QuestItem { contentType = QuestContentType.Mission, contentCode = "M.B1.3" } }
            }, (ApiErrorResponse)null));
            await LoadAsync("M.B1.3", 0f, status: ProgressStatus.Failed);
            _failures.Setup(f => f.RestartAsync(It.IsAny<MissionProgress>(), 2))
                .ReturnsAsync((new MissionProgress { missionCode = "M.B1.3", status = ProgressStatus.InProgress, startedAt = DateTime.UtcNow }, (ApiErrorResponse)null));

            await _vm.RestartMissionAsync(2);

            _failures.Verify(f => f.RestartAsync(It.IsAny<MissionProgress>(), 2), Times.Once);
            Assert.IsTrue(_vm.CanAct);
        }

        [Test]
        public async Task ProgressLoadError_DoesNotOfferStart()
        {
            _missions.Setup(m => m.GetMissionAsync("M.B1.4", null)).ReturnsAsync((new Mission { id = "id", code = "M.B1.4", title = "T", level = "BEGINNER" }, (ApiErrorResponse)null));
            _missions.Setup(m => m.GetMissionProgressAsync("M.B1.4", null)).ReturnsAsync(((MissionProgress)null, new ApiErrorResponse { message = "network" }));

            await _vm.LoadMissionAsync("M.B1.4");

            Assert.IsFalse(_vm.CanStart, "unknown progress: the mission may be running");
            Assert.IsTrue(_vm.CanAct);
        }

        [Test]
        public async Task RestartMission_WhenGivingUpFails_ReturnsFalse()
        {
            await LoadAsync("M.B1.4", 40f, status: ProgressStatus.InProgress, startedLocal: Started);
            _failures.Setup(f => f.GiveUpAndRestartAsync("M.B1.4", null)).ReturnsAsync(((MissionProgress)null, new ApiErrorResponse { message = "x" }));

            Assert.IsFalse(await _vm.RestartMissionAsync());
        }

        [Test]
        public async Task RestartMission_WhenItWorks_ReturnsTrue()
        {
            await LoadAsync("M.B1.4", 0f, status: ProgressStatus.Failed);
            _failures.Setup(f => f.RestartAsync(It.IsAny<MissionProgress>(), It.IsAny<int?>()))
                .ReturnsAsync((new MissionProgress { missionCode = "M.B1.4", status = ProgressStatus.InProgress, startedAt = DateTime.UtcNow }, (ApiErrorResponse)null));

            Assert.IsTrue(await _vm.RestartMissionAsync());
        }
    }
}
