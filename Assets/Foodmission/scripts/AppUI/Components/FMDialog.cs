using System;
using BrewedInk.MarkdownSupport;
using Unity.AppUI.Core;
using Unity.AppUI.MVVM;
using Unity.AppUI.UI;

using UnityEngine;
using UnityEngine.Accessibility;
using UnityEngine.UIElements;

namespace eu.foodmission.platform.Components
{
    public static class FMDialog
    {
        public static void ShowAlert(
            VisualElement anchor,
            string title,
            string message,
            AlertSemantic semantic = AlertSemantic.Information,
            string okLabel = "@UI:TXT_OK",
            Action onOk = null,
            string koLabel = null,
            Action onKo = null,
            Action onDismissed = null
            )
        {
            var dialog = new AlertDialog
            {
                title = title,
                description = message,
                variant = semantic
            };

            dialog.primaryButton.AddToClassList("fm-button");
            dialog.primaryButton.variant = ButtonVariant.Accent;

            dialog.SetPrimaryAction(0, okLabel, onOk ?? (() => { }));
            if (!string.IsNullOrEmpty(koLabel) && onKo != null)
            {
                dialog.SetCancelAction(1, koLabel);
                dialog.cancelButton.clicked += () => onKo?.Invoke();
                dialog.cancelButton.AddToClassList("fm-button");
                dialog.cancelButton.variant = ButtonVariant.Accent;
            }
            var modal = Modal.Build(anchor, dialog);
            if (onDismissed != null)
            {
                modal.dismissed += (_, _) => onDismissed.Invoke();
            }
            NotifyScreenReaderOfDialog(modal, title, message);
            modal.Show();
        }

        public static void ShowConfirm(
            VisualElement anchor,
            string title,
            string message,
            Action onConfirm,
            Action onCancel = null,
            AlertSemantic semantic = AlertSemantic.Information,
            string confirmLabel = "@UI:TXT_ACCEPT",
            string cancelLabel = "@UI:TXT_CANCEL")
        {
            var dialog = new AlertDialog
            {
                title = title,
                description = message,
                variant = semantic
            };

            dialog.SetPrimaryAction(0, confirmLabel, onConfirm ?? (() => { }));
            dialog.primaryButton.variant = ButtonVariant.Accent;

            // SetCancelAction only accepts (actionId, displayText) — no callback overload.
            // The cancel callback is captured via the modal's dismissed event instead.
            dialog.SetCancelAction(1, cancelLabel);
            dialog.cancelButton.variant = ButtonVariant.Accent;
            dialog.primaryButton.AddToClassList("fm-button");
            dialog.cancelButton.AddToClassList("fm-button");

            var modal = Modal.Build(anchor, dialog);
            if (onCancel != null)
            {
                modal.dismissed += (_, dismissType) =>
                {
                    if (dismissType == DismissType.Manual)
                    {
                        onCancel.Invoke();
                    }
                };
            }

            NotifyScreenReaderOfDialog(modal, title, message);
            modal.Show();
        }

        // Mobile scrolling is by touch: no visible scrollbars (same as NavigationScreenBase)
        private static ScrollView CreateMobileScrollView()
        {
            return new ScrollView
            {
                verticalScrollerVisibility = ScrollerVisibility.Hidden,
                horizontalScrollerVisibility = ScrollerVisibility.Hidden
            };
        }

        public static void ShowScrollable(
            VisualElement anchor,
            string title,
            string content,
            Action onAccept = null,
            Action onCancel = null,
            string acceptLabel = "@UI:TXT_ACCEPT",
            string cancelLabel = "@UI:TXT_BACK")
        {
            // Use AlertDialog so SetPrimaryAction and SetCancelAction are available.
            // The scrollable text content is added directly to the dialog's contentContainer.
            var dialog = new AlertDialog { title = title };
            dialog.style.flexGrow = 1;
            dialog.style.height = Length.Percent(100);

            if (dialog.contentContainer != null)
            {
                dialog.contentContainer.style.flexGrow = 1;
                dialog.contentContainer.style.flexShrink = 1;
                dialog.contentContainer.style.height = Length.Percent(100);
            }

            var scrollView = CreateMobileScrollView();
            scrollView.AddToClassList("fm-dialog-scroll");
            scrollView.style.flexGrow = 1;
            scrollView.style.flexShrink = 1;

            var text = new Unity.AppUI.UI.Text { text = content };
            text.AddToClassList("fm-dialog-scroll-text");

            scrollView.Add(text);
            dialog.contentContainer.Add(scrollView);

            if (!string.IsNullOrEmpty(acceptLabel))
            {
                dialog.SetPrimaryAction(0, acceptLabel, onAccept ?? (() => { }));
                dialog.primaryButton.AddToClassList("fm-button");
                dialog.primaryButton.variant = ButtonVariant.Accent;
            }

            // SetCancelAction only accepts (actionId, displayText); cancel callback via dismissed event.
            if (!string.IsNullOrEmpty(cancelLabel))
            {
                dialog.SetCancelAction(1, cancelLabel);
                dialog.cancelButton.AddToClassList("fm-button");
                dialog.cancelButton.variant = ButtonVariant.Accent;
            }

            var themeService = App.current?.services?.GetService<IThemeService>();
            void ApplySafeArea()
            {
                themeService?.ApplySafeAreaPadding(dialog, applyTop: true, applyBottom: true, applyLeft: false, applyRight: false);
            }

            ApplySafeArea();

            var modal = Modal.Build(anchor, dialog);
            if (themeService != null)
            {
                themeService.SafeAreaChanged += ApplySafeArea;
                modal.dismissed += (_, _) =>
                {
                    themeService.SafeAreaChanged -= ApplySafeArea;
                };
            }

            if (onCancel != null)
            {
                modal.dismissed += (_, dismissType) =>
                {
                    if (dismissType == DismissType.Manual)
                    {
                        onCancel.Invoke();
                    }
                };
            }

            NotifyScreenReaderOfDialog(modal, title, content);
            modal.SetFullScreenMode(ModalFullScreenMode.FullScreenTakeOver);
            modal.Show();
        }

        public static void ShowScrollableMD(
            VisualElement anchor,
            string title,
            string contentMD,
            Action onAccept = null,
            Action onCancel = null,
            string acceptLabel = "@UI:TXT_ACCEPT",
            string cancelLabel = "@UI:TXT_BACK",
            Action onDismissed = null)
        {
            // Use AlertDialog so SetPrimaryAction and SetCancelAction are available.
            // The scrollable text content is added directly to the dialog's contentContainer.
            var dialog = new AlertDialog { title = title };
            dialog.style.flexGrow = 1;
            dialog.style.height = Length.Percent(100);



            if (dialog.contentContainer != null)
            {
                dialog.contentContainer.style.flexGrow = 1;
                dialog.contentContainer.style.flexShrink = 1;
                dialog.contentContainer.style.height = Length.Percent(100);

            }

            var scrollView = CreateMobileScrollView();
            scrollView.AddToClassList("fm-dialog-scroll");
            scrollView.style.flexGrow = 1;
            scrollView.style.flexShrink = 1;

            var context = UMarkdownContext.Runtime();
            VisualElement markdownElement = UMarkdown.Parse(contentMD, context);

            // Buscar todos los elementos de tipo LinkElement dentro del Markdown
            var linkElements = markdownElement.Query<LinkElement>().ToList();
            long lastLinkClickTicks = 0;
            foreach (var link in linkElements)
            {
                void OnLinkTriggered()
                {
                    string url = link.Url;
                    if (string.IsNullOrEmpty(url)) return;

                    long now = DateTime.UtcNow.Ticks;
                    if (now - lastLinkClickTicks < TimeSpan.FromMilliseconds(400).Ticks) return;
                    lastLinkClickTicks = now;

                    if (url.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase))
                    {
                        Debug.Log($"[FMDialog] - ShowScrollableMD: Se abrió enlace de correo: {url}");
                    }
                    else if (url.StartsWith("tel:", StringComparison.OrdinalIgnoreCase))
                    {
                        Debug.Log($"[FMDialog] - ShowScrollableMD: Se abrió enlace de teléfono: {url}");
                    }
                    else
                    {
                        Debug.Log($"[FMDialog] - ShowScrollableMD: Se abrió enlace web: {url}");
                    }
                    Application.OpenURL(url);
                }

                link.RegisterCallback<ClickEvent>(evt =>
                {
                    OnLinkTriggered();
                    evt.StopPropagation();
                });
                link.RegisterCallback<MouseDownEvent>(evt =>
                {
                    OnLinkTriggered();
                    evt.StopPropagation();
                });
            }
            markdownElement.style.flexGrow = 1;

            scrollView.Add(markdownElement);
            dialog.contentContainer.Add(scrollView);

            if (!string.IsNullOrEmpty(acceptLabel))
            {
                dialog.SetPrimaryAction(0, acceptLabel, onAccept ?? (() => { }));
                dialog.primaryButton.AddToClassList("fm-button");
                dialog.primaryButton.variant = ButtonVariant.Accent;
            }

            // SetCancelAction only accepts (actionId, displayText); cancel callback via dismissed event.
            if (!string.IsNullOrEmpty(cancelLabel))
            {
                dialog.SetCancelAction(1, cancelLabel);
                dialog.cancelButton.AddToClassList("fm-button");
                dialog.cancelButton.variant = ButtonVariant.Accent;
            }

            var themeService = App.current?.services?.GetService<IThemeService>();
            void ApplySafeArea()
            {
                themeService?.ApplySafeAreaPadding(dialog, applyTop: true, applyBottom: true, applyLeft: false, applyRight: false);
            }

            ApplySafeArea();

            if (dialog.style.paddingBottom == Length.Pixels(0))
            {
                dialog.style.paddingBottom = Length.Pixels(75);
            }

            if (dialog.style.paddingTop == Length.Pixels(0))
            {
                dialog.style.paddingTop = Length.Pixels(75);
            }


            var modal = Modal.Build(anchor, dialog);
            if (themeService != null)
            {
                themeService.SafeAreaChanged += ApplySafeArea;
                modal.dismissed += (_, _) =>
                {
                    themeService.SafeAreaChanged -= ApplySafeArea;
                };
            }

            if (onCancel != null)
            {
                modal.dismissed += (_, dismissType) =>
                {
                    if (dismissType == DismissType.Manual)
                    {
                        onCancel.Invoke();
                    }
                };
            }

            if (onDismissed != null)
            {
                modal.dismissed += (_, _) => onDismissed.Invoke();
            }

            NotifyScreenReaderOfDialog(modal, title, contentMD);
            modal.SetFullScreenMode(ModalFullScreenMode.FullScreenTakeOver);
            modal.Show();
        }

        public static void ShowApiError(
            VisualElement anchor,
            string title,
            ApiErrorResponse error,
            string okLabel = "@UI:TXT_OK",
            Action onOk = null,
            string koLabel = null,
            Action onKo = null,
            Action onDismissed = null)
        {
            string message = error?.message ?? "Unknown error";
            string traceInfo = !string.IsNullOrEmpty(error?.traceId)
                ? $"\n\nTrace ID: {error.traceId}"
                : "";

            ShowAlert(anchor, title, $"{message}{traceInfo}", AlertSemantic.Error, okLabel, onOk, koLabel, onKo, onDismissed);
        }

        public static void ShowCustom(
            VisualElement anchor,
            string title,
            VisualElement content,
            params FMDialogAction[] actions)
        {
            ShowCustom(anchor, title, content, null, actions);
        }

        /// <summary>ShowCustom that also reports when the modal closes (action button or any other dismissal).</summary>
        public static void ShowCustom(
            VisualElement anchor,
            string title,
            VisualElement content,
            Action onDismissed,
            params FMDialogAction[] actions)
        {
            if (actions == null || actions.Length == 0)
            {
                throw new ArgumentException("ShowCustom requires at least one action.", nameof(actions));
            }

            // Dialog does not expose SetPrimaryAction / SetCancelAction — those belong to AlertDialog.
            // We add Button instances directly to the public actionContainer instead.
            var dialog = new Dialog { title = title };
            dialog.contentContainer.Add(content);
            dialog.contentContainer.style.flexGrow = 1;

            Modal modal = null;

            dialog.actionContainer.style.flexDirection = FlexDirection.Column;
            dialog.actionContainer.style.flexGrow = 0;


            foreach (var action in actions)
            {
                var captured = action;
                var button = new FMButton
                {
                    title = captured.Label
                };

                button.variant = captured.ButtonVariant;

                button.clicked += () =>
                {
                    captured.Callback?.Invoke();
                    modal?.Dismiss(DismissType.Action);
                };

                button.style.width = Length.Percent(100);

                dialog.actionContainer.Add(button);
                dialog.actionContainer.Add(new Spacer { spacing = SpacerSpacing.M });
            }

            modal = Modal.Build(anchor, dialog);
            modal.SetFullScreenMode(ModalFullScreenMode.FullScreenTakeOver);
            if (onDismissed != null)
            {
                modal.dismissed += (_, _) => onDismissed.Invoke();
            }
            NotifyScreenReaderOfDialog(modal, title, "");
            modal.Show();
        }

        /// <summary>
        /// Show a large, scrollable info popup: a heading, a scrollable text body,
        /// and one or more action buttons. The modal content card is sized as a
        /// percentage of the screen (default 80% × 60%).
        /// </summary>
        /// <param name="anchor">Reference view for the Modal (e.g. a screen's contentContainer).</param>
        /// <param name="title">Heading text.</param>
        /// <param name="body">Body text rendered inside a ScrollView. Null is coerced to empty.</param>
        /// <param name="actions">Buttons. Must contain at least one action.</param>

        public static void ShowInfo(
            VisualElement anchor,
            string title,
            string body,
            FMDialogAction[] actions,
            Action onDismissed = null)
        {
            if (actions == null || actions.Length == 0)
            {
                throw new ArgumentException("ShowInfo requires at least one action.", nameof(actions));
            }

            var root = new VisualElement();
            root.AddToClassList("fm-info-dialog");

            var heading = new Heading(title) { size = HeadingSize.M };
            heading.AddToClassList("fm-info-dialog__heading");
            root.Add(heading);

            var scrollView = CreateMobileScrollView();
            scrollView.AddToClassList("fm-info-dialog__scroll");

            var bodyText = new Unity.AppUI.UI.Text(body ?? "") { size = TextSize.M };
            bodyText.AddToClassList("fm-info-dialog__body");
            scrollView.Add(bodyText);
            root.Add(scrollView);

            var actionsRow = new VisualElement();
            actionsRow.AddToClassList("fm-info-dialog__actions");

            Modal modal = null;

            for (int i = 0; i < actions.Length; i++)
            {
                var action = actions[i];

                if (i > 0)
                {
                    actionsRow.Add(new Spacer { spacing = SpacerSpacing.M });
                }

                var button = new Unity.AppUI.UI.Button
                {
                    title = action.Label,
                    variant = action.ButtonVariant
                };
                button.AddToClassList("fm-button");
                button.AddToClassList("fm-button-align-left");
                button.trailingIcon = "fm-arrow-right";
                button.style.flexGrow = 1;

                var captured = action;
                button.clicked += () =>
                {
                    captured.Callback?.Invoke();
                    modal?.Dismiss(DismissType.Action);
                };

                actionsRow.Add(button);
            }

            root.Add(actionsRow);

            // Full-screen takeover: keep the content out of the notch and the home indicator
            var safeArea = new VisualElement();
            safeArea.AddToClassList("fm-info-dialog__safe-area");
            App.current?.services?.GetService<IThemeService>()?.ApplySafeAreaPadding(safeArea, true, true, true, true);
            safeArea.Add(root);

            modal = Modal.Build(anchor, safeArea);
            modal.SetFullScreenMode(ModalFullScreenMode.FullScreenTakeOver);
            if (onDismissed != null)
            {
                modal.dismissed += (_, _) => onDismissed.Invoke();
            }

            // var modalContent = modal.view.contentContainer;
            // modalContent.style.width = Length.Percent(widthPercent);
            // modalContent.style.height = Length.Percent(heightPercent);

            NotifyScreenReaderOfDialog(modal, title, body ?? "");
            modal.Show();
        }

        internal static void NotifyScreenReaderOfDialog<T>(Popup<T> modal, string title, string content) where T : Popup<T>
        {
            if (!AssistiveSupport.isScreenReaderEnabled) return;

            var dispatcher = AssistiveSupport.notificationDispatcher;
            if (dispatcher == null) return;

            dispatcher.SendLayoutChanged();

            modal.dismissed += (_, _) =>
            {
                dispatcher.SendLayoutChanged();
            };
        }
    }
}
