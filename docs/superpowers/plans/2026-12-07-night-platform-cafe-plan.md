# «Ночной перрон» (Night Platform Cafe) — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or parallel git worktree agents (`dispatching-parallel-agents`) to implement independent branches concurrently. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Build a complete, cross-platform (Windows + Mobile Landscape) Unity 6 (`6000.0.58f2`, 2D URP) cozy night train-station coffee shop simulator («Ночной перрон») with tactile drink crafting, individual customer patience archetypes, 12-night story arcs + Endless Mode, 2D URP night lighting, generated 2D illustrations, and JSON saves.

**Architecture:** Clean data-driven `ScriptableObject` foundation (`NightPlatform.Runtime`) separated into four conflict-free domain modules (`Crafting`, `Shift`, `Economy/Dialogue/Core`, `UI/Atmosphere/Editor`) so four parallel git branches can build and test independently off the same `main` foundation, then merge cleanly into `main` for Unity 6 EditMode test verification and playable scene assembly.

**Tech Stack:** Unity 6 (`6000.0.58f2`), Universal Render Pipeline 2D (2D URP), Unity New Input System (Pointer click/tap/hold), TextMeshPro / uGUI with `SafeAreaFitter`, Unity Test Framework (NUnit EditMode), JSON persistence (`Application.persistentDataPath`).

**Spec:** `docs/superpowers/specs/2026-12-07-night-platform-cafe-design.md`

---

## Global Constraints

- **Unity version:** `6000.0.58f2` (Unity 6 LTS), template `com.unity.template.2d-cross-platform-5.1.0` (2D URP).
- **Platforms & Orientation:** Windows PC + Mobile (Android/iOS), **Landscape only**, reference `1920x1080`, `CanvasScaler` `Scale With Screen Size` (`Expand`), background framing extended to `21:9`, interactive HUD strictly inside `SafeArea`.
- **Input:** Unity New Input System unified pointer actions (click/tap + hold + optional drag); zero hover-only mechanics; zero required keyboard shortcuts; touch targets `>= 110px` at 1080p reference (`>= 48dp`).
- **Cozy Anti-Fail Rule:** Never show a Game Over screen. Timed-out `Rushed`/`Standard` guests politely leave to catch their train (missed order, `-0.10 ★`). `Relaxed` guests have infinite patience and no patience bar.
- **Pause Rule:** Shift clock and all customer patience timers MUST pause automatically during dialogue, Recipe Book overlay, Shop overlay, and Pause menu (nested pause stack).
- **Language:** Primary UI and narrative copy in **Russian**, stored in `ScriptableObject` assets for future localization.
- **Art & Audio Pipeline:** Stylized placeholders in early wiring, replaced by cohesive generated 2D lo-fi illustrations in `Assets/_Project/Art/Generated/` and free/CC0 audio in `Assets/_Project/Audio/`.
- **Persistence:** Local versioned JSON (`saveVersion = 1`) in `Application.persistentDataPath/night_platform_save.json` with atomic write and corruption recovery.

---

## Review Focus

1. **Plain Espresso & Iced Milk Drinks:** Serving a base with `liquid == null` (plain Espresso / black Filter) AND serving a drink with `liquid != null && hasIce == true` (Iced Latte / Iced Raf) must both evaluate cleanly without null-reference crashes or contradictory warmth (`Warmth` must drop to `0` when iced). -> *Pinned by tests in Task 1.*
2. **Nested Pause Stack on Clock & Patience:** Opening Recipe Book while dialogue is active, then closing Recipe Book, must NOT prematurely resume the shift clock or customer patience timer while dialogue is still open. -> *Pinned by tests in Task 2.*
3. **Mood Order Prohibitions:** If a guest explicitly asks for «без сахара / не сладкое» (`maxSweetness = 1`), serving a drink with `Sweetness >= 3` must NEVER score `Good` even if all other flavor axes match (must fall to `Mismatch`). -> *Pinned by tests in Task 1.*
4. **Story-Only Item Leakage into Shop:** `UpgradeSO` items marked `isStoryOnly == true` (station cat, Ilya's vinyl) must never appear in shop listings or be purchasable with coins, and can only be granted via `StoryProgressionService`. -> *Pinned by tests in Task 3.*
5. **Corrupt / Empty Save File Recovery & 05:00 Drain:** A truncated/malformed JSON save file must fall back cleanly to fresh defaults without throwing unhandled exceptions, and reaching `05:00` must stop new spawns without booting the guest currently at the counter. -> *Pinned by tests in Task 2 & Task 3.*

---

## Parallel Branch Map

```text
main (Task 0: Unity 6 2D URP Foundation + Shared Data Contracts)
  ├── feat/crafting-engine      (Task 1: CupState, DrinkEvaluator, BrewMiniGame + Tests)
  ├── feat/shift-and-patience   (Task 2: ShiftClock, Patience, TrainQueue, OrderGenerator + Tests)
  ├── feat/economy-save-dialogue(Task 3: Wallet, Reputation, Shop, Recipes, Story, Save + Tests)
  ├── feat/ui-scene-and-editor  (Task 4: SafeArea, Views, Atmosphere 2D URP, Content & Scene Builder)
  └── feat/art-assets           (Task 5: Cohesive Generated 2D Illustrations for Window, Counter, Cast, Cat)
        │
        ▼ (Merge all branches → main)
  Task 6: Integration Glue, Unity 6 Compilation, EditMode Test Suite, Scene Generation & Verification
```

---

## Tasks

### Task 0: Unity 6 Foundation & Shared Data Contracts (on `main`)

**Files:**
- Create: Unity 6 2D URP project files (`Assets/`, `Packages/manifest.json`, `ProjectSettings/`) from `com.unity.template.2d-cross-platform-5.1.0.tgz`
- Create: `Assets/_Project/Scripts/NightPlatform.Runtime.asmdef`
- Create: `Assets/_Project/Scripts/Editor/NightPlatform.Editor.asmdef`
- Create: `Assets/_Project/Tests/EditMode/NightPlatform.Tests.EditMode.asmdef`
- Create: `Assets/_Project/Scripts/Data/Enums.cs`
- Create: `Assets/_Project/Scripts/Data/FlavorProfile.cs`
- Create: `Assets/_Project/Scripts/Data/IngredientSO.cs`
- Create: `Assets/_Project/Scripts/Data/RecipeSO.cs`
- Create: `Assets/_Project/Scripts/Data/OrderSpec.cs`
- Create: `Assets/_Project/Scripts/Data/UpgradeSO.cs`
- Create: `Assets/_Project/Scripts/Data/CustomerSO.cs`
- Create: `Assets/_Project/Scripts/Data/NightConfigSO.cs`
- Create: `Assets/_Project/Scripts/Data/IIngredientAvailability.cs`

**Interfaces:**
- Produces:
  - Namespace `NightPlatform.Data`
  - Enums: `IngredientCategory { Base, Liquid, AddIn, Pastry }`, `PatienceType { Rushed, Standard, Relaxed }`, `WeatherType { Clear, Rain, Fog, Snowstorm }`, `SatisfactionTier { Mismatch, Good, Ideal }`, `UpgradeType { Ingredient, Equipment, Decor, Music }`, `CustomerMood { Neutral, Tired, Happy, Thoughtful }`, `NightEventType { None, DelayedExpress, RushHour, QuietSnowfall }`
  - `struct FlavorProfile` with `int Warmth, Energy, Sweetness, Spice, Smoothness` (each clamped `0..5`), static `Zero`, operator `+`, `Clamped()`, `WithIceApplied()` (sets `Warmth = 0`), `ManhattanDistance(FlavorProfile other)`
  - `ScriptableObject` models: `IngredientSO`, `RecipeSO`, `UpgradeSO`, `CustomerSO` (with `CustomerDialogueStage` struct), `NightConfigSO`
  - `class OrderSpec` (supports direct `RecipeSO targetRecipe` OR mood `FlavorConstraint` min/max bounds + `bool wantsPastry` + `string displayPrompt` + `string hintSummary`)
  - `interface IIngredientAvailability { bool IsUnlocked(string ingredientId); bool IsIceUnlocked { get; } bool IsPastryUnlocked { get; } }`

- [ ] **Step 1:** Extract Unity 6 `com.unity.template.2d-cross-platform-5.1.0.tgz` into repo root and verify `Packages/manifest.json` includes `com.unity.render-pipelines.universal`, `com.unity.inputsystem`, `com.unity.textmeshpro` / `com.unity.ugui`, and `com.unity.test-framework`.
- [ ] **Step 2:** Create the three `.asmdef` files (`NightPlatform.Runtime`, `NightPlatform.Editor`, `NightPlatform.Tests.EditMode` referencing `nunit.framework.dll` and `UnityEngine.TestRunner` / `UnityEditor.TestRunner`).
- [ ] **Step 3:** Implement all shared data contracts in `Assets/_Project/Scripts/Data/`.
- [ ] **Step 4:** Commit foundation to `main` and push to `origin/main` so all parallel branches fork cleanly from it.

---

### Task 1: Crafting Engine & Drink Evaluation (`feat/crafting-engine`)

**Files:**
- Create: `Assets/_Project/Scripts/Crafting/CupState.cs`
- Create: `Assets/_Project/Scripts/Crafting/DrinkEvaluator.cs`
- Create: `Assets/_Project/Scripts/Crafting/BrewMiniGameModel.cs`
- Test: `Assets/_Project/Tests/EditMode/Crafting/CraftingTests.cs`

**Interfaces:**
- Consumes: `NightPlatform.Data` (`FlavorProfile`, `IngredientSO`, `RecipeSO`, `OrderSpec`, `SatisfactionTier`, `IngredientCategory`)
- Produces:
  - Namespace `NightPlatform.Crafting`
  - `class CupState`: `IngredientSO Base { get; }`, `IngredientSO Liquid { get; }`, `bool HasIce { get; }`, `IReadOnlyList<IngredientSO> AddIns { get; }`, `IngredientSO Pastry { get; }`, `bool IsPerfectBrew { get; }`, `bool IsPerfectFoam { get; }`, `bool CanServe { get; }` (`Base != null`), `bool TryAddIngredient(IngredientSO item)`, `void ToggleIce(bool enabled)`, `void SetBrewQuality(bool perfectBrew)`, `void SetFoamQuality(bool perfectFoam)`, `void Clear()`, `FlavorProfile ComputeFlavorProfile()`
  - `struct DrinkEvaluationResult`: `SatisfactionTier Tier`, `RecipeSO MatchedRecipe`, `int BasePrice`, `float TipMultiplier`, `bool PastryMatched`, `FlavorProfile ActualFlavor`
  - `class DrinkEvaluator`: `DrinkEvaluationResult Evaluate(CupState cup, OrderSpec order, IReadOnlyList<RecipeSO> allRecipes)`, `RecipeSO FindExactRecipe(CupState cup, IReadOnlyList<RecipeSO> allRecipes)`
  - `class BrewMiniGameModel`: `float Progress { get; }`, `bool IsHolding { get; }`, `float SweetSpotMin { get; }`, `float SweetSpotMax { get; }`, `void BeginHold(bool simplifiedMode, float sweetSpotBonusWidth)`, `void Tick(float deltaTime)`, `bool ReleaseHold()` (returns `true` if perfect; never fails/ruins cup)

- [ ] **Step 1:** Write failing EditMode NUnit tests in `CraftingTests.cs` covering:
  - `PlainEspresso_WithoutLiquid_CanServeAndMatchesEspressoRecipe`
  - `IcedLatte_WithMilkAndIce_SetsWarmthToZeroAndMatchesRecipe`
  - `AddIns_EnforcesMaxTwoUniqueSlots_AndClearResetsEverything`
  - `MoodOrder_AllConstraintsMet_ReturnsIdeal`
  - `MoodOrder_ViolatingMaxSweetnessProhibition_ReturnsMismatchEvenIfOtherAxesMatch`
  - `BrewMiniGame_SimplifiedMode_AlwaysReturnsPerfect` and `BrewMiniGame_NormalMode_SweetSpotReleaseReturnsPerfect`
- [ ] **Step 2:** Implement `CupState.cs`, `DrinkEvaluator.cs`, and `BrewMiniGameModel.cs`.
- [ ] **Step 3:** Commit on branch `feat/crafting-engine` and push to `origin/feat/crafting-engine`.

---

### Task 2: Night Shift, Patience Archetypes, Train Queue & Order Generator (`feat/shift-and-patience`)

**Files:**
- Create: `Assets/_Project/Scripts/Shift/ShiftClock.cs`
- Create: `Assets/_Project/Scripts/Shift/CustomerPatienceTracker.cs`
- Create: `Assets/_Project/Scripts/Shift/TrainAndQueueScheduler.cs`
- Create: `Assets/_Project/Scripts/Shift/OrderGenerator.cs`
- Test: `Assets/_Project/Tests/EditMode/Shift/ShiftTests.cs`

**Interfaces:**
- Consumes: `NightPlatform.Data` (`PatienceType`, `WeatherType`, `NightConfigSO`, `CustomerSO`, `RecipeSO`, `OrderSpec`, `IIngredientAvailability`)
- Produces:
  - Namespace `NightPlatform.Shift`
  - `class ShiftClock`: `float CurrentHour { get; }` (`22.0f` to `29.0f` representing `22:00`..`05:00`), `bool IsShiftEnded { get; }`, `bool IsPaused { get; }`, `string FormattedTime { get; }`, `void PushPause(string reason)`, `void PopPause(string reason)`, `void Tick(float deltaTime)`, `event Action OnShiftTimeReachedEnd`
  - `class CustomerPatienceTracker`: `PatienceType Type { get; }`, `bool HasTimer { get; }` (`false` for `Relaxed`), `float RemainingNormalized { get; }`, `bool IsTimedOut { get; }`, `bool QualifiesForFastTip { get; }` (`RemainingNormalized >= 0.5f`), `float FastTipBonus { get; }` (`0.35f` Rushed, `0.15f` Standard, `0f` Relaxed), `void StartFor(PatienceType type, float durationOverride = -1f)`, `void Tick(float deltaTime, bool isPaused)`, `event Action OnPatienceExpired`
  - `class TrainAndQueueScheduler`: `int WaitingCount { get; }` (capped at `2`), `bool HasActiveGuest { get; }`, `ActiveGuestTicket ActiveGuest { get; }`, `bool IsShiftFullyCleared { get; }`, `void StartNight(NightConfigSO config, IReadOnlyList<CustomerSO> genericPool)`, `void Tick(float deltaTime)`, `void CompleteCurrentGuest()`, `event Action<int> OnTrainPassing`, `event Action<ActiveGuestTicket> OnGuestArrivedAtCounter`, `event Action<ActiveGuestTicket> OnGuestTimedOut`, `event Action OnNightCompleted`
  - `class OrderGenerator`: `OrderSpec GenerateOrder(WeatherType weather, PatienceType patience, IIngredientAvailability availability, IReadOnlyList<RecipeSO> allRecipes, Random rng)`

- [ ] **Step 1:** Write failing EditMode NUnit tests in `ShiftTests.cs` covering:
  - `ShiftClock_NestedPauseStack_StaysPausedUntilAllReasonsPopped`
  - `PatienceTracker_RelaxedGuest_NeverTimesOutAndHasNoTimer`
  - `PatienceTracker_RushedGuest_ExpiresAfterDurationAndAwards35PercentFastTip`
  - `Scheduler_Reaching0500_DoesNotEndNightUntilActiveGuestCleared`
  - `Scheduler_QueueCapsAtTwoWaitingGuests_AndTriggersTrainEvents`
  - `OrderGenerator_RainAndSnow_BiasesTowardWarmAndSpicy_AndRespectsUnlockedOnly`
- [ ] **Step 2:** Implement `ShiftClock.cs`, `CustomerPatienceTracker.cs`, `TrainAndQueueScheduler.cs`, and `OrderGenerator.cs`.
- [ ] **Step 3:** Commit on branch `feat/shift-and-patience` and push to `origin/feat/shift-and-patience`.

---

### Task 3: Economy, Reputation, Shop, Recipes, Story & Save System (`feat/economy-save-dialogue`)

**Files:**
- Create: `Assets/_Project/Scripts/Economy/WalletService.cs`
- Create: `Assets/_Project/Scripts/Economy/ReputationService.cs`
- Create: `Assets/_Project/Scripts/Economy/ShopService.cs`
- Create: `Assets/_Project/Scripts/Economy/RecipeBookService.cs`
- Create: `Assets/_Project/Scripts/Dialogue/StoryProgressionService.cs`
- Create: `Assets/_Project/Scripts/Core/SaveData.cs`
- Create: `Assets/_Project/Scripts/Core/SaveSystem.cs`
- Test: `Assets/_Project/Tests/EditMode/Economy/EconomyAndSaveTests.cs`

**Interfaces:**
- Consumes: `NightPlatform.Data` (`IngredientSO`, `RecipeSO`, `UpgradeSO`, `CustomerSO`, `SatisfactionTier`, `UpgradeType`, `IIngredientAvailability`)
- Produces:
  - Namespace `NightPlatform.Economy`: `WalletService`, `ReputationService` (`Stars` `1.0f..5.0f`, start `4.0f`, `ApplyServeResult(SatisfactionTier)`, `ApplyMissedGuest()`, `GetPassiveTipBonus()` -> `0f..0.25f`), `ShopService : IIngredientAvailability` (`GetPurchasableUpgrades()` excluding `isStoryOnly`, `TryPurchase(UpgradeSO)`, `GrantStoryReward(string rewardId)`, `GetTotalDecorTipBonus()`, `GetBrewSweetSpotBonus()`), `RecipeBookService` (`TryDiscover(RecipeSO)` returning `bool isNew`)
  - Namespace `NightPlatform.Dialogue`: `StoryProgressionService` (`GetStage(string customerId)`, `GetCurrentDialogue(CustomerSO)`, `GetReactionLine(CustomerSO, SatisfactionTier)`, `AdvanceStage(CustomerSO)` returning optional `string grantedRewardId`)
  - Namespace `NightPlatform.Core`: `SaveData` (`saveVersion = 1`, night, money, reputation, unlocked IDs, story rewards, discovered recipes, character stages, vinyl, settings) & `SaveSystem` (`Save(SaveData, string path)`, `LoadOrDefault(string path)`)

- [ ] **Step 1:** Write failing EditMode NUnit tests in `EconomyAndSaveTests.cs` covering:
  - `Reputation_DeltasAndBounds_ClampBetween1And5_AndComputeLinearTipBonus`
  - `ShopService_ExcludesStoryOnlyUpgrades_AndUnlocksPermanentIngredients`
  - `StoryProgression_GrantsCatOnVeraStage_AndVinylOnIlyaStage_Once`
  - `RecipeBook_FirstDiscoveryAwardsBonus_SecondIsIdempotent`
  - `SaveSystem_RoundTripPreservesAllFields_AndCorruptJsonFallsBackToDefaults`
- [ ] **Step 2:** Implement all Economy, Dialogue, and Core Save services.
- [ ] **Step 3:** Commit on branch `feat/economy-save-dialogue` and push to `origin/feat/economy-save-dialogue`.

---

### Task 4: Responsive UI, Atmosphere (2D URP), Gameplay Controller & Content/Scene Builder (`feat/ui-scene-and-editor`)

**Files:**
- Create: `Assets/_Project/Scripts/UI/SafeAreaFitter.cs`
- Create: `Assets/_Project/Scripts/UI/HUDView.cs`
- Create: `Assets/_Project/Scripts/UI/CraftStationView.cs`
- Create: `Assets/_Project/Scripts/UI/CustomerCounterView.cs`
- Create: `Assets/_Project/Scripts/UI/ShopOverlayView.cs`
- Create: `Assets/_Project/Scripts/UI/RecipeBookOverlayView.cs`
- Create: `Assets/_Project/Scripts/UI/DawnSummaryView.cs`
- Create: `Assets/_Project/Scripts/UI/MainMenuController.cs`
- Create: `Assets/_Project/Scripts/Atmosphere/NightAtmosphereView.cs`
- Create: `Assets/_Project/Scripts/Atmosphere/AudioAtmosphereController.cs`
- Create: `Assets/_Project/Scripts/Core/CafeGameController.cs`
- Create: `Assets/_Project/Scripts/Editor/NightPlatformContentGenerator.cs`

**Interfaces:**
- Consumes: `NightPlatform.Data`, `NightPlatform.Crafting`, `NightPlatform.Shift`, `NightPlatform.Economy`, `NightPlatform.Dialogue`, `NightPlatform.Core` (wired cleanly via exact signatures in Tasks 0–3; Editor builder creates all assets and wires `Cafe.unity` & `MainMenu.unity`)
- Produces:
  - Playable `CafeGameController` orchestrating the complete game loop (Prep -> Night Shift -> Dialogue -> Crafting & Brew Mini-game -> Serving -> Dawn Summary -> Shop -> Save -> Endless Mode after Night 12)
  - `SafeAreaFitter` for mobile notches + 16:9..21:9 Landscape
  - `NightAtmosphereView` with 2D URP `Light2D` warm lamps, sweeping train headlight, rain/snow particle systems, visible decor toggles, and pettable station cat button
  - `NightPlatformContentGenerator` (`[MenuItem("NightPlatform/Generate All Content & Scenes")]` + `-executeMethod NightPlatform.Editor.NightPlatformContentGenerator.BuildAllFromBatchMode`) creating: 16 `IngredientSO`, 26 `RecipeSO`, 6 recurring `CustomerSO` + 6 generic passengers, 12 curated `NightConfigSO`, all `UpgradeSO`, `MainMenu.unity`, and `Cafe.unity`.

- [ ] **Step 1:** Implement `SafeAreaFitter`, all UI Views, `NightAtmosphereView`, `AudioAtmosphereController`, and `CafeGameController`.
- [ ] **Step 2:** Implement `NightPlatformContentGenerator` editor tool to generate all Russian ScriptableObject content and wire `MainMenu.unity` & `Cafe.unity` with generated sprites (falling back gracefully to clean stylized sprites if an art file isn't present yet).
- [ ] **Step 3:** Commit on branch `feat/ui-scene-and-editor` and push to `origin/feat/ui-scene-and-editor`.

---

### Task 5: Cohesive 2D Lo-Fi Art Assets (`feat/art-assets`)

**Files:**
- Create: `Assets/_Project/Art/Generated/bg_night_station.png` (wide 21:9 panoramic rainy night train platform window)
- Create: `Assets/_Project/Art/Generated/counter_barista.png` (warm wooden night coffee counter & espresso bar)
- Create: `Assets/_Project/Art/Generated/cat_windowsill.png` (cozy curled ginger station cat on windowsill)
- Create: `Assets/_Project/Art/Generated/char_matvey.png` (train driver portrait)
- Create: `Assets/_Project/Art/Generated/char_alina.png` (architecture student portrait)
- Create: `Assets/_Project/Art/Generated/char_vera.png` (station master portrait)

- [ ] **Step 1:** Generate cohesive warm lo-fi 2D illustrated artwork using `image-generator` with consistent palette (deep night indigo outside, amber lantern glow inside).
- [ ] **Step 2:** Commit art assets on `feat/art-assets` and push to `origin/feat/art-assets`.

---

### Task 6: Merge All Parallel Branches, Generate Content/Scenes & Verify in Unity 6 (on `main`)

- [ ] **Step 1:** Merge `feat/crafting-engine`, `feat/shift-and-patience`, `feat/economy-save-dialogue`, `feat/ui-scene-and-editor`, and `feat/art-assets` into `main` (zero conflicts expected by design).
- [ ] **Step 2:** Run Unity 6 (`6000.0.58f2`) in batchmode to compile all scripts and execute `NightPlatformContentGenerator.BuildAllFromBatchMode` to create all ScriptableObjects, `MainMenu.unity`, and `Cafe.unity`.
- [ ] **Step 3:** Run Unity 6 EditMode NUnit test suite (`-runTests -testPlatform EditMode`) and verify 100% pass rate.
- [ ] **Step 4:** Commit generated assets/scenes and push updated `main` to `origin/main`.
