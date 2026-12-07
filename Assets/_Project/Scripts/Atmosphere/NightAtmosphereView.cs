using System;
using System.Collections;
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

        [Header("Visible Decor Slots")]
        [SerializeField] private GameObject fairyLightsVisual;
        [SerializeField] private GameObject plantsVisual;
        [SerializeField] private GameObject neonSignVisual;
        [SerializeField] private GameObject curtainsVisual;
        [SerializeField] private GameObject vinylPlayerVisual;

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

        private Coroutine _trainSweepRoutine;
        private Coroutine _catBubbleRoutine;
        private float _lampBaseIntensity = 1.15f;

        private static readonly Color DeepNightGlobal = new Color(0.24f, 0.30f, 0.52f, 1f);
        private static readonly Color PreDawnGlobal = new Color(0.58f, 0.56f, 0.72f, 1f);

        public event Action OnCatPetted;

        private void Awake()
        {
            if (counterWarmLamp != null)
                _lampBaseIntensity = counterWarmLamp.intensity;

            if (petCatButton != null)
                petCatButton.onClick.AddListener(PetCat);

            if (catReactionBubble != null)
                catReactionBubble.SetActive(false);

            if (trainHeadlight != null)
                trainHeadlight.intensity = 0f;
        }

        private void Update()
        {
            // Subtle cozy warm lamp flicker
            if (counterWarmLamp != null)
            {
                float wave = Mathf.Sin(Time.time * 2.1f) * 0.03f + Mathf.Sin(Time.time * 5.3f) * 0.015f;
                counterWarmLamp.intensity = Mathf.Max(0.4f, _lampBaseIntensity + wave);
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
        }

        public void SetNightProgress(float normalizedProgress)
        {
            if (globalNightLight == null) return;
            // Stay deep night until 75% (around 03:15), then soften subtly toward dawn at 05:00
            float dawnT = Mathf.InverseLerp(0.75f, 1.0f, Mathf.Clamp01(normalizedProgress));
            globalNightLight.color = Color.Lerp(DeepNightGlobal, PreDawnGlobal, dawnT);
            globalNightLight.intensity = Mathf.Lerp(0.38f, 0.65f, dawnT);
        }

        public void TriggerTrainPass(int trainIndex)
        {
            if (trainHeadlight == null) return;
            if (_trainSweepRoutine != null)
                StopCoroutine(_trainSweepRoutine);
            _trainSweepRoutine = StartCoroutine(TrainSweepCoroutine());
        }

        public void RefreshDecor(ShopService shopService)
        {
            if (shopService == null) return;

            bool hasFairy = shopService.IsUpgradeOwned("decor_fairy_lights");
            if (fairyLightsVisual != null) fairyLightsVisual.SetActive(hasFairy);
            if (fairyLightsLight != null) fairyLightsLight.enabled = hasFairy;

            if (plantsVisual != null)
                plantsVisual.SetActive(shopService.IsUpgradeOwned("decor_plants"));
            if (neonSignVisual != null)
                neonSignVisual.SetActive(shopService.IsUpgradeOwned("decor_neon_sign"));
            if (curtainsVisual != null)
                curtainsVisual.SetActive(shopService.IsUpgradeOwned("decor_curtains"));
            if (vinylPlayerVisual != null)
                vinylPlayerVisual.SetActive(shopService.IsUpgradeOwned("equip_vinyl_player"));

            bool hasCat = shopService.HasStoryReward("reward_station_cat");
            if (stationCatRoot != null)
                stationCatRoot.SetActive(hasCat);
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
