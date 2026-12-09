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

        [Header("Ice Toggle")]
        [SerializeField] private Button iceToggleButton;
        [SerializeField] private Text iceToggleLabel;
        [SerializeField] private Image iceToggleBackground;

        [Header("Brew Mini-Game")]
        [SerializeField] private HoldPointerTrigger brewHoldTrigger;
        [SerializeField] private Image brewButtonBackground;
        [SerializeField] private Text brewButtonLabel;
        [SerializeField] private Image brewProgressFill;
        [SerializeField] private RectTransform brewSweetSpotMarker;
        [SerializeField] private Text brewStatusText;

        [Header("Cup Visual")]
        [SerializeField] private Image cupBaseLayer;
        [SerializeField] private Image cupLiquidLayer;
        [SerializeField] private Image cupAddInLayer;
        [SerializeField] private GameObject cupIceBadge;
        [SerializeField] private GameObject cupSteamVisual;
        [SerializeField] private Image cupSteamImage;
        [SerializeField] private CupSteamAnimator steamAnimator;
        [SerializeField] private GameObject cupPastryVisual;
        [SerializeField] private Text cupContentsSummaryText;
        [SerializeField] private Text cupFlavorPreviewText;

        [Header("Actions")]
        [SerializeField] private Button dumpButton;
        [SerializeField] private Button serveButton;
        [SerializeField] private Sprite uiWhiteSprite;

        private readonly List<Button> _spawnedButtons = new List<Button>();
        private Font _cachedFont;
        private bool _stationInteractable = true;

        public event Action<IngredientSO> OnIngredientClicked;
        public event Action OnIceToggled;
        public event Action OnBrewHoldStarted;
        public event Action OnBrewHoldReleased;
        public event Action OnDumpClicked;
        public event Action OnServeClicked;

        private void Awake()
        {
            _cachedFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            if (iceToggleButton != null)
                iceToggleButton.onClick.AddListener(() => OnIceToggled?.Invoke());
            if (dumpButton != null)
                dumpButton.onClick.AddListener(() => OnDumpClicked?.Invoke());
            if (serveButton != null)
                serveButton.onClick.AddListener(() => OnServeClicked?.Invoke());

            if (brewHoldTrigger != null)
            {
                brewHoldTrigger.OnHoldBegan += () => OnBrewHoldStarted?.Invoke();
                brewHoldTrigger.OnHoldEnded += () => OnBrewHoldReleased?.Invoke();
            }
        }

        public void RebuildIngredientButtons(IReadOnlyList<IngredientSO> allIngredients, IIngredientAvailability availability)
        {
            ClearContainer(baseContainer);
            ClearContainer(liquidContainer);
            ClearContainer(addInContainer);
            ClearContainer(pastryContainer);
            _spawnedButtons.Clear();

            if (iceToggleButton != null)
                iceToggleButton.gameObject.SetActive(availability != null && availability.IsIceUnlocked);

            bool showPastry = availability != null && availability.IsPastryUnlocked;
            if (pastrySectionRoot != null)
                pastrySectionRoot.SetActive(showPastry);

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

                Transform targetParent = GetParentForCategory(ing.category);
                if (targetParent == null) continue;

                Button btn = CreateIngredientButton(targetParent, ing);
                _spawnedButtons.Add(btn);
            }

            SetInteractable(_stationInteractable);
        }

        public void RefreshCupVisual(CupState cup, bool canServeNow)
        {
            if (cup == null) return;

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
            if (cup.AddIns != null && cup.AddIns.Count > 0 && cup.AddIns[cup.AddIns.Count - 1] != null)
                addInColor = cup.AddIns[cup.AddIns.Count - 1].layerColor;
            else if (layers.Count >= 3)
                addInColor = layers[2];
            SetLayerVisual(cupAddInLayer, cup.AddIns != null && cup.AddIns.Count > 0, addInColor);

            if (cupIceBadge != null)
                cupIceBadge.SetActive(cup.HasIce);

            if (iceToggleLabel != null)
                iceToggleLabel.text = cup.HasIce ? "❄ Лёд: ВКЛ" : "❄ Лёд: ВЫКЛ";
            if (iceToggleBackground != null)
                iceToggleBackground.color = cup.HasIce
                    ? new Color(0.28f, 0.56f, 0.72f, 1f)
                    : new Color(0.22f, 0.26f, 0.34f, 1f);

            bool showSteam = cup.Base != null && !cup.HasIce;
            if (cupSteamVisual != null)
                cupSteamVisual.SetActive(showSteam);
            if (cupSteamImage != null && showSteam)
                cupSteamImage.color = cup.IsPerfectBrew
                    ? new Color(1f, 0.88f, 0.45f, 0.85f)
                    : new Color(0.95f, 0.94f, 0.92f, 0.55f);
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

            if (serveButton != null)
                serveButton.interactable = _stationInteractable && canServeNow && cup.CanServe;
            if (dumpButton != null)
                dumpButton.interactable = _stationInteractable && (cup.Base != null || cup.Liquid != null || cup.HasIce || cup.Pastry != null || (cup.AddIns != null && cup.AddIns.Count > 0));
        }

        public void UpdateBrewBar(BrewMiniGameModel brewModel, bool simplifiedMode, bool hasBase)
        {
            if (brewModel == null) return;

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
        }

        public void SetInteractable(bool interactable)
        {
            _stationInteractable = interactable;
            for (int i = 0; i < _spawnedButtons.Count; i++)
            {
                if (_spawnedButtons[i] != null)
                    _spawnedButtons[i].interactable = interactable;
            }
            if (iceToggleButton != null)
                iceToggleButton.interactable = interactable;
            if (brewHoldTrigger != null)
                brewHoldTrigger.interactable = interactable;
            if (!interactable)
            {
                if (serveButton != null) serveButton.interactable = false;
                if (dumpButton != null) dumpButton.interactable = false;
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

        private Button CreateIngredientButton(Transform parent, IngredientSO ing)
        {
            var go = new GameObject($"Btn_{ing.id}", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);

            var layout = go.GetComponent<LayoutElement>();
            layout.minWidth = 148f;
            layout.minHeight = 112f;
            layout.preferredWidth = 172f;
            layout.preferredHeight = 116f;

            var bg = go.GetComponent<Image>();
            if (uiWhiteSprite != null) bg.sprite = uiWhiteSprite;
            bg.color = Color.Lerp(new Color(0.24f, 0.18f, 0.14f, 1f), ing.layerColor, 0.22f);

            // Color swatch bar on the left edge for quick visual scanning
            var swatchGo = new GameObject("Swatch", typeof(RectTransform), typeof(Image));
            swatchGo.transform.SetParent(go.transform, false);
            var swatchRt = swatchGo.GetComponent<RectTransform>();
            swatchRt.anchorMin = new Vector2(0f, 0f);
            swatchRt.anchorMax = new Vector2(0f, 1f);
            swatchRt.pivot = new Vector2(0f, 0.5f);
            swatchRt.sizeDelta = new Vector2(12f, 0f);
            swatchRt.anchoredPosition = Vector2.zero;
            var swatchImg = swatchGo.GetComponent<Image>();
            if (uiWhiteSprite != null) swatchImg.sprite = uiWhiteSprite;
            swatchImg.color = ing.layerColor;

            var labelGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            labelGo.transform.SetParent(go.transform, false);
            var labelRt = labelGo.GetComponent<RectTransform>();
            labelRt.anchorMin = Vector2.zero;
            labelRt.anchorMax = Vector2.one;
            labelRt.offsetMin = new Vector2(18f, 8f);
            labelRt.offsetMax = new Vector2(-10f, -8f);

            var text = labelGo.GetComponent<Text>();
            text.font = _cachedFont != null ? _cachedFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = 22;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = new Color(0.97f, 0.93f, 0.86f, 1f);
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.text = ing.displayName;

            var btn = go.GetComponent<Button>();
            var colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.08f, 1.04f, 0.96f, 1f);
            colors.pressedColor = new Color(0.82f, 0.78f, 0.72f, 1f);
            colors.disabledColor = new Color(0.55f, 0.55f, 0.55f, 0.65f);
            btn.colors = colors;

            IngredientSO captured = ing;
            btn.onClick.AddListener(() => OnIngredientClicked?.Invoke(captured));
            return btn;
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
