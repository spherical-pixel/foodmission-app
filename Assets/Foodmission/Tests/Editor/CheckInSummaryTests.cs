using System;
using System.Collections.Generic;
using System.Linq;

using NUnit.Framework;

namespace eu.foodmission.platform.Tests
{
    [TestFixture]
    public class CheckInSummaryTests
    {
        private static readonly DateTime Now = CheckInPlannerTests.Now;
        private static readonly DateTime Today = Now.Date;

        private CheckInPlan _plan;
        private CheckInAnswers _answers;

        private void Load(params CheckInMission[] missions) => Load(CheckInPlannerTests.Inputs(missions));

        private void Load(CheckInInputs inputs)
        {
            _plan = CheckInPlanner.Plan(inputs);
            _answers = CheckInAnswers.For(_plan);
        }

        private static CheckInMission M(string code, DateTime? start = null) => CheckInPlannerTests.M(code, start ?? Today);

        /// <summary>The summary, after checking it is empty exactly when nothing would be sent.</summary>
        private IReadOnlyList<CheckInSummaryGroup> Summary()
        {
            IReadOnlyList<CheckInSummaryGroup> groups = CheckInSummary.Build(_plan, _answers);
            Assert.AreEqual(CheckInBuilder.Build(_plan, _answers, "r1", Now).Count > 0, groups.Count > 0, "a summary only when something is sent");
            return groups;
        }

        private CheckInSummarySection OnlySection() => Summary().Single().Sections.Single();

        [Test]
        public void NothingAnswered_HasNoGroups()
        {
            Load(M("M.A5.1"), M("M.A1.1"), M("M.B2.1"), M("M.A5.4"));

            Assert.IsEmpty(Summary());
        }

        [Test]
        public void Counters_OneRowEach_WithTheNewMealsAndTheirMission()
        {
            CheckInInputs inputs = CheckInPlannerTests.Inputs(M("M.A5.1"));
            inputs.LoggedMeals.Add(new CheckInLoggedMeal(Today.AddHours(1), "OTHER", new[] { ClientEventTypes.FoodWasteHalfPlateSaved }));
            Load(inputs);
            _answers.MealDays[0].Counters[ClientEventTypes.FoodWasteHalfPlateSaved] = 2;

            CheckInSummaryGroup group = Summary().Single();

            Assert.AreEqual(Today, group.Day);
            CheckInSummarySection section = group.Sections.Single();
            CollectionAssert.AreEqual(new[] { "T M.A5.1" }, section.MissionTitles);
            CheckInSummaryRow row = section.Rows.Single();
            Assert.AreEqual("EVENTS_HALF_PLATE_SAVED", row.LabelKey);
            Assert.AreEqual(2, row.Count, "what was already logged isn't recorded again");
        }

        [Test]
        public void DayQuestion_ShowsTheQuestionAndTheAnswer()
        {
            Load(M("M.B6.2"));
            _answers.MealDays[0].DayAnswers["M.B6.2"] = 0;

            CheckInSummaryRow row = OnlySection().Rows.Single();

            Assert.AreEqual("MISSION_QDAY_FRUIT_VEG", row.LabelKey);
            Assert.AreEqual("MISSION_REPORT_YES", row.ValueKey);
        }

        [Test]
        public void DayQuestion_AnswerThatRecordsNothing_IsLeftOut()
        {
            Load(M("M.B6.2"));
            _answers.MealDays[0].DayAnswers["M.B6.2"] = 1;

            Assert.IsEmpty(Summary());
        }

        [Test]
        public void Meat_YesShowsTheMeals_NoShowsTheAnswer()
        {
            Load(M("M.A1.1"));
            _answers.MealDays[0].DayAnswers["M.A1.1"] = 0;
            _answers.MealDays[0].Counters[ClientEventTypes.MealMeatConsumed] = 2;

            CheckInSummaryRow yes = OnlySection().Rows.Single();
            Assert.AreEqual("MISSION_QDAY_MEAT_COUNT", yes.LabelKey);
            Assert.AreEqual(2, yes.Count);

            _answers.MealDays[0].DayAnswers["M.A1.1"] = 1;
            CheckInSummaryRow no = OnlySection().Rows.Single();
            Assert.AreEqual("MISSION_QDAY_MEAT", no.LabelKey);
            Assert.IsNull(no.Count);
            Assert.IsNotNull(no.ValueKey);
        }

        [Test]
        public void Swaps_OneRowPerSwap()
        {
            Load(M("M.B6.3"));
            _answers.MealDays[0].Swaps[ClientEventTypes.SwapSugaryDrinkToWater] = 2;

            CheckInSummarySection section = OnlySection();

            CollectionAssert.AreEqual(new[] { "T M.B6.3" }, section.MissionTitles);
            Assert.AreEqual(ClientEventTypes.SwapSugaryDrinkToWater, section.Rows.Single().LabelKey);
            Assert.AreEqual(2, section.Rows.Single().Count);
        }

        [Test]
        public void Meals_OneRowPerMeal_WithWhatIsRecordedOfIt()
        {
            Load(CheckInPlannerTests.PerMeal(Today));
            _answers.MealDays[0].Meals["LUNCH"] = new HashSet<string> { ClientEventTypes.MealLegumeConsumed };
            _answers.MealDays[0].Meals["DINNER"] = new HashSet<string>();

            CheckInSummaryRow row = OnlySection().Rows.Single();

            Assert.AreEqual("TYPE_LUNCH", row.LabelKey);
            CollectionAssert.AreEqual(new[] { "EVENTS_LEGUMES_CONSUMED" }, row.DetailKeys);
        }

        [Test]
        public void Days_InPageOrder_AndTheWeekInOneGroupWithoutDay()
        {
            Load(M("M.B6.2", Today.AddDays(-1)), M("M.A5.4", Today.AddDays(-1)));
            _answers.MealDays[0].DayAnswers["M.B6.2"] = 0;
            _answers.MealDays[1].DayAnswers["M.B6.2"] = 0;
            _answers.DayEvents[0].Add(Today);

            CollectionAssert.AreEqual(new DateTime?[] { Today, null, Today.AddDays(-1) }, Summary().Select(g => g.Day).ToArray());
        }

        [Test]
        public void DayEvent_ListsTheMarkedDaysInOrder()
        {
            Load(M("M.A5.4", Today.AddDays(-2)));
            _answers.DayEvents[0].Add(Today);
            _answers.DayEvents[0].Add(Today.AddDays(-2));

            CheckInSummaryRow row = OnlySection().Rows.Single();

            Assert.AreEqual("MISSION_QD_FOOD_WASTE_FIFO_ORGANIZED", row.LabelKey);
            CollectionAssert.AreEqual(new[] { Today.AddDays(-2), Today }, row.DetailDays);
        }

        [Test]
        public void Products_OnlyThoseThatCount_WithWhatWasMarked()
        {
            Load(M("M.A2.1"));
            MissionStepAnswer answer = _answers.MissionSteps[0];
            answer.Products.Clear();
            answer.Products.Add(new HashSet<int> { 1 });
            answer.Products.Add(new HashSet<int> { 1, 0 });

            CheckInSummarySection section = OnlySection();

            MissionReportStep step = _plan.MissionSteps[0].Step;
            Assert.AreEqual(step.PromptKey, section.PromptKey);
            CheckInSummaryRow row = section.Rows.Single();
            Assert.AreEqual(step.Checklist.ItemLabelKey, row.LabelKey);
            Assert.AreEqual(2, row.LabelNumber, "numbered like on its page");
            CollectionAssert.AreEqual(step.Checklist.Options.Take(2).Select(o => o.LabelKey), row.DetailKeys);
        }

        [Test]
        public void DayColours_OneRowPerDay()
        {
            Load(M("M.A6.1", Today.AddDays(-1)));
            _answers.MissionSteps[0].DayValues[Today.AddDays(-1)] = new HashSet<int> { 2, 0 };

            CheckInSummaryRow row = OnlySection().Rows.Single();

            Assert.AreEqual(Today.AddDays(-1), row.Day);
            Assert.AreEqual(2, row.DetailKeys.Count);
        }

        [TestCase(MissionStepType.Count)]
        [TestCase(MissionStepType.YesNo)]
        [TestCase(MissionStepType.OptionPicker)]
        public void WeekStep_HasItsMissionAndItsAnswer(MissionStepType type)
        {
            string prompt = "MISSION_Q_TEST";
            var options = new[] { new MissionStepOption("OPTION_A", "EVENT_A", null), new MissionStepOption("OPTION_B", "EVENT_B", null) };
            var step = new MissionReportStep(type, prompt, "EVENT", null, null, type == MissionStepType.OptionPicker ? options : null, 5, false, null);
            _plan = new CheckInPlan(new List<CheckInMealDay>(), new List<CheckInDayEvent>(),
                new List<CheckInMissionStep> { new CheckInMissionStep("M.T0.2", "Test mission", step, Today) }, today: Today, nowLocal: Now);
            _answers = CheckInAnswers.For(_plan);
            _answers.MissionSteps[0].Count = 3;
            _answers.MissionSteps[0].Confirmed = true;
            _answers.MissionSteps[0].OptionCounts[1] = 2;

            CheckInSummarySection section = OnlySection();

            CollectionAssert.AreEqual(new[] { "Test mission" }, section.MissionTitles);
            CheckInSummaryRow row = section.Rows.Single();
            bool picker = type == MissionStepType.OptionPicker;
            Assert.AreEqual(picker ? prompt : null, section.PromptKey);
            Assert.AreEqual(picker ? "OPTION_B" : prompt, row.LabelKey);
            Assert.AreEqual(type == MissionStepType.YesNo ? (int?)null : picker ? 2 : 3, row.Count);
            Assert.AreEqual(type == MissionStepType.YesNo ? "MISSION_REPORT_YES" : null, row.ValueKey);
        }
    }
}
