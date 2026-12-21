using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

using NUnit.Framework;

namespace eu.foodmission.platform.Tests
{
    [TestFixture]
    public class InAppNotificationServiceTests
    {
        private const string TwoUnread = @"{ ""data"": [
            { ""id"": ""n2"", ""type"": ""BADGE_EARNED"", ""data"": { ""badgeId"": ""b"", ""badgeCode"": ""CHEF"" }, ""createdAt"": ""2026-12-20T10:05:00.000Z"", ""readAt"": null },
            { ""id"": ""n1"", ""type"": ""MISSION_COMPLETED"", ""data"": { ""missionCode"": ""M.B1.1"" }, ""createdAt"": ""2026-12-20T10:00:00.000Z"", ""readAt"": null }
        ], ""total"": 2, ""page"": 1, ""limit"": 100, ""totalPages"": 1 }";

        private sealed class TestableService : InAppNotificationService
        {
            public readonly List<string> Requests = new List<string>();
            public string LastBody;
            public Func<string, (string, ApiErrorResponse)> Respond;

            public TestableService(IStoreService store, ILocalStorageService storage) : base(store, storage)
            {
            }

            protected override Task<(string Json, ApiErrorResponse Error)> SendAsync(string method, string path, string body = "{}")
            {
                Requests.Add($"{method} {path}");
                LastBody = body;
                return Task.FromResult(Respond(path));
            }
        }

        private static readonly ApiErrorResponse Offline = new ApiErrorResponse { statusCode = 0, message = "offline" };

        private TestStoreService _store;
        private TestLocalStorageService _storage;
        private TestableService _service;

        [SetUp]
        public void SetUp()
        {
            _store = new TestStoreService();
            _store.SetAppState(new AppState { userId = "u1", accessToken = "token", tokenType = "Bearer" });
            _storage = new TestLocalStorageService();
            _service = new TestableService(_store, _storage) { Respond = path => (path.StartsWith("?") ? TwoUnread : "{}", null) };
        }

        [TearDown]
        public void TearDown() => _store.Dispose();

        [Test]
        public async Task GetUnread_ReturnsOldestFirst_WithData()
        {
            var (unread, error) = await _service.GetUnreadAsync();

            Assert.IsNull(error);
            CollectionAssert.AreEqual(new[] { "n1", "n2" }, unread.Select(n => n.id));
            Assert.AreEqual("M.B1.1", unread[0].Get("missionCode"));
            Assert.IsNull(unread[0].Get("badgeCode"));
            Assert.AreEqual(new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc), unread[0].createdAt.ToUniversalTime());
            CollectionAssert.AreEqual(new[] { "GET ?unreadOnly=true&limit=100" }, _service.Requests);
        }

        [Test]
        public async Task GetUnread_OnError_ReturnsIt()
        {
            _service.Respond = _ => (null, Offline);

            var (unread, error) = await _service.GetUnreadAsync();

            Assert.IsNull(unread);
            Assert.AreSame(Offline, error);
        }

        [Test]
        public async Task MarkRead_Confirmed_IsForgotten()
        {
            await _service.MarkReadAsync("n1", null, "n1");

            CollectionAssert.AreEqual(new[] { "POST /n1/read" }, _service.Requests);
            Assert.IsFalse(_storage.HasValue(InAppNotificationService.StorageKey("u1")));
        }

        [Test]
        public async Task MarkRead_ConfirmedWhileAnOlderListArrives_IsNotReturned()
        {
            await _service.MarkReadAsync("n1");

            var (unread, _) = await _service.GetUnreadAsync();

            CollectionAssert.AreEqual(new[] { "n2" }, unread.Select(n => n.id));
        }

        [Test]
        public async Task MarkRead_Offline_IsHiddenAndSentAgain()
        {
            _service.Respond = _ => (null, Offline);
            await _service.MarkReadAsync("n1");

            // App restarted, the list works but the read still fails: not shown twice
            _service = new TestableService(_store, _storage) { Respond = path => path.StartsWith("?") ? (TwoUnread, null) : (null, Offline) };
            var (unread, _) = await _service.GetUnreadAsync();
            CollectionAssert.AreEqual(new[] { "n2" }, unread.Select(n => n.id));

            _service.Requests.Clear();
            _service.Respond = path => (path.StartsWith("?") ? TwoUnread : "{}", null);
            await _service.GetUnreadAsync();
            Assert.AreEqual("POST /n1/read", _service.Requests[0]);
            Assert.IsFalse(_storage.HasValue(InAppNotificationService.StorageKey("u1")));
        }

        [Test]
        public async Task MarkRead_DeletedOnServer_IsForgotten()
        {
            _service.Respond = _ => (null, new ApiErrorResponse { statusCode = 404 });

            await _service.MarkReadAsync("n1");

            Assert.IsFalse(_storage.HasValue(InAppNotificationService.StorageKey("u1")));
        }

        [Test]
        public async Task PendingReads_BelongToTheirUser()
        {
            _service.Respond = _ => (null, Offline);
            await _service.MarkReadAsync("n1");
            _store.SetAppState(new AppState { userId = "u2", accessToken = "token" });
            _service.Requests.Clear();

            await _service.GetUnreadAsync();

            Assert.IsFalse(_service.Requests.Any(r => r.StartsWith("POST")));
            Assert.IsTrue(_storage.HasValue(InAppNotificationService.StorageKey("u1")));
        }

        [Test]
        public async Task MarkAllRead_SendsTheLimitInUtc()
        {
            Assert.IsTrue(await _service.MarkAllReadAsync(new DateTime(2026, 12, 20, 10, 0, 0, 123, DateTimeKind.Utc)));

            CollectionAssert.AreEqual(new[] { "POST /read-all" }, _service.Requests);
            Assert.AreEqual(@"{""upTo"":""2026-12-20T10:00:00.123Z""}", _service.LastBody);

            _service.Respond = _ => (null, Offline);
            Assert.IsFalse(await _service.MarkAllReadAsync(DateTime.UtcNow));
        }

        [Test]
        public async Task GetSummary_ParsesNullLatest()
        {
            _service.Respond = _ => (@"{ ""unreadCount"": 0, ""latestCreatedAt"": null }", null);

            var (summary, error) = await _service.GetSummaryAsync();

            Assert.IsNull(error);
            Assert.AreEqual(0, summary.unreadCount);
            Assert.IsNull(summary.latestCreatedAt);
        }
    }
}
