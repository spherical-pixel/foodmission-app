using System;
using System.Collections.Generic;
using System.Linq;

namespace eu.foodmission.platform
{
    public static class CheckInMealTypes
    {
        public static readonly string[] All = { "BREAKFAST", "LUNCH", "SNACK", "DINNER" };
        public static readonly string[] Main = { "BREAKFAST", "LUNCH", "DINNER" };
    }

    public sealed class CheckInMission
    {
        public string Code { get; }
        public string Title { get; }
        public MissionInteraction Interaction { get; }
        public DateTime? StartLocal { get; }
        /// <summary>Backend progress 0..1: day questions stop once a mission has enough.</summary>
        public float Progress { get; }

        public CheckInMission(string code, string title, MissionInteraction interaction, DateTime? startLocal, float progress = 0f)
        {
            Code = code;
            Title = title;
            Interaction = interaction ?? MissionInteraction.Unknown;
            StartLocal = startLocal;
            Progress = progress;
        }
    }

    public sealed class CheckInInputs
    {
        public readonly List<CheckInMission> Missions = new List<CheckInMission>();
        /// <summary>Local date → typeOfMeal values already logged that day.</summary>
        public readonly Dictionary<DateTime, HashSet<string>> LoggedMealTypes = new Dictionary<DateTime, HashSet<string>>();
        /// <summary>Event type → days (dayBucket) already recorded, from recentEvents.</summary>
        public readonly Dictionary<string, HashSet<DateTime>> CoveredEventDays = new Dictionary<string, HashSet<DateTime>>(StringComparer.Ordinal);
        /// <summary>Event type → local day → upper-cased array values already recorded that day (DayChecklist steps).</summary>
        public readonly Dictionary<string, Dictionary<DateTime, HashSet<string>>> RecordedValues =
            new Dictionary<string, Dictionary<DateTime, HashSet<string>>>(StringComparer.Ordinal);
        /// <summary>Mission code → days already answered for it: they are marked, never hidden.</summary>
        public readonly Dictionary<string, HashSet<DateTime>> DecidedDays = new Dictionary<string, HashSet<DateTime>>(StringComparer.OrdinalIgnoreCase);
        /// <summary>Every swap of the loaded meal logs, with the log's local time (several per log, repeated per log).</summary>
        public readonly List<(DateTime AtLocal, string Swap)> LoggedSwaps = new List<(DateTime AtLocal, string Swap)>();
        /// <summary>Events reported from the product detail (real food ids), for the "already counted" hint.</summary>
        public readonly List<CheckInProductReport> ProductReports = new List<CheckInProductReport>();
        /// <summary>Meal logs of the window, with the flags that count for the rules.</summary>
        public readonly List<CheckInLoggedMeal> LoggedMeals = new List<CheckInLoggedMeal>();
        /// <summary>Flag → ids of the meal logs it was told for afterwards with an event: a logged meal keeps its flags.</summary>
        public readonly Dictionary<string, HashSet<string>> MealsFlaggedByEvent = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        public DateTime NowLocal;

        /// <summary>How many of that day's meal logs carry the flag, from <paramref name="sinceLocal"/> on (the rules ignore earlier ones).</summary>
        public int LoggedCount(DateTime day, string flag, DateTime? sinceLocal = null) => LoggedMeals.Count(m =>
            m.AtLocal.Date == day.Date && m.Flags.Contains(flag) && (!sinceLocal.HasValue || m.AtLocal >= sinceLocal.Value));
    }

    /// <summary>A meal log of the window.</summary>
    public sealed class CheckInLoggedMeal
    {
        /// <summary>Meal log id, null for a draft: it counts toward nothing.</summary>
        public string Id { get; }
        public DateTime AtLocal { get; }
        public string TypeOfMeal { get; }
        /// <summary>Flags that count for the rules: none for a draft.</summary>
        public IReadOnlyList<string> Flags { get; }
        public IReadOnlyList<string> Swaps { get; }

        public CheckInLoggedMeal(DateTime atLocal, string typeOfMeal, IReadOnlyList<string> flags = null, IReadOnlyList<string> swaps = null, string id = null)
        {
            Id = id;
            Swaps = swaps ?? Array.Empty<string>();
            AtLocal = atLocal;
            TypeOfMeal = typeOfMeal;
            Flags = WithImplied(flags ?? Array.Empty<string>());
        }

        /// <summary>
        /// The backend records a legume meal as plant protein too (meal-log-events IMPLIED_FLAG_EVENTS) but keeps only the
        /// told flags on the log, so a legume meal already counts for plant-protein missions (M.A1.2).
        /// </summary>
        private static IReadOnlyList<string> WithImplied(IReadOnlyList<string> flags)
        {
            if (!flags.Contains(ClientEventTypes.MealLegumeConsumed) || flags.Contains(ClientEventTypes.MealPlantProteinConsumed))
            {
                return flags;
            }
            return flags.Append(ClientEventTypes.MealPlantProteinConsumed).ToList();
        }
    }

    /// <summary>One product-detail event: its food, time, array values and string metadata (to match fixed metadata).</summary>
    public sealed class CheckInProductReport
    {
        public string EventType { get; }
        public string Id { get; }
        public DateTime AtLocal { get; }
        public IReadOnlyCollection<string> Values { get; }
        public IReadOnlyDictionary<string, string> Metadata { get; }

        public CheckInProductReport(string eventType, string id, DateTime atLocal, IReadOnlyCollection<string> values = null,
            IReadOnlyDictionary<string, string> metadata = null)
        {
            EventType = eventType;
            Id = id;
            AtLocal = atLocal;
            Values = values ?? Array.Empty<string>();
            Metadata = metadata ?? new Dictionary<string, string>();
        }
    }

    public sealed class CheckInMealQuestion
    {
        public string EventType { get; }
        public string LabelKey { get; }
        public bool IsSwap => EventType.StartsWith("SWAP_", StringComparison.Ordinal);
        /// <summary>Meal type this question is restricted to (e.g. BREAKFAST), null = any meal.</summary>
        public string OnlyMealType { get; }
        /// <summary>Meal types it is asked for on its day: <see cref="OnlyMealType"/>, minus meals dated before the missions started.</summary>
        public IReadOnlyCollection<string> MealTypes { get; }

        public CheckInMealQuestion(string eventType, string onlyMealType, IReadOnlyCollection<string> mealTypes = null)
        {
            EventType = eventType;
            LabelKey = MealFlagLabels.KeyFor(eventType);
            OnlyMealType = onlyMealType;
            MealTypes = mealTypes ?? (onlyMealType != null ? new[] { onlyMealType } : CheckInMealTypes.All);
        }

        public bool AppliesTo(string mealType) => MealTypes.Contains(mealType);
    }

    /// <summary>One mission's question about one day (sent in that day's OTHER meal log, or as an event).</summary>
    public sealed class CheckInDayQuestion
    {
        public string MissionCode { get; }
        public string MissionTitle { get; }
        public MissionReportStep Step { get; }
        public DateTime? StartLocal { get; }
        /// <summary>Days still needed when the plan was made; null = mission with a limit (never pruned).</summary>
        public int? Remaining { get; }
        /// <summary>"Had meat?" is also asked per meal that day: shown only while no such meal is chosen.</summary>
        public bool DerivedFromMeals { get; }
        /// <summary>Counted questions: meal logs of that day that already carry the counted flag (shown as "Yes" from there up).</summary>
        public int LoggedUnits { get; }
        /// <summary>Counted questions: new meals that can still be told.</summary>
        public int MaxUnits => Math.Max(0, CheckInCounterRules.MaxPerDay - LoggedUnits);
        /// <summary>The day already has a meal log, so it counts as logged without this answer.</summary>
        public bool DayHasLog { get; }
        /// <summary>A logged day counts by itself: there, "No" sends nothing and the answer is never required.</summary>
        public bool IsCoveredByLog => DayHasLog && Step.DayQuestion != null && Step.DayQuestion.Coverage == DayCoverage.LoggedDay && !Step.DayQuestion.AllMeals;
        /// <summary>Questions about certain meals: the ones "Yes" would log. Empty for the rest.</summary>
        public IReadOnlyList<string> MealTypes { get; }
        /// <summary>Not pending: it only shows so the answer can be raised.</summary>
        public bool IsDecided { get; }
        /// <summary>The day's logs already lost it for the mission: shown with the reason, never asked.</summary>
        public bool IsLost { get; }
        /// <summary>All-meals questions: meals of that day logged without the flag. "Yes" is told for them, otherwise they block the mission.</summary>
        public IReadOnlyList<CheckInLoggedMeal> UnflaggedMeals { get; }
        /// <summary>"Yes" isn't about a meal: sent as an event of that day instead of a meal log.</summary>
        public bool IsEvent => Step.EventType != null;
        /// <summary>Its counted option asks "in how many meals?".</summary>
        public bool IsCounted => Step.DayQuestion?.CountedOption != null;
        /// <summary>Flag counted by the counted option, null when the question has none.</summary>
        public string CountedFlag => IsCounted ? Step.Options[Step.DayQuestion.CountedOption.Value].EventType : null;

        public CheckInDayQuestion(string missionCode, string missionTitle, MissionReportStep step, DateTime? startLocal, int? remaining,
            bool derivedFromMeals = false, int loggedUnits = 0, bool dayHasLog = false, bool isDecided = false,
            IReadOnlyList<string> mealTypes = null, bool isLost = false, IReadOnlyList<CheckInLoggedMeal> unflaggedMeals = null)
        {
            UnflaggedMeals = unflaggedMeals ?? Array.Empty<CheckInLoggedMeal>();
            IsLost = isLost;
            MealTypes = mealTypes ?? Array.Empty<string>();
            LoggedUnits = loggedUnits;
            DayHasLog = dayHasLog;
            IsDecided = isDecided;
            DerivedFromMeals = derivedFromMeals;
            MissionCode = missionCode;
            MissionTitle = missionTitle;
            Step = step;
            StartLocal = startLocal;
            Remaining = remaining;
        }
    }

    /// <summary>A swap mission asked with the shared swap question of a day (spec 2026-10-27 swaps).</summary>
    public sealed class CheckInSwapMission
    {
        public string Code { get; }
        public string Title { get; }
        public DateTime? StartLocal { get; }
        public SwapQuestionSpec Spec { get; }
        /// <summary>Swaps that count for the mission, in catalog order.</summary>
        public IReadOnlyList<string> Swaps { get; }
        /// <summary>Count missions: swaps still needed when the plan was made. Null for level missions.</summary>
        public int? Remaining { get; }
        /// <summary>Level missions: indexes of the levels with no swap yet. Empty for count missions.</summary>
        public IReadOnlyList<int> MissingLevels { get; }

        public CheckInSwapMission(string code, string title, DateTime? startLocal, SwapQuestionSpec spec, IReadOnlyList<string> swaps,
            int? remaining, IReadOnlyList<int> missingLevels = null)
        {
            Code = code;
            Title = title;
            StartLocal = startLocal;
            Spec = spec;
            Swaps = swaps;
            Remaining = remaining;
            MissingLevels = missingLevels ?? Array.Empty<int>();
        }
    }

    /// <summary>"Did you make any of these food swaps?" for one day, shared by every swap mission asked that day.</summary>
    public sealed class CheckInSwapQuestion
    {
        public IReadOnlyList<CheckInSwapMission> Missions { get; }
        /// <summary>Union of the missions' swaps, in catalog order.</summary>
        public IReadOnlyList<string> Swaps { get; }
        /// <summary>Swap → times already logged that day (its counter starts there).</summary>
        public IReadOnlyDictionary<string, int> Logged { get; }

        public CheckInSwapQuestion(IReadOnlyList<CheckInSwapMission> missions, IReadOnlyList<string> swaps, IReadOnlyDictionary<string, int> logged = null)
        {
            Missions = missions;
            Swaps = swaps;
            Logged = logged ?? new Dictionary<string, int>();
        }

        public int LoggedCount(string swap) => swap != null && Logged.TryGetValue(swap, out int count) ? count : 0;
    }

    /// <summary>"In how many meals did this happen?" for one flag and day, shared by every mission that counts it.</summary>
    public sealed class CheckInCounter
    {
        public string EventType { get; }
        public string LabelKey { get; }
        /// <summary>UI.csv key of the line under the counter, null when none.</summary>
        public string HintKey { get; }
        /// <summary>Meal logs of that day that already carry the flag: the counter starts there.</summary>
        public int Logged { get; }
        /// <summary>New meals that can still be told.</summary>
        public int Max { get; }
        public IReadOnlyList<CheckInMissionRef> Missions { get; }

        public CheckInCounter(string eventType, int logged, IReadOnlyList<CheckInMissionRef> missions)
        {
            EventType = eventType;
            LabelKey = MealFlagLabels.KeyFor(eventType);
            HintKey = MealStepHints.ForFlag(eventType);
            Logged = logged;
            Max = Math.Max(0, CheckInCounterRules.MaxPerDay - logged);
            Missions = missions;
        }
    }

    public sealed class CheckInMissionRef
    {
        public string Code { get; }
        public string Title { get; }
        public DateTime? StartLocal { get; }

        public CheckInMissionRef(string code, string title, DateTime? startLocal)
        {
            Code = code;
            Title = title;
            StartLocal = startLocal;
        }
    }

    /// <summary>A mission still waiting for past days (Home missing-days nudge).</summary>
    public sealed class CheckInWaitingMission
    {
        public string Code { get; }
        public string Title { get; }
        public DateTime? StartLocal { get; }
        /// <summary>Oldest first.</summary>
        public IReadOnlyList<DateTime> Days { get; }

        public CheckInWaitingMission(string code, string title, DateTime? startLocal, IReadOnlyList<DateTime> days)
        {
            Code = code;
            Title = title;
            StartLocal = startLocal;
            Days = days;
        }
    }

    /// <summary>A meal already logged on a day page: shown marked and locked, with what it had.</summary>
    public sealed class CheckInDoneMeal
    {
        public string MealType { get; }
        /// <summary>Questions of that day its logs answer with "yes".</summary>
        public IReadOnlyList<CheckInMealQuestion> Marked { get; }

        public CheckInDoneMeal(string mealType, IReadOnlyList<CheckInMealQuestion> marked)
        {
            MealType = mealType;
            Marked = marked;
        }
    }

    /// <summary>A logged meal with fewer flags than a mission needs per meal: what is missing can still be told, with events.</summary>
    public sealed class CheckInIncompleteMeal
    {
        public CheckInLoggedMeal Meal { get; }
        /// <summary>What it already has: only read.</summary>
        public IReadOnlyList<CheckInMealQuestion> Recorded { get; }
        /// <summary>What can still be told.</summary>
        public IReadOnlyList<CheckInMealQuestion> Missing { get; }
        /// <summary>Flags the meal needs to count.</summary>
        public int Min { get; }

        public CheckInIncompleteMeal(CheckInLoggedMeal meal, IReadOnlyList<CheckInMealQuestion> recorded, IReadOnlyList<CheckInMealQuestion> missing, int min)
        {
            Meal = meal;
            Recorded = recorded;
            Missing = missing;
            Min = min;
        }

        /// <summary>Flags told now, in the order they are asked; none when unanswered.</summary>
        public IReadOnlyList<string> Told(CheckInMealDayAnswer answer) => answer.LoggedMeals.TryGetValue(Meal.Id, out HashSet<string> told)
            ? Missing.Select(q => q.EventType).Where(told.Contains).ToList()
            : new List<string>();
    }

    /// <summary>What a day page still has to ask.</summary>
    [Flags]
    public enum CheckInPending
    {
        None = 0,
        Questions = 1,
        Counters = 2,
        Swaps = 4,
        Meals = 8
    }

    public sealed class CheckInMealDay
    {
        public DateTime Day { get; }
        public bool HasAnyLog { get; }
        public IReadOnlyList<string> OpenMealTypes { get; }
        /// <summary>Logged meals shown next to the open ones; empty when the page asks for no meal.</summary>
        public IReadOnlyList<CheckInDoneMeal> DoneMeals { get; }
        /// <summary>Logged meals a mission can't count yet, one per meal log. They aren't in <see cref="DoneMeals"/>.</summary>
        public IReadOnlyList<CheckInIncompleteMeal> IncompleteMeals { get; }
        /// <summary>The page has meals to tell or to complete.</summary>
        public bool AsksMeals => OpenMealTypes.Count > 0 || IncompleteMeals.Count > 0;
        public IReadOnlyList<CheckInMealQuestion> Questions { get; }
        /// <summary>UI.csv keys of what the missions asked that day want (see <see cref="MealStepHints"/>).</summary>
        public IReadOnlyList<string> HintKeys { get; }
        /// <summary>Day-level questions, shown above the meals.</summary>
        public IReadOnlyList<CheckInDayQuestion> DayQuestions { get; }
        /// <summary>Missions not answered for this day, when it has no meal log either (Home nudge).</summary>
        public IReadOnlyList<CheckInMissionRef> Waiting { get; }
        /// <summary>The day's swap question, null when no swap mission is asked per day that day.</summary>
        public CheckInSwapQuestion SwapQuestion { get; }
        /// <summary>The day's counters, in mission order.</summary>
        public IReadOnlyList<CheckInCounter> Counters { get; }
        /// <summary>Missions asked on the day's open and incomplete meals.</summary>
        public IReadOnlyList<CheckInMissionRef> MealMissions { get; }
        /// <summary>Parts of the page with a mission not answered for this day yet.</summary>
        public CheckInPending Pending { get; }
        /// <summary>Nothing on the page is pending: the day is only opened from the day strip, to add to it.</summary>
        public bool IsDecided => Pending == CheckInPending.None;

        public CheckInMealDay(DateTime day, bool hasAnyLog, IReadOnlyList<string> openMealTypes, IReadOnlyList<CheckInMealQuestion> questions,
            IReadOnlyList<string> hintKeys = null, IReadOnlyList<CheckInDayQuestion> dayQuestions = null, IReadOnlyList<CheckInMissionRef> waiting = null,
            CheckInSwapQuestion swapQuestion = null, CheckInPending pending = CheckInPending.Questions, IReadOnlyList<CheckInCounter> counters = null,
            IReadOnlyList<CheckInMissionRef> mealMissions = null, IReadOnlyList<CheckInDoneMeal> doneMeals = null,
            IReadOnlyList<CheckInIncompleteMeal> incompleteMeals = null)
        {
            IncompleteMeals = incompleteMeals ?? Array.Empty<CheckInIncompleteMeal>();
            DoneMeals = doneMeals ?? Array.Empty<CheckInDoneMeal>();
            MealMissions = mealMissions ?? Array.Empty<CheckInMissionRef>();
            SwapQuestion = swapQuestion;
            Counters = counters ?? Array.Empty<CheckInCounter>();
            Pending = pending;
            Day = day;
            HasAnyLog = hasAnyLog;
            OpenMealTypes = openMealTypes;
            Questions = questions;
            HintKeys = hintKeys ?? Array.Empty<string>();
            DayQuestions = dayQuestions ?? Array.Empty<CheckInDayQuestion>();
            Waiting = waiting ?? Array.Empty<CheckInMissionRef>();
        }

        public IReadOnlyList<CheckInMealQuestion> QuestionsFor(string mealType) => Questions.Where(q => q.AppliesTo(mealType)).ToList();
    }

    public sealed class CheckInMissionStep
    {
        private static readonly IReadOnlyCollection<string> NoValues = Array.Empty<string>();

        public string MissionCode { get; }
        public string MissionTitle { get; }
        public MissionReportStep Step { get; }
        /// <summary>Mission start: day events are never dated before it.</summary>
        public DateTime? StartLocal { get; }
        /// <summary>DayChecklist: days of the window that don't count yet, oldest first. Empty for other steps.</summary>
        public IReadOnlyList<DateTime> OpenDays { get; }
        /// <summary>DayChecklist: values already recorded per day (shown locked).</summary>
        public IReadOnlyDictionary<DateTime, HashSet<string>> RecordedValues { get; }
        /// <summary>Product steps: foods already reported from the product detail since the mission started.</summary>
        public int FromProducts { get; }

        public CheckInMissionStep(string missionCode, string missionTitle, MissionReportStep step, DateTime? startLocal = null,
            IReadOnlyList<DateTime> openDays = null, IReadOnlyDictionary<DateTime, HashSet<string>> recordedValues = null, int fromProducts = 0)
        {
            FromProducts = fromProducts;
            MissionCode = missionCode;
            MissionTitle = missionTitle;
            Step = step;
            StartLocal = startLocal;
            OpenDays = openDays ?? Array.Empty<DateTime>();
            RecordedValues = recordedValues ?? new Dictionary<DateTime, HashSet<string>>();
        }

        public IReadOnlyCollection<string> RecordedValuesFor(DateTime day) =>
            RecordedValues.TryGetValue(day.Date, out HashSet<string> values) ? values : NoValues;
    }

    /// <summary>One step of the check-in: its kind and the index of its item in the plan's list of that kind.</summary>
    public readonly struct CheckInStepRef
    {
        public CheckInStepKind Kind { get; }
        public int Index { get; }

        public CheckInStepRef(CheckInStepKind kind, int index)
        {
            Kind = kind;
            Index = index;
        }
    }

    public sealed class CheckInPlan
    {
        public static readonly CheckInPlan Empty = new CheckInPlan(new List<CheckInMealDay>(), new List<CheckInMissionStep>());

        /// <summary>Missions with nothing left to ask that only wait for their window to end (told on an up-to-date check-in).</summary>
        public IReadOnlyList<CheckInMissionRef> Secured { get; }
        /// <summary>Every mission the user can still report, also those with nothing left to ask (result after sending).</summary>
        public IReadOnlyList<CheckInMissionRef> ActiveMissions { get; }

        /// <summary>Today first, then most recent first: a lower index is asked earlier.</summary>
        public List<CheckInMealDay> MealDays { get; }
        public List<CheckInMissionStep> MissionSteps { get; }

        /// <summary>Local day the plan was made on: it stays "today" even if midnight passes before sending.</summary>
        public DateTime Today { get; }
        /// <summary>Moment the plan was made, default when unknown: answers are dated with it.</summary>
        public DateTime NowLocal { get; }
        /// <summary>First day of the window of the missions asked.</summary>
        public DateTime FirstDay { get; }
        /// <summary>Order of the check-in: today, week steps, catch-up (with pending past days), past days.</summary>
        public IReadOnlyList<CheckInStepRef> Steps { get; }
        /// <summary>Past days still to be told about.</summary>
        public int PastDayCount { get; }

        public int StepCount => Steps.Count;
        public bool IsEmpty => StepCount == 0;

        public CheckInPlan(List<CheckInMealDay> mealDays, List<CheckInMissionStep> missionSteps,
            IReadOnlyList<CheckInMissionRef> secured = null, IReadOnlyList<CheckInMissionRef> activeMissions = null,
            DateTime today = default, DateTime firstDay = default, DateTime nowLocal = default)
        {
            NowLocal = nowLocal;
            Today = today.Date;
            FirstDay = firstDay.Date;
            Secured = secured ?? Array.Empty<CheckInMissionRef>();
            ActiveMissions = activeMissions ?? Array.Empty<CheckInMissionRef>();
            MealDays = mealDays;
            MissionSteps = missionSteps;
            PastDayCount = mealDays.Count(d => d.Day < Today && !d.IsDecided);

            var steps = new List<CheckInStepRef>();
            steps.AddRange(Refs(CheckInStepKind.MealDay, mealDays.Count).Where(s => mealDays[s.Index].Day >= Today));
            steps.AddRange(Refs(CheckInStepKind.MissionStep, missionSteps.Count));
            if (PastDayCount > 0)
            {
                steps.Add(new CheckInStepRef(CheckInStepKind.CatchUp, 0));
            }
            steps.AddRange(Refs(CheckInStepKind.MealDay, mealDays.Count).Where(s => mealDays[s.Index].Day < Today));
            Steps = steps;
        }

        private static IEnumerable<CheckInStepRef> Refs(CheckInStepKind kind, int count) =>
            Enumerable.Range(0, count).Select(i => new CheckInStepRef(kind, i));

        /// <summary>Step of a day's page, -1 when the day has none.</summary>
        public int StepOfDay(DateTime day)
        {
            for (int i = 0; i < Steps.Count; i++)
            {
                if (Steps[i].Kind == CheckInStepKind.MealDay && MealDays[Steps[i].Index].Day == day.Date)
                {
                    return i;
                }
            }
            return -1;
        }

        /// <summary>A day page with nothing pending.</summary>
        public bool IsDecidedDay(int step) =>
            step >= 0 && step < Steps.Count && Steps[step].Kind == CheckInStepKind.MealDay && MealDays[Steps[step].Index].IsDecided;

        /// <summary>A past day with nothing pending: Next and Back pass over it.</summary>
        public bool IsDecidedPastDay(int step) => IsDecidedDay(step) && MealDays[Steps[step].Index].Day < Today;

        /// <summary>First step with something to ask (today's page may be answered already); -1 when none is left.</summary>
        public int FirstOpenStep
        {
            get
            {
                for (int i = 0; i < Steps.Count; i++)
                {
                    if (!IsDecidedDay(i))
                    {
                        return i;
                    }
                }
                return -1;
            }
        }

        /// <summary>
        /// Past days the user hasn't told anything about: no meal log at all, or an open colours day.
        /// Days before <paramref name="notBeforeLocal"/> (e.g. when the quest was first seen) don't count.
        /// </summary>
        public int PendingPastDays(DateTime nowLocal, DateTime? notBeforeLocal = null)
        {
            DateTime today = nowLocal.Date;
            DateTime first = notBeforeLocal?.Date ?? DateTime.MinValue;
            return MealDays.Where(d => d.Waiting.Count > 0).Select(d => d.Day)
                .Concat(MissionSteps.Where(s => s.Step.Type == MissionStepType.DayChecklist)
                    .SelectMany(s => s.OpenDays.Where(d => s.RecordedValuesFor(d).Count == 0)))
                .Where(d => d < today && d >= first)
                .Distinct()
                .Count();
        }

        /// <summary>The pending past days of <see cref="PendingPastDays"/>, per mission waiting for them.</summary>
        public IReadOnlyList<CheckInWaitingMission> WaitingMissions(DateTime nowLocal, DateTime? notBeforeLocal = null)
        {
            DateTime today = nowLocal.Date;
            DateTime first = notBeforeLocal?.Date ?? DateTime.MinValue;
            var pending = new List<(CheckInMissionRef Mission, DateTime Day)>();
            foreach (CheckInMealDay day in MealDays.OrderBy(d => d.Day))
            {
                pending.AddRange(day.Waiting.Select(m => (m, day.Day)));
            }
            foreach (CheckInMissionStep step in MissionSteps.Where(s => s.Step.Type == MissionStepType.DayChecklist))
            {
                var mission = new CheckInMissionRef(step.MissionCode, step.MissionTitle, step.StartLocal);
                pending.AddRange(step.OpenDays.Where(d => step.RecordedValuesFor(d).Count == 0).Select(d => (mission, d)));
            }

            return pending
                .Where(p => p.Day < today && p.Day >= first)
                .GroupBy(p => p.Mission.Code, StringComparer.OrdinalIgnoreCase)
                .Select(g => new CheckInWaitingMission(g.Key, g.First().Mission.Title, g.First().Mission.StartLocal,
                    g.Select(p => p.Day.Date).Distinct().OrderBy(d => d).ToList()))
                .ToList();
        }
    }

    public sealed class CheckInMealDayAnswer
    {
        /// <summary>Meal type → checked event types. A key present means the meal was chosen.</summary>
        public readonly Dictionary<string, HashSet<string>> Meals = new Dictionary<string, HashSet<string>>();
        /// <summary>Incomplete logged meals: meal log id → flags told now. A key with none means "Nothing to add".</summary>
        public readonly Dictionary<string, HashSet<string>> LoggedMeals = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        /// <summary>Day questions: mission code → chosen option index.</summary>
        public readonly Dictionary<string, int> DayAnswers = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        /// <summary>Swap question: swap → new units told (chips 0/1, counters up to their max).</summary>
        public readonly Dictionary<string, int> Swaps = new Dictionary<string, int>(StringComparer.Ordinal);
        /// <summary>Swap question answered "No".</summary>
        public bool NoSwaps;
        /// <summary>Counters: flag → new meals told.</summary>
        public readonly Dictionary<string, int> Counters = new Dictionary<string, int>(StringComparer.Ordinal);
        /// <summary>Counters answered "Nothing to add".</summary>
        public bool NothingToAdd;
    }

    public sealed class CheckInAnswers
    {
        public readonly List<CheckInMealDayAnswer> MealDays = new List<CheckInMealDayAnswer>();
        public readonly List<MissionStepAnswer> MissionSteps = new List<MissionStepAnswer>();

        public static CheckInAnswers For(CheckInPlan plan)
        {
            var answers = new CheckInAnswers();
            foreach (CheckInMealDay _ in plan.MealDays)
            {
                answers.MealDays.Add(new CheckInMealDayAnswer());
            }
            foreach (CheckInMissionStep missionStep in plan.MissionSteps)
            {
                var answer = new MissionStepAnswer();
                // A product checklist opens with one product ready to fill
                if (missionStep.Step.Type == MissionStepType.ProductChecklist)
                {
                    answer.Products.Add(new HashSet<int>());
                }
                answers.MissionSteps.Add(answer);
            }
            return answers;
        }
    }
}
