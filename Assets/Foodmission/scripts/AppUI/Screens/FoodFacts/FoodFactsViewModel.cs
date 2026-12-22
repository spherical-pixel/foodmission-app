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
    public static class FoodFactFilterLevel
    {
        public const string All = "ALL";
        public const string Beginner = FoodFactLevel.Beginner;
        public const string Intermediate = FoodFactLevel.Intermediate;
        public const string Advanced = FoodFactLevel.Advanced;

        public static readonly string[] Options = { All, Beginner, Intermediate, Advanced };
    }

    public static class FoodFactFilterStatus
    {
        public const string All = "ALL";
        public const string Pending = "PENDING";
        public const string Completed = "COMPLETED";

        public static readonly string[] Options = { All, Pending, Completed };
    }

    public class FoodFactDisplayItem
    {
        /// <summary>Below the user's level in its dimension and not in progress: hidden behind "show previous levels".</summary>
        public bool IsPreviousLevel { get; set; }
        public FoodFact FoodFact { get; set; }
        public bool IsCompleted { get; set; }
        /// <summary>Set when the fact is above the user's level in its dimension (null = can be opened).</summary>
        public LevelLock LevelLock { get; set; }
        public bool IsLocked => LevelLock != null;
    }

    public class FoodFactTopicGroup
    {
        public Topic Topic { get; set; }
        public List<FoodFactDisplayItem> Facts { get; set; } = new List<FoodFactDisplayItem>();
    }

    public class FoodFactDisplayGroup : IDimensionGroup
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
        public List<FoodFactTopicGroup> Topics { get; set; } = new List<FoodFactTopicGroup>();
    }

    [ObservableObject]
    public partial class FoodFactsViewModel : ViewModelBase
    {
        [ObservableProperty]
        private bool _isLoading;

        [ObservableProperty]
        private string _selectedLevel = FoodFactFilterLevel.All;

        [ObservableProperty]
        private string _selectedStatus = FoodFactFilterStatus.All;

        [ObservableProperty]
        private ApiErrorResponse _errorDetail;

        [ObservableProperty]
        private string _errorMessage;

        [ObservableProperty]
        private IReadOnlyList<FoodFactDisplayGroup> _displayGroups = new List<FoodFactDisplayGroup>();

        [ObservableProperty]
        private int _totalFactsCount;

        [ObservableProperty]
        private int _completedFactsCount;

        [ObservableProperty]
        private bool _hasGoalHiddenContent;

        private readonly IFoodFactService _foodFactService;
        private readonly IDimensionService _dimensionService;
        private readonly HashSet<string> _expandedDimensionCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _shownPreviousLevelDimensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _openedUpperLevels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private FoodFact[] _rawFacts = Array.Empty<FoodFact>();
        private FoodFactProgressResponse[] _rawProgress = Array.Empty<FoodFactProgressResponse>();
        private string _lastLoadedLang;

        public FoodFactsViewModel(
            IStoreService storeService,
            IFoodFactService foodFactService,
            IDimensionService dimensionService) : base(storeService)
        {
            _foodFactService = foodFactService;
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
                if (_dimensionService != null && (!_dimensionService.IsLoaded || forceRefresh))
                {
                    await _dimensionService.PreloadAsync(force: forceRefresh);
                }

                Task<(PaginatedFoodFactResponse Result, ApiErrorResponse Error)> factsTask =
                    _foodFactService != null
                        ? _foodFactService.GetFoodFactsAsync(limit: 200)
                        : Task.FromResult<(PaginatedFoodFactResponse, ApiErrorResponse)>((null, null));

                Task<(FoodFactProgressResponse[] Result, ApiErrorResponse Error)> progressTask =
                    _foodFactService != null
                        ? _foodFactService.GetUserProgressListAsync()
                        : Task.FromResult<(FoodFactProgressResponse[], ApiErrorResponse)>((null, null));

                await Task.WhenAll(factsTask, progressTask);

                var response = await factsTask;
                var progressResponse = await progressTask;

                if (response.Error != null)
                {
                    ErrorDetail = response.Error;
                    ErrorMessage = response.Error.message;
                    IsLoading = false;
                    return;
                }

                _rawFacts = response.Result?.data ?? Array.Empty<FoodFact>();
                _rawProgress = progressResponse.Result ?? Array.Empty<FoodFactProgressResponse>();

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
                level = FoodFactFilterLevel.All;

            if (_selectedLevel != level)
            {
                SelectedLevel = level;
                RebuildDisplayGroups();
            }
        }

        public void SetStatusFilter(string status)
        {
            if (string.IsNullOrEmpty(status))
                status = FoodFactFilterStatus.All;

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

        public void OpenFoodFact(FoodFact fact)
        {
            if (fact == null) return;
            OpenFoodFact(fact.code, fact.id);
        }

        public void OpenFoodFact(string factCode, string factId)
        {
            RaiseNavigationRequested(Actions.open_food_fact, new[]
            {
                new Argument("code", factCode ?? ""),
                new Argument("id", factId ?? "")
            });
        }

        public void OpenRandomFact()
        {
            if (_rawFacts == null || _rawFacts.Length == 0)
            {
                return;
            }

            var completedSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (_rawProgress != null)
            {
                foreach (var p in _rawProgress)
                {
                    if (p == null) continue;
                    if (!string.IsNullOrEmpty(p.foodFactId)) completedSet.Add(p.foodFactId);
                    if (!string.IsNullOrEmpty(p.foodFactCode)) completedSet.Add(p.foodFactCode);
                }
            }

            var goalFilter = GoalContentFilter.FromGoals(_storeService?.GetAppState()?.userGoals);
            var gate = new LevelGate(_storeService?.GetAppState(), _dimensionService);
            var matchingLevelFacts = new List<FoodFact>();
            var pendingFacts = new List<FoodFact>();

            foreach (var f in _rawFacts)
            {
                if (f == null) continue;

                if (!string.Equals(_selectedLevel, FoodFactFilterLevel.All, StringComparison.OrdinalIgnoreCase))
                {
                    if (!string.Equals(f.level, _selectedLevel, StringComparison.OrdinalIgnoreCase))
                        continue;
                }

                bool isCompleted = (!string.IsNullOrEmpty(f.id) && completedSet.Contains(f.id)) ||
                                   (!string.IsNullOrEmpty(f.code) && completedSet.Contains(f.code));

                if (!goalFilter.ShouldShow(_dimensionService?.GetDimensionForTopic(f.topicId), isCompleted))
                {
                    continue;
                }

                if (string.Equals(_selectedStatus, FoodFactFilterStatus.Completed, StringComparison.OrdinalIgnoreCase) && !isCompleted)
                {
                    continue;
                }
                if (string.Equals(_selectedStatus, FoodFactFilterStatus.Pending, StringComparison.OrdinalIgnoreCase) && isCompleted)
                {
                    continue;
                }

                if (gate.GetLock(gate.DimensionForTopic(f.topicId), f.level, isCompleted) != null)
                {
                    continue;
                }

                matchingLevelFacts.Add(f);

                if (!isCompleted)
                {
                    pendingFacts.Add(f);
                }
            }

            if (matchingLevelFacts.Count == 0) return;

            var candidatePool = pendingFacts.Count > 0 ? pendingFacts : matchingLevelFacts;
            int randomIndex = UnityEngine.Random.Range(0, candidatePool.Count);
            FoodFact selectedFact = candidatePool[randomIndex];

            OpenFoodFact(selectedFact);
        }

        public void OpenDimensionLevels()
        {
            RaiseNavigationRequested(Actions.go_to_dimension_levels, DimensionLevelsNavigation.EditArguments());
        }

        public void OpenGoalsEditor()
        {
            RaiseNavigationRequested(Actions.go_to_onboarding_goals, GoalContentFilter.EditGoalsArguments(Actions.go_to_food_facts));
        }

        public void SetRawDataForTesting(FoodFact[] facts, FoodFactProgressResponse[] progress = null)
        {
            _rawFacts = facts ?? Array.Empty<FoodFact>();
            _rawProgress = progress ?? Array.Empty<FoodFactProgressResponse>();
            RebuildDisplayGroups();
        }

        private void RebuildDisplayGroups()
        {
            if (_rawFacts == null || _rawFacts.Length == 0)
            {
                DisplayGroups = new List<FoodFactDisplayGroup>();
                TotalFactsCount = 0;
                CompletedFactsCount = 0;
                HasGoalHiddenContent = false;
                return;
            }

            var goalFilter = GoalContentFilter.FromGoals(_storeService?.GetAppState()?.userGoals);

            var completedSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (_rawProgress != null)
            {
                foreach (var p in _rawProgress)
                {
                    if (p == null) continue;
                    if (!string.IsNullOrEmpty(p.foodFactId)) completedSet.Add(p.foodFactId);
                    if (!string.IsNullOrEmpty(p.foodFactCode)) completedSet.Add(p.foodFactCode);
                }
            }

            var gate = new LevelGate(_storeService?.GetAppState(), _dimensionService);
            // Previous levels are hidden only with the "All" level filter: a chosen level is shown as asked
            bool hidePreviousLevels = string.Equals(_selectedLevel, FoodFactFilterLevel.All, StringComparison.OrdinalIgnoreCase);
            var displayItems = new List<FoodFactDisplayItem>();
            int totalMatchingLevel = 0;
            int totalCompletedMatchingLevel = 0;

            foreach (var f in _rawFacts)
            {
                if (f == null) continue;

                if (!string.Equals(_selectedLevel, FoodFactFilterLevel.All, StringComparison.OrdinalIgnoreCase))
                {
                    if (!string.Equals(f.level, _selectedLevel, StringComparison.OrdinalIgnoreCase))
                        continue;
                }

                bool isCompleted = (!string.IsNullOrEmpty(f.id) && completedSet.Contains(f.id)) ||
                                   (!string.IsNullOrEmpty(f.code) && completedSet.Contains(f.code));

                if (!goalFilter.ShouldShow(_dimensionService?.GetDimensionForTopic(f.topicId), isCompleted))
                {
                    continue;
                }

                totalMatchingLevel++;

                if (isCompleted)
                {
                    totalCompletedMatchingLevel++;
                }

                // Status Filter
                if (string.Equals(_selectedStatus, FoodFactFilterStatus.Completed, StringComparison.OrdinalIgnoreCase) && !isCompleted)
                {
                    continue;
                }
                if (string.Equals(_selectedStatus, FoodFactFilterStatus.Pending, StringComparison.OrdinalIgnoreCase) && isCompleted)
                {
                    continue;
                }

                displayItems.Add(new FoodFactDisplayItem
                {
                    FoodFact = f,
                    IsCompleted = isCompleted,
                    LevelLock = gate.GetLock(gate.DimensionForTopic(f.topicId), f.level, isCompleted),
                    IsPreviousLevel = hidePreviousLevels && gate.IsPreviousLevel(gate.DimensionForTopic(f.topicId), f.level, inProgress: false)
                });
            }

            TotalFactsCount = totalMatchingLevel;
            CompletedFactsCount = totalCompletedMatchingLevel;
            HasGoalHiddenContent = goalFilter.HasHiddenContent;

            // Group by Topic
            var itemsByTopicId = new Dictionary<string, List<FoodFactDisplayItem>>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in displayItems)
            {
                string topicKey = item.FoodFact.topicId ?? "UNKNOWN_TOPIC";
                if (!itemsByTopicId.TryGetValue(topicKey, out var list))
                {
                    list = new List<FoodFactDisplayItem>();
                    itemsByTopicId[topicKey] = list;
                }
                list.Add(item);
            }

            // Sort facts within each topic by code ascending
            foreach (var list in itemsByTopicId.Values)
            {
                // Facts above the user's level go last
                list.Sort((a, b) => a.IsLocked != b.IsLocked
                    ? (a.IsLocked ? 1 : -1)
                    : string.Compare(a.FoodFact?.code, b.FoodFact?.code, StringComparison.OrdinalIgnoreCase));
            }

            // Build hierarchical display groups using IDimensionService
            var allDimensions = _dimensionService?.GetAllDimensions();
            var groups = new List<FoodFactDisplayGroup>();

            if (allDimensions != null && allDimensions.Count > 0)
            {
                foreach (var dim in allDimensions)
                {
                    if (dim == null) continue;

                    var topicGroups = new List<FoodFactTopicGroup>();
                    var dimItems = new List<FoodFactDisplayItem>();
                    int previousLevelsCount = 0;
                    bool showsPreviousLevels = PreviousLevels.IsShown(_shownPreviousLevelDimensions, dim);

                    var dimTopics = _dimensionService.GetTopicsForDimension(dim.code) ?? dim.topics;
                    if (dimTopics != null)
                    {
                        foreach (var topic in dimTopics)
                        {
                            if (topic == null) continue;

                            List<FoodFactDisplayItem> topicFacts = null;
                            if (!string.IsNullOrEmpty(topic.id) && itemsByTopicId.TryGetValue(topic.id, out var listById))
                            {
                                topicFacts = listById;
                            }
                            else if (!string.IsNullOrEmpty(topic.code) && itemsByTopicId.TryGetValue(topic.code, out var listByCode))
                            {
                                topicFacts = listByCode;
                            }

                            if (topicFacts != null && topicFacts.Count > 0)
                            {
                                // A topic left without visible items is not listed
                                var visible = PreviousLevels.Visible(topicFacts, it => it.IsPreviousLevel, showsPreviousLevels, out int topicPrevious);
                                previousLevelsCount += topicPrevious;
                                if (visible.Count > 0)
                                {
                                    topicGroups.Add(new FoodFactTopicGroup
                                    {
                                        Topic = topic,
                                        Facts = visible
                                    });
                                }

                                dimItems.AddRange(topicFacts);
                            }
                        }
                    }

                    if (topicGroups.Count > 0 || previousLevelsCount > 0)
                    {
                        bool isExpanded = _expandedDimensionCodes.Contains(dim.code) ||
                                          (!string.IsNullOrEmpty(dim.id) && _expandedDimensionCodes.Contains(dim.id));

                        string userLevel = gate.UserLevel(dim);
                        List<FoodFactDisplayItem> counted = hidePreviousLevels ? DimensionGroups.OfLevel(dimItems, it => it.FoodFact?.level, userLevel) : dimItems;
                        // Like the previous levels, only folded with the "All" level filter (in the topics, just the locked items)
                        List<string> upperLevels = hidePreviousLevels ? DimensionGroups.UpperLevels(dimItems.Where(it => it.IsLocked), it => it.FoodFact?.level, it => it.IsLocked) : new List<string>();

                        groups.Add(new FoodFactDisplayGroup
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
                            Topics = topicGroups
                        });
                    }
                }
            }
            else
            {
                var fallbackTopics = new List<FoodFactTopicGroup>();
                foreach (var kvp in itemsByTopicId)
                {
                    fallbackTopics.Add(new FoodFactTopicGroup
                    {
                        Topic = new Topic { id = kvp.Key, code = kvp.Key, name = kvp.Key },
                        Facts = kvp.Value
                    });
                }

                if (fallbackTopics.Count > 0)
                {
                    groups.Add(new FoodFactDisplayGroup
                    {
                        Dimension = new Dimension { id = "DEFAULT", code = "ALL_FOOD_FACTS", name = "Food Facts" },
                        TotalCount = displayItems.Count,
                        CompletedCount = totalCompletedMatchingLevel,
                        IsExpanded = false,
                        Topics = fallbackTopics
                    });
                }
            }

            DisplayGroups = groups;
        }
    }
}
