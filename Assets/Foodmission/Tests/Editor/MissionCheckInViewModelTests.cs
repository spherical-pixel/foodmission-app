using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

using Moq;
using NUnit.Framework;

namespace eu.foodmission.platform.Tests
{
    [TestFixture]
    public class MissionCheckInViewModelTests
    {
        private static readonly DateTime Now = CheckInPlannerTests.Now;

        private Mock<ICheckInService> _checkIn;
        private Mock<IMissionEventEmitter> _emitter;
        private Mock<IMissionService> _missions;
        private MissionCheckInViewModel _vm;
        private readonly List<IReadOnlyList<PendingReportItem>> _sent = new();

        [SetUp]
        public void SetUp()
        {
            _sent.Clear();
            _checkIn = new Mock<ICheckInService>();
            _emitter = new Mock<IMissionEventEmitter>();
            _missions = new Mock<IMissionService>();
            _emitter.Setup(e => e.SendAsync(It.IsAny<IReadOnlyList<PendingReportItem>>()))
                .Callback<IReadOnlyList<PendingReportItem>>(items =>
                {
                    _sent.Add(items);
                    foreach (var i in items)
                    {
                        i.Sent = true;
                    }
                })
                .ReturnsAsync(MissionReportSendResult.Ok);
            var store = new TestStoreService();
            store.SetAppState(new AppState { userId = "u1", userCurrentQuestId = "q1" });
            _vm = new MissionCheckInViewModel(store, _checkIn.Object, _emitter.Object, _missions.Object) { Clock = () => Now };
        }

        [TearDown]
        public void TearDown()
        {
            _vm?.Dispose();
        }

        private async Task LoadAsync(params CheckInMission[] missions)
        {
            var plan = CheckInPlanner.Plan(CheckInPlannerTests.Inputs(missions));
            _checkIn.Setup(c => c.LoadPlanAsync()).ReturnsAsync((plan, (ApiErrorResponse)null));
            await _vm.LoadAsync();
        }

        /// <summary>Step of the n-th day page (0 = today, then most recent first).</summary>
        private int DayStep(int dayIndex) => _vm.Plan.StepOfDay(_vm.Plan.MealDays[dayIndex].Day);

        private async Task CompleteAsync()
        {
            await _vm.GoToStepAsync(_vm.SummaryStepIndex);
            await _vm.GoNextAsync();
        }

        [Test]
        public async Task LoadAsync_EmptyPlan_IsUpToDate()
        {
            await LoadAsync();

            Assert.IsTrue(_vm.IsUpToDate);
        }

        [Test]
        public async Task LoadAsync_StepsAreTodayThenWeekThenCatchUpThenPastDaysThenSummary()
        {
            await LoadAsync(CheckInPlannerTests.PerMeal(Now.Date.AddDays(-1)), CheckInPlannerTests.M("M.A5.4", Now), CheckInPlannerTests.M("M.B2.1"));

            Assert.AreEqual(1 + 1 + 1 + 1 + 1 + 1, _vm.StepCount);
            CollectionAssert.AreEqual(
                new[] { CheckInStepKind.MealDay, CheckInStepKind.DayEvent, CheckInStepKind.MissionStep, CheckInStepKind.CatchUp, CheckInStepKind.MealDay, CheckInStepKind.Summary },
                Enumerable.Range(0, _vm.StepCount).Select(_vm.KindOf).ToArray());
            Assert.AreEqual(0, _vm.ItemIndexOf(2));
            Assert.AreEqual(1, _vm.ItemIndexOf(4), "yesterday is the second day page");
            Assert.AreEqual("MISSION_CHECKIN_Q_MEALS_TODAY", _vm.NutriPromptKey);
        }

        [Test]
        public async Task ToggleMealEvent_RequiresChosenMeal_AndMeatFlagsAreExclusive()
        {
            await LoadAsync(CheckInPlannerTests.M("M.B1.1", Now.Date));

            _vm.ToggleMealEvent(0, "LUNCH", ClientEventTypes.MealMeatFree);
            Assert.IsFalse(_vm.Answers.MealDays[0].Meals.ContainsKey("LUNCH"), "meal not chosen yet");

            _vm.ToggleMeal(0, "LUNCH");
            _vm.ToggleMealEvent(0, "LUNCH", ClientEventTypes.MealMeatFree);
            _vm.ToggleMealEvent(0, "LUNCH", ClientEventTypes.MealMeatConsumed);

            CollectionAssert.AreEquivalent(new[] { ClientEventTypes.MealMeatConsumed }, _vm.Answers.MealDays[0].Meals["LUNCH"]);
        }

        [Test]
        public async Task ChosenMeal_NeedsMeatOrMeatFree_ToGoOn()
        {
            await LoadAsync(CheckInPlannerTests.M("M.B1.1", Now.Date));
            Assert.IsTrue(_vm.IsStepValid(0), "no meal chosen");

            _vm.ToggleMeal(0, "LUNCH");
            Assert.IsFalse(_vm.IsStepValid(0));

            _vm.ToggleMealEvent(0, "LUNCH", ClientEventTypes.MealMeatConsumed);
            Assert.IsTrue(_vm.IsStepValid(0));

            _vm.ToggleMeal(0, "DINNER");
            Assert.IsFalse(_vm.IsStepValid(0), "every chosen meal");
        }

        [Test]
        public async Task GoNext_WithAMealUnanswered_IsOffered_AndPointsAtIt()
        {
            await LoadAsync(CheckInPlannerTests.M("M.B1.1", Now.Date));
            int asked = -1;
            _vm.AnswerMissing += step => asked = step;
            _vm.ToggleMeal(0, "LUNCH");
            _vm.ToggleMealCollapsed(0, "LUNCH");

            Assert.IsTrue(_vm.CanGoNext, "a disabled button doesn't say what is missing");
            Assert.IsFalse(_vm.IsMissingHighlighted(0), "not before trying to go on");
            await _vm.GoNextAsync();

            Assert.AreEqual(0, _vm.CurrentStepIndex);
            Assert.AreEqual(0, asked);
            Assert.IsTrue(_vm.IsMissingHighlighted(0));
            Assert.IsFalse(_vm.IsMealCollapsed(0, "LUNCH"), "what is missing is unfolded");

            _vm.ToggleMealEvent(0, "LUNCH", ClientEventTypes.MealMeatFree);
            Assert.IsFalse(_vm.IsMissingHighlighted(0), "answered");
            _vm.ToggleMeal(0, "DINNER");
            Assert.IsFalse(_vm.IsMissingHighlighted(0), "a meal just marked is not a mistake yet");
        }

        [Test]
        public async Task DayLeftUnanswered_IsHighlightedWhenComingBack()
        {
            await LoadAsync(CheckInPlannerTests.M("M.B1.1", Now.Date.AddDays(-1)));
            int yesterday = DayStep(1);
            await _vm.GoToDayAsync(Now.Date.AddDays(-1));
            Assert.AreEqual(yesterday, _vm.CurrentStepIndex);
            _vm.ToggleMeal(yesterday, "LUNCH");

            await _vm.GoPreviousAsync();

            Assert.IsTrue(_vm.IsMissingHighlighted(yesterday));
        }

        [Test]
        public async Task DayWithAMealUnanswered_IsNotDone_EvenWithAnotherMealTold()
        {
            await LoadAsync(CheckInPlannerTests.M("M.B1.1", Now.Date));
            _vm.ToggleMeal(0, "DINNER");
            _vm.ToggleMealEvent(0, "DINNER", ClientEventTypes.MealMeatConsumed);
            Assert.IsTrue(_vm.IsDayAnswered(Now.Date));

            _vm.ToggleMeal(0, "LUNCH");

            Assert.IsFalse(_vm.IsDayAnswered(Now.Date));
        }

        [Test]
        public async Task ToggleMeal_OffAndOn_KeepsWhatItHad()
        {
            await LoadAsync(CheckInPlannerTests.PerMeal(Now.Date));
            _vm.ToggleMeal(0, "LUNCH");
            _vm.ToggleMealEvent(0, "LUNCH", ClientEventTypes.MealLegumeConsumed);

            _vm.ToggleMeal(0, "LUNCH");
            Assert.IsFalse(_vm.Answers.MealDays[0].Meals.ContainsKey("LUNCH"), "not recorded while unmarked");
            Assert.IsEmpty(_vm.BuildSummary());
            _vm.ToggleMeal(0, "LUNCH");

            CollectionAssert.AreEqual(new[] { ClientEventTypes.MealLegumeConsumed }, _vm.Answers.MealDays[0].Meals["LUNCH"]);
        }

        [Test]
        public async Task ToggleMealCollapsed_FoldsAChosenMeal_WithoutChangingIt()
        {
            await LoadAsync(CheckInPlannerTests.PerMeal(Now.Date));
            _vm.ToggleMealCollapsed(0, "LUNCH");
            Assert.IsFalse(_vm.IsMealCollapsed(0, "LUNCH"), "only a chosen meal folds");

            _vm.ToggleMeal(0, "LUNCH");
            _vm.ToggleMealEvent(0, "LUNCH", ClientEventTypes.MealLegumeConsumed);
            _vm.ToggleMealCollapsed(0, "LUNCH");

            Assert.IsTrue(_vm.IsMealCollapsed(0, "LUNCH"));
            Assert.IsFalse(_vm.IsMealCollapsed(0, "DINNER"));
            CollectionAssert.AreEqual(new[] { ClientEventTypes.MealLegumeConsumed }, _vm.Answers.MealDays[0].Meals["LUNCH"]);

            _vm.ToggleMeal(0, "LUNCH");
            _vm.ToggleMeal(0, "LUNCH");
            Assert.IsFalse(_vm.IsMealCollapsed(0, "LUNCH"), "marking it again opens it");
        }

        [Test]
        public async Task ToggleMeal_OnlyOpenTypes()
        {
            var inputs = CheckInPlannerTests.Inputs(CheckInPlannerTests.PerMeal(Now.Date));
            inputs.LoggedMealTypes[Now.Date] = new HashSet<string> { "LUNCH" };
            _checkIn.Setup(c => c.LoadPlanAsync()).ReturnsAsync((CheckInPlanner.Plan(inputs), (ApiErrorResponse)null));
            await _vm.LoadAsync();

            _vm.ToggleMeal(0, "LUNCH");

            Assert.IsFalse(_vm.Answers.MealDays[0].Meals.ContainsKey("LUNCH"));
        }

        [Test]
        public async Task SummaryStep_WhenNothingToSend_SaysSoAndClosesWithoutSending()
        {
            await LoadAsync(CheckInPlannerTests.M("M.B2.1"));
            bool dismissed = false;
            bool completed = false;
            _vm.CheckInDismissed += () => dismissed = true;
            _vm.CheckInCompleted += _ => completed = true;

            await _vm.GoToStepAsync(_vm.SummaryStepIndex);
            Assert.IsTrue(_vm.IsSummaryEmpty);
            Assert.AreEqual("MISSION_CHECKIN_SUMMARY_EMPTY", _vm.NutriPromptKey);
            Assert.IsTrue(_vm.IsStepValid(_vm.SummaryStepIndex), "the empty summary must still let the user leave");

            await _vm.GoNextAsync();

            Assert.IsTrue(dismissed);
            Assert.IsFalse(completed);
            Assert.AreEqual(0, _sent.Count);
        }

        [Test]
        public async Task SummaryStep_WithSomethingToSend_UsesTheSummaryPrompt()
        {
            await LoadAsync(CheckInPlannerTests.M("M.B2.1"));
            _vm.SetCount(0, 2);

            await _vm.GoToStepAsync(_vm.SummaryStepIndex);

            Assert.IsFalse(_vm.IsSummaryEmpty);
            Assert.AreEqual("MISSION_REPORT_SUMMARY_TITLE", _vm.NutriPromptKey);
            Assert.IsTrue(_vm.IsStepValid(_vm.SummaryStepIndex));
        }

        [Test]
        public async Task HasUnsentAnswers_TracksAnswersUntilTheyAreSent()
        {
            await LoadAsync(CheckInPlannerTests.M("M.B2.1"));
            Assert.IsFalse(_vm.HasUnsentAnswers);

            _vm.SetCount(0, 2);
            Assert.IsTrue(_vm.HasUnsentAnswers);

            await CompleteAsync();
            Assert.IsFalse(_vm.HasUnsentAnswers);
        }

        private void SetupMission(string code, string goal, float progress, DateTime? startedAt = null)
        {
            _missions.Setup(m => m.GetMissionAsync(code, null)).ReturnsAsync((new Mission { code = code, title = "Title " + code, goal = goal }, (ApiErrorResponse)null));
            _missions.Setup(m => m.GetMissionProgressAsync(code, null)).ReturnsAsync((
                new MissionProgress { missionCode = code, progress = progress, status = ProgressStatus.InProgress, startedAt = startedAt }, (ApiErrorResponse)null));
        }

        [Test]
        public async Task MissionInfo_TellsTheGoalTheRecordedProgressAndTheDay()
        {
            SetupMission("M.B6.5", "Make 5 swaps.", 40, Now.Date.AddDays(-2).AddHours(9).ToUniversalTime());
            await LoadAsync(CheckInPlannerTests.MP("M.B6.5", 0.4f));
            _vm.SetDaySwapUnits(0, ClientEventTypes.SwapSnackToFruitNuts, 3);
            CheckInMissionInfo info = null;
            _vm.MissionInfoReady += i => info = i;

            await _vm.ShowMissionInfoAsync("M.B6.5");

            Assert.AreEqual("Title M.B6.5", info.Title);
            Assert.AreEqual("Make 5 swaps.", info.Goal);
            Assert.IsTrue(info.ShowsProgress);
            Assert.AreEqual(CheckInResultLines.SwapsKey, info.Result.Line.Key);
            CollectionAssert.AreEqual(new object[] { 2, 5 }, info.Result.Line.Args, "what is marked now is not recorded yet");
            Assert.AreEqual(3, info.Result.ScheduleDay);
            Assert.AreEqual(3, _vm.Answers.MealDays[0].Swaps[ClientEventTypes.SwapSnackToFruitNuts], "looking at the mission keeps the answers");
            Assert.IsFalse(_vm.IsLoadingInfo);
        }

        [Test]
        public async Task MissionInfo_WithALimit_HidesThePercentage()
        {
            SetupMission("M.A1.1", "Below four meat meals.", 43, Now.Date.ToUniversalTime());
            await LoadAsync(CheckInPlannerTests.M("M.A1.1"));
            CheckInMissionInfo info = null;
            _vm.MissionInfoReady += i => info = i;

            await _vm.ShowMissionInfoAsync("M.A1.1");

            Assert.IsFalse(info.ShowsProgress);
            Assert.AreEqual(1, info.Result.ScheduleDay);
        }

        [Test]
        public async Task MissionInfo_WithoutProgress_StillTellsTheGoal()
        {
            SetupMission("M.B6.5", "Make 5 swaps.", 40);
            _missions.Setup(m => m.GetMissionProgressAsync("M.B6.5", null)).ReturnsAsync(((MissionProgress)null, new ApiErrorResponse { message = "x" }));
            await LoadAsync(CheckInPlannerTests.MP("M.B6.5", 0f));
            CheckInMissionInfo info = null;
            _vm.MissionInfoReady += i => info = i;

            await _vm.ShowMissionInfoAsync("M.B6.5");

            Assert.AreEqual("Make 5 swaps.", info.Goal);
            Assert.IsNull(info.Result);
            Assert.IsFalse(info.ShowsProgress);
            Assert.IsNull(_vm.ErrorDetail);
        }

        [Test]
        public async Task MissionInfo_GoalFails_ShowsTheErrorAndStaysInTheCheckIn()
        {
            SetupMission("M.B6.5", null, 40);
            _missions.Setup(m => m.GetMissionAsync("M.B6.5", null)).ReturnsAsync(((Mission)null, new ApiErrorResponse { message = "offline" }));
            await LoadAsync(CheckInPlannerTests.MP("M.B6.5", 0f));
            bool shown = false;
            _vm.MissionInfoReady += _ => shown = true;

            await _vm.ShowMissionInfoAsync("M.B6.5");

            Assert.IsFalse(shown);
            Assert.AreEqual("offline", _vm.ErrorDetail.message);
            Assert.IsFalse(_vm.LoadFailed, "OK on the error must not leave the check-in");
            Assert.IsFalse(_vm.IsLoadingInfo);
        }

        [Test]
        public async Task MissionInfo_SecondTapWhileLoading_OpensOnlyOnce()
        {
            SetupMission("M.B6.5", "Make 5 swaps.", 40);
            var pending = new TaskCompletionSource<(Mission, ApiErrorResponse)>();
            _missions.Setup(m => m.GetMissionAsync("M.B6.5", null)).Returns(pending.Task);
            await LoadAsync(CheckInPlannerTests.MP("M.B6.5", 0f));
            int shown = 0;
            _vm.MissionInfoReady += _ => shown++;

            Task first = _vm.ShowMissionInfoAsync("M.B6.5");
            Assert.IsTrue(_vm.IsLoadingInfo);
            await _vm.ShowMissionInfoAsync("M.B6.5");
            pending.SetResult((new Mission { goal = "g" }, null));
            await first;

            Assert.AreEqual(1, shown);
        }

        [Test]
        public async Task WeekCounters_CanPassTheTarget_AndTheSummaryShowsIt()
        {
            await LoadAsync(CheckInPlannerTests.M("M.B3.2"));

            _vm.SetCount(0, 7);

            Assert.AreEqual(7, _vm.Answers.MissionSteps[0].Count, "the mission asks for 3");
            Assert.AreEqual(7, _vm.BuildSummary().SelectMany(g => g.Sections).SelectMany(s => s.Rows).Single().Count);
            _vm.SetCount(0, 99);
            Assert.AreEqual(20, _vm.Answers.MissionSteps[0].Count);
        }

        [Test]
        public async Task OptionCounters_CanPassTheTarget_ButDistinctSourcesCountOnce()
        {
            await LoadAsync(CheckInPlannerTests.M("M.I4.5"));
            _vm.SetOptionCount(0, 0, 9);
            Assert.AreEqual(9, _vm.Answers.MissionSteps[0].OptionCounts[0], "the mission asks for 4");

            await LoadAsync(CheckInPlannerTests.M("M.I1.5"));
            _vm.SetOptionCount(0, 0, 9);
            Assert.AreEqual(1, _vm.Answers.MissionSteps[0].OptionCounts[0], "what counts is how many different sources");
        }

        [TestCase("M.B3.2", true, TestName = "CanFindProduct_CountOfProducts")]
        [TestCase("M.A2.1", true, TestName = "CanFindProduct_ProductChecklist")]
        [TestCase("M.B4.4", false, TestName = "CanFindProduct_NotAboutProducts_IsFalse")]
        public async Task CanFindProduct_OnlyOnProductSteps(string code, bool expected)
        {
            await LoadAsync(CheckInPlannerTests.M(code));

            Assert.AreEqual(CheckInStepKind.MissionStep, _vm.KindOf(0));
            Assert.AreEqual(expected, _vm.CanFindProduct(0));
            Assert.IsFalse(_vm.CanFindProduct(_vm.SummaryStepIndex));
        }

        [Test]
        public async Task OpenProductSearch_GoesToTheQuickSearch()
        {
            await LoadAsync(CheckInPlannerTests.M("M.B3.2"));
            string action = null;
            _vm.NavigationRequested += (a, _) => action = a;

            _vm.OpenProductSearch();

            Assert.AreEqual(Unity.AppUI.Navigation.Generated.Actions.go_to_quicksearch, action);
        }

        [Test]
        public async Task HasUnsentAnswers_AfterPartialSend_IsTrue()
        {
            await LoadAsync(CheckInPlannerTests.M("M.B2.1"));
            _vm.SetCount(0, 2);
            _emitter.Setup(e => e.SendAsync(It.IsAny<IReadOnlyList<PendingReportItem>>()))
                .Callback<IReadOnlyList<PendingReportItem>>(items => items[0].Sent = true)
                .ReturnsAsync(MissionReportSendResult.Fail(new ApiErrorResponse { message = "x" }));

            await CompleteAsync();

            Assert.IsTrue(_vm.HasPartialSend);
            Assert.IsTrue(_vm.HasUnsentAnswers);
        }

        [Test]
        public async Task Complete_SendsGroupedItems_AndRaisesOutcome()
        {
            await LoadAsync(CheckInPlannerTests.PerMeal(Now.Date), CheckInPlannerTests.M("M.B2.1"));
            _vm.ToggleMeal(0, "DINNER");
            _vm.ToggleMealEvent(0, "DINNER", ClientEventTypes.MealLegumeConsumed);
            _vm.SetCount(1, 1);
            CheckInOutcome outcome = null;
            _vm.CheckInCompleted += o => outcome = o;

            await CompleteAsync();

            Assert.AreEqual(1, _sent.Count);
            Assert.AreEqual(2, _sent[0].Count);
            Assert.AreEqual(2, outcome.ItemsSent);
        }

        [Test]
        public async Task Complete_RefreshesTheProgressOfTheAskedMission()
        {
            _missions.Setup(m => m.GetMissionProgressAsync("M.B2.1", null)).ReturnsAsync((new MissionProgress { missionCode = "M.B2.1", progress = 60 }, (ApiErrorResponse)null));
            await LoadAsync(CheckInPlannerTests.M("M.B2.1"));
            _vm.SetCount(0, 3);
            CheckInOutcome outcome = null;
            _vm.CheckInCompleted += o => outcome = o;

            await CompleteAsync();

            Assert.AreEqual(60f, outcome.Missions.Single().Progress.progress);
        }

        [Test]
        public async Task Complete_WhenSendFails_SetsErrorAndRetryReusesSameItems()
        {
            await LoadAsync(CheckInPlannerTests.M("M.B2.1"));
            _vm.SetCount(0, 1);
            var error = new ApiErrorResponse { message = "offline" };
            var lists = new List<IReadOnlyList<PendingReportItem>>();
            _emitter.Setup(e => e.SendAsync(It.IsAny<IReadOnlyList<PendingReportItem>>()))
                .Callback<IReadOnlyList<PendingReportItem>>(lists.Add)
                .ReturnsAsync(() => lists.Count == 1 ? MissionReportSendResult.Fail(error) : MissionReportSendResult.Ok);
            bool completed = false;
            _vm.CheckInCompleted += _ => completed = true;

            await CompleteAsync();
            Assert.AreSame(error, _vm.ErrorDetail);
            Assert.IsFalse(completed);

            await _vm.GoNextAsync();

            Assert.AreEqual(2, lists.Count);
            Assert.AreSame(lists[0], lists[1]);
            Assert.IsTrue(completed);
        }

        [Test]
        public async Task Mutators_AfterPartialSend_AreIgnored()
        {
            await LoadAsync(CheckInPlannerTests.M("M.B2.1"));
            _vm.SetCount(0, 2);
            _emitter.Setup(e => e.SendAsync(It.IsAny<IReadOnlyList<PendingReportItem>>()))
                .Callback<IReadOnlyList<PendingReportItem>>(items => items[0].Sent = true)
                .ReturnsAsync(MissionReportSendResult.Fail(new ApiErrorResponse { message = "x" }));

            await CompleteAsync();
            Assert.IsTrue(_vm.HasPartialSend);

            _vm.SetCount(0, 5);

            Assert.AreEqual(2, _vm.Answers.MissionSteps[0].Count);
        }

        [Test]
        public async Task ToggleEventDay_OnlyOpenDays()
        {
            await LoadAsync(CheckInPlannerTests.M("M.A5.4"));

            _vm.ToggleEventDay(0, Now.Date.AddDays(1));
            _vm.ToggleEventDay(0, Now.Date.AddDays(-7));
            Assert.AreEqual(0, _vm.Answers.DayEvents[0].Count, "future and out-of-window days are not open");

            _vm.ToggleEventDay(0, Now.Date);
            Assert.AreEqual(1, _vm.Answers.DayEvents[0].Count);

            _vm.ToggleEventDay(0, Now.Date);
            Assert.AreEqual(0, _vm.Answers.DayEvents[0].Count);
        }

        [Test]
        public async Task BuildSummary_HasOneGroupPerDayWithSomethingToSend()
        {
            await LoadAsync(CheckInPlannerTests.PerMeal(Now.Date), CheckInPlannerTests.M("M.B2.1"));
            _vm.ToggleMeal(0, "LUNCH");
            _vm.ToggleMealEvent(0, "LUNCH", ClientEventTypes.MealLegumeConsumed);

            var summary = _vm.BuildSummary();

            Assert.AreEqual(1, summary.Count);
            Assert.AreEqual(Now.Date, summary[0].Day);
            Assert.AreEqual("TYPE_LUNCH", summary[0].Sections.Single().Rows.Single().LabelKey);
        }

        [Test]
        public async Task LoadAsync_WhenServiceFails_SetsErrorDetail()
        {
            var error = new ApiErrorResponse { message = "x" };
            _checkIn.Setup(c => c.LoadPlanAsync()).ReturnsAsync(((CheckInPlan)null, error));

            await _vm.LoadAsync();

            Assert.AreSame(error, _vm.ErrorDetail);
            Assert.IsFalse(_vm.IsLoading);
        }

        [Test]
        public async Task Send_AfterMidnight_SendsWhatWasPlannedForTheLoadDay()
        {
            DateTime beforeMidnight = Now.Date.AddHours(23).AddMinutes(50);
            _vm.Clock = () => beforeMidnight;
            var inputs = CheckInPlannerTests.Inputs(CheckInPlannerTests.M("M.A5.4"));
            inputs.NowLocal = beforeMidnight;
            _checkIn.Setup(c => c.LoadPlanAsync()).ReturnsAsync((CheckInPlanner.Plan(inputs), (ApiErrorResponse)null));
            await _vm.LoadAsync();
            _vm.ToggleEventDay(0, beforeMidnight.Date);

            _vm.Clock = () => beforeMidnight.AddMinutes(20);
            await CompleteAsync();

            Assert.AreEqual(1, _sent.Count);
            Assert.AreEqual(1, _sent[0].Count, "the answer for the load day is not dropped");
        }

        [Test]
        public async Task Send_WhenProgressRefreshThrows_StillCompletesWithoutError()
        {
            CheckInOutcome outcome = null;
            _vm.CheckInCompleted += o => outcome = o;
            _missions.Setup(m => m.GetMissionProgressAsync("M.A5.4", It.IsAny<string>())).ThrowsAsync(new Exception("boom"));
            await LoadAsync(CheckInPlannerTests.M("M.A5.4"));
            _vm.ToggleEventDay(0, Now.Date);

            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Warning, new System.Text.RegularExpressions.Regex("boom"));
            await CompleteAsync();

            Assert.IsNotNull(outcome);
            Assert.IsEmpty(outcome.Missions);
            Assert.IsNull(_vm.ErrorDetail);
        }

        [Test]
        public async Task Send_AfterFullSuccess_CompletingAgainOnlyShowsTheResult()
        {
            int completions = 0;
            _vm.CheckInCompleted += _ => completions++;
            await LoadAsync(CheckInPlannerTests.M("M.A5.4"));
            _vm.ToggleEventDay(0, Now.Date);

            await CompleteAsync();
            await _vm.GoNextAsync();

            Assert.AreEqual(1, _sent.Count, "nothing is sent twice");
            Assert.AreEqual(2, completions);
        }

        [Test]
        public async Task LoadAsync_WhenServiceFails_MarksLoadFailed()
        {
            _checkIn.Setup(c => c.LoadPlanAsync()).ReturnsAsync(((CheckInPlan)null, new ApiErrorResponse { message = "x" }));

            await _vm.LoadAsync();

            Assert.IsTrue(_vm.LoadFailed);

            await LoadAsync(CheckInPlannerTests.M("M.A5.4"));
            Assert.IsFalse(_vm.LoadFailed);
        }

        private int MissionStepIndex() => Enumerable.Range(0, _vm.StepCount).First(i => _vm.KindOf(i) == CheckInStepKind.MissionStep);

        [Test]
        public async Task ProductChecklist_AddToggleRemove_BuildsOnlyCountingProducts()
        {
            await LoadAsync(CheckInPlannerTests.M("M.A2.1", Now.Date));
            int step = MissionStepIndex();

            _vm.ToggleProductOption(step, 0, 0); // origin
            _vm.ToggleProductOption(step, 0, 1); // certification
            _vm.AddProduct(step);
            _vm.ToggleProductOption(step, 1, 1); // certification only: doesn't count
            _vm.AddProduct(step);
            _vm.AddProduct(step); // max 3: ignored

            Assert.AreEqual(3, _vm.Answers.MissionSteps[0].Products.Count);
            Assert.AreEqual(1, _vm.BuildSummary().Single().Sections.Single().Rows.Count, "one product counts");
            Assert.IsTrue(_vm.HasUnsentAnswers);
        }

        [Test]
        public async Task RemoveProduct_RenumbersAndSendsOnlyRemaining()
        {
            await LoadAsync(CheckInPlannerTests.M("M.A2.1", Now.Date));
            int step = MissionStepIndex();
            _vm.AddProduct(step);
            _vm.ToggleProductOption(step, 1, 0);
            _vm.ToggleProductOption(step, 1, 3);

            _vm.RemoveProduct(step, 0);
            await CompleteAsync();

            var sent = _sent.Single();
            Assert.AreEqual(2, sent.Count);
            Assert.IsTrue(sent.All(i => (string)((Dictionary<string, object>)i.Event.metadata)[MissionReportBuilder.ProductIdField] == "manual-" + sent[0].Event.idempotencyKey.Split(':')[1] + "-p0"));
        }

        [Test]
        public async Task ToggleDayValue_RecordedValue_IsIgnored()
        {
            var inputs = CheckInPlannerTests.Inputs(CheckInPlannerTests.M("M.A6.1", Now.Date.AddDays(-1)));
            inputs.RecordedValues[ClientEventTypes.NutritionRainbowColoursLogged] = new Dictionary<DateTime, HashSet<string>>
            {
                { Now.Date.AddDays(-1), new HashSet<string> { "GREEN" } }
            };
            _checkIn.Setup(c => c.LoadPlanAsync()).ReturnsAsync((CheckInPlanner.Plan(inputs), (ApiErrorResponse)null));
            await _vm.LoadAsync();
            int step = MissionStepIndex();

            Assert.IsTrue(_vm.IsRecordedValue(step, Now.Date.AddDays(-1), 0));
            _vm.ToggleDayValue(step, Now.Date.AddDays(-1), 0); // GREEN already recorded
            _vm.ToggleDayValue(step, Now.Date.AddDays(-1), 1); // RED
            _vm.ToggleDayValue(step, Now.Date.AddDays(-5), 2); // outside the window

            var dayValues = _vm.Answers.MissionSteps[0].DayValues;
            CollectionAssert.AreEquivalent(new[] { Now.Date.AddDays(-1) }, dayValues.Keys.ToArray());
            CollectionAssert.AreEquivalent(new[] { 1 }, dayValues[Now.Date.AddDays(-1)].ToArray());
            Assert.AreEqual(1, _vm.BuildSummary().Single().Sections.Single().Rows.Count, "one day with new colours");
        }

        [Test]
        public async Task ToggleDayValue_Twice_RemovesTheDay()
        {
            await LoadAsync(CheckInPlannerTests.M("M.A6.1", Now.Date));
            int step = MissionStepIndex();

            _vm.ToggleDayValue(step, Now.Date, 0);
            _vm.ToggleDayValue(step, Now.Date, 0);

            Assert.AreEqual(0, _vm.Answers.MissionSteps[0].DayValues.Count);
            Assert.IsFalse(_vm.HasUnsentAnswers);
        }

        [Test]
        public async Task ChecklistMutators_AfterPartialSend_AreIgnored()
        {
            await LoadAsync(CheckInPlannerTests.M("M.A2.1", Now.Date));
            int step = MissionStepIndex();
            _vm.ToggleProductOption(step, 0, 0);
            _vm.ToggleProductOption(step, 0, 1);
            _emitter.Setup(e => e.SendAsync(It.IsAny<IReadOnlyList<PendingReportItem>>()))
                .Callback<IReadOnlyList<PendingReportItem>>(items => items[0].Sent = true)
                .ReturnsAsync(MissionReportSendResult.Fail(new ApiErrorResponse { message = "x" }));
            await CompleteAsync();

            _vm.AddProduct(step);
            _vm.ToggleProductOption(step, 0, 2);
            _vm.RemoveProduct(step, 0);

            Assert.AreEqual(1, _vm.Answers.MissionSteps[0].Products.Count);
            CollectionAssert.AreEquivalent(new[] { 0, 1 }, _vm.Answers.MissionSteps[0].Products[0].ToArray());
        }

        // ── Swaps that end in meat ────────────────────────────

        [Test]
        public async Task ToggleMealEvent_MeatFree_UnchecksSwapsThatEndInMeat()
        {
            await LoadAsync(CheckInPlannerTests.M("M.B1.1", Now.Date), CheckInPlannerTests.M("M.B1.5", Now.Date));
            _vm.ToggleMeal(0, "LUNCH");
            _vm.ToggleMealEvent(0, "LUNCH", ClientEventTypes.SwapBeefToChicken);
            _vm.ToggleMealEvent(0, "LUNCH", ClientEventTypes.SwapBeefToLegumes);

            _vm.ToggleMealEvent(0, "LUNCH", ClientEventTypes.MealMeatFree);

            var meal = _vm.Answers.MealDays[0].Meals["LUNCH"];
            CollectionAssert.DoesNotContain(meal, ClientEventTypes.SwapBeefToChicken);
            CollectionAssert.Contains(meal, ClientEventTypes.SwapBeefToLegumes);
        }

        [Test]
        public async Task ToggleMealEvent_SwapThatEndsInMeat_UnchecksMeatFree_AndChecksMeat()
        {
            await LoadAsync(CheckInPlannerTests.M("M.B1.1", Now.Date), CheckInPlannerTests.M("M.B1.5", Now.Date));
            _vm.ToggleMeal(0, "LUNCH");
            _vm.ToggleMealEvent(0, "LUNCH", ClientEventTypes.MealMeatFree);

            _vm.ToggleMealEvent(0, "LUNCH", ClientEventTypes.SwapBeefToChicken);

            var meal = _vm.Answers.MealDays[0].Meals["LUNCH"];
            CollectionAssert.DoesNotContain(meal, ClientEventTypes.MealMeatFree);
            CollectionAssert.Contains(meal, ClientEventTypes.MealMeatConsumed);
        }

        // ── Day questions (spec 2026-10-27) ───────────────────

        [Test]
        public async Task SetDayAnswer_StoresAndToggles()
        {
            await LoadAsync(CheckInPlannerTests.MP("M.B6.2", 0f));

            _vm.SetDayAnswer(0, "M.B6.2", 0);
            Assert.AreEqual(0, _vm.Answers.MealDays[0].DayAnswers["M.B6.2"]);

            _vm.SetDayAnswer(0, "M.B6.2", 1);
            Assert.AreEqual(1, _vm.Answers.MealDays[0].DayAnswers["M.B6.2"]);

            _vm.SetDayAnswer(0, "M.B6.2", 1);
            Assert.IsFalse(_vm.Answers.MealDays[0].DayAnswers.ContainsKey("M.B6.2"), "same option again unsets it");
        }

        [Test]
        public async Task SetDayAnswer_IgnoresQuestionsNotOnThatDay()
        {
            await LoadAsync(CheckInPlannerTests.MP("M.B6.2", 0f));

            _vm.SetDayAnswer(0, "M.I1.3", 0);
            _vm.SetDayAnswer(0, "M.B6.2", 7);

            Assert.IsEmpty(_vm.Answers.MealDays[0].DayAnswers);
        }

        [Test]
        public async Task SetDayAnswer_ClearsAnswersThatBecameHidden()
        {
            await LoadAsync(CheckInPlannerTests.MP("M.I1.3", 0f));
            _vm.SetDayAnswer(DayStep(2), "M.I1.3", 1);

            _vm.SetDayAnswer(0, "M.I1.3", 1);
            _vm.SetDayAnswer(DayStep(1), "M.I1.3", 1);

            Assert.IsFalse(_vm.Answers.MealDays[2].DayAnswers.ContainsKey("M.I1.3"));
            Assert.IsEmpty(_vm.VisibleDayQuestions(DayStep(2)));
        }

        [Test]
        public async Task ValidateStep_MissingAllMealsAnswer_IsInvalid()
        {
            await LoadAsync(CheckInPlannerTests.MP("M.A6.3", 0f), CheckInPlannerTests.MP("M.B6.2", 0f));
            Assert.IsTrue(_vm.IsStepValid(0));

            _vm.SetDayAnswer(0, "M.B6.2", 0);
            Assert.IsFalse(_vm.IsStepValid(0));
            Assert.AreEqual("M.A6.3", _vm.MissingRequired(0).Single().MissionCode);

            _vm.SetDayAnswer(0, "M.A6.3", 1);
            Assert.IsTrue(_vm.IsStepValid(0));
        }

        [Test]
        public async Task Summary_ShowsTheDayAnswer()
        {
            await LoadAsync(CheckInPlannerTests.MP("M.B6.2", 0f));
            _vm.SetDayAnswer(DayStep(1), "M.B6.2", 0);

            var group = _vm.BuildSummary().Single();

            Assert.AreEqual(Now.Date.AddDays(-1), group.Day);
            Assert.AreEqual("MISSION_REPORT_YES", group.Sections.Single().Rows.Single().ValueKey);
        }

        [Test]
        public async Task MealDayToday_UsesTodayPrompt_OtherDaysTheDayPrompt()
        {
            await LoadAsync(CheckInPlannerTests.PerMeal(Now.Date.AddDays(-1)), CheckInPlannerTests.M("M.B1.1", Now.Date));
            Assert.AreEqual("MISSION_CHECKIN_Q_MEALS_TODAY", _vm.NutriPromptKey);

            await _vm.GoToDayAsync(Now.Date.AddDays(-1));

            Assert.AreEqual("MISSION_CHECKIN_Q_MEALS", _vm.NutriPromptKey);
        }

        [Test]
        public async Task DayWithoutMeals_UsesDayPrompt()
        {
            await LoadAsync(CheckInPlannerTests.MP("M.B6.2", 0f));

            Assert.AreEqual("MISSION_CHECKIN_Q_DAY", _vm.NutriPromptKey);
        }

        [Test]
        public async Task Complete_RemembersAnsweredDayQuestions()
        {
            await LoadAsync(CheckInPlannerTests.MP("M.B6.2", 0f));
            _vm.SetDayAnswer(0, "M.B6.2", 1);
            _vm.SetDayAnswer(DayStep(1), "M.B6.2", 0);
            List<(string, DateTime?, DateTime)> remembered = null;
            _checkIn.Setup(c => c.RememberDayAnswers(It.IsAny<IEnumerable<(string, DateTime?, DateTime)>>()))
                .Callback<IEnumerable<(string, DateTime?, DateTime)>>(a => remembered = a.ToList());

            await CompleteAsync();

            DateTime? start = _vm.Plan.MealDays[0].DayQuestions[0].StartLocal;
            CollectionAssert.AreEquivalent(new[] { ("M.B6.2", start, _vm.Plan.MealDays[0].Day), ("M.B6.2", start, _vm.Plan.MealDays[1].Day) }, remembered);
        }

        [Test]
        public async Task SetDayAnswer_AfterPartialSend_IsIgnored()
        {
            await LoadAsync(CheckInPlannerTests.MP("M.B6.2", 0f));
            _vm.SetDayAnswer(0, "M.B6.2", 0);
            _vm.SetDayAnswer(DayStep(1), "M.B6.2", 0);
            _emitter.Setup(e => e.SendAsync(It.IsAny<IReadOnlyList<PendingReportItem>>()))
                .Callback<IReadOnlyList<PendingReportItem>>(items => items[0].Sent = true)
                .ReturnsAsync(MissionReportSendResult.Fail(new ApiErrorResponse { message = "x" }));
            await CompleteAsync();

            _vm.SetDayAnswer(DayStep(2), "M.B6.2", 0);

            Assert.IsFalse(_vm.Answers.MealDays[2].DayAnswers.ContainsKey("M.B6.2"));
        }

        // ── Day swaps (spec 2026-10-27 swaps) ─────────────────

        [Test]
        public async Task SetDaySwapUnits_SetsAndRemoves_AndClearsNone()
        {
            await LoadAsync(CheckInPlannerTests.MP("M.I1.1", 0f));
            _vm.SetNoSwaps(0);

            _vm.SetDaySwapUnits(0, ClientEventTypes.SwapBeefToLegumes, 2);

            Assert.AreEqual(2, _vm.Answers.MealDays[0].Swaps[ClientEventTypes.SwapBeefToLegumes]);
            Assert.IsFalse(_vm.Answers.MealDays[0].NoSwaps);
            _vm.SetDaySwapUnits(0, ClientEventTypes.SwapBeefToLegumes, 0);
            Assert.IsFalse(_vm.Answers.MealDays[0].Swaps.ContainsKey(ClientEventTypes.SwapBeefToLegumes));
        }

        [Test]
        public async Task SetDaySwapUnits_CanPassTheTarget_UpToTheDayCap()
        {
            await LoadAsync(CheckInPlannerTests.MP("M.B6.5", 0.6f));

            _vm.SetDaySwapUnits(0, ClientEventTypes.SwapSnackToFruitNuts, 4);
            Assert.AreEqual(4, _vm.Answers.MealDays[0].Swaps[ClientEventTypes.SwapSnackToFruitNuts]);

            _vm.SetDaySwapUnits(0, ClientEventTypes.SwapSnackToFruitNuts, 9);
            Assert.AreEqual(6, _vm.Answers.MealDays[0].Swaps[ClientEventTypes.SwapSnackToFruitNuts]);
            Assert.IsEmpty(_vm.VisibleSwapOptions(DayStep(1)), "the 2 still needed are told on day 0");
        }

        [Test]
        public async Task SetNoSwaps_ClearsSwaps()
        {
            await LoadAsync(CheckInPlannerTests.MP("M.B6.5", 0f));
            _vm.SetDaySwapUnits(0, ClientEventTypes.SwapSnackToFruitNuts, 2);

            _vm.SetNoSwaps(0);

            Assert.IsTrue(_vm.Answers.MealDays[0].NoSwaps);
            Assert.IsEmpty(_vm.Answers.MealDays[0].Swaps);
        }

        [Test]
        public async Task SwapQuestion_IsOptional()
        {
            await LoadAsync(CheckInPlannerTests.MP("M.B6.5", 0f));

            Assert.IsTrue(_vm.IsStepValid(0));
        }

        [Test]
        public async Task Send_RemembersSwapDays_ForEveryMissionOfTheQuestion()
        {
            await LoadAsync(CheckInPlannerTests.MP("M.I1.1", 0f), CheckInPlannerTests.MP("M.I1.2", 0f));
            _vm.SetDaySwapUnits(0, ClientEventTypes.SwapBeefToLegumes, 1);
            _vm.SetNoSwaps(DayStep(1));
            List<(string, DateTime?, DateTime)> remembered = null;
            _checkIn.Setup(c => c.RememberDayAnswers(It.IsAny<IEnumerable<(string, DateTime?, DateTime)>>()))
                .Callback<IEnumerable<(string, DateTime?, DateTime)>>(a => remembered = a.ToList());

            await CompleteAsync();

            DateTime? start = _vm.Plan.MealDays[0].SwapQuestion.Missions[0].StartLocal;
            DateTime day0 = _vm.Plan.MealDays[0].Day;
            DateTime day1 = _vm.Plan.MealDays[1].Day;
            CollectionAssert.AreEquivalent(new[]
            {
                ("M.I1.1", start, day0), ("M.I1.2", start, day0), ("M.I1.1", start, day1), ("M.I1.2", start, day1)
            }, remembered);
        }

        [Test]
        public async Task Send_DoesNotRememberUnansweredSwapDays()
        {
            await LoadAsync(CheckInPlannerTests.MP("M.B6.5", 0f));
            _vm.SetDaySwapUnits(0, ClientEventTypes.SwapSnackToFruitNuts, 1);
            List<(string, DateTime?, DateTime)> remembered = null;
            _checkIn.Setup(c => c.RememberDayAnswers(It.IsAny<IEnumerable<(string, DateTime?, DateTime)>>()))
                .Callback<IEnumerable<(string, DateTime?, DateTime)>>(a => remembered = a.ToList());

            await CompleteAsync();

            CollectionAssert.AreEqual(new[] { _vm.Plan.MealDays[0].Day }, remembered.Select(r => r.Item3).ToArray());
        }

        [Test]
        public async Task Send_FetchesProgressPerActiveMission_AndSkipsFailures()
        {
            _missions.Setup(m => m.GetMissionProgressAsync("M.B6.5", null))
                .ReturnsAsync((new MissionProgress { missionCode = "M.B6.5", missionTitle = "Snacks", progress = 40, status = ProgressStatus.InProgress }, (ApiErrorResponse)null));
            _missions.Setup(m => m.GetMissionProgressAsync("M.B6.2", null))
                .ReturnsAsync(((MissionProgress)null, new ApiErrorResponse { message = "x" }));
            await LoadAsync(CheckInPlannerTests.MP("M.B6.5", 0f), CheckInPlannerTests.MP("M.B6.2", 0f));
            _vm.SetDaySwapUnits(0, ClientEventTypes.SwapSnackToFruitNuts, 2);
            CheckInOutcome outcome = null;
            _vm.CheckInCompleted += o => outcome = o;

            await CompleteAsync();

            CollectionAssert.AreEquivalent(new[] { "M.B6.5", "M.B6.2" }, _vm.Plan.ActiveMissions.Select(m => m.Code).ToArray());
            CheckInMissionResult result = outcome.Missions.Single();
            Assert.AreEqual("M.B6.5", result.Progress.missionCode);
            Assert.AreEqual("Snacks", result.Title);
            CollectionAssert.AreEqual(new object[] { 2, 5 }, result.Line.Args);
        }

        [Test]
        public async Task Send_ShowsMissionsWithNothingLeftToAskToo()
        {
            _missions.Setup(m => m.GetMissionProgressAsync(It.IsAny<string>(), null))
                .ReturnsAsync((string code, string _) => (new MissionProgress { missionCode = code, progress = 100, status = ProgressStatus.InProgress }, (ApiErrorResponse)null));
            // M.I1.3 has its days already and only waits for its window to end
            await LoadAsync(CheckInPlannerTests.MP("M.B6.5", 0f), CheckInPlannerTests.MP("M.I1.3", 1f));
            _vm.SetDaySwapUnits(0, ClientEventTypes.SwapSnackToFruitNuts, 2);
            CheckInOutcome outcome = null;
            _vm.CheckInCompleted += o => outcome = o;

            await CompleteAsync();

            CollectionAssert.AreEquivalent(new[] { "M.B6.5", "M.I1.3" }, outcome.Missions.Select(m => m.Progress.missionCode).ToArray());
        }

        [Test]
        public async Task Complete_OnlyNoAnswers_StillRemembersTheDays()
        {
            await LoadAsync(CheckInPlannerTests.MP("M.B6.5", 0f));
            _vm.SetNoSwaps(0);
            _vm.SetNoSwaps(DayStep(1));
            List<(string, DateTime?, DateTime)> remembered = null;
            _checkIn.Setup(c => c.RememberDayAnswers(It.IsAny<IEnumerable<(string, DateTime?, DateTime)>>()))
                .Callback<IEnumerable<(string, DateTime?, DateTime)>>(a => remembered = a.ToList());
            bool dismissed = false;
            _vm.CheckInDismissed += () => dismissed = true;

            await CompleteAsync();

            Assert.IsTrue(dismissed, "nothing to send");
            Assert.IsEmpty(_sent);
            CollectionAssert.AreEquivalent(new[] { _vm.Plan.MealDays[0].Day, _vm.Plan.MealDays[1].Day }, remembered.Select(r => r.Item3).ToArray());
        }

        // ── Order, catch-up and strip (spec 2026-12-10 §5) ────

        private int CatchUpStep() => Enumerable.Range(0, _vm.StepCount).First(i => _vm.KindOf(i) == CheckInStepKind.CatchUp);

        private async Task LoadPlanAsync(CheckInPlan plan)
        {
            _checkIn.Setup(c => c.LoadPlanAsync()).ReturnsAsync((plan, (ApiErrorResponse)null));
            await _vm.LoadAsync();
        }

        [Test]
        public async Task SkipCatchUp_GoesToSummary_AndBackReturnsToCatchUp()
        {
            await LoadAsync(CheckInPlannerTests.MP("M.B6.2", 0f));
            await _vm.GoNextAsync();
            Assert.AreEqual(CatchUpStep(), _vm.CurrentStepIndex);
            Assert.AreEqual("MISSION_CHECKIN_CATCH_UP_Q", _vm.NutriPromptKey);

            await _vm.SkipCatchUpAsync();
            Assert.AreEqual(_vm.SummaryStepIndex, _vm.CurrentStepIndex);

            await _vm.GoPreviousAsync();
            Assert.AreEqual(CatchUpStep(), _vm.CurrentStepIndex);

            await _vm.GoNextAsync();
            Assert.AreEqual(DayStep(1), _vm.CurrentStepIndex, "Next on the catch-up step fills in the gaps");
        }

        [Test]
        public async Task SkipCatchUp_KeepsWeekStepAndPastAnswersAlreadyGiven()
        {
            await LoadAsync(CheckInPlannerTests.MP("M.B6.2", 0f), CheckInPlannerTests.M("M.B2.1"));
            await _vm.GoNextAsync();
            _vm.SetCount(1, 2);
            await _vm.GoToDayAsync(Now.Date.AddDays(-1));
            _vm.SetDayAnswer(_vm.CurrentStepIndex, "M.B6.2", 0);
            await _vm.GoToStepAsync(CatchUpStep());

            await _vm.SkipCatchUpAsync();
            await _vm.GoNextAsync();

            Assert.AreEqual(1, _sent.Single().Count(i => i.MealLog != null));
            Assert.AreEqual(2, _sent.Single().Count(i => i.Event != null));
        }

        [Test]
        public async Task SkipCatchUp_WithAPastDayMissingARequiredAnswer_GoesToThatDay()
        {
            await LoadAsync(CheckInPlannerTests.MP("M.A6.3", 0f), CheckInPlannerTests.MP("M.B6.2", 0f));
            await _vm.GoToDayAsync(Now.Date.AddDays(-1));
            _vm.SetDayAnswer(_vm.CurrentStepIndex, "M.B6.2", 0);
            await _vm.GoPreviousAsync();
            Assert.AreEqual(CatchUpStep(), _vm.CurrentStepIndex);

            await _vm.SkipCatchUpAsync();

            Assert.AreEqual(DayStep(1), _vm.CurrentStepIndex);
        }

        [Test]
        public async Task GoToDay_WithoutPage_DoesNothing()
        {
            await LoadAsync(CheckInPlannerTests.M("M.B6.2", Now.Date));

            await _vm.GoToDayAsync(Now.Date.AddDays(-1));

            Assert.AreEqual(0, _vm.CurrentStepIndex);
        }

        [Test]
        public async Task Today_IsThePlansDay_AfterMidnight()
        {
            await LoadAsync(CheckInPlannerTests.M("M.B1.1", Now.Date));
            _vm.ToggleMeal(0, "LUNCH");
            _vm.ToggleMealEvent(0, "LUNCH", ClientEventTypes.MealMeatFree);

            _vm.Clock = () => Now.AddHours(8);
            await _vm.GoNextAsync();
            await _vm.GoPreviousAsync();
            Assert.AreEqual("MISSION_CHECKIN_Q_MEALS_TODAY", _vm.NutriPromptKey);

            await CompleteAsync();
            Assert.AreEqual(Now.Date.AddHours(13).ToUniversalTime().ToString("o"), _sent.Single().Single().MealLog.timestamp);
        }

        [Test]
        public async Task CatchUpStep_IsAlwaysValid_AndAddsNoSummaryLine()
        {
            await LoadAsync(CheckInPlannerTests.MP("M.B6.2", 0f));

            Assert.IsTrue(_vm.IsStepValid(CatchUpStep()));
            Assert.IsEmpty(_vm.BuildSummary());
        }

        [Test]
        public async Task DecidedPastPage_IsSkippedByNextAndBack_AndNotCountedInProgress_ButGoToDayOpensIt()
        {
            CheckInPlan source = CheckInPlanner.Plan(CheckInPlannerTests.Inputs(CheckInPlannerTests.MP("M.B6.2", 0f)));
            List<CheckInMealDay> days = source.MealDays
                .Select((d, i) => new CheckInMealDay(d.Day, d.HasAnyLog, d.OpenMealTypes, d.Questions, dayQuestions: d.DayQuestions, pending: i == 2 ? CheckInPending.None : CheckInPending.Questions)).ToList();
            await LoadPlanAsync(new CheckInPlan(days, new List<CheckInDayEvent>(), new List<CheckInMissionStep>(), today: source.Today, firstDay: source.FirstDay));
            Assert.AreEqual(2, _vm.Plan.PastDayCount);
            // today, catch-up, 2 open past days, summary
            Assert.AreEqual(5, _vm.ProgressCount);

            await _vm.GoToDayAsync(days[1].Day);
            Assert.AreEqual(2, _vm.ProgressIndexOf(_vm.CurrentStepIndex));
            await _vm.GoNextAsync();
            Assert.AreEqual(DayStep(3), _vm.CurrentStepIndex, "the decided day is skipped");
            Assert.AreEqual(3, _vm.ProgressIndexOf(_vm.CurrentStepIndex));
            await _vm.GoPreviousAsync();
            Assert.AreEqual(DayStep(1), _vm.CurrentStepIndex);

            await _vm.GoToDayAsync(days[2].Day);
            Assert.AreEqual(DayStep(2), _vm.CurrentStepIndex);
        }

        // ── Counters (spec 2026-12-10 §4.1) ───────────────────

        [Test]
        public async Task SetCounterUnits_ClampsToTheRoomLeft_AndZeroRemovesIt()
        {
            await LoadAsync(CheckInPlannerTests.M("M.A5.1", Now.Date));

            _vm.SetCounterUnits(0, ClientEventTypes.FoodWasteHalfPlateSaved, 9);
            Assert.AreEqual(6, _vm.Answers.MealDays[0].Counters[ClientEventTypes.FoodWasteHalfPlateSaved]);

            _vm.SetCounterUnits(0, ClientEventTypes.FoodWasteHalfPlateSaved, 0);
            Assert.IsEmpty(_vm.Answers.MealDays[0].Counters);

            _vm.SetCounterUnits(0, ClientEventTypes.FoodWasteFullPlateSaved, 1);
            Assert.IsEmpty(_vm.Answers.MealDays[0].Counters, "not asked that day");
        }

        [Test]
        public async Task NothingToAdd_AndMovedCounters_ExcludeEachOther()
        {
            await LoadAsync(CheckInPlannerTests.M("M.A5.1", Now.Date));
            _vm.SetCounterUnits(0, ClientEventTypes.FoodWasteHalfPlateSaved, 2);

            _vm.ToggleNothingToAdd(0);
            Assert.IsTrue(_vm.Answers.MealDays[0].NothingToAdd);
            Assert.IsEmpty(_vm.Answers.MealDays[0].Counters);

            _vm.SetCounterUnits(0, ClientEventTypes.FoodWasteHalfPlateSaved, 1);
            Assert.IsFalse(_vm.Answers.MealDays[0].NothingToAdd);
        }

        [Test]
        public async Task CounterPage_UsesTheDayPrompt_AndItsSummaryCountsTheLogs()
        {
            await LoadAsync(CheckInPlannerTests.M("M.A5.1", Now.Date));
            Assert.AreEqual("MISSION_CHECKIN_Q_DAY", _vm.NutriPromptKey);

            _vm.SetCounterUnits(0, ClientEventTypes.FoodWasteHalfPlateSaved, 2);

            Assert.AreEqual(2, _vm.BuildSummary().Single().Sections.Single().Rows.Single().Count);
        }

        // ── One answer closes the day (spec 2026-12-10 §5.3) ──

        private List<(string Code, DateTime? Start, DateTime Day)> CaptureRemembered()
        {
            var remembered = new List<(string, DateTime?, DateTime)>();
            _checkIn.Setup(c => c.RememberDayAnswers(It.IsAny<IEnumerable<(string, DateTime?, DateTime)>>()))
                .Callback<IEnumerable<(string, DateTime?, DateTime)>>(a => remembered.AddRange(a));
            return remembered;
        }

        private async Task LoadDecidedAsync(int[] decidedOffsets, params CheckInMission[] missions)
        {
            CheckInInputs inputs = CheckInPlannerTests.Inputs(missions);
            foreach (CheckInMission mission in missions)
            {
                inputs.DecidedDays[mission.Code] = new HashSet<DateTime>(decidedOffsets.Select(o => Now.Date.AddDays(o)));
            }
            await LoadPlanAsync(CheckInPlanner.Plan(inputs));
        }

        [Test]
        public async Task NothingToAdd_OnlyRemembersTheDay()
        {
            await LoadAsync(CheckInPlannerTests.M("M.A5.1", Now.Date), CheckInPlannerTests.M("M.A5.2", Now.Date));
            var remembered = CaptureRemembered();
            bool dismissed = false;
            _vm.CheckInDismissed += () => dismissed = true;

            Assert.IsFalse(_vm.IsDayAnswered(Now.Date));
            _vm.ToggleNothingToAdd(0);
            Assert.IsTrue(_vm.IsDayAnswered(Now.Date));
            await _vm.GoToStepAsync(_vm.SummaryStepIndex);
            Assert.AreEqual("MISSION_CHECKIN_RESULT", _vm.NutriPromptKey, "something was told, even if it sends nothing");
            await _vm.GoNextAsync();

            Assert.IsEmpty(_sent);
            CollectionAssert.AreEquivalent(new[] { "M.A5.1", "M.A5.2" }, remembered.Select(r => r.Code));
            Assert.IsTrue(remembered.All(r => r.Day == Now.Date));
            Assert.IsTrue(dismissed);
        }

        [Test]
        public async Task MovingOneCounter_DecidesAllCountersOfThePage()
        {
            await LoadAsync(CheckInPlannerTests.M("M.A5.1", Now.Date), CheckInPlannerTests.M("M.A5.2", Now.Date));
            var remembered = CaptureRemembered();

            _vm.SetCounterUnits(0, ClientEventTypes.FoodWasteHalfPlateSaved, 1);
            await CompleteAsync();

            CollectionAssert.AreEquivalent(new[] { "M.A5.1", "M.A5.2" }, remembered.Select(r => r.Code));
        }

        [Test]
        public async Task UntouchedPage_IsNotRemembered()
        {
            await LoadAsync(CheckInPlannerTests.M("M.A5.1", Now.Date), CheckInPlannerTests.M("M.B2.1"));
            var remembered = CaptureRemembered();

            _vm.SetCount(1, 1);
            await CompleteAsync();

            Assert.IsEmpty(remembered);
        }

        [Test]
        public async Task TellingOneMeal_DecidesThePerMealMissions()
        {
            await LoadAsync(CheckInPlannerTests.M("M.B1.1", Now.Date), CheckInPlannerTests.M("M.B1.5", Now.Date));
            var remembered = CaptureRemembered();

            Assert.IsFalse(_vm.IsDayAnswered(Now.Date));
            _vm.ToggleMeal(0, "LUNCH");
            Assert.IsFalse(_vm.IsDayAnswered(Now.Date), "with or without meat is still open");
            _vm.ToggleMealEvent(0, "LUNCH", ClientEventTypes.MealMeatFree);
            Assert.IsTrue(_vm.IsDayAnswered(Now.Date));
            await CompleteAsync();

            CollectionAssert.AreEquivalent(new[] { "M.B1.1", "M.B1.5" }, remembered.Select(r => r.Code));
        }

        [Test]
        public async Task TodayDecided_StartsAtTheFirstThingLeft()
        {
            await LoadDecidedAsync(new[] { 0 }, CheckInPlannerTests.M("M.A5.1", Now.Date.AddDays(-1)), CheckInPlannerTests.M("M.B2.1"));
            Assert.AreEqual(CheckInStepKind.MissionStep, _vm.KindOf(_vm.CurrentStepIndex));
            Assert.AreEqual(_vm.Plan.MissionSteps[0].Step.PromptKey, _vm.NutriPromptKey);

            await LoadDecidedAsync(new[] { 0 }, CheckInPlannerTests.M("M.A5.1", Now.Date.AddDays(-1)));
            Assert.AreEqual(CatchUpStep(), _vm.CurrentStepIndex);
            Assert.IsFalse(_vm.IsUpToDate);
        }

        [Test]
        public async Task AllDaysDecided_IsUpToDate_AndOpenAnswersShowsToday()
        {
            await LoadDecidedAsync(new[] { 0, -1 }, CheckInPlannerTests.M("M.A5.1", Now.Date.AddDays(-1)));
            Assert.IsTrue(_vm.IsUpToDate);
            Assert.IsTrue(_vm.CanChangeAnswers);

            _vm.OpenAnswers();

            Assert.IsFalse(_vm.IsUpToDate);
            Assert.IsFalse(_vm.CanChangeAnswers);
            Assert.AreEqual(DayStep(0), _vm.CurrentStepIndex);
            Assert.AreEqual("MISSION_CHECKIN_Q_DAY", _vm.NutriPromptKey);
        }

        [Test]
        public async Task NothingAsked_IsUpToDate_WithoutAnswersToChange()
        {
            await LoadAsync();

            Assert.IsTrue(_vm.IsUpToDate);
            Assert.IsFalse(_vm.CanChangeAnswers);
        }

        [Test]
        public async Task DecidedPastDay_RaisedFromTheStrip_SendsOnlyTheDifference()
        {
            DateTime yesterday = Now.Date.AddDays(-1);
            CheckInInputs inputs = CheckInPlannerTests.Inputs(CheckInPlannerTests.M("M.A5.1", yesterday));
            inputs.DecidedDays["M.A5.1"] = new HashSet<DateTime> { yesterday };
            inputs.LoggedMealTypes[yesterday] = new HashSet<string> { "OTHER" };
            inputs.LoggedMeals.Add(new CheckInLoggedMeal(yesterday.AddHours(12), "OTHER", new[] { ClientEventTypes.FoodWasteHalfPlateSaved }));
            await LoadPlanAsync(CheckInPlanner.Plan(inputs));

            await _vm.GoToDayAsync(yesterday);
            _vm.SetCounterUnits(_vm.CurrentStepIndex, ClientEventTypes.FoodWasteHalfPlateSaved, 1);
            await CompleteAsync();

            CreateMealLogRequest log = _sent.Single().Single().MealLog;
            CollectionAssert.AreEqual(new[] { ClientEventTypes.FoodWasteHalfPlateSaved }, log.flags);
            Assert.AreEqual(yesterday.AddHours(12).ToUniversalTime().ToString("o"), log.timestamp);
        }

        [Test]
        public async Task Close_WithOnlyNoAnswers_AsksForConfirmation()
        {
            await LoadAsync(CheckInPlannerTests.M("M.B6.1", Now.Date));
            Assert.IsFalse(_vm.HasUnsentAnswers);

            _vm.SetDayAnswer(0, "M.B6.1", 1);

            Assert.IsTrue(_vm.HasUnsentAnswers);
        }

        // ── Final review, 2026-12-15 ──────────────────────────

        [Test]
        public async Task Send_UsesThePlansMoment_WhenMidnightPassesWhileLoading()
        {
            CheckInInputs inputs = CheckInPlannerTests.Inputs(CheckInPlannerTests.M("M.B6.2", Now.Date));
            inputs.NowLocal = Now.Date.AddDays(1).AddMinutes(1);
            _vm.Clock = () => Now.Date.AddDays(1).AddMinutes(-1);
            await LoadPlanAsync(CheckInPlanner.Plan(inputs));

            _vm.SetDayAnswer(0, "M.B6.2", 0);
            await CompleteAsync();

            Assert.AreEqual(inputs.NowLocal.ToUniversalTime().ToString("o"), _sent.Single().Single().MealLog.timestamp);
        }

        [Test]
        public async Task JumpingToAPastDay_StillAsksTheWeekStepsBeforeTheSummary()
        {
            await LoadAsync(CheckInPlannerTests.M("M.B6.2", Now.Date.AddDays(-1)), CheckInPlannerTests.M("M.B2.1", Now.Date.AddDays(-1)));
            _vm.SetDayAnswer(0, "M.B6.2", 1);
            await _vm.GoToDayAsync(Now.Date.AddDays(-1));
            _vm.SetDayAnswer(DayStep(1), "M.B6.2", 1);

            await _vm.GoNextAsync();
            Assert.AreEqual(CheckInStepKind.MissionStep, _vm.KindOf(_vm.CurrentStepIndex));

            await _vm.GoNextAsync();
            Assert.AreEqual(CheckInStepKind.Summary, _vm.KindOf(_vm.CurrentStepIndex), "no past day is left: no catch-up step");
        }

        // The screen renders Nutri's text as soon as the step changes: the previous step's text has other placeholders
        [Test]
        public async Task NutriPrompt_BelongsToTheNewStep_WhenTheStepChangeIsNotified()
        {
            await LoadAsync(CheckInPlannerTests.MP("M.B6.2", 0f));
            var prompts = new List<string>();
            // The base class raises the step changes through its own event
            ((StepFlowViewModelBase)_vm).PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(MissionCheckInViewModel.CurrentStepIndex))
                {
                    prompts.Add(_vm.NutriPromptKey);
                }
            };

            await _vm.GoNextAsync();
            await _vm.GoPreviousAsync();
            await _vm.GoNextAsync();
            await _vm.GoNextAsync();

            Assert.AreEqual(4, prompts.Count);
            Assert.AreEqual("MISSION_CHECKIN_CATCH_UP_Q", prompts[0], "to the catch-up step");
            Assert.AreEqual("MISSION_CHECKIN_Q_DAY", prompts[1], "back to today");
            Assert.AreEqual("MISSION_CHECKIN_CATCH_UP_Q", prompts[2], "to the catch-up step again");
            Assert.AreEqual("MISSION_CHECKIN_Q_DAY", prompts[3], "on to the first missing day");
        }

        [Test]
        public async Task PastDaysLeft_DropsAsDaysAreAnswered()
        {
            await LoadAsync(CheckInPlannerTests.M("M.B6.2", Now.Date.AddDays(-2)));
            Assert.AreEqual(2, _vm.PastDaysLeft);

            _vm.SetDayAnswer(DayStep(1), "M.B6.2", 1);

            Assert.AreEqual(1, _vm.PastDaysLeft);
        }

        [Test]
        public async Task NoMeat_AndASwapThatEndsInMeat_ExcludeEachOther()
        {
            await LoadAsync(CheckInPlannerTests.M("M.B1.2", Now.Date), CheckInPlannerTests.M("M.B1.5", Now.Date));
            CheckInMealDayAnswer answer = _vm.Answers.MealDays[0];

            _vm.SetDayAnswer(0, "M.B1.2", 1);
            _vm.SetDaySwapUnits(0, ClientEventTypes.SwapBeefToChicken, 1);
            Assert.AreEqual(0, answer.DayAnswers["M.B1.2"], "chicken is meat");
            Assert.AreEqual(1, answer.Counters[ClientEventTypes.MealMeatConsumed]);

            _vm.SetDayAnswer(0, "M.B1.2", 1);
            Assert.IsFalse(answer.Swaps.ContainsKey(ClientEventTypes.SwapBeefToChicken));

            _vm.SetDaySwapUnits(0, ClientEventTypes.SwapBeefToLegumes, 1);
            Assert.AreEqual(1, answer.DayAnswers["M.B1.2"], "legumes go with No");
        }

        [Test]
        public async Task SwapThatEndsInMeat_ToldTwice_IsAtLeastTwoMealsWithMeat()
        {
            await LoadAsync(CheckInPlannerTests.M("M.B1.2", Now.Date), CheckInPlannerTests.M("M.B1.5", Now.Date));
            CheckInMealDayAnswer answer = _vm.Answers.MealDays[0];

            _vm.SetDaySwapUnits(0, ClientEventTypes.SwapBeefToChicken, 1);
            _vm.SetDaySwapUnits(0, ClientEventTypes.SwapBeefToChicken, 2);
            Assert.AreEqual(2, answer.Counters[ClientEventTypes.MealMeatConsumed]);

            _vm.SetCounterUnits(0, ClientEventTypes.MealMeatConsumed, 3);
            _vm.SetDaySwapUnits(0, ClientEventTypes.SwapBeefToChicken, 1);
            Assert.AreEqual(3, answer.Counters[ClientEventTypes.MealMeatConsumed], "fewer swaps don't take meals away");
        }

        [Test]
        public async Task LostDay_CannotBeAnswered_AndIsNothingToChange()
        {
            CheckInInputs inputs = CheckInPlannerTests.Inputs(CheckInPlannerTests.M("M.I6.2", Now.Date));
            inputs.LoggedMealTypes[Now.Date] = new HashSet<string> { "LUNCH" };
            inputs.LoggedMeals.Add(new CheckInLoggedMeal(Now.Date.AddHours(13), "LUNCH"));
            await LoadPlanAsync(CheckInPlanner.Plan(inputs));

            Assert.IsTrue(_vm.IsUpToDate);
            Assert.IsFalse(_vm.CanChangeAnswers);
            _vm.SetDayAnswer(0, "M.I6.2", 0);
            Assert.IsEmpty(_vm.Answers.MealDays[0].DayAnswers);
        }
    }
}
