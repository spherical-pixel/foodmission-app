using System;
using System.Linq;

namespace eu.foodmission.platform
{
    /// <summary>What a mission asks for and how it is going, opened from its name in the check-in.</summary>
    public sealed class CheckInMissionInfo
    {
        public string Title { get; }
        public string Goal { get; }
        /// <summary>Recorded progress, without what is being marked now. Null when it could not be read.</summary>
        public CheckInMissionResult Result { get; }
        /// <summary>False for missions with a limit: their percentage counts logged days, not how close the limit is.</summary>
        public bool ShowsProgress { get; }

        private CheckInMissionInfo(string title, string goal, CheckInMissionResult result, bool showsProgress)
        {
            Title = title;
            Goal = goal;
            Result = result;
            ShowsProgress = showsProgress;
        }

        public static CheckInMissionInfo For(CheckInMissionRef mission, Mission content, MissionProgress progress, DateTime nowLocal)
        {
            CheckInMissionResult result = progress != null ? CheckInMissionResults.For(mission, progress, nowLocal) : null;
            bool hasLimit = MissionInteractionCatalog.Get(mission.Code).Steps.Any(s => s.DayQuestion?.HasLimit == true);
            string title = !string.IsNullOrEmpty(content?.title) ? content.title : mission.Title;
            return new CheckInMissionInfo(title, content?.goal ?? string.Empty, result, result != null && !hasLimit);
        }
    }
}
