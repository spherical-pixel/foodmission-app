using System;
using System.Collections.Generic;
using System.Threading.Tasks;

using UnityEngine;

namespace eu.foodmission.platform
{
    /// <summary>
    /// Types of meal already logged on a day, so both meal logs can tick them (they can still be logged again).
    /// </summary>
    public static class MealLogDayTypes
    {
        private const string DraftStatus = "DRAFT";

        /// <summary>Confirmed logs of <paramref name="day"/> (local date), as upper-case type codes.</summary>
        public static HashSet<string> Of(IEnumerable<MealLog> logs, DateTime day)
        {
            var types = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (logs == null)
            {
                return types;
            }

            foreach (MealLog log in logs)
            {
                if (log == null || string.IsNullOrEmpty(log.typeOfMeal) ||
                    string.Equals(log.status, DraftStatus, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                if (!DateTime.TryParse(log.timestamp, out DateTime t) || t.ToLocalTime().Date != day.Date)
                {
                    continue;
                }
                types.Add(log.typeOfMeal.ToUpperInvariant());
            }
            return types;
        }

        /// <summary>Asks the backend for the day's logs; an error gives an empty set (nothing ticked).</summary>
        public static async Task<HashSet<string>> LoadAsync(IMealLogService service, DateTime day)
        {
            if (service == null)
            {
                return Of(null, day);
            }

            try
            {
                DateTime startUtc = day.Date.ToUniversalTime();
                DateTime endUtc = day.Date.AddDays(1).AddSeconds(-1).ToUniversalTime();
                var (response, error) = await service.GetLogsAsync(
                    page: 1,
                    limit: 50,
                    dateFrom: startUtc.ToString("o"),
                    dateTo: endUtc.ToString("o"));
                return error == null ? Of(response?.data, day) : Of(null, day);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[{nameof(MealLogDayTypes)}] LoadAsync failed: {ex.Message}");
                return Of(null, day);
            }
        }
    }
}
