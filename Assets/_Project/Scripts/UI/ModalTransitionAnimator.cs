using System.Collections;
using UnityEngine;

namespace NightPlatform.UI
{
    public enum ModalAnimStyle
    {
        SlideUpClipboard = 0,
        OpenBookCover = 1,
        FadeScaleCard = 2
    }

    /// <summary>
    /// Cozy unscaled-time transition animator for paused-clock modals (Shop clipboard,
    /// Open Recipe Book, Dawn Summary card) plus a tactile wax-seal stamp-drop helper.
    /// Captures the card's resting pose once so repeated opens never accumulate drift.
    /// </summary>
    public class ModalTransitionAnimator : MonoBehaviour
    {
        [Header("Modal Transition")]
        [SerializeField] private ModalAnimStyle animStyle = ModalAnimStyle.FadeScaleCard;
        [SerializeField] private RectTransform animatedCard;
        [SerializeField] private CanvasGroup backdropCanvasGroup;
        [SerializeField] private CanvasGroup cardCanvasGroup;
        [SerializeField] private float openDuration = 0.34f;

        private const float ClipboardSlideOffsetY = 55f;
        private const float ClipboardOvershoot = 1.45f;
        private const float BookStartScaleX = 0.86f;
        private const float BookStartScaleY = 0.94f;
        private const float FadeCardStartScale = 0.92f;

        private const float DefaultStampDuration = 0.24f;
        private const float StampStartScale = 1.45f;
        private const float StampStartAngleZ = -8f;
        private const float StampEndAngleZ = -3f;
        private const float StampOvershoot = 1.15f;

        private Vector2 _restAnchoredPos;
        private Vector3 _restScale = Vector3.one;
        private bool _hasCapturedRestPose;

        private bool _isPlaying;
        private float _elapsed;

        public ModalAnimStyle AnimStyle => animStyle;

        private void Awake()
        {
            ResolveReferences();
            CaptureRestPoseIfNeeded();
        }

        private void OnEnable()
        {
            PlayOpen();
        }

        private void OnDisable()
        {
            _isPlaying = false;
            RestoreRestingPose();
        }

        /// <summary>
        /// Configures style and optional target references (useful when auto-attaching at runtime).
        /// </summary>
        public void Configure(
            ModalAnimStyle style,
            RectTransform card = null,
            CanvasGroup backdropGroup = null,
            CanvasGroup cardGroup = null,
            float duration = -1f)
        {
            animStyle = style;

            if (card != null && card != animatedCard)
            {
                if (_hasCapturedRestPose)
                    RestoreRestingPose();
                animatedCard = card;
                _hasCapturedRestPose = false;
            }

            if (backdropGroup != null)
                backdropCanvasGroup = backdropGroup;
            if (cardGroup != null)
                cardCanvasGroup = cardGroup;
            if (duration > 0f)
                openDuration = duration;

            ResolveReferences();
            CaptureRestPoseIfNeeded();
        }

        /// <summary>
        /// Replays the modal entrance animation cleanly from the resting pose using unscaled time.
        /// </summary>
        public void PlayOpen()
        {
            ResolveReferences();
            CaptureRestPoseIfNeeded();

            _elapsed = 0f;
            _isPlaying = true;
            ApplyProgress(0f);
        }

        /// <summary>
        /// Instance convenience wrapper to play the wax-seal stamp drop on a RectTransform.
        /// </summary>
        public Coroutine PlayStampDrop(RectTransform target, float duration = DefaultStampDuration)
        {
            if (target == null || !isActiveAndEnabled)
                return null;

            return StartCoroutine(AnimateStampDrop(target, duration));
        }

        /// <summary>
        /// Smooth unscaled-time wax-seal stamp-drop animation:
        /// drops scale 1.45 -> 1.0 with a slight -8 deg -> -3 deg settle over 0.24s.
        /// </summary>
        public static IEnumerator AnimateStampDrop(RectTransform target, float duration = DefaultStampDuration)
        {
            if (target == null)
                yield break;

            Vector3 restScale = target.localScale.sqrMagnitude > 0.0001f
                ? target.localScale
                : Vector3.one;
            float safeDuration = Mathf.Max(0.05f, duration);

            target.localScale = restScale * StampStartScale;
            target.localRotation = Quaternion.Euler(0f, 0f, StampStartAngleZ);

            float elapsed = 0f;
            while (elapsed < safeDuration)
            {
                yield return null;
                if (target == null)
                    yield break;

                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                elapsed += dt;
                float t = Mathf.Clamp01(elapsed / safeDuration);

                float scaleEase = EaseOutBack(t, StampOvershoot);
                float scaleMult = Mathf.LerpUnclamped(StampStartScale, 1f, scaleEase);
                float angleZ = Mathf.Lerp(StampStartAngleZ, StampEndAngleZ, EaseOutCubic(t));

                target.localScale = restScale * scaleMult;
                target.localRotation = Quaternion.Euler(0f, 0f, angleZ);
            }

            if (target != null)
            {
                target.localScale = restScale;
                target.localRotation = Quaternion.Euler(0f, 0f, StampEndAngleZ);
            }
        }

        private void Update()
        {
            if (!_isPlaying)
                return;

            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            if (dt <= 0f)
                return;

            _elapsed += dt;
            float safeDuration = Mathf.Max(0.05f, openDuration);
            float t = Mathf.Clamp01(_elapsed / safeDuration);

            ApplyProgress(t);

            if (t >= 1f)
            {
                _isPlaying = false;
                RestoreRestingPose();
            }
        }

        private void ApplyProgress(float t)
        {
            switch (animStyle)
            {
                case ModalAnimStyle.SlideUpClipboard:
                {
                    float posEase = EaseOutBack(t, ClipboardOvershoot);
                    float backdropAlpha = EaseOutCubic(Mathf.Clamp01(t / 0.78f));
                    float cardAlpha = Mathf.Lerp(0.25f, 1f, EaseOutCubic(Mathf.Clamp01(t / 0.58f)));

                    if (animatedCard != null)
                    {
                        Vector2 startPos = _restAnchoredPos + new Vector2(0f, -ClipboardSlideOffsetY);
                        animatedCard.anchoredPosition = Vector2.LerpUnclamped(startPos, _restAnchoredPos, posEase);
                        animatedCard.localScale = _restScale;
                    }

                    ApplyAlphas(backdropAlpha, cardAlpha);
                    break;
                }

                case ModalAnimStyle.OpenBookCover:
                {
                    float scaleEase = EaseOutCubic(t);
                    float fadeAlpha = EaseOutCubic(Mathf.Clamp01(t / 0.82f));

                    if (animatedCard != null)
                    {
                        Vector3 startScale = new Vector3(
                            _restScale.x * BookStartScaleX,
                            _restScale.y * BookStartScaleY,
                            _restScale.z);
                        animatedCard.anchoredPosition = _restAnchoredPos;
                        animatedCard.localScale = Vector3.LerpUnclamped(startScale, _restScale, scaleEase);
                    }

                    ApplyAlphas(fadeAlpha, fadeAlpha);
                    break;
                }

                default:
                {
                    float ease = EaseOutCubic(t);

                    if (animatedCard != null)
                    {
                        Vector3 startScale = _restScale * FadeCardStartScale;
                        animatedCard.anchoredPosition = _restAnchoredPos;
                        animatedCard.localScale = Vector3.LerpUnclamped(startScale, _restScale, ease);
                    }

                    ApplyAlphas(ease, ease);
                    break;
                }
            }
        }

        private void ApplyAlphas(float backdropAlpha, float cardAlpha)
        {
            if (backdropCanvasGroup != null)
                backdropCanvasGroup.alpha = backdropAlpha;

            if (cardCanvasGroup != null && cardCanvasGroup != backdropCanvasGroup)
                cardCanvasGroup.alpha = cardAlpha;
        }

        private void RestoreRestingPose()
        {
            if (_hasCapturedRestPose && animatedCard != null)
            {
                animatedCard.anchoredPosition = _restAnchoredPos;
                animatedCard.localScale = _restScale;
            }

            if (backdropCanvasGroup != null)
                backdropCanvasGroup.alpha = 1f;

            if (cardCanvasGroup != null)
                cardCanvasGroup.alpha = 1f;
        }

        private void ResolveReferences()
        {
            if (animatedCard == null)
            {
                if (transform.childCount > 0)
                    animatedCard = transform.GetChild(0) as RectTransform;
                if (animatedCard == null)
                    animatedCard = transform as RectTransform;
            }

            if (backdropCanvasGroup == null)
            {
                backdropCanvasGroup = GetComponent<CanvasGroup>();
                if (backdropCanvasGroup == null)
                    backdropCanvasGroup = gameObject.AddComponent<CanvasGroup>();
            }

            if (cardCanvasGroup == null && animatedCard != null)
            {
                cardCanvasGroup = animatedCard.GetComponent<CanvasGroup>();
                if (cardCanvasGroup == null)
                    cardCanvasGroup = animatedCard.gameObject.AddComponent<CanvasGroup>();
            }
        }

        private void CaptureRestPoseIfNeeded()
        {
            if (_hasCapturedRestPose || animatedCard == null)
                return;

            _restAnchoredPos = animatedCard.anchoredPosition;
            Vector3 s = animatedCard.localScale;
            _restScale = s.sqrMagnitude > 0.0001f ? s : Vector3.one;
            _hasCapturedRestPose = true;
        }

        private static float EaseOutCubic(float t)
        {
            float inv = 1f - t;
            return 1f - (inv * inv * inv);
        }

        private static float EaseOutBack(float t, float overshoot)
        {
            float c3 = overshoot + 1f;
            float u = t - 1f;
            return 1f + c3 * u * u * u + overshoot * u * u;
        }
    }
}
