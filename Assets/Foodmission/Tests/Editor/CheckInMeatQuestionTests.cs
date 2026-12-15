using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

using Moq;
using NUnit.Framework;

namespace eu.foodmission.platform.Tests
{
    /// <summary>"Did you eat any meat or fish?" with a count (spec 2026-12-10 §4.2).</summary>
    [TestFixture]
    public class CheckInMeatQuestionTests
    {
        private const string Meat = ClientEventTypes.MealMeatConsumed;
        private const int Yes = 0;
        private const int No = 1;

        private static readonly DateTime Now = CheckInPlannerTests.Now;

        private TestStoreService _store;
        private Mock<ICheckInService> _checkIn;
        private MissionCheckInViewModel _vm;

        [SetUp]
        public void SetUp()
        {
            _store = new TestStoreService();
            _checkIn = new Mock<ICheckInService>();
            _vm = new MissionCheckInViewModel(_store, _checkIn.Object, new Mock<IMissionEventEmitter>().Object, new Mock<IMissionService>().Object) { Clock = () => Now };
        }

        [TearDown]
        public void TearDown()
        {
            _vm.Dispose();
        }

        private static CheckInInputs Inputs(params CheckInMission[] missions) => CheckInPlannerTests.Inputs(missions);

        private static CheckInMission M(string code, DateTime? start = null) => CheckInPlannerTests.M(code, start ?? Now.Date);

        private static void LogMeat(CheckInInputs inputs, DateTime day, int times, string mealType = "LUNCH")
        {
            inputs.LoggedMealTypes[day] = new HashSet<string> { mealType };
            for (int i = 0; i < times; i++)
            {
                inputs.LoggedMeals.Add(new CheckInLoggedMeal(day.AddHours(12), mealType, new[] { Meat }));
            }
        }

        private async Task LoadAsync(CheckInInputs inputs)
        {
            _checkIn.Setup(c => c.LoadPlanAsync(null)).ReturnsAsync((CheckInPlanner.Plan(inputs), (ApiErrorResponse)null));
            await _vm.LoadAsync(null);
        }

        private List<CreateMealLogRequest> Logs() => CheckInBuilder.Build(_vm.Plan, _vm.Answers, "r1", Now).Select(i => i.MealLog).ToList();

        [Test]
        public async Task A11_YesWithTwoMeals_SendsTwoMeatLogs()
        {
            await LoadAsync(Inputs(M("M.A1.1")));

            _vm.SetDayAnswer(0, "M.A1.1", Yes);
            Assert.AreEqual(1, _vm.Answers.MealDays[0].Counters[Meat], "Yes is at least one meal");
            _vm.SetCounterUnits(0, Meat, 2);

            List<CreateMealLogRequest> logs = Logs();
            Assert.AreEqual(2, logs.Count);
            Assert.IsTrue(logs.All(l => l.typeOfMeal == "OTHER" && l.flags.SequenceEqual(new[] { Meat })));
        }

        [Test]
        public async Task MeatUnits_StayBetweenOneAndSix_AndNeedAYes()
        {
            await LoadAsync(Inputs(M("M.A1.1")));

            _vm.SetCounterUnits(0, Meat, 2);
            Assert.IsEmpty(_vm.Answers.MealDays[0].Counters);

            _vm.SetDayAnswer(0, "M.A1.1", Yes);
            _vm.SetCounterUnits(0, Meat, 0);
            Assert.AreEqual(1, _vm.Answers.MealDays[0].Counters[Meat]);
            _vm.SetCounterUnits(0, Meat, 9);
            Assert.AreEqual(6, _vm.Answers.MealDays[0].Counters[Meat]);

            _vm.SetDayAnswer(0, "M.A1.1", No);
            Assert.IsEmpty(_vm.Answers.MealDays[0].Counters);
        }

        [Test]
        public async Task No_OnAnEmptyDay_SendsOneMeatFreeLog()
        {
            await LoadAsync(Inputs(M("M.A1.1")));

            _vm.SetDayAnswer(0, "M.A1.1", No);

            CollectionAssert.AreEqual(new[] { ClientEventTypes.MealMeatFree }, Logs().Single().flags);
        }

        [Test]
        public async Task No_OnALoggedDay_SendsNothing_ButDecidesTheDay()
        {
            CheckInInputs inputs = Inputs(M("M.A1.1"));
            LogMeat(inputs, Now.Date, 0);
            await LoadAsync(inputs);
            List<(string MissionCode, DateTime? StartLocal, DateTime Day)> remembered = null;
            _checkIn.Setup(c => c.RememberDayAnswers(It.IsAny<IEnumerable<(string, DateTime?, DateTime)>>()))
                .Callback<IEnumerable<(string, DateTime?, DateTime)>>(a => remembered = a.ToList());

            _vm.SetDayAnswer(0, "M.A1.1", No);
            Assert.IsEmpty(Logs());
            await _vm.GoToStepAsync(_vm.SummaryStepIndex);
            await _vm.GoNextAsync();

            Assert.AreEqual(("M.A1.1", Now.Date), (remembered.Single().MissionCode, remembered.Single().Day));
        }

        [Test]
        public async Task LoggedMeat_PrefillsYes_AndNoIsIgnored()
        {
            CheckInInputs inputs = Inputs(M("M.A1.1"));
            LogMeat(inputs, Now.Date, 1);
            await LoadAsync(inputs);
            CheckInDayQuestion question = _vm.VisibleDayQuestions(0).Single();
            Assert.AreEqual(1, question.LoggedUnits);
            Assert.IsTrue(question.DayHasLog);

            _vm.SetDayAnswer(0, "M.A1.1", No);
            Assert.IsEmpty(_vm.Answers.MealDays[0].DayAnswers);

            _vm.SetCounterUnits(0, Meat, 1);
            Assert.AreEqual(Yes, _vm.Answers.MealDays[0].DayAnswers["M.A1.1"]);
            CollectionAssert.AreEqual(new[] { Meat }, Logs().Single().flags);

            _vm.SetCounterUnits(0, Meat, 0);
            Assert.IsEmpty(_vm.Answers.MealDays[0].DayAnswers);
            Assert.IsEmpty(Logs());
        }

        [Test]
        public async Task LoggedMeat_NothingToAdd_DecidesTheDay()
        {
            CheckInInputs inputs = Inputs(M("M.A1.1"));
            LogMeat(inputs, Now.Date, 1);
            await LoadAsync(inputs);

            _vm.ToggleNothingToAdd(0);
            Assert.IsTrue(_vm.Answers.MealDays[0].NothingToAdd);
            Assert.AreEqual(Yes, _vm.Answers.MealDays[0].DayAnswers["M.A1.1"]);
            Assert.IsEmpty(Logs());

            _vm.ToggleNothingToAdd(0);
            Assert.IsEmpty(_vm.Answers.MealDays[0].DayAnswers);
        }

        [Test]
        public void PastDay_WithOnlyBreakfastLogged_IsStillAsked()
        {
            DateTime yesterday = Now.Date.AddDays(-1);
            CheckInInputs inputs = Inputs(M("M.A1.1", yesterday));
            inputs.LoggedMealTypes[yesterday] = new HashSet<string> { "BREAKFAST" };

            CheckInMealDay past = CheckInPlanner.Plan(inputs).MealDays.Single(d => d.Day == yesterday);

            Assert.AreEqual("M.A1.1", past.DayQuestions.Single().MissionCode);
            Assert.IsFalse(past.IsDecided);
        }

        [Test]
        public void PastDay_WithThreeMainMeals_IsDecided_ButKeepsTheQuestion()
        {
            DateTime yesterday = Now.Date.AddDays(-1);
            CheckInInputs inputs = Inputs(M("M.A1.1", yesterday));
            inputs.LoggedMealTypes[yesterday] = new HashSet<string> { "BREAKFAST", "LUNCH", "DINNER" };

            CheckInPlan plan = CheckInPlanner.Plan(inputs);

            CheckInMealDay past = plan.MealDays.Single(d => d.Day == yesterday);
            Assert.AreEqual(1, past.DayQuestions.Count);
            Assert.IsTrue(past.IsDecided);
            Assert.AreEqual(0, plan.PastDayCount);
        }

        [Test]
        public void NextToB11_MeatIsAskedPerMeal_AndNoDayQuestion()
        {
            CheckInMealDay day = CheckInPlanner.Plan(Inputs(M("M.B1.1"), M("M.B1.2"), M("M.B1.3"))).MealDays.Single();

            Assert.IsEmpty(day.DayQuestions);
            CollectionAssert.AreEquivalent(new[] { ClientEventTypes.MealMeatFree, Meat }, day.Questions.Select(q => q.EventType).ToArray());
        }

        [Test]
        public void B13_FromItsDetail_WithB11InTheQuest_UsesTheDayQuestion()
        {
            CheckInInputs inputs = Inputs(M("M.B1.3"));
            inputs.QuestMissions.Add(M("M.B1.1"));

            CheckInMealDay day = CheckInPlanner.Plan(inputs).MealDays.Single();

            Assert.AreEqual("M.B1.3", day.DayQuestions.Single().MissionCode);
            Assert.IsEmpty(day.OpenMealTypes);
        }

        [Test]
        public async Task B12AndB13_WithoutB11_AreAnsweredOnce()
        {
            await LoadAsync(Inputs(M("M.B1.2"), M("M.B1.3")));

            _vm.SetDayAnswer(0, "M.B1.2", Yes);

            CollectionAssert.AreEquivalent(new[] { "M.B1.2", "M.B1.3" }, _vm.Answers.MealDays[0].DayAnswers.Keys);
            CollectionAssert.AreEqual(new[] { Meat }, Logs().Single().flags);

            _vm.SetDayAnswer(0, "M.B1.3", Yes);
            Assert.IsEmpty(_vm.Answers.MealDays[0].DayAnswers, "the same option again unsets it for both");
            Assert.IsEmpty(_vm.Answers.MealDays[0].Counters);
        }

        [Test]
        public void MeatMissionsWithLimit_AreNeverSecured()
        {
            Assert.IsFalse(MissionProgressState.IsSecured(MissionInteractionCatalog.Get("M.A1.1"), 100f));
            Assert.IsFalse(MissionProgressState.IsSecured(MissionInteractionCatalog.Get("M.B1.3"), 100f));
        }

        [Test]
        public async Task MeatIsRequired_WhenCountersSendSomethingThatDay()
        {
            await LoadAsync(Inputs(M("M.A1.1"), M("M.A1.3")));
            Assert.IsEmpty(_vm.MissingRequired(0));

            _vm.SetCounterUnits(0, ClientEventTypes.MealLegumeConsumed, 1);

            Assert.AreEqual("M.A1.1", _vm.MissingRequired(0).Single().MissionCode);
        }

        [Test]
        public async Task MeatIsNotRequired_OnALoggedDay()
        {
            CheckInInputs inputs = Inputs(M("M.A1.1"), M("M.A1.3"));
            LogMeat(inputs, Now.Date, 0);
            await LoadAsync(inputs);

            _vm.SetCounterUnits(0, ClientEventTypes.MealLegumeConsumed, 1);

            Assert.IsEmpty(_vm.MissingRequired(0));
        }

        [Test]
        public async Task MeatCounterRow_IsHidden_WhileTheMeatQuestionIsShown()
        {
            await LoadAsync(Inputs(M("M.A1.2"), M("M.A1.1")));

            CollectionAssert.AreEqual(new[] { ClientEventTypes.MealLegumeConsumed }, _vm.VisibleCounters(0).Select(c => c.EventType).ToArray());

            await LoadAsync(Inputs(M("M.A1.2")));
            Assert.AreEqual(2, _vm.VisibleCounters(0).Count);
        }

        [Test]
        public void B12_LoggedDays_DoNotCountTwice()
        {
            // Backend progress (6 of 7 days) already has the logged day: answering it must not hide the day still missing
            DateTime start = Now.Date.AddDays(-1);
            CheckInInputs inputs = Inputs(CheckInPlannerTests.MP("M.B1.2", 6f / 7f, start));
            LogMeat(inputs, Now.Date, 0);
            CheckInPlan plan = CheckInPlanner.Plan(inputs);
            CheckInAnswers answers = CheckInAnswers.For(plan);
            answers.MealDays[0].DayAnswers["M.B1.2"] = No;

            Assert.AreEqual(1, CheckInDayRules.Visible(plan, answers, 1).Count);
        }
    }
}
