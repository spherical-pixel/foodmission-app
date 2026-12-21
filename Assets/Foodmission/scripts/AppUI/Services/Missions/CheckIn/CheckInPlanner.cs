using System;
using System.Collections.Generic;
using System.Linq;

namespace eu.foodmission.platform
{
    /// <summary>Decides what the check-in asks (spec §3.9). Pure.</summary>
    public static class CheckInPlanner
    {
        private sealed class MealContribution
        {
            public string Code;
            public string Title;
            public string EventType;
            public IReadOnlyList<string> MealTypes;
            public int Order;
            public DateTime? Start;
            public string HintKey;
            public int MinPerMeal;
        }

        public static CheckInPlan Plan(CheckInInputs inputs)
        {
            var mealByDay = new SortedDictionary<DateTime, List<MealContribution>>();
            var dayQuestions = new List<(CheckInMission Mission, MissionReportStep Step, IReadOnlyList<DateTime> Window, int? Remaining)>();
            var counterSteps = new List<(CheckInMission Mission, MissionReportStep Step, IReadOnlyList<DateTime> Window)>();
            var missionSteps = new List<CheckInMissionStep>();
            var swapMissions = new List<(CheckInSwapMission Mission, IReadOnlyList<DateTime> Window)>();
            var secured = new List<CheckInMissionRef>();
            int order = 0;

            var askable = new List<CheckInMission>();
            foreach (CheckInMission mission in inputs.Missions)
            {
                if (!IsAskable(mission, inputs.NowLocal))
                {
                    continue;
                }

                if (MissionProgressState.IsSecured(mission.Interaction, mission.Progress * 100f))
                {
                    secured.Add(new CheckInMissionRef(mission.Code, mission.Title, mission.StartLocal));
                    continue;
                }
                askable.Add(mission);
            }
            // Swaps join the meal block when another mission of the quest asks per meal anyway (spec 2026-10-27 swaps §4)
            bool mealsAsked = askable.Any(m => m.Interaction.Steps.Any(s => s.Type == MissionStepType.MealReport));

            // With meat asked per meal in this check-in (M.B1.1), those answers count for the meat questions too
            MissionReportStep mealMeat = askable.SelectMany(m => m.Interaction.Steps)
                .FirstOrDefault(s => s.Type == MissionStepType.MealReport && s.Options.Any(o => o.EventType == ClientEventTypes.MealMeatConsumed));

            foreach (CheckInMission mission in askable)
            {
                IReadOnlyList<DateTime> window = MissionReportDays.Allowed(mission.StartLocal, inputs.NowLocal);
                foreach (MissionReportStep catalogStep in mission.Interaction.Steps)
                {
                    MissionReportStep step = catalogStep.Type == MissionStepType.DaySwaps && mealsAsked ? MissionSwaps.AsMealReport(catalogStep)
                        : catalogStep.DayQuestion?.CountedOption != null && mealMeat != null ? mealMeat
                        : catalogStep;
                    switch (step.Type)
                    {
                        case MissionStepType.MealReport:
                            IEnumerable<string> events = step.EventType != null
                                ? new[] { step.EventType }
                                : step.Options.Select(o => o.EventType);
                            foreach (string eventType in events)
                            {
                                int eventOrder = order++;
                                foreach (DateTime day in window)
                                {
                                    if (!mealByDay.TryGetValue(day, out List<MealContribution> list))
                                    {
                                        list = new List<MealContribution>();
                                        mealByDay[day] = list;
                                    }
                                    list.Add(new MealContribution
                                    {
                                        Code = mission.Code, Title = mission.Title, EventType = eventType, MealTypes = step.MealTypes, Order = eventOrder, Start = mission.StartLocal,
                                        HintKey = MealStepHints.KeyFor(step), MinPerMeal = step.MinPerMeal
                                    });
                                }
                            }
                            break;

                        case MissionStepType.DayQuestion:
                            DayQuestionSpec spec = step.DayQuestion;
                            if (spec == null)
                            {
                                break;
                            }
                            int? remaining = null;
                            if (!spec.HasLimit)
                            {
                                // Missions that resolve at window end reach progress 1 before they complete
                                remaining = Math.Max(0, step.MaxCount - (int)Math.Floor(mission.Progress * step.MaxCount + 0.0001f));
                                if (remaining == 0)
                                {
                                    break;
                                }
                            }
                            dayQuestions.Add((mission, step, window, remaining));
                            break;

                        case MissionStepType.DayCounter:
                            counterSteps.Add((mission, step, window));
                            break;

                        case MissionStepType.DaySwaps:
                            CheckInSwapMission swapMission = SwapMissionFor(mission, step, inputs);
                            if (swapMission != null)
                            {
                                swapMissions.Add((swapMission, window));
                            }
                            break;

                        case MissionStepType.DayChecklist:
                            inputs.RecordedValues.TryGetValue(step.EventType, out Dictionary<DateTime, HashSet<string>> recordedByDay);
                            var recorded = new Dictionary<DateTime, HashSet<string>>();
                            foreach (DateTime day in window)
                            {
                                if (recordedByDay != null && recordedByDay.TryGetValue(day, out HashSet<string> values) && values.Count > 0)
                                {
                                    recorded[day] = values;
                                }
                            }
                            List<DateTime> openDays = window
                                .Where(d => !ChecklistRule.Counts(step.Checklist, ChecklistRule.IndexesOf(step.Checklist, recorded.TryGetValue(d, out HashSet<string> v) ? v : null)))
                                .ToList();
                            if (openDays.Count > 0)
                            {
                                missionSteps.Add(new CheckInMissionStep(mission.Code, mission.Title, step, mission.StartLocal, openDays, recorded));
                            }
                            break;

                        default:
                            missionSteps.Add(new CheckInMissionStep(mission.Code, mission.Title, step, mission.StartLocal,
                                fromProducts: FromProducts(inputs, step, mission.StartLocal)));
                            break;
                    }
                }
            }

            var allDays = new SortedSet<DateTime>(mealByDay.Keys);
            allDays.UnionWith(dayQuestions.SelectMany(q => q.Window));
            allDays.UnionWith(swapMissions.SelectMany(m => m.Window));
            allDays.UnionWith(counterSteps.SelectMany(m => m.Window));
            var mealDays = new List<CheckInMealDay>();
            // Today first, then most recent first (spec 2026-12-10 §5.1)
            foreach (DateTime dayKey in allDays.Reverse())
            {
                var entry = new KeyValuePair<DateTime, List<MealContribution>>(dayKey,
                    mealByDay.TryGetValue(dayKey, out List<MealContribution> contributions) ? contributions : new List<MealContribution>());
                inputs.LoggedMealTypes.TryGetValue(entry.Key, out HashSet<string> logged);
                logged ??= new HashSet<string>();
                // A fully logged day keeps only its day questions
                bool mealsClosed = CheckInMealTypes.Main.All(logged.Contains);

                List<CheckInMealQuestion> questions = entry.Value
                    .GroupBy(c => c.EventType)
                    .Select(g => new
                    {
                        EventType = g.Key,
                        Order = g.Min(c => c.Order),
                        // Restricted only if every contributing mission restricts it to the same meal type
                        Only = g.All(c => c.MealTypes.Count == 1) && g.Select(c => c.MealTypes[0]).Distinct().Count() == 1 ? g.First().MealTypes[0] : null,
                        MealTypes = CheckInMealTypes.All.Where(t => g.Any(c => Counts(c, t))).ToArray()
                    })
                    .Where(q => q.MealTypes.Length > 0)
                    .OrderBy(q => q.EventType.StartsWith("SWAP_", StringComparison.Ordinal) ? 1 : 0)
                    .ThenBy(q => q.Order)
                    .Select(q => new CheckInMealQuestion(q.EventType, q.Only, q.MealTypes))
                    .ToList();

                bool isToday = entry.Key == inputs.NowLocal.Date;
                string[] open = mealsClosed
                    ? Array.Empty<string>()
                    : CheckInMealTypes.All
                        .Where(t => !logged.Contains(t) && questions.Any(q => q.AppliesTo(t)))
                        .ToArray();
                List<CheckInCounter> counters = CountersFor(counterSteps, dayQuestions, entry.Key, inputs, out HashSet<string> joined);
                List<CheckInDayQuestion> dayAsked = DayQuestionsFor(dayQuestions, entry.Key, inputs, logged, open, questions, joined, !isToday && mealsClosed);
                CheckInSwapQuestion swapQuestion = SwapQuestionFor(swapMissions, entry.Key, inputs);
                List<CheckInIncompleteMeal> incomplete = IncompleteMealsFor(inputs, dayKey, entry.Value, questions);
                if (open.Length == 0 && incomplete.Count == 0 && dayAsked.Count == 0 && swapQuestion == null && counters.Count == 0)
                {
                    continue;
                }
                bool asksMeals = open.Length > 0 || incomplete.Count > 0;
                if (!asksMeals)
                {
                    questions = new List<CheckInMealQuestion>();
                }
                // Only missions still asked on one of the open or incomplete meals that day
                bool Asked(MealContribution c) => open.Any(t => Counts(c, t)) || (c.MinPerMeal > 0 && incomplete.Any(m => CountsFor(c, m.Meal)));
                string[] hints = entry.Value
                    .Where(c => c.HintKey != null && Asked(c))
                    .OrderBy(c => c.Order)
                    .Select(c => c.HintKey)
                    .Distinct()
                    .ToArray();
                bool Undecided(string code) => !IsDecided(inputs, code, dayKey);
                List<CheckInMissionRef> mealMissions = entry.Value
                    .Where(Asked)
                    .OrderBy(c => c.Order)
                    .Select(c => new CheckInMissionRef(c.Code, c.Title, c.Start))
                    .GroupBy(m => m.Code, StringComparer.OrdinalIgnoreCase)
                    .Select(g => g.First())
                    .ToList();
                List<CheckInMissionRef> counterMissions = counters.SelectMany(c => c.Missions).ToList();
                // Nothing to add to a past day with its three main meals logged, unless the user opens it from the strip
                bool countersPending = (isToday || !mealsClosed) && counterMissions.Any(m => Undecided(m.Code));
                CheckInPending pending =
                    (dayAsked.Any(q => !q.IsDecided) ? CheckInPending.Questions : CheckInPending.None) |
                    (countersPending ? CheckInPending.Counters : CheckInPending.None) |
                    (swapQuestion != null && swapQuestion.Missions.Any(m => Undecided(m.Code)) ? CheckInPending.Swaps : CheckInPending.None) |
                    (mealMissions.Any(m => Undecided(m.Code)) ? CheckInPending.Meals : CheckInPending.None);
                // A day with a meal log was told about (Home nudge): only empty days are waiting. Swaps are optional
                var waiting = new List<CheckInMissionRef>();
                if (logged.Count == 0)
                {
                    waiting = dayAsked.Select(q => new CheckInMissionRef(q.MissionCode, q.MissionTitle, q.StartLocal))
                        .Concat(mealMissions)
                        .Concat(counterMissions)
                        .Where(m => Undecided(m.Code))
                        .GroupBy(m => m.Code, StringComparer.OrdinalIgnoreCase)
                        .Select(g => g.First())
                        .ToList();
                }
                mealDays.Add(new CheckInMealDay(entry.Key, logged.Count > 0, open, questions, hints, dayAsked, waiting, swapQuestion, pending, counters, mealMissions,
                    asksMeals ? DoneMealsFor(inputs, dayKey, entry.Value, questions, incomplete) : null, incomplete));
            }

            DateTime today = inputs.NowLocal.Date;
            DateTime firstDay = askable.Select(m => MissionReportDays.Allowed(m.StartLocal, inputs.NowLocal)[0]).DefaultIfEmpty(today).Min();
            return new CheckInPlan(mealDays, missionSteps, secured,
                inputs.Missions.Select(m => new CheckInMissionRef(m.Code, m.Title, m.StartLocal)).ToList(), today, firstDay, inputs.NowLocal);
        }

        /// <summary>Reportable and before its deadline (past it nothing counts any more; the backend fails it within the hour).</summary>
        private static bool IsAskable(CheckInMission mission, DateTime nowLocal) =>
            mission != null && mission.Interaction.CanReport &&
            !(mission.StartLocal.HasValue && nowLocal >= MissionDeadlines.DeadlineLocal(mission.StartLocal.Value));

        /// <summary>The user already answered for this mission and day.</summary>
        private static bool IsDecided(CheckInInputs inputs, string missionCode, DateTime day) =>
            inputs.DecidedDays.TryGetValue(missionCode, out HashSet<DateTime> decided) && decided.Contains(day);

        /// <summary>
        /// Counters of a day, one per flag whatever the missions behind it (spec 2026-12-10 §4.1). A flag-day question that
        /// shares a flag with them (M.B5.5 next to B5.1 / B5.2) is answered by them: its missing flags get a counter too,
        /// and its mission is returned in <paramref name="joined"/>. Empty when no counter has room left.
        /// </summary>
        private static List<CheckInCounter> CountersFor(
            List<(CheckInMission Mission, MissionReportStep Step, IReadOnlyList<DateTime> Window)> counterSteps,
            List<(CheckInMission Mission, MissionReportStep Step, IReadOnlyList<DateTime> Window, int? Remaining)> dayQuestions,
            DateTime day, CheckInInputs inputs, out HashSet<string> joined)
        {
            joined = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var rows = new List<(string Flag, List<CheckInMissionRef> Missions)>();
            void Add(string flag, CheckInMission mission)
            {
                int row = rows.FindIndex(r => r.Flag == flag);
                if (row < 0)
                {
                    rows.Add((flag, new List<CheckInMissionRef>()));
                    row = rows.Count - 1;
                }
                rows[row].Missions.Add(new CheckInMissionRef(mission.Code, mission.Title, mission.StartLocal));
            }

            foreach (var (mission, step, _) in counterSteps.Where(c => c.Window.Contains(day)))
            {
                foreach (MissionStepOption option in step.Options)
                {
                    Add(option.EventType, mission);
                }
            }
            foreach (var (mission, step, window, _) in dayQuestions)
            {
                DayQuestionSpec spec = step.DayQuestion;
                List<string> flags = spec.CountingOptions.Select(i => step.Options[i].EventType).ToList();
                if (window.Contains(day) && spec.Coverage == DayCoverage.FlagDay && !spec.HasLimit && rows.Any(r => flags.Contains(r.Flag)))
                {
                    flags.ForEach(flag => Add(flag, mission));
                    joined.Add(mission.Code);
                }
            }

            List<CheckInCounter> counters = rows.Select(r => new CheckInCounter(r.Flag, inputs.LoggedCount(day, r.Flag, EarliestStart(r.Missions.Select(m => m.StartLocal))), r.Missions)).ToList();
            return counters.Any(c => c.Max > 0) ? counters : new List<CheckInCounter>();
        }

        /// <summary>Day questions still open on this day (spec 2026-10-27 §6), in mission order.</summary>
        private static List<CheckInDayQuestion> DayQuestionsFor(
            List<(CheckInMission Mission, MissionReportStep Step, IReadOnlyList<DateTime> Window, int? Remaining)> dayQuestions,
            DateTime day, CheckInInputs inputs, HashSet<string> logged, string[] openMeals, List<CheckInMealQuestion> mealQuestions,
            HashSet<string> answeredByCounters, bool pastMealsClosed)
        {
            var asked = new List<CheckInDayQuestion>();
            foreach (var (mission, step, window, remaining) in dayQuestions)
            {
                if (!window.Contains(day) || answeredByCounters.Contains(mission.Code))
                {
                    continue;
                }

                DayQuestionSpec spec = step.DayQuestion;
                bool isDecided = IsDecided(inputs, mission.Code, day);
                bool dayHasLog = logged.Count > 0 && !IsOnlyLoggedBefore(inputs, day, mission.StartLocal);
                int loggedUnits = spec.CountedOption.HasValue ? inputs.LoggedCount(day, step.Options[spec.CountedOption.Value].EventType, mission.StartLocal) : 0;
                IReadOnlyList<string> mealsToLog = Array.Empty<string>();
                bool open;
                bool isLost = false;
                IReadOnlyList<CheckInLoggedMeal> unflaggedMeals = null;
                if (spec.MealTypes.Count > 0)
                {
                    mealsToLog = MealsToLog(step, day, inputs, logged, mission.StartLocal, out isLost);
                    open = mealsToLog.Count > 0 || isLost;
                    isDecided |= isLost;
                }
                else if (spec.CountedOption.HasValue)
                {
                    // One logged meal says nothing about the others
                    open = true;
                    isDecided |= pastMealsClosed && dayHasLog;
                }
                else if (spec.Coverage == DayCoverage.FlagDay)
                {
                    open = !spec.CountingOptions
                        .Select(i => step.Options[i].EventType)
                        .Any(e => inputs.CoveredEventDays.TryGetValue(e, out HashSet<DateTime> covered) && covered.Contains(day));
                }
                else if (spec.AllMeals)
                {
                    // Still needed for new meals, and for the ones logged without the flag: each of them blocks the mission
                    string flag = step.Options[spec.CountingOptions[0]].EventType;
                    List<CheckInLoggedMeal> meals = inputs.LoggedMeals
                        .Where(m => m.Id != null && m.AtLocal.Date == day && CountsFrom(mission.StartLocal, m)).ToList();
                    unflaggedMeals = meals.Where(m => !HasFlag(inputs, m, flag)).ToList();
                    open = !dayHasLog || openMeals.Length > 0 || unflaggedMeals.Count > 0;
                    // A "Yes" flags them all: one without it next to flagged ones was logged after the answer
                    isDecided &= unflaggedMeals.Count == 0 || unflaggedMeals.Count == meals.Count;
                }
                else
                {
                    // A logged day counts until meat is logged: one log says nothing about the meals still missing
                    open = !step.Options.Where((o, i) => !spec.CountingOptions.Contains(i))
                        .Any(o => inputs.LoggedCount(day, o.EventType, mission.StartLocal) > 0);
                    isDecided |= pastMealsClosed && dayHasLog;
                }
                // "Had meat?" asked per meal answers the day question too
                bool derivedFromMeals = !spec.HasLimit && openMeals.Length > 0 &&
                    step.Options.Any(o => o.EventType == ClientEventTypes.MealMeatConsumed) &&
                    mealQuestions.Any(q => q.EventType == ClientEventTypes.MealMeatConsumed);
                if (open)
                {
                    asked.Add(new CheckInDayQuestion(mission.Code, mission.Title, step, mission.StartLocal, remaining, derivedFromMeals,
                        loggedUnits, dayHasLog, isDecided, mealsToLog, isLost, unflaggedMeals));
                }
            }
            return asked;
        }

        /// <summary>Earliest start of the missions sharing a counter or swap, null when one has none: later ones can't undo what it counted.</summary>
        private static DateTime? EarliestStart(IEnumerable<DateTime?> starts)
        {
            List<DateTime?> all = starts.ToList();
            return all.Any(s => !s.HasValue) ? null : all.Min();
        }

        /// <summary>The rules ignore what was logged before the mission started.</summary>
        private static bool CountsFrom(DateTime? startLocal, CheckInLoggedMeal meal) => !startLocal.HasValue || meal.AtLocal >= startLocal.Value;

        /// <summary>The flag counts for this meal: told when logging it or afterwards with an event.</summary>
        private static bool HasFlag(CheckInInputs inputs, CheckInLoggedMeal meal, string flag) => meal.Flags.Contains(flag) ||
            (inputs.MealsFlaggedByEvent.TryGetValue(flag, out HashSet<string> ids) && ids.Contains(meal.Id));

        /// <summary>Start day whose meal logs are all from before the start: for this mission the day has no log.</summary>
        private static bool IsOnlyLoggedBefore(CheckInInputs inputs, DateTime day, DateTime? startLocal)
        {
            List<CheckInLoggedMeal> meals = inputs.LoggedMeals.Where(m => m.AtLocal.Date == day).ToList();
            return meals.Count > 0 && !meals.Any(m => CountsFrom(startLocal, m));
        }

        /// <summary>
        /// Meals a "Yes" would log for a question about certain meals (spec 2026-12-10 §4.3);
        /// empty when the day is already settled by its logs. When every meal must carry the flag, one logged without it
        /// loses the day (<paramref name="isLost"/>) and the logged ones aren't sent again; otherwise only a meal with the flag settles it.
        /// </summary>
        private static IReadOnlyList<string> MealsToLog(MissionReportStep step, DateTime day, CheckInInputs inputs, HashSet<string> logged, DateTime? startLocal, out bool isLost)
        {
            DayQuestionSpec spec = step.DayQuestion;
            string flag = step.Options[spec.CountingOptions[0]].EventType;
            List<CheckInLoggedMeal> meals = inputs.LoggedMeals.Where(m => m.AtLocal.Date == day && spec.MealTypes.Contains(m.TypeOfMeal) && CountsFrom(startLocal, m)).ToList();
            isLost = spec.HasLimit && meals.Any(m => !m.Flags.Contains(flag));
            if (isLost || (!spec.HasLimit && meals.Any(m => m.Flags.Contains(flag))))
            {
                return Array.Empty<string>();
            }
            return spec.MealTypes.Where(t => !(spec.HasLimit && logged.Contains(t))).ToList();
        }

        /// <summary>What a swap mission still needs (spec 2026-10-27 swaps §6); null when nothing.</summary>
        private static CheckInSwapMission SwapMissionFor(CheckInMission mission, MissionReportStep step, CheckInInputs inputs)
        {
            SwapQuestionSpec spec = step.DaySwaps;
            if (spec == null)
            {
                return null;
            }
            List<string> swaps = step.Options.Select(o => o.EventType).Where(e => e != null).ToList();
            if (spec.IsLevels)
            {
                // Progress only says how many levels are done: the swaps logged since the start say which
                var counted = new HashSet<string>(inputs.LoggedSwaps
                    .Where(l => !mission.StartLocal.HasValue || l.AtLocal >= mission.StartLocal.Value)
                    .Select(l => l.Swap), StringComparer.Ordinal);
                List<int> missing = Enumerable.Range(0, spec.Levels.Count).Where(i => !spec.Levels[i].Any(counted.Contains)).ToList();
                return missing.Count == 0 ? null : new CheckInSwapMission(mission.Code, mission.Title, mission.StartLocal, spec, swaps, null, missing);
            }

            int remaining = Math.Max(0, spec.Target - (int)Math.Floor(mission.Progress * spec.Target + 0.0001f));
            return remaining == 0 ? null : new CheckInSwapMission(mission.Code, mission.Title, mission.StartLocal, spec, swaps, remaining);
        }

        /// <summary>The swap question of a day, shared by the swap missions still asked that day; null when none.</summary>
        private static CheckInSwapQuestion SwapQuestionFor(List<(CheckInSwapMission Mission, IReadOnlyList<DateTime> Window)> swapMissions,
            DateTime day, CheckInInputs inputs)
        {
            List<CheckInSwapMission> missions = swapMissions
                .Where(m => m.Window.Contains(day))
                .Select(m => m.Mission)
                .ToList();
            if (missions.Count == 0)
            {
                return null;
            }

            List<string> swaps = missions.SelectMany(m => m.Swaps).Distinct().OrderBy(MissionSwaps.OrderOf).ToList();
            var logged = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var (atLocal, swap) in inputs.LoggedSwaps)
            {
                DateTime? since = EarliestStart(missions.Where(m => m.Swaps.Contains(swap)).Select(m => m.StartLocal));
                if (atLocal.Date == day && swaps.Contains(swap) && (!since.HasValue || atLocal >= since.Value))
                {
                    logged[swap] = logged.TryGetValue(swap, out int count) ? count + 1 : 1;
                }
            }
            // Every swap still needed is at the day's cap: nothing left to add
            bool hasRoom = missions.Any(m => m.Swaps.Any(swap =>
                (!m.Spec.IsLevels || m.MissingLevels.Any(level => m.Spec.Levels[level].Contains(swap))) &&
                (!logged.TryGetValue(swap, out int count) || count < MissionSwaps.MaxPerDay)));
            return hasRoom ? new CheckInSwapQuestion(missions, swaps, logged) : null;
        }

        /// <summary>
        /// Whether a meal of this type on this day would count for the contributing mission: right meal type, and
        /// dated (<see cref="MissionReportDays.TimestampFor"/>) at or after the mission start, since rules ignore earlier events.
        /// </summary>
        /// <summary>
        /// Foods reported from the product detail since the mission started that count for this step: matching its fixed
        /// metadata and, for checklists, satisfying the rule with what was reported for that food.
        /// </summary>
        private static int FromProducts(CheckInInputs inputs, MissionReportStep step, DateTime? startLocal)
        {
            var types = new HashSet<string>(ProductMissionPlanner.EventTypesOf(step), StringComparer.Ordinal);
            IEnumerable<IGrouping<string, CheckInProductReport>> byFood = inputs.ProductReports
                .Where(r => types.Contains(r.EventType) && (!startLocal.HasValue || r.AtLocal >= startLocal.Value) && MatchesFixedMetadata(step, r))
                .GroupBy(r => r.Id, StringComparer.Ordinal);
            if (step.Type != MissionStepType.ProductChecklist)
            {
                return byFood.Count();
            }

            ChecklistSpec spec = step.Checklist;
            return byFood.Count(food =>
            {
                IEnumerable<int> chosen = spec.IsArray
                    ? ChecklistRule.IndexesOf(spec, food.SelectMany(r => r.Values))
                    : food.Select(r => spec.Options.ToList().FindIndex(o => o.EventType == r.EventType)).Where(i => i >= 0);
                return ChecklistRule.Counts(spec, chosen.Distinct().ToList());
            });
        }

        private static bool MatchesFixedMetadata(MissionReportStep step, CheckInProductReport report) =>
            step.FixedMetadata.All(kv => report.Metadata.TryGetValue(kv.Key, out string value) && string.Equals(value, kv.Value?.ToString(), StringComparison.Ordinal));

        /// <summary>
        /// Logged meals with fewer flags than a mission needs per meal (M.A6.4): one alone blocks it, so what is missing can
        /// still be told. Drafts count toward nothing.
        /// </summary>
        private static List<CheckInIncompleteMeal> IncompleteMealsFor(CheckInInputs inputs, DateTime day, List<MealContribution> contributions,
            List<CheckInMealQuestion> questions)
        {
            var incomplete = new List<CheckInIncompleteMeal>();
            foreach (CheckInLoggedMeal meal in inputs.LoggedMeals.Where(m => m.Id != null && m.AtLocal.Date == day).OrderBy(m => m.AtLocal))
            {
                List<MealContribution> asking = contributions.Where(c => c.MinPerMeal > 0 && CountsFor(c, meal)).ToList();
                if (asking.Count == 0)
                {
                    continue;
                }
                List<CheckInMealQuestion> flags = questions.Where(q => asking.Any(c => c.EventType == q.EventType)).ToList();
                List<CheckInMealQuestion> recorded = flags.Where(q => HasFlag(inputs, meal, q.EventType)).ToList();
                int min = asking.Max(c => c.MinPerMeal);
                if (recorded.Count < min)
                {
                    incomplete.Add(new CheckInIncompleteMeal(meal, recorded, flags.Except(recorded).ToList(), min));
                }
            }
            return incomplete;
        }

        /// <summary>The logged meal counts for the contributing mission: right meal type, and since its start.</summary>
        private static bool CountsFor(MealContribution contribution, CheckInLoggedMeal meal) =>
            Counts(contribution, meal.TypeOfMeal) && CountsFrom(contribution.Start, meal);

        /// <summary>Meals of the day already logged that count for a mission asking about them, with the questions they answer.</summary>
        private static List<CheckInDoneMeal> DoneMealsFor(CheckInInputs inputs, DateTime day, List<MealContribution> contributions, List<CheckInMealQuestion> questions,
            List<CheckInIncompleteMeal> incomplete)
        {
            List<CheckInLoggedMeal> meals = inputs.LoggedMeals.Where(m => m.AtLocal.Date == day && contributions.Any(c => CountsFor(c, m)) &&
                incomplete.All(i => i.Meal != m)).ToList();
            return CheckInMealTypes.All
                .Where(type => meals.Any(m => m.TypeOfMeal == type))
                .Select(type => new CheckInDoneMeal(type, questions.Where(q => meals.Any(m => m.TypeOfMeal == type &&
                    (HasFlag(inputs, m, q.EventType) || m.Swaps.Contains(q.EventType)) &&
                    contributions.Any(c => c.EventType == q.EventType && CountsFor(c, m)))).ToList()))
                .ToList();
        }

        private static bool Counts(MealContribution contribution, string mealType) =>
            contribution.MealTypes.Count == 0 || contribution.MealTypes.Contains(mealType);
    }
}
