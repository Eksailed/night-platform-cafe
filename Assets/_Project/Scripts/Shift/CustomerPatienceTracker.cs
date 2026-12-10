using System;
using NightPlatform.Data;
using UnityEngine;

namespace NightPlatform.Shift
{
    public class CustomerPatienceTracker
    {
        public const float DefaultRushedDuration = 32f;
        public const float DefaultStandardDuration = 58f;
        public const float DefaultRelaxedDuration = float.PositiveInfinity;

        public const float RushedFastTipBonus = 0.35f;
        public const float StandardFastTipBonus = 0.15f;
        public const float RelaxedFastTipBonus = 0f;

        private bool _isRunning;
        private bool _expiredEventFired;

        public PatienceType Type { get; private set; } = PatienceType.Relaxed;
        public bool HasTimer => Type != PatienceType.Relaxed;
        public float RemainingSeconds { get; private set; } = DefaultRelaxedDuration;
        public float TotalSeconds { get; private set; } = DefaultRelaxedDuration;
        public bool IsTimedOut { get; private set; }

        public float RemainingNormalized
        {
            get
            {
                if (!HasTimer || TotalSeconds <= 0f || float.IsInfinity(TotalSeconds))
                {
                    return 1f;
                }

                return Mathf.Clamp01(RemainingSeconds / TotalSeconds);
            }
        }

        public bool QualifiesForFastTip => HasTimer && !IsTimedOut && RemainingNormalized >= 0.5f;

        public float FastTipBonus
        {
            get
            {
                if (!QualifiesForFastTip)
                {
                    return 0f;
                }

                switch (Type)
                {
                    case PatienceType.Rushed:
                        return RushedFastTipBonus;
                    case PatienceType.Standard:
                        return StandardFastTipBonus;
                    default:
                        return RelaxedFastTipBonus;
                }
            }
        }

        public event Action OnPatienceExpired;

        public static float GetDefaultDuration(PatienceType type)
        {
            switch (type)
            {
                case PatienceType.Rushed:
                    return DefaultRushedDuration;
                case PatienceType.Standard:
                    return DefaultStandardDuration;
                default:
                    return DefaultRelaxedDuration;
            }
        }

        public void StartForWithMultiplier(PatienceType type, float patienceMultiplier)
        {
            if (type == PatienceType.Relaxed)
            {
                StartFor(type);
                return;
            }

            float safeMultiplier = Mathf.Max(0.1f, patienceMultiplier);
            StartFor(type, GetDefaultDuration(type) * safeMultiplier);
        }

        public void StartFor(PatienceType type, float durationOverride = -1f)
        {
            Type = type;
            IsTimedOut = false;
            _expiredEventFired = false;
            _isRunning = true;

            if (type == PatienceType.Relaxed)
            {
                TotalSeconds = DefaultRelaxedDuration;
                RemainingSeconds = DefaultRelaxedDuration;
            }
            else
            {
                float defaultDuration = type == PatienceType.Rushed
                    ? DefaultRushedDuration
                    : DefaultStandardDuration;
                TotalSeconds = durationOverride > 0f ? durationOverride : defaultDuration;
                RemainingSeconds = TotalSeconds;
            }
        }

        public void Stop()
        {
            _isRunning = false;
        }

        public void Tick(float deltaTime, bool isPaused)
        {
            if (!_isRunning || isPaused || !HasTimer || IsTimedOut || deltaTime <= 0f)
            {
                return;
            }

            RemainingSeconds = Mathf.Max(0f, RemainingSeconds - deltaTime);

            if (RemainingSeconds <= 0f)
            {
                RemainingSeconds = 0f;
                IsTimedOut = true;
                _isRunning = false;

                if (!_expiredEventFired)
                {
                    _expiredEventFired = true;
                    OnPatienceExpired?.Invoke();
                }
            }
        }
    }
}
