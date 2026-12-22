using System;
using System.Collections.Generic;
using System.Linq;

using Unity.AppUI.UI;

using UnityEngine.Localization.Settings;
using UnityEngine.UIElements;

namespace eu.foodmission.platform.Components
{
    /// <summary>The dimensions of a content list: banner, title with the user's level, counter and content, one open at a time.</summary>
    public class DimensionListView
    {
        private readonly VisualElement _container;
        private readonly ListScroller _scroller;
        private readonly IBannerService _bannerService;
        /// <summary>One per dimension: shows it open or closed, as its group says.</summary>
        private readonly List<Action> _expansionViews = new List<Action>();

        public DimensionListView(VisualElement container, ListScroller scroller, IBannerService bannerService)
        {
            _container = container;
            _scroller = scroller;
            _bannerService = bannerService;
        }

        public void Clear()
        {
            // What it was scrolling to is about to go
            _scroller.Stop();
            _container.Clear();
            _expansionViews.Clear();
        }

        /// <summary>Returns where the items go, with the "previous levels" row already in; its parent is the whole dimension.</summary>
        /// <param name="toggleExpanded">Updates IsExpanded in all the groups (DimensionGroups.Toggle).</param>
        public VisualElement Add(IDimensionGroup group, Action<string> toggleExpanded, Action<string> togglePreviousLevels)
        {
            string code = DimensionGroups.CodeOf(group);

            var box = new VisualElement();
            box.AddToClassList("fm-quizzes-dim-group");
            _container.Add(box);

            var header = new VisualElement();
            header.AddToClassList("fm-quizzes-dim-header");
            box.Add(header);

            var banner = new Image();
            banner.AddToClassList("fm-quizzes-dim-icon");
            _ = _bannerService?.BindDimensionBanner(banner, group.Dimension?.code);
            header.Add(banner);

            var row = new VisualElement();
            row.AddToClassList("fm-quizzes-dim-header-row");
            header.Add(row);

            var title = new Unity.AppUI.UI.Text
            {
                text = group.Dimension?.name ?? group.Dimension?.code ?? "Dimension",
                size = TextSize.M
            };
            title.AddToClassList("fm-quizzes-dim-title");
            row.Add(DimensionLevelBadge.WithTitle(title, group.UserLevel));

            var progressBadge = new VisualElement();
            progressBadge.AddToClassList("fm-quizzes-dim-progress-badge");
            var progressText = new Unity.AppUI.UI.Text { text = $"{group.CompletedCount}/{group.TotalCount}" };
            progressText.AddToClassList("fm-quizzes-dim-progress-text");
            progressBadge.Add(progressText);
            row.Add(progressBadge);

            var chevron = new Icon { iconName = "caret-down" };
            chevron.AddToClassList("fm-quizzes-dim-chevron");
            row.Add(chevron);

            var content = new VisualElement();
            content.AddToClassList("fm-quizzes-dim-content");
            box.Add(content);

            VisualElement previousLevelsRow = PreviousLevelsRow.Create(group.PreviousLevelsCount, group.ShowsPreviousLevels,
                () => togglePreviousLevels(code));
            if (previousLevelsRow != null)
            {
                content.Add(previousLevelsRow);
            }

            void ShowExpansion()
            {
                chevron.EnableInClassList("fm-quizzes-dim-chevron--collapsed", !group.IsExpanded);
                content.EnableInClassList("fm-quizzes-dim-content--hidden", !group.IsExpanded);
            }
            ShowExpansion();
            _expansionViews.Add(ShowExpansion);

            header.RegisterCallback<ClickEvent>(_ =>
            {
                float headerY = _scroller.ScreenY(box);
                toggleExpanded(code);
                foreach (Action showExpansion in _expansionViews)
                {
                    showExpansion();
                }
                if (group.IsExpanded)
                {
                    _scroller.ShowOpened(box, content, headerY);
                }
            });
            return content;
        }

        /// <summary>The items (sorted by level) under a heading per level; the levels in UpperLevels, folded into a row each.</summary>
        /// <param name="hasHeadings">False with a level chosen in the filter: all the items are of that level.</param>
        public void AddByLevel<T>(VisualElement content, IDimensionGroup group, IReadOnlyList<T> items, Func<T, string> levelOf,
            Func<T, VisualElement> createItem, bool hasHeadings, Action<string, string, bool> setUpperLevelOpened)
        {
            var cards = new VisualElement();
            cards.AddToClassList("fm-quizzes-cards-container");
            content.Add(cards);

            string headingLevel = null;
            VisualElement levelContainer = cards;
            foreach (T item in items)
            {
                string level = ContentLevel.Normalize(levelOf(item));
                if (hasHeadings && level != null && level != headingLevel)
                {
                    headingLevel = level;
                    if (group.UpperLevels.Contains(level))
                    {
                        int count = items.Count(it => ContentLevel.Normalize(levelOf(it)) == level);
                        levelContainer = AddUpperLevel(cards, group, level, count, setUpperLevelOpened);
                    }
                    else
                    {
                        cards.Add(LevelHeading(level));
                        levelContainer = cards;
                    }
                }
                levelContainer.Add(createItem(item));
            }
        }

        /// <summary>The items under their topics; the locked ones of the levels in UpperLevels, at the end, folded into a row per level.</summary>
        public void AddByTopic<T>(VisualElement content, IDimensionGroup group, IReadOnlyList<(string Name, List<T> Items)> topics,
            Func<T, string> levelOf, Func<T, bool> isLocked, Func<T, VisualElement> createItem, Action<string, string, bool> setUpperLevelOpened)
        {
            string UpperLevelOf(T item)
            {
                string level = ContentLevel.Normalize(levelOf(item));
                return isLocked(item) && group.UpperLevels.Contains(level) ? level : null;
            }

            AddTopics(content, topics, item => UpperLevelOf(item) == null, createItem);
            foreach (string level in group.UpperLevels)
            {
                int count = topics.Sum(topic => topic.Items.Count(item => UpperLevelOf(item) == level));
                VisualElement levelContainer = AddUpperLevel(content, group, level, count, setUpperLevelOpened);
                AddTopics(levelContainer, topics, item => UpperLevelOf(item) == level, createItem);
            }
        }

        public static string LevelName(string level)
        {
            string normalized = ContentLevel.Normalize(level);
            return normalized == null ? "" : LocalizationSettings.StringDatabase.GetLocalizedString("UI", "SEGMENT_" + normalized);
        }

        /// <summary>A topic without items to list is left out.</summary>
        private static void AddTopics<T>(VisualElement container, IReadOnlyList<(string Name, List<T> Items)> topics, Func<T, bool> isListed,
            Func<T, VisualElement> createItem)
        {
            foreach ((string name, List<T> items) in topics)
            {
                List<T> listed = items.Where(isListed).ToList();
                if (listed.Count == 0)
                {
                    continue;
                }

                var topicBox = new VisualElement();
                topicBox.AddToClassList("fm-quizzes-topic-group");
                container.Add(topicBox);

                var header = new VisualElement();
                header.AddToClassList("fm-quizzes-topic-header");
                var title = new Unity.AppUI.UI.Text { text = name };
                title.AddToClassList("fm-quizzes-topic-title");
                header.Add(title);
                topicBox.Add(header);

                var cards = new VisualElement();
                cards.AddToClassList("fm-quizzes-cards-container");
                foreach (T item in listed)
                {
                    cards.Add(createItem(item));
                }
                topicBox.Add(cards);
            }
        }

        private static VisualElement LevelHeading(string level)
        {
            var heading = new Unity.AppUI.UI.Text { size = TextSize.S, text = LevelName(level) };
            heading.AddToClassList("fm-level-heading");
            return heading;
        }

        /// <summary>Adds the row that unfolds a level above the user's. Returns where its items go.</summary>
        private VisualElement AddUpperLevel(VisualElement container, IDimensionGroup group, string level, int count,
            Action<string, string, bool> setOpened)
        {
            bool isOpened = group.OpenedUpperLevels.Contains(level);
            var items = new VisualElement();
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
                items.EnableInClassList("fm-upper-level--folded", !isOpened);
                row.trailingIcon = isOpened ? "caret-down" : "caret-right";
            }

            row.clicked += () =>
            {
                float rowY = _scroller.ScreenY(row);
                isOpened = !isOpened;
                Show();
                setOpened(DimensionGroups.CodeOf(group), level, isOpened);
                if (isOpened)
                {
                    _scroller.ShowOpened(row, items, rowY);
                }
            };
            Show();
            container.Add(row);
            container.Add(items);
            return items;
        }
    }
}
