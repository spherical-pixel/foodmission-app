using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

using Moq;

using NUnit.Framework;

using Unity.AppUI.Navigation.Generated;

namespace eu.foodmission.platform.Tests
{
    [TestFixture]
    public class HomeQuestAgendaTests
    {
        private static readonly DateTime Now = new DateTime(2026, 12, 21, 12, 0, 0, DateTimeKind.Local);

        private static CurrentQuestItem Item(string type, string code, string status, int order, float progress = 0f) =>
            new CurrentQuestItem { contentType = type, contentCode = code, status = status, sortOrder = order, progress = progress, title = "Title " + code };

        private static CurrentQuestItem Mission(string code, string status, int order, DateTime? startedAt, float progress = 0f)
        {
            CurrentQuestItem item = Item(QuestContentType.Mission, code, status, order, progress);
            item.startedAt = startedAt;
            return item;
        }

        private static CurrentQuest Quest(params CurrentQuestItem[] items) => new CurrentQuest { questId = "quest-1", name = "Q", items = items };

        [Test]
        public void Missions_AreSplitIntoRunningAndToStart()
        {
            HomeQuestAgenda agenda = HomeQuestAgenda.For(Quest(
                Mission("M.A1.3", CurrentQuestItemStatus.InProgress, 1, Now.AddDays(-2).ToUniversalTime(), 40f),
                Mission("M.A1.4", CurrentQuestItemStatus.NotStarted, 2, null),
                Mission("M.A1.5", CurrentQuestItemStatus.Failed, 3, Now.AddDays(-9).ToUniversalTime()),
                Mission("M.A5.5", CurrentQuestItemStatus.Completed, 4, Now.AddDays(-3).ToUniversalTime(), 100f)), Now);

            Assert.AreEqual("M.A1.3", agenda.Running.Single().Code);
            Assert.AreEqual(3, agenda.Running[0].ScheduleDay);
            Assert.AreEqual(0.4f, agenda.Running[0].Fraction.Value, 0.001f);
            CollectionAssert.AreEqual(new[] { "M.A1.4", "M.A1.5" }, agenda.ToStart.Select(m => m.Code));
            CollectionAssert.AreEqual(new[] { false, true }, agenda.ToStart.Select(m => m.Failed));
        }

        [Test]
        public void AnyEndsToday_LooksAtTheDeadlineDate_OfRunningMissions()
        {
            bool EndsToday(params CurrentQuestItem[] items) => HomeQuestAgenda.For(Quest(items), Now).AnyEndsToday;
            CurrentQuestItem fresh = Mission("M.A1.3", CurrentQuestItemStatus.InProgress, 1, Now.AddDays(-2).ToUniversalTime());
            DateTime closesTonight = Now.Date.AddDays(-7).AddHours(23.9);
            DateTime closesTomorrow = Now.Date.AddDays(-6).AddMinutes(5);

            Assert.IsFalse(EndsToday(fresh));
            Assert.IsTrue(EndsToday(fresh, Mission("M.A1.4", CurrentQuestItemStatus.InProgress, 2, closesTonight.ToUniversalTime())), "one is enough");
            Assert.IsFalse(EndsToday(Mission("M.A1.4", CurrentQuestItemStatus.InProgress, 1, closesTomorrow.ToUniversalTime())));
            Assert.IsFalse(EndsToday(fresh, Mission("M.A1.4", CurrentQuestItemStatus.Failed, 2, closesTonight.ToUniversalTime())));
        }

        [Test]
        public void MissionWithALimit_ShowsNoPercentage()
        {
            HomeQuestAgenda agenda = HomeQuestAgenda.For(Quest(Mission("M.A6.3", CurrentQuestItemStatus.InProgress, 1, Now.ToUniversalTime(), 50f)), Now);

            Assert.IsNull(agenda.Running.Single().Fraction);
            Assert.AreEqual(1, agenda.Running[0].ScheduleDay);
        }

        private static string[] NextCodes(params CurrentQuestItem[] items) => HomeQuestAgenda.For(Quest(items), Now).Next.Select(it => it.contentCode).ToArray();

        [Test]
        public void Next_IsTheFirstPendingOfEachType_InAFixedOrder()
        {
            CollectionAssert.AreEqual(new[] { "Q2", "F1", "C1", "M.A1.4" }, NextCodes(
                Item(QuestContentType.Quiz, "Q1", CurrentQuestItemStatus.Completed, 1),
                Mission("M.A1.3", CurrentQuestItemStatus.InProgress, 2, Now.ToUniversalTime()),
                Item(QuestContentType.MicroLearning, "ML1", CurrentQuestItemStatus.NotStarted, 3),
                Item(QuestContentType.FoodFact, "F1", CurrentQuestItemStatus.NotStarted, 4),
                Item(QuestContentType.FoodFact, "F2", CurrentQuestItemStatus.NotStarted, 5),
                Item(QuestContentType.Challenge, "C1", CurrentQuestItemStatus.NotStarted, 6),
                Item(QuestContentType.Quiz, "Q2", CurrentQuestItemStatus.NotStarted, 7),
                Item(QuestContentType.Quiz, "Q3", CurrentQuestItemStatus.NotStarted, 8),
                Mission("M.A1.4", CurrentQuestItemStatus.NotStarted, 9, null),
                Mission("M.A1.5", CurrentQuestItemStatus.NotStarted, 10, null)));
        }

        [Test]
        public void Next_OffersAMissionToStart_OnlyWhileAnotherRuns()
        {
            CurrentQuestItem running = Mission("M.A1.3", CurrentQuestItemStatus.InProgress, 1, Now.ToUniversalTime());
            CurrentQuestItem idle = Mission("M.A1.4", CurrentQuestItemStatus.NotStarted, 2, null);
            CurrentQuestItem fact = Item(QuestContentType.FoodFact, "F1", CurrentQuestItemStatus.NotStarted, 3);

            CollectionAssert.AreEqual(new[] { "F1", "M.A1.4" }, NextCodes(running, idle, fact));
            CollectionAssert.AreEqual(new[] { "F1" }, NextCodes(idle, fact), "the card lists them to choose from");
            CollectionAssert.IsEmpty(NextCodes(running));
            CollectionAssert.IsEmpty(NextCodes(idle));
        }

        [Test]
        public void Next_FailedItemIsOfferedOnlyWithoutAnotherOfItsType()
        {
            CurrentQuestItem failed = Item(QuestContentType.Quiz, "Q1", CurrentQuestItemStatus.Failed, 1);
            CurrentQuestItem fact = Item(QuestContentType.FoodFact, "F1", CurrentQuestItemStatus.NotStarted, 2);
            CurrentQuestItem quiz = Item(QuestContentType.Quiz, "Q2", CurrentQuestItemStatus.NotStarted, 3);

            CollectionAssert.AreEqual(new[] { "Q1", "F1" }, NextCodes(failed, fact));
            CollectionAssert.AreEqual(new[] { "Q2", "F1" }, NextCodes(failed, fact, quiz), "another quiz goes before the failed one");
        }

        [Test]
        public void Card_ShowsTheNextItems_InAQuestWithoutMissions()
        {
            var view = new eu.foodmission.platform.Components.FMQuestAgenda();
            string opened = null;
            view.ItemClicked += (type, code) => opened = type + " " + code;

            view.Setup(HomeQuestAgenda.For(Quest(
                Item(QuestContentType.Quiz, "Q1", CurrentQuestItemStatus.NotStarted, 1),
                Item(QuestContentType.FoodFact, "F1", CurrentQuestItemStatus.NotStarted, 2)), Now), HomeCheckInState.Unknown);

            Assert.AreEqual(2, view.Rows.Count);
            view.Rows[1].Press();
            Assert.AreEqual("FOOD_FACT F1", opened);
        }

        [Test]
        public void NothingLeft_HasNoRows()
        {
            CurrentQuest completed = Quest(Mission("M.A1.3", CurrentQuestItemStatus.InProgress, 1, Now), Item(QuestContentType.Quiz, "Q1", CurrentQuestItemStatus.Failed, 2));
            completed.completed = true;
            HomeQuestAgenda agenda = HomeQuestAgenda.For(completed, Now);

            Assert.IsEmpty(agenda.Running);
            Assert.IsEmpty(agenda.ToStart);
            Assert.IsEmpty(agenda.Next);
            Assert.AreSame(HomeQuestAgenda.Empty, HomeQuestAgenda.For(null, Now));
        }

        private static CheckInPlan Plan(params CheckInMealDay[] days) =>
            new CheckInPlan(days.ToList(), new List<CheckInMissionStep>(), activeMissions: new[] { new CheckInMissionRef("M.A1.3", "Legumes", null) }, today: Now.Date);

        private static CheckInMealDay Day(DateTime day, CheckInPending pending) =>
            new CheckInMealDay(day.Date, false, Array.Empty<string>(), Array.Empty<CheckInMealQuestion>(), pending: pending);

        [Test]
        public void CheckInState_FollowsTodaysPage()
        {
            Assert.AreEqual(HomeCheckInState.Pending, HomeQuestAgenda.CheckInState(Plan(Day(Now, CheckInPending.Counters))));
            Assert.AreEqual(HomeCheckInState.Done, HomeQuestAgenda.CheckInState(Plan(Day(Now, CheckInPending.None), Day(Now.AddDays(-1), CheckInPending.Counters))),
                "past days don't make today pending");
            Assert.AreEqual(HomeCheckInState.Done, HomeQuestAgenda.CheckInState(Plan()), "nothing left to ask");
            Assert.AreEqual(HomeCheckInState.Unknown, HomeQuestAgenda.CheckInState(CheckInPlan.Empty));
            Assert.AreEqual(HomeCheckInState.Unknown, HomeQuestAgenda.CheckInState(null));
        }

        private static HomeScreenViewModel ViewModel(CurrentQuest quest, Mock<ICheckInService> checkIn)
        {
            var store = new TestStoreService();
            store.SetAppState(new AppState { userCurrentQuestId = "quest-1" });
            var gamification = new Mock<IGamificationService>();
            gamification.Setup(g => g.GetCurrentQuestAsync()).ReturnsAsync((quest, (ApiErrorResponse)null));
            return new HomeScreenViewModel(store, new Mock<IAudioService>().Object, new Mock<INotificationService>().Object, new Mock<ILegalService>().Object,
                gamificationService: gamification.Object, checkInService: checkIn.Object);
        }

        [Test]
        public async Task ViewModel_LoadsTheCheckInOnlyWithARunningMission()
        {
            var checkIn = new Mock<ICheckInService>();
            checkIn.Setup(c => c.LoadPlanAsync()).ReturnsAsync((Plan(Day(Now, CheckInPending.Counters)), (ApiErrorResponse)null));

            HomeScreenViewModel idle = ViewModel(Quest(Mission("M.A1.3", CurrentQuestItemStatus.NotStarted, 1, null)), checkIn);
            await idle.LoadActiveQuestAsync();
            Assert.AreEqual(HomeCheckInState.Unknown, idle.CheckInState);
            Assert.AreEqual(1, idle.QuestAgenda.ToStart.Count);
            checkIn.Verify(c => c.LoadPlanAsync(), Times.Never);
            idle.Dispose();

            HomeScreenViewModel running = ViewModel(Quest(Mission("M.A1.3", CurrentQuestItemStatus.InProgress, 1, DateTime.UtcNow)), checkIn);
            await running.LoadActiveQuestAsync();
            Assert.AreEqual(HomeCheckInState.Pending, running.CheckInState);
            running.Dispose();
        }

        [Test]
        public async Task ViewModel_CheckInError_KeepsTheCheckInReachable()
        {
            var checkIn = new Mock<ICheckInService>();
            checkIn.Setup(c => c.LoadPlanAsync()).ReturnsAsync(((CheckInPlan)null, new ApiErrorResponse { statusCode = 500 }));

            HomeScreenViewModel vm = ViewModel(Quest(Mission("M.A1.3", CurrentQuestItemStatus.InProgress, 1, DateTime.UtcNow)), checkIn);
            await vm.LoadActiveQuestAsync();

            Assert.AreEqual(HomeCheckInState.Pending, vm.CheckInState);
            vm.Dispose();
        }

        [TestCase(QuestContentType.Mission, Actions.open_mission)]
        [TestCase(QuestContentType.Quiz, Actions.open_quiz)]
        [TestCase(QuestContentType.FoodFact, Actions.open_food_fact)]
        [TestCase(QuestContentType.Challenge, Actions.open_challenge)]
        [TestCase(QuestContentType.MicroLearning, null)]
        public void ViewModel_OpensEachItemWithItsCode(string type, string expected)
        {
            HomeScreenViewModel vm = ViewModel(Quest(), new Mock<ICheckInService>());
            string action = null;
            string code = null;
            vm.NavigationRequested += (a, args) => { action = a; code = args[0].value; };

            vm.OpenQuestItem(type, "X1");

            Assert.AreEqual(expected, action);
            Assert.AreEqual(expected == null ? null : "X1", code);
            vm.Dispose();
        }
    }
}
