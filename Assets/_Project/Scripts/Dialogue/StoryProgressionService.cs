using System;
using System.Collections.Generic;
using NightPlatform.Data;
using UnityEngine;

namespace NightPlatform.Dialogue
{
    public class StoryProgressionService
    {
        private const string FallbackIdealLine = "Идеально! То, что нужно этой ночью.";
        private const string FallbackGoodLine = "Спасибо, очень вкусно.";
        private const string FallbackMismatchLine = "Не совсем то, что я имел в виду, но всё равно спасибо.";
        private const string FallbackTimeoutLine = "Ой, мой поезд уже объявляют, пора бежать!";

        private readonly Dictionary<string, int> _stages = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly HashSet<string> _grantedRewards = new HashSet<string>(StringComparer.Ordinal);

        public int GetStage(string customerId)
        {
            if (string.IsNullOrEmpty(customerId))
            {
                return 0;
            }

            return _stages.TryGetValue(customerId, out int stage) ? stage : 0;
        }

        public CustomerDialogueStage GetCurrentStageData(CustomerSO customer)
        {
            if (customer == null || customer.dialogueStages == null || customer.dialogueStages.Count == 0)
            {
                return null;
            }

            int stage = GetStage(customer.id);
            int clampedIndex = Mathf.Clamp(stage, 0, customer.dialogueStages.Count - 1);
            return customer.dialogueStages[clampedIndex];
        }

        public string GetReactionLine(CustomerSO customer, SatisfactionTier tier)
        {
            var stageData = GetCurrentStageData(customer);
            string line = null;

            if (stageData != null)
            {
                switch (tier)
                {
                    case SatisfactionTier.Ideal:
                        line = stageData.idealReactionLine;
                        break;
                    case SatisfactionTier.Good:
                        line = stageData.goodReactionLine;
                        break;
                    default:
                        line = stageData.mismatchReactionLine;
                        break;
                }
            }

            if (!string.IsNullOrEmpty(line))
            {
                return line;
            }

            switch (tier)
            {
                case SatisfactionTier.Ideal:
                    return FallbackIdealLine;
                case SatisfactionTier.Good:
                    return FallbackGoodLine;
                default:
                    return FallbackMismatchLine;
            }
        }

        public string GetTimeoutLine(CustomerSO customer)
        {
            var stageData = GetCurrentStageData(customer);
            if (stageData != null && !string.IsNullOrEmpty(stageData.timeoutLeaveLine))
            {
                return stageData.timeoutLeaveLine;
            }

            return FallbackTimeoutLine;
        }

        public string AdvanceStageAndGetReward(CustomerSO customer)
        {
            if (customer == null || string.IsNullOrEmpty(customer.id))
            {
                return null;
            }

            int currentStage = GetStage(customer.id);
            string grantedReward = null;

            if (customer.dialogueStages != null && currentStage < customer.dialogueStages.Count)
            {
                var currentStageData = customer.dialogueStages[currentStage];
                if (currentStageData != null
                    && !string.IsNullOrEmpty(currentStageData.storyRewardId)
                    && _grantedRewards.Add(currentStageData.storyRewardId))
                {
                    grantedReward = currentStageData.storyRewardId;
                }

                _stages[customer.id] = currentStage + 1;
            }
            else if (customer.dialogueStages == null || customer.dialogueStages.Count == 0)
            {
                _stages[customer.id] = currentStage + 1;
            }

            return grantedReward;
        }

        public void LoadGrantedRewards(IEnumerable<string> rewardIds)
        {
            _grantedRewards.Clear();
            if (rewardIds == null)
            {
                return;
            }

            foreach (var id in rewardIds)
            {
                if (!string.IsNullOrEmpty(id))
                {
                    _grantedRewards.Add(id);
                }
            }
        }

        public void LoadStages(IDictionary<string, int> stages)
        {
            _stages.Clear();
            if (stages == null)
            {
                return;
            }

            foreach (var kvp in stages)
            {
                if (!string.IsNullOrEmpty(kvp.Key))
                {
                    _stages[kvp.Key] = Mathf.Max(0, kvp.Value);
                }
            }
        }

        public Dictionary<string, int> ExportStages()
        {
            return new Dictionary<string, int>(_stages, StringComparer.Ordinal);
        }
    }
}
