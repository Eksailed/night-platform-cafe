using System;
using System.Collections.Generic;
using NightPlatform.Data;
using UnityEngine;

namespace NightPlatform.Economy
{
    /// <summary>
    /// Tracks consumable ingredient stock counts, restock packs, and emergency safety-net grants.
    /// Pure C# domain service implementing <see cref="IIngredientStockProvider"/>.
    /// </summary>
    public class IngredientStockService : IIngredientStockProvider
    {
        public const string InfiniteWaterId = "liq_water";
        public const string EspressoId = "base_espresso";
        public const string BlackTeaId = "base_black_tea";
        public const string CocoaId = "base_cocoa";
        public const string CreamId = "liq_cream";
        public const string OatMilkId = "liq_oat_milk";

        public const int LowStockThreshold = 3;
        public const int MinPartialRestockCost = 15;
        public const int EmergencyGrantBalanceThreshold = 45;
        public const int EmergencyGrantPortions = 6;

        public const int BaseMaxStock = 24;
        public const int BaseStartingStock = 14;
        public const int BaseWelcomeStock = 12;
        public const int BasePackSize = 8;

        public const int LiquidMaxStock = 20;
        public const int LiquidStartingStock = 12;
        public const int LiquidWelcomeStock = 10;
        public const int LiquidPackSize = 8;

        public const int AddInMaxStock = 20;
        public const int AddInStartingStock = 12;
        public const int AddInWelcomeStock = 10;
        public const int AddInPackSize = 8;

        public const int PastryMaxStock = 16;
        public const int PastryStartingStock = 8;
        public const int PastryWelcomeStock = 8;
        public const int PastryPackSize = 6;

        private readonly List<IngredientSO> _allIngredients = new List<IngredientSO>();
        private readonly Dictionary<string, IngredientSO> _ingredientsById = new Dictionary<string, IngredientSO>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _stocks = new Dictionary<string, int>(StringComparer.Ordinal);

        public event Action OnStocksChanged;

        public IngredientStockService(IReadOnlyList<IngredientSO> allIngredients)
        {
            if (allIngredients == null)
            {
                return;
            }

            for (int i = 0; i < allIngredients.Count; i++)
            {
                IngredientSO ingredient = allIngredients[i];
                if (ingredient == null || string.IsNullOrEmpty(ingredient.id))
                {
                    continue;
                }

                if (_ingredientsById.ContainsKey(ingredient.id))
                {
                    continue;
                }

                _allIngredients.Add(ingredient);
                _ingredientsById[ingredient.id] = ingredient;
            }
        }

        public bool IsInfiniteStock(string ingredientId)
        {
            return string.Equals(ingredientId, InfiniteWaterId, StringComparison.Ordinal);
        }

        public int GetStock(string ingredientId)
        {
            if (string.IsNullOrEmpty(ingredientId))
            {
                return 0;
            }

            if (IsInfiniteStock(ingredientId))
            {
                return GetMaxStock(ingredientId);
            }

            return _stocks.TryGetValue(ingredientId, out int count) ? Mathf.Max(0, count) : 0;
        }

        public int GetMaxStock(string ingredientId)
        {
            if (string.IsNullOrEmpty(ingredientId))
            {
                return 0;
            }

            if (_ingredientsById.TryGetValue(ingredientId, out IngredientSO ingredient))
            {
                return GetMaxStockForCategory(ingredient.category);
            }

            return GetMaxStockForCategory(InferCategoryFromId(ingredientId));
        }

        public bool HasStock(string ingredientId)
        {
            if (string.IsNullOrEmpty(ingredientId))
            {
                return false;
            }

            if (IsInfiniteStock(ingredientId))
            {
                return true;
            }

            return GetStock(ingredientId) > 0;
        }

        public bool IsLowStock(string ingredientId)
        {
            if (string.IsNullOrEmpty(ingredientId) || IsInfiniteStock(ingredientId))
            {
                return false;
            }

            return GetStock(ingredientId) <= LowStockThreshold;
        }

        public void InitializeDefaultStocks(IIngredientAvailability availability)
        {
            _stocks.Clear();

            for (int i = 0; i < _allIngredients.Count; i++)
            {
                IngredientSO ingredient = _allIngredients[i];
                if (IsInfiniteStock(ingredient.id) || !IsIngredientUnlocked(ingredient, availability))
                {
                    continue;
                }

                int maxStock = GetMaxStockForCategory(ingredient.category);
                int startStock = GetStartingStockForCategory(ingredient.category);
                _stocks[ingredient.id] = Mathf.Clamp(startStock, 0, maxStock);
            }

            OnStocksChanged?.Invoke();
        }

        public void LoadStocks(
            IDictionary<string, int> savedStocks,
            IIngredientAvailability availability,
            bool hasInitializedBefore)
        {
            if (!hasInitializedBefore || savedStocks == null || savedStocks.Count == 0)
            {
                InitializeDefaultStocks(availability);
                return;
            }

            _stocks.Clear();

            foreach (KeyValuePair<string, int> kvp in savedStocks)
            {
                if (string.IsNullOrEmpty(kvp.Key) || IsInfiniteStock(kvp.Key))
                {
                    continue;
                }

                int maxStock = GetMaxStock(kvp.Key);
                _stocks[kvp.Key] = Mathf.Clamp(kvp.Value, 0, maxStock);
            }

            // Grant welcome starter stock for any unlocked ingredient missing from older saves.
            for (int i = 0; i < _allIngredients.Count; i++)
            {
                IngredientSO ingredient = _allIngredients[i];
                if (IsInfiniteStock(ingredient.id) || !IsIngredientUnlocked(ingredient, availability))
                {
                    continue;
                }

                if (!_stocks.ContainsKey(ingredient.id))
                {
                    int maxStock = GetMaxStockForCategory(ingredient.category);
                    int welcomeStock = GetWelcomeStockForCategory(ingredient.category);
                    _stocks[ingredient.id] = Mathf.Clamp(welcomeStock, 0, maxStock);
                }
            }

            OnStocksChanged?.Invoke();
        }

        public void GrantWelcomeStockForUnlocked(string ingredientId)
        {
            if (string.IsNullOrEmpty(ingredientId) || IsInfiniteStock(ingredientId))
            {
                return;
            }

            if (GetStock(ingredientId) > 0)
            {
                return;
            }

            IngredientCategory category = _ingredientsById.TryGetValue(ingredientId, out IngredientSO ingredient)
                ? ingredient.category
                : InferCategoryFromId(ingredientId);

            int maxStock = GetMaxStockForCategory(category);
            int welcomeStock = GetWelcomeStockForCategory(category);
            _stocks[ingredientId] = Mathf.Clamp(welcomeStock, 0, maxStock);
            OnStocksChanged?.Invoke();
        }

        public void GrantWelcomeStockForAllPastries()
        {
            bool changed = false;

            for (int i = 0; i < _allIngredients.Count; i++)
            {
                IngredientSO ingredient = _allIngredients[i];
                if (ingredient.category != IngredientCategory.Pastry || IsInfiniteStock(ingredient.id))
                {
                    continue;
                }

                if (GetStock(ingredient.id) == 0)
                {
                    _stocks[ingredient.id] = Mathf.Clamp(PastryWelcomeStock, 0, PastryMaxStock);
                    changed = true;
                }
            }

            if (changed)
            {
                OnStocksChanged?.Invoke();
            }
        }

        public Dictionary<string, int> ExportStocks()
        {
            var exported = new Dictionary<string, int>(_stocks.Count, StringComparer.Ordinal);
            foreach (KeyValuePair<string, int> kvp in _stocks)
            {
                if (string.IsNullOrEmpty(kvp.Key) || IsInfiniteStock(kvp.Key))
                {
                    continue;
                }

                exported[kvp.Key] = Mathf.Max(0, kvp.Value);
            }

            return exported;
        }

        public bool TryConsume(string ingredientId)
        {
            if (string.IsNullOrEmpty(ingredientId))
            {
                return false;
            }

            if (IsInfiniteStock(ingredientId))
            {
                return true;
            }

            int current = GetStock(ingredientId);
            if (current <= 0)
            {
                return false;
            }

            _stocks[ingredientId] = Mathf.Max(0, current - 1);
            OnStocksChanged?.Invoke();
            return true;
        }

        public int GetPackSize(IngredientSO ingredient)
        {
            if (ingredient == null || string.IsNullOrEmpty(ingredient.id) || IsInfiniteStock(ingredient.id))
            {
                return 0;
            }

            return GetPackSizeForCategory(ingredient.category);
        }

        public int GetPackCost(IngredientSO ingredient)
        {
            if (ingredient == null || string.IsNullOrEmpty(ingredient.id) || IsInfiniteStock(ingredient.id))
            {
                return 0;
            }

            switch (ingredient.category)
            {
                case IngredientCategory.Base:
                    if (string.Equals(ingredient.id, EspressoId, StringComparison.Ordinal)
                        || string.Equals(ingredient.id, BlackTeaId, StringComparison.Ordinal))
                    {
                        return 45;
                    }

                    if (string.Equals(ingredient.id, CocoaId, StringComparison.Ordinal))
                    {
                        return 50;
                    }

                    return 55;

                case IngredientCategory.Liquid:
                    if (string.Equals(ingredient.id, CreamId, StringComparison.Ordinal)
                        || string.Equals(ingredient.id, OatMilkId, StringComparison.Ordinal))
                    {
                        return 55;
                    }

                    return 45;

                case IngredientCategory.AddIn:
                    return 40;

                case IngredientCategory.Pastry:
                    return 65;

                default:
                    return 50;
            }
        }

        public bool CanRestock(IngredientSO ingredient)
        {
            if (ingredient == null || string.IsNullOrEmpty(ingredient.id) || IsInfiniteStock(ingredient.id))
            {
                return false;
            }

            return GetStock(ingredient.id) < GetMaxStock(ingredient.id);
        }

        /// <summary>
        /// Number of portions that a single <see cref="TryRestockPack"/> call will add (clamped at max stock).
        /// </summary>
        public int GetNextPackQuantity(IngredientSO ingredient)
        {
            if (!CanRestock(ingredient))
            {
                return 0;
            }

            int missing = Mathf.Max(0, GetMaxStock(ingredient.id) - GetStock(ingredient.id));
            return Mathf.Min(GetPackSize(ingredient), missing);
        }

        /// <summary>
        /// Exact cost charged by a single <see cref="TryRestockPack"/> call:
        /// full <see cref="GetPackCost"/> for a full pack, or proportionally scaled when partially topping off.
        /// </summary>
        public int GetNextPackCost(IngredientSO ingredient)
        {
            if (!CanRestock(ingredient))
            {
                return 0;
            }

            int packSize = GetPackSize(ingredient);
            int packCost = GetPackCost(ingredient);
            if (packSize <= 0 || packCost <= 0)
            {
                return 0;
            }

            int toAdd = GetNextPackQuantity(ingredient);
            if (toAdd <= 0)
            {
                return 0;
            }

            if (toAdd >= packSize)
            {
                return packCost;
            }

            int prorated = Mathf.RoundToInt(packCost * ((float)toAdd / packSize));
            return Mathf.Clamp(prorated, MinPartialRestockCost, packCost);
        }

        /// <summary>
        /// Proportional cost to top up this ingredient all the way to <see cref="GetMaxStock"/>.
        /// </summary>
        public int GetTopUpCost(IngredientSO ingredient)
        {
            if (!CanRestock(ingredient))
            {
                return 0;
            }

            int packSize = GetPackSize(ingredient);
            int packCost = GetPackCost(ingredient);
            if (packSize <= 0 || packCost <= 0)
            {
                return 0;
            }

            int missing = Mathf.Max(0, GetMaxStock(ingredient.id) - GetStock(ingredient.id));
            if (missing <= 0)
            {
                return 0;
            }

            if (missing == packSize)
            {
                return packCost;
            }

            int proportional = Mathf.RoundToInt(packCost * ((float)missing / packSize));
            if (missing < packSize)
            {
                return Mathf.Clamp(proportional, MinPartialRestockCost, packCost);
            }

            return Mathf.Max(MinPartialRestockCost, proportional);
        }

        public bool TryRestockPack(IngredientSO ingredient, WalletService wallet)
        {
            if (wallet == null || !CanRestock(ingredient))
            {
                return false;
            }

            int toAdd = GetNextPackQuantity(ingredient);
            int cost = GetNextPackCost(ingredient);
            if (toAdd <= 0 || cost < 0 || wallet.Balance < cost)
            {
                return false;
            }

            int previousStock = GetStock(ingredient.id);
            int maxStock = GetMaxStock(ingredient.id);
            _stocks[ingredient.id] = Mathf.Min(maxStock, previousStock + toAdd);

            if (!wallet.TrySpend(cost))
            {
                _stocks[ingredient.id] = previousStock;
                return false;
            }

            OnStocksChanged?.Invoke();
            return true;
        }

        public int GetRestockAllCost(IIngredientAvailability availability)
        {
            int totalCost = 0;

            for (int i = 0; i < _allIngredients.Count; i++)
            {
                IngredientSO ingredient = _allIngredients[i];
                if (IsInfiniteStock(ingredient.id) || !IsIngredientUnlocked(ingredient, availability))
                {
                    continue;
                }

                if (CanRestock(ingredient))
                {
                    totalCost += GetTopUpCost(ingredient);
                }
            }

            return totalCost;
        }

        public bool TryRestockAll(IIngredientAvailability availability, WalletService wallet)
        {
            if (wallet == null)
            {
                return false;
            }

            int totalCost = GetRestockAllCost(availability);
            if (totalCost <= 0 || wallet.Balance < totalCost)
            {
                return false;
            }

            var updatedIds = new List<string>();
            var previousValues = new Dictionary<string, int>(StringComparer.Ordinal);

            for (int i = 0; i < _allIngredients.Count; i++)
            {
                IngredientSO ingredient = _allIngredients[i];
                if (IsInfiniteStock(ingredient.id) || !IsIngredientUnlocked(ingredient, availability))
                {
                    continue;
                }

                if (!CanRestock(ingredient))
                {
                    continue;
                }

                previousValues[ingredient.id] = GetStock(ingredient.id);
                _stocks[ingredient.id] = GetMaxStock(ingredient.id);
                updatedIds.Add(ingredient.id);
            }

            if (updatedIds.Count == 0)
            {
                return false;
            }

            if (!wallet.TrySpend(totalCost))
            {
                for (int i = 0; i < updatedIds.Count; i++)
                {
                    string id = updatedIds[i];
                    _stocks[id] = previousValues[id];
                }

                return false;
            }

            OnStocksChanged?.Invoke();
            return true;
        }

        public bool NeedsEmergencyBaseGrant(IIngredientAvailability availability, int currentBalance)
        {
            if (currentBalance >= EmergencyGrantBalanceThreshold)
            {
                return false;
            }

            int unlockedBaseCount = 0;
            for (int i = 0; i < _allIngredients.Count; i++)
            {
                IngredientSO ingredient = _allIngredients[i];
                if (ingredient.category != IngredientCategory.Base)
                {
                    continue;
                }

                if (!IsIngredientUnlocked(ingredient, availability))
                {
                    continue;
                }

                unlockedBaseCount++;
                if (HasStock(ingredient.id))
                {
                    return false;
                }
            }

            return unlockedBaseCount > 0;
        }

        public bool TryGrantEmergencyBaseStock()
        {
            int maxStock = GetMaxStock(EspressoId);
            int currentStock = GetStock(EspressoId);
            int nextStock = Mathf.Min(maxStock, currentStock + EmergencyGrantPortions);

            if (nextStock <= currentStock)
            {
                return false;
            }

            _stocks[EspressoId] = nextStock;
            OnStocksChanged?.Invoke();
            return true;
        }

        public int CountLowOrEmptyStocks(IIngredientAvailability availability)
        {
            int count = 0;

            for (int i = 0; i < _allIngredients.Count; i++)
            {
                IngredientSO ingredient = _allIngredients[i];
                if (IsInfiniteStock(ingredient.id) || !IsIngredientUnlocked(ingredient, availability))
                {
                    continue;
                }

                if (IsLowStock(ingredient.id))
                {
                    count++;
                }
            }

            return count;
        }

        private static bool IsIngredientUnlocked(IngredientSO ingredient, IIngredientAvailability availability)
        {
            if (ingredient == null || string.IsNullOrEmpty(ingredient.id))
            {
                return false;
            }

            return availability != null
                ? availability.IsUnlocked(ingredient.id)
                : ingredient.isUnlockedByDefault;
        }

        private static int GetMaxStockForCategory(IngredientCategory category)
        {
            switch (category)
            {
                case IngredientCategory.Base: return BaseMaxStock;
                case IngredientCategory.Liquid: return LiquidMaxStock;
                case IngredientCategory.AddIn: return AddInMaxStock;
                case IngredientCategory.Pastry: return PastryMaxStock;
                default: return LiquidMaxStock;
            }
        }

        private static int GetStartingStockForCategory(IngredientCategory category)
        {
            switch (category)
            {
                case IngredientCategory.Base: return BaseStartingStock;
                case IngredientCategory.Liquid: return LiquidStartingStock;
                case IngredientCategory.AddIn: return AddInStartingStock;
                case IngredientCategory.Pastry: return PastryStartingStock;
                default: return LiquidStartingStock;
            }
        }

        private static int GetWelcomeStockForCategory(IngredientCategory category)
        {
            switch (category)
            {
                case IngredientCategory.Base: return BaseWelcomeStock;
                case IngredientCategory.Liquid: return LiquidWelcomeStock;
                case IngredientCategory.AddIn: return AddInWelcomeStock;
                case IngredientCategory.Pastry: return PastryWelcomeStock;
                default: return LiquidWelcomeStock;
            }
        }

        private static int GetPackSizeForCategory(IngredientCategory category)
        {
            switch (category)
            {
                case IngredientCategory.Base: return BasePackSize;
                case IngredientCategory.Liquid: return LiquidPackSize;
                case IngredientCategory.AddIn: return AddInPackSize;
                case IngredientCategory.Pastry: return PastryPackSize;
                default: return LiquidPackSize;
            }
        }

        private static IngredientCategory InferCategoryFromId(string ingredientId)
        {
            if (ingredientId.StartsWith("base_", StringComparison.Ordinal))
            {
                return IngredientCategory.Base;
            }

            if (ingredientId.StartsWith("liq_", StringComparison.Ordinal))
            {
                return IngredientCategory.Liquid;
            }

            if (ingredientId.StartsWith("addin_", StringComparison.Ordinal))
            {
                return IngredientCategory.AddIn;
            }

            if (ingredientId.StartsWith("pastry_", StringComparison.Ordinal))
            {
                return IngredientCategory.Pastry;
            }

            return IngredientCategory.Liquid;
        }
    }
}
