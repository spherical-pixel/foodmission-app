using System.Collections.Generic;
using System.Linq;

using NUnit.Framework;

namespace eu.foodmission.platform.Tests
{
    [TestFixture]
    public class QuestDetailTodoTests
    {
        private int _step;

        [SetUp]
        public void SetUp() => _step = 0;

        private QuestActivityDisplayItem Item(string type, string code, bool completed = false, bool failed = false, bool canStart = false, bool retry = false) =>
            new QuestActivityDisplayItem
            {
                Item = new QuestItem { contentType = type, contentCode = code },
                StepIndex = ++_step,
                IsCompleted = completed,
                IsFailed = failed,
                CanStart = canStart,
                Retry = retry
            };

        private static string[] Codes(IReadOnlyList<QuestTodoRow> rows) => rows.Select(r => r.Activity.Item.contentCode).ToArray();

        [Test]
        public void For_LightTypesGroupedFirst_ThenEachMissionAndChallenge()
        {
            IReadOnlyList<QuestTodoRow> rows = QuestDetailTodo.For(new[]
            {
                Item(QuestContentType.FoodFact, "F1", completed: true),
                Item(QuestContentType.Challenge, "C1"),
                Item(QuestContentType.Challenge, "C2"),
                Item(QuestContentType.FoodFact, "F2"),
                Item(QuestContentType.FoodFact, "F3"),
                Item(QuestContentType.Quiz, "Q1"),
                Item(QuestContentType.Mission, "M1"),
                Item(QuestContentType.Mission, "M2")
            });

            CollectionAssert.AreEqual(new[] { "Q1", "F2", "M1", "M2", "C1", "C2" }, Codes(rows));
            CollectionAssert.AreEqual(new int?[] { 1, 2, null, null, null, null }, rows.Select(r => r.Count).ToArray());
        }

        [Test]
        public void For_MissionsAreRunningThenToStartThenFailed()
        {
            IReadOnlyList<QuestTodoRow> rows = QuestDetailTodo.For(new[]
            {
                Item(QuestContentType.Mission, "FAILED", failed: true),
                Item(QuestContentType.Mission, "TO_START", canStart: true),
                Item(QuestContentType.Mission, "RUNNING")
            });

            CollectionAssert.AreEqual(new[] { "RUNNING", "TO_START", "FAILED" }, Codes(rows));
        }

        [Test]
        public void For_AQuizAnsweredWrong_DoesNotHideTheOthers()
        {
            QuestTodoRow row = QuestDetailTodo.For(new[]
            {
                Item(QuestContentType.Quiz, "WRONG", retry: true),
                Item(QuestContentType.Quiz, "NEW")
            }).Single();

            Assert.AreEqual("NEW", row.Activity.Item.contentCode);
            Assert.AreEqual(2, row.Count);
        }

        [Test]
        public void For_NothingPending_IsEmpty()
        {
            CollectionAssert.IsEmpty(QuestDetailTodo.For(new[] { Item(QuestContentType.Quiz, "Q1", completed: true) }));
            CollectionAssert.IsEmpty(QuestDetailTodo.For(null));
        }
    }
}
