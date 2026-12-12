using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace NightPlatform.Shift
{
    public enum NightQuestKind
    {
        ServeGuests = 0,
        PerfectBrews = 1,
        LatteArtDrinks = 2,
        ComboOrders = 3,
        SpicedWarmDrinks = 4,
        SatisfactionStreak = 5,
        FinishHighReputation = 6
    }

    public sealed class NightQuestState
    {
        public string Id { get; set; }
        public NightQuestKind Kind { get; set; }
        public string Title { get; set; }
        public string Description { get; set; }
        public int Target { get; set; }
        public int Current { get; set; }
        public int RewardCoins { get; set; }
        public bool IsCompleted { get; set; }
        public bool IsEndOfShiftCheck { get; set; }
        public bool RewardClaimed { get; set; }

        public float Progress01 =>
            Target > 0
                ? Mathf.Clamp01((float)Current / Target)
                : (IsCompleted ? 1f : 0f);
    }

    public sealed class NightQuestService
    {
        private const int QuestsPerNight = 3;
        private const int MinRewardCoins = 55;
        private const int MaxRewardCoins = 110;
        private const int HighReputationTargetTenths = 46; // 4.6★

        private static readonly NightQuestKind[] NightTwoPlusPool =
        {
            NightQuestKind.ServeGuests,
            NightQuestKind.PerfectBrews,
            NightQuestKind.LatteArtDrinks,
            NightQuestKind.ComboOrders,
            NightQuestKind.SpicedWarmDrinks,
            NightQuestKind.SatisfactionStreak,
            NightQuestKind.FinishHighReputation
        };

        private readonly List<NightQuestState> _activeQuests = new List<NightQuestState>(QuestsPerNight);

        public IReadOnlyList<NightQuestState> ActiveQuests => _activeQuests;
        public int CompletedCount { get; private set; }
        public int TotalRewardCoinsEarned { get; private set; }

        public event Action<NightQuestState> OnQuestCompleted;

        public void StartNight(int nightNumber, int seed = 0)
        {
            _activeQuests.Clear();
            CompletedCount = 0;
            TotalRewardCoinsEarned = 0;

            int safeNight = Math.Max(1, nightNumber);
            if (safeNight == 1)
            {
                _activeQuests.Add(CreateQuestState(safeNight, NightQuestKind.ServeGuests, 4, 55));
                _activeQuests.Add(CreateQuestState(safeNight, NightQuestKind.PerfectBrews, 2, 65));
                _activeQuests.Add(CreateQuestState(safeNight, NightQuestKind.LatteArtDrinks, 1, 60));
                return;
            }

            int combinedSeed = unchecked(safeNight * 7919 + seed * 104729 + 31337);
            System.Random rng = new System.Random(combinedSeed);

            List<NightQuestKind> candidates = new List<NightQuestKind>(NightTwoPlusPool);
            for (int i = candidates.Count - 1; i > 0; i--)
            {
                int swapIndex = rng.Next(i + 1);
                NightQuestKind temp = candidates[i];
                candidates[i] = candidates[swapIndex];
                candidates[swapIndex] = temp;
            }

            int count = Math.Min(QuestsPerNight, candidates.Count);
            for (int i = 0; i < count; i++)
            {
                NightQuestKind kind = candidates[i];
                _activeQuests.Add(BuildScaledQuest(safeNight, kind, rng));
            }
        }

        public void RecordDrinkServed(
            bool isIdeal,
            bool isGoodOrIdeal,
            bool isPerfectBrew,
            bool hasLatteArt,
            bool isSpicedOrWarm,
            int currentStreak)
        {
            for (int i = 0; i < _activeQuests.Count; i++)
            {
                NightQuestState quest = _activeQuests[i];
                if (quest.IsCompleted || quest.IsEndOfShiftCheck)
                {
                    continue;
                }

                switch (quest.Kind)
                {
                    case NightQuestKind.ServeGuests:
                        AdvanceQuest(quest, 1);
                        break;

                    case NightQuestKind.PerfectBrews:
                        if (isPerfectBrew)
                        {
                            AdvanceQuest(quest, 1);
                        }
                        break;

                    case NightQuestKind.LatteArtDrinks:
                        if (hasLatteArt)
                        {
                            AdvanceQuest(quest, 1);
                        }
                        break;

                    case NightQuestKind.SpicedWarmDrinks:
                        if (isSpicedOrWarm)
                        {
                            AdvanceQuest(quest, 1);
                        }
                        break;

                    case NightQuestKind.SatisfactionStreak:
                        int normalizedStreak = isGoodOrIdeal || isIdeal
                            ? Math.Max(0, currentStreak)
                            : 0;
                        quest.Current = Math.Min(quest.Target, normalizedStreak);
                        if (quest.Current >= quest.Target)
                        {
                            CompleteQuest(quest);
                        }
                        break;
                }
            }
        }

        public void RecordComboCompleted()
        {
            for (int i = 0; i < _activeQuests.Count; i++)
            {
                NightQuestState quest = _activeQuests[i];
                if (quest.IsCompleted || quest.Kind != NightQuestKind.ComboOrders)
                {
                    continue;
                }

                AdvanceQuest(quest, 1);
            }
        }

        public List<NightQuestState> EvaluateEndOfShiftQuests(float finalReputation)
        {
            List<NightQuestState> newlyCompleted = new List<NightQuestState>();
            float clampedReputation = Mathf.Max(0f, finalReputation);

            for (int i = 0; i < _activeQuests.Count; i++)
            {
                NightQuestState quest = _activeQuests[i];
                if (quest.IsCompleted || !quest.IsEndOfShiftCheck)
                {
                    continue;
                }

                if (quest.Kind == NightQuestKind.FinishHighReputation)
                {
                    float requiredReputation = quest.Target / 10f;
                    int currentTenths = Mathf.FloorToInt(clampedReputation * 10f + 0.0005f);
                    quest.Current = Mathf.Clamp(currentTenths, 0, quest.Target);

                    if (clampedReputation + 0.0005f >= requiredReputation)
                    {
                        CompleteQuest(quest);
                        newlyCompleted.Add(quest);
                    }
                }
            }

            return newlyCompleted;
        }

        private void AdvanceQuest(NightQuestState quest, int delta)
        {
            if (delta <= 0 || quest.IsCompleted)
            {
                return;
            }

            quest.Current = Math.Min(quest.Target, quest.Current + delta);
            if (quest.Current >= quest.Target)
            {
                CompleteQuest(quest);
            }
        }

        private void CompleteQuest(NightQuestState quest)
        {
            if (quest == null || quest.IsCompleted)
            {
                return;
            }

            quest.Current = quest.Target;
            quest.IsCompleted = true;
            CompletedCount++;
            TotalRewardCoinsEarned += quest.RewardCoins;
            OnQuestCompleted?.Invoke(quest);
        }

        private static NightQuestState BuildScaledQuest(int nightNumber, NightQuestKind kind, System.Random rng)
        {
            int nightBonus = Math.Min(4, Math.Max(0, nightNumber - 2)) * 5;
            int target;
            int baseReward;

            switch (kind)
            {
                case NightQuestKind.ServeGuests:
                    target = Math.Min(7, 5 + rng.Next(0, nightNumber >= 4 ? 3 : 2));
                    baseReward = 55 + (target - 5) * 10 + nightBonus;
                    break;

                case NightQuestKind.PerfectBrews:
                    target = nightNumber >= 4 ? rng.Next(2, 4) : 2 + rng.Next(0, 2);
                    baseReward = 65 + (target - 2) * 15 + nightBonus;
                    break;

                case NightQuestKind.LatteArtDrinks:
                    target = nightNumber >= 3 ? rng.Next(1, 3) : 1;
                    baseReward = 60 + (target - 1) * 15 + nightBonus;
                    break;

                case NightQuestKind.ComboOrders:
                    target = nightNumber >= 4 ? rng.Next(1, 3) : 1;
                    baseReward = 65 + (target - 1) * 20 + nightBonus;
                    break;

                case NightQuestKind.SpicedWarmDrinks:
                    target = nightNumber >= 4 ? rng.Next(2, 4) : 2;
                    baseReward = 60 + (target - 2) * 15 + nightBonus;
                    break;

                case NightQuestKind.SatisfactionStreak:
                    target = nightNumber >= 4 ? rng.Next(3, 5) : 3;
                    baseReward = 70 + (target - 3) * 15 + nightBonus;
                    break;

                case NightQuestKind.FinishHighReputation:
                default:
                    target = HighReputationTargetTenths;
                    baseReward = 80 + nightBonus;
                    break;
            }

            int clampedReward = Mathf.Clamp(RoundToNearestFive(baseReward), MinRewardCoins, MaxRewardCoins);
            return CreateQuestState(nightNumber, kind, target, clampedReward);
        }

        private static NightQuestState CreateQuestState(int nightNumber, NightQuestKind kind, int target, int rewardCoins)
        {
            bool isEndOfShiftCheck = kind == NightQuestKind.FinishHighReputation;
            string title;
            string description;

            switch (kind)
            {
                case NightQuestKind.ServeGuests:
                    title = nightNumber == 1 ? "Первые пассажиры" : "Живой перрон";
                    description = $"Обслужить {target} гостей за смену";
                    break;

                case NightQuestKind.PerfectBrews:
                    title = "Ровная экстракция";
                    description = $"Сделать {target} идеальных пролива";
                    break;

                case NightQuestKind.LatteArtDrinks:
                    title = "Рисунок на пенке";
                    description = target == 1
                        ? "Подать 1 напиток с латте-артом"
                        : $"Подать {target} напитка с латте-артом";
                    break;

                case NightQuestKind.ComboOrders:
                    title = "Тёплый перекус";
                    description = $"Собрать {target} комбо с выпечкой";
                    break;

                case NightQuestKind.SpicedWarmDrinks:
                    title = "Пряный уют";
                    description = $"Приготовить {target} пряных или согревающих напитка";
                    break;

                case NightQuestKind.SatisfactionStreak:
                    title = "Без единого промаха";
                    description = $"Собрать серию из {target} довольных гостей подряд";
                    break;

                case NightQuestKind.FinishHighReputation:
                default:
                    title = "Безупречная смена";
                    string ratingText = (target / 10f).ToString("0.0", CultureInfo.InvariantCulture);
                    description = $"Завершить смену с репутацией не ниже {ratingText}★";
                    break;
            }

            return new NightQuestState
            {
                Id = $"night_{nightNumber}_{kind.ToString().ToLowerInvariant()}",
                Kind = kind,
                Title = title,
                Description = description,
                Target = target,
                Current = 0,
                RewardCoins = rewardCoins,
                IsCompleted = false,
                IsEndOfShiftCheck = isEndOfShiftCheck,
                RewardClaimed = false
            };
        }

        private static int RoundToNearestFive(int value)
        {
            return ((value + 2) / 5) * 5;
        }
    }
}
