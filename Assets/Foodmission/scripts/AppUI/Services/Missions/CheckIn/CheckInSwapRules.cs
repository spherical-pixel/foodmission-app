using System;
using System.Collections.Generic;
using System.Linq;

namespace eu.foodmission.platform
{
    /// <summary>One counter of a day's swap question: lunch and dinner can both have the same swap.</summary>
    public sealed class CheckInSwapOption
    {
        public string Swap { get; }
        /// <summary>Times already logged that day: the counter starts there.</summary>
        public int Logged { get; }
        /// <summary>New units allowed, up to the cap of the day: more than the missions need is fine. 0 = only logged.</summary>
        public int Max { get; }

        public CheckInSwapOption(string swap, int logged, int max)
        {
            Swap = swap;
            Logged = logged;
            Max = max;
        }
    }

    /// <summary>The day swap question inside one check-in (spec 2026-10-27 swaps §5–6). Pure.</summary>
    public static class CheckInSwapRules
    {
        /// <summary>
        /// Counters of a day's swap question: a swap is offered while a mission behind the question still needs
        /// it after the answers of earlier days, and shown without room when it was only logged that day. Empty = no question.
        /// </summary>
        public static IReadOnlyList<CheckInSwapOption> Visible(CheckInPlan plan, CheckInAnswers answers, int dayIndex)
        {
            if (plan == null || answers == null || dayIndex < 0 || dayIndex >= plan.MealDays.Count)
            {
                return Array.Empty<CheckInSwapOption>();
            }
            CheckInSwapQuestion question = plan.MealDays[dayIndex].SwapQuestion;
            if (question == null)
            {
                return Array.Empty<CheckInSwapOption>();
            }

            // Visibility of a day only depends on earlier days
            var needs = question.Missions.ToDictionary(m => m.Code, m => Needs(plan, answers, dayIndex, m), StringComparer.OrdinalIgnoreCase);
            var options = new List<CheckInSwapOption>();
            foreach (string swap in question.Swaps)
            {
                int logged = question.LoggedCount(swap);
                bool isNeeded = question.Missions.Any(m => m.Swaps.Contains(swap) && needs[m.Code](swap));
                if (!isNeeded && logged == 0)
                {
                    continue;
                }

                int max = isNeeded ? Math.Max(0, MissionSwaps.MaxPerDay - logged) : 0;
                options.Add(new CheckInSwapOption(swap, logged, max));
            }
            // No counter has room: nothing to ask that day
            return options.Any(o => o.Max > 0) ? options : (IReadOnlyList<CheckInSwapOption>)Array.Empty<CheckInSwapOption>();
        }

        /// <summary>Removes answers of hidden questions or options and clamps units to their max. True when something changed.</summary>
        public static bool ClearHidden(CheckInPlan plan, CheckInAnswers answers)
        {
            bool changed = false;
            for (int i = 0; i < plan.MealDays.Count && i < answers.MealDays.Count; i++)
            {
                CheckInMealDayAnswer answer = answers.MealDays[i];
                IReadOnlyList<CheckInSwapOption> options = Visible(plan, answers, i);
                if (options.Count == 0)
                {
                    if (answer.Swaps.Count > 0 || answer.NoSwaps)
                    {
                        answer.Swaps.Clear();
                        answer.NoSwaps = false;
                        changed = true;
                    }
                    continue;
                }
                foreach (string swap in answer.Swaps.Keys.ToList())
                {
                    CheckInSwapOption option = options.FirstOrDefault(o => o.Swap == swap);
                    int units = Math.Min(answer.Swaps[swap], option?.Max ?? 0);
                    if (units <= 0)
                    {
                        answer.Swaps.Remove(swap);
                        changed = true;
                    }
                    else if (units != answer.Swaps[swap])
                    {
                        answer.Swaps[swap] = units;
                        changed = true;
                    }
                }
            }
            return changed;
        }

        /// <summary>The day's swap question was answered: some swap, or "No".</summary>
        public static bool IsAnswered(CheckInMealDayAnswer answer) =>
            answer != null && (answer.NoSwaps || answer.Swaps.Values.Any(units => units > 0));

        /// <summary>For one mission: whether it still needs a swap after earlier days.</summary>
        private static Func<string, bool> Needs(CheckInPlan plan, CheckInAnswers answers, int dayIndex, CheckInSwapMission mission)
        {
            var told = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < dayIndex && i < answers.MealDays.Count; i++)
            {
                CheckInSwapQuestion earlier = plan.MealDays[i].SwapQuestion;
                if (earlier == null || !earlier.Missions.Any(m => string.Equals(m.Code, mission.Code, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }
                foreach (KeyValuePair<string, int> pair in answers.MealDays[i].Swaps.Where(p => p.Value > 0 && mission.Swaps.Contains(p.Key)))
                {
                    told[pair.Key] = told.TryGetValue(pair.Key, out int units) ? units + pair.Value : pair.Value;
                }
            }

            if (mission.Spec.IsLevels)
            {
                var missing = new HashSet<int>(mission.MissingLevels.Where(level => !mission.Spec.Levels[level].Any(told.ContainsKey)));
                return swap => missing.Any(level => mission.Spec.Levels[level].Contains(swap));
            }
            bool needsMore = (mission.Remaining ?? 0) > told.Values.Sum();
            return _ => needsMore;
        }
    }
}
