using System;
using System.Collections.Generic;
using UnityEngine;

namespace NightPlatform.Data
{
    [Serializable]
    public struct MoodPortrait
    {
        public CustomerMood mood;
        public Sprite portrait;
    }

    [Serializable]
    public class CustomerDialogueStage
    {
        public int stageIndex;
        public PatienceType stagePatienceOverride;
        public bool usePatienceOverride;
        public string[] introLines;
        public OrderSpec scriptedOrder;
        public string idealReactionLine;
        public string goodReactionLine;
        public string mismatchReactionLine;
        public string timeoutLeaveLine;
        public string storyRewardId;
    }

    [CreateAssetMenu(menuName = "NightPlatform/Customer", fileName = "Cust_")]
    public class CustomerSO : ScriptableObject
    {
        public string id;
        public string displayName;
        public string roleSubtitle;
        public bool isStoryCharacter;
        public PatienceType defaultPatienceType = PatienceType.Standard;
        public Color accentColor = new Color(0.95f, 0.78f, 0.52f);
        public List<MoodPortrait> portraits = new List<MoodPortrait>();
        public List<CustomerDialogueStage> dialogueStages = new List<CustomerDialogueStage>();

        public Sprite GetPortrait(CustomerMood mood)
        {
            if (portraits == null || portraits.Count == 0) return null;
            for (int i = 0; i < portraits.Count; i++)
            {
                if (portraits[i].mood == mood && portraits[i].portrait != null)
                    return portraits[i].portrait;
            }
            return portraits[0].portrait;
        }
    }
}
