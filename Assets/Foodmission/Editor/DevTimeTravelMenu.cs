using System;
using System.Collections.Generic;
using System.Linq;

using Unity.AppUI.MVVM;
using Unity.AppUI.Redux;

using UnityEditor;
using UnityEngine;

namespace eu.foodmission.platform.Editor
{
    /// <summary>
    /// Simulates the passing of days for the logged-in user: runs _desarrollo/local-env/advance-day.sh on the local
    /// backend (moves the user's history, then re-scores their missions like the hourly rules cron) and moves the dates
    /// the app keeps on the device by the same amount (check-in nudge, survey cycle, acknowledged failures, celebration
    /// cursor, answered check-in days). Works in and out of Play Mode; in Play Mode re-enter Home.
    /// </summary>
    public static class DevTimeTravelMenu
    {
        private const string ScriptName = "advance-day.sh";

        [MenuItem("Foodmission/Dev/Advance 1 day")]
        private static void Advance1() => Advance(1);

        [MenuItem("Foodmission/Dev/Advance 2 days")]
        private static void Advance2() => Advance(2);

        [MenuItem("Foodmission/Dev/Advance 3 days")]
        private static void Advance3() => Advance(3);

        [MenuItem("Foodmission/Dev/Advance 4 days")]
        private static void Advance4() => Advance(4);

        [MenuItem("Foodmission/Dev/Advance 5 days")]
        private static void Advance5() => Advance(5);

        [MenuItem("Foodmission/Dev/Advance 6 days")]
        private static void Advance6() => Advance(6);

        [MenuItem("Foodmission/Dev/Advance 7 days")]
        private static void Advance7() => Advance(7);

        public static void Advance(int days)
        {
            try
            {
                var storage = new LocalStorageService();
                if (!DevLocalBackend.TryGetUser(storage, out AppState state, out string problem))
                {
                    Show(problem);
                    return;
                }

                if (!DevLocalBackend.RunScript(ScriptName, $"{DevLocalBackend.Quote(state.userEmail)} {days} --apply", out string output))
                {
                    Show($"{ScriptName} failed, local dates were not changed.\n\n{DevLocalBackend.Tail(output)}");
                    return;
                }

                List<string> shifted = ShiftLocalDates(storage, state.userId, days);
                string backend = string.Join("\n", output.Split('\n').Where(l => l.StartsWith("UPDATE", StringComparison.Ordinal) || l.StartsWith("User:", StringComparison.Ordinal) || l.StartsWith("Rules:", StringComparison.Ordinal)));
                string local = shifted.Count > 0 ? string.Join("\n", shifted) : "(no local state to shift)";
                Debug.Log($"[DevTimeTravelMenu] Advanced {days} day(s) for {state.userEmail}\n{backend}\nLocal: {string.Join(", ", shifted)}");
                Show($"Advanced {days} day(s) for {state.userEmail}.\n\nBackend:\n{backend}\n\nLocal:\n{local}\n\nIn Play Mode, leave Home and enter it again.");
            }
            catch (Exception ex)
            {
                Debug.LogError($"[DevTimeTravelMenu] Advance failed: {ex}");
                Show($"Advance failed: {ex.Message}");
            }
        }

        private static List<string> ShiftLocalDates(LocalStorageService storage, string userId, int days)
        {
            var shifted = new List<string>();
            ShiftStored(storage, MissionNudgeService.StorageKey(userId), days, MissionNudgeService.ShiftStoredDates, "check-in nudge", shifted);
            ShiftStored(storage, MissionFailureService.StorageKey(userId), days, MissionFailureService.ShiftStoredDates, "acknowledged failures", shifted);
            ShiftStored(storage, PilotSurveyService.CycleStorageKeyFor(userId), days, PilotSurveyService.ShiftStoredDates, "survey cycle", shifted);
            ShiftStored(storage, DailyFoodFactService.StorageKey(userId), days, DailyFoodFactService.ShiftStoredDates, "daily food fact", shifted);

            if (ShiftCheckInAnswers(storage, days))
            {
                shifted.Add("answered check-in days");
            }

            // The celebration cursor is a raw PlayerPrefs key (no FM_ prefix)
            string cursorKey = HomeScreenViewModel.CelebrationCursorKey(userId);
            string cursor = PlayerPrefs.GetString(cursorKey, "");
            string movedCursor = HomeScreenViewModel.ShiftCelebrationCursor(cursor, days);
            if (movedCursor != cursor)
            {
                PlayerPrefs.SetString(cursorKey, movedCursor);
                shifted.Add("celebration cursor");
            }

            PlayerPrefs.Save();
            return shifted;
        }

        /// <summary>In Play Mode the store owns the state (and would overwrite the saved copy), so the change goes through it.</summary>
        private static bool ShiftCheckInAnswers(LocalStorageService storage, int days)
        {
            IStoreService live = Application.isPlaying ? App.current?.services?.GetService<IStoreService>() : null;
            AppState state = live != null ? live.GetAppState() : storage.GetValue<AppState>(StoreService.APP_STATE_KEY, null);
            if (state?.checkInAnswers == null || state.checkInAnswers.Length == 0)
            {
                return false;
            }

            string[] moved = CheckInDayEntries.ShiftStoredDates(state.checkInAnswers, days);
            if (live != null)
            {
                live.store.Dispatch(AppActions.rememberCheckInAnswers.Invoke(moved));
            }
            else
            {
                state.checkInAnswers = moved;
                state.checkInAnswersPendingSync = true;
                storage.SetValue(StoreService.APP_STATE_KEY, state);
            }
            return true;
        }

        private static void ShiftStored(LocalStorageService storage, string key, int days, Func<string, int, string> shift, string label, List<string> shifted)
        {
            string json = storage.GetValue<string>(key, null);
            string moved = shift(json, days);
            if (moved != json)
            {
                storage.SetValue(key, moved);
                shifted.Add(label);
            }
        }

        private static void Show(string message) => EditorUtility.DisplayDialog("Dev time travel", message, "OK");
    }
}
