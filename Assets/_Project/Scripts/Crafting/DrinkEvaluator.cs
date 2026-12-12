using System;
using System.Collections.Generic;
using NightPlatform.Data;
using UnityEngine;

namespace NightPlatform.Crafting
{
    public struct DrinkEvaluationResult
    {
        public SatisfactionTier Tier;
        public RecipeSO MatchedRecipe;
        public int BasePrice;
        public float OrderTipMultiplier;
        public float QualityTipBonus;
        public float LatteArtTipBonus;
        public float GrindBonusTip;
        public bool PastryMatched;
        public int PastryBonusPrice;
        public FlavorProfile ActualFlavor;
    }

    public class DrinkEvaluator
    {
        public const float IdealOrderTip = 0.40f;
        public const float GoodOrderTip = 0.15f;
        public const float MismatchPriceRatio = 0.60f;
        public const float PerfectBrewTipBonus = 0.15f;
        public const float PerfectFoamTipBonus = 0.08f;
        public const float MinLatteArtScoreForTip = 0.45f;
        public const float MinLatteArtTipBonus = 0.12f;
        public const float FullLatteArtTipScoreThreshold = 0.88f;
        public const float MaxLatteArtTipBonus = 0.30f;
        public const float FineGrindMasteryTipBonus = 0.06f;
        public const int DefaultPastryBonusPrice = 55;
        public const int DefaultFallbackBasePrice = 120;
        public const int CloseFlavorMaxDistance = 3;

        public RecipeSO FindExactRecipe(CupState cup, IReadOnlyList<RecipeSO> allRecipes)
        {
            if (cup == null || !cup.CanServe || allRecipes == null)
            {
                return null;
            }

            for (int i = 0; i < allRecipes.Count; i++)
            {
                var recipe = allRecipes[i];
                if (IsExactRecipeMatch(cup, recipe))
                {
                    return recipe;
                }
            }

            return null;
        }

        public DrinkEvaluationResult Evaluate(CupState cup, OrderSpec order, IReadOnlyList<RecipeSO> allRecipes)
        {
            if (cup == null || !cup.CanServe)
            {
                return new DrinkEvaluationResult
                {
                    Tier = SatisfactionTier.Mismatch,
                    MatchedRecipe = null,
                    BasePrice = 0,
                    OrderTipMultiplier = 0f,
                    QualityTipBonus = 0f,
                    PastryMatched = false,
                    PastryBonusPrice = 0,
                    ActualFlavor = cup != null ? cup.ComputeFlavorProfile() : FlavorProfile.Zero
                };
            }

            var actualFlavor = cup.ComputeFlavorProfile();
            var matchedRecipe = FindExactRecipe(cup, allRecipes);

            if (order == null)
            {
                int fallbackRawPrice = matchedRecipe != null && matchedRecipe.basePrice > 0
                    ? matchedRecipe.basePrice
                    : DefaultFallbackBasePrice;

                return new DrinkEvaluationResult
                {
                    Tier = SatisfactionTier.Mismatch,
                    MatchedRecipe = matchedRecipe,
                    BasePrice = Mathf.RoundToInt(fallbackRawPrice * MismatchPriceRatio),
                    OrderTipMultiplier = 0f,
                    QualityTipBonus = 0f,
                    PastryMatched = false,
                    PastryBonusPrice = 0,
                    ActualFlavor = actualFlavor
                };
            }

            SatisfactionTier tier;
            int rawBasePrice;

            if (!order.isMoodOrder && order.targetRecipe != null)
            {
                rawBasePrice = order.targetRecipe.basePrice > 0
                    ? order.targetRecipe.basePrice
                    : DefaultFallbackBasePrice;

                if (IsExactRecipeMatch(cup, order.targetRecipe))
                {
                    tier = SatisfactionTier.Ideal;
                    if (matchedRecipe == null)
                    {
                        matchedRecipe = order.targetRecipe;
                    }
                }
                else
                {
                    var expectedFlavor = order.targetRecipe.ComputeExpectedFlavor();
                    int distance = actualFlavor.ManhattanDistance(expectedFlavor);
                    tier = distance <= CloseFlavorMaxDistance
                        ? SatisfactionTier.Good
                        : SatisfactionTier.Mismatch;
                }
            }
            else
            {
                rawBasePrice = order.moodBasePrice > 0
                    ? order.moodBasePrice
                    : (matchedRecipe != null && matchedRecipe.basePrice > 0 ? matchedRecipe.basePrice : DefaultFallbackBasePrice);

                tier = EvaluateMoodConstraint(actualFlavor, order.moodConstraint);
            }

            int finalBasePrice;
            float orderTipMultiplier;
            float qualityTipBonus = 0f;
            float latteArtTipBonus = 0f;
            float grindBonusTip = 0f;

            switch (tier)
            {
                case SatisfactionTier.Ideal:
                    finalBasePrice = rawBasePrice;
                    orderTipMultiplier = IdealOrderTip;
                    break;

                case SatisfactionTier.Good:
                    finalBasePrice = rawBasePrice;
                    orderTipMultiplier = GoodOrderTip;
                    break;

                default:
                    finalBasePrice = Mathf.RoundToInt(rawBasePrice * MismatchPriceRatio);
                    orderTipMultiplier = 0f;
                    break;
            }

            if (tier != SatisfactionTier.Mismatch)
            {
                if (cup.IsPerfectBrew)
                {
                    qualityTipBonus += PerfectBrewTipBonus;
                }

                if (cup.IsPerfectFoam)
                {
                    qualityTipBonus += PerfectFoamTipBonus;
                }

                latteArtTipBonus = ComputeLatteArtTipBonus(cup);
                if (latteArtTipBonus > 0f)
                {
                    qualityTipBonus += latteArtTipBonus;
                }

                if (cup.Grind == GrindSetting.Fine
                    && cup.IsPerfectBrew
                    && cup.Base != null
                    && CupState.IsCoffeeBase(cup.Base.id))
                {
                    grindBonusTip = FineGrindMasteryTipBonus;
                    qualityTipBonus += grindBonusTip;
                }
            }

            bool pastryMatched = order.wantsPastry && cup.Pastry != null;
            int pastryBonusPrice = pastryMatched ? DefaultPastryBonusPrice : 0;

            return new DrinkEvaluationResult
            {
                Tier = tier,
                MatchedRecipe = matchedRecipe,
                BasePrice = finalBasePrice,
                OrderTipMultiplier = orderTipMultiplier,
                QualityTipBonus = qualityTipBonus,
                LatteArtTipBonus = latteArtTipBonus,
                GrindBonusTip = grindBonusTip,
                PastryMatched = pastryMatched,
                PastryBonusPrice = pastryBonusPrice,
                ActualFlavor = actualFlavor
            };
        }

        public static float ComputeLatteArtTipBonus(CupState cup)
        {
            if (cup == null || !cup.HasLatteArt || cup.LatteArtScore < MinLatteArtScoreForTip)
            {
                return 0f;
            }

            if (cup.LatteArtScore >= FullLatteArtTipScoreThreshold)
            {
                return MaxLatteArtTipBonus;
            }

            float t = Mathf.InverseLerp(MinLatteArtScoreForTip, FullLatteArtTipScoreThreshold, cup.LatteArtScore);
            return Mathf.Lerp(MinLatteArtTipBonus, MaxLatteArtTipBonus, t);
        }

        private static SatisfactionTier EvaluateMoodConstraint(FlavorProfile actual, FlavorConstraint constraint)
        {
            if (HasSevereProhibitionViolation(actual, constraint))
            {
                return SatisfactionTier.Mismatch;
            }

            int activeCount = 0;
            int metCount = 0;

            EvaluateAxis(actual.warmth, constraint.minWarmth, constraint.maxWarmth, ref activeCount, ref metCount);
            EvaluateAxis(actual.energy, constraint.minEnergy, constraint.maxEnergy, ref activeCount, ref metCount);
            EvaluateAxis(actual.sweetness, constraint.minSweetness, constraint.maxSweetness, ref activeCount, ref metCount);
            EvaluateAxis(actual.spice, constraint.minSpice, constraint.maxSpice, ref activeCount, ref metCount);
            EvaluateAxis(actual.smoothness, constraint.minSmoothness, constraint.maxSmoothness, ref activeCount, ref metCount);

            if (activeCount == 0 || metCount == activeCount)
            {
                return SatisfactionTier.Ideal;
            }

            if (metCount * 2 >= activeCount)
            {
                return SatisfactionTier.Good;
            }

            return SatisfactionTier.Mismatch;
        }

        private static bool HasSevereProhibitionViolation(FlavorProfile actual, FlavorConstraint constraint)
        {
            return (constraint.maxSweetness <= 1 && actual.sweetness >= 3)
                || (constraint.maxWarmth <= 1 && actual.warmth >= 3)
                || (constraint.maxEnergy <= 1 && actual.energy >= 3)
                || (constraint.maxSpice <= 1 && actual.spice >= 3)
                || (constraint.maxSmoothness <= 1 && actual.smoothness >= 3);
        }

        private static void EvaluateAxis(int actualValue, int min, int max, ref int activeCount, ref int metCount)
        {
            bool isActive = min > FlavorProfile.MinValue || max < FlavorProfile.MaxValue;
            if (!isActive)
            {
                return;
            }

            activeCount++;
            if (actualValue >= min && actualValue <= max)
            {
                metCount++;
            }
        }

        private static bool IsExactRecipeMatch(CupState cup, RecipeSO recipe)
        {
            if (cup == null || recipe == null || recipe.requiredBase == null)
            {
                return false;
            }

            if (!MatchesIngredient(cup.Base, recipe.requiredBase))
            {
                return false;
            }

            if (!MatchesIngredient(cup.Liquid, recipe.requiredLiquid))
            {
                return false;
            }

            if (cup.HasIce != recipe.requiresIce)
            {
                return false;
            }

            return MatchesAddInsUnordered(cup.AddIns, recipe.requiredAddIns);
        }

        private static bool MatchesAddInsUnordered(IReadOnlyList<IngredientSO> cupAddIns, List<IngredientSO> requiredAddIns)
        {
            int cupCount = 0;
            if (cupAddIns != null)
            {
                for (int i = 0; i < cupAddIns.Count; i++)
                {
                    if (cupAddIns[i] != null)
                    {
                        cupCount++;
                    }
                }
            }

            int reqCount = 0;
            if (requiredAddIns != null)
            {
                for (int i = 0; i < requiredAddIns.Count; i++)
                {
                    if (requiredAddIns[i] != null)
                    {
                        reqCount++;
                    }
                }
            }

            if (cupCount != reqCount)
            {
                return false;
            }

            if (reqCount == 0)
            {
                return true;
            }

            var used = new bool[cupAddIns.Count];

            for (int r = 0; r < requiredAddIns.Count; r++)
            {
                var required = requiredAddIns[r];
                if (required == null)
                {
                    continue;
                }

                bool found = false;
                for (int c = 0; c < cupAddIns.Count; c++)
                {
                    if (used[c] || cupAddIns[c] == null)
                    {
                        continue;
                    }

                    if (MatchesIngredient(cupAddIns[c], required))
                    {
                        used[c] = true;
                        found = true;
                        break;
                    }
                }

                if (!found)
                {
                    return false;
                }
            }

            return true;
        }

        private static bool MatchesIngredient(IngredientSO a, IngredientSO b)
        {
            if (a == null && b == null)
            {
                return true;
            }

            if (a == null || b == null)
            {
                return false;
            }

            if (ReferenceEquals(a, b))
            {
                return true;
            }

            return !string.IsNullOrEmpty(a.id)
                && !string.IsNullOrEmpty(b.id)
                && string.Equals(a.id, b.id, StringComparison.Ordinal);
        }
    }
}
