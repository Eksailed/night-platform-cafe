using System;
using System.Collections.Generic;
using UnityEngine;

namespace NightPlatform.Core
{
    public sealed class BaristaAchievementDefinition
    {
        public string Id { get; }
        public string Title { get; }
        public string Description { get; }
        public int TargetValue { get; }
        public int RewardCoins { get; }

        public BaristaAchievementDefinition(
            string id,
            string title,
            string description,
            int targetValue,
            int rewardCoins)
        {
            Id = id ?? string.Empty;
            Title = title ?? string.Empty;
            Description = description ?? string.Empty;
            TargetValue = Mathf.Max(0, targetValue);
            RewardCoins = Mathf.Max(0, rewardCoins);
        }
    }

    public sealed class BaristaAchievementProgress
    {
        public BaristaAchievementDefinition Definition { get; }
        public int CurrentValue { get; }
        public bool IsUnlocked { get; }

        public float Progress01 =>
            Definition != null && Definition.TargetValue > 0
                ? Mathf.Clamp01((float)CurrentValue / Definition.TargetValue)
                : (IsUnlocked ? 1f : 0f);

        public BaristaAchievementProgress(
            BaristaAchievementDefinition definition,
            int currentValue,
            bool isUnlocked)
        {
            Definition = definition;
            CurrentValue = Mathf.Max(0, currentValue);
            IsUnlocked = isUnlocked;
        }
    }

    public sealed class BaristaStatsService
    {
        public const string AchievementFirstCup = "first_cup";
        public const string AchievementSteadyHands = "steady_hands";
        public const string AchievementFoamArtist = "foam_artist";
        public const string AchievementStreak5 = "streak_5";
        public const string AchievementStreak12 = "streak_12";
        public const string AchievementComboMaster = "combo_master";
        public const string AchievementRecipeExplorer = "recipe_explorer";
        public const string AchievementRecipeMaster = "recipe_master";
        public const string AchievementStoryFriend = "story_friend";
        public const string AchievementQuestHunter = "quest_hunter";
        public const string AchievementEventPro = "event_pro";
        public const string AchievementFiftyCups = "fifty_cups";

        private static readonly BaristaAchievementDefinition[] DefaultDefinitions =
        {
            new BaristaAchievementDefinition(
                AchievementFirstCup,
                "Первая кружка смены",
                "Подать первый напиток",
                1,
                40),
            new BaristaAchievementDefinition(
                AchievementSteadyHands,
                "Твёрдая рука бариста",
                "Сделать 5 идеальных проливов",
                5,
                75),
            new BaristaAchievementDefinition(
                AchievementFoamArtist,
                "Художник по пенке",
                "Подать 3 напитка с латте-артом",
                3,
                90),
            new BaristaAchievementDefinition(
                AchievementStreak5,
                "Без промаха",
                "Серия из 5 довольных гостей подряд",
                5,
                85),
            new BaristaAchievementDefinition(
                AchievementStreak12,
                "Мастер ночного ритма",
                "Серия из 12 довольных гостей подряд",
                12,
                150),
            new BaristaAchievementDefinition(
                AchievementComboMaster,
                "Хозяин столиков",
                "Закрыть 3 комбо-заказа компаний",
                3,
                110),
            new BaristaAchievementDefinition(
                AchievementRecipeExplorer,
                "Коллекционер вкусов",
                "Открыть 8 рецептов в книге",
                8,
                100),
            new BaristaAchievementDefinition(
                AchievementRecipeMaster,
                "Хранитель рецептов",
                "Открыть 18 рецептов в книге",
                18,
                200),
            new BaristaAchievementDefinition(
                AchievementStoryFriend,
                "Душа перрона",
                "Завершить истории 3 постоянных гостей",
                3,
                140),
            new BaristaAchievementDefinition(
                AchievementQuestHunter,
                "Смена по плану",
                "Выполнить 6 ночных заданий",
                6,
                110),
            new BaristaAchievementDefinition(
                AchievementEventPro,
                "Ночной ветеран",
                "Пережить 3 ночных события смены",
                3,
                100),
            new BaristaAchievementDefinition(
                AchievementFiftyCups,
                "Легенда первого пути",
                "Подать 50 напитков всего",
                50,
                200)
        };

        private readonly Dictionary<string, BaristaAchievementDefinition> _definitionsById;
        private readonly HashSet<string> _unlockedIds = new HashSet<string>(StringComparer.Ordinal);

        public event Action<BaristaAchievementDefinition> OnAchievementUnlocked;

        public BaristaCareerStats Stats { get; private set; }
        public IReadOnlyList<BaristaAchievementDefinition> Definitions => DefaultDefinitions;
        public int TotalAchievementCount => DefaultDefinitions.Length;

        public BaristaStatsService()
            : this(null)
        {
        }

        public BaristaStatsService(BaristaCareerStats stats)
        {
            _definitionsById = new Dictionary<string, BaristaAchievementDefinition>(
                DefaultDefinitions.Length,
                StringComparer.Ordinal);

            for (int i = 0; i < DefaultDefinitions.Length; i++)
            {
                BaristaAchievementDefinition def = DefaultDefinitions[i];
                _definitionsById[def.Id] = def;
            }

            LoadFrom(stats);
        }

        public void LoadFrom(BaristaCareerStats stats)
        {
            Stats = stats ?? new BaristaCareerStats();
            Stats.EnsureInitialized();

            _unlockedIds.Clear();
            List<string> rawIds = Stats.unlockedAchievementIds;
            for (int i = rawIds.Count - 1; i >= 0; i--)
            {
                string id = rawIds[i];
                if (string.IsNullOrWhiteSpace(id) || !_unlockedIds.Add(id))
                {
                    rawIds.RemoveAt(i);
                }
            }
        }

        public void RecordDrinkServed(
            string recipeOrDrinkName,
            bool satisfied,
            bool isPerfectBrew,
            bool hasLatteArt,
            int earnedCoins)
        {
            Stats.EnsureInitialized();
            Stats.totalDrinksServed++;

            if (isPerfectBrew)
            {
                Stats.totalPerfectBrews++;
            }

            if (hasLatteArt)
            {
                Stats.totalLatteArtServed++;
            }

            if (earnedCoins > 0)
            {
                Stats.totalCoinsEarned += earnedCoins;
            }

            if (satisfied)
            {
                Stats.currentStreak++;
                if (Stats.currentStreak > Stats.bestStreak)
                {
                    Stats.bestStreak = Stats.currentStreak;
                }
            }
            else
            {
                Stats.currentStreak = 0;
            }

            IncrementDrinkServeCount(recipeOrDrinkName);
            EvaluateInternalAchievements();
        }

        public void RecordGuestMissed()
        {
            Stats.EnsureInitialized();
            Stats.currentStreak = 0;
        }

        public void RecordComboCompleted()
        {
            Stats.EnsureInitialized();
            Stats.totalCombosCompleted++;
            EvaluateInternalAchievements();
        }

        public void RecordQuestCompleted()
        {
            Stats.EnsureInitialized();
            Stats.totalQuestsCompleted++;
            EvaluateInternalAchievements();
        }

        public void RecordShiftEventCompleted()
        {
            Stats.EnsureInitialized();
            Stats.totalShiftEventsCompleted++;
            EvaluateInternalAchievements();
        }

        public void RecordShiftFinished(int nightNumber, int shiftRevenue)
        {
            Stats.EnsureInitialized();

            if (nightNumber > Stats.highestNightReached)
            {
                Stats.highestNightReached = nightNumber;
            }

            if (shiftRevenue > Stats.bestShiftRevenue)
            {
                Stats.bestShiftRevenue = shiftRevenue;
            }
        }

        public void EvaluateExternalMilestones(int discoveredRecipesCount, int completedStoryArcsCount)
        {
            Stats.EnsureInitialized();

            int safeRecipes = Mathf.Max(0, discoveredRecipesCount);
            int safeStories = Mathf.Max(0, completedStoryArcsCount);

            TryUnlockByThreshold(AchievementRecipeExplorer, safeRecipes);
            TryUnlockByThreshold(AchievementRecipeMaster, safeRecipes);
            TryUnlockByThreshold(AchievementStoryFriend, safeStories);
        }

        public string GetFavoriteDrinkSummary()
        {
            Stats.EnsureInitialized();

            string bestName = null;
            int bestCount = 0;

            List<StringIntPair> counts = Stats.drinkServeCounts;
            for (int i = 0; i < counts.Count; i++)
            {
                StringIntPair pair = counts[i];
                if (!string.IsNullOrWhiteSpace(pair.key) && pair.value > bestCount)
                {
                    bestName = pair.key.Trim();
                    bestCount = pair.value;
                }
            }

            return bestCount > 0 && !string.IsNullOrEmpty(bestName)
                ? $"{bestName} ({bestCount})"
                : "Пока нет данных";
        }

        public List<BaristaAchievementProgress> GetAllAchievementProgress(
            int discoveredRecipesCount,
            int completedStoryArcsCount)
        {
            Stats.EnsureInitialized();

            int safeRecipes = Mathf.Max(0, discoveredRecipesCount);
            int safeStories = Mathf.Max(0, completedStoryArcsCount);

            var result = new List<BaristaAchievementProgress>(DefaultDefinitions.Length);
            for (int i = 0; i < DefaultDefinitions.Length; i++)
            {
                BaristaAchievementDefinition def = DefaultDefinitions[i];
                bool isUnlocked = _unlockedIds.Contains(def.Id);
                int rawValue = GetMetricValue(def.Id, safeRecipes, safeStories);
                int currentValue = isUnlocked ? Mathf.Max(rawValue, def.TargetValue) : rawValue;
                result.Add(new BaristaAchievementProgress(def, currentValue, isUnlocked));
            }

            return result;
        }

        public int GetUnlockedCount()
        {
            int count = 0;
            for (int i = 0; i < DefaultDefinitions.Length; i++)
            {
                if (_unlockedIds.Contains(DefaultDefinitions[i].Id))
                {
                    count++;
                }
            }

            return count;
        }

        public bool IsAchievementUnlocked(string achievementId)
        {
            return !string.IsNullOrEmpty(achievementId) && _unlockedIds.Contains(achievementId);
        }

        public BaristaAchievementDefinition GetDefinition(string achievementId)
        {
            if (string.IsNullOrEmpty(achievementId))
            {
                return null;
            }

            _definitionsById.TryGetValue(achievementId, out BaristaAchievementDefinition def);
            return def;
        }

        private void IncrementDrinkServeCount(string recipeOrDrinkName)
        {
            if (string.IsNullOrWhiteSpace(recipeOrDrinkName))
            {
                return;
            }

            string normalized = recipeOrDrinkName.Trim();
            List<StringIntPair> counts = Stats.drinkServeCounts;
            for (int i = 0; i < counts.Count; i++)
            {
                StringIntPair pair = counts[i];
                if (string.Equals(pair.key, normalized, StringComparison.OrdinalIgnoreCase))
                {
                    counts[i] = new StringIntPair(pair.key, Mathf.Max(0, pair.value) + 1);
                    return;
                }
            }

            counts.Add(new StringIntPair(normalized, 1));
        }

        private void EvaluateInternalAchievements()
        {
            TryUnlockByThreshold(AchievementFirstCup, Stats.totalDrinksServed);
            TryUnlockByThreshold(AchievementSteadyHands, Stats.totalPerfectBrews);
            TryUnlockByThreshold(AchievementFoamArtist, Stats.totalLatteArtServed);
            TryUnlockByThreshold(AchievementStreak5, Stats.bestStreak);
            TryUnlockByThreshold(AchievementStreak12, Stats.bestStreak);
            TryUnlockByThreshold(AchievementComboMaster, Stats.totalCombosCompleted);
            TryUnlockByThreshold(AchievementQuestHunter, Stats.totalQuestsCompleted);
            TryUnlockByThreshold(AchievementEventPro, Stats.totalShiftEventsCompleted);
            TryUnlockByThreshold(AchievementFiftyCups, Stats.totalDrinksServed);
        }

        private void TryUnlockByThreshold(string achievementId, int currentValue)
        {
            if (!_definitionsById.TryGetValue(achievementId, out BaristaAchievementDefinition def))
            {
                return;
            }

            if (currentValue < def.TargetValue || _unlockedIds.Contains(def.Id))
            {
                return;
            }

            _unlockedIds.Add(def.Id);
            if (!Stats.unlockedAchievementIds.Contains(def.Id))
            {
                Stats.unlockedAchievementIds.Add(def.Id);
            }

            OnAchievementUnlocked?.Invoke(def);
        }

        private int GetMetricValue(string achievementId, int discoveredRecipesCount, int completedStoryArcsCount)
        {
            switch (achievementId)
            {
                case AchievementFirstCup:
                case AchievementFiftyCups:
                    return Mathf.Max(0, Stats.totalDrinksServed);
                case AchievementSteadyHands:
                    return Mathf.Max(0, Stats.totalPerfectBrews);
                case AchievementFoamArtist:
                    return Mathf.Max(0, Stats.totalLatteArtServed);
                case AchievementStreak5:
                case AchievementStreak12:
                    return Mathf.Max(0, Stats.bestStreak);
                case AchievementComboMaster:
                    return Mathf.Max(0, Stats.totalCombosCompleted);
                case AchievementRecipeExplorer:
                case AchievementRecipeMaster:
                    return discoveredRecipesCount;
                case AchievementStoryFriend:
                    return completedStoryArcsCount;
                case AchievementQuestHunter:
                    return Mathf.Max(0, Stats.totalQuestsCompleted);
                case AchievementEventPro:
                    return Mathf.Max(0, Stats.totalShiftEventsCompleted);
                default:
                    return 0;
            }
        }
    }
}
