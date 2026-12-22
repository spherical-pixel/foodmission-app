using System;
using System.Collections.Generic;
using System.Linq;

namespace eu.foodmission.platform
{
    /// <summary>What a meal mission asks, shown under the check-in's meals when its flag labels don't say it.</summary>
    public static class MealStepHints
    {
        // Keyed by the meal step's prompt, not the flag: missions sharing a flag can ask different things
        private static readonly Dictionary<string, string> s_Keys = new(StringComparer.Ordinal)
        {
            { "MISSION_Q_NUTRIENT_DENSE_MEALS", "MISSION_HINT_NUTRIENT_DENSE_MEALS" },
        };

        /// <summary>UI.csv key of the hint, null when the step isn't a meal step or needs none.</summary>
        public static string KeyFor(MissionReportStep step)
        {
            if (step == null || step.Type != MissionStepType.MealReport || step.PromptKey == null)
            {
                return null;
            }
            return s_Keys.TryGetValue(step.PromptKey, out string key) ? key : null;
        }

        /// <summary>UI.csv key of the hint under a day question, null when the question says it all.</summary>
        public static string ForDayQuestion(string promptKey) => promptKey switch
        {
            "MISSION_QDAY_FIBRE_BREAKFAST" => "MISSION_HINT_HIGH_FIBRE_MEAL",
            "MISSION_QDAY_FIBRE_MAIN_MEALS" => "MISSION_HINT_HIGH_FIBRE_MEAL",
            _ => null
        };

        /// <summary>UI.csv key of why a lost day doesn't count, null when the question can't be lost.</summary>
        public static string ForLostDay(string promptKey) =>
            promptKey == "MISSION_QDAY_FIBRE_MAIN_MEALS" ? "MISSION_HINT_FIBRE_DAY_LOST" : null;

        /// <summary>UI.csv key of the hint on a day with meals logged without the flag, null when there are none.</summary>
        public static string ForUnflaggedMeals(CheckInDayQuestion question, int? shownOption)
        {
            if (question.UnflaggedMeals.Count == 0)
            {
                return null;
            }
            bool isNo = shownOption.HasValue && !question.Step.DayQuestion.CountingOptions.Contains(shownOption.Value);
            return isNo ? "MISSION_HINT_DAY_MEALS_LOGGED_NO" : "MISSION_HINT_DAY_MEALS_LOGGED";
        }

        /// <summary>UI.csv key of the warning under an incomplete logged meal answered with "Nothing to add", null otherwise.</summary>
        public static string ForIncompleteMeal(CheckInIncompleteMeal meal, CheckInMealDayAnswer answer) =>
            answer.LoggedMeals.TryGetValue(meal.Meal.Id, out HashSet<string> told) && told.Count == 0 ? "MISSION_HINT_DAY_MEALS_LOGGED_NO" : null;

        /// <summary>UI.csv key of the hint under a counter, null when its label says it all.</summary>
        public static string ForFlag(string eventType) => eventType switch
        {
            ClientEventTypes.FoodWasteHalfPlateSaved => "MISSION_HINT_HALF_PLATE_SAVED",
            ClientEventTypes.FoodWasteFullPlateSaved => "MISSION_HINT_FULL_PLATE_SAVED",
            ClientEventTypes.MealPlantProteinConsumed => "MISSION_HINT_PLANT_PROTEIN",
            _ => null
        };
    }
}
