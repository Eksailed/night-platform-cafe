using System;
using System.Collections.Generic;
using UnityEngine;

namespace NightPlatform.Shift
{
    public class ShiftClock
    {
        public const float StartHour = 22f;
        public const float EndHour = 29f; // 05:00 next morning

        private readonly HashSet<string> _pauseReasons = new HashSet<string>(StringComparer.Ordinal);
        private float _realSecondsPerGameHour = 36f;
        private bool _endedEventFired;

        public float CurrentHour { get; private set; } = StartHour;
        public bool IsShiftTimeOver => CurrentHour >= EndHour;
        public bool IsPaused => _pauseReasons.Count > 0;
        public float RealSecondsPerGameHour => _realSecondsPerGameHour;

        public float NormalizedProgress =>
            Mathf.Clamp01((CurrentHour - StartHour) / (EndHour - StartHour));

        public string FormattedTime
        {
            get
            {
                int totalMinutes = Mathf.FloorToInt(CurrentHour * 60f + 0.001f);
                int hour = ((totalMinutes / 60) % 24 + 24) % 24;
                int minute = ((totalMinutes % 60) + 60) % 60;
                return $"{hour:00}:{minute:00}";
            }
        }

        public event Action OnShiftTimeEnded;

        public void StartShift(float realSecondsPerGameHour = 36f)
        {
            _realSecondsPerGameHour = realSecondsPerGameHour > 0f ? realSecondsPerGameHour : 36f;
            CurrentHour = StartHour;
            _endedEventFired = false;
            _pauseReasons.Clear();
        }

        public void PushPause(string reason)
        {
            string key = string.IsNullOrEmpty(reason) ? "default" : reason;
            _pauseReasons.Add(key);
        }

        public void PopPause(string reason)
        {
            string key = string.IsNullOrEmpty(reason) ? "default" : reason;
            _pauseReasons.Remove(key);
        }

        public void ClearPauses()
        {
            _pauseReasons.Clear();
        }

        public void Tick(float deltaTime)
        {
            if (deltaTime <= 0f || IsPaused || IsShiftTimeOver)
            {
                return;
            }

            CurrentHour += deltaTime / _realSecondsPerGameHour;

            if (CurrentHour >= EndHour)
            {
                CurrentHour = EndHour;
                if (!_endedEventFired)
                {
                    _endedEventFired = true;
                    OnShiftTimeEnded?.Invoke();
                }
            }
        }
    }
}
