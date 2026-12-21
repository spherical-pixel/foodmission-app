using System.Collections.Generic;

namespace eu.foodmission.platform
{
    /// <summary>The Home prompts, in order (the coordinator groups them by kind, keeping this order inside each kind).</summary>
    public static class HomePrompts
    {
        public static IReadOnlyList<IHomePrompt> Create(HomeScreenViewModel viewModel, HomePromptRunState run, IWhatsNewService whatsNew, ITutorialService tutorials = null)
        {
            return new IHomePrompt[]
            {
                new LegalConsentPrompt(viewModel),
                new PilotConsentPrompt(viewModel),
                new HomeTutorialPrompt(tutorials),
                new RewardCelebrationsPrompt(viewModel, run),
                new FailedMissionsPrompt(viewModel, run),
                new WhatsNewPrompt(whatsNew),
                new UnlockedQuestPrompt(viewModel, run),
                new OnboardingReminderPrompt(viewModel),
                new NotificationsPrompt(viewModel),
                new PilotSurveyPrompt(viewModel),
                new MissionSecuredPrompt(viewModel),
                new MissionLastDayPrompt(viewModel),
                new MissionNudgePrompt(viewModel),
                new QuestStartReminderPrompt(viewModel, run),
                new DailyFoodFactPrompt(viewModel)
            };
        }

        /// <summary>Back from the background on Home: only what may have happened meanwhile (and the quest it unlocked).</summary>
        public static IReadOnlyList<IHomePrompt> CreateForResume(HomeScreenViewModel viewModel, HomePromptRunState run)
        {
            return new IHomePrompt[]
            {
                new RewardCelebrationsPrompt(viewModel, run),
                new FailedMissionsPrompt(viewModel, run),
                new UnlockedQuestPrompt(viewModel, run)
            };
        }
    }
}
