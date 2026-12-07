using System;
using System.Collections.Generic;
using NightPlatform.Data;

namespace NightPlatform.Economy
{
    public class RecipeBookService
    {
        public const int DiscoveryBonusCoins = 35;

        private readonly HashSet<string> _discoveredIds = new HashSet<string>(StringComparer.Ordinal);

        public IReadOnlyCollection<string> DiscoveredIds => _discoveredIds;

        public event Action<RecipeSO> OnRecipeDiscovered;

        public bool IsDiscovered(string recipeId)
        {
            return !string.IsNullOrEmpty(recipeId) && _discoveredIds.Contains(recipeId);
        }

        public bool TryDiscover(RecipeSO recipe)
        {
            if (recipe == null || string.IsNullOrEmpty(recipe.id))
            {
                return false;
            }

            if (_discoveredIds.Add(recipe.id))
            {
                OnRecipeDiscovered?.Invoke(recipe);
                return true;
            }

            return false;
        }

        public void LoadDiscovered(IEnumerable<string> ids)
        {
            _discoveredIds.Clear();
            if (ids == null)
            {
                return;
            }

            foreach (var id in ids)
            {
                if (!string.IsNullOrEmpty(id))
                {
                    _discoveredIds.Add(id);
                }
            }
        }
    }
}
