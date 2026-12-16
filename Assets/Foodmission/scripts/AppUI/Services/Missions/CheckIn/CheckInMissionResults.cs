using System;
using System.Collections.Generic;
using System.Linq;

namespace eu.foodmission.platform
{
    /// <summary>In the order the result shows them.</summary>
    public enum CheckInMissionState
    {
        Done,
        InProgress,
        Failed
    }

    /// <summary>One mission of the check-in result: its card shows the title, a bar, the progress and the time left.</summary>
    public sealed class CheckInMissionResult
    {
        public MissionProgress Progress { get; }
        public string Title { get; }
        public CheckInMissionState State { get; }
        /// <summary>Progress bar, 0..1.</summary>
        public float Fraction { get; }
        public CheckInResultLine Line { get; }
        /// <summary>Day 1–7 of the mission's window; null when it is over or its start is unknown.</summary>
        public int? ScheduleDay { get; }
        public DateTime? StartLocal { get; }

        public CheckInMissionResult(MissionProgress progress, string title, CheckInMissionState state, float fraction, CheckInResultLine line,
            int? scheduleDay, DateTime? startLocal)
        {
            Progress = progress;
            Title = title;
            State = state;
            Fraction = fraction;
            Line = line;
            ScheduleDay = scheduleDay;
            StartLocal = startLocal;
        }
    }

    /// <summary>Result of every active mission after a check-in. Pure.</summary>
    public static class CheckInMissionResults
    {
        /// <summary>Done first, then the ones in progress by deadline, then the failed ones. Missions without progress are left out.</summary>
        public static IReadOnlyList<CheckInMissionResult> Build(IEnumerable<(CheckInMissionRef Mission, MissionProgress Progress)> missions, DateTime nowLocal)
        {
            return (missions ?? Enumerable.Empty<(CheckInMissionRef Mission, MissionProgress Progress)>())
                .Where(m => m.Progress != null)
                .Select(m => For(m.Mission, m.Progress, nowLocal))
                .OrderBy(r => r.State)
                .ThenBy(r => r.StartLocal ?? DateTime.MaxValue)
                .ToList();
        }

        private static CheckInMissionResult For(CheckInMissionRef mission, MissionProgress progress, DateTime nowLocal)
        {
            CheckInMissionState state = MissionProgressState.IsCompleted(progress) ? CheckInMissionState.Done
                : MissionProgressState.IsFailed(progress) ? CheckInMissionState.Failed
                : CheckInMissionState.InProgress;
            float fraction = state switch
            {
                CheckInMissionState.Done => 1f,
                CheckInMissionState.Failed => 0f,
                _ => Math.Clamp(progress.progress, 0f, 100f) / 100f
            };
            string title = !string.IsNullOrEmpty(progress.missionTitle) ? progress.missionTitle : mission.Title ?? mission.Code;
            DateTime? start = progress.startedAt?.ToLocalTime() ?? mission.StartLocal;
            int? day = state == CheckInMissionState.InProgress && start.HasValue ? MissionDeadlines.ScheduleDay(start.Value, nowLocal) : (int?)null;
            return new CheckInMissionResult(progress, title, state, fraction, CheckInResultLines.For(MissionInteractionCatalog.Get(mission.Code), progress), day, start);
        }
    }
}
