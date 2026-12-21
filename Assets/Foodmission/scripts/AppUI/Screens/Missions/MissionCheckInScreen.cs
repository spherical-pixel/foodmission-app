using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;

using Unity.AppUI.MVVM;
using Unity.AppUI.Navigation;
using Unity.AppUI.UI;

using UnityEngine;
using UnityEngine.Accessibility;
using UnityEngine.Localization.Settings;
using UnityEngine.Scripting;
using UnityEngine.UIElements;

using eu.foodmission.platform.Components;

namespace eu.foodmission.platform
{
    [Preserve]
    public class MissionCheckInScreen : StepFlowScreenBase<MissionCheckInViewModel>
    {
        protected override int StepCount => _viewModel != null && _viewModel.StepCount > 0 ? _viewModel.StepCount : 1;
        protected override string NextButtonLabel => _viewModel != null && _viewModel.KindOf(_viewModel.CurrentStepIndex) == CheckInStepKind.CatchUp
            ? "@UI:MISSION_CHECKIN_CATCH_UP" : "@UI:TXT_NEXT";
        protected override string PreviousButtonLabel => "@UI:TXT_BACK";
        // Nothing marked: the last button only closes
        protected override string CompleteButtonLabel => _viewModel != null && _viewModel.IsSummaryEmpty ? "@UI:MISSION_CHECKIN_CLOSE" : "@UI:MISSION_REPORT_SEND";
        protected override bool ShowCloseButton => true;

        private Text _bubbleText;
        private VisualElement _bubbleCard;
        private readonly Dictionary<int, VisualElement> _bodies = new Dictionary<int, VisualElement>();
        private readonly Dictionary<int, VisualElement> _cards = new Dictionary<int, VisualElement>();
        private const string MissingClass = "fm-checkin-missing";
        private SwipeView _swipeView;
        private const float StepPadding = 64f;
        private readonly Dictionary<int, List<(VisualElement Cell, CheckInStripDay Day)>> _strips =
            new Dictionary<int, List<(VisualElement Cell, CheckInStripDay Day)>>();
        private readonly List<AccessibilityNode> _stripNodes = new List<AccessibilityNode>();

        private static string L(string key) => LocalizationSettings.StringDatabase.GetLocalizedString("UI", key);

        private static string LF(string key, params object[] args) => LocalizationSettings.StringDatabase.GetLocalizedString("UI", key, args);

        private static IFormatProvider Formatter => LocalizationSettings.SelectedLocale?.Formatter ?? CultureInfo.CurrentCulture;

        public MissionCheckInScreen()
        {
            // The page scrolls as a whole; the SwipeView grows to the current step when it doesn't fit (FitSwipeViewToStep)
            _swipeView = contentContainer.Q<SwipeView>("step-swipeview");
            _swipeView?.AddToClassList("fm-mission-report-swipeview");
            contentContainer.Q<ScrollView>("step-body-scroll")?.AddToClassList("fm-mission-report-scroll");
        }

        /// <summary>A failed load leaves nothing to answer: OK goes back instead of leaving an empty screen.</summary>
        protected override Action OnApiErrorDismissed()
        {
            if (_viewModel == null || !_viewModel.LoadFailed)
            {
                return null;
            }
            NavController navController = _navController;
            return () => navController?.PopBackStack();
        }

        public override async void OnEnter(NavController controller, NavDestination destination, Argument[] args)
        {
            base.OnEnter(controller, destination, args);
            MissionCheckInViewModel viewModel = _viewModel;
            if (viewModel == null)
            {
                return;
            }

            await viewModel.LoadAsync();
            // The user may have gone back while the plan was loading
            if (_viewModel != viewModel || panel == null)
            {
                return;
            }
            if (viewModel.IsUpToDate)
            {
                NavController navController = _navController;
                var actions = new List<FMDialogAction>();
                if (viewModel.CanChangeAnswers)
                {
                    actions.Add(new FMDialogAction("@UI:MISSION_CHECKIN_CHANGE_ANSWERS", OpenAnswers));
                }
                actions.Add(new FMDialogAction("@UI:MISSION_REPORT_CLOSE", () => navController?.PopBackStack(), ButtonVariant.Accent));
                NutriMessageDialog.Show(UpToDateMessage(viewModel.Plan), actions.ToArray());
                return;
            }
            OnStepChanged(_viewModel.CurrentStepIndex);
        }

        private void OpenAnswers()
        {
            if (_viewModel == null)
            {
                return;
            }
            _viewModel.OpenAnswers();
            // The step index may not change: bubble, height and accessibility nodes still need the page
            OnStepChanged(_viewModel.CurrentStepIndex);
        }

        /// <summary>Up to date; today's lost questions say why, and secured missions say when they will be completed.</summary>
        private static string UpToDateMessage(CheckInPlan plan)
        {
            string message = L("MISSION_CHECKIN_UP_TO_DATE");
            foreach (CheckInDayQuestion lost in plan.MealDays.Where(d => d.Day == plan.Today).SelectMany(d => d.DayQuestions).Where(q => q.IsLost))
            {
                message += "\n\n" + lost.MissionTitle + " · " + L("MISSION_REPORT_DAY_TODAY") + "\n" + L(MealStepHints.ForLostDay(lost.Step.PromptKey));
            }
            foreach (CheckInMissionRef mission in plan.Secured.Where(m => m.StartLocal.HasValue))
            {
                message += "\n\n" + LF("MISSION_SECURED_CHECKIN", mission.Title, CompletionDay(mission.StartLocal.Value));
            }
            return message;
        }

        /// <summary>Day the backend resolves a mission started at <paramref name="startLocal"/> (its window end).</summary>
        public static string CompletionDay(DateTime startLocal) =>
            DayFormat.Long(MissionDeadlines.DeadlineLocal(startLocal), Formatter);

        protected override void OnCloseRequested()
        {
            NavController navController = _navController;
            Leave(() => navController?.PopBackStack());
        }

        /// <summary>Leaves the check-in, asking first when there are answers that would be lost: coming back starts it again.</summary>
        private void Leave(Action navigate)
        {
            if (_viewModel == null || _viewModel.IsSubmitting)
            {
                return;
            }
            if (!_viewModel.HasUnsentAnswers)
            {
                ResetNutriToIdle();
                navigate();
                return;
            }
            string messageKey = _viewModel.HasPartialSend ? "MISSION_CHECKIN_CLOSE_PARTIAL_MESSAGE" : "MISSION_CHECKIN_CLOSE_MESSAGE";
            FMDialog.ShowConfirm(this, L("MISSION_CHECKIN_CLOSE_TITLE"), L(messageKey),
                () =>
                {
                    ResetNutriToIdle();
                    navigate();
                },
                semantic: AlertSemantic.Destructive,
                confirmLabel: "@UI:MISSION_CHECKIN_CLOSE_CONFIRM");
        }

        protected override void OnViewModelBound()
        {
            base.OnViewModelBound();
            TrackLoadingOverlay(() => _viewModel.IsLoading || _viewModel.IsSubmitting || _viewModel.IsLoadingInfo,
                nameof(MissionCheckInViewModel.IsLoading), nameof(MissionCheckInViewModel.IsSubmitting), nameof(MissionCheckInViewModel.IsLoadingInfo));
            if (_viewModel != null)
            {
                _viewModel.PropertyChanged += OnViewModelPropertyChanged;
                _viewModel.CheckInCompleted += OnCheckInCompleted;
                _viewModel.CheckInDismissed += OnCheckInDismissed;
                _viewModel.AnswerMissing += OnAnswerMissing;
                _viewModel.MissionInfoReady += OnMissionInfoReady;
            }
        }

        protected override void OnViewModelUnbinding()
        {
            if (_viewModel != null)
            {
                _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
                _viewModel.CheckInCompleted -= OnCheckInCompleted;
                _viewModel.CheckInDismissed -= OnCheckInDismissed;
                _viewModel.AnswerMissing -= OnAnswerMissing;
                _viewModel.MissionInfoReady -= OnMissionInfoReady;
            }
            _bodies.Clear();
            _cards.Clear();
            _strips.Clear();
            base.OnViewModelUnbinding();
        }

        private void OnViewModelPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(MissionCheckInViewModel.NutriPromptKey))
            {
                UpdateBubble();
            }
        }

        protected override void SetupCompanionSlot(VisualElement slot)
        {
            // Same guide layout as OnboardingSurveyScreen
            var container = new VisualElement();
            var nutri = new FMNutriView();
            nutri.AddToClassList("fm-step-flow__guide-nutri");
            nutri.AddToClassList("fm-mission-report-nutri");
            container.Add(nutri);

            var card = new ExVisualElement();
            _bubbleCard = card;
            card.AddToClassList("box-background");
            card.AddToClassList("fm-shadow-wrapper");
            card.AddToClassList("fm-step-flow__guide-card");
            _bubbleText = new Text { text = string.Empty, primary = false };
            _bubbleText.AddToClassList("fm-mission-report-bubble");
            card.Add(_bubbleText);
            container.Add(card);
            slot.Add(container);
        }

        protected override void OnStepChanged(int stepIndex)
        {
            base.OnStepChanged(stepIndex);
            UpdateBubble();
            FitSwipeViewToStep(stepIndex);
            if (_viewModel != null && _viewModel.KindOf(stepIndex) == CheckInStepKind.Summary)
            {
                RenderSummary(stepIndex);
            }
            RefreshStripNodes();
            TriggerNutriSpeech();
        }

        private void UpdateBubble()
        {
            if (_bubbleText == null || _viewModel == null || string.IsNullOrEmpty(_viewModel.NutriPromptKey))
            {
                return;
            }

            int step = _viewModel.CurrentStepIndex;
            string message = _viewModel.KindOf(step) switch
            {
                CheckInStepKind.MealDay => LF(_viewModel.NutriPromptKey, DayLabel(_viewModel.Plan.MealDays[_viewModel.ItemIndexOf(step)].Day,
                    capitalize: L(_viewModel.NutriPromptKey).StartsWith("{0}", StringComparison.Ordinal))),
                CheckInStepKind.CatchUp => LF(_viewModel.NutriPromptKey, _viewModel.PastDaysLeft),
                _ => L(_viewModel.NutriPromptKey)
            };
            if (_bubbleText.text == message && _bubbleCard != null && _bubbleCard.ClassListContains("fm-step-flow__guide-card--visible"))
            {
                return;
            }

            // The guide card starts transparent (StepFlowScreen.uss): fade out, swap the text, fade in (as OnboardingSurveyScreen)
            _bubbleCard?.RemoveFromClassList("fm-step-flow__guide-card--visible");
            _bubbleCard?.AddToClassList("fm-step-flow__guide-card--exit");
            _bubbleText.schedule.Execute(() =>
            {
                _bubbleText.text = message;
                _bubbleCard?.RemoveFromClassList("fm-step-flow__guide-card--exit");
                _bubbleCard?.AddToClassList("fm-step-flow__guide-card--visible");
            }).StartingIn(150);
        }

        protected override VisualElement CreateStepContent(int stepIndex)
        {
            var root = new VisualElement();
            root.AddToClassList("fm-mission-report-step");
            // The card keeps the hint readable on any theme; RenderStep only clears the inner body
            var card = new VisualElement();
            card.AddToClassList("fm-mission-report-body");
            root.Add(card);
            _cards[stepIndex] = card;
            // SwipeView items share one fixed height: grow the SwipeView to the current step so the page scrolls instead
            card.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                if (_viewModel != null && _viewModel.CurrentStepIndex == stepIndex)
                {
                    FitSwipeViewToStep(stepIndex);
                }
            });
            var body = new VisualElement();
            card.Add(body);
            _bodies[stepIndex] = body;

            if (_viewModel != null && stepIndex < _viewModel.SummaryStepIndex)
            {
                RenderStep(stepIndex);
            }
            return root;
        }

        // ── Step rendering ────────────────────────────────────

        private void FitSwipeViewToStep(int stepIndex)
        {
            if (_swipeView == null || !_cards.TryGetValue(stepIndex, out VisualElement card) || float.IsNaN(card.layout.height))
            {
                return;
            }
            // Only grow when the step doesn't fit: a fixed minimum left empty scrollable space under short steps
            _swipeView.style.minHeight = card.layout.height + StepPadding;
        }

        /// <summary>Re-renders on the next frame: rebuilding the step inside a chip's click handler would destroy the clicked button.</summary>
        private void RenderStepLater(int stepIndex)
        {
            schedule.Execute(() => RenderStep(stepIndex));
        }

        private void RenderStep(int stepIndex)
        {
            if (!_bodies.TryGetValue(stepIndex, out VisualElement body) || _viewModel == null)
            {
                return;
            }

            body.Clear();
            int index = _viewModel.ItemIndexOf(stepIndex);
            switch (_viewModel.KindOf(stepIndex))
            {
                case CheckInStepKind.MealDay:
                    RenderMealDay(stepIndex, _viewModel.Plan.MealDays[index], _viewModel.Answers.MealDays[index], body);
                    break;
                case CheckInStepKind.MissionStep:
                    RenderMissionStep(stepIndex, _viewModel.Plan.MissionSteps[index], _viewModel.Answers.MissionSteps[index], Section(body));
                    break;
                case CheckInStepKind.CatchUp:
                    RenderCatchUp(stepIndex, body);
                    break;
            }
        }

        /// <summary>Re-renders every day card on the next frame: an answer can hide a question on later days, and changes the strip.</summary>
        private void RenderDayCardsLater()
        {
            schedule.Execute(() =>
            {
                for (int step = 0; _viewModel != null && step < _viewModel.Plan.StepCount; step++)
                {
                    if (_viewModel.KindOf(step) == CheckInStepKind.MealDay || _viewModel.KindOf(step) == CheckInStepKind.CatchUp)
                    {
                        RenderStep(step);
                    }
                }
                RefreshStripNodes();
            });
        }

        /// <summary>The question is in Nutri's bubble and "Catch up" is the Next button: the card only holds the way out.</summary>
        private void RenderCatchUp(int stepIndex, VisualElement body)
        {
            RenderStrip(stepIndex, null, body);
            var row = new VisualElement();
            row.AddToClassList("fm-mission-report-row");
            row.AddToClassList("fm-mission-report-row--wide");
            row.Add(Chip(L("MISSION_NUDGE_NOT_NOW"), false, SkipCatchUp));
            body.Add(row);
        }

        private async void SkipCatchUp()
        {
            try
            {
                if (_viewModel != null)
                {
                    await _viewModel.SkipCatchUpAsync();
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"[MissionCheckInScreen] Skip catch-up failed: {ex.Message}");
            }
        }

        // ── Day strip (spec 2026-12-10 §5.2) ──────────────────

        private void RenderStrip(int stepIndex, DateTime? current, VisualElement body)
        {
            var strip = new VisualElement();
            strip.AddToClassList("fm-checkin-strip");
            var cells = new List<(VisualElement Cell, CheckInStripDay Day)>();
            foreach (CheckInStripDay day in CheckInDayStrip.For(_viewModel.Plan, _viewModel.IsDayAnswered, current))
            {
                DateTime captured = day.Day;
                VisualElement cell = DayCell(day.Day, day.Status == CheckInStripStatus.Done, day.CanOpen && !day.IsCurrent ? () => GoToDay(captured) : (Action)null);
                cell.EnableInClassList("fm-checkin-strip__day--open", day.Status == CheckInStripStatus.Open);
                cell.EnableInClassList("fm-checkin-strip__day--outside", day.Status == CheckInStripStatus.Outside);
                cell.EnableInClassList("fm-checkin-strip__day--current", day.IsCurrent);
                strip.Add(cell);
                cells.Add((cell, day));
            }
            _strips[stepIndex] = cells;
            body.Add(strip);
        }

        /// <summary>Weekday initial over a circle with the day number, or a check when done.</summary>
        private VisualElement DayCell(DateTime day, bool done, Action onClick)
        {
            var cell = new VisualElement();
            cell.AddToClassList("fm-checkin-strip__day");
            cell.EnableInClassList("fm-checkin-strip__day--done", done);
            cell.EnableInClassList("fm-checkin-strip__day--today", day.Date == _viewModel.Plan.Today);
            var initial = new Text { text = DayFormat.Capitalize(DayFormat.Short(day, Formatter), Formatter).Substring(0, 1) };
            initial.AddToClassList("fm-checkin-strip__initial");
            cell.Add(initial);

            var mark = new VisualElement();
            mark.AddToClassList("fm-checkin-strip__mark");
            if (done)
            {
                // The UI font has no "✓" glyph
                mark.Add(new Icon { iconName = "check", size = IconSize.M });
            }
            else
            {
                var number = new Text { text = day.Day.ToString(CultureInfo.InvariantCulture) };
                number.AddToClassList("fm-checkin-strip__number");
                mark.Add(number);
            }
            cell.Add(mark);
            if (onClick != null)
            {
                cell.AddManipulator(new Pressable(onClick));
            }
            return cell;
        }

        private async void GoToDay(DateTime day)
        {
            try
            {
                if (_viewModel != null)
                {
                    await _viewModel.GoToDayAsync(day);
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"[MissionCheckInScreen] Opening a day failed: {ex.Message}");
            }
        }

        protected override void SetupAccessibilityNodes()
        {
            base.SetupAccessibilityNodes();
            RefreshStripNodes();
        }

        protected override void TeardownAccessibilityNodes()
        {
            ClearStripNodes();
            base.TeardownAccessibilityNodes();
        }

        private void ClearStripNodes()
        {
            foreach (AccessibilityNode node in _stripNodes)
            {
                _accessibilityHierarchy?.RemoveNode(node);
            }
            _stripNodes.Clear();
        }

        /// <summary>Nodes of the current step's strip: its cells are rebuilt with every answer.</summary>
        private void RefreshStripNodes()
        {
            ClearStripNodes();
            if (_accessibilityHierarchy == null || _viewModel == null || !_strips.TryGetValue(_viewModel.CurrentStepIndex, out var cells))
            {
                return;
            }

            foreach (var (cell, day) in cells.Where(c => c.Day.Status != CheckInStripStatus.Outside))
            {
                string status = L(day.Status == CheckInStripStatus.Done ? "ONBOARDING_PROGRESS_STATE_DONE" : "ONBOARDING_PROGRESS_STATE_PENDING");
                AccessibilityNode node = _accessibilityHierarchy.AddNode($"{DayLabel(day.Day, capitalize: true)}, {status}");
                node.role = AccessibilityRole.Button;
                node.state = day.IsCurrent ? AccessibilityState.Selected : day.CanOpen ? AccessibilityState.None : AccessibilityState.Disabled;
                node.frameGetter = () =>
                {
                    if (cell.panel == null)
                    {
                        return Rect.zero;
                    }
                    Rect rect = cell.worldBound;
                    float scale = cell.panel.scaledPixelsPerPoint;
                    return new Rect(rect.position * scale, rect.size * scale);
                };
                node.invoked += () =>
                {
                    if (!day.CanOpen || day.IsCurrent)
                    {
                        return false;
                    }
                    GoToDay(day.Day);
                    return true;
                };
                _stripNodes.Add(node);
            }
        }

        // ── Day page: yes/no and meat, counters, swaps, per meal ──

        private void RenderMealDay(int stepIndex, CheckInMealDay day, CheckInMealDayAnswer answer, VisualElement body)
        {
            RenderStrip(stepIndex, day.Day, body);

            IReadOnlyList<CheckInDayQuestion> dayQuestions = _viewModel.VisibleDayQuestions(stepIndex);
            IReadOnlyList<CheckInDayQuestion> missing = _viewModel.MissingRequired(stepIndex);
            // Missions asking the same thing are one question
            foreach (IGrouping<string, CheckInDayQuestion> sameQuestion in dayQuestions.GroupBy(q => q.Step.PromptKey))
            {
                RenderDayQuestion(stepIndex, sameQuestion.ToList(), answer, sameQuestion.Any(missing.Contains), Section(body));
            }

            IReadOnlyList<CheckInCounter> counters = _viewModel.VisibleCounters(stepIndex);
            RenderCounters(stepIndex, counters, answer, body);

            IReadOnlyList<CheckInSwapOption> swapOptions = _viewModel.VisibleSwapOptions(stepIndex);
            if (swapOptions.Count > 0)
            {
                RenderSwapQuestion(stepIndex, day.SwapQuestion, answer, swapOptions, Section(body));
            }

            if (!day.AsksMeals)
            {
                // Earlier answers covered what this day was asked for
                if (dayQuestions.Count == 0 && swapOptions.Count == 0 && counters.Count == 0)
                {
                    var nothingLeft = new Text { text = L("MISSION_CHECKIN_DAY_NOTHING_LEFT") };
                    nothingLeft.AddToClassList("fm-mission-report-meal-hint");
                    body.Add(nothingLeft);
                }
                return;
            }
            RenderMeals(stepIndex, day, answer, Section(body));
        }

        /// <summary>One full-width row per meal; a marked one unfolds what it had right under it.</summary>
        private void RenderMeals(int stepIndex, CheckInMealDay day, CheckInMealDayAnswer answer, VisualElement section)
        {
            AddMissionHeader(section, day.MealMissions.Select(m => (m.Code, m.Title)));
            // Once per day, not under every meal: says what to look for before a meal is picked
            foreach (string dayHintKey in day.HintKeys)
            {
                section.Add(Line(L(dayHintKey), "fm-mission-report-meal-hint"));
            }

            foreach (string mealType in CheckInMealTypes.All)
            {
                // Logged before, here or in the meal log: what it had is only read
                CheckInDoneMeal done = day.DoneMeals.FirstOrDefault(m => m.MealType == mealType);
                if (done != null)
                {
                    section.Add(MealChip(LockedChip(L("TYPE_" + mealType))));
                    if (done.Marked.Count > 0)
                    {
                        MealDetails(section).Add(Line(string.Join(", ", done.Marked.Select(q => L(q.LabelKey))), "fm-checkin-meal__done"));
                    }
                }
                foreach (CheckInIncompleteMeal incomplete in day.IncompleteMeals.Where(m => m.Meal.TypeOfMeal == mealType))
                {
                    RenderIncompleteMeal(stepIndex, incomplete, answer, section);
                }
                if (!day.OpenMealTypes.Contains(mealType))
                {
                    continue;
                }

                string mealCaptured = mealType;
                bool isChosen = answer.Meals.TryGetValue(mealType, out HashSet<string> checkedEvents);
                FMButton chip = MealChip(Chip(L("TYPE_" + mealType), isChosen, () =>
                {
                    _viewModel.ToggleMeal(stepIndex, mealCaptured);
                    RenderDayCardsLater();
                }));
                if (!isChosen)
                {
                    section.Add(chip);
                    continue;
                }

                bool isCollapsed = _viewModel.IsMealCollapsed(stepIndex, mealType);
                section.Add(FoldableMealRow(chip, isCollapsed, () =>
                {
                    _viewModel.ToggleMealCollapsed(stepIndex, mealCaptured);
                    RenderDayCardsLater();
                }));
                VisualElement details = MealDetails(section);
                bool isMeatMissing = CheckInBuilder.IsMeatUnanswered(day, mealType, checkedEvents);
                string hintKey = isMeatMissing ? "MISSION_CHECKIN_MEAL_MEAT_HINT"
                    : !CheckInBuilder.CanSendMeal(day, mealType, checkedEvents) ? "MISSION_CHECKIN_MEAL_EMPTY_HINT"
                    : null;
                if (isCollapsed)
                {
                    details.Add(hintKey != null
                        ? MissingHint(stepIndex, hintKey, isMeatMissing)
                        : Line(string.Join(", ", CheckInBuilder.MealEvents(day, mealType, checkedEvents)
                            .Select(MealFlagLabels.KeyFor).Where(k => k != null).Select(k => L(k))), "fm-checkin-meal__done"));
                    continue;
                }

                foreach (CheckInMealQuestion question in day.QuestionsFor(mealType))
                {
                    string eventCaptured = question.EventType;
                    details.Add(MealChip(Chip(L(question.LabelKey), checkedEvents.Contains(question.EventType), () =>
                    {
                        _viewModel.ToggleMealEvent(stepIndex, mealCaptured, eventCaptured);
                        RenderDayCardsLater();
                    })));
                }
                if (hintKey != null)
                {
                    details.Add(MissingHint(stepIndex, hintKey, isMeatMissing));
                }
            }
        }

        /// <summary>A logged meal a mission can't count yet: what it has is locked, the rest can be added.</summary>
        private void RenderIncompleteMeal(int stepIndex, CheckInIncompleteMeal incomplete, CheckInMealDayAnswer answer, VisualElement section)
        {
            string mealLogId = incomplete.Meal.Id;
            section.Add(MealChip(LockedChip(L("TYPE_" + incomplete.Meal.TypeOfMeal))));
            VisualElement details = MealDetails(section);
            foreach (CheckInMealQuestion question in incomplete.Recorded)
            {
                details.Add(MealChip(LockedChip(L(question.LabelKey))));
            }
            IReadOnlyList<string> told = incomplete.Told(answer);
            foreach (CheckInMealQuestion question in incomplete.Missing)
            {
                string eventCaptured = question.EventType;
                details.Add(MealChip(Chip(L(question.LabelKey), told.Contains(question.EventType), () =>
                {
                    _viewModel.ToggleLoggedMealEvent(stepIndex, mealLogId, eventCaptured);
                    RenderDayCardsLater();
                })));
            }
            bool isNothingToAdd = answer.LoggedMeals.ContainsKey(mealLogId) && told.Count == 0;
            details.Add(MealChip(Chip(L("MISSION_QDAY_NOTHING_TO_ADD"), isNothingToAdd, () =>
            {
                _viewModel.ToggleLoggedMealNothingToAdd(stepIndex, mealLogId);
                RenderDayCardsLater();
            })));
            string hintKey = MealStepHints.ForIncompleteMeal(incomplete, answer);
            if (hintKey != null)
            {
                details.Add(Line(L(hintKey), "fm-mission-report-meal-hint"));
            }
        }

        private static FMButton MealChip(FMButton chip)
        {
            chip.AddToClassList("fm-checkin-meal");
            return chip;
        }

        /// <summary>A chosen meal with a caret over its right end: folds what it had without unmarking it.</summary>
        private static VisualElement FoldableMealRow(FMButton chip, bool isCollapsed, Action onFold)
        {
            var row = new VisualElement();
            chip.AddToClassList("fm-checkin-meal--foldable");
            row.Add(chip);
            // A sibling, not a child: a tap on it never reaches the meal's own button
            var fold = new IconButton { icon = isCollapsed ? "caret-down" : "caret-up", size = Size.S };
            // Same colours as the marked row under it
            fold.AddToClassList("appui-button--accent");
            fold.AddToClassList("fm-checkin-meal__fold");
            fold.clicked += onFold;
            row.Add(fold);
            return row;
        }

        /// <summary>Indented block under a meal row, with a thin line that ties it to its meal.</summary>
        private static VisualElement MealDetails(VisualElement section)
        {
            var details = new VisualElement();
            details.AddToClassList("fm-checkin-meal__details");
            section.Add(details);
            return details;
        }

        /// <summary>What an answer is missing; a required one stands out once the user has tried to go on without it.</summary>
        private Text MissingHint(int stepIndex, string key, bool isRequired)
        {
            Text hint = Line(L(key), "fm-mission-report-meal-hint");
            hint.EnableInClassList(MissingClass, isRequired && _viewModel.IsMissingHighlighted(stepIndex));
            return hint;
        }

        /// <summary>Takes the user to the first missing answer of the page.</summary>
        private void OnAnswerMissing(int stepIndex)
        {
            RenderDayCardsLater();
            // After the new rows have their size
            schedule.Execute(() =>
            {
                if (_viewModel == null || _viewModel.CurrentStepIndex != stepIndex || !_bodies.TryGetValue(stepIndex, out VisualElement body))
                {
                    return;
                }
                VisualElement hint = body.Q(className: MissingClass);
                if (hint != null)
                {
                    contentContainer.Q<ScrollView>("step-body-scroll")?.ScrollTo(hint);
                }
            }).StartingIn(150);
        }

        private static Text Line(string text, string className)
        {
            var line = new Text { text = text };
            line.AddToClassList(className);
            return line;
        }

        /// <summary>Thin-bordered box around what one mission (or the same ones) asks.</summary>
        private static VisualElement Section(VisualElement body)
        {
            var section = new VisualElement();
            section.AddToClassList("fm-mission-report-section");
            body.Add(section);
            return section;
        }

        /// <summary>"Mission: …" above every section, so it's clear which mission is asking; several go one per line.</summary>
        private static void AddMissionHeader(VisualElement body, IEnumerable<string> missionTitles) => AddMissionHeader(body, missionTitles, null);

        /// <summary>The header of a question: each mission opens what it asks for (<see cref="OnMissionInfoReady"/>).</summary>
        private void AddMissionHeader(VisualElement body, IEnumerable<(string Code, string Title)> missions)
        {
            List<(string Code, string Title)> list = missions.ToList();
            AddMissionHeader(body, list.Select(m => m.Title), title => ShowMissionInfo(list.First(m => m.Title == title).Code));
        }

        private static void AddMissionHeader(VisualElement body, IEnumerable<string> missionTitles, Action<string> onInfo)
        {
            (string key, IReadOnlyList<string> titles) = MissionHeader(missionTitles);
            if (key == null)
            {
                return;
            }

            var header = new VisualElement();
            header.AddToClassList("fm-mission-report-mission");
            header.EnableInClassList("fm-mission-report-mission--info", onInfo != null);
            if (titles.Count == 1)
            {
                var single = new VisualElement();
                single.AddToClassList("fm-mission-report-mission__row");
                single.AddToClassList("fm-mission-report-mission__row--single");
                Text text = Line(LF(key, titles[0]), "fm-mission-report-mission__text");
                text.AddToClassList("fm-mission-report-mission__title");
                single.Add(text);
                AddInfo(single, titles[0], onInfo);
                header.Add(single);
                body.Add(header);
                return;
            }

            header.Add(Line(L(key), "fm-mission-report-mission__text"));
            foreach (string title in titles)
            {
                // The bullet is its own element, so a title on two lines stays aligned
                var row = new VisualElement();
                row.AddToClassList("fm-mission-report-mission__row");
                row.Add(Line("•", "fm-mission-report-mission__bullet"));
                Text name = Line(title, "fm-mission-report-mission__text");
                name.AddToClassList("fm-mission-report-mission__title");
                row.Add(name);
                AddInfo(row, title, onInfo);
                header.Add(row);
            }
            body.Add(header);
        }

        /// <summary>The icon says it opens; the whole row can be pressed, the icon alone is too small for a finger.</summary>
        private static void AddInfo(VisualElement row, string title, Action<string> onInfo)
        {
            if (onInfo == null)
            {
                return;
            }
            var icon = new Icon { iconName = "info", size = IconSize.S };
            icon.AddToClassList("fm-mission-report-mission__info");
            row.Add(icon);
            row.AddManipulator(new Pressable(() => onInfo(title)));
        }

        private async void ShowMissionInfo(string missionCode)
        {
            try
            {
                if (_viewModel != null)
                {
                    await _viewModel.ShowMissionInfoAsync(missionCode);
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"[MissionCheckInScreen] ShowMissionInfo error: {ex.Message}");
            }
        }

        private void OnMissionInfoReady(CheckInMissionInfo info)
        {
            if (panel == null)
            {
                return;
            }
            FMBottomSheet.Show(this, info.Title, new MissionInfoContent(info), "@UI:txtGotIt");
        }

        /// <summary>UI.csv key and titles of a section header; a null key when no mission has a title.</summary>
        public static (string Key, IReadOnlyList<string> Titles) MissionHeader(IEnumerable<string> missionTitles)
        {
            List<string> titles = missionTitles.Where(t => !string.IsNullOrEmpty(t)).Distinct().ToList();
            if (titles.Count == 0)
            {
                return (null, null);
            }
            return (titles.Count == 1 ? "MISSION_CHECKIN_MISSION" : "MISSION_CHECKIN_MISSIONS", titles);
        }

        /// <summary>One question of the day, with the missions it answers for and, on a counted "Yes", its counter.</summary>
        private void RenderDayQuestion(int stepIndex, IReadOnlyList<CheckInDayQuestion> questions, CheckInMealDayAnswer answer, bool isMissing, VisualElement body)
        {
            CheckInDayQuestion question = questions.FirstOrDefault(q => q.IsCounted) ?? questions[0];
            AddMissionHeader(body, questions.Select(q => (q.MissionCode, q.MissionTitle)));
            body.Add(Line(L(question.Step.PromptKey), "fm-mission-report-day-question"));
            int? shown = CheckInDayRules.ShownOption(questions, answer);
            string hintKey = question.IsLost ? MealStepHints.ForLostDay(question.Step.PromptKey)
                : MealStepHints.ForUnflaggedMeals(question, shown) ?? MealStepHints.ForDayQuestion(question.Step.PromptKey);
            if (hintKey != null)
            {
                body.Add(Line(L(hintKey), "fm-mission-report-meal-hint"));
            }

            // Meat already logged that day: "Yes" can't be taken back, only raised. A lost day can't be answered
            bool locked = question.LoggedUnits > 0 || question.IsLost;
            var row = new VisualElement();
            row.AddToClassList("fm-mission-report-row");
            for (int option = 0; option < question.Step.Options.Count; option++)
            {
                int captured = option;
                FMButton chip = Chip(L(question.Step.Options[option].LabelKey), shown == option, () =>
                {
                    _viewModel.SetDayAnswer(stepIndex, question.MissionCode, captured);
                    RenderDayCardsLater();
                });
                chip.SetEnabled(!locked);
                chip.EnableInClassList("fm-mission-report-chip--locked", locked);
                row.Add(chip);
            }
            body.Add(row);

            if (question.IsCounted && shown == question.Step.DayQuestion.CountedOption)
            {
                answer.Counters.TryGetValue(question.CountedFlag, out int units);
                body.Add(CounterRow(stepIndex, L("MISSION_QDAY_MEAT_COUNT"), question.CountedFlag, question.LoggedUnits,
                    CheckInDayRules.ClampUnits(question, units), question.MaxUnits, Math.Max(1, question.LoggedUnits)));
                // Page counters bring their own "Nothing to add"
                if (locked && _viewModel.VisibleCounters(stepIndex).Count == 0)
                {
                    body.Add(NothingToAddRow(stepIndex));
                }
            }

            if (isMissing)
            {
                body.Add(MissingHint(stepIndex, "MISSION_CHECKIN_DAY_REQUIRED_HINT", true));
            }
        }

        /// <summary>"In how many meals did this happen?": one counter per flag, and "Nothing to add" for all of them.</summary>
        private void RenderCounters(int stepIndex, IReadOnlyList<CheckInCounter> counters, CheckInMealDayAnswer answer, VisualElement body)
        {
            if (counters.Count == 0)
            {
                return;
            }

            // The question is asked once; with several missions, each header goes over the counters that count for it
            IReadOnlyList<IReadOnlyList<CheckInCounter>> groups = CheckInCounterRules.ByMissions(counters);
            Text question = Line(L("MISSION_QDAY_COUNTERS"), "fm-mission-report-day-question");
            if (groups.Count > 1)
            {
                question.AddToClassList("fm-mission-report-day-question--over-missions");
                body.Add(question);
            }
            foreach (IReadOnlyList<CheckInCounter> group in groups)
            {
                VisualElement section = Section(body);
                AddMissionHeader(section, group[0].Missions.Select(m => (m.Code, m.Title)));
                if (groups.Count == 1)
                {
                    section.Add(question);
                }
                foreach (CheckInCounter counter in group)
                {
                    section.Add(CounterRow(stepIndex, L(counter.LabelKey), counter.EventType, counter.Logged, CheckInCounterRules.Units(counter, answer), counter.Max, counter.Logged,
                        counter.HintKey != null ? L(counter.HintKey) : null));
                }
            }
            body.Add(NothingToAddRow(stepIndex));
        }

        /// <summary>A counter that starts at what that day already has logged: only the increase is sent.</summary>
        private VisualElement CounterRow(int stepIndex, string label, string eventType, int logged, int units, int max, int min, string hint = null)
        {
            FMArrowStepper stepper = Stepper(logged + units, logged + max, v =>
            {
                _viewModel.SetCounterUnits(stepIndex, eventType, v - logged);
                RenderDayCardsLater();
            }, min);
            stepper.SetEnabled(max > 0);
            return StepperRow(label, hint, stepper);
        }

        private VisualElement NothingToAddRow(int stepIndex)
        {
            var row = new VisualElement();
            row.AddToClassList("fm-mission-report-row");
            row.AddToClassList("fm-mission-report-row--wide");
            bool shown = CheckInDayRules.ShowsNothingToAdd(_viewModel.Plan, _viewModel.Answers, _viewModel.ItemIndexOf(stepIndex));
            row.Add(Chip(L("MISSION_QDAY_NOTHING_TO_ADD"), shown, () =>
            {
                _viewModel.ToggleNothingToAdd(stepIndex);
                RenderDayCardsLater();
            }));
            return row;
        }

        /// <summary>"Did you make any of these food swaps?": a counter per swap, plus "No".</summary>
        private void RenderSwapQuestion(int stepIndex, CheckInSwapQuestion question, CheckInMealDayAnswer answer,
            IReadOnlyList<CheckInSwapOption> options, VisualElement body)
        {
            AddMissionHeader(body, question.Missions.Select(m => (m.Code, m.Title)));
            body.Add(Line(L(MissionSwaps.PromptKey), "fm-mission-report-day-question"));

            foreach (CheckInSwapOption option in options)
            {
                string swap = option.Swap;
                int logged = option.Logged;
                answer.Swaps.TryGetValue(swap, out int units);
                // Already logged that day is the minimum: only the increase is sent
                FMArrowStepper stepper = Stepper(logged + units, logged + option.Max, v =>
                {
                    _viewModel.SetDaySwapUnits(stepIndex, swap, v - logged);
                    RenderDayCardsLater();
                }, logged);
                stepper.SetEnabled(option.Max > 0);
                body.Add(StepperRow(L(MealFlagLabels.KeyFor(swap)), null, stepper));
            }

            var row = new VisualElement();
            row.AddToClassList("fm-mission-report-row");
            row.AddToClassList("fm-mission-report-row--wide");
            row.Add(Chip(L("MISSION_QDAY_NONE"), CheckInDayRules.ShowsNoSwaps(_viewModel.Plan, _viewModel.Answers, _viewModel.ItemIndexOf(stepIndex)), () =>
            {
                _viewModel.SetNoSwaps(stepIndex);
                RenderDayCardsLater();
            }));
            body.Add(row);
        }

        private void RenderMissionStep(int stepIndex, CheckInMissionStep missionStep, MissionStepAnswer answer, VisualElement body)
        {
            AddMissionHeader(body, new[] { (missionStep.MissionCode, missionStep.MissionTitle) });

            if (missionStep.Step.AddsUpAcrossReports)
            {
                var onlyNew = new Text { text = L("MISSION_CHECKIN_ONLY_NEW") };
                onlyNew.AddToClassList("fm-mission-report-meal-hint");
                body.Add(onlyNew);
            }
            if (missionStep.FromProducts > 0)
            {
                var fromProducts = new Text { text = LF("MISSION_CHECKIN_FROM_PRODUCTS", missionStep.FromProducts) };
                fromProducts.AddToClassList("fm-mission-report-meal-hint");
                body.Add(fromProducts);
            }

            MissionReportStep step = missionStep.Step;
            switch (step.Type)
            {
                case MissionStepType.Count:
                    // Nutri asks the question: the counter needs no label
                    var counter = new VisualElement();
                    counter.AddToClassList("fm-mission-report-stepper-row");
                    counter.AddToClassList("fm-mission-report-stepper-row--single");
                    counter.Add(Stepper(answer.Count, step.MaxAnswer, v => _viewModel.SetCount(stepIndex, v)));
                    body.Add(counter);
                    break;
                case MissionStepType.YesNo:
                    var row = new VisualElement();
                    row.AddToClassList("fm-mission-report-row");
                    row.Add(Chip(L("MISSION_REPORT_YES"), answer.Confirmed, () => { _viewModel.SetConfirmed(stepIndex, true); RenderStepLater(stepIndex); }));
                    row.Add(Chip(L("MISSION_REPORT_NO"), !answer.Confirmed, () => { _viewModel.SetConfirmed(stepIndex, false); RenderStepLater(stepIndex); }));
                    body.Add(row);
                    break;
                case MissionStepType.OptionPicker:
                    for (int o = 0; o < step.Options.Count; o++)
                    {
                        int optionIndex = o;
                        answer.OptionCounts.TryGetValue(o, out int current);
                        body.Add(StepperRow(L(step.Options[o].LabelKey), null,
                            Stepper(current, step.MaxAnswer, v => _viewModel.SetOptionCount(stepIndex, optionIndex, v))));
                    }
                    break;
                case MissionStepType.ProductChecklist:
                    RenderProductChecklist(stepIndex, step, answer, body);
                    break;
                case MissionStepType.DayChecklist:
                    RenderDayChecklist(stepIndex, missionStep, answer, body);
                    break;
            }

            if (_viewModel.CanFindProduct(stepIndex))
            {
                body.Add(FindProductButton());
            }
        }

        /// <summary>Same search as in the mission detail: the product's data and the mission's card are in its detail.</summary>
        private FMButton FindProductButton()
        {
            var button = new FMButton
            {
                title = L(MissionInteractionCatalog.FindProduct.ButtonKey),
                leadingIcon = "fm-search",
                variant = ButtonVariant.Default,
                size = Size.S
            };
            button.AddToClassList("fm-mission-report-wide-button");
            button.clicked += () => Leave(() => _viewModel?.OpenProductSearch());
            return button;
        }

        private void RenderProductChecklist(int stepIndex, MissionReportStep step, MissionStepAnswer answer, VisualElement body)
        {
            ChecklistSpec spec = step.Checklist;
            int counting = answer.Products.Count(p => ChecklistRule.Counts(spec, p));
            var progress = new Text { text = LF("MISSION_CHECKLIST_PROGRESS", counting, step.MaxCount) };
            progress.AddToClassList("fm-mission-checklist-progress");
            body.Add(progress);

            for (int p = 0; p < answer.Products.Count; p++)
            {
                int productIndex = p;
                HashSet<int> selected = answer.Products[p];
                VisualElement item = ChecklistItem(LF(spec.ItemLabelKey, p + 1), () =>
                {
                    _viewModel.RemoveProduct(stepIndex, productIndex);
                    RenderStepLater(stepIndex);
                });

                var row = new VisualElement();
                row.AddToClassList("fm-mission-report-row");
                for (int o = 0; o < spec.Options.Count; o++)
                {
                    int optionIndex = o;
                    FMButton chip = Chip(L(spec.Options[o].LabelKey), selected.Contains(o), () =>
                    {
                        _viewModel.ToggleProductOption(stepIndex, productIndex, optionIndex);
                        RenderStepLater(stepIndex);
                    });
                    AddValueClass(chip, spec, o);
                    row.Add(chip);
                }
                item.Add(row);

                if (selected.Count > 0)
                {
                    item.Add(ChecklistStatus(ChecklistRule.Counts(spec, selected), ProductMissingText(spec, selected)));
                }
                body.Add(item);
            }

            var add = new FMButton
            {
                title = L(spec.AddLabelKey),
                leadingIcon = "plus",
                variant = ButtonVariant.Default,
                size = Size.S
            };
            add.AddToClassList("fm-mission-report-wide-button");
            add.SetEnabled(answer.Products.Count < step.MaxCount);
            add.clicked += () =>
            {
                _viewModel.AddProduct(stepIndex);
                RenderStepLater(stepIndex);
            };
            body.Add(add);
        }

        private void RenderDayChecklist(int stepIndex, CheckInMissionStep missionStep, MissionStepAnswer answer, VisualElement body)
        {
            ChecklistSpec spec = missionStep.Step.Checklist;
            // Newest first: today and yesterday are what people remember
            foreach (DateTime day in missionStep.OpenDays.Reverse())
            {
                DateTime capturedDay = day;
                var selected = new HashSet<int>(ChecklistRule.IndexesOf(spec, missionStep.RecordedValuesFor(day)));
                if (answer.DayValues.TryGetValue(day, out HashSet<int> added))
                {
                    selected.UnionWith(added);
                }

                VisualElement item = ChecklistItem(DayLabel(day, capitalize: true), null);
                var row = new VisualElement();
                row.AddToClassList("fm-mission-report-row");
                row.AddToClassList("fm-mission-checklist-grid");
                for (int o = 0; o < spec.Options.Count; o++)
                {
                    int optionIndex = o;
                    FMButton chip = Chip(L(spec.Options[o].LabelKey), selected.Contains(o), () =>
                    {
                        _viewModel.ToggleDayValue(stepIndex, capturedDay, optionIndex);
                        RenderStepLater(stepIndex);
                    });
                    AddValueClass(chip, spec, o);
                    if (_viewModel.IsRecordedValue(stepIndex, day, o))
                    {
                        chip.SetEnabled(false);
                        chip.AddToClassList("fm-mission-report-chip--locked");
                    }
                    row.Add(chip);
                }
                item.Add(row);

                bool counts = ChecklistRule.Counts(spec, selected);
                item.Add(ChecklistStatus(counts, counts ? null : LF("MISSION_CHECKLIST_PROGRESS", selected.Count, spec.MinDistinct)));
                body.Add(item);
            }
        }

        /// <summary>Array options get a class per value (e.g. --value-green), so USS can paint colour chips in their colour.</summary>
        private static void AddValueClass(FMButton chip, ChecklistSpec spec, int option)
        {
            string value = spec.ValueOf(option);
            if (value != null)
            {
                chip.AddToClassList("fm-mission-report-chip--value-" + value.ToLowerInvariant().Replace('_', '-'));
            }
        }

        private VisualElement ChecklistItem(string title, Action onRemove)
        {
            var item = new VisualElement();
            item.AddToClassList("fm-mission-checklist-item");

            var header = new VisualElement();
            header.AddToClassList("fm-mission-checklist-item__header");
            var label = new Text { text = title };
            label.AddToClassList("fm-mission-checklist-item__title");
            header.Add(label);
            if (onRemove != null)
            {
                var remove = new IconButton { icon = "x", quiet = true, size = Size.S };
                remove.AddToClassList("fm-mission-checklist-item__remove");
                remove.clicked += onRemove;
                header.Add(remove);
            }
            item.Add(header);
            return item;
        }

        private Text ChecklistStatus(bool counts, string missingText)
        {
            var status = new Text { text = counts ? L("MISSION_CHECKLIST_COUNTS") : missingText };
            status.AddToClassList("fm-mission-checklist-item__status");
            status.EnableInClassList("fm-mission-checklist-item__status--counts", counts);
            status.EnableInClassList("fm-mission-checklist-item__status--missing", !counts);
            return status;
        }

        private string ProductMissingText(ChecklistSpec spec, IReadOnlyCollection<int> selected)
        {
            var parts = new List<string>();
            int more = ChecklistRule.MissingCount(spec, selected);
            if (more > 0)
            {
                parts.Add(LF("MISSION_CHECKLIST_NEED_MORE", more));
            }
            IReadOnlyList<int> required = ChecklistRule.MissingRequired(spec, selected);
            if (required.Count > 0)
            {
                parts.Add(LF("MISSION_CHECKLIST_NEED_REQUIRED", string.Join(", ", required.Select(r => L(spec.Options[r].LabelKey)))));
            }
            return string.Join(" · ", parts);
        }

        private void RenderSummary(int stepIndex)
        {
            if (!_bodies.TryGetValue(stepIndex, out VisualElement body))
            {
                return;
            }

            body.Clear();
            // Nothing to record: Nutri's bubble says so, an empty card would only look broken
            if (_cards.TryGetValue(stepIndex, out VisualElement card))
            {
                card.EnableInClassList("fm-mission-report-body--empty", _viewModel.IsSummaryEmpty);
            }
            foreach (CheckInSummaryGroup group in _viewModel.BuildSummary())
            {
                body.Add(Line(group.Day.HasValue ? DayLabel(group.Day.Value, capitalize: true) : L("WEEK"), "fm-checkin-summary__group"));
                foreach (CheckInSummarySection summarySection in group.Sections)
                {
                    VisualElement section = Section(body);
                    AddMissionHeader(section, summarySection.MissionTitles);
                    if (summarySection.PromptKey != null)
                    {
                        section.Add(Line(MissionPromptText.Question(L(summarySection.PromptKey)), "fm-mission-report-day-question"));
                    }
                    foreach (CheckInSummaryRow row in summarySection.Rows)
                    {
                        section.Add(SummaryRow(row));
                    }
                }
            }
        }

        /// <summary>What was marked on the left, how many or the answer on the right, as the counters of the day pages.</summary>
        private VisualElement SummaryRow(CheckInSummaryRow row)
        {
            var element = new VisualElement();
            element.AddToClassList("fm-checkin-summary__row");
            var texts = new VisualElement();
            texts.AddToClassList("fm-mission-report-stepper-row__texts");
            string label = row.Day.HasValue ? DayLabel(row.Day.Value, capitalize: true)
                : row.LabelNumber.HasValue ? LF(row.LabelKey, row.LabelNumber.Value)
                : MissionPromptText.Question(L(row.LabelKey));
            texts.Add(Line(label, "fm-mission-report-stepper-row__label"));
            string details = string.Join(", ", row.DetailKeys.Select(L));
            if (details.Length > 0)
            {
                texts.Add(Line(details, "fm-checkin-summary__details"));
            }
            element.Add(texts);

            string value = row.Count.HasValue ? row.Count.Value.ToString(CultureInfo.InvariantCulture) : row.ValueKey != null ? L(row.ValueKey) : null;
            if (value != null)
            {
                element.Add(Line(value, "fm-checkin-summary__value"));
            }
            return element;
        }

        // ── Controls ──────────────────────────────────────────

        private static FMButton Chip(string title, bool selected, Action onClick) => MissionChips.Chip(title, selected, onClick);

        /// <summary>Already recorded: marked, and can't be taken back here.</summary>
        private static FMButton LockedChip(string title)
        {
            FMButton chip = Chip(title, true, () => { });
            chip.SetEnabled(false);
            chip.AddToClassList("fm-mission-report-chip--locked");
            return chip;
        }

        /// <summary>The text wraps in its own column, so the stepper always stays on the right of the same row.</summary>
        public static VisualElement StepperRow(string label, string hint, FMArrowStepper stepper)
        {
            var row = new VisualElement();
            row.AddToClassList("fm-mission-report-stepper-row");
            var texts = new VisualElement();
            texts.AddToClassList("fm-mission-report-stepper-row__texts");
            texts.Add(Line(label, "fm-mission-report-stepper-row__label"));
            if (!string.IsNullOrEmpty(hint))
            {
                texts.Add(Line(hint, "fm-mission-report-meal-hint"));
            }
            row.Add(texts);
            row.Add(stepper);
            return row;
        }

        public static FMArrowStepper Stepper(int value, int max, Action<int> onChanged, int min = 0)
        {
            // Not cyclic: "−" at the minimum must not jump to the maximum
            var stepper = new FMArrowStepper { Cyclic = false, Choices = Enumerable.Range(min, max - min + 1).Select(i => i.ToString(CultureInfo.InvariantCulture)).ToArray() };
            stepper.SelectedIndex = Math.Clamp(value, min, max) - min;
            stepper.valueChanged += (_, e) => onChanged(min + e.newValue);
            return stepper;
        }

        // "Monday, November 2": the check-in reaches 7 days back, so the weekday alone can be ambiguous
        private string DayLabel(DateTime day, bool capitalize = false)
        {
            DateTime today = _viewModel.Plan.Today;
            if (day.Date == today)
            {
                return L("MISSION_REPORT_DAY_TODAY");
            }
            string label = DayFormat.Long(day, Formatter);
            return capitalize ? DayFormat.Capitalize(label, Formatter) : label;
        }

        // ── Completion ────────────────────────────────────────

        private void OnCheckInDismissed()
        {
            ResetNutriToIdle();
            _navController?.PopBackStack();
        }

        private void OnCheckInCompleted(CheckInOutcome outcome)
        {
            ResetNutriToIdle();
            NavController navController = _navController;
            // Nutri tells it here, so Home won't announce it again
            foreach (MissionProgress failed in outcome.Missions.Select(m => m.Progress).Where(MissionProgressState.IsFailed))
            {
                App.current?.services?.GetService<IMissionFailureService>()?.Acknowledge(failed);
            }

            NutriMessageDialog.ShowWithLongContent(L("MISSION_CHECKIN_RESULT"), outcome.Missions.Count > 0 ? new MissionResultList(outcome.Missions) : null, null,
                new FMDialogAction("@UI:MISSION_REPORT_CLOSE", () => navController?.PopBackStack(), ButtonVariant.Accent));
        }
    }
}
