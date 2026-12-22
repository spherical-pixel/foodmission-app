using System;
using System.Collections.Generic;
using System.Linq;

using NUnit.Framework;

namespace eu.foodmission.platform.Tests
{
    [TestFixture]
    public class DimensionGroupsTests
    {
        private static MissionDisplayGroup Group(string code) => new MissionDisplayGroup { Dimension = new Dimension { id = "id-" + code, code = code } };

        [Test]
        public void Toggle_OpensOneAndClosesTheOthers()
        {
            var expanded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var groups = new List<MissionDisplayGroup> { Group("A"), Group("B") };

            DimensionGroups.Toggle(expanded, groups, "A");
            DimensionGroups.Toggle(expanded, groups, "B");
            CollectionAssert.AreEqual(new[] { "B" }, expanded.ToArray());
            CollectionAssert.AreEqual(new[] { false, true }, groups.Select(g => g.IsExpanded).ToArray());

            DimensionGroups.Toggle(expanded, groups, "B");
            Assert.IsEmpty(expanded);
            Assert.IsFalse(groups.Any(g => g.IsExpanded));
        }

        [Test]
        public void OfLevel_ReturnsEverything_WhenTheLevelHasNothing()
        {
            var levels = new List<string> { "BEGINNER", "ADVANCED", "ADVANCED" };

            Assert.AreEqual(2, DimensionGroups.OfLevel(levels, l => l, "advanced").Count);
            Assert.AreEqual(3, DimensionGroups.OfLevel(levels, l => l, "INTERMEDIATE").Count);
        }

        [Test]
        public void UpperLevels_LowestFirst_WithoutTheOnesWithSomethingToOpen()
        {
            var items = new[] { ("ADVANCED", true), ("intermediate", true), ("BEGINNER", true), ("BEGINNER", false), ("", true) };

            CollectionAssert.AreEqual(new[] { "INTERMEDIATE", "ADVANCED" }, DimensionGroups.UpperLevels(items, it => it.Item1, it => it.Item2));
        }

        [Test]
        public void OpenedUpperLevels_ArePerDimension()
        {
            var opened = new HashSet<string>();
            var levels = new[] { "INTERMEDIATE", "ADVANCED" };
            DimensionGroups.SetUpperLevelOpened(opened, "A", "ADVANCED", true);

            CollectionAssert.AreEqual(new[] { "ADVANCED" }, DimensionGroups.OpenedUpperLevels(opened, new Dimension { code = "A" }, levels));
            Assert.IsEmpty(DimensionGroups.OpenedUpperLevels(opened, new Dimension { code = "B" }, levels));

            DimensionGroups.SetUpperLevelOpened(opened, "A", "ADVANCED", false);
            Assert.IsEmpty(opened);
        }

        [Test]
        public void Position_RestoresTheDimensions()
        {
            ContentListPosition position = ContentListPosition.Capture("ALL", "PENDING", new HashSet<string> { "A" }, new HashSet<string> { "B" }, new HashSet<string> { "A|ADVANCED" }, 120f);
            var expanded = new HashSet<string> { "C" };
            var previous = new HashSet<string>();
            var openedUpper = new HashSet<string> { "C|ADVANCED" };

            position.RestoreDimensions(expanded, previous, openedUpper);

            CollectionAssert.AreEqual(new[] { "A" }, expanded.ToArray());
            CollectionAssert.AreEqual(new[] { "B" }, previous.ToArray());
            CollectionAssert.AreEqual(new[] { "A|ADVANCED" }, openedUpper.ToArray());
            Assert.AreEqual(120f, position.ScrollY);
        }

        [Test]
        public void Take_WithoutComingFromTheItem_ForgetsThePosition()
        {
            var saved = new ContentListPosition();

            Assert.IsNull(ContentListPosition.Take(ref saved, null, "MissionDetail"));
            Assert.IsNull(saved);
        }
    }
}
