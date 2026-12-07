using System.Collections.Generic;
using UnityEngine;

namespace NightPlatform.Data
{
    [CreateAssetMenu(menuName = "NightPlatform/Recipe", fileName = "Rec_")]
    public class RecipeSO : ScriptableObject
    {
        public string id;
        public string displayName;
        [TextArea(2, 4)] public string description;
        public IngredientSO requiredBase;
        public IngredientSO requiredLiquid; // nullable: plain espresso / black filter
        public bool requiresIce;
        public List<IngredientSO> requiredAddIns = new List<IngredientSO>();
        public int basePrice = 120;
        public Sprite cupSprite;

        public FlavorProfile ComputeExpectedFlavor()
        {
            var profile = FlavorProfile.Zero;
            if (requiredBase != null) profile += requiredBase.flavorVector;
            if (requiredLiquid != null) profile += requiredLiquid.flavorVector;
            if (requiredAddIns != null)
            {
                foreach (var addIn in requiredAddIns)
                {
                    if (addIn != null) profile += addIn.flavorVector;
                }
            }
            return requiresIce ? profile.WithIceApplied() : profile.Clamped();
        }
    }
}
