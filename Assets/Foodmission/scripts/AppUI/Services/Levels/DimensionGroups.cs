using System;
using System.Collections.Generic;
using System.Linq;

namespace eu.foodmission.platform
{
    /// <summary>A dimension of the content lists (quests, missions, challenges, quizzes, food facts), as its header shows it.</summary>
    public interface IDimensionGroup
    {
        Dimension Dimension { get; }
        /// <summary>The user's level in this dimension (null for the fallback group without a dimension).</summary>
        string UserLevel { get; }
        /// <summary>Counts only the user's level in the dimension, or the level chosen in the filter.</summary>
        int TotalCount { get; }
        int CompletedCount { get; }
        bool IsExpanded { get; set; }
        /// <summary>Items below the user's level in this dimension (hidden unless ShowsPreviousLevels); 0 = no row.</summary>
        int PreviousLevelsCount { get; }
        bool ShowsPreviousLevels { get; }
        /// <summary>Levels above the user's, folded into one row each unless opened.</summary>
        IReadOnlyList<string> UpperLevels { get; }
        IReadOnlyList<string> OpenedUpperLevels { get; }
    }

    /// <summary>What the content lists share about their dimensions.</summary>
    public static class DimensionGroups
    {
        public static string CodeOf(IDimensionGroup group) => group?.Dimension?.code ?? group?.Dimension?.id;

        /// <summary>One dimension open at a time: opening one closes the others.</summary>
        public static void Toggle(HashSet<string> expanded, IEnumerable<IDimensionGroup> groups, string dimensionCodeOrId)
        {
            if (string.IsNullOrEmpty(dimensionCodeOrId))
            {
                return;
            }

            bool opens = !expanded.Contains(dimensionCodeOrId);
            expanded.Clear();
            if (opens)
            {
                expanded.Add(dimensionCodeOrId);
            }

            foreach (IDimensionGroup group in groups ?? Enumerable.Empty<IDimensionGroup>())
            {
                group.IsExpanded = opens && string.Equals(CodeOf(group), dimensionCodeOrId, StringComparison.OrdinalIgnoreCase);
            }
        }

        /// <summary>The items of the level, or all of them when there is none (never "0/0").</summary>
        public static List<T> OfLevel<T>(List<T> items, Func<T, string> levelOf, string level)
        {
            List<T> ofLevel = items.Where(it => string.Equals(levelOf(it), level, StringComparison.OrdinalIgnoreCase)).ToList();
            return ofLevel.Count > 0 ? ofLevel : items;
        }

        /// <summary>The levels whose items are all above the user's, lowest first: one with something to open is listed as usual.</summary>
        public static List<string> UpperLevels<T>(IEnumerable<T> items, Func<T, string> levelOf, Func<T, bool> isAboveUserLevel)
        {
            return items
                .Where(it => ContentLevel.IsValid(levelOf(it)))
                .GroupBy(it => ContentLevel.Normalize(levelOf(it)))
                .Where(level => level.All(isAboveUserLevel))
                .Select(level => level.Key)
                .OrderBy(ContentLevel.Rank)
                .ToList();
        }

        /// <summary>Remembers in the set whether the upper level is open in that dimension.</summary>
        public static void SetUpperLevelOpened(HashSet<string> opened, string dimensionCodeOrId, string level, bool isOpened)
        {
            string key = UpperLevelKey(dimensionCodeOrId, level);
            if (isOpened)
            {
                opened.Add(key);
            }
            else
            {
                opened.Remove(key);
            }
        }

        public static List<string> OpenedUpperLevels(HashSet<string> opened, Dimension dimension, IEnumerable<string> upperLevels)
        {
            return upperLevels.Where(level => opened.Contains(UpperLevelKey(dimension.code ?? dimension.id, level))).ToList();
        }

        private static string UpperLevelKey(string dimensionCodeOrId, string level) => $"{dimensionCodeOrId}|{level}";
    }
}
