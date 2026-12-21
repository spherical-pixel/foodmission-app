using System;
using System.Linq;

using NUnit.Framework;

namespace eu.foodmission.platform.Tests
{
    [TestFixture]
    public class CheckInDayRulesTests
    {
        private const int Yes = 0;
        private const int No = 1;

        private static (CheckInPlan Plan, CheckInAnswers Answers) Make(params CheckInMission[] missions)
        {
            var plan = CheckInPlanner.Plan(CheckInPlannerTests.Inputs(missions));
            return (plan, CheckInAnswers.For(plan));
        }

        private static bool Asks(CheckInPlan plan, CheckInAnswers answers, int day, string code) =>
            CheckInDayRules.Visible(plan, answers, day).Any(q => q.MissionCode == code);

        [Test]
        public void Visible_HidesQuestionOnceEarlierDaysCoverRemaining()
        {
            var (plan, answers) = Make(CheckInPlannerTests.MP("M.I1.3", 0f));
            answers.MealDays[0].DayAnswers["M.I1.3"] = No;
            answers.MealDays[1].DayAnswers["M.I1.3"] = No;

            Assert.IsFalse(Asks(plan, answers, 2, "M.I1.3"));
            Assert.IsTrue(Asks(plan, answers, 1, "M.I1.3"), "a day's own answer never hides it");
        }

        [Test]
        public void Visible_NonCountingAnswersDoNotPrune()
        {
            var (plan, answers) = Make(CheckInPlannerTests.MP("M.I1.3", 0f));
            answers.MealDays[0].DayAnswers["M.I1.3"] = Yes;
            answers.MealDays[1].DayAnswers["M.I1.3"] = No;

            Assert.IsTrue(Asks(plan, answers, 2, "M.I1.3"));
        }

        [Test]
        public void Visible_LimitQuestion_AlwaysVisible()
        {
            var (plan, answers) = Make(CheckInPlannerTests.MP("M.A6.3", 0f));
            for (int i = 0; i < 3; i++)
            {
                answers.MealDays[i].DayAnswers["M.A6.3"] = Yes;
            }

            Assert.IsTrue(Asks(plan, answers, 3, "M.A6.3"));
        }

        [Test]
        public void ClearHidden_RemovesAnswersOfQuestionsNoLongerNeeded()
        {
            var (plan, answers) = Make(CheckInPlannerTests.MP("M.I1.3", 0f));
            answers.MealDays[2].DayAnswers["M.I1.3"] = No;
            answers.MealDays[0].DayAnswers["M.I1.3"] = No;
            answers.MealDays[1].DayAnswers["M.I1.3"] = No;

            Assert.IsTrue(CheckInDayRules.ClearHidden(plan, answers));
            Assert.IsFalse(answers.MealDays[2].DayAnswers.ContainsKey("M.I1.3"));
            Assert.IsFalse(CheckInDayRules.ClearHidden(plan, answers));
        }

        [Test]
        public void Visible_DerivedMeatQuestion_HiddenOnceAMealWithMeatChipIsChosen()
        {
            var (plan, answers) = Make(CheckInPlannerTests.MP("M.I1.3", 0f), CheckInPlannerTests.MP("M.B1.1", 0f));
            Assert.IsTrue(Asks(plan, answers, 0, "M.I1.3"));

            answers.MealDays[0].Meals["LUNCH"] = new System.Collections.Generic.HashSet<string>();

            Assert.IsFalse(Asks(plan, answers, 0, "M.I1.3"));
        }

        [Test]
        public void MissingRequired_UnansweredMeatDay_RequiredWhenDaySendsSomething()
        {
            var (plan, answers) = Make(CheckInPlannerTests.MP("M.I1.3", 0f), CheckInPlannerTests.MP("M.B6.2", 0f));
            Assert.IsEmpty(CheckInDayRules.MissingRequired(plan, answers, 0));

            answers.MealDays[0].DayAnswers["M.B6.2"] = Yes;

            Assert.AreEqual("M.I1.3", CheckInDayRules.MissingRequired(plan, answers, 0).Single().MissionCode);
        }

        [Test]
        public void MissingRequired_OnlyWhenDaySendsSomething()
        {
            var (plan, answers) = Make(CheckInPlannerTests.MP("M.A6.3", 0f), CheckInPlannerTests.MP("M.B6.2", 0f));

            Assert.IsEmpty(CheckInDayRules.MissingRequired(plan, answers, 0));

            answers.MealDays[0].DayAnswers["M.B6.2"] = Yes;
            Assert.AreEqual("M.A6.3", CheckInDayRules.MissingRequired(plan, answers, 0).Single().MissionCode);

            answers.MealDays[0].DayAnswers["M.A6.3"] = No;
            Assert.IsEmpty(CheckInDayRules.MissingRequired(plan, answers, 0));
        }

        // ── What a decided day shows preselected (spec 2026-12-10 §5.3) ──

        private static (CheckInPlan Plan, CheckInAnswers Answers) Decided(string code)
        {
            CheckInInputs inputs = CheckInPlannerTests.Inputs(CheckInPlannerTests.MP(code, 0f));
            inputs.DecidedDays[code] = new System.Collections.Generic.HashSet<DateTime> { CheckInPlannerTests.Now.Date };
            var plan = CheckInPlanner.Plan(inputs);
            return (plan, CheckInAnswers.For(plan));
        }

        [Test]
        public void ShownOption_IsTheAnswer_OrNoOnADecidedDay()
        {
            var (open, openAnswers) = Make(CheckInPlannerTests.MP("M.B6.1", 0f));
            Assert.IsNull(CheckInDayRules.ShownOption(open.MealDays[0].DayQuestions[0], openAnswers.MealDays[0]));

            var (plan, answers) = Decided("M.B6.1");
            CheckInDayQuestion question = plan.MealDays[0].DayQuestions[0];
            Assert.AreEqual(No, CheckInDayRules.ShownOption(question, answers.MealDays[0]));

            answers.MealDays[0].DayAnswers["M.B6.1"] = Yes;
            Assert.AreEqual(Yes, CheckInDayRules.ShownOption(question, answers.MealDays[0]));
        }

        [Test]
        public void ShownOption_IsYes_WhenMeatIsLogged()
        {
            CheckInInputs inputs = CheckInPlannerTests.Inputs(CheckInPlannerTests.MP("M.A1.1", 0f));
            inputs.LoggedMeals.Add(new CheckInLoggedMeal(CheckInPlannerTests.Now.Date.AddHours(12), "LUNCH", new[] { ClientEventTypes.MealMeatConsumed }));
            var plan = CheckInPlanner.Plan(inputs);

            Assert.AreEqual(Yes, CheckInDayRules.ShownOption(plan.MealDays[0].DayQuestions[0], CheckInAnswers.For(plan).MealDays[0]));
        }

        [Test]
        public void ShowsNothingToAdd_OnADecidedDay_UntilACounterIsRaised()
        {
            var (open, openAnswers) = Make(CheckInPlannerTests.MP("M.A5.1", 0f));
            Assert.IsFalse(CheckInDayRules.ShowsNothingToAdd(open, openAnswers, 0));
            openAnswers.MealDays[0].NothingToAdd = true;
            Assert.IsTrue(CheckInDayRules.ShowsNothingToAdd(open, openAnswers, 0));

            var (plan, answers) = Decided("M.A5.1");
            Assert.IsTrue(CheckInDayRules.ShowsNothingToAdd(plan, answers, 0));
            answers.MealDays[0].Counters[ClientEventTypes.FoodWasteHalfPlateSaved] = 1;
            Assert.IsFalse(CheckInDayRules.ShowsNothingToAdd(plan, answers, 0));
        }

        [Test]
        public void ShowsNoSwaps_OnADecidedDayWithoutSwaps()
        {
            var (open, openAnswers) = Make(CheckInPlannerTests.MP("M.B6.5", 0f));
            Assert.IsFalse(CheckInDayRules.ShowsNoSwaps(open, openAnswers, 0));

            var (plan, answers) = Decided("M.B6.5");
            Assert.IsTrue(CheckInDayRules.ShowsNoSwaps(plan, answers, 0));
            answers.MealDays[0].Swaps[ClientEventTypes.SwapSnackToFruitNuts] = 1;
            Assert.IsFalse(CheckInDayRules.ShowsNoSwaps(plan, answers, 0));
        }

        [Test]
        public void ShownOption_OfSharedQuestion_IsOpenWhileOneMissionIs()
        {
            CheckInInputs inputs = CheckInPlannerTests.Inputs(CheckInPlannerTests.MP("M.B1.2", 0f), CheckInPlannerTests.MP("M.B1.3", 0f));
            inputs.DecidedDays["M.B1.2"] = new System.Collections.Generic.HashSet<DateTime> { CheckInPlannerTests.Now.Date };
            var plan = CheckInPlanner.Plan(inputs);
            var answer = CheckInAnswers.For(plan).MealDays[0];
            Assert.AreEqual(2, plan.MealDays[0].DayQuestions.Count);

            Assert.IsNull(CheckInDayRules.ShownOption(plan.MealDays[0].DayQuestions, answer));

            answer.DayAnswers["M.B1.2"] = No;
            answer.DayAnswers["M.B1.3"] = No;
            Assert.AreEqual(No, CheckInDayRules.ShownOption(plan.MealDays[0].DayQuestions, answer));
        }
    }
}
