using System;
using System.Collections;
using System.Collections.Generic;
using NightPlatform.Crafting;
using NightPlatform.Data;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace NightPlatform.UI
{
    /// <summary>
    /// Pointer-capture surface attached to the top-down latte foam RawImage.
    /// Converts mouse and touch positions into normalized cup coordinates [-1, 1] x [-1, 1].
    /// </summary>
    public class LatteArtCanvasSurface : MonoBehaviour,
        IPointerDownHandler,
        IDragHandler,
        IPointerUpHandler
    {
        public bool interactable = true;

        public event Action<Vector2> OnStrokeBegan;
        public event Action<Vector2> OnStrokeDragged;
        public event Action<Vector2> OnStrokeEnded;

        private RectTransform _rectTransform;
        private bool _isDrawing;
        private int _activePointerId = int.MinValue;
        private Vector2 _lastNormalizedPos;

        private void Awake()
        {
            _rectTransform = transform as RectTransform;
        }

        private void OnDisable()
        {
            if (_isDrawing)
            {
                _isDrawing = false;
                _activePointerId = int.MinValue;
                OnStrokeEnded?.Invoke(_lastNormalizedPos);
            }
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (!interactable || _isDrawing)
                return;

            if (!TryGetNormalizedPoint(eventData, out Vector2 normPos))
                return;

            _isDrawing = true;
            _activePointerId = eventData.pointerId;
            _lastNormalizedPos = normPos;
            OnStrokeBegan?.Invoke(normPos);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!interactable || !_isDrawing || eventData.pointerId != _activePointerId)
                return;

            if (!TryGetNormalizedPoint(eventData, out Vector2 normPos))
                return;

            _lastNormalizedPos = normPos;
            OnStrokeDragged?.Invoke(normPos);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (!_isDrawing || eventData.pointerId != _activePointerId)
                return;

            if (TryGetNormalizedPoint(eventData, out Vector2 normPos))
                _lastNormalizedPos = normPos;

            _isDrawing = false;
            _activePointerId = int.MinValue;
            OnStrokeEnded?.Invoke(_lastNormalizedPos);
        }

        private bool TryGetNormalizedPoint(PointerEventData eventData, out Vector2 normalizedPos)
        {
            if (_rectTransform == null)
                _rectTransform = transform as RectTransform;

            if (_rectTransform == null)
            {
                normalizedPos = Vector2.zero;
                return false;
            }

            Rect rect = _rectTransform.rect;
            if (rect.width <= 1e-4f || rect.height <= 1e-4f)
            {
                normalizedPos = Vector2.zero;
                return false;
            }

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                _rectTransform,
                eventData.position,
                eventData.pressEventCamera,
                out Vector2 localPoint))
            {
                normalizedPos = Vector2.zero;
                return false;
            }

            float nx = (localPoint.x - rect.center.x) / (rect.width * 0.5f);
            float ny = (localPoint.y - rect.center.y) / (rect.height * 0.5f);
            normalizedPos = new Vector2(nx, ny);
            return true;
        }
    }

    /// <summary>
    /// Cozy interactive top-down latte-art drawing modal with live procedural 256x256 microfoam
    /// painting, dotted cream-gold pattern stencils, live accuracy feedback, and Simplified Auto-Pour.
    /// </summary>
    public class LatteArtOverlayView : MonoBehaviour
    {
        [Header("Root & Labels")]
        [SerializeField] private GameObject overlayRoot;
        [SerializeField] private Text titleText;
        [SerializeField] private Text subtitleText;

        [Header("Interactive Foam Canvas")]
        [SerializeField] private RawImage cupCanvasRawImage;
        [SerializeField] private Text accuracyText;

        [Header("Pattern Selector Buttons")]
        [SerializeField] private Button heartPatternButton;
        [SerializeField] private Button leafPatternButton;
        [SerializeField] private Button tulipPatternButton;

        [Header("Action Buttons")]
        [SerializeField] private Button clearButton;
        [SerializeField] private Button autoPourButton;
        [SerializeField] private Button confirmButton;
        [SerializeField] private Button skipButton;

        [Header("Cozy Animations (Optional)")]
        [SerializeField] private ModalTransitionAnimator modalAnimator;

        private const int TextureSize = 256;
        private const float CupOuterRadiusNorm = 0.96f;
        private const float DrawClampRadiusNorm = 0.91f;
        private const float StepPixels = 2.0f;
        private const float MinRecordedPointSpacingNorm = 0.025f;

        private const float BrushRadiusSlowPx = 10.2f;
        private const float BrushRadiusFastPx = 5.4f;
        private const float SpeedSlowPxPerSec = 95f;
        private const float SpeedFastPxPerSec = 520f;
        private const float AutoPourDurationSeconds = 1.10f;
        private const float AutoPourAccuracy = 0.92f;

        // Warm espresso crema & silky microfoam palette
        private static readonly Color CremaCenterColor = new Color(0.478f, 0.275f, 0.125f, 1f); // #7A4620
        private static readonly Color CremaMidColor = new Color(0.392f, 0.212f, 0.094f, 1f);    // #643618
        private static readonly Color CremaRimColor = new Color(0.294f, 0.149f, 0.063f, 1f);    // #4B2610
        private static readonly Color FoamCoreColor = new Color(1.000f, 0.969f, 0.910f, 1f);    // #FFF7E8
        private static readonly Color FoamFeatherColor = new Color(0.941f, 0.875f, 0.761f, 1f); // #F0DFC2
        private static readonly Color StencilGoldColor = new Color(0.969f, 0.878f, 0.690f, 1f); // #F7E0B0

        // Active / inactive pattern button tints (matching brass/wood palette)
        private static readonly Color ActivePatternTint = new Color(1.00f, 0.88f, 0.56f, 1f);
        private static readonly Color InactivePatternTint = new Color(0.76f, 0.69f, 0.59f, 0.88f);

        private readonly List<Vector2> _strokePoints = new List<Vector2>(256);
        private readonly Dictionary<Button, Color> _defaultPatternLabelColors = new Dictionary<Button, Color>();

        private Texture2D _foamTexture;
        private Color32[] _baseCremaPixels;
        private Color32[] _workingPixels;
        private float[] _cupAlphaMask;
        private LatteArtCanvasSurface _canvasSurface;

        private bool _initialized;
        private bool _simplifiedMode;
        private bool _isAutoPouring;
        private bool _hasActivePointer;
        private bool _hasLastRecordedPoint;
        private Vector2 _lastBrushPixelPos;
        private Vector2 _lastRecordedNormPoint;
        private float _lastPointerTime;
        private float _currentBrushRadiusPx = 8.0f;

        private string _currentDrinkName = string.Empty;
        private LatteArtPattern _selectedPattern = LatteArtPattern.Heart;
        private LatteArtResult _lastResult;
        private Coroutine _autoPourCoroutine;

        public bool IsOpen => overlayRoot != null && overlayRoot.activeSelf;

        public event Action<LatteArtResult> OnLatteArtCompleted;
        public event Action OnLatteArtSkipped;

        private void Awake()
        {
            EnsureInitialized();
        }

        private void OnDisable()
        {
            StopAutoPour();
            _hasActivePointer = false;
        }

        private void OnDestroy()
        {
            StopAutoPour();

            if (_canvasSurface != null)
            {
                _canvasSurface.OnStrokeBegan -= HandleStrokeBegan;
                _canvasSurface.OnStrokeDragged -= HandleStrokeDragged;
                _canvasSurface.OnStrokeEnded -= HandleStrokeEnded;
            }

            if (_foamTexture != null)
            {
                if (cupCanvasRawImage != null && cupCanvasRawImage.texture == _foamTexture)
                    cupCanvasRawImage.texture = null;

                Destroy(_foamTexture);
                _foamTexture = null;
            }
        }

        public void Open(string drinkName, bool simplifiedMode, LatteArtPattern initialPattern = LatteArtPattern.Heart)
        {
            EnsureInitialized();
            StopAutoPour();

            _currentDrinkName = drinkName ?? string.Empty;
            _simplifiedMode = simplifiedMode;
            _selectedPattern = initialPattern == LatteArtPattern.None ? LatteArtPattern.Heart : initialPattern;

            ModalTransitionAnimator animator = ResolveModalAnimator();

            if (overlayRoot != null)
                overlayRoot.SetActive(true);

            if (animator != null)
                animator.PlayOpen();

            if (titleText != null)
            {
                titleText.text = string.IsNullOrWhiteSpace(_currentDrinkName)
                    ? "Латте-арт"
                    : $"Латте-арт · {_currentDrinkName}";
            }

            if (autoPourButton != null)
            {
                autoPourButton.gameObject.SetActive(_simplifiedMode);
                autoPourButton.interactable = _simplifiedMode;
            }

            if (_canvasSurface != null)
                _canvasSurface.interactable = true;

            RefreshPatternButtonVisuals();
            ResetCanvasForCurrentPattern();
        }

        public void Close()
        {
            StopAutoPour();
            _hasActivePointer = false;

            if (overlayRoot != null)
                overlayRoot.SetActive(false);
        }

        private void EnsureInitialized()
        {
            if (_initialized)
                return;
            _initialized = true;

            WirePatternButton(heartPatternButton, LatteArtPattern.Heart);
            WirePatternButton(leafPatternButton, LatteArtPattern.Leaf);
            WirePatternButton(tulipPatternButton, LatteArtPattern.Tulip);

            if (clearButton != null)
            {
                clearButton.onClick.AddListener(HandleClearClicked);
                EnsureTactileFeel(clearButton);
            }

            if (autoPourButton != null)
            {
                autoPourButton.onClick.AddListener(HandleAutoPourClicked);
                EnsureTactileFeel(autoPourButton);
            }

            if (confirmButton != null)
            {
                confirmButton.onClick.AddListener(HandleConfirmClicked);
                EnsureTactileFeel(confirmButton);
            }

            if (skipButton != null)
            {
                skipButton.onClick.AddListener(HandleSkipClicked);
                EnsureTactileFeel(skipButton);
            }

            InitializeFoamTexture();
            AttachCanvasSurface();
        }

        private void WirePatternButton(Button button, LatteArtPattern pattern)
        {
            if (button == null)
                return;

            EnsureTactileFeel(button);

            Text label = button.GetComponentInChildren<Text>(true);
            if (label != null && !_defaultPatternLabelColors.ContainsKey(button))
                _defaultPatternLabelColors[button] = label.color;

            LatteArtPattern captured = pattern;
            button.onClick.AddListener(() => SelectPattern(captured));
        }

        private void AttachCanvasSurface()
        {
            if (cupCanvasRawImage == null)
                return;

            cupCanvasRawImage.raycastTarget = true;
            if (_foamTexture != null)
                cupCanvasRawImage.texture = _foamTexture;

            _canvasSurface = cupCanvasRawImage.GetComponent<LatteArtCanvasSurface>();
            if (_canvasSurface == null)
                _canvasSurface = cupCanvasRawImage.gameObject.AddComponent<LatteArtCanvasSurface>();

            _canvasSurface.OnStrokeBegan -= HandleStrokeBegan;
            _canvasSurface.OnStrokeDragged -= HandleStrokeDragged;
            _canvasSurface.OnStrokeEnded -= HandleStrokeEnded;

            _canvasSurface.OnStrokeBegan += HandleStrokeBegan;
            _canvasSurface.OnStrokeDragged += HandleStrokeDragged;
            _canvasSurface.OnStrokeEnded += HandleStrokeEnded;
        }

        private void InitializeFoamTexture()
        {
            if (_foamTexture != null)
                return;

            _foamTexture = new Texture2D(TextureSize, TextureSize, TextureFormat.RGBA32, false)
            {
                name = "LatteArtFoamCanvas",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            int pixelCount = TextureSize * TextureSize;
            _baseCremaPixels = new Color32[pixelCount];
            _workingPixels = new Color32[pixelCount];
            _cupAlphaMask = new float[pixelCount];

            BuildBaseEspressoCrema();

            if (cupCanvasRawImage != null)
                cupCanvasRawImage.texture = _foamTexture;
        }

        private void BuildBaseEspressoCrema()
        {
            float half = TextureSize * 0.5f;
            float invHalf = 1f / half;

            for (int y = 0; y < TextureSize; y++)
            {
                float ny = ((y + 0.5f) - half) * invHalf;
                int rowOffset = y * TextureSize;

                for (int x = 0; x < TextureSize; x++)
                {
                    float nx = ((x + 0.5f) - half) * invHalf;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    int idx = rowOffset + x;

                    // Crisp anti-aliased circular mask inside r <= 0.96, transparent outside
                    float edgeAlpha = SmoothStep(CupOuterRadiusNorm + 0.014f, CupOuterRadiusNorm - 0.012f, r);
                    _cupAlphaMask[idx] = edgeAlpha;

                    if (edgeAlpha <= 0.001f)
                    {
                        _baseCremaPixels[idx] = new Color32(0, 0, 0, 0);
                        continue;
                    }

                    float radialT = Mathf.Clamp01(r / CupOuterRadiusNorm);
                    Color baseCol = Color.Lerp(CremaCenterColor, CremaMidColor, SmoothStep(0.08f, 0.72f, radialT));
                    baseCol = Color.Lerp(baseCol, CremaRimColor, SmoothStep(0.60f, 1.00f, radialT));

                    // Subtle marbled crema swirl rings + fine organic tiger-striping
                    float angle = Mathf.Atan2(ny, nx);
                    float swirl = Mathf.Sin(radialT * 17.5f + angle * 2.0f + Mathf.Sin(angle * 3.0f - radialT * 5.0f) * 0.85f);
                    float ring = Mathf.Sin(radialT * 26.0f - angle * 1.0f) * 0.5f;
                    float hash = Mathf.Sin(x * 12.9898f + y * 78.233f) * 43758.5453f;
                    float grain = (hash - Mathf.Floor(hash) - 0.5f) * 0.035f;

                    float marbleDelta = (swirl * 0.036f + ring * 0.018f) * (1f - radialT * 0.35f) + grain;

                    // Warm top-left cafe lamp sheen on the velvety crema surface
                    float topLeftSheen = Mathf.Clamp01((-nx * 0.55f + ny * 0.65f) * 0.5f + 0.35f);
                    float sheenHighlight = Mathf.Pow(topLeftSheen, 2.4f) * (1f - radialT * 0.65f) * 0.085f;

                    // Subtle darkened rim meniscus where crema meets porcelain wall
                    float meniscusDarken = SmoothStep(0.84f, 0.98f, radialT) * 0.16f;

                    float cr = Mathf.Clamp01(baseCol.r + marbleDelta * 1.05f + sheenHighlight - meniscusDarken * 0.9f);
                    float cg = Mathf.Clamp01(baseCol.g + marbleDelta * 0.72f + sheenHighlight * 0.78f - meniscusDarken * 0.65f);
                    float cb = Mathf.Clamp01(baseCol.b + marbleDelta * 0.42f + sheenHighlight * 0.52f - meniscusDarken * 0.42f);

                    _baseCremaPixels[idx] = new Color32(
                        (byte)Mathf.RoundToInt(cr * 255f),
                        (byte)Mathf.RoundToInt(cg * 255f),
                        (byte)Mathf.RoundToInt(cb * 255f),
                        (byte)Mathf.RoundToInt(edgeAlpha * 255f));
                }
            }
        }

        private void SelectPattern(LatteArtPattern pattern)
        {
            if (pattern == LatteArtPattern.None)
                return;

            StopAutoPour();
            _selectedPattern = pattern;
            RefreshPatternButtonVisuals();
            ResetCanvasForCurrentPattern();
        }

        private void HandleClearClicked()
        {
            StopAutoPour();
            ResetCanvasForCurrentPattern();
        }

        private void HandleAutoPourClicked()
        {
            if (_isAutoPouring || !isActiveAndEnabled)
                return;

            if (overlayRoot != null && !overlayRoot.activeInHierarchy)
                return;

            StopAutoPour();
            _autoPourCoroutine = StartCoroutine(AnimateAutoPourCoroutine());
        }

        private void HandleConfirmClicked()
        {
            if (_isAutoPouring)
                return;

            if (_strokePoints.Count < LatteArtEvaluator.MinStrokePoints && _lastResult.AccuracyNormalized <= 0f)
                return;

            LatteArtResult completedResult = _lastResult;
            Close();
            OnLatteArtCompleted?.Invoke(completedResult);
        }

        private void HandleSkipClicked()
        {
            Close();
            OnLatteArtSkipped?.Invoke();
        }

        private void ResetCanvasForCurrentPattern()
        {
            _strokePoints.Clear();
            _hasActivePointer = false;
            _hasLastRecordedPoint = false;
            _currentBrushRadiusPx = (BrushRadiusSlowPx + BrushRadiusFastPx) * 0.5f;
            _lastResult = LatteArtEvaluator.CreatePresetResult(_selectedPattern, 0f);

            if (_baseCremaPixels != null && _workingPixels != null)
            {
                Array.Copy(_baseCremaPixels, _workingPixels, _baseCremaPixels.Length);
                PaintStencilGuide(_selectedPattern);
                ApplyWorkingPixels();
            }

            if (confirmButton != null)
                confirmButton.interactable = false;

            if (accuracyText != null)
                accuracyText.text = "Точность: —";

            if (subtitleText != null)
            {
                string patternName = LatteArtEvaluator.GetPatternDisplayName(_selectedPattern);
                subtitleText.text = _simplifiedMode
                    ? $"Узор «{patternName}» · Обведите золотые точки или нажмите «Авто-узор»"
                    : $"Узор «{patternName}» · Плавно обведите золотые точки по пенке";
            }
        }

        private void PaintStencilGuide(LatteArtPattern pattern)
        {
            IReadOnlyList<Vector2> templatePoints = LatteArtEvaluator.GetTemplatePoints(pattern);
            if (templatePoints == null || templatePoints.Count == 0)
                return;

            // Paint crisp, warm cream-gold stencil guide dots spaced cleanly along the pattern
            for (int i = 0; i < templatePoints.Count; i++)
            {
                Vector2 px = NormalizedToPixel(templatePoints[i]);
                PaintSoftDot(px.x, px.y, radiusPx: 3.1f, StencilGoldColor, StencilGoldColor, maxAlpha: 0.46f);
            }
        }

        private void HandleStrokeBegan(Vector2 rawNormPos)
        {
            if (_isAutoPouring)
                return;

            if (rawNormPos.magnitude > CupOuterRadiusNorm)
                return;

            Vector2 clampedNorm = ClampInsideFoam(rawNormPos);
            Vector2 pixelPos = NormalizedToPixel(clampedNorm);

            _hasActivePointer = true;
            _lastBrushPixelPos = pixelPos;
            _lastPointerTime = Time.unscaledTime;
            _currentBrushRadiusPx = BrushRadiusSlowPx * 0.90f;

            PaintFoamDab(pixelPos.x, pixelPos.y, _currentBrushRadiusPx);
            ApplyWorkingPixels();

            RecordStrokePoint(clampedNorm, forceRecord: true);
            UpdateLiveEvaluation();
        }

        private void HandleStrokeDragged(Vector2 rawNormPos)
        {
            if (_isAutoPouring || !_hasActivePointer)
                return;

            Vector2 clampedNorm = ClampInsideFoam(rawNormPos);
            Vector2 targetPx = NormalizedToPixel(clampedNorm);

            float now = Time.unscaledTime;
            float dt = Mathf.Max(0.008f, now - _lastPointerTime);
            _lastPointerTime = now;

            Vector2 delta = targetPx - _lastBrushPixelPos;
            float distPx = delta.magnitude;
            if (distPx < 0.75f)
                return;

            float speedPxPerSec = distPx / dt;
            float speedT = Mathf.InverseLerp(SpeedSlowPxPerSec, SpeedFastPxPerSec, speedPxPerSec);
            float targetRadius = Mathf.Lerp(BrushRadiusSlowPx, BrushRadiusFastPx, speedT);
            _currentBrushRadiusPx = Mathf.Lerp(_currentBrushRadiusPx, targetRadius, 0.35f);

            PaintFoamSegment(_lastBrushPixelPos, targetPx, _currentBrushRadiusPx);
            _lastBrushPixelPos = targetPx;
            ApplyWorkingPixels();

            if (RecordStrokePoint(clampedNorm, forceRecord: false))
                UpdateLiveEvaluation();
        }

        private void HandleStrokeEnded(Vector2 rawNormPos)
        {
            if (!_hasActivePointer)
                return;

            _hasActivePointer = false;

            if (!_isAutoPouring && rawNormPos.magnitude <= CupOuterRadiusNorm + 0.08f)
            {
                Vector2 clampedNorm = ClampInsideFoam(rawNormPos);
                if (RecordStrokePoint(clampedNorm, forceRecord: false))
                    UpdateLiveEvaluation();
            }
        }

        private bool RecordStrokePoint(Vector2 normPos, bool forceRecord)
        {
            if (!forceRecord && _hasLastRecordedPoint)
            {
                float distSq = (normPos - _lastRecordedNormPoint).sqrMagnitude;
                if (distSq < MinRecordedPointSpacingNorm * MinRecordedPointSpacingNorm)
                    return false;
            }

            _strokePoints.Add(normPos);
            _lastRecordedNormPoint = normPos;
            _hasLastRecordedPoint = true;
            return true;
        }

        private void UpdateLiveEvaluation()
        {
            bool enoughPoints = _strokePoints.Count >= LatteArtEvaluator.MinStrokePoints;
            if (confirmButton != null)
                confirmButton.interactable = enoughPoints && !_isAutoPouring;

            if (!enoughPoints)
            {
                if (accuracyText != null)
                    accuracyText.text = "Точность: —";
                return;
            }

            _lastResult = LatteArtEvaluator.Evaluate(_selectedPattern, _strokePoints);
            RefreshAccuracyTexts(_lastResult);
        }

        private void RefreshAccuracyTexts(LatteArtResult result)
        {
            int percent = Mathf.RoundToInt(Mathf.Clamp01(result.AccuracyNormalized) * 100f);
            string starsDisplay = FormatStars(result.Stars);

            if (accuracyText != null)
                accuracyText.text = $"Точность: {percent}% · {starsDisplay}";

            if (subtitleText != null)
            {
                string patternName = LatteArtEvaluator.GetPatternDisplayName(result.Pattern);
                subtitleText.text = $"{patternName} — {result.RussianFeedback}";
            }
        }

        private IEnumerator AnimateAutoPourCoroutine()
        {
            _isAutoPouring = true;
            SetInteractiveDuringAutoPour(false);

            ResetCanvasForCurrentPattern();

            IReadOnlyList<Vector2[]> strokes = LatteArtEvaluator.GetTemplateStrokes(_selectedPattern);
            if (strokes == null || strokes.Count == 0)
            {
                FinishAutoPour();
                yield break;
            }

            // Build cumulative segment table across all strokes so pour pacing is uniform
            var segments = new List<(Vector2 a, Vector2 b, float len, int strokeIdx)>(96);
            float totalLength = 0f;
            for (int s = 0; s < strokes.Count; s++)
            {
                Vector2[] pts = strokes[s];
                if (pts == null || pts.Length < 2)
                    continue;

                for (int i = 1; i < pts.Length; i++)
                {
                    Vector2 pa = NormalizedToPixel(pts[i - 1]);
                    Vector2 pb = NormalizedToPixel(pts[i]);
                    float segLen = Vector2.Distance(pa, pb);
                    if (segLen > 0.01f)
                    {
                        segments.Add((pa, pb, segLen, s));
                        totalLength += segLen;
                    }
                }
            }

            if (segments.Count == 0 || totalLength <= 0.01f)
            {
                FinishAutoPour();
                yield break;
            }

            float elapsed = 0f;
            int currentSeg = 0;
            float segProgressPx = 0f;

            while (elapsed < AutoPourDurationSeconds && currentSeg < segments.Count)
            {
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                elapsed += dt;
                float targetTotalDist = EaseInOutQuad(Mathf.Clamp01(elapsed / AutoPourDurationSeconds)) * totalLength;

                // Advance painting up to targetTotalDist
                float paintedSoFar = 0f;
                for (int k = 0; k < currentSeg; k++)
                    paintedSoFar += segments[k].len;
                paintedSoFar += segProgressPx;

                bool dirty = false;
                while (currentSeg < segments.Count && paintedSoFar < targetTotalDist)
                {
                    var seg = segments[currentSeg];
                    float remainingInSeg = seg.len - segProgressPx;
                    float advance = Mathf.Min(remainingInSeg, targetTotalDist - paintedSoFar);

                    float t0 = segProgressPx / seg.len;
                    float t1 = (segProgressPx + advance) / seg.len;
                    Vector2 p0 = Vector2.Lerp(seg.a, seg.b, t0);
                    Vector2 p1 = Vector2.Lerp(seg.a, seg.b, t1);

                    // Slightly sleeker final pull-through stem stroke on Leaf/Tulip
                    bool isPullThroughStroke = strokes.Count > 1 && seg.strokeIdx == strokes.Count - 1;
                    float radiusPx = isPullThroughStroke ? 6.4f : 8.8f;

                    PaintFoamSegment(p0, p1, radiusPx);
                    dirty = true;

                    segProgressPx += advance;
                    paintedSoFar += advance;

                    if (segProgressPx >= seg.len - 0.001f)
                    {
                        currentSeg++;
                        segProgressPx = 0f;
                    }
                }

                if (dirty)
                    ApplyWorkingPixels();

                yield return null;
            }

            // Ensure any final pixel fraction is completed
            while (currentSeg < segments.Count)
            {
                var seg = segments[currentSeg];
                float t0 = segProgressPx / seg.len;
                Vector2 p0 = Vector2.Lerp(seg.a, seg.b, t0);
                bool isPullThroughStroke = strokes.Count > 1 && seg.strokeIdx == strokes.Count - 1;
                PaintFoamSegment(p0, seg.b, isPullThroughStroke ? 6.4f : 8.8f);
                currentSeg++;
                segProgressPx = 0f;
            }
            ApplyWorkingPixels();

            FinishAutoPour();
        }

        private void FinishAutoPour()
        {
            _isAutoPouring = false;
            _autoPourCoroutine = null;

            // Populate stroke points from the template and lock in crisp 92% Simplified Mode accuracy
            _strokePoints.Clear();
            IReadOnlyList<Vector2> template = LatteArtEvaluator.GetTemplatePoints(_selectedPattern);
            for (int i = 0; i < template.Count; i++)
                _strokePoints.Add(template[i]);

            _lastResult = LatteArtEvaluator.CreatePresetResult(_selectedPattern, AutoPourAccuracy);
            RefreshAccuracyTexts(_lastResult);

            SetInteractiveDuringAutoPour(true);

            if (confirmButton != null)
            {
                confirmButton.interactable = true;
                TactileFeelAnimator feel = confirmButton.GetComponent<TactileFeelAnimator>();
                if (feel != null)
                    feel.Punch(0.14f);
            }
        }

        private void StopAutoPour()
        {
            if (_autoPourCoroutine != null)
            {
                StopCoroutine(_autoPourCoroutine);
                _autoPourCoroutine = null;
            }

            if (_isAutoPouring)
            {
                _isAutoPouring = false;
                SetInteractiveDuringAutoPour(true);
            }
        }

        private void SetInteractiveDuringAutoPour(bool enabled)
        {
            if (_canvasSurface != null)
                _canvasSurface.interactable = enabled;

            if (heartPatternButton != null) heartPatternButton.interactable = enabled;
            if (leafPatternButton != null) leafPatternButton.interactable = enabled;
            if (tulipPatternButton != null) tulipPatternButton.interactable = enabled;
            if (clearButton != null) clearButton.interactable = enabled;
            if (autoPourButton != null) autoPourButton.interactable = enabled && _simplifiedMode;
            if (confirmButton != null && !enabled) confirmButton.interactable = false;
        }

        private void PaintFoamSegment(Vector2 startPx, Vector2 endPx, float radiusPx)
        {
            Vector2 delta = endPx - startPx;
            float dist = delta.magnitude;
            int steps = Mathf.Max(1, Mathf.CeilToInt(dist / StepPixels));

            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                Vector2 pos = Vector2.Lerp(startPx, endPx, t);
                PaintFoamDab(pos.x, pos.y, radiusPx);
            }
        }

        private void PaintFoamDab(float cx, float cy, float radiusPx)
        {
            // Multi-layer silky microfoam: warm feather ring (#F0DFC2) + bright cream core (#FFF7E8)
            PaintSoftDot(cx, cy, radiusPx * 1.18f, FoamFeatherColor, FoamFeatherColor, maxAlpha: 0.44f);
            PaintSoftDot(cx, cy, radiusPx * 0.78f, FoamCoreColor, FoamFeatherColor, maxAlpha: 0.86f);
        }

        private void PaintSoftDot(
            float cx,
            float cy,
            float radiusPx,
            Color coreColor,
            Color edgeColor,
            float maxAlpha)
        {
            if (_workingPixels == null || _cupAlphaMask == null || radiusPx <= 0.1f)
                return;

            int minX = Mathf.Max(0, Mathf.FloorToInt(cx - radiusPx - 1f));
            int maxX = Mathf.Min(TextureSize - 1, Mathf.CeilToInt(cx + radiusPx + 1f));
            int minY = Mathf.Max(0, Mathf.FloorToInt(cy - radiusPx - 1f));
            int maxY = Mathf.Min(TextureSize - 1, Mathf.CeilToInt(cy + radiusPx + 1f));

            float invRadius = 1f / radiusPx;

            for (int y = minY; y <= maxY; y++)
            {
                float dy = (y + 0.5f) - cy;
                float dySq = dy * dy;
                int rowOffset = y * TextureSize;

                for (int x = minX; x <= maxX; x++)
                {
                    int idx = rowOffset + x;
                    float maskAlpha = _cupAlphaMask[idx];
                    if (maskAlpha <= 0.01f)
                        continue;

                    float dx = (x + 0.5f) - cx;
                    float dist = Mathf.Sqrt(dx * dx + dySq);
                    float normDist = dist * invRadius;
                    if (normDist >= 1f)
                        continue;

                    // Smooth cubic dome falloff for plush microfoam blending
                    float falloff = 1f - normDist * normDist;
                    falloff *= falloff;
                    float blendAlpha = Mathf.Clamp01(falloff * maxAlpha);

                    float coreBlend = Mathf.Clamp01(1f - normDist);
                    float sr = Mathf.Lerp(edgeColor.r, coreColor.r, coreBlend);
                    float sg = Mathf.Lerp(edgeColor.g, coreColor.g, coreBlend);
                    float sb = Mathf.Lerp(edgeColor.b, coreColor.b, coreBlend);

                    Color32 dst = _workingPixels[idx];
                    float dr = dst.r / 255f;
                    float dg = dst.g / 255f;
                    float db = dst.b / 255f;

                    float outR = dr + (sr - dr) * blendAlpha;
                    float outG = dg + (sg - dg) * blendAlpha;
                    float outB = db + (sb - db) * blendAlpha;

                    _workingPixels[idx] = new Color32(
                        (byte)Mathf.RoundToInt(Mathf.Clamp01(outR) * 255f),
                        (byte)Mathf.RoundToInt(Mathf.Clamp01(outG) * 255f),
                        (byte)Mathf.RoundToInt(Mathf.Clamp01(outB) * 255f),
                        dst.a);
                }
            }
        }

        private void ApplyWorkingPixels()
        {
            if (_foamTexture == null || _workingPixels == null)
                return;

            _foamTexture.SetPixels32(_workingPixels);
            _foamTexture.Apply(false);
        }

        private void RefreshPatternButtonVisuals()
        {
            ApplyPatternButtonVisual(heartPatternButton, _selectedPattern == LatteArtPattern.Heart);
            ApplyPatternButtonVisual(leafPatternButton, _selectedPattern == LatteArtPattern.Leaf);
            ApplyPatternButtonVisual(tulipPatternButton, _selectedPattern == LatteArtPattern.Tulip);
        }

        private void ApplyPatternButtonVisual(Button button, bool isActive)
        {
            if (button == null)
                return;

            if (button.image != null)
                button.image.color = isActive ? ActivePatternTint : InactivePatternTint;

            Text label = button.GetComponentInChildren<Text>(true);
            if (label != null)
            {
                label.fontStyle = isActive ? FontStyle.Bold : FontStyle.Normal;
                if (_defaultPatternLabelColors.TryGetValue(button, out Color baseColor))
                {
                    label.color = isActive
                        ? baseColor
                        : new Color(baseColor.r, baseColor.g, baseColor.b, baseColor.a * 0.78f);
                }
            }
        }

        private ModalTransitionAnimator ResolveModalAnimator()
        {
            if (modalAnimator != null)
                return modalAnimator;

            if (overlayRoot != null)
                modalAnimator = overlayRoot.GetComponent<ModalTransitionAnimator>();

            if (modalAnimator == null)
                modalAnimator = GetComponent<ModalTransitionAnimator>();

            return modalAnimator;
        }

        private static void EnsureTactileFeel(Button button)
        {
            if (button == null)
                return;

            if (button.GetComponent<TactileFeelAnimator>() == null)
                button.gameObject.AddComponent<TactileFeelAnimator>();
        }

        private static Vector2 ClampInsideFoam(Vector2 normPos)
        {
            float mag = normPos.magnitude;
            if (mag > DrawClampRadiusNorm && mag > 1e-5f)
                return normPos * (DrawClampRadiusNorm / mag);
            return normPos;
        }

        private static Vector2 NormalizedToPixel(Vector2 normPos)
        {
            float half = TextureSize * 0.5f;
            return new Vector2(
                half + normPos.x * half,
                half + normPos.y * half);
        }

        private static string FormatStars(int stars)
        {
            switch (stars)
            {
                case 3:
                    return "★★★";
                case 2:
                    return "★★☆";
                case 1:
                    return "★☆☆";
                default:
                    return "☆☆☆";
            }
        }

        private static float SmoothStep(float edge0, float edge1, float x)
        {
            float denom = edge1 - edge0;
            if (Mathf.Abs(denom) < 1e-6f)
                return x >= edge1 ? 1f : 0f;

            float t = Mathf.Clamp01((x - edge0) / denom);
            return t * t * (3f - 2f * t);
        }

        private static float EaseInOutQuad(float t)
        {
            return t < 0.5f
                ? 2f * t * t
                : 1f - Mathf.Pow(-2f * t + 2f, 2f) * 0.5f;
        }
    }
}
