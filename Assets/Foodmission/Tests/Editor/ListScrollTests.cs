using NUnit.Framework;

namespace eu.foodmission.platform.Tests
{
    [TestFixture]
    public class ListScrollTests
    {
        [Test]
        public void ToRow_AlreadyVisible_StaysAtTheTop()
        {
            Assert.AreEqual(0f, ListScroll.ToRow(700f, 800f, 300f, 1000f));
        }

        [Test]
        public void ToRow_ShowsTheGroupHeader_WhenBothFit()
        {
            Assert.AreEqual(1500f, ListScroll.ToRow(2000f, 2100f, 1500f, 1000f));
        }

        [Test]
        public void ToRow_CentresTheRow_WhenItsGroupIsTooLong()
        {
            Assert.AreEqual(2550f, ListScroll.ToRow(3000f, 3100f, 1500f, 1000f));
        }

        [Test]
        public void ToOpenedGroup_ScrollsOnlyWhatIsNeeded()
        {
            Assert.AreEqual(200f, ListScroll.ToOpenedGroup(200f, 300f, 900f, 1000f), "already visible");
            Assert.AreEqual(400f, ListScroll.ToOpenedGroup(200f, 800f, 1400f, 1000f), "the whole group fits");
            Assert.AreEqual(800f, ListScroll.ToOpenedGroup(200f, 800f, 3000f, 1000f), "taller than the screen: header at the top");
            Assert.AreEqual(900f, ListScroll.ToOpenedGroup(900f, 800f, 3000f, 1000f), "never scrolls up");
        }
    }
}
