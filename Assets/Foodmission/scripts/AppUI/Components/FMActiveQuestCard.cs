using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Unity.AppUI.UI;
using Unity.Properties;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.UIElements;

namespace eu.foodmission.platform.Components
{
    [UxmlElement]
    public partial class FMActiveQuestCard : VisualElement
    {
        /* ========= UXML ATTRIBUTES ========= */
        [UxmlAttribute("heading-text")]
        [CreateProperty]
        public string HeadingText
        {
            get => _headingText?.text ?? "";
            set
            {
                if (_headingText != null)
                {
                    _headingText.text = value;
                }
            }
        }

        [UxmlAttribute("quest-title")]
        [CreateProperty]
        public string QuestTitle
        {
            get => _questTitleText?.text ?? "";
            set
            {
                if (_questTitleText != null)
                {
                    _questTitleText.text = value;
                }
            }
        }

        /* ========= INTERNAL UI ELEMENTS ========= */
        private readonly Heading _headingText;
        private readonly VisualElement _cardContainer;
        private readonly Unity.AppUI.UI.Text _questTitleText;
        private readonly ScrollView _timelineContainer;
        private readonly Unity.AppUI.UI.Button _openButton;
        private readonly FMButton _btnOpenQuest;
        private readonly FMButton _btnQuickMeal;
        private readonly FMButton _btnCheckIn;
        private readonly FMQuestAgenda _agenda;

        // Natural timeline metrics (must match .fm-active-quest-node / -line in Foodmission_Global_Styles.uss)
        private const float NodeSize = 64f;
        private const float NodeBorder = 12f;
        private const float TypedNodeBorder = 6f;
        private const float NodeIconSize = 38f;
        private const float LineWidth = 32f;
        private const float LineHeight = 24f;
        private const float LineOverlap = 6f;
        // Must match .fm-active-quest-progress-fill height
        private const float FillHeight = 10f;

        private int _nodeCount;
        private float _lastTimelineWidth = -1f;
        private float _timelineScale = 1f;

        // Green fill over the track: from the first node's centre to the last completed one,
        // plus half of the next line when something is still pending ("in progress" feel)
        private VisualElement _progressFill;

        // Progress animation: the fill grows from _shownCount to _completedCount and each node turns green as it is reached
        private const float AnimationDelay = 0.4f;
        private const float AnimationBase = 0.5f;
        private const float AnimationPerItem = 0.2f;
        private const float AnimationMax = 1.2f;
        private const long PopMs = 180;
        private bool[] _states;
        private string[] _types;
        // Type icons of the completed nodes, by node; drawn over the fill, which would cross them inside the node
        private readonly List<Icon> _nodeIcons = new List<Icon>();
        private int _completedCount;
        private int _shownCount;
        private float _fillProgress = 1f;
        private float _animationStart = -1f;
        private IVisualElementScheduledItem _animationTick;
        private TaskCompletionSource<bool> _animation;

        /// <summary>Ends when the last progress animation does; already ended when there is none.</summary>
        public Task ProgressAnimation => _animation?.Task ?? Task.CompletedTask;

        public event Action Clicked;
        public event Action QuickMealClicked;
        public event Action CheckInClicked;
        /// <summary>Agenda only: content type and code of the pressed mission or item.</summary>
        public event Action<string, string> ItemClicked;

        public IReadOnlyList<FMQuestAgenda.PressableRow> AgendaRows => _agenda.Rows;

        public FMActiveQuestCard()
        {
            AddToClassList("fm-active-quest-wrapper");
            RegisterCallback<DetachFromPanelEvent>(_ => FinishProgressAnimation());

            // Section Heading ("Active Quests")
            _headingText = new Heading { size = HeadingSize.S };
            _headingText.AddToClassList("fm-home-section-title");
            _headingText.text = "@UI:ACTIVE_QUESTS";
            Add(_headingText);

            // Card Container
            _cardContainer = new VisualElement();
            _cardContainer.AddToClassList("fm-active-quest-card");
            Add(_cardContainer);

            // Quest Title
            _questTitleText = new Unity.AppUI.UI.Text();
            _questTitleText.AddToClassList("fm-active-quest-title");
            _questTitleText.text = "";
            _cardContainer.Add(_questTitleText);

            // Timeline container (horizontal circles & connecting lines)
            _timelineContainer = new ScrollView(ScrollViewMode.Horizontal)
            {
                horizontalScrollerVisibility = ScrollerVisibility.Hidden,
                verticalScrollerVisibility = ScrollerVisibility.Hidden
            };
            _timelineContainer.AddToClassList("fm-active-quest-timeline");
            _timelineContainer.RegisterCallback<GeometryChangedEvent>(OnTimelineGeometryChanged);
            _cardContainer.Add(_timelineContainer);

            // Full clickable overlay button (placed beneath the CTA button, covering the card)
            _openButton = new Unity.AppUI.UI.Button();
            _openButton.AddToClassList("fm-full-button");
            _openButton.quiet = true;
            _openButton.clicked += () => Clicked?.Invoke();
            _cardContainer.Add(_openButton);

            // What to do now (on top of _openButton); empty until a screen calls SetupAgenda
            _agenda = new FMQuestAgenda();
            _agenda.CheckInClicked += () => CheckInClicked?.Invoke();
            _agenda.ItemClicked += (type, code) => ItemClicked?.Invoke(type, code);
            _cardContainer.Add(_agenda);

            // Open Quest CTA Button (on top of _openButton): the card is tappable, but nothing said so
            _btnOpenQuest = new FMButton
            {
                title = "@UI:BTN_GO_TO_QUEST",
                size = Size.S,
                variant = ButtonVariant.Accent
            };
            _btnOpenQuest.AddToClassList("fm-active-quest-card-open-btn");
            if (_btnOpenQuest.clickable != null)
            {
                _btnOpenQuest.clickable.keepEventPropagation = false;
            }
            _btnOpenQuest.clicked += () => Clicked?.Invoke();
            _cardContainer.Add(_btnOpenQuest);

            // Quick Meal Check CTA Button (placed on top of _openButton; only while a running mission needs meal logs)
            _btnQuickMeal = new FMButton
            {
                title = "@UI:QUICK_MEAL_LOG_GOTO_BUTTON",
                size = Size.S,
                variant = ButtonVariant.Accent
            };
            _btnQuickMeal.AddToClassList("fm-active-quest-cart-quick-meal-btn");
            // Hidden until a screen asks for it (the Quests banner never does)
            _btnQuickMeal.AddToClassList("fm-active-quest-card-btn--hidden");
            if (_btnQuickMeal.clickable != null)
            {
                _btnQuickMeal.clickable.keepEventPropagation = false;
            }
            _btnQuickMeal.clicked += () => QuickMealClicked?.Invoke();
            _cardContainer.Add(_btnQuickMeal);

            // Check-in with Foody CTA Button (also on top of _openButton)
            _btnCheckIn = new FMButton
            {
                title = "@UI:HOME_QUEST_CHECKIN_BUTTON",
                size = Size.S,
                variant = ButtonVariant.Default
            };
            _btnCheckIn.AddToClassList("fm-active-quest-card-checkin-btn");
            if (_btnCheckIn.clickable != null)
            {
                _btnCheckIn.clickable.keepEventPropagation = false;
            }
            _btnCheckIn.clicked += () => CheckInClicked?.Invoke();
            _cardContainer.Add(_btnCheckIn);
        }

        /// <summary>
        /// Configures the card with the quest title and individual activity completion states. With fewer completed
        /// activities in <paramref name="lastSeenCompleted"/>, the timeline starts there and animates the new ones.
        /// With <paramref name="activityTypes"/> (one per state), completed nodes show the icon of their type.
        /// </summary>
        public void Setup(string title, bool[] activityCompletedStates, int? lastSeenCompleted = null, string[] activityTypes = null)
        {
            QuestTitle = title ?? "";
            bool[] states = activityCompletedStates ?? Array.Empty<bool>();
            // Stable sort: types follow their state
            int[] order = Enumerable.Range(0, states.Length).OrderByDescending(i => states[i]).ToArray();
            bool[] sorted = order.Select(i => states[i]).ToArray();
            string[] types = activityTypes != null && activityTypes.Length == states.Length ? order.Select(i => activityTypes[i]).ToArray() : null;
            // Home refreshes the card several times while it loads: the same states must not cut the animation
            if (_states != null && _states.SequenceEqual(sorted))
            {
                return;
            }
            _states = sorted;
            _types = types;
            RebuildTimeline(sorted, lastSeenCompleted);
        }

        /// <summary>Home: shows what to do now. The agenda has its own check-in button, so the card's is hidden.</summary>
        public void SetupAgenda(HomeQuestAgenda agenda, HomeCheckInState checkIn)
        {
            _agenda.Setup(agenda, checkIn);
            _btnCheckIn.AddToClassList("fm-active-quest-card-btn--hidden");
            _btnOpenQuest.variant = ButtonVariant.Default;
            _cardContainer.AddToClassList("fm-active-quest-card--agenda");
        }

        /// <summary>Shows the quick meal log button only when a running mission of the quest is reported with meal logs.</summary>
        public void SetQuickMealVisible(bool visible)
        {
            _btnQuickMeal.EnableInClassList("fm-active-quest-card-btn--hidden", !(visible && QuickMealLogFeature.Enabled));
        }

        private void RebuildTimeline(bool[] sortedStates, int? lastSeenCompleted)
        {
            FinishProgressAnimation();
            _timelineContainer.contentContainer.Clear();
            _nodeIcons.Clear();
            _nodeCount = sortedStates.Length;
            _completedCount = sortedStates.Count(s => s);
            _shownCount = Mathf.Clamp(lastSeenCompleted ?? _completedCount, 0, _completedCount);
            _lastTimelineWidth = -1f;
            _timelineScale = 1f;
            _progressFill = null;

            if (_nodeCount == 0)
            {
                return;
            }

            for (int i = 0; i < _nodeCount; i++)
            {
                // Node Circle
                var node = new VisualElement();
                node.AddToClassList("fm-active-quest-node");
                node.EnableInClassList("fm-active-quest-node--typed", _types != null);
                node.AddToClassList(i < _shownCount ? "fm-active-quest-node--completed" : "fm-active-quest-node--pending");
                _timelineContainer.contentContainer.Add(node);

                // Connecting Line between adjacent nodes
                if (i < _nodeCount - 1)
                {
                    var line = new VisualElement();
                    line.AddToClassList("fm-active-quest-line");
                    _timelineContainer.contentContainer.Add(line);
                }
            }

            BuildProgressFill();
            BuildNodeIcons();
            ApplyTimelineScale(_timelineContainer.contentViewport.layout.width);
            if (_shownCount < _completedCount)
            {
                StartProgressAnimation();
            }
        }

        private void StartProgressAnimation()
        {
            _animation = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _fillProgress = 0f;
            _animationStart = -1f;
            _animationTick = schedule.Execute(TickProgressAnimation).Every(16);
        }

        private void TickProgressAnimation()
        {
            // Not laid out yet, or a celebration covers the card: it would play unseen
            float width = _timelineContainer.contentContainer[0].layout.width;
            if (float.IsNaN(width) || width <= 0f || !RewardCelebrationDialog.IsIdle)
            {
                return;
            }

            float now = Time.realtimeSinceStartup;
            if (_animationStart < 0f)
            {
                _animationStart = now + AnimationDelay;
            }
            float duration = Mathf.Min(AnimationBase + AnimationPerItem * (_completedCount - _shownCount), AnimationMax);
            float t = Mathf.Clamp01((now - _animationStart) / duration);
            if (now < _animationStart)
            {
                return;
            }

            _fillProgress = Mathf.SmoothStep(0f, 1f, t);
            UpdateProgressFill();
            float reached = FillEnd();
            for (int i = _shownCount; i < _completedCount; i++)
            {
                VisualElement node = _timelineContainer.contentContainer[i * 2];
                if (t >= 1f || reached >= node.layout.center.x)
                {
                    CompleteNode(i, true);
                }
            }
            if (t >= 1f)
            {
                FinishProgressAnimation();
            }
        }

        /// <summary>Leaves the timeline in its final state and lets whoever waits for the animation go on.</summary>
        public void FinishProgressAnimation()
        {
            _animationTick?.Pause();
            _animationTick = null;
            if (_animation == null)
            {
                return;
            }

            _fillProgress = 1f;
            for (int i = _shownCount; i < _completedCount; i++)
            {
                CompleteNode(i, false);
            }
            UpdateProgressFill();
            TaskCompletionSource<bool> animation = _animation;
            _animation = null;
            animation.TrySetResult(true);
        }

        private void CompleteNode(int index, bool pop)
        {
            VisualElement node = _timelineContainer.contentContainer[index * 2];
            if (node.ClassListContains("fm-active-quest-node--completed"))
            {
                return;
            }
            node.RemoveFromClassList("fm-active-quest-node--pending");
            node.AddToClassList("fm-active-quest-node--completed");
            ApplyNodeScale(node, _timelineScale);
            Icon icon = index < _nodeIcons.Count ? _nodeIcons[index] : null;
            icon?.RemoveFromClassList("fm-active-quest-node-icon--hidden");
            if (pop)
            {
                node.AddToClassList("fm-active-quest-node--pop");
                icon?.AddToClassList("fm-active-quest-node--pop");
                node.schedule.Execute(() =>
                {
                    node.RemoveFromClassList("fm-active-quest-node--pop");
                    icon?.RemoveFromClassList("fm-active-quest-node--pop");
                }).StartingIn(PopMs);
            }
        }

        /// <summary>One icon per completed node (hidden until the animation reaches it), centred on it.</summary>
        private void BuildNodeIcons()
        {
            if (_types == null)
            {
                return;
            }

            for (int i = 0; i < _completedCount; i++)
            {
                VisualElement node = _timelineContainer.contentContainer[i * 2];
                var icon = new Icon { iconName = FMQuestAgenda.IconOf(_types[i] ?? string.Empty), pickingMode = PickingMode.Ignore };
                icon.AddToClassList("fm-active-quest-node-icon");
                icon.EnableInClassList("fm-active-quest-node-icon--hidden", i >= _shownCount);
                node.RegisterCallback<GeometryChangedEvent>(_ => PlaceNodeIcon(icon, node.layout));
                _nodeIcons.Add(icon);
                _timelineContainer.contentContainer.Add(icon);
            }
        }

        private void PlaceNodeIcon(Icon icon, Rect node)
        {
            float size = Mathf.Round(NodeIconSize * _timelineScale);
            icon.style.width = size;
            icon.style.height = size;
            icon.style.left = node.center.x - size / 2f;
            icon.style.top = node.center.y - size / 2f;
        }

        private void OnTimelineGeometryChanged(GeometryChangedEvent evt)
        {
            ApplyTimelineScale(_timelineContainer.contentViewport.layout.width);
        }

        /// <summary>
        /// Shrinks nodes and lines proportionally when the quest has more activities than fit in the card.
        /// </summary>
        private void ApplyTimelineScale(float availableWidth)
        {
            if (_nodeCount == 0 || float.IsNaN(availableWidth) || availableWidth <= 0f)
            {
                return;
            }
            if (Mathf.Approximately(availableWidth, _lastTimelineWidth))
            {
                return;
            }
            _lastTimelineWidth = availableWidth;

            float naturalWidth = _nodeCount * NodeSize + (_nodeCount - 1) * (LineWidth - 2f * LineOverlap);
            float scale = Mathf.Min(availableWidth / naturalWidth, 1f);
            _timelineScale = scale;

            foreach (var child in _timelineContainer.contentContainer.Children())
            {
                if (child == _progressFill || child is Icon)
                {
                    continue;
                }
                if (child.ClassListContains("fm-active-quest-line"))
                {
                    ApplyLineScale(child, scale);
                }
                else
                {
                    ApplyNodeScale(child, scale);
                }
            }
        }

        /// <summary>
        /// Adds the fill as the last child, so it is drawn over the white rings and track; completed nodes
        /// share its colour, so they read as joined. Children alternate node, line, node…
        /// </summary>
        private void BuildProgressFill()
        {
            VisualElement content = _timelineContainer.contentContainer;
            // A one-node quest has nothing to join
            if (_completedCount <= 0 || _nodeCount < 2)
            {
                return;
            }

            // Both ends move when the row is centred or scaled down
            content[0].RegisterCallback<GeometryChangedEvent>(_ => UpdateProgressFill());
            FillEndElement(_completedCount).RegisterCallback<GeometryChangedEvent>(_ => UpdateProgressFill());

            _progressFill = new VisualElement { pickingMode = PickingMode.Ignore };
            _progressFill.AddToClassList("fm-active-quest-progress-fill");
            content.Add(_progressFill);
        }

        /// <summary>Where the fill ends with that many completed: the line after the last one, or the last node of all.</summary>
        private VisualElement FillEndElement(int completedCount)
        {
            VisualElement content = _timelineContainer.contentContainer;
            if (completedCount <= 0)
            {
                return content[0];
            }
            int lastCompletedIndex = (completedCount - 1) * 2;
            return completedCount < _nodeCount ? content[lastCompletedIndex + 1] : content[lastCompletedIndex];
        }

        private float FillEnd() =>
            Mathf.Lerp(FillEndElement(_shownCount).layout.center.x, FillEndElement(_completedCount).layout.center.x, _fillProgress);

        private void UpdateProgressFill()
        {
            if (_progressFill == null)
            {
                return;
            }

            Rect start = _timelineContainer.contentContainer[0].layout;
            float end = FillEnd();
            if (float.IsNaN(start.width) || float.IsNaN(end) || start.width <= 0f)
            {
                return;
            }

            float height = Mathf.Max(2f, Mathf.Round(FillHeight * _timelineScale));
            float radius = height / 2f;
            _progressFill.style.left = start.center.x;
            _progressFill.style.width = Mathf.Max(0f, end - start.center.x);
            _progressFill.style.top = start.center.y - radius;
            _progressFill.style.height = height;
            _progressFill.style.borderTopLeftRadius = radius;
            _progressFill.style.borderTopRightRadius = radius;
            _progressFill.style.borderBottomLeftRadius = radius;
            _progressFill.style.borderBottomRightRadius = radius;
        }

        private static void ApplyNodeScale(VisualElement node, float scale)
        {
            if (scale >= 1f)
            {
                node.style.width = StyleKeyword.Null;
                node.style.height = StyleKeyword.Null;
                node.style.minWidth = StyleKeyword.Null;
                node.style.minHeight = StyleKeyword.Null;
                node.style.maxWidth = StyleKeyword.Null;
                node.style.maxHeight = StyleKeyword.Null;
                node.style.borderTopLeftRadius = StyleKeyword.Null;
                node.style.borderTopRightRadius = StyleKeyword.Null;
                node.style.borderBottomLeftRadius = StyleKeyword.Null;
                node.style.borderBottomRightRadius = StyleKeyword.Null;
                node.style.borderTopWidth = StyleKeyword.Null;
                node.style.borderRightWidth = StyleKeyword.Null;
                node.style.borderBottomWidth = StyleKeyword.Null;
                node.style.borderLeftWidth = StyleKeyword.Null;
                return;
            }

            float size = Mathf.Max(4f, Mathf.Floor(NodeSize * scale));
            node.style.width = size;
            node.style.height = size;
            node.style.minWidth = size;
            node.style.minHeight = size;
            node.style.maxWidth = size;
            node.style.maxHeight = size;
            node.style.borderTopLeftRadius = size;
            node.style.borderTopRightRadius = size;
            node.style.borderBottomLeftRadius = size;
            node.style.borderBottomRightRadius = size;

            if (node.ClassListContains("fm-active-quest-node--completed"))
            {
                float border = Mathf.Max(1f, Mathf.Round((node.ClassListContains("fm-active-quest-node--typed") ? TypedNodeBorder : NodeBorder) * scale));
                node.style.borderTopWidth = border;
                node.style.borderRightWidth = border;
                node.style.borderBottomWidth = border;
                node.style.borderLeftWidth = border;
            }
        }

        private static void ApplyLineScale(VisualElement line, float scale)
        {
            if (scale >= 1f)
            {
                line.style.width = StyleKeyword.Null;
                line.style.height = StyleKeyword.Null;
                line.style.marginLeft = StyleKeyword.Null;
                line.style.marginRight = StyleKeyword.Null;
                return;
            }

            line.style.width = Mathf.Floor(LineWidth * scale);
            line.style.height = Mathf.Max(2f, Mathf.Round(LineHeight * scale));
            line.style.marginLeft = -Mathf.Round(LineOverlap * scale);
            line.style.marginRight = -Mathf.Round(LineOverlap * scale);
        }
    }
}
