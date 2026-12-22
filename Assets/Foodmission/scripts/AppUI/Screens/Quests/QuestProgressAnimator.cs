using System;
using System.Collections.Generic;

using UnityEngine;
using UnityEngine.UIElements;

namespace eu.foodmission.platform
{
    /// <summary>
    /// Progress of the quest detail when coming back from an activity: the bar grows from the old count and each newly
    /// completed circle fills up and joins the path as the bar reaches it.
    /// </summary>
    internal sealed class QuestProgressAnimator
    {
        // Same rhythm as the Home quest card
        private const float Delay = 0.4f;
        private const float Base = 0.5f;
        private const float PerItem = 0.2f;
        private const float Max = 1.2f;

        private readonly VisualElement _host;
        private readonly Func<bool> _canPlay;
        private IVisualElementScheduledItem _tick;
        private IReadOnlyList<Action> _reveals;
        private Action<float> _showCount;
        private Action _finished;
        private int _from;
        private int _revealed;
        private float _start;

        /// <param name="canPlay">False while something covers the screen: it would play unseen.</param>
        public QuestProgressAnimator(VisualElement host, Func<bool> canPlay)
        {
            _host = host;
            _canPlay = canPlay;
        }

        /// <param name="from">Completed activities before the new ones.</param>
        /// <param name="reveals">One per new activity, in order.</param>
        /// <param name="showCount">Shows a count; fractional while the bar moves.</param>
        public void Play(int from, IReadOnlyList<Action> reveals, Action<float> showCount, Action finished)
        {
            Stop();
            _from = from;
            _reveals = reveals;
            _showCount = showCount;
            _finished = finished;
            _revealed = 0;
            _start = -1f;
            _showCount(from);
            _tick = _host.schedule.Execute(Tick).Every(16);
        }

        /// <summary>Drops it without finishing: the rows it was moving are gone.</summary>
        public void Stop()
        {
            _tick?.Pause();
            _tick = null;
        }

        private void Tick()
        {
            if (_start < 0f)
            {
                if (!_canPlay())
                {
                    return;
                }
                _start = Time.realtimeSinceStartup + Delay;
            }

            float elapsed = Time.realtimeSinceStartup - _start;
            if (elapsed < 0f)
            {
                return;
            }

            float t = Mathf.Clamp01(elapsed / Mathf.Min(Base + PerItem * _reveals.Count, Max));
            float done = t >= 1f ? _reveals.Count : Mathf.SmoothStep(0f, _reveals.Count, t);
            _showCount(_from + done);
            while (_revealed < Mathf.FloorToInt(done))
            {
                _reveals[_revealed++]();
            }
            if (t >= 1f)
            {
                Stop();
                _finished();
            }
        }
    }
}
