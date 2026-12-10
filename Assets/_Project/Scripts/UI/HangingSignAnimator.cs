using UnityEngine;

namespace NightPlatform.UI
{
    /// <summary>
    /// Animates the Pause Menu's hanging «ПЕРЕРЫВ» café door sign pivoted at top-center (0.5, 1.0).
    /// Launches a cozy damped pendulum rock on enable and settles smoothly into an ultra-subtle
    /// ambient sway using unscaled time so it stays alive while the game is paused.
    /// </summary>
    public class HangingSignAnimator : MonoBehaviour
    {
        private const float MaxSubStepSeconds = 1f / 120f;
        private const float MaxFrameDeltaSeconds = 0.1f;
        private const float MaxSwingAngleDeg = 16f;
        private const float AmbientFadeInSeconds = 1.2f;

        [Header("Target")]
        [SerializeField] private RectTransform signRect;
        [SerializeField] private bool enforceTopCenterPivot = true;

        [Header("Damped Pendulum Rock")]
        [SerializeField] private float initialAngleDeg = 4.5f;
        [SerializeField] private float damping = 1.8f;
        [SerializeField] private float frequency = 2.2f;

        [Header("Ambient Sway")]
        [SerializeField] private float ambientAngleDeg = 0.45f;
        [SerializeField] private float ambientFrequency = 0.28f;

        private float _rockAngleDeg;
        private float _rockVelocityDeg;
        private float _elapsedUnscaled;
        private float _ambientTime;
        private float _currentAngleDeg;
        private float _nextKickSign = 1f;

        public float CurrentAngleDeg => _currentAngleDeg;

        private void Awake()
        {
            ResolveTarget();
        }

        private void OnEnable()
        {
            ResolveTarget();
            EnsureTopCenterPivot();

            _rockAngleDeg = initialAngleDeg;
            _rockVelocityDeg = 0f;
            _elapsedUnscaled = 0f;
            _ambientTime = 0f;
            _nextKickSign = 1f;

            ApplyAngle(_rockAngleDeg);
        }

        private void OnDisable()
        {
            _rockAngleDeg = 0f;
            _rockVelocityDeg = 0f;
            ApplyAngle(0f);
        }

        private void Update()
        {
            if (signRect == null)
            {
                ResolveTarget();
                if (signRect == null)
                    return;
            }

            float dt = Time.unscaledDeltaTime;
            if (dt <= 0f)
                return;

            float clampedDt = Mathf.Min(dt, MaxFrameDeltaSeconds);
            _elapsedUnscaled += clampedDt;
            _ambientTime += clampedDt;

            StepDampedPendulum(clampedDt);

            float ambientBlend = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_elapsedUnscaled / AmbientFadeInSeconds));
            float ambientAngle = Mathf.Sin(_ambientTime * ambientFrequency * Mathf.PI * 2f) * ambientAngleDeg * ambientBlend;

            ApplyAngle(_rockAngleDeg + ambientAngle);
        }

        /// <summary>
        /// Applies a playful pendulum impulse when the sign or pause control is clicked/toggled.
        /// </summary>
        public void KickSway(float impulseDeg = 3.5f)
        {
            if (Mathf.Approximately(impulseDeg, 0f))
                return;

            ResolveTarget();
            EnsureTopCenterPivot();

            float magnitude = Mathf.Abs(impulseDeg);
            float direction;
            if (impulseDeg < 0f)
            {
                direction = -1f;
            }
            else
            {
                direction = _nextKickSign;
                _nextKickSign = -_nextKickSign;
            }

            float omega = Mathf.Max(0.5f, frequency * Mathf.PI * 2f);
            float velocityKick = direction * magnitude * omega * 1.15f;
            _rockVelocityDeg += velocityKick;

            float maxVelocity = MaxSwingAngleDeg * omega;
            _rockVelocityDeg = Mathf.Clamp(_rockVelocityDeg, -maxVelocity, maxVelocity);
        }

        private void StepDampedPendulum(float dt)
        {
            float safeFrequency = Mathf.Max(0.1f, frequency);
            float safeDamping = Mathf.Max(0f, damping);
            float omegaDamped = safeFrequency * Mathf.PI * 2f;
            float stiffness = (omegaDamped * omegaDamped) + (safeDamping * safeDamping);

            float remaining = dt;
            while (remaining > 0f)
            {
                float step = Mathf.Min(remaining, MaxSubStepSeconds);
                float acceleration = (-stiffness * _rockAngleDeg) - (2f * safeDamping * _rockVelocityDeg);
                _rockVelocityDeg += acceleration * step;
                _rockAngleDeg += _rockVelocityDeg * step;
                remaining -= step;
            }

            _rockAngleDeg = Mathf.Clamp(_rockAngleDeg, -MaxSwingAngleDeg, MaxSwingAngleDeg);

            if (Mathf.Abs(_rockAngleDeg) < 0.0005f && Mathf.Abs(_rockVelocityDeg) < 0.0005f)
            {
                _rockAngleDeg = 0f;
                _rockVelocityDeg = 0f;
            }
        }

        private void ResolveTarget()
        {
            if (signRect == null)
                signRect = transform as RectTransform;
        }

        private void EnsureTopCenterPivot()
        {
            if (!enforceTopCenterPivot || signRect == null)
                return;

            Vector2 targetPivot = new Vector2(0.5f, 1.0f);
            if ((signRect.pivot - targetPivot).sqrMagnitude <= 0.0001f)
                return;

            Vector2 deltaPivot = targetPivot - signRect.pivot;
            Vector2 size = signRect.rect.size;
            signRect.pivot = targetPivot;
            signRect.anchoredPosition += new Vector2(deltaPivot.x * size.x, deltaPivot.y * size.y);
        }

        private void ApplyAngle(float angleDeg)
        {
            _currentAngleDeg = angleDeg;
            if (signRect != null)
                signRect.localEulerAngles = new Vector3(0f, 0f, angleDeg);
        }
    }
}
