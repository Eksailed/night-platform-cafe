using System;
using NightPlatform.Data;
using UnityEngine;

namespace NightPlatform.UI
{
    /// <summary>
    /// Animates a guest portrait/card with smooth slide-in + fade-in, a cozy breathing idle bob,
    /// satisfaction reaction bounce, and gentle slide-out using Update without external tween dependencies.
    /// </summary>
    public class GuestSlideAnimator : MonoBehaviour
    {
        private enum AnimationState
        {
            Hidden,
            Entering,
            Idle,
            Exiting
        }

        [Header("Targets")]
        [SerializeField] private RectTransform targetRect;
        [SerializeField] private CanvasGroup canvasGroup;

        [Header("Slide & Fade")]
        [SerializeField] private Vector2 enterOffset = new Vector2(-120f, -10f);
        [SerializeField] private Vector2 exitOffset = new Vector2(120f, -6f);
        [SerializeField] private float enterDuration = 0.42f;
        [SerializeField] private float exitDuration = 0.32f;

        [Header("Cozy Idle Breathing")]
        [SerializeField] private float idleBobAmplitude = 4.0f;
        [SerializeField] private float idleBobFrequency = 0.45f;
        [SerializeField] private float idleBreathScaleAmplitude = 0.012f;

        [Header("Reaction Motion")]
        [SerializeField] private float reactionDuration = 0.48f;
        [SerializeField] private bool useUnscaledTime = false;

        private AnimationState _state = AnimationState.Hidden;
        private Vector2 _restPosition;
        private Vector3 _restScale = Vector3.one;
        private bool _hasCapturedRestPose;

        private float _stateTimer;
        private float _idleTime;
        private Vector2 _exitStartPosition;
        private float _exitStartAlpha = 1f;
        private Action _onExitComplete;

        private bool _reactionActive;
        private float _reactionTimer;
        private SatisfactionTier _reactionTier;

        public bool IsGuestVisible => _state == AnimationState.Entering || _state == AnimationState.Idle;

        private void Awake()
        {
            ResolveReferences();
            CaptureRestPoseIfNeeded();
        }

        public void Configure(RectTransform rect, CanvasGroup group)
        {
            targetRect = rect;
            canvasGroup = group;
            _hasCapturedRestPose = false;
            CaptureRestPoseIfNeeded();
        }

        public void CaptureRestPose()
        {
            ResolveReferences();
            if (targetRect == null)
                return;

            _restPosition = targetRect.anchoredPosition;
            _restScale = targetRect.localScale;
            _hasCapturedRestPose = true;
        }

        public void PlayEnter()
        {
            ResolveReferences();
            CaptureRestPoseIfNeeded();

            _onExitComplete = null;
            _reactionActive = false;
            _reactionTimer = 0f;
            _state = AnimationState.Entering;
            _stateTimer = 0f;
            _idleTime = 0f;

            if (targetRect != null)
            {
                if (!targetRect.gameObject.activeSelf)
                    targetRect.gameObject.SetActive(true);

                targetRect.anchoredPosition = _restPosition + enterOffset;
                targetRect.localScale = _restScale * 0.96f;
            }

            if (canvasGroup != null)
                canvasGroup.alpha = 0f;
        }

        public void PlayReaction(SatisfactionTier tier)
        {
            ResolveReferences();
            CaptureRestPoseIfNeeded();

            if (_state == AnimationState.Hidden || _state == AnimationState.Exiting)
                return;

            _reactionTier = tier;
            _reactionTimer = 0f;
            _reactionActive = true;
        }

        public void PlayExit()
        {
            PlayExit(null);
        }

        public void PlayExit(Action onComplete)
        {
            ResolveReferences();
            CaptureRestPoseIfNeeded();

            _reactionActive = false;
            _onExitComplete = onComplete;

            if (_state == AnimationState.Hidden)
            {
                ApplyHiddenPose();
                Action cb = _onExitComplete;
                _onExitComplete = null;
                cb?.Invoke();
                return;
            }

            _state = AnimationState.Exiting;
            _stateTimer = 0f;
            _exitStartPosition = targetRect != null ? targetRect.anchoredPosition : _restPosition;
            _exitStartAlpha = canvasGroup != null ? canvasGroup.alpha : 1f;
        }

        public void ResetImmediate(bool visible)
        {
            ResolveReferences();
            CaptureRestPoseIfNeeded();

            _reactionActive = false;
            _onExitComplete = null;
            _stateTimer = 0f;
            _idleTime = 0f;

            if (visible)
            {
                _state = AnimationState.Idle;
                if (targetRect != null)
                {
                    targetRect.anchoredPosition = _restPosition;
                    targetRect.localScale = _restScale;
                }
                if (canvasGroup != null)
                    canvasGroup.alpha = 1f;
            }
            else
            {
                _state = AnimationState.Hidden;
                ApplyHiddenPose();
            }
        }

        private void Update()
        {
            if (_state == AnimationState.Hidden)
                return;

            float dt = useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
            if (dt <= 0f)
                return;

            Vector2 basePosition = _restPosition;
            Vector3 baseScale = _restScale;
            float alpha = 1f;

            switch (_state)
            {
                case AnimationState.Entering:
                {
                    _stateTimer += dt;
                    float dur = Mathf.Max(0.05f, enterDuration);
                    float t = Mathf.Clamp01(_stateTimer / dur);
                    float easeOut = EaseOutCubic(t);

                    basePosition = Vector2.LerpUnclamped(_restPosition + enterOffset, _restPosition, easeOut);
                    baseScale = Vector3.LerpUnclamped(_restScale * 0.96f, _restScale, easeOut);
                    alpha = Mathf.Clamp01(t / 0.78f);

                    if (t >= 1f)
                    {
                        _state = AnimationState.Idle;
                        _idleTime = 0f;
                        basePosition = _restPosition;
                        baseScale = _restScale;
                        alpha = 1f;
                    }
                    break;
                }

                case AnimationState.Idle:
                {
                    _idleTime += dt;
                    float angle = _idleTime * idleBobFrequency * Mathf.PI * 2f;
                    float bobY = Mathf.Sin(angle) * idleBobAmplitude;
                    float breath = 1f + Mathf.Sin(angle - 0.6f) * idleBreathScaleAmplitude;

                    basePosition = _restPosition + new Vector2(0f, bobY);
                    baseScale = new Vector3(
                        _restScale.x * (2f - breath),
                        _restScale.y * breath,
                        _restScale.z);
                    alpha = 1f;
                    break;
                }

                case AnimationState.Exiting:
                {
                    _stateTimer += dt;
                    float dur = Mathf.Max(0.05f, exitDuration);
                    float t = Mathf.Clamp01(_stateTimer / dur);
                    float easeIn = EaseInCubic(t);

                    basePosition = Vector2.LerpUnclamped(_exitStartPosition, _restPosition + exitOffset, easeIn);
                    baseScale = Vector3.LerpUnclamped(_restScale, _restScale * 0.96f, easeIn);
                    alpha = Mathf.Lerp(_exitStartAlpha, 0f, t);

                    if (t >= 1f)
                    {
                        _state = AnimationState.Hidden;
                        ApplyHiddenPose();
                        Action cb = _onExitComplete;
                        _onExitComplete = null;
                        cb?.Invoke();
                        return;
                    }
                    break;
                }
            }

            if (_reactionActive && (_state == AnimationState.Idle || _state == AnimationState.Entering))
            {
                _reactionTimer += dt;
                float dur = Mathf.Max(0.1f, reactionDuration);
                float rt = Mathf.Clamp01(_reactionTimer / dur);
                ApplyReactionOffset(rt, ref basePosition, ref baseScale);

                if (rt >= 1f)
                    _reactionActive = false;
            }

            if (targetRect != null)
            {
                targetRect.anchoredPosition = basePosition;
                targetRect.localScale = baseScale;
            }

            if (canvasGroup != null)
                canvasGroup.alpha = alpha;
        }

        private void ApplyReactionOffset(float t, ref Vector2 position, ref Vector3 scale)
        {
            float damping = 1f - t;

            switch (_reactionTier)
            {
                case SatisfactionTier.Ideal:
                {
                    // Cheerful two-hop bounce with cozy squash-and-stretch
                    float hop = Mathf.Abs(Mathf.Sin(t * Mathf.PI * 2f)) * damping * 18f;
                    float stretch = Mathf.Sin(t * Mathf.PI * 2f) * damping * 0.055f;
                    position.y += hop;
                    scale = new Vector3(
                        scale.x * (1f - stretch * 0.65f),
                        scale.y * (1f + stretch),
                        scale.z);
                    break;
                }

                case SatisfactionTier.Good:
                {
                    // Gentle single appreciative nod/bob
                    float nod = Mathf.Sin(t * Mathf.PI) * 10f;
                    float stretch = Mathf.Sin(t * Mathf.PI) * 0.025f;
                    position.y += nod;
                    scale = new Vector3(
                        scale.x * (1f - stretch * 0.5f),
                        scale.y * (1f + stretch),
                        scale.z);
                    break;
                }

                default:
                {
                    // Soft, non-punishing horizontal head-tilt sway for Mismatch
                    float sway = Mathf.Sin(t * Mathf.PI * 3f) * damping * 7f;
                    position.x += sway;
                    break;
                }
            }
        }

        private void ApplyHiddenPose()
        {
            if (targetRect != null)
            {
                targetRect.anchoredPosition = _restPosition + exitOffset;
                targetRect.localScale = _restScale;
            }

            if (canvasGroup != null)
                canvasGroup.alpha = 0f;
        }

        private void ResolveReferences()
        {
            if (targetRect == null)
                targetRect = transform as RectTransform;
            if (canvasGroup == null && targetRect != null)
                canvasGroup = targetRect.GetComponent<CanvasGroup>();
        }

        private void CaptureRestPoseIfNeeded()
        {
            if (!_hasCapturedRestPose && targetRect != null)
                CaptureRestPose();
        }

        private static float EaseOutCubic(float t)
        {
            float inv = 1f - t;
            return 1f - (inv * inv * inv);
        }

        private static float EaseInCubic(float t)
        {
            return t * t * t;
        }
    }
}
