using System;
using System.Collections.Generic;
using System.Linq;

namespace eu.foodmission.platform
{
    public enum CheckInStripStatus
    {
        /// <summary>Nothing left to ask about the day.</summary>
        Done,
        /// <summary>The day still has something to answer.</summary>
        Open,
        /// <summary>Before the missions started, or in the future.</summary>
        Outside
    }

    public sealed class CheckInStripDay
    {
        public DateTime Day { get; }
        public CheckInStripStatus Status { get; }
        public bool IsCurrent { get; }
        /// <summary>The day has a page, answered or not.</summary>
        public bool CanOpen { get; }

        public CheckInStripDay(DateTime day, CheckInStripStatus status, bool isCurrent, bool canOpen)
        {
            Day = day;
            Status = status;
            IsCurrent = isCurrent;
            CanOpen = canOpen;
        }
    }

    /// <summary>The seven days on top of each day page (spec 2026-12-10 §5.2). Pure.</summary>
    public static class CheckInDayStrip
    {
        public static IReadOnlyList<CheckInStripDay> For(CheckInPlan plan, Func<DateTime, bool> isAnswered, DateTime? current) =>
            Enumerable.Range(0, MissionReportDays.WindowDays)
                .Select(i => plan.FirstDay.AddDays(i))
                .Select(day =>
                {
                    bool canOpen = plan.StepOfDay(day) >= 0;
                    CheckInStripStatus status = day > plan.Today ? CheckInStripStatus.Outside
                        : canOpen && !isAnswered(day) ? CheckInStripStatus.Open
                        : CheckInStripStatus.Done;
                    return new CheckInStripDay(day, status, current.HasValue && current.Value.Date == day, canOpen);
                })
                .ToList();
    }
}
