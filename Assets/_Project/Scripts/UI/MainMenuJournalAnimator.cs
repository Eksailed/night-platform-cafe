using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace NightPlatform.UI
{
    /// <summary>
    /// Cozy «Уютный живой театр» animator for the Main Menu open barista journal and railway window backdrop.
    /// Drives unhurried, unscaled-time entrance choreography, crimson wax seal stamping + breathing sheen,
    /// satin ribbon pendulum sway, tactile spine-hinged right-page flips, subtle lantern warmth,
    /// diagonal rain streaks, periodic vintage night express passes, and layout-safe journal entry hover effects.
    /// All serialized references are optional and strictly null-safe.
    /// </summary>
    public class MainMenuJournalAnimator : MonoBehaviour
    {
        private const float MaxFrameDeltaSeconds = 0.05f;

        private enum PageFlipPhase
        {
            Idle,
            Folding,
            Unfolding
        }

        private enum WaxSealPhase
        {
            None,
            Waiting,
            Stamping,
            Breathing
        }

        private struct GraphicColorSnapshot
        {
            public Graphic Graphic;
            public Color BaseColor;
        }

        private struct RainStreakState
        {
            public RectTransform Rect;
            public Image Image;
            public Color BaseColor;
            public bool HasImage;
            public Vector2 Direction;
            public float Speed;
            public float TravelSpan;
            public float TopY;
            public float BottomY;
            public float AnchorX;
            public float Progress;
        }

        private sealed class JournalHoverEntry
        {
            public Button Button;
            public RectTransform NudgeRect;
            public Image BackgroundImage;
            public Color BaseBgColor;
            public Image DividerImage;
            public Color BaseDividerColor;
            public bool IsHovered;
            public bool IsPressed;
            public float CurrentBlend;
            public float AppliedOffsetX;
        }

        [Header("Journal Entrance")]
        [SerializeField] private RectTransform journalCoverRect;
        [SerializeField] private CanvasGroup journalCanvasGroup;
        [SerializeField] private float journalSlideDistance = 65f;
        [SerializeField] private float journalEntranceDuration = 0.55f;
        [SerializeField] private float journalStartScale = 0.96f;

        [Header("Wax Seal")]
        [SerializeField] private RectTransform waxSealRect;
        [SerializeField] private float waxSealDelay = 0.28f;
        [SerializeField] private float waxSealStampDuration = 0.38f;
        [SerializeField] private float waxSealStampStartScale = 1.24f;
        [SerializeField] private float waxSealBreathScaleAmp = 0.012f;
        [SerializeField] private float waxSealBreathFrequencyHz = 0.32f;
        [SerializeField] private float waxSealSheenStrength = 0.09f;

        [Header("Ribbon Bookmark")]
        [SerializeField] private RectTransform ribbonBookmarkRect;
        [SerializeField] private float ribbonSwayAngleDeg = 2.2f;
        [SerializeField] private float ribbonSwayFrequencyHz = 0.42f;
        [SerializeField] private bool enforceRibbonTopPivot = true;

        [Header("Right Page Flip")]
        [SerializeField] private RectTransform rightPageRect;
        [SerializeField] private float pageFlipFoldDuration = 0.15f;
        [SerializeField] private float pageFlipUnfoldDuration = 0.18f;
        [SerializeField] private float pageFlipMinScaleX = 0.06f;
        [SerializeField] private float pageFlipFeatherAlpha = 0.35f;
        [SerializeField] private bool hingePageAtSpine = true;

        [Header("Night Window Ambience")]
        [SerializeField] private Image lampGlowOverlay;
        [SerializeField] private float lampPulseAmplitude = 0.065f;
        [SerializeField] private float lampPulseFrequencyHz = 0.24f;
        [SerializeField] private RectTransform[] menuRainStreaks;
        [SerializeField] private float rainBaseSpeed = 340f;
        [SerializeField] private float rainDiagonalAngleDeg = -14f;
        [SerializeField] private float rainFallbackSpan = 640f;

        [Header("Vintage Night Express")]
        [SerializeField] private RectTransform menuTrainRect;
        [SerializeField] private float trainFirstPassDelay = 4.0f;
        [SerializeField] private float trainMinInterval = 18f;
        [SerializeField] private float trainMaxInterval = 26f;
        [SerializeField] private float trainPassDuration = 8.5f;
        [SerializeField] private float trainOffscreenMargin = 260f;

        [Header("Journal Entry Hover")]
        [SerializeField] private float hoverNudgePixels = 9f;
        [SerializeField] private float pressNudgePixels = 4f;
        [SerializeField] private float hoverSmoothSpeed = 14f;
        [SerializeField] private Color hoverWarmWash = new Color(0.86f, 0.62f, 0.28f, 0.22f);

        private static readonly Color WaxWarmSheenColor = new Color(1.0f, 0.94f, 0.80f, 1.0f);

        // Journal entrance state
        private bool _journalBaseCaptured;
        private Vector2 _journalRestPos;
        private Vector3 _journalRestScale = Vector3.one;
        private float _journalRestAlpha = 1f;
        private bool _journalEntranceActive;
        private float _journalEntranceElapsed;

        // Wax seal state
        private bool _waxBaseCaptured;
        private Vector3 _waxRestScale = Vector3.one;
        private Vector3 _waxRestEuler = Vector3.zero;
        private Image _waxSealImage;
        private Color _waxSealBaseColor = Color.white;
        private readonly List<GraphicColorSnapshot> _waxGraphics = new List<GraphicColorSnapshot>();
        private WaxSealPhase _waxPhase = WaxSealPhase.None;
        private float _waxTimer;
        private float _waxStampWaitDuration;
        private float _waxBreathClock;

        // Ribbon bookmark state
        private bool _ribbonBaseCaptured;
        private Vector3 _ribbonRestEuler = Vector3.zero;
        private float _ribbonFlutterAngle;
        private float _ribbonFlutterVelocity;

        // Right page flip state
        private bool _rightPageBaseCaptured;
        private Vector3 _rightPageRestScale = Vector3.one;
        private CanvasGroup _rightPageCanvasGroup;
        private PageFlipPhase _flipPhase = PageFlipPhase.Idle;
        private float _flipElapsed;
        private float _flipStartScaleX = 1f;
        private GameObject _flipHidePage;
        private GameObject _flipShowPage;
        private CanvasGroup _flipHideCanvasGroup;
        private CanvasGroup _flipShowCanvasGroup;

        // Lamp glow state
        private bool _lampBaseCaptured;
        private Color _lampBaseColor = Color.white;

        // Rain streak state
        private RainStreakState[] _rainStates;
        private bool _rainInitialized;

        // Train pass state
        private bool _trainBaseCaptured;
        private Vector2 _trainRestPos;
        private bool _trainPassing;
        private float _trainCountdown;
        private float _trainPassElapsed;

        // Hover state
        private readonly List<JournalHoverEntry> _hoverEntries = new List<JournalHoverEntry>();

        // Shared unscaled clock
        private float _ambientTime;
        private bool _entranceStartedThisEnable;

        public bool IsFlippingPage => _flipPhase != PageFlipPhase.Idle;

        private void Awake()
        {
            CaptureInitialStates();
        }

        private void OnEnable()
        {
            CaptureInitialStates();
            BeginOpenChoreography();
        }

        private void Start()
        {
            if (!_entranceStartedThisEnable)
            {
                CaptureInitialStates();
                BeginOpenChoreography();
            }
        }

        private void OnDisable()
        {
            _entranceStartedThisEnable = false;
            RestoreVisualDefaults();
        }

        private void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, MaxFrameDeltaSeconds);
            if (dt <= 0f)
                return;

            _ambientTime += dt;

            UpdateJournalEntrance(dt);
            UpdateWaxSeal(dt);
            UpdateRibbonBookmark(dt);
            UpdatePageFlip(dt);
            UpdateLampGlow();
            UpdateRainStreaks(dt);
            UpdateExpressTrain(dt);
            UpdateHoverEntries(dt);
        }

        /// <summary>
        /// Tactile right-page flip: folds rightPageRect horizontally toward the spine, swaps active pages,
        /// and unfolds smoothly with optional CanvasGroup alpha feathering.
        /// Falls back to an immediate SetActive swap if rightPageRect is unassigned or this animator is inactive.
        /// </summary>
        public void PlayPageFlip(GameObject hidePage, GameObject showPage)
        {
            if (rightPageRect == null || !isActiveAndEnabled)
            {
                SwapPagesImmediate(hidePage, showPage);
                return;
            }

            CaptureRightPageBase();

            // Give the silk ribbon a gentle breeze impulse when a page turns
            _ribbonFlutterVelocity += 18f;

            // If we're already folding, simply update the pending swap target cleanly
            if (_flipPhase == PageFlipPhase.Folding)
            {
                _flipHidePage = hidePage;
                _flipShowPage = showPage;
                _flipHideCanvasGroup = hidePage != null ? hidePage.GetComponent<CanvasGroup>() : null;
                _flipShowCanvasGroup = showPage != null ? showPage.GetComponent<CanvasGroup>() : null;
                return;
            }

            // Start folding from the current X scale (handles rapid re-clicks during unfold cleanly)
            float currentRatio = _rightPageRestScale.x > 0.0001f
                ? rightPageRect.localScale.x / _rightPageRestScale.x
                : 1f;

            _flipStartScaleX = Mathf.Clamp(currentRatio, pageFlipMinScaleX, 1f);
            _flipHidePage = hidePage;
            _flipShowPage = showPage;
            _flipHideCanvasGroup = hidePage != null ? hidePage.GetComponent<CanvasGroup>() : null;
            _flipShowCanvasGroup = showPage != null ? showPage.GetComponent<CanvasGroup>() : null;
            _flipElapsed = 0f;
            _flipPhase = PageFlipPhase.Folding;
        }

        /// <summary>
        /// Attaches a gentle right-nudge and warm parchment highlight hover effect to a journal menu button
        /// without modifying the button's own LayoutGroup-managed RectTransform.
        /// Safe to call with null or repeatedly on the same button.
        /// </summary>
        public void AttachJournalEntryHover(Button btn)
        {
            if (btn == null)
                return;

            for (int i = 0; i < _hoverEntries.Count; i++)
            {
                if (_hoverEntries[i].Button == btn)
                    return;
            }

            RectTransform nudgeTarget = ResolveButtonLabelRect(btn);
            Image bgImg = btn.targetGraphic as Image;
            if (bgImg == null)
                bgImg = btn.GetComponent<Image>();

            Transform dividerTr = btn.transform.Find("Divider");
            Image dividerImg = dividerTr != null ? dividerTr.GetComponent<Image>() : null;

            var entry = new JournalHoverEntry
            {
                Button = btn,
                NudgeRect = nudgeTarget,
                BackgroundImage = bgImg,
                BaseBgColor = bgImg != null ? bgImg.color : Color.clear,
                DividerImage = dividerImg,
                BaseDividerColor = dividerImg != null ? dividerImg.color : Color.clear,
                IsHovered = false,
                IsPressed = false,
                CurrentBlend = 0f,
                AppliedOffsetX = 0f
            };

            _hoverEntries.Add(entry);

            EventTrigger trigger = btn.GetComponent<EventTrigger>();
            if (trigger == null)
                trigger = btn.gameObject.AddComponent<EventTrigger>();

            AddTriggerListener(trigger, EventTriggerType.PointerEnter, _ =>
            {
                if (this == null || !isActiveAndEnabled) return;
                if (entry.Button != null && entry.Button.IsInteractable())
                    entry.IsHovered = true;
            });

            AddTriggerListener(trigger, EventTriggerType.PointerExit, _ =>
            {
                entry.IsHovered = false;
                entry.IsPressed = false;
            });

            AddTriggerListener(trigger, EventTriggerType.PointerDown, _ =>
            {
                if (this == null || !isActiveAndEnabled) return;
                if (entry.Button != null && entry.Button.IsInteractable())
                    entry.IsPressed = true;
            });

            AddTriggerListener(trigger, EventTriggerType.PointerUp, _ =>
            {
                entry.IsPressed = false;
            });
        }

        private void CaptureInitialStates()
        {
            CaptureJournalBase();
            CaptureWaxSealBase();
            CaptureRibbonBase();
            CaptureRightPageBase();
            CaptureLampBase();
            CaptureTrainBase();
        }

        private void BeginOpenChoreography()
        {
            _entranceStartedThisEnable = true;
            _ambientTime = 0f;
            _ribbonFlutterAngle = 0f;
            _ribbonFlutterVelocity = 0f;

            // 1. Journal cover slide-up + fade-in + subtle scale settle
            if (journalCoverRect != null)
            {
                _journalEntranceActive = true;
                _journalEntranceElapsed = 0f;
                journalCoverRect.anchoredPosition = _journalRestPos - new Vector2(0f, journalSlideDistance);
                journalCoverRect.localScale = _journalRestScale * Mathf.Clamp(journalStartScale, 0.5f, 1.2f);
            }
            else
            {
                _journalEntranceActive = false;
            }

            if (journalCanvasGroup != null)
                journalCanvasGroup.alpha = 0f;

            // 2. Wax seal stamps 0.28s after the journal arrives
            if (waxSealRect != null)
            {
                _waxStampWaitDuration = (journalCoverRect != null ? Mathf.Max(0f, journalEntranceDuration) : 0f)
                                        + Mathf.Max(0f, waxSealDelay);
                _waxTimer = 0f;
                _waxBreathClock = 0f;
                _waxPhase = _waxStampWaitDuration > 0.001f ? WaxSealPhase.Waiting : WaxSealPhase.Stamping;

                waxSealRect.localScale = _waxRestScale * waxSealStampStartScale;
                waxSealRect.localEulerAngles = _waxRestEuler + new Vector3(0f, 0f, -2.5f);
                SetWaxGraphicsAlphaMultiplier(0f);
            }
            else
            {
                _waxPhase = WaxSealPhase.None;
            }

            // 3. Vintage night express starts its first cozy pass ~4s after opening
            if (menuTrainRect != null)
            {
                _trainPassing = false;
                _trainPassElapsed = 0f;
                _trainCountdown = Mathf.Max(0.5f, trainFirstPassDelay);
                ParkTrainOffscreenLeft();
            }
        }

        private void CaptureJournalBase()
        {
            if (_journalBaseCaptured)
                return;

            if (journalCoverRect != null)
            {
                _journalRestPos = journalCoverRect.anchoredPosition;
                Vector3 s = journalCoverRect.localScale;
                _journalRestScale = s.sqrMagnitude > 0.0001f ? s : Vector3.one;

                if (journalCanvasGroup == null)
                    journalCanvasGroup = journalCoverRect.GetComponent<CanvasGroup>();
            }

            if (journalCanvasGroup != null)
                _journalRestAlpha = journalCanvasGroup.alpha > 0.01f ? journalCanvasGroup.alpha : 1f;

            if (journalCoverRect != null || journalCanvasGroup != null)
                _journalBaseCaptured = true;
        }

        private void CaptureWaxSealBase()
        {
            if (_waxBaseCaptured || waxSealRect == null)
                return;

            Vector3 s = waxSealRect.localScale;
            _waxRestScale = s.sqrMagnitude > 0.0001f ? s : Vector3.one;
            _waxRestEuler = waxSealRect.localEulerAngles;
            _waxSealImage = waxSealRect.GetComponent<Image>();
            if (_waxSealImage != null)
                _waxSealBaseColor = _waxSealImage.color;

            _waxGraphics.Clear();
            Graphic[] graphics = waxSealRect.GetComponentsInChildren<Graphic>(true);
            for (int i = 0; i < graphics.Length; i++)
            {
                if (graphics[i] != null)
                {
                    _waxGraphics.Add(new GraphicColorSnapshot
                    {
                        Graphic = graphics[i],
                        BaseColor = graphics[i].color
                    });
                }
            }

            _waxBaseCaptured = true;
        }

        private void CaptureRibbonBase()
        {
            if (_ribbonBaseCaptured || ribbonBookmarkRect == null)
                return;

            if (enforceRibbonTopPivot)
                SetPivotPreservingVisualRect(ribbonBookmarkRect, new Vector2(0.5f, 0.98f));

            _ribbonRestEuler = ribbonBookmarkRect.localEulerAngles;
            _ribbonBaseCaptured = true;
        }

        private void CaptureRightPageBase()
        {
            if (_rightPageBaseCaptured || rightPageRect == null)
                return;

            if (hingePageAtSpine)
                SetPivotPreservingVisualRect(rightPageRect, new Vector2(0f, 0.5f));

            Vector3 s = rightPageRect.localScale;
            _rightPageRestScale = s.sqrMagnitude > 0.0001f ? s : Vector3.one;
            _rightPageCanvasGroup = rightPageRect.GetComponent<CanvasGroup>();
            _rightPageBaseCaptured = true;
        }

        private void CaptureLampBase()
        {
            if (_lampBaseCaptured || lampGlowOverlay == null)
                return;

            _lampBaseColor = lampGlowOverlay.color;
            _lampBaseCaptured = true;
        }

        private void CaptureTrainBase()
        {
            if (_trainBaseCaptured || menuTrainRect == null)
                return;

            _trainRestPos = menuTrainRect.anchoredPosition;
            _trainBaseCaptured = true;
        }

        private void InitializeRainStreaksIfNeeded()
        {
            if (_rainInitialized || menuRainStreaks == null || menuRainStreaks.Length == 0)
                return;

            _rainStates = new RainStreakState[menuRainStreaks.Length];
            for (int i = 0; i < menuRainStreaks.Length; i++)
            {
                RectTransform rt = menuRainStreaks[i];
                if (rt == null)
                    continue;

                float zAngle = rt.localEulerAngles.z;
                if (Mathf.Approximately(zAngle, 0f))
                {
                    zAngle = rainDiagonalAngleDeg;
                    rt.localEulerAngles = new Vector3(0f, 0f, zAngle);
                }

                float rad = zAngle * Mathf.Deg2Rad;
                // Moving along local -up matches the streak's tilted angle cleanly
                Vector2 dir = new Vector2(Mathf.Sin(rad), -Mathf.Cos(rad)).normalized;

                RectTransform parentRt = rt.parent as RectTransform;
                float parentHeight = parentRt != null && parentRt.rect.height > 60f
                    ? parentRt.rect.height
                    : rainFallbackSpan;
                float streakHeight = Mathf.Max(24f, rt.rect.height);

                float anchorY = (rt.anchorMin.y + rt.anchorMax.y) * 0.5f;
                float topY = ((1f - anchorY) * parentHeight) + streakHeight;
                float bottomY = (-anchorY * parentHeight) - streakHeight;
                float travelSpan = Mathf.Max(120f, topY - bottomY);

                // Deterministic gentle variation per streak so rainfall looks organic, never mechanical
                float hash = Mathf.Repeat(Mathf.Sin((i + 1) * 12.9898f) * 43758.5453f, 1f);
                float speedScale = Mathf.Lerp(0.78f, 1.26f, hash);
                float initialProgress = Mathf.Repeat(((i + 0.37f) / Mathf.Max(1, menuRainStreaks.Length)) + hash * 0.41f, 1f);

                Image img = rt.GetComponent<Image>();
                Color baseColor = img != null ? img.color : Color.white;

                _rainStates[i] = new RainStreakState
                {
                    Rect = rt,
                    Image = img,
                    BaseColor = baseColor,
                    HasImage = img != null,
                    Direction = dir,
                    Speed = Mathf.Max(40f, rainBaseSpeed) * speedScale,
                    TravelSpan = travelSpan,
                    TopY = topY,
                    BottomY = bottomY,
                    AnchorX = rt.anchoredPosition.x,
                    Progress = initialProgress
                };
            }

            _rainInitialized = true;
        }

        private void UpdateJournalEntrance(float dt)
        {
            if (!_journalEntranceActive)
                return;

            float duration = Mathf.Max(0.05f, journalEntranceDuration);
            _journalEntranceElapsed += dt;
            float t = Mathf.Clamp01(_journalEntranceElapsed / duration);

            // Smooth cubic ease-out with an ultra-subtle cozy settle at arrival
            float inv = 1f - t;
            float easeOutCubic = 1f - (inv * inv * inv);
            float microSettle = Mathf.Sin(t * Mathf.PI) * (1f - t) * 0.006f;

            if (journalCoverRect != null)
            {
                float yOffset = -journalSlideDistance * (1f - easeOutCubic);
                journalCoverRect.anchoredPosition = _journalRestPos + new Vector2(0f, yOffset);

                float scaleFactor = Mathf.Lerp(journalStartScale, 1f, easeOutCubic) + microSettle;
                journalCoverRect.localScale = _journalRestScale * scaleFactor;
            }

            if (journalCanvasGroup != null)
            {
                float alphaEase = 1f - Mathf.Pow(1f - t, 2.4f);
                journalCanvasGroup.alpha = Mathf.Lerp(0f, _journalRestAlpha, alphaEase);
            }

            if (t >= 1f)
            {
                _journalEntranceActive = false;
                if (journalCoverRect != null)
                {
                    journalCoverRect.anchoredPosition = _journalRestPos;
                    journalCoverRect.localScale = _journalRestScale;
                }
                if (journalCanvasGroup != null)
                    journalCanvasGroup.alpha = _journalRestAlpha;
            }
        }

        private void UpdateWaxSeal(float dt)
        {
            if (waxSealRect == null || _waxPhase == WaxSealPhase.None)
                return;

            if (_waxPhase == WaxSealPhase.Waiting)
            {
                _waxTimer += dt;
                if (_waxTimer >= _waxStampWaitDuration)
                {
                    _waxTimer = 0f;
                    _waxPhase = WaxSealPhase.Stamping;
                }
                return;
            }

            if (_waxPhase == WaxSealPhase.Stamping)
            {
                float duration = Mathf.Max(0.08f, waxSealStampDuration);
                _waxTimer += dt;
                float u = Mathf.Clamp01(_waxTimer / duration);

                // Quick clean contact alpha ramp as the seal touches the parchment
                float alphaT = Mathf.Clamp01(_waxTimer / Mathf.Min(0.09f, duration * 0.4f));
                SetWaxGraphicsAlphaMultiplier(alphaT * alphaT * (3f - 2f * alphaT));

                // Soft damped settle from 1.24 -> 1.00 (gentle warm wax press feel)
                float decay = Mathf.Exp(-7.2f * u);
                float dampedCos = Mathf.Cos(u * Mathf.PI * 2.1f);
                float scaleFactor = 1f + ((waxSealStampStartScale - 1f) * decay * dampedCos);
                waxSealRect.localScale = _waxRestScale * scaleFactor;

                float tiltEase = 1f - Mathf.Pow(1f - u, 3f);
                float tiltZ = Mathf.Lerp(-2.5f, 0f, tiltEase);
                waxSealRect.localEulerAngles = _waxRestEuler + new Vector3(0f, 0f, tiltZ);

                if (u >= 1f)
                {
                    waxSealRect.localScale = _waxRestScale;
                    waxSealRect.localEulerAngles = _waxRestEuler;
                    SetWaxGraphicsAlphaMultiplier(1f);
                    _waxBreathClock = 0f;
                    _waxPhase = WaxSealPhase.Breathing;
                }
                return;
            }

            // Ultra-subtle warm breathing sheen after the seal has stamped into place
            _waxBreathClock += dt;
            float breathFade = Mathf.Clamp01(_waxBreathClock / 0.8f);
            float wave = 0.5f + 0.5f * Mathf.Sin((_waxBreathClock * waxSealBreathFrequencyHz * Mathf.PI * 2f) - (Mathf.PI * 0.5f));
            float breath = wave * breathFade;

            waxSealRect.localScale = _waxRestScale * (1f + (breath * waxSealBreathScaleAmp));

            if (_waxSealImage != null)
            {
                Color targetSheen = new Color(WaxWarmSheenColor.r, WaxWarmSheenColor.g, WaxWarmSheenColor.b, _waxSealBaseColor.a);
                _waxSealImage.color = Color.Lerp(_waxSealBaseColor, targetSheen, breath * Mathf.Clamp01(waxSealSheenStrength));
            }
        }

        private void UpdateRibbonBookmark(float dt)
        {
            if (ribbonBookmarkRect == null)
                return;

            // Step gentle damped flutter (triggered softly when pages turn)
            if (Mathf.Abs(_ribbonFlutterAngle) > 0.001f || Mathf.Abs(_ribbonFlutterVelocity) > 0.001f)
            {
                const float stiffness = 28f;
                const float damping = 4.6f;
                float accel = (-stiffness * _ribbonFlutterAngle) - (damping * _ribbonFlutterVelocity);
                _ribbonFlutterVelocity += accel * dt;
                _ribbonFlutterAngle += _ribbonFlutterVelocity * dt;
                _ribbonFlutterAngle = Mathf.Clamp(_ribbonFlutterAngle, -4.5f, 4.5f);
            }
            else
            {
                _ribbonFlutterAngle = 0f;
                _ribbonFlutterVelocity = 0f;
            }

            float blendIn = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_ambientTime / 0.75f));
            float primary = Mathf.Sin(_ambientTime * ribbonSwayFrequencyHz * Mathf.PI * 2f);
            float subtleHarmonic = Mathf.Sin(_ambientTime * (ribbonSwayFrequencyHz * 0.47f) * Mathf.PI * 2f + 0.9f) * 0.14f;
            float swayDeg = ((primary * 0.88f) + subtleHarmonic) * ribbonSwayAngleDeg * blendIn;

            ribbonBookmarkRect.localEulerAngles = _ribbonRestEuler + new Vector3(0f, 0f, swayDeg + _ribbonFlutterAngle);
        }

        private void UpdatePageFlip(float dt)
        {
            if (_flipPhase == PageFlipPhase.Idle || rightPageRect == null)
                return;

            float minScaleX = Mathf.Clamp(pageFlipMinScaleX, 0.02f, 0.5f);

            if (_flipPhase == PageFlipPhase.Folding)
            {
                float duration = Mathf.Max(0.04f, pageFlipFoldDuration);
                _flipElapsed += dt;
                float t = Mathf.Clamp01(_flipElapsed / duration);

                // Smooth ease-in quad as the page lifts toward the spine
                float easeIn = t * t;
                float scaleX = Mathf.Lerp(_flipStartScaleX, minScaleX, easeIn);
                ApplyRightPageScaleX(scaleX);
                ApplyPageFlipAlpha(Mathf.Lerp(1f, pageFlipFeatherAlpha, easeIn), isFolding: true);

                if (t >= 1f)
                {
                    SwapPagesImmediate(_flipHidePage, _flipShowPage);
                    // Reset outgoing page alpha if it had its own CanvasGroup
                    if (_flipHideCanvasGroup != null)
                        _flipHideCanvasGroup.alpha = 1f;

                    _flipElapsed = 0f;
                    _flipPhase = PageFlipPhase.Unfolding;
                    ApplyPageFlipAlpha(pageFlipFeatherAlpha, isFolding: false);
                }
                return;
            }

            if (_flipPhase == PageFlipPhase.Unfolding)
            {
                float duration = Mathf.Max(0.05f, pageFlipUnfoldDuration);
                _flipElapsed += dt;
                float t = Mathf.Clamp01(_flipElapsed / duration);

                // Smooth cubic ease-out so the new page settles flat and cozy
                float inv = 1f - t;
                float easeOut = 1f - (inv * inv * inv);
                float scaleX = Mathf.Lerp(minScaleX, 1f, easeOut);
                ApplyRightPageScaleX(scaleX);
                ApplyPageFlipAlpha(Mathf.Lerp(pageFlipFeatherAlpha, 1f, easeOut), isFolding: false);

                if (t >= 1f)
                {
                    ApplyRightPageScaleX(1f);
                    ApplyPageFlipAlpha(1f, isFolding: false);
                    _flipHidePage = null;
                    _flipShowPage = null;
                    _flipHideCanvasGroup = null;
                    _flipShowCanvasGroup = null;
                    _flipPhase = PageFlipPhase.Idle;
                }
            }
        }

        private void UpdateLampGlow()
        {
            if (lampGlowOverlay == null)
                return;

            // Smooth dual-wave lantern warmth — zero harsh flickering
            float w1 = Mathf.Sin(_ambientTime * lampPulseFrequencyHz * Mathf.PI * 2f);
            float w2 = Mathf.Sin(_ambientTime * (lampPulseFrequencyHz * 0.57f) * Mathf.PI * 2f + 1.35f);
            float pulse = (w1 * 0.72f) + (w2 * 0.28f);

            Color c = _lampBaseColor;
            c.a = Mathf.Clamp01(_lampBaseColor.a + (pulse * lampPulseAmplitude));
            lampGlowOverlay.color = c;
        }

        private void UpdateRainStreaks(float dt)
        {
            if (!_rainInitialized)
                InitializeRainStreaksIfNeeded();

            if (!_rainInitialized || _rainStates == null)
                return;

            for (int i = 0; i < _rainStates.Length; i++)
            {
                RainStreakState state = _rainStates[i];
                if (state.Rect == null)
                    continue;

                float verticalSpeed = Mathf.Max(20f, Mathf.Abs(state.Direction.y) * state.Speed);
                state.Progress += (verticalSpeed / state.TravelSpan) * dt;
                if (state.Progress >= 1f)
                    state.Progress -= Mathf.Floor(state.Progress);

                float y = Mathf.Lerp(state.TopY, state.BottomY, state.Progress);
                float lateralSlope = Mathf.Abs(state.Direction.y) > 0.01f
                    ? state.Direction.x / (-state.Direction.y)
                    : 0f;
                float x = state.AnchorX + ((state.Progress - 0.5f) * state.TravelSpan * lateralSlope);

                state.Rect.anchoredPosition = new Vector2(x, y);

                // Soft fade-in at top glass edge and soft fade-out near lower counter
                if (state.HasImage && state.Image != null)
                {
                    float fadeIn = Mathf.Clamp01(state.Progress / 0.16f);
                    float fadeOut = Mathf.Clamp01((1f - state.Progress) / 0.22f);
                    Color c = state.BaseColor;
                    c.a = state.BaseColor.a * fadeIn * fadeOut;
                    state.Image.color = c;
                }

                _rainStates[i] = state;
            }
        }

        private void UpdateExpressTrain(float dt)
        {
            if (menuTrainRect == null)
                return;

            if (!_trainPassing)
            {
                _trainCountdown -= dt;
                if (_trainCountdown <= 0f)
                {
                    _trainPassing = true;
                    _trainPassElapsed = 0f;
                }
                return;
            }

            float duration = Mathf.Max(1.5f, trainPassDuration);
            _trainPassElapsed += dt;
            float t = Mathf.Clamp01(_trainPassElapsed / duration);

            GetTrainTravelBounds(out float startX, out float endX);

            // Stately cruise with subtle cozy acceleration/deceleration at the distant edges
            float smooth = t * t * (3f - 2f * t);
            float cruise = Mathf.Lerp(t, smooth, 0.22f);
            float x = Mathf.Lerp(startX, endX, cruise);

            // Tiny soft rail-bed hum
            float railHumY = Mathf.Sin(_ambientTime * 1.85f * Mathf.PI * 2f) * 1.2f;
            menuTrainRect.anchoredPosition = new Vector2(x, _trainRestPos.y + railHumY);

            if (t >= 1f)
            {
                _trainPassing = false;
                _trainPassElapsed = 0f;
                float minInt = Mathf.Max(4f, trainMinInterval);
                float maxInt = Mathf.Max(minInt, trainMaxInterval);
                _trainCountdown = Random.Range(minInt, maxInt);
                ParkTrainOffscreenLeft();
            }
        }

        private void UpdateHoverEntries(float dt)
        {
            if (_hoverEntries.Count == 0)
                return;

            float lerpAlpha = 1f - Mathf.Exp(-Mathf.Max(1f, hoverSmoothSpeed) * dt);

            for (int i = _hoverEntries.Count - 1; i >= 0; i--)
            {
                JournalHoverEntry entry = _hoverEntries[i];
                if (entry.Button == null)
                {
                    _hoverEntries.RemoveAt(i);
                    continue;
                }

                bool activeAndInteractable = entry.Button.gameObject.activeInHierarchy && entry.Button.IsInteractable();
                if (!activeAndInteractable)
                {
                    entry.IsHovered = false;
                    entry.IsPressed = false;
                }

                float targetBlend = entry.IsPressed ? 1.25f : (entry.IsHovered ? 1f : 0f);
                float targetOffsetX = entry.IsPressed
                    ? pressNudgePixels
                    : (entry.IsHovered ? hoverNudgePixels : 0f);

                if (Mathf.Abs(entry.CurrentBlend - targetBlend) < 0.001f &&
                    Mathf.Abs(entry.AppliedOffsetX - targetOffsetX) < 0.02f)
                {
                    if (!Mathf.Approximately(entry.CurrentBlend, targetBlend) ||
                        !Mathf.Approximately(entry.AppliedOffsetX, targetOffsetX))
                    {
                        entry.CurrentBlend = targetBlend;
                        ApplyHoverVisuals(entry, targetOffsetX);
                    }
                    continue;
                }

                entry.CurrentBlend = Mathf.Lerp(entry.CurrentBlend, targetBlend, lerpAlpha);
                float nextOffsetX = Mathf.Lerp(entry.AppliedOffsetX, targetOffsetX, lerpAlpha);
                ApplyHoverVisuals(entry, nextOffsetX);
            }
        }

        private void ApplyHoverVisuals(JournalHoverEntry entry, float nextOffsetX)
        {
            if (entry.NudgeRect != null)
            {
                float deltaX = nextOffsetX - entry.AppliedOffsetX;
                if (Mathf.Abs(deltaX) > 0.0001f)
                {
                    Vector2 pos = entry.NudgeRect.anchoredPosition;
                    pos.x += deltaX;
                    entry.NudgeRect.anchoredPosition = pos;
                }
                entry.AppliedOffsetX = nextOffsetX;
            }
            else
            {
                entry.AppliedOffsetX = nextOffsetX;
            }

            float colorT = Mathf.Clamp01(entry.CurrentBlend);
            if (entry.BackgroundImage != null)
            {
                Color warmTarget = new Color(
                    hoverWarmWash.r,
                    hoverWarmWash.g,
                    hoverWarmWash.b,
                    Mathf.Max(hoverWarmWash.a, entry.BaseBgColor.a + 0.14f));
                entry.BackgroundImage.color = Color.Lerp(entry.BaseBgColor, warmTarget, colorT);
            }

            if (entry.DividerImage != null)
            {
                Color divTarget = new Color(
                    Mathf.Clamp01(entry.BaseDividerColor.r + 0.16f),
                    Mathf.Clamp01(entry.BaseDividerColor.g + 0.11f),
                    entry.BaseDividerColor.b,
                    Mathf.Clamp01(entry.BaseDividerColor.a + 0.28f));
                entry.DividerImage.color = Color.Lerp(entry.BaseDividerColor, divTarget, colorT);
            }
        }

        private void RestoreVisualDefaults()
        {
            // Complete any in-flight page flip cleanly so no page is ever stuck hidden or squashed
            if (_flipPhase == PageFlipPhase.Folding)
                SwapPagesImmediate(_flipHidePage, _flipShowPage);

            if (rightPageRect != null && _rightPageBaseCaptured)
                rightPageRect.localScale = _rightPageRestScale;

            if (_rightPageCanvasGroup != null)
                _rightPageCanvasGroup.alpha = 1f;
            if (_flipHideCanvasGroup != null)
                _flipHideCanvasGroup.alpha = 1f;
            if (_flipShowCanvasGroup != null)
                _flipShowCanvasGroup.alpha = 1f;

            _flipHidePage = null;
            _flipShowPage = null;
            _flipHideCanvasGroup = null;
            _flipShowCanvasGroup = null;
            _flipPhase = PageFlipPhase.Idle;

            if (journalCoverRect != null && _journalBaseCaptured)
            {
                journalCoverRect.anchoredPosition = _journalRestPos;
                journalCoverRect.localScale = _journalRestScale;
            }
            if (journalCanvasGroup != null && _journalBaseCaptured)
                journalCanvasGroup.alpha = _journalRestAlpha;
            _journalEntranceActive = false;

            if (waxSealRect != null && _waxBaseCaptured)
            {
                waxSealRect.localScale = _waxRestScale;
                waxSealRect.localEulerAngles = _waxRestEuler;
                RestoreWaxGraphicsBaseColors();
            }
            _waxPhase = WaxSealPhase.None;

            if (ribbonBookmarkRect != null && _ribbonBaseCaptured)
                ribbonBookmarkRect.localEulerAngles = _ribbonRestEuler;

            if (lampGlowOverlay != null && _lampBaseCaptured)
                lampGlowOverlay.color = _lampBaseColor;

            for (int i = 0; i < _hoverEntries.Count; i++)
            {
                JournalHoverEntry entry = _hoverEntries[i];
                entry.IsHovered = false;
                entry.IsPressed = false;
                entry.CurrentBlend = 0f;
                ApplyHoverVisuals(entry, 0f);
            }
        }

        private void ApplyRightPageScaleX(float scaleXFactor)
        {
            if (rightPageRect == null)
                return;

            rightPageRect.localScale = new Vector3(
                _rightPageRestScale.x * scaleXFactor,
                _rightPageRestScale.y,
                _rightPageRestScale.z);
        }

        private void ApplyPageFlipAlpha(float alpha, bool isFolding)
        {
            if (_rightPageCanvasGroup != null)
            {
                _rightPageCanvasGroup.alpha = alpha;
                return;
            }

            if (isFolding)
            {
                if (_flipHideCanvasGroup != null)
                    _flipHideCanvasGroup.alpha = alpha;
            }
            else
            {
                if (_flipShowCanvasGroup != null)
                    _flipShowCanvasGroup.alpha = alpha;
            }
        }

        private void SetWaxGraphicsAlphaMultiplier(float alphaMultiplier)
        {
            for (int i = 0; i < _waxGraphics.Count; i++)
            {
                GraphicColorSnapshot snap = _waxGraphics[i];
                if (snap.Graphic == null)
                    continue;

                Color c = snap.BaseColor;
                c.a = snap.BaseColor.a * alphaMultiplier;
                snap.Graphic.color = c;
            }
        }

        private void RestoreWaxGraphicsBaseColors()
        {
            for (int i = 0; i < _waxGraphics.Count; i++)
            {
                GraphicColorSnapshot snap = _waxGraphics[i];
                if (snap.Graphic != null)
                    snap.Graphic.color = snap.BaseColor;
            }
        }

        private void ParkTrainOffscreenLeft()
        {
            if (menuTrainRect == null)
                return;

            GetTrainTravelBounds(out float startX, out _);
            menuTrainRect.anchoredPosition = new Vector2(startX, _trainRestPos.y);
        }

        private void GetTrainTravelBounds(out float startX, out float endX)
        {
            RectTransform parentRt = menuTrainRect != null ? menuTrainRect.parent as RectTransform : null;
            float parentW = parentRt != null && parentRt.rect.width > 100f
                ? parentRt.rect.width
                : 1920f;
            float trainHalfW = menuTrainRect != null && menuTrainRect.rect.width > 10f
                ? menuTrainRect.rect.width * 0.5f
                : 240f;
            float anchorX = menuTrainRect != null
                ? (menuTrainRect.anchorMin.x + menuTrainRect.anchorMax.x) * 0.5f
                : 0.5f;
            float margin = Mathf.Max(0f, trainOffscreenMargin);

            startX = (-anchorX * parentW) - trainHalfW - margin;
            endX = ((1f - anchorX) * parentW) + trainHalfW + margin;
        }

        private static void SwapPagesImmediate(GameObject hidePage, GameObject showPage)
        {
            if (hidePage != null)
                hidePage.SetActive(false);
            if (showPage != null)
                showPage.SetActive(true);
        }

        private static void SetPivotPreservingVisualRect(RectTransform rt, Vector2 targetPivot)
        {
            if (rt == null || (rt.pivot - targetPivot).sqrMagnitude <= 0.0001f)
                return;

            Vector2 savedOffsetMin = rt.offsetMin;
            Vector2 savedOffsetMax = rt.offsetMax;
            rt.pivot = targetPivot;
            rt.offsetMin = savedOffsetMin;
            rt.offsetMax = savedOffsetMax;
        }

        private static RectTransform ResolveButtonLabelRect(Button btn)
        {
            if (btn == null)
                return null;

            Transform namedLabel = btn.transform.Find("Label");
            if (namedLabel is RectTransform namedRt)
                return namedRt;

            Text childText = btn.GetComponentInChildren<Text>(true);
            if (childText != null && childText.transform != btn.transform)
                return childText.rectTransform;

            for (int i = 0; i < btn.transform.childCount; i++)
            {
                Transform child = btn.transform.GetChild(i);
                if (child.name == "Divider")
                    continue;
                if (child is RectTransform childRt)
                    return childRt;
            }

            return null;
        }

        private static void AddTriggerListener(
            EventTrigger trigger,
            EventTriggerType eventType,
            UnityEngine.Events.UnityAction<BaseEventData> callback)
        {
            var entry = new EventTrigger.Entry { eventID = eventType };
            entry.callback.AddListener(callback);
            trigger.triggers.Add(entry);
        }
    }
}
