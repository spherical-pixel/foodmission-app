using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Unity.AppUI.MVVM;
using Unity.AppUI.Navigation;
using Unity.AppUI.Navigation.Generated;
using UnityEngine;

namespace eu.foodmission.platform
{
    public static class QuestFilterLevel
    {
        public const string All = "ALL";
        public const string Beginner = QuestLevel.Beginner;
        public const string Intermediate = QuestLevel.Intermediate;
        public const string Advanced = QuestLevel.Advanced;

        public static readonly string[] Options = { All, Beginner, Intermediate, Advanced };
    }

    public static class QuestFilterStatus
    {
        public const string All = "ALL";
        public const string Pending = "PENDING";
        public const string Completed = "COMPLETED";

        public static readonly string[] Options = { All, Pending, Completed };
    }

    public class QuestDisplayItem
    {
        /// <summary>Below the user's level in its dimension and not in progress: hidden behind "show previous levels".</summary>
        public bool IsPreviousLevel { get; set; }
        public Quest Quest { get; set; }
        public bool IsCompleted { get; set; }
        public bool IsLocked { get; set; }
        public ContentLockReason LockReason { get; set; }
        /// <summary>Set when the quest is above the user's level in its dimension.</summary>
        public LevelLock LevelLock { get; set; }
        public string PreviousQuestTitle { get; set; }
        public float Progress { get; set; }
        /// <summary>The user's current quest, not completed yet.</summary>
        public bool IsActive { get; set; }
        /// <summary>Active quest only: share of its items done (0-1), null when unknown.</summary>
        public float? ActiveProgress { get; set; }
    }

    /// <summary>What the list looked like when a quest was opened, to find it the same on the way back.</summary>
    public class QuestsListPosition
    {
        public string Level { get; set; }
        public string Status { get; set; }
        public string[] ExpandedDimensions { get; set; } = Array.Empty<string>();
        public string[] PreviousLevelsDimensions { get; set; } = Array.Empty<string>();
        public string[] OpenedUpperLevels { get; set; } = Array.Empty<string>();
        public float ScrollY { get; set; }
    }

    public class QuestDisplayGroup
    {
        public Dimension Dimension { get; set; }
        /// <summary>The user's level in this dimension (null for the fallback group without a dimension).</summary>
        public string UserLevel { get; set; }
        /// <summary>Counts only the user's level in the dimension, or the level chosen in the filter.</summary>
        public int TotalCount { get; set; }
        public int CompletedCount { get; set; }
        public bool IsExpanded { get; set; } = false;
        /// <summary>Items below the user's level in this dimension (hidden unless ShowsPreviousLevels); 0 = no row.</summary>
        public int PreviousLevelsCount { get; set; }
        public bool ShowsPreviousLevels { get; set; }
        /// <summary>Levels whose quests are all above the user's level: folded into one row unless opened.</summary>
        public IReadOnlyList<string> UpperLevels { get; set; } = Array.Empty<string>();
        public IReadOnlyList<string> OpenedUpperLevels { get; set; } = Array.Empty<string>();
        public List<QuestDisplayItem> Quests { get; set; } = new List<QuestDisplayItem>();
    }

    [ObservableObject]
    public partial class QuestsViewModel : ViewModelBase
    {
        [ObservableProperty]
        private bool _isLoading;

        [ObservableProperty]
        private string _selectedLevel = QuestFilterLevel.All;

        [ObservableProperty]
        private string _selectedStatus = QuestFilterStatus.All;

        [ObservableProperty]
        private ApiErrorResponse _errorDetail;

        [ObservableProperty]
        private string _errorMessage;

        [ObservableProperty]
        private IReadOnlyList<QuestDisplayGroup> _displayGroups = new List<QuestDisplayGroup>();

        [ObservableProperty]
        private int _totalQuestsCount;

        [ObservableProperty]
        private int _completedQuestsCount;

        [ObservableProperty]
        private bool _hasGoalHiddenContent;

        private readonly IQuestService _questService;
        private readonly IDimensionService _dimensionService;
        private readonly IGamificationService _gamificationService;
        private readonly IQuestProgressionService _questProgressionService;
        private readonly HashSet<string> _expandedDimensionCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _shownPreviousLevelDimensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Keys from UpperLevelKey.</summary>
        private readonly HashSet<string> _openedUpperLevels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private Quest[] _rawQuests = Array.Empty<Quest>();
        private QuestProgress[] _rawProgress = Array.Empty<QuestProgress>();
        private CurrentQuest _currentQuest;
        private string _lastLoadedLang;

        public event Action<Quest> OnQuestSelected;

        public QuestsViewModel(
            IStoreService storeService,
            IQuestService questService,
            IDimensionService dimensionService,
            IGamificationService gamificationService = null,
            IQuestProgressionService questProgressionService = null) : base(storeService)
        {
            _questService = questService;
            _dimensionService = dimensionService;
            _gamificationService = gamificationService ?? App.current?.services?.GetService<IGamificationService>();
            _questProgressionService = questProgressionService ?? App.current?.services?.GetService<IQuestProgressionService>() ?? new QuestProgressionService();

            if (_store != null)
            {
                _lastLoadedLang = _storeService?.GetAppState()?.lang;
                _storeSubscription = _store.Subscribe(
                    state => (state.lang, state.userCurrentQuestId),
                    tuple =>
                    {
                        OnLanguageChanged(tuple.lang);
                        if (_rawQuests.Length > 0)
                        {
                            RebuildDisplayGroups();
                        }
                    }
                );
            }
        }

        private void OnLanguageChanged(string newLang)
        {
            if (!string.IsNullOrEmpty(newLang) && !string.Equals(newLang, _lastLoadedLang, StringComparison.OrdinalIgnoreCase))
            {
                _lastLoadedLang = newLang;
                _ = LoadDataAsync(forceRefresh: true);
            }
        }

        /// <param name="expandActiveQuest">Opens the dimension of the active quest once loaded.</param>
        public async Task LoadDataAsync(bool forceRefresh = false, bool expandActiveQuest = false)
        {
            if (_isLoading) return;

            IsLoading = true;
            ErrorMessage = null;
            ErrorDetail = null;

            try
            {
                // Ensure dimensions are preloaded
                if (_dimensionService != null && (!_dimensionService.IsLoaded || forceRefresh))
                {
                    await _dimensionService.PreloadAsync(force: forceRefresh);
                }

                Task<(Quest[] Result, ApiErrorResponse Error)> questsTask =
                    _questService != null
                        ? _questService.GetQuestsAsync()
                        : Task.FromResult<(Quest[], ApiErrorResponse)>((null, null));

                Task<(QuestProgress[] Result, ApiErrorResponse Error)> progressTask =
                    _questService != null
                        ? _questService.GetUserProgressListAsync()
                        : Task.FromResult<(QuestProgress[], ApiErrorResponse)>((null, null));

                Task<(CurrentQuest Result, ApiErrorResponse Error)> currentQuestTask =
                    _gamificationService != null && !string.IsNullOrEmpty(_storeService?.GetAppState()?.userCurrentQuestId)
                        ? _gamificationService.GetCurrentQuestAsync()
                        : Task.FromResult<(CurrentQuest, ApiErrorResponse)>((null, null));

                await Task.WhenAll(questsTask, progressTask, currentQuestTask);

                var questsResponse = await questsTask;
                var progressResponse = await progressTask;
                // Only the active quest's progress depends on it: without it, the quest is marked all the same
                var currentQuestResponse = await currentQuestTask;

                if (questsResponse.Error != null)
                {
                    ErrorDetail = questsResponse.Error;
                    ErrorMessage = questsResponse.Error.message;
                    IsLoading = false;
                    return;
                }

                _rawQuests = questsResponse.Result ?? Array.Empty<Quest>();
                _rawProgress = progressResponse.Result ?? Array.Empty<QuestProgress>();
                _currentQuest = currentQuestResponse.Result;

                if (expandActiveQuest)
                {
                    ExpandActiveQuestDimension();
                }
                RebuildDisplayGroups();
            }
            catch (Exception ex)
            {
                Debug.LogError($"[{GetType().Name}] LoadDataAsync failed: {ex.Message}");
                ErrorMessage = ex.Message;
            }
            finally
            {
                IsLoading = false;
            }
        }

        public void SetLevelFilter(string level)
        {
            if (string.IsNullOrEmpty(level))
                level = QuestFilterLevel.All;

            if (_selectedLevel != level)
            {
                SelectedLevel = level;
                RebuildDisplayGroups();
            }
        }

        public void SetStatusFilter(string status)
        {
            if (string.IsNullOrEmpty(status))
                status = QuestFilterStatus.All;

            if (_selectedStatus != status)
            {
                SelectedStatus = status;
                RebuildDisplayGroups();
            }
        }

        /// <summary>Shows or hides the content below the user's level in the dimension.</summary>
        public void TogglePreviousLevels(string dimensionCodeOrId)
        {
            PreviousLevels.Toggle(_shownPreviousLevelDimensions, dimensionCodeOrId);
            RebuildDisplayGroups();
        }

        /// <summary>Remembers it for the next rebuild; the screen shows or hides the rows itself.</summary>
        public void SetUpperLevelOpened(string dimensionCodeOrId, string level, bool opened)
        {
            string key = UpperLevelKey(dimensionCodeOrId, level);
            if (opened)
            {
                _openedUpperLevels.Add(key);
            }
            else
            {
                _openedUpperLevels.Remove(key);
            }
        }

        /// <summary>One dimension open at a time: opening one closes the others.</summary>
        public void ToggleDimensionExpanded(string dimensionCodeOrId)
        {
            if (string.IsNullOrEmpty(dimensionCodeOrId)) return;

            bool wasExpanded = _expandedDimensionCodes.Contains(dimensionCodeOrId);
            _expandedDimensionCodes.Clear();
            if (!wasExpanded)
            {
                _expandedDimensionCodes.Add(dimensionCodeOrId);
            }

            if (_displayGroups != null)
            {
                foreach (var g in _displayGroups)
                {
                    string code = g.Dimension?.code ?? g.Dimension?.id;
                    g.IsExpanded = !wasExpanded && string.Equals(code, dimensionCodeOrId, StringComparison.OrdinalIgnoreCase);
                }
            }
        }

        public void OpenQuest(Quest quest)
        {
            if (quest == null) return;
            OnQuestSelected?.Invoke(quest);
            Debug.Log($"[{GetType().Name}] OpenQuest clicked: {quest.code} - {quest.GetDisplayName()}");

            var args = new List<Argument>();
            if (!string.IsNullOrEmpty(quest.code))
                args.Add(new Argument("code", quest.code));
            if (!string.IsNullOrEmpty(quest.id))
                args.Add(new Argument("id", quest.id));

            RaiseNavigationRequested(Actions.open_quest, args.ToArray());
        }

        public void OpenDimensionLevels()
        {
            RaiseNavigationRequested(Actions.go_to_dimension_levels, DimensionLevelsNavigation.EditArguments());
        }

        public void OpenGoalsEditor()
        {
            RaiseNavigationRequested(Actions.go_to_onboarding_goals, GoalContentFilter.EditGoalsArguments(Actions.go_to_quests));
        }

        public void SetRawDataForTesting(
            Quest[] quests,
            QuestProgress[] progress,
            CurrentQuest currentQuest = null)
        {
            _rawQuests = quests ?? Array.Empty<Quest>();
            _rawProgress = progress ?? Array.Empty<QuestProgress>();
            _currentQuest = currentQuest;
            RebuildDisplayGroups();
        }

        public QuestsListPosition CapturePosition(float scrollY)
        {
            return new QuestsListPosition
            {
                Level = _selectedLevel,
                Status = _selectedStatus,
                ExpandedDimensions = _expandedDimensionCodes.ToArray(),
                PreviousLevelsDimensions = _shownPreviousLevelDimensions.ToArray(),
                OpenedUpperLevels = _openedUpperLevels.ToArray(),
                ScrollY = scrollY
            };
        }

        /// <summary>Before loading the data.</summary>
        public void RestorePosition(QuestsListPosition position)
        {
            if (position == null)
            {
                return;
            }
            SelectedLevel = position.Level;
            SelectedStatus = position.Status;
            _expandedDimensionCodes.Clear();
            _expandedDimensionCodes.UnionWith(position.ExpandedDimensions);
            _shownPreviousLevelDimensions.Clear();
            _shownPreviousLevelDimensions.UnionWith(position.PreviousLevelsDimensions);
            _openedUpperLevels.Clear();
            _openedUpperLevels.UnionWith(position.OpenedUpperLevels);
        }

        private static bool IsQuest(Quest quest, string idOrCode)
        {
            return quest != null && !string.IsNullOrEmpty(idOrCode) &&
                   (string.Equals(idOrCode, quest.id, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(idOrCode, quest.code, StringComparison.OrdinalIgnoreCase));
        }

        private void ExpandActiveQuestDimension()
        {
            string currentQuestId = _storeService?.GetAppState()?.userCurrentQuestId;
            Quest active = _rawQuests.FirstOrDefault(q => IsQuest(q, currentQuestId));
            if (active == null || string.IsNullOrEmpty(active.dimensionId))
            {
                return;
            }
            Dimension dimension = _dimensionService?.GetDimension(active.dimensionId);
            _expandedDimensionCodes.Add(dimension?.code ?? active.dimensionId);
        }

        private float? ActiveProgressOf(Quest quest)
        {
            return IsQuest(quest, _currentQuest?.questId) || IsQuest(quest, _currentQuest?.questCode)
                ? CurrentQuestView.CompletedFraction(_currentQuest)
                : null;
        }

        private void RebuildDisplayGroups()
        {
            if (_rawQuests == null || _rawQuests.Length == 0)
            {
                DisplayGroups = new List<QuestDisplayGroup>();
                TotalQuestsCount = 0;
                CompletedQuestsCount = 0;
                HasGoalHiddenContent = false;
                return;
            }

            AppState appState = _storeService?.GetAppState();
            var goalFilter = GoalContentFilter.FromGoals(appState?.userGoals);
            string currentQuestId = appState?.userCurrentQuestId;

            // Evaluate progression for all quests (sequence per difficulty + the user's level per dimension)
            var gate = new LevelGate(appState, _dimensionService);
            // Previous levels are hidden only with the "All" level filter: a chosen level is shown as asked
            bool hidePreviousLevels = string.Equals(_selectedLevel, QuestFilterLevel.All, StringComparison.OrdinalIgnoreCase);
            var progressionStates = _questProgressionService?.EvaluateProgression(_rawQuests, _rawProgress,
                dimensionId => gate.UserLevel(gate.DimensionById(dimensionId)));
            var stateById = new Dictionary<string, QuestProgressionState>(StringComparer.OrdinalIgnoreCase);
            var stateByCode = new Dictionary<string, QuestProgressionState>(StringComparer.OrdinalIgnoreCase);
            if (progressionStates != null)
            {
                foreach (var st in progressionStates)
                {
                    if (st?.Quest == null) continue;
                    if (!string.IsNullOrEmpty(st.Quest.id)) stateById[st.Quest.id] = st;
                    if (!string.IsNullOrEmpty(st.Quest.code)) stateByCode[st.Quest.code] = st;
                }
            }

            var displayItems = new List<QuestDisplayItem>();
            int totalMatchingLevel = 0;
            int totalCompletedMatchingLevel = 0;

            foreach (var q in _rawQuests)
            {
                if (q == null) continue;

                // Level Filter
                if (!string.Equals(_selectedLevel, QuestFilterLevel.All, StringComparison.OrdinalIgnoreCase))
                {
                    if (!string.Equals(q.level, _selectedLevel, StringComparison.OrdinalIgnoreCase))
                        continue;
                }

                QuestProgressionState progState = null;
                if (!string.IsNullOrEmpty(q.id) && stateById.TryGetValue(q.id, out var stId)) progState = stId;
                else if (!string.IsNullOrEmpty(q.code) && stateByCode.TryGetValue(q.code, out var stCode)) progState = stCode;

                bool isCompleted = progState?.IsCompleted ?? false;
                float progressVal = progState?.ProgressPercent ?? 0f;
                string prevTitle = progState?.PreviousQuest?.GetDisplayName();

                bool isActive = IsQuest(q, currentQuestId);

                ContentLockReason lockReason = progState?.LockReason ?? ContentLockReason.None;
                if (isActive)
                {
                    // The active quest is started even at 0%: never lock it
                    lockReason = ContentLockReason.None;
                }
                LevelLock levelLock = lockReason == ContentLockReason.Level
                    ? gate.GetLock(gate.DimensionById(q.dimensionId), q.level, started: false)
                    : null;
                if (!goalFilter.ShouldShow(_dimensionService?.GetDimension(q.dimensionId), isCompleted || isActive || progressVal > 0f))
                {
                    continue;
                }

                totalMatchingLevel++;

                if (isCompleted)
                {
                    totalCompletedMatchingLevel++;
                }

                // Status Filter
                if (string.Equals(_selectedStatus, QuestFilterStatus.Completed, StringComparison.OrdinalIgnoreCase) && !isCompleted)
                {
                    continue;
                }
                if (string.Equals(_selectedStatus, QuestFilterStatus.Pending, StringComparison.OrdinalIgnoreCase) && isCompleted)
                {
                    continue;
                }

                displayItems.Add(new QuestDisplayItem
                {
                    Quest = q,
                    IsCompleted = isCompleted,
                    IsLocked = lockReason != ContentLockReason.None,
                    LockReason = lockReason,
                    LevelLock = levelLock,
                    IsPreviousLevel = hidePreviousLevels && gate.IsPreviousLevel(gate.DimensionById(q.dimensionId), q.level, !isCompleted && (isActive || progressVal > 0f)),
                    PreviousQuestTitle = prevTitle,
                    Progress = progressVal,
                    IsActive = isActive && !isCompleted,
                    ActiveProgress = isActive && !isCompleted ? ActiveProgressOf(q) : null
                });
            }

            TotalQuestsCount = totalMatchingLevel;
            CompletedQuestsCount = totalCompletedMatchingLevel;
            HasGoalHiddenContent = goalFilter.HasHiddenContent;

            if (displayItems.Count == 0)
            {
                DisplayGroups = new List<QuestDisplayGroup>();
                return;
            }

            // Build hierarchical display groups using IDimensionService
            var allDimensions = _dimensionService?.GetAllDimensions();
            var groups = new List<QuestDisplayGroup>();
            var assignedItems = new HashSet<QuestDisplayItem>();

            if (allDimensions != null && allDimensions.Count > 0)
            {
                foreach (var dim in allDimensions)
                {
                    if (dim == null) continue;

                    // Find all items belonging to this dimension
                    var dimItems = displayItems.Where(item =>
                    {
                        if (string.Equals(item.Quest?.dimensionId, dim.id, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(item.Quest?.dimensionId, dim.code, StringComparison.OrdinalIgnoreCase))
                            return true;

                        var resolvedDim = _dimensionService.GetDimension(item.Quest?.dimensionId);
                        if (resolvedDim != null && (string.Equals(resolvedDim.id, dim.id, StringComparison.OrdinalIgnoreCase) ||
                                                    string.Equals(resolvedDim.code, dim.code, StringComparison.OrdinalIgnoreCase)))
                            return true;

                        return false;
                    }).ToList();

                    if (dimItems.Count == 0) continue;

                    foreach (var it in dimItems)
                        assignedItems.Add(it);

                    dimItems.Sort(CompareQuestDisplayItems);

                    string userLevel = gate.UserLevel(dim);
                    List<QuestDisplayItem> counted = hidePreviousLevels ? OfLevel(dimItems, userLevel) : dimItems;

                    bool isExpanded = _expandedDimensionCodes.Contains(dim.code) ||
                                      (!string.IsNullOrEmpty(dim.id) && _expandedDimensionCodes.Contains(dim.id));
                    bool showsPreviousLevels = PreviousLevels.IsShown(_shownPreviousLevelDimensions, dim);
                    // Like the previous levels, only folded with the "All" level filter
                    List<string> upperLevels = hidePreviousLevels ? UpperLevelsOf(dimItems) : new List<string>();
                    int previousLevelsCount = dimItems.Count(it => it.IsPreviousLevel);

                    groups.Add(new QuestDisplayGroup
                    {
                        Dimension = dim,
                        UserLevel = userLevel,
                        TotalCount = counted.Count,
                        CompletedCount = counted.Count(it => it.IsCompleted),
                        IsExpanded = isExpanded,
                        PreviousLevelsCount = previousLevelsCount,
                        ShowsPreviousLevels = showsPreviousLevels,
                        UpperLevels = upperLevels,
                        OpenedUpperLevels = upperLevels.Where(level => _openedUpperLevels.Contains(UpperLevelKey(dim.code ?? dim.id, level))).ToList(),
                        Quests = PreviousLevels.Visible(dimItems, it => it.IsPreviousLevel, showsPreviousLevels, out _)
                    });
                }
            }

            // Fallback for any unassigned items (or if dimensions not loaded)
            var leftoverItems = displayItems.Where(it => !assignedItems.Contains(it)).ToList();
            if (leftoverItems.Count > 0)
            {
                leftoverItems.Sort(CompareQuestDisplayItems);
                groups.Add(new QuestDisplayGroup
                {
                    Dimension = new Dimension { id = "DEFAULT", code = "ALL_QUESTS", name = "Quests" },
                    TotalCount = leftoverItems.Count,
                    CompletedCount = leftoverItems.Count(i => i.IsCompleted),
                    IsExpanded = true,
                    Quests = leftoverItems
                });
            }

            DisplayGroups = groups;
        }

        /// <summary>A level with something the user can open (e.g. the active quest) is listed as usual.</summary>
        private static List<string> UpperLevelsOf(List<QuestDisplayItem> items)
        {
            return items
                .Where(it => ContentLevel.Normalize(it.Quest?.level) != null)
                .GroupBy(it => ContentLevel.Normalize(it.Quest.level))
                .Where(level => level.All(it => it.LockReason == ContentLockReason.Level))
                .Select(level => level.Key)
                .ToList();
        }

        private static string UpperLevelKey(string dimensionCodeOrId, string level) => $"{dimensionCodeOrId}|{level}";

        /// <summary>The quests of the level, or all of them when there is none (never "0/0").</summary>
        private static List<QuestDisplayItem> OfLevel(List<QuestDisplayItem> items, string level)
        {
            List<QuestDisplayItem> ofLevel = items.Where(it => string.Equals(it.Quest?.level, level, StringComparison.OrdinalIgnoreCase)).ToList();
            return ofLevel.Count > 0 ? ofLevel : items;
        }

        private static int GetLevelOrder(string level)
        {
            if (string.Equals(level, QuestLevel.Beginner, StringComparison.OrdinalIgnoreCase))
                return 1;
            if (string.Equals(level, QuestLevel.Intermediate, StringComparison.OrdinalIgnoreCase))
                return 2;
            if (string.Equals(level, QuestLevel.Advanced, StringComparison.OrdinalIgnoreCase))
                return 3;
            return 4;
        }

        private static readonly System.Text.RegularExpressions.Regex CodeNumberRegex = new System.Text.RegularExpressions.Regex(@"\.(\d+)$", System.Text.RegularExpressions.RegexOptions.Compiled);

        private static int GetQuestSequenceNumber(Quest q)
        {
            if (q == null || string.IsNullOrEmpty(q.code)) return 0;
            var match = CodeNumberRegex.Match(q.code);
            if (match.Success && int.TryParse(match.Groups[1].Value, out int num))
            {
                return num;
            }
            return 0;
        }

        private static int CompareQuestDisplayItems(QuestDisplayItem a, QuestDisplayItem b)
        {
            if (a == null && b == null) return 0;
            if (a == null) return 1;
            if (b == null) return -1;

            // By level first, as the list has a heading per level (the locked ones are above the user's, so they go last)
            int levelA = GetLevelOrder(a.Quest?.level);
            int levelB = GetLevelOrder(b.Quest?.level);
            if (levelA != levelB)
                return levelA.CompareTo(levelB);

            int seqA = GetQuestSequenceNumber(a.Quest);
            int seqB = GetQuestSequenceNumber(b.Quest);
            if (seqA != seqB)
                return seqA.CompareTo(seqB);

            return string.Compare(a.Quest?.code, b.Quest?.code, StringComparison.OrdinalIgnoreCase);
        }
    }
}
