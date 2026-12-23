using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using eu.foodmission.platform.Components;
using MainraGames;
using Unity.AppUI.MVVM;
using Unity.AppUI.Navigation;
using Unity.AppUI.UI;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.Scripting;
using UnityEngine.UIElements;

namespace eu.foodmission.platform
{
    [Preserve]
    public class QuestDetailScreen : NavigationScreenBase<QuestDetailViewModel>
    {
        private const long PopMs = 180;

        protected override bool ApplySafeAreaBottom => true;
        protected override bool ApplySafeAreaLeft => false;
        protected override bool ApplySafeAreaRight => false;
        protected override bool ApplySafeAreaTop => false;
        protected override bool IsFixedContent => false;

        private Unity.AppUI.UI.Heading _questTitle;
        private Image _imageDimensionBanner;
        private Unity.AppUI.UI.Text _questDescription;
        private VisualElement _activeTag;
        private VisualElement _progressBox;
        private LinearProgress _progressBar;
        private Unity.AppUI.UI.Text _progressText;
        private VisualElement _activitiesContainer;
        private VisualElement _todoContainer;
        private QuestProgressAnimator _progressAnimator;
        private FMButton _btnStartQuest;

        private IBannerService _bannerService;
        private IAudioService _audioService;
        private IMissionInputsService _inputsService;

        public QuestDetailScreen()
        {
            InitializeComponent(App.current.services
                .GetRequiredService<ITemplateService>()
                .Get(TemplateAddresses.QuestDetailScreen));

            _bannerService = App.current?.services?.GetService<IBannerService>();
            _audioService = App.current?.services?.GetService<IAudioService>();
            _inputsService = App.current?.services?.GetService<IMissionInputsService>();

            CacheUIElements();
        }

        private void CacheUIElements()
        {
            _questTitle = contentContainer.Q<Unity.AppUI.UI.Heading>("quest-title");
            _imageDimensionBanner = contentContainer.Q<Image>("image-dimension-banner");
            _questDescription = contentContainer.Q<Unity.AppUI.UI.Text>("quest-description");
            _activeTag = contentContainer.Q<VisualElement>("quest-active-tag");
            _progressBox = contentContainer.Q<VisualElement>("quest-progress");
            _progressBar = contentContainer.Q<LinearProgress>("quest-progress-bar");
            _progressText = contentContainer.Q<Unity.AppUI.UI.Text>("quest-progress-text");
            _activitiesContainer = contentContainer.Q<VisualElement>("activities-container");
            _todoContainer = contentContainer.Q<VisualElement>("todo-container");
            _progressAnimator = new QuestProgressAnimator(contentContainer,
                () => _viewModel != null && !_viewModel.IsLoading && RewardCelebrationDialog.IsIdle);
            _btnStartQuest = contentContainer.Q<FMButton>("btn-start-quest");

            if (_btnStartQuest != null)
            {
                _btnStartQuest.clicked += () =>
                {
                    if (_viewModel == null) return;

                    _audioService?.PlaySfx(SfxType.PositiveButton);

                    if (_viewModel.HasOtherActiveQuest)
                    {
                        ShowChangeQuestConfirmation();
                    }
                    else
                    {
                        _ = _viewModel.StartQuestAsync();
                    }
                };
            }
        }

        public override void OnEnter(NavController controller, NavDestination destination, Argument[] args)
        {
            base.OnEnter(controller, destination, args);

            // Prefer the id: the view model recognises the user's current quest by id (userCurrentQuestId)
            string questCode = null;
            string questId = null;
            if (args != null)
            {
                foreach (var a in args)
                {
                    if (a.name == "id" && !string.IsNullOrEmpty(a.value))
                    {
                        questId = a.value;
                    }
                    else if (a.name == "code" && !string.IsNullOrEmpty(a.value))
                    {
                        questCode = a.value;
                    }
                }
            }
            string questCodeOrId = questId ?? questCode;

            if (!string.IsNullOrEmpty(questCodeOrId))
            {
                _ = _viewModel?.LoadQuestAsync(questCodeOrId);
            }

            UpdateView();
        }

        protected override void OnViewModelBound()
        {
            base.OnViewModelBound();
            TrackLoadingOverlay(() => _viewModel.IsLoading, nameof(QuestDetailViewModel.IsLoading));
            if (_viewModel != null)
            {
                _viewModel.PropertyChanged += OnViewModelPropertyChanged;
            }
            UpdateView();
        }

        protected override void OnViewModelUnbinding()
        {
            if (_viewModel != null)
            {
                _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
                _progressAnimator?.Stop();
            }
            base.OnViewModelUnbinding();
        }

        private void OnViewModelPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(_viewModel.Activities) ||
                e.PropertyName == nameof(_viewModel.QuestTitle) ||
                e.PropertyName == nameof(_viewModel.QuestDescription) ||
                e.PropertyName == nameof(_viewModel.DimensionName) ||
                e.PropertyName == nameof(_viewModel.DimensionCode) ||
                e.PropertyName == nameof(_viewModel.QuestLevel) ||
                e.PropertyName == nameof(_viewModel.ProgressPercent) ||
                e.PropertyName == nameof(_viewModel.IsCompleted) ||
                e.PropertyName == nameof(_viewModel.CompletedActivitiesCount) ||
                e.PropertyName == nameof(_viewModel.TotalActivitiesCount))
            {
                UpdateView();
                if (e.PropertyName == nameof(_viewModel.IsCompleted))
                {
                    UpdateStartQuestButton();
                }
            }
            else if (e.PropertyName == nameof(_viewModel.ErrorDetail))
            {
                UpdateApiErrorState();
            }
            else if (e.PropertyName == nameof(_viewModel.IsCurrentQuest))
            {
                UpdateStartQuestButton();
                RebuildActivities();
            }
            else if (e.PropertyName == nameof(_viewModel.IsStartingQuest))
            {
                UpdateStartQuestButton();
            }
            else if (e.PropertyName == nameof(_viewModel.EarnedReward))
            {
                if (_viewModel.EarnedReward != null)
                {
                    RewardCelebrationDialog.Show(_viewModel.EarnedReward, "@UI:QUEST_REWARD_TITLE", contextSubtitle: _viewModel.QuestTitle);
                }
            }
        }

        private void UpdateView()
        {
            if (_viewModel == null) return;

            // 1. Title at the top
            if (_questTitle != null)
            {
                _questTitle.text = _viewModel.QuestTitle ?? string.Empty;
            }

            // 2. Banner hero image below title
            if (_imageDimensionBanner != null && _bannerService != null && !string.IsNullOrEmpty(_viewModel.DimensionCode))
            {
                _ = _bannerService.BindDimensionBanner(_imageDimensionBanner, _viewModel.DimensionCode);
            }

            // 3. Extended description below banner
            if (_questDescription != null)
            {
                _questDescription.text = ReadableText.Paragraph(_viewModel.QuestDescription);
            }

            // 4. Update start quest button state
            UpdateStartQuestButton();

            // 5. Progress, to-do list and completed path
            RebuildActivities();
        }

        private void RebuildActivities()
        {
            if (_activitiesContainer == null || _todoContainer == null)
            {
                return;
            }
            _progressAnimator.Stop();
            _activitiesContainer.Clear();
            _todoContainer.Clear();

            IReadOnlyList<QuestActivityDisplayItem> activities = _viewModel?.Activities;
            int total = activities?.Count ?? 0;
            List<QuestActivityDisplayItem> completed = activities?
                .Where(act => act != null && act.IsCompleted)
                .OrderBy(act => act.CompletedOrder)
                .ThenBy(act => act.StepIndex)
                .ToList() ?? new List<QuestActivityDisplayItem>();

            // A quest that hasn't started only lists what it has
            bool showProgress = total > 0 && (_viewModel.IsCurrentQuest || completed.Count > 0);
            _progressBox?.EnableInClassList("hidden", !showProgress);
            if (showProgress)
            {
                ShowProgress(completed.Count, total);
            }

            if (completed.Count > 0)
            {
                _activitiesContainer.Add(FMQuestAgenda.Label(Localize("QUIZ_STATUS_COMPLETED"), "fm-quest-agenda__heading", TextSize.S));
            }
            for (int i = 0; i < completed.Count; i++)
            {
                _activitiesContainer.Add(CompletedRow(completed[i], i > 0 ? completed[i - 1] : null, i < completed.Count - 1 ? completed[i + 1] : null));
            }
            AnimateNew(completed, total);

            IReadOnlyList<QuestTodoRow> todo = QuestDetailTodo.For(activities);
            if (todo.Count == 0)
            {
                return;
            }
            string heading = _viewModel.IsCurrentQuest ? Localize("HOME_QUEST_NEXT") : Localize("QUEST_ACTIVITIES_COUNT", total - completed.Count);
            _todoContainer.Add(FMQuestAgenda.Label(heading, "fm-quest-agenda__heading", TextSize.S));
            foreach (QuestTodoRow row in todo)
            {
                _todoContainer.Add(TodoRow(row));
            }
        }

        private void ShowProgress(float completed, int total)
        {
            if (_progressBar != null)
            {
                _progressBar.value = completed / total;
            }
            if (_progressText != null)
            {
                _progressText.text = Localize("KNOWLEDGE_BAR_COMPLETED", Mathf.FloorToInt(completed), total);
            }
        }

        /// <summary>Back from completing something: the bar grows, and the new circles fill up and join the path.</summary>
        private void AnimateNew(List<QuestActivityDisplayItem> completed, int total)
        {
            List<QuestActivityDisplayItem> added = completed.Where(act => act.IsNew).ToList();
            if (added.Count == 0)
            {
                return;
            }

            // The rows of the container, without its heading
            List<VisualElement> rows = _activitiesContainer.Query(className: "fm-quest-timeline-row").ToList();
            List<Action> reveals = added.Select<QuestActivityDisplayItem, Action>(act => () => Reveal(rows, completed.IndexOf(act))).ToList();
            _progressAnimator.Play(completed.Count - added.Count, reveals, count => ShowProgress(count, total), () =>
            {
                foreach (QuestActivityDisplayItem act in added)
                {
                    act.IsNew = false;
                }
            });
        }

        private static void Reveal(List<VisualElement> rows, int index)
        {
            VisualElement row = rows[index];
            row.RemoveFromClassList("fm-quest-timeline-row--new");
            row.AddToClassList("fm-quest-timeline-row--pop");
            row.schedule.Execute(() => row.RemoveFromClassList("fm-quest-timeline-row--pop")).StartingIn(PopMs);

            // A line joins two circles: it shows once both are filled
            JoinIfFilled(rows, index - 1);
            JoinIfFilled(rows, index);
        }

        private static void JoinIfFilled(List<VisualElement> rows, int upper)
        {
            if (upper < 0 || upper + 1 >= rows.Count ||
                rows[upper].ClassListContains("fm-quest-timeline-row--new") ||
                rows[upper + 1].ClassListContains("fm-quest-timeline-row--new"))
            {
                return;
            }
            rows[upper].Q(className: "fm-quest-timeline-line-bottom")?.RemoveFromClassList("fm-quest-timeline-line--loose");
            rows[upper + 1].Q(className: "fm-quest-timeline-line-top")?.RemoveFromClassList("fm-quest-timeline-line--loose");
        }

        /// <summary>A step of the path already walked, joined to its neighbours (null at the ends).</summary>
        private VisualElement CompletedRow(QuestActivityDisplayItem act, QuestActivityDisplayItem previous, QuestActivityDisplayItem next)
        {
            var row = new VisualElement();
            row.AddToClassList("fm-quest-timeline-row");
            row.EnableInClassList("fm-quest-timeline-row--new", act.IsNew);

            var track = new VisualElement { pickingMode = PickingMode.Ignore };
            track.AddToClassList("fm-quest-timeline-track");
            if (previous != null)
            {
                VisualElement line = TrackPart("fm-quest-timeline-line-top");
                line.EnableInClassList("fm-quest-timeline-line--loose", act.IsNew || previous.IsNew);
                track.Add(line);
            }
            if (next != null)
            {
                VisualElement line = TrackPart("fm-quest-timeline-line-bottom");
                line.EnableInClassList("fm-quest-timeline-line--loose", act.IsNew || next.IsNew);
                track.Add(line);
            }
            track.Add(TrackPart("fm-quest-timeline-node"));
            var icon = new Icon { iconName = FMQuestAgenda.IconOf(act.Item?.contentType ?? string.Empty), pickingMode = PickingMode.Ignore };
            icon.AddToClassList("fm-quest-timeline-icon");
            track.Add(icon);
            row.Add(track);

            var label = new Unity.AppUI.UI.Text { text = act.DisplayTitle, pickingMode = PickingMode.Ignore };
            label.AddToClassList("fm-quest-timeline-label");
            row.Add(label);

            MakePressable(row, act, null);
            return row;
        }

        private static VisualElement TrackPart(string className)
        {
            var part = new VisualElement { pickingMode = PickingMode.Ignore };
            part.AddToClassList(className);
            return part;
        }

        /// <summary>A loose circle to fill, as big as the completed ones: an activity with its state, or a type with how many are left.</summary>
        private VisualElement TodoRow(QuestTodoRow todo)
        {
            QuestActivityDisplayItem act = todo.Activity;
            var row = new VisualElement();
            row.AddToClassList("fm-quest-agenda__row");

            VisualElement circle = TrackPart("fm-quest-detail-circle");
            circle.EnableInClassList("fm-quest-detail-circle--failed", act.IsFailed);
            var typeIcon = new Icon { iconName = FMQuestAgenda.IconOf(act.Item.contentType ?? string.Empty), pickingMode = PickingMode.Ignore };
            typeIcon.AddToClassList("fm-quest-detail-circle__icon");
            circle.Add(typeIcon);
            row.Add(circle);

            VisualElement texts = TrackPart("fm-quest-agenda__texts");
            string title = todo.Count.HasValue ? Localize(GroupKeyOf(act.Item.contentType)) : act.DisplayTitle;
            texts.Add(FMQuestAgenda.Label(title, "fm-quest-agenda__title", TextSize.M));
            if (act.MissionFraction.HasValue)
            {
                var bar = new LinearProgress { variant = Progress.Variant.Determinate, value = act.MissionFraction.Value, pickingMode = PickingMode.Ignore };
                bar.AddToClassList("appui-progress--rounded-corners");
                bar.AddToClassList("fm-quest-agenda__bar");
                texts.Add(bar);
            }
            if (act.ScheduleDay.HasValue)
            {
                Unity.AppUI.UI.Text day = FMQuestAgenda.Label(FMQuestAgenda.DayText(act.ScheduleDay.Value), "fm-quest-agenda__meta", TextSize.S);
                day.EnableInClassList("fm-quest-agenda__meta--last", act.ScheduleDay == MissionDeadlines.WindowDays);
                texts.Add(day);
            }
            if (act.IsFailed)
            {
                texts.Add(FMQuestAgenda.Label(Localize(_viewModel.IsCurrentQuest ? "HOME_QUEST_TRY_AGAIN" : "MISSION_STATUS_FAILED"), "fm-quest-agenda__meta", TextSize.S));
            }
            row.Add(texts);

            if (todo.Count.HasValue)
            {
                row.Add(FMQuestAgenda.Label(todo.Count.Value.ToString(), "fm-quest-detail-count", TextSize.M));
            }

            IconButton startButton = null;
            if (act.CanStart)
            {
                startButton = new IconButton { icon = "play", quiet = true, size = Size.L };
                startButton.AddToClassList("fm-quest-timeline-start");
                startButton.tooltip = Localize("MISSION_START_A11Y", act.DisplayTitle);
                startButton.clicked += () =>
                {
                    _audioService?.PlaySfx(SfxType.PositiveButton);
                    StartFromTimeline(act);
                };
                row.Add(startButton);
            }

            bool pressable = MakePressable(row, act, startButton);
            row.EnableInClassList("fm-quest-detail-row--static", !pressable);
            if (pressable && startButton == null)
            {
                row.Add(FMQuestAgenda.RowIcon("caret-right"));
            }
            return row;
        }

        private static string GroupKeyOf(string contentType) =>
            string.Equals(contentType, QuestContentType.Quiz, StringComparison.OrdinalIgnoreCase) ? "NAV_QUIZZES" : "NAV_FOOD_FACTS";

        /// <summary>Opens the activity on press; false when it can't be opened (only the active quest's ones can).</summary>
        private bool MakePressable(VisualElement row, QuestActivityDisplayItem act, IconButton startButton)
        {
            string type = act.Item?.contentType ?? string.Empty;
            bool hasScreen = string.Equals(type, QuestContentType.Quiz, StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(type, QuestContentType.FoodFact, StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(type, QuestContentType.Mission, StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(type, QuestContentType.Challenge, StringComparison.OrdinalIgnoreCase);
            if (!hasScreen || !_viewModel.IsCurrentQuest)
            {
                return false;
            }

            row.RegisterCallback<ClickEvent>(evt =>
            {
                // The start button only starts the mission. Stopping its ClickEvent isn't enough: UI Toolkit sends
                // the row a second one of its own, and the detail opened behind the confirmation
                if (startButton != null && startButton.worldBound.Contains(evt.position))
                {
                    return;
                }
                _audioService?.PlaySfx(SfxType.PositiveButton);
                _viewModel?.OpenActivity(act);
            });
            return true;
        }

        private static string Localize(string key, params object[] args) => LocalizationSettings.StringDatabase.GetLocalizedString("UI", key, args);

        private async void StartFromTimeline(QuestActivityDisplayItem activity)
        {
            try
            {
                string code = activity.MissionCode;
                // A tap on a small icon starts a 7-day window: confirm it (M.B1.3's question already asks)
                if (!MissionInputs.AsksPreviousMeatMeals(code) && !await MissionInputsDialog.ConfirmStartAsync(activity.Title))
                {
                    return;
                }
                MissionInputsAnswer answer = await MissionInputsDialog.AskAsync(
                    code,
                    () => _inputsService != null ? _inputsService.SuggestPreviousMeatMealsAsync() : Task.FromResult(0),
                    "MISSION_START");
                if (!answer.Proceed || _viewModel == null)
                {
                    return;
                }
                if (MissionInputs.SetsMeatFreeGoal(await _viewModel.StartMissionAsync(activity, answer.PreviousMeatMeals)))
                {
                    await MissionInputsDialog.ShowMeatFreeGoalAsync();
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"[QuestDetailScreen] StartFromTimeline error: {ex.Message}");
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

        private void UpdateStartQuestButton()
        {
            if (_btnStartQuest == null || _viewModel == null) return;

            _activeTag?.EnableInClassList("hidden", !_viewModel.IsCurrentQuest);
            // Nothing to start in the active quest, in a completed one, nor while it loads
            _btnStartQuest.EnableInClassList("hidden", !_viewModel.CanStartQuest);
            _btnStartQuest.title = Localize("START_QUEST");
            _btnStartQuest.SetEnabled(!_viewModel.IsStartingQuest);
        }

        private void ShowChangeQuestConfirmation()
        {
            string message = LocalizationSettings.StringDatabase?.GetLocalizedString("UI", "QUEST_CHANGE_CONFIRM_MSG");
            string confirmLabel = LocalizationSettings.StringDatabase?.GetLocalizedString("UI", "QUEST_CHANGE_CONFIRM_BTN");
            string cancelLabel = LocalizationSettings.StringDatabase?.GetLocalizedString("UI", "QUEST_CHANGE_CANCEL_BTN");


            NutriMessageDialog.Show(
                message: message,
                actions: new[]
                {
                    new FMDialogAction(confirmLabel, async () =>
                    {
                        _audioService?.PlaySfx(SfxType.PositiveButton);
                        if (_viewModel != null)
                        {
                            await _viewModel.StartQuestAsync();
                        }
                    }, ButtonVariant.Accent),
                    new FMDialogAction(cancelLabel, () =>
                    {
                        _audioService?.PlaySfx(SfxType.NegativeButton);
                    }, ButtonVariant.Default)
                }
            );
        }
    }
}
