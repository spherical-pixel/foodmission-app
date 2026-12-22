using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using eu.foodmission.platform.Components;
using Unity.AppUI.MVVM;
using Unity.AppUI.Navigation;
using Unity.AppUI.Navigation.Generated;
using Unity.AppUI.UI;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.Scripting;
using UnityEngine.UIElements;

namespace eu.foodmission.platform
{
    [Preserve]
    public class QuestsScreen : NavigationScreenBase<QuestsViewModel>
    {
        protected override bool ApplySafeAreaBottom => false;
        protected override bool ApplySafeAreaLeft => false;
        protected override bool ApplySafeAreaRight => false;
        protected override bool ApplySafeAreaTop => false;
        protected override bool IsFixedContent => false;

        private IDimensionService _dimensionService;
        private IBannerService _bannerService;

        private ActionGroup _groupLevelFilters;
        private ActionGroup _groupStatusFilters;

        private ActionButton _btnLevelAll;
        private ActionButton _btnLevelBeginner;
        private ActionButton _btnLevelIntermediate;
        private ActionButton _btnLevelAdvanced;

        private ActionButton _btnStatusAll;
        private ActionButton _btnStatusPending;
        private ActionButton _btnStatusCompleted;

        private Unity.AppUI.UI.Text _emptyStateText;
        private VisualElement _groupsContainer;
        private FMGoalsFilterHint _goalsHint;
        private VisualElement _bottomPadding;

        /// <summary>Set when a quest is opened from the list; used only when coming back from it.</summary>
        private static QuestsListPosition s_openedFrom;

        private const float ScrollMargin = 24f;
        // The banners load after the list and push it down: the position is kept for a while
        private const long HoldScrollMs = 1500;
        private const int ScrollAnimationMs = 350;

        /// <summary>One per dimension: shows it open or closed, as its group says.</summary>
        private readonly List<Action> _expansionViews = new List<Action>();
        private bool _positionPending;
        private float? _restoreScrollY;
        private VisualElement _activeRow;
        private VisualElement _activeGroup;
        private Func<float> _heldScroll;
        private IVisualElementScheduledItem _holdTimeout;
        private UnityEngine.UIElements.Experimental.ValueAnimation<float> _scrollAnimation;

        public QuestsScreen()
        {
            InitializeComponent(App.current.services
                .GetRequiredService<ITemplateService>()
                .Get(TemplateAddresses.QuestsScreen));

            _dimensionService = App.current?.services?.GetService<IDimensionService>();
            _bannerService = App.current?.services?.GetService<IBannerService>();

            CacheUIElements();
            RegisterManualEvents();
            // The user's own scroll always wins
            scrollView.RegisterCallback<PointerDownEvent>(_ => StopScrolling(), TrickleDown.TrickleDown);
            scrollView.RegisterCallback<WheelEvent>(_ => StopScrolling(), TrickleDown.TrickleDown);
        }

        private void CacheUIElements()
        {
            _bottomPadding = contentContainer.Q(className: "fm-bottom-nav-padding");
            _groupLevelFilters = contentContainer.Q<ActionGroup>("group-level-filters");
            _groupStatusFilters = contentContainer.Q<ActionGroup>("group-status-filters");

            _btnLevelAll = contentContainer.Q<ActionButton>("btn-level-all");
            _btnLevelBeginner = contentContainer.Q<ActionButton>("btn-level-beginner");
            _btnLevelIntermediate = contentContainer.Q<ActionButton>("btn-level-intermediate");
            _btnLevelAdvanced = contentContainer.Q<ActionButton>("btn-level-advanced");

            _btnStatusAll = contentContainer.Q<ActionButton>("btn-status-all");
            _btnStatusPending = contentContainer.Q<ActionButton>("btn-status-pending");
            _btnStatusCompleted = contentContainer.Q<ActionButton>("btn-status-completed");

            _emptyStateText = contentContainer.Q<Unity.AppUI.UI.Text>("empty-state");
            _groupsContainer = contentContainer.Q<VisualElement>("groups-container");
            // After the groups, inside the list container
            if (_goalsHint == null && _groupsContainer?.parent != null)
            {
                _goalsHint = new FMGoalsFilterHint();
                _groupsContainer.parent.Add(_goalsHint);
            }
        }

        private void RegisterManualEvents()
        {
            if (_btnLevelAll != null) _btnLevelAll.clicked += () => _viewModel?.SetLevelFilter(QuestFilterLevel.All);
            if (_btnLevelBeginner != null) _btnLevelBeginner.clicked += () => _viewModel?.SetLevelFilter(QuestLevel.Beginner);
            if (_btnLevelIntermediate != null) _btnLevelIntermediate.clicked += () => _viewModel?.SetLevelFilter(QuestLevel.Intermediate);
            if (_btnLevelAdvanced != null) _btnLevelAdvanced.clicked += () => _viewModel?.SetLevelFilter(QuestLevel.Advanced);

            if (_btnStatusAll != null) _btnStatusAll.clicked += () => _viewModel?.SetStatusFilter(QuestFilterStatus.All);
            if (_btnStatusPending != null) _btnStatusPending.clicked += () => _viewModel?.SetStatusFilter(QuestFilterStatus.Pending);
            if (_btnStatusCompleted != null) _btnStatusCompleted.clicked += () => _viewModel?.SetStatusFilter(QuestFilterStatus.Completed);
        }

        public override void OnEnter(NavController controller, NavDestination destination, Argument[] args)
        {
            base.OnEnter(controller, destination, args);
            UpdateFilterStates();
            schedule.Execute(UpdateFilterStates);

            // currentDestination is still the screen being left
            bool isBack = s_openedFrom != null && controller?.currentDestination != null &&
                          controller.currentDestination.name == Destinations.quest_detail;
            if (isBack)
            {
                _viewModel?.RestorePosition(s_openedFrom);
                _restoreScrollY = s_openedFrom.ScrollY;
            }
            s_openedFrom = null;
            _positionPending = true;
            _ = _viewModel?.LoadDataAsync(expandActiveQuest: !isBack);
        }

        protected override void OnViewModelBound()
        {
            base.OnViewModelBound();
            TrackLoadingOverlay(() => _viewModel.IsLoading, nameof(QuestsViewModel.IsLoading));
            if (_viewModel != null)
            {
                _viewModel.PropertyChanged += OnViewModelPropertyChanged;
                if (_goalsHint != null)
                {
                    _goalsHint.RefreshTexts();
                    _goalsHint.clicked += OnGoalsHintClicked;
                }
            }
            UpdateFilterStates();
            RebuildHierarchy();
        }

        protected override void OnViewModelUnbinding()
        {
            if (_viewModel != null)
            {
                _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
                if (_goalsHint != null)
                {
                    _goalsHint.clicked -= OnGoalsHintClicked;
                }
            }
            StopScrolling();
            base.OnViewModelUnbinding();
        }

        private void OnViewModelPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(_viewModel.DisplayGroups))
            {
                RebuildHierarchy();
            }
            else if (e.PropertyName == nameof(_viewModel.SelectedLevel) || e.PropertyName == nameof(_viewModel.SelectedStatus))
            {
                UpdateFilterStates();
            }
            else if (e.PropertyName == nameof(_viewModel.ErrorDetail))
            {
                UpdateApiErrorState();
            }
        }

        private void UpdateFilterStates()
        {
            if (_viewModel == null) return;

            int levelIndex = _viewModel.SelectedLevel switch
            {
                QuestLevel.Beginner => 1,
                QuestLevel.Intermediate => 2,
                QuestLevel.Advanced => 3,
                _ => 0
            };
            _groupLevelFilters?.SetSelectionWithoutNotify(new[] { levelIndex });

            int statusIndex = _viewModel.SelectedStatus switch
            {
                QuestFilterStatus.Pending => 1,
                QuestFilterStatus.Completed => 2,
                _ => 0
            };
            _groupStatusFilters?.SetSelectionWithoutNotify(new[] { statusIndex });
        }

        private void OnGoalsHintClicked()
        {
            _viewModel?.OpenGoalsEditor();
        }

        private void RebuildHierarchy()
        {
            _goalsHint?.SetVisible(_viewModel?.HasGoalHiddenContent == true);
            if (_groupsContainer == null) return;
            // What it was scrolling to is about to go
            StopScrolling();
            _groupsContainer.Clear();
            _expansionViews.Clear();
            _activeRow = null;
            _activeGroup = null;

            var groups = _viewModel?.DisplayGroups;
            if (groups == null || groups.Count == 0)
            {
                if (_emptyStateText != null) _emptyStateText.style.display = DisplayStyle.Flex;
                _groupsContainer.style.display = DisplayStyle.None;
                return;
            }

            if (_emptyStateText != null) _emptyStateText.style.display = DisplayStyle.None;
            _groupsContainer.style.display = DisplayStyle.Flex;

            foreach (var group in groups)
            {
                // A dimension whose content is all below the user's level still shows its "previous levels" row
                if (group == null || ((group.Quests == null || group.Quests.Count == 0) && group.PreviousLevelsCount == 0))
                    continue;

                var dimBox = new VisualElement();
                dimBox.AddToClassList("fm-quizzes-dim-group");

                // Dimension Header
                var dimHeader = new VisualElement();
                dimHeader.AddToClassList("fm-quizzes-dim-header");

                var dimIcon = new Image();
                dimIcon.AddToClassList("fm-quizzes-dim-icon");
                _ = _bannerService?.BindDimensionBanner(dimIcon, group.Dimension?.code);
                dimHeader.Add(dimIcon);

                var row = new VisualElement();
                row.AddToClassList("fm-quizzes-dim-header-row");
                dimHeader.Add(row);

                var dimTitle = new Unity.AppUI.UI.Text();
                dimTitle.AddToClassList("fm-quizzes-dim-title");
                dimTitle.text = group.Dimension?.name ?? group.Dimension?.code ?? "Dimension";
                dimTitle.size = TextSize.M;
                row.Add(DimensionLevelBadge.WithTitle(dimTitle, group.UserLevel));

                var progressBadge = new VisualElement();
                progressBadge.AddToClassList("fm-quizzes-dim-progress-badge");
                var progressText = new Unity.AppUI.UI.Text();
                progressText.AddToClassList("fm-quizzes-dim-progress-text");
                progressText.text = $"{group.CompletedCount}/{group.TotalCount}";
                progressBadge.Add(progressText);
                row.Add(progressBadge);

                var chevron = new Icon();
                chevron.AddToClassList("fm-quizzes-dim-chevron");
                chevron.iconName = "caret-down";
                row.Add(chevron);

                // Dimension Content Container
                var dimContent = new VisualElement();
                dimContent.AddToClassList("fm-quizzes-dim-content");
                void ShowExpansion()
                {
                    chevron.EnableInClassList("fm-quizzes-dim-chevron--collapsed", !group.IsExpanded);
                    dimContent.EnableInClassList("fm-quizzes-dim-content--hidden", !group.IsExpanded);
                }
                ShowExpansion();
                _expansionViews.Add(ShowExpansion);

                string dimCode = group.Dimension?.code ?? group.Dimension?.id;
                dimHeader.RegisterCallback<ClickEvent>(_ =>
                {
                    float headerY = ScreenY(dimBox);
                    // Opening it closes the others
                    _viewModel?.ToggleDimensionExpanded(dimCode);
                    foreach (Action showExpansion in _expansionViews)
                    {
                        showExpansion();
                    }
                    if (group.IsExpanded)
                    {
                        ScrollToOpenedGroup(dimBox, dimContent, headerY);
                    }
                });

                dimBox.Add(dimHeader);

                var cardsContainer = new VisualElement();
                cardsContainer.AddToClassList("fm-quizzes-cards-container");

                VisualElement previousLevelsRow = PreviousLevelsRow.Create(group.PreviousLevelsCount, group.ShowsPreviousLevels,
                    () => _viewModel?.TogglePreviousLevels(dimCode));
                if (previousLevelsRow != null)
                {
                    cardsContainer.Add(previousLevelsRow);
                }

                if (group.Quests != null)
                {
                    // With a level chosen in the filter, all the quests are of that level
                    bool hasLevelHeadings = _viewModel?.SelectedLevel == QuestFilterLevel.All;
                    string headingLevel = null;
                    VisualElement levelContainer = cardsContainer;
                    foreach (var qItem in group.Quests)
                    {
                        if (qItem?.Quest == null) continue;

                        string level = ContentLevel.Normalize(qItem.Quest.level);
                        if (hasLevelHeadings && level != null && level != headingLevel)
                        {
                            headingLevel = level;
                            levelContainer = AddLevel(cardsContainer, group, dimCode, level);
                        }

                        var questCard = new FMItemQuest();
                        questCard.Text = qItem.Quest.GetDisplayName();

                        questCard.SetCompleted(qItem.IsCompleted);
                        questCard.SetLocked(qItem.IsLocked);
                        questCard.SetActive(qItem.IsActive, qItem.ActiveProgress);
                        if (qItem.IsActive)
                        {
                            _activeRow = questCard;
                            _activeGroup = dimBox;
                        }

                        var questRef = qItem.Quest;
                        bool isLocked = qItem.IsLocked;
                        string prevTitle = qItem.PreviousQuestTitle;
                        LevelLock levelLock = qItem.LevelLock;

                        questCard.OnQuestClicked += () =>
                        {
                            if (levelLock != null)
                            {
                                LevelLockedDialog.Show(levelLock, () => _viewModel?.OpenDimensionLevels());
                            }
                            else if (isLocked)
                            {
                                string prevName = !string.IsNullOrEmpty(prevTitle)
                                    ? prevTitle
                                    : LocalizationSettings.StringDatabase.GetLocalizedString("UI", "QUEST_PREVIOUS_FALLBACK");
                                string message = LocalizationSettings.StringDatabase.GetLocalizedString("UI", "QUEST_LOCKED_MSG", new object[] { prevName });
                                string title = LocalizationSettings.StringDatabase.GetLocalizedString("UI", "QUEST_LOCKED_TITLE");

                                FMDialog.ShowAlert(this, title, message);
                            }
                            else
                            {
                                s_openedFrom = _viewModel?.CapturePosition(scrollView.scrollOffset.y);
                                _viewModel?.OpenQuest(questRef);
                            }
                        };

                        levelContainer.Add(questCard);
                    }
                }

                dimContent.Add(cardsContainer);
                dimBox.Add(dimContent);
                _groupsContainer.Add(dimBox);
            }

            if (_positionPending)
            {
                _positionPending = false;
                ScrollToStart();
            }
        }

        /// <summary>Adds the level's heading, or its row to unfold when it is above the user's. Returns where its quests go.</summary>
        private VisualElement AddLevel(VisualElement cards, QuestDisplayGroup group, string dimCode, string level)
        {
            if (!group.UpperLevels.Contains(level))
            {
                cards.Add(LevelHeading(level));
                return cards;
            }

            bool isOpened = group.OpenedUpperLevels.Contains(level);
            int count = group.Quests.Count(q => ContentLevel.Normalize(q?.Quest?.level) == level);
            var quests = new VisualElement();
            var row = new Unity.AppUI.UI.Button
            {
                title = $"{LevelName(level)} ({count})",
                leadingIcon = "lock",
                quiet = true,
                size = Size.M
            };
            row.AddToClassList(PreviousLevelsRow.RowClass);

            void Show()
            {
                quests.EnableInClassList("fm-quests-upper-level--folded", !isOpened);
                row.trailingIcon = isOpened ? "caret-down" : "caret-right";
            }

            row.clicked += () =>
            {
                float rowY = ScreenY(row);
                isOpened = !isOpened;
                Show();
                _viewModel?.SetUpperLevelOpened(dimCode, level, isOpened);
                if (isOpened)
                {
                    ScrollToOpenedGroup(row, quests, rowY);
                }
            };
            Show();
            cards.Add(row);
            cards.Add(quests);
            return quests;
        }

        private static string LevelName(string level) => LocalizationSettings.StringDatabase.GetLocalizedString("UI", "SEGMENT_" + level);

        private static VisualElement LevelHeading(string level)
        {
            var heading = new Unity.AppUI.UI.Text
            {
                size = TextSize.S,
                text = LevelName(level)
            };
            heading.AddToClassList("fm-quests-level-heading");
            return heading;
        }

        /// <summary>Entering: to the active quest. Back from a quest: where the list was.</summary>
        private void ScrollToStart()
        {
            if (_restoreScrollY.HasValue)
            {
                float scrollY = _restoreScrollY.Value;
                HoldScroll(() => scrollY);
            }
            else if (_activeRow != null)
            {
                HoldScroll(() =>
                {
                    Rect row = InContent(_activeRow);
                    return ListScroll.ToRow(row.yMin, row.yMax + ScrollMargin, InContent(_activeGroup).yMin, VisibleHeight);
                });
            }
        }

        /// <summary>The height the bottom bar doesn't cover.</summary>
        private float VisibleHeight => scrollView.contentViewport.layout.height - (_bottomPadding?.layout.height ?? 0f);

        private Rect InContent(VisualElement element)
        {
            return element.ChangeCoordinatesTo(scrollView.contentContainer, new Rect(Vector2.zero, element.layout.size));
        }

        private void HoldScroll(Func<float> position)
        {
            StopScrolling();
            _heldScroll = position;
            scrollView.contentContainer.RegisterCallback<GeometryChangedEvent>(OnContentGeometryChanged);
            schedule.Execute(ApplyHeldScroll);
            _holdTimeout = schedule.Execute(StopScrolling).StartingIn(HoldScrollMs);
        }

        private void OnContentGeometryChanged(GeometryChangedEvent evt)
        {
            // The scroll range is updated in the same layout pass: move once it has
            schedule.Execute(ApplyHeldScroll);
        }

        private void ApplyHeldScroll()
        {
            if (_heldScroll == null || panel == null || float.IsNaN(scrollView.contentViewport.layout.height))
            {
                return;
            }
            float target = _heldScroll();
            if (!float.IsNaN(target))
            {
                SetScroll(target);
            }
        }

        /// <summary>Distance from the top of the visible area.</summary>
        private float ScreenY(VisualElement element) => InContent(element).yMin - scrollView.scrollOffset.y;

        /// <param name="headerY">Where the pressed header was on screen: it stays there while what was open above it closes.</param>
        private void ScrollToOpenedGroup(VisualElement header, VisualElement content, float headerY)
        {
            StopScrolling();
            // Its height is known after the next layout
            content.RegisterCallbackOnce<GeometryChangedEvent>(_ =>
            {
                // Before this frame is drawn, so the list doesn't jump
                SetScroll(Mathf.Max(0f, InContent(header).yMin - headerY));
                schedule.Execute(() =>
                {
                    if (panel == null || content.resolvedStyle.display == DisplayStyle.None)
                    {
                        return;
                    }
                    StopScrolling();
                    float top = InContent(header).yMin;
                    float from = Mathf.Max(0f, top - headerY);
                    SetScroll(from);
                    float to = ListScroll.ToOpenedGroup(from, top, InContent(content).yMax + ScrollMargin, VisibleHeight);
                    if (to - from < 1f)
                    {
                        return;
                    }
                    _scrollAnimation = scrollView.experimental.animation
                        .Start(from, to, ScrollAnimationMs, (_, y) => SetScroll(y))
                        .Ease(UnityEngine.UIElements.Experimental.Easing.OutCubic)
                        .KeepAlive();
                });
            });
        }

        private void SetScroll(float y)
        {
            scrollView.scrollOffset = new Vector2(scrollView.scrollOffset.x, y);
        }

        private void StopScrolling()
        {
            _heldScroll = null;
            scrollView.contentContainer.UnregisterCallback<GeometryChangedEvent>(OnContentGeometryChanged);
            _holdTimeout?.Pause();
            _holdTimeout = null;
            _scrollAnimation?.Stop();
            _scrollAnimation = null;
        }

        private void UpdateApiErrorState()
        {
            if (_viewModel?.ErrorDetail != null)
            {
                FMDialog.ShowApiError(
                    this,
                    LocalizationSettings.StringDatabase.GetLocalizedString("UI", "ERROR_TITLE"),
                    _viewModel.ErrorDetail,
                    onOk: () => { }
                );
                _viewModel.ErrorDetail = null;
            }
        }
    }
}
