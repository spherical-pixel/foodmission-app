using System;

using Unity.AppUI.UI;

using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.UIElements;

namespace eu.foodmission.platform.Components
{
    /// <summary>A row of the content lists: a circle with its state, the title, an optional note and, for the active quest, a tag and its progress.</summary>
    public class FMItemContent : VisualElement
    {
        public const string ActiveClass = "fm-content-item--active";
        public const string LockedClass = "fm-content-item--locked";
        public const string CompletedClass = "fm-content-item--completed";
        public const string FailedClass = "fm-content-item--failed";

        public string Text
        {
            get => _titleText.text;
            set => _titleText.text = value;
        }

        /* ========= INTERNAL ELEMENTS ========= */
        private readonly Icon _stateIcon;
        private readonly Unity.AppUI.UI.Text _titleText;
        private readonly Unity.AppUI.UI.Text _noteText;
        private readonly Unity.AppUI.UI.Text _activeText;
        private readonly VisualElement _progressRow;
        private readonly LinearProgress _progressBar;
        private readonly Unity.AppUI.UI.Text _progressText;
        private readonly Unity.AppUI.UI.Button _openButton;

        private bool _isCompleted;
        private bool _isLocked;
        private bool _isFailed;

        public event Action OnClicked;
        public Unity.AppUI.UI.Button OpenButton => _openButton;

        public FMItemContent()
        {
            AddToClassList("fm-content-item");

            var circle = new VisualElement { pickingMode = PickingMode.Ignore };
            circle.AddToClassList("fm-content-item-state");
            _stateIcon = new Icon { pickingMode = PickingMode.Ignore };
            _stateIcon.AddToClassList("fm-content-item-state-icon");
            circle.Add(_stateIcon);
            Add(circle);

            var body = new VisualElement { pickingMode = PickingMode.Ignore };
            body.AddToClassList("fm-content-item-body");
            Add(body);

            _titleText = new Unity.AppUI.UI.Text { primary = true };
            _titleText.AddToClassList("fm-content-item-title");
            body.Add(_titleText);

            _noteText = new Unity.AppUI.UI.Text { size = TextSize.S };
            _noteText.AddToClassList("fm-content-item-note");
            body.Add(_noteText);

            var activeRow = new VisualElement();
            activeRow.AddToClassList("fm-content-item-active");
            body.Add(activeRow);

            var tag = new VisualElement();
            tag.AddToClassList("fm-content-item-tag");
            _activeText = new Unity.AppUI.UI.Text { size = TextSize.S };
            _activeText.AddToClassList("fm-content-item-tag-text");
            tag.Add(_activeText);
            activeRow.Add(tag);

            _progressRow = new VisualElement();
            _progressRow.AddToClassList("fm-content-item-progress");
            _progressBar = new LinearProgress { variant = Progress.Variant.Determinate };
            _progressBar.AddToClassList("appui-progress--rounded-corners");
            _progressBar.AddToClassList("fm-content-item-progress-bar");
            _progressRow.Add(_progressBar);
            _progressText = new Unity.AppUI.UI.Text { size = TextSize.S };
            _progressText.AddToClassList("fm-content-item-progress-text");
            _progressRow.Add(_progressText);
            activeRow.Add(_progressRow);

            var arrow = new Icon { iconName = "caret-right", pickingMode = PickingMode.Ignore };
            arrow.AddToClassList("fm-content-item-arrow");
            Add(arrow);

            // Full clickable overlay button
            _openButton = new Unity.AppUI.UI.Button { quiet = true };
            _openButton.AddToClassList("fm-full-button");
            _openButton.clicked += () => OnClicked?.Invoke();
            Add(_openButton);

            SetNote(null);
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

        public void SetFailed(bool isFailed)
        {
            _isFailed = isFailed;
            UpdateState();
        }

        /// <summary>A line under the title (level, failed...); hidden when empty.</summary>
        public void SetNote(string note)
        {
            _noteText.text = note ?? "";
            _noteText.EnableInClassList("fm-content-item-note--hidden", string.IsNullOrWhiteSpace(note));
        }

        /// <summary>Marks the user's active quest. Without a known progress (0-1), only the tag shows.</summary>
        public void SetActive(bool isActive, float? progress = null)
        {
            EnableInClassList(ActiveClass, isActive);
            _progressRow.EnableInClassList("fm-content-item-progress--hidden", !progress.HasValue);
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
            EnableInClassList(FailedClass, _isFailed && !_isLocked);
            EnableInClassList(CompletedClass, _isCompleted && !_isFailed && !_isLocked);
            _stateIcon.iconName = _isLocked ? "lock" : _isFailed ? "x" : "check";
        }
    }
}
