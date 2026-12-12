using System;
using System.Collections.Generic;
using NightPlatform.Data;
using UnityEngine;

namespace NightPlatform.Crafting
{
    public class CupState
    {
        public const int MaxAddIns = 2;
        public const float PerfectFoamLatteArtThreshold = 0.72f;

        private readonly List<IngredientSO> _addIns = new List<IngredientSO>(MaxAddIns);

        public IngredientSO Base { get; private set; }
        public IngredientSO Liquid { get; private set; }
        public bool HasIce { get; private set; }
        public IReadOnlyList<IngredientSO> AddIns => _addIns;
        public IngredientSO Pastry { get; private set; }
        public GrindSetting Grind { get; private set; } = GrindSetting.Medium;
        public bool IsBrewed { get; private set; }
        public bool IsPerfectBrew { get; private set; }
        public bool IsPerfectFoam { get; private set; }
        public LatteArtPattern LatteArt { get; private set; } = LatteArtPattern.None;
        public float LatteArtScore { get; private set; }

        public bool CanServe => Base != null;
        public bool HasLatteArt => LatteArt != LatteArtPattern.None && LatteArtScore > 0f;
        public bool IsEligibleForLatteArt =>
            Base != null
            && !HasIce
            && Liquid != null
            && IsCoffeeOrCocoaBase(Base.id)
            && IsDairyOrFoamLiquid(Liquid.id);

        public bool TryAddIngredient(IngredientSO ingredient)
        {
            if (ingredient == null)
            {
                return false;
            }

            switch (ingredient.category)
            {
                case IngredientCategory.Base:
                    Base = ingredient;
                    return true;

                case IngredientCategory.Liquid:
                    Liquid = ingredient;
                    return true;

                case IngredientCategory.Pastry:
                    Pastry = ingredient;
                    return true;

                case IngredientCategory.AddIn:
                    if (_addIns.Count >= MaxAddIns)
                    {
                        return false;
                    }

                    for (int i = 0; i < _addIns.Count; i++)
                    {
                        if (IsSameIngredient(_addIns[i], ingredient))
                        {
                            return false;
                        }
                    }

                    _addIns.Add(ingredient);
                    return true;

                default:
                    return false;
            }
        }

        public void SetIce(bool enabled)
        {
            HasIce = enabled;
        }

        public void ToggleIce()
        {
            HasIce = !HasIce;
        }

        public void SetGrind(GrindSetting grind)
        {
            Grind = grind;
        }

        public void SetBrewQuality(bool perfectBrew)
        {
            IsBrewed = true;
            IsPerfectBrew = perfectBrew;
        }

        public void SetFoamQuality(bool perfectFoam)
        {
            IsPerfectFoam = perfectFoam;
        }

        public void SetLatteArt(LatteArtPattern pattern, float accuracyNormalized)
        {
            LatteArt = pattern;
            float clamped = pattern == LatteArtPattern.None ? 0f : Mathf.Clamp01(accuracyNormalized);
            LatteArtScore = clamped;

            if (pattern != LatteArtPattern.None && clamped >= PerfectFoamLatteArtThreshold)
            {
                IsPerfectFoam = true;
            }
        }

        public void Clear()
        {
            Base = null;
            Liquid = null;
            HasIce = false;
            _addIns.Clear();
            Pastry = null;
            IsBrewed = false;
            IsPerfectBrew = false;
            IsPerfectFoam = false;
            LatteArt = LatteArtPattern.None;
            LatteArtScore = 0f;
        }

        public FlavorProfile ComputeFlavorProfile()
        {
            var profile = FlavorProfile.Zero;

            if (Base != null)
            {
                profile += Base.flavorVector;

                if (IsCoffeeBase(Base.id))
                {
                    switch (Grind)
                    {
                        case GrindSetting.Fine:
                            profile.warmth += 1;
                            profile.energy += 1;
                            break;

                        case GrindSetting.Coarse:
                            profile.smoothness += 1;
                            break;
                    }
                }
            }

            if (Liquid != null)
            {
                profile += Liquid.flavorVector;
            }

            for (int i = 0; i < _addIns.Count; i++)
            {
                if (_addIns[i] != null)
                {
                    profile += _addIns[i].flavorVector;
                }
            }

            return HasIce ? profile.WithIceApplied() : profile.Clamped();
        }

        public static bool IsCoffeeBase(string baseId)
        {
            return string.Equals(baseId, "base_espresso", StringComparison.Ordinal)
                || string.Equals(baseId, "base_filter", StringComparison.Ordinal);
        }

        public static bool IsCoffeeOrCocoaBase(string baseId)
        {
            if (string.IsNullOrEmpty(baseId))
            {
                return false;
            }

            return !string.Equals(baseId, "base_black_tea", StringComparison.Ordinal)
                && !string.Equals(baseId, "base_green_tea", StringComparison.Ordinal);
        }

        public static bool IsDairyOrFoamLiquid(string liquidId)
        {
            if (string.IsNullOrEmpty(liquidId))
            {
                return false;
            }

            return !string.Equals(liquidId, "liq_water", StringComparison.Ordinal);
        }

        public static string FormatGrindName(GrindSetting grind)
        {
            switch (grind)
            {
                case GrindSetting.Coarse:
                    return "Крупный";

                case GrindSetting.Fine:
                    return "Мелкий";

                default:
                    return "Средний";
            }
        }

        public static string FormatGrindEffect(GrindSetting grind)
        {
            switch (grind)
            {
                case GrindSetting.Coarse:
                    return "+1 Мягкость · быстрее";

                case GrindSetting.Fine:
                    return "+1 Бодрость/Тепло · точнее";

                default:
                    return "Баланс вкуса";
            }
        }

        public IReadOnlyList<Color> GetLayerColors()
        {
            var colors = new List<Color>(4);

            if (Base != null)
            {
                colors.Add(Base.layerColor);
            }

            if (Liquid != null)
            {
                colors.Add(Liquid.layerColor);
            }

            for (int i = 0; i < _addIns.Count; i++)
            {
                if (_addIns[i] != null)
                {
                    colors.Add(_addIns[i].layerColor);
                }
            }

            return colors;
        }

        private static bool IsSameIngredient(IngredientSO a, IngredientSO b)
        {
            if (ReferenceEquals(a, b))
            {
                return true;
            }

            if (a == null || b == null)
            {
                return false;
            }

            return !string.IsNullOrEmpty(a.id)
                && !string.IsNullOrEmpty(b.id)
                && string.Equals(a.id, b.id, StringComparison.Ordinal);
        }
    }
}
