using System;

using Unity.AppUI.UI;
using Unity.Properties;

using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.UIElements;

namespace eu.foodmission.platform.Components
{
    /// <summary>A quest in the list: a circle with its state, the title and, for the active one, a tag and its progress.</summary>
    [UxmlElement]
    public partial class FMItemQuest : VisualElement
    {
        public const string ActiveClass = "fm-quest-item--active";
        public const string LockedClass = "fm-quest-item--locked";
        public const string CompletedClass = "fm-quest-item--completed";

        /* ========= UXML ATTRIBUTES ========= */
        [UxmlAttribute("text")]
        [CreateProperty]
        public string Text
        {
            get => _titleText?.text ?? "";
            set
            {
                if (_titleText != null)
                {
                    _titleText.text = value;
                }
            }
        }

        [UxmlAttribute("is-completed")]
        [CreateProperty]
        public bool IsCompleted
        {
            get => _isCompleted;
            set => SetCompleted(value);
        }

        [UxmlAttribute("is-locked")]
        [CreateProperty]
        public bool IsLocked
        {
            get => _isLocked;
            set => SetLocked(value);
        }

        /* ========= INTERNAL ELEMENTS ========= */
        private readonly Icon _stateIcon;
        private readonly Unity.AppUI.UI.Text _titleText;
        private readonly VisualElement _activeRow;
        private readonly Unity.AppUI.UI.Text _activeText;
        private readonly VisualElement _progressRow;
        private readonly LinearProgress _progressBar;
        private readonly Unity.AppUI.UI.Text _progressText;
        private readonly Unity.AppUI.UI.Button _openButton;

        private bool _isCompleted;
        private bool _isLocked;

        public event Action OnQuestClicked;
        public Unity.AppUI.UI.Button OpenButton => _openButton;

        public FMItemQuest()
        {
            AddToClassList("fm-quest-item");

            var circle = new VisualElement { pickingMode = PickingMode.Ignore };
            circle.AddToClassList("fm-quest-item-state");
            _stateIcon = new Icon { pickingMode = PickingMode.Ignore };
            _stateIcon.AddToClassList("fm-quest-item-state-icon");
            circle.Add(_stateIcon);
            Add(circle);

            var body = new VisualElement { pickingMode = PickingMode.Ignore };
            body.AddToClassList("fm-quest-item-body");
            Add(body);

            _titleText = new Unity.AppUI.UI.Text { primary = true };
            _titleText.AddToClassList("fm-quest-item-title");
            body.Add(_titleText);

            _activeRow = new VisualElement();
            _activeRow.AddToClassList("fm-quest-item-active");
            body.Add(_activeRow);

            var tag = new VisualElement();
            tag.AddToClassList("fm-quest-item-tag");
            _activeText = new Unity.AppUI.UI.Text { size = TextSize.S };
            _activeText.AddToClassList("fm-quest-item-tag-text");
            tag.Add(_activeText);
            _activeRow.Add(tag);

            _progressRow = new VisualElement();
            _progressRow.AddToClassList("fm-quest-item-progress");
            _progressBar = new LinearProgress { variant = Progress.Variant.Determinate };
            _progressBar.AddToClassList("appui-progress--rounded-corners");
            _progressBar.AddToClassList("fm-quest-item-progress-bar");
            _progressRow.Add(_progressBar);
            _progressText = new Unity.AppUI.UI.Text { size = TextSize.S };
            _progressText.AddToClassList("fm-quest-item-progress-text");
            _progressRow.Add(_progressText);
            _activeRow.Add(_progressRow);

            var arrow = new Icon { iconName = "caret-right", pickingMode = PickingMode.Ignore };
            arrow.AddToClassList("fm-quest-item-arrow");
            Add(arrow);

            // Full clickable overlay button
            _openButton = new Unity.AppUI.UI.Button { quiet = true };
            _openButton.AddToClassList("fm-full-button");
            _openButton.clicked += () => OnQuestClicked?.Invoke();
            Add(_openButton);

            UpdateState();
        }

        public void SetCompleted(bool isCompleted)
        {
            _isCompleted = isCompleted;
            UpdateState();
        }

        public void SetLocked(bool isLocked)
        {
            _isLocked = isLocked;
            UpdateState();
        }

        /// <summary>Marks the user's active quest. Without a known progress (0-1), only the tag shows.</summary>
        public void SetActive(bool isActive, float? progress = null)
        {
            EnableInClassList(ActiveClass, isActive);
            _progressRow.EnableInClassList("fm-quest-item-progress--hidden", !progress.HasValue);
            if (!isActive)
            {
                return;
            }

            _activeText.text = LocalizationSettings.StringDatabase.GetLocalizedString("UI", "QUEST_ACTIVE");
            float value = Mathf.Clamp01(progress ?? 0f);
            _progressBar.value = value;
            _progressText.text = $"{Mathf.RoundToInt(value * 100f)}%";
        }

        private void UpdateState()
        {
            EnableInClassList(LockedClass, _isLocked);
            EnableInClassList(CompletedClass, _isCompleted && !_isLocked);
            _stateIcon.iconName = _isLocked ? "lock" : "check";
        }
    }
}
