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
        private ListScroller _scroller;
        private DimensionListView _dimensions;

        /// <summary>Set when a quest is opened from the list; used only when coming back from it.</summary>
        private static ContentListPosition s_openedFrom;

        private bool _positionPending;
        private float? _restoreScrollY;
        private VisualElement _activeRow;
        private VisualElement _activeGroup;

        public QuestsScreen()
        {
            InitializeComponent(App.current.services
                .GetRequiredService<ITemplateService>()
                .Get(TemplateAddresses.QuestsScreen));

            _dimensionService = App.current?.services?.GetService<IDimensionService>();
            _bannerService = App.current?.services?.GetService<IBannerService>();

            CacheUIElements();
            RegisterManualEvents();
            _scroller = new ListScroller(scrollView);
            _dimensions = new DimensionListView(_groupsContainer, _scroller, _bannerService);
        }

        private void CacheUIElements()
        {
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

            ContentListPosition position = ContentListPosition.Take(ref s_openedFrom, controller, Destinations.quest_detail);
            if (position != null)
            {
                _viewModel?.RestorePosition(position);
                _restoreScrollY = position.ScrollY;
            }
            _positionPending = true;
            _ = _viewModel?.LoadDataAsync(expandActiveQuest: position == null);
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
            _scroller.Stop();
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
            _dimensions.Clear();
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

                VisualElement dimContent = _dimensions.Add(group,
                    code => _viewModel?.ToggleDimensionExpanded(code),
                    code => _viewModel?.TogglePreviousLevels(code));

                bool allLevels = _viewModel?.SelectedLevel == QuestFilterLevel.All;
                _dimensions.AddByLevel(dimContent, group, group.Quests.Where(it => it?.Quest != null).ToList(),
                    item => item.Quest.level, item => CreateRow(item, dimContent.parent), allLevels, SetUpperLevelOpened);
            }

            if (_positionPending)
            {
                _positionPending = false;
                ScrollToStart();
            }
        }

        private VisualElement CreateRow(QuestDisplayItem item, VisualElement dimensionBox)
        {
            var row = new FMItemContent { Text = item.Quest.GetDisplayName() };
            row.SetCompleted(item.IsCompleted);
            row.SetLocked(item.IsLocked);
            row.SetActive(item.IsActive, item.ActiveProgress);
            if (item.IsActive)
            {
                _activeRow = row;
                _activeGroup = dimensionBox;
            }

            row.OnClicked += () =>
            {
                if (item.LevelLock != null)
                {
                    LevelLockedDialog.Show(item.LevelLock, () => _viewModel?.OpenDimensionLevels());
                }
                else if (item.IsLocked)
                {
                    ShowPreviousQuestNeeded(item.PreviousQuestTitle);
                }
                else
                {
                    s_openedFrom = _viewModel?.CapturePosition(_scroller.Y);
                    _viewModel?.OpenQuest(item.Quest);
                }
            };
            return row;
        }

        private void ShowPreviousQuestNeeded(string previousTitle)
        {
            string previousName = !string.IsNullOrEmpty(previousTitle)
                ? previousTitle
                : LocalizationSettings.StringDatabase.GetLocalizedString("UI", "QUEST_PREVIOUS_FALLBACK");
            string message = LocalizationSettings.StringDatabase.GetLocalizedString("UI", "QUEST_LOCKED_MSG", new object[] { previousName });
            string title = LocalizationSettings.StringDatabase.GetLocalizedString("UI", "QUEST_LOCKED_TITLE");
            FMDialog.ShowAlert(this, title, message);
        }

        private void SetUpperLevelOpened(string dimensionCode, string level, bool isOpened)
        {
            _viewModel?.SetUpperLevelOpened(dimensionCode, level, isOpened);
        }

        /// <summary>Entering: to the active quest. Back from a quest: where the list was.</summary>
        private void ScrollToStart()
        {
            if (_restoreScrollY.HasValue)
            {
                _scroller.HoldAt(_restoreScrollY.Value);
                _restoreScrollY = null;
            }
            else if (_activeRow != null)
            {
                _scroller.HoldAtRow(_activeRow, _activeGroup);
            }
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
