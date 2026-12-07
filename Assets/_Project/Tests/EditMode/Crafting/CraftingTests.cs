using System.Collections.Generic;
using NightPlatform.Crafting;
using NightPlatform.Data;
using NUnit.Framework;
using UnityEngine;

namespace NightPlatform.Tests.Crafting
{
    public class CraftingTests
    {
        private readonly List<Object> _createdAssets = new List<Object>();
        private DrinkEvaluator _evaluator;

        private IngredientSO _espresso;
        private IngredientSO _blackTea;
        private IngredientSO _cocoa;
        private IngredientSO _milk;
        private IngredientSO _cream;
        private IngredientSO _water;
        private IngredientSO _cinnamon;
        private IngredientSO _vanilla;
        private IngredientSO _caramel;
        private IngredientSO _ginger;
        private IngredientSO _croissant;

        private RecipeSO _espressoRecipe;
        private RecipeSO _icedLatteRecipe;
        private RecipeSO _spicedRafRecipe;
        private List<RecipeSO> _allRecipes;

        [SetUp]
        public void SetUp()
        {
            _evaluator = new DrinkEvaluator();

            _espresso = CreateIngredient("espresso", "Эспрессо", IngredientCategory.Base, new FlavorProfile(3, 4, 0, 0, 1), new Color(0.22f, 0.12f, 0.08f));
            _blackTea = CreateIngredient("black_tea", "Чёрный чай", IngredientCategory.Base, new FlavorProfile(3, 2, 0, 0, 1), new Color(0.45f, 0.20f, 0.05f));
            _cocoa = CreateIngredient("cocoa", "Какао", IngredientCategory.Base, new FlavorProfile(3, 0, 3, 0, 3), new Color(0.35f, 0.18f, 0.10f));

            _milk = CreateIngredient("milk", "Молоко", IngredientCategory.Liquid, new FlavorProfile(1, 0, 1, 0, 3), new Color(0.95f, 0.92f, 0.85f));
            _cream = CreateIngredient("cream", "Сливки", IngredientCategory.Liquid, new FlavorProfile(1, 0, 2, 0, 4), new Color(1.00f, 0.96f, 0.84f));
            _water = CreateIngredient("water", "Горячая вода", IngredientCategory.Liquid, new FlavorProfile(1, 0, 0, 0, 0), new Color(0.80f, 0.90f, 0.98f));

            _cinnamon = CreateIngredient("cinnamon", "Корица", IngredientCategory.AddIn, new FlavorProfile(1, 0, 0, 2, 0), new Color(0.65f, 0.35f, 0.15f));
            _vanilla = CreateIngredient("vanilla", "Ваниль", IngredientCategory.AddIn, new FlavorProfile(0, 0, 2, 0, 1), new Color(0.95f, 0.88f, 0.65f));
            _caramel = CreateIngredient("caramel", "Карамель", IngredientCategory.AddIn, new FlavorProfile(0, 0, 3, 0, 1), new Color(0.82f, 0.48f, 0.12f));
            _ginger = CreateIngredient("ginger", "Имбирь", IngredientCategory.AddIn, new FlavorProfile(2, 1, 0, 3, 0), new Color(0.88f, 0.72f, 0.32f));

            _croissant = CreateIngredient("croissant", "Круассан", IngredientCategory.Pastry, FlavorProfile.Zero, new Color(0.86f, 0.64f, 0.32f));

            _espressoRecipe = CreateRecipe("rec_espresso", "Эспрессо", _espresso, null, false, 110);
            _icedLatteRecipe = CreateRecipe("rec_iced_latte", "Айс-латте", _espresso, _milk, true, 160);
            _spicedRafRecipe = CreateRecipe("rec_spiced_raf", "Пряный раф", _espresso, _cream, false, 190, _cinnamon, _vanilla);

            _allRecipes = new List<RecipeSO> { _espressoRecipe, _icedLatteRecipe, _spicedRafRecipe };
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < _createdAssets.Count; i++)
            {
                if (_createdAssets[i] != null)
                {
                    Object.DestroyImmediate(_createdAssets[i]);
                }
            }

            _createdAssets.Clear();
        }

        [Test]
        public void PlainEspresso_WithoutLiquid_CanServeAndMatchesEspressoRecipe()
        {
            var cup = new CupState();
            Assert.IsFalse(cup.CanServe);

            Assert.IsTrue(cup.TryAddIngredient(_espresso));
            Assert.IsTrue(cup.CanServe);
            Assert.IsNull(cup.Liquid);
            Assert.IsFalse(cup.HasIce);

            var matched = _evaluator.FindExactRecipe(cup, _allRecipes);
            Assert.AreSame(_espressoRecipe, matched);

            var order = OrderSpec.FromRecipe(_espressoRecipe, "Просто эспрессо, пожалуйста");
            var result = _evaluator.Evaluate(cup, order, _allRecipes);

            Assert.AreEqual(SatisfactionTier.Ideal, result.Tier);
            Assert.AreSame(_espressoRecipe, result.MatchedRecipe);
            Assert.AreEqual(110, result.BasePrice);
            Assert.AreEqual(0.40f, result.OrderTipMultiplier, 0.0001f);
            Assert.AreEqual(new FlavorProfile(3, 4, 0, 0, 1), result.ActualFlavor);
        }

        [Test]
        public void IcedLatte_WithMilkAndIce_SetsWarmthToZeroAndMatchesRecipe()
        {
            var cup = new CupState();
            Assert.IsTrue(cup.TryAddIngredient(_espresso));
            Assert.IsTrue(cup.TryAddIngredient(_milk));
            cup.SetIce(true);

            var flavor = cup.ComputeFlavorProfile();
            Assert.AreEqual(0, flavor.warmth);
            Assert.AreEqual(4, flavor.energy);
            Assert.AreEqual(1, flavor.sweetness);
            Assert.AreEqual(4, flavor.smoothness);

            var order = OrderSpec.FromRecipe(_icedLatteRecipe, "Айс-латте, пожалуйста");
            var result = _evaluator.Evaluate(cup, order, _allRecipes);

            Assert.AreEqual(SatisfactionTier.Ideal, result.Tier);
            Assert.AreSame(_icedLatteRecipe, result.MatchedRecipe);
            Assert.AreEqual(160, result.BasePrice);
            Assert.AreEqual(0.40f, result.OrderTipMultiplier, 0.0001f);
            Assert.AreEqual(0, result.ActualFlavor.warmth);
        }

        [Test]
        public void AddIns_EnforcesMaxTwoUniqueSlots_AndClearResetsEverything()
        {
            var cup = new CupState();
            cup.TryAddIngredient(_espresso);
            cup.TryAddIngredient(_milk);
            cup.SetIce(true);
            cup.TryAddIngredient(_croissant);
            cup.SetBrewQuality(true);
            cup.SetFoamQuality(true);

            Assert.IsTrue(cup.TryAddIngredient(_cinnamon));
            Assert.IsFalse(cup.TryAddIngredient(_cinnamon), "Duplicate add-in reference should be rejected.");

            var duplicateCinnamonById = CreateIngredient("cinnamon", "Корица (копия)", IngredientCategory.AddIn, new FlavorProfile(1, 0, 0, 2, 0), Color.red);
            Assert.IsFalse(cup.TryAddIngredient(duplicateCinnamonById), "Duplicate add-in with same id should be rejected.");

            Assert.IsTrue(cup.TryAddIngredient(_vanilla));
            Assert.AreEqual(CupState.MaxAddIns, cup.AddIns.Count);
            Assert.IsFalse(cup.TryAddIngredient(_caramel), "Third add-in must be rejected.");

            var layersBeforeClear = cup.GetLayerColors();
            Assert.AreEqual(4, layersBeforeClear.Count);
            Assert.AreEqual(_espresso.layerColor, layersBeforeClear[0]);
            Assert.AreEqual(_milk.layerColor, layersBeforeClear[1]);
            Assert.AreEqual(_cinnamon.layerColor, layersBeforeClear[2]);
            Assert.AreEqual(_vanilla.layerColor, layersBeforeClear[3]);

            cup.Clear();

            Assert.IsNull(cup.Base);
            Assert.IsNull(cup.Liquid);
            Assert.IsFalse(cup.HasIce);
            Assert.AreEqual(0, cup.AddIns.Count);
            Assert.IsNull(cup.Pastry);
            Assert.IsFalse(cup.IsPerfectBrew);
            Assert.IsFalse(cup.IsPerfectFoam);
            Assert.IsFalse(cup.CanServe);
            Assert.AreEqual(0, cup.GetLayerColors().Count);
            Assert.AreEqual(FlavorProfile.Zero, cup.ComputeFlavorProfile());
        }

        [Test]
        public void MoodOrder_AllConstraintsMet_ReturnsIdeal()
        {
            var cup = new CupState();
            cup.TryAddIngredient(_blackTea);
            cup.TryAddIngredient(_water);
            cup.TryAddIngredient(_ginger); // warmth: 3+1+2 -> 5, energy: 3, sweetness: 0, spice: 3, smoothness: 1

            var constraint = FlavorConstraint.Unconstrained;
            constraint.minWarmth = 4;
            constraint.minSpice = 2;
            constraint.maxSweetness = 1;

            var order = OrderSpec.FromMood(constraint, "Замёрз на перроне, хочется пряного и не сладкого", "Тепло 4+, Пряность 2+, Сладость ≤1", basePrice: 150);
            var result = _evaluator.Evaluate(cup, order, _allRecipes);

            Assert.AreEqual(SatisfactionTier.Ideal, result.Tier);
            Assert.AreEqual(150, result.BasePrice);
            Assert.AreEqual(0.40f, result.OrderTipMultiplier, 0.0001f);
        }

        [Test]
        public void MoodOrder_ViolatingMaxSweetnessProhibition_ReturnsMismatchEvenIfOtherAxesMatch()
        {
            var cup = new CupState();
            cup.TryAddIngredient(_espresso); // warmth 3, energy 4, sweet 0, spice 0, smooth 1
            cup.TryAddIngredient(_cream);    // warmth 1, energy 0, sweet 2, spice 0, smooth 4
            cup.TryAddIngredient(_ginger);   // warmth 2, energy 1, sweet 0, spice 3, smooth 0
            cup.TryAddIngredient(_caramel);  // sweetness +3 -> total sweetness 5 (violates maxSweetness <= 1)

            var constraint = FlavorConstraint.Unconstrained;
            constraint.minWarmth = 4;        // actual 5 (met)
            constraint.minEnergy = 4;        // actual 5 (met)
            constraint.minSpice = 2;         // actual 3 (met)
            constraint.minSmoothness = 3;    // actual 5 (met)
            constraint.maxSweetness = 1;     // actual 5 (prohibition severely violated!)

            var order = OrderSpec.FromMood(constraint, "Согревающее, бодрящее, пряное, но совсем без сахара", "Сладость ≤1", basePrice: 150);
            var result = _evaluator.Evaluate(cup, order, _allRecipes);

            Assert.AreEqual(SatisfactionTier.Mismatch, result.Tier);
            Assert.AreEqual(90, result.BasePrice);
            Assert.AreEqual(0f, result.OrderTipMultiplier, 0.0001f);
            Assert.AreEqual(0f, result.QualityTipBonus, 0.0001f);
        }

        [Test]
        public void BrewMiniGame_SimplifiedMode_AlwaysReturnsPerfect()
        {
            var miniGame = new BrewMiniGameModel();
            miniGame.BeginHold(simplifiedMode: true);
            Assert.IsTrue(miniGame.IsHolding);

            // Release immediately with Progress == 0 (outside normal sweet spot)
            bool perfectImmediate = miniGame.ReleaseHold();
            Assert.IsTrue(perfectImmediate);
            Assert.IsTrue(miniGame.LastResultPerfect);
            Assert.IsFalse(miniGame.IsHolding);

            // Also verify releasing after maxing progress to 1.0 in simplified mode
            miniGame.BeginHold(simplifiedMode: true);
            miniGame.Tick(5.0f);
            Assert.AreEqual(1f, miniGame.Progress, 0.0001f);
            Assert.IsTrue(miniGame.ReleaseHold());
            Assert.IsTrue(miniGame.LastResultPerfect);
        }

        [Test]
        public void BrewMiniGame_NormalMode_SweetSpotReleaseReturnsPerfect()
        {
            var miniGame = new BrewMiniGameModel();
            miniGame.BeginHold(simplifiedMode: false);

            Assert.AreEqual(0.55f, miniGame.SweetSpotMin, 0.0001f);
            Assert.AreEqual(0.80f, miniGame.SweetSpotMax, 0.0001f);

            // At 0.55/sec, 1.2s advances progress to 0.66 (inside 0.55..0.80)
            miniGame.Tick(1.2f);
            Assert.AreEqual(0.66f, miniGame.Progress, 0.0001f);

            bool isPerfect = miniGame.ReleaseHold();
            Assert.IsTrue(isPerfect);
            Assert.IsTrue(miniGame.LastResultPerfect);
            Assert.IsFalse(miniGame.IsHolding);

            // Further ticks while not holding do not change progress
            miniGame.Tick(1.0f);
            Assert.AreEqual(0.66f, miniGame.Progress, 0.0001f);
        }

        [Test]
        public void BrewMiniGame_NormalMode_EarlyAndLateReleasesReturnNotPerfect_AndBonusExpandsClampedSweetSpot()
        {
            var miniGame = new BrewMiniGameModel();

            // Too early
            miniGame.BeginHold(simplifiedMode: false);
            miniGame.Tick(0.5f); // 0.275 < 0.55
            Assert.IsFalse(miniGame.ReleaseHold());
            Assert.IsFalse(miniGame.LastResultPerfect);

            // Too late
            miniGame.BeginHold(simplifiedMode: false);
            miniGame.Tick(2.0f); // clamped to 1.0 > 0.80
            Assert.AreEqual(1.0f, miniGame.Progress, 0.0001f);
            Assert.IsFalse(miniGame.ReleaseHold());
            Assert.IsFalse(miniGame.LastResultPerfect);

            // Bonus width expands symmetrically and clamps to 0.10..0.95
            miniGame.BeginHold(simplifiedMode: false, sweetSpotBonusWidth: 0.20f);
            Assert.AreEqual(0.45f, miniGame.SweetSpotMin, 0.0001f);
            Assert.AreEqual(0.90f, miniGame.SweetSpotMax, 0.0001f);

            miniGame.BeginHold(simplifiedMode: false, sweetSpotBonusWidth: 5.0f);
            Assert.AreEqual(0.10f, miniGame.SweetSpotMin, 0.0001f);
            Assert.AreEqual(0.95f, miniGame.SweetSpotMax, 0.0001f);

            miniGame.Reset();
            Assert.AreEqual(0f, miniGame.Progress, 0.0001f);
            Assert.IsFalse(miniGame.IsHolding);
            Assert.IsFalse(miniGame.LastResultPerfect);
            Assert.AreEqual(0.55f, miniGame.SweetSpotMin, 0.0001f);
            Assert.AreEqual(0.80f, miniGame.SweetSpotMax, 0.0001f);
        }

        [Test]
        public void CupState_NullIngredientAndIceToggle_HandledSafely()
        {
            var cup = new CupState();
            Assert.IsFalse(cup.TryAddIngredient(null));
            Assert.IsFalse(cup.CanServe);

            cup.ToggleIce();
            Assert.IsTrue(cup.HasIce);
            cup.ToggleIce();
            Assert.IsFalse(cup.HasIce);
            cup.SetIce(true);
            Assert.IsTrue(cup.HasIce);
        }

        [Test]
        public void Evaluate_NullOrEmptyCup_ReturnsMismatchSafely()
        {
            var order = OrderSpec.FromRecipe(_espressoRecipe, "Эспрессо");

            var nullCupResult = _evaluator.Evaluate(null, order, _allRecipes);
            Assert.AreEqual(SatisfactionTier.Mismatch, nullCupResult.Tier);
            Assert.AreEqual(0, nullCupResult.BasePrice);
            Assert.IsNull(nullCupResult.MatchedRecipe);

            var emptyCup = new CupState();
            emptyCup.TryAddIngredient(_milk); // No base -> CanServe is false
            var emptyCupResult = _evaluator.Evaluate(emptyCup, order, _allRecipes);
            Assert.AreEqual(SatisfactionTier.Mismatch, emptyCupResult.Tier);
            Assert.AreEqual(0, emptyCupResult.BasePrice);
        }

        [Test]
        public void ExactRecipeOrder_CloseFlavorReturnsGood_FarFlavorReturnsMismatch()
        {
            // Target: Spiced Raf (espresso + cream + cinnamon + vanilla) => (4, 4, 4, 2, 5)
            var order = OrderSpec.FromRecipe(_spicedRafRecipe, "Пряный раф");

            // Close cup: espresso + milk + cinnamon + vanilla => (4, 4, 3, 2, 5), ManhattanDistance = 1 <= 3
            var closeCup = new CupState();
            closeCup.TryAddIngredient(_espresso);
            closeCup.TryAddIngredient(_milk);
            closeCup.TryAddIngredient(_cinnamon);
            closeCup.TryAddIngredient(_vanilla);

            var closeResult = _evaluator.Evaluate(closeCup, order, _allRecipes);
            Assert.AreEqual(SatisfactionTier.Good, closeResult.Tier);
            Assert.AreEqual(190, closeResult.BasePrice);
            Assert.AreEqual(0.15f, closeResult.OrderTipMultiplier, 0.0001f);

            // Far cup: plain iced black tea => (0, 2, 0, 0, 1), ManhattanDistance = 4+2+4+2+4 = 16 > 3
            var farCup = new CupState();
            farCup.TryAddIngredient(_blackTea);
            farCup.SetIce(true);

            var farResult = _evaluator.Evaluate(farCup, order, _allRecipes);
            Assert.AreEqual(SatisfactionTier.Mismatch, farResult.Tier);
            Assert.AreEqual(Mathf.RoundToInt(190 * 0.60f), farResult.BasePrice);
            Assert.AreEqual(0f, farResult.OrderTipMultiplier, 0.0001f);
        }

        [Test]
        public void FindExactRecipe_MatchesUnorderedAddInsAndIngredientIds()
        {
            // Add vanilla first, then cinnamon (opposite order of recipe definition)
            var cup = new CupState();
            var espressoClone = CreateIngredient("espresso", "Эспрессо клон", IngredientCategory.Base, _espresso.flavorVector, Color.black);
            cup.TryAddIngredient(espressoClone);
            cup.TryAddIngredient(_cream);
            cup.TryAddIngredient(_vanilla);
            cup.TryAddIngredient(_cinnamon);

            var matched = _evaluator.FindExactRecipe(cup, _allRecipes);
            Assert.AreSame(_spicedRafRecipe, matched);
        }

        [Test]
        public void QualityBonusesAndPastry_ApplyCorrectlyPerTier()
        {
            var cup = new CupState();
            cup.TryAddIngredient(_espresso);
            cup.TryAddIngredient(_croissant);
            cup.SetBrewQuality(true);
            cup.SetFoamQuality(true);

            var orderWithPastry = OrderSpec.FromRecipe(_espressoRecipe, "Эспрессо и круассан", wantsPastry: true);
            var idealResult = _evaluator.Evaluate(cup, orderWithPastry, _allRecipes);

            Assert.AreEqual(SatisfactionTier.Ideal, idealResult.Tier);
            Assert.AreEqual(0.23f, idealResult.QualityTipBonus, 0.0001f);
            Assert.IsTrue(idealResult.PastryMatched);
            Assert.AreEqual(55, idealResult.PastryBonusPrice);

            // Mismatch suppresses QualityTipBonus (must be 0f)
            var mismatchOrder = OrderSpec.FromRecipe(_icedLatteRecipe, "Айс-латте", wantsPastry: false);
            var mismatchCup = new CupState();
            mismatchCup.TryAddIngredient(_cocoa);
            mismatchCup.TryAddIngredient(_ginger);
            mismatchCup.SetBrewQuality(true);
            mismatchCup.SetFoamQuality(true);

            var mismatchResult = _evaluator.Evaluate(mismatchCup, mismatchOrder, _allRecipes);
            Assert.AreEqual(SatisfactionTier.Mismatch, mismatchResult.Tier);
            Assert.AreEqual(0f, mismatchResult.QualityTipBonus, 0.0001f);
            Assert.IsFalse(mismatchResult.PastryMatched);
            Assert.AreEqual(0, mismatchResult.PastryBonusPrice);
        }

        [Test]
        public void MoodOrder_PartialConstraintsHalfMetReturnsGood_OtherProhibitionsReturnMismatch()
        {
            // Espresso + milk => (4, 4, 1, 0, 4)
            var cup = new CupState();
            cup.TryAddIngredient(_espresso);
            cup.TryAddIngredient(_milk);

            // 2 active constraints: minWarmth=4 (met), minSpice=2 (missed) -> 50% met -> Good
            var halfConstraint = FlavorConstraint.Unconstrained;
            halfConstraint.minWarmth = 4;
            halfConstraint.minSpice = 2;

            var halfOrder = OrderSpec.FromMood(halfConstraint, "Тёплое и пряное", "Тепло 4+, Пряность 2+", basePrice: 140);
            var halfResult = _evaluator.Evaluate(cup, halfOrder, _allRecipes);
            Assert.AreEqual(SatisfactionTier.Good, halfResult.Tier);
            Assert.AreEqual(140, halfResult.BasePrice);
            Assert.AreEqual(0.15f, halfResult.OrderTipMultiplier, 0.0001f);

            // Prohibition on warmth (wants cold drink maxWarmth <= 1, got warmth 4 >= 3) -> Mismatch
            var coldConstraint = FlavorConstraint.Unconstrained;
            coldConstraint.maxWarmth = 1;
            coldConstraint.minEnergy = 3;
            coldConstraint.minSmoothness = 3;

            var coldOrder = OrderSpec.FromMood(coldConstraint, "Холодное и бодрящее", "Холодное", basePrice: 140);
            var coldResult = _evaluator.Evaluate(cup, coldOrder, _allRecipes);
            Assert.AreEqual(SatisfactionTier.Mismatch, coldResult.Tier);

            // Prohibition on energy (wants caffeine-free maxEnergy <= 1, got energy 4 >= 3) -> Mismatch
            var decafConstraint = FlavorConstraint.Unconstrained;
            decafConstraint.maxEnergy = 1;
            decafConstraint.minWarmth = 3;
            decafConstraint.minSmoothness = 3;

            var decafOrder = OrderSpec.FromMood(decafConstraint, "Без кофеина перед сном", "Бодрость ≤1", basePrice: 140);
            var decafResult = _evaluator.Evaluate(cup, decafOrder, _allRecipes);
            Assert.AreEqual(SatisfactionTier.Mismatch, decafResult.Tier);

            // Prohibition on spice (wants mild maxSpice <= 1, got spice 3 >= 3) -> Mismatch
            var spicyCup = new CupState();
            spicyCup.TryAddIngredient(_espresso);
            spicyCup.TryAddIngredient(_milk);
            spicyCup.TryAddIngredient(_ginger); // spice = 3
            var mildConstraint = FlavorConstraint.Unconstrained;
            mildConstraint.maxSpice = 1;
            mildConstraint.minWarmth = 3;
            mildConstraint.minEnergy = 3;
            var mildOrder = OrderSpec.FromMood(mildConstraint, "Не пряное", "Пряность ≤1", basePrice: 140);
            Assert.AreEqual(SatisfactionTier.Mismatch, _evaluator.Evaluate(spicyCup, mildOrder, _allRecipes).Tier);

            // Less than 50% active constraints met (1 of 3) -> Mismatch
            var strictConstraint = FlavorConstraint.Unconstrained;
            strictConstraint.minWarmth = 4;    // met (4)
            strictConstraint.minSweetness = 4; // missed (1)
            strictConstraint.minSpice = 3;     // missed (0)
            var strictOrder = OrderSpec.FromMood(strictConstraint, "Сладкое и пряное", "Тепло 4+, Сладость 4+, Пряность 3+", basePrice: 150);
            var strictResult = _evaluator.Evaluate(cup, strictOrder, _allRecipes);
            Assert.AreEqual(SatisfactionTier.Mismatch, strictResult.Tier);
            Assert.AreEqual(90, strictResult.BasePrice);
        }

        private IngredientSO CreateIngredient(string id, string displayName, IngredientCategory category, FlavorProfile flavor, Color color)
        {
            var ing = ScriptableObject.CreateInstance<IngredientSO>();
            ing.id = id;
            ing.displayName = displayName;
            ing.category = category;
            ing.flavorVector = flavor;
            ing.layerColor = color;
            _createdAssets.Add(ing);
            return ing;
        }

        private RecipeSO CreateRecipe(string id, string displayName, IngredientSO reqBase, IngredientSO reqLiquid, bool requiresIce, int basePrice, params IngredientSO[] addIns)
        {
            var rec = ScriptableObject.CreateInstance<RecipeSO>();
            rec.id = id;
            rec.displayName = displayName;
            rec.requiredBase = reqBase;
            rec.requiredLiquid = reqLiquid;
            rec.requiresIce = requiresIce;
            rec.basePrice = basePrice;
            rec.requiredAddIns = new List<IngredientSO>(addIns);
            _createdAssets.Add(rec);
            return rec;
        }
    }
}
