#if FM_TEST_LAUNCH_NOTIFICATION
using System;

using Unity.AppUI.MVVM;

using UnityEngine;
using UnityEngine.Localization.Settings;

namespace eu.foodmission.platform
{
    /// <summary>
    /// Development test (FM_TEST_LAUNCH_NOTIFICATION define): each time Home is reached, schedules a daily meal
    /// reminder 5 minutes later, so opening the app from a notification can be tested on a device
    /// (open, close the app, wait, tap). Remove the define before building for the pilot.
    /// </summary>
    public static class DevLaunchNotificationTest
    {
        public const string NotificationId = "dev_launch_notification_test";
        public const int DelaySeconds = 5 * 60;

        public static void Schedule()
        {
            try
            {
                var notificationService = App.current?.services?.GetService<INotificationService>();
                if (notificationService == null)
                {
                    return;
                }
                if (!notificationService.AreNotificationsEnabled())
                {
                    Debug.LogWarning("[DevLaunchNotificationTest] Notifications are disabled, nothing scheduled");
                    return;
                }

                string title = LocalizationSettings.StringDatabase.GetLocalizedString("UI", "NOTIFICATION_DAILY_MEAL_REMINDER_TITLE");
                string body = LocalizationSettings.StringDatabase.GetLocalizedString("UI", "NOTIFICATION_DAILY_MEAL_REMINDER_BODY");

                notificationService.CancelNotification(NotificationId);
                notificationService.ScheduleLocalNotificationInSeconds(NotificationId, title, body, DelaySeconds,
                    NotificationChannels.DailyRemindersId, DailyMealReminderService.NotificationAction, null);
                Debug.LogWarning($"[DevLaunchNotificationTest] Test notification scheduled for {DateTime.Now.AddSeconds(DelaySeconds):HH:mm:ss}");
            }
            catch (Exception ex)
            {
                Debug.LogError($"[DevLaunchNotificationTest] Schedule failed: {ex.Message}");
            }
        }
    }
}
#endif
