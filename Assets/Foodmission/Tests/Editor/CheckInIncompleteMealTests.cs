using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

using Moq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace eu.foodmission.platform.Tests
{
    /// <summary>M.A6.4 needs 3 of its 4 nutrients in every logged main meal: one logged with fewer can be completed in the check-in.</summary>
    [TestFixture]
    public class CheckInIncompleteMealTests
    {
        private const string Mission = "M.A6.4";
        private const string Protein = ClientEventTypes.NutritionProteinIncluded;
        private const string Fibre = ClientEventTypes.NutritionHighFibreMeal;
        private const string Veg = ClientEventTypes.NutritionFruitVegServingAdded;
        private const string Fat = ClientEventTypes.NutritionHealthyFatChosen;
        private static readonly DateTime Now = CheckInPlannerTests.Now;
        private static readonly DateTime Yesterday = Now.Date.AddDays(-1);

        private static CheckInLoggedMeal Meal(string id, string type, int hour, params string[] flags) =>
            new CheckInLoggedMeal(Yesterday.AddHours(hour), type, flags, null, id);

        private static CheckInInputs Inputs(params CheckInLoggedMeal[] meals)
        {
            CheckInInputs inputs = CheckInPlannerTests.Inputs(CheckInPlannerTests.M(Mission, Yesterday));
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

        private static CheckInMealDay DayOf(CheckInInputs inputs) => CheckInPlanner.Plan(inputs).MealDays.SingleOrDefault(d => d.Day == Yesterday);

        private static CheckInInputs AllMainMeals(params string[] lunchFlags) => Inputs(
            Meal("b", "BREAKFAST", 8, Protein, Fibre, Fat), Meal("l", "LUNCH", 13, lunchFlags), Meal("d", "DINNER", 20, Protein, Fibre, Veg, Fat));

        // ── Planner ───────────────────────────────────────────

        [Test]
        public void MealWithTooFewNutrients_CanBeCompleted_AndIsNotShownAsDone()
        {
            CheckInMealDay day = DayOf(Inputs(Meal("l", "LUNCH", 13, Protein, Fat), Meal("b", "BREAKFAST", 8, Protein, Fibre, Fat)));

            CheckInIncompleteMeal lunch = day.IncompleteMeals.Single();
            Assert.AreEqual("l", lunch.Meal.Id);
            CollectionAssert.AreEqual(new[] { Protein, Fat }, lunch.Recorded.Select(q => q.EventType));
            CollectionAssert.AreEqual(new[] { Fibre, Veg }, lunch.Missing.Select(q => q.EventType));
            Assert.AreEqual(3, lunch.Min);
            CollectionAssert.AreEqual(new[] { "BREAKFAST" }, day.DoneMeals.Select(m => m.MealType));
        }

        [Test]
        public void TwoMealsOfTheSameType_AreCompletedOneByOne()
        {
            CheckInMealDay day = DayOf(Inputs(Meal("l1", "LUNCH", 13), Meal("l2", "LUNCH", 14, Protein), Meal("l3", "LUNCH", 15, Protein, Fibre, Fat)));

            CollectionAssert.AreEqual(new[] { "l1", "l2" }, day.IncompleteMeals.Select(m => m.Meal.Id));
            CollectionAssert.AreEqual(new[] { "LUNCH" }, day.DoneMeals.Select(m => m.MealType));
        }

        [Test]
        public void FullyLoggedDay_IsStillAsked_WhenAMealIsIncomplete()
        {
            CheckInMealDay day = DayOf(AllMainMeals(Protein));

            Assert.IsNotNull(day);
            Assert.IsEmpty(day.OpenMealTypes);
            Assert.IsTrue(day.Pending.HasFlag(CheckInPending.Meals));
            CollectionAssert.AreEqual(new[] { Mission }, day.MealMissions.Select(m => m.Code));
            CollectionAssert.AreEqual(new[] { "MISSION_HINT_NUTRIENT_DENSE_MEALS" }, day.HintKeys);
            Assert.IsNull(DayOf(AllMainMeals(Protein, Fibre, Veg)), "every meal counts");
        }

        [Test]
        public void NutrientsToldWithAnEvent_AreRecorded()
        {
            CheckInInputs inputs = AllMainMeals(Protein);
            inputs.MealsFlaggedByEvent[Fibre] = new HashSet<string> { "l" };
            CollectionAssert.AreEqual(new[] { Protein, Fibre }, DayOf(inputs).IncompleteMeals.Single().Recorded.Select(q => q.EventType));

            inputs.MealsFlaggedByEvent[Veg] = new HashSet<string> { "l" };
            Assert.IsNull(DayOf(inputs));
        }

        [Test]
        public void DoneMeal_ShowsNutrientsToldWithAnEvent()
        {
            CheckInInputs inputs = Inputs(Meal("l", "LUNCH", 13, Protein, Fibre));
            inputs.MealsFlaggedByEvent[Fat] = new HashSet<string> { "l" };

            CollectionAssert.AreEqual(new[] { Protein, Fibre, Fat }, DayOf(inputs).DoneMeals.Single().Marked.Select(q => q.EventType));
        }

        [Test]
        public void MealsThatDontCount_AreNotAsked()
        {
            CheckInInputs inputs = CheckInPlannerTests.Inputs(CheckInPlannerTests.M(Mission, Yesterday.AddHours(10)));
            inputs.LoggedMeals.Add(Meal("early", "BREAKFAST", 8));
            inputs.LoggedMeals.Add(Meal(null, "LUNCH", 13));
            inputs.LoggedMeals.Add(Meal("s", "SNACK", 17));
            inputs.LoggedMealTypes[Yesterday] = new HashSet<string> { "BREAKFAST", "LUNCH", "SNACK" };

            Assert.IsEmpty(DayOf(inputs).IncompleteMeals);
        }

        [Test]
        public void AnsweredDay_IsNotPending_ButTheMealCanStillBeCompleted()
        {
            CheckInInputs inputs = AllMainMeals(Protein);
            inputs.DecidedDays[Mission] = new HashSet<DateTime> { Yesterday };

            Assert.IsTrue(DayOf(inputs).IsDecided);
            Assert.AreEqual(1, DayOf(inputs).IncompleteMeals.Count);
        }

        [Test]
        public void MissionsWithoutAMinimum_HaveNoIncompleteMeals()
        {
            CheckInInputs inputs = CheckInPlannerTests.Inputs(CheckInPlannerTests.M("M.B1.1", Yesterday));
            inputs.LoggedMeals.Add(Meal("l", "LUNCH", 13));
            inputs.LoggedMealTypes[Yesterday] = new HashSet<string> { "LUNCH" };

            Assert.IsEmpty(DayOf(inputs).IncompleteMeals);
        }

        // ── Answers ───────────────────────────────────────────

        private static (CheckInPlan Plan, CheckInAnswers Answers, int Day) Answer(CheckInInputs inputs, string mealLogId, params string[] told)
        {
            CheckInPlan plan = CheckInPlanner.Plan(inputs);
            CheckInAnswers answers = CheckInAnswers.For(plan);
            int day = plan.MealDays.FindIndex(d => d.Day == Yesterday);
            answers.MealDays[day].LoggedMeals[mealLogId] = new HashSet<string>(told);
            return (plan, answers, day);
        }

        [Test]
        public void Told_SendsOneEventPerNutrient_ForThatMeal_AndLogsNoOther()
        {
            var (plan, answers, _) = Answer(AllMainMeals(Protein), "l", Veg, Fibre, Protein);

            List<PendingReportItem> items = CheckInBuilder.Build(plan, answers, "r1", Now);

            Assert.IsTrue(items.All(i => i.MealLog == null));
            CollectionAssert.AreEqual(new[] { Fibre, Veg }, items.Select(i => i.Event.eventType), "the recorded one isn't sent again");
            CreateClientEventRequest first = items[0].Event;
            Assert.AreEqual("l", (string)JObject.FromObject(first.metadata)["mealLogId"]);
            Assert.AreEqual("LUNCH", (string)JObject.FromObject(first.metadata)["mealType"]);
            Assert.AreEqual(Yesterday.AddHours(13).ToUniversalTime().ToString("o"), first.createdAt);
            Assert.AreEqual("meal-flag:" + Fibre + ":l", first.idempotencyKey);
        }

        [Test]
        public void Day_IsAnswered_WhenEveryIncompleteMealIs()
        {
            CheckInInputs inputs = Inputs(Meal("b", "BREAKFAST", 8), Meal("l", "LUNCH", 13));
            var (plan, answers, day) = Answer(inputs, "b", Protein);
            Assert.IsFalse(CheckInDayRules.IsDayAnswered(plan, answers, day));

            answers.MealDays[day].Meals["DINNER"] = new HashSet<string> { Protein };
            Assert.IsFalse(CheckInDayRules.IsDayAnswered(plan, answers, day), "a new meal says nothing about the logged lunch");

            answers.MealDays[day].LoggedMeals["l"] = new HashSet<string>();
            Assert.IsTrue(CheckInDayRules.IsDayAnswered(plan, answers, day), "nothing to add is an answer");
        }

        [Test]
        public void Summary_ListsWhatIsAddedToTheMeal()
        {
            var (plan, answers, _) = Answer(AllMainMeals(Protein), "l", Fibre, Veg);

            CheckInSummaryRow row = CheckInSummary.Build(plan, answers).Single().Sections.Single().Rows.Single();
            Assert.AreEqual("TYPE_LUNCH", row.LabelKey);
            CollectionAssert.AreEqual(new[] { MealFlagLabels.KeyFor(Fibre), MealFlagLabels.KeyFor(Veg) }, row.DetailKeys);

            var (samePlan, nothing, _) = Answer(AllMainMeals(Protein), "l");
            Assert.IsEmpty(CheckInSummary.Build(samePlan, nothing));
        }

        [Test]
        public void Hint_WarnsWhenTheAnswerLeavesTheMealShort()
        {
            var (plan, answers, day) = Answer(AllMainMeals(Protein), "l", Fibre);
            CheckInIncompleteMeal lunch = plan.MealDays[day].IncompleteMeals.Single();
            CheckInMealDayAnswer answer = answers.MealDays[day];

            Assert.IsNull(MealStepHints.ForIncompleteMeal(lunch, new CheckInMealDayAnswer()), "not answered yet");
            Assert.IsNull(MealStepHints.ForIncompleteMeal(lunch, answer), "still marking");
            answer.LoggedMeals["l"].Clear();
            Assert.AreEqual("MISSION_HINT_DAY_MEALS_LOGGED_NO", MealStepHints.ForIncompleteMeal(lunch, answer));
        }

        // ── Screen model ──────────────────────────────────────

        private static async Task<(MissionCheckInViewModel Vm, Mock<ICheckInService> Service)> LoadAsync(CheckInInputs inputs)
        {
            var service = new Mock<ICheckInService>();
            service.Setup(c => c.LoadPlanAsync()).ReturnsAsync((CheckInPlanner.Plan(inputs), (ApiErrorResponse)null));
            var store = new TestStoreService();
            store.SetAppState(new AppState { userId = "u1", userCurrentQuestId = "q1" });
            var vm = new MissionCheckInViewModel(store, service.Object, new Mock<IMissionEventEmitter>().Object, new Mock<IMissionService>().Object) { Clock = () => Now };
            await vm.LoadAsync();
            return (vm, service);
        }

        [Test]
        public async Task ViewModel_TellsNutrients_OrNothingToAdd_NeverBoth()
        {
            var (vm, _) = await LoadAsync(AllMainMeals(Protein));
            int step = vm.Plan.StepOfDay(Yesterday);
            Dictionary<string, HashSet<string>> told = vm.Answers.MealDays[vm.ItemIndexOf(step)].LoggedMeals;

            vm.ToggleLoggedMealEvent(step, "l", Protein);
            Assert.IsFalse(told.ContainsKey("l"), "already recorded");
            vm.ToggleLoggedMealEvent(step, "l", Fibre);
            CollectionAssert.AreEqual(new[] { Fibre }, told["l"]);
            Assert.IsTrue(vm.HasUnsentAnswers);
            vm.ToggleLoggedMealEvent(step, "l", Fibre);
            Assert.IsFalse(told.ContainsKey("l"), "unmarking the last one is no answer");

            vm.ToggleLoggedMealNothingToAdd(step, "l");
            Assert.IsEmpty(told["l"]);
            Assert.IsTrue(vm.HasUnsentAnswers, "the day is answered");
            vm.ToggleLoggedMealEvent(step, "l", Veg);
            CollectionAssert.AreEqual(new[] { Veg }, told["l"]);
            vm.ToggleLoggedMealNothingToAdd(step, "l");
            Assert.IsEmpty(told["l"]);
            vm.ToggleLoggedMealNothingToAdd(step, "l");
            Assert.IsFalse(told.ContainsKey("l"));
            Assert.IsFalse(vm.HasUnsentAnswers);
            vm.Dispose();
        }

        [Test]
        public async Task ViewModel_AnsweredDay_CanBeOpenedToCompleteTheMeal()
        {
            CheckInInputs inputs = AllMainMeals(Protein);
            inputs.NowLocal = Yesterday.AddHours(22);
            inputs.DecidedDays[Mission] = new HashSet<DateTime> { Yesterday };
            var (vm, _) = await LoadAsync(inputs);

            Assert.IsTrue(vm.IsUpToDate);
            Assert.IsTrue(vm.CanChangeAnswers);
            vm.Dispose();
        }
    }
}
