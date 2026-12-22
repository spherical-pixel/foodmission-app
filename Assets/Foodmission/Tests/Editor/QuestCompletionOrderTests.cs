using System;

using NUnit.Framework;

using UnityEngine;

namespace eu.foodmission.platform.Tests
{
    [TestFixture]
    public class QuestCompletionOrderTests
    {
        private string _user;

        [SetUp]
        public void SetUp() => _user = Guid.NewGuid().ToString();

        [TearDown]
        public void TearDown() => PlayerPrefs.DeleteKey(QuestCompletionOrder.PrefsKey(_user));

        [Test]
        public void Update_NewOnesGoLast()
        {
            CollectionAssert.AreEqual(new[] { "A", "C" }, QuestCompletionOrder.Update(_user, "q1", new[] { "A", "C" }));
            CollectionAssert.AreEqual(new[] { "A", "C", "B" }, QuestCompletionOrder.Update(_user, "q1", new[] { "A", "B", "C" }));
            CollectionAssert.AreEqual(new[] { "A", "C", "B" }, QuestCompletionOrder.Update(_user, "q1", new[] { "A", "B", "C" }), "kept");
        }

        [Test]
        public void Update_AnotherQuest_StartsAgain()
        {
            QuestCompletionOrder.Update(_user, "q1", new[] { "B" });

            CollectionAssert.AreEqual(new[] { "A", "B" }, QuestCompletionOrder.Update(_user, "q2", new[] { "A", "B" }));
        }

        [Test]
        public void Update_NoLongerCompleted_IsForgotten()
        {
            QuestCompletionOrder.Update(_user, "q1", new[] { "A", "B" });

            CollectionAssert.AreEqual(new[] { "B" }, QuestCompletionOrder.Update(_user, "q1", new[] { "B" }));
        }

        [Test]
        public void Update_WithoutUser_KeepsTheQuestOrder()
        {
            CollectionAssert.AreEqual(new[] { "A", "B" }, QuestCompletionOrder.Update(null, "q1", new[] { "A", "B" }));
        }
    }
}
