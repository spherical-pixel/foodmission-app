using System;

using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.UIElements.Experimental;

namespace eu.foodmission.platform.Components
{
    /// <summary>Moves the scroll of a content list by itself; any touch of the user stops it.</summary>
    public class ListScroller
    {
        private const float Margin = 24f;
        // The banners load after the list and push it down: the position is kept for a while
        private const long HoldMs = 1500;
        private const int AnimationMs = 350;

        private readonly ScrollView _scroll;
        private Func<float> _held;
        private IVisualElementScheduledItem _holdTimeout;
        private ValueAnimation<float> _animation;

        public ListScroller(ScrollView scroll)
        {
            _scroll = scroll;
            _scroll.RegisterCallback<PointerDownEvent>(_ => Stop(), TrickleDown.TrickleDown);
            _scroll.RegisterCallback<WheelEvent>(_ => Stop(), TrickleDown.TrickleDown);
        }

        public float Y => _scroll.scrollOffset.y;

        /// <summary>Distance from the top of the visible area.</summary>
        public float ScreenY(VisualElement element) => InContent(element).yMin - Y;

        /// <summary>Stays there while the list finishes loading.</summary>
        public void HoldAt(float y) => Hold(() => y);

        /// <summary>To a row, with its group's header when both fit.</summary>
        public void HoldAtRow(VisualElement row, VisualElement group)
        {
            Hold(() =>
            {
                Rect bounds = InContent(row);
                return ListScroll.ToRow(bounds.yMin, bounds.yMax + Margin, InContent(group).yMin, VisibleHeight);
            });
        }

        /// <param name="headerY">Where the pressed header was on screen: it stays there while what was open above it closes.</param>
        public void ShowOpened(VisualElement header, VisualElement content, float headerY)
        {
            Stop();
            // Its height is known after the next layout
            content.RegisterCallbackOnce<GeometryChangedEvent>(_ =>
            {
                // Before this frame is drawn, so the list doesn't jump
                Set(Mathf.Max(0f, InContent(header).yMin - headerY));
                _scroll.schedule.Execute(() =>
                {
                    if (content.panel == null || content.resolvedStyle.display == DisplayStyle.None)
                    {
                        return;
                    }
                    Stop();
                    float top = InContent(header).yMin;
                    float from = Mathf.Max(0f, top - headerY);
                    Set(from);
                    float to = ListScroll.ToOpenedGroup(from, top, InContent(content).yMax + Margin, VisibleHeight);
                    if (to - from < 1f)
                    {
                        return;
                    }
                    _animation = _scroll.experimental.animation
                        .Start(from, to, AnimationMs, (_, y) => Set(y))
                        .Ease(Easing.OutCubic)
                        .KeepAlive();
                });
            });
        }

        public void Stop()
        {
            _held = null;
            _scroll.contentContainer.UnregisterCallback<GeometryChangedEvent>(OnContentGeometryChanged);
            _holdTimeout?.Pause();
            _holdTimeout = null;
            _animation?.Stop();
            _animation = null;
        }

        /// <summary>The height the bottom bar doesn't cover.</summary>
        private float VisibleHeight => _scroll.contentViewport.layout.height -
                                       (_scroll.contentContainer.Q(className: "fm-bottom-nav-padding")?.layout.height ?? 0f);

        private Rect InContent(VisualElement element)
        {
            return element.ChangeCoordinatesTo(_scroll.contentContainer, new Rect(Vector2.zero, element.layout.size));
        }

        private void Hold(Func<float> position)
        {
            Stop();
            _held = position;
            _scroll.contentContainer.RegisterCallback<GeometryChangedEvent>(OnContentGeometryChanged);
            _scroll.schedule.Execute(ApplyHeld);
            _holdTimeout = _scroll.schedule.Execute(Stop).StartingIn(HoldMs);
        }

        private void OnContentGeometryChanged(GeometryChangedEvent evt)
        {
            // The scroll range is updated in the same layout pass: move once it has
            _scroll.schedule.Execute(ApplyHeld);
        }

        private void ApplyHeld()
        {
            if (_held == null || _scroll.panel == null || float.IsNaN(_scroll.contentViewport.layout.height))
            {
                return;
            }
            float target = _held();
            if (!float.IsNaN(target))
            {
                Set(target);
            }
        }

        private void Set(float y)
        {
            _scroll.scrollOffset = new Vector2(_scroll.scrollOffset.x, y);
        }
    }
}
