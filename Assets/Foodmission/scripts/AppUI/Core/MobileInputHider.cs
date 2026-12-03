using UnityEngine;
using UnityEngine.UIElements;

namespace eu.foodmission.platform
{
    /// <summary>
    /// Hides the native text box Unity shows above the soft keyboard on iOS/Android (issue #128): users
    /// typed into the app field while the text actually went into that extra box. Sets
    /// <see cref="TextInputBaseField{T}.hideMobileInput"/> on the field that is about to open the
    /// keyboard, so text is typed straight into the app field. Attached once to the panel root,
    /// so it covers every field (App UI TextField/TextArea wrap a UI Toolkit TextField), popups
    /// included. Runs on PointerDown and FocusIn (TrickleDown), before the field opens the keyboard.
    /// </summary>
    public sealed class MobileInputHider
    {
        private VisualElement _root;

        public static bool Apply(VisualElement target)
        {
            var field = FindField(target);
            if (field == null)
            {
                return false;
            }

            field.hideMobileInput = true;
            return true;
        }

        public void Attach(VisualElement root)
        {
            if (root == null)
            {
                Debug.LogError("[MobileInputHider] Root element is null");
                return;
            }

            if (root.panel != null)
            {
                Register(root.panel.visualTree);
            }
            else
            {
                root.RegisterCallback<AttachToPanelEvent>(OnRootAttachedToPanel);
            }
        }

        private void OnRootAttachedToPanel(AttachToPanelEvent evt)
        {
            ((VisualElement)evt.target).UnregisterCallback<AttachToPanelEvent>(OnRootAttachedToPanel);
            Register(evt.destinationPanel.visualTree);
        }

        private void Register(VisualElement root)
        {
            _root = root;
            _root.RegisterCallback<PointerDownEvent>(OnPointerDown, TrickleDown.TrickleDown);
            _root.RegisterCallback<FocusInEvent>(OnFocusIn, TrickleDown.TrickleDown);
        }

        private static void OnPointerDown(PointerDownEvent evt)
        {
            Apply(evt.target as VisualElement);
        }

        private static void OnFocusIn(FocusInEvent evt)
        {
            Apply(evt.target as VisualElement);
        }

        private static TextInputBaseField<string> FindField(VisualElement target)
        {
            if (target == null)
            {
                return null;
            }

            if (target is TextInputBaseField<string> field)
            {
                return field;
            }

            return target.GetFirstAncestorOfType<TextInputBaseField<string>>();
        }
    }
}
