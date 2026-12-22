using System;
using System.Collections.Generic;
using System.Linq;

using Unity.AppUI.Navigation;

namespace eu.foodmission.platform
{
    /// <summary>What a content list looked like when one of its items was opened, to find it the same on the way back.</summary>
    public class ContentListPosition
    {
        public string Level { get; set; }
        public string Status { get; set; }
        public string[] ExpandedDimensions { get; set; } = Array.Empty<string>();
        public string[] PreviousLevelsDimensions { get; set; } = Array.Empty<string>();
        public string[] OpenedUpperLevels { get; set; } = Array.Empty<string>();
        public float ScrollY { get; set; }

        public static ContentListPosition Capture(string level, string status, HashSet<string> expanded, HashSet<string> previousLevels,
            HashSet<string> openedUpperLevels, float scrollY)
        {
            return new ContentListPosition
            {
                Level = level,
                Status = status,
                ExpandedDimensions = expanded.ToArray(),
                PreviousLevelsDimensions = previousLevels.ToArray(),
                OpenedUpperLevels = openedUpperLevels.ToArray(),
                ScrollY = scrollY
            };
        }

        public void RestoreDimensions(HashSet<string> expanded, HashSet<string> previousLevels, HashSet<string> openedUpperLevels)
        {
            expanded.Clear();
            expanded.UnionWith(ExpandedDimensions);
            previousLevels.Clear();
            previousLevels.UnionWith(PreviousLevelsDimensions);
            openedUpperLevels.Clear();
            openedUpperLevels.UnionWith(OpenedUpperLevels);
        }

        /// <summary>In OnEnter: the saved position when coming back from the item's screen, null otherwise. Forgets it either way.</summary>
        public static ContentListPosition Take(ref ContentListPosition saved, NavController controller, string itemDestination)
        {
            // currentDestination is still the screen being left
            NavDestination left = controller?.currentDestination;
            ContentListPosition position = left != null && left.name == itemDestination ? saved : null;
            saved = null;
            return position;
        }
    }
}
