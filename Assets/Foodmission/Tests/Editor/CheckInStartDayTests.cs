using System;
using System.Collections.Generic;
using System.Linq;

using NUnit.Framework;

using eu.foodmission.platform.Components;

namespace eu.foodmission.platform.Tests
{
    /// <summary>Meals logged before the mission started don't count for it (final review 2026-12-15).</summary>
    [TestFixture]
    public class CheckInStartDayTests
    {
        private const int Yes = 0;
        private const int No = 1;
        private static readonly DateTime Now = CheckInPlannerTests.Now;
        private static readonly DateTime Start = Now.Date.AddHours(15);

        /// <summary>The mission started today at 15:00; a meal was logged at <paramref name="hour"/>.</summary>
        private static CheckInInputs Inputs(string code, string mealType, int hour, params string[] flags)
        {
            CheckInInputs inputs = CheckInPlannerTests.Inputs(CheckInPlannerTests.M(code, Start));
            inputs.LoggedMealTypes[Now.Date] = new HashSet<string> { mealType };
            inputs.LoggedMeals.Add(new CheckInLoggedMeal(Now.Date.AddHours(hour), mealType, flags));
            return inputs;
        }

        private static List<CreateMealLogRequest> Answer(CheckInInputs inputs, string code, int option)
        {
            CheckInPlan plan = CheckInPlanner.Plan(inputs);
            CheckInAnswers answers = CheckInAnswers.For(plan);
            answers.MealDays[0].DayAnswers[code] = option;
            return CheckInBuilder.Build(plan, answers, "r1", inputs.NowLocal).Select(i => i.MealLog).ToList();
        }

        [TestCase("M.B1.2")]
        [TestCase("M.I1.3")]
        public void NoMeat_IsSent_WhenTheOnlyLogIsFromBeforeTheStart(string code)
        {
            CreateMealLogRequest log = Answer(Inputs(code, "BREAKFAST", 8), code, No).Single();

            CollectionAssert.AreEqual(new[] { ClientEventTypes.MealMeatFree }, log.flags);
            Assert.GreaterOrEqual(DateTime.Parse(log.timestamp, null, System.Globalization.DateTimeStyles.RoundtripKind).ToLocalTime(), Start);
        }

        [TestCase("M.B1.2")]
        [TestCase("M.I1.3")]
        public void NoMeat_SendsNothing_WhenALogIsFromAfterTheStart(string code)
        {
            Assert.IsEmpty(Answer(Inputs(code, "SNACK", 16), code, No));
        }

        [Test]
        public void I13_IsPending_WhenTheOnlyLogIsFromBeforeTheStart()
        {
            CheckInPlan plan = CheckInPlanner.Plan(Inputs("M.I1.3", "BREAKFAST", 8));

            Assert.IsFalse(plan.MealDays[0].DayQuestions.Single().IsDecided);
        }

        [Test]
        public void I13_IsAsked_WhenTheMeatIsFromBeforeTheStart()
        {
            CheckInPlan plan = CheckInPlanner.Plan(Inputs("M.I1.3", "BREAKFAST", 8, ClientEventTypes.MealMeatConsumed));

            Assert.AreEqual(1, plan.MealDays.Single().DayQuestions.Count);
        }

        [Test]
        public void I62_IsAsked_WhenTheMealWithoutFibreIsFromBeforeTheStart()
        {
            CheckInInputs inputs = Inputs("M.I6.2", "BREAKFAST", 8);
            inputs.NowLocal = Now.Date.AddHours(22);

            CheckInDayQuestion question = CheckInPlanner.Plan(inputs).MealDays.Single().DayQuestions.Single();

            CollectionAssert.AreEqual(new[] { "LUNCH", "DINNER" }, question.MealTypes);
        }

        [Test]
        public void DayWhoseOnlySwapIsAtTheDayCap_HasNoPage()
        {
            CheckInInputs inputs = CheckInPlannerTests.Inputs(CheckInPlannerTests.M("M.I6.1", Now.Date.AddDays(-1)));
            string swap = MissionInteractionCatalog.Get("M.I6.1").Steps[0].Options.Single().EventType;
            for (int i = 0; i < MissionSwaps.MaxPerDay; i++)
            {
                inputs.LoggedSwaps.Add((Now.Date.AddDays(-1).AddHours(13 + i), swap));
            }

            CheckInPlan plan = CheckInPlanner.Plan(inputs);

            CollectionAssert.AreEqual(new[] { Now.Date }, plan.MealDays.Select(d => d.Day));
            Assert.AreEqual(0, plan.PastDayCount);
        }

        [Test]
        public void Stepper_DoesNotWrapAround()
        {
            FMArrowStepper stepper = MissionCheckInScreen.Stepper(1, 6, _ => { }, 1);

            Assert.IsFalse(stepper.Cyclic);
            Assert.AreEqual(0, stepper.SelectedIndex);
        }

        [Test]
        public void StepperRow_KeepsTheHintInTheTextColumn_AndTheStepperLast()
        {
            FMArrowStepper stepper = MissionCheckInScreen.Stepper(0, 6, _ => { });

            var row = MissionCheckInScreen.StepperRow("Label", "Hint", stepper);

            Assert.AreEqual(2, row.childCount);
            Assert.AreEqual(2, row[0].childCount, "label and hint share the column");
            Assert.AreSame(stepper, row[1]);
            Assert.AreEqual(1, MissionCheckInScreen.StepperRow("Label", null, MissionCheckInScreen.Stepper(0, 6, _ => { }))[0].childCount);
        }

        [Test]
        public void MissionHeader_NamesEachMissionOnce_AndIsLeftOutWithoutTitles()
        {
            var one = MissionCheckInScreen.MissionHeader(new[] { "A", "A" });
            Assert.AreEqual("MISSION_CHECKIN_MISSION", one.Key);
            CollectionAssert.AreEqual(new[] { "A" }, one.Titles);

            var several = MissionCheckInScreen.MissionHeader(new[] { "A", null, "B" });
            Assert.AreEqual("MISSION_CHECKIN_MISSIONS", several.Key);
            CollectionAssert.AreEqual(new[] { "A", "B" }, several.Titles, "one line per mission");

            Assert.IsNull(MissionCheckInScreen.MissionHeader(new string[] { null, "" }).Key);
        }

        [Test]
        public void Meat_LoggedBeforeTheStart_DoesNotFillTheCounter()
        {
            CheckInInputs inputs = Inputs("M.B1.2", "BREAKFAST", 8, ClientEventTypes.MealMeatConsumed);

            Assert.AreEqual(0, CheckInPlanner.Plan(inputs).MealDays[0].DayQuestions.Single().LoggedUnits);
            CollectionAssert.AreEqual(new[] { ClientEventTypes.MealMeatFree }, Answer(inputs, "M.B1.2", No).Single().flags);
        }

        [Test]
        public void Counter_IgnoresWhatWasLoggedBeforeTheEarliestStart()
        {
            CheckInInputs inputs = Inputs("M.A5.1", "BREAKFAST", 8, ClientEventTypes.FoodWasteHalfPlateSaved);
            Assert.AreEqual(0, CheckInPlanner.Plan(inputs).MealDays[0].Counters.Single().Logged);

            inputs.LoggedMeals.Add(new CheckInLoggedMeal(Now.Date.AddHours(16), "SNACK", new[] { ClientEventTypes.FoodWasteHalfPlateSaved }));
            Assert.AreEqual(1, CheckInPlanner.Plan(inputs).MealDays[0].Counters.Single().Logged);
        }

        [Test]
        public void Swap_LoggedBeforeTheStart_IsNotLocked()
        {
            CheckInInputs inputs = CheckInPlannerTests.Inputs(CheckInPlannerTests.M("M.I6.1", Start));
            string swap = MissionInteractionCatalog.Get("M.I6.1").Steps[0].Options.Single().EventType;
            inputs.LoggedSwaps.Add((Now.Date.AddHours(8), swap));

            Assert.AreEqual(0, CheckInPlanner.Plan(inputs).MealDays.Single().SwapQuestion.LoggedCount(swap));
        }
    }
}
