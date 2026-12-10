using System;
using System.Collections.Generic;
using NUnit.Framework;
using NightPlatform.Data;
using NightPlatform.Shift;
using UnityEngine;

namespace NightPlatform.Tests.Shift
{
    [TestFixture]
    public class ShiftTests
    {
        private sealed class FakeAvailability : IIngredientAvailability
        {
            private readonly HashSet<string> _unlockedIds;

            public bool IsIceUnlocked { get; }
            public bool IsPastryUnlocked { get; }

            public FakeAvailability(IEnumerable<string> unlockedIds, bool iceUnlocked = false, bool pastryUnlocked = false)
            {
                _unlockedIds = new HashSet<string>(unlockedIds ?? Array.Empty<string>(), StringComparer.Ordinal);
                IsIceUnlocked = iceUnlocked;
                IsPastryUnlocked = pastryUnlocked;
            }

            public bool IsUnlocked(string ingredientId)
            {
                return !string.IsNullOrEmpty(ingredientId) && _unlockedIds.Contains(ingredientId);
            }
        }

        private readonly List<UnityEngine.Object> _createdAssets = new List<UnityEngine.Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < _createdAssets.Count; i++)
            {
                if (_createdAssets[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(_createdAssets[i]);
                }
            }

            _createdAssets.Clear();
        }

        private T CreateAsset<T>() where T : ScriptableObject
        {
            T asset = ScriptableObject.CreateInstance<T>();
            _createdAssets.Add(asset);
            return asset;
        }

        private IngredientSO MakeIngredient(string id, string displayName, IngredientCategory category, FlavorProfile flavor)
        {
            IngredientSO ing = CreateAsset<IngredientSO>();
            ing.id = id;
            ing.displayName = displayName;
            ing.category = category;
            ing.flavorVector = flavor;
            return ing;
        }

        private RecipeSO MakeRecipe(
            string id,
            string displayName,
            IngredientSO requiredBase,
            IngredientSO requiredLiquid = null,
            bool requiresIce = false,
            params IngredientSO[] addIns)
        {
            RecipeSO recipe = CreateAsset<RecipeSO>();
            recipe.id = id;
            recipe.displayName = displayName;
            recipe.requiredBase = requiredBase;
            recipe.requiredLiquid = requiredLiquid;
            recipe.requiresIce = requiresIce;
            recipe.requiredAddIns = new List<IngredientSO>(addIns ?? Array.Empty<IngredientSO>());
            recipe.basePrice = 150;
            return recipe;
        }

        private CustomerSO MakeCustomer(string id, string displayName, bool isStory, PatienceType patience)
        {
            CustomerSO customer = CreateAsset<CustomerSO>();
            customer.id = id;
            customer.displayName = displayName;
            customer.isStoryCharacter = isStory;
            customer.defaultPatienceType = patience;
            return customer;
        }

        [Test]
        public void ShiftClock_NestedPauseStack_StaysPausedUntilAllReasonsPopped()
        {
            var clock = new ShiftClock();
            clock.StartShift(realSecondsPerGameHour: 36f);

            clock.PushPause("dialogue");
            clock.PushPause("recipe_book");
            Assert.IsTrue(clock.IsPaused);

            float hourBefore = clock.CurrentHour;
            clock.Tick(18f);
            Assert.AreEqual(hourBefore, clock.CurrentHour, 0.0001f);

            // Closing recipe book while dialogue is still open MUST NOT resume the clock.
            clock.PopPause("recipe_book");
            Assert.IsTrue(clock.IsPaused);

            clock.Tick(18f);
            Assert.AreEqual(hourBefore, clock.CurrentHour, 0.0001f);

            // Closing dialogue finally resumes the clock.
            clock.PopPause("dialogue");
            Assert.IsFalse(clock.IsPaused);

            clock.Tick(18f);
            Assert.AreEqual(ShiftClock.StartHour + 0.5f, clock.CurrentHour, 0.001f);
            Assert.AreEqual("22:30", clock.FormattedTime);
        }

        [Test]
        public void ShiftClock_FormatsTimeAcrossMidnight_AndFiresEndedOnce()
        {
            var clock = new ShiftClock();
            clock.StartShift(realSecondsPerGameHour: 10f);

            int endedCount = 0;
            clock.OnShiftTimeEnded += () => endedCount++;

            Assert.AreEqual("22:00", clock.FormattedTime);
            Assert.AreEqual(0f, clock.NormalizedProgress, 0.0001f);

            clock.Tick(25f); // +2.5 hours -> 24.5 -> 00:30
            Assert.AreEqual(24.5f, clock.CurrentHour, 0.001f);
            Assert.AreEqual("00:30", clock.FormattedTime);
            Assert.IsFalse(clock.IsShiftTimeOver);
            Assert.AreEqual(0, endedCount);

            clock.Tick(50f); // +5.0 hours -> clamped to 29.0 -> 05:00
            Assert.AreEqual(ShiftClock.EndHour, clock.CurrentHour, 0.0001f);
            Assert.AreEqual("05:00", clock.FormattedTime);
            Assert.AreEqual(1f, clock.NormalizedProgress, 0.0001f);
            Assert.IsTrue(clock.IsShiftTimeOver);
            Assert.AreEqual(1, endedCount);

            // Further ticks must not re-fire OnShiftTimeEnded.
            clock.Tick(10f);
            Assert.AreEqual(1, endedCount);
        }

        [Test]
        public void PatienceTracker_RelaxedGuest_NeverTimesOutAndHasNoTimer()
        {
            var tracker = new CustomerPatienceTracker();
            int expiredCount = 0;
            tracker.OnPatienceExpired += () => expiredCount++;

            tracker.StartFor(PatienceType.Relaxed);

            Assert.AreEqual(PatienceType.Relaxed, tracker.Type);
            Assert.IsFalse(tracker.HasTimer);
            Assert.AreEqual(1f, tracker.RemainingNormalized, 0.0001f);
            Assert.IsTrue(float.IsPositiveInfinity(tracker.RemainingSeconds));
            Assert.IsFalse(tracker.IsTimedOut);
            Assert.IsFalse(tracker.QualifiesForFastTip);
            Assert.AreEqual(0f, tracker.FastTipBonus, 0.0001f);

            tracker.Tick(10000f, isPaused: false);

            Assert.IsFalse(tracker.IsTimedOut);
            Assert.AreEqual(1f, tracker.RemainingNormalized, 0.0001f);
            Assert.AreEqual(0, expiredCount);
        }

        [Test]
        public void PatienceTracker_RushedGuest_ExpiresAfterDurationAndAwards35PercentFastTip()
        {
            var tracker = new CustomerPatienceTracker();
            int expiredCount = 0;
            tracker.OnPatienceExpired += () => expiredCount++;

            tracker.StartFor(PatienceType.Rushed); // default 32s

            Assert.AreEqual(PatienceType.Rushed, tracker.Type);
            Assert.IsTrue(tracker.HasTimer);
            Assert.AreEqual(32f, tracker.TotalSeconds, 0.001f);
            Assert.IsTrue(tracker.QualifiesForFastTip);
            Assert.AreEqual(0.35f, tracker.FastTipBonus, 0.0001f);

            // Tick 10s -> 22/32 = 0.6875 (>= 0.5), still qualifies for +35% fast tip.
            tracker.Tick(10f, isPaused: false);
            Assert.AreEqual(22f, tracker.RemainingSeconds, 0.001f);
            Assert.IsTrue(tracker.QualifiesForFastTip);
            Assert.AreEqual(0.35f, tracker.FastTipBonus, 0.0001f);
            Assert.IsFalse(tracker.IsTimedOut);

            // Tick 8s more -> 14/32 = 0.4375 (< 0.5), no longer qualifies for fast tip.
            tracker.Tick(8f, isPaused: false);
            Assert.IsFalse(tracker.QualifiesForFastTip);
            Assert.AreEqual(0f, tracker.FastTipBonus, 0.0001f);
            Assert.IsFalse(tracker.IsTimedOut);

            // Pause prevents draining.
            float pausedRemaining = tracker.RemainingSeconds;
            tracker.Tick(20f, isPaused: true);
            Assert.AreEqual(pausedRemaining, tracker.RemainingSeconds, 0.001f);
            Assert.IsFalse(tracker.IsTimedOut);

            // Tick remaining time -> expires once.
            tracker.Tick(14f, isPaused: false);
            Assert.IsTrue(tracker.IsTimedOut);
            Assert.AreEqual(0f, tracker.RemainingSeconds, 0.001f);
            Assert.AreEqual(0f, tracker.RemainingNormalized, 0.001f);
            Assert.AreEqual(1, expiredCount);

            // Additional ticks must not re-fire OnPatienceExpired.
            tracker.Tick(10f, isPaused: false);
            Assert.AreEqual(1, expiredCount);
        }

        [Test]
        public void PatienceTracker_StandardGuest_Awards15PercentFastTipInFirstHalf()
        {
            var tracker = new CustomerPatienceTracker();
            tracker.StartFor(PatienceType.Standard); // default 58s

            Assert.AreEqual(58f, tracker.TotalSeconds, 0.001f);
            Assert.IsTrue(tracker.QualifiesForFastTip);
            Assert.AreEqual(0.15f, tracker.FastTipBonus, 0.0001f);

            tracker.Tick(29f, isPaused: false); // exactly 50% remaining
            Assert.IsTrue(tracker.QualifiesForFastTip);
            Assert.AreEqual(0.15f, tracker.FastTipBonus, 0.0001f);

            tracker.Tick(1f, isPaused: false); // < 50% remaining
            Assert.IsFalse(tracker.QualifiesForFastTip);
            Assert.AreEqual(0f, tracker.FastTipBonus, 0.0001f);
        }

        [Test]
        public void Scheduler_Reaching0500_DoesNotEndNightUntilActiveGuestCleared()
        {
            NightConfigSO config = CreateAsset<NightConfigSO>();
            config.nightNumber = 1;
            config.weather = WeatherType.Clear;
            config.realSecondsPerGameHour = 10f; // 70s full shift
            config.trainArrivalHours = new[] { 23.0f, 25.0f };
            config.genericGuestCount = 0;

            CustomerSO storyGuest = MakeCustomer("alina", "Алина", isStory: true, PatienceType.Relaxed);
            config.scheduledStoryCustomers = new List<CustomerSO> { storyGuest };

            var scheduler = new TrainAndQueueScheduler();
            int completedCount = 0;
            scheduler.OnNightCompleted += () => completedCount++;

            scheduler.StartNight(
                config,
                genericPool: Array.Empty<CustomerSO>(),
                availability: new FakeAvailability(new[] { "espresso" }),
                allRecipes: Array.Empty<RecipeSO>(),
                rng: new System.Random(123));

            // Spawn the opening Relaxed story guest (~0.08h = 0.8s).
            scheduler.Tick(2f);
            Assert.IsNotNull(scheduler.ActiveGuest);
            Assert.AreEqual(storyGuest, scheduler.ActiveGuest.Customer);
            Assert.IsTrue(scheduler.ActiveGuest.IsStoryGuest);

            // Advance past 05:00 (29.0h).
            scheduler.Tick(80f);
            Assert.IsTrue(scheduler.Clock.IsShiftTimeOver);
            Assert.AreEqual("05:00", scheduler.Clock.FormattedTime);

            // Active guest must NOT be evicted and night must NOT end yet.
            Assert.IsNotNull(scheduler.ActiveGuest);
            Assert.IsFalse(scheduler.IsNightCompleted);
            Assert.AreEqual(0, completedCount);

            // Completing the active guest now finishes the night.
            scheduler.CompleteCurrentGuest();
            Assert.IsNull(scheduler.ActiveGuest);
            Assert.AreEqual(0, scheduler.WaitingCount);
            Assert.IsTrue(scheduler.IsNightCompleted);
            Assert.AreEqual(1, completedCount);
        }

        [Test]
        public void Scheduler_QueueCapsAtTwoWaitingGuests_AndTriggersTrainEvents()
        {
            NightConfigSO config = CreateAsset<NightConfigSO>();
            config.nightNumber = 2;
            config.weather = WeatherType.Rain;
            config.realSecondsPerGameHour = 4f; // fast shift so guests don't time out during train burst
            config.trainArrivalHours = new[] { 22.5f, 23.5f, 24.5f };
            config.genericGuestCount = 6;

            CustomerSO genericA = MakeCustomer("gen_a", "Пассажир А", isStory: false, PatienceType.Standard);
            CustomerSO genericB = MakeCustomer("gen_b", "Пассажир Б", isStory: false, PatienceType.Standard);
            var genericPool = new List<CustomerSO> { genericA, genericB };

            var scheduler = new TrainAndQueueScheduler();
            var trainsPassed = new List<int>();
            scheduler.OnTrainPassing += idx => trainsPassed.Add(idx);

            scheduler.StartNight(
                config,
                genericPool,
                availability: new FakeAvailability(new[] { "espresso" }),
                allRecipes: Array.Empty<RecipeSO>(),
                rng: new System.Random(77));

            // Step in 0.5s increments across all three train arrival hours (total 12s < 32s Rushed duration).
            for (int step = 0; step < 24; step++)
            {
                scheduler.Tick(0.5f);
                Assert.LessOrEqual(
                    scheduler.WaitingCount,
                    TrainAndQueueScheduler.MaxWaitingQueue,
                    "Waiting queue must never exceed MaxWaitingQueue (2).");
            }

            // All 3 train events must have fired in order: 0, 1, 2.
            CollectionAssert.AreEqual(new[] { 0, 1, 2 }, trainsPassed);
            Assert.IsNotNull(scheduler.ActiveGuest);
            Assert.AreEqual(TrainAndQueueScheduler.MaxWaitingQueue, scheduler.WaitingCount);

            // Serving the active guest promotes a waiting guest and pulls one deferred guest into the waiting slot.
            ActiveGuestTicket firstActive = scheduler.ActiveGuest;
            scheduler.CompleteCurrentGuest();
            Assert.IsNotNull(scheduler.ActiveGuest);
            Assert.AreNotSame(firstActive, scheduler.ActiveGuest);
            Assert.AreEqual(TrainAndQueueScheduler.MaxWaitingQueue, scheduler.WaitingCount);
        }

        [Test]
        public void Scheduler_ActiveGuestTimeout_FiresEventAndPromotesNextWaitingGuest()
        {
            NightConfigSO config = CreateAsset<NightConfigSO>();
            config.nightNumber = 1;
            config.weather = WeatherType.Clear;
            config.realSecondsPerGameHour = 10f;
            config.trainArrivalHours = new[] { 22.3f };
            config.genericGuestCount = 0;

            CustomerSO rushedStory = MakeCustomer("matvey", "Матвей", isStory: true, PatienceType.Rushed);
            CustomerSO relaxedStory = MakeCustomer("ilya", "Илья", isStory: true, PatienceType.Relaxed);
            config.scheduledStoryCustomers = new List<CustomerSO> { rushedStory, relaxedStory };

            var scheduler = new TrainAndQueueScheduler();
            ActiveGuestTicket timedOutTicket = null;
            var arrivedTickets = new List<ActiveGuestTicket>();

            scheduler.OnGuestTimedOut += t => timedOutTicket = t;
            scheduler.OnGuestArrivedAtCounter += t => arrivedTickets.Add(t);

            scheduler.StartNight(
                config,
                genericPool: Array.Empty<CustomerSO>(),
                availability: new FakeAvailability(new[] { "espresso" }),
                allRecipes: Array.Empty<RecipeSO>(),
                rng: new System.Random(10));

            // 4s -> 22.4h: opening guest arrives and train 0 queues second guest.
            scheduler.Tick(1f); // 22.1h -> rushedStory arrives
            scheduler.Tick(3f); // 22.4h -> relaxedStory queued
            Assert.AreEqual(rushedStory, scheduler.ActiveGuest.Customer);
            Assert.AreEqual(1, scheduler.WaitingCount);

            // Drain remaining patience of rushedStory (32s total, 3s elapsed -> tick 30s more).
            scheduler.Tick(30f);

            Assert.IsNotNull(timedOutTicket);
            Assert.AreEqual(rushedStory, timedOutTicket.Customer);
            Assert.IsNotNull(scheduler.ActiveGuest);
            Assert.AreEqual(relaxedStory, scheduler.ActiveGuest.Customer);
            Assert.AreEqual(0, scheduler.WaitingCount);
            Assert.AreEqual(2, arrivedTickets.Count);
        }

        [Test]
        public void OrderGenerator_RainAndSnow_BiasesTowardWarmAndSpicy_AndRespectsUnlockedOnly()
        {
            IngredientSO espresso = MakeIngredient("espresso", "Эспрессо", IngredientCategory.Base, new FlavorProfile(3, 4, 0, 0, 1));
            IngredientSO milk = MakeIngredient("milk", "Молоко", IngredientCategory.Liquid, new FlavorProfile(1, 0, 1, 0, 3));
            IngredientSO cinnamon = MakeIngredient("cinnamon", "Корица", IngredientCategory.AddIn, new FlavorProfile(1, 0, 1, 3, 0));
            IngredientSO caramel = MakeIngredient("caramel", "Карамель", IngredientCategory.AddIn, new FlavorProfile(0, 0, 4, 0, 1));
            IngredientSO matcha = MakeIngredient("green_tea", "Зелёный чай", IngredientCategory.Base, new FlavorProfile(2, 2, 0, 0, 2));

            RecipeSO unlockedSpicedLatte = MakeRecipe("spiced_latte", "Пряный латте", espresso, milk, requiresIce: false, cinnamon);
            RecipeSO unlockedEspresso = MakeRecipe("plain_espresso", "Эспрессо", espresso, requiredLiquid: null, requiresIce: false);
            RecipeSO lockedIcedLatte = MakeRecipe("iced_latte", "Айс-латте", espresso, milk, requiresIce: true);
            RecipeSO lockedCaramelLatte = MakeRecipe("caramel_latte", "Карамельный латте", espresso, milk, requiresIce: false, caramel);
            RecipeSO lockedGreenTea = MakeRecipe("green_tea_cup", "Зелёный чай", matcha, requiredLiquid: null, requiresIce: false);

            var allRecipes = new List<RecipeSO>
            {
                unlockedSpicedLatte,
                unlockedEspresso,
                lockedIcedLatte,
                lockedCaramelLatte,
                lockedGreenTea
            };

            // Only espresso, milk, and cinnamon are unlocked; ice & pastry are locked.
            var availability = new FakeAvailability(
                new[] { "espresso", "milk", "cinnamon" },
                iceUnlocked: false,
                pastryUnlocked: false);

            var generator = new OrderGenerator();
            var rng = new System.Random(2026);

            const int samples = 200;
            int rainMoodTotal = 0;
            int rainWarmSpicyMood = 0;
            int snowMoodTotal = 0;
            int snowWarmSpicyMood = 0;
            int clearMoodTotal = 0;
            int clearWarmSpicyMood = 0;

            for (int i = 0; i < samples; i++)
            {
                OrderSpec rainOrder = generator.GenerateOrder(WeatherType.Rain, PatienceType.Standard, availability, allRecipes, rng);
                AssertOrderRespectsAvailability(rainOrder, availability);
                if (rainOrder.isMoodOrder)
                {
                    rainMoodTotal++;
                    if (rainOrder.moodConstraint.minWarmth >= 4 && rainOrder.moodConstraint.minSpice >= 2)
                    {
                        rainWarmSpicyMood++;
                    }
                }

                OrderSpec snowOrder = generator.GenerateOrder(WeatherType.Snowstorm, PatienceType.Standard, availability, allRecipes, rng);
                AssertOrderRespectsAvailability(snowOrder, availability);
                if (snowOrder.isMoodOrder)
                {
                    snowMoodTotal++;
                    if (snowOrder.moodConstraint.minWarmth >= 4 && snowOrder.moodConstraint.minSpice >= 2)
                    {
                        snowWarmSpicyMood++;
                    }
                }

                OrderSpec clearOrder = generator.GenerateOrder(WeatherType.Clear, PatienceType.Standard, availability, allRecipes, rng);
                AssertOrderRespectsAvailability(clearOrder, availability);
                if (clearOrder.isMoodOrder)
                {
                    clearMoodTotal++;
                    if (clearOrder.moodConstraint.minWarmth >= 4 && clearOrder.moodConstraint.minSpice >= 2)
                    {
                        clearWarmSpicyMood++;
                    }
                }
            }

            Assert.Greater(rainMoodTotal, 30);
            Assert.Greater(snowMoodTotal, 30);
            Assert.Greater(clearMoodTotal, 30);

            double rainRatio = (double)rainWarmSpicyMood / rainMoodTotal;
            double snowRatio = (double)snowWarmSpicyMood / snowMoodTotal;
            double clearRatio = (double)clearWarmSpicyMood / clearMoodTotal;

            Assert.Greater(rainRatio, 0.65, $"Expected strong warm+spicy bias in Rain, got {rainRatio:P1}");
            Assert.Greater(snowRatio, 0.65, $"Expected strong warm+spicy bias in Snowstorm, got {snowRatio:P1}");
            Assert.Greater(rainRatio, clearRatio + 0.30, "Rain should bias warm+spicy mood orders far more than Clear.");
            Assert.Greater(snowRatio, clearRatio + 0.30, "Snowstorm should bias warm+spicy mood orders far more than Clear.");
        }

        [Test]
        public void OrderGenerator_PastryRequest_OnlyGeneratedWhenPastryUnlocked()
        {
            var generator = new OrderGenerator();
            var rng = new System.Random(999);

            var lockedPastry = new FakeAvailability(new[] { "espresso" }, iceUnlocked: false, pastryUnlocked: false);
            var unlockedPastry = new FakeAvailability(new[] { "espresso" }, iceUnlocked: false, pastryUnlocked: true);

            int lockedCount = 0;
            int unlockedCount = 0;
            const int samples = 150;

            for (int i = 0; i < samples; i++)
            {
                if (generator.GenerateOrder(WeatherType.Clear, PatienceType.Standard, lockedPastry, null, rng).wantsPastry)
                {
                    lockedCount++;
                }

                if (generator.GenerateOrder(WeatherType.Clear, PatienceType.Standard, unlockedPastry, null, rng).wantsPastry)
                {
                    unlockedCount++;
                }
            }

            Assert.AreEqual(0, lockedCount, "Pastry must never be requested when pastry is locked.");
            Assert.Greater(unlockedCount, 20, "Pastry should be requested ~30% of the time when unlocked.");
            Assert.Less(unlockedCount, 80, "Pastry rate should stay near ~30%, not always true.");
        }

        [Test]
        public void PatienceTracker_StartForWithMultiplier_ScalesRushedAndStandardButKeepsRelaxedInfinite()
        {
            var tracker = new CustomerPatienceTracker();

            tracker.StartForWithMultiplier(PatienceType.Rushed, 1.5f);
            Assert.AreEqual(CustomerPatienceTracker.DefaultRushedDuration * 1.5f, tracker.TotalSeconds, 0.001f);
            Assert.AreEqual(tracker.TotalSeconds, tracker.RemainingSeconds, 0.001f);

            tracker.StartForWithMultiplier(PatienceType.Standard, 1.25f);
            Assert.AreEqual(CustomerPatienceTracker.DefaultStandardDuration * 1.25f, tracker.TotalSeconds, 0.001f);

            tracker.StartForWithMultiplier(PatienceType.Relaxed, 2.0f);
            Assert.IsFalse(tracker.HasTimer);
            Assert.IsTrue(float.IsPositiveInfinity(tracker.TotalSeconds));
        }

        [Test]
        public void Scheduler_MultiGuestMode_AllowsThreeSimultaneousCounterGuestsFromNight1()
        {
            NightConfigSO config = CreateAsset<NightConfigSO>();
            config.nightNumber = 1;
            config.weather = WeatherType.Rain;
            config.realSecondsPerGameHour = 10f;
            config.trainArrivalHours = new[] { 22.4f, 24.0f, 25.6f, 27.0f };
            config.genericGuestCount = 2;

            CustomerSO storyA = MakeCustomer("matvey", "Матвей", isStory: true, PatienceType.Standard);
            CustomerSO storyB = MakeCustomer("vera", "Вера", isStory: true, PatienceType.Relaxed);
            CustomerSO genA = MakeCustomer("gen_a", "Пассажир А", isStory: false, PatienceType.Standard);
            CustomerSO genB = MakeCustomer("gen_b", "Пассажир Б", isStory: false, PatienceType.Standard);
            config.scheduledStoryCustomers = new List<CustomerSO> { storyA, storyB };

            var scheduler = new TrainAndQueueScheduler();
            var arrivedSlots = new List<int>();
            scheduler.OnGuestArrivedAtSlot += (slotIdx, _) => arrivedSlots.Add(slotIdx);

            scheduler.StartNight(
                config,
                genericPool: new List<CustomerSO> { genA, genB },
                availability: new FakeAvailability(new[] { "espresso" }),
                allRecipes: Array.Empty<RecipeSO>(),
                rng: new System.Random(42),
                maxConcurrentCounterGuests: TrainAndQueueScheduler.MaxConcurrentCounterGuests,
                patienceMultiplier: 1.25f);

            Assert.AreEqual(3, scheduler.CounterCapacity);
            Assert.AreEqual(1.25f, scheduler.PatienceMultiplier, 0.0001f);

            // Step through opening + first train wave (22.0 -> 22.7h = 7s).
            for (int i = 0; i < 14; i++)
            {
                scheduler.Tick(0.5f);
            }

            Assert.AreEqual(3, scheduler.ActiveCounterGuestCount, "Night 1 should support 3 simultaneous counter visitors.");
            Assert.IsNotNull(scheduler.GetSlotGuest(0));
            Assert.IsNotNull(scheduler.GetSlotGuest(1));
            Assert.IsNotNull(scheduler.GetSlotGuest(2));
            CollectionAssert.AreEqual(new[] { 0, 1, 2 }, arrivedSlots);

            // Completing slot 1 frees only slot 1 while slots 0 and 2 remain occupied.
            ActiveGuestTicket slot0 = scheduler.GetSlotGuest(0);
            ActiveGuestTicket slot2 = scheduler.GetSlotGuest(2);
            scheduler.CompleteGuestInSlot(1);

            Assert.AreSame(slot0, scheduler.GetSlotGuest(0));
            Assert.IsNull(scheduler.GetSlotGuest(1));
            Assert.AreSame(slot2, scheduler.GetSlotGuest(2));
            Assert.AreEqual(2, scheduler.ActiveCounterGuestCount);
        }

        [Test]
        public void Scheduler_MultiGuestMode_AppliesPatienceMultiplier_AndSlotTimeoutKeepsOtherSlotsActive()
        {
            NightConfigSO config = CreateAsset<NightConfigSO>();
            config.nightNumber = 2;
            config.weather = WeatherType.Clear;
            config.realSecondsPerGameHour = 10f;
            config.trainArrivalHours = new[] { 22.3f };
            config.genericGuestCount = 0;

            CustomerSO rushedGuest = MakeCustomer("matvey", "Матвей", isStory: true, PatienceType.Rushed);
            CustomerSO relaxedGuest = MakeCustomer("vera", "Вера", isStory: true, PatienceType.Relaxed);
            config.scheduledStoryCustomers = new List<CustomerSO> { rushedGuest, relaxedGuest };

            var scheduler = new TrainAndQueueScheduler();
            int timedOutSlot = -1;
            ActiveGuestTicket timedOutTicket = null;
            scheduler.OnGuestTimedOutAtSlot += (slot, ticket) =>
            {
                timedOutSlot = slot;
                timedOutTicket = ticket;
            };

            // +50% patience multiplier -> Rushed duration becomes 32 * 1.5 = 48s.
            scheduler.StartNight(
                config,
                genericPool: Array.Empty<CustomerSO>(),
                availability: new FakeAvailability(new[] { "espresso" }),
                allRecipes: Array.Empty<RecipeSO>(),
                rng: new System.Random(55),
                maxConcurrentCounterGuests: 3,
                patienceMultiplier: 1.5f);

            scheduler.Tick(1f); // 22.1h -> rushedGuest in slot 0
            scheduler.Tick(3f); // 22.4h -> relaxedGuest in slot 1

            Assert.AreEqual(2, scheduler.ActiveCounterGuestCount);
            Assert.AreEqual(48f, scheduler.GetSlotPatience(0).TotalSeconds, 0.001f);

            // At 35s total elapsed (past base 32s, below boosted 48s), rushedGuest is still waiting!
            scheduler.Tick(32f);
            Assert.IsNull(timedOutTicket, "Patience bonus must extend guest timer beyond base 32s.");
            Assert.AreEqual(2, scheduler.ActiveCounterGuestCount);

            // Advance past 48s -> slot 0 times out cleanly while slot 1 (Relaxed) stays active.
            scheduler.Tick(15f);
            Assert.AreEqual(0, timedOutSlot);
            Assert.AreEqual(rushedGuest, timedOutTicket.Customer);
            Assert.IsNull(scheduler.GetSlotGuest(0));
            Assert.AreEqual(relaxedGuest, scheduler.GetSlotGuest(1).Customer);
            Assert.AreEqual(1, scheduler.ActiveCounterGuestCount);
        }

        [Test]
        public void Scheduler_MultiGuestMode_TryPromoteNextToSlot_PromotesQueuedGuestWithCustomMultiplier()
        {
            NightConfigSO config = CreateAsset<NightConfigSO>();
            config.nightNumber = 3;
            config.weather = WeatherType.Clear;
            config.realSecondsPerGameHour = 4f;
            config.trainArrivalHours = new[] { 22.4f, 23.0f };
            config.genericGuestCount = 5;

            CustomerSO genA = MakeCustomer("gen_a", "Пассажир А", isStory: false, PatienceType.Standard);
            CustomerSO genB = MakeCustomer("gen_b", "Пассажир Б", isStory: false, PatienceType.Standard);

            var scheduler = new TrainAndQueueScheduler();
            scheduler.StartNight(
                config,
                genericPool: new List<CustomerSO> { genA, genB },
                availability: new FakeAvailability(new[] { "espresso" }),
                allRecipes: Array.Empty<RecipeSO>(),
                rng: new System.Random(99),
                maxConcurrentCounterGuests: 3,
                patienceMultiplier: 1.0f);

            // Advance so 3 counter slots fill and remaining guests enter waiting queue.
            for (int i = 0; i < 12; i++)
            {
                scheduler.Tick(0.5f);
            }

            Assert.AreEqual(3, scheduler.ActiveCounterGuestCount);
            Assert.Greater(scheduler.WaitingCount, 0);

            // Pause clock, clear slot 2, then manually promote next queued guest with 1.4x multiplier.
            scheduler.Clock.PushPause("test_pause");
            scheduler.CompleteGuestInSlot(2);
            Assert.IsNull(scheduler.GetSlotGuest(2));

            bool promoted = scheduler.TryPromoteNextToSlot(out ActiveGuestTicket promotedTicket, patienceMultiplier: 1.4f);
            Assert.IsTrue(promoted);
            Assert.IsNotNull(promotedTicket);
            Assert.AreEqual(2, promotedTicket.SlotIndex);
            Assert.AreSame(promotedTicket, scheduler.GetSlotGuest(2));

            if (promotedTicket.Patience != PatienceType.Relaxed)
            {
                float expected = CustomerPatienceTracker.GetDefaultDuration(promotedTicket.Patience) * 1.4f;
                Assert.AreEqual(expected, promotedTicket.PatienceTracker.TotalSeconds, 0.01f);
            }
        }

        private static void AssertOrderRespectsAvailability(OrderSpec order, IIngredientAvailability availability)
        {
            Assert.IsNotNull(order);
            Assert.IsFalse(string.IsNullOrWhiteSpace(order.displayPrompt));
            Assert.IsFalse(string.IsNullOrWhiteSpace(order.hintSummary));
            Assert.IsFalse(order.wantsPastry, "Pastry is locked in this test.");

            if (!order.isMoodOrder)
            {
                Assert.IsNotNull(order.targetRecipe);
                Assert.IsTrue(
                    OrderGenerator.IsRecipeUnlocked(order.targetRecipe, availability),
                    $"Direct recipe order '{order.targetRecipe.id}' uses locked ingredients or ice.");
            }
            else
            {
                Assert.Greater(order.moodConstraint.maxWarmth, 0, "Iced mood orders must not appear while ice is locked.");
            }
        }
    }
}
