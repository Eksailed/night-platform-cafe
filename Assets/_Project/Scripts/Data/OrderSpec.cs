using System;
using System.Collections.Generic;

namespace NightPlatform.Data
{
    [Serializable]
    public struct FlavorConstraint
    {
        public int minWarmth;
        public int maxWarmth;
        public int minEnergy;
        public int maxEnergy;
        public int minSweetness;
        public int maxSweetness;
        public int minSpice;
        public int maxSpice;
        public int minSmoothness;
        public int maxSmoothness;

        public static FlavorConstraint Unconstrained => new FlavorConstraint
        {
            minWarmth = 0,
            maxWarmth = 5,
            minEnergy = 0,
            maxEnergy = 5,
            minSweetness = 0,
            maxSweetness = 5,
            minSpice = 0,
            maxSpice = 5,
            minSmoothness = 0,
            maxSmoothness = 5
        };
    }

    [Serializable]
    public class OrderSpec
    {
        public RecipeSO targetRecipe;
        public bool isMoodOrder;
        public FlavorConstraint moodConstraint = FlavorConstraint.Unconstrained;
        public bool wantsPastry;
        public int moodBasePrice = 140;
        public string displayPrompt;
        public string hintSummary;

        // Multi-item company / combo order support (null or <= 1 item for standard solo orders)
        public List<OrderSpec> groupItems;
        public int groupSize = 1;

        public bool IsGroupOrder => groupItems != null && groupItems.Count > 1;
        public int TotalItemCount => IsGroupOrder ? groupItems.Count : 1;

        public OrderSpec GetItemAt(int index)
        {
            if (IsGroupOrder)
            {
                if (index >= 0 && index < groupItems.Count)
                    return groupItems[index];
                return null;
            }

            return index == 0 ? this : null;
        }

        public static OrderSpec FromGroup(List<OrderSpec> items, string prompt, string hintSummary)
        {
            if (items == null || items.Count == 0)
                return null;
            if (items.Count == 1)
                return items[0];

            return new OrderSpec
            {
                targetRecipe = items[0].targetRecipe,
                isMoodOrder = items[0].isMoodOrder,
                moodConstraint = items[0].moodConstraint,
                wantsPastry = items[0].wantsPastry,
                moodBasePrice = items[0].moodBasePrice,
                displayPrompt = prompt,
                hintSummary = hintSummary,
                groupItems = items,
                groupSize = items.Count
            };
        }

        public static OrderSpec FromRecipe(RecipeSO recipe, string prompt, bool wantsPastry = false)
        {
            return new OrderSpec
            {
                targetRecipe = recipe,
                isMoodOrder = false,
                moodConstraint = FlavorConstraint.Unconstrained,
                wantsPastry = wantsPastry,
                moodBasePrice = recipe != null ? recipe.basePrice : 120,
                displayPrompt = prompt,
                hintSummary = recipe != null ? recipe.displayName : string.Empty
            };
        }

        public static OrderSpec FromMood(FlavorConstraint constraint, string prompt, string hintSummary, int basePrice = 150, bool wantsPastry = false)
        {
            return new OrderSpec
            {
                targetRecipe = null,
                isMoodOrder = true,
                moodConstraint = constraint,
                wantsPastry = wantsPastry,
                moodBasePrice = basePrice,
                displayPrompt = prompt,
                hintSummary = hintSummary
            };
        }
    }
}
