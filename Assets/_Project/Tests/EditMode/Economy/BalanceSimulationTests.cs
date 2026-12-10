using System;
using System.Collections.Generic;
using System.Linq;
using NightPlatform.Core;
using NightPlatform.Crafting;
using NightPlatform.Data;
using NightPlatform.Dialogue;
using NightPlatform.Economy;
using NightPlatform.Shift;
using NUnit.Framework;
using UnityEngine;

namespace NightPlatform.Tests.Economy
{
    [TestFixture]
    public class BalanceSimulationTests
    {
        private readonly List<UnityEngine.Object> _createdObjects = new List<UnityEngine.Object>();

        private sealed class CampaignFixture
        {
            public Dictionary<string, IngredientSO> Ingredients;
            public Dictionary<string, RecipeSO> Recipes;
            public List<RecipeSO> AllRecipes;
            public Dictionary<string, UpgradeSO> Upgrades;
            public List<UpgradeSO> AllUpgrades;
            public CustomerSO Vera;
            public CustomerSO Ilya;
        }

        private sealed class ServePlan
        {
            public RecipeSO TargetRecipe;
            public bool DeliverIdeal;
            public bool PerfectBrew;
            public bool WantsPastry;
            public PatienceType Patience;
            public float ServeElapsedSeconds;
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < _createdObjects.Count; i++)
            {
                if (_createdObjects[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(_createdObjects[i]);
                }
            }
            _createdObjects.Clear();
        }

        [Test]
        public void Campaign12Nights_PlayerCanAffordCoreUpgrades_WithoutGrinding()
        {
            CampaignFixture fx = BuildCampaignFixture();
            var wallet = new WalletService(SaveData.DefaultMoney);
            var reputation = new ReputationService(SaveData.DefaultReputation);
            var shop = new ShopService(wallet, fx.Ingredients.Values.ToList(), fx.AllUpgrades);
            var recipeBook = new RecipeBookService();
            var evaluator = new DrinkEvaluator();
            var patience = new CustomerPatienceTracker();

            Assert.AreEqual(180, wallet.Balance, "Player must start Night 1 with 180₽.");

            // Progressive purchase roadmap across Nights 1..12:
            // Core upgrades (Ice, Cream, Grinder Mk2, Pastry Case) + multiple decor items.
            var plannedPurchasesByNight = new Dictionary<int, string[]>
            {
                { 1, new[] { "upg_ing_ice" } },                         // 150₽
                { 2, new[] { "upg_ing_cream" } },                       // 180₽
                { 3, new[] { "equip_grinder_mk2" } },                   // 260₽
                { 4, new[] { "equip_pastry_case" } },                   // 320₽
                { 5, new[] { "decor_fairy_lights" } },                  // 200₽
                { 6, new[] { "decor_plants" } },                        // 220₽
                { 7, new[] { "decor_curtains" } },                      // 250₽
                { 8, new[] { "decor_neon_sign" } }                      // 300₽
            };

            // Guest counts per night mirror the 12 curated nights (4..6 guests/night, total 64).
            int[] guestsPerNight = { 4, 5, 5, 5, 5, 6, 5, 6, 6, 6, 5, 6 };

            int totalServed = 0;
            int totalEarned = 0;
            int totalSpent = 0;
            int minBalanceObserved = wallet.Balance;

            for (int night = 1; night <= 12; night++)
            {
                int guestCount = guestsPerNight[night - 1];
                for (int g = 0; g < guestCount; g++)
                {
                    ServePlan plan = BuildRealisticServePlan(fx, shop, night, g);
                    int gained = ExecuteServe(
                        plan,
                        fx,
                        wallet,
                        reputation,
                        shop,
                        recipeBook,
                        evaluator,
                        patience);

                    totalServed++;
                    totalEarned += gained;
                    Assert.Greater(gained, 0, $"Night {night} guest {g} should yield positive payout.");
                }

                // Story milestones on Night 5 (Vera -> Station Cat) and Night 7 (Ilya -> Vinyl)
                if (night == 5)
                    shop.GrantStoryReward("reward_station_cat");
                if (night == 7)
                    shop.GrantStoryReward("reward_vinyl_ilya");

                // Attempt scheduled end-of-night purchases without any grinding/replays
                if (plannedPurchasesByNight.TryGetValue(night, out string[] upgradeIds))
                {
                    for (int u = 0; u < upgradeIds.Length; u++)
                    {
                        UpgradeSO upgrade = fx.Upgrades[upgradeIds[u]];
                        bool bought = shop.TryPurchase(upgrade);
                        Assert.IsTrue(
                            bought,
                            $"Player should afford '{upgrade.id}' ({upgrade.cost}₽) by end of Night {night} (balance before: {wallet.Balance}₽).");

                        totalSpent += upgrade.cost;
                        minBalanceObserved = Mathf.Min(minBalanceObserved, wallet.Balance);
                        Assert.GreaterOrEqual(wallet.Balance, 0, "Wallet balance must never go negative.");
                    }
                }
            }

            // Core progression unlocks verified
            Assert.IsTrue(shop.IsIceUnlocked, "Ice should be unlocked during campaign.");
            Assert.IsTrue(shop.IsUnlocked("liq_cream"), "Cream should be unlocked during campaign.");
            Assert.IsTrue(shop.IsPastryUnlocked, "Pastry Case should be unlocked during campaign.");
            Assert.IsTrue(shop.IsUpgradeOwned("equip_grinder_mk2"), "Grinder Mk2 should be owned.");
            Assert.GreaterOrEqual(shop.GetBrewSweetSpotBonus(), 0.14f - 0.0001f);

            // Multiple decor items verified
            Assert.IsTrue(shop.IsUpgradeOwned("decor_fairy_lights"));
            Assert.IsTrue(shop.IsUpgradeOwned("decor_plants"));
            Assert.IsTrue(shop.IsUpgradeOwned("decor_curtains"));
            Assert.IsTrue(shop.IsUpgradeOwned("decor_neon_sign"));

            // Economy remains healthy and positive without grinding
            Assert.AreEqual(64, totalServed);
            Assert.Greater(recipeBook.DiscoveredIds.Count, 5, "Player should naturally discover multiple recipes.");
            Assert.Greater(wallet.Balance, 0, "Player should finish Night 12 with a positive balance.");
            Assert.Greater(totalEarned, totalSpent, "Campaign earnings must comfortably exceed core upgrade spend.");
            Assert.GreaterOrEqual(minBalanceObserved, 0);
        }

        [Test]
        public void Campaign12Nights_ReputationRecoversFromOccasionalMissedRushedGuest()
        {
            CampaignFixture fx = BuildCampaignFixture();
            var wallet = new WalletService(SaveData.DefaultMoney);
            var reputation = new ReputationService(SaveData.DefaultReputation);
            var shop = new ShopService(wallet, fx.Ingredients.Values.ToList(), fx.AllUpgrades);
            var recipeBook = new RecipeBookService();
            var evaluator = new DrinkEvaluator();
            var patience = new CustomerPatienceTracker();

            float startStars = reputation.Stars;
            Assert.That(startStars, Is.EqualTo(4.0f).Within(0.0001f));

            // Simulate 12 nights where player misses a Rushed guest on Nights 2, 6, and 9
            // (e.g. Rush Hour / busy moments), while serving remaining guests with a mix of Ideal and Good.
            int[] guestsPerNight = { 4, 5, 5, 5, 5, 6, 5, 6, 6, 6, 5, 6 };
            var missedNights = new HashSet<int> { 2, 6, 9 };

            int missedCount = 0;
            float lowestDipAfterMiss = 5.0f;
            float starsRightAfterLastMiss = 0f;

            for (int night = 1; night <= 12; night++)
            {
                int guestCount = guestsPerNight[night - 1];
                for (int g = 0; g < guestCount; g++)
                {
                    if (missedNights.Contains(night) && g == 1)
                    {
                        // Rushed guest times out cleanly via CustomerPatienceTracker
                        bool expired = false;
                        patience.OnPatienceExpired += OnExpired;
                        patience.StartFor(PatienceType.Rushed);
                        patience.Tick(CustomerPatienceTracker.DefaultRushedDuration + 1f, false);
                        patience.OnPatienceExpired -= OnExpired;

                        Assert.IsTrue(expired, "Rushed guest should time out when patience reaches 0.");
                        Assert.IsTrue(patience.IsTimedOut);

                        float beforeMiss = reputation.Stars;
                        reputation.ApplyMissedGuest();
                        missedCount++;

                        Assert.That(reputation.Stars, Is.LessThan(beforeMiss), "Missed guest must apply reputation dip.");
                        lowestDipAfterMiss = Mathf.Min(lowestDipAfterMiss, reputation.Stars);
                        if (night == 9)
                            starsRightAfterLastMiss = reputation.Stars;

                        void OnExpired() => expired = true;
                        continue;
                    }

                    // Realistic mix: ~65% Ideal, ~35% Good
                    bool deliverIdeal = ((night + g) % 3) != 0;
                    var plan = new ServePlan
                    {
                        TargetRecipe = deliverIdeal ? fx.Recipes["rec_latte"] : fx.Recipes["rec_cappuccino"],
                        DeliverIdeal = deliverIdeal,
                        PerfectBrew = deliverIdeal,
                        WantsPastry = false,
                        Patience = (g == 0) ? PatienceType.Rushed : PatienceType.Standard,
                        ServeElapsedSeconds = 10f
                    };

                    ExecuteServe(plan, fx, wallet, reputation, shop, recipeBook, evaluator, patience);
                }
            }

            Assert.AreEqual(3, missedCount);
            Assert.Greater(lowestDipAfterMiss, 3.5f, "Occasional missed rushed guests should never cause a reputation collapse.");
            Assert.Greater(reputation.Stars, starsRightAfterLastMiss, "Reputation must visibly recover after a missed guest.");
            Assert.Greater(reputation.Stars, startStars, "Player should finish the 12-night campaign above starting 4.0★ reputation.");
            Assert.Greater(reputation.GetPassiveTipBonus(), 0.20f, "Recovered reputation should provide a strong passive tip bonus.");
        }

        [Test]
        public void Campaign12Nights_StoryRewardsContributeToDecorTipBonus_WithoutCostingCoins()
        {
            CampaignFixture fx = BuildCampaignFixture();
            var wallet = new WalletService(SaveData.DefaultMoney);
            var reputation = new ReputationService(SaveData.DefaultReputation);
            var shop = new ShopService(wallet, fx.Ingredients.Values.ToList(), fx.AllUpgrades);
            var story = new StoryProgressionService();
            var evaluator = new DrinkEvaluator();

            // Verify story-only rewards are excluded from shop and cannot be purchased for coins
            var purchasable = shop.GetPurchasableUpgrades();
            UpgradeSO catReward = fx.Upgrades["reward_station_cat"];
            UpgradeSO vinylReward = fx.Upgrades["reward_vinyl_ilya"];

            Assert.IsTrue(catReward.isStoryOnly);
            Assert.IsTrue(vinylReward.isStoryOnly);
            Assert.AreEqual(0, catReward.cost);
            Assert.AreEqual(0, vinylReward.cost);
            Assert.IsFalse(purchasable.Contains(catReward));
            Assert.IsFalse(purchasable.Contains(vinylReward));
            Assert.IsFalse(shop.TryPurchase(catReward));
            Assert.IsFalse(shop.TryPurchase(vinylReward));

            // Fresh balance (180₽) cannot buy 200₽ decor before earning shift coins
            Assert.AreEqual(180, wallet.Balance);
            Assert.IsFalse(shop.TryPurchase(fx.Upgrades["decor_fairy_lights"]));

            // After earning starter shift revenue, buy one regular decor item (Fairy Lights: 200₽, +5% tips)
            wallet.Add(120);
            Assert.IsTrue(shop.TryPurchase(fx.Upgrades["decor_fairy_lights"]));
            int balanceAfterDecor = wallet.Balance;
            Assert.AreEqual(100, balanceAfterDecor);
            Assert.That(shop.GetTotalDecorTipBonus(), Is.EqualTo(0.05f).Within(0.0001f));

            // Baseline payout for an Ideal Latte before story rewards
            int payoutBeforeRewards = ComputeServePayout(
                fx.Recipes["rec_latte"],
                evaluator,
                reputation,
                shop,
                fx.AllRecipes);

            // Simulate Vera's visits across Nights 1, 4, 5 -> stage 2 grants Station Cat (+5% tip bonus)
            Assert.IsNull(story.AdvanceStageAndGetReward(fx.Vera));
            Assert.IsNull(story.AdvanceStageAndGetReward(fx.Vera));
            string veraReward = story.AdvanceStageAndGetReward(fx.Vera);
            Assert.AreEqual("reward_station_cat", veraReward);

            int balanceBeforeCat = wallet.Balance;
            shop.GrantStoryReward(veraReward);
            Assert.AreEqual(balanceBeforeCat, wallet.Balance, "Station Cat story reward must cost 0 coins.");
            Assert.IsTrue(shop.HasStoryReward("reward_station_cat"));
            Assert.That(shop.GetTotalDecorTipBonus(), Is.EqualTo(0.10f).Within(0.0001f));

            // Simulate Ilya's visits across Nights 3, 6, 7 -> stage 2 grants Ilya's Vinyl (+4% tip bonus)
            Assert.IsNull(story.AdvanceStageAndGetReward(fx.Ilya));
            Assert.IsNull(story.AdvanceStageAndGetReward(fx.Ilya));
            string ilyaReward = story.AdvanceStageAndGetReward(fx.Ilya);
            Assert.AreEqual("reward_vinyl_ilya", ilyaReward);

            int balanceBeforeVinyl = wallet.Balance;
            shop.GrantStoryReward(ilyaReward);
            Assert.AreEqual(balanceBeforeVinyl, wallet.Balance, "Ilya's Vinyl story reward must cost 0 coins.");
            Assert.IsTrue(shop.HasStoryReward("reward_vinyl_ilya"));
            Assert.That(shop.GetTotalDecorTipBonus(), Is.EqualTo(0.14f).Within(0.0001f));

            // Re-granting story rewards is idempotent and does not double-count tip bonuses
            shop.GrantStoryReward("reward_station_cat");
            shop.GrantStoryReward("reward_vinyl_ilya");
            Assert.That(shop.GetTotalDecorTipBonus(), Is.EqualTo(0.14f).Within(0.0001f));

            // Subsequent serves earn strictly higher tips because of the free story rewards
            int payoutAfterRewards = ComputeServePayout(
                fx.Recipes["rec_latte"],
                evaluator,
                reputation,
                shop,
                fx.AllRecipes);

            Assert.Greater(payoutAfterRewards, payoutBeforeRewards, "Free story rewards must increase serve tips.");
        }

        [Test]
        public void Campaign14Nights_MultiGuestEconomyAndPatienceUpgrades_ProgressesSmoothly()
        {
            CampaignFixture fx = BuildCampaignFixture();
            var wallet = new WalletService(SaveData.DefaultMoney);
            var reputation = new ReputationService(SaveData.DefaultReputation);
            var shop = new ShopService(wallet, fx.Ingredients.Values.ToList(), fx.AllUpgrades);
            var recipeBook = new RecipeBookService();
            var evaluator = new DrinkEvaluator();
            var patience = new CustomerPatienceTracker();

            Assert.AreEqual(180, wallet.Balance);

            // 14-night roadmap spanning starter ingredients, equipment, patience-boosting furniture & decor
            var plannedPurchasesByNight = new Dictionary<int, string[]>
            {
                { 1, new[] { "upg_ing_ice" } },
                { 2, new[] { "upg_ing_cream" } },
                { 3, new[] { "decor_bar_stools" } },
                { 4, new[] { "equip_grinder_mk2" } },
                { 5, new[] { "equip_pastry_case" } },
                { 6, new[] { "decor_heater_lamp" } },
                { 7, new[] { "decor_bookshelf" } },
                { 8, new[] { "equip_double_portafilter" } },
                { 9, new[] { "decor_window_tables" } },
                { 10, new[] { "decor_fairy_lights" } },
                { 11, new[] { "decor_plants" } },
                { 12, new[] { "decor_curtains" } },
                { 13, new[] { "decor_neon_sign" } }
            };

            // Multi-guest pacing (5..8 visitors per shift across Nights 1..14)
            int[] guestsPerNight = { 5, 6, 6, 6, 7, 7, 7, 8, 8, 8, 7, 8, 8, 8 };

            for (int night = 1; night <= 14; night++)
            {
                int guestCount = guestsPerNight[night - 1];
                for (int g = 0; g < guestCount; g++)
                {
                    ServePlan plan = BuildRealisticServePlan(fx, shop, night, g);
                    ExecuteServe(plan, fx, wallet, reputation, shop, recipeBook, evaluator, patience);
                }

                if (plannedPurchasesByNight.TryGetValue(night, out string[] upgradeIds))
                {
                    for (int u = 0; u < upgradeIds.Length; u++)
                    {
                        UpgradeSO upgrade = fx.Upgrades[upgradeIds[u]];
                        Assert.IsTrue(
                            shop.TryPurchase(upgrade),
                            $"Should afford '{upgrade.id}' ({upgrade.cost}₽) by end of Night {night} (balance: {wallet.Balance}₽).");
                    }
                }
            }

            Assert.That(shop.GetTotalPatienceBonusPercent(), Is.EqualTo(0.67f).Within(0.0001f));
            Assert.That(shop.GetTotalBrewSpeedBonus(), Is.EqualTo(0.25f).Within(0.0001f));
            Assert.Greater(wallet.Balance, 0);
        }

        private static ServePlan BuildRealisticServePlan(CampaignFixture fx, ShopService shop, int night, int guestIndex)
        {
            // Rotate across starter and newly unlocked recipes as the campaign progresses
            var availableRecipes = new List<RecipeSO>
            {
                fx.Recipes["rec_espresso"],
                fx.Recipes["rec_americano"],
                fx.Recipes["rec_latte"],
                fx.Recipes["rec_cappuccino"],
                fx.Recipes["rec_vanilla_latte"],
                fx.Recipes["rec_cinnamon_cappuccino"],
                fx.Recipes["rec_classic_cocoa"],
                fx.Recipes["rec_black_tea"]
            };

            if (shop.IsIceUnlocked)
                availableRecipes.Add(fx.Recipes["rec_iced_latte"]);
            if (shop.IsUnlocked("liq_cream"))
            {
                availableRecipes.Add(fx.Recipes["rec_cinnamon_raf"]);
                availableRecipes.Add(fx.Recipes["rec_vanilla_raf"]);
            }

            RecipeSO target = availableRecipes[(night * 3 + guestIndex) % availableRecipes.Count];

            // Realistic skill mix: ~70% Ideal, ~30% Good; some Rushed guests served quickly for fast tips
            bool deliverIdeal = ((night + guestIndex) % 3) != 2;
            bool perfectBrew = deliverIdeal && (((night + guestIndex) % 2) == 0 || shop.GetBrewSweetSpotBonus() > 0f);
            bool wantsPastry = shop.IsPastryUnlocked && (guestIndex % 2 == 1);

            PatienceType patienceType;
            float elapsedSeconds;
            if (guestIndex == 0)
            {
                patienceType = PatienceType.Rushed;
                elapsedSeconds = 11f; // < 16s out of 32s -> qualifies for +35% Rushed fast tip
            }
            else if (guestIndex % 2 == 1)
            {
                patienceType = PatienceType.Standard;
                elapsedSeconds = 22f; // < 29s out of 58s -> qualifies for +15% Standard fast tip
            }
            else
            {
                patienceType = PatienceType.Relaxed;
                elapsedSeconds = 25f;
            }

            return new ServePlan
            {
                TargetRecipe = target,
                DeliverIdeal = deliverIdeal,
                PerfectBrew = perfectBrew,
                WantsPastry = wantsPastry,
                Patience = patienceType,
                ServeElapsedSeconds = elapsedSeconds
            };
        }

        private static int ExecuteServe(
            ServePlan plan,
            CampaignFixture fx,
            WalletService wallet,
            ReputationService reputation,
            ShopService shop,
            RecipeBookService recipeBook,
            DrinkEvaluator evaluator,
            CustomerPatienceTracker patience)
        {
            patience.StartFor(plan.Patience);
            patience.Tick(plan.ServeElapsedSeconds, false);

            var cup = new CupState();
            if (plan.DeliverIdeal)
            {
                BuildCupForRecipe(cup, plan.TargetRecipe);
            }
            else
            {
                // Intentionally craft a close-flavor Good drink (distance <= 3) rather than exact match
                BuildCloseGoodCup(cup, plan.TargetRecipe, fx);
            }

            cup.SetBrewQuality(plan.PerfectBrew);
            if (plan.WantsPastry && shop.IsPastryUnlocked)
                cup.TryAddIngredient(fx.Ingredients["pastry_croissant"]);

            OrderSpec order = OrderSpec.FromRecipe(plan.TargetRecipe, plan.TargetRecipe.displayName, plan.WantsPastry);
            DrinkEvaluationResult eval = evaluator.Evaluate(cup, order, fx.AllRecipes);

            if (plan.DeliverIdeal)
                Assert.AreEqual(SatisfactionTier.Ideal, eval.Tier);
            else
                Assert.AreEqual(SatisfactionTier.Good, eval.Tier);

            // Mirror CafeGameController.HandleServeCup payout formula verbatim
            RecipeSO matched = eval.MatchedRecipe != null
                ? eval.MatchedRecipe
                : evaluator.FindExactRecipe(cup, fx.AllRecipes);

            int discoveryBonus = 0;
            if (matched != null && recipeBook.TryDiscover(matched))
            {
                discoveryBonus = RecipeBookService.DiscoveryBonusCoins;
            }

            int subtotal = eval.BasePrice + (eval.PastryMatched ? eval.PastryBonusPrice : 0);
            float fastBonus = patience.QualifiesForFastTip ? patience.FastTipBonus : 0f;
            float repBonus = reputation.GetPassiveTipBonus();
            float decorBonus = shop.GetTotalDecorTipBonus();
            float totalTipMultiplier = eval.OrderTipMultiplier + eval.QualityTipBonus + fastBonus + repBonus + decorBonus;

            int tips = eval.Tier == SatisfactionTier.Mismatch
                ? 0
                : Mathf.RoundToInt(subtotal * Mathf.Max(0f, totalTipMultiplier));

            int totalPayout = subtotal + tips + discoveryBonus;
            wallet.Add(totalPayout);
            reputation.ApplyServeResult(eval.Tier);
            return totalPayout;
        }

        private static int ComputeServePayout(
            RecipeSO recipe,
            DrinkEvaluator evaluator,
            ReputationService reputation,
            ShopService shop,
            IReadOnlyList<RecipeSO> allRecipes)
        {
            var cup = new CupState();
            BuildCupForRecipe(cup, recipe);
            cup.SetBrewQuality(true);

            OrderSpec order = OrderSpec.FromRecipe(recipe, recipe.displayName, false);
            DrinkEvaluationResult eval = evaluator.Evaluate(cup, order, allRecipes);

            int subtotal = eval.BasePrice;
            float totalTipMultiplier = eval.OrderTipMultiplier
                + eval.QualityTipBonus
                + reputation.GetPassiveTipBonus()
                + shop.GetTotalDecorTipBonus();
            int tips = Mathf.RoundToInt(subtotal * Mathf.Max(0f, totalTipMultiplier));
            return subtotal + tips;
        }

        private static void BuildCupForRecipe(CupState cup, RecipeSO recipe)
        {
            cup.Clear();
            cup.TryAddIngredient(recipe.requiredBase);
            if (recipe.requiredLiquid != null)
                cup.TryAddIngredient(recipe.requiredLiquid);
            cup.SetIce(recipe.requiresIce);
            if (recipe.requiredAddIns != null)
            {
                for (int i = 0; i < recipe.requiredAddIns.Count; i++)
                    cup.TryAddIngredient(recipe.requiredAddIns[i]);
            }
        }

        private static void BuildCloseGoodCup(CupState cup, RecipeSO target, CampaignFixture fx)
        {
            cup.Clear();
            cup.TryAddIngredient(target.requiredBase);

            // Swap milk <-> foam or water <-> plain so it's not an exact match but stays within Manhattan distance <= 3
            if (target.requiredLiquid == null)
            {
                cup.TryAddIngredient(fx.Ingredients["liq_water"]);
            }
            else if (target.requiredLiquid.id == "liq_milk")
            {
                cup.TryAddIngredient(fx.Ingredients["liq_foam"]);
            }
            else if (target.requiredLiquid.id == "liq_foam")
            {
                cup.TryAddIngredient(fx.Ingredients["liq_milk"]);
            }
            else if (target.requiredLiquid.id == "liq_cream")
            {
                cup.TryAddIngredient(fx.Ingredients["liq_milk"]);
            }
            else
            {
                // e.g. liq_water -> omit water for black tea / americano (distance <= 2)
            }

            cup.SetIce(target.requiresIce);
            if (target.requiredAddIns != null)
            {
                for (int i = 0; i < target.requiredAddIns.Count; i++)
                    cup.TryAddIngredient(target.requiredAddIns[i]);
            }
        }

        private CampaignFixture BuildCampaignFixture()
        {
            var ingredients = new Dictionary<string, IngredientSO>(StringComparer.Ordinal);
            void AddIng(string id, IngredientCategory cat, FlavorProfile flavor, bool isDefault)
            {
                var ing = ScriptableObject.CreateInstance<IngredientSO>();
                ing.id = id;
                ing.displayName = id;
                ing.category = cat;
                ing.flavorVector = flavor;
                ing.isUnlockedByDefault = isDefault;
                _createdObjects.Add(ing);
                ingredients[id] = ing;
            }

            AddIng("base_espresso", IngredientCategory.Base, new FlavorProfile(3, 4, 0, 0, 1), true);
            AddIng("base_black_tea", IngredientCategory.Base, new FlavorProfile(3, 2, 0, 0, 2), true);
            AddIng("base_cocoa", IngredientCategory.Base, new FlavorProfile(3, 0, 3, 0, 3), true);

            AddIng("liq_water", IngredientCategory.Liquid, new FlavorProfile(1, 0, 0, 0, 1), true);
            AddIng("liq_milk", IngredientCategory.Liquid, new FlavorProfile(1, 0, 1, 0, 2), true);
            AddIng("liq_foam", IngredientCategory.Liquid, new FlavorProfile(1, 0, 1, 0, 3), true);
            AddIng("liq_cream", IngredientCategory.Liquid, new FlavorProfile(1, 0, 2, 0, 3), false);

            AddIng("addin_cinnamon", IngredientCategory.AddIn, new FlavorProfile(1, 0, 0, 2, 0), true);
            AddIng("addin_vanilla", IngredientCategory.AddIn, new FlavorProfile(0, 0, 2, 0, 1), true);
            AddIng("addin_honey", IngredientCategory.AddIn, new FlavorProfile(1, 0, 2, 0, 1), true);

            AddIng("pastry_croissant", IngredientCategory.Pastry, new FlavorProfile(1, 0, 1, 0, 2), false);

            var recipes = new Dictionary<string, RecipeSO>(StringComparer.Ordinal);
            var allRecipes = new List<RecipeSO>();
            void AddRec(string id, string name, string baseId, string liqId, bool ice, int price, params string[] addIns)
            {
                var r = ScriptableObject.CreateInstance<RecipeSO>();
                r.id = id;
                r.displayName = name;
                r.requiredBase = ingredients[baseId];
                r.requiredLiquid = string.IsNullOrEmpty(liqId) ? null : ingredients[liqId];
                r.requiresIce = ice;
                r.basePrice = price;
                r.requiredAddIns = new List<IngredientSO>();
                for (int i = 0; i < addIns.Length; i++)
                    r.requiredAddIns.Add(ingredients[addIns[i]]);
                _createdObjects.Add(r);
                recipes[id] = r;
                allRecipes.Add(r);
            }

            AddRec("rec_espresso", "Эспрессо", "base_espresso", null, false, 100);
            AddRec("rec_americano", "Американо", "base_espresso", "liq_water", false, 115);
            AddRec("rec_latte", "Латте", "base_espresso", "liq_milk", false, 140);
            AddRec("rec_cappuccino", "Капучино", "base_espresso", "liq_foam", false, 145);
            AddRec("rec_vanilla_latte", "Ванильный латте", "base_espresso", "liq_milk", false, 165, "addin_vanilla");
            AddRec("rec_cinnamon_cappuccino", "Капучино с корицей", "base_espresso", "liq_foam", false, 165, "addin_cinnamon");
            AddRec("rec_classic_cocoa", "Тёплое какао", "base_cocoa", "liq_milk", false, 140);
            AddRec("rec_black_tea", "Станционный чёрный чай", "base_black_tea", "liq_water", false, 95);
            AddRec("rec_iced_latte", "Айс-латте", "base_espresso", "liq_milk", true, 160);
            AddRec("rec_cinnamon_raf", "Раф с корицей", "base_espresso", "liq_cream", false, 200, "addin_cinnamon");
            AddRec("rec_vanilla_raf", "Классический ванильный раф", "base_espresso", "liq_cream", false, 195, "addin_vanilla");

            var upgrades = new Dictionary<string, UpgradeSO>(StringComparer.Ordinal);
            var allUpgrades = new List<UpgradeSO>();
            void AddUpg(
                string id,
                UpgradeType type,
                int cost,
                string targetId,
                float tipBonus = 0f,
                float sweetBonus = 0f,
                bool storyOnly = false,
                float patienceBonus = 0f,
                float brewSpeedBonus = 0f)
            {
                var u = ScriptableObject.CreateInstance<UpgradeSO>();
                u.id = id;
                u.displayName = id;
                u.type = type;
                u.cost = cost;
                u.targetId = targetId;
                u.tipBonusPercent = tipBonus;
                u.brewSweetSpotBonus = sweetBonus;
                u.patienceBonusPercent = patienceBonus;
                u.brewSpeedBonus = brewSpeedBonus;
                u.isStoryOnly = storyOnly;
                _createdObjects.Add(u);
                upgrades[id] = u;
                allUpgrades.Add(u);
            }

            // Costs and bonuses match NightPlatformContentGenerator + v2 patience/speed upgrades
            AddUpg("upg_ing_ice", UpgradeType.Ingredient, 150, "ice");
            AddUpg("upg_ing_cream", UpgradeType.Ingredient, 180, "liq_cream");
            AddUpg("equip_grinder_mk2", UpgradeType.Equipment, 260, "grinder_mk2", 0f, 0.14f);
            AddUpg("equip_pastry_case", UpgradeType.Equipment, 320, "pastry_case", 0.05f, 0f);
            AddUpg("equip_double_portafilter", UpgradeType.Equipment, 420, "double_portafilter", 0f, 0f, false, 0f, 0.25f);
            AddUpg("decor_bar_stools", UpgradeType.Decor, 240, "decor_bar_stools", 0.04f, 0f, false, 0.15f);
            AddUpg("decor_heater_lamp", UpgradeType.Decor, 280, "decor_heater_lamp", 0.04f, 0f, false, 0.12f);
            AddUpg("decor_bookshelf", UpgradeType.Decor, 320, "decor_bookshelf", 0.05f, 0f, false, 0.15f);
            AddUpg("decor_window_tables", UpgradeType.Decor, 460, "decor_window_tables", 0.06f, 0f, false, 0.25f);
            AddUpg("decor_fairy_lights", UpgradeType.Decor, 200, "decor_fairy_lights", 0.05f);
            AddUpg("decor_plants", UpgradeType.Decor, 220, "decor_plants", 0.05f);
            AddUpg("decor_curtains", UpgradeType.Decor, 250, "decor_curtains", 0.05f);
            AddUpg("decor_neon_sign", UpgradeType.Decor, 300, "decor_neon_sign", 0.07f);
            AddUpg("reward_station_cat", UpgradeType.Decor, 0, "reward_station_cat", 0.05f, 0f, storyOnly: true);
            AddUpg("reward_vinyl_ilya", UpgradeType.Music, 0, "reward_vinyl_ilya", 0.04f, 0f, storyOnly: true);

            CustomerSO vera = CreateStoryCustomer("cust_vera", new[]
            {
                new CustomerDialogueStage { stageIndex = 0, storyRewardId = string.Empty },
                new CustomerDialogueStage { stageIndex = 1, storyRewardId = string.Empty },
                new CustomerDialogueStage { stageIndex = 2, storyRewardId = "reward_station_cat" },
                new CustomerDialogueStage { stageIndex = 3, storyRewardId = string.Empty }
            });

            CustomerSO ilya = CreateStoryCustomer("cust_ilya", new[]
            {
                new CustomerDialogueStage { stageIndex = 0, storyRewardId = string.Empty },
                new CustomerDialogueStage { stageIndex = 1, storyRewardId = string.Empty },
                new CustomerDialogueStage { stageIndex = 2, storyRewardId = "reward_vinyl_ilya" },
                new CustomerDialogueStage { stageIndex = 3, storyRewardId = string.Empty }
            });

            return new CampaignFixture
            {
                Ingredients = ingredients,
                Recipes = recipes,
                AllRecipes = allRecipes,
                Upgrades = upgrades,
                AllUpgrades = allUpgrades,
                Vera = vera,
                Ilya = ilya
            };
        }

        private CustomerSO CreateStoryCustomer(string id, CustomerDialogueStage[] stages)
        {
            var customer = ScriptableObject.CreateInstance<CustomerSO>();
            customer.id = id;
            customer.displayName = id;
            customer.isStoryCharacter = true;
            customer.dialogueStages = new List<CustomerDialogueStage>(stages);
            _createdObjects.Add(customer);
            return customer;
        }
    }
}
