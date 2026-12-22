using System;
using System.Collections.Generic;

using Unity.AppUI.Navigation;

using UnityEngine.Localization.Settings;

namespace eu.foodmission.platform
{
    public static class MealLogHelpers
    {
        private static readonly Dictionary<string, string> TypeEmojis = new()
        {
            { "BREAKFAST", "🌅" },
            { "LUNCH", "☀️" },
            { "DINNER", "🌙" },
            { "SNACK", "🍿" },
            { "DRINKS", "🥤" },
            { "OTHER", "🍽️" },
        };

        /// <summary>
        /// Switches between the full and the simplified log: goes back when the other one is the previous screen,
        /// so alternating does not stack them; otherwise runs <paramref name="navigate"/>.
        /// </summary>
        public static void SwitchLogMode(NavController navController, string otherDestination, Action navigate)
        {
            if (navController?.currentBackStackEntry?.destination?.name == otherDestination && navController.PopBackStack())
            {
                return;
            }
            navigate?.Invoke();
        }

        public static string GetEmojiForTypeOfMeal(string type)
        {
            return TypeEmojis.TryGetValue(type, out string emoji) ? emoji : "🍽️";
        }

        // Swaps have their own labels (SwapLocalization); only diet/nutrition/food waste flags here.
        public static string GetFlagLocalizationKey(string flag) =>
            flag != null && flag.StartsWith("SWAP_", StringComparison.Ordinal) ? null : MealFlagLabels.KeyFor(flag);

        public static string GetFlagEmoji(string flag) => flag switch
        {
            ClientEventTypes.MealMeatFree => "🥗",
            ClientEventTypes.MealLegumeConsumed => "🫘",
            ClientEventTypes.MealPlantProteinConsumed => "💪",
            ClientEventTypes.MealVegan => "🌿",
            ClientEventTypes.MealSustainablePlate => "🍽️",
            ClientEventTypes.MealAncientGrain => "🌾",
            ClientEventTypes.MealAlternativeStaple => "🥔",
            ClientEventTypes.MealMeatConsumed => "🥩",
            ClientEventTypes.MealSeasonalProduce => "🍂",
            ClientEventTypes.MealLocalProduce => "📍",
            ClientEventTypes.MealCertifiedProduct => "🏷️",
            ClientEventTypes.FoodWasteHalfPlateSaved => "🍽️",
            ClientEventTypes.FoodWasteFullPlateSaved => "♻️",
            ClientEventTypes.FoodWasteExpiredConsumed => "📅",
            ClientEventTypes.NutritionProteinIncluded => "🍳",
            ClientEventTypes.NutritionRainbowColoursLogged => "🌈",
            ClientEventTypes.NutritionFruitVegServingAdded => "🥦",
            ClientEventTypes.NutritionWholegrainChosen => "🍞",
            ClientEventTypes.NutritionHighFibreMeal => "🌾",
            ClientEventTypes.NutritionSaltFreeTable => "🧂",
            ClientEventTypes.NutritionHealthyFatChosen => "🥑",
            ClientEventTypes.NutritionAddedSugarAvoided => "🍬",
            _ => ""
        };

        public static string GetFlagLocalizationTag(string flag)
        {
            string key = GetFlagLocalizationKey(flag);
            return !string.IsNullOrEmpty(key) ? $"@UI:{key}" : null;
        }

        public static string GetDisplayNameForFlag(string flag)
        {
            string key = GetFlagLocalizationKey(flag);
            string emoji = GetFlagEmoji(flag);

            if (!string.IsNullOrEmpty(key))
            {
                string localized = LocalizationSettings.StringDatabase.GetLocalizedString("UI", key);
                return string.IsNullOrEmpty(emoji) ? localized : $"{emoji} {localized}";
            }

            return flag;
        }



        public static bool IsQuickMeal(MealLog log)
        {
            if (log == null) return false;
            bool hasFlagsOrSwaps = (log.flags != null && log.flags.Length > 0) ||
                                   (log.swaps != null && log.swaps.Length > 0);
            bool hasNoMealItems = log.meal == null || log.meal.items == null || log.meal.items.Length == 0;
            return hasFlagsOrSwaps || (hasNoMealItems && string.IsNullOrEmpty(log.mealId));
        }
    }
}
