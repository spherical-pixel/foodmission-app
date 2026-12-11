using NUnit.Framework;

namespace eu.foodmission.platform.Tests
{
    public class MicroLearningContentTests
    {
        [Test]
        public void Split_TakesFirstHeadingAsTitle()
        {
            var doc = MicroLearningContent.Split("# Swap one meat meal\n\nIntro text.\n\n## Tips\n\n- One");

            Assert.AreEqual("Swap one meat meal", doc.Title);
            Assert.AreEqual("Intro text.\n\n## Tips\n\n- One", doc.Body);
        }

        [Test]
        public void Split_IgnoresLeadingBlankLinesAndWindowsNewlines()
        {
            var doc = MicroLearningContent.Split("\r\n\r\n# Title\r\n\r\nBody");

            Assert.AreEqual("Title", doc.Title);
            Assert.AreEqual("Body", doc.Body);
        }

        [Test]
        public void Split_WithoutLevelOneHeading_KeepsWholeText()
        {
            var doc = MicroLearningContent.Split("## Subtitle\n\nBody");

            Assert.AreEqual(string.Empty, doc.Title);
            Assert.AreEqual("## Subtitle\n\nBody", doc.Body);
        }

        [Test]
        public void Split_Empty_ReturnsEmptyDocument()
        {
            var doc = MicroLearningContent.Split(null);

            Assert.AreEqual(string.Empty, doc.Title);
            Assert.AreEqual(string.Empty, doc.Body);
        }

        [Test]
        public void Load_PocSample_HasTitleAndImages()
        {
            var doc = MicroLearningContent.Load("ml_diet_changes_1_1_01");

            Assert.IsTrue(doc.HasValue);
            Assert.AreEqual("Swap one meat meal for legumes", doc.Value.Title);
            StringAssert.Contains("](MicroLearnings/ml_diet_changes_1_1_01_1)", doc.Value.Body);
            StringAssert.Contains("](MicroLearnings/ml_diet_changes_1_1_01_2)", doc.Value.Body);
        }
    }
}
