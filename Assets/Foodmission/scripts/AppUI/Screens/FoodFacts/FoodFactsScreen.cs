using System;
using System.ComponentModel;
using eu.foodmission.platform.Components;
using Unity.AppUI.MVVM;
using Unity.AppUI.Navigation;
using Unity.AppUI.Navigation.Generated;
using Unity.AppUI.UI;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.Localization.Settings;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.Scripting;
using UnityEngine.UIElements;

namespace eu.foodmission.platform
{
    [Preserve]
    public class FoodFactsScreen : NavigationScreenBase<FoodFactsViewModel>
    {
        protected override bool ApplySafeAreaBottom => false;
        protected override bool ApplySafeAreaLeft => false;
        protected override bool ApplySafeAreaRight => false;
        protected override bool ApplySafeAreaTop => false;
        protected override bool IsFixedContent => false;

        private IDimensionService _dimensionService;
        private IBannerService _bannerService;

        private FMButton _btnRandomFact;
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
        private float? _restoreScrollY;

        /// <summary>Set when an item is opened from the list; used only when coming back from it.</summary>
        private static ContentListPosition s_openedFrom;

        public FoodFactsScreen()
        {
            InitializeComponent(App.current.services
                .GetRequiredService<ITemplateService>()
                .Get(TemplateAddresses.FoodFactsScreen));

            _dimensionService = App.current?.services?.GetService<IDimensionService>();
            _bannerService = App.current?.services?.GetService<IBannerService>();

            CacheUIElements();
            RegisterManualEvents();
            _scroller = new ListScroller(scrollView);
            _dimensions = new DimensionListView(_groupsContainer, _scroller, _bannerService);
        }

        private void CacheUIElements()
        {
            _btnRandomFact = contentContainer.Q<FMButton>("btn-random-fact");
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
            if (_btnRandomFact != null) _btnRandomFact.clicked += () => _viewModel?.OpenRandomFact();

            if (_btnLevelAll != null) _btnLevelAll.clicked += () => _viewModel?.SetLevelFilter(FoodFactFilterLevel.All);
            if (_btnLevelBeginner != null) _btnLevelBeginner.clicked += () => _viewModel?.SetLevelFilter(FoodFactFilterLevel.Beginner);
            if (_btnLevelIntermediate != null) _btnLevelIntermediate.clicked += () => _viewModel?.SetLevelFilter(FoodFactFilterLevel.Intermediate);
            if (_btnLevelAdvanced != null) _btnLevelAdvanced.clicked += () => _viewModel?.SetLevelFilter(FoodFactFilterLevel.Advanced);

            if (_btnStatusAll != null) _btnStatusAll.clicked += () => _viewModel?.SetStatusFilter(FoodFactFilterStatus.All);
            if (_btnStatusPending != null) _btnStatusPending.clicked += () => _viewModel?.SetStatusFilter(FoodFactFilterStatus.Pending);
            if (_btnStatusCompleted != null) _btnStatusCompleted.clicked += () => _viewModel?.SetStatusFilter(FoodFactFilterStatus.Completed);
        }

        public override void OnEnter(NavController controller, NavDestination destination, Argument[] args)
        {
            base.OnEnter(controller, destination, args);
            UpdateFilterStates();
            schedule.Execute(UpdateFilterStates);

            ContentListPosition position = ContentListPosition.Take(ref s_openedFrom, controller, Destinations.foodfact);
            if (position != null)
            {
                _viewModel?.RestorePosition(position);
                _restoreScrollY = position.ScrollY;
            }
            _ = _viewModel?.LoadDataAsync();
        }

        protected override void OnViewModelBound()
        {
            base.OnViewModelBound();
            TrackLoadingOverlay(() => _viewModel.IsLoading, nameof(FoodFactsViewModel.IsLoading));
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
                FoodFactLevel.Beginner => 1,
                FoodFactLevel.Intermediate => 2,
                FoodFactLevel.Advanced => 3,
                _ => 0
            };
            _groupLevelFilters?.SetSelectionWithoutNotify(new[] { levelIndex });

            int statusIndex = _viewModel.SelectedStatus switch
            {
                FoodFactFilterStatus.Pending => 1,
                FoodFactFilterStatus.Completed => 2,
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
                if (group == null || ((group.Topics == null || group.Topics.Count == 0) && group.PreviousLevelsCount == 0))
                    continue;

                VisualElement dimContent = _dimensions.Add(group,
                    code => _viewModel?.ToggleDimensionExpanded(code),
                    code => _viewModel?.TogglePreviousLevels(code));

                List<(string Name, List<FoodFactDisplayItem> Items)> topics = group.Topics
                    .Select(topic => (topic.Topic?.name ?? topic.Topic?.code ?? "", topic.Facts.Where(it => it?.FoodFact != null).ToList()))
                    .ToList();
                _dimensions.AddByTopic(dimContent, group, topics,
                    item => item.FoodFact.level, item => item.IsLocked, item => CreateRow(item, group.UserLevel), SetUpperLevelOpened);
            }

            if (_restoreScrollY.HasValue)
            {
                _scroller.HoldAt(_restoreScrollY.Value);
                _restoreScrollY = null;
            }
        }

        private VisualElement CreateRow(FoodFactDisplayItem item, string userLevel)
        {
            var row = new FMItemContent { Text = !string.IsNullOrEmpty(item.FoodFact.title) ? item.FoodFact.title : item.FoodFact.code ?? "" };
            row.SetCompleted(item.IsCompleted);
            row.SetLocked(item.IsLocked);
            // The topics mix levels: said only when it isn't the user's (the locked ones are under their level's row)
            bool allLevels = _viewModel?.SelectedLevel == FoodFactFilterLevel.All;
            if (allLevels && !item.IsLocked && ContentLevel.Normalize(item.FoodFact.level) != ContentLevel.Normalize(userLevel))
            {
                row.SetNote(DimensionListView.LevelName(item.FoodFact.level));
            }
            row.OnClicked += () =>
            {
                if (item.LevelLock != null)
                {
                    LevelLockedDialog.Show(item.LevelLock, () => _viewModel?.OpenDimensionLevels());
                }
                else
                {
                    s_openedFrom = _viewModel?.CapturePosition(_scroller.Y);
                    _viewModel?.OpenFoodFact(item.FoodFact);
                }
            };
            return row;
        }

        private void SetUpperLevelOpened(string dimensionCode, string level, bool isOpened)
        {
            _viewModel?.SetUpperLevelOpened(dimensionCode, level, isOpened);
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
