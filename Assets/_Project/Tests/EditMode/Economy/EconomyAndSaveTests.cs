using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NightPlatform.Core;
using NightPlatform.Data;
using NightPlatform.Dialogue;
using NightPlatform.Economy;
using NUnit.Framework;
using UnityEngine;

namespace NightPlatform.Tests.Economy
{
    [TestFixture]
    public class EconomyAndSaveTests
    {
        private readonly List<UnityEngine.Object> _createdObjects = new List<UnityEngine.Object>();
        private readonly List<string> _tempDirectories = new List<string>();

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

            for (int i = 0; i < _tempDirectories.Count; i++)
            {
                if (Directory.Exists(_tempDirectories[i]))
                {
                    Directory.Delete(_tempDirectories[i], true);
                }
            }
            _tempDirectories.Clear();
        }

        [Test]
        public void WalletService_AddSpendAndSetBalance_EnforceBoundsAndNotify()
        {
            Assert.AreEqual(180, SaveData.DefaultMoney);
            Assert.AreEqual(180, new WalletService().Balance);

            var wallet = new WalletService(250);
            int lastNotified = -1;
            int notifyCount = 0;
            wallet.OnBalanceChanged += value =>
            {
                lastNotified = value;
                notifyCount++;
            };

            Assert.AreEqual(250, wallet.Balance);

            // Adding <= 0 is ignored
            wallet.Add(0);
            wallet.Add(-50);
            Assert.AreEqual(250, wallet.Balance);
            Assert.AreEqual(0, notifyCount);

            // Adding positive increments and notifies
            wallet.Add(100);
            Assert.AreEqual(350, wallet.Balance);
            Assert.AreEqual(350, lastNotified);
            Assert.AreEqual(1, notifyCount);

            // Spending more than balance or negative fails
            Assert.IsFalse(wallet.TrySpend(400));
            Assert.IsFalse(wallet.TrySpend(-10));
            Assert.AreEqual(350, wallet.Balance);
            Assert.AreEqual(1, notifyCount);

            // Spending valid amount succeeds
            Assert.IsTrue(wallet.TrySpend(150));
            Assert.AreEqual(200, wallet.Balance);
            Assert.AreEqual(200, lastNotified);
            Assert.AreEqual(2, notifyCount);

            // SetBalance clamps negative to zero
            wallet.SetBalance(-100);
            Assert.AreEqual(0, wallet.Balance);
            Assert.AreEqual(0, lastNotified);
        }

        [Test]
        public void Reputation_DeltasAndBounds_ClampBetween1And5_AndComputeLinearTipBonus()
        {
            var reputation = new ReputationService();
            float lastNotified = -1f;
            reputation.OnReputationChanged += stars => lastNotified = stars;

            Assert.That(reputation.Stars, Is.EqualTo(4.0f).Within(0.0001f));
            Assert.That(reputation.GetPassiveTipBonus(), Is.EqualTo(0.125f).Within(0.0001f));

            // Ideal: +0.08
            reputation.ApplyServeResult(SatisfactionTier.Ideal);
            Assert.That(reputation.Stars, Is.EqualTo(4.08f).Within(0.0001f));
            Assert.That(lastNotified, Is.EqualTo(4.08f).Within(0.0001f));

            // Good: +0.02 -> 4.10
            reputation.ApplyServeResult(SatisfactionTier.Good);
            Assert.That(reputation.Stars, Is.EqualTo(4.10f).Within(0.0001f));

            // Mismatch: -0.08 -> 4.02
            reputation.ApplyServeResult(SatisfactionTier.Mismatch);
            Assert.That(reputation.Stars, Is.EqualTo(4.02f).Within(0.0001f));

            // Missed guest: -0.10 -> 3.92
            reputation.ApplyMissedGuest();
            Assert.That(reputation.Stars, Is.EqualTo(3.92f).Within(0.0001f));

            // Upper clamp at 5.0 -> +25% tip bonus
            reputation.SetStars(4.95f);
            reputation.ApplyServeResult(SatisfactionTier.Ideal);
            Assert.That(reputation.Stars, Is.EqualTo(ReputationService.MaxStars).Within(0.0001f));
            Assert.That(reputation.GetPassiveTipBonus(), Is.EqualTo(0.25f).Within(0.0001f));

            // Tip bonus is 0 at or below 3.0 stars
            reputation.SetStars(3.0f);
            Assert.That(reputation.GetPassiveTipBonus(), Is.EqualTo(0f).Within(0.0001f));

            // Lower clamp at 1.0 -> 0% tip bonus
            reputation.SetStars(1.05f);
            reputation.ApplyMissedGuest();
            Assert.That(reputation.Stars, Is.EqualTo(ReputationService.MinStars).Within(0.0001f));
            Assert.That(reputation.GetPassiveTipBonus(), Is.EqualTo(0f).Within(0.0001f));
        }

        [Test]
        public void ShopService_ExcludesStoryOnlyUpgrades_AndUnlocksPermanentIngredients()
        {
            var espresso = CreateIngredient("espresso", IngredientCategory.Base, isDefault: true);
            var caramel = CreateIngredient("caramel", IngredientCategory.AddIn, isDefault: false);
            var croissant = CreateIngredient("croissant", IngredientCategory.Pastry, isDefault: false);

            var upgCaramel = CreateUpgrade("upg_caramel", UpgradeType.Ingredient, cost: 120, targetId: "caramel");
            var upgIce = CreateUpgrade("upg_ice", UpgradeType.Ingredient, cost: 150, targetId: "ice");
            var upgPastry = CreateUpgrade("upg_pastry_case", UpgradeType.Equipment, cost: 200, targetId: "pastry_case");
            var upgGrinder = CreateUpgrade("upg_grinder_mk2", UpgradeType.Equipment, cost: 180, targetId: "grinder", brewSweetSpotBonus: 0.12f);
            var upgGarland = CreateUpgrade("upg_garland", UpgradeType.Decor, cost: 100, targetId: "decor_garland", tipBonus: 0.06f);
            var storyCat = CreateUpgrade("reward_station_cat", UpgradeType.Decor, cost: 0, targetId: "decor_cat", tipBonus: 0.05f, isStoryOnly: true);
            var storyVinyl = CreateUpgrade("upg_vinyl_ilya", UpgradeType.Music, cost: 0, targetId: "reward_vinyl_ilya", tipBonus: 0.04f, isStoryOnly: true);

            var wallet = new WalletService(1000);
            var shop = new ShopService(
                wallet,
                new[] { espresso, caramel, croissant },
                new[] { upgCaramel, upgIce, upgPastry, upgGrinder, upgGarland, storyCat, storyVinyl });

            // Default ingredient unlocked; locked ones unavailable
            Assert.IsTrue(shop.IsUnlocked("espresso"));
            Assert.IsFalse(shop.IsUnlocked("caramel"));
            Assert.IsFalse(shop.IsIceUnlocked);
            Assert.IsFalse(shop.IsPastryUnlocked);

            // Purchasable list strictly excludes story-only items
            var purchasable = shop.GetPurchasableUpgrades();
            Assert.AreEqual(5, purchasable.Count);
            Assert.IsFalse(purchasable.Any(u => u.isStoryOnly));
            Assert.IsFalse(purchasable.Contains(storyCat));
            Assert.IsFalse(purchasable.Contains(storyVinyl));

            // Story-only items cannot be purchased even with sufficient balance
            int balanceBefore = wallet.Balance;
            Assert.IsFalse(shop.TryPurchase(storyCat));
            Assert.IsFalse(shop.TryPurchase(storyVinyl));
            Assert.AreEqual(balanceBefore, wallet.Balance);

            // Insufficient funds rejected cleanly
            wallet.SetBalance(50);
            Assert.IsFalse(shop.TryPurchase(upgCaramel));
            Assert.IsFalse(shop.IsUnlocked("caramel"));
            Assert.AreEqual(50, wallet.Balance);

            // Valid purchases succeed and deduct coins
            wallet.SetBalance(1000);
            Assert.IsTrue(shop.TryPurchase(upgCaramel));
            Assert.IsTrue(shop.IsUpgradeOwned("upg_caramel"));
            Assert.IsTrue(shop.IsUnlocked("caramel"));
            Assert.AreEqual(880, wallet.Balance);

            // Duplicate purchase fails
            Assert.IsFalse(shop.TryPurchase(upgCaramel));
            Assert.AreEqual(880, wallet.Balance);

            // Ice, Pastry Case, Grinder, Garland purchases
            Assert.IsTrue(shop.TryPurchase(upgIce));
            Assert.IsTrue(shop.IsIceUnlocked);

            Assert.IsTrue(shop.TryPurchase(upgPastry));
            Assert.IsTrue(shop.IsPastryUnlocked);
            Assert.IsTrue(shop.IsUnlocked("croissant"));

            Assert.IsTrue(shop.TryPurchase(upgGrinder));
            Assert.That(shop.GetBrewSweetSpotBonus(), Is.EqualTo(0.12f).Within(0.0001f));

            Assert.IsTrue(shop.TryPurchase(upgGarland));
            Assert.That(shop.GetTotalDecorTipBonus(), Is.EqualTo(0.06f).Within(0.0001f));

            // Story rewards granted via GrantStoryReward contribute to decor tip bonus (matching by id OR targetId)
            shop.GrantStoryReward("reward_station_cat");
            shop.GrantStoryReward("reward_vinyl_ilya");
            Assert.IsTrue(shop.HasStoryReward("reward_station_cat"));
            Assert.IsTrue(shop.HasStoryReward("reward_vinyl_ilya"));
            Assert.That(shop.GetTotalDecorTipBonus(), Is.EqualTo(0.15f).Within(0.0001f));

            // Round-trip owned state restoration
            var restoredShop = new ShopService(
                new WalletService(0),
                new[] { espresso, caramel, croissant },
                new[] { upgCaramel, upgIce, upgPastry, upgGrinder, upgGarland, storyCat, storyVinyl });
            restoredShop.LoadOwnedState(
                shop.GetUnlockedIngredientIds(),
                shop.GetUnlockedUpgradeIds(),
                shop.GetStoryRewardIds());

            Assert.IsTrue(restoredShop.IsUnlocked("espresso"));
            Assert.IsTrue(restoredShop.IsUnlocked("caramel"));
            Assert.IsTrue(restoredShop.IsIceUnlocked);
            Assert.IsTrue(restoredShop.IsPastryUnlocked);
            Assert.IsTrue(restoredShop.HasStoryReward("reward_station_cat"));
            Assert.That(restoredShop.GetTotalDecorTipBonus(), Is.EqualTo(0.15f).Within(0.0001f));
            Assert.That(restoredShop.GetBrewSweetSpotBonus(), Is.EqualTo(0.12f).Within(0.0001f));
        }

        [Test]
        public void ShopService_PatienceAndBrewSpeedBonuses_SumOwnedAndStoryUpgrades_AndRespectCaps()
        {
            var stools = CreateUpgrade("decor_bar_stools", UpgradeType.Decor, cost: 220, targetId: "decor_bar_stools", tipBonus: 0.04f, patienceBonus: 0.15f);
            var tables = CreateUpgrade("decor_window_tables", UpgradeType.Decor, cost: 340, targetId: "decor_window_tables", tipBonus: 0.06f, patienceBonus: 0.25f);
            var bookshelf = CreateUpgrade("decor_bookshelf", UpgradeType.Decor, cost: 280, targetId: "decor_bookshelf", tipBonus: 0.05f, patienceBonus: 0.15f);
            var heater = CreateUpgrade("decor_heater_lamp", UpgradeType.Decor, cost: 260, targetId: "decor_heater_lamp", tipBonus: 0.04f, patienceBonus: 0.12f);
            var portafilter = CreateUpgrade("equip_double_portafilter", UpgradeType.Equipment, cost: 380, targetId: "double_portafilter", brewSpeedBonus: 0.25f);
            var turboBoiler = CreateUpgrade("equip_turbo_boiler", UpgradeType.Equipment, cost: 500, targetId: "turbo_boiler", brewSpeedBonus: 0.35f);
            var megaLounge = CreateUpgrade("decor_mega_lounge", UpgradeType.Decor, cost: 900, targetId: "decor_mega_lounge", patienceBonus: 0.80f);

            var wallet = new WalletService(5000);
            var shop = new ShopService(
                wallet,
                Array.Empty<IngredientSO>(),
                new[] { stools, tables, bookshelf, heater, portafilter, turboBoiler, megaLounge });

            Assert.That(shop.GetTotalPatienceBonusPercent(), Is.EqualTo(0f).Within(0.0001f));
            Assert.That(shop.GetTotalBrewSpeedBonus(), Is.EqualTo(0f).Within(0.0001f));

            Assert.IsTrue(shop.TryPurchase(stools));
            Assert.IsTrue(shop.TryPurchase(tables));
            Assert.IsTrue(shop.TryPurchase(bookshelf));
            Assert.IsTrue(shop.TryPurchase(heater));
            Assert.That(shop.GetTotalPatienceBonusPercent(), Is.EqualTo(0.67f).Within(0.0001f));

            Assert.IsTrue(shop.TryPurchase(portafilter));
            Assert.That(shop.GetTotalBrewSpeedBonus(), Is.EqualTo(0.25f).Within(0.0001f));

            // Verify hard caps: patience <= 1.20f, brewSpeed <= 0.50f
            Assert.IsTrue(shop.TryPurchase(megaLounge));
            Assert.IsTrue(shop.TryPurchase(turboBoiler));
            Assert.That(shop.GetTotalPatienceBonusPercent(), Is.EqualTo(ShopService.MaxPatienceBonusPercent).Within(0.0001f));
            Assert.That(shop.GetTotalBrewSpeedBonus(), Is.EqualTo(ShopService.MaxBrewSpeedBonus).Within(0.0001f));

            // Round-trip owned state restoration preserves patience & brew speed bonuses
            var restored = new ShopService(
                new WalletService(0),
                Array.Empty<IngredientSO>(),
                new[] { stools, tables, bookshelf, heater, portafilter, turboBoiler, megaLounge });
            restored.LoadOwnedState(
                shop.GetUnlockedIngredientIds(),
                shop.GetUnlockedUpgradeIds(),
                shop.GetStoryRewardIds());

            Assert.That(restored.GetTotalPatienceBonusPercent(), Is.EqualTo(ShopService.MaxPatienceBonusPercent).Within(0.0001f));
            Assert.That(restored.GetTotalBrewSpeedBonus(), Is.EqualTo(ShopService.MaxBrewSpeedBonus).Within(0.0001f));
        }

        [Test]
        public void StoryProgression_GrantsCatOnVeraStage_AndVinylOnIlyaStage_Once()
        {
            var vera = CreateCustomer("vera", new[]
            {
                new CustomerDialogueStage
                {
                    stageIndex = 0,
                    idealReactionLine = "Отличный чай, как всегда!",
                    goodReactionLine = "Хорошо согревает.",
                    mismatchReactionLine = "Немного не то, но ничего.",
                    timeoutLeaveLine = "Пора на платформу, состав подходит!",
                    storyRewardId = string.Empty
                },
                new CustomerDialogueStage
                {
                    stageIndex = 1,
                    idealReactionLine = "Смотри, кого я привела — пусть живёт у тебя на подоконнике!",
                    goodReactionLine = "Спасибо! И вот тебе пушистый сосед.",
                    mismatchReactionLine = "Кот всё равно решил остаться здесь.",
                    timeoutLeaveLine = "Убегаю к диспетчерской!",
                    storyRewardId = "reward_station_cat"
                }
            });

            var ilya = CreateCustomer("ilya", new[]
            {
                new CustomerDialogueStage { stageIndex = 0, storyRewardId = string.Empty },
                new CustomerDialogueStage { stageIndex = 1, storyRewardId = string.Empty },
                new CustomerDialogueStage
                {
                    stageIndex = 2,
                    idealReactionLine = "Держи мою пластинку для проигрывателя!",
                    storyRewardId = "reward_vinyl_ilya"
                }
            });

            var story = new StoryProgressionService();

            // Vera stage 0 -> reactions and timeout lines
            Assert.AreEqual(0, story.GetStage("vera"));
            Assert.AreEqual("Отличный чай, как всегда!", story.GetReactionLine(vera, SatisfactionTier.Ideal));
            Assert.AreEqual("Хорошо согревает.", story.GetReactionLine(vera, SatisfactionTier.Good));
            Assert.AreEqual("Немного не то, но ничего.", story.GetReactionLine(vera, SatisfactionTier.Mismatch));
            Assert.AreEqual("Пора на платформу, состав подходит!", story.GetTimeoutLine(vera));

            // Vera visit 1 -> no reward yet
            Assert.IsNull(story.AdvanceStageAndGetReward(vera));
            Assert.AreEqual(1, story.GetStage("vera"));

            // Vera visit 2 -> grants station cat once
            Assert.AreEqual("reward_station_cat", story.AdvanceStageAndGetReward(vera));
            Assert.AreEqual(2, story.GetStage("vera"));

            // Subsequent visits clamp dialogue data to last stage and NEVER re-grant reward
            Assert.AreEqual(1, story.GetCurrentStageData(vera).stageIndex);
            Assert.IsNull(story.AdvanceStageAndGetReward(vera));
            Assert.IsNull(story.AdvanceStageAndGetReward(vera));

            // Ilya visits 1..3 -> grants vinyl on 3rd encounter only once
            Assert.IsNull(story.AdvanceStageAndGetReward(ilya));
            Assert.IsNull(story.AdvanceStageAndGetReward(ilya));
            Assert.AreEqual("reward_vinyl_ilya", story.AdvanceStageAndGetReward(ilya));
            Assert.IsNull(story.AdvanceStageAndGetReward(ilya));

            // Export and Load round-trip
            var exported = story.ExportStages();
            var reloaded = new StoryProgressionService();
            reloaded.LoadStages(exported);
            Assert.AreEqual(2, reloaded.GetStage("vera"));
            Assert.AreEqual(3, reloaded.GetStage("ilya"));
            Assert.IsNull(reloaded.AdvanceStageAndGetReward(vera));
            Assert.IsNull(reloaded.AdvanceStageAndGetReward(ilya));
        }

        [Test]
        public void RecipeBook_FirstDiscoveryAwardsBonus_SecondIsIdempotent()
        {
            var rafCinnamon = CreateRecipe("rec_raf_cinnamon", "Раф с корицей");
            var espresso = CreateRecipe("rec_espresso", "Эспрессо");

            var wallet = new WalletService(100);
            var book = new RecipeBookService();

            Assert.AreEqual(35, RecipeBookService.DiscoveryBonusCoins);
            Assert.IsFalse(book.IsDiscovered("rec_raf_cinnamon"));

            // First discovery returns true and earns bonus
            bool isNew = book.TryDiscover(rafCinnamon);
            Assert.IsTrue(isNew);
            if (isNew)
            {
                wallet.Add(RecipeBookService.DiscoveryBonusCoins);
            }
            Assert.AreEqual(135, wallet.Balance);
            Assert.IsTrue(book.IsDiscovered("rec_raf_cinnamon"));
            Assert.AreEqual(1, book.DiscoveredIds.Count);

            // Second discovery is idempotent and awards no additional bonus
            bool isNewSecond = book.TryDiscover(rafCinnamon);
            Assert.IsFalse(isNewSecond);
            if (isNewSecond)
            {
                wallet.Add(RecipeBookService.DiscoveryBonusCoins);
            }
            Assert.AreEqual(135, wallet.Balance);
            Assert.AreEqual(1, book.DiscoveredIds.Count);

            // LoadDiscovered restores previously known recipes
            book.LoadDiscovered(new[] { "rec_espresso", "rec_raf_cinnamon" });
            Assert.IsTrue(book.IsDiscovered("rec_espresso"));
            Assert.IsFalse(book.TryDiscover(espresso));
        }

        [Test]
        public void SaveSystem_RoundTripPreservesAllFields_AndCorruptJsonFallsBackToDefaults()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "NightPlatformTests_" + Guid.NewGuid().ToString("N"));
            _tempDirectories.Add(tempDir);
            string savePath = Path.Combine(tempDir, "nested", "test_save.json");

            var original = new SaveData
            {
                saveVersion = 1,
                currentNight = 6,
                money = 1480,
                reputation = 4.65f,
                unlockedIngredientIds = new List<string> { "espresso", "milk", "caramel", "ice" },
                unlockedUpgradeIds = new List<string> { "upg_caramel", "upg_ice", "upg_garland" },
                storyRewardIds = new List<string> { "reward_station_cat", "reward_vinyl_ilya" },
                discoveredRecipeIds = new List<string> { "rec_espresso", "rec_iced_latte" },
                selectedVinylId = "reward_vinyl_ilya",
                settings = new SaveSettings
                {
                    masterVolume = 0.75f,
                    musicVolume = 0.6f,
                    ambientVolume = 0.9f,
                    sfxVolume = 0.8f,
                    simplifiedBrewMode = true
                }
            };
            original.SetStoryStages(new Dictionary<string, int>
            {
                { "matvey", 3 },
                { "vera", 2 },
                { "ilya", 3 }
            });

            // Save creates nested directory and writes atomically
            SaveSystem.Save(original, savePath);
            Assert.IsTrue(File.Exists(savePath));
            Assert.IsFalse(File.Exists(savePath + ".tmp"));

            // Round-trip load preserves every field
            SaveData loaded = SaveSystem.LoadOrDefault(savePath);
            Assert.AreEqual(1, loaded.saveVersion);
            Assert.AreEqual(6, loaded.currentNight);
            Assert.AreEqual(1480, loaded.money);
            Assert.That(loaded.reputation, Is.EqualTo(4.65f).Within(0.0001f));
            CollectionAssert.AreEquivalent(original.unlockedIngredientIds, loaded.unlockedIngredientIds);
            CollectionAssert.AreEquivalent(original.unlockedUpgradeIds, loaded.unlockedUpgradeIds);
            CollectionAssert.AreEquivalent(original.storyRewardIds, loaded.storyRewardIds);
            CollectionAssert.AreEquivalent(original.discoveredRecipeIds, loaded.discoveredRecipeIds);
            Assert.AreEqual("reward_vinyl_ilya", loaded.selectedVinylId);

            var loadedStages = loaded.GetStoryStagesDictionary();
            Assert.AreEqual(3, loadedStages["matvey"]);
            Assert.AreEqual(2, loadedStages["vera"]);
            Assert.AreEqual(3, loadedStages["ilya"]);

            Assert.IsNotNull(loaded.settings);
            Assert.That(loaded.settings.masterVolume, Is.EqualTo(0.75f).Within(0.0001f));
            Assert.That(loaded.settings.musicVolume, Is.EqualTo(0.6f).Within(0.0001f));
            Assert.That(loaded.settings.ambientVolume, Is.EqualTo(0.9f).Within(0.0001f));
            Assert.That(loaded.settings.sfxVolume, Is.EqualTo(0.8f).Within(0.0001f));
            Assert.IsTrue(loaded.settings.simplifiedBrewMode);

            // Truncated / malformed JSON recovers cleanly to defaults
            File.WriteAllText(savePath, "{ \"saveVersion\": 1, \"money\": 999, \"currentNight\": ");
            SaveData fromCorrupt = SaveSystem.LoadOrDefault(savePath);
            AssertIsValidDefault(fromCorrupt);

            // Empty file recovers cleanly to defaults
            File.WriteAllText(savePath, string.Empty);
            SaveData fromEmpty = SaveSystem.LoadOrDefault(savePath);
            AssertIsValidDefault(fromEmpty);

            // Garbage text recovers cleanly to defaults
            File.WriteAllText(savePath, "not-json-at-all");
            SaveData fromGarbage = SaveSystem.LoadOrDefault(savePath);
            AssertIsValidDefault(fromGarbage);

            // DeleteSave removes file and LoadOrDefault returns defaults
            SaveSystem.DeleteSave(savePath);
            Assert.IsFalse(File.Exists(savePath));
            SaveData afterDelete = SaveSystem.LoadOrDefault(savePath);
            AssertIsValidDefault(afterDelete);
        }

        private static void AssertIsValidDefault(SaveData data)
        {
            Assert.IsNotNull(data);
            Assert.AreEqual(SaveData.CurrentVersion, data.saveVersion);
            Assert.AreEqual(1, data.currentNight);
            Assert.AreEqual(SaveData.DefaultMoney, data.money);
            Assert.That(data.reputation, Is.EqualTo(SaveData.DefaultReputation).Within(0.0001f));
            Assert.AreEqual(SaveData.DefaultVinylId, data.selectedVinylId);
            Assert.IsNotNull(data.unlockedIngredientIds);
            Assert.IsNotNull(data.unlockedUpgradeIds);
            Assert.IsNotNull(data.storyRewardIds);
            Assert.IsNotNull(data.discoveredRecipeIds);
            Assert.IsNotNull(data.characterStoryStages);
            Assert.IsNotNull(data.settings);
        }

        private IngredientSO CreateIngredient(string id, IngredientCategory category, bool isDefault)
        {
            var item = ScriptableObject.CreateInstance<IngredientSO>();
            item.id = id;
            item.displayName = id;
            item.category = category;
            item.isUnlockedByDefault = isDefault;
            _createdObjects.Add(item);
            return item;
        }

        private UpgradeSO CreateUpgrade(
            string id,
            UpgradeType type,
            int cost,
            string targetId,
            float tipBonus = 0f,
            float brewSweetSpotBonus = 0f,
            bool isStoryOnly = false,
            float patienceBonus = 0f,
            float brewSpeedBonus = 0f)
        {
            var upgrade = ScriptableObject.CreateInstance<UpgradeSO>();
            upgrade.id = id;
            upgrade.displayName = id;
            upgrade.type = type;
            upgrade.cost = cost;
            upgrade.targetId = targetId;
            upgrade.tipBonusPercent = tipBonus;
            upgrade.brewSweetSpotBonus = brewSweetSpotBonus;
            upgrade.patienceBonusPercent = patienceBonus;
            upgrade.brewSpeedBonus = brewSpeedBonus;
            upgrade.isStoryOnly = isStoryOnly;
            _createdObjects.Add(upgrade);
            return upgrade;
        }

        private RecipeSO CreateRecipe(string id, string displayName)
        {
            var recipe = ScriptableObject.CreateInstance<RecipeSO>();
            recipe.id = id;
            recipe.displayName = displayName;
            _createdObjects.Add(recipe);
            return recipe;
        }

        private CustomerSO CreateCustomer(string id, CustomerDialogueStage[] stages)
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
