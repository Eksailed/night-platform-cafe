using UnityEngine;

namespace NightPlatform.Data
{
    [CreateAssetMenu(menuName = "NightPlatform/Upgrade", fileName = "Upg_")]
    public class UpgradeSO : ScriptableObject
    {
        public string id;
        public string displayName;
        [TextArea(2, 3)] public string description;
        public UpgradeType type;
        public int cost;
        public string targetId;
        public Sprite icon;
        [Range(0f, 0.5f)] public float tipBonusPercent;
        [Range(0f, 0.25f)] public float brewSweetSpotBonus;
        [Range(0f, 0.5f)] public float patienceBonusPercent;
        [Range(0f, 0.4f)] public float brewSpeedBonus;
        public bool isStoryOnly;
    }
}
