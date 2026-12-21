using System;
using System.Threading.Tasks;

namespace eu.foodmission.platform
{
    /// <summary>
    /// The backend's in-app notifications (/api/v1/notifications): what the user still has to be told, with the read state
    /// kept on the server. Not to be confused with <see cref="INotificationService"/>, the device notifications.
    /// </summary>
    public interface IInAppNotificationService
    {
        /// <summary>Unread notifications, oldest first. Those already marked here are left out even if the server missed it.</summary>
        Task<(InAppNotification[] Result, ApiErrorResponse Error)> GetUnreadAsync();

        /// <summary>Cheap check: how many are unread.</summary>
        Task<(InAppNotificationSummary Result, ApiErrorResponse Error)> GetSummaryAsync();

        /// <summary>
        /// Marks them as read. Remembered on the device before the first await, and sent again on the next
        /// <see cref="GetUnreadAsync"/> when the request fails, so nothing is shown twice. Never throws.
        /// </summary>
        Task MarkReadAsync(params string[] ids);

        /// <summary>Marks as read, in one request, everything created up to that moment. False when it failed.</summary>
        Task<bool> MarkAllReadAsync(DateTime upTo);
    }
}
