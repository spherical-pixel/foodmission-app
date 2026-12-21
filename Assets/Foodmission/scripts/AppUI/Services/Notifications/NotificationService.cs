using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using Unity.AppUI.MVVM;
using UnityEngine.Localization.Settings;




#if UNITY_ANDROID
using Unity.Notifications.Android;
using UnityEngine.Android;
#endif

#if UNITY_IOS
using Unity.Notifications.iOS;
#endif

namespace eu.foodmission.platform
{
    /// <summary>
    /// Unified notification service handling local notifications (com.unity.mobile.notifications)
    /// and remote push notifications (Firebase Cloud Messaging) with local persistence.
    /// </summary>
    public class NotificationService : INotificationService, IDisposable
    {
        private const string STORAGE_KEY_PUSH_REG = "device_push_registration";
        private const string STORAGE_KEY_PROMPTED = "notification_permission_prompted";
        private const string STORAGE_KEY_LAST_TOKEN = "last_fcm_token";
        private const string STORAGE_KEY_SCHEDULED_PANTRY = "scheduled_pantry_reminders";
        private const string PANTRY_DAY_ID_PREFIX = "pantry_day_";
        private const int MAX_PANTRY_NAMES = 3;

        private readonly IStoreService _storeService;
        private readonly ILocalStorageService _localStorageService;
        private readonly IAuthService _authService;

        private DevicePushRegistration _currentPushRegistration;
        private Dictionary<string, ScheduledPantryReminderRecord> _scheduledPantryRegistry;
        private List<ScheduledPantryDayRecord> _scheduledPantryDays = new List<ScheduledPantryDayRecord>();
        private bool _isInitialized = false;

        public event Action<NotificationPayload> OnNotificationOpened;
        public event Action<NotificationModel> OnNotificationReceived;
        public event Action RemindersChanged;

        public NotificationService(IStoreService storeService, ILocalStorageService localStorageService, IAuthService authService = null)
        {
            _storeService = storeService;
            _localStorageService = localStorageService;
            _authService = authService;
        }

        private IAuthService GetAuthService()
        {
            return _authService ?? App.current?.services?.GetService<IAuthService>();
        }

        public async Task InitializeAsync()
        {
            if (_isInitialized)
            {
                return;
            }

            _isInitialized = true;

            // 1. Restore local push registration data
            EnsurePushRegistrationLoaded();

            // Sync with Redux state
            _storeService.store?.Dispatch(AppActions.setDevicePushRegistration.Invoke(_currentPushRegistration));

            // 2. Setup native notification channels (Android channels without prompting permissions)
            SetupNativeChannels();

            // 3. Only initialize Firebase Messaging if notifications are explicitly enabled AND we already have an active registration
            if (AreNotificationsEnabled() && !string.IsNullOrEmpty(_currentPushRegistration.token))
            {
                await InitializeFirebaseMessagingAsync();
            }

            // 4. Check if the app was launched by tapping a notification
            CheckLaunchNotification();
        }

        public bool ShouldPromptForNotifications()
        {
            AppState state = _storeService.store?.GetState();
            if (state == null || string.IsNullOrEmpty(state.accessToken))
            {
                return false;
            }

            bool alreadyPrompted = _localStorageService.GetValue<bool>(STORAGE_KEY_PROMPTED, false);
            return !alreadyPrompted;
        }

        public async Task<bool> AcceptNotificationsAsync()
        {
            _localStorageService.SetValue(STORAGE_KEY_PROMPTED, true);
            bool granted = await RequestPermissionsAsync();
            SetNotificationsEnabled(granted);
            GetAuthService()?.SyncSettingsAsync();
            return granted;
        }

        public void DeclineNotifications()
        {
            _localStorageService.SetValue(STORAGE_KEY_PROMPTED, true);
            SetNotificationsEnabled(false);
            GetAuthService()?.SyncSettingsAsync();
        }

        public async Task<bool> RequestPermissionsAsync()
        {
            bool granted = true;

#if UNITY_ANDROID && !UNITY_EDITOR
            if (Permission.HasUserAuthorizedPermission("android.permission.POST_NOTIFICATIONS"))
            {
                granted = true;
            }
            else
            {
                var callbacks = new PermissionCallbacks();
                var tcs = new TaskCompletionSource<bool>();

                callbacks.PermissionGranted += _ => tcs.TrySetResult(true);
                callbacks.PermissionDenied += _ => tcs.TrySetResult(false);
                callbacks.PermissionDeniedAndDontAskAgain += _ => tcs.TrySetResult(false);

                Permission.RequestUserPermission("android.permission.POST_NOTIFICATIONS", callbacks);
                granted = await tcs.Task;
            }
#elif UNITY_IOS && !UNITY_EDITOR
            using (var req = new AuthorizationRequest(AuthorizationOption.Alert | AuthorizationOption.Badge | AuthorizationOption.Sound, true))
            {
                while (!req.IsFinished)
                {
                    await Task.Yield();
                }
                granted = req.Granted;
            }
#else
            await Task.Yield();
            granted = true;
#endif

            SetNotificationsEnabled(granted);
            return granted;
        }

        public bool AreNotificationsEnabled()
        {
            bool userOptIn = _storeService.store?.GetState()?.pushNotificationsEnabled ?? false;
            if (!userOptIn)
            {
                return false;
            }

#if UNITY_ANDROID && !UNITY_EDITOR
            if (!Permission.HasUserAuthorizedPermission("android.permission.POST_NOTIFICATIONS"))
            {
                return false;
            }
#elif UNITY_IOS && !UNITY_EDITOR
            var settings = iOSNotificationCenter.GetNotificationSettings();
            if (settings.AuthorizationStatus == AuthorizationStatus.Denied)
            {
                return false;
            }
#endif
            return true;
        }

        public void SetNotificationsEnabled(bool enabled)
        {
            _localStorageService.SetValue(STORAGE_KEY_PROMPTED, true);
            _storeService.store?.Dispatch(AppActions.setPushNotifications.Invoke(enabled));

            var reg = EnsurePushRegistrationLoaded();
            reg.notificationsEnabled = enabled;

            if (!enabled)
            {
                // Discard active registration token in Redux and server, and cancel all local scheduled notifications
                reg.token = "";
                reg.registeredAt = "";
                CancelAllNotifications();
            }
            else
            {
                // Restore cached token if available
                if (string.IsNullOrEmpty(reg.token))
                {
                    string cachedToken = _localStorageService.GetValue<string>(STORAGE_KEY_LAST_TOKEN, "");
                    if (!string.IsNullOrEmpty(cachedToken))
                    {
                        reg.token = cachedToken;
                        reg.registeredAt = DateTime.UtcNow.ToString("o");
                    }
                }
                _ = InitializeFirebaseMessagingAsync();
            }

            _localStorageService.SetValue(STORAGE_KEY_PUSH_REG, reg);
            _storeService.store?.Dispatch(AppActions.setDevicePushRegistration.Invoke(reg));

            if (enabled)
            {
                RaiseRemindersChanged();
            }
        }

        private void RaiseRemindersChanged()
        {
            try
            {
                RemindersChanged?.Invoke();
            }
            catch (Exception ex)
            {
                Debug.LogError($"[NotificationService] RemindersChanged handler failed: {ex.Message}");
            }
        }

        private Dictionary<string, ScheduledPantryReminderRecord> EnsureScheduledPantryRegistryLoaded()
        {
            if (_scheduledPantryRegistry == null)
            {
                _scheduledPantryRegistry = new Dictionary<string, ScheduledPantryReminderRecord>();
                var wrapper = _localStorageService.GetValue<ScheduledPantryRemindersRegistry>(STORAGE_KEY_SCHEDULED_PANTRY);
                if (wrapper?.records != null)
                {
                    foreach (var record in wrapper.records)
                    {
                        if (record != null && !string.IsNullOrEmpty(record.itemId))
                        {
                            _scheduledPantryRegistry[record.itemId] = record;
                            // Up to 0.1.x every product had its own notification
                            if (!wrapper.groupedByDay)
                            {
                                CancelNotification($"pantry_{record.itemId}");
                            }
                        }
                    }
                    _scheduledPantryDays = wrapper.days ?? new List<ScheduledPantryDayRecord>();
                }
            }
            return _scheduledPantryRegistry;
        }

        private void SaveScheduledPantryRegistry()
        {
            if (_scheduledPantryRegistry == null)
            {
                return;
            }
            _localStorageService.SetValue(STORAGE_KEY_SCHEDULED_PANTRY, new ScheduledPantryRemindersRegistry
            {
                records = new List<ScheduledPantryReminderRecord>(_scheduledPantryRegistry.Values),
                days = _scheduledPantryDays,
                groupedByDay = true
            });
        }

        private void ClearAllPantryReminders()
        {
            EnsureScheduledPantryRegistryLoaded().Clear();
            RefreshPantryNotifications();
        }

        /// <summary>
        /// One notification per reminder time with every product of that time; only the ones that changed are touched.
        /// Saves the registry.
        /// </summary>
        private void RefreshPantryNotifications()
        {
            var registry = EnsureScheduledPantryRegistryLoaded();
            var days = new List<ScheduledPantryDayRecord>();
            foreach (var group in registry.Values.GroupBy(r => r.reminderDeliveryTime))
            {
                if (!DateTime.TryParse(group.Key, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime at))
                {
                    continue;
                }

                List<ScheduledPantryReminderRecord> items = group.OrderBy(r => r.expiryDate, StringComparer.Ordinal)
                    .ThenBy(r => r.itemName, StringComparer.CurrentCulture).ToList();
                string names = string.Join(", ", items.Take(MAX_PANTRY_NAMES).Select(r => r.itemName));
                if (items.Count > MAX_PANTRY_NAMES)
                {
                    names += $" +{items.Count - MAX_PANTRY_NAMES}";
                }
                string bodyKey = items.Count == 1 ? "NOTIFICATION_ABOUT_TO_EXPIRE_BODY" : "NOTIFICATION_ABOUT_TO_EXPIRE_BODY_MANY";
                var day = new ScheduledPantryDayRecord
                {
                    id = PANTRY_DAY_ID_PREFIX + at.ToString("yyyy-MM-dd_HH-mm", CultureInfo.InvariantCulture),
                    body = LocalizationSettings.StringDatabase.GetLocalizedString("UI", bodyKey, new object[] { names })
                };
                days.Add(day);

                ScheduledPantryDayRecord previous = _scheduledPantryDays.Find(d => d.id == day.id);
                if (previous != null && previous.body == day.body)
                {
                    continue;
                }
                CancelNotification(day.id);
                if (at > DateTime.Now)
                {
                    string title = LocalizationSettings.StringDatabase.GetLocalizedString("UI", "NOTIFICATION_ABOUT_TO_EXPIRE_TITLE");
                    ScheduleNativeNotification(day.id, NotificationChannels.PantryExpiryId, title, day.body, at, "go_to_pantry",
                        items.Count == 1 ? items[0].itemId : "");
                }
            }

            foreach (ScheduledPantryDayRecord stale in _scheduledPantryDays.Where(d => days.All(n => n.id != d.id)))
            {
                CancelNotification(stale.id);
            }
            _scheduledPantryDays = days;
            SaveScheduledPantryRegistry();
        }

        public void SchedulePantryExpiryReminder(string itemId, string itemName, DateTime expiryDate)
        {
            if (!AreNotificationsEnabled() || string.IsNullOrEmpty(itemId))
            {
                return;
            }

            SetPantryRecord(itemId, itemName, expiryDate);
            RefreshPantryNotifications();
        }

        /// <summary>Reminder 48 h before the expiry date at the preferred time, or 24 h before if that is past; none if both are.</summary>
        private void SetPantryRecord(string itemId, string itemName, DateTime expiryDate)
        {
            var registry = EnsureScheduledPantryRegistryLoaded();
            TimeSpan preferredTime = NotificationTime.Parse(_storeService.store?.GetState()?.notificationPreferredTime);
            DateTime now = DateTime.Now;
            DateTime reminderTime = expiryDate.Date.Add(preferredTime).AddDays(-2);
            if (reminderTime <= now)
            {
                reminderTime = reminderTime.AddDays(1);
            }
            if (reminderTime <= now)
            {
                registry.Remove(itemId);
                return;
            }

            registry[itemId] = new ScheduledPantryReminderRecord
            {
                itemId = itemId,
                itemName = itemName,
                expiryDate = expiryDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                reminderDeliveryTime = DateTime.SpecifyKind(reminderTime, DateTimeKind.Unspecified).ToString("o", CultureInfo.InvariantCulture)
            };
        }

        public void CancelPantryReminder(string itemId)
        {
            if (!string.IsNullOrEmpty(itemId) && EnsureScheduledPantryRegistryLoaded().Remove(itemId))
            {
                RefreshPantryNotifications();
            }
        }

        public void SyncPantryReminders(IEnumerable<PantryItemView> items)
        {
            SyncPantryReminders(items?.Where(v => v?.Item != null).Select(v => (v.Item, v.DisplayName)));
        }

        public void SyncPantryReminders(IEnumerable<PantryItem> items)
        {
            SyncPantryReminders(items?.Where(i => i != null).Select(i => (i, (string)null)));
        }

        private void SyncPantryReminders(IEnumerable<(PantryItem Item, string DisplayName)> items)
        {
            if (!AreNotificationsEnabled())
            {
                ClearAllPantryReminders();
                return;
            }

            // Items no longer in the pantry, or without an expiry date now, go with the rest
            EnsureScheduledPantryRegistryLoaded().Clear();
            foreach (var (item, displayName) in items ?? Enumerable.Empty<(PantryItem, string)>())
            {
                if (!string.IsNullOrEmpty(item.id) && !string.IsNullOrEmpty(item.expiryDate) &&
                    PantryItem.TryParseExpiryDate(item.expiryDate, out DateTime expDate))
                {
                    string name = !string.IsNullOrEmpty(displayName)
                        ? displayName
                        : item.foodProduct?.name ?? item.genericFood?.foodName ?? "Producto";
                    SetPantryRecord(item.id, name, expDate);
                }
            }
            RefreshPantryNotifications();
        }

        public void ScheduleLocalNotification(string id, string title, string body, DateTime deliveryTime, string channelId = null, string action = null, string targetId = null)
        {
            if (!AreNotificationsEnabled())
            {
                return;
            }

            string channel = !string.IsNullOrEmpty(channelId) ? channelId : NotificationChannels.DailyRemindersId;
            ScheduleNativeNotification(id, channel, title, body, deliveryTime, action ?? "", targetId ?? "");
        }

        public void ScheduleLocalNotificationInSeconds(string id, string title, string body, int secondsDelay, string channelId = null, string action = null, string targetId = null)
        {
            DateTime fireTime = DateTime.UtcNow.AddSeconds(Math.Max(1, secondsDelay));
            ScheduleLocalNotification(id, title, body, fireTime, channelId, action, targetId);
        }

        public void RescheduleAllNotifications(TimeSpan preferredTime)
        {
            if (!AreNotificationsEnabled())
            {
                ClearAllPantryReminders();
                return;
            }

            // 1. Daily reminders depend on the missions and the meal logs: IDailyReminderService reschedules them
            RaiseRemindersChanged();

            // 2. Reschedule any cached pantry expiry items with recalculated delivery times
            var cachedPantry = _localStorageService.GetValue<PantryItemArrayWrapper>("pantry_cache");
            if (cachedPantry?.items != null)
            {
                ClearAllPantryReminders();
                SyncPantryReminders(cachedPantry.items);
            }
        }

        public void CancelNotification(string notificationId)
        {
            if (string.IsNullOrEmpty(notificationId)) return;

#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                int androidId = notificationId.GetHashCode() & 0x7fffffff;
                AndroidNotificationCenter.CancelNotification(androidId);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[NotificationService] Failed to cancel Android notification '{notificationId}': {ex.Message}");
            }
#elif UNITY_IOS && !UNITY_EDITOR
            try
            {
                iOSNotificationCenter.RemoveScheduledNotification(notificationId);
                iOSNotificationCenter.RemoveDeliveredNotification(notificationId);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[NotificationService] Failed to cancel iOS notification '{notificationId}': {ex.Message}");
            }
#endif
        }

        public void CancelAllNotifications()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                AndroidNotificationCenter.CancelAllNotifications();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[NotificationService] Failed to cancel all Android notifications: {ex.Message}");
            }
#elif UNITY_IOS && !UNITY_EDITOR
            try
            {
                iOSNotificationCenter.RemoveAllScheduledNotifications();
                iOSNotificationCenter.RemoveAllDeliveredNotifications();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[NotificationService] Failed to cancel all iOS notifications: {ex.Message}");
            }
#endif
            var registry = EnsureScheduledPantryRegistryLoaded();
            if (registry.Count > 0 || _scheduledPantryDays.Count > 0)
            {
                registry.Clear();
                _scheduledPantryDays = new List<ScheduledPantryDayRecord>();
                SaveScheduledPantryRegistry();
            }
        }

        public DevicePushRegistration GetDevicePushRegistration()
        {
            return EnsurePushRegistrationLoaded();
        }

        private DevicePushRegistration EnsurePushRegistrationLoaded()
        {
            if (_currentPushRegistration == null)
            {
                _currentPushRegistration = _localStorageService.GetValue<DevicePushRegistration>(STORAGE_KEY_PUSH_REG);
                if (_currentPushRegistration == null)
                {
                    _currentPushRegistration = new DevicePushRegistration
                    {
                        platform = GetCurrentPlatformName(),
                        deviceModel = SystemInfo.deviceModel,
                        appVersion = Application.version,
                        notificationsEnabled = _storeService.store?.GetState()?.pushNotificationsEnabled ?? false
                    };
                }

                if (string.IsNullOrEmpty(_currentPushRegistration.token) && _currentPushRegistration.notificationsEnabled)
                {
                    string cachedToken = _localStorageService.GetValue<string>(STORAGE_KEY_LAST_TOKEN, "");
                    if (!string.IsNullOrEmpty(cachedToken))
                    {
                        _currentPushRegistration.token = cachedToken;
                        _currentPushRegistration.registeredAt = DateTime.UtcNow.ToString("o");
                    }
                }
            }
            return _currentPushRegistration;
        }

        private void SetupNativeChannels()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                var pantryChannel = new AndroidNotificationChannel
                {
                    Id = NotificationChannels.PantryExpiryId,
                    Name = NotificationChannels.PantryExpiryName,
                    Description = NotificationChannels.PantryExpiryDescription,
                    Importance = Importance.High,
                    CanBypassDnd = false,
                    CanShowBadge = true,
                    EnableLights = true,
                    EnableVibration = true
                };
                AndroidNotificationCenter.RegisterNotificationChannel(pantryChannel);

                var remindersChannel = new AndroidNotificationChannel
                {
                    Id = NotificationChannels.DailyRemindersId,
                    Name = NotificationChannels.DailyRemindersName,
                    Description = NotificationChannels.DailyRemindersDescription,
                    Importance = Importance.Default,
                    CanShowBadge = true,
                    EnableLights = true,
                    EnableVibration = true
                };
                AndroidNotificationCenter.RegisterNotificationChannel(remindersChannel);

                var gamificationChannel = new AndroidNotificationChannel
                {
                    Id = NotificationChannels.GamificationId,
                    Name = NotificationChannels.GamificationName,
                    Description = NotificationChannels.GamificationDescription,
                    Importance = Importance.Default,
                    CanShowBadge = true
                };
                AndroidNotificationCenter.RegisterNotificationChannel(gamificationChannel);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[NotificationService] Failed to setup Android notification channels: {ex.Message}");
            }
#endif
        }

        private void ScheduleNativeNotification(string id, string channelId, string title, string body, DateTime deliveryTime, string action, string targetId)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                var notification = new AndroidNotification
                {
                    Title = title,
                    Text = body,
                    FireTime = deliveryTime,
                    SmallIcon = "icon_small",
                    LargeIcon = "icon_large",
                    IntentData = $"{{\"action\":\"{action}\",\"targetId\":\"{targetId}\",\"id\":\"{id}\"}}"
                };
                int androidId = id.GetHashCode() & 0x7fffffff;
                AndroidNotificationCenter.SendNotificationWithExplicitID(notification, channelId, androidId);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[NotificationService] Failed to schedule Android notification '{id}': {ex.Message}");
            }
#elif UNITY_IOS && !UNITY_EDITOR
            try
            {
                var timeSpan = deliveryTime.ToUniversalTime() - DateTime.UtcNow;
                if (timeSpan.TotalSeconds <= 0) timeSpan = TimeSpan.FromSeconds(1);

                var trigger = new iOSNotificationTimeIntervalTrigger
                {
                    TimeInterval = timeSpan,
                    Repeats = false
                };

                var notification = new iOSNotification
                {
                    Identifier = id,
                    Title = title,
                    Body = body,
                    ShowInForeground = true,
                    ForegroundPresentationOption = (PresentationOption.Alert | PresentationOption.Sound | PresentationOption.Badge),
                    CategoryIdentifier = channelId,
                    Trigger = trigger,
                    Data = $"{{\"action\":\"{action}\",\"targetId\":\"{targetId}\",\"id\":\"{id}\"}}"
                };
                iOSNotificationCenter.ScheduleNotification(notification);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[NotificationService] Failed to schedule iOS notification '{id}': {ex.Message}");
            }
#else
            Debug.Log($"[NotificationService] Scheduled mock notification '{id}' for {deliveryTime:s}: {title} - {body}");
#endif
        }

        private async Task InitializeFirebaseMessagingAsync()
        {
#if !UNITY_EDITOR && (UNITY_ANDROID || UNITY_IOS)
            try
            {
                var dependencyStatus = await Firebase.FirebaseApp.CheckAndFixDependenciesAsync();
                if (dependencyStatus == Firebase.DependencyStatus.Available)
                {
                    Firebase.Messaging.FirebaseMessaging.TokenReceived -= OnFirebaseTokenReceived;
                    Firebase.Messaging.FirebaseMessaging.TokenReceived += OnFirebaseTokenReceived;
                    Firebase.Messaging.FirebaseMessaging.MessageReceived -= OnFirebaseMessageReceived;
                    Firebase.Messaging.FirebaseMessaging.MessageReceived += OnFirebaseMessageReceived;
                    Debug.Log("[NotificationService] Firebase Messaging initialized successfully.");

                    try
                    {
                        string currentToken = await Firebase.Messaging.FirebaseMessaging.GetTokenAsync();
                        if (!string.IsNullOrEmpty(currentToken))
                        {
                            UpdatePushRegistrationToken(currentToken);
                        }
                    }
                    catch (Exception tokenEx)
                    {
                        Debug.LogWarning($"[NotificationService] GetTokenAsync: {tokenEx.Message}");
                    }
                }
                else
                {
                    Debug.LogWarning($"[NotificationService] Could not resolve Firebase dependencies: {dependencyStatus}");
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"[NotificationService] Firebase init exception: {ex.Message}");
            }
#else
            await Task.CompletedTask;
#endif
        }

#if !UNITY_EDITOR && (UNITY_ANDROID || UNITY_IOS)
        private void OnFirebaseTokenReceived(object sender, Firebase.Messaging.TokenReceivedEventArgs e)
        {
            if (string.IsNullOrEmpty(e?.Token)) return;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Debug.Log($"[NotificationService] Received FCM Registration Token: {e.Token}");
#endif
            UpdatePushRegistrationToken(e.Token);
        }

        private void UpdatePushRegistrationToken(string token)
        {
            if (string.IsNullOrEmpty(token)) return;

            _localStorageService.SetValue(STORAGE_KEY_LAST_TOKEN, token);

            var reg = EnsurePushRegistrationLoaded();
            reg.token = token;
            reg.platform = GetCurrentPlatformName();
            reg.deviceModel = SystemInfo.deviceModel;
            reg.appVersion = Application.version;
            reg.registeredAt = DateTime.UtcNow.ToString("o");
            reg.notificationsEnabled = true;

            _localStorageService.SetValue(STORAGE_KEY_PUSH_REG, reg);
            _storeService.store?.Dispatch(AppActions.setDevicePushRegistration.Invoke(reg));

            // Sync settings with server so device registration is saved in user profile settings
            GetAuthService()?.SyncSettingsAsync();
        }

        private void OnFirebaseMessageReceived(object sender, Firebase.Messaging.MessageReceivedEventArgs e)
        {
            if (e?.Message == null) return;

            string title = e.Message.Notification?.Title ?? "";
            string body = e.Message.Notification?.Body ?? "";
            string action = "";
            string targetId = "";

            if (e.Message.Data != null)
            {
                e.Message.Data.TryGetValue("action", out action);
                e.Message.Data.TryGetValue("targetId", out targetId);
            }

            var model = new NotificationModel
            {
                Id = e.Message.MessageId ?? Guid.NewGuid().ToString(),
                Text = !string.IsNullOrEmpty(title) ? $"{title}: {body}" : body,
                Timestamp = "Just now",
                Type = NotificationType.System,
                IsRead = false
            };

            OnNotificationReceived?.Invoke(model);
        }
#endif

        private void CheckLaunchNotification()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            var lastNotification = AndroidNotificationCenter.GetLastNotificationIntent();
            if (lastNotification != null && !string.IsNullOrEmpty(lastNotification.Notification.IntentData))
            {
                try
                {
                    var payload = Newtonsoft.Json.JsonConvert.DeserializeObject<NotificationPayload>(lastNotification.Notification.IntentData);
                    if (payload != null)
                    {
                        OnNotificationOpened?.Invoke(payload);
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogError($"[NotificationService] Failed to parse Android launch intent: {ex.Message}");
                }
            }
#elif UNITY_IOS && !UNITY_EDITOR
            var lastNotification = iOSNotificationCenter.GetLastRespondedNotification();
            if (lastNotification != null && !string.IsNullOrEmpty(lastNotification.Data))
            {
                try
                {
                    var payload = Newtonsoft.Json.JsonConvert.DeserializeObject<NotificationPayload>(lastNotification.Data);
                    if (payload != null)
                    {
                        OnNotificationOpened?.Invoke(payload);
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogError($"[NotificationService] Failed to parse iOS launch intent: {ex.Message}");
                }
            }
#endif
        }

        private static string GetCurrentPlatformName()
        {
#if UNITY_ANDROID
            return "android";
#elif UNITY_IOS
            return "ios";
#else
            return "editor";
#endif
        }

        public void Dispose()
        {
#if !UNITY_EDITOR && (UNITY_ANDROID || UNITY_IOS)
            try
            {
                Firebase.Messaging.FirebaseMessaging.TokenReceived -= OnFirebaseTokenReceived;
                Firebase.Messaging.FirebaseMessaging.MessageReceived -= OnFirebaseMessageReceived;
            }
            catch { }
#endif
        }
    }

    [Serializable]
    public class ScheduledPantryReminderRecord
    {
        public string itemId;
        public string itemName;
        public string expiryDate;
        public string reminderDeliveryTime;
    }

    /// <summary>A scheduled notification with every product of its time.</summary>
    [Serializable]
    public class ScheduledPantryDayRecord
    {
        public string id;
        public string body;
    }

    [Serializable]
    public class ScheduledPantryRemindersRegistry
    {
        public List<ScheduledPantryReminderRecord> records = new List<ScheduledPantryReminderRecord>();
        public List<ScheduledPantryDayRecord> days = new List<ScheduledPantryDayRecord>();
        /// <summary>False in registries saved when every product had its own notification.</summary>
        public bool groupedByDay;
    }
}
