using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace NightPlatform.UI
{
    public struct DawnSummaryData
    {
        public int nightNumber;
        public bool isEndless;
        public int guestsServed;
        public int guestsMissed;
        public int revenueCoins;
        public int tipsCoins;
        public int discoveryBonusCoins;
        public float reputationStars;
        public List<string> newlyDiscoveredRecipes;
        public List<string> storyUpdates;
        public bool reachedCampaignFinale;
    }

    public class DawnSummaryView : MonoBehaviour
    {
        [SerializeField] private GameObject overlayRoot;
        [SerializeField] private Text titleText;
        [SerializeField] private Text statsText;
        [SerializeField] private Text discoveriesText;
        [SerializeField] private Text storyNotesText;
        [SerializeField] private Button continueButton;
        [SerializeField] private Text continueButtonLabel;

        [Header("Cozy Animations (Optional)")]
        [SerializeField] private ModalTransitionAnimator modalAnimator;

        [Header("Open Barista Journal Ledger (Optional)")]
        [SerializeField] private Text starsBadgeText;
        [SerializeField] private Text guestsValueText;
        [SerializeField] private Text revenueValueText;
        [SerializeField] private Text tipsValueText;
        [SerializeField] private Text discoveryValueText;
        [SerializeField] private Text totalValueText;

        private const float CoinRollDurationSeconds = 0.75f;

        private readonly StringBuilder _statsBuilder = new StringBuilder(256);
        private Coroutine _coinRollCoroutine;

        private bool HasJournalLedgerFields =>
            starsBadgeText != null ||
            guestsValueText != null ||
            revenueValueText != null ||
            tipsValueText != null ||
            discoveryValueText != null ||
            totalValueText != null;

        public bool IsOpen => overlayRoot != null && overlayRoot.activeSelf;

        public event Action OnContinueClicked;

        private void Awake()
        {
            if (continueButton != null)
            {
                continueButton.onClick.AddListener(() => OnContinueClicked?.Invoke());
                if (continueButton.GetComponent<TactileFeelAnimator>() == null)
                    continueButton.gameObject.AddComponent<TactileFeelAnimator>();
            }
        }

        private void OnDisable()
        {
            StopCoinRoll();
        }

        public void Show(DawnSummaryData data)
        {
            ModalTransitionAnimator animator = ResolveModalAnimator();

            if (overlayRoot != null)
                overlayRoot.SetActive(true);

            if (animator != null)
                animator.PlayOpen();

            if (titleText != null)
            {
                if (data.reachedCampaignFinale)
                    titleText.text = "Рассвет после 12-й ночи · Финал истории";
                else if (data.isEndless)
                    titleText.text = $"Рассвет · Бесконечная ночь {data.nightNumber}";
                else
                    titleText.text = $"Рассвет · Итоги ночи {data.nightNumber}/12";
            }

            StopCoinRoll();
            bool hasStatTargets = statsText != null || HasJournalLedgerFields;
            if (hasStatTargets)
            {
                bool hasCoinsToRoll = data.revenueCoins > 0 || data.tipsCoins > 0 || data.discoveryBonusCoins > 0;
                if (hasCoinsToRoll && isActiveAndEnabled && overlayRoot != null && overlayRoot.activeInHierarchy)
                {
                    ApplyStatsDisplay(data, 0, 0, 0);
                    _coinRollCoroutine = StartCoroutine(AnimateCoinCounters(data));
                }
                else
                {
                    ApplyStatsDisplay(data, data.revenueCoins, data.tipsCoins, data.discoveryBonusCoins);
                }
            }

            if (discoveriesText != null)
            {
                if (data.newlyDiscoveredRecipes != null && data.newlyDiscoveredRecipes.Count > 0)
                {
                    discoveriesText.text = "Новые рецепты в книге:\n• " + string.Join("\n• ", data.newlyDiscoveredRecipes);
                }
                else
                {
                    discoveriesText.text = "Новых рецептов сегодня не открыто — пробуйте смелые сочетания!";
                }
            }

            if (storyNotesText != null)
            {
                var sb = new StringBuilder();
                if (data.storyUpdates != null && data.storyUpdates.Count > 0)
                {
                    sb.AppendLine("Заметки ночи:");
                    for (int i = 0; i < data.storyUpdates.Count; i++)
                        sb.AppendLine($"• {data.storyUpdates[i]}");
                }
                if (data.reachedCampaignFinale)
                {
                    sb.AppendLine("Все 12 ночей позади! Впереди открыт Бесконечный режим с уютными случайными ночами.");
                }
                if (sb.Length == 0)
                    sb.Append("Тихий рассвет на перроне. Кофемашина остывает до следующего вечера.");

                storyNotesText.text = sb.ToString().TrimEnd();
            }

            if (continueButtonLabel != null)
            {
                continueButtonLabel.text = data.reachedCampaignFinale
                    ? "В бесконечный режим →"
                    : "К следующей ночи →";
            }
        }

        public void Hide()
        {
            StopCoinRoll();

            if (overlayRoot != null)
                overlayRoot.SetActive(false);
        }

        private ModalTransitionAnimator ResolveModalAnimator()
        {
            if (modalAnimator == null && overlayRoot != null)
            {
                modalAnimator = overlayRoot.GetComponent<ModalTransitionAnimator>();
                if (modalAnimator == null)
                    modalAnimator = overlayRoot.GetComponentInChildren<ModalTransitionAnimator>(true);
                if (modalAnimator == null)
                {
                    modalAnimator = overlayRoot.AddComponent<ModalTransitionAnimator>();
                    modalAnimator.Configure(ModalAnimStyle.FadeScaleCard);
                }
            }

            return modalAnimator;
        }

        private void StopCoinRoll()
        {
            if (_coinRollCoroutine != null)
            {
                StopCoroutine(_coinRollCoroutine);
                _coinRollCoroutine = null;
            }
        }

        private IEnumerator AnimateCoinCounters(DawnSummaryData data)
        {
            float elapsed = 0f;
            int lastRevenue = -1;
            int lastTips = -1;
            int lastBonus = -1;

            while (elapsed < CoinRollDurationSeconds)
            {
                yield return null;
                if (statsText == null && !HasJournalLedgerFields)
                {
                    _coinRollCoroutine = null;
                    yield break;
                }

                elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                float t = Mathf.Clamp01(elapsed / CoinRollDurationSeconds);
                float inv = 1f - t;
                float ease = 1f - (inv * inv * inv);

                int currentRevenue = Mathf.RoundToInt(data.revenueCoins * ease);
                int currentTips = Mathf.RoundToInt(data.tipsCoins * ease);
                int currentBonus = Mathf.RoundToInt(data.discoveryBonusCoins * ease);

                if (currentRevenue != lastRevenue || currentTips != lastTips || currentBonus != lastBonus)
                {
                    lastRevenue = currentRevenue;
                    lastTips = currentTips;
                    lastBonus = currentBonus;
                    ApplyStatsDisplay(data, currentRevenue, currentTips, currentBonus);
                }
            }

            if (statsText != null || HasJournalLedgerFields)
                ApplyStatsDisplay(data, data.revenueCoins, data.tipsCoins, data.discoveryBonusCoins);

            _coinRollCoroutine = null;
        }

        private void ApplyStatsDisplay(DawnSummaryData data, int revenueCoins, int tipsCoins, int discoveryBonusCoins)
        {
            int total = revenueCoins + tipsCoins + discoveryBonusCoins;

            if (starsBadgeText != null)
                starsBadgeText.text = FormatStarsBadge(data.reputationStars);

            if (guestsValueText != null)
            {
                guestsValueText.text = data.guestsMissed > 0
                    ? $"{data.guestsServed}  (ушли: {data.guestsMissed})"
                    : data.guestsServed.ToString(CultureInfo.InvariantCulture);
            }

            if (revenueValueText != null)
                revenueValueText.text = $"₽ {revenueCoins}";

            if (tipsValueText != null)
                tipsValueText.text = $"₽ {tipsCoins}";

            if (discoveryValueText != null)
                discoveryValueText.text = $"₽ {discoveryBonusCoins}";

            if (totalValueText != null)
                totalValueText.text = $"₽ {total}";

            if (statsText != null)
                statsText.text = FormatStatsText(data, revenueCoins, tipsCoins, discoveryBonusCoins);
        }

        private static string FormatStarsBadge(float reputationStars)
        {
            float clamped = Mathf.Clamp(reputationStars, 0f, 5f);
            int filled = Mathf.Clamp(Mathf.RoundToInt(clamped), 0, 5);
            string stars = new string('★', filled) + new string('☆', 5 - filled);
            string score = clamped.ToString("0.0", CultureInfo.InvariantCulture).Replace('.', ',');
            return $"{stars}  {score}";
        }

        private string FormatStatsText(DawnSummaryData data, int revenueCoins, int tipsCoins, int discoveryBonusCoins)
        {
            int total = revenueCoins + tipsCoins + discoveryBonusCoins;
            _statsBuilder.Clear();
            _statsBuilder.AppendLine($"Обслужено гостей: {data.guestsServed}");
            if (data.guestsMissed > 0)
                _statsBuilder.AppendLine($"Спешили на поезд (ушли): {data.guestsMissed}");
            _statsBuilder.AppendLine($"Выручка за напитки: ₽ {revenueCoins}");
            _statsBuilder.AppendLine($"Чаевые: ₽ {tipsCoins}");
            if (data.discoveryBonusCoins > 0)
                _statsBuilder.AppendLine($"Бонус за новые рецепты: ₽ {discoveryBonusCoins}");
            _statsBuilder.AppendLine($"Итого за смену: ₽ {total}");
            _statsBuilder.Append($"Рейтинг кофейни: ★ {data.reputationStars:0.0}");
            return _statsBuilder.ToString();
        }
    }
}
