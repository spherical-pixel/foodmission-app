using NUnit.Framework;

namespace eu.foodmission.platform.Tests
{
    public class ReadableTextTests
    {
        [Test]
        public void Paragraph_AddsTheLineHeightAroundTheText()
        {
            Assert.AreEqual("<line-height=1.4em>Read the label.</line-height>", ReadableText.Paragraph("Read the label."));
        }

        [TestCase(null)]
        [TestCase("")]
        public void Paragraph_WithoutText_IsEmpty(string text)
        {
            Assert.AreEqual(string.Empty, ReadableText.Paragraph(text));
        }
    }
}
