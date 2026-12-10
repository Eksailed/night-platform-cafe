using System;
using System.Collections.Generic;
using NightPlatform.Data;
using NightPlatform.Economy;
using UnityEngine;
using UnityEngine.UI;

namespace NightPlatform.UI
{
    public class ShopOverlayView : MonoBehaviour
    {
        [Header("Root & Header")]
        [SerializeField] private GameObject overlayRoot;
        [SerializeField] private Text titleText;
        [SerializeField] private Text subtitleText;
        [SerializeField] private Text walletText;

        [Header("List & Controls")]
        [SerializeField] private Transform itemsContainer;
        [SerializeField] private Button startShiftButton;
        [SerializeField] private Button closeButton;
        [SerializeField] private Toggle simplifiedBrewToggle;
        [SerializeField] private Sprite uiWhiteSprite;

        [Header("Parchment & Brass Styling (Optional)")]
        [SerializeField] private Sprite rowCardSprite;
        [SerializeField] private Sprite actionButtonSprite;
        [SerializeField] private Color rowTextColor = new Color(0.20f, 0.14f, 0.09f, 1f);

        private Font _cachedFont;
        private bool _suppressToggleCallback;

        public bool IsOpen => overlayRoot != null && overlayRoot.activeSelf;

        public event Action<UpgradeSO> OnPurchaseRequested;
        public event Action OnStartShiftClicked;
        public event Action OnCloseClicked;
        public event Action<bool> OnSimplifiedBrewToggled;

        private void Awake()
        {
            _cachedFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            if (startShiftButton != null)
                startShiftButton.onClick.AddListener(() => OnStartShiftClicked?.Invoke());
            if (closeButton != null)
                closeButton.onClick.AddListener(() => OnCloseClicked?.Invoke());
            if (simplifiedBrewToggle != null)
            {
                simplifiedBrewToggle.onValueChanged.AddListener(val =>
                {
                    if (!_suppressToggleCallback)
                        OnSimplifiedBrewToggled?.Invoke(val);
                });
            }
        }

        public void Open(
            bool isPrepMode,
            string nightHeader,
            string forecastInfo,
            int balance,
            IReadOnlyList<UpgradeSO> purchasableUpgrades,
            ShopService shopService,
            bool simplifiedBrewing)
        {
            if (overlayRoot != null)
                overlayRoot.SetActive(true);

            if (titleText != null)
                titleText.text = isPrepMode ? $"Подготовка к смене · {nightHeader}" : "Магазин кофейни";

            if (subtitleText != null)
                subtitleText.text = string.IsNullOrEmpty(forecastInfo)
                    ? "Откройте новые ингредиенты, оборудование и уютный декор."
                    : forecastInfo;

            if (startShiftButton != null)
                startShiftButton.gameObject.SetActive(isPrepMode);
            if (closeButton != null)
                closeButton.gameObject.SetActive(!isPrepMode);

            if (simplifiedBrewToggle != null)
            {
                _suppressToggleCallback = true;
                simplifiedBrewToggle.isOn = simplifiedBrewing;
                _suppressToggleCallback = false;
            }

            Refresh(balance, purchasableUpgrades, shopService);
        }

        public void Refresh(int balance, IReadOnlyList<UpgradeSO> purchasableUpgrades, ShopService shopService)
        {
            if (walletText != null)
                walletText.text = $"Касса: ₽ {balance:N0}".Replace(',', ' ');

            if (itemsContainer == null) return;
            for (int i = itemsContainer.childCount - 1; i >= 0; i--)
                Destroy(itemsContainer.GetChild(i).gameObject);

            if (purchasableUpgrades == null) return;

            for (int i = 0; i < purchasableUpgrades.Count; i++)
            {
                UpgradeSO upgrade = purchasableUpgrades[i];
                if (upgrade == null || upgrade.isStoryOnly)
                    continue;

                bool owned = shopService != null && shopService.IsUpgradeOwned(upgrade.id);
                bool canAfford = !owned && balance >= upgrade.cost;
                CreateUpgradeRow(upgrade, owned, canAfford);
            }
        }

        public void Close()
        {
            if (overlayRoot != null)
                overlayRoot.SetActive(false);
        }

        private void CreateUpgradeRow(UpgradeSO upgrade, bool owned, bool canAfford)
        {
            var row = new GameObject($"ShopRow_{upgrade.id}", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            row.transform.SetParent(itemsContainer, false);

            var layoutElement = row.GetComponent<LayoutElement>();
            layoutElement.minHeight = 114f;
            layoutElement.preferredHeight = 118f;

            bool useParchmentCard = rowCardSprite != null;

            var rowBg = row.GetComponent<Image>();
            if (useParchmentCard)
            {
                rowBg.sprite = rowCardSprite;
                rowBg.type = Image.Type.Sliced;
                rowBg.color = owned
                    ? new Color(0.90f, 0.95f, 0.88f, 1f)
                    : Color.white;
            }
            else
            {
                if (uiWhiteSprite != null) rowBg.sprite = uiWhiteSprite;
                rowBg.color = owned
                    ? new Color(0.18f, 0.25f, 0.20f, 0.92f)
                    : new Color(0.17f, 0.14f, 0.13f, 0.95f);
            }

            var hlg = row.GetComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(20, 20, 12, 12);
            hlg.spacing = 18f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;

            // Info column
            var infoGo = new GameObject("Info", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            infoGo.transform.SetParent(row.transform, false);
            var infoLe = infoGo.GetComponent<LayoutElement>();
            infoLe.flexibleWidth = 1f;
            var vlg = infoGo.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 4f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            Font font = _cachedFont != null ? _cachedFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            var nameGo = new GameObject("Name", typeof(RectTransform), typeof(Text));
            nameGo.transform.SetParent(infoGo.transform, false);
            var nameText = nameGo.GetComponent<Text>();
            nameText.font = font;
            nameText.fontSize = 25;
            nameText.fontStyle = FontStyle.Bold;
            nameText.color = useParchmentCard
                ? rowTextColor
                : new Color(0.97f, 0.91f, 0.80f, 1f);
            nameText.text = $"[{FormatCategory(upgrade.type)}] {upgrade.displayName}";

            var descGo = new GameObject("Desc", typeof(RectTransform), typeof(Text));
            descGo.transform.SetParent(infoGo.transform, false);
            var descText = descGo.GetComponent<Text>();
            descText.font = font;
            descText.fontSize = 20;
            descText.color = useParchmentCard
                ? Color.Lerp(rowTextColor, new Color(0.42f, 0.33f, 0.24f, 1f), 0.45f)
                : new Color(0.78f, 0.72f, 0.65f, 1f);
            descText.text = BuildDescription(upgrade);

            // Buy Button (>= 110px touch friendly)
            var btnGo = new GameObject("BuyButton", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            btnGo.transform.SetParent(row.transform, false);
            var btnLe = btnGo.GetComponent<LayoutElement>();
            btnLe.minWidth = 220f;
            btnLe.preferredWidth = 240f;
            btnLe.minHeight = 90f;

            var btnImg = btnGo.GetComponent<Image>();
            if (actionButtonSprite != null)
            {
                btnImg.sprite = actionButtonSprite;
                btnImg.type = Image.Type.Sliced;
            }
            else if (uiWhiteSprite != null)
            {
                btnImg.sprite = uiWhiteSprite;
            }

            if (useParchmentCard || actionButtonSprite != null)
            {
                btnImg.color = owned
                    ? new Color(0.32f, 0.46f, 0.34f, 0.95f)
                    : (canAfford
                        ? new Color(0.20f, 0.56f, 0.39f, 1f)
                        : new Color(0.46f, 0.39f, 0.32f, 0.85f));
            }
            else
            {
                btnImg.color = owned
                    ? new Color(0.28f, 0.44f, 0.30f, 1f)
                    : (canAfford ? new Color(0.78f, 0.52f, 0.20f, 1f) : new Color(0.32f, 0.28f, 0.26f, 0.85f));
            }

            var btnLabelGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            btnLabelGo.transform.SetParent(btnGo.transform, false);
            var btnLabelRt = btnLabelGo.GetComponent<RectTransform>();
            btnLabelRt.anchorMin = Vector2.zero;
            btnLabelRt.anchorMax = Vector2.one;
            btnLabelRt.offsetMin = Vector2.zero;
            btnLabelRt.offsetMax = Vector2.zero;

            var btnText = btnLabelGo.GetComponent<Text>();
            btnText.font = font;
            btnText.fontSize = 23;
            btnText.fontStyle = FontStyle.Bold;
            btnText.alignment = TextAnchor.MiddleCenter;
            btnText.color = new Color(0.99f, 0.96f, 0.90f, 1f);
            btnText.text = owned ? "✓ Куплено" : $"Купить · ₽ {upgrade.cost}";

            var btn = btnGo.GetComponent<Button>();
            btn.interactable = canAfford;
            UpgradeSO captured = upgrade;
            btn.onClick.AddListener(() => OnPurchaseRequested?.Invoke(captured));
        }

        private static string FormatCategory(UpgradeType type)
        {
            switch (type)
            {
                case UpgradeType.Ingredient: return "Ингредиент";
                case UpgradeType.Equipment: return "Оборудование";
                case UpgradeType.Decor: return "Декор";
                case UpgradeType.Music: return "Музыка";
                default: return "Улучшение";
            }
        }

        private static string BuildDescription(UpgradeSO upgrade)
        {
            string desc = upgrade.description ?? string.Empty;
            if (upgrade.tipBonusPercent > 0.001f)
                desc += $" (+{Mathf.RoundToInt(upgrade.tipBonusPercent * 100f)}% к чаевым)";
            if (upgrade.brewSweetSpotBonus > 0.001f)
                desc += $" (золотая зона +{Mathf.RoundToInt(upgrade.brewSweetSpotBonus * 100f)}%)";
            return desc.Trim();
        }
    }
}
