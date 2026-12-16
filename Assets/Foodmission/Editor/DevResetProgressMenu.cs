using System;

using UnityEditor;
using UnityEngine;

namespace eu.foodmission.platform.Editor
{
    /// <summary>
    /// Starts quests and missions from scratch for the logged-in user: runs _desarrollo/local-env/reset-progress.sh on
    /// the local backend and clears what the device remembers about them. XP, points, badges and levels stay.
    /// Only outside Play Mode: a running app would keep (and save again) what this clears.
    /// </summary>
    public static class DevResetProgressMenu
    {
        private const string ScriptName = "reset-progress.sh";
        private const string ProgressItem = "Foodmission/Dev/Reset quests and missions";
        private const string ProgressAndMealsItem = "Foodmission/Dev/Reset quests, missions and logged meals";

        // Apart from the "Advance" items
        private const int Priority = 1100;

        [MenuItem(ProgressItem, false, Priority)]
        private static void ResetProgress() => Reset(false);

        [MenuItem(ProgressAndMealsItem, false, Priority + 1)]
        private static void ResetProgressAndMeals() => Reset(true);

        [MenuItem(ProgressItem, true)]
        [MenuItem(ProgressAndMealsItem, true)]
        private static bool CanReset() => !EditorApplication.isPlayingOrWillChangePlaymode;

        private static void Reset(bool withMeals)
        {
            try
            {
                var storage = new LocalStorageService();
                if (!DevLocalBackend.TryGetUser(storage, out AppState state, out string problem))
                {
                    Show(problem);
                    return;
                }

                string what = "the current quest and all quest, mission, challenge, quiz and food fact progress"
                    + (withMeals ? ", plus all logged meals and actions (swaps, food waste, packaging…)" : "");
                if (!EditorUtility.DisplayDialog("Reset progress", $"Delete {what} of {state.userEmail} on the local backend?\n\nXP, points, badges and levels stay. This can't be undone.", "Delete", "Cancel"))
                {
                    return;
                }

                string arguments = DevLocalBackend.Quote(state.userEmail) + (withMeals ? " --meals" : "") + " --apply";
                if (!DevLocalBackend.RunScript(ScriptName, arguments, out string output))
                {
                    Show($"{ScriptName} failed, nothing was changed.\n\n{DevLocalBackend.Tail(output)}");
                    return;
                }

                ClearLocal(storage, state, withMeals);
                Debug.Log($"[DevResetProgressMenu] Reset progress of {state.userEmail} (meals: {withMeals})\n{output}");
                Show($"Progress of {state.userEmail} deleted. Enter Play Mode and choose a quest.");
            }
            catch (Exception ex)
            {
                Debug.LogError($"[DevResetProgressMenu] Reset failed: {ex}");
                Show($"Reset failed: {ex.Message}");
            }
        }

        /// <summary>Forgets on the device what belongs to the deleted progress; the session and the settings stay.</summary>
        public static void ClearLocal(ILocalStorageService storage, AppState state, bool withMeals)
        {
            string userId = state.userId;
            state.userCurrentQuestId = "";
            state.checkInAnswers = new string[0];
            state.checkInAnswersPendingSync = false;
            storage.SetValue(StoreService.APP_STATE_KEY, state);

            foreach (string key in new[]
            {
                MissionNudgeService.StorageKey(userId),
                MissionFailureService.StorageKey(userId),
                MissionLastDayService.ShownKey(userId),
                MissionLastDayService.SecuredKey(userId),
                DailyFoodFactService.StorageKey(userId),
                FoodFactService.ReadFactsKey(userId)
            })
            {
                storage.DeleteValue(key);
            }
            if (withMeals)
            {
                // Also drops the pantry, recipe and shopping list caches: the app loads them again
                UserLocalData.Clear(storage);
            }

            // Raw PlayerPrefs key (no FM_ prefix): the same quest is celebrated again when completed
            PlayerPrefs.DeleteKey(HomeScreenViewModel.CelebratedQuestsKey(userId));
            PlayerPrefs.Save();
        }

        private static void Show(string message) => EditorUtility.DisplayDialog("Reset progress", message, "OK");
    }
}
