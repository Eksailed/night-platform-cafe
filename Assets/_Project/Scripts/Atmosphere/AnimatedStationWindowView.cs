using System;
using System.Collections;
using NightPlatform.Data;
using UnityEngine;
using UnityEngine.UI;

namespace NightPlatform.Atmosphere
{
    /// <summary>
    /// Drives the live animated station exterior visible behind the arched café window frame:
    /// sky & dawn progression, celestial arc, golden dawn sunbeams, twinkling stars, parallax clouds,
    /// passing/stopping vintage express train with subtle café frame micro-rumble,
    /// strolling platform pedestrians (with rain umbrellas), and UI-space rain/snow/mist layers.
    /// All serialized layer references are optional and gracefully null-safe.
    /// </summary>
    public class AnimatedStationWindowView : MonoBehaviour
    {
        [Header("Sky & Dawn Progression")]
        [SerializeField] private Image skyGradientImage;
        [SerializeField] private RectTransform moonOrSunRect;
        [SerializeField] private Image moonOrSunImage;
        [SerializeField] private Sprite moonSprite;
        [SerializeField] private Sprite sunSprite;
        [SerializeField] private Image sunbeamOverlay;
        [SerializeField] private RectTransform[] starDots;
        [SerializeField] private RectTransform[] cloudLayers;

        [Header("Express Train & Rumble")]
        [SerializeField] private RectTransform trainRect;
        [SerializeField] private Image trainHeadlightBeam;
        [SerializeField] private RectTransform cafeFrameShakeTarget;
        [SerializeField] private float trainOffscreenLeftX = -1400f;
        [SerializeField] private float trainStopX = 160f;
        [SerializeField] private float trainOffscreenRightX = 1500f;
        [SerializeField] private float trainStopPauseSeconds = 2.2f;
        [SerializeField] private float idleTrainMinInterval = 45f;
        [SerializeField] private float idleTrainMaxInterval = 65f;
        [SerializeField] private float maxCafeShakeAmplitude = 2.5f;

        [Header("Station Platform Pedestrians")]
        [SerializeField] private RectTransform[] pedestrianWalkers;
        [SerializeField] private Sprite[] normalPedestrianSprites;
        [SerializeField] private Sprite[] umbrellaPedestrianSprites;
        [SerializeField] private float pedestrianBoundsX = 1080f;
        [SerializeField] private float cafeEntranceX = 0f;

        [Header("UI-Space Weather Layers")]
        [SerializeField] private RectTransform[] rainStreakElements;
        [SerializeField] private RectTransform[] snowFlakeElements;
        [SerializeField] private Image mistLayerImage;

        [Header("Celestial & Cloud Tuning")]
        [SerializeField] private float celestialHorizontalSpan = 620f;
        [SerializeField] private float celestialArcHeight = 110f;
        [SerializeField] private float cloudWrapX = 1280f;

        // Sky palette: 22:00-02:15 deep indigo -> 02:15-03:45 lavender twilight -> 03:45-05:00 apricot sunrise
        private static readonly Color SkyDeepNight = new Color(0.047f, 0.086f, 0.188f, 1f);      // #0C1630
        private static readonly Color SkyTwilight = new Color(0.180f, 0.157f, 0.298f, 1f);       // #2E284C
        private static readonly Color SkySunriseWarm = new Color(0.902f, 0.608f, 0.345f, 1f);    // #E69B58
        private static readonly Color SkySunriseGlow = new Color(0.949f, 0.776f, 0.486f, 1f);    // #F2C67C
        private static readonly Color SkyOvercastTint = new Color(0.22f, 0.25f, 0.34f, 1f);

        private static readonly Color MoonTint = new Color(0.90f, 0.94f, 1.00f, 0.94f);
        private static readonly Color SunWarmTint = new Color(1.00f, 0.85f, 0.56f, 0.98f);
        private static readonly Color SunbeamGold = new Color(1.00f, 0.88f, 0.62f, 1f);

        private static readonly Color CloudNightColor = new Color(0.26f, 0.32f, 0.48f, 0.36f);
        private static readonly Color CloudTwilightColor = new Color(0.50f, 0.40f, 0.56f, 0.42f);
        private static readonly Color CloudDawnColor = new Color(0.98f, 0.78f, 0.56f, 0.52f);

        private struct StarState
        {
            public RectTransform Rect;
            public Graphic Graphic;
            public float BaseAlpha;
            public float TwinkleSpeed;
            public float Phase;
            public Vector3 BaseScale;
        }

        private struct CloudState
        {
            public RectTransform Rect;
            public Graphic Graphic;
            public float Speed;
            public float BaseY;
            public float DriftPhase;
            public float BaseAlpha;
        }

        private struct PedestrianState
        {
            public RectTransform Rect;
            public Image Image;
            public Sprite DefaultSprite;
            public GameObject UmbrellaChild;
            public float BaseY;
            public float AbsScaleX;
            public float Direction;
            public float BaseSpeed;
            public float WalkPhase;
            public float WaitTimer;
            public bool ApproachingCafe;
            public bool FadingIntoCafe;
            public float FadeProgress;
            public float BaseAlpha;
        }

        private struct RainDropState
        {
            public RectTransform Rect;
            public float SpeedX;
            public float SpeedY;
        }

        private struct SnowFlakeState
        {
            public RectTransform Rect;
            public float FallSpeed;
            public float SwayAmplitude;
            public float SwayFrequency;
            public float Phase;
            public float SpinSpeed;
            public float BaseX;
        }

        private StarState[] _stars;
        private CloudState[] _clouds;
        private PedestrianState[] _pedestrians;
        private RainDropState[] _rainDrops;
        private SnowFlakeState[] _snowFlakes;

        private WeatherType _currentWeather = WeatherType.Clear;
        private float _nightProgress;
        private float _elapsed;

        private Vector2 _celestialBasePos;
        private Vector3 _celestialBaseScale = Vector3.one;
        private Vector2 _mistBasePos;
        private Color _mistBaseColor = new Color(0.76f, 0.82f, 0.90f, 0.42f);
        private float _mistCurrentAlpha;

        private float _trainBaseY;
        private Color _headlightBaseColor = new Color(1.0f, 0.93f, 0.72f, 0.85f);
        private Vector2 _shakeBasePos;
        private bool _hasShakeBasePos;
        private float _currentShakeIntensity;
        private float _shakeSeed;

        private Coroutine _trainRoutine;
        private bool _isTrainPassing;
        private bool _forceStopActiveTrain;
        private float _idleTrainCountdown;

        private bool _initialized;

        private void Awake()
        {
            InitializeIfNeeded();
        }

        private void OnEnable()
        {
            InitializeIfNeeded();
            ApplySkyAndCelestial(immediate: true);
            ApplyWeatherVisualStates(immediate: true);
        }

        private void OnDisable()
        {
            if (_trainRoutine != null)
            {
                StopCoroutine(_trainRoutine);
                _trainRoutine = null;
            }

            _isTrainPassing = false;
            _forceStopActiveTrain = false;
            _currentShakeIntensity = 0f;
            RestoreShakeTarget();
            ParkTrainOffscreen();
        }

        private void InitializeIfNeeded()
        {
            if (_initialized) return;
            _initialized = true;

            if (moonOrSunRect != null)
            {
                _celestialBasePos = moonOrSunRect.anchoredPosition;
                _celestialBaseScale = moonOrSunRect.localScale;
                if (_celestialBaseScale.sqrMagnitude < 0.0001f)
                    _celestialBaseScale = Vector3.one;
            }

            if (mistLayerImage != null)
            {
                _mistBasePos = mistLayerImage.rectTransform.anchoredPosition;
                _mistBaseColor = mistLayerImage.color;
                if (_mistBaseColor.a < 0.05f)
                    _mistBaseColor.a = 0.42f;
            }

            if (trainHeadlightBeam != null)
            {
                _headlightBaseColor = trainHeadlightBeam.color;
                if (_headlightBaseColor.a < 0.05f)
                    _headlightBaseColor.a = 0.85f;
            }

            if (trainRect != null)
            {
                _trainBaseY = trainRect.anchoredPosition.y;
                ParkTrainOffscreen();
            }

            if (cafeFrameShakeTarget != null)
            {
                _shakeBasePos = cafeFrameShakeTarget.anchoredPosition;
                _hasShakeBasePos = true;
            }

            InitStars();
            InitClouds();
            InitPedestrians();
            InitRainStreaks();
            InitSnowFlakes();

            _idleTrainCountdown = UnityEngine.Random.Range(idleTrainMinInterval, idleTrainMaxInterval);
        }

        private void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 0f) return;

            _elapsed += dt;

            UpdateCelestialShimmer();
            UpdateStars();
            UpdateClouds(dt);
            UpdatePedestrians(dt);
            UpdateRainStreaks(dt);
            UpdateSnowFlakes(dt);
            UpdateMistLayer(dt);
            UpdateCafeMicroRumble(dt);
            UpdateIdleTrainTimer(dt);
        }

        public void SetWeather(WeatherType weather)
        {
            InitializeIfNeeded();
            _currentWeather = weather;
            ApplySkyAndCelestial(immediate: false);
            ApplyWeatherVisualStates(immediate: false);
        }

        public void SetNightProgress(float normalizedProgress)
        {
            InitializeIfNeeded();
            _nightProgress = Mathf.Clamp01(normalizedProgress);
            ApplySkyAndCelestial(immediate: false);
        }

        public void TriggerTrainPass(int trainIndex)
        {
            InitializeIfNeeded();
            ResetIdleTrainTimer();

            if (trainRect == null) return;

            // If an idle express pass is already approaching the station, convert it seamlessly into a stop!
            if (_isTrainPassing)
            {
                _forceStopActiveTrain = true;
                return;
            }

            if (!isActiveAndEnabled) return;

            if (_trainRoutine != null)
                StopCoroutine(_trainRoutine);
            _trainRoutine = StartCoroutine(TrainPassCoroutine(withStationStop: true, trainIndex: trainIndex));
        }

        public void NotifyGuestApproaching()
        {
            InitializeIfNeeded();
            if (_pedestrians == null || _pedestrians.Length == 0) return;

            int chosenIndex = -1;
            float bestScore = float.MaxValue;

            for (int i = 0; i < _pedestrians.Length; i++)
            {
                if (_pedestrians[i].Rect == null || _pedestrians[i].ApproachingCafe || _pedestrians[i].FadingIntoCafe)
                    continue;

                float dist = Mathf.Abs(_pedestrians[i].Rect.anchoredPosition.x - cafeEntranceX);
                // Prefer a pedestrian visibly on the platform (between 180 and 820 px away)
                float score = dist < 160f ? dist + 900f : dist;
                if (score < bestScore)
                {
                    bestScore = score;
                    chosenIndex = i;
                }
            }

            if (chosenIndex < 0)
                chosenIndex = 0;

            ref PedestrianState ped = ref _pedestrians[chosenIndex];
            if (ped.Rect == null) return;

            ped.ApproachingCafe = true;
            ped.FadingIntoCafe = false;
            ped.FadeProgress = 0f;
            ped.WaitTimer = 0f;

            Vector2 pos = ped.Rect.anchoredPosition;
            if (Mathf.Abs(pos.x - cafeEntranceX) < 140f)
            {
                // Spawn from a platform side so the player clearly sees them hurry up to the door
                float side = (chosenIndex % 2 == 0) ? -1f : 1f;
                pos.x = cafeEntranceX + side * Mathf.Min(pedestrianBoundsX * 0.68f, 640f);
                ped.Rect.anchoredPosition = pos;
            }

            ped.Direction = pos.x <= cafeEntranceX ? 1f : -1f;
            ApplyPedestrianFacing(ref ped);
            SetPedestrianAlpha(ref ped, ped.BaseAlpha);
        }

        private void InitStars()
        {
            if (starDots == null || starDots.Length == 0)
            {
                _stars = Array.Empty<StarState>();
                return;
            }

            _stars = new StarState[starDots.Length];
            for (int i = 0; i < starDots.Length; i++)
            {
                RectTransform rt = starDots[i];
                if (rt == null) continue;

                Graphic g = rt.GetComponent<Graphic>();
                float baseAlpha = g != null && g.color.a > 0.05f ? g.color.a : 0.85f;
                Vector3 baseScale = rt.localScale.sqrMagnitude > 0.0001f ? rt.localScale : Vector3.one;

                _stars[i] = new StarState
                {
                    Rect = rt,
                    Graphic = g,
                    BaseAlpha = baseAlpha,
                    TwinkleSpeed = 1.35f + ((i * 37) % 19) * 0.11f,
                    Phase = i * 1.17f,
                    BaseScale = baseScale
                };
            }
        }

        private void InitClouds()
        {
            if (cloudLayers == null || cloudLayers.Length == 0)
            {
                _clouds = Array.Empty<CloudState>();
                return;
            }

            _clouds = new CloudState[cloudLayers.Length];
            for (int i = 0; i < cloudLayers.Length; i++)
            {
                RectTransform rt = cloudLayers[i];
                if (rt == null) continue;

                Graphic g = rt.GetComponent<Graphic>();
                float baseAlpha = g != null && g.color.a > 0.05f ? g.color.a : 0.40f;

                _clouds[i] = new CloudState
                {
                    Rect = rt,
                    Graphic = g,
                    Speed = 12f + i * 8.5f,
                    BaseY = rt.anchoredPosition.y,
                    DriftPhase = i * 2.1f,
                    BaseAlpha = baseAlpha
                };
            }
        }

        private void InitPedestrians()
        {
            if (pedestrianWalkers == null || pedestrianWalkers.Length == 0)
            {
                _pedestrians = Array.Empty<PedestrianState>();
                return;
            }

            _pedestrians = new PedestrianState[pedestrianWalkers.Length];
            for (int i = 0; i < pedestrianWalkers.Length; i++)
            {
                RectTransform rt = pedestrianWalkers[i];
                if (rt == null) continue;

                Image img = rt.GetComponent<Image>();
                Sprite defaultSprite = null;
                if (normalPedestrianSprites != null && normalPedestrianSprites.Length > 0)
                    defaultSprite = normalPedestrianSprites[i % normalPedestrianSprites.Length];
                if (defaultSprite == null && img != null)
                    defaultSprite = img.sprite;

                GameObject umbrellaChild = FindUmbrellaChild(rt);

                float absScaleX = Mathf.Abs(rt.localScale.x);
                if (absScaleX < 0.01f) absScaleX = 1f;

                float dir = (i % 2 == 0) ? 1f : -1f;
                float speed = 58f + ((i * 23) % 5) * 12f;
                float baseAlpha = img != null && img.color.a > 0.05f ? img.color.a : 1f;

                _pedestrians[i] = new PedestrianState
                {
                    Rect = rt,
                    Image = img,
                    DefaultSprite = defaultSprite,
                    UmbrellaChild = umbrellaChild,
                    BaseY = rt.anchoredPosition.y,
                    AbsScaleX = absScaleX,
                    Direction = dir,
                    BaseSpeed = speed,
                    WalkPhase = i * 1.65f,
                    WaitTimer = 0f,
                    ApproachingCafe = false,
                    FadingIntoCafe = false,
                    FadeProgress = 0f,
                    BaseAlpha = baseAlpha
                };

                ApplyPedestrianFacing(ref _pedestrians[i]);
            }
        }

        private void InitRainStreaks()
        {
            if (rainStreakElements == null || rainStreakElements.Length == 0)
            {
                _rainDrops = Array.Empty<RainDropState>();
                return;
            }

            _rainDrops = new RainDropState[rainStreakElements.Length];
            for (int i = 0; i < rainStreakElements.Length; i++)
            {
                RectTransform rt = rainStreakElements[i];
                if (rt == null) continue;

                float speedScale = 0.85f + ((i * 29) % 10) * 0.045f;
                rt.localRotation = Quaternion.Euler(0f, 0f, -15f);

                _rainDrops[i] = new RainDropState
                {
                    Rect = rt,
                    SpeedX = -320f * speedScale,
                    SpeedY = -1140f * speedScale
                };
            }
        }

        private void InitSnowFlakes()
        {
            if (snowFlakeElements == null || snowFlakeElements.Length == 0)
            {
                _snowFlakes = Array.Empty<SnowFlakeState>();
                return;
            }

            _snowFlakes = new SnowFlakeState[snowFlakeElements.Length];
            for (int i = 0; i < snowFlakeElements.Length; i++)
            {
                RectTransform rt = snowFlakeElements[i];
                if (rt == null) continue;

                _snowFlakes[i] = new SnowFlakeState
                {
                    Rect = rt,
                    FallSpeed = 52f + ((i * 19) % 11) * 6.5f,
                    SwayAmplitude = 24f + ((i * 13) % 7) * 6f,
                    SwayFrequency = 0.85f + ((i * 11) % 6) * 0.18f,
                    Phase = i * 1.43f,
                    SpinSpeed = ((i % 2 == 0) ? 1f : -1f) * (14f + (i % 5) * 6f),
                    BaseX = rt.anchoredPosition.x
                };
            }
        }

        private void ApplySkyAndCelestial(bool immediate)
        {
            float t = _nightProgress;

            // 1. Sky gradient color transition
            if (skyGradientImage != null)
            {
                Color skyColor;
                if (t <= 0.60f)
                {
                    // Deep indigo starry night (22:00-02:15)
                    float subtle = Mathf.InverseLerp(0.45f, 0.60f, t);
                    skyColor = Color.Lerp(SkyDeepNight, Color.Lerp(SkyDeepNight, SkyTwilight, 0.22f), subtle);
                }
                else if (t <= 0.82f)
                {
                    // Lavender-violet twilight (02:15-03:45)
                    float tw = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.60f, 0.82f, t));
                    skyColor = Color.Lerp(Color.Lerp(SkyDeepNight, SkyTwilight, 0.22f), SkyTwilight, tw);
                }
                else
                {
                    // Warm golden-apricot sunrise (03:45-05:00)
                    float d = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.82f, 1.00f, t));
                    skyColor = d < 0.55f
                        ? Color.Lerp(SkyTwilight, SkySunriseWarm, d / 0.55f)
                        : Color.Lerp(SkySunriseWarm, SkySunriseGlow, (d - 0.55f) / 0.45f);
                }

                // Subtle overcast mood tint during inclement weather without erasing the sunrise
                if (_currentWeather == WeatherType.Rain || _currentWeather == WeatherType.Snowstorm)
                    skyColor = Color.Lerp(skyColor, SkyOvercastTint, 0.20f);
                else if (_currentWeather == WeatherType.Fog)
                    skyColor = Color.Lerp(skyColor, SkyOvercastTint, 0.14f);

                skyColor.a = 1f;
                skyGradientImage.color = skyColor;
            }

            // 2. Moon -> Morning Sun arc & glow
            if (moonOrSunRect != null)
            {
                bool isSunPhase = t >= 0.78f;
                float halfSpan = celestialHorizontalSpan * 0.5f;
                Vector2 targetPos;
                float scaleMul;
                Color celestialColor;

                if (!isSunPhase)
                {
                    float moonT = Mathf.Clamp01(t / 0.78f);
                    float x = _celestialBasePos.x + Mathf.Lerp(-halfSpan, halfSpan * 0.75f, moonT);
                    float y = _celestialBasePos.y + Mathf.Sin(moonT * Mathf.PI) * celestialArcHeight - celestialArcHeight * 0.35f;
                    targetPos = new Vector2(x, y);

                    // Soft fade as moon dips into twilight
                    float moonFade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.68f, 0.78f, t));
                    float weatherVis = _currentWeather == WeatherType.Clear ? 1f : (_currentWeather == WeatherType.Fog ? 0.55f : 0.28f);
                    celestialColor = MoonTint;
                    celestialColor.a = MoonTint.a * moonFade * weatherVis;
                    scaleMul = 1f;
                }
                else
                {
                    float sunT = Mathf.Clamp01((t - 0.78f) / 0.22f);
                    float smoothSun = Mathf.SmoothStep(0f, 1f, sunT);
                    float x = _celestialBasePos.x + Mathf.Lerp(halfSpan * 0.55f, halfSpan * 0.15f, smoothSun);
                    float y = _celestialBasePos.y + Mathf.Lerp(-celestialArcHeight * 0.75f, celestialArcHeight * 0.45f, smoothSun);
                    targetPos = new Vector2(x, y);

                    float weatherVis = _currentWeather == WeatherType.Clear ? 1f : 0.62f;
                    celestialColor = Color.Lerp(SkySunriseWarm, SunWarmTint, smoothSun);
                    celestialColor.a = Mathf.Lerp(0.15f, SunWarmTint.a, smoothSun) * weatherVis;
                    scaleMul = Mathf.Lerp(0.95f, 1.18f, smoothSun);
                }

                moonOrSunRect.anchoredPosition = targetPos;
                moonOrSunRect.localScale = _celestialBaseScale * scaleMul;

                if (moonOrSunImage != null)
                {
                    if (isSunPhase && sunSprite != null && moonOrSunImage.sprite != sunSprite)
                        moonOrSunImage.sprite = sunSprite;
                    else if (!isSunPhase && moonSprite != null && moonOrSunImage.sprite != moonSprite)
                        moonOrSunImage.sprite = moonSprite;

                    moonOrSunImage.color = celestialColor;
                }
            }

            // 3. Sunbeam overlay immediate refresh (shimmer modulates it in Update)
            UpdateSunbeamOverlay();

            // 4. Cloud palette refresh
            if (_clouds != null && _clouds.Length > 0)
            {
                Color cloudTint = ComputeCloudTint();
                for (int i = 0; i < _clouds.Length; i++)
                {
                    if (_clouds[i].Graphic == null) continue;
                    Color c = cloudTint;
                    c.a = _clouds[i].BaseAlpha;
                    _clouds[i].Graphic.color = c;
                }
            }

            if (immediate)
                UpdateStars();
        }

        private void UpdateCelestialShimmer()
        {
            UpdateSunbeamOverlay();

            if (moonOrSunRect != null && _nightProgress >= 0.78f)
            {
                float pulse = 0.5f + 0.5f * Mathf.Sin(_elapsed * 1.4f);
                float sunT = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((_nightProgress - 0.78f) / 0.22f));
                float baseMul = Mathf.Lerp(0.95f, 1.18f, sunT);
                moonOrSunRect.localScale = _celestialBaseScale * (baseMul * Mathf.Lerp(0.985f, 1.025f, pulse));
            }
        }

        private void UpdateSunbeamOverlay()
        {
            if (sunbeamOverlay == null) return;

            float dawnT = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.72f, 0.98f, _nightProgress));
            float maxAlpha = _currentWeather == WeatherType.Clear ? 0.62f : 0.24f;
            float shimmer = 0.88f + 0.12f * Mathf.Sin(_elapsed * 1.15f);
            float alpha = dawnT * maxAlpha * shimmer;

            bool shouldShow = alpha > 0.005f;
            if (sunbeamOverlay.gameObject.activeSelf != shouldShow)
                sunbeamOverlay.gameObject.SetActive(shouldShow);

            if (shouldShow)
            {
                Color c = SunbeamGold;
                c.a = alpha;
                sunbeamOverlay.color = c;
            }
        }

        private void UpdateStars()
        {
            if (_stars == null || _stars.Length == 0) return;

            float weatherVis;
            switch (_currentWeather)
            {
                case WeatherType.Clear:
                    weatherVis = 1.0f;
                    break;
                case WeatherType.Fog:
                    weatherVis = 0.42f;
                    break;
                default:
                    weatherVis = 0.0f;
                    break;
            }

            float nightVis = 1.0f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.58f, 0.82f, _nightProgress));
            float combinedVis = weatherVis * nightVis;

            for (int i = 0; i < _stars.Length; i++)
            {
                ref StarState s = ref _stars[i];
                if (s.Rect == null) continue;

                bool visible = combinedVis > 0.01f;
                if (s.Rect.gameObject.activeSelf != visible)
                    s.Rect.gameObject.SetActive(visible);

                if (!visible) continue;

                float wave = 0.5f + 0.5f * Mathf.Sin(_elapsed * s.TwinkleSpeed + s.Phase);
                float alpha = s.BaseAlpha * combinedVis * Mathf.Lerp(0.32f, 1.0f, wave);

                if (s.Graphic != null)
                {
                    Color c = s.Graphic.color;
                    c.a = alpha;
                    s.Graphic.color = c;
                }

                float scaleFactor = Mathf.Lerp(0.86f, 1.14f, wave);
                s.Rect.localScale = s.BaseScale * scaleFactor;
            }
        }

        private void UpdateClouds(float dt)
        {
            if (_clouds == null || _clouds.Length == 0) return;

            float speedMul = (_currentWeather == WeatherType.Rain || _currentWeather == WeatherType.Snowstorm) ? 1.45f : 1.0f;
            float wrapLimit = Mathf.Max(600f, cloudWrapX);

            for (int i = 0; i < _clouds.Length; i++)
            {
                ref CloudState cloud = ref _clouds[i];
                if (cloud.Rect == null) continue;

                Vector2 pos = cloud.Rect.anchoredPosition;
                pos.x += cloud.Speed * speedMul * dt;
                if (pos.x > wrapLimit)
                    pos.x = -wrapLimit;

                pos.y = cloud.BaseY + Mathf.Sin(_elapsed * 0.35f + cloud.DriftPhase) * 6f;
                cloud.Rect.anchoredPosition = pos;
            }
        }

        private void UpdatePedestrians(float dt)
        {
            if (_pedestrians == null || _pedestrians.Length == 0) return;

            float bounds = Mathf.Max(300f, pedestrianBoundsX);

            for (int i = 0; i < _pedestrians.Length; i++)
            {
                ref PedestrianState ped = ref _pedestrians[i];
                if (ped.Rect == null || !ped.Rect.gameObject.activeInHierarchy) continue;

                if (ped.FadingIntoCafe)
                {
                    ped.FadeProgress += dt / 0.45f;
                    SetPedestrianAlpha(ref ped, ped.BaseAlpha * (1f - Mathf.Clamp01(ped.FadeProgress)));
                    if (ped.FadeProgress >= 1f)
                    {
                        // Respawn cleanly off-screen to continue natural station strolling
                        ped.FadingIntoCafe = false;
                        ped.ApproachingCafe = false;
                        ped.FadeProgress = 0f;
                        ped.Direction = (UnityEngine.Random.value > 0.5f) ? 1f : -1f;
                        Vector2 resetPos = ped.Rect.anchoredPosition;
                        resetPos.x = ped.Direction > 0f ? -bounds - 60f : bounds + 60f;
                        resetPos.y = ped.BaseY;
                        ped.Rect.anchoredPosition = resetPos;
                        ApplyPedestrianFacing(ref ped);
                        SetPedestrianAlpha(ref ped, ped.BaseAlpha);
                        ped.WaitTimer = UnityEngine.Random.Range(0.8f, 2.6f);
                    }
                    continue;
                }

                if (ped.WaitTimer > 0f)
                {
                    ped.WaitTimer -= dt;
                    Vector2 idlePos = ped.Rect.anchoredPosition;
                    idlePos.y = Mathf.Lerp(idlePos.y, ped.BaseY, dt * 8f);
                    ped.Rect.anchoredPosition = idlePos;
                    continue;
                }

                float speedMul = ped.ApproachingCafe ? 1.85f : 1.0f;
                if (_currentWeather == WeatherType.Rain && !ped.ApproachingCafe)
                    speedMul *= 1.18f; // Slightly brisker stride in the rain

                float stepSpeed = ped.BaseSpeed * speedMul;
                Vector2 pos = ped.Rect.anchoredPosition;
                pos.x += ped.Direction * stepSpeed * dt;

                // Cute subtle walking bob
                float bobRate = ped.ApproachingCafe ? 11.5f : 7.6f;
                float bobAmp = ped.ApproachingCafe ? 7.2f : 6.0f;
                ped.WalkPhase += dt * bobRate;
                pos.y = ped.BaseY + Mathf.Abs(Mathf.Sin(ped.WalkPhase)) * bobAmp;

                if (ped.ApproachingCafe)
                {
                    float remaining = cafeEntranceX - pos.x;
                    if (Mathf.Abs(remaining) <= 18f || Mathf.Sign(remaining) != Mathf.Sign(ped.Direction))
                    {
                        pos.x = cafeEntranceX;
                        pos.y = ped.BaseY;
                        ped.FadingIntoCafe = true;
                        ped.FadeProgress = 0f;
                    }
                }
                else
                {
                    if (ped.Direction > 0f && pos.x > bounds)
                    {
                        ped.Direction = -1f;
                        pos.x = bounds;
                        ped.WaitTimer = UnityEngine.Random.Range(0.6f, 2.8f);
                        ApplyPedestrianFacing(ref ped);
                    }
                    else if (ped.Direction < 0f && pos.x < -bounds)
                    {
                        ped.Direction = 1f;
                        pos.x = -bounds;
                        ped.WaitTimer = UnityEngine.Random.Range(0.6f, 2.8f);
                        ApplyPedestrianFacing(ref ped);
                    }
                }

                ped.Rect.anchoredPosition = pos;
            }
        }

        private void UpdateRainStreaks(float dt)
        {
            if (_rainDrops == null || _rainDrops.Length == 0) return;
            if (_currentWeather != WeatherType.Rain) return;

            for (int i = 0; i < _rainDrops.Length; i++)
            {
                ref RainDropState drop = ref _rainDrops[i];
                if (drop.Rect == null) continue;

                Vector2 pos = drop.Rect.anchoredPosition;
                pos.x += drop.SpeedX * dt;
                pos.y += drop.SpeedY * dt;

                if (pos.y < -640f || pos.x < -1120f)
                {
                    pos.y = 640f + ((i * 53) % 240);
                    pos.x = -760f + ((i * 197 + Mathf.FloorToInt(_elapsed * 130f)) % 1920);
                }

                drop.Rect.anchoredPosition = pos;
            }
        }

        private void UpdateSnowFlakes(float dt)
        {
            if (_snowFlakes == null || _snowFlakes.Length == 0) return;
            if (_currentWeather != WeatherType.Snowstorm) return;

            for (int i = 0; i < _snowFlakes.Length; i++)
            {
                ref SnowFlakeState flake = ref _snowFlakes[i];
                if (flake.Rect == null) continue;

                Vector2 pos = flake.Rect.anchoredPosition;
                pos.y -= flake.FallSpeed * dt;
                if (pos.y < -620f)
                {
                    pos.y = 620f + ((i * 41) % 180);
                    flake.BaseX = -940f + ((i * 173 + Mathf.FloorToInt(_elapsed * 37f)) % 1880);
                }

                pos.x = flake.BaseX + Mathf.Sin(_elapsed * flake.SwayFrequency + flake.Phase) * flake.SwayAmplitude;
                flake.Rect.anchoredPosition = pos;
                flake.Rect.Rotate(0f, 0f, flake.SpinSpeed * dt);
            }
        }

        private void UpdateMistLayer(float dt)
        {
            if (mistLayerImage == null) return;

            float targetAlpha = _currentWeather == WeatherType.Fog ? _mistBaseColor.a : 0f;
            _mistCurrentAlpha = Mathf.MoveTowards(_mistCurrentAlpha, targetAlpha, dt * 0.45f);

            bool shouldShow = _mistCurrentAlpha > 0.004f;
            if (mistLayerImage.gameObject.activeSelf != shouldShow)
                mistLayerImage.gameObject.SetActive(shouldShow);

            if (!shouldShow) return;

            float breath = 0.88f + 0.12f * Mathf.Sin(_elapsed * 0.55f);
            Color c = _mistBaseColor;
            c.a = _mistCurrentAlpha * breath;
            mistLayerImage.color = c;

            Vector2 pos = _mistBasePos;
            pos.x += Mathf.Sin(_elapsed * 0.22f) * 85f;
            mistLayerImage.rectTransform.anchoredPosition = pos;
        }

        private void UpdateCafeMicroRumble(float dt)
        {
            if (cafeFrameShakeTarget == null || !_hasShakeBasePos) return;

            if (_currentShakeIntensity > 0.002f)
            {
                _shakeSeed += dt * 42f;
                float amp = Mathf.Min(_currentShakeIntensity, maxCafeShakeAmplitude);
                float dx = (Mathf.Sin(_shakeSeed * 1.13f) * 0.65f + Mathf.Sin(_shakeSeed * 2.71f) * 0.35f) * amp;
                float dy = (Mathf.Cos(_shakeSeed * 1.47f) * 0.65f + Mathf.Cos(_shakeSeed * 3.19f) * 0.35f) * amp * 0.72f;
                cafeFrameShakeTarget.anchoredPosition = _shakeBasePos + new Vector2(dx, dy);

                // Smooth natural damping if not actively driven
                _currentShakeIntensity = Mathf.MoveTowards(_currentShakeIntensity, 0f, dt * 3.2f);
            }
            else if (cafeFrameShakeTarget.anchoredPosition != _shakeBasePos)
            {
                cafeFrameShakeTarget.anchoredPosition = _shakeBasePos;
            }
        }

        private void UpdateIdleTrainTimer(float dt)
        {
            if (trainRect == null || _isTrainPassing) return;

            _idleTrainCountdown -= dt;
            if (_idleTrainCountdown <= 0f)
            {
                ResetIdleTrainTimer();
                if (_trainRoutine != null)
                    StopCoroutine(_trainRoutine);
                _trainRoutine = StartCoroutine(TrainPassCoroutine(withStationStop: false, trainIndex: -1));
            }
        }

        private void ResetIdleTrainTimer()
        {
            float minInt = Mathf.Max(15f, idleTrainMinInterval);
            float maxInt = Mathf.Max(minInt + 1f, idleTrainMaxInterval);
            _idleTrainCountdown = UnityEngine.Random.Range(minInt, maxInt);
        }

        private IEnumerator TrainPassCoroutine(bool withStationStop, int trainIndex)
        {
            _isTrainPassing = true;
            _forceStopActiveTrain = withStationStop;

            trainRect.gameObject.SetActive(true);
            if (trainHeadlightBeam != null)
                trainHeadlightBeam.gameObject.SetActive(true);

            // Phase 1: Glide from off-screen left to platform center-right
            float approachDuration = withStationStop ? 2.85f : 2.55f;
            float elapsed = 0f;
            while (elapsed < approachDuration)
            {
                float dt = Mathf.Min(Time.deltaTime, 0.05f);
                elapsed += dt;
                float u = Mathf.Clamp01(elapsed / approachDuration);
                float eased = _forceStopActiveTrain
                    ? 1f - Mathf.Pow(1f - u, 3f) // Smooth braking deceleration into station
                    : u;

                float x = Mathf.Lerp(trainOffscreenLeftX, trainStopX, eased);
                float railBounce = Mathf.Sin(_elapsed * 26f) * (1.25f * (1f - (_forceStopActiveTrain ? u * 0.85f : 0f)));
                trainRect.anchoredPosition = new Vector2(x, _trainBaseY + railBounce);

                // Proximity-weighted micro-rumble as heavy locomotive passes close to the café glass
                float proximity = 1f - Mathf.Clamp01(Mathf.Abs(x) / 1100f);
                float speedFactor = _forceStopActiveTrain ? (1f - u * 0.72f) : 0.78f;
                _currentShakeIntensity = Mathf.Max(_currentShakeIntensity, maxCafeShakeAmplitude * proximity * speedFactor);

                SetHeadlightAlpha(Mathf.Sin(Mathf.Clamp01(u * 1.15f) * Mathf.PI * 0.5f) * _headlightBaseColor.a);
                yield return null;
            }

            // Phase 2: Brief cozy station stop (2.2s pause with gentle idle engine hum & headlight warmth)
            if (_forceStopActiveTrain && trainStopPauseSeconds > 0.05f)
            {
                float stopElapsed = 0f;
                while (stopElapsed < trainStopPauseSeconds)
                {
                    float dt = Mathf.Min(Time.deltaTime, 0.05f);
                    stopElapsed += dt;
                    float idleHum = Mathf.Sin(_elapsed * 18f) * 0.45f;
                    trainRect.anchoredPosition = new Vector2(trainStopX, _trainBaseY + idleHum);

                    float beamBreath = 0.58f + 0.14f * Mathf.Sin(stopElapsed * 2.8f);
                    SetHeadlightAlpha(_headlightBaseColor.a * beamBreath);
                    yield return null;
                }
            }

            // Phase 3: Smooth acceleration off-screen right
            float departDuration = _forceStopActiveTrain ? 3.15f : 2.55f;
            elapsed = 0f;
            while (elapsed < departDuration)
            {
                float dt = Mathf.Min(Time.deltaTime, 0.05f);
                elapsed += dt;
                float u = Mathf.Clamp01(elapsed / departDuration);
                float eased = _forceStopActiveTrain
                    ? Mathf.Pow(u, 2.35f) // Heavy smooth locomotive acceleration
                    : u;

                float x = Mathf.Lerp(trainStopX, trainOffscreenRightX, eased);
                float railBounce = Mathf.Sin(_elapsed * (16f + u * 14f)) * (0.5f + u * 0.9f);
                trainRect.anchoredPosition = new Vector2(x, _trainBaseY + railBounce);

                float proximity = 1f - Mathf.Clamp01(Mathf.Abs(x) / 1150f);
                float accelFactor = _forceStopActiveTrain ? Mathf.Sin(u * Mathf.PI) * 0.85f : 0.72f;
                _currentShakeIntensity = Mathf.Max(_currentShakeIntensity, maxCafeShakeAmplitude * proximity * accelFactor);

                float beamFade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 1f, u));
                SetHeadlightAlpha(_headlightBaseColor.a * beamFade);
                yield return null;
            }

            ParkTrainOffscreen();
            _isTrainPassing = false;
            _forceStopActiveTrain = false;
            _trainRoutine = null;
        }

        private void ParkTrainOffscreen()
        {
            if (trainRect != null)
                trainRect.anchoredPosition = new Vector2(trainOffscreenLeftX, _trainBaseY);

            SetHeadlightAlpha(0f);
            if (trainHeadlightBeam != null)
                trainHeadlightBeam.gameObject.SetActive(false);
        }

        private void SetHeadlightAlpha(float alpha)
        {
            if (trainHeadlightBeam == null) return;
            Color c = _headlightBaseColor;
            c.a = Mathf.Clamp01(alpha);
            trainHeadlightBeam.color = c;
        }

        private void RestoreShakeTarget()
        {
            if (cafeFrameShakeTarget != null && _hasShakeBasePos)
                cafeFrameShakeTarget.anchoredPosition = _shakeBasePos;
        }

        private void ApplyWeatherVisualStates(bool immediate)
        {
            bool isRain = _currentWeather == WeatherType.Rain;
            bool isSnow = _currentWeather == WeatherType.Snowstorm;

            if (_rainDrops != null)
            {
                for (int i = 0; i < _rainDrops.Length; i++)
                {
                    if (_rainDrops[i].Rect != null)
                        _rainDrops[i].Rect.gameObject.SetActive(isRain);
                }
            }

            if (_snowFlakes != null)
            {
                for (int i = 0; i < _snowFlakes.Length; i++)
                {
                    if (_snowFlakes[i].Rect != null)
                        _snowFlakes[i].Rect.gameObject.SetActive(isSnow);
                }
            }

            if (immediate && mistLayerImage != null)
            {
                _mistCurrentAlpha = _currentWeather == WeatherType.Fog ? _mistBaseColor.a : 0f;
                mistLayerImage.gameObject.SetActive(_mistCurrentAlpha > 0.004f);
                if (_mistCurrentAlpha > 0.004f)
                {
                    Color c = _mistBaseColor;
                    c.a = _mistCurrentAlpha;
                    mistLayerImage.color = c;
                }
            }

            // Toggle rain umbrellas on pedestrians
            if (_pedestrians != null)
            {
                for (int i = 0; i < _pedestrians.Length; i++)
                {
                    ref PedestrianState ped = ref _pedestrians[i];
                    if (ped.UmbrellaChild != null)
                        ped.UmbrellaChild.SetActive(isRain);

                    if (ped.Image != null)
                    {
                        if (isRain && umbrellaPedestrianSprites != null && umbrellaPedestrianSprites.Length > 0)
                        {
                            Sprite umb = umbrellaPedestrianSprites[i % umbrellaPedestrianSprites.Length];
                            if (umb != null)
                                ped.Image.sprite = umb;
                        }
                        else if (ped.DefaultSprite != null)
                        {
                            ped.Image.sprite = ped.DefaultSprite;
                        }
                    }
                }
            }

            UpdateStars();
            UpdateSunbeamOverlay();
        }

        private Color ComputeCloudTint()
        {
            float t = _nightProgress;
            if (t <= 0.60f)
                return CloudNightColor;
            if (t <= 0.82f)
                return Color.Lerp(CloudNightColor, CloudTwilightColor, Mathf.InverseLerp(0.60f, 0.82f, t));
            return Color.Lerp(CloudTwilightColor, CloudDawnColor, Mathf.InverseLerp(0.82f, 1.00f, t));
        }

        private static void ApplyPedestrianFacing(ref PedestrianState ped)
        {
            if (ped.Rect == null) return;
            Vector3 sc = ped.Rect.localScale;
            sc.x = ped.Direction >= 0f ? ped.AbsScaleX : -ped.AbsScaleX;
            ped.Rect.localScale = sc;
        }

        private static void SetPedestrianAlpha(ref PedestrianState ped, float alpha)
        {
            if (ped.Image == null) return;
            Color c = ped.Image.color;
            c.a = Mathf.Clamp01(alpha);
            ped.Image.color = c;
        }

        private static GameObject FindUmbrellaChild(Transform parent)
        {
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform child = parent.GetChild(i);
                if (child.name.IndexOf("umbrella", StringComparison.OrdinalIgnoreCase) >= 0)
                    return child.gameObject;
            }
            return null;
        }
    }
}
