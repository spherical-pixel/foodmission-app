using System;
using System.Collections.Generic;
using System.Linq;

using UnityEngine;

namespace eu.foodmission.platform
{
    /// <summary>
    /// Order in which the items of the current quest were completed, as seen on this device: current-quest doesn't tell
    /// when. Shared by Home and the quest detail, so the newest one is always the last in both. Only the current quest is
    /// kept; what was completed before the first look (another device, a reinstall) keeps the order of the quest.
    /// </summary>
    public static class QuestCompletionOrder
    {
        // PlayerPrefs, without the FM_ prefix. First line: the quest; then one item per line
        public static string PrefsKey(string userId) => $"quest_completion_order_{userId}";

        /// <summary>Adds the newly completed items at the end and returns them all in order.</summary>
        /// <param name="completed">Keys of the completed items, in the order of the quest.</param>
        public static IReadOnlyList<string> Update(string userId, string questId, IReadOnlyList<string> completed)
        {
            if (string.IsNullOrEmpty(userId) || string.IsNullOrEmpty(questId))
            {
                return completed;
            }

            string saved = PlayerPrefs.GetString(PrefsKey(userId), "");
            string[] lines = saved.Split('\n');
            IEnumerable<string> known = lines[0] == questId ? lines.Skip(1) : Enumerable.Empty<string>();
            List<string> order = known.Intersect(completed, StringComparer.OrdinalIgnoreCase)
                .Union(completed, StringComparer.OrdinalIgnoreCase)
                .ToList();

            string updated = string.Join("\n", order.Prepend(questId));
            if (updated != saved)
            {
                PlayerPrefs.SetString(PrefsKey(userId), updated);
                PlayerPrefs.Save();
            }
            return order;
        }
    }
}
