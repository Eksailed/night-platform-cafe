using UnityEngine;

namespace NightPlatform.Crafting
{
    public class BrewMiniGameModel
    {
        public const float DefaultSweetSpotMin = 0.55f;
        public const float DefaultSweetSpotMax = 0.80f;
        public const float SweetSpotClampMin = 0.10f;
        public const float SweetSpotClampMax = 0.95f;
        public const float FillSpeedPerSecond = 0.55f;

        private bool _simplifiedMode;

        public float Progress { get; private set; }
        public bool IsHolding { get; private set; }
        public float SweetSpotMin { get; private set; } = DefaultSweetSpotMin;
        public float SweetSpotMax { get; private set; } = DefaultSweetSpotMax;
        public bool LastResultPerfect { get; private set; }

        public void BeginHold(bool simplifiedMode, float sweetSpotBonusWidth = 0f)
        {
            _simplifiedMode = simplifiedMode;
            Progress = 0f;
            IsHolding = true;
            LastResultPerfect = false;

            float halfBonus = Mathf.Max(0f, sweetSpotBonusWidth) * 0.5f;
            SweetSpotMin = Mathf.Clamp(DefaultSweetSpotMin - halfBonus, SweetSpotClampMin, SweetSpotClampMax);
            SweetSpotMax = Mathf.Clamp(DefaultSweetSpotMax + halfBonus, SweetSpotClampMin, SweetSpotClampMax);
        }

        public void Tick(float deltaTime)
        {
            if (!IsHolding || deltaTime <= 0f)
            {
                return;
            }

            Progress = Mathf.Clamp01(Progress + deltaTime * FillSpeedPerSecond);
        }

        public bool ReleaseHold()
        {
            bool isPerfect = _simplifiedMode || (Progress >= SweetSpotMin && Progress <= SweetSpotMax);
            IsHolding = false;
            LastResultPerfect = isPerfect;
            return isPerfect;
        }

        public void Reset()
        {
            _simplifiedMode = false;
            Progress = 0f;
            IsHolding = false;
            LastResultPerfect = false;
            SweetSpotMin = DefaultSweetSpotMin;
            SweetSpotMax = DefaultSweetSpotMax;
        }
    }
}
