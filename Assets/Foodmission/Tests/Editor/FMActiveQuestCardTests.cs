using NUnit.Framework;

using UnityEngine.UIElements;

using eu.foodmission.platform.Components;

namespace eu.foodmission.platform.Tests
{
    [TestFixture]
    public class FMActiveQuestCardTests
    {
        private static int Completed(FMActiveQuestCard card) => card.Query(className: "fm-active-quest-node--completed").ToList().Count;

        [Test]
        public void Setup_WithoutNewProgress_ShowsTheFinalState()
        {
            var card = new FMActiveQuestCard();
            card.Setup("Quest", new[] { false, true, true });

            Assert.AreEqual(2, Completed(card));
            Assert.IsTrue(card.ProgressAnimation.IsCompleted);
        }

        [Test]
        public void Setup_WithNewProgress_StartsWhereItWasLeft_AndARefreshDoesNotCutIt()
        {
            var card = new FMActiveQuestCard();
            card.Setup("Quest", new[] { true, true, true, false }, 1);
            card.Setup("Quest", new[] { true, true, true, false }, 3);

            Assert.AreEqual(1, Completed(card));
            Assert.IsFalse(card.ProgressAnimation.IsCompleted);
        }

        [TestCase(1, 0)]
        [TestCase(3, 1)]
        [TestCase(3, 2)]
        public void FinishProgressAnimation_CompletesTheNodes_AndEndsTheWait(int count, int seen)
        {
            var card = new FMActiveQuestCard();
            var states = new bool[count];
            System.Array.Fill(states, true);
            card.Setup("Quest", states, seen);
            System.Threading.Tasks.Task animation = card.ProgressAnimation;

            card.FinishProgressAnimation();

            Assert.AreEqual(count, Completed(card));
            Assert.IsTrue(animation.IsCompleted);
        }

        [Test]
        public void Setup_WithTypes_CompletedNodesShowTheirIcon()
        {
            var card = new FMActiveQuestCard();
            card.Setup("Quest", new[] { false, true, true }, 1, new[] { QuestContentType.Mission, QuestContentType.Quiz, QuestContentType.FoodFact });

            var icons = card.Query<Unity.AppUI.UI.Icon>(className: "fm-active-quest-node-icon").ToList();
            CollectionAssert.AreEqual(new[] { "question", "lightbulb" }, icons.ConvertAll(i => i.iconName));
            Assert.IsTrue(icons[1].ClassListContains("fm-active-quest-node-icon--hidden"), "not reached yet");

            card.FinishProgressAnimation();

            Assert.IsFalse(icons[1].ClassListContains("fm-active-quest-node-icon--hidden"));
        }

        [Test]
        public void Setup_FewerCompletedThanSeen_DoesNotAnimate()
        {
            var card = new FMActiveQuestCard();
            card.Setup("Quest", new[] { true, false }, 2);

            Assert.AreEqual(1, Completed(card));
            Assert.IsTrue(card.ProgressAnimation.IsCompleted);
        }
    }
}
