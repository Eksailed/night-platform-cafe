using System;
using System.Collections;
using System.Collections.Generic;
using NightPlatform.Core;
using NightPlatform.Data;
using NightPlatform.Economy;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace NightPlatform.Atmosphere
{
    public class NightAtmosphereView : MonoBehaviour
    {
        private sealed class FloatingGlyph
        {
            public GameObject Root;
            public RectTransform Rect;
            public Text Label;
            public CanvasGroup CanvasGroup;
            public Vector2 StartPos;
            public float Delay;
            public float Elapsed;
            public float Lifetime;
            public float RiseDistance;
            public float SwayAmplitude;
            public float SwayFrequency;
            public float SwayPhase;
            public float TiltAmplitude;
            public float BaseScale;
        }

        private sealed class TableCandleZone
        {
            public Graphic TableGraphic;
            public Color BaseColor;
            public Image CandleHalo;
            public float PhaseOffset;
        }

        [Header("2D URP Lighting")]
        [SerializeField] private Light2D globalNightLight;
        [SerializeField] private Light2D counterWarmLamp;
        [SerializeField] private Light2D fairyLightsLight;
        [SerializeField] private Light2D trainHeadlight;

        [Header("Weather FX")]
        [SerializeField] private ParticleSystem rainParticles;
        [SerializeField] private ParticleSystem snowParticles;
        [SerializeField] private GameObject fogOverlayVisual;
        [SerializeField] private Image windowTintOverlay;

        [Header("Background Visuals")]
        [SerializeField] private Image windowBackgroundImage;
        [SerializeField] private Image counterBackgroundImage;
        [SerializeField] private AnimatedStationWindowView animatedWindow;

        [Header("Visible Decor Slots")]
        [SerializeField] private GameObject fairyLightsVisual;
        [SerializeField] private GameObject plantsVisual;
        [SerializeField] private GameObject neonSignVisual;
        [SerializeField] private GameObject curtainsVisual;
        [SerializeField] private GameObject curtainsRightVisual;
        [SerializeField] private GameObject vinylPlayerVisual;
        [SerializeField] private RectTransform vinylDiscTransform;

        [Header("Equipment & Extended Cafe Decor")]
        [SerializeField] private GameObject grinderMk2Visual;
        [SerializeField] private GameObject steamerMk2Visual;
        [SerializeField] private GameObject pastryCaseVisual;
        [SerializeField] private GameObject barStoolsVisual;
        [SerializeField] private GameObject cafeTablesVisual;
        [SerializeField] private GameObject bookshelfVisual;
        [SerializeField] private GameObject heaterLampVisual;
        [SerializeField] private GameObject chalkboardMenuVisual;

        [Header("Animated Prop Glows")]
        [SerializeField] private Graphic neonSignGraphic;
        [SerializeField] private Graphic fairyLightsGraphic;
        [SerializeField] private Graphic heaterGlowGraphic;

        [Header("Interactive Station Cat (Story Reward)")]
        [SerializeField] private GameObject stationCatRoot;
        [SerializeField] private Button petCatButton;
        [SerializeField] private GameObject catReactionBubble;
        [SerializeField] private Text catReactionText;

        [Header("Train Sweep Tuning")]
        [SerializeField] private float trainSweepDuration = 2.6f;
        [SerializeField] private float trainStartX = -11f;
        [SerializeField] private float trainEndX = 11f;
        [SerializeField] private float trainY = 2.2f;

        [Header("Prop Animation Tuning")]
        [SerializeField] private float vinylSpinDegreesPerSecond = 48f;
        [SerializeField] private float vinylNoteInterval = 1.9f;
        [SerializeField] private float vinylNoteRiseDistance = 55f;
        [SerializeField] private float curtainAmbientSwayDegrees = 0.6f;
        [SerializeField] private float curtainTrainDraftSwayDegrees = 2.2f;
        [SerializeField] private float curtainDraftDuration = 3.8f;
        [SerializeField] private float catBreathFrequency = 0.55f;
        [SerializeField] private float catBreathScaleYAmplitude = 0.035f;
        [SerializeField] private float catPetBouncePeak = 0.12f;

        private Coroutine _trainSweepRoutine;
        private Coroutine _catBubbleRoutine;
        private float _lampBaseIntensity = 1.15f;
        private float _fairyLightBaseIntensity = 0.85f;

        private Color _neonBaseColor = Color.white;
        private Color _fairyGraphicBaseColor = Color.white;
        private Color _heaterGlowBaseColor = Color.white;
        private bool _glowBaseColorsCaptured;

        // Vinyl floating notes & cat hearts shared glyph pool
        private readonly List<FloatingGlyph> _activeGlyphs = new List<FloatingGlyph>();
        private readonly Queue<FloatingGlyph> _pooledGlyphs = new Queue<FloatingGlyph>();
        private Font _cachedFont;
        private float _vinylNoteCooldown = 0.55f;
        private int _vinylNoteToggle;

        // Dining table candlelight flicker
        private readonly List<TableCandleZone> _tableCandleZones = new List<TableCandleZone>();
        private bool _tableCandlesInitialized;
        private Texture2D _candleHaloTexture;
        private Sprite _candleHaloSprite;

        // Velvet curtain breeze sway & train draft
        private RectTransform _curtainLeftRect;
        private RectTransform _curtainRightRect;
        private Quaternion _curtainLeftBaseRot = Quaternion.identity;
        private Quaternion _curtainRightBaseRot = Quaternion.identity;
        private bool _curtainsInitialized;
        private float _curtainSwayPhase;
        private float _curtainDraftElapsed = 999f;

        // Station cat breathing & pet bounce
        private RectTransform _catRect;
        private Vector3 _catBaseScale = Vector3.one;
        private bool _catTransformInitialized;
        private bool _catBounceActive;
        private float _catBounceElapsed;

        private static readonly Color DeepNightGlobal = new Color(0.24f, 0.30f, 0.52f, 1f);
        private static readonly Color PreDawnGlobal = new Color(0.58f, 0.56f, 0.72f, 1f);
        private static readonly Color EdisonWarmGold = new Color(1.00f, 0.93f, 0.72f, 1f);
        private static readonly Color CandleTintWarm = new Color(1.00f, 0.95f, 0.84f, 1f);
        private static readonly Color CandleHaloColor = new Color(1.00f, 0.76f, 0.32f, 1f);
        private static readonly Color GlyphOutlineColor = new Color(0.14f, 0.08f, 0.05f, 0.85f);

        private static readonly Color VinylNoteGoldA = new Color(1.00f, 0.85f, 0.42f, 1f);
        private static readonly Color VinylNoteGoldB = new Color(0.98f, 0.72f, 0.30f, 1f);
        private static readonly Color[] CatHeartColors =
        {
            new Color(0.95f, 0.34f, 0.38f, 1f),
            new Color(0.98f, 0.56f, 0.42f, 1f),
            new Color(1.00f, 0.76f, 0.38f, 1f)
        };

        public event Action OnCatPetted;

        private void Awake()
        {
            if (counterWarmLamp != null)
                _lampBaseIntensity = counterWarmLamp.intensity;
            if (fairyLightsLight != null)
                _fairyLightBaseIntensity = fairyLightsLight.intensity;

            CaptureGlowBaseColors();
            InitializeCurtainsIfNeeded();
            InitializeCatTransformIfNeeded();
            InitializeTableCandlesIfNeeded();

            if (petCatButton != null)
                petCatButton.onClick.AddListener(PetCat);

            if (catReactionBubble != null)
                catReactionBubble.SetActive(false);

            if (trainHeadlight != null)
                trainHeadlight.intensity = 0f;
        }

        private void OnDestroy()
        {
            if (_candleHaloSprite != null)
            {
                Destroy(_candleHaloSprite);
                _candleHaloSprite = null;
            }

            if (_candleHaloTexture != null)
            {
                Destroy(_candleHaloTexture);
                _candleHaloTexture = null;
            }
        }

        private void Update()
        {
            float now = Time.time;
            float dt = Time.deltaTime;
            float unscaledDt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);

            // Subtle cozy warm lamp flicker
            if (counterWarmLamp != null)
            {
                float wave = Mathf.Sin(now * 2.1f) * 0.03f + Mathf.Sin(now * 5.3f) * 0.015f;
                counterWarmLamp.intensity = Mathf.Max(0.4f, _lampBaseIntensity + wave);
            }

            // Gentle twinkling on 2D fairy lights if active
            if (fairyLightsLight != null && fairyLightsLight.enabled)
            {
                float twinkle = Mathf.Sin(now * 2.7f) * 0.045f + Mathf.Sin(now * 4.4f + 0.9f) * 0.025f;
                fairyLightsLight.intensity = Mathf.Max(0.25f, _fairyLightBaseIntensity + twinkle);
            }

            // Continuous cozy vinyl record spin & floating golden notes when turntable is active
            bool vinylActive = vinylPlayerVisual != null
                ? vinylPlayerVisual.activeInHierarchy
                : (vinylDiscTransform != null && vinylDiscTransform.gameObject.activeInHierarchy);

            if (vinylDiscTransform != null && vinylActive)
                vinylDiscTransform.Rotate(0f, 0f, -vinylSpinDegreesPerSecond * dt);

            UpdateVinylMusicNotes(vinylActive, unscaledDt);

            // Subtle warm breathing & glow pulses on active illuminated cafe props
            if (_glowBaseColorsCaptured)
            {
                if (neonSignGraphic != null && neonSignGraphic.gameObject.activeInHierarchy)
                {
                    float pulse = 0.91f + 0.07f * Mathf.Sin(now * 1.9f) + 0.02f * Mathf.Sin(now * 13.7f);
                    ApplyGlowPulse(neonSignGraphic, _neonBaseColor, pulse);
                }

                if (fairyLightsGraphic != null && fairyLightsGraphic.gameObject.activeInHierarchy)
                {
                    // Cozy Edison golden breathing shimmer
                    float slowBreath = 0.5f + 0.5f * Mathf.Sin(now * 1.75f);
                    float shimmer = 0.83f
                        + 0.115f * slowBreath
                        + 0.038f * Mathf.Sin(now * 3.7f + 0.6f)
                        + 0.017f * Mathf.Sin(now * 7.1f);
                    Color warmTinted = Color.Lerp(_fairyGraphicBaseColor, EdisonWarmGold, slowBreath * 0.24f);
                    warmTinted.a = Mathf.Clamp01(_fairyGraphicBaseColor.a * shimmer);
                    fairyLightsGraphic.color = warmTinted;
                }

                if (heaterGlowGraphic != null && heaterGlowGraphic.gameObject.activeInHierarchy)
                {
                    float warmth = 0.80f + 0.16f * (0.5f + 0.5f * Mathf.Sin(now * 1.35f)) + 0.04f * Mathf.Sin(now * 3.8f);
                    ApplyGlowPulse(heaterGlowGraphic, _heaterGlowBaseColor, warmth);
                }
            }

            // Dining table warm organic dual-sine candlelight flicker
            UpdateDiningTableCandles(now);

            // Velvet curtain breeze sway & train-pass express draft
            UpdateCurtainSway(unscaledDt);

            // Station Cat Рыжик cozy sleeping/breathing idle & happy pet bounce
            UpdateStationCatMotion(now, unscaledDt);

            // Animate floating music notes & cat pet hearts
            UpdateFloatingGlyphs(unscaledDt);
        }

        public void SetWeather(WeatherType weather)
        {
            ToggleParticleSystem(rainParticles, weather == WeatherType.Rain);
            ToggleParticleSystem(snowParticles, weather == WeatherType.Snowstorm);

            if (fogOverlayVisual != null)
                fogOverlayVisual.SetActive(weather == WeatherType.Fog);

            if (windowTintOverlay != null)
            {
                switch (weather)
                {
                    case WeatherType.Clear:
                        windowTintOverlay.color = new Color(0.06f, 0.10f, 0.22f, 0.18f);
                        break;
                    case WeatherType.Rain:
                        windowTintOverlay.color = new Color(0.08f, 0.14f, 0.24f, 0.30f);
                        break;
                    case WeatherType.Fog:
                        windowTintOverlay.color = new Color(0.45f, 0.50f, 0.58f, 0.28f);
                        break;
                    case WeatherType.Snowstorm:
                        windowTintOverlay.color = new Color(0.55f, 0.65f, 0.80f, 0.24f);
                        break;
                }
            }

            if (animatedWindow != null)
                animatedWindow.SetWeather(weather);
        }

        public void SetNightProgress(float normalizedProgress)
        {
            float clamped = Mathf.Clamp01(normalizedProgress);
            if (animatedWindow != null)
                animatedWindow.SetNightProgress(clamped);

            if (globalNightLight == null) return;
            // Stay deep night until 75% (around 03:15), then soften subtly toward dawn at 05:00
            float dawnT = Mathf.InverseLerp(0.75f, 1.0f, clamped);
            globalNightLight.color = Color.Lerp(DeepNightGlobal, PreDawnGlobal, dawnT);
            globalNightLight.intensity = Mathf.Lerp(0.38f, 0.65f, dawnT);
        }

        public void TriggerTrainPass(int trainIndex)
        {
            // Passing express sends a gentle draft through the cafe curtains
            _curtainDraftElapsed = 0f;

            if (animatedWindow != null)
                animatedWindow.TriggerTrainPass(trainIndex);

            if (trainHeadlight == null) return;
            if (_trainSweepRoutine != null)
                StopCoroutine(_trainSweepRoutine);
            _trainSweepRoutine = StartCoroutine(TrainSweepCoroutine());
        }

        public void NotifyGuestApproaching()
        {
            if (animatedWindow != null)
                animatedWindow.NotifyGuestApproaching();
        }

        public void RefreshDecor(ShopService shopService)
        {
            SyncDecorUpgrades(shopService, null);
        }

        public void SyncDecorUpgrades(ShopService shopService, SaveData saveData = null)
        {
            if (shopService == null && saveData == null) return;

            bool hasFairy = IsUpgradeOwned(shopService, saveData, "decor_fairy_lights");
            SetActiveSafe(fairyLightsVisual, hasFairy);
            if (fairyLightsLight != null) fairyLightsLight.enabled = hasFairy;

            SetActiveSafe(plantsVisual, IsUpgradeOwned(shopService, saveData, "decor_plants"));
            SetActiveSafe(neonSignVisual, IsUpgradeOwned(shopService, saveData, "decor_neon_sign"));

            bool hasCurtains = IsUpgradeOwned(shopService, saveData, "decor_curtains");
            SetActiveSafe(curtainsVisual, hasCurtains);
            SetActiveSafe(curtainsRightVisual, hasCurtains);

            SetActiveSafe(vinylPlayerVisual, IsUpgradeOwned(shopService, saveData, "equip_vinyl_player"));
            SetActiveSafe(grinderMk2Visual, IsUpgradeOwned(shopService, saveData, "equip_grinder_mk2"));
            SetActiveSafe(steamerMk2Visual, IsUpgradeOwned(shopService, saveData, "equip_steamer_mk2"));

            bool hasPastryCase = IsUpgradeOwned(shopService, saveData, "equip_pastry_case")
                || (shopService != null && shopService.IsPastryUnlocked);
            SetActiveSafe(pastryCaseVisual, hasPastryCase);

            SetActiveSafe(barStoolsVisual, IsUpgradeOwned(shopService, saveData, "decor_bar_stools"));
            SetActiveSafe(cafeTablesVisual, IsUpgradeOwned(shopService, saveData, "decor_cafe_tables"));
            SetActiveSafe(bookshelfVisual, IsUpgradeOwned(shopService, saveData, "decor_bookshelf"));
            SetActiveSafe(heaterLampVisual, IsUpgradeOwned(shopService, saveData, "decor_heater_lamp"));
            SetActiveSafe(chalkboardMenuVisual, IsUpgradeOwned(shopService, saveData, "decor_chalkboard_menu"));

            bool hasCat = HasStoryReward(shopService, saveData, "reward_station_cat");
            SetActiveSafe(stationCatRoot, hasCat);
        }

        public void PetCat()
        {
            OnCatPetted?.Invoke();

            InitializeCatTransformIfNeeded();
            _catBounceActive = true;
            _catBounceElapsed = 0f;

            if (stationCatRoot != null && stationCatRoot.activeInHierarchy)
            {
                RectTransform catRt = stationCatRoot.transform as RectTransform;
                if (catRt != null)
                    SpawnCatPetHearts(catRt);
            }

            if (catReactionBubble != null)
            {
                if (_catBubbleRoutine != null)
                    StopCoroutine(_catBubbleRoutine);
                _catBubbleRoutine = StartCoroutine(ShowCatPurrBubble());
            }
        }

        private void UpdateVinylMusicNotes(bool vinylActive, float dt)
        {
            if (!vinylActive || vinylPlayerVisual == null)
            {
                _vinylNoteCooldown = Mathf.Min(_vinylNoteCooldown, 0.6f);
                return;
            }

            if (dt <= 0f)
                return;

            _vinylNoteCooldown -= dt;
            if (_vinylNoteCooldown > 0f)
                return;

            float baseInterval = Mathf.Max(0.45f, vinylNoteInterval);
            _vinylNoteCooldown = baseInterval + UnityEngine.Random.Range(-0.22f, 0.22f);

            RectTransform vinylRt = vinylPlayerVisual.transform as RectTransform;
            if (vinylRt == null)
                return;

            EnsureFontLoaded();

            _vinylNoteToggle = (_vinylNoteToggle + 1) & 1;
            string noteGlyph = _vinylNoteToggle == 0 ? "♪" : "♫";
            Color noteColor = _vinylNoteToggle == 0 ? VinylNoteGoldA : VinylNoteGoldB;

            FloatingGlyph note = AcquireGlyph(vinylRt);
            note.Label.text = noteGlyph;
            note.Label.color = noteColor;
            note.Label.fontSize = _vinylNoteToggle == 0 ? 22 : 24;

            note.StartPos = new Vector2(UnityEngine.Random.Range(-14f, 14f), UnityEngine.Random.Range(-2f, 6f));
            note.Delay = 0f;
            note.Elapsed = 0f;
            note.Lifetime = UnityEngine.Random.Range(2.15f, 2.65f);
            note.RiseDistance = Mathf.Max(20f, vinylNoteRiseDistance) + UnityEngine.Random.Range(-4f, 6f);
            note.SwayAmplitude = UnityEngine.Random.Range(9f, 14f);
            note.SwayFrequency = UnityEngine.Random.Range(1.8f, 2.6f);
            note.SwayPhase = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
            note.TiltAmplitude = UnityEngine.Random.Range(7f, 12f);
            note.BaseScale = UnityEngine.Random.Range(0.90f, 1.08f);

            note.Rect.anchorMin = new Vector2(0.42f, 0.88f);
            note.Rect.anchorMax = new Vector2(0.42f, 0.88f);
            note.Rect.pivot = new Vector2(0.5f, 0.5f);
            note.Rect.anchoredPosition = note.StartPos;
            note.Rect.localScale = Vector3.one * 0.65f;
            note.Rect.localRotation = Quaternion.identity;
            note.CanvasGroup.alpha = 0f;
            note.Root.transform.SetAsLastSibling();
            note.Root.SetActive(true);

            _activeGlyphs.Add(note);
        }

        private void SpawnCatPetHearts(RectTransform catContainer)
        {
            if (catContainer == null)
                return;

            EnsureFontLoaded();

            const int heartCount = 3;
            for (int i = 0; i < heartCount; i++)
            {
                FloatingGlyph heart = AcquireGlyph(catContainer);
                heart.Label.text = "♥";
                heart.Label.color = CatHeartColors[i % CatHeartColors.Length];
                heart.Label.fontSize = i == 1 ? 24 : 20;

                float spreadX = (i - 1) * 18f + UnityEngine.Random.Range(-4f, 4f);
                heart.StartPos = new Vector2(spreadX, UnityEngine.Random.Range(2f, 10f));
                heart.Delay = i * 0.11f;
                heart.Elapsed = 0f;
                heart.Lifetime = UnityEngine.Random.Range(1.15f, 1.42f);
                heart.RiseDistance = UnityEngine.Random.Range(52f, 68f);
                heart.SwayAmplitude = UnityEngine.Random.Range(6f, 11f);
                heart.SwayFrequency = UnityEngine.Random.Range(2.1f, 3.0f);
                heart.SwayPhase = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                heart.TiltAmplitude = UnityEngine.Random.Range(6f, 11f);
                heart.BaseScale = i == 1 ? 1.08f : 0.94f;

                heart.Rect.anchorMin = new Vector2(0.5f, 0.96f);
                heart.Rect.anchorMax = new Vector2(0.5f, 0.96f);
                heart.Rect.pivot = new Vector2(0.5f, 0.5f);
                heart.Rect.anchoredPosition = heart.StartPos;
                heart.Rect.localScale = Vector3.one * 0.5f;
                heart.Rect.localRotation = Quaternion.identity;
                heart.CanvasGroup.alpha = 0f;
                heart.Root.transform.SetAsLastSibling();
                heart.Root.SetActive(true);

                _activeGlyphs.Add(heart);
            }
        }

        private void UpdateFloatingGlyphs(float dt)
        {
            if (_activeGlyphs.Count == 0 || dt <= 0f)
                return;

            for (int i = _activeGlyphs.Count - 1; i >= 0; i--)
            {
                FloatingGlyph g = _activeGlyphs[i];
                if (g == null || g.Root == null)
                {
                    _activeGlyphs.RemoveAt(i);
                    continue;
                }

                if (g.Delay > 0f)
                {
                    g.Delay -= dt;
                    continue;
                }

                g.Elapsed += dt;
                float t = Mathf.Clamp01(g.Elapsed / Mathf.Max(0.2f, g.Lifetime));
                float inv = 1f - t;
                float easeOutQuad = 1f - inv * inv;

                float x = g.StartPos.x + Mathf.Sin(g.Elapsed * g.SwayFrequency + g.SwayPhase) * g.SwayAmplitude * Mathf.Clamp01(t * 1.4f);
                float y = g.StartPos.y + g.RiseDistance * easeOutQuad;
                g.Rect.anchoredPosition = new Vector2(x, y);

                float tilt = Mathf.Sin(g.Elapsed * g.SwayFrequency * 0.85f + g.SwayPhase) * g.TiltAmplitude;
                g.Rect.localRotation = Quaternion.Euler(0f, 0f, tilt);

                float scaleCurve = t < 0.22f
                    ? Mathf.Lerp(0.62f, 1.08f, t / 0.22f)
                    : Mathf.Lerp(1.08f, 0.86f, (t - 0.22f) / 0.78f);
                float scale = scaleCurve * g.BaseScale;
                g.Rect.localScale = new Vector3(scale, scale, 1f);

                float alpha;
                if (t < 0.18f)
                {
                    alpha = t / 0.18f;
                }
                else if (t < 0.56f)
                {
                    alpha = 1f;
                }
                else
                {
                    float fadeInv = 1f - Mathf.Clamp01((t - 0.56f) / 0.44f);
                    alpha = fadeInv * fadeInv;
                }
                g.CanvasGroup.alpha = alpha;

                if (t >= 1f)
                {
                    _activeGlyphs.RemoveAt(i);
                    RecycleGlyph(g);
                }
            }
        }

        private FloatingGlyph AcquireGlyph(RectTransform container)
        {
            while (_pooledGlyphs.Count > 0)
            {
                FloatingGlyph pooled = _pooledGlyphs.Dequeue();
                if (pooled != null && pooled.Root != null)
                {
                    if (pooled.Rect.parent != container)
                        pooled.Rect.SetParent(container, false);
                    return pooled;
                }
            }

            var go = new GameObject("AtmosphereFloatingGlyph", typeof(RectTransform), typeof(CanvasGroup), typeof(Text), typeof(Outline));
            go.transform.SetParent(container, false);

            var rect = go.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(44f, 44f);

            var group = go.GetComponent<CanvasGroup>();
            group.interactable = false;
            group.blocksRaycasts = false;

            var label = go.GetComponent<Text>();
            label.font = _cachedFont;
            label.fontSize = 22;
            label.fontStyle = FontStyle.Bold;
            label.alignment = TextAnchor.MiddleCenter;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.raycastTarget = false;

            var outline = go.GetComponent<Outline>();
            outline.effectColor = GlyphOutlineColor;
            outline.effectDistance = new Vector2(1.1f, -1.1f);

            go.SetActive(false);

            return new FloatingGlyph
            {
                Root = go,
                Rect = rect,
                Label = label,
                CanvasGroup = group
            };
        }

        private void RecycleGlyph(FloatingGlyph glyph)
        {
            if (glyph == null || glyph.Root == null)
                return;

            glyph.Root.SetActive(false);
            if (_pooledGlyphs.Count < 16)
                _pooledGlyphs.Enqueue(glyph);
            else
                Destroy(glyph.Root);
        }

        private void EnsureFontLoaded()
        {
            if (_cachedFont == null)
                _cachedFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        private void InitializeTableCandlesIfNeeded()
        {
            if (_tableCandlesInitialized || cafeTablesVisual == null)
                return;

            _tableCandlesInitialized = true;
            _tableCandleZones.Clear();

            Graphic[] graphics = cafeTablesVisual.GetComponentsInChildren<Graphic>(true);
            if (graphics == null || graphics.Length == 0)
                return;

            Sprite haloSprite = GetOrCreateCandleHaloSprite();
            for (int i = 0; i < graphics.Length; i++)
            {
                Graphic g = graphics[i];
                if (g == null || g.name == "CandleGlowHalo")
                    continue;

                Image haloImg = null;
                if (haloSprite != null)
                {
                    var haloGo = new GameObject("CandleGlowHalo", typeof(RectTransform), typeof(Image));
                    haloGo.transform.SetParent(g.transform, false);
                    var haloRt = haloGo.GetComponent<RectTransform>();
                    haloRt.anchorMin = new Vector2(0.36f, 0.44f);
                    haloRt.anchorMax = new Vector2(0.64f, 0.72f);
                    haloRt.offsetMin = Vector2.zero;
                    haloRt.offsetMax = Vector2.zero;

                    haloImg = haloGo.GetComponent<Image>();
                    haloImg.sprite = haloSprite;
                    haloImg.preserveAspect = true;
                    haloImg.raycastTarget = false;
                    haloImg.color = new Color(CandleHaloColor.r, CandleHaloColor.g, CandleHaloColor.b, 0.22f);
                }

                _tableCandleZones.Add(new TableCandleZone
                {
                    TableGraphic = g,
                    BaseColor = g.color,
                    CandleHalo = haloImg,
                    PhaseOffset = i * 2.37f
                });
            }
        }

        private void UpdateDiningTableCandles(float now)
        {
            if (cafeTablesVisual == null || !cafeTablesVisual.activeInHierarchy)
                return;

            if (!_tableCandlesInitialized)
                InitializeTableCandlesIfNeeded();

            for (int i = 0; i < _tableCandleZones.Count; i++)
            {
                TableCandleZone zone = _tableCandleZones[i];
                if (zone.TableGraphic == null)
                    continue;

                // Gentle organic dual-sine flame flicker
                float flame = 0.5f
                    + 0.30f * Mathf.Sin(now * 3.9f + zone.PhaseOffset)
                    + 0.20f * Mathf.Sin(now * 8.7f + zone.PhaseOffset * 1.63f);
                flame = Mathf.Clamp01(flame);

                float brightness = 0.955f + 0.055f * flame;
                Color baseCol = zone.BaseColor;
                Color warmTarget = new Color(
                    Mathf.Clamp01(baseCol.r * CandleTintWarm.r),
                    Mathf.Clamp01(baseCol.g * CandleTintWarm.g),
                    Mathf.Clamp01(baseCol.b * CandleTintWarm.b),
                    baseCol.a);
                Color lit = Color.Lerp(baseCol, warmTarget, 0.20f + 0.25f * flame);
                zone.TableGraphic.color = new Color(
                    Mathf.Clamp01(lit.r * brightness),
                    Mathf.Clamp01(lit.g * brightness),
                    Mathf.Clamp01(lit.b * brightness),
                    baseCol.a);

                if (zone.CandleHalo != null)
                {
                    float haloAlpha = 0.14f + 0.20f * flame;
                    zone.CandleHalo.color = new Color(CandleHaloColor.r, CandleHaloColor.g, CandleHaloColor.b, haloAlpha);
                    float haloScale = 0.93f + 0.14f * flame;
                    zone.CandleHalo.rectTransform.localScale = new Vector3(haloScale, haloScale, 1f);
                }
            }
        }

        private Sprite GetOrCreateCandleHaloSprite()
        {
            if (_candleHaloSprite != null)
                return _candleHaloSprite;

            const int size = 32;
            _candleHaloTexture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float falloff = Mathf.Clamp01(1f - dist);
                    float alpha = falloff * falloff;
                    _candleHaloTexture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }

            _candleHaloTexture.Apply(false, true);
            _candleHaloSprite = Sprite.Create(
                _candleHaloTexture,
                new Rect(0f, 0f, size, size),
                new Vector2(0.5f, 0.5f),
                100f);
            return _candleHaloSprite;
        }

        private void InitializeCurtainsIfNeeded()
        {
            if (_curtainsInitialized)
                return;

            _curtainsInitialized = true;

            if (curtainsVisual != null)
            {
                _curtainLeftRect = curtainsVisual.transform as RectTransform;
                if (_curtainLeftRect != null)
                {
                    RepivotWithoutMoving(_curtainLeftRect, new Vector2(0f, 1f));
                    _curtainLeftBaseRot = _curtainLeftRect.localRotation;
                }
            }

            if (curtainsRightVisual != null)
            {
                _curtainRightRect = curtainsRightVisual.transform as RectTransform;
                if (_curtainRightRect != null)
                {
                    RepivotWithoutMoving(_curtainRightRect, new Vector2(1f, 1f));
                    _curtainRightBaseRot = _curtainRightRect.localRotation;
                }
            }
        }

        private void UpdateCurtainSway(float dt)
        {
            if (dt <= 0f)
                return;

            bool leftActive = curtainsVisual != null && curtainsVisual.activeInHierarchy;
            bool rightActive = curtainsRightVisual != null && curtainsRightVisual.activeInHierarchy;
            if (!leftActive && !rightActive)
                return;

            if (!_curtainsInitialized)
                InitializeCurtainsIfNeeded();

            float draftDuration = Mathf.Max(0.8f, curtainDraftDuration);
            float draftFactor = 0f;
            if (_curtainDraftElapsed < draftDuration)
            {
                _curtainDraftElapsed += dt;
                float u = Mathf.Clamp01(_curtainDraftElapsed / draftDuration);
                // Quick soft gust as express passes, then gentle cozy settle
                if (u < 0.14f)
                {
                    draftFactor = u / 0.14f;
                }
                else
                {
                    float decayT = (u - 0.14f) / 0.86f;
                    float inv = 1f - decayT;
                    draftFactor = inv * inv;
                }
            }

            float angularSpeed = Mathf.Lerp(2.3f, 5.6f, draftFactor);
            _curtainSwayPhase += dt * angularSpeed;
            float maxAngle = Mathf.Lerp(curtainAmbientSwayDegrees, curtainTrainDraftSwayDegrees, draftFactor);

            if (leftActive && _curtainLeftRect != null)
            {
                float angleLeft = Mathf.Sin(_curtainSwayPhase) * maxAngle;
                _curtainLeftRect.localRotation = _curtainLeftBaseRot * Quaternion.Euler(0f, 0f, angleLeft);
            }

            if (rightActive && _curtainRightRect != null)
            {
                float angleRight = Mathf.Sin(_curtainSwayPhase + 0.65f) * maxAngle;
                _curtainRightRect.localRotation = _curtainRightBaseRot * Quaternion.Euler(0f, 0f, angleRight);
            }
        }

        private void InitializeCatTransformIfNeeded()
        {
            if (_catTransformInitialized || stationCatRoot == null)
                return;

            _catTransformInitialized = true;
            _catRect = stationCatRoot.transform as RectTransform;
            if (_catRect != null)
            {
                RepivotWithoutMoving(_catRect, new Vector2(0.5f, 0f));
                _catBaseScale = _catRect.localScale.sqrMagnitude > 0.0001f ? _catRect.localScale : Vector3.one;
            }
        }

        private void UpdateStationCatMotion(float now, float dt)
        {
            if (stationCatRoot == null || !stationCatRoot.activeInHierarchy)
                return;

            if (!_catTransformInitialized)
                InitializeCatTransformIfNeeded();

            if (_catRect == null)
                return;

            // Cozy sleeping/breathing scale wave (scale.y 1.00 .. 1.035 at 0.55 Hz)
            float breath01 = 0.5f + 0.5f * Mathf.Sin(now * Mathf.Max(0.1f, catBreathFrequency) * Mathf.PI * 2f);
            float scaleY = 1f + breath01 * catBreathScaleYAmplitude;
            float scaleX = 1f - breath01 * (catBreathScaleYAmplitude * 0.32f);

            // Cute happy spring pop (1.12x) when petted
            if (_catBounceActive && dt > 0f)
            {
                const float bounceDuration = 0.48f;
                _catBounceElapsed += dt;
                float t = Mathf.Clamp01(_catBounceElapsed / bounceDuration);

                float springWave = Mathf.Sin(t * Mathf.PI * 2.5f) * Mathf.Exp(-3.8f * t);
                float popY = springWave * (catPetBouncePeak * 1.18f);
                float popX = -springWave * (catPetBouncePeak * 0.45f) + Mathf.Sin(t * Mathf.PI) * (catPetBouncePeak * 0.35f);

                scaleY *= 1f + popY;
                scaleX *= 1f + popX;

                if (t >= 1f)
                    _catBounceActive = false;
            }

            _catRect.localScale = new Vector3(
                _catBaseScale.x * scaleX,
                _catBaseScale.y * scaleY,
                _catBaseScale.z);
        }

        private static void RepivotWithoutMoving(RectTransform rt, Vector2 newPivot)
        {
            if (rt == null || rt.pivot == newPivot)
                return;

            Vector2 oldOffsetMin = rt.offsetMin;
            Vector2 oldOffsetMax = rt.offsetMax;
            rt.pivot = newPivot;
            rt.offsetMin = oldOffsetMin;
            rt.offsetMax = oldOffsetMax;
        }

        private void CaptureGlowBaseColors()
        {
            if (neonSignGraphic != null) _neonBaseColor = neonSignGraphic.color;
            if (fairyLightsGraphic != null) _fairyGraphicBaseColor = fairyLightsGraphic.color;
            if (heaterGlowGraphic != null) _heaterGlowBaseColor = heaterGlowGraphic.color;
            _glowBaseColorsCaptured = true;
        }

        private static void ApplyGlowPulse(Graphic graphic, Color baseColor, float factor)
        {
            Color c = baseColor;
            c.a = Mathf.Clamp01(baseColor.a * factor);
            graphic.color = c;
        }

        private static void SetActiveSafe(GameObject go, bool active)
        {
            if (go != null && go.activeSelf != active)
                go.SetActive(active);
        }

        private static bool IsUpgradeOwned(ShopService shopService, SaveData saveData, string upgradeId)
        {
            if (shopService != null)
                return shopService.IsUpgradeOwned(upgradeId);

            return saveData != null
                && saveData.unlockedUpgradeIds != null
                && saveData.unlockedUpgradeIds.Contains(upgradeId);
        }

        private static bool HasStoryReward(ShopService shopService, SaveData saveData, string rewardId)
        {
            if (shopService != null)
                return shopService.HasStoryReward(rewardId);

            return saveData != null
                && saveData.storyRewardIds != null
                && saveData.storyRewardIds.Contains(rewardId);
        }

        private IEnumerator TrainSweepCoroutine()
        {
            float elapsed = 0f;
            Transform t = trainHeadlight.transform;
            while (elapsed < trainSweepDuration)
            {
                elapsed += Time.deltaTime;
                float u = Mathf.Clamp01(elapsed / trainSweepDuration);
                float x = Mathf.Lerp(trainStartX, trainEndX, u);
                t.position = new Vector3(x, trainY, 0f);
                // Smooth bell curve intensity across the window
                trainHeadlight.intensity = Mathf.Sin(u * Mathf.PI) * 2.4f;
                yield return null;
            }

            trainHeadlight.intensity = 0f;
            _trainSweepRoutine = null;
        }

        private IEnumerator ShowCatPurrBubble()
        {
            catReactionBubble.SetActive(true);
            if (catReactionText != null)
                catReactionText.text = "Мур-р-р ♥";

            yield return new WaitForSeconds(1.8f);
            catReactionBubble.SetActive(false);
            _catBubbleRoutine = null;
        }

        private static void ToggleParticleSystem(ParticleSystem ps, bool active)
        {
            if (ps == null) return;
            if (active)
            {
                if (!ps.isPlaying) ps.Play();
            }
            else
            {
                if (ps.isPlaying) ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
        }
    }
}
