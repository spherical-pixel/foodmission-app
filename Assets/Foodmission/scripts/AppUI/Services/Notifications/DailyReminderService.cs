using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

using UnityEngine;
using UnityEngine.Localization.Settings;

namespace eu.foodmission.platform
{
    /// <summary>One reminder a day at the preferred time (mission last day, check-in or meals), plus the ones after days without opening the app.</summary>
    public interface IDailyReminderService
    {
        /// <summary>Schedules the next days' reminders, also the mission last-day ones, and cancels the ones that no longer apply. Never throws.</summary>
        Task SyncAsync();
    }

    /// <summary>
    /// Keeps <see cref="DailyReminderPlan.WindowDays"/> days of reminders scheduled. Synced on Home entry, on app resume,
    /// when notifications are enabled or the preferred time changes; today's meal reminder is cancelled as soon as a meal of today
    /// is saved, and today's check-in reminder as soon as today is told in the check-in.
    /// </summary>
    public class DailyReminderService : IDailyReminderService, IDisposable
    {
        public const string MealAction = "go_to_meal_log";
        public const string CheckInAction = MissionLastDayService.NotificationAction;
        public const string InactivityAction = "go_to_home";

        private readonly IStoreService _storeService;
        private readonly INotificationService _notificationService;
        private readonly IMealLogService _mealLogService;
        private readonly ILocalStorageService _localStorage;
        private readonly IMissionLastDayService _missionLastDayService;
        private readonly ICheckInService _checkInService;

        private bool _syncing;
        private bool _syncAgain;

        public Func<DateTime> Clock { get; set; } = () => DateTime.Now;
        /// <summary>Localized UI text; replaceable in tests.</summary>
        public Func<string, string> Text { get; set; } = key => LocalizationSettings.StringDatabase.GetLocalizedString("UI", key);

        public DailyReminderService(
            IStoreService storeService,
            INotificationService notificationService,
            IMealLogService mealLogService,
            ILocalStorageService localStorage,
            IMissionLastDayService missionLastDayService,
            ICheckInService checkInService)
        {
            _missionLastDayService = missionLastDayService;
            _checkInService = checkInService;
            _storeService = storeService;
            _notificationService = notificationService;
            _mealLogService = mealLogService;
            _localStorage = localStorage;

            if (_notificationService != null)
            {
                _notificationService.RemindersChanged += OnRemindersChanged;
            }
            if (_mealLogService != null)
            {
                _mealLogService.MealLogSaved += OnMealLogSaved;
            }
            if (_checkInService != null)
            {
                _checkInService.DaysAnswered += OnCheckInDaysAnswered;
            }
        }

        public static string ScheduledIdsKey(string userId) => "daily_meal_reminder_ids_" + userId;

        private string UserId => _storeService?.GetAppState()?.userId;

        public async Task SyncAsync()
        {
            // One sync at a time: enabling notifications and changing the time can both ask for one
            if (_syncing)
            {
                _syncAgain = true;
                return;
            }

            _syncing = true;
            try
            {
                do
                {
                    _syncAgain = false;
                    await SyncOnceAsync();
                }
                while (_syncAgain);
            }
            finally
            {
                _syncing = false;
            }
        }

        private async Task SyncOnceAsync()
        {
            string userId = UserId;
            if (_notificationService == null || string.IsNullOrEmpty(userId))
            {
                return;
            }

            try
            {
                _notificationService.CancelNotification(DailyReminderPlan.LegacyId);
                bool enabled = _notificationService.AreNotificationsEnabled();
                if (!enabled)
                {
                    CancelInactivityReminders();
                }

                var scheduled = new List<string>();
                if (enabled)
                {
                    IReadOnlyList<MissionDeadlines.ActiveMission> running = _missionLastDayService != null
                        ? await _missionLastDayService.SyncRemindersAsync()
                        : Array.Empty<MissionDeadlines.ActiveMission>();
                    // Logged out or changed user meanwhile: these reminders would be someone else's
                    if (UserId != userId)
                    {
                        return;
                    }
                    ScheduleInactivityReminders(userId);
                    // Missions unreadable (offline...): what is scheduled is still the best guess
                    if (running == null && LoadScheduled(userId).Count > 0)
                    {
                        return;
                    }

                    DateTime now = Clock();
                    TimeSpan preferredTime = PreferredTime();
                    bool toldToday = await IsTodayToldAsync(now, preferredTime, running, userId);
                    if (UserId != userId)
                    {
                        return;
                    }

                    HashSet<DateTime> missionDays = MissionLastDayService.ReminderDays(_localStorage, userId);
                    foreach (var (at, kind) in DailyReminderPlan.Build(now, preferredTime, running, missionDays, toldToday))
                    {
                        string id = DailyReminderPlan.IdFor(kind, at);
                        bool checkIn = kind == DailyReminderKind.CheckIn;
                        Schedule(id, checkIn ? "NOTIFICATION_CHECKIN_REMINDER" : "NOTIFICATION_DAILY_MEAL_REMINDER", at, checkIn ? CheckInAction : MealAction);
                        scheduled.Add(id);
                    }
                }

                foreach (string stale in LoadScheduled(userId).Except(scheduled))
                {
                    _notificationService.CancelNotification(stale);
                }
                _localStorage?.SetValue(ScheduledIdsKey(userId), scheduled);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[DailyReminderService] SyncAsync failed: {ex.Message}");
            }
        }

        private List<string> LoadScheduled(string userId) => _localStorage?.GetValue<List<string>>(ScheduledIdsKey(userId)) ?? new List<string>();

        /// <summary>Texts from <paramref name="textKey"/>_TITLE and _BODY.</summary>
        private void Schedule(string id, string textKey, DateTime at, string action)
        {
            _notificationService.CancelNotification(id);
            _notificationService.ScheduleLocalNotification(id, Text(textKey + "_TITLE"), Text(textKey + "_BODY"), at,
                NotificationChannels.DailyRemindersId, action, null);
        }

        /// <summary>Counted from now: every sync (the app is open) pushes them back. A mission's last day goes first.</summary>
        private void ScheduleInactivityReminders(string userId)
        {
            HashSet<DateTime> missionDays = MissionLastDayService.ReminderDays(_localStorage, userId);
            foreach (int days in DailyReminderPlan.InactivityDays)
            {
                string id = DailyReminderPlan.InactivityIdFor(days);
                DateTime at = DailyReminderPlan.InactivityAt(Clock(), PreferredTime(), days);
                if (missionDays.Contains(at.Date))
                {
                    _notificationService.CancelNotification(id);
                    continue;
                }
                Schedule(id, "NOTIFICATION_INACTIVE_" + days, at, InactivityAction);
            }
        }

        private void CancelInactivityReminders()
        {
            foreach (int days in DailyReminderPlan.InactivityDays)
            {
                _notificationService.CancelNotification(DailyReminderPlan.InactivityIdFor(days));
            }
        }

        /// <summary>
        /// Nothing left to remind today: the check-in is done while a mission runs (its last-day reminder goes too), or a meal
        /// is logged otherwise. Not asked once today's time is past.
        /// </summary>
        private async Task<bool> IsTodayToldAsync(DateTime now, TimeSpan preferredTime, IReadOnlyList<MissionDeadlines.ActiveMission> running, string userId)
        {
            DateTime at = now.Date.Add(preferredTime);
            if (at <= now)
            {
                return false;
            }
            if (DailyReminderPlan.KindAt(at, running) == DailyReminderKind.Meal)
            {
                return await HasMealLoggedTodayAsync(now);
            }
            if (_checkInService == null)
            {
                return false;
            }

            var (plan, error) = await _checkInService.LoadPlanAsync();
            bool done = error == null && HomeQuestAgenda.CheckInState(plan) == HomeCheckInState.Done;
            if (done && UserId == userId)
            {
                MissionLastDayService.CancelReminder(_notificationService, _localStorage, userId, now);
            }
            return done;
        }

        /// <summary>Any non-draft meal log from today's midnight on. False when the logs can't be read (better one reminder too many).</summary>
        private async Task<bool> HasMealLoggedTodayAsync(DateTime nowLocal)
        {
            if (_mealLogService == null)
            {
                return false;
            }
            string from = nowLocal.Date.ToUniversalTime().ToString("o");
            string to = nowLocal.ToUniversalTime().ToString("o");
            var (logs, error) = await _mealLogService.GetLogsAsync(1, 10, null, from, to);
            if (error != null || logs?.data == null)
            {
                return false;
            }
            return logs.data.Any(log => log != null && log.status != MealLogStatus.Draft);
        }

        private void OnMealLogSaved(MealLog log)
        {
            string userId = UserId;
            if (log == null || string.IsNullOrEmpty(userId) || !TryParseLocal(log.timestamp, out DateTime atLocal))
            {
                return;
            }

            DateTime today = Clock().Date;
            if (atLocal.Date != today)
            {
                return;
            }

            CancelScheduled(userId, DailyReminderPlan.IdFor(DailyReminderKind.Meal, today));
        }

        private void OnCheckInDaysAnswered(IReadOnlyCollection<DateTime> days)
        {
            string userId = UserId;
            DateTime today = Clock().Date;
            if (string.IsNullOrEmpty(userId) || days == null || !days.Any(d => d.Date == today))
            {
                return;
            }

            CancelScheduled(userId, DailyReminderPlan.IdFor(DailyReminderKind.CheckIn, today));
            MissionLastDayService.CancelReminder(_notificationService, _localStorage, userId, today);
        }

        private void CancelScheduled(string userId, string id)
        {
            _notificationService?.CancelNotification(id);
            List<string> scheduled = LoadScheduled(userId);
            if (scheduled.Remove(id))
            {
                _localStorage?.SetValue(ScheduledIdsKey(userId), scheduled);
            }
        }

        private void OnRemindersChanged()
        {
            // Turning notifications off cancelled them all, and a new time moves them: the saved list no longer holds
            string userId = UserId;
            if (!string.IsNullOrEmpty(userId))
            {
                LoadScheduled(userId).ForEach(id => _notificationService?.CancelNotification(id));
                _localStorage?.SetValue(ScheduledIdsKey(userId), new List<string>());
            }
            _ = SyncAsync();
        }

        private TimeSpan PreferredTime() => NotificationTime.Parse(_storeService?.GetAppState()?.notificationPreferredTime);

        private static bool TryParseLocal(string timestamp, out DateTime local)
        {
            local = default;
            if (string.IsNullOrEmpty(timestamp) ||
                !DateTime.TryParse(timestamp, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime parsed))
            {
                return false;
            }
            local = parsed.Kind == DateTimeKind.Unspecified ? parsed : parsed.ToLocalTime();
            return true;
        }

        public void Dispose()
        {
            if (_notificationService != null)
            {
                _notificationService.RemindersChanged -= OnRemindersChanged;
            }
            if (_mealLogService != null)
            {
                _mealLogService.MealLogSaved -= OnMealLogSaved;
            }
            if (_checkInService != null)
            {
                _checkInService.DaysAnswered -= OnCheckInDaysAnswered;
            }
        }
    }
}
