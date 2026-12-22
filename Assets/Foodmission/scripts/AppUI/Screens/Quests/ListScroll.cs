using System;

namespace eu.foodmission.platform
{
    /// <summary>Where to scroll a list of groups. Positions are in the content; view is the height not covered by the nav bar.</summary>
    public static class ListScroll
    {
        /// <summary>From the top of the list to a row: with its group's header when both fit, otherwise the row in the middle.</summary>
        public static float ToRow(float rowTop, float rowBottom, float groupTop, float view)
        {
            if (rowBottom <= view)
            {
                return 0f;
            }
            if (rowBottom - groupTop <= view)
            {
                return groupTop;
            }
            return Math.Max(0f, (rowTop + rowBottom - view) / 2f);
        }

        /// <summary>After opening a group: just enough to see all of it, or its header at the top when it is taller. Never scrolls up.</summary>
        public static float ToOpenedGroup(float current, float groupTop, float groupBottom, float view)
        {
            return Math.Max(current, Math.Min(groupBottom - view, groupTop));
        }
    }
}
