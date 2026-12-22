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
    public static class MissionFilterLevel
    {
        public const string All = "ALL";
        public const string Beginner = MissionLevel.Beginner;
        public const string Intermediate = MissionLevel.Intermediate;
        public const string Advanced = MissionLevel.Advanced;

        public static readonly string[] Options = { All, Beginner, Intermediate, Advanced };
    }

    public static class MissionFilterStatus
    {
        public const string All = "ALL";
        public const string Pending = "PENDING";
        public const string Completed = "COMPLETED";

        public static readonly string[] Options = { All, Pending, Completed };
    }

    public class MissionDisplayItem
    {
        /// <summary>Below the user's level in its dimension and not in progress: hidden behind "show previous levels".</summary>
        public bool IsPreviousLevel { get; set; }
        public Mission Mission { get; set; }
        public bool IsCompleted { get; set; }
        public bool IsFailed { get; set; }
        public float Progress { get; set; }
        /// <summary>Set when the mission is above the user's level in its dimension (null = can be opened).</summary>
        public LevelLock LevelLock { get; set; }
        public bool IsLocked => LevelLock != null;
    }

    public class MissionDisplayGroup : IDimensionGroup
    {
        public Dimension Dimension { get; set; }
        /// <summary>The user's level in this dimension (null for the fallback group without a dimension).</summary>
        public string UserLevel { get; set; }
        public int TotalCount { get; set; }
        public int CompletedCount { get; set; }
        public bool IsExpanded { get; set; } = false;
        /// <summary>Items below the user's level in this dimension (hidden unless ShowsPreviousLevels); 0 = no row.</summary>
        public int PreviousLevelsCount { get; set; }
        public bool ShowsPreviousLevels { get; set; }
        public IReadOnlyList<string> UpperLevels { get; set; } = Array.Empty<string>();
        public IReadOnlyList<string> OpenedUpperLevels { get; set; } = Array.Empty<string>();
        public List<MissionDisplayItem> Missions { get; set; } = new List<MissionDisplayItem>();
    }

    [ObservableObject]
    public partial class MissionsViewModel : ViewModelBase
    {
        [ObservableProperty]
        private bool _isLoading;

        [ObservableProperty]
        private string _selectedLevel = MissionFilterLevel.All;

        [ObservableProperty]
        private string _selectedStatus = MissionFilterStatus.All;

        [ObservableProperty]
        private ApiErrorResponse _errorDetail;

        [ObservableProperty]
        private string _errorMessage;

        [ObservableProperty]
        private IReadOnlyList<MissionDisplayGroup> _displayGroups = new List<MissionDisplayGroup>();

        [ObservableProperty]
        private int _totalMissionsCount;

        [ObservableProperty]
        private int _completedMissionsCount;

        [ObservableProperty]
        private bool _hasGoalHiddenContent;

        private readonly IMissionService _missionService;
        private readonly IDimensionService _dimensionService;
        private readonly HashSet<string> _expandedDimensionCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _shownPreviousLevelDimensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _openedUpperLevels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private Mission[] _rawMissions = Array.Empty<Mission>();
        private MissionProgress[] _rawProgress = Array.Empty<MissionProgress>();
        private string _lastLoadedLang;

        public event Action<Mission> OnMissionSelected;

        public MissionsViewModel(
            IStoreService storeService,
            IMissionService missionService,
            IDimensionService dimensionService) : base(storeService)
        {
            _missionService = missionService;
            _dimensionService = dimensionService;

            if (_store != null)
            {
                _lastLoadedLang = _storeService?.GetAppState()?.lang;
                _storeSubscription = _store.Subscribe(
                    state => state.lang,
                    OnLanguageChanged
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

        public async Task LoadDataAsync(bool forceRefresh = false)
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

                Task<(Mission[] Result, ApiErrorResponse Error)> missionsTask =
                    _missionService != null
                        ? _missionService.GetMissionsAsync()
                        : Task.FromResult<(Mission[], ApiErrorResponse)>((null, null));

                Task<(MissionProgress[] Result, ApiErrorResponse Error)> progressTask =
                    _missionService != null
                        ? _missionService.GetUserProgressListAsync()
                        : Task.FromResult<(MissionProgress[], ApiErrorResponse)>((null, null));

                await Task.WhenAll(missionsTask, progressTask);

                var missionsResponse = await missionsTask;
                var progressResponse = await progressTask;

                if (missionsResponse.Error != null)
                {
                    ErrorDetail = missionsResponse.Error;
                    ErrorMessage = missionsResponse.Error.message;
                    IsLoading = false;
                    return;
                }

                _rawMissions = missionsResponse.Result ?? Array.Empty<Mission>();
                _rawProgress = progressResponse.Result ?? Array.Empty<MissionProgress>();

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
                level = MissionFilterLevel.All;

            if (_selectedLevel != level)
            {
                SelectedLevel = level;
                RebuildDisplayGroups();
            }
        }

        public void SetStatusFilter(string status)
        {
            if (string.IsNullOrEmpty(status))
                status = MissionFilterStatus.All;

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
            DimensionGroups.SetUpperLevelOpened(_openedUpperLevels, dimensionCodeOrId, level, opened);
        }

        /// <summary>One dimension open at a time: opening one closes the others.</summary>
        public void ToggleDimensionExpanded(string dimensionCodeOrId)
        {
            DimensionGroups.Toggle(_expandedDimensionCodes, _displayGroups, dimensionCodeOrId);
        }

        public ContentListPosition CapturePosition(float scrollY)
        {
            return ContentListPosition.Capture(_selectedLevel, _selectedStatus, _expandedDimensionCodes, _shownPreviousLevelDimensions, _openedUpperLevels, scrollY);
        }

        /// <summary>Before loading the data.</summary>
        public void RestorePosition(ContentListPosition position)
        {
            SelectedLevel = position.Level;
            SelectedStatus = position.Status;
            position.RestoreDimensions(_expandedDimensionCodes, _shownPreviousLevelDimensions, _openedUpperLevels);
        }

        public void OpenMission(Mission mission)
        {
            if (mission == null) return;
            OnMissionSelected?.Invoke(mission);

            string codeOrId = !string.IsNullOrEmpty(mission.code) ? mission.code : mission.id;
            if (!string.IsNullOrEmpty(codeOrId))
            {
                RaiseNavigationRequested(Actions.open_mission, new Argument("code", codeOrId));
            }
        }

        public void OpenDimensionLevels()
        {
            RaiseNavigationRequested(Actions.go_to_dimension_levels, DimensionLevelsNavigation.EditArguments());
        }

        public void OpenGoalsEditor()
        {
            RaiseNavigationRequested(Actions.go_to_onboarding_goals, GoalContentFilter.EditGoalsArguments(Actions.go_to_missions));
        }

        public void SetRawDataForTesting(Mission[] missions, MissionProgress[] progress)
        {
            _rawMissions = missions ?? Array.Empty<Mission>();
            _rawProgress = progress ?? Array.Empty<MissionProgress>();
            RebuildDisplayGroups();
        }

        private void RebuildDisplayGroups()
        {
            if (_rawMissions == null || _rawMissions.Length == 0)
            {
                DisplayGroups = new List<MissionDisplayGroup>();
                TotalMissionsCount = 0;
                CompletedMissionsCount = 0;
                HasGoalHiddenContent = false;
                return;
            }

            var goalFilter = GoalContentFilter.FromGoals(_storeService?.GetAppState()?.userGoals);
            var gate = new LevelGate(_storeService?.GetAppState(), _dimensionService);
            // Previous levels are hidden only with the "All" level filter: a chosen level is shown as asked
            bool hidePreviousLevels = string.Equals(_selectedLevel, MissionFilterLevel.All, StringComparison.OrdinalIgnoreCase);

            // Map progress by missionId
            var progressMap = new Dictionary<string, MissionProgress>(StringComparer.OrdinalIgnoreCase);
            if (_rawProgress != null)
            {
                foreach (var p in _rawProgress)
                {
                    if (p == null) continue;
                    if (!string.IsNullOrEmpty(p.missionId))
                        progressMap[p.missionId] = p;
                }
            }

            var displayItems = new List<MissionDisplayItem>();
            int totalMatchingLevel = 0;
            int totalCompletedMatchingLevel = 0;

            foreach (var m in _rawMissions)
            {
                if (m == null) continue;

                // Level Filter
                if (!string.Equals(_selectedLevel, MissionFilterLevel.All, StringComparison.OrdinalIgnoreCase))
                {
                    if (!string.Equals(m.level, _selectedLevel, StringComparison.OrdinalIgnoreCase))
                        continue;
                }

                bool isCompleted = false;
                bool isFailed = false;
                float progressVal = m.progress ?? 0f;

                if (!string.IsNullOrEmpty(m.id) && progressMap.TryGetValue(m.id, out var prog))
                {
                    isCompleted = MissionProgressState.IsCompleted(prog);
                    isFailed = MissionProgressState.IsFailed(prog);
                    progressVal = prog.progress;
                }
                else if (m.progress.HasValue && m.progress.Value >= 100f)
                {
                    isCompleted = true;
                }

                bool started = isCompleted || isFailed || progressVal > 0f || (!string.IsNullOrEmpty(m.id) && progressMap.ContainsKey(m.id));
                if (!goalFilter.ShouldShow(_dimensionService?.GetDimension(m.dimensionId), started))
                {
                    continue;
                }

                totalMatchingLevel++;

                if (isCompleted)
                {
                    totalCompletedMatchingLevel++;
                }

                // Status Filter
                if (string.Equals(_selectedStatus, MissionFilterStatus.Completed, StringComparison.OrdinalIgnoreCase) && !isCompleted)
                {
                    continue;
                }
                if (string.Equals(_selectedStatus, MissionFilterStatus.Pending, StringComparison.OrdinalIgnoreCase) && isCompleted)
                {
                    continue;
                }

                displayItems.Add(new MissionDisplayItem
                {
                    Mission = m,
                    IsCompleted = isCompleted,
                    IsFailed = isFailed,
                    Progress = progressVal,
                    LevelLock = gate.GetLock(gate.DimensionById(m.dimensionId), m.level, started),
                    IsPreviousLevel = hidePreviousLevels && gate.IsPreviousLevel(gate.DimensionById(m.dimensionId), m.level, started && !isCompleted && !isFailed)
                });
            }

            TotalMissionsCount = totalMatchingLevel;
            CompletedMissionsCount = totalCompletedMatchingLevel;
            HasGoalHiddenContent = goalFilter.HasHiddenContent;

            if (displayItems.Count == 0)
            {
                DisplayGroups = new List<MissionDisplayGroup>();
                return;
            }

            // Build hierarchical display groups using IDimensionService
            var allDimensions = _dimensionService?.GetAllDimensions();
            var groups = new List<MissionDisplayGroup>();
            var assignedItems = new HashSet<MissionDisplayItem>();

            if (allDimensions != null && allDimensions.Count > 0)
            {
                foreach (var dim in allDimensions)
                {
                    if (dim == null) continue;

                    // Find all items belonging to this dimension
                    var dimItems = displayItems.Where(item =>
                    {
                        if (string.Equals(item.Mission?.dimensionId, dim.id, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(item.Mission?.dimensionId, dim.code, StringComparison.OrdinalIgnoreCase))
                            return true;

                        var resolvedDim = _dimensionService.GetDimension(item.Mission?.dimensionId);
                        if (resolvedDim != null && (string.Equals(resolvedDim.id, dim.id, StringComparison.OrdinalIgnoreCase) ||
                                                    string.Equals(resolvedDim.code, dim.code, StringComparison.OrdinalIgnoreCase)))
                            return true;

                        return false;
                    }).ToList();

                    if (dimItems.Count == 0) continue;

                    foreach (var it in dimItems)
                        assignedItems.Add(it);

                    dimItems.Sort(CompareMissionDisplayItems);

                    string userLevel = gate.UserLevel(dim);
                    List<MissionDisplayItem> counted = hidePreviousLevels ? DimensionGroups.OfLevel(dimItems, it => it.Mission?.level, userLevel) : dimItems;
                    // Like the previous levels, only folded with the "All" level filter
                    List<string> upperLevels = hidePreviousLevels ? DimensionGroups.UpperLevels(dimItems, it => it.Mission?.level, it => it.IsLocked) : new List<string>();

                    bool isExpanded = _expandedDimensionCodes.Contains(dim.code) ||
                                      (!string.IsNullOrEmpty(dim.id) && _expandedDimensionCodes.Contains(dim.id));
                    bool showsPreviousLevels = PreviousLevels.IsShown(_shownPreviousLevelDimensions, dim);
                    int previousLevelsCount = dimItems.Count(it => it.IsPreviousLevel);

                    groups.Add(new MissionDisplayGroup
                    {
                        Dimension = dim,
                        UserLevel = userLevel,
                        TotalCount = counted.Count,
                        CompletedCount = counted.Count(it => it.IsCompleted),
                        IsExpanded = isExpanded,
                        PreviousLevelsCount = previousLevelsCount,
                        ShowsPreviousLevels = showsPreviousLevels,
                        UpperLevels = upperLevels,
                        OpenedUpperLevels = DimensionGroups.OpenedUpperLevels(_openedUpperLevels, dim, upperLevels),
                        Missions = PreviousLevels.Visible(dimItems, it => it.IsPreviousLevel, showsPreviousLevels, out _)
                    });
                }
            }

            // Fallback for any unassigned items (or if dimensions not loaded)
            var leftoverItems = displayItems.Where(it => !assignedItems.Contains(it)).ToList();
            if (leftoverItems.Count > 0)
            {
                leftoverItems.Sort(CompareMissionDisplayItems);
                groups.Add(new MissionDisplayGroup
                {
                    Dimension = new Dimension { id = "DEFAULT", code = "ALL_MISSIONS", name = "Missions" },
                    TotalCount = leftoverItems.Count,
                    CompletedCount = leftoverItems.Count(i => i.IsCompleted),
                    IsExpanded = true,
                    Missions = leftoverItems
                });
            }

            DisplayGroups = groups;
        }

        private static int GetLevelOrder(string level)
        {
            if (string.Equals(level, MissionLevel.Beginner, StringComparison.OrdinalIgnoreCase))
                return 1;
            if (string.Equals(level, MissionLevel.Intermediate, StringComparison.OrdinalIgnoreCase))
                return 2;
            if (string.Equals(level, MissionLevel.Advanced, StringComparison.OrdinalIgnoreCase))
                return 3;
            return 4;
        }

        private static int CompareMissionDisplayItems(MissionDisplayItem a, MissionDisplayItem b)
        {
            if (a == null && b == null) return 0;
            if (a == null) return 1;
            if (b == null) return -1;

            // By level first, as the list has a heading per level
            int levelA = GetLevelOrder(a.Mission?.level);
            int levelB = GetLevelOrder(b.Mission?.level);
            if (levelA != levelB)
                return levelA.CompareTo(levelB);

            return string.Compare(a.Mission?.code, b.Mission?.code, StringComparison.OrdinalIgnoreCase);
        }
    }
}
