using System;
using System.Collections.Generic;
using UnityEngine;

namespace NightPlatform.Core
{
    [Serializable]
    public struct StringIntPair
    {
        public string key;
        public int value;

        public StringIntPair(string key, int value)
        {
            this.key = key;
            this.value = value;
        }
    }

    [Serializable]
    public class SaveSettings
    {
        public float masterVolume = 0.85f;
        public float musicVolume = 0.7f;
        public float ambientVolume = 0.8f;
        public float sfxVolume = 0.85f;
        public bool simplifiedBrewMode = false;
    }

    [Serializable]
    public class BaristaCareerStats
    {
        public int totalDrinksServed;
        public int totalPerfectBrews;
        public int totalLatteArtServed;
        public int totalCombosCompleted;
        public int totalQuestsCompleted;
        public int totalShiftEventsCompleted;
        public int totalCoinsEarned;
        public int bestStreak;
        public int currentStreak;
        public int highestNightReached = 1;
        public int bestShiftRevenue;
        public List<StringIntPair> drinkServeCounts = new List<StringIntPair>();
        public List<string> unlockedAchievementIds = new List<string>();

        public void EnsureInitialized()
        {
            if (totalDrinksServed < 0)
            {
                totalDrinksServed = 0;
            }

            if (totalPerfectBrews < 0)
            {
                totalPerfectBrews = 0;
            }

            if (totalLatteArtServed < 0)
            {
                totalLatteArtServed = 0;
            }

            if (totalCombosCompleted < 0)
            {
                totalCombosCompleted = 0;
            }

            if (totalQuestsCompleted < 0)
            {
                totalQuestsCompleted = 0;
            }

            if (totalShiftEventsCompleted < 0)
            {
                totalShiftEventsCompleted = 0;
            }

            if (totalCoinsEarned < 0)
            {
                totalCoinsEarned = 0;
            }

            if (bestStreak < 0)
            {
                bestStreak = 0;
            }

            if (currentStreak < 0)
            {
                currentStreak = 0;
            }

            if (bestStreak < currentStreak)
            {
                bestStreak = currentStreak;
            }

            if (highestNightReached < 1)
            {
                highestNightReached = 1;
            }

            if (bestShiftRevenue < 0)
            {
                bestShiftRevenue = 0;
            }

            drinkServeCounts ??= new List<StringIntPair>();
            unlockedAchievementIds ??= new List<string>();
        }
    }

    [Serializable]
    public class SaveData
    {
        public const int CurrentVersion = 1;
        public const int DefaultMoney = 180;
        public const float DefaultReputation = 4.0f;
        public const string DefaultVinylId = "vinyl_default";

        public int saveVersion = CurrentVersion;
        public int currentNight = 1;
        public int money = DefaultMoney;
        public float reputation = DefaultReputation;
        public List<string> unlockedIngredientIds = new List<string>();
        public List<string> unlockedUpgradeIds = new List<string>();
        public List<string> storyRewardIds = new List<string>();
        public List<string> discoveredRecipeIds = new List<string>();
        public List<StringIntPair> characterStoryStages = new List<StringIntPair>();
        public List<StringIntPair> ingredientStocks = new List<StringIntPair>();
        public bool hasInitializedStocks = false;
        public string selectedVinylId = DefaultVinylId;
        public SaveSettings settings = new SaveSettings();
        public BaristaCareerStats careerStats = new BaristaCareerStats();

        public static SaveData CreateDefault()
        {
            var data = new SaveData();
            data.EnsureInitialized();
            return data;
        }

        public void EnsureInitialized()
        {
            if (saveVersion <= 0)
            {
                saveVersion = CurrentVersion;
            }

            if (currentNight < 1)
            {
                currentNight = 1;
            }

            if (money < 0)
            {
                money = 0;
            }

            if (float.IsNaN(reputation) || float.IsInfinity(reputation) || reputation <= 0f)
            {
                reputation = DefaultReputation;
            }
            else
            {
                reputation = Mathf.Clamp(reputation, 1.0f, 5.0f);
            }

            unlockedIngredientIds ??= new List<string>();
            unlockedUpgradeIds ??= new List<string>();
            storyRewardIds ??= new List<string>();
            discoveredRecipeIds ??= new List<string>();
            characterStoryStages ??= new List<StringIntPair>();
            ingredientStocks ??= new List<StringIntPair>();

            if (string.IsNullOrEmpty(selectedVinylId))
            {
                selectedVinylId = DefaultVinylId;
            }

            settings ??= new SaveSettings();
            settings.masterVolume = Mathf.Clamp01(settings.masterVolume);
            settings.musicVolume = Mathf.Clamp01(settings.musicVolume);
            settings.ambientVolume = Mathf.Clamp01(settings.ambientVolume);
            settings.sfxVolume = Mathf.Clamp01(settings.sfxVolume);

            careerStats ??= new BaristaCareerStats();
            careerStats.EnsureInitialized();
        }

        public Dictionary<string, int> GetStoryStagesDictionary()
        {
            var result = new Dictionary<string, int>(StringComparer.Ordinal);
            if (characterStoryStages == null)
            {
                return result;
            }

            for (int i = 0; i < characterStoryStages.Count; i++)
            {
                var pair = characterStoryStages[i];
                if (!string.IsNullOrEmpty(pair.key))
                {
                    result[pair.key] = Mathf.Max(0, pair.value);
                }
            }

            return result;
        }

        public void SetStoryStages(IDictionary<string, int> stages)
        {
            characterStoryStages ??= new List<StringIntPair>();
            characterStoryStages.Clear();

            if (stages == null)
            {
                return;
            }

            foreach (var kvp in stages)
            {
                if (!string.IsNullOrEmpty(kvp.Key))
                {
                    characterStoryStages.Add(new StringIntPair(kvp.Key, Mathf.Max(0, kvp.Value)));
                }
            }
        }

        public Dictionary<string, int> GetIngredientStocksDictionary()
        {
            var result = new Dictionary<string, int>(StringComparer.Ordinal);
            if (ingredientStocks == null)
            {
                return result;
            }

            for (int i = 0; i < ingredientStocks.Count; i++)
            {
                var pair = ingredientStocks[i];
                if (!string.IsNullOrEmpty(pair.key))
                {
                    result[pair.key] = Mathf.Max(0, pair.value);
                }
            }

            return result;
        }

        public void SetIngredientStocks(IDictionary<string, int> stocks)
        {
            ingredientStocks ??= new List<StringIntPair>();
            ingredientStocks.Clear();
            hasInitializedStocks = true;

            if (stocks == null)
            {
                return;
            }

            foreach (var kvp in stocks)
            {
                if (!string.IsNullOrEmpty(kvp.Key))
                {
                    ingredientStocks.Add(new StringIntPair(kvp.Key, Mathf.Max(0, kvp.Value)));
                }
            }
        }
    }
}
