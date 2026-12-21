using System;
using System.Collections.Generic;
using System.Linq;

namespace eu.foodmission.platform
{
    /// <summary>Day questions inside one check-in (spec 2026-10-27 §5–6). Pure.</summary>
    public static class CheckInDayRules
    {
        /// <summary>
        /// Questions of a day still needed: a mission stops being asked once the counting answers given on earlier days
        /// cover what it still needed when the plan was made. Missions with a limit are always asked.
        /// </summary>
        public static IReadOnlyList<CheckInDayQuestion> Visible(CheckInPlan plan, CheckInAnswers answers, int dayIndex)
        {
            if (plan == null || answers == null || dayIndex < 0 || dayIndex >= plan.MealDays.Count)
            {
                return Array.Empty<CheckInDayQuestion>();
            }

            CheckInMealDay day = plan.MealDays[dayIndex];
            // A chosen meal asking "had meat?" answers the meat day question
            bool meatAskedPerMeal = dayIndex < answers.MealDays.Count && answers.MealDays[dayIndex].Meals.Keys
                .Any(m => day.OpenMealTypes.Contains(m) && day.QuestionsFor(m).Any(q => q.EventType == ClientEventTypes.MealMeatConsumed));
            return day.DayQuestions
                .Where(q => !(q.DerivedFromMeals && meatAskedPerMeal))
                .Where(q => !q.Remaining.HasValue || CountingAnswersBefore(plan, answers, dayIndex, q.MissionCode) < q.Remaining.Value)
                .ToList();
        }

        /// <summary>Removes answers of questions that are no longer shown. True when something was removed.</summary>
        public static bool ClearHidden(CheckInPlan plan, CheckInAnswers answers)
        {
            bool removed = false;
            // Visibility of a day only depends on earlier days, so one pass in order is enough
            for (int i = 0; i < plan.MealDays.Count && i < answers.MealDays.Count; i++)
            {
                var visible = new HashSet<string>(Visible(plan, answers, i).Select(q => q.MissionCode), StringComparer.OrdinalIgnoreCase);
                foreach (string code in answers.MealDays[i].DayAnswers.Keys.Where(c => !visible.Contains(c)).ToList())
                {
                    answers.MealDays[i].DayAnswers.Remove(code);
                    removed = true;
                    string flag = plan.MealDays[i].DayQuestions.FirstOrDefault(q => string.Equals(q.MissionCode, code, StringComparison.OrdinalIgnoreCase))?.CountedFlag;
                    if (flag != null && CountedQuestion(plan, answers, i) == null)
                    {
                        answers.MealDays[i].Counters.Remove(flag);
                    }
                }
            }
            return removed;
        }

        /// <summary>
        /// Questions left unanswered on a day that would send something, where any log would answer them silently:
        /// all-meals ratios (every meal log of that day counts) and logged-day questions (a logged day without meat is
        /// a meat-free day).
        /// </summary>
        public static IReadOnlyList<CheckInDayQuestion> MissingRequired(CheckInPlan plan, CheckInAnswers answers, int dayIndex)
        {
            if (plan == null || answers == null || dayIndex < 0 || dayIndex >= plan.MealDays.Count || dayIndex >= answers.MealDays.Count)
            {
                return Array.Empty<CheckInDayQuestion>();
            }

            IReadOnlyList<CheckInDayQuestion> visible = Visible(plan, answers, dayIndex);
            CheckInMealDayAnswer answer = answers.MealDays[dayIndex];
            List<CheckInDayQuestion> unanswered = visible
                .Where(q => (q.Step.DayQuestion.AllMeals || q.Step.DayQuestion.Coverage == DayCoverage.LoggedDay) &&
                            !q.IsDecided && !q.IsCoveredByLog && !answer.DayAnswers.ContainsKey(q.MissionCode))
                .ToList();
            if (unanswered.Count == 0)
            {
                return unanswered;
            }

            CheckInMealDay day = plan.MealDays[dayIndex];
            bool sendsMeal = TellsAMeal(day, answer);
            bool sendsDayFlag = visible.Any(q => !q.IsEvent && EventOf(q, answer) != null);
            bool sendsCounter = CheckInCounterRules.Visible(plan, answers, dayIndex).Any(c => CheckInCounterRules.Units(c, answer) > 0);
            bool sendsSwap = CheckInSwapRules.Visible(plan, answers, dayIndex).Any(o => answer.Swaps.TryGetValue(o.Swap, out int units) && units > 0);
            return sendsMeal || sendsDayFlag || sendsCounter || sendsSwap ? unanswered : new List<CheckInDayQuestion>();
        }

        /// <summary>Event of the chosen option of this question, null when unanswered or the answer sends nothing.</summary>
        public static string EventOf(CheckInDayQuestion question, CheckInMealDayAnswer answer)
        {
            if (!answer.DayAnswers.TryGetValue(question.MissionCode, out int option) || option < 0 || option >= question.Step.Options.Count)
            {
                return null;
            }
            string eventType = question.Step.Options[option].EventType;
            if (option == question.Step.DayQuestion.CountedOption)
            {
                return UnitsOf(question, answer) > 0 ? eventType : null;
            }
            // A day already logged counts as logged without another meat-free log
            return question.IsCoveredByLog && eventType == ClientEventTypes.MealMeatFree ? null : eventType;
        }

        /// <summary>Meals this answer reports: the counter of a counted "Yes" (at least one unless some are logged), 1 otherwise.</summary>
        public static int UnitsOf(CheckInDayQuestion question, CheckInMealDayAnswer answer)
        {
            if (!question.IsCounted || !answer.DayAnswers.TryGetValue(question.MissionCode, out int option) ||
                option != question.Step.DayQuestion.CountedOption)
            {
                return 1;
            }
            answer.Counters.TryGetValue(question.CountedFlag, out int units);
            return ClampUnits(question, units);
        }

        /// <summary>Units a counted "Yes" can have: none only when that day already has some logged.</summary>
        public static int ClampUnits(CheckInDayQuestion question, int units) =>
            Math.Max(question.LoggedUnits > 0 ? 0 : 1, Math.Min(units, question.MaxUnits));

        /// <summary>The "in how many meals?" question of a day page, null when none is shown.</summary>
        public static CheckInDayQuestion CountedQuestion(CheckInPlan plan, CheckInAnswers answers, int dayIndex) =>
            Visible(plan, answers, dayIndex).FirstOrDefault(q => q.IsCounted);

        /// <summary>Everything still pending on a day page was answered in this check-in (or nothing was pending).</summary>
        public static bool IsDayAnswered(CheckInPlan plan, CheckInAnswers answers, int dayIndex)
        {
            CheckInMealDay day = plan.MealDays[dayIndex];
            CheckInMealDayAnswer answer = answers.MealDays[dayIndex];
            return Visible(plan, answers, dayIndex).All(q => q.IsDecided || answer.DayAnswers.ContainsKey(q.MissionCode)) &&
                   (!day.Pending.HasFlag(CheckInPending.Counters) || CheckInCounterRules.IsAnswered(plan, answers, dayIndex)) &&
                   (!day.Pending.HasFlag(CheckInPending.Swaps) || CheckInSwapRules.IsAnswered(answer) || CheckInSwapRules.Visible(plan, answers, dayIndex).Count == 0) &&
                   (!day.Pending.HasFlag(CheckInPending.Meals) || AnswersMeals(day, answer)) &&
                   MealsMissingMeat(day, answer).Count == 0;
        }

        /// <summary>
        /// Option shown as chosen. On a day answered before, what isn't in its logs was a "No" (always the last option);
        /// null while the question is open.
        /// </summary>
        public static int? ShownOption(CheckInDayQuestion question, CheckInMealDayAnswer answer) =>
            answer.DayAnswers.TryGetValue(question.MissionCode, out int chosen) ? chosen
            : question.LoggedUnits > 0 ? question.Step.DayQuestion.CountedOption
            : question.IsDecided ? question.Step.Options.Count - 1
            : (int?)null;

        /// <summary>Option shown as chosen on a question shared by several missions: none while one of them is open.</summary>
        public static int? ShownOption(IReadOnlyList<CheckInDayQuestion> questions, CheckInMealDayAnswer answer)
        {
            CheckInDayQuestion question = questions.FirstOrDefault(q => q.IsCounted) ?? questions[0];
            return question.LoggedUnits == 0 && questions.Any(q => ShownOption(q, answer) == null) ? null : ShownOption(question, answer);
        }

        /// <summary>"Nothing to add" shown as chosen: now, or on a day answered before while no counter is raised.</summary>
        public static bool ShowsNothingToAdd(CheckInPlan plan, CheckInAnswers answers, int dayIndex)
        {
            CheckInMealDayAnswer answer = answers.MealDays[dayIndex];
            if (answer.NothingToAdd)
            {
                return true;
            }
            CheckInDayQuestion counted = CountedQuestion(plan, answers, dayIndex);
            bool countedByChip = counted != null && counted.LoggedUnits > 0;
            return !plan.MealDays[dayIndex].Pending.HasFlag(CheckInPending.Counters) &&
                   (!countedByChip || (counted.IsDecided && !answer.Counters.ContainsKey(counted.CountedFlag))) &&
                   !CheckInCounterRules.Visible(plan, answers, dayIndex).Any(c => CheckInCounterRules.Units(c, answer) > 0);
        }

        /// <summary>"No" shown as chosen on the swap question: now, or on a day answered before with no swap.</summary>
        public static bool ShowsNoSwaps(CheckInPlan plan, CheckInAnswers answers, int dayIndex)
        {
            CheckInMealDay day = plan.MealDays[dayIndex];
            CheckInMealDayAnswer answer = answers.MealDays[dayIndex];
            return answer.NoSwaps || (day.SwapQuestion != null && !day.Pending.HasFlag(CheckInPending.Swaps) &&
                                      day.SwapQuestion.Logged.Count == 0 && answer.Swaps.Count == 0);
        }

        /// <summary>Chosen meals still to be told "with or without meat".</summary>
        public static IReadOnlyList<string> MealsMissingMeat(CheckInMealDay day, CheckInMealDayAnswer answer) =>
            answer.Meals.Where(m => day.OpenMealTypes.Contains(m.Key) && CheckInBuilder.IsMeatUnanswered(day, m.Key, m.Value)).Select(m => m.Key).ToList();

        /// <summary>The per-meal missions are answered: a new meal is told or a logged one completed, and no incomplete one is left unanswered.</summary>
        public static bool AnswersMeals(CheckInMealDay day, CheckInMealDayAnswer answer) =>
            day.IncompleteMeals.All(m => answer.LoggedMeals.ContainsKey(m.Meal.Id)) && (day.IncompleteMeals.Count > 0 || TellsAMeal(day, answer));

        /// <summary>At least one open meal of the day is told.</summary>
        public static bool TellsAMeal(CheckInMealDay day, CheckInMealDayAnswer answer) =>
            answer.Meals.Any(m => day.OpenMealTypes.Contains(m.Key) && CheckInBuilder.CanSendMeal(day, m.Key, m.Value));

        private static int CountingAnswersBefore(CheckInPlan plan, CheckInAnswers answers, int dayIndex, string missionCode)
        {
            int count = 0;
            for (int i = 0; i < dayIndex && i < answers.MealDays.Count; i++)
            {
                CheckInDayQuestion question = plan.MealDays[i].DayQuestions
                    .FirstOrDefault(q => string.Equals(q.MissionCode, missionCode, StringComparison.OrdinalIgnoreCase));
                // A logged day is already in the backend progress behind Remaining
                if (question != null && !question.IsCoveredByLog && answers.MealDays[i].DayAnswers.TryGetValue(missionCode, out int option) &&
                    question.Step.DayQuestion.CountingOptions.Contains(option))
                {
                    count++;
                }
            }
            return count;
        }
    }
}
