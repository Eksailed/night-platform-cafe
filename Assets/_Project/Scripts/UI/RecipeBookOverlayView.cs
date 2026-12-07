using System;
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

        private Font _cachedFont;

        public bool IsOpen => overlayRoot != null && overlayRoot.activeSelf;

        public event Action OnCloseClicked;

        private void Awake()
        {
            _cachedFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (closeButton != null)
                closeButton.onClick.AddListener(() => OnCloseClicked?.Invoke());
        }

        public void Open(IReadOnlyList<RecipeSO> allRecipes, RecipeBookService recipeBook)
        {
            if (overlayRoot != null)
                overlayRoot.SetActive(true);

            int total = allRecipes != null ? allRecipes.Count : 0;
            int discoveredCount = 0;

            if (entriesContainer != null)
            {
                for (int i = entriesContainer.childCount - 1; i >= 0; i--)
                    Destroy(entriesContainer.GetChild(i).gameObject);
            }

            if (allRecipes != null)
            {
                for (int i = 0; i < allRecipes.Count; i++)
                {
                    RecipeSO recipe = allRecipes[i];
                    if (recipe == null) continue;
                    bool discovered = recipeBook != null && recipeBook.IsDiscovered(recipe.id);
                    if (discovered) discoveredCount++;
                    CreateRecipeRow(recipe, discovered);
                }
            }

            if (progressText != null)
                progressText.text = $"Книга рецептов · Открыто {discoveredCount} из {total}";
        }

        public void Close()
        {
            if (overlayRoot != null)
                overlayRoot.SetActive(false);
        }

        private void CreateRecipeRow(RecipeSO recipe, bool discovered)
        {
            if (entriesContainer == null) return;

            var row = new GameObject($"Recipe_{recipe.id}", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            row.transform.SetParent(entriesContainer, false);

            var le = row.GetComponent<LayoutElement>();
            le.minHeight = 104f;
            le.preferredHeight = 110f;

            var bg = row.GetComponent<Image>();
            if (uiWhiteSprite != null) bg.sprite = uiWhiteSprite;
            bg.color = discovered
                ? new Color(0.20f, 0.16f, 0.13f, 0.96f)
                : new Color(0.13f, 0.14f, 0.18f, 0.85f);

            var vlg = row.GetComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(20, 20, 12, 12);
            vlg.spacing = 6f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            Font font = _cachedFont != null ? _cachedFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            var titleGo = new GameObject("Title", typeof(RectTransform), typeof(Text));
            titleGo.transform.SetParent(row.transform, false);
            var title = titleGo.GetComponent<Text>();
            title.font = font;
            title.fontSize = 24;
            title.fontStyle = FontStyle.Bold;
            title.color = discovered
                ? new Color(0.96f, 0.84f, 0.56f, 1f)
                : new Color(0.62f, 0.64f, 0.70f, 1f);
            title.text = discovered
                ? $"{recipe.displayName} — ₽ {recipe.basePrice}"
                : $"??? ({recipe.displayName}) — ещё не открыт";

            var bodyGo = new GameObject("Body", typeof(RectTransform), typeof(Text));
            bodyGo.transform.SetParent(row.transform, false);
            var body = bodyGo.GetComponent<Text>();
            body.font = font;
            body.fontSize = 20;
            body.color = new Color(0.84f, 0.79f, 0.72f, 1f);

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
