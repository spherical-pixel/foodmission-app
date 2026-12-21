using System;
using System.Collections.Generic;
using System.Linq;

using NUnit.Framework;

namespace eu.foodmission.platform.Tests
{
    [TestFixture]
    public class CheckInMissionResultsTests
    {
        private static readonly DateTime Now = CheckInPlannerTests.Now;

        private static (CheckInMissionRef, MissionProgress) Mission(string code, float percent, string status = ProgressStatus.InProgress, DateTime? start = null,
            string title = null) =>
            (new CheckInMissionRef(code, "Plan " + code, start), new MissionProgress { missionCode = code, missionTitle = title, progress = percent, status = status });

        private static IReadOnlyList<CheckInMissionResult> Build(params (CheckInMissionRef, MissionProgress)[] missions) =>
            CheckInMissionResults.Build(missions, Now);

        [Test]
        public void InProgress_HasItsBarProgressAndDay()
        {
            CheckInMissionResult result = Build(Mission("M.I3.3", 75f, start: Now.AddDays(-4).AddHours(-1), title: "Swaps")).Single();

            Assert.AreEqual("Swaps", result.Title);
            Assert.AreEqual(CheckInMissionState.InProgress, result.State);
            Assert.AreEqual(0.75f, result.Fraction, 0.001f);
            Assert.AreEqual(CheckInResultLines.SwapsKey, result.Line.Key);
            CollectionAssert.AreEqual(new object[] { 3, 4 }, result.Line.Args);
            Assert.AreEqual(5, result.ScheduleDay);
        }

        [Test]
        public void Completed_HasAFullBarAndNoDay()
        {
            CheckInMissionResult result = Build(Mission("M.I3.3", 90f, ProgressStatus.Completed, Now.AddDays(-1))).Single();

            Assert.AreEqual(CheckInMissionState.Done, result.State);
            Assert.AreEqual(1f, result.Fraction);
            Assert.IsNull(result.ScheduleDay);
        }

        [Test]
        public void Failed_HasAnEmptyBarAndNoDay()
        {
            CheckInMissionResult result = Build(Mission("M.A1.1", 100f, ProgressStatus.Failed, Now.AddDays(-1))).Single();

            Assert.AreEqual(CheckInMissionState.Failed, result.State);
            Assert.AreEqual(0f, result.Fraction, "as on the mission detail");
            Assert.IsNull(result.ScheduleDay);
        }

        [Test]
        public void WithoutTitleOrStart_UsesThePlanTitle_AndShowsNoDay()
        {
            CheckInMissionResult result = Build(Mission("M.I3.3", 10f)).Single();

            Assert.AreEqual("Plan M.I3.3", result.Title);
            Assert.IsNull(result.ScheduleDay);
        }

        [Test]
        public void StartOfTheRefreshedProgress_WinsOverThePlan()
        {
            (CheckInMissionRef mission, MissionProgress progress) = Mission("M.I3.3", 10f, start: Now.AddDays(-5));
            progress.startedAt = Now.AddHours(-1).ToUniversalTime();

            Assert.AreEqual(1, Build((mission, progress)).Single().ScheduleDay);
        }

        [Test]
        public void Order_DoneThenEndingSoonerThenFailed_WithoutProgressLeftOut()
        {
            var results = Build(
                Mission("FAILED", 0f, ProgressStatus.Failed, Now.AddDays(-6)),
                Mission("UNKNOWN_START", 10f),
                Mission("LATER", 10f, start: Now.AddDays(-1)),
                Mission("SOONER", 10f, start: Now.AddDays(-5)),
                (new CheckInMissionRef("MISSING", "Missing", null), null),
                Mission("DONE", 100f, ProgressStatus.Completed, Now.AddDays(-2)));

            CollectionAssert.AreEqual(new[] { "DONE", "SOONER", "LATER", "UNKNOWN_START", "FAILED" }, results.Select(r => r.Progress.missionCode).ToArray());
        }
    }
}
