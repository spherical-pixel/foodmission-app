using System;
using System.Collections.Generic;
using System.Linq;

namespace eu.foodmission.platform
{
    /// <summary>What Home knows about today's check-in.</summary>
    public enum HomeCheckInState
    {
        /// <summary>Not loaded yet, or no running mission is reported by the user: nothing is shown.</summary>
        Unknown,
        Pending,
        Done
    }

    /// <summary>A mission row of the Home quest card.</summary>
    public sealed class HomeQuestMission
    {
        public string Code { get; }
        public string Title { get; }
        /// <summary>0–1; null when the percentage would mislead (missions with a limit count logged days).</summary>
        public float? Fraction { get; }
        /// <summary>Day 1–7 of its window; null when the start is unknown.</summary>
        public int? ScheduleDay { get; }
        public bool Failed { get; }

        public HomeQuestMission(string code, string title, float? fraction, int? scheduleDay, bool failed)
        {
            Code = code;
            Title = title;
            Fraction = fraction;
            ScheduleDay = scheduleDay;
            Failed = failed;
        }
    }

    /// <summary>What to do now in the current quest: running missions, missions to start and the next items. Pure.</summary>
    public sealed class HomeQuestAgenda
    {
        public static readonly HomeQuestAgenda Empty = new HomeQuestAgenda(Array.Empty<HomeQuestMission>(), Array.Empty<HomeQuestMission>(), Array.Empty<CurrentQuestItem>());

        /// <summary>Order of <see cref="Next"/>: fixed, so each type is always in the same place.</summary>
        private static readonly string[] NextTypes = { QuestContentType.Quiz, QuestContentType.FoodFact, QuestContentType.Challenge, QuestContentType.Mission };

        public IReadOnlyList<HomeQuestMission> Running { get; }
        /// <summary>Not started yet, or failed (only a restart brings them back).</summary>
        public IReadOnlyList<HomeQuestMission> ToStart { get; }
        /// <summary>Next quiz, food fact, challenge and (while another mission runs) mission to start: one of each at most.</summary>
        public IReadOnlyList<CurrentQuestItem> Next { get; }

        /// <summary>The window of a running mission closes today. Not the same as its day 7, which starts the evening before.</summary>
        public bool AnyEndsToday { get; }

        private HomeQuestAgenda(IReadOnlyList<HomeQuestMission> running, IReadOnlyList<HomeQuestMission> toStart, IReadOnlyList<CurrentQuestItem> next, bool anyEndsToday = false)
        {
            Running = running;
            ToStart = toStart;
            Next = next;
            AnyEndsToday = anyEndsToday;
        }

        public static HomeQuestAgenda For(CurrentQuest quest, DateTime nowLocal)
        {
            CurrentQuestItem[] items = CurrentQuestView.SortedItems(quest);
            if (items.Length == 0 || quest.completed)
            {
                return Empty;
            }

            var pending = items.Where(it => it.status != CurrentQuestItemStatus.Completed && !string.IsNullOrEmpty(it.contentCode)).ToList();
            var running = new List<HomeQuestMission>();
            var toStart = new List<HomeQuestMission>();
            foreach (CurrentQuestItem it in pending.Where(it => IsType(it, QuestContentType.Mission)))
            {
                if (!IsRunning(it))
                {
                    toStart.Add(new HomeQuestMission(it.contentCode, TitleOf(it), null, null, it.status == CurrentQuestItemStatus.Failed));
                    continue;
                }

                int? day = it.startedAt.HasValue ? MissionDeadlines.ScheduleDay(it.startedAt.Value.ToLocalTime(), nowLocal) : (int?)null;
                running.Add(new HomeQuestMission(it.contentCode, TitleOf(it), FractionOf(it.contentCode, it.progress), day, false));
            }

            // A running mission has its own row, and with none running the card already lists the missions to choose from.
            // Failed items go last, so they never hide the others of their type
            List<CurrentQuestItem> next = NextTypes
                .Select(type => pending
                    .Where(it => IsType(it, type) && (type != QuestContentType.Mission || (running.Count > 0 && !IsRunning(it))))
                    .OrderBy(it => it.status == CurrentQuestItemStatus.Failed)
                    .FirstOrDefault())
                .Where(it => it != null)
                .ToList();

            bool anyEndsToday = pending.Any(it => IsType(it, QuestContentType.Mission) && IsRunning(it) && it.startedAt.HasValue &&
                MissionDeadlines.DeadlineLocal(it.startedAt.Value.ToLocalTime()).Date == nowLocal.Date);
            return new HomeQuestAgenda(running, toStart, next, anyEndsToday);
        }

        /// <summary>
        /// Today's page of the check-in decides. Without one (only week questions, or everything told), it is pending
        /// while the check-in has something open.
        /// </summary>
        public static HomeCheckInState CheckInState(CheckInPlan plan)
        {
            if (plan == null || (plan.ActiveMissions.Count == 0 && plan.IsEmpty))
            {
                return HomeCheckInState.Unknown;
            }

            CheckInMealDay today = plan.MealDays.FirstOrDefault(d => d.Day == plan.Today);
            bool done = today != null ? today.IsDecided : plan.FirstOpenStep < 0;
            return done ? HomeCheckInState.Done : HomeCheckInState.Pending;
        }

        /// <summary>A mission's bar, 0–1; null for missions with a limit, whose percentage only counts logged days.</summary>
        public static float? FractionOf(string missionCode, float percent)
        {
            bool hasLimit = MissionInteractionCatalog.Get(missionCode).Steps.Any(s => s.DayQuestion?.HasLimit == true);
            return hasLimit ? (float?)null : Math.Clamp(percent / 100f, 0f, 1f);
        }

        /// <summary>For a pending mission: started and not failed.</summary>
        private static bool IsRunning(CurrentQuestItem mission) =>
            mission.status != CurrentQuestItemStatus.Failed && !CurrentQuestView.IsNotStarted(mission);

        private static bool IsType(CurrentQuestItem item, string type) => string.Equals(item.contentType, type, StringComparison.OrdinalIgnoreCase);

        private static string TitleOf(CurrentQuestItem item) => string.IsNullOrEmpty(item.title) ? item.contentCode : item.title;
    }
}
