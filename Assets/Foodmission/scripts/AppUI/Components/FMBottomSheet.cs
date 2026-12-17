using System;

using Unity.AppUI.Core;
using Unity.AppUI.MVVM;
using Unity.AppUI.UI;

using UnityEngine.UIElements;

namespace eu.foodmission.platform.Components
{
    /// <summary>
    /// Sheet that slides up from the bottom for a quick look at something, as tall as its content. It closes with its button,
    /// by dragging it down or by pressing outside.
    /// </summary>
    public static class FMBottomSheet
    {
        /// <param name="closeLabel">Label of the button, e.g. "@UI:txtGotIt".</param>
        public static void Show(VisualElement anchor, string title, VisualElement content, string closeLabel)
        {
            Tray tray = null;
            VisualElement body = Body(title, content, closeLabel, () => tray?.Dismiss(DismissType.Action));

            // Keeps the button above the home indicator
            var safeArea = new VisualElement();
            safeArea.AddToClassList("fm-bottom-sheet__safe-area");
            App.current?.services?.GetService<IThemeService>()?.ApplySafeAreaPadding(safeArea, false, true, false, false);
            safeArea.Add(body);

            tray = Tray.Build(anchor, safeArea).SetPosition(TrayPosition.Bottom).SetHandleVisible(true);
            FMDialog.NotifyScreenReaderOfDialog(tray, title, "");
            tray.Show();
        }

        /// <summary>Title, content (scrolls when it doesn't fit) and the button, always in view.</summary>
        public static VisualElement Body(string title, VisualElement content, string closeLabel, Action onClose)
        {
            var body = new VisualElement();
            body.AddToClassList("fm-bottom-sheet");

            var heading = new Heading(title) { size = HeadingSize.S };
            heading.AddToClassList("fm-bottom-sheet__title");
            body.Add(heading);

            var scroll = new UnityEngine.UIElements.ScrollView(ScrollViewMode.Vertical)
            {
                touchScrollBehavior = UnityEngine.UIElements.ScrollView.TouchScrollBehavior.Clamped,
                horizontalScrollerVisibility = ScrollerVisibility.Hidden
            };
            scroll.AddToClassList("fm-bottom-sheet__scroll");
            // The tray follows any drag on it: while there is something to scroll, the drag is for the text
            scroll.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (scroll.contentContainer.layout.height > scroll.contentViewport.layout.height + 1f)
                {
                    evt.StopPropagation();
                }
            });
            scroll.Add(content);
            body.Add(scroll);

            var close = new FMButton { title = closeLabel, variant = ButtonVariant.Accent };
            close.AddToClassList("fm-bottom-sheet__close");
            close.clicked += () => onClose?.Invoke();
            body.Add(close);
            return body;
        }
    }
}
