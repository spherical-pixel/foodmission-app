using NUnit.Framework;

using UnityEngine;

using eu.foodmission.platform.Editor;

namespace eu.foodmission.platform.Tests
{
    /// <summary>Foodmission/Dev/Reset: the device forgets the deleted progress and nothing else.</summary>
    [TestFixture]
    public class DevResetProgressTests
    {
        private const string UserId = "dev-reset-test-user";

        [TearDown]
        public void TearDown()
        {
            PlayerPrefs.DeleteKey(HomeScreenViewModel.CelebratedQuestsKey(UserId));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ClearLocal_ForgetsProgressAndKeepsTheSession(bool withMeals)
        {
            var storage = new TestLocalStorageService();
            var state = new AppState
            {
                userId = UserId, accessToken = "token", userCurrentQuestId = "q1",
                checkInAnswers = new[] { "M.B1.2|-|2026-12-16" }, checkInAnswersPendingSync = true
            };
            storage.SetValue(MissionNudgeService.StorageKey(UserId), "{}");
            storage.SetValue(MissionFailureService.StorageKey(UserId), "[]");
            storage.SetValue(UserLocalData.MealLogsCacheKey("es"), "[]");
            PlayerPrefs.SetString(HomeScreenViewModel.CelebratedQuestsKey(UserId), "q1");

            DevResetProgressMenu.ClearLocal(storage, state, withMeals);

            AppState saved = storage.GetValue<AppState>(StoreService.APP_STATE_KEY, null);
            Assert.AreEqual("token", saved.accessToken);
            Assert.AreEqual("", saved.userCurrentQuestId);
            Assert.IsEmpty(saved.checkInAnswers);
            Assert.IsFalse(saved.checkInAnswersPendingSync, "nothing to send: the old days must not come back");
            Assert.IsNull(storage.GetValue<string>(MissionNudgeService.StorageKey(UserId), null));
            Assert.IsNull(storage.GetValue<string>(MissionFailureService.StorageKey(UserId), null));
            Assert.AreEqual(withMeals ? null : "[]", storage.GetValue<string>(UserLocalData.MealLogsCacheKey("es"), null));
            Assert.IsFalse(PlayerPrefs.HasKey(HomeScreenViewModel.CelebratedQuestsKey(UserId)));
        }
    }
}
