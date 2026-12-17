using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

using NUnit.Framework;

namespace eu.foodmission.platform.Tests
{
    /// <summary>High-fibre breakfast (M.A6.2) and main meals (M.I6.2), asked once per day (spec 2026-12-10 §4.3).</summary>
    [TestFixture]
    public class CheckInMainMealQuestionTests
    {
        private const string Fibre = ClientEventTypes.NutritionHighFibreMeal;
        private const string Breakfast = "M.A6.2";
        private const string MainMeals = "M.I6.2";
        private const int Yes = 0;
        private const int No = 1;

        private static readonly DateTime Now = CheckInPlannerTests.Now;

        private static CheckInInputs Inputs(string code, DateTime? start = null) =>
            CheckInPlannerTests.Inputs(CheckInPlannerTests.M(code, start ?? Now.Date));

        private static void Log(CheckInInputs inputs, string mealType, params string[] flags)
        {
            if (!inputs.LoggedMealTypes.TryGetValue(Now.Date, out HashSet<string> types))
            {
                types = new HashSet<string>();
                inputs.LoggedMealTypes[Now.Date] = types;
            }
            types.Add(mealType);
            inputs.LoggedMeals.Add(new CheckInLoggedMeal(Now.Date.AddHours(8), mealType, flags));
        }

        private static bool IsAsked(CheckInInputs inputs) => CheckInPlanner.Plan(inputs).MealDays.Any(d => d.Day == inputs.NowLocal.Date && d.DayQuestions.Count > 0);

        private static List<CreateMealLogRequest> Answer(CheckInInputs inputs, string code, int option)
        {
            CheckInPlan plan = CheckInPlanner.Plan(inputs);
            CheckInAnswers answers = CheckInAnswers.For(plan);
            answers.MealDays[0].DayAnswers[code] = option;
            return CheckInBuilder.Build(plan, answers, "r1", inputs.NowLocal).Select(i => i.MealLog).ToList();
        }

        [Test]
        public void A62_Yes_SendsOneBreakfastWithTheFlag()
        {
            CreateMealLogRequest log = Answer(Inputs(Breakfast), Breakfast, Yes).Single();

            Assert.AreEqual("BREAKFAST", log.typeOfMeal);
            CollectionAssert.AreEqual(new[] { Fibre }, log.flags);
            Assert.AreEqual(Now.Date.AddHours(8).ToUniversalTime().ToString("o"), log.timestamp);
        }

        [Test]
        public void A62_LunchWithFibre_DoesNotHideTheQuestion()
        {
            CheckInInputs inputs = Inputs(Breakfast);
            Log(inputs, "LUNCH", Fibre);
            inputs.CoveredEventDays[Fibre] = new HashSet<DateTime> { Now.Date };

            Assert.IsTrue(IsAsked(inputs));
        }

        [Test]
        public void A62_BreakfastWithFibre_HidesTheQuestion()
        {
            CheckInInputs inputs = Inputs(Breakfast);
            Log(inputs, "BREAKFAST", Fibre);

            Assert.IsFalse(IsAsked(inputs));
        }

        [Test]
        public void A62_BreakfastWithoutTheFlag_IsStillAsked()
        {
            CheckInInputs inputs = Inputs(Breakfast);
            Log(inputs, "BREAKFAST");

            Assert.IsTrue(IsAsked(inputs));
            Assert.AreEqual("BREAKFAST", Answer(inputs, Breakfast, Yes).Single().typeOfMeal);
        }

        [Test]
        public void A62_StartDay_AfterBreakfastHour_IsDatedAtTheStart()
        {
            // Rules ignore what is dated before the start
            DateTime start = Now.Date.AddHours(9);

            CreateMealLogRequest log = Answer(Inputs(Breakfast, start), Breakfast, Yes).Single();

            Assert.AreEqual("BREAKFAST", log.typeOfMeal);
            Assert.AreEqual(start.ToUniversalTime().ToString("o"), log.timestamp);
        }

        [Test]
        public void A62_StartDay_BreakfastSentAtTheStart_SettlesTheDay()
        {
            DateTime start = Now.Date.AddHours(9);
            CheckInInputs inputs = Inputs(Breakfast, start);
            inputs.LoggedMealTypes[Now.Date] = new HashSet<string> { "BREAKFAST" };
            inputs.LoggedMeals.Add(new CheckInLoggedMeal(start, "BREAKFAST", new[] { Fibre }));

            Assert.IsFalse(IsAsked(inputs));
        }

        [Test]
        public void I62_Yes_SendsOnlyTheMissingMainMeals()
        {
            CheckInInputs inputs = Inputs(MainMeals);
            Log(inputs, "LUNCH", Fibre);

            List<CreateMealLogRequest> logs = Answer(inputs, MainMeals, Yes);

            CollectionAssert.AreEqual(new[] { "BREAKFAST", "DINNER" }, logs.Select(l => l.typeOfMeal).ToArray());
            Assert.IsTrue(logs.All(l => l.flags.SequenceEqual(new[] { Fibre })));
        }

        [Test]
        public void I62_StartDay_SendsEveryMainMeal_NoneBeforeTheStart()
        {
            DateTime start = Now.Date.AddHours(10);

            List<CreateMealLogRequest> logs = Answer(Inputs(MainMeals, start), MainMeals, Yes);

            CollectionAssert.AreEqual(CheckInMealTypes.Main, logs.Select(l => l.typeOfMeal).ToArray());
            Assert.AreEqual(start.ToUniversalTime().ToString("o"), logs[0].timestamp);
            Assert.AreEqual(MissionReportDays.TimestampFor(Now.Date, "LUNCH", Now).ToUniversalTime().ToString("o"), logs[1].timestamp);
        }

        [Test]
        public void I62_No_SendsNothing()
        {
            Assert.IsEmpty(Answer(Inputs(MainMeals), MainMeals, No));
        }

        [Test]
        public void I62_MainMealWithoutFlag_ShowsTheDayAsLost_WithoutAskingIt()
        {
            CheckInInputs inputs = Inputs(MainMeals);
            Log(inputs, "LUNCH", Fibre);
            Log(inputs, "BREAKFAST");

            CheckInPlan plan = CheckInPlanner.Plan(inputs);
            CheckInDayQuestion question = plan.MealDays.Single().DayQuestions.Single();
            Assert.IsTrue(question.IsLost);
            Assert.AreEqual(No, CheckInDayRules.ShownOption(question, CheckInAnswers.For(plan).MealDays[0]));
            Assert.IsTrue(plan.MealDays.Single().IsDecided);
            Assert.AreEqual(-1, plan.FirstOpenStep);
            Assert.AreEqual("MISSION_HINT_FIBRE_DAY_LOST", MealStepHints.ForLostDay(question.Step.PromptKey));
        }

        [Test]
        public void I62_OpenDay_IsNotLost()
        {
            Assert.IsFalse(CheckInPlanner.Plan(Inputs(MainMeals)).MealDays.Single().DayQuestions.Single().IsLost);
        }

        [Test]
        public void I62_SnackWithoutFlag_DoesNotHideTheQuestion()
        {
            CheckInInputs inputs = Inputs(MainMeals);
            Log(inputs, "SNACK");

            Assert.IsTrue(IsAsked(inputs));
        }

        [Test]
        public void I62_EveryMainMealLogged_HidesTheQuestion()
        {
            CheckInInputs inputs = Inputs(MainMeals);
            Log(inputs, "BREAKFAST", Fibre);
            Log(inputs, "LUNCH", Fibre);
            Log(inputs, "DINNER", Fibre);

            Assert.IsFalse(IsAsked(inputs));
        }

        [Test]
        public void I62_InTheMorning_IsOffered_AndNoLogIsInTheFuture()
        {
            CheckInInputs inputs = Inputs(MainMeals);
            inputs.NowLocal = Now.Date.AddHours(9);

            List<CreateMealLogRequest> logs = Answer(inputs, MainMeals, Yes);

            Assert.AreEqual(3, logs.Count);
            Assert.IsTrue(logs.All(l => DateTime.Parse(l.timestamp, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal) <= inputs.NowLocal.ToUniversalTime()));
        }

        [Test]
        public void FibreQuestions_HaveTheFibreHint()
        {
            Assert.AreEqual("MISSION_HINT_HIGH_FIBRE_MEAL", MealStepHints.ForDayQuestion("MISSION_QDAY_FIBRE_BREAKFAST"));
            Assert.AreEqual("MISSION_HINT_HIGH_FIBRE_MEAL", MealStepHints.ForDayQuestion("MISSION_QDAY_FIBRE_MAIN_MEALS"));
            Assert.IsNull(MealStepHints.ForDayQuestion("MISSION_QDAY_PROTEIN"));
            Assert.IsNull(MealStepHints.ForDayQuestion(null));
        }
    }
}
