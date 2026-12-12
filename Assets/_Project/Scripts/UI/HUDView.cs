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
        public event Action OnJournalClicked;

        // Dynamically built Position A round brass HUD Journal button + Shift Event banner
        private GameObject _journalPillRoot;
        private Button _journalButton;
        private Image _journalBgImage;
        private Image _journalBadgeBgImage;
        private Text _journalLabelText;
        private GameObject _dynamicEventRoot;
        private Text _dynamicEventText;

        private void Awake()
        {
            if (recipeBookButton != null)
                recipeBookButton.onClick.AddListener(() => OnRecipeBookClicked?.Invoke());
            if (shopButton != null)
                shopButton.onClick.AddListener(() => OnShopClicked?.Invoke());
            if (pauseButton != null)
                pauseButton.onClick.AddListener(() => OnPauseClicked?.Invoke());
            EnsureJournalHudBuilt();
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
            bool hasGraphicIcon = false;
            if (weatherIconImage != null)
            {
                Sprite icon = ResolveWeatherIcon(weather);
                weatherIconImage.sprite = icon;
                weatherIconImage.preserveAspect = true;
                weatherIconImage.enabled = icon != null;
                hasGraphicIcon = icon != null;
            }

            if (weatherText != null)
                weatherText.text = FormatWeather(weather, includeSymbol: !hasGraphicIcon);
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
            {
                bool hasSiblingIcon = reputationText.transform.parent != null &&
                                      reputationText.transform.parent.GetComponentsInChildren<Image>(true).Length > 1;
                reputationText.text = hasSiblingIcon ? $"{stars:0.0}" : $"★ {stars:0.0}";
            }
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

        public void SetJournalButtonVisible(bool visible)
        {
            EnsureJournalHudBuilt();
            if (_journalPillRoot != null)
                _journalPillRoot.SetActive(visible);
        }

        public void SetJournalQuestBadge(int completed, int total)
        {
            EnsureJournalHudBuilt();
            if (_journalLabelText == null)
                return;

            bool allDone = total > 0 && completed >= total;
            _journalLabelText.text = $"{completed}/{total}";

            if (_journalBadgeBgImage != null)
            {
                _journalBadgeBgImage.color = allDone
                    ? new Color(0.18f, 0.50f, 0.25f, 0.98f)
                    : new Color(0.68f, 0.16f, 0.14f, 0.98f);
            }
        }

        public void SetDynamicShiftEventBanner(bool active, string title, string shortRule, float remainingSeconds)
        {
            EnsureJournalHudBuilt();
            if (_dynamicEventRoot == null)
                return;

            _dynamicEventRoot.SetActive(active);
            if (!active || _dynamicEventText == null)
                return;

            int secs = Mathf.Max(0, Mathf.CeilToInt(remainingSeconds));
            string timeStr = $"{secs / 60:00}:{secs % 60:00}";
            _dynamicEventText.text = string.IsNullOrEmpty(shortRule)
                ? $"✦ {title} · {timeStr}"
                : $"✦ {title} — {shortRule} · {timeStr}";
        }

        private void EnsureJournalHudBuilt()
        {
            if (_journalPillRoot != null)
                return;

            Transform hudBarParent = recipeBookButton != null ? recipeBookButton.transform.parent : transform;
            Canvas rootCanvas = GetComponentInParent<Canvas>();
            Transform canvasHost = rootCanvas != null ? rootCanvas.transform : transform;
            Font font = UiFontProvider.GetFont();

            // Position A: 4th round antique-brass icon button directly inside the top-right HUD HorizontalLayoutGroup!
            _journalPillRoot = new GameObject("BaristaJournalHudBtn", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            _journalPillRoot.transform.SetParent(hudBarParent, false);
            if (recipeBookButton != null)
                _journalPillRoot.transform.SetSiblingIndex(recipeBookButton.transform.GetSiblingIndex());

            float btnSize = 84f;
            if (recipeBookButton != null)
            {
                var refLe = recipeBookButton.GetComponent<LayoutElement>();
                if (refLe != null && refLe.preferredWidth > 32f)
                    btnSize = refLe.preferredWidth;
            }

            var jLe = _journalPillRoot.GetComponent<LayoutElement>();
            jLe.minWidth = btnSize;
            jLe.preferredWidth = btnSize;
            jLe.minHeight = btnSize;
            jLe.preferredHeight = btnSize;
            jLe.flexibleWidth = 0f;
            jLe.flexibleHeight = 0f;

            _journalBgImage = _journalPillRoot.GetComponent<Image>();
            Sprite journalIconSprite = Resources.Load<Sprite>("UI/Journal/ui_journal_hud_btn");
            if (journalIconSprite != null)
            {
                _journalBgImage.sprite = journalIconSprite;
                _journalBgImage.preserveAspect = true;
                _journalBgImage.color = Color.white;
            }
            else
            {
                _journalBgImage.color = new Color(0.72f, 0.54f, 0.24f, 1f);
            }

            _journalButton = _journalPillRoot.GetComponent<Button>();
            _journalButton.targetGraphic = _journalBgImage;
            _journalButton.onClick.AddListener(() => OnJournalClicked?.Invoke());
            _journalPillRoot.AddComponent<TactileFeelAnimator>();

            // Compact crimson/emerald quest counter badge ("0/3") at bottom-right corner of the round medallion
            var badgeGo = new GameObject("QuestCountBadge", typeof(RectTransform), typeof(Image), typeof(Outline));
            badgeGo.transform.SetParent(_journalPillRoot.transform, false);
            var bRt = badgeGo.GetComponent<RectTransform>();
            bRt.anchorMin = new Vector2(0.50f, 0.00f);
            bRt.anchorMax = new Vector2(1.04f, 0.36f);
            bRt.offsetMin = Vector2.zero;
            bRt.offsetMax = Vector2.zero;

            _journalBadgeBgImage = badgeGo.GetComponent<Image>();
            _journalBadgeBgImage.color = new Color(0.68f, 0.16f, 0.14f, 0.98f);
            _journalBadgeBgImage.raycastTarget = false;

            var bOutline = badgeGo.GetComponent<Outline>();
            bOutline.effectColor = new Color(0.95f, 0.80f, 0.44f, 1f);
            bOutline.effectDistance = new Vector2(1.2f, -1.2f);

            var jTextGo = new GameObject("BadgeText", typeof(RectTransform), typeof(Text));
            jTextGo.transform.SetParent(badgeGo.transform, false);
            var jtRt = jTextGo.GetComponent<RectTransform>();
            jtRt.anchorMin = Vector2.zero;
            jtRt.anchorMax = Vector2.one;
            jtRt.offsetMin = new Vector2(2f, 1f);
            jtRt.offsetMax = new Vector2(-2f, -1f);

            _journalLabelText = jTextGo.GetComponent<Text>();
            _journalLabelText.font = font;
            _journalLabelText.fontSize = 14;
            _journalLabelText.fontStyle = FontStyle.Bold;
            _journalLabelText.resizeTextForBestFit = true;
            _journalLabelText.resizeTextMinSize = 10;
            _journalLabelText.resizeTextMaxSize = 14;
            _journalLabelText.alignment = TextAnchor.MiddleCenter;
            _journalLabelText.color = new Color(1.0f, 0.96f, 0.86f, 1f);
            _journalLabelText.raycastTarget = false;
            _journalLabelText.text = "0/3";

            // Dynamic Shift Event live banner pill cleanly centered below top HUD bar (only visible during active event)
            _dynamicEventRoot = new GameObject("DynamicShiftEventBanner", typeof(RectTransform), typeof(Image), typeof(Button), typeof(Outline));
            _dynamicEventRoot.transform.SetParent(canvasHost, false);
            var eRt = _dynamicEventRoot.GetComponent<RectTransform>();
            eRt.anchorMin = new Vector2(0.28f, 0.854f);
            eRt.anchorMax = new Vector2(0.72f, 0.900f);
            eRt.offsetMin = Vector2.zero;
            eRt.offsetMax = Vector2.zero;

            var eBg = _dynamicEventRoot.GetComponent<Image>();
            Sprite ribbonSprite = Resources.Load<Sprite>("UI/Journal/ui_journal_event_ribbon");
            if (ribbonSprite != null)
            {
                eBg.sprite = ribbonSprite;
                eBg.type = Image.Type.Simple;
                eBg.color = Color.white;
            }
            else
            {
                eBg.color = new Color(0.29f, 0.18f, 0.07f, 0.95f);
            }

            var eOutline = _dynamicEventRoot.GetComponent<Outline>();
            eOutline.effectColor = new Color(0.86f, 0.64f, 0.28f, 0.85f);
            eOutline.effectDistance = new Vector2(1.2f, -1.2f);
            eOutline.enabled = ribbonSprite == null;

            var eBtn = _dynamicEventRoot.GetComponent<Button>();
            eBtn.targetGraphic = eBg;
            eBtn.onClick.AddListener(() => OnJournalClicked?.Invoke());

            var eTextGo = new GameObject("EventText", typeof(RectTransform), typeof(Text));
            eTextGo.transform.SetParent(_dynamicEventRoot.transform, false);
            var etRt = eTextGo.GetComponent<RectTransform>();
            etRt.anchorMin = Vector2.zero;
            etRt.anchorMax = Vector2.one;
            etRt.offsetMin = new Vector2(28f, 3f);
            etRt.offsetMax = new Vector2(-28f, -3f);

            _dynamicEventText = eTextGo.GetComponent<Text>();
            _dynamicEventText.font = font;
            _dynamicEventText.fontSize = 15;
            _dynamicEventText.fontStyle = FontStyle.Bold;
            _dynamicEventText.resizeTextForBestFit = true;
            _dynamicEventText.resizeTextMinSize = 11;
            _dynamicEventText.resizeTextMaxSize = 15;
            _dynamicEventText.alignment = TextAnchor.MiddleCenter;
            _dynamicEventText.color = ribbonSprite != null
                ? new Color(0.20f, 0.11f, 0.05f, 1f)
                : new Color(1.0f, 0.92f, 0.66f, 1f);
            _dynamicEventText.raycastTarget = false;

            _dynamicEventRoot.SetActive(false);
        }

        public static string FormatWeather(WeatherType weather, bool includeSymbol = true)
        {
            switch (weather)
            {
                case WeatherType.Clear: return includeSymbol ? "✦ Ясная ночь" : "Ясная ночь";
                case WeatherType.Rain: return includeSymbol ? "☂ Дождь" : "Дождь";
                case WeatherType.Fog: return includeSymbol ? "≈ Густой туман" : "Густой туман";
                case WeatherType.Snowstorm: return includeSymbol ? "❄ Метель" : "Метель";
                default: return includeSymbol ? "✦ Ночь" : "Ночь";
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
