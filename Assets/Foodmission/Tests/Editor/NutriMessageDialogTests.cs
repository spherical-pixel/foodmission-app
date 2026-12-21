using NUnit.Framework;

using UnityEditor;

using UnityEngine.UIElements;

using eu.foodmission.platform.Components;

namespace eu.foodmission.platform.Tests
{
    [TestFixture]
    public class NutriMessageDialogTests
    {
        private const string TemplatePath = "Assets/Foodmission/scripts/AppUI/Screens/NutriMessageWithButtons/NutriMessageWithButtons.uxml";

        [Test]
        public void ScrollAboveButtons_ScrollsNutriAndTheMessage_AndKeepsTheButtonsOutside()
        {
            VisualElement root = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(TemplatePath).Instantiate();

            NutriMessageDialog.ScrollAboveButtons(root);

            var scroll = root.Q<ScrollView>();
            Assert.IsNotNull(scroll);
            Assert.AreEqual("nutri-image", scroll[0].name);
            Assert.AreEqual("message-container", scroll[1].name);
            VisualElement container = root.Q<VisualElement>("content-container");
            Assert.AreSame(scroll, container[0]);
            Assert.AreEqual("buttons-container", container[1].name, "always visible under the scroll");
        }
    }
}
