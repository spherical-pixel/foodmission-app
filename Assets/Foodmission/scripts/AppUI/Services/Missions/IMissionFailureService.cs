using System.Collections.Generic;
using System.Threading.Tasks;

namespace eu.foodmission.platform
{
    public interface IMissionFailureService
    {
        /// <summary>
        /// FAILED missions of the current quest with an unread MISSION_FAILED notification. The notifications that no longer
        /// matter (restarted, other quest, told on this device) are marked as read.
        /// </summary>
        Task<IReadOnlyList<MissionProgress>> GetUnacknowledgedFailuresAsync();

        /// <summary>
        /// Marks this attempt's failure as told (key: code + startedAt) and its notification as read. When the notification
        /// isn't known yet, the next <see cref="GetUnacknowledgedFailuresAsync"/> marks it.
        /// </summary>
        void Acknowledge(MissionProgress progress);

        /// <summary>Acknowledges and restarts a FAILED mission. previousMeatMeals: M.B1.3's input for the new attempt.</summary>
        Task<(MissionProgress Result, ApiErrorResponse Error)> RestartAsync(MissionProgress failed, int? previousMeatMeals = null);

        /// <summary>Voluntary restart of an active mission: gives it up, then restarts it. previousMeatMeals: M.B1.3's input for the new attempt.</summary>
        Task<(MissionProgress Result, ApiErrorResponse Error)> GiveUpAndRestartAsync(string missionCode, int? previousMeatMeals = null);
    }
}
