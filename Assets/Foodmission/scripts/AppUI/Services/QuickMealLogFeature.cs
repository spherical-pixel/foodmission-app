using Unity.AppUI.Navigation.Generated;

namespace eu.foodmission.platform
{
    /// <summary>
    /// Switch for the simplified (quick) meal log as an entry point. Off: no screen offers it (Home and Quests
    /// quest card, the full log's switch) and mission/nudge buttons that pointed to it open the full meal log,
    /// which reports the same mission facts. Meals already logged with it still open in it to be edited.
    /// The code stays in case it is turned back on. Tests switch it on.
    /// </summary>
    public static class QuickMealLogFeature
    {
        public static bool Enabled = false;

        /// <summary>The action to navigate with: the quick meal log action becomes the full meal log while switched off.</summary>
        public static string Route(string action)
        {
            if (!Enabled && action == Actions.open_quick_meal_log)
            {
                return Actions.go_to_meallog;
            }
            return action;
        }
    }
}
