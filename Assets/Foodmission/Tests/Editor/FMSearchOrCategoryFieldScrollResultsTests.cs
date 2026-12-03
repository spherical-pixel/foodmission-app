using System.Reflection;
using NUnit.Framework;

using UnityEngine.UIElements;

using eu.foodmission.platform.Components;

namespace eu.foodmission.platform.Tests
{
    [TestFixture]
    public class FMSearchOrCategoryFieldScrollResultsTests
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        private FMSearchOrCategoryField _field;

        [SetUp]
        public void SetUp()
        {
            _field = new FMSearchOrCategoryField();
        }

        private VisualElement Results => (VisualElement)typeof(FMSearchOrCategoryField)
            .GetField("_resultsContainer", Private).GetValue(_field);

        [Test]
        public void ByDefault_ResultsAreDirectChildOfTheField()
        {
            Assert.IsFalse(_field.ScrollResults);
            Assert.AreSame(_field, Results.parent);
            Assert.IsNull(_field.Q<ScrollView>());
        }

        [Test]
        public void ScrollResults_WrapsResultsInAScrollViewAtTheSamePlace()
        {
            int index = _field.IndexOf(Results);

            _field.ScrollResults = true;

            ScrollView scroll = Results.GetFirstAncestorOfType<ScrollView>();
            Assert.IsNotNull(scroll);
            Assert.AreSame(_field, scroll.parent);
            Assert.AreEqual(index, _field.IndexOf(scroll));
            Assert.IsTrue(scroll.ClassListContains("fm-scf-results-scroll"));
        }

        [Test]
        public void ScrollResults_TurnedOff_PutsResultsBack()
        {
            int index = _field.IndexOf(Results);
            _field.ScrollResults = true;

            _field.ScrollResults = false;

            Assert.AreSame(_field, Results.parent);
            Assert.AreEqual(index, _field.IndexOf(Results));
            Assert.IsNull(_field.Q<ScrollView>());
        }
    }
}
