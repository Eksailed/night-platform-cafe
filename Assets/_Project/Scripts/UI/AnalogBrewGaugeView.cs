using NightPlatform.Crafting;
using UnityEngine;
using UnityEngine.UI;

namespace NightPlatform.UI
{
    /// <summary>
    /// Brass espresso pressure-dial gauge for the brew mini-game.
    /// Sweeps a needle smoothly across [minAngleDeg .. maxAngleDeg], highlights the golden
    /// sweet-spot arc via Radial360 fill, and pulses a warm golden glow in the sweet spot or on perfect brew.
    /// </summary>
    public class AnalogBrewGaugeView : MonoBehaviour
    {
        [Header("Gauge Elements")]
        [SerializeField] private RectTransform needleTransform;
        [SerializeField] private Image sweetSpotArcFill;
        [SerializeField] private Image dialGlowImage;

        [Header("Sweep Angles (Unity Z Degrees)")]
        [SerializeField] private float minAngleDeg = 120f;
        [SerializeField] private float maxAngleDeg = -120f;

        private static readonly Color SweetSpotActiveColor = new Color(0.98f, 0.78f, 0.26f, 0.88f);
        private static readonly Color SweetSpotIdleColor = new Color(0.76f, 0.60f, 0.28f, 0.36f);
        private static readonly Color GlowSweetSpotColor = new Color(1.00f, 0.82f, 0.30f, 0.82f);
        private static readonly Color GlowPerfectColor = new Color(1.00f, 0.88f, 0.42f, 0.62f);
        private static readonly Color GlowWarmingColor = new Color(0.92f, 0.56f, 0.20f, 0.28f);
        private static readonly Color GlowOverExtractColor = new Color(0.86f, 0.30f, 0.22f, 0.42f);

        private float _currentAngleDeg;
        private float _targetAngleDeg;
        private bool _needleInitialized;

        private bool _inSweetSpot;
        private bool _isPerfect;
        private bool _isHolding;
        private bool _isOverExtracted;
        private bool _hasBase;
        private float _glowPhase;

        private void Awake()
        {
            _currentAngleDeg = minAngleDeg;
            _targetAngleDeg = minAngleDeg;
            ApplyNeedleAngle(_currentAngleDeg);

            if (dialGlowImage != null)
            {
                Color c = dialGlowImage.color;
                c.a = 0f;
                dialGlowImage.color = c;
            }
        }

        public void UpdateGauge(BrewMiniGameModel model, bool simplifiedMode, bool hasBase)
        {
            if (model == null)
                return;

            _hasBase = hasBase;
            float progress = hasBase ? Mathf.Clamp01(model.Progress) : 0f;
            float sweetMin = simplifiedMode ? 0f : Mathf.Clamp01(model.SweetSpotMin);
            float sweetMax = simplifiedMode ? 1f : Mathf.Clamp01(model.SweetSpotMax);
            if (sweetMax < sweetMin)
                sweetMax = sweetMin;

            _targetAngleDeg = Mathf.Lerp(minAngleDeg, maxAngleDeg, progress);
            if (!_needleInitialized || !Application.isPlaying)
            {
                _currentAngleDeg = _targetAngleDeg;
                _needleInitialized = true;
            }
            else
            {
                float dt = Time.deltaTime;
                float blend = dt > 0f ? (1f - Mathf.Exp(-24f * dt)) : 1f;
                _currentAngleDeg = Mathf.Lerp(_currentAngleDeg, _targetAngleDeg, blend);
            }

            ApplyNeedleAngle(_currentAngleDeg);
            UpdateSweetSpotArc(sweetMin, sweetMax, hasBase, model.IsHolding, model.LastResultPerfect);

            _isHolding = hasBase && model.IsHolding;
            _inSweetSpot = _isHolding && (simplifiedMode || (progress >= sweetMin && progress <= sweetMax));
            _isOverExtracted = _isHolding && !simplifiedMode && progress > sweetMax;
            _isPerfect = hasBase && !model.IsHolding && model.LastResultPerfect;

            ApplyDialGlow(0f);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f)
                return;

            if (_needleInitialized && Mathf.Abs(_targetAngleDeg - _currentAngleDeg) > 0.05f)
            {
                float blend = 1f - Mathf.Exp(-18f * dt);
                _currentAngleDeg = Mathf.Lerp(_currentAngleDeg, _targetAngleDeg, blend);
                ApplyNeedleAngle(_currentAngleDeg);
            }

            if (dialGlowImage != null)
            {
                ApplyDialGlow(dt);
            }
        }

        private void UpdateSweetSpotArc(float sweetMin, float sweetMax, bool hasBase, bool isHolding, bool isPerfect)
        {
            if (sweetSpotArcFill == null)
                return;

            if (sweetSpotArcFill.type != Image.Type.Filled)
                sweetSpotArcFill.type = Image.Type.Filled;
            if (sweetSpotArcFill.fillMethod != Image.FillMethod.Radial360)
                sweetSpotArcFill.fillMethod = Image.FillMethod.Radial360;

            bool clockwise = maxAngleDeg <= minAngleDeg;
            sweetSpotArcFill.fillOrigin = (int)Image.Origin360.Top;
            sweetSpotArcFill.fillClockwise = clockwise;

            float startAngleDeg = Mathf.Lerp(minAngleDeg, maxAngleDeg, sweetMin);
            float endAngleDeg = Mathf.Lerp(minAngleDeg, maxAngleDeg, sweetMax);
            float spanDeg = Mathf.Abs(endAngleDeg - startAngleDeg);

            sweetSpotArcFill.rectTransform.localEulerAngles = new Vector3(0f, 0f, startAngleDeg);
            sweetSpotArcFill.fillAmount = Mathf.Clamp01(spanDeg / 360f);

            if (!hasBase)
            {
                sweetSpotArcFill.color = SweetSpotIdleColor;
            }
            else if (isHolding || isPerfect)
            {
                sweetSpotArcFill.color = SweetSpotActiveColor;
            }
            else
            {
                sweetSpotArcFill.color = Color.Lerp(SweetSpotIdleColor, SweetSpotActiveColor, 0.65f);
            }
        }

        private void ApplyNeedleAngle(float angleDeg)
        {
            if (needleTransform != null)
                needleTransform.localEulerAngles = new Vector3(0f, 0f, angleDeg);
        }

        private void ApplyDialGlow(float dt)
        {
            if (dialGlowImage == null)
                return;

            if (!_hasBase)
            {
                _glowPhase = 0f;
                Color clear = GlowSweetSpotColor;
                clear.a = 0f;
                dialGlowImage.color = clear;
                return;
            }

            if (_inSweetSpot)
            {
                _glowPhase += dt * 7.5f;
                float pulse = 0.70f + 0.30f * Mathf.Sin(_glowPhase);
                Color c = GlowSweetSpotColor;
                c.a *= pulse;
                dialGlowImage.color = c;
            }
            else if (_isPerfect)
            {
                _glowPhase += dt * 3.2f;
                float pulse = 0.72f + 0.28f * Mathf.Sin(_glowPhase);
                Color c = GlowPerfectColor;
                c.a *= pulse;
                dialGlowImage.color = c;
            }
            else if (_isOverExtracted)
            {
                _glowPhase += dt * 9.0f;
                float pulse = 0.65f + 0.35f * Mathf.Sin(_glowPhase);
                Color c = GlowOverExtractColor;
                c.a *= pulse;
                dialGlowImage.color = c;
            }
            else if (_isHolding)
            {
                _glowPhase += dt * 3.5f;
                dialGlowImage.color = GlowWarmingColor;
            }
            else
            {
                _glowPhase = 0f;
                Color off = GlowSweetSpotColor;
                off.a = 0f;
                dialGlowImage.color = off;
            }
        }
    }
}
