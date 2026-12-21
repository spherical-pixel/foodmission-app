using NUnit.Framework;

using UnityEditor;
using UnityEngine;

namespace eu.foodmission.platform.Tests
{
    [TestFixture]
    public class AvatarAnimationControllerTests
    {
        private GameObject _avatar;
        private AvatarAnimationController _controller;
        private Animator _animator;

        [SetUp]
        public void SetUp()
        {
            _avatar = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Foodmission/prefabs/avatar.prefab"));
            _controller = _avatar.GetComponentInChildren<AvatarAnimationController>(true);
            _animator = _controller.GetComponent<Animator>();
            _animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            _animator.Update(0f);
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_avatar);

        private bool IsCelebrating()
        {
            AnimatorStateInfo state = _animator.GetCurrentAnimatorStateInfo(0);
            return state.IsName("celebration1") || state.IsName("celebration2");
        }

        private bool CelebratesWithin(float seconds)
        {
            for (float t = 0f; t < seconds; t += 0.05f)
            {
                _animator.Update(0.05f);
                if (IsCelebrating())
                {
                    return true;
                }
            }
            return false;
        }

        [Test]
        public void ResetToIdle_DropsACelebrationStillWaiting()
        {
            _animator.SetTrigger("triggerCelebration");
            _controller.ResetToIdle();

            Assert.IsFalse(CelebratesWithin(15f));
        }

        [Test]
        public void ResetToIdle_CutsACelebrationInProgress()
        {
            _animator.SetTrigger("triggerCelebration");
            Assert.IsTrue(CelebratesWithin(15f), "the avatar celebrates without the reset");

            _controller.ResetToIdle();
            _animator.Update(0f);

            Assert.IsTrue(_animator.GetCurrentAnimatorStateInfo(0).IsName("idle"));
            Assert.IsFalse(CelebratesWithin(15f));
        }
    }
}
