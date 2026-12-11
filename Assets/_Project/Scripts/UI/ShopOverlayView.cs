using System;
using System.Collections;
using System.Collections.Generic;
using NightPlatform.Data;
using NightPlatform.Economy;
using UnityEngine;
using UnityEngine.UI;

namespace NightPlatform.UI
{
    public enum ShopCategoryFilter
    {
        All = 0,
        Ingredients = 1,
        Equipment = 2,
        Decor = 3
    }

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

        [Header("Category Filter Tabs (Optional)")]
        [SerializeField] private Button tabAllButton;
        [SerializeField] private Button tabIngredientsButton;
        [SerializeField] private Button tabEquipmentButton;
        [SerializeField] private Button tabDecorButton;

        [Header("Clipboard Card Styling (Optional)")]
        [SerializeField] private bool useTwoColumnCardGrid = false;
        [SerializeField] private Sprite ownedBadgeSprite;

        [Header("Cozy Animations (Optional)")]
        [SerializeField] private ModalTransitionAnimator modalAnimator;

        private const float CardStaggerStepSeconds = 0.025f;
        private const float CardStaggerMaxDelaySeconds = 0.18f;
        private const float CardFadeDurationSeconds = 0.16f;

        // Variant A / B Palette: Oak Clipboard, Parchment Supply Invoice & Brushed Brass Tabs
        private static readonly Color ActiveTabBrassColor = new Color(0.851f, 0.643f, 0.294f, 1f);     // #D9A44B
        private static readonly Color ActiveTabSepiaTextColor = new Color(0.16f, 0.10f, 0.06f, 1f);    // Dark Sepia
        private static readonly Color InactiveTabWoodColor = new Color(0.231f, 0.149f, 0.094f, 1f);    // #3B2618
        private static readonly Color InactiveTabCreamTextColor = new Color(0.95f, 0.90f, 0.80f, 1f);  // Warm Cream

        private static readonly Color ParchmentOwnedTint = new Color(0.90f, 0.95f, 0.88f, 1f);
        private static readonly Color DarkRowOwnedBg = new Color(0.18f, 0.25f, 0.20f, 0.92f);
        private static readonly Color DarkRowDefaultBg = new Color(0.17f, 0.14f, 0.13f, 0.95f);

        private static readonly Color DarkTitleTextColor = new Color(0.97f, 0.91f, 0.80f, 1f);
        private static readonly Color DarkDescTextColor = new Color(0.78f, 0.72f, 0.65f, 1f);
        private static readonly Color ButtonLabelColor = new Color(0.99f, 0.96f, 0.90f, 1f);

        private static readonly Color BonusPillParchmentBg = new Color(0.82f, 0.91f, 0.80f, 1f);
        private static readonly Color BonusPillParchmentText = new Color(0.13f, 0.36f, 0.20f, 1f);
        private static readonly Color BonusPillDarkBg = new Color(0.16f, 0.34f, 0.23f, 0.95f);
        private static readonly Color BonusPillDarkText = new Color(0.84f, 0.96f, 0.86f, 1f);

        private static readonly Color IconSlotParchmentBg = new Color(0.91f, 0.85f, 0.74f, 0.82f);
        private static readonly Color IconSlotDarkBg = new Color(0.12f, 0.10f, 0.09f, 0.78f);

        private Font _cachedFont;
        private bool _suppressToggleCallback;
        private ShopCategoryFilter _activeFilter = ShopCategoryFilter.All;
        private int _lastBalance;
        private IReadOnlyList<UpgradeSO> _lastPurchasableUpgrades;
        private ShopService _lastShopService;

        private string _lastPurchasedUpgradeId;
        private bool _hasOwnedSnapshot;
        private readonly HashSet<string> _knownOwnedIds = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _newlyOwnedIds = new HashSet<string>(StringComparer.Ordinal);
        private readonly List<CanvasGroup> _staggerCardGroups = new List<CanvasGroup>();
        private Coroutine _cardStaggerCoroutine;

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

            if (tabAllButton != null)
                tabAllButton.onClick.AddListener(() => SelectCategoryFilter(ShopCategoryFilter.All));
            if (tabIngredientsButton != null)
                tabIngredientsButton.onClick.AddListener(() => SelectCategoryFilter(ShopCategoryFilter.Ingredients));
            if (tabEquipmentButton != null)
                tabEquipmentButton.onClick.AddListener(() => SelectCategoryFilter(ShopCategoryFilter.Equipment));
            if (tabDecorButton != null)
                tabDecorButton.onClick.AddListener(() => SelectCategoryFilter(ShopCategoryFilter.Decor));

            EnsureTactileFeel(tabAllButton);
            EnsureTactileFeel(tabIngredientsButton);
            EnsureTactileFeel(tabEquipmentButton);
            EnsureTactileFeel(tabDecorButton);
            EnsureTactileFeel(startShiftButton);
            EnsureTactileFeel(closeButton);

            ApplyTabVisuals();
        }

        private void OnDisable()
        {
            StopCardStagger();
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
            ModalTransitionAnimator animator = ResolveModalAnimator();

            if (overlayRoot != null)
                overlayRoot.SetActive(true);

            if (animator != null)
                animator.PlayOpen();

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

            _lastPurchasedUpgradeId = null;
            _hasOwnedSnapshot = false;
            _knownOwnedIds.Clear();
            _newlyOwnedIds.Clear();

            _activeFilter = ShopCategoryFilter.All;
            ApplyTabVisuals();
            RefreshInternal(balance, purchasableUpgrades, shopService, animateCardStagger: true);
            ResetScrollToTop();
        }

        public void Refresh(int balance, IReadOnlyList<UpgradeSO> purchasableUpgrades, ShopService shopService)
        {
            RefreshInternal(balance, purchasableUpgrades, shopService, animateCardStagger: !_hasOwnedSnapshot);
        }

        private void RefreshInternal(
            int balance,
            IReadOnlyList<UpgradeSO> purchasableUpgrades,
            ShopService shopService,
            bool animateCardStagger)
        {
            _lastBalance = balance;
            _lastPurchasableUpgrades = purchasableUpgrades;
            _lastShopService = shopService;

            UpdateOwnedTransitionSnapshot(purchasableUpgrades, shopService);

            if (walletText != null)
                walletText.text = $"Касса: ₽ {balance:N0}".Replace(',', ' ');

            ApplyTabVisuals();
            RebuildFilteredList(animateCardStagger && _newlyOwnedIds.Count == 0);

            _lastPurchasedUpgradeId = null;
            _newlyOwnedIds.Clear();
        }

        public void Close()
        {
            StopCardStagger();
            _lastPurchasedUpgradeId = null;
            _newlyOwnedIds.Clear();

            if (overlayRoot != null)
                overlayRoot.SetActive(false);
        }

        private void SelectCategoryFilter(ShopCategoryFilter filter)
        {
            _activeFilter = filter;
            _lastPurchasedUpgradeId = null;
            _newlyOwnedIds.Clear();
            ApplyTabVisuals();
            RebuildFilteredList(animateCardStagger: true);
            ResetScrollToTop();
        }

        private void ApplyTabVisuals()
        {
            StyleTabButton(tabAllButton, _activeFilter == ShopCategoryFilter.All);
            StyleTabButton(tabIngredientsButton, _activeFilter == ShopCategoryFilter.Ingredients);
            StyleTabButton(tabEquipmentButton, _activeFilter == ShopCategoryFilter.Equipment);
            StyleTabButton(tabDecorButton, _activeFilter == ShopCategoryFilter.Decor);
        }

        private static void StyleTabButton(Button button, bool isActive)
        {
            if (button == null)
                return;

            Graphic targetGraphic = button.image != null ? (Graphic)button.image : button.targetGraphic;
            if (targetGraphic != null)
                targetGraphic.color = isActive ? ActiveTabBrassColor : InactiveTabWoodColor;

            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.selectedColor = Color.white;
            colors.highlightedColor = new Color(1.06f, 1.04f, 0.98f, 1f);
            colors.pressedColor = new Color(0.88f, 0.84f, 0.78f, 1f);
            colors.disabledColor = new Color(0.65f, 0.60f, 0.55f, 0.75f);
            button.colors = colors;

            Text label = button.GetComponentInChildren<Text>(true);
            if (label != null)
            {
                label.color = isActive ? ActiveTabSepiaTextColor : InactiveTabCreamTextColor;
                label.fontStyle = isActive ? FontStyle.Bold : FontStyle.Normal;
            }
        }

        private void RebuildFilteredList(bool animateCardStagger)
        {
            StopCardStagger();
            _staggerCardGroups.Clear();

            if (itemsContainer == null)
                return;

            for (int i = itemsContainer.childCount - 1; i >= 0; i--)
                Destroy(itemsContainer.GetChild(i).gameObject);

            if (_lastPurchasableUpgrades == null)
                return;

            int shownCount = 0;
            for (int i = 0; i < _lastPurchasableUpgrades.Count; i++)
            {
                UpgradeSO upgrade = _lastPurchasableUpgrades[i];
                if (!MatchesFilter(upgrade, _activeFilter))
                    continue;

                bool owned = _lastShopService != null && _lastShopService.IsUpgradeOwned(upgrade.id);
                bool canAfford = !owned && _lastBalance >= upgrade.cost;
                bool animateStamp = owned && _newlyOwnedIds.Contains(upgrade.id);

                GameObject cardGo = useTwoColumnCardGrid
                    ? CreateUpgradeCard(upgrade, owned, canAfford, animateStamp)
                    : CreateUpgradeRow(upgrade, owned, canAfford, animateStamp);

                if (animateCardStagger && cardGo != null)
                {
                    CanvasGroup cg = cardGo.GetComponent<CanvasGroup>();
                    if (cg == null)
                        cg = cardGo.AddComponent<CanvasGroup>();
                    cg.alpha = 0f;
                    _staggerCardGroups.Add(cg);
                }

                shownCount++;
            }

            if (shownCount == 0)
            {
                CreateEmptyStateMessage();
                return;
            }

            if (animateCardStagger && _staggerCardGroups.Count > 0)
            {
                if (isActiveAndEnabled && overlayRoot != null && overlayRoot.activeInHierarchy)
                {
                    _cardStaggerCoroutine = StartCoroutine(AnimateCardStaggerFade());
                }
                else
                {
                    for (int i = 0; i < _staggerCardGroups.Count; i++)
                    {
                        if (_staggerCardGroups[i] != null)
                            _staggerCardGroups[i].alpha = 1f;
                    }
                }
            }
        }

        private void ResetScrollToTop()
        {
            if (itemsContainer == null)
                return;

            ScrollRect scrollRect = itemsContainer.GetComponentInParent<ScrollRect>();
            if (scrollRect != null)
                scrollRect.verticalNormalizedPosition = 1f;
        }

        private GameObject CreateUpgradeCard(UpgradeSO upgrade, bool owned, bool canAfford, bool animateStamp)
        {
            var card = new GameObject($"ShopCard_{upgrade.id}", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            card.transform.SetParent(itemsContainer, false);

            var layoutElement = card.GetComponent<LayoutElement>();
            layoutElement.minHeight = 160f;
            layoutElement.preferredHeight = 168f;

            bool useParchmentCard = rowCardSprite != null;
            ApplyCardBackground(card.GetComponent<Image>(), useParchmentCard, owned);

            var hlg = card.GetComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(16, 16, 12, 12);
            hlg.spacing = 14f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;

            Font font = ResolveFont();

            // Left column: large 68x68 realistic icon (or colored category monogram fallback)
            var leftCol = new GameObject("IconColumn", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            leftCol.transform.SetParent(card.transform, false);
            var leftLe = leftCol.GetComponent<LayoutElement>();
            leftLe.minWidth = 76f;
            leftLe.preferredWidth = 76f;
            leftLe.flexibleWidth = 0f;

            var leftVlg = leftCol.GetComponent<VerticalLayoutGroup>();
            leftVlg.childAlignment = TextAnchor.MiddleCenter;
            leftVlg.childControlWidth = false;
            leftVlg.childControlHeight = false;
            leftVlg.childForceExpandWidth = false;
            leftVlg.childForceExpandHeight = false;

            RectTransform ownedBadgeRt = BuildUpgradeIconSlot(leftCol.transform, upgrade, 74f, 68f, owned, useParchmentCard, font);

            // Right column: top-right title + description + bonus pill, bottom-right emerald stamp button
            var bodyGo = new GameObject("Body", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            bodyGo.transform.SetParent(card.transform, false);
            var bodyLe = bodyGo.GetComponent<LayoutElement>();
            bodyLe.flexibleWidth = 1f;
            bodyLe.flexibleHeight = 1f;

            var bodyVlg = bodyGo.GetComponent<VerticalLayoutGroup>();
            bodyVlg.spacing = 5f;
            bodyVlg.childAlignment = TextAnchor.UpperLeft;
            bodyVlg.childControlWidth = true;
            bodyVlg.childControlHeight = true;
            bodyVlg.childForceExpandWidth = true;
            bodyVlg.childForceExpandHeight = false;

            // Header row: Bold sepia title + optional warm green bonus pill on top-right
            var headerRow = new GameObject("HeaderRow", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            headerRow.transform.SetParent(bodyGo.transform, false);
            var headerLe = headerRow.GetComponent<LayoutElement>();
            headerLe.minHeight = 28f;
            headerLe.preferredHeight = 30f;

            var headerHlg = headerRow.GetComponent<HorizontalLayoutGroup>();
            headerHlg.spacing = 8f;
            headerHlg.childAlignment = TextAnchor.MiddleLeft;
            headerHlg.childControlWidth = true;
            headerHlg.childControlHeight = true;
            headerHlg.childForceExpandWidth = false;
            headerHlg.childForceExpandHeight = false;

            var nameGo = new GameObject("Name", typeof(RectTransform), typeof(Text), typeof(LayoutElement));
            nameGo.transform.SetParent(headerRow.transform, false);
            var nameLe = nameGo.GetComponent<LayoutElement>();
            nameLe.flexibleWidth = 1f;

            var nameText = nameGo.GetComponent<Text>();
            nameText.font = font;
            nameText.fontSize = 21;
            nameText.resizeTextForBestFit = true;
            nameText.resizeTextMinSize = 15;
            nameText.resizeTextMaxSize = 21;
            nameText.fontStyle = FontStyle.Bold;
            nameText.alignment = TextAnchor.MiddleLeft;
            nameText.horizontalOverflow = HorizontalWrapMode.Wrap;
            nameText.verticalOverflow = VerticalWrapMode.Truncate;
            nameText.color = useParchmentCard ? rowTextColor : DarkTitleTextColor;
            nameText.text = upgrade.displayName;

            string bonusText = BuildBonusPillText(upgrade);
            if (!string.IsNullOrEmpty(bonusText))
                BuildBonusPill(headerRow.transform, bonusText, useParchmentCard, font, 14);

            // Description
            var descGo = new GameObject("Desc", typeof(RectTransform), typeof(Text), typeof(LayoutElement));
            descGo.transform.SetParent(bodyGo.transform, false);
            var descLe = descGo.GetComponent<LayoutElement>();
            descLe.minHeight = 36f;
            descLe.flexibleHeight = 1f;

            var descText = descGo.GetComponent<Text>();
            descText.font = font;
            descText.fontSize = 16;
            descText.resizeTextForBestFit = true;
            descText.resizeTextMinSize = 13;
            descText.resizeTextMaxSize = 17;
            descText.alignment = TextAnchor.UpperLeft;
            descText.horizontalOverflow = HorizontalWrapMode.Wrap;
            descText.verticalOverflow = VerticalWrapMode.Truncate;
            descText.color = useParchmentCard
                ? Color.Lerp(rowTextColor, new Color(0.42f, 0.33f, 0.24f, 1f), 0.45f)
                : DarkDescTextColor;
            descText.text = !string.IsNullOrEmpty(upgrade.description)
                ? upgrade.description.Trim()
                : BuildDescription(upgrade);

            // Bottom row: subtle category stamp on left + emerald-enamel buy/owned stamp button on bottom-right
            var bottomRow = new GameObject("BottomRow", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            bottomRow.transform.SetParent(bodyGo.transform, false);
            var bottomLe = bottomRow.GetComponent<LayoutElement>();
            bottomLe.minHeight = 46f;
            bottomLe.preferredHeight = 48f;

            var bottomHlg = bottomRow.GetComponent<HorizontalLayoutGroup>();
            bottomHlg.spacing = 10f;
            bottomHlg.childAlignment = TextAnchor.MiddleRight;
            bottomHlg.childControlWidth = true;
            bottomHlg.childControlHeight = true;
            bottomHlg.childForceExpandWidth = false;
            bottomHlg.childForceExpandHeight = true;

            var catGo = new GameObject("CategoryTag", typeof(RectTransform), typeof(Text), typeof(LayoutElement));
            catGo.transform.SetParent(bottomRow.transform, false);
            var catLe = catGo.GetComponent<LayoutElement>();
            catLe.flexibleWidth = 1f;

            var catText = catGo.GetComponent<Text>();
            catText.font = font;
            catText.fontSize = 14;
            catText.fontStyle = FontStyle.Italic;
            catText.alignment = TextAnchor.LowerLeft;
            catText.color = useParchmentCard
                ? Color.Lerp(rowTextColor, new Color(0.55f, 0.44f, 0.32f, 1f), 0.62f)
                : new Color(0.68f, 0.62f, 0.54f, 0.90f);
            catText.text = FormatCategory(upgrade.type);

            RectTransform buyButtonRt = CreateActionStampButton(
                bottomRow.transform,
                upgrade,
                owned,
                canAfford,
                useParchmentCard,
                font,
                minWidth: 186f,
                preferredWidth: 204f,
                minHeight: 46f,
                fontSize: 19);

            if (animateStamp)
                TriggerOwnedStampDrop(ownedBadgeRt, buyButtonRt);

            return card;
        }

        private GameObject CreateUpgradeRow(UpgradeSO upgrade, bool owned, bool canAfford, bool animateStamp)
        {
            var row = new GameObject($"ShopRow_{upgrade.id}", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            row.transform.SetParent(itemsContainer, false);

            var layoutElement = row.GetComponent<LayoutElement>();
            layoutElement.minHeight = 114f;
            layoutElement.preferredHeight = 118f;

            bool useParchmentCard = rowCardSprite != null;
            ApplyCardBackground(row.GetComponent<Image>(), useParchmentCard, owned);

            var hlg = row.GetComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(18, 20, 12, 12);
            hlg.spacing = 16f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;

            Font font = ResolveFont();

            // Left icon slot (upgrade.icon or colored category monogram fallback)
            var iconCol = new GameObject("IconColumn", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            iconCol.transform.SetParent(row.transform, false);
            var iconColLe = iconCol.GetComponent<LayoutElement>();
            iconColLe.minWidth = 74f;
            iconColLe.preferredWidth = 74f;
            iconColLe.flexibleWidth = 0f;

            var iconColVlg = iconCol.GetComponent<VerticalLayoutGroup>();
            iconColVlg.childAlignment = TextAnchor.MiddleCenter;
            iconColVlg.childControlWidth = false;
            iconColVlg.childControlHeight = false;
            iconColVlg.childForceExpandWidth = false;
            iconColVlg.childForceExpandHeight = false;

            RectTransform ownedBadgeRt = BuildUpgradeIconSlot(iconCol.transform, upgrade, 72f, 66f, owned, useParchmentCard, font);

            // Info column
            var infoGo = new GameObject("Info", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            infoGo.transform.SetParent(row.transform, false);
            var infoLe = infoGo.GetComponent<LayoutElement>();
            infoLe.flexibleWidth = 1f;
            var vlg = infoGo.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 4f;
            vlg.childAlignment = TextAnchor.MiddleLeft;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            var titleRow = new GameObject("TitleRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            titleRow.transform.SetParent(infoGo.transform, false);
            var titleHlg = titleRow.GetComponent<HorizontalLayoutGroup>();
            titleHlg.spacing = 10f;
            titleHlg.childAlignment = TextAnchor.MiddleLeft;
            titleHlg.childControlWidth = true;
            titleHlg.childControlHeight = true;
            titleHlg.childForceExpandWidth = false;
            titleHlg.childForceExpandHeight = false;

            var nameGo = new GameObject("Name", typeof(RectTransform), typeof(Text), typeof(LayoutElement));
            nameGo.transform.SetParent(titleRow.transform, false);
            var nameLe = nameGo.GetComponent<LayoutElement>();
            nameLe.flexibleWidth = 1f;

            var nameText = nameGo.GetComponent<Text>();
            nameText.font = font;
            nameText.fontSize = 24;
            nameText.fontStyle = FontStyle.Bold;
            nameText.color = useParchmentCard ? rowTextColor : DarkTitleTextColor;
            nameText.text = $"[{FormatCategory(upgrade.type)}] {upgrade.displayName}";

            string bonusText = BuildBonusPillText(upgrade);
            if (!string.IsNullOrEmpty(bonusText))
                BuildBonusPill(titleRow.transform, bonusText, useParchmentCard, font, 16);

            var descGo = new GameObject("Desc", typeof(RectTransform), typeof(Text));
            descGo.transform.SetParent(infoGo.transform, false);
            var descText = descGo.GetComponent<Text>();
            descText.font = font;
            descText.fontSize = 19;
            descText.color = useParchmentCard
                ? Color.Lerp(rowTextColor, new Color(0.42f, 0.33f, 0.24f, 1f), 0.45f)
                : DarkDescTextColor;
            descText.text = !string.IsNullOrEmpty(bonusText) && !string.IsNullOrEmpty(upgrade.description)
                ? upgrade.description.Trim()
                : BuildDescription(upgrade);

            // Buy Button (>= 90px touch friendly)
            RectTransform buyButtonRt = CreateActionStampButton(
                row.transform,
                upgrade,
                owned,
                canAfford,
                useParchmentCard,
                font,
                minWidth: 220f,
                preferredWidth: 240f,
                minHeight: 88f,
                fontSize: 22);

            if (animateStamp)
                TriggerOwnedStampDrop(ownedBadgeRt, buyButtonRt);

            return row;
        }

        private RectTransform BuildUpgradeIconSlot(
            Transform parent,
            UpgradeSO upgrade,
            float slotSize,
            float iconSize,
            bool owned,
            bool useParchmentCard,
            Font font)
        {
            var slotGo = new GameObject("IconSlot", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            slotGo.transform.SetParent(parent, false);

            var slotRt = slotGo.GetComponent<RectTransform>();
            slotRt.sizeDelta = new Vector2(slotSize, slotSize);

            var slotLe = slotGo.GetComponent<LayoutElement>();
            slotLe.minWidth = slotSize;
            slotLe.preferredWidth = slotSize;
            slotLe.minHeight = slotSize;
            slotLe.preferredHeight = slotSize;

            var slotImg = slotGo.GetComponent<Image>();
            if (uiWhiteSprite != null)
                slotImg.sprite = uiWhiteSprite;
            slotImg.raycastTarget = false;

            if (upgrade.icon != null)
            {
                slotImg.color = useParchmentCard ? IconSlotParchmentBg : IconSlotDarkBg;

                var outline = slotGo.AddComponent<Outline>();
                outline.effectColor = useParchmentCard
                    ? new Color(0.48f, 0.36f, 0.22f, 0.38f)
                    : new Color(0.85f, 0.68f, 0.38f, 0.32f);
                outline.effectDistance = new Vector2(1.5f, -1.5f);

                var iconGo = new GameObject("IconImage", typeof(RectTransform), typeof(Image));
                iconGo.transform.SetParent(slotGo.transform, false);
                var iconRt = iconGo.GetComponent<RectTransform>();
                iconRt.anchorMin = new Vector2(0.5f, 0.5f);
                iconRt.anchorMax = new Vector2(0.5f, 0.5f);
                iconRt.pivot = new Vector2(0.5f, 0.5f);
                iconRt.sizeDelta = new Vector2(iconSize, iconSize);
                iconRt.anchoredPosition = Vector2.zero;

                var iconImg = iconGo.GetComponent<Image>();
                iconImg.sprite = upgrade.icon;
                iconImg.preserveAspect = true;
                iconImg.color = Color.white;
                iconImg.raycastTarget = false;
            }
            else
            {
                // Graceful colored category monogram badge fallback
                slotImg.color = GetCategoryBadgeColor(upgrade.type);

                var outline = slotGo.AddComponent<Outline>();
                outline.effectColor = new Color(0.18f, 0.12f, 0.08f, 0.45f);
                outline.effectDistance = new Vector2(1.5f, -1.5f);

                var monogramGo = new GameObject("Monogram", typeof(RectTransform), typeof(Text));
                monogramGo.transform.SetParent(slotGo.transform, false);
                var monogramRt = monogramGo.GetComponent<RectTransform>();
                monogramRt.anchorMin = Vector2.zero;
                monogramRt.anchorMax = Vector2.one;
                monogramRt.offsetMin = Vector2.zero;
                monogramRt.offsetMax = Vector2.zero;

                var monogramText = monogramGo.GetComponent<Text>();
                monogramText.font = font;
                monogramText.fontSize = 24;
                monogramText.fontStyle = FontStyle.Bold;
                monogramText.alignment = TextAnchor.MiddleCenter;
                monogramText.color = new Color(0.99f, 0.96f, 0.89f, 1f);
                monogramText.raycastTarget = false;
                monogramText.text = GetCategoryMonogram(upgrade.type);
            }

            RectTransform ownedBadgeRt = null;
            if (owned && ownedBadgeSprite != null)
            {
                var badgeGo = new GameObject("OwnedBadge", typeof(RectTransform), typeof(Image));
                badgeGo.transform.SetParent(slotGo.transform, false);
                var badgeRt = badgeGo.GetComponent<RectTransform>();
                badgeRt.anchorMin = new Vector2(1f, 1f);
                badgeRt.anchorMax = new Vector2(1f, 1f);
                badgeRt.pivot = new Vector2(0.75f, 0.75f);
                badgeRt.sizeDelta = new Vector2(26f, 26f);
                badgeRt.anchoredPosition = Vector2.zero;

                var badgeImg = badgeGo.GetComponent<Image>();
                badgeImg.sprite = ownedBadgeSprite;
                badgeImg.preserveAspect = true;
                badgeImg.color = Color.white;
                badgeImg.raycastTarget = false;

                ownedBadgeRt = badgeRt;
            }

            return ownedBadgeRt;
        }

        private void BuildBonusPill(Transform parent, string bonusText, bool useParchmentCard, Font font, int fontSize)
        {
            var pillGo = new GameObject("BonusPill", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            pillGo.transform.SetParent(parent, false);

            var pillImg = pillGo.GetComponent<Image>();
            if (uiWhiteSprite != null)
                pillImg.sprite = uiWhiteSprite;
            pillImg.color = useParchmentCard ? BonusPillParchmentBg : BonusPillDarkBg;
            pillImg.raycastTarget = false;

            var pillHlg = pillGo.GetComponent<HorizontalLayoutGroup>();
            pillHlg.padding = new RectOffset(9, 9, 3, 3);
            pillHlg.childAlignment = TextAnchor.MiddleCenter;
            pillHlg.childControlWidth = true;
            pillHlg.childControlHeight = true;
            pillHlg.childForceExpandWidth = false;
            pillHlg.childForceExpandHeight = false;

            var pillLe = pillGo.GetComponent<LayoutElement>();
            pillLe.flexibleWidth = 0f;

            var textGo = new GameObject("BonusText", typeof(RectTransform), typeof(Text));
            textGo.transform.SetParent(pillGo.transform, false);
            var text = textGo.GetComponent<Text>();
            text.font = font;
            text.fontSize = fontSize;
            text.fontStyle = FontStyle.Bold;
            text.alignment = TextAnchor.MiddleCenter;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.color = useParchmentCard ? BonusPillParchmentText : BonusPillDarkText;
            text.raycastTarget = false;
            text.text = bonusText;
        }

        private RectTransform CreateActionStampButton(
            Transform parent,
            UpgradeSO upgrade,
            bool owned,
            bool canAfford,
            bool useParchmentCard,
            Font font,
            float minWidth,
            float preferredWidth,
            float minHeight,
            int fontSize)
        {
            var btnGo = new GameObject("BuyButton", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            btnGo.transform.SetParent(parent, false);

            var btnLe = btnGo.GetComponent<LayoutElement>();
            btnLe.minWidth = minWidth;
            btnLe.preferredWidth = preferredWidth;
            btnLe.minHeight = minHeight;
            btnLe.flexibleWidth = 0f;

            var btnImg = btnGo.GetComponent<Image>();
            if (actionButtonSprite != null)
            {
                btnImg.sprite = actionButtonSprite;
                btnImg.type = Image.Type.Sliced;
                btnImg.color = owned
                    ? new Color(0.68f, 0.78f, 0.68f, 0.92f)
                    : (canAfford
                        ? Color.white
                        : new Color(0.58f, 0.52f, 0.46f, 0.85f));
            }
            else
            {
                if (uiWhiteSprite != null)
                    btnImg.sprite = uiWhiteSprite;

                if (useParchmentCard)
                {
                    btnImg.color = owned
                        ? new Color(0.32f, 0.46f, 0.34f, 0.95f)
                        : (canAfford
                            ? new Color(0.18f, 0.56f, 0.38f, 1f)
                            : new Color(0.46f, 0.39f, 0.32f, 0.85f));
                }
                else
                {
                    btnImg.color = owned
                        ? new Color(0.28f, 0.44f, 0.30f, 1f)
                        : (canAfford
                            ? new Color(0.78f, 0.52f, 0.20f, 1f)
                            : new Color(0.32f, 0.28f, 0.26f, 0.85f));
                }
            }

            var btnLabelGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            btnLabelGo.transform.SetParent(btnGo.transform, false);
            var btnLabelRt = btnLabelGo.GetComponent<RectTransform>();
            btnLabelRt.anchorMin = Vector2.zero;
            btnLabelRt.anchorMax = Vector2.one;
            btnLabelRt.offsetMin = new Vector2(8f, 2f);
            btnLabelRt.offsetMax = new Vector2(-8f, -2f);

            var btnText = btnLabelGo.GetComponent<Text>();
            btnText.font = font;
            btnText.fontSize = fontSize;
            btnText.resizeTextForBestFit = true;
            btnText.resizeTextMinSize = 14;
            btnText.resizeTextMaxSize = fontSize;
            btnText.fontStyle = FontStyle.Bold;
            btnText.alignment = TextAnchor.MiddleCenter;
            btnText.color = ButtonLabelColor;
            btnText.raycastTarget = false;
            btnText.text = owned ? "✓ Куплено" : $"Купить · ₽ {upgrade.cost}";

            var btn = btnGo.GetComponent<Button>();
            ColorBlock colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.08f, 1.06f, 1.00f, 1f);
            colors.pressedColor = new Color(0.86f, 0.84f, 0.80f, 1f);
            colors.selectedColor = Color.white;
            colors.disabledColor = new Color(0.86f, 0.86f, 0.86f, 0.94f);
            btn.colors = colors;

            btn.interactable = canAfford;
            if (!owned)
                EnsureTactileFeel(btn);

            UpgradeSO captured = upgrade;
            btn.onClick.AddListener(() =>
            {
                _lastPurchasedUpgradeId = captured != null ? captured.id : null;
                OnPurchaseRequested?.Invoke(captured);
            });

            return btnGo.GetComponent<RectTransform>();
        }

        private void CreateEmptyStateMessage()
        {
            var emptyGo = new GameObject("EmptyCategoryState", typeof(RectTransform), typeof(Text), typeof(LayoutElement));
            emptyGo.transform.SetParent(itemsContainer, false);

            var le = emptyGo.GetComponent<LayoutElement>();
            le.minHeight = 96f;
            le.preferredHeight = 110f;

            var text = emptyGo.GetComponent<Text>();
            text.font = ResolveFont();
            text.fontSize = 22;
            text.fontStyle = FontStyle.Italic;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = rowCardSprite != null
                ? Color.Lerp(rowTextColor, new Color(0.50f, 0.42f, 0.34f, 1f), 0.55f)
                : DarkDescTextColor;
            text.text = "В этой категории пока нет товаров.";
        }

        private void ApplyCardBackground(Image bgImage, bool useParchmentCard, bool owned)
        {
            if (useParchmentCard)
            {
                bgImage.sprite = rowCardSprite;
                bgImage.type = Image.Type.Sliced;
                bgImage.color = owned ? ParchmentOwnedTint : Color.white;
            }
            else
            {
                if (uiWhiteSprite != null)
                    bgImage.sprite = uiWhiteSprite;
                bgImage.color = owned ? DarkRowOwnedBg : DarkRowDefaultBg;
            }
        }

        private Font ResolveFont()
        {
            if (_cachedFont == null)
                _cachedFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            return _cachedFont;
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
                    modalAnimator.Configure(ModalAnimStyle.SlideUpClipboard);
                }
            }

            return modalAnimator;
        }

        private void UpdateOwnedTransitionSnapshot(IReadOnlyList<UpgradeSO> purchasableUpgrades, ShopService shopService)
        {
            _newlyOwnedIds.Clear();

            if (purchasableUpgrades == null || shopService == null)
            {
                _knownOwnedIds.Clear();
                _hasOwnedSnapshot = true;
                return;
            }

            for (int i = 0; i < purchasableUpgrades.Count; i++)
            {
                UpgradeSO upgrade = purchasableUpgrades[i];
                if (upgrade == null || string.IsNullOrEmpty(upgrade.id))
                    continue;

                if (!shopService.IsUpgradeOwned(upgrade.id))
                    continue;

                bool matchesLastClicked = !string.IsNullOrEmpty(_lastPurchasedUpgradeId)
                    && string.Equals(upgrade.id, _lastPurchasedUpgradeId, StringComparison.Ordinal);
                bool becameOwnedSinceLastRefresh = _hasOwnedSnapshot && !_knownOwnedIds.Contains(upgrade.id);

                if (matchesLastClicked || becameOwnedSinceLastRefresh)
                    _newlyOwnedIds.Add(upgrade.id);
            }

            _knownOwnedIds.Clear();
            for (int i = 0; i < purchasableUpgrades.Count; i++)
            {
                UpgradeSO upgrade = purchasableUpgrades[i];
                if (upgrade != null && !string.IsNullOrEmpty(upgrade.id) && shopService.IsUpgradeOwned(upgrade.id))
                    _knownOwnedIds.Add(upgrade.id);
            }

            _hasOwnedSnapshot = true;
        }

        private void TriggerOwnedStampDrop(RectTransform ownedBadgeRt, RectTransform buyButtonRt)
        {
            if (!isActiveAndEnabled)
                return;

            RectTransform stampTarget = ownedBadgeRt != null ? ownedBadgeRt : buyButtonRt;
            if (stampTarget != null)
                StartCoroutine(ModalTransitionAnimator.AnimateStampDrop(stampTarget));
        }

        private void StopCardStagger()
        {
            if (_cardStaggerCoroutine != null)
            {
                StopCoroutine(_cardStaggerCoroutine);
                _cardStaggerCoroutine = null;
            }
        }

        private IEnumerator AnimateCardStaggerFade()
        {
            int count = _staggerCardGroups.Count;
            if (count == 0)
            {
                _cardStaggerCoroutine = null;
                yield break;
            }

            float maxDelay = Mathf.Min((count - 1) * CardStaggerStepSeconds, CardStaggerMaxDelaySeconds);
            float totalDuration = maxDelay + CardFadeDurationSeconds;
            float elapsed = 0f;

            while (elapsed < totalDuration)
            {
                yield return null;
                elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.05f);

                for (int i = 0; i < _staggerCardGroups.Count; i++)
                {
                    CanvasGroup cg = _staggerCardGroups[i];
                    if (cg == null)
                        continue;

                    float delay = Mathf.Min(i * CardStaggerStepSeconds, CardStaggerMaxDelaySeconds);
                    float localT = Mathf.Clamp01((elapsed - delay) / CardFadeDurationSeconds);
                    float inv = 1f - localT;
                    cg.alpha = 1f - (inv * inv * inv);
                }
            }

            for (int i = 0; i < _staggerCardGroups.Count; i++)
            {
                if (_staggerCardGroups[i] != null)
                    _staggerCardGroups[i].alpha = 1f;
            }

            _cardStaggerCoroutine = null;
        }

        private static void EnsureTactileFeel(Component target)
        {
            if (target == null)
                return;

            if (target.GetComponent<TactileFeelAnimator>() == null)
                target.gameObject.AddComponent<TactileFeelAnimator>();
        }

        private static bool MatchesFilter(UpgradeSO upgrade, ShopCategoryFilter filter)
        {
            if (upgrade == null || upgrade.isStoryOnly)
                return false;

            switch (filter)
            {
                case ShopCategoryFilter.All:
                    return true;
                case ShopCategoryFilter.Ingredients:
                    return upgrade.type == UpgradeType.Ingredient;
                case ShopCategoryFilter.Equipment:
                    return upgrade.type == UpgradeType.Equipment;
                case ShopCategoryFilter.Decor:
                    return upgrade.type == UpgradeType.Decor || upgrade.type == UpgradeType.Music;
                default:
                    return true;
            }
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

        private static string GetCategoryMonogram(UpgradeType type)
        {
            switch (type)
            {
                case UpgradeType.Ingredient: return "ИН";
                case UpgradeType.Equipment: return "ОБ";
                case UpgradeType.Decor: return "ДК";
                case UpgradeType.Music: return "МЗ";
                default: return "УЛ";
            }
        }

        private static Color GetCategoryBadgeColor(UpgradeType type)
        {
            switch (type)
            {
                case UpgradeType.Ingredient: return new Color(0.60f, 0.34f, 0.18f, 1f);
                case UpgradeType.Equipment: return new Color(0.26f, 0.41f, 0.49f, 1f);
                case UpgradeType.Decor: return new Color(0.25f, 0.48f, 0.34f, 1f);
                case UpgradeType.Music: return new Color(0.42f, 0.28f, 0.48f, 1f);
                default: return new Color(0.44f, 0.34f, 0.24f, 1f);
            }
        }

        private static string BuildBonusPillText(UpgradeSO upgrade)
        {
            var parts = new List<string>(3);
            if (upgrade.patienceBonusPercent > 0.001f)
                parts.Add($"+{Mathf.RoundToInt(upgrade.patienceBonusPercent * 100f)}% терпения");
            if (upgrade.tipBonusPercent > 0.001f)
                parts.Add($"+{Mathf.RoundToInt(upgrade.tipBonusPercent * 100f)}% чаевые");
            if (upgrade.brewSpeedBonus > 0.001f)
                parts.Add($"+{Mathf.RoundToInt(upgrade.brewSpeedBonus * 100f)}% скорость");
            if (upgrade.brewSweetSpotBonus > 0.001f)
                parts.Add($"+{Mathf.RoundToInt(upgrade.brewSweetSpotBonus * 100f)}% зона");

            return parts.Count > 0 ? string.Join(" · ", parts) : string.Empty;
        }

        private static string BuildDescription(UpgradeSO upgrade)
        {
            string desc = upgrade.description ?? string.Empty;
            if (upgrade.patienceBonusPercent > 0.001f)
                desc += $" (+{Mathf.RoundToInt(upgrade.patienceBonusPercent * 100f)}% ко времени ожидания)";
            if (upgrade.tipBonusPercent > 0.001f)
                desc += $" (+{Mathf.RoundToInt(upgrade.tipBonusPercent * 100f)}% к чаевым)";
            if (upgrade.brewSpeedBonus > 0.001f)
                desc += $" (+{Mathf.RoundToInt(upgrade.brewSpeedBonus * 100f)}% к скорости пролива)";
            if (upgrade.brewSweetSpotBonus > 0.001f)
                desc += $" (золотая зона +{Mathf.RoundToInt(upgrade.brewSweetSpotBonus * 100f)}%)";
            return desc.Trim();
        }
    }
}
