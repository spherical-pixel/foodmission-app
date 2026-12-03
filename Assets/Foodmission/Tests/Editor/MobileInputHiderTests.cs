using NUnit.Framework;

using UnityEngine.UIElements;

namespace eu.foodmission.platform.Tests
{
    /// <summary>
    /// <see cref="MobileInputHider"/> hides the native iOS text box above the keyboard for the
    /// field that receives the touch or focus, whether the event targets the field or its inner text.
    /// </summary>
    [TestFixture]
    public class MobileInputHiderTests
    {
        [Test]
        public void Apply_OnField_HidesMobileInput()
        {
            var field = new TextField();

            Assert.IsTrue(MobileInputHider.Apply(field));
            Assert.IsTrue(field.hideMobileInput);
        }

        [Test]
        public void Apply_OnInnerElement_HidesMobileInputOfOwningField()
        {
            var field = new TextField();
            var inner = field.Q<TextElement>();
            Assert.IsNotNull(inner);

            Assert.IsTrue(MobileInputHider.Apply(inner));
            Assert.IsTrue(field.hideMobileInput);
        }

        [Test]
        public void Apply_OnAppUITextField_HidesMobileInputOfWrappedField()
        {
            var appUIField = new Unity.AppUI.UI.TextField();
            var inner = appUIField.Q<TextField>();
            Assert.IsNotNull(inner);

            Assert.IsTrue(MobileInputHider.Apply(inner.Q<TextElement>()));
            Assert.IsTrue(inner.hideMobileInput);
        }

        [Test]
        public void Apply_OnNonTextElement_DoesNothing()
        {
            var button = new Button();

            Assert.IsFalse(MobileInputHider.Apply(button));
        }

        [Test]
        public void Apply_OnNull_DoesNothing()
        {
            Assert.IsFalse(MobileInputHider.Apply(null));
        }
    }
}
