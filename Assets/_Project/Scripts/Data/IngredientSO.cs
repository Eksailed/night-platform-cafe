using UnityEngine;

namespace NightPlatform.Data
{
    [CreateAssetMenu(menuName = "NightPlatform/Ingredient", fileName = "Ing_")]
    public class IngredientSO : ScriptableObject
    {
        public string id;
        public string displayName;
        public IngredientCategory category;
        public FlavorProfile flavorVector;
        public Color layerColor = Color.white;
        public Sprite icon;
        public int unlockCost;
        public bool isUnlockedByDefault;
        public AudioClip pourSfx;
    }
}
