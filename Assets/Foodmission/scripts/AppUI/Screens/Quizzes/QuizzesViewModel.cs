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
    public static class QuizFilterLevel
    {
        public const string All = "ALL";
        public const string Beginner = QuizLevel.Beginner;
        public const string Intermediate = QuizLevel.Intermediate;
        public const string Advanced = QuizLevel.Advanced;

        public static readonly string[] Options = { All, Beginner, Intermediate, Advanced };
    }

    public static class QuizFilterStatus
    {
        public const string All = "ALL";
        public const string Pending = "PENDING";
        public const string Completed = "COMPLETED";

        public static readonly string[] Options = { All, Pending, Completed };
    }

    public class QuizDisplayItem
    {
        /// <summary>Below the user's level in its dimension and not in progress: hidden behind "show previous levels".</summary>
        public bool IsPreviousLevel { get; set; }
        public Quiz Quiz { get; set; }
        public bool IsCompleted { get; set; }
        public bool? IsCorrect { get; set; }
        /// <summary>Set when the quiz is above the user's level in its dimension (null = can be opened).</summary>
        public LevelLock LevelLock { get; set; }
        public bool IsLocked => LevelLock != null;
    }

    public class QuizTopicGroup
    {
        public Topic Topic { get; set; }
        public List<QuizDisplayItem> Quizzes { get; set; } = new List<QuizDisplayItem>();
    }

    public class QuizDisplayGroup : IDimensionGroup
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
        public List<QuizTopicGroup> Topics { get; set; } = new List<QuizTopicGroup>();
    }

    [ObservableObject]
    public partial class QuizzesViewModel : ViewModelBase
    {
        [ObservableProperty]
        private bool _isLoading;

        [ObservableProperty]
        private string _selectedLevel = QuizFilterLevel.All;

        [ObservableProperty]
        private string _selectedStatus = QuizFilterStatus.All;

        [ObservableProperty]
        private ApiErrorResponse _errorDetail;

        [ObservableProperty]
        private string _errorMessage;

        [ObservableProperty]
        private IReadOnlyList<QuizDisplayGroup> _displayGroups = new List<QuizDisplayGroup>();

        [ObservableProperty]
        private int _totalQuizzesCount;

        [ObservableProperty]
        private int _completedQuizzesCount;

        [ObservableProperty]
        private bool _hasGoalHiddenContent;

        private readonly IQuizService _quizService;
        private readonly IDimensionService _dimensionService;
        private readonly HashSet<string> _expandedDimensionCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _shownPreviousLevelDimensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _openedUpperLevels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private Quiz[] _rawQuizzes = Array.Empty<Quiz>();
        private QuizProgress[] _rawProgress = Array.Empty<QuizProgress>();
        private string _lastLoadedLang;

        public QuizzesViewModel(
            IStoreService storeService,
            IQuizService quizService,
            IDimensionService dimensionService) : base(storeService)
        {
            _quizService = quizService;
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

                Task<(PaginatedQuizResponse Result, ApiErrorResponse Error)> quizzesTask =
                    _quizService != null
                        ? _quizService.GetQuizzesAsync(limit: 200)
                        : Task.FromResult<(PaginatedQuizResponse, ApiErrorResponse)>((null, null));

                Task<(QuizProgress[] Result, ApiErrorResponse Error)> progressTask =
                    _quizService != null
                        ? _quizService.GetUserProgressListAsync()
                        : Task.FromResult<(QuizProgress[], ApiErrorResponse)>((null, null));

                await Task.WhenAll(quizzesTask, progressTask);

                var quizzesResponse = await quizzesTask;
                var progressResponse = await progressTask;

                if (quizzesResponse.Error != null)
                {
                    ErrorDetail = quizzesResponse.Error;
                    ErrorMessage = quizzesResponse.Error.message;
                    IsLoading = false;
                    return;
                }

                _rawQuizzes = quizzesResponse.Result?.data ?? Array.Empty<Quiz>();
                _rawProgress = progressResponse.Result ?? Array.Empty<QuizProgress>();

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
                level = QuizFilterLevel.All;

            if (_selectedLevel != level)
            {
                SelectedLevel = level;
                RebuildDisplayGroups();
            }
        }

        public void SetStatusFilter(string status)
        {
            if (string.IsNullOrEmpty(status))
                status = QuizFilterStatus.All;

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

        public void OpenQuiz(Quiz quiz)
        {
            if (quiz == null) return;
            OpenQuiz(quiz.code, quiz.id);
        }

        public void OpenQuiz(string quizCode, string quizId)
        {
            RaiseNavigationRequested(Actions.open_quiz, new[]
            {
                new Argument("code", quizCode ?? ""),
                new Argument("id", quizId ?? "")
            });
        }

        public async Task OpenRandomQuizAsync()
        {
            if (_isLoading) return;

            IsLoading = true;
            try
            {
                QuizFilterParams filters = null;
                if (!string.Equals(_selectedLevel, QuizFilterLevel.All, StringComparison.OrdinalIgnoreCase))
                {
                    filters = new QuizFilterParams { level = _selectedLevel };
                }

                var (quiz, error) = await _quizService.GetRandomQuizAsync(filters);

                if (error != null)
                {
                    ErrorDetail = error;
                    ErrorMessage = error.message;
                    return;
                }

                if (quiz != null)
                {
                    var gate = new LevelGate(_storeService?.GetAppState(), _dimensionService);
                    if (GetQuizLock(quiz, gate, BuildProgressMap()) == null)
                    {
                        OpenQuiz(quiz);
                        return;
                    }
                    Debug.Log($"[{GetType().Name}] OpenRandomQuizAsync: server quiz {quiz.code} is above the user's level, picking locally.");
                }

                // 404 — all quizzes completed, fallback to client-side random
                Debug.LogWarning($"[{GetType().Name}] OpenRandomQuizAsync: No random quiz returned from server, falling back to client-side random.");
                OpenRandomQuizFallback();
            }
            catch (Exception ex)
            {
                Debug.LogError($"[{GetType().Name}] OpenRandomQuizAsync failed: {ex.Message}");
                // Network or unexpected error, fallback to client-side random
                OpenRandomQuizFallback();
            }
            finally
            {
                IsLoading = false;
            }
        }

        public void OpenRandomQuizFallback()
        {
            if (_rawQuizzes == null || _rawQuizzes.Length == 0)
            {
                return;
            }

            var progressMap = BuildProgressMap();
            var gate = new LevelGate(_storeService?.GetAppState(), _dimensionService);

            var matchingLevelQuizzes = new List<Quiz>();
            var pendingQuizzes = new List<Quiz>();

            foreach (var q in _rawQuizzes)
            {
                if (q == null) continue;

                if (!string.Equals(_selectedLevel, QuizFilterLevel.All, StringComparison.OrdinalIgnoreCase))
                {
                    if (!string.Equals(q.level, _selectedLevel, StringComparison.OrdinalIgnoreCase))
                        continue;
                }

                if (GetQuizLock(q, gate, progressMap) != null)
                {
                    continue;
                }

                matchingLevelQuizzes.Add(q);

                bool isCompleted = false;
                if ((!string.IsNullOrEmpty(q.id) && progressMap.TryGetValue(q.id, out var prog)) ||
                    (!string.IsNullOrEmpty(q.code) && progressMap.TryGetValue(q.code, out prog)))
                {
                    isCompleted = prog.completed && prog.isCorrect == true;
                }

                if (!isCompleted)
                {
                    pendingQuizzes.Add(q);
                }
            }

            if (matchingLevelQuizzes.Count == 0)
            {
                return;
            }

            var candidatePool = pendingQuizzes.Count > 0 ? pendingQuizzes : matchingLevelQuizzes;
            int randomIndex = UnityEngine.Random.Range(0, candidatePool.Count);
            Quiz selectedQuiz = candidatePool[randomIndex];

            OpenQuiz(selectedQuiz);
        }

        public void OpenDimensionLevels()
        {
            RaiseNavigationRequested(Actions.go_to_dimension_levels, DimensionLevelsNavigation.EditArguments());
        }

        private LevelLock GetQuizLock(Quiz quiz, LevelGate gate, Dictionary<string, QuizProgress> progressMap)
        {
            bool started = (!string.IsNullOrEmpty(quiz.id) && progressMap.ContainsKey(quiz.id))
                           || (!string.IsNullOrEmpty(quiz.code) && progressMap.ContainsKey(quiz.code));
            return gate.GetLock(gate.DimensionForTopic(quiz.topicId), quiz.level, started);
        }

        private Dictionary<string, QuizProgress> BuildProgressMap()
        {
            var map = new Dictionary<string, QuizProgress>(StringComparer.OrdinalIgnoreCase);
            if (_rawProgress == null)
            {
                return map;
            }
            foreach (var p in _rawProgress)
            {
                if (p == null)
                {
                    continue;
                }
                if (!string.IsNullOrEmpty(p.quizId))
                {
                    map[p.quizId] = p;
                }
                if (!string.IsNullOrEmpty(p.quizCode))
                {
                    map[p.quizCode] = p;
                }
            }
            return map;
        }

        public void OpenGoalsEditor()
        {
            RaiseNavigationRequested(Actions.go_to_onboarding_goals, GoalContentFilter.EditGoalsArguments(Actions.go_to_quizzes));
        }

        public void SetRawDataForTesting(Quiz[] quizzes, QuizProgress[] progress)
        {
            _rawQuizzes = quizzes ?? Array.Empty<Quiz>();
            _rawProgress = progress ?? Array.Empty<QuizProgress>();
            RebuildDisplayGroups();
        }

        private void RebuildDisplayGroups()
        {
            if (_rawQuizzes == null || _rawQuizzes.Length == 0)
            {
                DisplayGroups = new List<QuizDisplayGroup>();
                TotalQuizzesCount = 0;
                CompletedQuizzesCount = 0;
                HasGoalHiddenContent = false;
                return;
            }

            var goalFilter = GoalContentFilter.FromGoals(_storeService?.GetAppState()?.userGoals);

            // Map progress by quizId and quizCode
            var progressMap = BuildProgressMap();
            var gate = new LevelGate(_storeService?.GetAppState(), _dimensionService);
            // Previous levels are hidden only with the "All" level filter: a chosen level is shown as asked
            bool hidePreviousLevels = string.Equals(_selectedLevel, QuizFilterLevel.All, StringComparison.OrdinalIgnoreCase);

            // Filter items
            var displayItems = new List<QuizDisplayItem>();
            int totalMatchingLevel = 0;
            int totalCompletedMatchingLevel = 0;

            foreach (var q in _rawQuizzes)
            {
                if (q == null) continue;

                // Level Filter
                if (!string.Equals(_selectedLevel, QuizFilterLevel.All, StringComparison.OrdinalIgnoreCase))
                {
                    if (!string.Equals(q.level, _selectedLevel, StringComparison.OrdinalIgnoreCase))
                        continue;
                }

                bool isCompleted = false;
                bool? isCorrect = null;

                if ((!string.IsNullOrEmpty(q.id) && progressMap.TryGetValue(q.id, out var prog)) ||
                    (!string.IsNullOrEmpty(q.code) && progressMap.TryGetValue(q.code, out prog)))
                {
                    isCorrect = prog.isCorrect;
                    isCompleted = prog.completed && prog.isCorrect == true;
                }

                if (!goalFilter.ShouldShow(_dimensionService?.GetDimensionForTopic(q.topicId), isCompleted || isCorrect.HasValue))
                {
                    continue;
                }

                totalMatchingLevel++;

                if (isCompleted)
                {
                    totalCompletedMatchingLevel++;
                }

                // Status Filter
                if (string.Equals(_selectedStatus, QuizFilterStatus.Completed, StringComparison.OrdinalIgnoreCase) && !isCompleted)
                {
                    continue;
                }
                if (string.Equals(_selectedStatus, QuizFilterStatus.Pending, StringComparison.OrdinalIgnoreCase) && isCompleted)
                {
                    continue;
                }

                displayItems.Add(new QuizDisplayItem
                {
                    Quiz = q,
                    IsCompleted = isCompleted,
                    IsCorrect = isCorrect,
                    LevelLock = GetQuizLock(q, gate, progressMap),
                    IsPreviousLevel = hidePreviousLevels && gate.IsPreviousLevel(gate.DimensionForTopic(q.topicId), q.level, isCorrect.HasValue && !isCompleted)
                });
            }

            TotalQuizzesCount = totalMatchingLevel;
            CompletedQuizzesCount = totalCompletedMatchingLevel;
            HasGoalHiddenContent = goalFilter.HasHiddenContent;

            // Group by Topic
            var itemsByTopicId = new Dictionary<string, List<QuizDisplayItem>>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in displayItems)
            {
                string topicKey = item.Quiz.topicId ?? "UNKNOWN_TOPIC";
                if (!itemsByTopicId.TryGetValue(topicKey, out var list))
                {
                    list = new List<QuizDisplayItem>();
                    itemsByTopicId[topicKey] = list;
                }
                list.Add(item);
            }

            // Sort quizzes within each topic by code ascending
            foreach (var list in itemsByTopicId.Values)
            {
                // Quizzes above the user's level go last
                list.Sort((a, b) => a.IsLocked != b.IsLocked
                    ? (a.IsLocked ? 1 : -1)
                    : string.Compare(a.Quiz?.code, b.Quiz?.code, StringComparison.OrdinalIgnoreCase));
            }

            // Build hierarchical display groups using IDimensionService
            var allDimensions = _dimensionService?.GetAllDimensions();
            var groups = new List<QuizDisplayGroup>();

            if (allDimensions != null && allDimensions.Count > 0)
            {
                foreach (var dim in allDimensions)
                {
                    if (dim == null) continue;

                    var topicGroups = new List<QuizTopicGroup>();
                    var dimItems = new List<QuizDisplayItem>();
                    int previousLevelsCount = 0;
                    bool showsPreviousLevels = PreviousLevels.IsShown(_shownPreviousLevelDimensions, dim);

                    var dimTopics = _dimensionService.GetTopicsForDimension(dim.code) ?? dim.topics;
                    if (dimTopics != null)
                    {
                        foreach (var topic in dimTopics)
                        {
                            if (topic == null) continue;

                            // Match either topic id or topic code
                            List<QuizDisplayItem> topicQuizzes = null;
                            if (!string.IsNullOrEmpty(topic.id) && itemsByTopicId.TryGetValue(topic.id, out var listById))
                            {
                                topicQuizzes = listById;
                            }
                            else if (!string.IsNullOrEmpty(topic.code) && itemsByTopicId.TryGetValue(topic.code, out var listByCode))
                            {
                                topicQuizzes = listByCode;
                            }

                            if (topicQuizzes != null && topicQuizzes.Count > 0)
                            {
                                // A topic left without visible items is not listed
                                var visible = PreviousLevels.Visible(topicQuizzes, it => it.IsPreviousLevel, showsPreviousLevels, out int topicPrevious);
                                previousLevelsCount += topicPrevious;
                                if (visible.Count > 0)
                                {
                                    topicGroups.Add(new QuizTopicGroup
                                    {
                                        Topic = topic,
                                        Quizzes = visible
                                    });
                                }

                                dimItems.AddRange(topicQuizzes);
                            }
                        }
                    }

                    if (topicGroups.Count > 0 || previousLevelsCount > 0)
                    {
                        bool isExpanded = _expandedDimensionCodes.Contains(dim.code) ||
                                          (!string.IsNullOrEmpty(dim.id) && _expandedDimensionCodes.Contains(dim.id));

                        string userLevel = gate.UserLevel(dim);
                        List<QuizDisplayItem> counted = hidePreviousLevels ? DimensionGroups.OfLevel(dimItems, it => it.Quiz?.level, userLevel) : dimItems;
                        // Like the previous levels, only folded with the "All" level filter (in the topics, just the locked items)
                        List<string> upperLevels = hidePreviousLevels ? DimensionGroups.UpperLevels(dimItems.Where(it => it.IsLocked), it => it.Quiz?.level, it => it.IsLocked) : new List<string>();

                        groups.Add(new QuizDisplayGroup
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
                // Fallback if dimensions not preloaded: group topics directly
                var fallbackTopics = new List<QuizTopicGroup>();
                foreach (var kvp in itemsByTopicId)
                {
                    fallbackTopics.Add(new QuizTopicGroup
                    {
                        Topic = new Topic { id = kvp.Key, code = kvp.Key, name = kvp.Key },
                        Quizzes = kvp.Value
                    });
                }

                if (fallbackTopics.Count > 0)
                {
                    groups.Add(new QuizDisplayGroup
                    {
                        Dimension = new Dimension { id = "DEFAULT", code = "ALL_QUIZZES", name = "Quizzes" },
                        TotalCount = displayItems.Count,
                        CompletedCount = displayItems.Count(i => i.IsCompleted),
                        IsExpanded = false,
                        Topics = fallbackTopics
                    });
                }
            }

            DisplayGroups = groups;
        }
    }
}
