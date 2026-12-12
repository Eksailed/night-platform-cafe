using NightPlatform.Data;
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

        public const float CoarseSpeedMultiplier = 1.25f;
        public const float CoarseSweetSpotOffset = 0.06f;
        public const float MediumSpeedMultiplier = 1.00f;
        public const float MediumSweetSpotOffset = 0f;
        public const float FineSpeedMultiplier = 0.82f;
        public const float FineSweetSpotOffset = -0.05f;
        public const float FineMk2SweetSpotOffset = 0.04f;

        private bool _simplifiedMode;

        public float Progress { get; private set; }
        public bool IsHolding { get; private set; }
        public float SweetSpotMin { get; private set; } = DefaultSweetSpotMin;
        public float SweetSpotMax { get; private set; } = DefaultSweetSpotMax;
        public bool LastResultPerfect { get; private set; }
        public float SpeedMultiplier { get; private set; } = 1f;
        public GrindSetting ActiveGrind { get; private set; } = GrindSetting.Medium;

        public void BeginHold(bool simplifiedMode, float sweetSpotBonusWidth = 0f)
        {
            BeginHold(simplifiedMode, sweetSpotBonusWidth, GrindSetting.Medium, hasGrinderMk2: false);
        }

        public void BeginHold(bool simplifiedMode, float sweetSpotBonusWidth, GrindSetting grind, bool hasGrinderMk2 = false)
        {
            _simplifiedMode = simplifiedMode;
            Progress = 0f;
            IsHolding = true;
            LastResultPerfect = false;
            ActiveGrind = grind;

            float grindWidthOffset;
            switch (grind)
            {
                case GrindSetting.Coarse:
                    SpeedMultiplier = CoarseSpeedMultiplier;
                    grindWidthOffset = CoarseSweetSpotOffset;
                    break;

                case GrindSetting.Fine:
                    SpeedMultiplier = FineSpeedMultiplier;
                    grindWidthOffset = hasGrinderMk2 ? FineMk2SweetSpotOffset : FineSweetSpotOffset;
                    break;

                default:
                    SpeedMultiplier = MediumSpeedMultiplier;
                    grindWidthOffset = MediumSweetSpotOffset;
                    break;
            }

            float halfWidthDelta = (Mathf.Max(0f, sweetSpotBonusWidth) + grindWidthOffset) * 0.5f;
            SweetSpotMin = Mathf.Clamp(DefaultSweetSpotMin - halfWidthDelta, SweetSpotClampMin, SweetSpotClampMax);
            SweetSpotMax = Mathf.Clamp(DefaultSweetSpotMax + halfWidthDelta, SweetSpotMin, SweetSpotClampMax);
        }

        public void Tick(float deltaTime)
        {
            if (!IsHolding || deltaTime <= 0f)
            {
                return;
            }

            Progress = Mathf.Clamp01(Progress + deltaTime * FillSpeedPerSecond * SpeedMultiplier);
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
            SpeedMultiplier = 1f;
            ActiveGrind = GrindSetting.Medium;
        }
    }
}
