using System;
using System.Collections.Generic;
using System.Linq;

namespace eu.foodmission.platform
{
    /// <summary>What the quest UIs show for one item: done, failed (missions only) and a mission's partial progress.</summary>
    public struct QuestItemStatus
    {
        public bool Completed;
        public bool Failed;
        public float MissionPercent;
        /// <summary>Current-quest mission the user hasn't started (backend #424); never on older backends.</summary>
        public bool NotStarted;
        /// <summary>Current-quest mission: when the user started it.</summary>
        public DateTime? StartedAt;
        /// <summary>Tried without success, any type (e.g. a quiz answered wrong): the others of its type go first.</summary>
        public bool Retry;
    }

    /// <summary>Pure mapping from GET current-quest to what Home's quest card and the quest detail show.</summary>
    public static class CurrentQuestView
    {
        /// <summary>
        /// The items as Home's card draws them: completed ones first, in <paramref name="completionOrder"/>
        /// (see <see cref="QuestCompletionOrder"/>), then the pending ones in sortOrder.
        /// </summary>
        public static CurrentQuestItem[] Timeline(CurrentQuest quest, IReadOnlyList<string> completionOrder)
        {
            List<string> order = completionOrder.ToList();
            return SortedItems(quest)
                .OrderBy(it => IsDone(quest, it) ? order.FindIndex(key => string.Equals(key, KeyOf(it), StringComparison.OrdinalIgnoreCase)) : int.MaxValue)
                .ToArray();
        }

        /// <summary>Keys of the completed items, in sortOrder.</summary>
        public static string[] CompletedKeys(CurrentQuest quest) =>
            SortedItems(quest).Where(it => IsDone(quest, it)).Select(KeyOf).ToArray();

        /// <summary>Everything is done once the quest is completed.</summary>
        public static bool IsDone(CurrentQuest quest, CurrentQuestItem item) =>
            quest.completed || item.status == CurrentQuestItemStatus.Completed;

        private static string KeyOf(CurrentQuestItem item) => Key(item.contentType, item.contentCode);

        /// <summary>The quest as the detail screen consumes it; item titles become labels.</summary>
        public static Quest ToQuest(CurrentQuest current)
        {
            if (current == null)
            {
                return null;
            }
            return new Quest
            {
                id = current.questId,
                code = current.questCode,
                name = current.name,
                description = current.description,
                // GetDimension accepts a code as well as an id
                dimensionId = current.dimensionCode,
                level = current.level,
                items = SortedItems(current)
                    .Select(it => new QuestItem
                    {
                        contentType = it.contentType,
                        contentCode = it.contentCode,
                        label = it.title,
                        sortOrder = it.sortOrder,
                    })
                    .ToArray(),
            };
        }

        /// <summary>Status per quest item, looked up by content type and code.</summary>
        public static Func<QuestItem, QuestItemStatus> StatusLookup(CurrentQuest current)
        {
            var byKey = new Dictionary<string, CurrentQuestItem>(StringComparer.OrdinalIgnoreCase);
            foreach (CurrentQuestItem it in current?.items ?? Array.Empty<CurrentQuestItem>())
            {
                if (it != null)
                {
                    byKey[Key(it.contentType, it.contentCode)] = it;
                }
            }

            return item =>
            {
                if (item == null || !byKey.TryGetValue(Key(item.contentType, item.contentCode), out CurrentQuestItem it))
                {
                    return default;
                }
                bool isMission = string.Equals(it.contentType, QuestContentType.Mission, StringComparison.OrdinalIgnoreCase);
                return new QuestItemStatus
                {
                    Completed = it.status == CurrentQuestItemStatus.Completed,
                    // A wrong quiz answer stays "not done", as before; only missions show a failed state
                    Failed = isMission && it.status == CurrentQuestItemStatus.Failed,
                    MissionPercent = isMission ? it.progress : 0f,
                    NotStarted = isMission && IsNotStarted(it),
                    StartedAt = isMission ? it.startedAt : null,
                    Retry = it.status == CurrentQuestItemStatus.Failed,
                };
            };
        }

        /// <summary>
        /// Missions of the quest left to (re)start — not started or failed — counted only while none is running
        /// (started, not completed or failed); 0 otherwise, for a completed quest, or on backends that don't report startedAt.
        /// </summary>
        public static int MissionsWaitingToStart(CurrentQuest quest)
        {
            if (quest == null || quest.completed)
            {
                return 0;
            }

            int waiting = 0;
            foreach (CurrentQuestItem it in SortedItems(quest))
            {
                if (!string.Equals(it.contentType, QuestContentType.Mission, StringComparison.OrdinalIgnoreCase) ||
                    it.status == CurrentQuestItemStatus.Completed)
                {
                    continue;
                }
                if (it.status == CurrentQuestItemStatus.Failed)
                {
                    // Only a restart brings it back
                    waiting++;
                    continue;
                }
                if (!IsNotStarted(it))
                {
                    // A mission is running: nothing to remind
                    return 0;
                }
                waiting++;
            }
            return waiting;
        }

        /// <summary>
        /// True when a running mission of the quest (started, not completed or failed) is reported with meal logs,
        /// i.e. its catalog entry offers the Quick Meal Log. Home shows its quick meal button only then.
        /// </summary>
        public static bool NeedsQuickMealLog(CurrentQuest quest)
        {
            if (quest == null || quest.completed)
            {
                return false;
            }

            foreach (CurrentQuestItem it in SortedItems(quest))
            {
                if (!string.Equals(it.contentType, QuestContentType.Mission, StringComparison.OrdinalIgnoreCase) ||
                    it.status == CurrentQuestItemStatus.Completed ||
                    it.status == CurrentQuestItemStatus.Failed ||
                    IsNotStarted(it))
                {
                    continue;
                }
                if (MissionInteractionCatalog.Get(it.contentCode).AutoModules.Contains(MissionInteractionCatalog.QuickMealLog))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>Share of the quest's items done (0-1); null for a quest without items.</summary>
        public static float? CompletedFraction(CurrentQuest quest)
        {
            CurrentQuestItem[] items = SortedItems(quest);
            if (items.Length == 0)
            {
                return null;
            }
            return quest.completed ? 1f : (float)items.Count(it => it.status == CurrentQuestItemStatus.Completed) / items.Length;
        }

        /// <summary>Same rule as MissionProgressState.IsStarted, for a current-quest item.</summary>
        internal static bool IsNotStarted(CurrentQuestItem it)
        {
            return it.StartedAtReported && !it.startedAt.HasValue && it.progress <= 0f &&
                   it.status != CurrentQuestItemStatus.Completed &&
                   it.status != CurrentQuestItemStatus.Failed &&
                   it.status != CurrentQuestItemStatus.InProgress;
        }

        internal static CurrentQuestItem[] SortedItems(CurrentQuest quest)
        {
            return (quest?.items ?? Array.Empty<CurrentQuestItem>()).Where(it => it != null).OrderBy(it => it.sortOrder).ToArray();
        }

        internal static string Key(string contentType, string contentCode) => $"{contentType}|{contentCode}";
    }
}
