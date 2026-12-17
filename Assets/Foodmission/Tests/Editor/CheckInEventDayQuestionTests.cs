using System;
using System.Collections.Generic;
using System.Linq;

using NUnit.Framework;

namespace eu.foodmission.platform.Tests
{
    /// <summary>Day question whose "Yes" isn't about a meal (M.A5.4): sent as an event of that day, never in a meal log.</summary>
    [TestFixture]
    public class CheckInEventDayQuestionTests
    {
        private const string Fifo = ClientEventTypes.FoodWasteFifoOrganized;
        private static readonly DateTime Now = CheckInPlannerTests.Now;
        private static readonly DateTime Start = Now.AddDays(-3);

        private CheckInPlan _plan;
        private CheckInAnswers _answers;

        private void Load(params CheckInMission[] missions) => Load(CheckInPlannerTests.Inputs(missions));

        private void Load(CheckInInputs inputs)
        {
            _plan = CheckInPlanner.Plan(inputs);
            _answers = CheckInAnswers.For(_plan);
        }

        private int DayIndex(DateTime day) => _plan.MealDays.FindIndex(d => d.Day == day.Date);

        private void Answer(DateTime day, int option, string code = "M.A5.4") => _answers.MealDays[DayIndex(day)].DayAnswers[code] = option;

        private List<PendingReportItem> Build(DateTime? now = null) => CheckInBuilder.Build(_plan, _answers, "r1", now ?? Now);

        [Test]
        public void IsAskedOnEachOpenDay_FromTheStart_WithoutTheRecordedOnes()
        {
            CheckInInputs inputs = CheckInPlannerTests.Inputs(CheckInPlannerTests.M("M.A5.4", Start));
            inputs.CoveredEventDays[Fifo] = new HashSet<DateTime> { Now.Date.AddDays(-2) };
            Load(inputs);

            CollectionAssert.AreEqual(new[] { Now.Date, Now.Date.AddDays(-1), Now.Date.AddDays(-3) }, _plan.MealDays.Select(d => d.Day));
            Assert.IsTrue(_plan.MealDays.All(d => d.DayQuestions.Single().MissionCode == "M.A5.4"));
        }

        [Test]
        public void Yes_SendsTheEventDatedThatDay_AndNoMealLog()
        {
            Load(CheckInPlannerTests.M("M.A5.4", Start));
            Answer(Now.AddDays(-1), 0);

            PendingReportItem item = Build().Single();

            Assert.IsNull(item.MealLog);
            Assert.AreEqual(Fifo, item.Event.eventType);
            Assert.AreEqual(Now.Date.AddDays(-1).AddHours(12).ToUniversalTime().ToString("o"), item.Event.createdAt);
            Assert.AreEqual("mission-report:r1:0", item.Event.idempotencyKey);
            Assert.AreEqual("M.A5.4", ((Dictionary<string, object>)item.Event.metadata)["missionCode"]);
        }

        [Test]
        public void Yes_IsNeverDatedBeforeTheStartOrAfterNow()
        {
            DateTime morning = Now.Date.AddHours(10);
            CheckInInputs inputs = CheckInPlannerTests.Inputs(CheckInPlannerTests.M("M.A5.4", Start));
            inputs.NowLocal = morning;
            Load(inputs);
            Answer(morning, 0);
            Answer(Start, 0);

            CollectionAssert.AreEqual(new[] { morning, Start }.Select(d => d.ToUniversalTime().ToString("o")), Build(morning).Select(i => i.Event.createdAt));
        }

        [Test]
        public void No_SendsNothing()
        {
            Load(CheckInPlannerTests.M("M.A5.4", Start));
            Answer(Now, 1);

            Assert.IsEmpty(Build());
        }

        [Test]
        public void NextToAMealFlagQuestion_OnlyTheFlagGoesInTheMealLog()
        {
            Load(CheckInPlannerTests.M("M.A5.4", Start), CheckInPlannerTests.M("M.B6.2", Start));
            Answer(Now, 0);
            Answer(Now, 0, "M.B6.2");

            List<PendingReportItem> items = Build();

            Assert.AreEqual(2, items.Count);
            CollectionAssert.AreEqual(new[] { ClientEventTypes.NutritionFruitVegServingAdded }, items.Single(i => i.MealLog != null).MealLog.flags);
            Assert.AreEqual(Fifo, items.Single(i => i.Event != null).Event.eventType);
        }

        [Test]
        public void StopsAskingOnceTheThreeDaysAreCovered()
        {
            Load(CheckInPlannerTests.MP("M.A5.4", 2f / 3f, Start));
            Answer(Now, 0);

            Assert.IsEmpty(CheckInDayRules.Visible(_plan, _answers, DayIndex(Now.AddDays(-1))));
        }

        [Test]
        public void Yes_LogsNoMeal_SoItDoesNotRequireTheAllMealsAnswer()
        {
            Load(CheckInPlannerTests.M("M.A5.4", Start), CheckInPlannerTests.M("M.A6.3", Start));
            Answer(Now, 0);

            Assert.IsEmpty(CheckInDayRules.MissingRequired(_plan, _answers, DayIndex(Now)));
        }

        [Test]
        public void Summary_ShowsTheQuestionAndTheAnswerUnderItsDay()
        {
            Load(CheckInPlannerTests.M("M.A5.4", Start));
            Answer(Now, 0);

            CheckInSummaryGroup group = CheckInSummary.Build(_plan, _answers).Single();

            Assert.AreEqual(Now.Date, group.Day);
            CheckInSummaryRow row = group.Sections.Single().Rows.Single();
            Assert.AreEqual("MISSION_QDAY_FIFO", row.LabelKey);
            Assert.AreEqual("MISSION_REPORT_YES", row.ValueKey);
        }
    }
}
