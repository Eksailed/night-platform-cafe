using System;
using System.Collections;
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

        private Coroutine _trainSweepRoutine;
        private Coroutine _catBubbleRoutine;
        private float _lampBaseIntensity = 1.15f;
        private float _fairyLightBaseIntensity = 0.85f;

        private Color _neonBaseColor = Color.white;
        private Color _fairyGraphicBaseColor = Color.white;
        private Color _heaterGlowBaseColor = Color.white;
        private bool _glowBaseColorsCaptured;

        private static readonly Color DeepNightGlobal = new Color(0.24f, 0.30f, 0.52f, 1f);
        private static readonly Color PreDawnGlobal = new Color(0.58f, 0.56f, 0.72f, 1f);

        public event Action OnCatPetted;

        private void Awake()
        {
            if (counterWarmLamp != null)
                _lampBaseIntensity = counterWarmLamp.intensity;
            if (fairyLightsLight != null)
                _fairyLightBaseIntensity = fairyLightsLight.intensity;

            CaptureGlowBaseColors();

            if (petCatButton != null)
                petCatButton.onClick.AddListener(PetCat);

            if (catReactionBubble != null)
                catReactionBubble.SetActive(false);

            if (trainHeadlight != null)
                trainHeadlight.intensity = 0f;
        }

        private void Update()
        {
            float now = Time.time;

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

            // Continuous cozy vinyl record spin when turntable is active
            if (vinylDiscTransform != null)
            {
                bool vinylActive = vinylPlayerVisual != null
                    ? vinylPlayerVisual.activeInHierarchy
                    : vinylDiscTransform.gameObject.activeInHierarchy;
                if (vinylActive)
                    vinylDiscTransform.Rotate(0f, 0f, -vinylSpinDegreesPerSecond * Time.deltaTime);
            }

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
                    float shimmer = 0.86f + 0.10f * Mathf.Sin(now * 2.4f + 0.5f) + 0.04f * Mathf.Sin(now * 5.1f);
                    ApplyGlowPulse(fairyLightsGraphic, _fairyGraphicBaseColor, shimmer);
                }

                if (heaterGlowGraphic != null && heaterGlowGraphic.gameObject.activeInHierarchy)
                {
                    float warmth = 0.80f + 0.16f * (0.5f + 0.5f * Mathf.Sin(now * 1.35f)) + 0.04f * Mathf.Sin(now * 3.8f);
                    ApplyGlowPulse(heaterGlowGraphic, _heaterGlowBaseColor, warmth);
                }
            }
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

            if (catReactionBubble != null)
            {
                if (_catBubbleRoutine != null)
                    StopCoroutine(_catBubbleRoutine);
                _catBubbleRoutine = StartCoroutine(ShowCatPurrBubble());
            }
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
