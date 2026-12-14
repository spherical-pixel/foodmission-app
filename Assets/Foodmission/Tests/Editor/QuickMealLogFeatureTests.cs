using NUnit.Framework;

using Unity.AppUI.Navigation.Generated;

namespace eu.foodmission.platform.Tests
{
    public class QuickMealLogFeatureTests
    {
        [TearDown]
        public void TearDown()
        {
            QuickMealLogFeature.Enabled = false;
        }

        [Test]
        public void SwitchedOffByDefault()
        {
            Assert.IsFalse(QuickMealLogFeature.Enabled);
        }

        [Test]
        public void Route_SwitchedOff_QuickMealLogBecomesTheFullMealLog()
        {
            Assert.AreEqual(Actions.go_to_meallog, QuickMealLogFeature.Route(Actions.open_quick_meal_log));
            Assert.AreEqual(Actions.go_to_quicksearch, QuickMealLogFeature.Route(Actions.go_to_quicksearch));
        }

        [Test]
        public void Route_SwitchedOn_KeepsTheAction()
        {
            QuickMealLogFeature.Enabled = true;

            Assert.AreEqual(Actions.open_quick_meal_log, QuickMealLogFeature.Route(Actions.open_quick_meal_log));
        }
    }
}
