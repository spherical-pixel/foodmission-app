using System;
using System.Collections.Generic;
using System.Linq;

using NUnit.Framework;

namespace eu.foodmission.platform.Tests
{
    [TestFixture]
    public class CheckInDayStripTests
    {
        private static readonly DateTime Now = CheckInPlannerTests.Now;
        private static readonly DateTime Today = Now.Date;

        private static CheckInPlan Plan(params CheckInMission[] missions) => CheckInPlanner.Plan(CheckInPlannerTests.Inputs(missions));

        private static IReadOnlyList<CheckInStripDay> Strip(CheckInPlan plan, DateTime? current = null, params DateTime[] answered) =>
            CheckInDayStrip.For(plan, answered.Contains, current);

        [Test]
        public void AlwaysSevenCells_FromTheFirstDay()
        {
            IReadOnlyList<CheckInStripDay> strip = Strip(Plan(CheckInPlannerTests.M("M.A5.1", Today.AddDays(-2))));

            CollectionAssert.AreEqual(Enumerable.Range(-2, 7).Select(i => Today.AddDays(i)), strip.Select(d => d.Day));
            Assert.IsTrue(strip.Take(3).All(d => d.Status == CheckInStripStatus.Open && d.CanOpen));
            Assert.IsTrue(strip.Skip(3).All(d => d.Status == CheckInStripStatus.Outside && !d.CanOpen));
        }

        [Test]
        public void FullWindow_EndsToday()
        {
            IReadOnlyList<CheckInStripDay> strip = Strip(Plan(CheckInPlannerTests.M("M.A5.1", Today.AddDays(-6))));

            Assert.AreEqual(7, strip.Count);
            Assert.AreEqual(Today, strip.Last().Day);
            Assert.IsFalse(strip.Any(d => d.Status == CheckInStripStatus.Outside));
        }

        [Test]
        public void DayWithoutPage_IsDone_AndCannotOpen()
        {
            CheckInInputs inputs = CheckInPlannerTests.Inputs(CheckInPlannerTests.M("M.B6.2", Today.AddDays(-1)));
            inputs.CoveredEventDays[ClientEventTypes.NutritionFruitVegServingAdded] = new HashSet<DateTime> { Today.AddDays(-1) };

            CheckInStripDay yesterday = Strip(CheckInPlanner.Plan(inputs))[0];

            Assert.AreEqual(CheckInStripStatus.Done, yesterday.Status);
            Assert.IsFalse(yesterday.CanOpen);
        }

        [Test]
        public void AnsweredPage_IsDone_AndCanOpen_UnansweredIsOpen()
        {
            IReadOnlyList<CheckInStripDay> strip = Strip(Plan(CheckInPlannerTests.M("M.A5.1", Today.AddDays(-1))), null, Today.AddDays(-1));

            Assert.AreEqual(CheckInStripStatus.Done, strip[0].Status);
            Assert.IsTrue(strip[0].CanOpen);
            Assert.AreEqual(CheckInStripStatus.Open, strip[1].Status);
        }

        [Test]
        public void Current_IsMarkedOnce_AndNoneWithoutOne()
        {
            CheckInPlan plan = Plan(CheckInPlannerTests.M("M.A5.1", Today.AddDays(-2)));

            Assert.AreEqual(Today, Strip(plan, Today).Single(d => d.IsCurrent).Day);
            Assert.IsFalse(Strip(plan).Any(d => d.IsCurrent));
        }
    }
}
