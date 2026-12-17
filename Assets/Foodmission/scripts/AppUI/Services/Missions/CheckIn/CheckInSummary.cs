using System;
using System.Collections.Generic;
using System.Linq;

namespace eu.foodmission.platform
{
    /// <summary>One thing the check-in will record. Keys are UI.csv keys; the screen turns them into text.</summary>
    public sealed class CheckInSummaryRow
    {
        /// <summary>Null when the row is about a day (<see cref="Day"/>).</summary>
        public string LabelKey { get; set; }
        /// <summary>Argument of the label ("Product {0}"), null when it takes none.</summary>
        public int? LabelNumber { get; set; }
        public DateTime? Day { get; set; }
        /// <summary>New meals, swaps or products told now, without those already logged.</summary>
        public int? Count { get; set; }
        /// <summary>Chosen answer ("Yes", "No"), shown like a count.</summary>
        public string ValueKey { get; set; }
        /// <summary>What was marked, listed under the label.</summary>
        public IReadOnlyList<string> DetailKeys { get; set; } = Array.Empty<string>();
        /// <summary>Days marked, listed under the label.</summary>
        public IReadOnlyList<DateTime> DetailDays { get; set; } = Array.Empty<DateTime>();
    }

    /// <summary>Rows that count for the same missions, under their "Mission: …" header.</summary>
    public sealed class CheckInSummarySection
    {
        public IReadOnlyList<string> MissionTitles { get; }
        /// <summary>Question over the rows, null when each row says enough.</summary>
        public string PromptKey { get; }
        public IReadOnlyList<CheckInSummaryRow> Rows { get; }

        public CheckInSummarySection(IEnumerable<string> missionTitles, string promptKey, IReadOnlyList<CheckInSummaryRow> rows)
        {
            MissionTitles = missionTitles.ToList();
            PromptKey = promptKey;
            Rows = rows;
        }
    }

    /// <summary>A day of the summary, or the questions about the whole week (no day).</summary>
    public sealed class CheckInSummaryGroup
    {
        public DateTime? Day { get; }
        public IReadOnlyList<CheckInSummarySection> Sections { get; }

        public CheckInSummaryGroup(DateTime? day, IReadOnlyList<CheckInSummarySection> sections)
        {
            Day = day;
            Sections = sections;
        }
    }

    /// <summary>What the check-in will record, told like its pages: by day and mission. Pure.</summary>
    public static class CheckInSummary
    {
        public static IReadOnlyList<CheckInSummaryGroup> Build(CheckInPlan plan, CheckInAnswers answers)
        {
            var groups = new List<CheckInSummaryGroup>();
            if (plan == null || answers == null)
            {
                return groups;
            }

            var week = new List<CheckInSummarySection>();
            foreach (CheckInStepRef step in plan.Steps)
            {
                switch (step.Kind)
                {
                    case CheckInStepKind.MealDay:
                        List<CheckInSummarySection> day = DaySections(plan, answers, step.Index);
                        if (day.Count > 0)
                        {
                            groups.Add(new CheckInSummaryGroup(plan.MealDays[step.Index].Day, day));
                        }
                        break;
                    case CheckInStepKind.DayEvent:
                        AddDayEvent(week, groups, plan.DayEvents[step.Index], answers.DayEvents[step.Index]);
                        break;
                    case CheckInStepKind.MissionStep:
                        AddMissionStep(week, groups, plan.MissionSteps[step.Index], answers.MissionSteps[step.Index]);
                        break;
                }
            }
            return groups;
        }

        private static List<CheckInSummarySection> DaySections(CheckInPlan plan, CheckInAnswers answers, int dayIndex)
        {
            CheckInMealDay day = plan.MealDays[dayIndex];
            CheckInMealDayAnswer answer = answers.MealDays[dayIndex];
            var sections = new List<CheckInSummarySection>();

            // Missions asking the same thing are one question, as on the day page
            foreach (IGrouping<string, CheckInDayQuestion> same in CheckInDayRules.Visible(plan, answers, dayIndex).GroupBy(q => q.Step.PromptKey))
            {
                CheckInDayQuestion question = same.FirstOrDefault(q => CheckInDayRules.EventOf(q, answer) != null);
                if (question != null)
                {
                    sections.Add(new CheckInSummarySection(same.Select(q => q.MissionTitle), null, new[] { QuestionRow(question, answer) }));
                }
            }

            foreach (IReadOnlyList<CheckInCounter> group in CheckInCounterRules.ByMissions(CheckInCounterRules.Visible(plan, answers, dayIndex)))
            {
                AddSection(sections, group[0].Missions.Select(m => m.Title), null, group
                    .Select(c => new CheckInSummaryRow { LabelKey = c.LabelKey, Count = CheckInCounterRules.Units(c, answer) })
                    .Where(r => r.Count > 0));
            }

            if (day.SwapQuestion != null)
            {
                AddSection(sections, day.SwapQuestion.Missions.Select(m => m.Title), null, CheckInSwapRules.Visible(plan, answers, dayIndex)
                    .Select(o => new CheckInSummaryRow
                    {
                        LabelKey = MealFlagLabels.KeyFor(o.Swap),
                        Count = answer.Swaps.TryGetValue(o.Swap, out int units) ? Math.Min(units, o.Max) : 0
                    })
                    .Where(r => r.Count > 0));
            }

            AddSection(sections, day.MealMissions.Select(m => m.Title), null, CheckInMealTypes.All
                .Where(m => day.OpenMealTypes.Contains(m) && answer.Meals.ContainsKey(m))
                .Select(m => new CheckInSummaryRow
                {
                    LabelKey = "TYPE_" + m,
                    DetailKeys = CheckInBuilder.MealEvents(day, m, answer.Meals[m]).Select(MealFlagLabels.KeyFor).Where(k => k != null).ToList()
                })
                .Where(r => r.DetailKeys.Count > 0));
            return sections;
        }

        private static CheckInSummaryRow QuestionRow(CheckInDayQuestion question, CheckInMealDayAnswer answer)
        {
            int option = answer.DayAnswers[question.MissionCode];
            return question.IsCounted && option == question.Step.DayQuestion.CountedOption
                ? new CheckInSummaryRow { LabelKey = "MISSION_QDAY_MEAT_COUNT", Count = CheckInDayRules.UnitsOf(question, answer) }
                : new CheckInSummaryRow { LabelKey = question.Step.PromptKey, ValueKey = question.Step.Options[option].LabelKey };
        }

        private static void AddDayEvent(List<CheckInSummarySection> week, List<CheckInSummaryGroup> groups, CheckInDayEvent dayEvent, HashSet<DateTime> selected)
        {
            List<DateTime> days = selected.Select(d => d.Date).Where(dayEvent.OpenDays.Contains).OrderBy(d => d).ToList();
            if (days.Count > 0)
            {
                AddWeekSection(week, groups, dayEvent.MissionTitle, null, new[] { new CheckInSummaryRow { LabelKey = dayEvent.Step.PromptKey, DetailDays = days } });
            }
        }

        private static void AddMissionStep(List<CheckInSummarySection> week, List<CheckInSummaryGroup> groups, CheckInMissionStep missionStep, MissionStepAnswer answer)
        {
            MissionReportStep step = missionStep.Step;
            switch (step.Type)
            {
                case MissionStepType.Count:
                    int count = Math.Clamp(answer.Count, 0, step.MaxAnswer);
                    if (count > 0)
                    {
                        AddWeekSection(week, groups, missionStep.MissionTitle, null, new[] { new CheckInSummaryRow { LabelKey = step.PromptKey, Count = count } });
                    }
                    break;
                case MissionStepType.YesNo:
                    if (answer.Confirmed)
                    {
                        AddWeekSection(week, groups, missionStep.MissionTitle, null, new[] { new CheckInSummaryRow { LabelKey = step.PromptKey, ValueKey = "MISSION_REPORT_YES" } });
                    }
                    break;
                case MissionStepType.OptionPicker:
                    AddWeekSection(week, groups, missionStep.MissionTitle, step.PromptKey, answer.OptionCounts
                        .Where(o => o.Key >= 0 && o.Key < step.Options.Count && o.Value > 0)
                        .OrderBy(o => o.Key)
                        .Select(o => new CheckInSummaryRow { LabelKey = step.Options[o.Key].LabelKey, Count = Math.Min(o.Value, step.MaxAnswer) }));
                    break;
                case MissionStepType.ProductChecklist:
                    AddWeekSection(week, groups, missionStep.MissionTitle, step.PromptKey, answer.Products
                        .Take(step.MaxCount)
                        .Select((selected, index) => (Selected: selected, Number: index + 1))
                        .Where(p => ChecklistRule.Counts(step.Checklist, p.Selected))
                        .Select(p => new CheckInSummaryRow { LabelKey = step.Checklist.ItemLabelKey, LabelNumber = p.Number, DetailKeys = OptionKeys(step.Checklist, p.Selected) }));
                    break;
                case MissionStepType.DayChecklist:
                    AddWeekSection(week, groups, missionStep.MissionTitle, step.PromptKey, answer.DayValues
                        .Where(d => d.Value.Count > 0 && missionStep.OpenDays.Contains(d.Key.Date))
                        .OrderBy(d => d.Key)
                        .Select(d => new CheckInSummaryRow { Day = d.Key.Date, DetailKeys = OptionKeys(step.Checklist, d.Value) }));
                    break;
            }
        }

        private static IReadOnlyList<string> OptionKeys(ChecklistSpec spec, IEnumerable<int> selected) =>
            selected.Where(o => o >= 0 && o < spec.Options.Count).OrderBy(o => o).Select(o => spec.Options[o].LabelKey).ToList();

        /// <summary>The week's questions share one group, placed where the first of them is asked.</summary>
        private static void AddWeekSection(List<CheckInSummarySection> week, List<CheckInSummaryGroup> groups, string missionTitle, string promptKey,
            IEnumerable<CheckInSummaryRow> rows)
        {
            bool isFirst = week.Count == 0;
            AddSection(week, new[] { missionTitle }, promptKey, rows);
            if (isFirst && week.Count > 0)
            {
                groups.Add(new CheckInSummaryGroup(null, week));
            }
        }

        private static void AddSection(List<CheckInSummarySection> sections, IEnumerable<string> missionTitles, string promptKey, IEnumerable<CheckInSummaryRow> rows)
        {
            List<CheckInSummaryRow> list = rows.ToList();
            if (list.Count > 0)
            {
                sections.Add(new CheckInSummarySection(missionTitles, promptKey, list));
            }
        }
    }
}
