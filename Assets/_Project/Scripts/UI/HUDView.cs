using System;
using NightPlatform.Data;
using UnityEngine;
using UnityEngine.UI;

namespace NightPlatform.UI
{
    public class HUDView : MonoBehaviour
    {
        [Header("Status Texts")]
        [SerializeField] private Text clockText;
        [SerializeField] private Text nightText;
        [SerializeField] private Text weatherText;
        [SerializeField] private Text reputationText;
        [SerializeField] private Text moneyText;
        [SerializeField] private Text queueText;
        [SerializeField] private GameObject queueBadgeRoot;
        [SerializeField] private Text eventBannerText;

        [Header("Brass & Wood Visuals (Optional)")]
        [SerializeField] private SplitFlapClockView splitFlapClock;
        [SerializeField] private Image weatherIconImage;
        [SerializeField] private Sprite clearIcon;
        [SerializeField] private Sprite rainIcon;
        [SerializeField] private Sprite fogIcon;
        [SerializeField] private Sprite snowIcon;

        [Header("Action Buttons")]
        [SerializeField] private Button recipeBookButton;
        [SerializeField] private Button shopButton;
        [SerializeField] private Button pauseButton;

        public event Action OnRecipeBookClicked;
        public event Action OnShopClicked;
        public event Action OnPauseClicked;

        private void Awake()
        {
            if (recipeBookButton != null)
                recipeBookButton.onClick.AddListener(() => OnRecipeBookClicked?.Invoke());
            if (shopButton != null)
                shopButton.onClick.AddListener(() => OnShopClicked?.Invoke());
            if (pauseButton != null)
                pauseButton.onClick.AddListener(() => OnPauseClicked?.Invoke());
        }

        public void SetClock(string formattedTime)
        {
            string resolved = string.IsNullOrEmpty(formattedTime) ? "22:00" : formattedTime;
            if (clockText != null)
                clockText.text = resolved;
            if (splitFlapClock != null)
                splitFlapClock.SetTime(resolved);
        }

        public void SetNight(int nightNumber, bool isEndless, string nightTitle = null)
        {
            if (nightText == null) return;
            if (isEndless)
            {
                nightText.text = $"Бесконечная ночь {nightNumber}";
            }
            else
            {
                nightText.text = string.IsNullOrEmpty(nightTitle)
                    ? $"Ночь {nightNumber}/12"
                    : $"Ночь {nightNumber}/12 · {nightTitle}";
            }
        }

        public void SetWeather(WeatherType weather)
        {
            if (weatherText != null)
                weatherText.text = FormatWeather(weather);

            if (weatherIconImage != null)
            {
                Sprite icon = ResolveWeatherIcon(weather);
                weatherIconImage.sprite = icon;
                weatherIconImage.preserveAspect = true;
                weatherIconImage.enabled = icon != null;
            }
        }

        private Sprite ResolveWeatherIcon(WeatherType weather)
        {
            switch (weather)
            {
                case WeatherType.Clear: return clearIcon;
                case WeatherType.Rain: return rainIcon;
                case WeatherType.Fog: return fogIcon;
                case WeatherType.Snowstorm: return snowIcon;
                default: return clearIcon;
            }
        }

        public void SetEvent(NightEventType eventType)
        {
            if (eventBannerText == null) return;
            string label = FormatEvent(eventType);
            eventBannerText.gameObject.SetActive(!string.IsNullOrEmpty(label));
            eventBannerText.text = label;
        }

        public void SetReputation(float stars)
        {
            if (reputationText != null)
                reputationText.text = $"★ {stars:0.0}";
        }

        public void SetMoney(int coins)
        {
            if (moneyText != null)
                moneyText.text = $"₽ {coins:N0}".Replace(',', ' ');
        }

        public void SetQueueCount(int waitingCount)
        {
            if (queueBadgeRoot != null)
                queueBadgeRoot.SetActive(waitingCount > 0);
            if (queueText != null)
                queueText.text = waitingCount > 0 ? $"У входа: {waitingCount}" : "У входа тихо";
        }

        public void SetShopButtonInteractable(bool interactable)
        {
            if (shopButton != null)
                shopButton.interactable = interactable;
        }

        public static string FormatWeather(WeatherType weather)
        {
            switch (weather)
            {
                case WeatherType.Clear: return "✦ Ясная ночь";
                case WeatherType.Rain: return "☂ Дождь";
                case WeatherType.Fog: return "≈ Густой туман";
                case WeatherType.Snowstorm: return "❄ Метель";
                default: return "✦ Ночь";
            }
        }

        public static string FormatEvent(NightEventType eventType)
        {
            switch (eventType)
            {
                case NightEventType.DelayedExpress: return "Событие: Задержка скорого №14";
                case NightEventType.RushHour: return "Событие: Час пик ночных электричек";
                case NightEventType.QuietSnowfall: return "Событие: Тихий снегопад";
                default: return string.Empty;
            }
        }
    }
}
