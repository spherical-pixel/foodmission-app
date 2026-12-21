using UnityEngine;

namespace eu.foodmission.platform
{
    public class AvatarAnimationController : MonoBehaviour
    {
        private Animator _animator;



        private int _triggerCelebration = Animator.StringToHash("triggerCelebration");
        private int _moodHash = Animator.StringToHash("mood");

        private AvatarMood _currentMood = AvatarMood.Neutral;

        public AvatarMood CurrentMood
        {
            get => _currentMood;
            set
            {
                if (_animator == null)
                {
                    Debug.LogError($"[{GetType().Name}] Animator component not found on GameObject '{gameObject.name}'");
                    return;
                }

                if (_currentMood != value)
                {
                    _currentMood = value;
                    _animator.SetInteger(_moodHash, (int)_currentMood);
                }
            }
        }

        // Start is called once before the first execution of Update after the MonoBehaviour is created
        void Start()
        {
            if (_animator == null)
            {
                _animator = GetComponent<Animator>();
            }
            if (_animator == null)
            {
                Debug.LogError($"[{GetType().Name}] Animator component not found on GameObject '{gameObject.name}'");
            }

            _animator.SetInteger(_moodHash, (int)_currentMood);
        }

        public void TriggerCelebration()
        {
            _animator.SetTrigger(_triggerCelebration);
        }

        /// <summary>
        /// Neutral and idle right away. The mood alone is not enough: a celebration keeps playing, and a trigger that was
        /// not consumed yet (they wait for the current clip, and the reward dialog sends several) would start one later.
        /// </summary>
        public void ResetToIdle()
        {
            if (_animator == null)
            {
                _animator = GetComponent<Animator>();
            }
            if (_animator == null)
            {
                return;
            }

            _currentMood = AvatarMood.Neutral;
            _animator.ResetTrigger(_triggerCelebration);
            _animator.SetInteger(_moodHash, (int)_currentMood);
            _animator.Play("idle", 0, 0f);
        }

        public void UpdateAnimationController(float deltaTime = 0.0f)
        {
            _animator.Update(deltaTime);
        }

    }
}
