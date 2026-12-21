using NUnit.Framework;

namespace eu.foodmission.platform.Tests
{
    /// <summary>settings.inAppNotificationsMigrated: the one-time notification clean-up, remembered per account.</summary>
    [TestFixture]
    public class InAppNotificationsMigratedTests
    {
        private static AppState Synced(AppState state, bool? server)
        {
            var payload = new AppActions.ProfilePayload(
                yearOfBirth: 1990, country: "ES", region: "", zip: "", gender: "", annualIncome: "",
                educationLevel: "", activityLevel: "",
                settings: new UserSettingsDto { inAppNotificationsMigrated = server });
            return AppReducers.ProfileSyncedReducer(state, AppActions.profileSynced.Invoke(payload));
        }

        [Test]
        public void ProfileSynced_TakesTheServerValue()
        {
            AppState migrated = Synced(new AppState(), true);
            Assert.IsTrue(migrated.inAppNotificationsMigrated);
            Assert.IsFalse(migrated.inAppNotificationsMigratedPendingSync);

            AppState notMigrated = Synced(new AppState(), null);
            Assert.IsFalse(notMigrated.inAppNotificationsMigrated);
            Assert.IsFalse(notMigrated.inAppNotificationsMigratedPendingSync);
        }

        [Test]
        public void ProfileSynced_ServerLacksIt_KeepsLocalAndSendsIt()
        {
            AppState state = Synced(new AppState { inAppNotificationsMigrated = true }, null);

            Assert.IsTrue(state.inAppNotificationsMigrated);
            Assert.IsTrue(state.inAppNotificationsMigratedPendingSync);
        }

        [Test]
        public void SettingsRequest_SendsItOnlyWhilePending()
        {
            AppState state = AppReducers.MarkInAppNotificationsMigratedReducer(new AppState(), AppActions.markInAppNotificationsMigrated.Invoke());
            StringAssert.Contains("\"inAppNotificationsMigrated\":true", AuthService.BuildSettingsRequest(state).ToJson());

            state = AppReducers.MarkInAppNotificationsMigratedSyncedReducer(state, AppActions.markInAppNotificationsMigratedSynced.Invoke());
            Assert.IsTrue(state.inAppNotificationsMigrated);
            StringAssert.DoesNotContain("inAppNotificationsMigrated", AuthService.BuildSettingsRequest(state).ToJson());
        }

        [Test]
        public void HasUnsentSettings_NeedsASession()
        {
            var state = new AppState { inAppNotificationsMigrated = true, inAppNotificationsMigratedPendingSync = true };
            Assert.IsFalse(AuthService.HasUnsentSettings(state));

            state.accessToken = "t";
            Assert.IsTrue(AuthService.HasUnsentSettings(state));

            state.inAppNotificationsMigratedPendingSync = false;
            Assert.IsFalse(AuthService.HasUnsentSettings(state));
        }

        [Test]
        public void Logout_ForgetsIt_ForTheNextAccount()
        {
            var state = new AppState { inAppNotificationsMigrated = true, inAppNotificationsMigratedPendingSync = true };

            AppState after = AppReducers.LogoutReducer(state, AppActions.logout.Invoke());

            Assert.IsFalse(after.inAppNotificationsMigrated);
            Assert.IsFalse(after.inAppNotificationsMigratedPendingSync);
        }
    }
}
