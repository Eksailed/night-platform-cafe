using System;
using System.Collections.Generic;
using NightPlatform.Data;

namespace NightPlatform.Economy
{
    public class ShopService : IIngredientAvailability
    {
        public const string IceTargetId = "ice";
        public const string PastryCaseTargetId = "pastry_case";
        public const float MaxPatienceBonusPercent = 1.20f;
        public const float MaxBrewSpeedBonus = 0.50f;

        private readonly WalletService _wallet;
        private readonly List<IngredientSO> _allIngredients;
        private readonly List<UpgradeSO> _allUpgrades;
        private readonly HashSet<string> _unlockedIngredients = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _unlockedUpgrades = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _storyRewards = new HashSet<string>(StringComparer.Ordinal);

        public event Action<UpgradeSO> OnUpgradePurchased;
        public event Action<string> OnStoryRewardGranted;

        public ShopService(
            WalletService wallet,
            IReadOnlyList<IngredientSO> allIngredients,
            IReadOnlyList<UpgradeSO> allUpgrades)
        {
            _wallet = wallet;
            _allIngredients = allIngredients != null ? new List<IngredientSO>(allIngredients) : new List<IngredientSO>();
            _allUpgrades = allUpgrades != null ? new List<UpgradeSO>(allUpgrades) : new List<UpgradeSO>();

            UnlockDefaultIngredients();
        }

        public bool IsUnlocked(string ingredientId)
        {
            if (string.IsNullOrEmpty(ingredientId))
            {
                return false;
            }

            if (_unlockedIngredients.Contains(ingredientId))
            {
                return true;
            }

            if (IsPastryCaseUpgradeOwned() && IsPastryIngredient(ingredientId))
            {
                return true;
            }

            return false;
        }

        public bool IsIceUnlocked =>
            _unlockedIngredients.Contains(IceTargetId) || HasOwnedUpgradeTargeting(IceTargetId);

        public bool IsPastryUnlocked =>
            IsPastryCaseUpgradeOwned() || HasAnyUnlockedPastryIngredient();

        public IReadOnlyList<UpgradeSO> GetPurchasableUpgrades()
        {
            var result = new List<UpgradeSO>();
            for (int i = 0; i < _allUpgrades.Count; i++)
            {
                var upgrade = _allUpgrades[i];
                if (upgrade == null || upgrade.isStoryOnly)
                {
                    continue;
                }

                result.Add(upgrade);
            }

            return result;
        }

        public bool TryPurchase(UpgradeSO upgrade)
        {
            if (upgrade == null || string.IsNullOrEmpty(upgrade.id) || upgrade.isStoryOnly)
            {
                return false;
            }

            if (_unlockedUpgrades.Contains(upgrade.id))
            {
                return false;
            }

            if (_wallet == null || !_wallet.TrySpend(upgrade.cost))
            {
                return false;
            }

            _unlockedUpgrades.Add(upgrade.id);

            if (upgrade.type == UpgradeType.Ingredient && !string.IsNullOrEmpty(upgrade.targetId))
            {
                _unlockedIngredients.Add(upgrade.targetId);
            }

            OnUpgradePurchased?.Invoke(upgrade);
            return true;
        }

        public void GrantStoryReward(string rewardId)
        {
            if (string.IsNullOrEmpty(rewardId))
            {
                return;
            }

            if (_storyRewards.Add(rewardId))
            {
                OnStoryRewardGranted?.Invoke(rewardId);
            }
        }

        public bool IsUpgradeOwned(string upgradeId)
        {
            return !string.IsNullOrEmpty(upgradeId) && _unlockedUpgrades.Contains(upgradeId);
        }

        public bool HasStoryReward(string rewardId)
        {
            return !string.IsNullOrEmpty(rewardId) && _storyRewards.Contains(rewardId);
        }

        public void LoadOwnedState(
            IEnumerable<string> unlockedIngredients,
            IEnumerable<string> unlockedUpgrades,
            IEnumerable<string> storyRewards)
        {
            _unlockedIngredients.Clear();
            _unlockedUpgrades.Clear();
            _storyRewards.Clear();

            UnlockDefaultIngredients();

            if (unlockedIngredients != null)
            {
                foreach (var id in unlockedIngredients)
                {
                    if (!string.IsNullOrEmpty(id))
                    {
                        _unlockedIngredients.Add(id);
                    }
                }
            }

            if (unlockedUpgrades != null)
            {
                foreach (var id in unlockedUpgrades)
                {
                    if (!string.IsNullOrEmpty(id))
                    {
                        _unlockedUpgrades.Add(id);
                    }
                }
            }

            // Ensure ingredient targets for owned Ingredient upgrades are unlocked.
            for (int i = 0; i < _allUpgrades.Count; i++)
            {
                var upgrade = _allUpgrades[i];
                if (upgrade == null || string.IsNullOrEmpty(upgrade.id))
                {
                    continue;
                }

                if (_unlockedUpgrades.Contains(upgrade.id)
                    && upgrade.type == UpgradeType.Ingredient
                    && !string.IsNullOrEmpty(upgrade.targetId))
                {
                    _unlockedIngredients.Add(upgrade.targetId);
                }
            }

            if (storyRewards != null)
            {
                foreach (var id in storyRewards)
                {
                    if (!string.IsNullOrEmpty(id))
                    {
                        _storyRewards.Add(id);
                    }
                }
            }
        }

        public IReadOnlyCollection<string> GetUnlockedIngredientIds()
        {
            return new List<string>(_unlockedIngredients);
        }

        public IReadOnlyCollection<string> GetUnlockedUpgradeIds()
        {
            return new List<string>(_unlockedUpgrades);
        }

        public IReadOnlyCollection<string> GetStoryRewardIds()
        {
            return new List<string>(_storyRewards);
        }

        public float GetTotalDecorTipBonus()
        {
            float total = 0f;
            for (int i = 0; i < _allUpgrades.Count; i++)
            {
                var upgrade = _allUpgrades[i];
                if (upgrade == null)
                {
                    continue;
                }

                if (upgrade.isStoryOnly)
                {
                    if (IsStoryUpgradeGranted(upgrade))
                    {
                        total += upgrade.tipBonusPercent;
                    }
                }
                else if (IsUpgradeOwned(upgrade.id))
                {
                    total += upgrade.tipBonusPercent;
                }
            }

            return total;
        }

        public float GetBrewSweetSpotBonus()
        {
            float total = 0f;
            for (int i = 0; i < _allUpgrades.Count; i++)
            {
                var upgrade = _allUpgrades[i];
                if (upgrade == null)
                {
                    continue;
                }

                bool owned = upgrade.isStoryOnly
                    ? IsStoryUpgradeGranted(upgrade)
                    : IsUpgradeOwned(upgrade.id);

                if (owned)
                {
                    total += upgrade.brewSweetSpotBonus;
                }
            }

            return total;
        }

        public float GetTotalPatienceBonusPercent()
        {
            float total = 0f;
            for (int i = 0; i < _allUpgrades.Count; i++)
            {
                var upgrade = _allUpgrades[i];
                if (upgrade == null)
                {
                    continue;
                }

                bool owned = upgrade.isStoryOnly
                    ? IsStoryUpgradeGranted(upgrade)
                    : IsUpgradeOwned(upgrade.id);

                if (owned && upgrade.patienceBonusPercent > 0f)
                {
                    total += upgrade.patienceBonusPercent;
                }
            }

            return Math.Min(MaxPatienceBonusPercent, total);
        }

        public float GetTotalBrewSpeedBonus()
        {
            float total = 0f;
            for (int i = 0; i < _allUpgrades.Count; i++)
            {
                var upgrade = _allUpgrades[i];
                if (upgrade == null)
                {
                    continue;
                }

                bool owned = upgrade.isStoryOnly
                    ? IsStoryUpgradeGranted(upgrade)
                    : IsUpgradeOwned(upgrade.id);

                if (owned && upgrade.brewSpeedBonus > 0f)
                {
                    total += upgrade.brewSpeedBonus;
                }
            }

            return Math.Min(MaxBrewSpeedBonus, total);
        }

        private void UnlockDefaultIngredients()
        {
            for (int i = 0; i < _allIngredients.Count; i++)
            {
                var ingredient = _allIngredients[i];
                if (ingredient != null && ingredient.isUnlockedByDefault && !string.IsNullOrEmpty(ingredient.id))
                {
                    _unlockedIngredients.Add(ingredient.id);
                }
            }
        }

        private bool IsStoryUpgradeGranted(UpgradeSO upgrade)
        {
            return (!string.IsNullOrEmpty(upgrade.id) && _storyRewards.Contains(upgrade.id))
                || (!string.IsNullOrEmpty(upgrade.targetId) && _storyRewards.Contains(upgrade.targetId));
        }

        private bool HasOwnedUpgradeTargeting(string targetId)
        {
            if (_unlockedUpgrades.Contains(targetId))
            {
                return true;
            }

            for (int i = 0; i < _allUpgrades.Count; i++)
            {
                var upgrade = _allUpgrades[i];
                if (upgrade == null || string.IsNullOrEmpty(upgrade.id))
                {
                    continue;
                }

                if (_unlockedUpgrades.Contains(upgrade.id)
                    && string.Equals(upgrade.targetId, targetId, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        private bool IsPastryCaseUpgradeOwned()
        {
            return HasOwnedUpgradeTargeting(PastryCaseTargetId);
        }

        private bool IsPastryIngredient(string ingredientId)
        {
            for (int i = 0; i < _allIngredients.Count; i++)
            {
                var ingredient = _allIngredients[i];
                if (ingredient != null
                    && ingredient.category == IngredientCategory.Pastry
                    && string.Equals(ingredient.id, ingredientId, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        private bool HasAnyUnlockedPastryIngredient()
        {
            for (int i = 0; i < _allIngredients.Count; i++)
            {
                var ingredient = _allIngredients[i];
                if (ingredient != null
                    && ingredient.category == IngredientCategory.Pastry
                    && !string.IsNullOrEmpty(ingredient.id)
                    && _unlockedIngredients.Contains(ingredient.id))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
