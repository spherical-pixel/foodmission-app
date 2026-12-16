using System;
using System.Collections.Generic;
using System.Linq;
using Unity.AppUI.Core;
using Unity.AppUI.MVVM;
using Unity.AppUI.UI;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.UIElements;

namespace eu.foodmission.platform.Components
{
    public static class NutriMessageDialog
    {
        private static VisualTreeAsset _template;
        private static bool _templateLoading;
        private static readonly List<Action<VisualTreeAsset>> s_PendingTemplateCallbacks = new List<Action<VisualTreeAsset>>();
        private static NutriSfxType s_LastTalkSfx = NutriSfxType.None;
        private static IVisualElementScheduledItem s_SpeechSchedule;

        private const string _addressablePath = "Foodmission/AppUI/Templates/NutriMessageWithButtons.uxml";

        private static void LoadTemplateAsync(Action<VisualTreeAsset> onLoaded)
        {
            if (_template != null)
            {
                onLoaded?.Invoke(_template);
                return;
            }

            // Every caller waiting for the first load is answered, not only the first one
            s_PendingTemplateCallbacks.Add(onLoaded);
            if (_templateLoading)
            {
                return;
            }

            _templateLoading = true;
            Addressables.LoadAssetAsync<VisualTreeAsset>(_addressablePath).Completed += operation =>
            {
                _templateLoading = false;
                if (operation.Status == UnityEngine.ResourceManagement.AsyncOperations.AsyncOperationStatus.Succeeded)
                {
                    _template = operation.Result;
                }
                else
                {
                    Debug.LogError($"[NutriMessageDialog] Failed to load template at {_addressablePath}");
                }

                var callbacks = new List<Action<VisualTreeAsset>>(s_PendingTemplateCallbacks);
                s_PendingTemplateCallbacks.Clear();
                foreach (Action<VisualTreeAsset> callback in callbacks)
                {
                    callback?.Invoke(_template);
                }
            };
        }

        public static void Show(
            string message,
            params FMDialogAction[] actions)
        {
            Show(message, null, actions);
        }

        public static void Show(
            string message,
            RenderTexture nutriTexture,
            params FMDialogAction[] actions)
        {
            ShowInternal(message, nutriTexture, actions, null);
        }

        /// <summary>
        /// Like <see cref="Show(string, FMDialogAction[])"/>, and <paramref name="onDismissed"/> runs once after the dialog
        /// closes by any path (button, back, outside tap), or at once when it can't be shown.
        /// </summary>
        public static void ShowAndNotify(string message, Action onDismissed, params FMDialogAction[] actions)
        {
            ShowInternal(message, null, actions, onDismissed);
        }

        /// <summary>
        /// Like <see cref="ShowAndNotify"/>, with <paramref name="content"/> (e.g. a stepper) under the message.
        /// <paramref name="onDismissed"/> runs once the dialog has closed, so the next dialog can open safely.
        /// </summary>
        public static void ShowWithContent(string message, VisualElement content, Action onDismissed, params FMDialogAction[] actions)
        {
            ShowInternal(message, null, actions, onDismissed, content);
        }

        /// <summary>
        /// Like <see cref="ShowWithContent"/> for content of any length (e.g. one card per mission): Nutri and the message
        /// scroll when they don't fit, and the buttons stay in view.
        /// </summary>
        public static void ShowWithLongContent(string message, VisualElement content, Action onDismissed, params FMDialogAction[] actions)
        {
            ShowInternal(message, null, actions, onDismissed, content, true);
        }

        private static void ShowInternal(
            string message,
            RenderTexture nutriTexture,
            FMDialogAction[] actions,
            Action onDismissed,
            VisualElement content = null,
            bool scrolls = false)
        {
            if (actions == null || actions.Length == 0)
            {
                throw new ArgumentException("Show requires at least one action.", nameof(actions));
            }

            if (_template == null)
            {
                LoadTemplateAsync(template =>
                {
                    if (template != null)
                    {
                        ShowInternal(message, nutriTexture, actions, onDismissed, content, scrolls);
                    }
                    else
                    {
                        onDismissed?.Invoke();
                    }
                });
                return;
            }

            if (App.current?.rootVisualElement == null)
            {
                onDismissed?.Invoke();
                return;
            }

            BuildAndShow(message, nutriTexture, actions, onDismissed, content, scrolls);
        }

        private static void BuildAndShow(
            string message,
            RenderTexture nutriTexture,
            FMDialogAction[] actions,
            Action onDismissed,
            VisualElement content,
            bool scrolls)
        {
            var nutriService = App.current?.services?.GetService<INutriService>();
            var audioService = App.current?.services?.GetService<IAudioService>();

            if (nutriService != null)
            {
                nutriService.SetActive(true);
                nutriService.SetCameraActive(true);
            }

            var root = _template.Instantiate();
            root.style.flexGrow = 1;
            root.AddToClassList("fm-nutri-dialog");
            if (scrolls)
            {
                ScrollAboveButtons(root);
            }

            if (nutriService != null)
            {
                s_SpeechSchedule?.Pause();
                s_SpeechSchedule = null;

                NutriSfxType[] candidates = s_LastTalkSfx switch
                {
                    NutriSfxType.Talk1 => new[] { NutriSfxType.Talk2, NutriSfxType.Talk3 },
                    NutriSfxType.Talk2 => new[] { NutriSfxType.Talk1, NutriSfxType.Talk3 },
                    NutriSfxType.Talk3 => new[] { NutriSfxType.Talk1, NutriSfxType.Talk2 },
                    _ => new[] { NutriSfxType.Talk1, NutriSfxType.Talk2, NutriSfxType.Talk3 }
                };

                NutriSfxType sfxType = candidates[UnityEngine.Random.Range(0, candidates.Length)];
                s_LastTalkSfx = sfxType;

                nutriService.SetAction(NutriAction.Talking);
                audioService?.PlayNutriSfx(sfxType, 0.5f);

                s_SpeechSchedule = root.schedule.Execute(() =>
                {
                    nutriService?.SetAction(NutriAction.Idle);
                    s_SpeechSchedule = null;
                }).StartingIn(1500);
            }

            var contentContainer = root.Q<VisualElement>("content-container");
            var messageContainer = root.Q<ExVisualElement>("message-container");
            var nutriImage = root.Q<Image>("nutri-image");
            var buttonsContainer = root.Q<ExVisualElement>("buttons-container");

            // Message
            if (messageContainer != null)
            {
                var text = new Unity.AppUI.UI.Text(message)
                {
                    primary = true,
                    size = TextSize.M
                };
                messageContainer.Add(text);

                if (content != null)
                {
                    content.AddToClassList("fm-nutri-dialog-content");
                    messageContainer.Add(content);
                    // Long text plus content doesn't fit: Nutri's image gives way instead of the message overflowing
                    messageContainer.AddToClassList("fm-nutri-card--with-content");
                }
            }

            // Nutri image
            if (nutriImage != null)
            {
                if (nutriTexture != null)
                {
                    nutriImage.image = nutriTexture;
                }
                else if (nutriService != null)
                {
                    nutriImage.image = nutriService.NutriCameraRenderTexture;
                }
                nutriImage.style.display = DisplayStyle.Flex;
            }

            // Buttons
            Modal modal = null;

            for (int i = 0; i < actions.Length; i++)
            {
                var action = actions[i];

                if (i > 0)
                {
                    var spacer = new Spacer { spacing = SpacerSpacing.M };
                    buttonsContainer.Add(spacer);
                }

                var button = new Unity.AppUI.UI.Button
                {
                    title = action.Label,
                    variant = action.ButtonVariant,
                    size = Size.L
                };

                button.AddToClassList("fm-button");
                button.AddToClassList("fm-button-align-left");
                button.trailingIcon = "fm-arrow-right";

                var capturedAction = action;
                button.clicked += () =>
                {
                    if (s_SpeechSchedule != null)
                    {
                        s_SpeechSchedule.Pause();
                        s_SpeechSchedule = null;
                    }

                    if (nutriService != null)
                    {
                        nutriService.SetAction(NutriAction.Idle);
                        if (!FMNutriView.HasActiveViews)
                        {
                            nutriService.SetCameraActive(false);
                            nutriService.SetActive(false);
                        }
                    }

                    root.RemoveFromClassList("fm-nutri-dialog--visible");
                    root.AddToClassList("fm-nutri-dialog--exit");
                    root.schedule.Execute(() =>
                    {
                        capturedAction.Callback?.Invoke();
                        modal?.Dismiss(DismissType.Action);
                    }).StartingIn(200);
                };

                buttonsContainer.Add(button);
            }

            App.current?.services?.GetService<IThemeService>()?.ApplySafeAreaPadding(contentContainer, true, false, false, false);

            // Final spacer
            var finalSpacer = new Spacer { spacing = SpacerSpacing.XL };
            buttonsContainer.Add(finalSpacer);

            var panelRoot = App.current.rootVisualElement;
            modal = Modal.Build(panelRoot, root);
            modal.SetFullScreenMode(ModalFullScreenMode.FullScreenTakeOver);
            modal.dismissed += (m, dismissType) =>
            {
                if (s_SpeechSchedule != null)
                {
                    s_SpeechSchedule.Pause();
                    s_SpeechSchedule = null;
                }

                if (nutriService != null)
                {
                    nutriService.SetAction(NutriAction.Idle);
                    if (!FMNutriView.HasActiveViews)
                    {
                        nutriService.SetCameraActive(false);
                        nutriService.SetActive(false);
                    }
                }

                // After the pressed button's callback: buttons run it before dismissing
                onDismissed?.Invoke();
            };
            modal.Show();

            root.schedule.Execute(() => root.AddToClassList("fm-nutri-dialog--visible")).StartingIn(50);

        }

        /// <summary>
        /// Nutri and the message scroll together when they don't fit; the buttons stay in view below them.
        /// </summary>
        public static void ScrollAboveButtons(VisualElement root)
        {
            var scroll = new UnityEngine.UIElements.ScrollView(ScrollViewMode.Vertical)
            {
                touchScrollBehavior = UnityEngine.UIElements.ScrollView.TouchScrollBehavior.Clamped,
                horizontalScrollerVisibility = ScrollerVisibility.Hidden
            };
            scroll.AddToClassList("fm-nutri-dialog-scroll");
            scroll.Add(root.Q<VisualElement>("nutri-image"));
            scroll.Add(root.Q<VisualElement>("message-container"));
            root.Q<VisualElement>("content-container").Insert(0, scroll);
            root.AddToClassList("fm-nutri-dialog--scrolls");
        }

        public static void ShowNotAvailable(Action onAccept = null)
        {
            Show(
                message: "@UI:NUTRI_MSG_NOT_AVAILABLE_YET",
                actions: new[]
                {
                    new FMDialogAction("@UI:TXT_ACCEPT", onAccept, ButtonVariant.Accent)
                }
            );

        }
    }
}
