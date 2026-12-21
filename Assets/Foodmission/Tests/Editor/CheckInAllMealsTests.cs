using System;
using System.Collections.Generic;
using System.Linq;

using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace eu.foodmission.platform.Tests
{
    /// <summary>All-meals missions (M.A6.3, M.I6.3) on days with meals logged without the flag: one such meal blocks them.</summary>
    [TestFixture]
    public class CheckInAllMealsTests
    {
        private const string Flag = ClientEventTypes.NutritionAddedSugarAvoided;
        private static readonly DateTime Now = CheckInPlannerTests.Now;
        private static readonly DateTime Start = Now.Date.AddDays(-3).AddHours(10);

        private static CheckInLoggedMeal Meal(string id, DateTime at, params string[] flags) => new CheckInLoggedMeal(at, "LUNCH", flags, null, id);

        private static CheckInInputs Inputs(params CheckInLoggedMeal[] meals)
        {
            CheckInInputs inputs = CheckInPlannerTests.Inputs(CheckInPlannerTests.M("M.A6.3", Start));
            foreach (CheckInLoggedMeal meal in meals)
            {
                inputs.LoggedMeals.Add(meal);
                if (!inputs.LoggedMealTypes.TryGetValue(meal.AtLocal.Date, out HashSet<string> types))
                {
                    types = new HashSet<string>();
                    inputs.LoggedMealTypes[meal.AtLocal.Date] = types;
                }
                types.Add(meal.TypeOfMeal);
            }
            return inputs;
        }

        private static CheckInDayQuestion QuestionOf(CheckInPlan plan, DateTime day) =>
            plan.MealDays.FirstOrDefault(d => d.Day == day)?.DayQuestions.SingleOrDefault();

        [Test]
        public void MealWithoutTheFlag_KeepsTheDayAsked()
        {
            CheckInDayQuestion question = QuestionOf(CheckInPlanner.Plan(Inputs(Meal("a", Now.Date.AddHours(13)), Meal("b", Now.Date.AddHours(14), Flag))), Now.Date);

            Assert.IsNotNull(question);
            Assert.IsFalse(question.IsDecided);
            CollectionAssert.AreEqual(new[] { "a" }, question.UnflaggedMeals.Select(m => m.Id));
        }

        [Test]
        public void MealFlagged_InItsLogOrByAnEvent_ClosesTheDay()
        {
            CheckInInputs inputs = Inputs(Meal("a", Now.Date.AddHours(13)), Meal("b", Now.Date.AddHours(14), Flag));
            inputs.MealsFlaggedByEvent[Flag] = new HashSet<string> { "a" };

            Assert.IsNull(QuestionOf(CheckInPlanner.Plan(inputs), Now.Date));
        }

        [Test]
        public void DraftsAndMealsBeforeTheStart_AreNotCounted()
        {
            CheckInPlan plan = CheckInPlanner.Plan(Inputs(Meal(null, Now.Date.AddHours(13)), Meal("a", Start.AddHours(-1)), Meal("b", Start.AddHours(1), Flag)));

            Assert.IsNull(QuestionOf(plan, Now.Date));
            Assert.IsNull(QuestionOf(plan, Start.Date));
        }

        [Test]
        public void AnsweredDay_IsAskedAgain_WhenAMealWithoutTheFlagJoinsFlaggedOnes()
        {
            CheckInInputs inputs = Inputs(Meal("a", Now.Date.AddHours(9), Flag), Meal("b", Now.Date.AddHours(13)));
            inputs.DecidedDays["M.A6.3"] = new HashSet<DateTime> { Now.Date };

            Assert.IsFalse(QuestionOf(CheckInPlanner.Plan(inputs), Now.Date).IsDecided);
        }

        [Test]
        public void AnsweredNo_IsNotAskedAgain_WhenNoMealHasTheFlag()
        {
            CheckInInputs inputs = Inputs(Meal("a", Now.Date.AddHours(13)));
            inputs.DecidedDays["M.A6.3"] = new HashSet<DateTime> { Now.Date };

            Assert.IsTrue(QuestionOf(CheckInPlanner.Plan(inputs), Now.Date).IsDecided);
        }

        private static IReadOnlyList<PendingReportItem> Send(CheckInInputs inputs, int option)
        {
            CheckInPlan plan = CheckInPlanner.Plan(inputs);
            CheckInAnswers answers = CheckInAnswers.For(plan);
            answers.MealDays[plan.MealDays.FindIndex(d => d.Day == Now.Date)].DayAnswers["M.A6.3"] = option;
            return CheckInBuilder.Build(plan, answers, "r1", Now);
        }

        [Test]
        public void Yes_TellsTheFlagForEachMealWithoutIt_AndLogsNoOther()
        {
            DateTime lunch = Now.Date.AddHours(13);
            IReadOnlyList<PendingReportItem> items = Send(Inputs(Meal("a", lunch), Meal("b", lunch.AddHours(1), Flag), Meal("c", lunch.AddHours(2))), 0);

            Assert.IsTrue(items.All(i => i.MealLog == null));
            CollectionAssert.AreEqual(new[] { "a", "c" }, items.Select(i => (string)JObject.FromObject(i.Event.metadata)["mealLogId"]));
            CreateClientEventRequest first = items[0].Event;
            Assert.AreEqual(Flag, first.eventType);
            Assert.AreEqual("LUNCH", (string)JObject.FromObject(first.metadata)["mealType"]);
            Assert.AreEqual(lunch.ToUniversalTime().ToString("o"), first.createdAt);
            Assert.AreEqual("meal-flag:" + Flag + ":a", first.idempotencyKey);
        }

        [Test]
        public void No_SendsNothing()
        {
            Assert.AreEqual(0, Send(Inputs(Meal("a", Now.Date.AddHours(13))), 1).Count);
        }

        [Test]
        public void Hint_SaysTheAnswerIsForTheLoggedMeals_AndWhatNoMeans()
        {
            CheckInDayQuestion logged = QuestionOf(CheckInPlanner.Plan(Inputs(Meal("a", Now.Date.AddHours(13)))), Now.Date);
            CheckInDayQuestion empty = QuestionOf(CheckInPlanner.Plan(Inputs()), Now.Date);

            Assert.AreEqual("MISSION_HINT_DAY_MEALS_LOGGED", MealStepHints.ForUnflaggedMeals(logged, null));
            Assert.AreEqual("MISSION_HINT_DAY_MEALS_LOGGED", MealStepHints.ForUnflaggedMeals(logged, 0));
            Assert.AreEqual("MISSION_HINT_DAY_MEALS_LOGGED_NO", MealStepHints.ForUnflaggedMeals(logged, 1));
            Assert.IsNull(MealStepHints.ForUnflaggedMeals(empty, 1));
        }
    }
}
