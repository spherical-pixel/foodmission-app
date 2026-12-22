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
    public static class ChallengeFilterLevel
    {
        public const string All = "ALL";
        public const string Beginner = ChallengeLevel.Beginner;
        public const string Intermediate = ChallengeLevel.Intermediate;
        public const string Advanced = ChallengeLevel.Advanced;

        public static readonly string[] Options = { All, Beginner, Intermediate, Advanced };
    }

    public static class ChallengeFilterStatus
    {
        public const string All = "ALL";
        public const string Pending = "PENDING";
        public const string Completed = "COMPLETED";

        public static readonly string[] Options = { All, Pending, Completed };
    }

    public class ChallengeDisplayItem
    {
        /// <summary>Below the user's level in its dimension and not in progress: hidden behind "show previous levels".</summary>
        public bool IsPreviousLevel { get; set; }
        public Challenge Challenge { get; set; }
        public bool IsCompleted { get; set; }
        public float Progress { get; set; }
        /// <summary>Set when the challenge is above the user's level in its dimension (null = can be opened).</summary>
        public LevelLock LevelLock { get; set; }
        public bool IsLocked => LevelLock != null;
    }

    public class ChallengeDisplayGroup : IDimensionGroup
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
        public List<ChallengeDisplayItem> Challenges { get; set; } = new List<ChallengeDisplayItem>();
    }

    [ObservableObject]
    public partial class ChallengesViewModel : ViewModelBase
    {
        [ObservableProperty]
        private bool _isLoading;

        [ObservableProperty]
        private string _selectedLevel = ChallengeFilterLevel.All;

        [ObservableProperty]
        private string _selectedStatus = ChallengeFilterStatus.All;

        [ObservableProperty]
        private ApiErrorResponse _errorDetail;

        [ObservableProperty]
        private string _errorMessage;

        [ObservableProperty]
        private IReadOnlyList<ChallengeDisplayGroup> _displayGroups = new List<ChallengeDisplayGroup>();

        [ObservableProperty]
        private int _totalChallengesCount;

        [ObservableProperty]
        private int _completedChallengesCount;

        [ObservableProperty]
        private bool _hasGoalHiddenContent;

        private readonly IChallengeService _challengeService;
        private readonly IDimensionService _dimensionService;
        private readonly HashSet<string> _expandedDimensionCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _shownPreviousLevelDimensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _openedUpperLevels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private Challenge[] _rawChallenges = Array.Empty<Challenge>();
        private ChallengeProgress[] _rawProgress = Array.Empty<ChallengeProgress>();
        private string _lastLoadedLang;

        public event Action<Challenge> OnChallengeSelected;

        public ChallengesViewModel(
            IStoreService storeService,
            IChallengeService challengeService,
            IDimensionService dimensionService) : base(storeService)
        {
            _challengeService = challengeService;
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

                Task<(Challenge[] Result, ApiErrorResponse Error)> challengesTask =
                    _challengeService != null
                        ? _challengeService.GetChallengesAsync()
                        : Task.FromResult<(Challenge[], ApiErrorResponse)>((null, null));

                Task<(ChallengeProgress[] Result, ApiErrorResponse Error)> progressTask =
                    _challengeService != null
                        ? _challengeService.GetUserProgressListAsync()
                        : Task.FromResult<(ChallengeProgress[], ApiErrorResponse)>((null, null));

                await Task.WhenAll(challengesTask, progressTask);

                var challengesResponse = await challengesTask;
                var progressResponse = await progressTask;

                if (challengesResponse.Error != null)
                {
                    ErrorDetail = challengesResponse.Error;
                    ErrorMessage = challengesResponse.Error.message;
                    IsLoading = false;
                    return;
                }

                _rawChallenges = challengesResponse.Result ?? Array.Empty<Challenge>();
                _rawProgress = progressResponse.Result ?? Array.Empty<ChallengeProgress>();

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
                level = ChallengeFilterLevel.All;

            if (_selectedLevel != level)
            {
                SelectedLevel = level;
                RebuildDisplayGroups();
            }
        }

        public void SetStatusFilter(string status)
        {
            if (string.IsNullOrEmpty(status))
                status = ChallengeFilterStatus.All;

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

        public void OpenChallenge(Challenge challenge)
        {
            if (challenge == null) return;
            OnChallengeSelected?.Invoke(challenge);

            string codeOrId = !string.IsNullOrEmpty(challenge.code) ? challenge.code : challenge.id;
            if (!string.IsNullOrEmpty(codeOrId))
            {
                RaiseNavigationRequested(Actions.open_challenge, new Argument("code", codeOrId));
            }
        }

        public void OpenDimensionLevels()
        {
            RaiseNavigationRequested(Actions.go_to_dimension_levels, DimensionLevelsNavigation.EditArguments());
        }

        public void OpenGoalsEditor()
        {
            RaiseNavigationRequested(Actions.go_to_onboarding_goals, GoalContentFilter.EditGoalsArguments(Actions.go_to_challenges));
        }

        public void SetRawDataForTesting(Challenge[] challenges, ChallengeProgress[] progress)
        {
            _rawChallenges = challenges ?? Array.Empty<Challenge>();
            _rawProgress = progress ?? Array.Empty<ChallengeProgress>();
            RebuildDisplayGroups();
        }

        private void RebuildDisplayGroups()
        {
            if (_rawChallenges == null || _rawChallenges.Length == 0)
            {
                DisplayGroups = new List<ChallengeDisplayGroup>();
                TotalChallengesCount = 0;
                CompletedChallengesCount = 0;
                HasGoalHiddenContent = false;
                return;
            }

            var goalFilter = GoalContentFilter.FromGoals(_storeService?.GetAppState()?.userGoals);
            var gate = new LevelGate(_storeService?.GetAppState(), _dimensionService);
            // Previous levels are hidden only with the "All" level filter: a chosen level is shown as asked
            bool hidePreviousLevels = string.Equals(_selectedLevel, ChallengeFilterLevel.All, StringComparison.OrdinalIgnoreCase);

            // Map progress by challengeId
            var progressMap = new Dictionary<string, ChallengeProgress>(StringComparer.OrdinalIgnoreCase);
            if (_rawProgress != null)
            {
                foreach (var p in _rawProgress)
                {
                    if (p == null) continue;
                    if (!string.IsNullOrEmpty(p.challengeId))
                        progressMap[p.challengeId] = p;
                }
            }

            var displayItems = new List<ChallengeDisplayItem>();
            int totalMatchingLevel = 0;
            int totalCompletedMatchingLevel = 0;

            foreach (var ch in _rawChallenges)
            {
                if (ch == null) continue;

                // Level Filter
                if (!string.Equals(_selectedLevel, ChallengeFilterLevel.All, StringComparison.OrdinalIgnoreCase))
                {
                    if (!string.Equals(ch.level, _selectedLevel, StringComparison.OrdinalIgnoreCase))
                        continue;
                }

                bool isCompleted = false;
                float progressVal = ch.progress ?? 0f;

                if (!string.IsNullOrEmpty(ch.id) && progressMap.TryGetValue(ch.id, out var prog))
                {
                    isCompleted = prog.completed || prog.progress >= 100f;
                    progressVal = prog.progress;
                }
                else if (ch.progress.HasValue && ch.progress.Value >= 100f)
                {
                    isCompleted = true;
                }

                bool started = isCompleted || progressVal > 0f || (!string.IsNullOrEmpty(ch.id) && progressMap.ContainsKey(ch.id));
                if (!goalFilter.ShouldShow(_dimensionService?.GetDimension(ch.dimensionId), started))
                {
                    continue;
                }

                totalMatchingLevel++;

                if (isCompleted)
                {
                    totalCompletedMatchingLevel++;
                }

                // Status Filter
                if (string.Equals(_selectedStatus, ChallengeFilterStatus.Completed, StringComparison.OrdinalIgnoreCase) && !isCompleted)
                {
                    continue;
                }
                if (string.Equals(_selectedStatus, ChallengeFilterStatus.Pending, StringComparison.OrdinalIgnoreCase) && isCompleted)
                {
                    continue;
                }

                displayItems.Add(new ChallengeDisplayItem
                {
                    Challenge = ch,
                    IsCompleted = isCompleted,
                    Progress = progressVal,
                    LevelLock = gate.GetLock(gate.DimensionById(ch.dimensionId), ch.level, started),
                    IsPreviousLevel = hidePreviousLevels && gate.IsPreviousLevel(gate.DimensionById(ch.dimensionId), ch.level, started && !isCompleted)
                });
            }

            TotalChallengesCount = totalMatchingLevel;
            CompletedChallengesCount = totalCompletedMatchingLevel;
            HasGoalHiddenContent = goalFilter.HasHiddenContent;

            if (displayItems.Count == 0)
            {
                DisplayGroups = new List<ChallengeDisplayGroup>();
                return;
            }

            // Build hierarchical display groups using IDimensionService
            var allDimensions = _dimensionService?.GetAllDimensions();
            var groups = new List<ChallengeDisplayGroup>();
            var assignedItems = new HashSet<ChallengeDisplayItem>();

            if (allDimensions != null && allDimensions.Count > 0)
            {
                foreach (var dim in allDimensions)
                {
                    if (dim == null) continue;

                    // Find all items belonging to this dimension
                    var dimItems = displayItems.Where(item =>
                    {
                        if (string.Equals(item.Challenge?.dimensionId, dim.id, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(item.Challenge?.dimensionId, dim.code, StringComparison.OrdinalIgnoreCase))
                            return true;

                        var resolvedDim = _dimensionService.GetDimension(item.Challenge?.dimensionId);
                        if (resolvedDim != null && (string.Equals(resolvedDim.id, dim.id, StringComparison.OrdinalIgnoreCase) ||
                                                    string.Equals(resolvedDim.code, dim.code, StringComparison.OrdinalIgnoreCase)))
                            return true;

                        return false;
                    }).ToList();

                    if (dimItems.Count == 0) continue;

                    foreach (var it in dimItems)
                        assignedItems.Add(it);

                    dimItems.Sort(CompareChallengeDisplayItems);

                    string userLevel = gate.UserLevel(dim);
                    List<ChallengeDisplayItem> counted = hidePreviousLevels ? DimensionGroups.OfLevel(dimItems, it => it.Challenge?.level, userLevel) : dimItems;
                    // Like the previous levels, only folded with the "All" level filter
                    List<string> upperLevels = hidePreviousLevels ? DimensionGroups.UpperLevels(dimItems, it => it.Challenge?.level, it => it.IsLocked) : new List<string>();

                    bool isExpanded = _expandedDimensionCodes.Contains(dim.code) ||
                                      (!string.IsNullOrEmpty(dim.id) && _expandedDimensionCodes.Contains(dim.id));
                    bool showsPreviousLevels = PreviousLevels.IsShown(_shownPreviousLevelDimensions, dim);
                    int previousLevelsCount = dimItems.Count(it => it.IsPreviousLevel);

                    groups.Add(new ChallengeDisplayGroup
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
                        Challenges = PreviousLevels.Visible(dimItems, it => it.IsPreviousLevel, showsPreviousLevels, out _)
                    });
                }
            }

            // Fallback for any unassigned items (or if dimensions not loaded)
            var leftoverItems = displayItems.Where(it => !assignedItems.Contains(it)).ToList();
            if (leftoverItems.Count > 0)
            {
                leftoverItems.Sort(CompareChallengeDisplayItems);
                groups.Add(new ChallengeDisplayGroup
                {
                    Dimension = new Dimension { id = "DEFAULT", code = "ALL_CHALLENGES", name = "Challenges" },
                    TotalCount = leftoverItems.Count,
                    CompletedCount = leftoverItems.Count(i => i.IsCompleted),
                    IsExpanded = true,
                    Challenges = leftoverItems
                });
            }

            DisplayGroups = groups;
        }

        private static int GetLevelOrder(string level)
        {
            if (string.Equals(level, ChallengeLevel.Beginner, StringComparison.OrdinalIgnoreCase))
                return 1;
            if (string.Equals(level, ChallengeLevel.Intermediate, StringComparison.OrdinalIgnoreCase))
                return 2;
            if (string.Equals(level, ChallengeLevel.Advanced, StringComparison.OrdinalIgnoreCase))
                return 3;
            return 4;
        }

        private static int CompareChallengeDisplayItems(ChallengeDisplayItem a, ChallengeDisplayItem b)
        {
            if (a == null && b == null) return 0;
            if (a == null) return 1;
            if (b == null) return -1;

            // By level first, as the list has a heading per level
            int levelA = GetLevelOrder(a.Challenge?.level);
            int levelB = GetLevelOrder(b.Challenge?.level);
            if (levelA != levelB)
                return levelA.CompareTo(levelB);

            return string.Compare(a.Challenge?.code, b.Challenge?.code, StringComparison.OrdinalIgnoreCase);
        }
    }
}
