using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

using Newtonsoft.Json;

using UnityEngine;

namespace eu.foodmission.platform
{
    /// <summary>
    /// Failed missions the user must be told about, and the restart flows (spec 2026-10-02 mission failure). The backend
    /// notification says what is still to be told; the attempts told are also kept here, because a check-in tells the
    /// failure before its notification is known.
    /// </summary>
    public class MissionFailureService : IMissionFailureService
    {
        private const string KeyPrefix = "mission_failure_ack_";

        private readonly IStoreService _storeService;
        private readonly IQuestService _questService;
        private readonly IMissionService _missionService;
        private readonly ILocalStorageService _storage;
        private readonly IInAppNotificationService _notifications;
        // Notifications of the failures returned by the last check, by mission code
        private readonly Dictionary<string, string[]> _shownNotices = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);

        public MissionFailureService(
            IStoreService storeService,
            IQuestService questService,
            IMissionService missionService,
            ILocalStorageService storage,
            IInAppNotificationService notifications)
        {
            _storeService = storeService;
            _questService = questService;
            _missionService = missionService;
            _storage = storage;
            _notifications = notifications;
        }

        public async Task<IReadOnlyList<MissionProgress>> GetUnacknowledgedFailuresAsync()
        {
            try
            {
                AppState state = _storeService?.GetAppState();
                if (state == null || string.IsNullOrEmpty(state.userId) || string.IsNullOrEmpty(state.userCurrentQuestId))
                {
                    return Array.Empty<MissionProgress>();
                }

                // Before the progress: a failure in this list is already in the progress on the server
                var (unread, unreadError) = await _notifications.GetUnreadAsync();
                List<InAppNotification> notices = (unread ?? Array.Empty<InAppNotification>())
                    .Where(n => n.type == InAppNotificationTypes.MissionFailed)
                    .ToList();
                if (unreadError != null || notices.Count == 0)
                {
                    return Array.Empty<MissionProgress>();
                }

                var (quest, questError) = await _questService.GetQuestAsync(state.userCurrentQuestId);
                if (questError != null || quest?.items == null)
                {
                    return Array.Empty<MissionProgress>();
                }

                var questCodes = new HashSet<string>(
                    quest.items
                        .Where(i => i != null && string.Equals(i.contentType, QuestContentType.Mission, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(i.contentCode))
                        .Select(i => i.contentCode),
                    StringComparer.OrdinalIgnoreCase);

                var (progressList, progressError) = await _missionService.GetUserProgressListAsync();
                // Another account may have signed in while the requests were running
                if (progressError != null || progressList == null || _storeService.GetAppState().userId != state.userId)
                {
                    return Array.Empty<MissionProgress>();
                }

                HashSet<string> acknowledged = Load(state.userId);
                var failures = new List<MissionProgress>();
                var outdated = new List<string>();
                _shownNotices.Clear();
                foreach (IGrouping<string, InAppNotification> mission in notices.GroupBy(n => n.Get("missionCode") ?? "", StringComparer.OrdinalIgnoreCase))
                {
                    MissionProgress progress = questCodes.Contains(mission.Key)
                        ? progressList.FirstOrDefault(p => p != null && string.Equals(p.missionCode, mission.Key, StringComparison.OrdinalIgnoreCase))
                        : null;
                    if (MissionProgressState.IsFailed(progress) && !acknowledged.Contains(AckKey(progress)))
                    {
                        failures.Add(progress);
                        _shownNotices[mission.Key] = mission.Select(n => n.id).ToArray();
                    }
                    else
                    {
                        outdated.AddRange(mission.Where(n => !MayBeCachedProgress(progress, n)).Select(n => n.id));
                    }
                }

                if (outdated.Count > 0)
                {
                    _ = _notifications.MarkReadAsync(outdated.ToArray());
                }
                return failures;
            }
            catch (Exception ex)
            {
                Debug.LogError($"[MissionFailureService] GetUnacknowledgedFailuresAsync failed: {ex.Message}");
                return Array.Empty<MissionProgress>();
            }
        }

        /// <summary>
        /// The progress list is reused for a while: an attempt still running that started before the failure was notified may
        /// be the failed one. Its notification stays unread for the next check.
        /// </summary>
        private static bool MayBeCachedProgress(MissionProgress progress, InAppNotification notice) =>
            progress != null && progress.status == ProgressStatus.InProgress &&
            progress.startedAt != null && progress.startedAt.Value.ToUniversalTime() <= notice.createdAt.ToUniversalTime();

        public void Acknowledge(MissionProgress progress)
        {
            string userId = _storeService?.GetAppState()?.userId;
            if (progress == null || string.IsNullOrEmpty(progress.missionCode) || string.IsNullOrEmpty(userId))
            {
                return;
            }

            HashSet<string> acknowledged = Load(userId);
            if (acknowledged.Add(AckKey(progress)))
            {
                _storage?.SetValue(StorageKey(userId), JsonConvert.SerializeObject(acknowledged.ToList()));
            }

            if (_shownNotices.TryGetValue(progress.missionCode, out string[] ids))
            {
                _shownNotices.Remove(progress.missionCode);
                _ = _notifications?.MarkReadAsync(ids);
            }
        }

        public async Task<(MissionProgress Result, ApiErrorResponse Error)> RestartAsync(MissionProgress failed, int? previousMeatMeals = null)
        {
            if (failed == null || string.IsNullOrEmpty(failed.missionCode))
            {
                return (null, new ApiErrorResponse { message = "Mission code is required" });
            }

            Acknowledge(failed);
            return await _missionService.RestartMissionProgressAsync(failed.missionCode, previousMeatMeals);
        }

        public async Task<(MissionProgress Result, ApiErrorResponse Error)> GiveUpAndRestartAsync(string missionCode, int? previousMeatMeals = null)
        {
            var (failed, failError) = await _missionService.FailMissionProgressAsync(missionCode);
            if (failError != null)
            {
                return (null, failError);
            }

            if (failed != null && string.IsNullOrEmpty(failed.missionCode))
            {
                failed.missionCode = missionCode;
            }

            // The user gave it up on purpose: it is not news for the Home notice, even if the restart fails now
            Acknowledge(failed);
            return await _missionService.RestartMissionProgressAsync(missionCode, previousMeatMeals);
        }

        /// <summary>Local storage key of a user's acknowledged failures.</summary>
        public static string StorageKey(string userId) => KeyPrefix + userId;

        /// <summary>
        /// Dev time travel: the backend moved startedAt <paramref name="days"/> days back, so the acknowledged keys follow.
        /// Keys without a start (ticks 0) or in an unknown format are kept. Empty or corrupt state is returned unchanged.
        /// </summary>
        public static string ShiftStoredDates(string json, int days)
        {
            if (string.IsNullOrEmpty(json))
            {
                return json;
            }

            try
            {
                var keys = JsonConvert.DeserializeObject<List<string>>(json);
                if (keys == null)
                {
                    return json;
                }

                long delta = TimeSpan.FromDays(days).Ticks;
                var shifted = keys.Select(key =>
                {
                    int bar = key?.LastIndexOf('|') ?? -1;
                    if (bar < 0 || !long.TryParse(key.Substring(bar + 1), out long ticks) || ticks == 0L)
                    {
                        return key;
                    }
                    return $"{key.Substring(0, bar)}|{ticks - delta}";
                }).ToList();
                return JsonConvert.SerializeObject(shifted);
            }
            catch (JsonException)
            {
                return json;
            }
        }

        private static string AckKey(MissionProgress progress)
        {
            long ticks = progress.startedAt?.ToUniversalTime().Ticks ?? 0L;
            return $"{progress.missionCode.ToUpperInvariant()}|{ticks}";
        }

        private HashSet<string> Load(string userId)
        {
            string json = _storage?.GetValue<string>(StorageKey(userId), null);
            if (string.IsNullOrEmpty(json))
            {
                return new HashSet<string>(StringComparer.Ordinal);
            }

            try
            {
                return new HashSet<string>(JsonConvert.DeserializeObject<List<string>>(json) ?? new List<string>(), StringComparer.Ordinal);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[MissionFailureService] Could not read acknowledged failures: {ex.Message}");
                return new HashSet<string>(StringComparer.Ordinal);
            }
        }
    }
}
