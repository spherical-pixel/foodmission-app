using System;
using System.Collections.Generic;
using System.Linq;

using NUnit.Framework;

namespace eu.foodmission.platform.Tests
{
    /// <summary>Counters per day: "In how many meals did this happen?" (spec 2026-12-10 §4.1).</summary>
    [TestFixture]
    public class CheckInCounterTests
    {
        private const string Half = ClientEventTypes.FoodWasteHalfPlateSaved;
        private const string Full = ClientEventTypes.FoodWasteFullPlateSaved;
        private const string Expired = ClientEventTypes.FoodWasteExpiredConsumed;

        private static readonly DateTime Now = CheckInPlannerTests.Now;

        private static CheckInInputs Inputs(params CheckInMission[] missions) => CheckInPlannerTests.Inputs(missions);

        private static CheckInMission M(string code, DateTime? start = null) => CheckInPlannerTests.M(code, start);

        private static void LogFlags(CheckInInputs inputs, DateTime day, string flag, int times)
        {
            for (int i = 0; i < times; i++)
            {
                inputs.LoggedMeals.Add(new CheckInLoggedMeal(day.AddHours(12), "OTHER", new[] { flag }));
            }
        }

        private static List<CreateMealLogRequest> Logs(CheckInPlan plan, CheckInAnswers answers) =>
            CheckInBuilder.Build(plan, answers, "r1", Now).Select(i => i.MealLog).ToList();

        [Test]
        public void Build_SharesLogs_UpToTheLargestCount()
        {
            var plan = CheckInPlanner.Plan(Inputs(M("M.A5.1", Now.Date), M("M.A5.2", Now.Date)));
            var answers = CheckInAnswers.For(plan);
            answers.MealDays[0].Counters[Half] = 2;
            answers.MealDays[0].Counters[Full] = 1;

            List<CreateMealLogRequest> logs = Logs(plan, answers);

            Assert.AreEqual(2, logs.Count);
            Assert.IsTrue(logs.All(l => l.typeOfMeal == "OTHER"));
            CollectionAssert.AreEquivalent(new[] { Half, Full }, logs[0].flags);
            CollectionAssert.AreEqual(new[] { Half }, logs[1].flags);
        }

        [Test]
        public void ByMissions_SharedCounter_IsApartFromTheOnesOfASingleMission()
        {
            CheckInMealDay day = CheckInPlanner.Plan(Inputs(M("M.B5.1", Now.Date), M("M.B5.5", Now.Date))).MealDays.Single();

            var groups = CheckInCounterRules.ByMissions(day.Counters);

            Assert.AreEqual(2, groups.Count);
            CollectionAssert.AreEqual(new[] { Half }, groups[0].Select(c => c.EventType).ToArray());
            CollectionAssert.AreEqual(new[] { "M.B5.1", "M.B5.5" }, groups[0][0].Missions.Select(m => m.Code).ToArray());
            CollectionAssert.AreEqual(new[] { Full, Expired }, groups[1].Select(c => c.EventType).ToArray());
            CollectionAssert.AreEqual(new[] { "M.B5.5" }, groups[1][0].Missions.Select(m => m.Code).ToArray());
        }

        [Test]
        public void ByMissions_OneMission_IsOneGroup()
        {
            CheckInMealDay day = CheckInPlanner.Plan(Inputs(M("M.A1.2", Now.Date))).MealDays.Single();

            Assert.AreEqual(2, day.Counters.Count);
            Assert.AreEqual(1, CheckInCounterRules.ByMissions(day.Counters).Count);
        }

        [Test]
        public void Rows_FollowTheMissions_WithTheirLabelsAndHints()
        {
            CheckInMealDay day = CheckInPlanner.Plan(Inputs(M("M.A5.3", Now.Date), M("M.I5.2", Now.Date), M("M.I5.5", Now.Date))).MealDays.Single();

            CollectionAssert.AreEqual(new[] { Expired, Full }, day.Counters.Select(c => c.EventType).ToArray(), "one row per flag");
            CheckInCounter full = day.Counters[1];
            Assert.AreEqual("EVENTS_FULL_PLATE_SAVED", full.LabelKey);
            Assert.AreEqual("MISSION_HINT_FULL_PLATE_SAVED", full.HintKey);
            CollectionAssert.AreEqual(new[] { "M.I5.2", "M.I5.5" }, full.Missions.Select(m => m.Code).ToArray());
            Assert.IsNull(day.Counters[0].HintKey);
            Assert.IsEmpty(day.OpenMealTypes, "nothing is asked per meal");
        }

        [TestCase(2, 4)]
        [TestCase(6, 0)]
        public void Counter_StartsAtLogged_AndCapsAtSix(int logged, int max)
        {
            CheckInInputs inputs = Inputs(M("M.A5.1", Now.Date), M("M.A5.2", Now.Date));
            LogFlags(inputs, Now.Date, Half, logged);

            CheckInCounter half = CheckInPlanner.Plan(inputs).MealDays.Single().Counters.Single(c => c.EventType == Half);

            Assert.AreEqual(logged, half.Logged);
            Assert.AreEqual(max, half.Max);
        }

        [Test]
        public void Counter_LoggedOverTheCap_HasNoRoomLeft()
        {
            CheckInInputs inputs = Inputs(M("M.A5.1", Now.Date), M("M.A5.2", Now.Date));
            LogFlags(inputs, Now.Date, Half, 7);

            Assert.AreEqual(0, CheckInPlanner.Plan(inputs).MealDays.Single().Counters.Single(c => c.EventType == Half).Max);
        }

        [Test]
        public void EveryCounterFull_AsksNothing()
        {
            CheckInInputs inputs = Inputs(M("M.A5.1", Now.Date));
            LogFlags(inputs, Now.Date, Half, 6);

            Assert.IsTrue(CheckInPlanner.Plan(inputs).IsEmpty);
        }

        [Test]
        public void PastDay_WithThreeMainMeals_IsDecided_ButKeepsItsCounters()
        {
            DateTime yesterday = Now.Date.AddDays(-1);
            CheckInInputs inputs = Inputs(M("M.A5.1", yesterday));
            inputs.LoggedMealTypes[yesterday] = new HashSet<string> { "BREAKFAST", "LUNCH", "DINNER" };
            inputs.LoggedMealTypes[Now.Date] = new HashSet<string> { "BREAKFAST", "LUNCH", "DINNER" };

            CheckInPlan plan = CheckInPlanner.Plan(inputs);

            CheckInMealDay past = plan.MealDays.Single(d => d.Day == yesterday);
            Assert.AreEqual(1, past.Counters.Count);
            Assert.IsTrue(past.IsDecided);
            Assert.AreEqual(0, plan.PastDayCount);
            Assert.IsFalse(plan.MealDays.Single(d => d.Day == Now.Date).IsDecided, "today more can still be told");

            inputs.Missions.Add(M("M.B6.2", yesterday));
            Assert.IsFalse(CheckInPlanner.Plan(inputs).MealDays.Single(d => d.Day == yesterday).IsDecided, "another question is still open");
        }

        [Test]
        public void B55_NextToPlateCounters_JoinsThem()
        {
            CheckInMealDay day = CheckInPlanner.Plan(Inputs(M("M.B5.1", Now.Date), M("M.B5.2", Now.Date), M("M.B5.5", Now.Date))).MealDays.Single();

            Assert.IsEmpty(day.DayQuestions);
            CollectionAssert.AreEquivalent(new[] { Half, Full, Expired }, day.Counters.Select(c => c.EventType).ToArray());
            Assert.IsTrue(day.Counters.All(c => c.Missions.Any(m => m.Code == "M.B5.5")));
        }

        [Test]
        public void B55_Alone_KeepsItsDayQuestion()
        {
            CheckInMealDay day = CheckInPlanner.Plan(Inputs(M("M.B5.5", Now.Date))).MealDays.Single();

            Assert.AreEqual("M.B5.5", day.DayQuestions.Single().MissionCode);
            Assert.IsEmpty(day.Counters);
        }

        [Test]
        public void NothingToAdd_SendsNothing()
        {
            var plan = CheckInPlanner.Plan(Inputs(M("M.A5.1", Now.Date)));
            var answers = CheckInAnswers.For(plan);
            answers.MealDays[0].NothingToAdd = true;

            Assert.IsEmpty(Logs(plan, answers));
        }

        [Test]
        public void IsAnswered_WhenAnyCounterMoved_OrNothingToAdd()
        {
            var plan = CheckInPlanner.Plan(Inputs(M("M.A5.1", Now.Date), M("M.A5.2", Now.Date)));
            var answers = CheckInAnswers.For(plan);
            CheckInMealDayAnswer answer = answers.MealDays[0];
            Assert.IsFalse(CheckInCounterRules.IsAnswered(plan, answers, 0));

            answer.Counters[Half] = 1;
            Assert.IsTrue(CheckInCounterRules.IsAnswered(plan, answers, 0));

            answer.Counters.Clear();
            answer.NothingToAdd = true;
            Assert.IsTrue(CheckInCounterRules.IsAnswered(plan, answers, 0));
        }

        [Test]
        public void Build_NeverSendsMoreThanTheRoomLeft()
        {
            CheckInInputs inputs = Inputs(M("M.A5.1", Now.Date));
            LogFlags(inputs, Now.Date, Half, 4);
            var plan = CheckInPlanner.Plan(inputs);
            var answers = CheckInAnswers.For(plan);
            answers.MealDays[0].Counters[Half] = 5;

            Assert.AreEqual(2, Logs(plan, answers).Count);
        }

        [Test]
        public void MissionStartedThisAfternoon_LogsAreNotDatedBeforeItsStart()
        {
            DateTime start = Now.AddHours(-1);
            var plan = CheckInPlanner.Plan(Inputs(M("M.A5.1", Now.Date), M("M.A5.2", start)));
            var answers = CheckInAnswers.For(plan);
            answers.MealDays[0].Counters[Half] = 1;
            answers.MealDays[0].Counters[Full] = 1;

            Assert.AreEqual(start.ToUniversalTime().ToString("o"), Logs(plan, answers).Single().timestamp);
        }

        [Test]
        public void AllMealsFlag_IsOnEveryLogOfTheDay()
        {
            var plan = CheckInPlanner.Plan(Inputs(M("M.A6.3", Now.Date), M("M.A1.3", Now.Date)));
            var answers = CheckInAnswers.For(plan);
            answers.MealDays[0].DayAnswers["M.A6.3"] = 0;
            answers.MealDays[0].Counters[ClientEventTypes.MealLegumeConsumed] = 2;

            List<CreateMealLogRequest> logs = Logs(plan, answers);

            Assert.AreEqual(2, logs.Count);
            Assert.IsTrue(logs.All(l => l.flags.Contains(ClientEventTypes.NutritionAddedSugarAvoided)));
        }

        [Test]
        public void CounterLogs_NeverInferMeatFree()
        {
            var plan = CheckInPlanner.Plan(Inputs(M("M.A1.2", Now.Date)));
            var answers = CheckInAnswers.For(plan);
            answers.MealDays[0].Counters[ClientEventTypes.MealPlantProteinConsumed] = 1;

            CollectionAssert.AreEqual(new[] { ClientEventTypes.MealPlantProteinConsumed }, Logs(plan, answers).Single().flags);
        }

        [Test]
        public void PlantProtein_AsksItsOwnFlag_WithAHint()
        {
            CheckInCounter plant = CheckInPlanner.Plan(Inputs(M("M.A1.2", Now.Date))).MealDays.Single().Counters[0];

            Assert.AreEqual(ClientEventTypes.MealPlantProteinConsumed, plant.EventType);
            Assert.AreEqual("EVENTS_PLANT_PROTEIN_CONSUMED", plant.LabelKey);
            Assert.AreEqual("MISSION_HINT_PLANT_PROTEIN", plant.HintKey);
        }

        [Test]
        public void PlantProtein_CountsLegumeMeals_AsTheBackendDoes()
        {
            CheckInInputs inputs = Inputs(M("M.A1.2", Now.Date), M("M.A1.3", Now.Date));
            LogFlags(inputs, Now.Date, ClientEventTypes.MealLegumeConsumed, 2);
            inputs.LoggedMeals.Add(new CheckInLoggedMeal(Now.Date.AddHours(20), "DINNER",
                new[] { ClientEventTypes.MealLegumeConsumed, ClientEventTypes.MealPlantProteinConsumed }));

            IReadOnlyList<CheckInCounter> counters = CheckInPlanner.Plan(inputs).MealDays.Single().Counters;

            Assert.AreEqual(3, counters.Single(c => c.EventType == ClientEventTypes.MealPlantProteinConsumed).Logged, "a meal with both counts once");
            Assert.AreEqual(3, counters.Single(c => c.EventType == ClientEventTypes.MealLegumeConsumed).Logged);
        }

        [Test]
        public void Counters_MakeTheDayWaiting_OnlyWithoutLogs()
        {
            DateTime yesterday = Now.Date.AddDays(-1);
            CheckInInputs inputs = Inputs(M("M.A5.1", yesterday));
            CheckInPlan plan = CheckInPlanner.Plan(inputs);
            Assert.AreEqual(1, plan.PendingPastDays(Now));
            Assert.AreEqual("M.A5.1", plan.WaitingMissions(Now).Single().Code);

            inputs.LoggedMealTypes[yesterday] = new HashSet<string> { "LUNCH" };
            plan = CheckInPlanner.Plan(inputs);
            Assert.AreEqual(0, plan.PendingPastDays(Now));
            Assert.IsEmpty(plan.WaitingMissions(Now));
        }

        [Test]
        public void MissingRequired_WhenACounterSendsSomething()
        {
            var plan = CheckInPlanner.Plan(Inputs(M("M.A6.3", Now.Date), M("M.A1.3", Now.Date)));
            var answers = CheckInAnswers.For(plan);
            Assert.IsEmpty(CheckInDayRules.MissingRequired(plan, answers, 0));

            answers.MealDays[0].Counters[ClientEventTypes.MealLegumeConsumed] = 1;

            Assert.AreEqual("M.A6.3", CheckInDayRules.MissingRequired(plan, answers, 0).Single().MissionCode);
        }
    }
}
