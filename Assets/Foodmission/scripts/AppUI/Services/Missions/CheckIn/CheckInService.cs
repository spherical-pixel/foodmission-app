using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

using Newtonsoft.Json.Linq;

using UnityEngine;

namespace eu.foodmission.platform
{
    /// <summary>Loads quest, progress, meal logs and recent events, then delegates to CheckInPlanner (spec §3.9).</summary>
    public class CheckInService : ICheckInService
    {
        public const int EventsLimit = 100;
        public const int MealLogsLimit = 100;
        /// <summary>Where answered days were kept per user before they were synced in the settings.</summary>
        private const string LegacyAnswersKeyPrefix = "checkin_day_answers_";

        private readonly IStoreService _storeService;
        private readonly IQuestService _questService;
        private readonly IMissionService _missionService;
        private readonly IMealLogService _mealLogService;
        private readonly IGamificationService _gamificationService;
        private readonly ILocalStorageService _storage;
        private readonly IAuthService _auth;

        public event Action<IReadOnlyCollection<DateTime>> DaysAnswered;

        public Func<DateTime> Clock { get; set; } = () => DateTime.Now;

        public CheckInService(
            IStoreService storeService,
            IQuestService questService,
            IMissionService missionService,
            IMealLogService mealLogService,
            IGamificationService gamificationService,
            ILocalStorageService storage,
            IAuthService auth)
        {
            _auth = auth;
            _storage = storage;
            _storeService = storeService;
            _questService = questService;
            _missionService = missionService;
            _mealLogService = mealLogService;
            _gamificationService = gamificationService;
        }

        public async Task<(CheckInPlan Plan, ApiErrorResponse Error)> LoadPlanAsync()
        {
            try
            {
                var (missions, _, missionsError) = await LoadActiveMissionsAsync(_storeService, _questService, _missionService);
                if (missionsError != null)
                {
                    return (null, missionsError);
                }

                DateTime now = Clock();
                var inputs = new CheckInInputs { NowLocal = now };
                inputs.Missions.AddRange(missions);
                // Only answers of each mission's current attempt
                var attempts = new HashSet<string>(inputs.Missions.Select(m => Attempt(m.Code, CheckInDayEntries.StartKey(m.StartLocal))), StringComparer.OrdinalIgnoreCase);
                foreach (var (code, start, day) in ReadDecidedDays())
                {
                    if (!attempts.Contains(Attempt(code, start)))
                    {
                        continue;
                    }
                    if (!inputs.DecidedDays.TryGetValue(code, out HashSet<DateTime> days))
                    {
                        days = new HashSet<DateTime>();
                        inputs.DecidedDays[code] = days;
                    }
                    days.Add(day);
                }

                if (inputs.Missions.Count == 0)
                {
                    return (CheckInPlan.Empty, null);
                }

                // Day questions need the logged days too (a logged day is already decided); day swaps, the swaps already logged
                if (inputs.Missions.Any(m => HasStep(m, MissionStepType.MealReport) || HasStep(m, MissionStepType.DayQuestion) ||
                    HasStep(m, MissionStepType.DaySwaps) || HasStep(m, MissionStepType.DayCounter)))
                {
                    string from = now.Date.AddDays(-(MissionReportDays.WindowDays - 1)).ToUniversalTime().ToString("o");
                    string to = now.ToUniversalTime().ToString("o");
                    var (logs, logsError) = await _mealLogService.GetLogsAsync(1, MealLogsLimit, null, from, to);
                    if (logsError != null)
                    {
                        return (null, logsError);
                    }
                    RecordMealLogs(inputs, logs?.data);
                    await LoadMealsFlaggedByEventAsync(inputs);
                }

                List<MissionReportStep> daySteps = inputs.Missions
                    .SelectMany(m => m.Interaction.Steps)
                    .Where(s => s.Type == MissionStepType.DayChecklist && !string.IsNullOrEmpty(s.EventType))
                    .ToList();
                // Day questions decided by a flag: the days that flag was already recorded
                string[] dayQuestionTypes = inputs.Missions
                    .SelectMany(m => m.Interaction.Steps)
                    .Where(s => s.Type == MissionStepType.DayQuestion && s.DayQuestion?.Coverage == DayCoverage.FlagDay)
                    .SelectMany(s => s.DayQuestion.CountingOptions.Select(i => s.Options[i].EventType))
                    .Where(e => !string.IsNullOrEmpty(e))
                    .ToArray();
                // Product steps: foods already reported from the product detail (real ids) are counted in the check-in
                string[] productTypes = inputs.Missions
                    .SelectMany(m => m.Interaction.Steps)
                    .SelectMany(ProductMissionPlanner.EventTypesOf)
                    .Distinct(StringComparer.Ordinal)
                    .ToArray();
                if (productTypes.Length > 0)
                {
                    // Own call, failures ignored: it only feeds a hint, and its (many) events must not push day events out of the limit
                    var (productEvents, productError) = await LoadRecentEventsAsync(_gamificationService, productTypes, EventsLimit);
                    if (productError != null)
                    {
                        Debug.LogWarning($"[CheckInService] Product reports not loaded: {productError.message}");
                    }
                    else
                    {
                        RecordProductReports(inputs, productEvents, productTypes);
                    }
                }
                if (daySteps.Count > 0 || dayQuestionTypes.Length > 0)
                {
                    string[] eventTypes = daySteps.Select(s => s.EventType).Concat(dayQuestionTypes).Distinct(StringComparer.Ordinal).ToArray();
                    var (events, eventsError) = await LoadRecentEventsAsync(_gamificationService, eventTypes, EventsLimit);
                    if (eventsError != null)
                    {
                        return (null, eventsError);
                    }
                    var arrayFields = daySteps.Where(s => s.Type == MissionStepType.DayChecklist)
                        .GroupBy(s => s.EventType)
                        .ToDictionary(g => g.Key, g => g.First().Checklist.ArrayField, StringComparer.Ordinal);
                    foreach (UserEvent userEvent in events ?? Array.Empty<UserEvent>())
                    {
                        DateTime? day = ReadDayBucket(userEvent?.metadata);
                        if (userEvent == null || string.IsNullOrEmpty(userEvent.eventType) || !day.HasValue)
                        {
                            continue;
                        }
                        if (!inputs.CoveredEventDays.TryGetValue(userEvent.eventType, out HashSet<DateTime> days))
                        {
                            days = new HashSet<DateTime>();
                            inputs.CoveredEventDays[userEvent.eventType] = days;
                        }
                        days.Add(day.Value);

                        if (arrayFields.TryGetValue(userEvent.eventType, out string arrayField) && userEvent.metadata[arrayField] is JArray values)
                        {
                            if (!inputs.RecordedValues.TryGetValue(userEvent.eventType, out Dictionary<DateTime, HashSet<string>> byDay))
                            {
                                byDay = new Dictionary<DateTime, HashSet<string>>();
                                inputs.RecordedValues[userEvent.eventType] = byDay;
                            }
                            if (!byDay.TryGetValue(day.Value, out HashSet<string> recorded))
                            {
                                recorded = new HashSet<string>(StringComparer.Ordinal);
                                byDay[day.Value] = recorded;
                            }
                            recorded.UnionWith(values.Where(t => t.Type == JTokenType.String).Select(t => ((string)t).ToUpperInvariant()));
                        }
                    }
                }

                return (CheckInPlanner.Plan(inputs), null);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[CheckInService] LoadPlanAsync failed: {ex.Message}");
                return (null, new ApiErrorResponse { message = ex.Message });
            }
        }

        /// <summary>Meal types, swaps and flags of the window's meal logs. A draft takes its meal type, but its flags count toward nothing.</summary>
        public static void RecordMealLogs(CheckInInputs inputs, IEnumerable<MealLog> logs)
        {
            foreach (MealLog log in logs ?? Array.Empty<MealLog>())
            {
                if (log == null || string.IsNullOrEmpty(log.typeOfMeal) || !TryParseLocal(log.timestamp, out DateTime atLocal))
                {
                    continue;
                }
                foreach (string swap in log.swaps ?? Array.Empty<string>())
                {
                    if (!string.IsNullOrEmpty(swap))
                    {
                        inputs.LoggedSwaps.Add((atLocal, swap));
                    }
                }
                if (!inputs.LoggedMealTypes.TryGetValue(atLocal.Date, out HashSet<string> types))
                {
                    types = new HashSet<string>();
                    inputs.LoggedMealTypes[atLocal.Date] = types;
                }
                types.Add(log.typeOfMeal);
                bool isDraft = string.Equals(log.status, "DRAFT", StringComparison.OrdinalIgnoreCase);
                inputs.LoggedMeals.Add(new CheckInLoggedMeal(atLocal, log.typeOfMeal, isDraft ? null : log.flags, isDraft ? null : log.swaps, isDraft ? null : log.id));
            }
        }

        /// <summary>
        /// All-meals missions and those with a minimum per meal: flags told after logging the meal. Failures are ignored: the day is asked again
        /// and the same events are sent, which the backend counts once.
        /// </summary>
        private async Task LoadMealsFlaggedByEventAsync(CheckInInputs inputs)
        {
            string[] flags = inputs.Missions
                .SelectMany(m => m.Interaction.Steps)
                .Where(s => s.DayQuestion != null && s.DayQuestion.AllMeals)
                .SelectMany(s => s.DayQuestion.CountingOptions.Select(i => s.Options[i].EventType))
                .Concat(inputs.Missions.SelectMany(m => m.Interaction.Steps).Where(s => s.MinPerMeal > 0).SelectMany(s => s.Options.Select(o => o.EventType)))
                .Where(f => inputs.LoggedMeals.Any(m => m.Id != null && !m.Flags.Contains(f)))
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            if (flags.Length == 0)
            {
                return;
            }

            var (events, error) = await LoadRecentEventsAsync(_gamificationService, flags, EventsLimit);
            if (error != null)
            {
                Debug.LogWarning($"[CheckInService] Meal flag events not loaded: {error.message}");
                return;
            }
            foreach (UserEvent userEvent in events ?? Array.Empty<UserEvent>())
            {
                string mealLogId = userEvent?.metadata != null ? ReadString(userEvent.metadata, "mealLogId") : null;
                if (string.IsNullOrEmpty(mealLogId) || string.IsNullOrEmpty(userEvent.eventType))
                {
                    continue;
                }
                if (!inputs.MealsFlaggedByEvent.TryGetValue(userEvent.eventType, out HashSet<string> ids))
                {
                    ids = new HashSet<string>(StringComparer.Ordinal);
                    inputs.MealsFlaggedByEvent[userEvent.eventType] = ids;
                }
                ids.Add(mealLogId);
            }
        }

        public void RememberDayAnswers(IEnumerable<(string MissionCode, DateTime? StartLocal, DateTime Day)> answered)
        {
            try
            {
                var valid = answered?.Where(a => !string.IsNullOrEmpty(a.MissionCode)).ToList();
                string[] entries = valid?.Select(a => CheckInDayEntries.For(a.MissionCode, a.StartLocal, a.Day)).ToArray();
                if (entries == null || entries.Length == 0 || string.IsNullOrEmpty(_storeService?.GetAppState()?.userId))
                {
                    return;
                }

                MigrateLegacyAnswers();
                Remember(entries);
                _ = SyncAnswersAsync();
                DaysAnswered?.Invoke(valid.Select(a => a.Day.Date).Distinct().ToList());
            }
            catch (Exception ex)
            {
                Debug.LogError($"[CheckInService] RememberDayAnswers failed: {ex.Message}");
            }
        }

        private void Remember(IEnumerable<string> entries) => _storeService.store.Dispatch(AppActions.rememberCheckInAnswers.Invoke(
            CheckInDayEntries.Merge(_storeService.GetAppState().checkInAnswers, entries, Clock())));

        /// <summary>A failure leaves the answers pending: they go with the next settings sync.</summary>
        private async Task SyncAnswersAsync()
        {
            try
            {
                if (_auth != null)
                {
                    await _auth.SyncSettingsAsync();
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[CheckInService] Answered days not synced yet: {ex.Message}");
            }
        }

        private void MigrateLegacyAnswers()
        {
            string userId = _storeService?.GetAppState()?.userId;
            string key = LegacyAnswersKeyPrefix + userId;
            if (_storage == null || string.IsNullOrEmpty(userId) || !_storage.HasValue(key))
            {
                return;
            }
            Remember((_storage.GetValue<string>(key, null) ?? string.Empty).Split(';'));
            _storage.DeleteValue(key);
        }

        private static string Attempt(string missionCode, string startKey) => missionCode + "|" + startKey;

        private List<(string MissionCode, string Start, DateTime Day)> ReadDecidedDays()
        {
            MigrateLegacyAnswers();
            var result = new List<(string, string, DateTime)>();
            foreach (string entry in _storeService?.GetAppState()?.checkInAnswers ?? Array.Empty<string>())
            {
                if (CheckInDayEntries.TryParse(entry, out string code, out string start, out DateTime day))
                {
                    result.Add((code, start, day));
                }
            }
            return result;
        }

        /// <summary>
        /// Missions of the active quest the user can still report: known to the catalog and not resolved. Shared with the
        /// product detail (ProductMissionService) so both ask about the same missions.
        /// </summary>
        public static async Task<(List<CheckInMission> Missions, Dictionary<string, MissionProgress> Progress, ApiErrorResponse Error)>
            LoadActiveMissionsAsync(IStoreService store, IQuestService quests, IMissionService missions)
        {
            var active = new List<CheckInMission>();
            var progressByCode = new Dictionary<string, MissionProgress>(StringComparer.OrdinalIgnoreCase);
            string questId = store?.GetAppState()?.userCurrentQuestId;
            if (string.IsNullOrEmpty(questId))
            {
                return (active, progressByCode, null);
            }

            var (quest, questError) = await quests.GetQuestAsync(questId);
            if (questError != null)
            {
                return (null, null, questError);
            }

            List<string> codes = (quest?.items ?? Array.Empty<QuestItem>())
                .Where(i => i != null && string.Equals(i.contentType, QuestContentType.Mission, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(i.contentCode))
                .Select(i => i.contentCode)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (codes.Count == 0)
            {
                return (active, progressByCode, null);
            }

            var (progressList, progressError) = await missions.GetUserProgressListAsync();
            if (progressError != null)
            {
                return (null, null, progressError);
            }

            foreach (string code in codes)
            {
                MissionInteraction interaction = MissionInteractionCatalog.Get(code);
                MissionProgress progress = progressList?.FirstOrDefault(p => string.Equals(p?.missionCode, code, StringComparison.OrdinalIgnoreCase));
                // Since backend #424 the user starts each mission; rules ignore missions that are not started
                if (!interaction.CanReport || !MissionProgressState.IsStarted(progress) || MissionProgressState.IsResolved(progress))
                {
                    continue;
                }
                string title = !string.IsNullOrEmpty(progress?.missionTitle) ? progress.missionTitle : code;
                // Backend progress is a percentage
                active.Add(new CheckInMission(code, title, interaction, progress?.startedAt?.ToLocalTime(), (progress?.progress ?? 0f) / 100f));
                if (progress != null)
                {
                    progressByCode[code] = progress;
                }
            }
            return (active, progressByCode, null);
        }

        /// <summary>
        /// Recent events of these types. Backends without the eventTypes filter (#419) answer 400 to the unknown query
        /// parameter: then the latest events are fetched unfiltered and filtered here.
        /// </summary>
        public static async Task<(UserEvent[] Events, ApiErrorResponse Error)> LoadRecentEventsAsync(
            IGamificationService gamification, string[] eventTypes, int limit)
        {
            var (events, error) = await gamification.GetRecentEventsAsync(eventTypes, limit);
            if (error == null || error.statusCode != 400)
            {
                return (events, error);
            }

            Debug.LogWarning("[CheckInService] eventTypes filter not supported by the backend, loading unfiltered recent events");
            var (profile, profileError) = await gamification.GetGamificationProfileAsync(limit, 1);
            if (profileError != null)
            {
                return (null, profileError);
            }
            var wanted = new HashSet<string>(eventTypes, StringComparer.Ordinal);
            return ((profile?.recentEvents ?? Array.Empty<UserEvent>()).Where(e => e != null && wanted.Contains(e.eventType)).ToArray(), null);
        }

        /// <summary>Server dayBucket (UTC date "yyyy-MM-dd"); Newtonsoft may hand it over as a Date token.</summary>
        public static DateTime? ReadDayBucket(JObject metadata)
        {
            JToken token = metadata?["dayBucket"];
            if (token == null || token.Type == JTokenType.Null)
            {
                return null;
            }
            if (token.Type == JTokenType.Date)
            {
                return ((DateTime)token).Date;
            }
            return DateTime.TryParseExact(token.ToString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime day)
                ? day
                : (DateTime?)null;
        }

        private static void RecordProductReports(CheckInInputs inputs, UserEvent[] events, string[] productTypes)
        {
            var wanted = new HashSet<string>(productTypes, StringComparer.Ordinal);
            foreach (UserEvent userEvent in events ?? Array.Empty<UserEvent>())
            {
                if (userEvent?.metadata == null || !wanted.Contains(userEvent.eventType) || !TryParseLocalTime(userEvent.timestamp, out DateTime at))
                {
                    continue;
                }
                string id = ReadString(userEvent.metadata, ProductMissionPlanner.ProductIdField) ?? ReadString(userEvent.metadata, ProductMissionPlanner.GenericFoodIdField);
                // Check-in products are anonymous (manual-…): only real foods come from the product detail
                if (string.IsNullOrEmpty(id) || id.StartsWith("manual-", StringComparison.Ordinal))
                {
                    continue;
                }
                var values = new List<string>();
                var metadata = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (JProperty property in userEvent.metadata.Properties())
                {
                    if (property.Value is JArray array)
                    {
                        values.AddRange(array.Where(t => t.Type == JTokenType.String).Select(t => ((string)t).ToUpperInvariant()));
                    }
                    else if (property.Value.Type == JTokenType.String)
                    {
                        metadata[property.Name] = (string)property.Value;
                    }
                }
                inputs.ProductReports.Add(new CheckInProductReport(userEvent.eventType, id, at, values, metadata));
            }
        }

        private static string ReadString(JObject metadata, string field) =>
            metadata[field]?.Type == JTokenType.String ? (string)metadata[field] : null;

        private static bool TryParseLocalTime(string timestamp, out DateTime local)
        {
            local = default;
            if (string.IsNullOrEmpty(timestamp) ||
                !DateTime.TryParse(timestamp, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out DateTime utc))
            {
                return false;
            }
            local = DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToLocalTime();
            return true;
        }

        private static bool HasStep(CheckInMission mission, MissionStepType type) =>
            mission.Interaction.Steps.Any(s => s.Type == type);

        private static bool TryParseLocal(string timestamp, out DateTime local)
        {
            local = default;
            if (string.IsNullOrEmpty(timestamp) ||
                !DateTime.TryParse(timestamp, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out DateTime utc))
            {
                return false;
            }
            local = utc.ToLocalTime();
            return true;
        }
    }
}
