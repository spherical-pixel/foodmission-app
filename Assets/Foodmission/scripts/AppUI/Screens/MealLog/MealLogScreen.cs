using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;

using Newtonsoft.Json;

using eu.foodmission.platform.Components;

using Unity.AppUI.Core;
using Unity.AppUI.MVVM;
using Unity.AppUI.UI;

using UnityEngine;
using UnityEngine.Accessibility;
using UnityEngine.Scripting;
using UnityEngine.UIElements;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using Unity.AppUI.Navigation;
using Unity.AppUI.Navigation.Generated;

namespace eu.foodmission.platform
{
    [Preserve]
    class MealLogScreen : NavigationScreenBase<MealLogViewModel>
    {
        protected override bool IsFixedContent => false;
        protected override bool ApplySafeAreaTop => false;
        protected override bool ApplySafeAreaBottom => false;
        protected override bool ApplySafeAreaLeft => false;
        protected override bool ApplySafeAreaRight => false;

        private VisualElement _step1;
        private VisualElement _step2;
        private VisualElement _step3;
        private VisualElement _step1Buttons;
        private FMMealDayPicker _logDayPicker;
        private VisualElement _step2Buttons;
        private VisualElement _btnBackStep2;
        private VisualElement _btnBackStep3;
        private VisualElement _step4;
        private VisualElement _btnBackStep4;
        private FormFieldItemCheckbox _reviewOnlyMissions;
        private FMMealFactsPicker _factsPicker;
        private FMButton _btnConfirmLog;
        private Unity.AppUI.UI.Checkbox _chkSavePreset;
        private VisualElement _presetResults;
        private FMButton _btnLoadPreset;
        private Unity.AppUI.UI.TextField _presetSearchField;
        private UnityEngine.UIElements.TextField _presetSearchInnerField;
        private VisualElement _presetResultsList;
        private FMSearchOrCategoryField _searchCategoryField;
        // Step 3: the product search and the saved meals/recipes panel take turns
        private bool _presetPanelOpen;
        private bool _searchPopoverOpen;
        private VisualElement _selectionAndButton;
        private VisualElement _selectedChips;
        private FMButton _btnLogSelected;
        // On = simplified log: turning it on switches to that screen
        private Unity.AppUI.UI.Toggle _toggleSimplified;
        private VisualElement _quickMealBanner;
        private VisualElement _loggedMealsZone;
        private VisualElement _mealList;
        private FMArrowStepper _dayStepper;
        private readonly List<DateTime> _stepperDates = new();
        private AccessibilityNode _logButtonNode;
        private AccessibilityNode _confirmButtonNode;
        private List<AccessibilityNode> _logDayNodes = new();
        private VisualElement _editModeBanner;
        private Unity.AppUI.UI.Text _editModeTitle;
        private FMButton _btnCancelEdit;

        public MealLogScreen()
        {
            InitializeComponent(App.current.services
                .GetRequiredService<ITemplateService>()
                .Get(TemplateAddresses.MealLog));
            CacheUIElements();
        }

        private void CacheUIElements()
        {
            _step1 = contentContainer.Q<VisualElement>("step-1");
            _step2 = contentContainer.Q<VisualElement>("step-2");
            _step3 = contentContainer.Q<VisualElement>("step-3");
            _step1Buttons = contentContainer.Q<VisualElement>("step-1-buttons");
            _logDayPicker = contentContainer.Q<FMMealDayPicker>("log-day-picker");
            _logDayPicker?.Title.AddToClassList("fm-ml-day-picker-title");
            _step2Buttons = contentContainer.Q<VisualElement>("step-2-buttons");
            _btnBackStep2 = contentContainer.Q<VisualElement>("btn-back-step-2");
            _btnBackStep3 = contentContainer.Q<VisualElement>("btn-back-step-3");
            _step4 = contentContainer.Q<VisualElement>("step-4");
            _btnBackStep4 = contentContainer.Q<VisualElement>("btn-back-step-4");
            _reviewOnlyMissions = contentContainer.Q<FormFieldItemCheckbox>("review-only-missions");
            _btnConfirmLog = contentContainer.Q<FMButton>("btn-confirm-log");
            VisualElement reviewFacts = contentContainer.Q<VisualElement>("review-facts");
            if (reviewFacts != null)
            {
                _factsPicker = new FMMealFactsPicker();
                reviewFacts.Add(_factsPicker);
            }
            _chkSavePreset = contentContainer.Q<Unity.AppUI.UI.Checkbox>("chk-save-preset");
            _presetResults = contentContainer.Q<VisualElement>("preset-results");
            _btnLoadPreset = contentContainer.Q<FMButton>("btn-load-preset");
            _presetSearchField = contentContainer.Q<Unity.AppUI.UI.TextField>("preset-search-field");
            _presetResultsList = contentContainer.Q<VisualElement>("preset-results-list");
            _searchCategoryField = contentContainer.Q<FMSearchOrCategoryField>("search-category-field");
            _selectionAndButton = contentContainer.Q<VisualElement>("selection-and-button");
            _selectedChips = contentContainer.Q<VisualElement>("selected-chips");
            _btnLogSelected = contentContainer.Q<FMButton>("btn-log-selected");
            _toggleSimplified = contentContainer.Q<Unity.AppUI.UI.Toggle>("toggle-simplified");
            _quickMealBanner = contentContainer.Q<VisualElement>("quick-meal-banner");
            _loggedMealsZone = contentContainer.Q<VisualElement>("logged-meals-zone");
            _mealList = contentContainer.Q<VisualElement>("list-meals-today");
            _dayStepper = contentContainer.Q<FMArrowStepper>("day-stepper");
            _editModeBanner = contentContainer.Q<VisualElement>("edit-mode-banner");
            _editModeTitle = contentContainer.Q<Unity.AppUI.UI.Text>("edit-mode-title");
            _btnCancelEdit = contentContainer.Q<FMButton>("btn-cancel-edit");

            if (_toggleSimplified != null)
            {
                _toggleSimplified.RegisterValueChangedCallback(evt =>
                {
                    if (evt.newValue)
                    {
                        MealLogHelpers.SwitchLogMode(_navController, Destinations.quick_meallog, () => _viewModel?.NavigateToQuickMealLog());
                    }
                });
            }
        }

        public override void OnEnter(NavController controller, NavDestination destination, Argument[] args)
        {
            // Rebuilt on every entry (the week ends today, labels follow the language), before base.OnEnter
            // sets up the accessibility nodes of the chips
            _logDayPicker?.Build(DateTime.Now);
            // Back from the simplified log: this is the full one
            _toggleSimplified?.SetValueWithoutNotify(false);

            base.OnEnter(controller, destination, args);

            if (_logDayPicker != null && _viewModel != null)
            {
                _logDayPicker.SelectedDay = _viewModel.SelectedLogDay;
            }

            string recipeId = null;
            int mealTypeIndex = 0;
            bool eatenOut = false;
            bool hasMealType = false;

            if (args != null)
            {
                foreach (var a in args)
                {
                    if (a.name == "recipeId")
                    {
                        recipeId = a.value;
                    }
                    else if (a.name == "mealTypeIndex" && int.TryParse(a.value, out int mIdx))
                    {
                        mealTypeIndex = mIdx;
                        hasMealType = true;
                    }
                    else if (a.name == "eatenOut" && bool.TryParse(a.value, out bool eo))
                    {
                        eatenOut = eo;
                    }
                }
            }

            if (!string.IsNullOrEmpty(recipeId))
            {
                _ = SafeLoadRecipePresetAsync(recipeId, hasMealType ? mealTypeIndex : (int?)null, eatenOut);
                return;
            }

            if (args != null && args.Length >= 5)
            {
                int.TryParse(args[0].value, out int mIdx);
                bool.TryParse(args[1].value, out bool eo);
                int.TryParse(args[2].value, out int foodTypeInt);
                FoodInfoType foodType = (FoodInfoType)foodTypeInt;
                string foodId = args[3].value;
                string foodName = args[4].value;

                _viewModel?.InitializeForQuickAdd(mIdx, eo, foodType, foodId, foodName);
                UpdateStepVisibility();
                RebuildSelectedChips();
            }

            // Refresh logs on screen entry so edits made in QuickMealLog are immediately visible
            _ = _viewModel?.LoadTodayAsync();
        }

        private async Task SafeLoadRecipePresetAsync(string recipeId, int? mealTypeIndex = null, bool eatenOut = false)
        {
            try
            {
                if (_viewModel != null)
                {
                    await _viewModel.LoadRecipePresetAsync(recipeId, mealTypeIndex, eatenOut);
                    ResetStep3VisualState();
                    UpdateStepVisibility();
                    RebuildSelectedChips();
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"[MealLogScreen] SafeLoadRecipePresetAsync: {ex}");
            }
        }


        protected override void OnViewModelBound()
        {
            base.OnViewModelBound();

            _btnLogSelected.clicked += OnLogSelectedClicked;
            _btnBackStep2?.RegisterCallback<ClickEvent>(OnBackClicked);
            _btnBackStep3?.RegisterCallback<ClickEvent>(OnBackClicked);
            _btnBackStep4?.RegisterCallback<ClickEvent>(OnBackClicked);
            if (_btnConfirmLog != null)
            {
                _btnConfirmLog.clicked += OnConfirmLogClicked;
            }
            _reviewOnlyMissions?.RegisterCallback<ChangeEvent<CheckboxState>>(OnReviewOnlyMissionsChanged);
            if (_logDayPicker != null)
            {
                _logDayPicker.DaySelected += OnLogDaySelected;
            }
            if (_factsPicker != null)
            {
                _factsPicker.SectionToggled += OnFactSectionToggled;
                _factsPicker.ItemToggled += OnFactToggled;
                _factsPicker.SwapSelected += OnFactSwapSelected;
            }
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;

            _viewModel.OnConfirmUpdateRequired += OnConfirmUpdateRequired;

            if (_btnCancelEdit != null)
                _btnCancelEdit.clicked += OnCancelEditClicked;

            UpdateStepVisibility();
            UpdateSavePresetCheckboxVisibility();
            UpdateEditModeUI();

            if (_chkSavePreset != null)
            {
                _chkSavePreset.value = _viewModel.SaveAsPreset ? CheckboxState.Checked : CheckboxState.Unchecked;
                _chkSavePreset.RegisterValueChangedCallback(OnSavePresetChanged);
            }


            if (_btnLoadPreset != null)
                _btnLoadPreset.clicked += OnLoadPresetClicked;

            _presetSearchField?.schedule.Execute(() =>
            {
                _presetSearchInnerField = _presetSearchField.Q<UnityEngine.UIElements.TextField>();
                if (_presetSearchInnerField != null)
                    _presetSearchInnerField.RegisterValueChangedCallback(OnPresetSearchChanged);
            }).ExecuteLater(0);

            if (_searchCategoryField != null)
            {
                _searchCategoryField.OpenFoodInfoOnSelect = true;
                _searchCategoryField.SearchFoodsAsync = (query, page, includeGeneric, includeProducts) =>
                    _viewModel.SearchFoodsPageAsync(query, page, includeGeneric, includeProducts);
                _searchCategoryField.GetFoodGroupsAsync = () => _viewModel.GetFoodGroupsAsync();
                _searchCategoryField.SearchByFoodGroupAsync = (foodGroup, page, pageSize) => _viewModel.SearchByFoodGroupAsync(foodGroup, page, pageSize);
                _searchCategoryField.OnProductConfirmed = async (product, qty, unit) =>
                {
                    await _viewModel.AddProductItem(product, qty, unit);
                };
                _searchCategoryField.OnGenericFoodConfirmed = async (food, qty, unit) =>
                {
                    await _viewModel.AddGenericFoodItem(food, qty, unit);
                };
                _searchCategoryField.ImportFromBarcodeAsync = barcode => _viewModel.ImportByBarcodeAsync(barcode);
                _searchCategoryField.OnProductInfoRequested = product =>
                {
                    FoodInfoOverlay.Show(this, FoodInfoType.Product, product.id, "mealLog",
                        JsonConvert.SerializeObject(product),
                        () => _viewModel?.CheckPendingFoodInfoAddRequest());
                };
                _searchCategoryField.OnGenericFoodInfoRequested = genericFood =>
                {
                    FoodInfoOverlay.Show(this, FoodInfoType.Generic, genericFood.id, "mealLog",
                        JsonConvert.SerializeObject(genericFood),
                        () => _viewModel?.CheckPendingFoodInfoAddRequest());
                };
                _searchCategoryField.OnPopoverVisibilityChanged += OnPopoverVisibilityChanged;
            }

            _viewModel.InitializeAsync().ContinueWith(t =>
            {
                if (t.IsFaulted)
                {
                    Debug.LogError($"[{GetType().Name}] InitializeAsync failed: {t.Exception?.InnerException?.Message}");

                }
                else
                {
                    ExecuteOnMainThread(() =>
                    {
                        RebuildTypeButtons();
                        RebuildSourceButtons();
                        UpdateStepVisibility();
                    });
                }
            });

            SetupDayStepper();
            RebuildMealCards();

            _viewModel.LoadTodayAsync().ContinueWith(t =>
            {
                if (t.IsFaulted)
                {
                    Debug.LogError($"[{GetType().Name}] LoadTodayAsync failed: {t.Exception?.InnerException?.Message}");
                }
            }, TaskContinuationOptions.OnlyOnFaulted);
        }

        protected override void OnViewModelUnbinding()
        {
            _dayStepper?.UnregisterValueChangedCallback(OnDayChanged);
            _viewModel.DisposeSearchCts();
            _btnLogSelected.clicked -= OnLogSelectedClicked;
            _btnBackStep2?.UnregisterCallback<ClickEvent>(OnBackClicked);
            _btnBackStep3?.UnregisterCallback<ClickEvent>(OnBackClicked);
            _btnBackStep4?.UnregisterCallback<ClickEvent>(OnBackClicked);
            if (_btnConfirmLog != null)
            {
                _btnConfirmLog.clicked -= OnConfirmLogClicked;
            }
            _reviewOnlyMissions?.UnregisterCallback<ChangeEvent<CheckboxState>>(OnReviewOnlyMissionsChanged);
            if (_logDayPicker != null)
            {
                _logDayPicker.DaySelected -= OnLogDaySelected;
            }
            if (_factsPicker != null)
            {
                _factsPicker.SectionToggled -= OnFactSectionToggled;
                _factsPicker.ItemToggled -= OnFactToggled;
                _factsPicker.SwapSelected -= OnFactSwapSelected;
            }

            _viewModel.OnConfirmUpdateRequired -= OnConfirmUpdateRequired;

            if (_btnCancelEdit != null)
                _btnCancelEdit.clicked -= OnCancelEditClicked;

            if (_searchCategoryField != null)
                _searchCategoryField.OnPopoverVisibilityChanged -= OnPopoverVisibilityChanged;

            if (_chkSavePreset != null)
            {
                _chkSavePreset.UnregisterValueChangedCallback(OnSavePresetChanged);
            }

            if (_btnLoadPreset != null)
                _btnLoadPreset.clicked -= OnLoadPresetClicked;

            if (_presetSearchInnerField != null)
            {
                _presetSearchInnerField.UnregisterValueChangedCallback(OnPresetSearchChanged);
                _presetSearchInnerField = null;
            }

            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
            base.OnViewModelUnbinding();
        }

        private void OnSavePresetChanged(ChangeEvent<CheckboxState> evt)
        {
            _viewModel.SaveAsPreset = evt.newValue == CheckboxState.Checked;
        }

        private void OnLogDaySelected(DateTime day)
        {
            _viewModel?.SetLogDay(day);
        }

        private void OnCancelEditClicked()
        {
            _viewModel?.CancelEdit();
            UpdateEditModeUI();
            UpdateStepVisibility();
        }

        private void UpdateEditModeUI()
        {
            if (_viewModel == null) return;
            bool isEditing = _viewModel.IsEditing;
            _editModeBanner?.EnableInClassList("visible", isEditing);
            UpdateQuickMealBannerVisibility();
            // An edited log keeps its original day
            _logDayPicker?.EnableInClassList("fm-meal-day-picker--hidden", isEditing);

            if (isEditing && _editModeTitle != null)
            {
                string mealName = _viewModel.EditingMealLog?.meal?.name;
                if (!string.IsNullOrEmpty(mealName))
                {
                    _editModeTitle.text = new LocalizedOption("UI", "EDITING_MEAL", mealName).GetText();
                }
                else
                {
                    _editModeTitle.text = LocalizationSettings.StringDatabase.GetLocalizedString("UI", "EDITING_MEAL_TITLE");
                }
            }

            if (_btnLogSelected != null)
            {
                // Editing saves right away; creating only moves on to the review step, where the meal is logged
                if (isEditing)
                {
                    _btnLogSelected.title = LocalizationSettings.StringDatabase.GetLocalizedString("UI", "SAVE_CHANGES");
                    _btnLogSelected.trailingIcon = "check";
                }
                else
                {
                    _btnLogSelected.title = LocalizationSettings.StringDatabase.GetLocalizedString("UI", "TXT_CONTINUE");
                    _btnLogSelected.trailingIcon = "fm-arrow-right";
                }
                if (_logButtonNode != null)
                {
                    _logButtonNode.label = _btnLogSelected.title;
                }
            }

            UpdateStep3Visibility();
            UpdateSavePresetCheckboxVisibility();
        }

        private void UpdateSavePresetCheckboxVisibility()
        {
            if (_chkSavePreset == null || _viewModel == null) return;
            if (_viewModel.IsEditing)
            {
                _chkSavePreset.style.display = DisplayStyle.None;
                _viewModel.SaveAsPreset = false;
                return;
            }
            bool hasPreset = _viewModel.SelectedMealPreset != null;
            _chkSavePreset.style.display = hasPreset ? DisplayStyle.None : DisplayStyle.Flex;
            if (hasPreset)
            {
                _viewModel.SaveAsPreset = false;
            }
        }



        protected override void SetupAccessibilityNodes()
        {
            base.SetupAccessibilityNodes();
            if (_accessibilityHierarchy == null) return;

            string logKey = _viewModel != null && _viewModel.IsEditing ? "SAVE_CHANGES" : "TXT_CONTINUE";
            _logButtonNode = CreateButtonNode(_accessibilityHierarchy, _btnLogSelected, LocalizationSettings.StringDatabase.GetLocalizedString("UI", logKey));
            _confirmButtonNode = CreateButtonNode(_accessibilityHierarchy, _btnConfirmLog, LocalizationSettings.StringDatabase.GetLocalizedString("UI", "MEAL_LOG_REVIEW_CONFIRM"));
            _logDayNodes = _logDayPicker?.AddAccessibilityNodes(_accessibilityHierarchy) ?? new List<AccessibilityNode>();
        }

        protected override void TeardownAccessibilityNodes()
        {
            _logButtonNode = null;
            _confirmButtonNode = null;
            _logDayNodes.Clear();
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

        private void OnViewModelPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            ExecuteOnMainThread(() =>
            {
                switch (e.PropertyName)
                {
                    case nameof(_viewModel.CurrentStep):
                        UpdateStepVisibility();
                        if (_viewModel.CurrentStep == MealLogStep.SelectingTypeOfMeal)
                        {
                            // Back on step 1 (e.g. after a save): tick what is logged now
                            _ = _viewModel.RefreshLoggedMealTypesAsync();
                        }
                        if (_viewModel.CurrentStep == MealLogStep.SelectingSource)
                            RebuildSourceButtons();
                        break;
                    case nameof(_viewModel.FactSections):
                    case nameof(_viewModel.HasMissionFacts):
                        RebuildFacts();
                        break;
                    case nameof(_viewModel.TypeOfMealOptions):
                        RebuildTypeButtons();
                        RebuildMealCards();
                        break;
                    case nameof(_viewModel.LoggedMealTypes):
                        RebuildTypeButtons();
                        break;
                    case nameof(_viewModel.PresetResults):
                        RebuildPresetResults();
                        break;
                    case nameof(_viewModel.IsSearchingPresets):
                        if (_viewModel.IsSearchingPresets)
                            ShowLoadingOverlay(LocalizationSettings.StringDatabase.GetLocalizedString("UI", "SEARCHING_PRESETS"));
                        else
                            HideLoadingOverlay();
                        break;
                    case nameof(_viewModel.SaveAsPreset):
                        if (_chkSavePreset != null)
                            _chkSavePreset.value = _viewModel.SaveAsPreset ? CheckboxState.Checked : CheckboxState.Unchecked;
                        break;
                    case nameof(_viewModel.SelectedMealPreset):
                        UpdateSavePresetCheckboxVisibility();
                        RebuildSelectedChips();
                        UpdateLogButtonState();
                        ClosePresetPanel();
                        break;


                    case nameof(_viewModel.SelectedItems):
                        RebuildSelectedChips();
                        UpdateLogButtonState();
                        break;
                    case nameof(_viewModel.IsSaving):
                        if (_viewModel.IsSaving)
                            ShowLoadingOverlay();
                        else
                            HideLoadingOverlay();
                        break;
                    case nameof(_viewModel.LastTenLogs):
                        RebuildMealCards();
                        break;
                    case nameof(_viewModel.IsEditing):
                    case nameof(_viewModel.EditingMealLog):
                        UpdateEditModeUI();
                        UpdateStepVisibility();
                        break;
                    case nameof(_viewModel.SelectedDate):
                        UpdateDayStepperSelection();
                        break;
                    case nameof(_viewModel.SelectedLogDay):
                        if (_logDayPicker != null)
                        {
                            _logDayPicker.SelectedDay = _viewModel.SelectedLogDay;
                        }
                        break;
                    case nameof(_viewModel.ErrorMessage):
                        if (!string.IsNullOrEmpty(_viewModel.ErrorMessage))
                        {
                            Toast.Build(this, _viewModel.ErrorMessage, NotificationDuration.Short).Show();
                            _viewModel.ErrorMessage = "";
                        }
                        break;
                    case nameof(_viewModel.ErrorDetail):
                        if (_viewModel.ErrorDetail != null)
                        {
                            FMDialog.ShowApiError(this, LocalizationSettings.StringDatabase.GetLocalizedString("UI", "ERROR_TITLE"), _viewModel.ErrorDetail);
                            _viewModel.ErrorDetail = null;
                        }
                        break;
                }
            });
        }

        /// <summary>
        /// The switch to the simplified log is only offered on step 1: once a meal is under way the user carries on
        /// here. A meal is edited in the log it was made with, so no switching while editing either.
        /// Never while <see cref="QuickMealLogFeature"/> is off.
        /// </summary>
        private void UpdateQuickMealBannerVisibility()
        {
            if (_viewModel == null)
            {
                return;
            }
            bool offer = QuickMealLogFeature.Enabled && !_viewModel.IsEditing && _viewModel.CurrentStep == MealLogStep.SelectingTypeOfMeal;
            _quickMealBanner?.EnableInClassList("fm-meal-log-switch--hidden", !offer);
        }

        private void UpdateStepVisibility()
        {
            bool step1 = _viewModel.CurrentStep == MealLogStep.SelectingTypeOfMeal;
            bool step2 = _viewModel.CurrentStep == MealLogStep.SelectingSource;
            bool step3 = _viewModel.CurrentStep == MealLogStep.SelectingDishes || _viewModel.CurrentStep == MealLogStep.Saving;
            bool step4 = _viewModel.CurrentStep == MealLogStep.ReviewingFacts;

            _step1?.EnableInClassList("visible", step1);
            _step2?.EnableInClassList("visible", step2);
            _step3?.EnableInClassList("visible", step3);
            _step4?.EnableInClassList("visible", step4);
            UpdateQuickMealBannerVisibility();

            _btnBackStep2?.EnableInClassList("visible", step2);
            _btnBackStep3?.EnableInClassList("visible", step3);
            _btnBackStep4?.EnableInClassList("visible", step4);
            if (step4)
            {
                RebuildFacts();
            }

            _loggedMealsZone?.EnableInClassList("visible", step1 && !_viewModel.IsEditing);

            if (step3)
            {
                var heading = _step3?.Q<Heading>("step-3-heading");
                if (heading != null && _viewModel.SelectedTypeOfMeal != null)
                {
                    string questionKey = MealLogQuestion.KeyFor(_viewModel.SelectedTypeOfMeal.code);
                    heading.text = questionKey != null
                        ? new LocalizedOption("UI", questionKey).GetText()
                        : new LocalizedOption("UI", "txtWHAT_DID_YOU_HAVE_FOR", _viewModel.SelectedTypeOfMeal.label.ToLowerInvariant()).GetText();
                }
            }
            else
            {
                ResetStep3VisualState();
            }
        }

        private void RebuildTypeButtons()
        {
            _step1Buttons?.Clear();
            if (_viewModel.TypeOfMealOptions == null) return;

            for (int i = 0; i < _viewModel.TypeOfMealOptions.Length; i++)
            {
                CatalogItem item = _viewModel.TypeOfMealOptions[i];
                string emoji = MealLogHelpers.GetEmojiForTypeOfMeal(item.code);
                string label = item.label;
                int capturedIndex = i;

                var btn = new FMButton();
                btn.title = $"{emoji} {label}";
                btn.variant = ButtonVariant.Accent;
                btn.trailingIcon = "fm-arrow-right";
                btn.size = Size.L;
                btn.quiet = true;
                btn.AddToClassList("fm-button-align-left");
                btn.AddToClassList("fm-button-list");
                // Already logged that day: ticked, still selectable
                if (_viewModel.LoggedMealTypes != null && _viewModel.LoggedMealTypes.Contains(item.code ?? ""))
                {
                    btn.leadingIcon = "check";
                }
                btn.clicked += () => _viewModel.SelectTypeOfMeal(capturedIndex);

                _step1Buttons.Add(btn);
            }
        }

        private void RebuildSourceButtons()
        {
            _step2Buttons?.Clear();

            var pantryBtn = new FMButton();
            pantryBtn.title = "\U0001F9FA " + LocalizationSettings.StringDatabase.GetLocalizedString("UI", "FROM_PANTRY");
            pantryBtn.variant = ButtonVariant.Accent;
            pantryBtn.trailingIcon = "fm-arrow-right";
            pantryBtn.size = Size.L;
            pantryBtn.quiet = true;
            pantryBtn.AddToClassList("fm-button-align-left");
            pantryBtn.AddToClassList("fm-button-list");
            pantryBtn.clicked += () => _viewModel.SetSource(true, false);

            _step2Buttons.Add(pantryBtn);

            var eatenOutBtn = new FMButton();
            eatenOutBtn.title = "\U0001F37D\uFE0F " + LocalizationSettings.StringDatabase.GetLocalizedString("UI", "EATEN_OUT");
            eatenOutBtn.variant = ButtonVariant.Accent;
            eatenOutBtn.trailingIcon = "fm-arrow-right";
            eatenOutBtn.size = Size.L;
            eatenOutBtn.quiet = true;
            eatenOutBtn.AddToClassList("fm-button-align-left");
            eatenOutBtn.AddToClassList("fm-button-list");
            eatenOutBtn.clicked += () => _viewModel.SetSource(false, true);

            _step2Buttons.Add(eatenOutBtn);
        }

        private void RebuildMealCards()
        {
            _mealList?.Clear();
            if (_viewModel.LastTenLogs == null || _viewModel.LastTenLogs.Count == 0)
            {
                _mealList?.Add(new Text { text = "@UI:txtNO_RECENT_MEALS_LOGGED" });
                return;
            }

            CatalogItem[] typeOptions = _viewModel.TypeOfMealOptions;

            foreach (MealLog log in _viewModel.LastTenLogs)
            {
                MealLog captured = log;
                string typeLabel = typeOptions != null
                    ? Array.Find(typeOptions, o => o.code == log.typeOfMeal)?.label ?? log.typeOfMeal
                    : log.typeOfMeal;

                FMMealLogCard card = new FMMealLogCard
                {
                    MealLogData = captured,
                    TypeLabel = typeLabel
                };

                card.EditButton.clicked += async () =>
                {
                    if (MealLogHelpers.IsQuickMeal(captured))
                    {
                        _viewModel.NavigateToQuickMealLogEdit(captured);
                    }
                    else
                    {
                        await _viewModel.LoadForEditAsync(captured);
                        UpdateEditModeUI();
                        UpdateStepVisibility();
                    }
                };

                card.RemoveButton.clicked += () => ConfirmDeleteMealLog(captured);

                _mealList.Add(card);
            }
        }

        private void ConfirmDeleteMealLog(MealLog log)
        {
            if (log == null || string.IsNullOrEmpty(log.id)) return;

            string confirmTitle = LocalizationSettings.StringDatabase.GetLocalizedString("UI", "DELETE_LOG");
            string confirmMsg = LocalizationSettings.StringDatabase.GetLocalizedString("UI", "CONFIRM_DELETE_MEAL_LOG");

            FMDialog.ShowConfirm(
                this,
                confirmTitle,
                confirmMsg,
                onConfirm: async () =>
                {
                    if (_viewModel.IsEditing && _viewModel.EditingMealLog?.id == log.id)
                    {
                        _viewModel.CancelEdit();
                        UpdateEditModeUI();
                        UpdateStepVisibility();
                    }

                    await _viewModel.DeleteLogAsync(log.id);
                    RebuildMealCards();

                    string toastMsg = LocalizationSettings.StringDatabase.GetLocalizedString("UI", "MEAL_LOG_DELETED_SUCCESS");
                    Toast.Build(this, toastMsg, NotificationDuration.Short)
                        .SetStyle(NotificationStyle.Positive)
                        .SetPosition(PopupNotificationPlacement.Bottom)
                        .Show();
                },
                semantic: AlertSemantic.Destructive);
        }

        private void SetupDayStepper()
        {
            if (_dayStepper == null) return;

            _dayStepper.UnregisterValueChangedCallback(OnDayChanged);
            _stepperDates.Clear();
            var choices = new List<string>();
            DateTime today = DateTime.Today;

            string todayLabel = LocalizationSettings.StringDatabase.GetLocalizedString("UI", "TODAY");
            string yesterdayLabel = LocalizationSettings.StringDatabase.GetLocalizedString("UI", "YESTERDAY");

            // 30 days rolling range: from today - 29 to today
            for (int i = 29; i >= 0; i--)
            {
                DateTime d = today.AddDays(-i);
                _stepperDates.Add(d);

                if (i == 0)
                {
                    choices.Add($"{todayLabel} ({d:dd/MM})");
                }
                else if (i == 1)
                {
                    choices.Add($"{yesterdayLabel} ({d:dd/MM})");
                }
                else
                {
                    choices.Add(d.ToString("dd/MM"));
                }
            }

            _dayStepper.Cyclic = false;
            _dayStepper.Choices = choices.ToArray();
            _dayStepper.SelectedIndex = choices.Count - 1;
            _dayStepper.RegisterValueChangedCallback(OnDayChanged);
        }

        private void OnDayChanged(object sender, ChangeEvent<int> evt)
        {
            if (evt.newValue >= 0 && evt.newValue < _stepperDates.Count)
            {
                DateTime selected = _stepperDates[evt.newValue];
                _ = _viewModel.SetSelectedDateAsync(selected);
            }
        }

        private void UpdateDayStepperSelection()
        {
            if (_dayStepper == null || _stepperDates == null || _stepperDates.Count == 0) return;
            int index = _stepperDates.FindIndex(d => d.Date == _viewModel.SelectedDate.Date);
            if (index >= 0 && _dayStepper.SelectedIndex != index)
            {
                _dayStepper.SelectedIndex = index;
            }
        }

        private void OnPopoverVisibilityChanged(bool isVisible)
        {
            _searchPopoverOpen = isVisible;
            UpdateStep3Visibility();
        }

        /// <summary>
        /// The load button sits below the product search: hidden while the search lists its results or while editing.
        /// The saved meals/recipes panel replaces the search and the selection while open.
        /// </summary>
        private void UpdateStep3Visibility()
        {
            bool isEditing = _viewModel != null && _viewModel.IsEditing;
            if (_searchCategoryField != null)
            {
                _searchCategoryField.style.display = _presetPanelOpen ? DisplayStyle.None : DisplayStyle.Flex;
            }
            if (_presetResults != null)
            {
                _presetResults.style.display = _presetPanelOpen ? DisplayStyle.Flex : DisplayStyle.None;
            }
            if (_selectionAndButton != null)
            {
                _selectionAndButton.style.display = _presetPanelOpen || _searchPopoverOpen ? DisplayStyle.None : DisplayStyle.Flex;
            }
            if (_btnLoadPreset != null)
            {
                _btnLoadPreset.EnableInClassList("fm-ml-load-preset-btn--hidden", isEditing || (_searchPopoverOpen && !_presetPanelOpen));
                _btnLoadPreset.title = _presetPanelOpen ? "@UI:CANCEL_SEARCH" : "@UI:LOAD_PRESET_OR_RECIPE";
            }
        }

        private async void OnLoadPresetClicked()
        {
            if (_presetResults == null) return;
            bool isOpen = _presetPanelOpen;
            _presetPanelOpen = !isOpen;
            UpdateStep3Visibility();
            if (!isOpen)
            {
                if (_presetSearchField != null)
                    _presetSearchField.SetValueWithoutNotify("");
                try
                {
                    await _viewModel.SearchPresetsAsync("");
                }
                catch (Exception ex)
                {
                    Debug.LogError($"[{GetType().Name}] OnLoadPresetClicked SearchPresetsAsync failed: {ex.Message}");
                }
            }
        }

        private void ClosePresetPanel()
        {
            _presetPanelOpen = false;
            UpdateStep3Visibility();
        }

        private void ResetStep3VisualState()
        {
            ClosePresetPanel();
            if (_searchCategoryField != null)
                _searchCategoryField.SearchText = "";
            if (_presetSearchField != null)
                _presetSearchField.SetValueWithoutNotify("");
        }

        private async void OnPresetSearchChanged(ChangeEvent<string> evt)
        {
            try
            {
                await _viewModel.SearchPresetsAsync(evt.newValue);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[{GetType().Name}] OnPresetSearchChanged failed: {ex.Message}");
            }
        }

        private void OnConfirmUpdateRequired(string mealName)
        {
            var textContainer = new VisualElement();
            var text = new Unity.AppUI.UI.Text
            {
                text = new LocalizedOption("UI", "PRESET_MODIFIED", mealName).GetText()
            };
            textContainer.Add(text);

            FMDialog.ShowCustom(
                this,
                "@UI:PRESET_MODIFIED_TITLE",
                textContainer,
                new FMDialogAction("@UI:TXT_CANCEL", () => _viewModel.CancelUpdate()),
                new FMDialogAction("@UI:SAVE_AS_NEW", () => PromptNewMealPresetNameAndSave()),
                new FMDialogAction("@UI:UPDATE", async () => await _viewModel.ConfirmUpdateAndSaveAsync(), ButtonVariant.Accent));
        }

        private void PromptNewMealPresetNameAndSave()
        {
            var nameField = new Unity.AppUI.UI.TextField
            {
                placeholder = "@UI:PLACEHOLDER_PRESET_NAME",
                value = _viewModel.SelectedMealPreset?.name ?? ""
            };

            FMDialog.ShowCustom(
                this,
                "@UI:SAVE_AS_NEW_PRESET",
                nameField,
                new FMDialogAction("@UI:TXT_CANCEL", () => _viewModel.CancelUpdate()),
                new FMDialogAction("@UI:SAVE", async () =>
                {
                    string newName = nameField.value?.Trim();
                    if (string.IsNullOrEmpty(newName))
                    {
                        _viewModel.ErrorMessage = "@UI:ERROR_PRESET_NAME_REQUIRED";
                        return;
                    }
                    _viewModel.MealContainerName = newName;
                    await PerformSaveAsync();
                }, ButtonVariant.Accent));
        }



        private void RebuildPresetResults()
        {
            _presetResultsList?.Clear();
            List<Meal> presets = _viewModel.PresetResults;
            if (presets.Count == 0) return;

            foreach (Meal preset in presets)
            {
                bool isRecipe = preset.isRecipe;

                var row = new VisualElement();
                row.AddToClassList("fm-scf-result-row");

                var nameLabel = new Text { text = preset.name };
                nameLabel.style.flexGrow = 1;
                nameLabel.style.flexShrink = 1;
                nameLabel.style.overflow = Overflow.Hidden;
                nameLabel.style.textOverflow = UnityEngine.UIElements.TextOverflow.Ellipsis;
                nameLabel.style.whiteSpace = WhiteSpace.NoWrap;
                nameLabel.style.marginRight = 8;
                nameLabel.pickingMode = PickingMode.Ignore;
                row.Add(nameLabel);

                if (isRecipe)
                {
                    var badge = new Text { text = "@UI:RECIPE" };
                    badge.AddToClassList("fm-ml-preset-badge");
                    badge.pickingMode = PickingMode.Ignore;
                    badge.style.flexShrink = 0;
                    badge.style.flexGrow = 0;
                    badge.style.whiteSpace = WhiteSpace.NoWrap;
                    row.Add(badge);
                }
                else
                {
                    string formattedDate = DateTime.TryParse(preset.createdAt, out var dt) ? dt.ToLocalTime().ToString("yyyy-MM-dd") : (preset.createdAt ?? "");
                    var dateLabel = new Text { text = formattedDate };
                    dateLabel.pickingMode = PickingMode.Ignore;
                    dateLabel.style.flexShrink = 0;
                    dateLabel.style.flexGrow = 0;
                    dateLabel.style.whiteSpace = WhiteSpace.NoWrap;
                    row.Add(dateLabel);
                }

                Meal captured = preset;
                row.RegisterCallback<ClickEvent>(_ => _viewModel.SelectMealPreset(captured));

                _presetResultsList?.Add(row);
            }
        }

        private void RebuildSelectedChips()
        {
            _selectedChips?.Clear();
            if (_viewModel.SelectedMealPreset != null)
            {
                bool isRecipe = _viewModel.SelectedMealPreset.isRecipe;
                var card = new FMItemShoppingListDetail
                {
                    Text = isRecipe
                        ? $"\U0001F9D3\u200D\U0001F373 {_viewModel.SelectedMealPreset.name}"
                        : $"\U0001F372 {_viewModel.SelectedMealPreset.name}"
                };
                card.Checkbox.style.display = DisplayStyle.None;
                card.AddToClassList("fm-ml-chip-preset");
                card.RemoveButton.clicked += () => _viewModel.ClearMealPreset();
                card.EditButton.style.display = DisplayStyle.None;
                _selectedChips.Add(card);
            }
            if (_viewModel.SelectedItems.Count == 0) return;
            foreach (MealLogItem entry in _viewModel.SelectedItems)
            {
                MealLogItem captured = entry;
                string unitLabel = UnitCatalog.Current.GetLabel(entry.unit);
                string label = (entry.quantity.HasValue && entry.quantity.Value > 0)
                    ? $"{entry.name} \u00d7 {entry.quantity.Value}{(string.IsNullOrEmpty(unitLabel) ? "" : " " + unitLabel)}"
                    : entry.name;
                var card = new FMItemShoppingListDetail
                {
                    Text = label
                };
                card.Checkbox.style.display = DisplayStyle.None;
                card.EditButton.clicked += () => ShowEditItemDialog(captured);
                card.RemoveButton.clicked += () => _viewModel.RemoveItem(captured);
                card.OpenButton.clicked += () =>
                {
                    if (captured.isProduct && !string.IsNullOrEmpty(captured.foodProductId))
                    {
                        FoodInfoOverlay.Show(this, FoodInfoType.Product, captured.foodProductId, "none");
                    }
                    else if (captured.isGenericFood && !string.IsNullOrEmpty(captured.genericFoodId))
                    {
                        FoodInfoOverlay.Show(this, FoodInfoType.Generic, captured.genericFoodId, "none");
                    }
                };
                _selectedChips.Add(card);
            }
        }

        private void ShowEditItemDialog(MealLogItem item)
        {
            var panel = new FMQuantityUnitPanel();
            panel.SetQuantityWithoutNotify(item.quantity ?? 1f);
            panel.SetUnitWithoutNotify(!string.IsNullOrEmpty(item.unit) ? item.unit : UnitCodes.Default);

            FMDialog.ShowCustom(
                this,
                item.name,
                panel,
                new FMDialogAction("@UI:TXT_CANCEL", null),
                new FMDialogAction("@UI:SAVE", () =>
                {
                    item.quantity = panel.Quantity;
                    item.unit = panel.Unit;
                    _viewModel.SelectedItems = new List<MealLogItem>(_viewModel.SelectedItems);
                }, ButtonVariant.Accent));
        }


        private void OnLogSelectedClicked()
        {
            // In create mode saving stages a draft and opens the review step (step 4)
            if (!_viewModel.IsEditing && _reviewOnlyMissions != null)
            {
                _reviewOnlyMissions.CheckboxValue = CheckboxState.Unchecked;
            }
            ConfirmAndSave();
        }

        private async void OnConfirmLogClicked()
        {
            try
            {
                // The screen can be unbound while the request is in flight
                if (await _viewModel.ConfirmLogAsync() && _viewModel != null)
                {
                    RebuildMealCards();
                    UpdateStepVisibility();
                    UpdateEditModeUI();
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"[{GetType().Name}] OnConfirmLogClicked failed: {ex.Message}");
            }
        }

        private void OnReviewOnlyMissionsChanged(ChangeEvent<CheckboxState> evt)
        {
            _viewModel?.SetOnlyMissionFacts(evt.newValue == CheckboxState.Checked);
        }

        private void OnFactSectionToggled(string id)
        {
            _viewModel?.ToggleFactSection(id);
        }

        private void OnFactToggled(string id)
        {
            _viewModel?.ToggleFact(id);
        }

        private void OnFactSwapSelected(string id, string option)
        {
            _viewModel?.SelectFactSwap(id, option);
        }

        private void RebuildFacts()
        {
            if (_viewModel == null)
            {
                return;
            }
            _factsPicker?.SetContent(_viewModel.FactSections);
            _reviewOnlyMissions?.EnableInClassList("fm-quick-meal-only-missions--hidden", !_viewModel.HasMissionFacts);
        }

        private void ConfirmAndSave()
        {
            if (_viewModel.SaveAsPreset)
            {
                var nameField = new Unity.AppUI.UI.TextField
                {
                    placeholder = "@UI:PLACEHOLDER_PRESET_NAME",
                    value = _viewModel.MealContainerName
                };

                FMDialog.ShowCustom(
                    this,
                    "@UI:SAVE_AS_NEW_PRESET",
                    nameField,
                    new FMDialogAction("@UI:TXT_CANCEL", null),
                    new FMDialogAction("@UI:SAVE", async () =>
                    {
                        string presetName = nameField.value?.Trim();
                        if (string.IsNullOrEmpty(presetName))
                        {
                            _viewModel.ErrorMessage = "@UI:ERROR_PRESET_NAME_REQUIRED";
                            return;
                        }
                        _viewModel.MealContainerName = presetName;
                        await PerformSaveAsync();
                    }, ButtonVariant.Accent));
            }
            else
            {
                if (_viewModel.SelectedMealPreset == null)
                    _viewModel.MealContainerName = "";

                _ = PerformSaveAsync();
            }
        }

        private async Task PerformSaveAsync()
        {
            try
            {
                bool wasEditing = _viewModel.IsEditing;
                bool success = await _viewModel.SaveAsync();
                if (success)
                {
                    if (wasEditing)
                    {
                        string toastMsg = LocalizationSettings.StringDatabase.GetLocalizedString("UI", "MEAL_UPDATED_SUCCESS");
                        Toast.Build(this, toastMsg, NotificationDuration.Short)
                            .SetStyle(NotificationStyle.Positive)
                            .SetPosition(PopupNotificationPlacement.Bottom)
                            .Show();
                    }
                    RebuildMealCards();
                    UpdateStepVisibility();
                    UpdateEditModeUI();
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"[{GetType().Name}] PerformSaveAsync failed: {ex.Message}");
            }
        }



        private void UpdateLogButtonState()
        {
            if (_btnLogSelected == null) return;
            _btnLogSelected.SetEnabled(_viewModel.SelectedItems != null && _viewModel.SelectedItems.Count > 0);
        }

        private void OnBackClicked(ClickEvent evt)
        {
            if (_viewModel.CurrentStep == MealLogStep.SelectingDishes)
                ResetStep3VisualState();
            _viewModel.GoBack();
        }

        private void ExecuteOnMainThread(Action action)
        {
            _step1?.schedule.Execute(() =>
            {
                // The deferred update can run after OnExit has released the view model.
                if (_viewModel == null || panel == null)
                {
                    return;
                }
                action();
            }).ExecuteLater(0);
        }


    }

}
