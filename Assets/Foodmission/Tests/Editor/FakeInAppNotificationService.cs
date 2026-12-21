using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

using Newtonsoft.Json.Linq;

namespace eu.foodmission.platform.Tests
{
    /// <summary>In-memory notifications: marking one as read takes it out of the unread ones.</summary>
    public class FakeInAppNotificationService : IInAppNotificationService
    {
        private readonly List<InAppNotification> _unread = new List<InAppNotification>();

        public List<string> Read { get; } = new List<string>();
        public ApiErrorResponse Error { get; set; }

        public InAppNotification Add(string id, string type, object data, DateTime? createdAt = null)
        {
            var notification = new InAppNotification { id = id, type = type, data = JObject.FromObject(data), createdAt = createdAt ?? DateTime.UtcNow };
            _unread.Add(notification);
            return notification;
        }

        public Task<(InAppNotification[] Result, ApiErrorResponse Error)> GetUnreadAsync() =>
            Task.FromResult(Error != null ? (null, Error) : (_unread.OrderBy(n => n.createdAt).ToArray(), (ApiErrorResponse)null));

        public Task<(InAppNotificationSummary Result, ApiErrorResponse Error)> GetSummaryAsync() =>
            Task.FromResult(Error != null ? (null, Error) : (new InAppNotificationSummary { unreadCount = _unread.Count }, (ApiErrorResponse)null));

        public Task MarkReadAsync(params string[] ids)
        {
            foreach (string id in ids.Where(id => !string.IsNullOrEmpty(id)))
            {
                Read.Add(id);
                _unread.RemoveAll(n => n.id == id);
            }
            return Task.CompletedTask;
        }

        public bool FailMarkAll { get; set; }
        public DateTime? AllReadUpTo { get; private set; }

        public Task<bool> MarkAllReadAsync(DateTime upTo)
        {
            if (FailMarkAll)
            {
                return Task.FromResult(false);
            }
            AllReadUpTo = upTo;
            foreach (InAppNotification notification in _unread.Where(n => n.createdAt <= upTo).ToList())
            {
                Read.Add(notification.id);
                _unread.Remove(notification);
            }
            return Task.FromResult(true);
        }
    }
}
