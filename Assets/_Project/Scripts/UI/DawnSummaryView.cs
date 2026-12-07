using System;
using System.Collections.Generic;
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

        public bool IsOpen => overlayRoot != null && overlayRoot.activeSelf;

        public event Action OnContinueClicked;

        private void Awake()
        {
            if (continueButton != null)
                continueButton.onClick.AddListener(() => OnContinueClicked?.Invoke());
        }

        public void Show(DawnSummaryData data)
        {
            if (overlayRoot != null)
                overlayRoot.SetActive(true);

            if (titleText != null)
            {
                if (data.reachedCampaignFinale)
                    titleText.text = "Рассвет после 12-й ночи · Финал истории";
                else if (data.isEndless)
                    titleText.text = $"Рассвет · Бесконечная ночь {data.nightNumber}";
                else
                    titleText.text = $"Рассвет · Итоги ночи {data.nightNumber}/12";
            }

            if (statsText != null)
            {
                int total = data.revenueCoins + data.tipsCoins + data.discoveryBonusCoins;
                var sb = new StringBuilder();
                sb.AppendLine($"Обслужено гостей: {data.guestsServed}");
                if (data.guestsMissed > 0)
                    sb.AppendLine($"Спешили на поезд (ушли): {data.guestsMissed}");
                sb.AppendLine($"Выручка за напитки: ₽ {data.revenueCoins}");
                sb.AppendLine($"Чаевые: ₽ {data.tipsCoins}");
                if (data.discoveryBonusCoins > 0)
                    sb.AppendLine($"Бонус за новые рецепты: ₽ {data.discoveryBonusCoins}");
                sb.AppendLine($"Итого за смену: ₽ {total}");
                sb.Append($"Рейтинг кофейни: ★ {data.reputationStars:0.0}");
                statsText.text = sb.ToString();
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
            if (overlayRoot != null)
                overlayRoot.SetActive(false);
        }
    }
}
