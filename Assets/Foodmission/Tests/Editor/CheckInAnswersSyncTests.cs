using System;
using System.Linq;

using NUnit.Framework;

namespace eu.foodmission.platform.Tests
{
    /// <summary>Answered check-in days kept in the user settings (spec 2026-12-10 §5.3).</summary>
    [TestFixture]
    public class CheckInAnswersSyncTests
    {
        private static string Entry(string code, int daysAgo) => $"{code}|20261201080000|{DateTime.Today.AddDays(-daysAgo):yyyy-MM-dd}";

        private static AppState Sync(AppState state, params string[] server)
        {
            var payload = new AppActions.ProfilePayload(
                yearOfBirth: 1990, country: "ES", region: "", zip: "", gender: "", annualIncome: "",
                educationLevel: "", activityLevel: "",
                settings: new UserSettingsDto { checkInAnswers = server });
            return AppReducers.ProfileSyncedReducer(state, AppActions.profileSynced.Invoke(payload));
        }

        [Test]
        public void Merge_IsAUnion_AndDropsOldEntriesAfterIt()
        {
            string[] merged = CheckInDayEntries.Merge(
                new[] { Entry("M.A5.1", 1), Entry("M.A5.1", 14) },
                new[] { Entry("m.a5.1", 1), Entry("M.A5.2", 2), Entry("M.A5.1", 20), "broken", "a|b|c", null },
                DateTime.Today);

            CollectionAssert.AreEqual(new[] { Entry("M.A5.1", 1), Entry("M.A5.1", 14), Entry("M.A5.2", 2) }, merged);
            Assert.IsEmpty(CheckInDayEntries.Merge(null, null, DateTime.Today));
        }

        [Test]
        public void ProfileSynced_MergesServerAndLocal_AndMarksPendingWhenTheServerLacksSome()
        {
            AppState merged = Sync(new AppState { checkInAnswers = new[] { Entry("M.A5.1", 1) } }, Entry("M.A5.2", 2));
            CollectionAssert.AreEquivalent(new[] { Entry("M.A5.1", 1), Entry("M.A5.2", 2) }, merged.checkInAnswers);
            Assert.IsTrue(merged.checkInAnswersPendingSync);

            AppState complete = Sync(new AppState { checkInAnswers = new[] { Entry("M.A5.1", 1) } }, Entry("M.A5.1", 1), Entry("M.A5.2", 2));
            Assert.IsFalse(complete.checkInAnswersPendingSync);
        }

        [Test]
        public void ProfileSynced_OldServerEntries_DoNotSetPending()
        {
            AppState synced = Sync(new AppState(), Entry("M.A5.1", 20));

            Assert.IsEmpty(synced.checkInAnswers);
            Assert.IsFalse(synced.checkInAnswersPendingSync);
        }

        [Test]
        public void ProfileSynced_WithoutAnswersOnTheServer_KeepsLocal()
        {
            AppState synced = Sync(new AppState { checkInAnswers = new[] { Entry("M.A5.1", 1) } }, null);

            CollectionAssert.AreEqual(new[] { Entry("M.A5.1", 1) }, synced.checkInAnswers);
        }

        [Test]
        public void BuildSettingsRequest_SendsAnswers_OnlyWhilePending()
        {
            var state = new AppState { checkInAnswers = new[] { Entry("M.A5.1", 1) }, checkInAnswersPendingSync = true };
            StringAssert.Contains("\"checkInAnswers\":[\"M.A5.1|", AuthService.BuildSettingsRequest(state).ToJson());

            state.checkInAnswersPendingSync = false;
            StringAssert.DoesNotContain("checkInAnswers", AuthService.BuildSettingsRequest(state).ToJson());
        }

        [Test]
        public void UnsentAnswers_AreRetried_OnlyWhilePendingWithASession()
        {
            var state = new AppState { accessToken = "t", checkInAnswers = new[] { Entry("M.A5.1", 1) }, checkInAnswersPendingSync = true };
            Assert.IsTrue(AuthService.HasUnsentCheckInAnswers(state));

            state.accessToken = "";
            Assert.IsFalse(AuthService.HasUnsentCheckInAnswers(state), "no session");

            state.accessToken = "t";
            state.checkInAnswersPendingSync = false;
            Assert.IsFalse(AuthService.HasUnsentCheckInAnswers(state), "already sent");
        }

        [Test]
        public void Remember_SetsPending()
        {
            AppState state = AppReducers.RememberCheckInAnswersReducer(new AppState(), AppActions.rememberCheckInAnswers.Invoke(new[] { Entry("M.A5.1", 0) }));

            CollectionAssert.AreEqual(new[] { Entry("M.A5.1", 0) }, state.checkInAnswers);
            Assert.IsTrue(state.checkInAnswersPendingSync);
        }

        [Test]
        public void MarkSynced_KeepsPending_WhenAnsweredMeanwhile()
        {
            string[] sent = { Entry("M.A5.1", 1) };
            var state = new AppState { checkInAnswers = sent.Append(Entry("M.A5.2", 0)).ToArray(), checkInAnswersPendingSync = true };
            Assert.IsTrue(AppReducers.MarkCheckInAnswersSyncedReducer(state, AppActions.markCheckInAnswersSynced.Invoke(sent)).checkInAnswersPendingSync);

            state.checkInAnswers = sent;
            Assert.IsFalse(AppReducers.MarkCheckInAnswersSyncedReducer(state, AppActions.markCheckInAnswersSynced.Invoke(sent)).checkInAnswersPendingSync);
        }

        [Test]
        public void Logout_ClearsAnswers()
        {
            var state = new AppState { checkInAnswers = new[] { Entry("M.A5.1", 1) }, checkInAnswersPendingSync = true };

            AppState after = AppReducers.LogoutReducer(state, AppActions.logout.Invoke());

            Assert.IsEmpty(after.checkInAnswers);
            Assert.IsFalse(after.checkInAnswersPendingSync);
        }

        [Test]
        public void AppStateCopy_DeepCopiesAnswers()
        {
            var state = new AppState { checkInAnswers = new[] { "a" }, checkInAnswersPendingSync = true };
            AppState copy = state.Copy();
            state.checkInAnswers[0] = "b";

            Assert.AreEqual("a", copy.checkInAnswers[0]);
            Assert.IsTrue(copy.checkInAnswersPendingSync);
        }
    }
}
