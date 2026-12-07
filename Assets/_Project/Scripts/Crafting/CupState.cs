using System;
using System.Collections.Generic;
using NightPlatform.Data;
using UnityEngine;

namespace NightPlatform.Crafting
{
    public class CupState
    {
        public const int MaxAddIns = 2;

        private readonly List<IngredientSO> _addIns = new List<IngredientSO>(MaxAddIns);

        public IngredientSO Base { get; private set; }
        public IngredientSO Liquid { get; private set; }
        public bool HasIce { get; private set; }
        public IReadOnlyList<IngredientSO> AddIns => _addIns;
        public IngredientSO Pastry { get; private set; }
        public bool IsPerfectBrew { get; private set; }
        public bool IsPerfectFoam { get; private set; }

        public bool CanServe => Base != null;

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

        public void SetBrewQuality(bool perfectBrew)
        {
            IsPerfectBrew = perfectBrew;
        }

        public void SetFoamQuality(bool perfectFoam)
        {
            IsPerfectFoam = perfectFoam;
        }

        public void Clear()
        {
            Base = null;
            Liquid = null;
            HasIce = false;
            _addIns.Clear();
            Pastry = null;
            IsPerfectBrew = false;
            IsPerfectFoam = false;
        }

        public FlavorProfile ComputeFlavorProfile()
        {
            var profile = FlavorProfile.Zero;

            if (Base != null)
            {
                profile += Base.flavorVector;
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
