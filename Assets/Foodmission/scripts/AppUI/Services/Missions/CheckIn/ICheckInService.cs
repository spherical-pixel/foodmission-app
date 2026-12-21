using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace eu.foodmission.platform
{
    public interface ICheckInService
    {
        /// <summary>What the check-in should ask now.</summary>
        Task<(CheckInPlan Plan, ApiErrorResponse Error)> LoadPlanAsync();

        /// <summary>
        /// Day questions answered and sent: not asked again for those days. A "No" sends nothing the backend could
        /// remember, so the device keeps it (per user and mission attempt: a restarted mission asks again).
        /// </summary>
        void RememberDayAnswers(IEnumerable<(string MissionCode, DateTime? StartLocal, DateTime Day)> answered);

        /// <summary>Local days just answered in a check-in.</summary>
        event Action<IReadOnlyCollection<DateTime>> DaysAnswered;
    }
}
