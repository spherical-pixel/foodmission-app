using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

using Unity.AppUI.MVVM;

using UnityEngine;

namespace eu.foodmission.platform
{
    /// <summary>Nutri check-in (spec §3.9): meal days, day events, mission steps, summary.</summary>
    [ObservableObject]
    public partial class MissionCheckInViewModel : StepFlowViewModelBase
    {
        private const string MealDayPromptKey = "MISSION_CHECKIN_Q_MEALS";
        // The day label is "Today" on its own (chips, summary): in a sentence today needs its own phrasing
        private const string MealTodayPromptKey = "MISSION_CHECKIN_Q_MEALS_TODAY";
        private const string DayPromptKey = "MISSION_CHECKIN_Q_DAY";
        private const string CatchUpPromptKey = "MISSION_CHECKIN_CATCH_UP_Q";
        private const string SummaryPromptKey = "MISSION_REPORT_SUMMARY_TITLE";
        private const string EmptySummaryPromptKey = "MISSION_CHECKIN_SUMMARY_EMPTY";
        private const string ThanksPromptKey = "MISSION_CHECKIN_RESULT";

        private readonly ICheckInService _checkInService;
        private readonly IMissionEventEmitter _emitter;
        private readonly IMissionService _missionService;

        private List<PendingReportItem> _pendingItems;
        private string _reportId = string.Empty;

        [ObservableProperty]
        private bool _isLoading;

        [ObservableProperty]
        private bool _isSubmitting;

        [ObservableProperty]
        private bool _isLoadingInfo;

        [ObservableProperty]
        private bool _isUpToDate;

        public Func<DateTime> Clock { get; set; } = () => DateTime.Now;
        public CheckInPlan Plan { get; private set; } = CheckInPlan.Empty;

        /// <summary>Nutri's text for the current step. Read from the step, so it is already right when the step change is notified.</summary>
        public string NutriPromptKey => PromptKeyFor(CurrentStepIndex);
        public CheckInAnswers Answers { get; private set; } = CheckInAnswers.For(CheckInPlan.Empty);
        public int SummaryStepIndex => Plan.StepCount;
        public bool HasPartialSend => _pendingItems != null && _pendingItems.Any(i => i.Sent);

        /// <summary>Nothing was marked: the summary says so and completing only closes the check-in.</summary>
        public bool IsSummaryEmpty => _outcome == null && CurrentItems().Count == 0;

        /// <summary>Leaving now would lose answers that were not sent (closing asks for confirmation).</summary>
        public bool HasUnsentAnswers => _outcome == null && (CurrentItems().Any(i => !i.Sent) || AnsweredDays().Count > 0);

        /// <summary>Up to date, but with day pages that can still be raised (<see cref="OpenAnswers"/>).</summary>
        public bool CanChangeAnswers => IsUpToDate && Plan.MealDays.Any(CanRaise);

        private static bool CanRaise(CheckInMealDay day) =>
            day.AsksMeals || day.Counters.Count > 0 || day.SwapQuestion != null || day.DayQuestions.Any(q => !q.IsLost);

        /// <summary>The plan could not be loaded: the screen leaves after showing the error.</summary>
        public bool LoadFailed { get; private set; }

        // Moment the plan was built: answers are sent as planned even if the day changes before sending
        private DateTime _planNowLocal;
        private CheckInOutcome _outcome;
        // "Not now" on the catch-up step: Back from the summary returns to it
        private bool _catchUpSkipped;
        // The strip can jump over week steps: they are still asked before the summary
        private readonly HashSet<int> _enteredSteps = new HashSet<int>();
        // Day pages the user tried to leave with an answer missing, until it is given
        private readonly HashSet<int> _highlightedSteps = new HashSet<int>();
        // Meal rows of the day pages: folded ones, and what an unmarked one had
        private readonly HashSet<(int Step, string MealType)> _collapsedMeals = new HashSet<(int, string)>();
        private readonly Dictionary<(int Step, string MealType), HashSet<string>> _unmarkedMeals = new Dictionary<(int, string), HashSet<string>>();

        public event Action<CheckInOutcome> CheckInCompleted;

        /// <summary>A mission's goal and progress were asked for (<see cref="ShowMissionInfoAsync"/>) and are ready to show.</summary>
        public event Action<CheckInMissionInfo> MissionInfoReady;

        /// <summary>Completed with nothing to send: the screen just closes.</summary>
        public event Action CheckInDismissed;

        public MissionCheckInViewModel(
            IStoreService storeService,
            ICheckInService checkInService,
            IMissionEventEmitter emitter,
            IMissionService missionService) : base(storeService)
        {
            _checkInService = checkInService;
            _emitter = emitter;
            _missionService = missionService;
        }

        public async Task LoadAsync()
        {
            IsLoading = true;
            ErrorDetail = null;
            LoadFailed = false;
            _outcome = null;
            _catchUpSkipped = false;
            _planNowLocal = Clock();
            try
            {
                var (plan, error) = await _checkInService.LoadPlanAsync();
                if (error != null)
                {
                    LoadFailed = true;
                    ErrorDetail = error;
                    return;
                }

                Plan = plan ?? CheckInPlan.Empty;
                if (Plan.NowLocal != default)
                {
                    _planNowLocal = Plan.NowLocal;
                }
                Answers = CheckInAnswers.For(Plan);
                int first = Plan.FirstOpenStep;
                IsUpToDate = first < 0;
                _reportId = Guid.NewGuid().ToString("N");
                _pendingItems = null;
                StepCount = GetStepCount();
                CurrentStepIndex = Math.Max(0, first);
                _enteredSteps.Clear();
                _highlightedSteps.Clear();
                _collapsedMeals.Clear();
                _unmarkedMeals.Clear();
                _enteredSteps.Add(CurrentStepIndex);
                OnPropertyChanged(nameof(NutriPromptKey));
                RefreshStepState();
                RequestRebuildSteps();
            }
            catch (Exception ex)
            {
                Debug.LogError($"[MissionCheckInViewModel] LoadAsync error: {ex.Message}");
                LoadFailed = true;
                ErrorDetail = new ApiErrorResponse { message = ex.Message };
            }
            finally
            {
                IsLoading = false;
            }
        }

        /// <summary>Up to date: opens today's page, or the most recent day with one, to add to what was told.</summary>
        public void OpenAnswers()
        {
            if (!CanChangeAnswers)
            {
                return;
            }
            IsUpToDate = false;
            // Day pages are sorted most recent first
            CurrentStepIndex = Plan.StepOfDay(Plan.MealDays.First(CanRaise).Day);
            OnPropertyChanged(nameof(NutriPromptKey));
            RefreshStepState();
            RequestRebuildSteps();
        }

        /// <summary>Nothing is left to ask about this day: told before, told now, or no page for it.</summary>
        public bool IsDayAnswered(DateTime day)
        {
            int index = Plan.MealDays.FindIndex(d => d.Day == day.Date);
            return index < 0 || CheckInDayRules.IsDayAnswered(Plan, Answers, index);
        }

        /// <summary>Past days still to be told about, given the answers of this check-in.</summary>
        public int PastDaysLeft => Plan.MealDays.Count(d => d.Day < Plan.Today && !d.IsDecided && !IsDayAnswered(d.Day));

        public CheckInStepKind KindOf(int stepIndex) =>
            stepIndex >= 0 && stepIndex < Plan.StepCount ? Plan.Steps[stepIndex].Kind : CheckInStepKind.Summary;

        /// <summary>Index of the step's item in the plan's list of its kind (MealDays, MissionSteps); -1 for the summary.</summary>
        public int ItemIndexOf(int stepIndex) => stepIndex >= 0 && stepIndex < Plan.StepCount ? Plan.Steps[stepIndex].Index : -1;

        /// <summary>The step asks about products: the search finds them, and their detail also reports for the mission.</summary>
        public bool CanFindProduct(int stepIndex) => KindOf(stepIndex) == CheckInStepKind.MissionStep &&
            ProductMissionPlanner.IdFieldOf(Plan.MissionSteps[ItemIndexOf(stepIndex)].Step) != null;

        public void OpenProductSearch() => RaiseNavigationRequested(MissionInteractionCatalog.FindProduct.Action);

        public bool IsStepValid(int stepIndex) => ValidateStep(stepIndex);

        public IReadOnlyList<CheckInSummaryGroup> BuildSummary() => CheckInSummary.Build(Plan, Answers);

        // ── Mutators ──────────────────────────────────────────

        public void ToggleMeal(int stepIndex, string mealType)
        {
            if (!CanEdit(stepIndex, CheckInStepKind.MealDay) || !Plan.MealDays[ItemIndexOf(stepIndex)].OpenMealTypes.Contains(mealType))
            {
                return;
            }

            Dictionary<string, HashSet<string>> meals = Answers.MealDays[ItemIndexOf(stepIndex)].Meals;
            if (meals.TryGetValue(mealType, out HashSet<string> told))
            {
                _unmarkedMeals[(stepIndex, mealType)] = told;
                meals.Remove(mealType);
            }
            else
            {
                // Unmarked by mistake: it comes back with what it had
                meals[mealType] = _unmarkedMeals.TryGetValue((stepIndex, mealType), out HashSet<string> before) ? before : new HashSet<string>();
            }
            _collapsedMeals.Remove((stepIndex, mealType));
            Changed();
        }

        /// <summary>Next was pressed with an answer missing on this day page: the screen takes the user to it.</summary>
        public event Action<int> AnswerMissing;

        /// <summary>The page's missing answers stand out: the user tried to go on, or left the page, without them.</summary>
        public bool IsMissingHighlighted(int stepIndex) => _highlightedSteps.Contains(stepIndex);

        public bool IsMealCollapsed(int stepIndex, string mealType) => _collapsedMeals.Contains((stepIndex, mealType));

        /// <summary>Folds or unfolds what a chosen meal had; its answers don't change.</summary>
        public void ToggleMealCollapsed(int stepIndex, string mealType)
        {
            if (KindOf(stepIndex) == CheckInStepKind.MealDay && Answers.MealDays[ItemIndexOf(stepIndex)].Meals.ContainsKey(mealType) &&
                !_collapsedMeals.Remove((stepIndex, mealType)))
            {
                _collapsedMeals.Add((stepIndex, mealType));
            }
        }

        public void ToggleMealEvent(int stepIndex, string mealType, string eventType)
        {
            if (!CanEdit(stepIndex, CheckInStepKind.MealDay) ||
                !Answers.MealDays[ItemIndexOf(stepIndex)].Meals.TryGetValue(mealType, out HashSet<string> checkedEvents) ||
                !Plan.MealDays[ItemIndexOf(stepIndex)].QuestionsFor(mealType).Any(q => q.EventType == eventType))
            {
                return;
            }

            if (!checkedEvents.Remove(eventType))
            {
                checkedEvents.Add(eventType);
                if (eventType == ClientEventTypes.MealMeatFree || eventType == ClientEventTypes.MealVegan)
                {
                    checkedEvents.Remove(ClientEventTypes.MealMeatConsumed);
                    checkedEvents.RemoveWhere(MeatSwaps.EndsInMeat);
                }
                else if (eventType == ClientEventTypes.MealMeatConsumed)
                {
                    checkedEvents.Remove(ClientEventTypes.MealMeatFree);
                }
                else if (MeatSwaps.EndsInMeat(eventType))
                {
                    // Beef → chicken is still meat: the meal had meat
                    checkedEvents.Remove(ClientEventTypes.MealMeatFree);
                    checkedEvents.Remove(ClientEventTypes.MealVegan);
                    if (Plan.MealDays[ItemIndexOf(stepIndex)].QuestionsFor(mealType).Any(q => q.EventType == ClientEventTypes.MealMeatConsumed))
                    {
                        checkedEvents.Add(ClientEventTypes.MealMeatConsumed);
                    }
                }
            }
            Changed();
        }

        /// <summary>Tells or untells something an incomplete logged meal had.</summary>
        public void ToggleLoggedMealEvent(int stepIndex, string mealLogId, string eventType)
        {
            if (!CanEdit(stepIndex, CheckInStepKind.MealDay) ||
                IncompleteMeal(stepIndex, mealLogId)?.Missing.Any(q => q.EventType == eventType) != true)
            {
                return;
            }

            Dictionary<string, HashSet<string>> meals = Answers.MealDays[ItemIndexOf(stepIndex)].LoggedMeals;
            if (!meals.TryGetValue(mealLogId, out HashSet<string> told))
            {
                told = new HashSet<string>();
                meals[mealLogId] = told;
            }
            if (!told.Add(eventType))
            {
                told.Remove(eventType);
                if (told.Count == 0)
                {
                    // Empty would mean "Nothing to add"
                    meals.Remove(mealLogId);
                }
            }
            Changed();
        }

        /// <summary>"Nothing to add" for an incomplete logged meal: answered, and nothing is sent for it.</summary>
        public void ToggleLoggedMealNothingToAdd(int stepIndex, string mealLogId)
        {
            if (!CanEdit(stepIndex, CheckInStepKind.MealDay) || IncompleteMeal(stepIndex, mealLogId) == null)
            {
                return;
            }

            Dictionary<string, HashSet<string>> meals = Answers.MealDays[ItemIndexOf(stepIndex)].LoggedMeals;
            if (meals.TryGetValue(mealLogId, out HashSet<string> told) && told.Count == 0)
            {
                meals.Remove(mealLogId);
            }
            else
            {
                meals[mealLogId] = new HashSet<string>();
            }
            Changed();
        }

        private CheckInIncompleteMeal IncompleteMeal(int stepIndex, string mealLogId) =>
            Plan.MealDays[ItemIndexOf(stepIndex)].IncompleteMeals.FirstOrDefault(m => m.Meal.Id == mealLogId);

        /// <summary>Chooses an option of a day question; the same option again unsets it.</summary>
        public void SetDayAnswer(int stepIndex, string missionCode, int optionIndex)
        {
            if (!CanEdit(stepIndex, CheckInStepKind.MealDay))
            {
                return;
            }

            CheckInDayQuestion question = VisibleDayQuestions(stepIndex)
                .FirstOrDefault(q => string.Equals(q.MissionCode, missionCode, StringComparison.OrdinalIgnoreCase));
            if (question == null || question.IsLost || optionIndex < 0 || optionIndex >= question.Step.Options.Count)
            {
                return;
            }

            CheckInMealDayAnswer answer = Answers.MealDays[ItemIndexOf(stepIndex)];
            CheckInDayQuestion counted = CountedQuestion(stepIndex, question.Step.PromptKey);
            if (counted != null && counted.LoggedUnits > 0)
            {
                // Already "Yes" from the day's logs: only its counter and "Nothing to add" answer it
                return;
            }

            bool unset = answer.DayAnswers.TryGetValue(question.MissionCode, out int current) && current == optionIndex;
            SetSharedAnswer(stepIndex, question.Step.PromptKey, unset ? (int?)null : optionIndex);
            if (counted != null)
            {
                if (!unset && optionIndex == counted.Step.DayQuestion.CountedOption)
                {
                    answer.Counters[counted.CountedFlag] = CheckInDayRules.ClampUnits(counted, 1);
                }
                else
                {
                    answer.Counters.Remove(counted.CountedFlag);
                }
            }
            if (!unset && question.Step.Options[optionIndex].EventType == ClientEventTypes.MealMeatFree)
            {
                foreach (string swap in answer.Swaps.Keys.Where(MeatSwaps.EndsInMeat).ToList())
                {
                    answer.Swaps.Remove(swap);
                }
            }
            // Answers on later days may no longer be needed
            CheckInDayRules.ClearHidden(Plan, Answers);
            Changed();
        }

        /// <summary>Beef → chicken is still meat: telling it turns an open or "No" meat question into "Yes", in at least that many meals.</summary>
        private void AnswerMeatFromSwap(int stepIndex, int units)
        {
            CheckInMealDayAnswer answer = Answers.MealDays[ItemIndexOf(stepIndex)];
            List<CheckInDayQuestion> meat = VisibleDayQuestions(stepIndex)
                .Where(q => q.Step.Options.Any(o => o.EventType == ClientEventTypes.MealMeatConsumed)).ToList();
            CheckInDayQuestion question = meat.FirstOrDefault(q => q.IsCounted) ?? meat.FirstOrDefault();
            if (question == null || question.LoggedUnits > 0)
            {
                return;
            }
            int yes = question.Step.Options.ToList().FindIndex(o => o.EventType == ClientEventTypes.MealMeatConsumed);
            SetSharedAnswer(stepIndex, question.Step.PromptKey, yes);
            if (question.IsCounted)
            {
                answer.Counters.TryGetValue(question.CountedFlag, out int told);
                answer.Counters[question.CountedFlag] = CheckInDayRules.ClampUnits(question, Math.Max(told, units));
            }
            CheckInDayRules.ClearHidden(Plan, Answers);
        }

        /// <summary>Missions asking the same thing on a page are one question: they all get the answer (null = unset).</summary>
        private void SetSharedAnswer(int stepIndex, string promptKey, int? optionIndex)
        {
            Dictionary<string, int> dayAnswers = Answers.MealDays[ItemIndexOf(stepIndex)].DayAnswers;
            foreach (CheckInDayQuestion question in VisibleDayQuestions(stepIndex).Where(q => q.Step.PromptKey == promptKey))
            {
                if (optionIndex.HasValue)
                {
                    dayAnswers[question.MissionCode] = optionIndex.Value;
                }
                else
                {
                    dayAnswers.Remove(question.MissionCode);
                }
            }
        }

        private CheckInDayQuestion CountedQuestion(int stepIndex, string promptKey = null) =>
            VisibleDayQuestions(stepIndex).FirstOrDefault(q => q.IsCounted && (promptKey == null || q.Step.PromptKey == promptKey));

        /// <summary>Counter under a counted "Yes". With meals already logged it answers the question by itself.</summary>
        private void SetCountedUnits(int stepIndex, CheckInDayQuestion question, int newUnits)
        {
            CheckInMealDayAnswer answer = Answers.MealDays[ItemIndexOf(stepIndex)];
            int yes = question.Step.DayQuestion.CountedOption.Value;
            if (question.LoggedUnits == 0 && !(answer.DayAnswers.TryGetValue(question.MissionCode, out int option) && option == yes))
            {
                return;
            }

            int units = CheckInDayRules.ClampUnits(question, newUnits);
            if (units > 0)
            {
                answer.Counters[question.CountedFlag] = units;
                answer.NothingToAdd = answer.NothingToAdd && question.LoggedUnits == 0;
            }
            else
            {
                answer.Counters.Remove(question.CountedFlag);
            }
            if (question.LoggedUnits > 0)
            {
                SetSharedAnswer(stepIndex, question.Step.PromptKey, units > 0 ? yes : (int?)null);
            }
            CheckInDayRules.ClearHidden(Plan, Answers);
            Changed();
        }

        /// <summary>Counter of the day swap question: new units, clamped to the option's max.</summary>
        public void SetDaySwapUnits(int stepIndex, string swap, int units)
        {
            CheckInSwapOption option = EditableSwapOption(stepIndex, swap);
            if (option == null)
            {
                return;
            }

            CheckInMealDayAnswer answer = Answers.MealDays[ItemIndexOf(stepIndex)];
            units = Math.Max(0, Math.Min(units, option.Max));
            if (units == 0)
            {
                answer.Swaps.Remove(swap);
            }
            else
            {
                answer.Swaps[swap] = units;
                answer.NoSwaps = false;
                if (MeatSwaps.EndsInMeat(swap))
                {
                    AnswerMeatFromSwap(stepIndex, units);
                }
            }
            SwapsChanged();
        }

        /// <summary>"No" on the day swap question; again unsets it.</summary>
        public void SetNoSwaps(int stepIndex)
        {
            if (!CanEdit(stepIndex, CheckInStepKind.MealDay) || VisibleSwapOptions(stepIndex).Count == 0)
            {
                return;
            }

            CheckInMealDayAnswer answer = Answers.MealDays[ItemIndexOf(stepIndex)];
            answer.NoSwaps = !answer.NoSwaps;
            if (answer.NoSwaps)
            {
                answer.Swaps.Clear();
            }
            SwapsChanged();
        }

        /// <summary>Counter of a day: new meals told (over those already logged), up to the room left that day.</summary>
        public void SetCounterUnits(int stepIndex, string eventType, int newUnits)
        {
            CheckInDayQuestion counted = CanEdit(stepIndex, CheckInStepKind.MealDay) ? CountedQuestion(stepIndex) : null;
            if (counted != null && counted.CountedFlag == eventType)
            {
                SetCountedUnits(stepIndex, counted, newUnits);
                return;
            }

            CheckInCounter counter = CanEdit(stepIndex, CheckInStepKind.MealDay)
                ? VisibleCounters(stepIndex).FirstOrDefault(c => c.EventType == eventType)
                : null;
            if (counter == null)
            {
                return;
            }

            CheckInMealDayAnswer answer = Answers.MealDays[ItemIndexOf(stepIndex)];
            int units = Math.Max(0, Math.Min(newUnits, counter.Max));
            if (units == 0)
            {
                answer.Counters.Remove(eventType);
            }
            else
            {
                answer.Counters[eventType] = units;
                answer.NothingToAdd = false;
            }
            Changed();
        }

        /// <summary>"Nothing to add" is offered next to counters and to a counted question that starts from logged meals.</summary>
        public bool CanAddNothing(int stepIndex) => VisibleCounters(stepIndex).Count > 0 || CountedQuestion(stepIndex)?.LoggedUnits > 0;

        /// <summary>"Nothing to add" next to the counters; again unsets it.</summary>
        public void ToggleNothingToAdd(int stepIndex)
        {
            if (!CanEdit(stepIndex, CheckInStepKind.MealDay) || !CanAddNothing(stepIndex))
            {
                return;
            }

            CheckInMealDayAnswer answer = Answers.MealDays[ItemIndexOf(stepIndex)];
            answer.NothingToAdd = !answer.NothingToAdd;
            if (answer.NothingToAdd)
            {
                foreach (CheckInCounter counter in VisibleCounters(stepIndex))
                {
                    answer.Counters.Remove(counter.EventType);
                }
            }
            CheckInDayQuestion counted = CountedQuestion(stepIndex);
            if (counted != null && counted.LoggedUnits > 0)
            {
                answer.Counters.Remove(counted.CountedFlag);
                SetSharedAnswer(stepIndex, counted.Step.PromptKey, answer.NothingToAdd ? counted.Step.DayQuestion.CountedOption : null);
                CheckInDayRules.ClearHidden(Plan, Answers);
            }
            Changed();
        }

        /// <summary>Counters shown on this day page.</summary>
        public IReadOnlyList<CheckInCounter> VisibleCounters(int stepIndex) =>
            KindOf(stepIndex) == CheckInStepKind.MealDay ? CheckInCounterRules.Visible(Plan, Answers, ItemIndexOf(stepIndex)) : Array.Empty<CheckInCounter>();

        /// <summary>Chips and counters of the day swap question, given the answers of earlier days.</summary>
        public IReadOnlyList<CheckInSwapOption> VisibleSwapOptions(int stepIndex) =>
            KindOf(stepIndex) == CheckInStepKind.MealDay ? CheckInSwapRules.Visible(Plan, Answers, ItemIndexOf(stepIndex)) : Array.Empty<CheckInSwapOption>();

        private CheckInSwapOption EditableSwapOption(int stepIndex, string swap) =>
            CanEdit(stepIndex, CheckInStepKind.MealDay) ? VisibleSwapOptions(stepIndex).FirstOrDefault(o => o.Swap == swap && o.Max > 0) : null;

        private void SwapsChanged()
        {
            // Answers on later days may no longer be needed
            CheckInSwapRules.ClearHidden(Plan, Answers);
            Changed();
        }

        /// <summary>Day questions still needed on this day, given the answers of earlier days.</summary>
        public IReadOnlyList<CheckInDayQuestion> VisibleDayQuestions(int stepIndex) =>
            KindOf(stepIndex) == CheckInStepKind.MealDay ? CheckInDayRules.Visible(Plan, Answers, ItemIndexOf(stepIndex)) : Array.Empty<CheckInDayQuestion>();

        /// <summary>All-meals questions that must be answered before leaving this day.</summary>
        public IReadOnlyList<CheckInDayQuestion> MissingRequired(int stepIndex) =>
            KindOf(stepIndex) == CheckInStepKind.MealDay ? CheckInDayRules.MissingRequired(Plan, Answers, ItemIndexOf(stepIndex)) : Array.Empty<CheckInDayQuestion>();

        public void SetCount(int stepIndex, int value)
        {
            if (TryMissionStep(stepIndex, MissionStepType.Count, out MissionReportStep step, out MissionStepAnswer answer))
            {
                answer.Count = Math.Clamp(value, 0, step.MaxAnswer);
                Changed();
            }
        }

        public void SetConfirmed(int stepIndex, bool value)
        {
            if (TryMissionStep(stepIndex, MissionStepType.YesNo, out _, out MissionStepAnswer answer))
            {
                answer.Confirmed = value;
                Changed();
            }
        }

        public void SetOptionCount(int stepIndex, int optionIndex, int value)
        {
            if (!TryMissionStep(stepIndex, MissionStepType.OptionPicker, out MissionReportStep step, out MissionStepAnswer answer) ||
                optionIndex < 0 || optionIndex >= step.Options.Count)
            {
                return;
            }

            int clamped = Math.Clamp(value, 0, step.MaxAnswer);
            if (clamped == 0)
            {
                answer.OptionCounts.Remove(optionIndex);
            }
            else
            {
                answer.OptionCounts[optionIndex] = clamped;
            }
            Changed();
        }

        public void AddProduct(int stepIndex)
        {
            if (TryMissionStep(stepIndex, MissionStepType.ProductChecklist, out MissionReportStep step, out MissionStepAnswer answer) &&
                answer.Products.Count < step.MaxCount)
            {
                answer.Products.Add(new HashSet<int>());
                Changed();
            }
        }

        public void RemoveProduct(int stepIndex, int product)
        {
            if (TryMissionStep(stepIndex, MissionStepType.ProductChecklist, out _, out MissionStepAnswer answer) &&
                product >= 0 && product < answer.Products.Count)
            {
                answer.Products.RemoveAt(product);
                Changed();
            }
        }

        public void ToggleProductOption(int stepIndex, int product, int option)
        {
            if (!TryMissionStep(stepIndex, MissionStepType.ProductChecklist, out MissionReportStep step, out MissionStepAnswer answer) ||
                product < 0 || product >= answer.Products.Count || option < 0 || option >= step.Checklist.Options.Count)
            {
                return;
            }

            HashSet<int> selected = answer.Products[product];
            if (!selected.Remove(option))
            {
                selected.Add(option);
            }
            Changed();
        }

        public void ToggleDayValue(int stepIndex, DateTime day, int option)
        {
            if (!TryMissionStep(stepIndex, MissionStepType.DayChecklist, out MissionReportStep step, out MissionStepAnswer answer) ||
                option < 0 || option >= step.Checklist.Options.Count)
            {
                return;
            }

            CheckInMissionStep missionStep = Plan.MissionSteps[ItemIndexOf(stepIndex)];
            if (!missionStep.OpenDays.Contains(day.Date) || IsRecordedValue(stepIndex, day, option))
            {
                return;
            }

            if (!answer.DayValues.TryGetValue(day.Date, out HashSet<int> values))
            {
                values = new HashSet<int>();
                answer.DayValues[day.Date] = values;
            }
            if (!values.Remove(option))
            {
                values.Add(option);
            }
            if (values.Count == 0)
            {
                answer.DayValues.Remove(day.Date);
            }
            Changed();
        }

        /// <summary>DayChecklist: the option was already recorded that day (shown locked).</summary>
        public bool IsRecordedValue(int stepIndex, DateTime day, int option)
        {
            if (KindOf(stepIndex) != CheckInStepKind.MissionStep)
            {
                return false;
            }
            CheckInMissionStep missionStep = Plan.MissionSteps[ItemIndexOf(stepIndex)];
            ChecklistSpec spec = missionStep.Step.Checklist;
            return spec != null && ChecklistRule.IndexesOf(spec, missionStep.RecordedValuesFor(day)).Contains(option);
        }

        // ── StepFlow ──────────────────────────────────────────

        protected override int GetStepCount() => Plan.IsEmpty ? 0 : Plan.StepCount + 1;

        protected override bool ValidateStep(int stepIndex)
        {
            if (stepIndex == SummaryStepIndex)
            {
                // An empty summary stays valid so the user can always leave
                return !IsSubmitting;
            }
            return stepIndex >= 0 && stepIndex < Plan.StepCount && MissingRequired(stepIndex).Count == 0 && MealsMissingMeat(stepIndex).Count == 0;
        }

        /// <summary>Next stays enabled on a day page with something missing: pressing it shows what.</summary>
        protected override bool ValidateStep(int stepIndex, bool showError)
        {
            bool isValid = ValidateStep(stepIndex);
            if (!showError)
            {
                return isValid || KindOf(stepIndex) == CheckInStepKind.MealDay;
            }
            if (!isValid && stepIndex == CurrentStepIndex && KindOf(stepIndex) == CheckInStepKind.MealDay)
            {
                HighlightMissing(stepIndex);
                AnswerMissing?.Invoke(stepIndex);
            }
            return isValid;
        }

        private IReadOnlyList<string> MealsMissingMeat(int stepIndex) => KindOf(stepIndex) == CheckInStepKind.MealDay
            ? CheckInDayRules.MealsMissingMeat(Plan.MealDays[ItemIndexOf(stepIndex)], Answers.MealDays[ItemIndexOf(stepIndex)])
            : Array.Empty<string>();

        private void HighlightMissing(int stepIndex)
        {
            _highlightedSteps.Add(stepIndex);
            foreach (string mealType in MealsMissingMeat(stepIndex))
            {
                _collapsedMeals.Remove((stepIndex, mealType));
            }
        }

        // Past days with nothing pending are passed over: they are opened from the day strip
        protected override int GetNextStepIndex(int currentIndex)
        {
            int next = currentIndex + 1;
            while (Plan.IsDecidedPastDay(next))
            {
                next++;
            }
            if (IsCatchUpDone(next))
            {
                next = SummaryStepIndex;
            }
            return next == SummaryStepIndex ? FirstStepLeftBehind() ?? next : next;
        }

        protected override int GetPreviousStepIndex(int currentIndex)
        {
            if (currentIndex == SummaryStepIndex && _catchUpSkipped)
            {
                return CatchUpStepIndex;
            }
            int previous = currentIndex - 1;
            while (Plan.IsDecidedPastDay(previous) || IsCatchUpDone(previous))
            {
                previous--;
            }
            return previous < 0 ? currentIndex : previous;
        }

        protected override bool CheckIsLastStep(int currentIndex) => currentIndex >= SummaryStepIndex;

        public override int ProgressCount => ProgressIndexOf(StepCount);

        public override int ProgressIndexOf(int stepIndex) =>
            Enumerable.Range(0, Math.Max(0, stepIndex)).Count(i => !Plan.IsDecidedPastDay(i));

        private int CatchUpStepIndex => Plan.Steps.ToList().FindIndex(s => s.Kind == CheckInStepKind.CatchUp);

        /// <summary>Every past day was filled in from the strip: nothing to catch up on, and their pages aren't repeated.</summary>
        private bool IsCatchUpDone(int step) => step > 0 && step < SummaryStepIndex && PastDaysLeft == 0 && KindOf(step) == CheckInStepKind.CatchUp;

        /// <summary>What the summary must wait for: a day missing a required answer, or a week step the strip jumped over.</summary>
        private int? FirstStepLeftBehind()
        {
            int? invalid = FirstInvalidDay(0, SummaryStepIndex);
            if (invalid.HasValue)
            {
                return invalid;
            }
            for (int i = 0; i < SummaryStepIndex; i++)
            {
                if (KindOf(i) == CheckInStepKind.MissionStep && !_enteredSteps.Contains(i))
                {
                    return i;
                }
            }
            return null;
        }

        /// <summary>First day page in [from, to) left without a required answer (Back and the strip can leave one behind).</summary>
        private int? FirstInvalidDay(int from, int to)
        {
            for (int i = Math.Max(0, from); i < to; i++)
            {
                if (KindOf(i) == CheckInStepKind.MealDay && !ValidateStep(i))
                {
                    return i;
                }
            }
            return null;
        }

        /// <summary>"Not now" on the catch-up step: straight to the summary, keeping every answer already given.</summary>
        public async Task SkipCatchUpAsync()
        {
            if (KindOf(CurrentStepIndex) != CheckInStepKind.CatchUp)
            {
                return;
            }
            int? leftBehind = FirstStepLeftBehind();
            _catchUpSkipped = !leftBehind.HasValue;
            await GoToStepAsync(leftBehind ?? SummaryStepIndex);
        }

        /// <summary>Day strip: opens that day's page, or the first one before it that still needs an answer.</summary>
        public async Task GoToDayAsync(DateTime day)
        {
            int target = Plan.StepOfDay(day);
            if (target < 0 || IsSubmitting)
            {
                return;
            }
            int step = FirstInvalidDay(CurrentStepIndex, target) ?? target;
            if (step == CurrentStepIndex && step != target)
            {
                // Held on this page: say why
                ValidateStep(step, true);
                return;
            }
            await GoToStepAsync(step);
        }

        protected override string GetStepTitle(int stepIndex) => string.Empty;

        protected override Task OnStepEnteredAsync(int stepIndex)
        {
            _enteredSteps.Add(stepIndex);
            if (KindOf(stepIndex) == CheckInStepKind.MealDay)
            {
                _catchUpSkipped = false;
            }
            OnPropertyChanged(nameof(NutriPromptKey));
            if (IsMissingHighlighted(stepIndex))
            {
                AnswerMissing?.Invoke(stepIndex);
            }
            return Task.CompletedTask;
        }

        protected override Task OnStepExitingAsync(int stepIndex)
        {
            // Back and the strip can leave a day behind without an answer: it stands out when the user is brought back
            if (KindOf(stepIndex) == CheckInStepKind.MealDay && !ValidateStep(stepIndex))
            {
                HighlightMissing(stepIndex);
            }
            return Task.CompletedTask;
        }

        protected override async Task OnFlowCompletedAsync()
        {
            if (IsSubmitting)
            {
                return;
            }
            // Everything was already sent: only show the result again
            if (_outcome != null)
            {
                CheckInCompleted?.Invoke(_outcome);
                return;
            }

            List<PendingReportItem> items = CurrentItems();
            if (items.Count == 0)
            {
                // "No" answers send nothing but still decide their days
                _checkInService.RememberDayAnswers(AnsweredDays());
                CheckInDismissed?.Invoke();
                return;
            }
            _pendingItems = items;

            IsSubmitting = true;
            ErrorDetail = null;
            try
            {
                MissionReportSendResult result = await _emitter.SendAsync(_pendingItems);
                if (!result.Success)
                {
                    ErrorDetail = result.Error;
                    return;
                }

                _checkInService.RememberDayAnswers(AnsweredDays());
                _outcome = new CheckInOutcome(_pendingItems.Count, await GetMissionResultsAsync());
                CheckInCompleted?.Invoke(_outcome);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[MissionCheckInViewModel] Send failed: {ex.Message}");
                ErrorDetail = new ApiErrorResponse { message = ex.Message };
            }
            finally
            {
                IsSubmitting = false;
                RefreshStepState();
            }
        }

        // ── Helpers ───────────────────────────────────────────

        /// <summary>Missions and days answered in this check-in (also "No" and "Nothing to add", which send nothing).</summary>
        private List<(string MissionCode, DateTime? StartLocal, DateTime Day)> AnsweredDays()
        {
            var answered = new List<(string, DateTime?, DateTime)>();
            for (int i = 0; i < Plan.MealDays.Count && i < Answers.MealDays.Count; i++)
            {
                Dictionary<string, int> dayAnswers = Answers.MealDays[i].DayAnswers;
                answered.AddRange(CheckInDayRules.Visible(Plan, Answers, i)
                    .Where(q => dayAnswers.ContainsKey(q.MissionCode))
                    .Select(q => (q.MissionCode, q.StartLocal, Plan.MealDays[i].Day)));
                if (CheckInCounterRules.IsAnswered(Plan, Answers, i))
                {
                    answered.AddRange(Plan.MealDays[i].Counters.SelectMany(c => c.Missions).Select(m => (m.Code, m.StartLocal, Plan.MealDays[i].Day)));
                }
                if (CheckInDayRules.AnswersMeals(Plan.MealDays[i], Answers.MealDays[i]))
                {
                    answered.AddRange(Plan.MealDays[i].MealMissions.Select(m => (m.Code, m.StartLocal, Plan.MealDays[i].Day)));
                }
                // The swap question answers for every mission behind it
                CheckInSwapQuestion swapQuestion = Plan.MealDays[i].SwapQuestion;
                if (swapQuestion != null && CheckInSwapRules.IsAnswered(Answers.MealDays[i]) && CheckInSwapRules.Visible(Plan, Answers, i).Count > 0)
                {
                    answered.AddRange(swapQuestion.Missions.Select(m => (m.Code, m.StartLocal, Plan.MealDays[i].Day)));
                }
            }
            return answered.Distinct().ToList();
        }

        /// <summary>
        /// Refreshed progress of every active mission. Failing to fetch one leaves that mission out and never turns
        /// the send into an error.
        /// </summary>
        private async Task<IReadOnlyList<CheckInMissionResult>> GetMissionResultsAsync()
        {
            (CheckInMissionRef, MissionProgress)[] missions = await Task.WhenAll(Plan.ActiveMissions.Select(async m => (m, await TryGetProgressAsync(m.Code))));
            return CheckInMissionResults.Build(missions, Clock());
        }

        /// <summary>Reads what a mission asks for and its recorded progress (<see cref="MissionInfoReady"/>); the answers don't change.</summary>
        public async Task ShowMissionInfoAsync(string missionCode)
        {
            if (IsLoadingInfo || IsSubmitting || _missionService == null || string.IsNullOrEmpty(missionCode))
            {
                return;
            }

            IsLoadingInfo = true;
            ErrorDetail = null;
            CheckInMissionInfo info = null;
            try
            {
                Task<MissionProgress> progress = TryGetProgressAsync(missionCode);
                var (content, error) = await _missionService.GetMissionAsync(missionCode);
                if (error != null)
                {
                    ErrorDetail = error;
                    return;
                }
                CheckInMissionRef mission = Plan.ActiveMissions.FirstOrDefault(m => m.Code == missionCode) ?? new CheckInMissionRef(missionCode, missionCode, null);
                info = CheckInMissionInfo.For(mission, content, await progress, Clock());
            }
            catch (Exception ex)
            {
                Debug.LogError($"[MissionCheckInViewModel] ShowMissionInfoAsync error: {ex.Message}");
                ErrorDetail = new ApiErrorResponse { message = ex.Message };
                return;
            }
            finally
            {
                IsLoadingInfo = false;
            }
            MissionInfoReady?.Invoke(info);
        }

        private async Task<MissionProgress> TryGetProgressAsync(string missionCode)
        {
            try
            {
                return _missionService != null ? (await _missionService.GetMissionProgressAsync(missionCode)).Result : null;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[MissionCheckInViewModel] Progress refresh after send failed for {missionCode}: {ex.Message}");
                return null;
            }
        }

        private List<PendingReportItem> CurrentItems() =>
            _pendingItems ?? CheckInBuilder.Build(Plan, Answers, _reportId, _planNowLocal);

        private string PromptKeyFor(int stepIndex) => KindOf(stepIndex) switch
        {
            CheckInStepKind.MealDay => MealDayPromptKeyFor(Plan.MealDays[ItemIndexOf(stepIndex)]),
            CheckInStepKind.MissionStep => Plan.MissionSteps[ItemIndexOf(stepIndex)].Step.PromptKey,
            CheckInStepKind.CatchUp => CatchUpPromptKey,
            _ => !IsSummaryEmpty ? SummaryPromptKey : AnsweredDays().Count > 0 ? ThanksPromptKey : EmptySummaryPromptKey
        };

        private string MealDayPromptKeyFor(CheckInMealDay day)
        {
            if (day.OpenMealTypes.Count == 0)
            {
                return DayPromptKey;
            }
            return day.Day == Plan.Today ? MealTodayPromptKey : MealDayPromptKey;
        }

        private bool CanEdit(int stepIndex, CheckInStepKind kind) =>
            !HasPartialSend && !IsSubmitting && stepIndex >= 0 && stepIndex < Plan.StepCount && KindOf(stepIndex) == kind;

        private bool TryMissionStep(int stepIndex, MissionStepType type, out MissionReportStep step, out MissionStepAnswer answer)
        {
            step = null;
            answer = null;
            if (!CanEdit(stepIndex, CheckInStepKind.MissionStep))
            {
                return false;
            }

            int index = ItemIndexOf(stepIndex);
            step = Plan.MissionSteps[index].Step;
            answer = Answers.MissionSteps[index];
            return step.Type == type;
        }

        private void Changed()
        {
            _pendingItems = null;
            _highlightedSteps.RemoveWhere(ValidateStep);
            InvalidateValidation();
            OnPropertyChanged(nameof(Answers));
        }
    }
}
