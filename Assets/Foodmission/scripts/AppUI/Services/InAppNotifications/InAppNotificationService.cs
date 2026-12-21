using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using Newtonsoft.Json;

using UnityEngine;
using UnityEngine.Networking;

namespace eu.foodmission.platform
{
    public class InAppNotificationService : IInAppNotificationService
    {
        // Backend maximum (ListNotificationsQueryDto @Max(100)); older ones come once these are read
        private const int PageSize = 100;
        private const string KeyPrefix = "pending_notification_reads_";

        private readonly IStoreService _storeService;
        private readonly ILocalStorageService _storage;
        // A list requested before a read was confirmed still has it as unread
        private readonly HashSet<string> _readThisSession = new HashSet<string>(StringComparer.Ordinal);

        public InAppNotificationService(IStoreService storeService, ILocalStorageService storage)
        {
            _storeService = storeService;
            _storage = storage;
        }

        private string UserId => _storeService?.GetAppState()?.userId;

        /// <summary>Local storage key of the notifications marked as read that the server has not confirmed yet.</summary>
        public static string StorageKey(string userId) => KeyPrefix + userId;

        public async Task<(InAppNotification[] Result, ApiErrorResponse Error)> GetUnreadAsync()
        {
            string userId = UserId;
            await SendPendingAsync(userId, LoadPending(userId));

            var (json, error) = await SendAsync(UnityWebRequest.kHttpVerbGET, $"?unreadOnly=true&limit={PageSize}");
            if (error != null)
            {
                return (null, error);
            }

            try
            {
                HashSet<string> pending = LoadPending(userId);
                InAppNotification[] unread = (JsonConvert.DeserializeObject<InAppNotificationList>(json)?.data ?? Array.Empty<InAppNotification>())
                    .Where(n => n != null && !string.IsNullOrEmpty(n.id) && !pending.Contains(n.id) && !_readThisSession.Contains(n.id))
                    .OrderBy(n => n.createdAt)
                    .ToArray();
                return (unread, null);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[{GetType().Name}] Failed to deserialize the notifications: {ex.Message}");
                return (null, new ApiErrorResponse { message = ex.Message });
            }
        }

        public async Task<(InAppNotificationSummary Result, ApiErrorResponse Error)> GetSummaryAsync()
        {
            var (json, error) = await SendAsync(UnityWebRequest.kHttpVerbGET, "/summary");
            if (error != null)
            {
                return (null, error);
            }

            try
            {
                return (JsonConvert.DeserializeObject<InAppNotificationSummary>(json), null);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[{GetType().Name}] Failed to deserialize the notification summary: {ex.Message}");
                return (null, new ApiErrorResponse { message = ex.Message });
            }
        }

        public async Task MarkReadAsync(params string[] ids)
        {
            string userId = UserId;
            List<string> valid = (ids ?? Array.Empty<string>()).Where(id => !string.IsNullOrEmpty(id)).Distinct().ToList();
            if (string.IsNullOrEmpty(userId) || valid.Count == 0)
            {
                return;
            }

            _readThisSession.UnionWith(valid);
            HashSet<string> pending = LoadPending(userId);
            pending.UnionWith(valid);
            SavePending(userId, pending);
            await SendPendingAsync(userId, valid);
        }

        public async Task<bool> MarkAllReadAsync(DateTime upTo)
        {
            string body = JsonConvert.SerializeObject(new { upTo = upTo.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture) });
            var (_, error) = await SendAsync(UnityWebRequest.kHttpVerbPOST, "/read-all", body);
            return error == null;
        }

        private async Task SendPendingAsync(string userId, IEnumerable<string> ids)
        {
            try
            {
                foreach (string id in ids.ToList())
                {
                    // Another account signed in meanwhile: its token must not answer for this user's notifications
                    if (string.IsNullOrEmpty(userId) || UserId != userId)
                    {
                        return;
                    }

                    var (_, error) = await SendAsync(UnityWebRequest.kHttpVerbPOST, $"/{Uri.EscapeDataString(id)}/read");
                    // 404: deleted on the server, nothing left to mark
                    if (error != null && error.statusCode != 404)
                    {
                        return;
                    }

                    HashSet<string> pending = LoadPending(userId);
                    if (pending.Remove(id))
                    {
                        SavePending(userId, pending);
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"[{GetType().Name}] Marking notifications as read failed: {ex.Message}");
            }
        }

        /// <summary>Request to /api/v1/notifications + <paramref name="path"/>; overridden in tests.</summary>
        protected virtual async Task<(string Json, ApiErrorResponse Error)> SendAsync(string method, string path, string body = "{}")
        {
            using UnityWebRequest request = new UnityWebRequest($"{ApiConfig.BaseUrl}/api/v1/notifications{path}", method)
            {
                downloadHandler = new DownloadHandlerBuffer()
            };
            if (method == UnityWebRequest.kHttpVerbPOST)
            {
                request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body)) { contentType = "application/json" };
            }

            AppState state = _storeService?.GetAppState();
            if (!string.IsNullOrEmpty(state?.accessToken))
            {
                request.SetRequestHeader("Authorization", $"{state.tokenType} {state.accessToken}");
            }
            request.SetRequestHeader("Accept", "application/json");

            await request.SendAsync();

            if (request.result != UnityWebRequest.Result.Success)
            {
                return (null, ApiErrorHelper.Parse(request, $"[{GetType().Name}] {method} notifications{path}", logAsError: false));
            }
            return (request.downloadHandler.text, null);
        }

        private HashSet<string> LoadPending(string userId)
        {
            string json = string.IsNullOrEmpty(userId) ? null : _storage?.GetValue<string>(StorageKey(userId), null);
            if (string.IsNullOrEmpty(json))
            {
                return new HashSet<string>(StringComparer.Ordinal);
            }

            try
            {
                return new HashSet<string>(JsonConvert.DeserializeObject<List<string>>(json) ?? new List<string>(), StringComparer.Ordinal);
            }
            catch (JsonException ex)
            {
                Debug.LogError($"[{GetType().Name}] Could not read the pending notification reads: {ex.Message}");
                return new HashSet<string>(StringComparer.Ordinal);
            }
        }

        private void SavePending(string userId, HashSet<string> pending)
        {
            if (pending.Count == 0)
            {
                _storage?.DeleteValue(StorageKey(userId));
                return;
            }
            _storage?.SetValue(StorageKey(userId), JsonConvert.SerializeObject(pending.ToList()));
        }
    }
}
