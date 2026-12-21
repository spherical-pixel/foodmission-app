using System;
using System.Collections.Generic;
using System.Linq;

namespace eu.foodmission.platform
{
    /// <summary>Counters per day inside one check-in (spec 2026-12-10 §4.1). Pure.</summary>
    public static class CheckInCounterRules
    {
        /// <summary>Most meals of one day that can carry the same flag, counting those already logged.</summary>
        public const int MaxPerDay = 6;

        /// <summary>The counters shown on a day page: a flag counted by a question of the page has no row of its own.</summary>
        public static IReadOnlyList<CheckInCounter> Visible(CheckInPlan plan, CheckInAnswers answers, int dayIndex)
        {
            if (plan == null || answers == null || dayIndex < 0 || dayIndex >= plan.MealDays.Count)
            {
                return Array.Empty<CheckInCounter>();
            }
            string countedFlag = CheckInDayRules.CountedQuestion(plan, answers, dayIndex)?.CountedFlag;
            return countedFlag == null
                ? plan.MealDays[dayIndex].Counters
                : plan.MealDays[dayIndex].Counters.Where(c => c.EventType != countedFlag).ToList();
        }

        /// <summary>Counters that count for exactly the same missions, together: each group gets its own mission header.</summary>
        public static IReadOnlyList<IReadOnlyList<CheckInCounter>> ByMissions(IEnumerable<CheckInCounter> counters) =>
            counters.GroupBy(c => string.Join("|", c.Missions.Select(m => m.Code.ToUpperInvariant()).Distinct().OrderBy(code => code, StringComparer.Ordinal)))
                .Select(g => (IReadOnlyList<CheckInCounter>)g.ToList())
                .ToList();

        /// <summary>New meals told for a counter, never over the room left that day.</summary>
        public static int Units(CheckInCounter counter, CheckInMealDayAnswer answer) =>
            answer != null && answer.Counters.TryGetValue(counter.EventType, out int units) ? Math.Max(0, Math.Min(units, counter.Max)) : 0;

        /// <summary>The counters of a page are answered together: by moving any of them, or with "Nothing to add".</summary>
        public static bool IsAnswered(CheckInPlan plan, CheckInAnswers answers, int dayIndex)
        {
            IReadOnlyList<CheckInCounter> counters = Visible(plan, answers, dayIndex);
            return counters.Count > 0 && (answers.MealDays[dayIndex].NothingToAdd || counters.Any(c => Units(c, answers.MealDays[dayIndex]) > 0));
        }
    }
}
