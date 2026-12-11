using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using NightPlatform.Data;
using NightPlatform.Economy;
using UnityEngine;
using UnityEngine.UI;

namespace NightPlatform.UI
{
    public class RecipeBookOverlayView : MonoBehaviour
    {
        [SerializeField] private GameObject overlayRoot;
        [SerializeField] private Text progressText;
        [SerializeField] private Transform entriesContainer;
        [SerializeField] private Button closeButton;
        [SerializeField] private Sprite uiWhiteSprite;

        [Header("Parchment & Brass Styling (Optional)")]
        [SerializeField] private Sprite rowCardSprite;
        [SerializeField] private Sprite actionButtonSprite;
        [SerializeField] private Color rowTextColor = new Color(0.20f, 0.14f, 0.09f, 1f);

        [Header("Open Book Category Filter Tabs (Optional)")]
        [SerializeField] private Button tabAllButton;
        [SerializeField] private Button tabCoffeeButton;
        [SerializeField] private Button tabTeaButton;
        [SerializeField] private Button tabIcedButton;
        [SerializeField] private Button tabSignatureButton;

        [Header("Right Page Detail Inspector (Optional)")]
        [SerializeField] private GameObject detailPageRoot;
        [SerializeField] private Image detailCupImage;
        [SerializeField] private Text detailUnknownBadgeText;
        [SerializeField] private Text detailTitleText;
        [SerializeField] private Text detailPriceText;
        [SerializeField] private Text detailDescriptionText;
        [SerializeField] private Transform detailIngredientsContainer;
        [SerializeField] private Image[] flavorBarFills;
        [SerializeField] private Text[] flavorValueTexts;

        [Header("Cozy Animations (Optional)")]
        [SerializeField] private ModalTransitionAnimator modalAnimator;

        private const int FlavorDimensionCount = 5;
        private const float PageTurnDurationSeconds = 0.20f;
        private const float PageTurnStartAlpha = 0.35f;
        private const float PageTurnSlideOffsetX = 12f;
        private const float FlavorBarAnimDurationSeconds = 0.32f;

        private static readonly Color SilhouetteTint = new Color(0.18f, 0.14f, 0.12f, 0.72f);
        private static readonly Color SelectedParchmentTint = new Color(0.95f, 0.80f, 0.50f, 1f);
        private static readonly Color UnselectedDiscoveredParchmentTint = new Color(0.98f, 0.95f, 0.89f, 0.94f);
        private static readonly Color UnselectedLockedParchmentTint = new Color(0.86f, 0.82f, 0.75f, 0.86f);
        private static readonly Color SelectedFallbackTint = new Color(0.36f, 0.27f, 0.17f, 0.98f);
        private static readonly Color ActiveTabTint = new Color(1.00f, 0.86f, 0.56f, 1f);
        private static readonly Color InactiveTabTint = new Color(0.75f, 0.68f, 0.58f, 0.86f);
        private static readonly Color DimmedBarTarget = new Color(0.46f, 0.41f, 0.36f, 0.45f);
        private static readonly Color IceSwatchColor = new Color(0.66f, 0.87f, 0.98f, 1f);
        private static readonly Color MysterySwatchColor = new Color(0.45f, 0.38f, 0.31f, 0.85f);

        private enum RecipeCategoryFilter
        {
            All,
            Coffee,
            Tea,
            Iced,
            Signature
        }

        private struct RowHandle
        {
            public RecipeSO Recipe;
            public bool Discovered;
            public Image Background;
            public Text TitleText;
            public Text PriceText;
        }

        private readonly List<RecipeSO> _cachedRecipes = new List<RecipeSO>();
        private readonly List<RowHandle> _activeRowHandles = new List<RowHandle>();
        private readonly int[] _flavorScratch = new int[FlavorDimensionCount];
        private readonly float[] _flavorStartFills = new float[FlavorDimensionCount];
        private readonly float[] _flavorTargetFills = new float[FlavorDimensionCount];

        private RecipeBookService _cachedRecipeBook;
        private RecipeCategoryFilter _activeFilter = RecipeCategoryFilter.All;
        private RecipeSO _selectedRecipe;
        private Font _cachedFont;
        private bool _initialized;

        private CanvasGroup _detailPageCanvasGroup;
        private RectTransform _detailPageRect;
        private Vector2 _detailPageRestPos;
        private bool _hasDetailPageRestPos;
        private Coroutine _pageTurnCoroutine;
        private Coroutine _flavorBarsCoroutine;

        private Color[] _defaultFlavorBarColors;
        private Color[] _defaultFlavorTextColors;
        private readonly Dictionary<Button, Color> _defaultTabLabelColors = new Dictionary<Button, Color>();

        private bool IsOpenBookMode => detailPageRoot != null;

        public bool IsOpen => overlayRoot != null && overlayRoot.activeSelf;

        public event Action OnCloseClicked;

        private void Awake()
        {
            EnsureInitialized();
        }

        private void OnDisable()
        {
            StopDetailAnimations();
            RestoreDetailPageRestPose();
        }

        public void Open(IReadOnlyList<RecipeSO> allRecipes, RecipeBookService recipeBook)
        {
            ModalTransitionAnimator animator = ResolveModalAnimator();

            if (overlayRoot != null)
                overlayRoot.SetActive(true);

            if (animator != null)
                animator.PlayOpen();

            EnsureInitialized();
            StopDetailAnimations();
            RestoreDetailPageRestPose();
            ResetFlavorBarsImmediate();

            _cachedRecipeBook = recipeBook;
            _cachedRecipes.Clear();

            int total = allRecipes != null ? allRecipes.Count : 0;
            int discoveredCount = 0;

            if (allRecipes != null)
            {
                for (int i = 0; i < allRecipes.Count; i++)
                {
                    RecipeSO recipe = allRecipes[i];
                    if (recipe == null) continue;
                    _cachedRecipes.Add(recipe);
                    if (IsRecipeDiscovered(recipe))
                        discoveredCount++;
                }
            }

            if (progressText != null)
                progressText.text = $"Книга рецептов · Открыто {discoveredCount} из {total}";

            if (IsOpenBookMode)
            {
                detailPageRoot.SetActive(true);
                _activeFilter = RecipeCategoryFilter.All;
                _selectedRecipe = null;
                RefreshCategoryTabVisuals();
                RebuildOpenBookList(forceAutoSelect: true);
            }
            else
            {
                ClearContainer(entriesContainer);
                for (int i = 0; i < _cachedRecipes.Count; i++)
                {
                    RecipeSO recipe = _cachedRecipes[i];
                    CreateLegacyRecipeRow(recipe, IsRecipeDiscovered(recipe));
                }
            }
        }

        public void Close()
        {
            StopDetailAnimations();
            RestoreDetailPageRestPose();

            if (overlayRoot != null)
                overlayRoot.SetActive(false);
        }

        private void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;

            _cachedFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            if (closeButton != null)
            {
                closeButton.onClick.AddListener(() => OnCloseClicked?.Invoke());
                EnsureTactileFeel(closeButton);
                if (actionButtonSprite != null && closeButton.image != null)
                {
                    closeButton.image.sprite = actionButtonSprite;
                    closeButton.image.type = Image.Type.Sliced;
                }
            }

            WireCategoryTab(tabAllButton, RecipeCategoryFilter.All);
            WireCategoryTab(tabCoffeeButton, RecipeCategoryFilter.Coffee);
            WireCategoryTab(tabTeaButton, RecipeCategoryFilter.Tea);
            WireCategoryTab(tabIcedButton, RecipeCategoryFilter.Iced);
            WireCategoryTab(tabSignatureButton, RecipeCategoryFilter.Signature);

            CacheDetailPageVisuals();
            CacheFlavorDefaults();
        }

        private void WireCategoryTab(Button button, RecipeCategoryFilter filter)
        {
            if (button == null) return;

            EnsureTactileFeel(button);

            Text label = button.GetComponentInChildren<Text>(true);
            if (label != null && !_defaultTabLabelColors.ContainsKey(button))
                _defaultTabLabelColors[button] = label.color;

            button.onClick.AddListener(() => SetCategoryFilter(filter));
        }

        private void CacheFlavorDefaults()
        {
            if (flavorBarFills != null && flavorBarFills.Length > 0)
            {
                _defaultFlavorBarColors = new Color[flavorBarFills.Length];
                for (int i = 0; i < flavorBarFills.Length; i++)
                {
                    _defaultFlavorBarColors[i] = flavorBarFills[i] != null
                        ? flavorBarFills[i].color
                        : new Color(0.78f, 0.56f, 0.28f, 1f);
                }
            }

            if (flavorValueTexts != null && flavorValueTexts.Length > 0)
            {
                _defaultFlavorTextColors = new Color[flavorValueTexts.Length];
                for (int i = 0; i < flavorValueTexts.Length; i++)
                {
                    _defaultFlavorTextColors[i] = flavorValueTexts[i] != null
                        ? flavorValueTexts[i].color
                        : rowTextColor;
                }
            }
        }

        private void SetCategoryFilter(RecipeCategoryFilter filter)
        {
            if (!IsOpenBookMode) return;

            _activeFilter = filter;
            RefreshCategoryTabVisuals();
            RebuildOpenBookList(forceAutoSelect: false);
        }

        private void RefreshCategoryTabVisuals()
        {
            ApplyTabVisual(tabAllButton, _activeFilter == RecipeCategoryFilter.All);
            ApplyTabVisual(tabCoffeeButton, _activeFilter == RecipeCategoryFilter.Coffee);
            ApplyTabVisual(tabTeaButton, _activeFilter == RecipeCategoryFilter.Tea);
            ApplyTabVisual(tabIcedButton, _activeFilter == RecipeCategoryFilter.Iced);
            ApplyTabVisual(tabSignatureButton, _activeFilter == RecipeCategoryFilter.Signature);
        }

        private void ApplyTabVisual(Button button, bool isActive)
        {
            if (button == null) return;

            if (button.image != null)
                button.image.color = isActive ? ActiveTabTint : InactiveTabTint;

            Text label = button.GetComponentInChildren<Text>(true);
            if (label != null)
            {
                label.fontStyle = isActive ? FontStyle.Bold : FontStyle.Normal;
                Color baseColor = _defaultTabLabelColors.TryGetValue(button, out Color cached)
                    ? cached
                    : rowTextColor;
                label.color = isActive
                    ? baseColor
                    : new Color(baseColor.r, baseColor.g, baseColor.b, baseColor.a * 0.78f);
            }
        }

        private void RebuildOpenBookList(bool forceAutoSelect)
        {
            ClearContainer(entriesContainer);
            _activeRowHandles.Clear();

            RecipeSO firstDiscovered = null;
            RecipeSO firstMatching = null;
            bool selectedStillVisible = false;

            for (int i = 0; i < _cachedRecipes.Count; i++)
            {
                RecipeSO recipe = _cachedRecipes[i];
                if (recipe == null || !MatchesCategory(recipe, _activeFilter))
                    continue;

                bool discovered = IsRecipeDiscovered(recipe);
                if (firstMatching == null) firstMatching = recipe;
                if (discovered && firstDiscovered == null) firstDiscovered = recipe;
                if (!forceAutoSelect && _selectedRecipe == recipe) selectedStillVisible = true;

                CreateOpenBookRow(recipe, discovered);
            }

            if (_activeRowHandles.Count == 0)
            {
                CreateEmptyCategoryRow();
                SelectRecipe(null);
                return;
            }

            RecipeSO target = selectedStillVisible
                ? _selectedRecipe
                : (firstDiscovered != null ? firstDiscovered : firstMatching);

            SelectRecipe(target);
        }

        private void CreateOpenBookRow(RecipeSO recipe, bool discovered)
        {
            if (entriesContainer == null) return;

            var row = new GameObject(
                $"Recipe_{recipe.id}",
                typeof(RectTransform),
                typeof(Image),
                typeof(Button),
                typeof(HorizontalLayoutGroup),
                typeof(LayoutElement));
            row.transform.SetParent(entriesContainer, false);

            var le = row.GetComponent<LayoutElement>();
            le.minHeight = 52f;
            le.preferredHeight = 56f;
            le.flexibleWidth = 1f;

            bool useParchmentCard = rowCardSprite != null;
            var bg = row.GetComponent<Image>();
            if (useParchmentCard)
            {
                bg.sprite = rowCardSprite;
                bg.type = Image.Type.Sliced;
            }
            else if (uiWhiteSprite != null)
            {
                bg.sprite = uiWhiteSprite;
            }

            var btn = row.GetComponent<Button>();
            btn.targetGraphic = bg;
            ColorBlock colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.00f, 0.96f, 0.88f, 1f);
            colors.pressedColor = new Color(0.92f, 0.84f, 0.70f, 1f);
            colors.selectedColor = Color.white;
            btn.colors = colors;

            RecipeSO capturedRecipe = recipe;
            btn.onClick.AddListener(() => SelectRecipe(capturedRecipe));

            var hlg = row.GetComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(14, 14, 6, 6);
            hlg.spacing = 8f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;

            Font font = GetFont();

            var titleGo = new GameObject("Title", typeof(RectTransform), typeof(Text), typeof(LayoutElement));
            titleGo.transform.SetParent(row.transform, false);
            var titleLe = titleGo.GetComponent<LayoutElement>();
            titleLe.flexibleWidth = 1f;

            var title = titleGo.GetComponent<Text>();
            title.font = font;
            title.fontSize = 20;
            title.alignment = TextAnchor.MiddleLeft;
            title.horizontalOverflow = HorizontalWrapMode.Wrap;
            title.verticalOverflow = VerticalWrapMode.Truncate;
            title.raycastTarget = false;
            title.text = discovered
                ? $"✓ {recipe.displayName}"
                : "○ ??? (Не открыт)";

            var priceGo = new GameObject("Price", typeof(RectTransform), typeof(Text), typeof(LayoutElement));
            priceGo.transform.SetParent(row.transform, false);
            var priceLe = priceGo.GetComponent<LayoutElement>();
            priceLe.minWidth = 62f;
            priceLe.preferredWidth = 74f;

            var price = priceGo.GetComponent<Text>();
            price.font = font;
            price.fontSize = 18;
            price.alignment = TextAnchor.MiddleRight;
            price.horizontalOverflow = HorizontalWrapMode.Overflow;
            price.verticalOverflow = VerticalWrapMode.Truncate;
            price.raycastTarget = false;
            price.text = discovered ? $"₽ {recipe.basePrice}" : string.Empty;

            _activeRowHandles.Add(new RowHandle
            {
                Recipe = recipe,
                Discovered = discovered,
                Background = bg,
                TitleText = title,
                PriceText = price
            });
        }

        private void CreateEmptyCategoryRow()
        {
            if (entriesContainer == null) return;

            var row = new GameObject("EmptyCategoryNote", typeof(RectTransform), typeof(Text), typeof(LayoutElement));
            row.transform.SetParent(entriesContainer, false);

            var le = row.GetComponent<LayoutElement>();
            le.minHeight = 64f;
            le.preferredHeight = 72f;

            var text = row.GetComponent<Text>();
            text.font = GetFont();
            text.fontSize = 20;
            text.fontStyle = FontStyle.Italic;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = rowCardSprite != null
                ? Color.Lerp(rowTextColor, new Color(0.48f, 0.41f, 0.34f, 1f), 0.50f)
                : new Color(0.76f, 0.72f, 0.66f, 0.90f);
            text.text = "В этом разделе пока нет рецептов";
        }

        private void SelectRecipe(RecipeSO recipe)
        {
            bool changed = _selectedRecipe != recipe;
            _selectedRecipe = recipe;
            RefreshRowSelectionVisuals();

            bool discovered = recipe != null && IsRecipeDiscovered(recipe);
            PopulateDetailPage(recipe, discovered);

            if (changed && detailPageRoot != null)
                PlayDetailPageTurn();
        }

        private void RefreshRowSelectionVisuals()
        {
            bool useParchmentCard = rowCardSprite != null;

            for (int i = 0; i < _activeRowHandles.Count; i++)
            {
                RowHandle handle = _activeRowHandles[i];
                bool isSelected = handle.Recipe != null && handle.Recipe == _selectedRecipe;

                if (handle.Background != null)
                {
                    if (useParchmentCard)
                    {
                        handle.Background.color = isSelected
                            ? SelectedParchmentTint
                            : (handle.Discovered ? UnselectedDiscoveredParchmentTint : UnselectedLockedParchmentTint);
                    }
                    else
                    {
                        handle.Background.color = isSelected
                            ? SelectedFallbackTint
                            : (handle.Discovered
                                ? new Color(0.20f, 0.16f, 0.13f, 0.96f)
                                : new Color(0.13f, 0.14f, 0.18f, 0.85f));
                    }
                }

                if (handle.TitleText != null)
                {
                    handle.TitleText.fontStyle = isSelected ? FontStyle.Bold : FontStyle.Normal;
                    if (useParchmentCard)
                    {
                        handle.TitleText.color = handle.Discovered || isSelected
                            ? rowTextColor
                            : Color.Lerp(rowTextColor, new Color(0.46f, 0.40f, 0.34f, 1f), 0.55f);
                    }
                    else
                    {
                        handle.TitleText.color = isSelected
                            ? new Color(1.00f, 0.90f, 0.64f, 1f)
                            : (handle.Discovered
                                ? new Color(0.94f, 0.84f, 0.62f, 1f)
                                : new Color(0.62f, 0.64f, 0.70f, 1f));
                    }
                }

                if (handle.PriceText != null)
                {
                    handle.PriceText.fontStyle = isSelected ? FontStyle.Bold : FontStyle.Normal;
                    handle.PriceText.color = useParchmentCard
                        ? Color.Lerp(rowTextColor, new Color(0.42f, 0.28f, 0.14f, 1f), isSelected ? 0.15f : 0.40f)
                        : new Color(0.92f, 0.78f, 0.48f, 1f);
                }
            }
        }

        private void PopulateDetailPage(RecipeSO recipe, bool discovered)
        {
            if (recipe == null)
            {
                if (detailCupImage != null) detailCupImage.enabled = false;
                if (detailUnknownBadgeText != null) detailUnknownBadgeText.gameObject.SetActive(false);
                if (detailTitleText != null) detailTitleText.text = "Нет рецептов в разделе";
                if (detailPriceText != null) detailPriceText.text = string.Empty;
                if (detailDescriptionText != null) detailDescriptionText.text = "Выберите другую вкладку, чтобы полистать записи бариста.";
                ClearContainer(detailIngredientsContainer);
                UpdateFlavorBars(0, 0, 0, 0, 0, dimmed: true);
                return;
            }

            if (discovered)
            {
                if (detailCupImage != null)
                {
                    if (recipe.cupSprite != null)
                    {
                        detailCupImage.enabled = true;
                        detailCupImage.sprite = recipe.cupSprite;
                        detailCupImage.preserveAspect = true;
                        detailCupImage.color = Color.white;
                    }
                    else
                    {
                        detailCupImage.enabled = false;
                    }
                }

                if (detailUnknownBadgeText != null)
                    detailUnknownBadgeText.gameObject.SetActive(false);

                if (detailTitleText != null)
                    detailTitleText.text = !string.IsNullOrEmpty(recipe.displayName) ? recipe.displayName : recipe.id;

                if (detailPriceText != null)
                    detailPriceText.text = $"₽ {recipe.basePrice}";

                if (detailDescriptionText != null)
                {
                    detailDescriptionText.text = !string.IsNullOrWhiteSpace(recipe.description)
                        ? recipe.description
                        : "Уютный авторский напиток ночной платформы.";
                }

                PopulateIngredientChips(recipe);

                FlavorProfile flavor = recipe.ComputeExpectedFlavor();
                UpdateFlavorBars(flavor.warmth, flavor.energy, flavor.sweetness, flavor.spice, flavor.smoothness, dimmed: false);
            }
            else
            {
                if (detailCupImage != null)
                {
                    if (recipe.cupSprite != null)
                    {
                        detailCupImage.enabled = true;
                        detailCupImage.sprite = recipe.cupSprite;
                        detailCupImage.preserveAspect = true;
                        detailCupImage.color = SilhouetteTint;
                    }
                    else if (uiWhiteSprite != null)
                    {
                        detailCupImage.enabled = true;
                        detailCupImage.sprite = uiWhiteSprite;
                        detailCupImage.preserveAspect = true;
                        detailCupImage.color = SilhouetteTint;
                    }
                    else
                    {
                        detailCupImage.enabled = false;
                    }
                }

                if (detailUnknownBadgeText != null)
                {
                    detailUnknownBadgeText.gameObject.SetActive(true);
                    detailUnknownBadgeText.text = "?";
                }

                if (detailTitleText != null)
                    detailTitleText.text = "Неизвестный рецепт";

                if (detailPriceText != null)
                    detailPriceText.text = "₽ ???";

                if (detailDescriptionText != null)
                {
                    detailDescriptionText.text =
                        $"Поэкспериментируйте за стойкой, чтобы открыть этот напиток.\nРаздел: {GetCategoryHintLabel(recipe)}";
                }

                ClearContainer(detailIngredientsContainer);
                if (detailIngredientsContainer != null)
                {
                    int componentCount = CountRecipeComponents(recipe);
                    string mysteryLabel = componentCount > 0
                        ? $"Секретный состав ({componentCount} комп.)"
                        : "Секретный состав";
                    CreateIngredientChip("Mystery", null, MysterySwatchColor, mysteryLabel, "?");
                }

                UpdateFlavorBars(0, 0, 0, 0, 0, dimmed: true);
            }
        }

        private void PopulateIngredientChips(RecipeSO recipe)
        {
            ClearContainer(detailIngredientsContainer);
            if (detailIngredientsContainer == null || recipe == null) return;

            if (recipe.requiredBase != null)
            {
                CreateIngredientChip(
                    recipe.requiredBase.id,
                    recipe.requiredBase.icon,
                    recipe.requiredBase.layerColor,
                    recipe.requiredBase.displayName,
                    null);
            }

            if (recipe.requiredLiquid != null)
            {
                CreateIngredientChip(
                    recipe.requiredLiquid.id,
                    recipe.requiredLiquid.icon,
                    recipe.requiredLiquid.layerColor,
                    recipe.requiredLiquid.displayName,
                    null);
            }

            if (recipe.requiresIce)
            {
                CreateIngredientChip("ice", null, IceSwatchColor, "Лёд", null);
            }

            if (recipe.requiredAddIns != null)
            {
                for (int i = 0; i < recipe.requiredAddIns.Count; i++)
                {
                    IngredientSO addIn = recipe.requiredAddIns[i];
                    if (addIn == null) continue;
                    CreateIngredientChip(addIn.id, addIn.icon, addIn.layerColor, addIn.displayName, null);
                }
            }
        }

        private void CreateIngredientChip(string key, Sprite icon, Color fallbackSwatchColor, string labelText, string badgeGlyph)
        {
            if (detailIngredientsContainer == null) return;

            var chip = new GameObject(
                $"Chip_{key}",
                typeof(RectTransform),
                typeof(Image),
                typeof(HorizontalLayoutGroup),
                typeof(LayoutElement));
            chip.transform.SetParent(detailIngredientsContainer, false);

            var le = chip.GetComponent<LayoutElement>();
            le.minHeight = 40f;
            le.preferredHeight = 42f;
            le.minWidth = 108f;

            bool useParchmentCard = rowCardSprite != null;
            var chipBg = chip.GetComponent<Image>();
            if (useParchmentCard)
            {
                chipBg.sprite = rowCardSprite;
                chipBg.type = Image.Type.Sliced;
                chipBg.color = new Color(0.98f, 0.94f, 0.86f, 0.96f);
            }
            else
            {
                if (uiWhiteSprite != null) chipBg.sprite = uiWhiteSprite;
                chipBg.color = new Color(0.24f, 0.19f, 0.14f, 0.94f);
            }

            var hlg = chip.GetComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(10, 12, 5, 5);
            hlg.spacing = 8f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            Font font = GetFont();

            var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            iconGo.transform.SetParent(chip.transform, false);
            var iconLe = iconGo.GetComponent<LayoutElement>();
            iconLe.minWidth = 28f;
            iconLe.minHeight = 28f;
            iconLe.preferredWidth = 28f;
            iconLe.preferredHeight = 28f;

            var iconImg = iconGo.GetComponent<Image>();
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;
            if (icon != null)
            {
                iconImg.sprite = icon;
                iconImg.color = Color.white;
            }
            else
            {
                if (uiWhiteSprite != null) iconImg.sprite = uiWhiteSprite;
                iconImg.color = fallbackSwatchColor;

                if (!string.IsNullOrEmpty(badgeGlyph))
                {
                    var glyphGo = new GameObject("Glyph", typeof(RectTransform), typeof(Text));
                    glyphGo.transform.SetParent(iconGo.transform, false);
                    var glyphRt = glyphGo.GetComponent<RectTransform>();
                    glyphRt.anchorMin = Vector2.zero;
                    glyphRt.anchorMax = Vector2.one;
                    glyphRt.offsetMin = Vector2.zero;
                    glyphRt.offsetMax = Vector2.zero;

                    var glyphText = glyphGo.GetComponent<Text>();
                    glyphText.font = font;
                    glyphText.fontSize = 18;
                    glyphText.fontStyle = FontStyle.Bold;
                    glyphText.alignment = TextAnchor.MiddleCenter;
                    glyphText.color = new Color(0.96f, 0.92f, 0.84f, 1f);
                    glyphText.raycastTarget = false;
                    glyphText.text = badgeGlyph;
                }
            }

            var labelGo = new GameObject("Label", typeof(RectTransform), typeof(Text), typeof(LayoutElement));
            labelGo.transform.SetParent(chip.transform, false);
            var labelLe = labelGo.GetComponent<LayoutElement>();
            labelLe.flexibleWidth = 1f;

            var label = labelGo.GetComponent<Text>();
            label.font = font;
            label.fontSize = 18;
            label.alignment = TextAnchor.MiddleLeft;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            label.raycastTarget = false;
            label.color = useParchmentCard ? rowTextColor : new Color(0.94f, 0.89f, 0.80f, 1f);
            label.text = !string.IsNullOrEmpty(labelText) ? labelText : key;
        }

        private void UpdateFlavorBars(int warmth, int energy, int sweetness, int spice, int smoothness, bool dimmed)
        {
            _flavorScratch[0] = warmth;
            _flavorScratch[1] = energy;
            _flavorScratch[2] = sweetness;
            _flavorScratch[3] = spice;
            _flavorScratch[4] = smoothness;

            float maxVal = FlavorProfile.MaxValue;

            if (_flavorBarsCoroutine != null)
            {
                StopCoroutine(_flavorBarsCoroutine);
                _flavorBarsCoroutine = null;
            }

            if (flavorBarFills != null)
            {
                int barCount = Mathf.Min(FlavorDimensionCount, flavorBarFills.Length);
                bool canAnimate = isActiveAndEnabled && overlayRoot != null && overlayRoot.activeInHierarchy;

                for (int i = 0; i < barCount; i++)
                {
                    Image bar = flavorBarFills[i];
                    if (bar == null) continue;

                    if (bar.sprite == null && uiWhiteSprite != null)
                        bar.sprite = uiWhiteSprite;

                    bar.type = Image.Type.Filled;
                    bar.fillMethod = Image.FillMethod.Horizontal;
                    bar.fillOrigin = (int)Image.OriginHorizontal.Left;

                    int clamped = Mathf.Clamp(_flavorScratch[i], FlavorProfile.MinValue, FlavorProfile.MaxValue);
                    float targetFill = dimmed ? 0f : clamped / maxVal;

                    _flavorStartFills[i] = bar.fillAmount;
                    _flavorTargetFills[i] = targetFill;

                    if (!canAnimate)
                        bar.fillAmount = targetFill;

                    Color baseColor = (_defaultFlavorBarColors != null && i < _defaultFlavorBarColors.Length)
                        ? _defaultFlavorBarColors[i]
                        : bar.color;
                    bar.color = dimmed ? Color.Lerp(baseColor, DimmedBarTarget, 0.65f) : baseColor;
                }

                if (canAnimate && barCount > 0)
                    _flavorBarsCoroutine = StartCoroutine(AnimateFlavorBars(barCount));
            }

            if (flavorValueTexts != null)
            {
                int textCount = Mathf.Min(FlavorDimensionCount, flavorValueTexts.Length);
                for (int i = 0; i < textCount; i++)
                {
                    Text valueText = flavorValueTexts[i];
                    if (valueText == null) continue;

                    int clamped = dimmed ? 0 : Mathf.Clamp(_flavorScratch[i], FlavorProfile.MinValue, FlavorProfile.MaxValue);
                    valueText.text = $"{clamped}/{FlavorProfile.MaxValue}";

                    Color baseColor = (_defaultFlavorTextColors != null && i < _defaultFlavorTextColors.Length)
                        ? _defaultFlavorTextColors[i]
                        : rowTextColor;
                    valueText.color = dimmed
                        ? new Color(baseColor.r, baseColor.g, baseColor.b, baseColor.a * 0.50f)
                        : baseColor;
                }
            }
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
                    modalAnimator.Configure(ModalAnimStyle.OpenBookCover);
                }
            }

            return modalAnimator;
        }

        private void CacheDetailPageVisuals()
        {
            if (detailPageRoot == null)
                return;

            if (_detailPageRect == null)
                _detailPageRect = detailPageRoot.GetComponent<RectTransform>();

            if (_detailPageRect != null && !_hasDetailPageRestPos)
            {
                _detailPageRestPos = _detailPageRect.anchoredPosition;
                _hasDetailPageRestPos = true;
            }

            if (_detailPageCanvasGroup == null)
            {
                _detailPageCanvasGroup = detailPageRoot.GetComponent<CanvasGroup>();
                if (_detailPageCanvasGroup == null)
                    _detailPageCanvasGroup = detailPageRoot.AddComponent<CanvasGroup>();
            }
        }

        private void PlayDetailPageTurn()
        {
            CacheDetailPageVisuals();

            if (_pageTurnCoroutine != null)
            {
                StopCoroutine(_pageTurnCoroutine);
                _pageTurnCoroutine = null;
            }

            if (!isActiveAndEnabled || detailPageRoot == null || !detailPageRoot.activeInHierarchy)
            {
                RestoreDetailPageRestPose();
                return;
            }

            _pageTurnCoroutine = StartCoroutine(AnimateDetailPageTurn());
        }

        private IEnumerator AnimateDetailPageTurn()
        {
            Vector2 startPos = _detailPageRestPos + new Vector2(PageTurnSlideOffsetX, 0f);
            if (_detailPageCanvasGroup != null)
                _detailPageCanvasGroup.alpha = PageTurnStartAlpha;
            if (_detailPageRect != null && _hasDetailPageRestPos)
                _detailPageRect.anchoredPosition = startPos;

            float elapsed = 0f;
            while (elapsed < PageTurnDurationSeconds)
            {
                yield return null;
                elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                float t = Mathf.Clamp01(elapsed / PageTurnDurationSeconds);
                float ease = EaseOutCubic(t);

                if (_detailPageCanvasGroup != null)
                    _detailPageCanvasGroup.alpha = Mathf.Lerp(PageTurnStartAlpha, 1f, ease);
                if (_detailPageRect != null && _hasDetailPageRestPos)
                    _detailPageRect.anchoredPosition = Vector2.LerpUnclamped(startPos, _detailPageRestPos, ease);
            }

            RestoreDetailPageRestPose();
            _pageTurnCoroutine = null;
        }

        private IEnumerator AnimateFlavorBars(int barCount)
        {
            float elapsed = 0f;
            while (elapsed < FlavorBarAnimDurationSeconds)
            {
                yield return null;
                elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                float t = Mathf.Clamp01(elapsed / FlavorBarAnimDurationSeconds);
                float ease = EaseOutCubic(t);

                for (int i = 0; i < barCount; i++)
                {
                    Image bar = flavorBarFills[i];
                    if (bar != null)
                        bar.fillAmount = Mathf.Lerp(_flavorStartFills[i], _flavorTargetFills[i], ease);
                }
            }

            for (int i = 0; i < barCount; i++)
            {
                Image bar = flavorBarFills[i];
                if (bar != null)
                    bar.fillAmount = _flavorTargetFills[i];
            }

            _flavorBarsCoroutine = null;
        }

        private void ResetFlavorBarsImmediate()
        {
            if (flavorBarFills == null)
                return;

            int barCount = Mathf.Min(FlavorDimensionCount, flavorBarFills.Length);
            for (int i = 0; i < barCount; i++)
            {
                if (flavorBarFills[i] != null)
                    flavorBarFills[i].fillAmount = 0f;
                _flavorStartFills[i] = 0f;
                _flavorTargetFills[i] = 0f;
            }
        }

        private void StopDetailAnimations()
        {
            if (_pageTurnCoroutine != null)
            {
                StopCoroutine(_pageTurnCoroutine);
                _pageTurnCoroutine = null;
            }

            if (_flavorBarsCoroutine != null)
            {
                StopCoroutine(_flavorBarsCoroutine);
                _flavorBarsCoroutine = null;
            }
        }

        private void RestoreDetailPageRestPose()
        {
            if (_detailPageRect != null && _hasDetailPageRestPos)
                _detailPageRect.anchoredPosition = _detailPageRestPos;
            if (_detailPageCanvasGroup != null)
                _detailPageCanvasGroup.alpha = 1f;
        }

        private static float EaseOutCubic(float t)
        {
            float inv = 1f - t;
            return 1f - (inv * inv * inv);
        }

        private static void EnsureTactileFeel(Component target)
        {
            if (target == null)
                return;

            if (target.GetComponent<TactileFeelAnimator>() == null)
                target.gameObject.AddComponent<TactileFeelAnimator>();
        }

        private bool IsRecipeDiscovered(RecipeSO recipe)
        {
            return recipe != null && _cachedRecipeBook != null && _cachedRecipeBook.IsDiscovered(recipe.id);
        }

        private static bool MatchesCategory(RecipeSO recipe, RecipeCategoryFilter filter)
        {
            if (recipe == null) return false;

            switch (filter)
            {
                case RecipeCategoryFilter.All:
                    return true;
                case RecipeCategoryFilter.Coffee:
                    return IsCoffeeRecipe(recipe);
                case RecipeCategoryFilter.Tea:
                    return IsTeaRecipe(recipe);
                case RecipeCategoryFilter.Iced:
                    return recipe.requiresIce;
                case RecipeCategoryFilter.Signature:
                    return IsSignatureRecipe(recipe);
                default:
                    return true;
            }
        }

        private static bool IsCoffeeRecipe(RecipeSO recipe)
        {
            if (recipe.requiresIce || recipe.requiredBase == null) return false;
            string id = recipe.requiredBase.id;
            return string.Equals(id, "base_espresso", StringComparison.Ordinal)
                || string.Equals(id, "base_filter", StringComparison.Ordinal);
        }

        private static bool IsTeaRecipe(RecipeSO recipe)
        {
            if (recipe.requiresIce || recipe.requiredBase == null) return false;
            string id = recipe.requiredBase.id;
            return string.Equals(id, "base_black_tea", StringComparison.Ordinal)
                || string.Equals(id, "base_green_tea", StringComparison.Ordinal)
                || string.Equals(id, "base_cocoa", StringComparison.Ordinal);
        }

        private static bool IsSignatureRecipe(RecipeSO recipe)
        {
            int addInCount = CountNonNullAddIns(recipe);
            return addInCount >= 2 || recipe.basePrice >= 195;
        }

        private static int CountNonNullAddIns(RecipeSO recipe)
        {
            if (recipe == null || recipe.requiredAddIns == null) return 0;
            int count = 0;
            for (int i = 0; i < recipe.requiredAddIns.Count; i++)
            {
                if (recipe.requiredAddIns[i] != null) count++;
            }
            return count;
        }

        private static int CountRecipeComponents(RecipeSO recipe)
        {
            if (recipe == null) return 0;
            int count = 0;
            if (recipe.requiredBase != null) count++;
            if (recipe.requiredLiquid != null) count++;
            if (recipe.requiresIce) count++;
            count += CountNonNullAddIns(recipe);
            return count;
        }

        private static string GetCategoryHintLabel(RecipeSO recipe)
        {
            bool signature = IsSignatureRecipe(recipe);
            if (recipe.requiresIce)
                return signature ? "Авторские холодные напитки со льдом" : "Холодные напитки со льдом";
            if (IsCoffeeRecipe(recipe))
                return signature ? "Авторский кофе" : "Кофейная классика";
            if (IsTeaRecipe(recipe))
                return signature ? "Авторский чай и какао" : "Чай и какао";
            return signature ? "Авторские напитки" : "Меню кофейни";
        }

        private Font GetFont()
        {
            if (_cachedFont == null)
                _cachedFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            return _cachedFont;
        }

        private static void ClearContainer(Transform container)
        {
            if (container == null) return;
            for (int i = container.childCount - 1; i >= 0; i--)
                Destroy(container.GetChild(i).gameObject);
        }

        private void CreateLegacyRecipeRow(RecipeSO recipe, bool discovered)
        {
            if (entriesContainer == null) return;

            var row = new GameObject($"Recipe_{recipe.id}", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            row.transform.SetParent(entriesContainer, false);

            var le = row.GetComponent<LayoutElement>();
            le.minHeight = 104f;
            le.preferredHeight = 110f;

            bool useParchmentCard = rowCardSprite != null;

            var bg = row.GetComponent<Image>();
            if (useParchmentCard)
            {
                bg.sprite = rowCardSprite;
                bg.type = Image.Type.Sliced;
                bg.color = discovered
                    ? Color.white
                    : new Color(0.84f, 0.80f, 0.74f, 0.94f);
            }
            else
            {
                if (uiWhiteSprite != null) bg.sprite = uiWhiteSprite;
                bg.color = discovered
                    ? new Color(0.20f, 0.16f, 0.13f, 0.96f)
                    : new Color(0.13f, 0.14f, 0.18f, 0.85f);
            }

            var vlg = row.GetComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(20, 20, 12, 12);
            vlg.spacing = 6f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            Font font = GetFont();

            var titleGo = new GameObject("Title", typeof(RectTransform), typeof(Text));
            titleGo.transform.SetParent(row.transform, false);
            var title = titleGo.GetComponent<Text>();
            title.font = font;
            title.fontSize = 24;
            title.fontStyle = FontStyle.Bold;
            if (useParchmentCard)
            {
                title.color = discovered
                    ? rowTextColor
                    : Color.Lerp(rowTextColor, new Color(0.46f, 0.40f, 0.34f, 1f), 0.55f);
            }
            else
            {
                title.color = discovered
                    ? new Color(0.96f, 0.84f, 0.56f, 1f)
                    : new Color(0.62f, 0.64f, 0.70f, 1f);
            }
            title.text = discovered
                ? $"{recipe.displayName} — ₽ {recipe.basePrice}"
                : $"??? ({recipe.displayName}) — ещё не открыт";

            var bodyGo = new GameObject("Body", typeof(RectTransform), typeof(Text));
            bodyGo.transform.SetParent(row.transform, false);
            var body = bodyGo.GetComponent<Text>();
            body.font = font;
            body.fontSize = 20;
            body.color = useParchmentCard
                ? Color.Lerp(rowTextColor, new Color(0.40f, 0.31f, 0.23f, 1f), 0.40f)
                : new Color(0.84f, 0.79f, 0.72f, 1f);

            if (discovered)
            {
                FlavorProfile f = recipe.ComputeExpectedFlavor();
                body.text = $"Состав: {FormatIngredients(recipe)}  |  Тепло {f.warmth} · Бодр {f.energy} · Слад {f.sweetness} · Прян {f.spice} · Мягк {f.smoothness}";
            }
            else
            {
                body.text = $"Подсказка: {FormatIngredients(recipe)}";
            }
        }

        private static string FormatIngredients(RecipeSO recipe)
        {
            var sb = new StringBuilder();
            if (recipe.requiredBase != null) sb.Append(recipe.requiredBase.displayName);
            if (recipe.requiredLiquid != null)
            {
                if (sb.Length > 0) sb.Append(" + ");
                sb.Append(recipe.requiredLiquid.displayName);
            }
            if (recipe.requiresIce)
            {
                if (sb.Length > 0) sb.Append(" + ");
                sb.Append("Лёд");
            }
            if (recipe.requiredAddIns != null)
            {
                for (int i = 0; i < recipe.requiredAddIns.Count; i++)
                {
                    if (recipe.requiredAddIns[i] == null) continue;
                    if (sb.Length > 0) sb.Append(" + ");
                    sb.Append(recipe.requiredAddIns[i].displayName);
                }
            }
            return sb.ToString();
        }
    }
}
