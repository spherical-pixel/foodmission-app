using NUnit.Framework;

using UnityEngine;

using static eu.foodmission.platform.Tests.ProgressWheelThemeContrastTests;

namespace eu.foodmission.platform.Tests
{
    /// <summary>Check-in cards: texts at 4.5:1 and box borders at 3:1 over the card, in both themes.</summary>
    [TestFixture]
    public class CheckInThemeContrastTests
    {
        [TestCase(".appui--light")]
        [TestCase(".appui--dark")]
        public void TextsAndBorders_AreReadableOnTheCard(string themeSelector)
        {
            string block = ThemeBlock(themeSelector);
            Color Read(string name) => ParseColor(Var(block, name));
            Color card = Composite(Read("--fm-checkin-card-bg"), Read("--fm-main-bg"));
            Color band = Read("--fm-checkin-band-bg");
            // --appui-foregrounds-100 points to primary-1200
            Color text = Read("--appui-primary-1200");

            Assert.GreaterOrEqual(Contrast(text, card), 4.5, "text on the card");
            Assert.GreaterOrEqual(Contrast(Read("--appui-primary-1000"), card), 4.5, "help text on the card");
            Assert.GreaterOrEqual(Contrast(text, band), 4.5, "mission name on its band");
            Assert.GreaterOrEqual(Contrast(Composite(Read("--fm-checkin-border"), card), card), 3.0, "box border");
        }
    }
}
