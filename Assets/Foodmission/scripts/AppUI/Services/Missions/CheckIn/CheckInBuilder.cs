using System;
using System.Collections.Generic;
using System.Linq;

namespace eu.foodmission.platform
{
    /// <summary>Check-in answers → grouped quick meal logs + events (spec §3.9). Pure.</summary>
    public static class CheckInBuilder
    {
        /// <summary>Meal type of the day log (spec 2026-10-27): outside the main-meal rules.</summary>
        public const string OtherMealType = "OTHER";

        public static List<PendingReportItem> Build(CheckInPlan plan, CheckInAnswers answers, string reportId, DateTime nowLocal)
        {
            var items = new List<PendingReportItem>();
            if (plan == null || answers == null)
            {
                return items;
            }

            for (int i = 0; i < plan.MealDays.Count && i < answers.MealDays.Count; i++)
            {
                CheckInMealDay day = plan.MealDays[i];
                CheckInMealDayAnswer dayAnswer = answers.MealDays[i];
                IReadOnlyList<CheckInDayQuestion> dayQuestions = CheckInDayRules.Visible(plan, answers, i);
                // "Yes" to an all-meals question is true of every meal of that day
                List<string> allMealsFlags = dayQuestions
                    .Where(q => q.Step.DayQuestion.AllMeals)
                    .Select(q => CheckInDayRules.EventOf(q, dayAnswer))
                    .Where(e => e != null)
                    .ToList();
                foreach (string mealType in CheckInMealTypes.All)
                {
                    // "Yes" to a question about this meal
                    List<string> mealFlags = dayQuestions
                        .Where(q => q.MealTypes.Contains(mealType))
                        .Select(q => CheckInDayRules.EventOf(q, dayAnswer))
                        .Where(e => e != null)
                        .ToList();
                    bool chosen = dayAnswer.Meals.TryGetValue(mealType, out HashSet<string> checkedEvents) && day.OpenMealTypes.Contains(mealType);
                    if (!chosen && mealFlags.Count == 0)
                    {
                        continue;
                    }

                    var flags = new List<string>();
                    var swaps = new List<string>();
                    if (chosen)
                    {
                        TryBuildMeal(day, mealType, checkedEvents, out flags, out swaps);
                    }
                    flags.AddRange(mealFlags.Where(f => !flags.Contains(f)));
                    flags.AddRange(allMealsFlags.Where(f => !flags.Contains(f)));
                    if (flags.Count == 0 && swaps.Count == 0)
                    {
                        continue;
                    }

                    DateTime? latestStart = day.MealMissions.Select(m => m.StartLocal)
                        .Concat(dayQuestions.Where(q => q.MealTypes.Contains(mealType)).Select(q => q.StartLocal))
                        .Max();
                    DateTime moment = MissionReportDays.TimestampFor(day.Day, mealType, nowLocal, latestStart);
                    items.Add(new PendingReportItem(new CreateMealLogRequest
                    {
                        typeOfMeal = mealType,
                        flags = flags.Count > 0 ? flags.ToArray() : null,
                        swaps = swaps.Count > 0 ? swaps.ToArray() : null,
                        timestamp = moment.ToUniversalTime().ToString("o")
                    }));
                }

                foreach (CheckInDayQuestion question in dayQuestions)
                {
                    string flag = CheckInDayRules.EventOf(question, dayAnswer);
                    if (flag != null)
                    {
                        items.AddRange(question.UnflaggedMeals.Select(m => FlagEvent(flag, m)));
                    }
                }

                AddDayLogs(items, plan, answers, i, dayQuestions, allMealsFlags, nowLocal);
            }

            for (int i = 0; i < plan.DayEvents.Count && i < answers.DayEvents.Count; i++)
            {
                CheckInDayEvent dayEvent = plan.DayEvents[i];
                var answer = new MissionStepAnswer();
                answer.Days.AddRange(answers.DayEvents[i].Where(d => dayEvent.OpenDays.Contains(d.Date)).Select(d => d.Date));
                items.AddRange(MissionReportBuilder.Build(dayEvent.MissionCode, new[] { dayEvent.Step }, new[] { answer }, reportId, dayEvent.StartLocal, nowLocal, items.Count));
            }

            for (int i = 0; i < plan.MissionSteps.Count && i < answers.MissionSteps.Count; i++)
            {
                CheckInMissionStep missionStep = plan.MissionSteps[i];
                items.AddRange(MissionReportBuilder.Build(missionStep.MissionCode, new[] { missionStep.Step }, new[] { answers.MissionSteps[i] }, reportId, missionStep.StartLocal, nowLocal, items.Count));
            }

            return items;
        }

        /// <summary>
        /// Flag of a meal already logged: the backend keeps a confirmed log's flags, but its rules count the events by mealLogId.
        /// </summary>
        private static PendingReportItem FlagEvent(string flag, CheckInLoggedMeal meal) => new PendingReportItem(new CreateClientEventRequest
        {
            eventType = flag,
            metadata = new Dictionary<string, object> { ["mealLogId"] = meal.Id, ["mealType"] = meal.TypeOfMeal },
            idempotencyKey = $"meal-flag:{flag}:{meal.Id}",
            createdAt = meal.AtLocal.ToUniversalTime().ToString("o")
        });

        /// <summary>
        /// Day answers, counters and swaps of one day in OTHER meal logs: no food, only flags and swaps, never claiming which
        /// meal it was. A log carries a flag or swap once (backend @ArrayUnique), so N meals are N logs; what is told together
        /// shares them (log i carries everything counted at least i times).
        /// </summary>
        private static void AddDayLogs(List<PendingReportItem> items, CheckInPlan plan, CheckInAnswers answers, int dayIndex,
            IReadOnlyList<CheckInDayQuestion> dayQuestions, List<string> allMealsFlags, DateTime nowLocal)
        {
            CheckInMealDay day = plan.MealDays[dayIndex];
            CheckInMealDayAnswer answer = answers.MealDays[dayIndex];
            var flagUnits = new List<(string Type, int Units)>();
            var swapUnits = new List<(string Type, int Units)>();
            var starts = new List<DateTime?>();

            // With meals to flag the day is logged already
            foreach (CheckInDayQuestion question in dayQuestions.Where(q => q.MealTypes.Count == 0 && q.UnflaggedMeals.Count == 0))
            {
                string flag = CheckInDayRules.EventOf(question, answer);
                if (flag != null)
                {
                    AddUnits(flagUnits, flag, CheckInDayRules.UnitsOf(question, answer));
                    starts.Add(question.StartLocal);
                }
            }
            foreach (CheckInCounter counter in CheckInCounterRules.Visible(plan, answers, dayIndex))
            {
                int units = CheckInCounterRules.Units(counter, answer);
                if (units > 0)
                {
                    AddUnits(flagUnits, counter.EventType, units);
                    starts.AddRange(counter.Missions.Select(m => m.StartLocal));
                }
            }
            foreach (CheckInSwapOption option in CheckInSwapRules.Visible(plan, answers, dayIndex))
            {
                int units = answer.Swaps.TryGetValue(option.Swap, out int told) ? Math.Min(told, option.Max) : 0;
                if (units > 0)
                {
                    AddUnits(swapUnits, option.Swap, units);
                    starts.AddRange(day.SwapQuestion.Missions.Select(m => m.StartLocal));
                }
            }

            int logs = flagUnits.Concat(swapUnits).Select(u => u.Units).DefaultIfEmpty(0).Max();
            string timestamp = MissionReportDays.EventTimestampFor(day.Day, starts.Where(s => s.HasValue).DefaultIfEmpty(null).Max(), nowLocal)
                .ToUniversalTime().ToString("o");
            for (int log = 0; log < logs; log++)
            {
                string[] flags = flagUnits.Where(u => u.Units > log).Select(u => u.Type).Union(allMealsFlags).ToArray();
                string[] swaps = swapUnits.Where(u => u.Units > log).Select(u => u.Type).ToArray();
                items.Add(new PendingReportItem(new CreateMealLogRequest
                {
                    typeOfMeal = OtherMealType,
                    flags = flags.Length > 0 ? flags : null,
                    swaps = swaps.Length > 0 ? swaps : null,
                    timestamp = timestamp
                }));
            }
        }

        private static void AddUnits(List<(string Type, int Units)> list, string type, int units)
        {
            int index = list.FindIndex(u => u.Type == type);
            if (index < 0)
            {
                list.Add((type, units));
            }
            else if (units > list[index].Units)
            {
                list[index] = (type, units);
            }
        }

        /// <summary>Whether a chosen meal would produce a meal log (otherwise the screen tells the user to mark something).</summary>
        public static bool CanSendMeal(CheckInMealDay day, string mealType, ISet<string> checkedEvents) =>
            TryBuildMeal(day, mealType, checkedEvents, out _, out _) && !IsMeatUnanswered(day, mealType, checkedEvents);

        /// <summary>The meal is asked "meat or meat-free?" and neither was told: never guessed, it would pass silence off as meat-free.</summary>
        public static bool IsMeatUnanswered(CheckInMealDay day, string mealType, ISet<string> checkedEvents)
        {
            IReadOnlyList<CheckInMealQuestion> questions = day.QuestionsFor(mealType);
            if (!questions.Any(q => q.EventType == ClientEventTypes.MealMeatConsumed) || !questions.Any(q => q.EventType == ClientEventTypes.MealMeatFree))
            {
                return false;
            }
            TryBuildMeal(day, mealType, checkedEvents, out List<string> flags, out _);
            return !flags.Contains(ClientEventTypes.MealMeatConsumed) && !flags.Contains(ClientEventTypes.MealMeatFree) &&
                   !flags.Contains(ClientEventTypes.MealVegan);
        }

        /// <summary>Flags and swaps a chosen meal is recorded with.</summary>
        public static IReadOnlyList<string> MealEvents(CheckInMealDay day, string mealType, ISet<string> checkedEvents)
        {
            TryBuildMeal(day, mealType, checkedEvents, out List<string> flags, out List<string> swaps);
            return flags.Concat(swaps).ToList();
        }

        private static bool TryBuildMeal(CheckInMealDay day, string mealType, ISet<string> checkedEvents, out List<string> flags, out List<string> swaps)
        {
            IReadOnlyList<CheckInMealQuestion> questions = day.QuestionsFor(mealType);
            List<CheckInMealQuestion> applicable = questions.Where(q => checkedEvents != null && checkedEvents.Contains(q.EventType)).ToList();
            flags = applicable.Where(q => !q.IsSwap).Select(q => q.EventType).ToList();
            swaps = applicable.Where(q => q.IsSwap).Select(q => q.EventType).ToList();

            // A swap that ends in meat (beef → chicken) means the meal had meat, whatever else was checked
            if (swaps.Any(MeatSwaps.EndsInMeat))
            {
                flags.Remove(ClientEventTypes.MealMeatFree);
                flags.Remove(ClientEventTypes.MealVegan);
                if (!flags.Contains(ClientEventTypes.MealMeatConsumed) && questions.Any(q => q.EventType == ClientEventTypes.MealMeatConsumed))
                {
                    flags.Add(ClientEventTypes.MealMeatConsumed);
                }
            }
            if (flags.Contains(ClientEventTypes.MealMeatFree) || flags.Contains(ClientEventTypes.MealVegan))
            {
                flags.Remove(ClientEventTypes.MealMeatConsumed);
            }

            return flags.Count > 0 || swaps.Count > 0;
        }
    }
}
