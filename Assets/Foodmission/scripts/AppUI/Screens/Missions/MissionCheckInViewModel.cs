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
        private bool _isUpToDate;

        public Func<DateTime> Clock { get; set; } = () => DateTime.Now;
        public string OnlyMissionCode { get; private set; }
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
            day.OpenMealTypes.Count > 0 || day.Counters.Count > 0 || day.SwapQuestion != null || day.DayQuestions.Any(q => !q.IsLost);

        /// <summary>The plan could not be loaded: the screen leaves after showing the error.</summary>
        public bool LoadFailed { get; private set; }

        // Moment the plan was built: answers are sent as planned even if the day changes before sending
        private DateTime _planNowLocal;
        private CheckInOutcome _outcome;
        // "Not now" on the catch-up step: Back from the summary returns to it
        private bool _catchUpSkipped;
        // The strip can jump over week steps: they are still asked before the summary
        private readonly HashSet<int> _enteredSteps = new HashSet<int>();

        public event Action<CheckInOutcome> CheckInCompleted;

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

        public async Task LoadAsync(string onlyMissionCode)
        {
            IsLoading = true;
            ErrorDetail = null;
            LoadFailed = false;
            OnlyMissionCode = onlyMissionCode;
            _outcome = null;
            _catchUpSkipped = false;
            _planNowLocal = Clock();
            try
            {
                var (plan, error) = await _checkInService.LoadPlanAsync(onlyMissionCode);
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

        /// <summary>Index of the step's item in the plan's list of its kind (MealDays, DayEvents, MissionSteps); -1 for the summary.</summary>
        public int ItemIndexOf(int stepIndex) => stepIndex >= 0 && stepIndex < Plan.StepCount ? Plan.Steps[stepIndex].Index : -1;

        public bool IsStepValid(int stepIndex) => ValidateStep(stepIndex);

        public IReadOnlyList<CheckInSummaryLine> BuildSummary()
        {
            var lines = new List<CheckInSummaryLine>();
            for (int step = 0; step < Plan.StepCount; step++)
            {
                int count = BuildFor(step).Count;
                if (count == 0)
                {
                    continue;
                }

                int index = ItemIndexOf(step);
                switch (KindOf(step))
                {
                    case CheckInStepKind.MealDay:
                        lines.Add(new CheckInSummaryLine(CheckInStepKind.MealDay, null, Plan.MealDays[index].Day, count));
                        break;
                    case CheckInStepKind.DayEvent:
                        lines.Add(new CheckInSummaryLine(CheckInStepKind.DayEvent, Plan.DayEvents[index].Step.PromptKey, null, count));
                        break;
                    case CheckInStepKind.MissionStep:
                        lines.Add(new CheckInSummaryLine(CheckInStepKind.MissionStep, Plan.MissionSteps[index].Step.PromptKey, null, ChecklistItems(index) ?? count));
                        break;
                }
            }
            return lines;
        }

        // ── Mutators ──────────────────────────────────────────

        public void ToggleMeal(int stepIndex, string mealType)
        {
            if (!CanEdit(stepIndex, CheckInStepKind.MealDay) || !Plan.MealDays[ItemIndexOf(stepIndex)].OpenMealTypes.Contains(mealType))
            {
                return;
            }

            Dictionary<string, HashSet<string>> meals = Answers.MealDays[ItemIndexOf(stepIndex)].Meals;
            if (!meals.Remove(mealType))
            {
                meals[mealType] = new HashSet<string>();
            }
            Changed();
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

        /// <summary>Beef → chicken is still meat: telling it turns an open or "No" meat question into "Yes".</summary>
        private void AnswerMeatFromSwap(int stepIndex)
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
            if (answer.DayAnswers.TryGetValue(question.MissionCode, out int option) && option == yes)
            {
                return;
            }
            SetSharedAnswer(stepIndex, question.Step.PromptKey, yes);
            if (question.IsCounted)
            {
                answer.Counters[question.CountedFlag] = CheckInDayRules.ClampUnits(question, 1);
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

        /// <summary>Chip of the day swap question: checks or unchecks one unit (spec 2026-10-27 swaps §5.1).</summary>
        public void ToggleDaySwap(int stepIndex, string swap)
        {
            CheckInSwapOption option = EditableSwapOption(stepIndex, swap);
            if (option == null)
            {
                return;
            }

            CheckInMealDayAnswer answer = Answers.MealDays[ItemIndexOf(stepIndex)];
            if (!answer.Swaps.Remove(swap))
            {
                answer.Swaps[swap] = 1;
                answer.NoSwaps = false;
                if (MeatSwaps.EndsInMeat(swap))
                {
                    AnswerMeatFromSwap(stepIndex);
                }
            }
            SwapsChanged();
        }

        /// <summary>Counter of the day swap question (water, snack): new units, clamped to the option's max.</summary>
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

        public void ToggleEventDay(int stepIndex, DateTime day)
        {
            if (!CanEdit(stepIndex, CheckInStepKind.DayEvent))
            {
                return;
            }

            int index = ItemIndexOf(stepIndex);
            CheckInDayEvent dayEvent = Plan.DayEvents[index];
            HashSet<DateTime> days = Answers.DayEvents[index];
            if (!dayEvent.OpenDays.Contains(day.Date))
            {
                return;
            }
            if (!days.Remove(day.Date) && days.Count < dayEvent.Step.MaxCount)
            {
                days.Add(day.Date);
            }
            Changed();
        }

        public void SetCount(int stepIndex, int value)
        {
            if (TryMissionStep(stepIndex, MissionStepType.Count, out MissionReportStep step, out MissionStepAnswer answer))
            {
                answer.Count = Math.Clamp(value, 0, step.MaxCount);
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

            int clamped = Math.Clamp(value, 0, step.MaxCount);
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
            return stepIndex >= 0 && stepIndex < Plan.StepCount && MissingRequired(stepIndex).Count == 0;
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
                if ((KindOf(i) == CheckInStepKind.DayEvent || KindOf(i) == CheckInStepKind.MissionStep) && !_enteredSteps.Contains(i))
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
            await GoToStepAsync(FirstInvalidDay(CurrentStepIndex, target) ?? target);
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
            return Task.CompletedTask;
        }

        protected override Task OnStepExitingAsync(int stepIndex) => Task.CompletedTask;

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
                List<(MissionProgress Progress, CheckInResultLine Line)> results = await TryGetMissionResultsAsync();
                MissionProgress single = string.IsNullOrEmpty(OnlyMissionCode) ? null : results.Select(r => r.Progress).FirstOrDefault();
                _outcome = new CheckInOutcome(_pendingItems.Count, single, results);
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
                if (CheckInDayRules.TellsAMeal(Plan.MealDays[i], Answers.MealDays[i]))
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
        /// Refreshed progress of each mission asked about (or the only mission), with its result line. Failing to fetch one
        /// leaves that mission out and never turns the send into an error.
        /// </summary>
        private async Task<List<(MissionProgress Progress, CheckInResultLine Line)>> TryGetMissionResultsAsync()
        {
            var results = new List<(MissionProgress Progress, CheckInResultLine Line)>();
            if (_missionService == null)
            {
                return results;
            }

            IEnumerable<CheckInMissionRef> missions = string.IsNullOrEmpty(OnlyMissionCode)
                ? Plan.AskedMissions
                : new[] { Plan.AskedMissions.FirstOrDefault(m => string.Equals(m.Code, OnlyMissionCode, StringComparison.OrdinalIgnoreCase))
                          ?? new CheckInMissionRef(OnlyMissionCode, null, null) };
            foreach (CheckInMissionRef mission in missions)
            {
                try
                {
                    var (progress, _) = await _missionService.GetMissionProgressAsync(mission.Code);
                    if (progress == null)
                    {
                        continue;
                    }
                    string title = !string.IsNullOrEmpty(progress.missionTitle) ? progress.missionTitle : mission.Title ?? mission.Code;
                    results.Add((progress, CheckInResultLines.For(title, MissionInteractionCatalog.Get(mission.Code), progress)));
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[MissionCheckInViewModel] Progress refresh after send failed for {mission.Code}: {ex.Message}");
                }
            }
            return results;
        }

        private List<PendingReportItem> CurrentItems() =>
            _pendingItems ?? CheckInBuilder.Build(Plan, Answers, _reportId, _planNowLocal);

        /// <summary>Items one step would produce on its own (summary counts).</summary>
        private List<PendingReportItem> BuildFor(int stepIndex)
        {
            if (KindOf(stepIndex) == CheckInStepKind.CatchUp)
            {
                return new List<PendingReportItem>();
            }
            int index = ItemIndexOf(stepIndex);
            var onePlan = KindOf(stepIndex) switch
            {
                CheckInStepKind.MealDay => new CheckInPlan(new List<CheckInMealDay> { Plan.MealDays[index] }, new List<CheckInDayEvent>(), new List<CheckInMissionStep>()),
                CheckInStepKind.DayEvent => new CheckInPlan(new List<CheckInMealDay>(), new List<CheckInDayEvent> { Plan.DayEvents[index] }, new List<CheckInMissionStep>()),
                _ => new CheckInPlan(new List<CheckInMealDay>(), new List<CheckInDayEvent>(), new List<CheckInMissionStep> { Plan.MissionSteps[index] })
            };
            var oneAnswers = CheckInAnswers.For(onePlan);
            switch (KindOf(stepIndex))
            {
                case CheckInStepKind.MealDay:
                    oneAnswers.MealDays[0] = Answers.MealDays[index];
                    break;
                case CheckInStepKind.DayEvent:
                    oneAnswers.DayEvents[0] = Answers.DayEvents[index];
                    break;
                default:
                    oneAnswers.MissionSteps[0] = Answers.MissionSteps[index];
                    break;
            }
            return CheckInBuilder.Build(onePlan, oneAnswers, _reportId, _planNowLocal);
        }

        /// <summary>Checklist steps are summarised by item (products that count, days with new values); null for other steps.</summary>
        private int? ChecklistItems(int index)
        {
            CheckInMissionStep missionStep = Plan.MissionSteps[index];
            MissionStepAnswer answer = Answers.MissionSteps[index];
            return missionStep.Step.Type switch
            {
                MissionStepType.ProductChecklist => answer.Products.Take(missionStep.Step.MaxCount).Count(p => ChecklistRule.Counts(missionStep.Step.Checklist, p)),
                MissionStepType.DayChecklist => answer.DayValues.Count(d => d.Value.Count > 0 && missionStep.OpenDays.Contains(d.Key)),
                _ => (int?)null
            };
        }

        private string PromptKeyFor(int stepIndex) => KindOf(stepIndex) switch
        {
            CheckInStepKind.MealDay => MealDayPromptKeyFor(Plan.MealDays[ItemIndexOf(stepIndex)]),
            CheckInStepKind.DayEvent => Plan.DayEvents[ItemIndexOf(stepIndex)].Step.PromptKey,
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
            InvalidateValidation();
            OnPropertyChanged(nameof(Answers));
        }
    }
}
