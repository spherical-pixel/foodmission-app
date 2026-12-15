using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace eu.foodmission.platform
{
    /// <summary>
    /// Days already answered in the check-in, one entry per mission attempt and day:
    /// CODE|attempt start (UTC yyyyMMddHHmmss, "-" when unknown)|yyyy-MM-dd. Synced as settings.checkInAnswers. Pure.
    /// </summary>
    public static class CheckInDayEntries
    {
        /// <summary>Older answers can't be in any 7-day window any more.</summary>
        public const int DaysKept = 14;
        private const string StartFormat = "yyyyMMddHHmmss";

        public static string StartKey(DateTime? startLocal) =>
            startLocal.HasValue ? startLocal.Value.ToUniversalTime().ToString(StartFormat, CultureInfo.InvariantCulture) : "-";

        public static string For(string missionCode, DateTime? startLocal, DateTime day) =>
            missionCode + "|" + StartKey(startLocal) + "|" + day.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        public static bool TryParse(string entry, out string missionCode, out string start, out DateTime day)
        {
            missionCode = null;
            start = null;
            day = default;
            string[] parts = entry?.Split('|');
            if (parts == null || parts.Length != 3 || parts[0].Length == 0 ||
                !DateTime.TryParseExact(parts[2], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day))
            {
                return false;
            }
            missionCode = parts[0];
            start = parts[1];
            return true;
        }

        /// <summary>Dev time travel: the attempt start and the day move back with the backend; the rest is left as it is.</summary>
        public static string[] ShiftStoredDates(IEnumerable<string> entries, int days) =>
            (entries ?? Enumerable.Empty<string>()).Select(entry =>
            {
                if (!TryParse(entry, out string code, out string start, out DateTime day))
                {
                    return entry;
                }
                string moved = DateTime.TryParseExact(start, StartFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime startUtc)
                    ? startUtc.AddDays(-days).ToString(StartFormat, CultureInfo.InvariantCulture)
                    : start;
                return code + "|" + moved + "|" + day.AddDays(-days).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            }).ToArray();

        /// <summary>
        /// Both lists in one, without malformed entries. Old ones are dropped after the union, so a stale copy of either
        /// side can't bring them back.
        /// </summary>
        public static string[] Merge(IEnumerable<string> a, IEnumerable<string> b, DateTime today)
        {
            DateTime oldest = today.Date.AddDays(-DaysKept);
            return (a ?? Enumerable.Empty<string>())
                .Union(b ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase)
                .Where(e => TryParse(e, out _, out _, out DateTime day) && day >= oldest)
                .ToArray();
        }
    }
}
