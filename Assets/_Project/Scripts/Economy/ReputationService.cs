using System;
using NightPlatform.Data;
using UnityEngine;

namespace NightPlatform.Economy
{
    public class ReputationService
    {
        public const float MinStars = 1.0f;
        public const float MaxStars = 5.0f;
        public const float DefaultStars = 4.0f;

        private const float IdealDelta = 0.08f;
        private const float GoodDelta = 0.02f;
        private const float MismatchDelta = -0.08f;
        private const float MissedGuestDelta = -0.10f;
        private const float TipRampStartStars = 3.0f;
        private const float TipRampSpanStars = 2.0f;
        private const float MaxPassiveTipBonus = 0.25f;

        public float Stars { get; private set; }

        public event Action<float> OnReputationChanged;

        public ReputationService(float initialStars = DefaultStars)
        {
            Stars = Mathf.Clamp(initialStars, MinStars, MaxStars);
        }

        public void SetStars(float value)
        {
            Stars = Mathf.Clamp(value, MinStars, MaxStars);
            OnReputationChanged?.Invoke(Stars);
        }

        public void ApplyServeResult(SatisfactionTier tier)
        {
            float delta;
            switch (tier)
            {
                case SatisfactionTier.Ideal:
                    delta = IdealDelta;
                    break;
                case SatisfactionTier.Good:
                    delta = GoodDelta;
                    break;
                default:
                    delta = MismatchDelta;
                    break;
            }

            SetStars(Stars + delta);
        }

        public void ApplyMissedGuest()
        {
            SetStars(Stars + MissedGuestDelta);
        }

        public float GetPassiveTipBonus()
        {
            if (Stars <= TipRampStartStars)
            {
                return 0f;
            }

            return Mathf.Clamp01((Stars - TipRampStartStars) / TipRampSpanStars) * MaxPassiveTipBonus;
        }
    }
}
