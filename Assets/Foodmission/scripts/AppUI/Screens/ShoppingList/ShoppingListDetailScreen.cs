using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading.Tasks;

using Newtonsoft.Json;

using UnityEngine;
using UnityEngine.Accessibility;

using eu.foodmission.platform.Components;

using Unity.AppUI.MVVM;
using Unity.AppUI.Navigation;
using Unity.AppUI.Navigation.Generated;
using Unity.AppUI.UI;

using UnityEngine.Scripting;
using UnityEngine.UIElements;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using Unity.AppUI.Core;

namespace eu.foodmission.platform
{
    [Preserve]
    class ShoppingListDetailScreen : NavigationScreenBase<ShoppingListDetailViewModel>
    {

        protected override bool ApplySafeAreaBottom => false;
        protected override bool ApplySafeAreaLeft => false;
        protected override bool ApplySafeAreaRight => false;
        protected override bool ApplySafeAreaTop => false;
        // Title, search and auto-add stay on top: only the items (or the open search list) scroll
        protected override bool IsFixedContent => true;


        private VisualElement _itemsContainer;
        private Unity.AppUI.UI.ActionButton _changeListButton;

        private Text _emptyState;
        private Heading _listTitle;
        private Text _progressLabel;
        private Unity.AppUI.UI.Checkbox _autoAddCheckbox;
        private Text _autoAddLabel;
        private Unity.AppUI.UI.ActionButton _resetButton;
        private EventCallback<ChangeEvent<CheckboxState>> _autoAddCheckboxCallback;
        private AccessibilityNode _autoAddToggleNode;
        private AccessibilityNode _resetButtonNode;
        private FMSearchOrCategoryField _searchCategoryField;
        private VisualElement _root;
        private VisualElement _header;
        private ScrollView _itemsScroll;
        private bool _headerCollapsed;
        private float _headerExpandedHeight;

        // Items scrolled past this offset fold the title row away (search block stays on top)
        private const float HeaderCollapseOffset = 24f;
        // Back within this offset of the top, the title row comes back
        private const float HeaderExpandOffset = 1f;



        public ShoppingListDetailScreen()
        {
            InitializeComponent(App.current.services
                .GetRequiredService<ITemplateService>()
                .Get(TemplateAddresses.ShoppingListDetail));
            CacheUIElements();
        }

        private void CacheUIElements()
        {
            _itemsContainer = contentContainer.Q<VisualElement>("items-container");
            _changeListButton = contentContainer.Q<Unity.AppUI.UI.ActionButton>("change-list-button");
            _emptyState = contentContainer.Q<Text>("empty-state");
            _listTitle = contentContainer.Q<Heading>("list-title");
            _searchCategoryField = contentContainer.Q<FMSearchOrCategoryField>("search-category-field");
            _root = contentContainer.Q<VisualElement>("root");
            _header = contentContainer.Q<VisualElement>("header-row");
            _itemsScroll = contentContainer.Q<ScrollView>("scroll-view");
            _progressLabel = contentContainer.Q<Text>("progress-label");
            _autoAddCheckbox = contentContainer.Q<Unity.AppUI.UI.Checkbox>("auto-add-pantry-checkbox");
            _autoAddLabel = contentContainer.Q<Text>("auto-add-label");
            _resetButton = contentContainer.Q<Unity.AppUI.UI.ActionButton>("reset-list-button");
        }

        public override async void OnEnter(NavController controller, NavDestination destination, Argument[] args)
        {
            base.OnEnter(controller, destination, args);

            try
            {
                string listId = null;
                string listTitle = null;

                if (args != null)
                {
                    foreach (Argument arg in args)
                    {
                        if (arg.name == "listId")
                            listId = arg.value?.ToString();
                        else if (arg.name == "listTitle")
                            listTitle = arg.value?.ToString();
                    }
                }

                if (!string.IsNullOrEmpty(listId))
                {
                    await _viewModel.LoadAsync(listId, listTitle);
                }
                // else: returning from overlay — state is already preserved, no reload needed.
            }
            catch (Exception ex)
            {
                Debug.LogError($"[{GetType().Name}] OnEnter failed: {ex.Message}");
            }
        }

        protected override void OnViewModelBound()
        {
            base.OnViewModelBound();

            _listTitle.RegisterCallback<ClickEvent>(_ => ShowRenameDialog());

            if (_itemsScroll != null)
            {
                _itemsScroll.verticalScroller.valueChanged += OnItemsScrolled;
            }
            _header?.RegisterCallback<TransitionEndEvent>(OnHeaderTransitionEnd);

            if (_changeListButton != null)
            {
                _changeListButton.clicked += OnChangeListClicked;
            }
            else
            {
                Debug.LogError($"[{GetType().Name}] _changeListButton is null. Check the UI template.");
            }

            if (_searchCategoryField != null)
            {
                _searchCategoryField.OpenFoodInfoOnSelect = true;
                _searchCategoryField.SearchFoodsAsync = (query, page, includeGeneric, includeProducts) =>
                    _viewModel.SearchFoodsPageAsync(query, page, includeGeneric, includeProducts);
                _searchCategoryField.GetFoodGroupsAsync = () => _viewModel.GetFoodGroupsAsync();
                _searchCategoryField.SearchByFoodGroupAsync = (foodGroup, page, pageSize) => _viewModel.SearchByFoodGroupAsync(foodGroup, page, pageSize);
                _searchCategoryField.OnProductConfirmed = async (product, qty, unit) =>
                {
                    await SafeImportAndAddItemAsync(product, qty ?? 1f, unit ?? UnitCodes.Default);
                    RebuildItems();
                };
                _searchCategoryField.OnGenericFoodConfirmed = async (food, qty, unit) =>
                {
                    await SafeAddGenericFoodItemAsync(food, qty ?? 1f, unit ?? UnitCodes.Default);
                    RebuildItems();
                };

                _searchCategoryField.ImportFromBarcodeAsync = barcode => _viewModel.ImportByBarcodeAsync(barcode);
                _searchCategoryField.OnTextChanged = text => _viewModel.FilterText = text;
                _searchCategoryField.OnProductInfoRequested = product =>
                {
                    FoodInfoOverlay.Show(this, FoodInfoType.Product, product.id, "shoppingList",
                        JsonConvert.SerializeObject(product),
                        () => _viewModel?.CheckPendingFoodInfoAddRequest());
                };
                _searchCategoryField.OnGenericFoodInfoRequested = genericFood =>
                {
                    FoodInfoOverlay.Show(this, FoodInfoType.Generic, genericFood.id, "shoppingList",
                        JsonConvert.SerializeObject(genericFood),
                        () => _viewModel?.CheckPendingFoodInfoAddRequest());
                };

                _searchCategoryField.OnPopoverVisibilityChanged += isVisible =>
                {
                    // While the categories / results are open they take the room of the items and the auto-add row
                    _root?.EnableInClassList("fm-sld--searching", isVisible);
                };
            }

            if (_autoAddLabel != null)
            {
                _autoAddLabel.text = LocalizationSettings.StringDatabase.GetLocalizedString("UI", "ADD_TO_PANTRY");
            }

            if (_autoAddCheckbox != null)
            {
                _autoAddCheckbox.value = _viewModel.AutoAddToPantry ? CheckboxState.Checked : CheckboxState.Unchecked;
                _autoAddCheckboxCallback = evt =>
                {
                    bool enabled = evt.newValue == CheckboxState.Checked;
                    _viewModel.AutoAddToPantry = enabled;
                    _ = SafeSyncAutoAddToPantryAsync(enabled);
                };
                _autoAddCheckbox.RegisterValueChangedCallback(_autoAddCheckboxCallback);
            }

            if (_resetButton != null)
            {
                _resetButton.clicked += OnResetClicked;
            }

            _viewModel.OnPantryItemAdded += OnPantryItemAdded;

            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
            UpdateLoadingState();
            UpdateErrorState();
            UpdateListTitle();
        }

        protected override void OnViewModelUnbinding()
        {
            if (_itemsScroll != null)
            {
                _itemsScroll.verticalScroller.valueChanged -= OnItemsScrolled;
            }
            _header?.UnregisterCallback<TransitionEndEvent>(OnHeaderTransitionEnd);

            if (_changeListButton != null)
            {
                _changeListButton.clicked -= OnChangeListClicked;
                _changeListButton = null;
            }
            if (_autoAddCheckbox != null && _autoAddCheckboxCallback != null)
            {
                _autoAddCheckbox.UnregisterValueChangedCallback(_autoAddCheckboxCallback);
            }
            if (_resetButton != null)
            {
                _resetButton.clicked -= OnResetClicked;
            }
            if (_viewModel != null)
            {
                _viewModel.OnPantryItemAdded -= OnPantryItemAdded;
            }
            _autoAddCheckbox = null;
            _autoAddCheckboxCallback = null;
            _autoAddLabel = null;
            _resetButton = null;
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
            base.OnViewModelUnbinding();
        }

        // --------------------------------------------------------------------
        // Collapsing title row
        // --------------------------------------------------------------------

        private void OnItemsScrolled(float offset)
        {
            if (_header == null)
            {
                return;
            }

            if (!_headerCollapsed && offset > HeaderCollapseOffset && StaysScrollableWithoutHeader())
            {
                CollapseHeader();
            }
            else if (_headerCollapsed && offset <= HeaderExpandOffset)
            {
                ExpandHeader();
            }
        }

        // Folding the row gives its height to the list: if the list would then fit, the offset clamps
        // back to the top and the row would open again, so it only folds when there is room to spare
        private bool StaysScrollableWithoutHeader()
        {
            float content = _itemsScroll.contentContainer.layout.height;
            float viewport = _itemsScroll.contentViewport.layout.height;
            float header = _header.layout.height + _header.resolvedStyle.marginTop;
            return content - viewport - header > HeaderCollapseOffset;
        }

        private void CollapseHeader()
        {
            _headerCollapsed = true;
            _headerExpandedHeight = _header.layout.height;
            // Folded and transparent, the title and the menu must not take taps either
            _header.SetEnabled(false);
            // Height transitions need a number on both ends: pin the current height, fold it next frame
            _header.style.height = _headerExpandedHeight;
            _header.schedule.Execute(() =>
            {
                if (_headerCollapsed)
                {
                    _header.style.height = 0;
                    _header.AddToClassList("fm-sld-header--collapsed");
                }
            });
        }

        private void ExpandHeader()
        {
            _headerCollapsed = false;
            _header.RemoveFromClassList("fm-sld-header--collapsed");
            _header.SetEnabled(true);
            _header.style.height = _headerExpandedHeight;
        }

        private void OnHeaderTransitionEnd(TransitionEndEvent evt)
        {
            // Open again: back to auto, so the row follows text size changes
            if (!_headerCollapsed && evt.target == _header)
            {
                _header.style.height = StyleKeyword.Null;
            }
        }

        private void OnViewModelPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(_viewModel.Items))
            {
                RebuildItems();
            }
            else if (e.PropertyName == nameof(_viewModel.IsLoadingItems))
            {
                UpdateLoadingState();
            }
            else if (e.PropertyName == nameof(_viewModel.ErrorMessage))
            {
                UpdateErrorState();
            }
            else if (e.PropertyName == nameof(_viewModel.ErrorDetail))
            {
                UpdateApiErrorState();
            }
            else if (e.PropertyName == nameof(_viewModel.ListName))
            {
                UpdateListTitle();
            }
        }

        // --------------------------------------------------------------------
        // Accessibility
        // --------------------------------------------------------------------

        protected override void SetupAccessibilityNodes()
        {
            base.SetupAccessibilityNodes();
            if (_accessibilityHierarchy == null) return;

            var h = _accessibilityHierarchy;

            if (_autoAddCheckbox != null)
            {
                _autoAddToggleNode = h.AddNode(LocalizationSettings.StringDatabase.GetLocalizedString("UI", "ADD_TO_PANTRY"));
                _autoAddToggleNode.role = AccessibilityRole.Toggle;
                _autoAddToggleNode.frameGetter = MakeElementFrameGetter(_autoAddCheckbox);
            }
            if (_resetButton != null)
            {
                _resetButtonNode = CreateButtonNode(h, _resetButton, LocalizationSettings.StringDatabase.GetLocalizedString("UI", "RESET_LIST"));
            }
        }

        protected override void TeardownAccessibilityNodes()
        {
            _autoAddToggleNode = null;
            _resetButtonNode = null;
            base.TeardownAccessibilityNodes();
        }

        private AccessibilityNode CreateButtonNode(AccessibilityHierarchy hierarchy, VisualElement button, string label)
        {
            if (button == null) return null;
            var node = hierarchy.AddNode(label);
            node.role = AccessibilityRole.Button;
            if (!button.enabledSelf) node.state = AccessibilityState.Disabled;
            node.frameGetter = () =>
            {
                if (button.panel == null) return Rect.zero;
                var r = button.worldBound;
                var s = button.panel.scaledPixelsPerPoint;
                return new Rect(r.position * s, r.size * s);
            };
            node.invoked += () =>
            {
                using var evt = NavigationSubmitEvent.GetPooled();
                evt.target = button;
                button.SendEvent(evt);
                return true;
            };
            return node;
        }

        private static Func<Rect> MakeElementFrameGetter(VisualElement element)
        {
            return () =>
            {
                if (element == null || element.panel == null) return Rect.zero;
                var r = element.worldBound;
                var s = element.panel.scaledPixelsPerPoint;
                return new Rect(r.position * s, r.size * s);
            };
        }

        private async void OnClearCheckedClicked()
        {
            try
            {
                await _viewModel.ClearCheckedItemsAsync();
            }
            catch (Exception ex)
            {
                Debug.LogError($"[{GetType().Name}] ClearCheckedItemsAsync failed: {ex.Message}");
            }
        }

        private async Task SafeSyncAutoAddToPantryAsync(bool value)
        {
            try
            {
                await _viewModel.SyncAutoAddToPantryAsync(value);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[{GetType().Name}] SyncAutoAddToPantryAsync failed: {ex.Message}");
            }
        }

        private void OnResetClicked()
        {
            FMDialog.ShowConfirm(
                this,
                LocalizationSettings.StringDatabase.GetLocalizedString("UI", "RESET_LIST_CONFIRM_TITLE"),
                LocalizationSettings.StringDatabase.GetLocalizedString("UI", "RESET_LIST_CONFIRM_DESC"),
                onConfirm: () => _ = SafeResetListAsync(),
                confirmLabel: "@UI:CONFIRM");
        }

        private async Task SafeResetListAsync()
        {
            try
            {
                await _viewModel.ResetListAsync();
                RebuildItems();
            }
            catch (Exception ex)
            {
                Debug.LogError($"[{GetType().Name}] ResetListAsync failed: {ex.Message}");
            }
        }

        private void OnPantryItemAdded(string foodName)
        {
            Toast.Build(this, LocalizationSettings.StringDatabase.GetLocalizedString("UI", "ITEM_ADDED_TO_PANTRY"), NotificationDuration.Short)
                .SetStyle(NotificationStyle.Positive)
                .SetPosition(PopupNotificationPlacement.Bottom)
                .Show();
        }

        private void UpdateResetButtonState()
        {
            int checkedCount = 0;
            if (_viewModel.Items != null)
            {
                foreach (var v in _viewModel.Items)
                {
                    if (v.Item.@checked) checkedCount++;
                }
            }
            if (_resetButton != null) _resetButton.SetEnabled(checkedCount > 0);
        }

        private void RebuildItems()
        {
            Debug.Log($"[{GetType().Name}] RebuildItems - Rebuilding items, count: {_viewModel.Items?.Count ?? 0}");
            _itemsContainer.Clear();

            _emptyState.style.display = DisplayStyle.None;

            if (_viewModel.Items == null || _viewModel.Items.Count == 0)
            {
                _emptyState.style.display = DisplayStyle.Flex;
                UpdateProgress();
                UpdateResetButtonState();
                return;
            }

            UpdateProgress();
            UpdateResetButtonState();

            foreach (ShoppingListItemView view in _viewModel.Items)
            {
                ShoppingListItemView captured = view;

                FMItemShoppingListDetail item = new FMItemShoppingListDetail { Text = captured.FoodName };

                item.Checkbox.value = captured.Item.@checked ? CheckboxState.Checked : CheckboxState.Unchecked;
                item.Checkbox.RegisterValueChangedCallback(evt => _ = SafeToggleItemAsync(captured.Item.id));
                item.EditButton.clicked += () => ShowEditItemDialog(captured);
                item.RemoveButton.clicked += () => _ = SafeDeleteItemAsync(captured.Item.id);
                item.OpenButton.clicked += () =>
                {
                    if (!string.IsNullOrEmpty(captured.Item.foodProductId))
                    {
                        FoodInfoOverlay.Show(this, FoodInfoType.Product, captured.Item.foodProductId, "none");
                    }
                    else if (!string.IsNullOrEmpty(captured.Item.genericFoodId))
                    {
                        FoodInfoOverlay.Show(this, FoodInfoType.Generic, captured.Item.genericFoodId, "none");
                    }
                };
                _itemsContainer.Add(item);
            }
        }

        private void UpdateLoadingState()
        {
            bool isLoading = _viewModel.IsLoadingItems;
            if (isLoading)
                ShowLoadingOverlay();
            else
                HideLoadingOverlay();
        }

        private void UpdateErrorState()
        {
            if (!string.IsNullOrEmpty(_viewModel.ErrorMessage))
            {
                Toast.Build(this, _viewModel.ErrorMessage, NotificationDuration.Long)
                    .SetStyle(NotificationStyle.Negative)
                    .SetPosition(PopupNotificationPlacement.Bottom)
                    .Show();
            }
        }

        private void UpdateListTitle()
        {
            if (_listTitle != null && !string.IsNullOrWhiteSpace(_viewModel.ListName))
            {
                _listTitle.text = _viewModel.ListName;
            }
        }

        private void UpdateProgress()
        {
            int total = _viewModel.Items?.Count ?? 0;
            int checked_ = 0;
            if (_viewModel.Items != null)
            {
                foreach (var v in _viewModel.Items)
                {
                    if (v.Item.@checked) checked_++;
                }
            }

            if (_progressLabel != null)
            {
                _progressLabel.text = total > 0 ? $"{checked_}/{total}" : "";
            }

        }

        private void ShowRenameDialog()
        {
            var container = new VisualElement();
            container.style.flexDirection = FlexDirection.Column;

            var nameField = new Unity.AppUI.UI.TextField
            {
                placeholder = LocalizationSettings.StringDatabase.GetLocalizedString("UI", "LIST_NAME_PLACEHOLDER"),
                value = _viewModel.ListName
            };

            container.Add(nameField);

            FMDialog.ShowCustom(
                this,
                "@UI:RENAME_LIST",
                container,
                new FMDialogAction("@UI:TXT_CANCEL", null),
                new FMDialogAction("@UI:SAVE", () =>
                {
                    _ = SafeRenameListAsync(nameField.value);
                }, ButtonVariant.Accent));
        }

        private void ShowEditItemDialog(ShoppingListItemView captured)
        {
            var panel = new FMQuantityUnitPanel();
            panel.SetQuantityWithoutNotify(captured.Item.quantity);
            panel.SetUnitWithoutNotify(captured.Item.unit ?? "");

            string editItemId = captured.Item.id;
            FMDialog.ShowCustom(
                this,
                LocalizationSettings.StringDatabase.GetLocalizedString("UI", "EDIT_ITEM_TITLE", new object[] { captured.FoodName }),
                panel,
                new FMDialogAction("@UI:TXT_CANCEL", null),
                new FMDialogAction("@UI:SAVE", () =>
                {
                    _ = SafeUpdateItemAsync(editItemId, panel.Quantity, panel.Unit);
                }, ButtonVariant.Accent));
        }

        private void UpdateApiErrorState()
        {
            if (_viewModel.ErrorDetail != null)
            {
                FMDialog.ShowApiError(this, LocalizationSettings.StringDatabase.GetLocalizedString("UI", "ERROR_TITLE"), _viewModel.ErrorDetail);
                _viewModel.ErrorDetail = null;
            }
        }

        private async Task SafeImportAndAddItemAsync(OpenFoodFactsProduct product, float qty, string unit)
        {
            try
            {
                await _viewModel.ImportAndAddItemAsync(product, qty, unit);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[{GetType().Name}] ImportAndAddItemAsync failed: {ex.Message}");
            }
        }

        private async Task SafeAddGenericFoodItemAsync(GenericFood food, float qty, string unit)
        {
            try
            {
                await _viewModel.AddGenericFoodItemAsync(food, qty, unit);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[{GetType().Name}] AddGenericFoodItemAsync failed: {ex.Message}");
            }
        }

        private async Task SafeToggleItemAsync(string itemId)
        {
            try
            {
                await _viewModel.ToggleItemAsync(itemId);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[{GetType().Name}] ToggleItemAsync failed: {ex.Message}");
            }
        }

        private async Task SafeDeleteItemAsync(string itemId)
        {
            try
            {
                await _viewModel.DeleteItemAsync(itemId);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[{GetType().Name}] DeleteItemAsync failed: {ex.Message}");
            }
        }

        private async Task SafeRenameListAsync(string name)
        {
            try
            {
                await _viewModel.RenameListAsync(name);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[{GetType().Name}] RenameListAsync failed: {ex.Message}");
            }
        }

        private async Task SafeUpdateItemAsync(string itemId, float quantity, string unit)
        {
            try
            {
                await _viewModel.UpdateItemAsync(itemId, quantity, unit);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[{GetType().Name}] UpdateItemAsync failed: {ex.Message}");
            }
        }

        private void OnChangeListClicked()
        {
            Debug.Log($"[{GetType().Name}] OnChangeListClicked - Navigating to shopping list selection screen");
            _navController?.Navigate(Actions.go_to_shopping_list);
        }
    }
}
