using UnityEngine.UIElements;

namespace eu.foodmission.platform.Components
{
    /// <summary>What a mission asks for and its recorded progress, under its title in a bottom sheet.</summary>
    public sealed class MissionInfoContent : VisualElement
    {
        public MissionInfoContent(CheckInMissionInfo info)
        {
            AddToClassList("fm-mission-info");
            Add(MissionResultList.Label(info.Goal, "fm-mission-info__goal"));
            if (info.Result == null)
            {
                return;
            }

            string progress = null;
            if (info.ShowsProgress)
            {
                progress = MissionResultList.Localize(info.Result.Line.Key, info.Result.Line.Args);
                if (info.Result.State == CheckInMissionState.InProgress)
                {
                    progress = MissionResultList.Localize("MISSION_CHECKIN_SO_FAR", progress);
                }
            }
            MissionResultList.AddProgress(this, info.Result, progress);
        }
    }
}
