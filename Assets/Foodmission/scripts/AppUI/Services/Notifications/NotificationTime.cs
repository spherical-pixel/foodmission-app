using System;
using System.Globalization;

namespace eu.foodmission.platform
{
    /// <summary>Preferred time of the reminders (local, "HH:mm").</summary>
    public static class NotificationTime
    {
        /// <summary>For users who never chose one: in the evening the day can be told about.</summary>
        public const string Default = "20:00";

        public static string OrDefault(string value) => !string.IsNullOrEmpty(value) ? value : Default;

        public static TimeSpan Parse(string value)
        {
            return !string.IsNullOrEmpty(value) && TimeSpan.TryParse(value, CultureInfo.InvariantCulture, out TimeSpan time)
                ? time
                : TimeSpan.Parse(Default, CultureInfo.InvariantCulture);
        }
    }
}
