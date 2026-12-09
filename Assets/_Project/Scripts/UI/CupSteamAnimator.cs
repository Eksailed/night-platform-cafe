using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace NightPlatform.UI
{
    /// <summary>
    /// Animates 2-3 soft UI steam wisp Graphics rising gently above the cup.
    /// Hidden when the cup has no base or contains ice; warm ivory for normal hot drinks,
    /// shimmering golden-amber when brewed perfectly.
    /// </summary>
    public class CupSteamAnimator : MonoBehaviour
    {
        [Header("Steam Wisps (2-3 Graphic elements)")]
        [SerializeField] private Graphic[] steamWisps;

        [Header("Motion")]
        [SerializeField] private float riseHeight = 34f;
        [SerializeField] private float swayAmplitude = 5.5f;
        [SerializeField] private float cycleDuration = 2.4f;
        [SerializeField] private bool useUnscaledTime = false;

        [Header("Colors")]
        [SerializeField] private Color normalSteamColor = new Color(0.96f, 0.94f, 0.89f, 0.55f);
        [SerializeField] private Color perfectSteamColor = new Color(1.00f, 0.84f, 0.42f, 0.80f);
        [SerializeField] private Color perfectShimmerColor = new Color(1.00f, 0.96f, 0.74f, 0.92f);
        [SerializeField] private float shimmerFrequency = 4.6f;

        private Vector2[] _restPositions;
        private Vector3[] _restScales;
        private bool _initialized;

        private bool _isVisible;
        private bool _isPerfectBrew;
        private float _elapsed;

        public bool IsSteamVisible => _isVisible;
        public bool IsPerfectBrewStyle => _isPerfectBrew;

        private void Awake()
        {
            EnsureInitialized();
            ApplyVisibility();
        }

        public void Configure(Graphic[] wisps)
        {
            steamWisps = wisps;
            _initialized = false;
            EnsureInitialized();
            ApplyVisibility();
            if (_isVisible)
                UpdateWispsVisual();
        }

        public void SetCupState(bool hasBase, bool hasIce, bool isPerfectBrew)
        {
            EnsureInitialized();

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
            if (!_isVisible || !_initialized || steamWisps == null || steamWisps.Length == 0)
                return;

            float dt = useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
            if (dt <= 0f)
                return;

            _elapsed += dt;
            UpdateWispsVisual();
        }

        private void EnsureInitialized()
        {
            if (_initialized)
                return;

            if (steamWisps == null || steamWisps.Length == 0)
            {
                var found = new List<Graphic>(3);
                Graphic[] childGraphics = GetComponentsInChildren<Graphic>(true);
                for (int i = 0; i < childGraphics.Length && found.Count < 3; i++)
                {
                    if (childGraphics[i] != null && childGraphics[i].gameObject != gameObject)
                        found.Add(childGraphics[i]);
                }

                if (found.Count == 0)
                {
                    Graphic selfGraphic = GetComponent<Graphic>();
                    if (selfGraphic != null)
                        found.Add(selfGraphic);
                }

                steamWisps = found.ToArray();
            }

            int count = steamWisps != null ? steamWisps.Length : 0;
            _restPositions = new Vector2[count];
            _restScales = new Vector3[count];

            for (int i = 0; i < count; i++)
            {
                Graphic wisp = steamWisps[i];
                if (wisp == null)
                    continue;

                RectTransform rt = wisp.rectTransform;
                _restPositions[i] = rt.anchoredPosition;
                _restScales[i] = rt.localScale;
            }

            _initialized = true;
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

                float phaseOffset = i / (float)count;
                float phase = Mathf.Repeat((_elapsed / safeCycle) + phaseOffset, 1f);

                // Soft vertical rise with gentle horizontal drift
                float yOffset = phase * riseHeight;
                float xOffset = Mathf.Sin((phase * Mathf.PI * 2f) + (i * 1.75f)) * swayAmplitude;

                RectTransform rt = wisp.rectTransform;
                rt.anchoredPosition = _restPositions[i] + new Vector2(xOffset, yOffset);

                float scaleFactor = Mathf.Lerp(0.76f, 1.24f, phase);
                rt.localScale = _restScales[i] * scaleFactor;

                // Smooth bell alpha curve (0 -> peak -> 0)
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
