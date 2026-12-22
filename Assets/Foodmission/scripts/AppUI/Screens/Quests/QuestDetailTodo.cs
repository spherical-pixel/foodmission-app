using System;
using System.Collections.Generic;
using System.Linq;

namespace eu.foodmission.platform
{
    /// <summary>A pending row of the quest detail: one activity, or everything pending of a light type.</summary>
    public sealed class QuestTodoRow
    {
        /// <summary>What the row opens: the activity, or the first pending of its type.</summary>
        public QuestActivityDisplayItem Activity { get; }
        /// <summary>How many of the type are pending; null for rows of a single activity, which show their title.</summary>
        public int? Count { get; }

        public QuestTodoRow(QuestActivityDisplayItem activity, int? count)
        {
            Activity = activity;
            Count = count;
        }
    }

    /// <summary>The to-do list of the quest detail. Pure.</summary>
    public static class QuestDetailTodo
    {
        /// <summary>Light ones, quick to do: grouped, and before the rest.</summary>
        private static readonly string[] GroupedTypes = { QuestContentType.Quiz, QuestContentType.FoodFact };

        /// <summary>
        /// One row per light type with its count; then one row each, with their title: missions (running, to start,
        /// failed), challenges and any other type.
        /// </summary>
        public static IReadOnlyList<QuestTodoRow> For(IEnumerable<QuestActivityDisplayItem> activities)
        {
            List<QuestActivityDisplayItem> pending = (activities ?? Enumerable.Empty<QuestActivityDisplayItem>())
                .Where(a => a?.Item != null && !a.IsCompleted)
                .OrderBy(a => a.StepIndex)
                .ToList();

            var rows = new List<QuestTodoRow>();
            foreach (string type in GroupedTypes)
            {
                // Tried ones go last: a quiz answered wrong must not hide the others
                List<QuestActivityDisplayItem> ofType = pending.Where(a => IsType(a, type)).OrderBy(a => a.Retry).ToList();
                if (ofType.Count > 0)
                {
                    rows.Add(new QuestTodoRow(ofType[0], ofType.Count));
                }
            }

            rows.AddRange(pending
                .Where(a => !GroupedTypes.Any(type => IsType(a, type)))
                .OrderBy(a => IsType(a, QuestContentType.Mission) ? 0 : IsType(a, QuestContentType.Challenge) ? 1 : 2)
                .ThenBy(a => a.IsFailed ? 2 : a.CanStart ? 1 : 0)
                .Select(a => new QuestTodoRow(a, null)));
            return rows;
        }

        private static bool IsType(QuestActivityDisplayItem activity, string type) =>
            string.Equals(activity.Item.contentType, type, StringComparison.OrdinalIgnoreCase);
    }
}
