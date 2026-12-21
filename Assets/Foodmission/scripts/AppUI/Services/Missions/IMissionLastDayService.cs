using System.Collections.Generic;
using System.Threading.Tasks;

namespace eu.foodmission.platform
{
    /// <summary>Last day of the current quest's missions: Home reminder (Nutri) and local notifications.</summary>
    public interface IMissionLastDayService
    {
        /// <summary>Missions whose last day is today, or null (none, or already told today). Never throws.</summary>
        Task<MissionDeadlines.LastDay> GetTodayAsync();

        /// <summary>Nutri told the user today: not again until tomorrow.</summary>
        void MarkShown();

        bool ShownToday { get; }

        /// <summary>Schedules one local notification per upcoming last day and cancels the ones that no longer apply. Never throws.
        /// Returns the running missions with something left to report, or null when they can't be read (nothing changes then).</summary>
        Task<IReadOnlyList<MissionDeadlines.ActiveMission>> SyncRemindersAsync();

        /// <summary>A secured mission (only waits for its end) not yet announced in this attempt, soonest end first; null if none. Never throws.</summary>
        Task<MissionDeadlines.ActiveMission> GetSecuredToAnnounceAsync();

        /// <summary>Nutri told the user this attempt is secured: not again until a restart.</summary>
        void MarkSecuredAnnounced(MissionDeadlines.ActiveMission mission);
    }
}
