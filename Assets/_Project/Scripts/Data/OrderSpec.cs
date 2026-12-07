using System;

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
