using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace NightPlatform.UI
{
    /// <summary>
    /// Animates 2-3 soft UI steam wisp Graphics rising gently above the cup in
    /// staggered organic S-wave loops with subtle tilt, expansion, and bell-curve fade.
    /// Hidden when the cup has no base or contains ice; warm ivory for normal hot drinks,
    /// softly shimmering golden-cream when brewed perfectly.
    /// </summary>
    public class CupSteamAnimator : MonoBehaviour
    {
        [Header("Steam Wisps (2-3 Graphic elements)")]
        [SerializeField] private Graphic[] steamWisps;
        [SerializeField] private Sprite steamWispSprite;

        [Header("Motion")]
        [SerializeField] private float riseHeight = 36f;
        [SerializeField] private float swayAmplitude = 7.5f;
        [SerializeField] private float tiltAmplitude = 7f;
        [SerializeField] private float minScale = 0.72f;
        [SerializeField] private float maxScale = 1.15f;
        [SerializeField] private float cycleDuration = 3.0f;
        [SerializeField] private bool useUnscaledTime = false;

        [Header("Colors")]
        [SerializeField] private Color normalSteamColor = new Color(0.98f, 0.96f, 0.91f, 0.55f);
        [SerializeField] private Color perfectSteamColor = new Color(1.00f, 0.86f, 0.48f, 0.68f);
        [SerializeField] private Color perfectShimmerColor = new Color(1.00f, 0.96f, 0.78f, 0.78f);
        [SerializeField] private float shimmerFrequency = 3.8f;

        private Vector2[] _restPositions;
        private Vector3[] _restScales;
        private Quaternion[] _restRotations;
        private Graphic _containerGraphic;
        private bool _initialized;

        private bool _isVisible;
        private bool _isPerfectBrew;
        private float _elapsed;

        public bool IsSteamVisible => _isVisible;
        public bool IsPerfectBrewStyle => _isPerfectBrew;

        private void Awake()
        {
            EnsureInitialized();
            ClearContainerBackground();
            ApplyVisibility();
        }

        private void OnEnable()
        {
            EnsureInitialized();
            ClearContainerBackground();
            ApplyVisibility();
            if (_isVisible)
                UpdateWispsVisual();
        }

        public void Configure(Graphic[] wisps)
        {
            Configure(wisps, steamWispSprite);
        }

        public void Configure(Graphic[] wisps, Sprite wispSprite)
        {
            steamWisps = wisps;
            if (wispSprite != null)
                steamWispSprite = wispSprite;

            _initialized = false;
            EnsureInitialized();
            ClearContainerBackground();
            ApplyVisibility();
            if (_isVisible)
                UpdateWispsVisual();
        }

        public void SetCupState(bool hasBase, bool hasIce, bool isPerfectBrew)
        {
            EnsureInitialized();
            ClearContainerBackground();

            bool shouldShow = hasBase && !hasIce;
            bool becameVisible = shouldShow && !_isVisible;

            _isVisible = shouldShow;
            _isPerfectBrew = isPerfectBrew;

            if (becameVisible)
                _elapsed = 0f;

            ApplyVisibility();
            if (_isVisible)
                UpdateWispsVisual();
        }

        private void Update()
        {
            ClearContainerBackground();

            if (!_isVisible || !_initialized || steamWisps == null || steamWisps.Length == 0)
                return;

            float dt = useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
            if (dt <= 0f)
                return;

            _elapsed += dt;
            UpdateWispsVisual();
        }

        private void LateUpdate()
        {
            // Ensure no external caller (such as legacy container tinting) can ever leave a visible box behind wisps.
            ClearContainerBackground();
        }

        private void EnsureInitialized()
        {
            if (_initialized)
                return;

            _containerGraphic = GetComponent<Graphic>();

            if (steamWisps == null || steamWisps.Length == 0)
            {
                var found = new List<Graphic>(3);
                Graphic[] childGraphics = GetComponentsInChildren<Graphic>(true);
                for (int i = 0; i < childGraphics.Length && found.Count < 3; i++)
                {
                    if (childGraphics[i] != null && childGraphics[i].gameObject != gameObject)
                        found.Add(childGraphics[i]);
                }

                if (found.Count == 0 && _containerGraphic != null)
                    found.Add(_containerGraphic);

                steamWisps = found.ToArray();
            }

            int count = steamWisps != null ? steamWisps.Length : 0;
            _restPositions = new Vector2[count];
            _restScales = new Vector3[count];
            _restRotations = new Quaternion[count];

            for (int i = 0; i < count; i++)
            {
                Graphic wisp = steamWisps[i];
                if (wisp == null)
                    continue;

                RectTransform rt = wisp.rectTransform;
                _restPositions[i] = rt.anchoredPosition;
                _restScales[i] = rt.localScale;
                _restRotations[i] = rt.localRotation;

                ApplyWispSpriteIfNeeded(wisp);
            }

            _initialized = true;
            ClearContainerBackground();
        }

        private void ApplyWispSpriteIfNeeded(Graphic wisp)
        {
            if (wisp == null)
                return;

            wisp.raycastTarget = false;

            if (steamWispSprite == null)
                return;

            Image img = wisp as Image;
            if (img == null)
                return;

            if (img.sprite != steamWispSprite)
            {
                img.sprite = steamWispSprite;
                img.type = Image.Type.Simple;
                img.preserveAspect = true;
            }
        }

        private void ClearContainerBackground()
        {
            if (_containerGraphic == null)
                _containerGraphic = GetComponent<Graphic>();

            if (_containerGraphic == null)
                return;

            // Never clear if this component itself is the sole fallback wisp graphic.
            if (steamWisps != null)
            {
                for (int i = 0; i < steamWisps.Length; i++)
                {
                    if (steamWisps[i] == _containerGraphic)
                        return;
                }
            }

            _containerGraphic.raycastTarget = false;
            if (_containerGraphic.color != Color.clear)
                _containerGraphic.color = Color.clear;
        }

        private void ApplyVisibility()
        {
            if (steamWisps == null)
                return;

            for (int i = 0; i < steamWisps.Length; i++)
            {
                Graphic wisp = steamWisps[i];
                if (wisp == null)
                    continue;

                if (wisp.gameObject == gameObject)
                {
                    wisp.enabled = _isVisible;
                }
                else
                {
                    wisp.gameObject.SetActive(_isVisible);
                }
            }
        }

        private void UpdateWispsVisual()
        {
            int count = steamWisps != null ? steamWisps.Length : 0;
            if (count == 0)
                return;

            float safeCycle = Mathf.Max(0.4f, cycleDuration);

            for (int i = 0; i < count; i++)
            {
                Graphic wisp = steamWisps[i];
                if (wisp == null)
                    continue;

                ApplyWispSpriteIfNeeded(wisp);

                float phaseOffset = i / (float)count;
                float phase = Mathf.Repeat((_elapsed / safeCycle) + phaseOffset, 1f);

                // Gentle buoyant rise (0 -> +riseHeight)
                float riseProgress = Mathf.Lerp(phase, Mathf.SmoothStep(0f, 1f, phase), 0.25f);
                float yOffset = riseProgress * riseHeight;

                // Organic S-wave sway (+/- swayAmplitude)
                float waveAngle = (phase * Mathf.PI * 2f) + (i * 1.95f);
                float swayNormalized = (Mathf.Sin(waveAngle) * 0.80f) + (Mathf.Sin((waveAngle * 2f) + (i * 1.15f)) * 0.20f);
                float xOffset = swayNormalized * swayAmplitude;

                // Gentle tilt (+/- tiltAmplitude degrees) flowing with the S-curl
                float tiltDeg = Mathf.Cos(waveAngle) * tiltAmplitude;

                RectTransform rt = wisp.rectTransform;
                rt.anchoredPosition = _restPositions[i] + new Vector2(xOffset, yOffset);
                rt.localRotation = _restRotations[i] * Quaternion.Euler(0f, 0f, tiltDeg);

                // Smooth volumetric expansion as steam diffuses upward (0.65 -> 1.25)
                float scaleFactor = Mathf.Lerp(minScale, maxScale, phase);
                rt.localScale = _restScales[i] * scaleFactor;

                // Smooth bell-curve fade (0 -> peak -> 0) via sin(pi * progress)
                float alphaEnvelope = Mathf.Sin(phase * Mathf.PI);

                Color baseColor;
                if (_isPerfectBrew)
                {
                    float shimmer = 0.5f + 0.5f * Mathf.Sin((_elapsed * shimmerFrequency) + (i * 2.1f));
                    baseColor = Color.Lerp(perfectSteamColor, perfectShimmerColor, shimmer);
                }
                else
                {
                    baseColor = normalSteamColor;
                }

                baseColor.a *= alphaEnvelope;
                wisp.color = baseColor;
            }
        }
    }
}
