using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace NightPlatform.UI
{
    /// <summary>
    /// Reusable cozy tactile feel animator for buttons, ingredient jars, copper kettle, mugs, and interactive props.
    /// Provides smooth hover lift (1.04x), satisfying press squish (0.93x), and elastic spring overshoot rebound
    /// using Time.unscaledDeltaTime so UI feels alive even while the shift clock or menus are paused.
    /// </summary>
    public class TactileFeelAnimator : MonoBehaviour,
        IPointerDownHandler,
        IPointerUpHandler,
        IPointerEnterHandler,
        IPointerExitHandler
    {
        [Header("Scale Targets")]
        [SerializeField] private float hoverScale = 1.04f;
        [SerializeField] private float pressScale = 0.93f;

        [Header("Elastic Spring Dynamics")]
        [SerializeField] private float springStiffness = 290f;
        [SerializeField] private float springDamping = 17.5f;
        [SerializeField] private float releaseReboundStrength = 0.085f;
        [SerializeField] private bool respectSelectableInteractable = true;

        private Selectable _selectable;
        private Vector3 _baseScale = Vector3.one;
        private bool _baseScaleCaptured;

        private float _currentScale = 1f;
        private float _scaleVelocity;
        private bool _isHovered;
        private bool _isPressed;

        private void Awake()
        {
            _selectable = GetComponent<Selectable>();
            CaptureBaseScaleIfNeeded();
        }

        private void OnEnable()
        {
            CaptureBaseScaleIfNeeded();
            _isHovered = false;
            _isPressed = false;
            _currentScale = 1f;
            _scaleVelocity = 0f;
            transform.localScale = _baseScale;
        }

        private void OnDisable()
        {
            _isHovered = false;
            _isPressed = false;
            _currentScale = 1f;
            _scaleVelocity = 0f;
            if (_baseScaleCaptured)
                transform.localScale = _baseScale;
        }

        private void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            if (dt <= 0f) return;

            bool canInteract = IsInteractable();
            if (!canInteract)
            {
                _isHovered = false;
                _isPressed = false;
            }

            float targetScale = _isPressed
                ? pressScale
                : (_isHovered ? hoverScale : 1f);

            // Early-out when settled to avoid unnecessary Transform dirtying
            if (Mathf.Abs(targetScale - _currentScale) < 0.0004f && Mathf.Abs(_scaleVelocity) < 0.0004f)
            {
                if (_currentScale != targetScale)
                {
                    _currentScale = targetScale;
                    _scaleVelocity = 0f;
                    transform.localScale = _baseScale * _currentScale;
                }
                return;
            }

            // Sub-stepped damped harmonic spring for unconditional stability on frame hitches
            int steps = dt > 0.018f ? 2 : 1;
            float subDt = dt / steps;
            for (int i = 0; i < steps; i++)
            {
                float force = (targetScale - _currentScale) * springStiffness;
                _scaleVelocity += force * subDt;
                _scaleVelocity *= Mathf.Exp(-springDamping * subDt);
                _currentScale += _scaleVelocity * subDt;
            }

            _currentScale = Mathf.Clamp(_currentScale, 0.72f, 1.42f);
            transform.localScale = _baseScale * _currentScale;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (!IsInteractable()) return;
            _isHovered = true;
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _isHovered = false;
            _isPressed = false;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (!IsInteractable()) return;
            _isPressed = true;
            // Subtle crisp downward impulse for immediate tactile response
            _scaleVelocity = Mathf.Min(_scaleVelocity, -1.6f);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            bool wasPressed = _isPressed;
            _isPressed = false;

            if (wasPressed && IsInteractable() && releaseReboundStrength > 0f)
                Punch(releaseReboundStrength);
        }

        /// <summary>
        /// Triggers an elastic spring overshoot rebound pulse (great on clicks, pours, serves, or purchases).
        /// </summary>
        public void Punch(float strength = 0.14f)
        {
            CaptureBaseScaleIfNeeded();
            float clamped = Mathf.Clamp(strength, -0.35f, 0.45f);
            float impulse = clamped * Mathf.Sqrt(Mathf.Max(1f, springStiffness)) * 1.45f;
            _scaleVelocity += impulse;
        }

        /// <summary>
        /// Updates the resting scale if the owner intentionally resizes this element at runtime.
        /// </summary>
        public void SetBaseScale(Vector3 scale)
        {
            if (scale.sqrMagnitude < 0.0001f) return;
            _baseScale = scale;
            _baseScaleCaptured = true;
            transform.localScale = _baseScale * _currentScale;
        }

        public void ResetVisualState()
        {
            CaptureBaseScaleIfNeeded();
            _isHovered = false;
            _isPressed = false;
            _currentScale = 1f;
            _scaleVelocity = 0f;
            transform.localScale = _baseScale;
        }

        private void CaptureBaseScaleIfNeeded()
        {
            if (_baseScaleCaptured) return;
            Vector3 s = transform.localScale;
            _baseScale = s.sqrMagnitude > 0.0001f ? s : Vector3.one;
            _baseScaleCaptured = true;
        }

        private bool IsInteractable()
        {
            if (!respectSelectableInteractable || _selectable == null)
                return true;
            return _selectable.IsInteractable();
        }
    }
}
