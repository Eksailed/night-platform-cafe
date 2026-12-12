using System;
using System.Collections.Generic;
using System.Text;
using NightPlatform.Crafting;
using NightPlatform.Data;
using UnityEngine;
using UnityEngine.UI;

namespace NightPlatform.UI
{
    public class CraftStationView : MonoBehaviour
    {
        [Header("Ingredient Containers")]
        [SerializeField] private Transform baseContainer;
        [SerializeField] private Transform liquidContainer;
        [SerializeField] private Transform addInContainer;
        [SerializeField] private Transform pastryContainer;
        [SerializeField] private GameObject pastrySectionRoot;

        [Header("Brass & Wood Shelf Tabs (Optional)")]
        [SerializeField] private Button tabBasesButton;
        [SerializeField] private Button tabLiquidsButton;
        [SerializeField] private Button tabAddInsButton;
        [SerializeField] private Button tabPastryButton;
        [SerializeField] private GameObject basesPanelRoot;
        [SerializeField] private GameObject liquidsPanelRoot;
        [SerializeField] private GameObject addInsPanelRoot;

        [Header("Ice Toggle")]
        [SerializeField] private Button iceToggleButton;
        [SerializeField] private Text iceToggleLabel;
        [SerializeField] private Image iceToggleBackground;

        [Header("Copper Hot-Water Kettle (Optional)")]
        [SerializeField] private Button hotWaterKettleButton;
        [SerializeField] private Image hotWaterKettleBackground;
        [SerializeField] private Text hotWaterKettleLabel;

        [Header("Brew Mini-Game")]
        [SerializeField] private HoldPointerTrigger brewHoldTrigger;
        [SerializeField] private Image brewButtonBackground;
        [SerializeField] private Text brewButtonLabel;
        [SerializeField] private Image brewProgressFill;
        [SerializeField] private RectTransform brewSweetSpotMarker;
        [SerializeField] private Text brewStatusText;
        [SerializeField] private AnalogBrewGaugeView analogBrewGauge;

        [Header("Cup Visual")]
        [SerializeField] private Image cupBaseLayer;
        [SerializeField] private Image cupLiquidLayer;
        [SerializeField] private Image cupAddInLayer;
        [SerializeField] private GameObject cupIceBadge;
        [SerializeField] private GameObject cupSteamVisual;
        [SerializeField] private Image cupSteamImage;
        [SerializeField] private CupSteamAnimator steamAnimator;
        [SerializeField] private CupCraftAnimator craftAnimator;
        [SerializeField] private GameObject cupPastryVisual;
        [SerializeField] private Text cupContentsSummaryText;
        [SerializeField] private Text cupFlavorPreviewText;

        [Header("Actions")]
        [SerializeField] private Button dumpButton;
        [SerializeField] private Button serveButton;
        [SerializeField] private Sprite uiWhiteSprite;
        [SerializeField] private Sprite ingredientTileSprite;

        [Header("Physical Oak Spice Shelf (Optional)")]
        [SerializeField] private Sprite brassNameplateSprite;
        [SerializeField] private bool usePhysicalJarTiles = false;

        [Header("Grind Coarseness Dial (Optional)")]
        [SerializeField] private Button grindCoarseButton;
        [SerializeField] private Button grindMediumButton;
        [SerializeField] private Button grindFineButton;
        [SerializeField] private Text grindEffectText;

        [Header("Latte Art Button (Optional)")]
        [SerializeField] private Button latteArtButton;
        [SerializeField] private Text latteArtButtonLabel;

        private sealed class SpawnedIngredientTile
        {
            public IngredientSO Ingredient;
            public Button Button;
            public Image IconImage;
            public GameObject StockBadgeRoot;
            public Image StockBadgeBackground;
            public Text StockBadgeText;
            public bool IsOutOfStock;
        }

        private static readonly Color ActiveTabBrassColor = new Color(0.902f, 0.702f, 0.306f, 1f);  // #E6B34E
        private static readonly Color InactiveTabWoodColor = new Color(0.243f, 0.157f, 0.102f, 1f); // #3E281A
        private static readonly Color ActiveTabTextColor = new Color(0.141f, 0.082f, 0.039f, 1f);   // #24150A
        private static readonly Color InactiveTabTextColor = new Color(0.933f, 0.863f, 0.753f, 1f); // #EEDCC0
        private static readonly Color ServeReadyEmeraldColor = new Color(0.22f, 0.60f, 0.42f, 1f);
        private static readonly Color ServeDisabledBronzeColor = new Color(0.32f, 0.24f, 0.17f, 0.88f);
        private static readonly Color BrassNameplateTextColor = new Color(1.00f, 0.953f, 0.839f, 1f); // #FFF3D6
        private static readonly Color BrassNameplateFallbackColor = new Color(0.36f, 0.24f, 0.12f, 0.95f);
        private static readonly Color JarHighlightGoldenTint = new Color(1.00f, 0.93f, 0.74f, 1f);
        private static readonly Color JarPressedAmberTint = new Color(0.86f, 0.70f, 0.46f, 1f);
        private static readonly Color JarDisabledTint = new Color(0.55f, 0.52f, 0.48f, 0.65f);
        private static readonly Color KettleIdleSolidColor = new Color(0.38f, 0.24f, 0.16f, 1f);
        private static readonly Color KettleActiveCopperGoldSolidColor = new Color(0.86f, 0.58f, 0.24f, 1f);
        private static readonly Color KettleActiveCopperGoldSpriteTint = new Color(1.00f, 0.90f, 0.66f, 1f);
        private static readonly Color StockBadgeNormalBgColor = new Color(0.20f, 0.12f, 0.08f, 0.92f);
        private static readonly Color StockBadgeNormalTextColor = new Color(1.00f, 0.953f, 0.839f, 1f);
        private static readonly Color StockBadgeLowBgColor = new Color(0.94f, 0.68f, 0.20f, 0.96f);
        private static readonly Color StockBadgeLowTextColor = new Color(0.141f, 0.082f, 0.039f, 1f);
        private static readonly Color StockBadgeEmptyBgColor = new Color(0.76f, 0.18f, 0.18f, 0.96f);
        private static readonly Color StockBadgeEmptyTextColor = new Color(1.00f, 0.94f, 0.92f, 1f);
        private static readonly Color StockBadgeBorderColor = new Color(0.84f, 0.66f, 0.30f, 0.72f);
        private static readonly Color LatteArtReadyColor = new Color(0.78f, 0.56f, 0.24f, 1f);
        private static readonly Color LatteArtDrawnColor = new Color(0.28f, 0.58f, 0.42f, 1f);

        private readonly List<Button> _spawnedButtons = new List<Button>();
        private readonly List<SpawnedIngredientTile> _spawnedTiles = new List<SpawnedIngredientTile>();
        private Font _cachedFont;
        private bool _stationInteractable = true;
        private IngredientCategory _activeTab = IngredientCategory.Base;
        private GrindSetting _currentGrind = GrindSetting.Medium;
        private bool _hasGrinderMk2;
        private bool _latteArtEligible;
        private LatteArtPattern _latteArtDrawnPattern = LatteArtPattern.None;
        private float _latteArtAccuracy;
        private bool _isPastryUnlocked;
        private bool _serveReadyTarget;
        private float _serveHighlightT;
        private bool _serveHighlightInitialized;
        private IngredientSO _prevBase;
        private IngredientSO _prevLiquid;
        private int _prevAddInCount;
        private IngredientSO _prevLastAddIn;
        private bool _prevHasIce;

        private bool HasCategoryTabs =>
            tabBasesButton != null ||
            tabLiquidsButton != null ||
            tabAddInsButton != null ||
            tabPastryButton != null;

        public event Action<IngredientSO> OnIngredientClicked;
        public event Action OnIceToggled;
        public event Action OnHotWaterClicked;
        public event Action OnBrewHoldStarted;
        public event Action OnBrewHoldReleased;
        public event Action OnDumpClicked;
        public event Action OnServeClicked;
        public event Action<GrindSetting> OnGrindChanged;
        public event Action OnLatteArtClicked;

        private void Awake()
        {
            _cachedFont = UiFontProvider.GetFont();
            ResolveCraftAnimator();

            if (iceToggleButton != null)
                iceToggleButton.onClick.AddListener(() => OnIceToggled?.Invoke());
            if (hotWaterKettleButton != null)
            {
                Transform kettleIconTr = hotWaterKettleButton.transform.Find("KettleIcon");
                if (kettleIconTr is RectTransform kIconRt)
                {
                    kIconRt.anchorMin = new Vector2(0.16f, 0.42f);
                    kIconRt.anchorMax = new Vector2(0.84f, 0.95f);
                }
                if (hotWaterKettleLabel != null)
                {
                    hotWaterKettleLabel.rectTransform.anchorMin = new Vector2(0.04f, 0.02f);
                    hotWaterKettleLabel.rectTransform.anchorMax = new Vector2(0.96f, 0.34f);
                    hotWaterKettleLabel.resizeTextMaxSize = 14;
                }
                hotWaterKettleButton.onClick.AddListener(() =>
                {
                    ResolveCraftAnimator();
                    if (craftAnimator != null)
                        craftAnimator.PlayKettleTilt();
                    OnHotWaterClicked?.Invoke();
                });
            }
            if (dumpButton != null)
                dumpButton.onClick.AddListener(() => OnDumpClicked?.Invoke());
            if (serveButton != null)
            {
                serveButton.onClick.AddListener(() =>
                {
                    ResolveCraftAnimator();
                    if (craftAnimator != null)
                        craftAnimator.PlayServeGlide();
                    OnServeClicked?.Invoke();
                });
            }

            if (tabBasesButton != null)
                tabBasesButton.onClick.AddListener(() => SelectCategoryTab(IngredientCategory.Base));
            if (tabLiquidsButton != null)
                tabLiquidsButton.onClick.AddListener(() => SelectCategoryTab(IngredientCategory.Liquid));
            if (tabAddInsButton != null)
                tabAddInsButton.onClick.AddListener(() => SelectCategoryTab(IngredientCategory.AddIn));
            if (tabPastryButton != null)
                tabPastryButton.onClick.AddListener(() => SelectCategoryTab(IngredientCategory.Pastry));

            if (grindCoarseButton != null)
                grindCoarseButton.onClick.AddListener(() => SelectGrindSetting(GrindSetting.Coarse));
            if (grindMediumButton != null)
                grindMediumButton.onClick.AddListener(() => SelectGrindSetting(GrindSetting.Medium));
            if (grindFineButton != null)
                grindFineButton.onClick.AddListener(() => SelectGrindSetting(GrindSetting.Fine));

            if (latteArtButton != null)
                latteArtButton.onClick.AddListener(() => OnLatteArtClicked?.Invoke());

            if (brewHoldTrigger != null)
            {
                brewHoldTrigger.OnHoldBegan += () =>
                {
                    ResolveCraftAnimator();
                    if (craftAnimator != null && _prevBase != null)
                        craftAnimator.SetBrewingActive(true);
                    OnBrewHoldStarted?.Invoke();
                };
                brewHoldTrigger.OnHoldEnded += () =>
                {
                    ResolveCraftAnimator();
                    if (craftAnimator != null)
                        craftAnimator.SetBrewingActive(false);
                    OnBrewHoldReleased?.Invoke();
                };
            }

            if (cupSteamImage != null)
            {
                cupSteamImage.color = Color.clear;
                cupSteamImage.enabled = false;
            }

            if (HasCategoryTabs)
                ApplyCategoryTabVisuals();

            if (grindCoarseButton != null || grindMediumButton != null || grindFineButton != null || grindEffectText != null)
                SetGrindDisplay(_currentGrind, _hasGrinderMk2);

            ApplyLatteArtVisuals();
        }

        private void Update()
        {
            if (serveButton == null || serveButton.image == null)
                return;

            float target = _serveReadyTarget ? 1f : 0f;
            if (!_serveHighlightInitialized)
            {
                _serveHighlightT = target;
                _serveHighlightInitialized = true;
                ApplyServeButtonColor();
                return;
            }

            if (Mathf.Abs(_serveHighlightT - target) > 0.001f)
            {
                float dt = Time.deltaTime;
                float step = dt > 0f ? (dt / 0.16f) : 1f;
                _serveHighlightT = Mathf.MoveTowards(_serveHighlightT, target, step);
                ApplyServeButtonColor();
            }
        }

        public void SelectCategoryTab(IngredientCategory category)
        {
            if (category == IngredientCategory.Pastry && !_isPastryUnlocked)
                category = IngredientCategory.Base;

            _activeTab = category;
            if (cupSteamImage != null)
            {
                cupSteamImage.color = Color.clear;
                cupSteamImage.enabled = false;
            }

            if (HasCategoryTabs)
                ApplyCategoryTabVisuals();

            if (grindCoarseButton != null || grindMediumButton != null || grindFineButton != null || grindEffectText != null)
                SetGrindDisplay(_currentGrind, _hasGrinderMk2);

            ApplyLatteArtVisuals();
        }

        public void SetGrindDisplay(GrindSetting grind, bool hasGrinderMk2)
        {
            _currentGrind = grind;
            _hasGrinderMk2 = hasGrinderMk2;

            StyleTabButton(grindCoarseButton, grind == GrindSetting.Coarse);
            StyleTabButton(grindMediumButton, grind == GrindSetting.Medium);
            StyleTabButton(grindFineButton, grind == GrindSetting.Fine);

            if (grindEffectText != null)
            {
                string effectLabel;
                switch (grind)
                {
                    case GrindSetting.Coarse:
                        effectLabel = "Помол: Крупный (+1 мягкость, быстрее)";
                        break;
                    case GrindSetting.Fine:
                        effectLabel = "Помол: Мелкий (+1 бодрость и тепло)";
                        break;
                    default:
                        effectLabel = "Помол: Средний (баланс)";
                        break;
                }

                grindEffectText.text = hasGrinderMk2 ? $"{effectLabel} · Mk2 ✦" : effectLabel;
            }
        }

        public void SetLatteArtStatus(bool canDraw, LatteArtPattern drawnPattern, float accuracy)
        {
            _latteArtEligible = canDraw;
            _latteArtDrawnPattern = canDraw ? drawnPattern : LatteArtPattern.None;
            _latteArtAccuracy = canDraw ? (accuracy > 1f ? Mathf.Clamp01(accuracy / 100f) : Mathf.Clamp01(accuracy)) : 0f;
            ApplyLatteArtVisuals();
        }

        public void RebuildIngredientButtons(
            IReadOnlyList<IngredientSO> allIngredients,
            IIngredientAvailability availability,
            IIngredientStockProvider stockProvider = null)
        {
            ClearContainer(baseContainer);
            ClearContainer(liquidContainer);
            ClearContainer(addInContainer);
            ClearContainer(pastryContainer);
            _spawnedButtons.Clear();
            _spawnedTiles.Clear();

            if (iceToggleButton != null)
                iceToggleButton.gameObject.SetActive(availability != null && availability.IsIceUnlocked);

            if (hotWaterKettleButton != null)
                hotWaterKettleButton.gameObject.SetActive(availability == null || availability.IsUnlocked("liq_water"));

            _isPastryUnlocked = availability != null && availability.IsPastryUnlocked;
            if (HasCategoryTabs)
            {
                if (tabPastryButton != null)
                    tabPastryButton.gameObject.SetActive(_isPastryUnlocked);
                if (_activeTab == IngredientCategory.Pastry && !_isPastryUnlocked)
                    _activeTab = IngredientCategory.Base;
                ApplyCategoryTabVisuals();
            }
            else if (pastrySectionRoot != null)
            {
                pastrySectionRoot.SetActive(_isPastryUnlocked);
            }

            if (allIngredients == null) return;

            for (int i = 0; i < allIngredients.Count; i++)
            {
                IngredientSO ing = allIngredients[i];
                if (ing == null) continue;

                bool unlocked = availability == null
                    ? ing.isUnlockedByDefault
                    : (ing.category == IngredientCategory.Pastry
                        ? availability.IsPastryUnlocked
                        : availability.IsUnlocked(ing.id));

                if (!unlocked) continue;

                // Physical Copper Hot-Water Kettle replaces liq_water in the Milk/Liquids shelf tab.
                if (hotWaterKettleButton != null && string.Equals(ing.id, "liq_water", StringComparison.Ordinal))
                    continue;

                Transform targetParent = GetParentForCategory(ing.category);
                if (targetParent == null) continue;

                SpawnedIngredientTile tile = CreateIngredientTile(targetParent, ing);
                _spawnedTiles.Add(tile);
                _spawnedButtons.Add(tile.Button);
            }

            RefreshIngredientStocks(stockProvider);
            SetInteractable(_stationInteractable);
        }

        public void RefreshIngredientStocks(IIngredientStockProvider stockProvider)
        {
            for (int i = 0; i < _spawnedTiles.Count; i++)
            {
                ApplyTileStockVisual(_spawnedTiles[i], stockProvider);
            }
        }

        public void RefreshCupVisual(CupState cup, bool canServeNow)
        {
            if (cup == null) return;

            ResolveCraftAnimator();

            var layers = new List<Color>();
            var rawColors = cup.GetLayerColors();
            if (rawColors != null)
            {
                foreach (Color c in rawColors)
                    layers.Add(c);
            }

            SetLayerVisual(cupBaseLayer, cup.Base != null, cup.Base != null ? cup.Base.layerColor : Color.clear);
            SetLayerVisual(cupLiquidLayer, cup.Liquid != null, cup.Liquid != null ? cup.Liquid.layerColor : Color.clear);

            Color addInColor = Color.clear;
            int addInCount = cup.AddIns != null ? cup.AddIns.Count : 0;
            IngredientSO lastAddIn = addInCount > 0 ? cup.AddIns[addInCount - 1] : null;
            if (lastAddIn != null)
                addInColor = lastAddIn.layerColor;
            else if (layers.Count >= 3)
                addInColor = layers[2];
            SetLayerVisual(cupAddInLayer, addInCount > 0, addInColor);

            if (craftAnimator != null)
            {
                if (cup.Base == null)
                    craftAnimator.ResetLayer(CupCraftAnimator.CupLayerSlot.Base);
                else if (cup.Base != _prevBase)
                    craftAnimator.PlayLayerPour(CupCraftAnimator.CupLayerSlot.Base);

                if (cup.Liquid == null)
                    craftAnimator.ResetLayer(CupCraftAnimator.CupLayerSlot.Liquid);
                else if (cup.Liquid != _prevLiquid)
                    craftAnimator.PlayLayerPour(CupCraftAnimator.CupLayerSlot.Liquid);

                if (addInCount == 0)
                {
                    craftAnimator.ResetLayer(CupCraftAnimator.CupLayerSlot.AddIn);
                }
                else if (addInCount > _prevAddInCount || (lastAddIn != null && lastAddIn != _prevLastAddIn))
                {
                    craftAnimator.PlayLayerPour(CupCraftAnimator.CupLayerSlot.AddIn);
                    Color sparkColor = lastAddIn != null ? lastAddIn.layerColor : addInColor;
                    craftAnimator.SpawnIngredientParticles(sparkColor, isIce: false);
                }

                if (cup.HasIce && !_prevHasIce)
                    craftAnimator.SpawnIngredientParticles(new Color(0.72f, 0.90f, 1f, 0.92f), isIce: true);
            }

            bool cupSurfaceChanged = cup.Base != _prevBase || cup.Liquid != _prevLiquid || cup.HasIce != _prevHasIce;
            _prevBase = cup.Base;
            _prevLiquid = cup.Liquid;
            _prevAddInCount = addInCount;
            _prevLastAddIn = lastAddIn;
            _prevHasIce = cup.HasIce;

            bool canDrawLatteArt = IsCupEligibleForLatteArt(cup);
            if (!canDrawLatteArt || cupSurfaceChanged)
            {
                _latteArtDrawnPattern = LatteArtPattern.None;
                _latteArtAccuracy = 0f;
            }
            _latteArtEligible = canDrawLatteArt;
            ApplyLatteArtVisuals();

            if (cupIceBadge != null)
                cupIceBadge.SetActive(cup.HasIce);

            if (iceToggleLabel != null)
                iceToggleLabel.text = cup.HasIce ? "❄ Лёд: ВКЛ" : "❄ Лёд: ВЫКЛ";
            if (iceToggleBackground != null)
                iceToggleBackground.color = cup.HasIce
                    ? new Color(0.28f, 0.56f, 0.72f, 1f)
                    : new Color(0.22f, 0.26f, 0.34f, 1f);

            bool hasHotWater = cup.Liquid != null && string.Equals(cup.Liquid.id, "liq_water", StringComparison.Ordinal);
            if (hotWaterKettleLabel != null)
                hotWaterKettleLabel.text = hasHotWater ? "♨ Кипяток ✓" : "♨ Кипяток";
            if (hotWaterKettleBackground != null)
            {
                bool hasCustomKettleSprite = hotWaterKettleBackground.sprite != null && hotWaterKettleBackground.sprite != uiWhiteSprite;
                if (hasCustomKettleSprite)
                {
                    hotWaterKettleBackground.color = hasHotWater ? KettleActiveCopperGoldSpriteTint : Color.white;
                }
                else
                {
                    hotWaterKettleBackground.color = hasHotWater ? KettleActiveCopperGoldSolidColor : KettleIdleSolidColor;
                }
            }

            bool showSteam = cup.Base != null && !cup.HasIce;
            if (cupSteamImage != null)
            {
                cupSteamImage.color = Color.clear;
                cupSteamImage.enabled = false;
            }
            if (cupSteamVisual != null)
                cupSteamVisual.SetActive(showSteam);
            if (steamAnimator != null)
                steamAnimator.SetCupState(cup.Base != null, cup.HasIce, cup.IsPerfectBrew);

            if (cupPastryVisual != null)
                cupPastryVisual.SetActive(cup.Pastry != null);

            if (cupContentsSummaryText != null)
                cupContentsSummaryText.text = BuildContentsText(cup);

            if (cupFlavorPreviewText != null)
            {
                if (cup.Base == null)
                {
                    cupFlavorPreviewText.text = "Выберите основу, чтобы начать напиток";
                }
                else
                {
                    FlavorProfile f = cup.ComputeFlavorProfile();
                    cupFlavorPreviewText.text =
                        $"Тепло {f.warmth} · Бодр {f.energy} · Слад {f.sweetness} · Прян {f.spice} · Мягк {f.smoothness}";
                }
            }

            bool serveReady = _stationInteractable && canServeNow && cup.CanServe;
            _serveReadyTarget = serveReady;
            if (serveButton != null)
            {
                serveButton.interactable = serveReady;
                if (!_serveHighlightInitialized || !Application.isPlaying)
                {
                    _serveHighlightT = serveReady ? 1f : 0f;
                    _serveHighlightInitialized = true;
                    ApplyServeButtonColor();
                }
            }
            if (dumpButton != null)
                dumpButton.interactable = _stationInteractable && (cup.Base != null || cup.Liquid != null || cup.HasIce || cup.Pastry != null || (cup.AddIns != null && cup.AddIns.Count > 0));
        }

        public void UpdateBrewBar(BrewMiniGameModel brewModel, bool simplifiedMode, bool hasBase)
        {
            if (brewModel == null) return;

            if (analogBrewGauge != null)
                analogBrewGauge.UpdateGauge(brewModel, simplifiedMode, hasBase);

            if (brewProgressFill != null)
                brewProgressFill.fillAmount = Mathf.Clamp01(brewModel.Progress);

            if (brewSweetSpotMarker != null)
            {
                brewSweetSpotMarker.anchorMin = new Vector2(Mathf.Clamp01(brewModel.SweetSpotMin), 0f);
                brewSweetSpotMarker.anchorMax = new Vector2(Mathf.Clamp01(brewModel.SweetSpotMax), 1f);
                brewSweetSpotMarker.offsetMin = Vector2.zero;
                brewSweetSpotMarker.offsetMax = Vector2.zero;
            }

            if (brewButtonLabel != null)
            {
                brewButtonLabel.text = simplifiedMode
                    ? "☕ Пролить (1 тап)"
                    : (brewModel.IsHolding ? "Отпустите в золотой зоне!" : "☕ Удерживать для пролива");
            }

            if (brewButtonBackground != null)
            {
                brewButtonBackground.color = brewModel.IsHolding
                    ? new Color(0.76f, 0.48f, 0.18f, 1f)
                    : (brewModel.LastResultPerfect
                        ? new Color(0.36f, 0.54f, 0.34f, 1f)
                        : new Color(0.46f, 0.30f, 0.18f, 1f));
            }

            if (brewStatusText != null)
            {
                if (!hasBase)
                    brewStatusText.text = "Сначала налейте основу";
                else if (brewModel.IsHolding)
                    brewStatusText.text = "Экстракция… поймайте золотую зону!";
                else if (brewModel.LastResultPerfect)
                    brewStatusText.text = "✦ Идеальная заварка (+15% чаевых)";
                else
                    brewStatusText.text = simplifiedMode ? "Упрощённая варка включена" : "Опциональный бонус за пролив";
            }

            if (brewHoldTrigger != null)
                brewHoldTrigger.interactable = _stationInteractable && hasBase;

            ResolveCraftAnimator();
            if (craftAnimator != null)
                craftAnimator.SetBrewingActive(_stationInteractable && hasBase && brewModel.IsHolding);
        }

        public void SetInteractable(bool interactable)
        {
            _stationInteractable = interactable;
            for (int i = 0; i < _spawnedTiles.Count; i++)
            {
                SpawnedIngredientTile tile = _spawnedTiles[i];
                if (tile != null && tile.Button != null)
                    tile.Button.interactable = interactable && !tile.IsOutOfStock;
            }
            if (iceToggleButton != null)
                iceToggleButton.interactable = interactable;
            if (hotWaterKettleButton != null)
                hotWaterKettleButton.interactable = interactable;
            if (grindCoarseButton != null)
                grindCoarseButton.interactable = interactable;
            if (grindMediumButton != null)
                grindMediumButton.interactable = interactable;
            if (grindFineButton != null)
                grindFineButton.interactable = interactable;
            if (latteArtButton != null)
                latteArtButton.interactable = interactable && _latteArtEligible;
            if (brewHoldTrigger != null)
                brewHoldTrigger.interactable = interactable;
            if (!interactable)
            {
                _serveReadyTarget = false;
                if (serveButton != null)
                {
                    serveButton.interactable = false;
                    if (!Application.isPlaying)
                    {
                        _serveHighlightT = 0f;
                        ApplyServeButtonColor();
                    }
                }
                if (dumpButton != null) dumpButton.interactable = false;
                if (craftAnimator != null) craftAnimator.SetBrewingActive(false);
            }
        }

        private void SelectGrindSetting(GrindSetting setting)
        {
            SetGrindDisplay(setting, _hasGrinderMk2);
            OnGrindChanged?.Invoke(setting);
        }

        private static bool IsCupEligibleForLatteArt(CupState cup)
        {
            if (cup == null || cup.Base == null || cup.HasIce || cup.Liquid == null)
                return false;

            if (string.Equals(cup.Liquid.id, "liq_water", StringComparison.Ordinal))
                return false;

            if (string.Equals(cup.Base.id, "base_black_tea", StringComparison.Ordinal)
                || string.Equals(cup.Base.id, "base_green_tea", StringComparison.Ordinal))
                return false;

            return true;
        }

        private void ApplyLatteArtVisuals()
        {
            if (latteArtButton != null)
            {
                latteArtButton.gameObject.SetActive(_latteArtEligible);
                latteArtButton.interactable = _stationInteractable && _latteArtEligible;

                if (latteArtButton.image != null)
                {
                    bool hasCustomSprite = latteArtButton.image.sprite != null && latteArtButton.image.sprite != uiWhiteSprite;
                    if (!hasCustomSprite)
                    {
                        latteArtButton.image.color = _latteArtDrawnPattern != LatteArtPattern.None
                            ? LatteArtDrawnColor
                            : LatteArtReadyColor;
                    }
                }
            }

            if (latteArtButtonLabel != null)
            {
                if (_latteArtDrawnPattern != LatteArtPattern.None)
                {
                    int pct = Mathf.Clamp(Mathf.RoundToInt(_latteArtAccuracy * 100f), 0, 100);
                    latteArtButtonLabel.text = $"♥ {pct}% ✓";
                }
                else
                {
                    latteArtButtonLabel.text = "♥ Латте-арт";
                }
            }
        }

        private void ApplyTileStockVisual(SpawnedIngredientTile tile, IIngredientStockProvider stockProvider)
        {
            if (tile == null || tile.Button == null)
                return;

            bool trackStock = stockProvider != null
                && tile.Ingredient != null
                && !stockProvider.IsInfiniteStock(tile.Ingredient.id);

            if (!trackStock)
            {
                tile.IsOutOfStock = false;
                if (tile.StockBadgeRoot != null)
                    tile.StockBadgeRoot.SetActive(false);
                if (tile.IconImage != null)
                    tile.IconImage.color = Color.white;
                tile.Button.interactable = _stationInteractable;
                return;
            }

            int stock = stockProvider.GetStock(tile.Ingredient.id);
            bool isEmpty = stock <= 0;
            bool isLow = !isEmpty && (stock <= 3 || stockProvider.IsLowStock(tile.Ingredient.id));
            tile.IsOutOfStock = isEmpty;

            if (tile.StockBadgeRoot != null)
                tile.StockBadgeRoot.SetActive(true);

            if (isEmpty)
            {
                if (tile.StockBadgeBackground != null)
                    tile.StockBadgeBackground.color = StockBadgeEmptyBgColor;
                if (tile.StockBadgeText != null)
                {
                    tile.StockBadgeText.text = "0";
                    tile.StockBadgeText.color = StockBadgeEmptyTextColor;
                }
                if (tile.IconImage != null)
                    tile.IconImage.color = JarDisabledTint;
                tile.Button.interactable = false;
            }
            else if (isLow)
            {
                if (tile.StockBadgeBackground != null)
                    tile.StockBadgeBackground.color = StockBadgeLowBgColor;
                if (tile.StockBadgeText != null)
                {
                    tile.StockBadgeText.text = $"×{stock}!";
                    tile.StockBadgeText.color = StockBadgeLowTextColor;
                }
                if (tile.IconImage != null)
                    tile.IconImage.color = Color.white;
                tile.Button.interactable = _stationInteractable;
            }
            else
            {
                if (tile.StockBadgeBackground != null)
                    tile.StockBadgeBackground.color = StockBadgeNormalBgColor;
                if (tile.StockBadgeText != null)
                {
                    tile.StockBadgeText.text = $"×{stock}";
                    tile.StockBadgeText.color = StockBadgeNormalTextColor;
                }
                if (tile.IconImage != null)
                    tile.IconImage.color = Color.white;
                tile.Button.interactable = _stationInteractable;
            }
        }

        private void AttachStockBadge(GameObject tileRoot, SpawnedIngredientTile tile)
        {
            var badgeGo = new GameObject("StockBadge", typeof(RectTransform), typeof(Image));
            badgeGo.transform.SetParent(tileRoot.transform, false);
            var badgeRt = badgeGo.GetComponent<RectTransform>();
            badgeRt.anchorMin = new Vector2(1f, 1f);
            badgeRt.anchorMax = new Vector2(1f, 1f);
            badgeRt.pivot = new Vector2(1f, 1f);
            badgeRt.anchoredPosition = new Vector2(-4f, -4f);
            badgeRt.sizeDelta = new Vector2(46f, 22f);

            var badgeImg = badgeGo.GetComponent<Image>();
            if (uiWhiteSprite != null) badgeImg.sprite = uiWhiteSprite;
            badgeImg.color = StockBadgeNormalBgColor;
            badgeImg.raycastTarget = false;

            var outline = badgeGo.AddComponent<Outline>();
            outline.effectColor = StockBadgeBorderColor;
            outline.effectDistance = new Vector2(1f, -1f);

            var countGo = new GameObject("Count", typeof(RectTransform), typeof(Text));
            countGo.transform.SetParent(badgeGo.transform, false);
            var countRt = countGo.GetComponent<RectTransform>();
            countRt.anchorMin = Vector2.zero;
            countRt.anchorMax = Vector2.one;
            countRt.offsetMin = new Vector2(4f, 1f);
            countRt.offsetMax = new Vector2(-4f, -1f);

            var countText = countGo.GetComponent<Text>();
            countText.font = _cachedFont != null ? _cachedFont : UiFontProvider.GetFont();
            countText.fontSize = 13;
            countText.fontStyle = FontStyle.Bold;
            countText.resizeTextForBestFit = true;
            countText.resizeTextMinSize = 10;
            countText.resizeTextMaxSize = 14;
            countText.alignment = TextAnchor.MiddleCenter;
            countText.color = StockBadgeNormalTextColor;
            countText.horizontalOverflow = HorizontalWrapMode.Overflow;
            countText.verticalOverflow = VerticalWrapMode.Truncate;
            countText.raycastTarget = false;

            badgeGo.SetActive(false);

            tile.StockBadgeRoot = badgeGo;
            tile.StockBadgeBackground = badgeImg;
            tile.StockBadgeText = countText;
        }

        private void ResolveCraftAnimator()
        {
            if (craftAnimator == null)
                craftAnimator = GetComponent<CupCraftAnimator>();

            if (craftAnimator != null)
            {
                craftAnimator.BindFallbackReferences(
                    cupBaseLayer,
                    cupLiquidLayer,
                    cupAddInLayer,
                    hotWaterKettleButton != null ? hotWaterKettleButton.transform as RectTransform : null);
            }
        }

        private void ApplyServeButtonColor()
        {
            if (serveButton == null || serveButton.image == null)
                return;

            serveButton.image.color = Color.Lerp(ServeDisabledBronzeColor, ServeReadyEmeraldColor, _serveHighlightT);
        }

        private void ApplyCategoryTabVisuals()
        {
            if (basesPanelRoot != null)
                basesPanelRoot.SetActive(_activeTab == IngredientCategory.Base);
            if (liquidsPanelRoot != null)
                liquidsPanelRoot.SetActive(_activeTab == IngredientCategory.Liquid);
            if (addInsPanelRoot != null)
                addInsPanelRoot.SetActive(_activeTab == IngredientCategory.AddIn);
            if (pastrySectionRoot != null)
                pastrySectionRoot.SetActive(_isPastryUnlocked && _activeTab == IngredientCategory.Pastry);

            StyleTabButton(tabBasesButton, _activeTab == IngredientCategory.Base);
            StyleTabButton(tabLiquidsButton, _activeTab == IngredientCategory.Liquid);
            StyleTabButton(tabAddInsButton, _activeTab == IngredientCategory.AddIn);
            StyleTabButton(tabPastryButton, _isPastryUnlocked && _activeTab == IngredientCategory.Pastry);
        }

        private static void StyleTabButton(Button tabButton, bool isActive)
        {
            if (tabButton == null)
                return;

            ColorBlock colors = tabButton.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.06f, 1.02f, 0.94f, 1f);
            colors.pressedColor = new Color(0.92f, 0.88f, 0.80f, 1f);
            colors.selectedColor = Color.white;
            colors.disabledColor = new Color(0.75f, 0.72f, 0.68f, 0.95f);
            colors.colorMultiplier = 1f;
            tabButton.colors = colors;

            if (tabButton.image != null)
                tabButton.image.color = isActive ? ActiveTabBrassColor : InactiveTabWoodColor;

            Text label = tabButton.GetComponentInChildren<Text>(true);
            if (label != null)
            {
                label.color = isActive ? ActiveTabTextColor : InactiveTabTextColor;
                label.fontStyle = isActive ? FontStyle.Bold : FontStyle.Normal;
            }
        }

        private Transform GetParentForCategory(IngredientCategory category)
        {
            switch (category)
            {
                case IngredientCategory.Base: return baseContainer;
                case IngredientCategory.Liquid: return liquidContainer;
                case IngredientCategory.AddIn: return addInContainer;
                case IngredientCategory.Pastry: return pastryContainer;
                default: return null;
            }
        }

        private SpawnedIngredientTile CreateIngredientTile(Transform parent, IngredientSO ing)
        {
            if (usePhysicalJarTiles)
                return CreatePhysicalJarButton(parent, ing);

            var go = new GameObject($"Btn_{ing.id}", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement), typeof(TactileFeelAnimator));
            go.transform.SetParent(parent, false);

            var layout = go.GetComponent<LayoutElement>();
            layout.minWidth = 148f;
            layout.minHeight = 112f;
            layout.preferredWidth = 172f;
            layout.preferredHeight = 116f;

            var bg = go.GetComponent<Image>();
            if (ingredientTileSprite != null)
            {
                bg.sprite = ingredientTileSprite;
                bg.type = Image.Type.Sliced;
                bg.color = Color.Lerp(Color.white, ing.layerColor, 0.14f);
            }
            else
            {
                if (uiWhiteSprite != null) bg.sprite = uiWhiteSprite;
                bg.color = Color.Lerp(new Color(0.24f, 0.18f, 0.14f, 1f), ing.layerColor, 0.22f);
            }

            bool hasIcon = ing.icon != null;
            Image iconImage = null;

            if (hasIcon)
            {
                var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
                iconGo.transform.SetParent(go.transform, false);
                var iconRt = iconGo.GetComponent<RectTransform>();
                iconRt.anchorMin = new Vector2(0.14f, 0.36f);
                iconRt.anchorMax = new Vector2(0.86f, 0.92f);
                iconRt.offsetMin = Vector2.zero;
                iconRt.offsetMax = Vector2.zero;

                var iconImg = iconGo.GetComponent<Image>();
                iconImg.sprite = ing.icon;
                iconImg.preserveAspect = true;
                iconImg.color = Color.white;
                iconImg.raycastTarget = false;
                iconImage = iconImg;
            }
            else
            {
                // Rich color swatch badge when no custom icon sprite is assigned
                var badgeFrameGo = new GameObject("SwatchBadge", typeof(RectTransform), typeof(Image));
                badgeFrameGo.transform.SetParent(go.transform, false);
                var frameRt = badgeFrameGo.GetComponent<RectTransform>();
                frameRt.anchorMin = new Vector2(0.5f, 0.66f);
                frameRt.anchorMax = new Vector2(0.5f, 0.66f);
                frameRt.pivot = new Vector2(0.5f, 0.5f);
                frameRt.sizeDelta = new Vector2(54f, 40f);
                frameRt.anchoredPosition = Vector2.zero;

                var frameImg = badgeFrameGo.GetComponent<Image>();
                if (uiWhiteSprite != null) frameImg.sprite = uiWhiteSprite;
                frameImg.color = new Color(0.76f, 0.58f, 0.28f, 0.92f);
                frameImg.raycastTarget = false;

                var swatchFillGo = new GameObject("SwatchFill", typeof(RectTransform), typeof(Image));
                swatchFillGo.transform.SetParent(badgeFrameGo.transform, false);
                var fillRt = swatchFillGo.GetComponent<RectTransform>();
                fillRt.anchorMin = Vector2.zero;
                fillRt.anchorMax = Vector2.one;
                fillRt.offsetMin = new Vector2(3f, 3f);
                fillRt.offsetMax = new Vector2(-3f, -3f);

                var swatchImg = swatchFillGo.GetComponent<Image>();
                if (uiWhiteSprite != null) swatchImg.sprite = uiWhiteSprite;
                swatchImg.color = ing.layerColor;
                swatchImg.raycastTarget = false;
            }

            var labelGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            labelGo.transform.SetParent(go.transform, false);
            var labelRt = labelGo.GetComponent<RectTransform>();
            labelRt.anchorMin = new Vector2(0f, 0f);
            labelRt.anchorMax = new Vector2(1f, 0.38f);
            labelRt.offsetMin = new Vector2(8f, 5f);
            labelRt.offsetMax = new Vector2(-8f, -2f);

            var text = labelGo.GetComponent<Text>();
            text.font = _cachedFont != null ? _cachedFont : UiFontProvider.GetFont();
            text.fontSize = 19;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 13;
            text.resizeTextMaxSize = 21;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = new Color(0.97f, 0.93f, 0.86f, 1f);
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.raycastTarget = false;
            text.text = ing.displayName;

            var shadow = labelGo.AddComponent<Shadow>();
            shadow.effectColor = new Color(0.08f, 0.05f, 0.03f, 0.80f);
            shadow.effectDistance = new Vector2(0f, -1f);

            var btn = go.GetComponent<Button>();
            var colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.08f, 1.04f, 0.96f, 1f);
            colors.pressedColor = new Color(0.82f, 0.78f, 0.72f, 1f);
            colors.disabledColor = new Color(0.55f, 0.55f, 0.55f, 0.65f);
            btn.colors = colors;

            IngredientSO captured = ing;
            btn.onClick.AddListener(() => OnIngredientClicked?.Invoke(captured));

            var tile = new SpawnedIngredientTile
            {
                Ingredient = ing,
                Button = btn,
                IconImage = iconImage
            };
            AttachStockBadge(go, tile);
            return tile;
        }

        private SpawnedIngredientTile CreatePhysicalJarButton(Transform parent, IngredientSO ing)
        {
            var go = new GameObject($"Btn_{ing.id}", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement), typeof(TactileFeelAnimator));
            go.transform.SetParent(parent, false);

            var layout = go.GetComponent<LayoutElement>();
            layout.minWidth = 148f;
            layout.minHeight = 112f;
            layout.preferredWidth = 172f;
            layout.preferredHeight = 116f;

            // Transparent full-cell raycast target so the illustrated jar stands directly on the oak shelf
            var bg = go.GetComponent<Image>();
            if (uiWhiteSprite != null) bg.sprite = uiWhiteSprite;
            bg.color = Color.clear;
            bg.raycastTarget = true;

            Graphic buttonTargetGraphic;
            Image iconImage = null;
            if (ing.icon != null)
            {
                var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
                iconGo.transform.SetParent(go.transform, false);
                var iconRt = iconGo.GetComponent<RectTransform>();
                iconRt.anchorMin = new Vector2(0.04f, 0.26f);
                iconRt.anchorMax = new Vector2(0.96f, 1.00f);
                iconRt.offsetMin = Vector2.zero;
                iconRt.offsetMax = new Vector2(0f, -2f);

                var iconImg = iconGo.GetComponent<Image>();
                iconImg.sprite = ing.icon;
                iconImg.preserveAspect = true;
                iconImg.color = Color.white;
                iconImg.raycastTarget = false;
                buttonTargetGraphic = iconImg;
                iconImage = iconImg;
            }
            else
            {
                var badgeFrameGo = new GameObject("SwatchBadge", typeof(RectTransform), typeof(Image));
                badgeFrameGo.transform.SetParent(go.transform, false);
                var frameRt = badgeFrameGo.GetComponent<RectTransform>();
                frameRt.anchorMin = new Vector2(0.5f, 0.63f);
                frameRt.anchorMax = new Vector2(0.5f, 0.63f);
                frameRt.pivot = new Vector2(0.5f, 0.5f);
                frameRt.sizeDelta = new Vector2(58f, 44f);
                frameRt.anchoredPosition = Vector2.zero;

                var frameImg = badgeFrameGo.GetComponent<Image>();
                if (uiWhiteSprite != null) frameImg.sprite = uiWhiteSprite;
                frameImg.color = new Color(0.76f, 0.58f, 0.28f, 0.92f);
                frameImg.raycastTarget = false;
                buttonTargetGraphic = frameImg;

                var swatchFillGo = new GameObject("SwatchFill", typeof(RectTransform), typeof(Image));
                swatchFillGo.transform.SetParent(badgeFrameGo.transform, false);
                var fillRt = swatchFillGo.GetComponent<RectTransform>();
                fillRt.anchorMin = Vector2.zero;
                fillRt.anchorMax = Vector2.one;
                fillRt.offsetMin = new Vector2(3f, 3f);
                fillRt.offsetMax = new Vector2(-3f, -3f);

                var swatchImg = swatchFillGo.GetComponent<Image>();
                if (uiWhiteSprite != null) swatchImg.sprite = uiWhiteSprite;
                swatchImg.color = ing.layerColor;
                swatchImg.raycastTarget = false;
            }

            // Brushed-brass nameplate along the bottom 26% of the jar slot
            var nameplateGo = new GameObject("BrassNameplate", typeof(RectTransform), typeof(Image));
            nameplateGo.transform.SetParent(go.transform, false);
            var nameplateRt = nameplateGo.GetComponent<RectTransform>();
            nameplateRt.anchorMin = new Vector2(0.02f, 0.00f);
            nameplateRt.anchorMax = new Vector2(0.98f, 0.26f);
            nameplateRt.offsetMin = Vector2.zero;
            nameplateRt.offsetMax = Vector2.zero;

            var nameplateImg = nameplateGo.GetComponent<Image>();
            if (brassNameplateSprite != null)
            {
                nameplateImg.sprite = brassNameplateSprite;
                nameplateImg.type = Image.Type.Sliced;
                nameplateImg.color = Color.white;
            }
            else
            {
                if (uiWhiteSprite != null) nameplateImg.sprite = uiWhiteSprite;
                nameplateImg.color = BrassNameplateFallbackColor;
            }
            nameplateImg.raycastTarget = false;

            var labelGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            labelGo.transform.SetParent(nameplateGo.transform, false);
            var labelRt = labelGo.GetComponent<RectTransform>();
            labelRt.anchorMin = Vector2.zero;
            labelRt.anchorMax = Vector2.one;
            labelRt.offsetMin = new Vector2(6f, 2f);
            labelRt.offsetMax = new Vector2(-6f, -2f);

            var text = labelGo.GetComponent<Text>();
            text.font = _cachedFont != null ? _cachedFont : UiFontProvider.GetFont();
            text.fontSize = 16;
            text.fontStyle = FontStyle.Bold;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 13;
            text.resizeTextMaxSize = 18;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = BrassNameplateTextColor;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.raycastTarget = false;
            text.text = ing.displayName;

            var shadow = labelGo.AddComponent<Shadow>();
            shadow.effectColor = new Color(0.10f, 0.06f, 0.02f, 0.85f);
            shadow.effectDistance = new Vector2(0f, -1f);

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = buttonTargetGraphic;
            var colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = JarHighlightGoldenTint;
            colors.pressedColor = JarPressedAmberTint;
            colors.selectedColor = Color.white;
            colors.disabledColor = JarDisabledTint;
            colors.colorMultiplier = 1f;
            colors.fadeDuration = 0.08f;
            btn.colors = colors;

            IngredientSO captured = ing;
            btn.onClick.AddListener(() => OnIngredientClicked?.Invoke(captured));

            var tile = new SpawnedIngredientTile
            {
                Ingredient = ing,
                Button = btn,
                IconImage = iconImage
            };
            AttachStockBadge(go, tile);
            return tile;
        }

        private static void SetLayerVisual(Image img, bool visible, Color color)
        {
            if (img == null) return;
            img.gameObject.SetActive(visible);
            if (visible)
                img.color = color;
        }

        private static string BuildContentsText(CupState cup)
        {
            if (cup.Base == null && cup.Liquid == null && cup.Pastry == null && !cup.HasIce)
                return "Кружка пуста";

            var sb = new StringBuilder();
            if (cup.Base != null) sb.Append(cup.Base.displayName);
            if (cup.Liquid != null)
            {
                if (sb.Length > 0) sb.Append(" + ");
                sb.Append(cup.Liquid.displayName);
            }
            if (cup.HasIce)
            {
                if (sb.Length > 0) sb.Append(" + ");
                sb.Append("Лёд");
            }
            if (cup.AddIns != null)
            {
                for (int i = 0; i < cup.AddIns.Count; i++)
                {
                    if (cup.AddIns[i] == null) continue;
                    if (sb.Length > 0) sb.Append(" + ");
                    sb.Append(cup.AddIns[i].displayName);
                }
            }
            if (cup.Pastry != null)
            {
                if (sb.Length > 0) sb.Append(" | ");
                sb.Append(cup.Pastry.displayName);
            }
            return sb.ToString();
        }

        private static void ClearContainer(Transform container)
        {
            if (container == null) return;
            for (int i = container.childCount - 1; i >= 0; i--)
            {
                Destroy(container.GetChild(i).gameObject);
            }
        }
    }
}
