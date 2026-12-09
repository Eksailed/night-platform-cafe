using System;
using System.Collections.Generic;
using NightPlatform.Atmosphere;
using NightPlatform.Crafting;
using NightPlatform.Data;
using NightPlatform.Dialogue;
using NightPlatform.Economy;
using NightPlatform.Shift;
using NightPlatform.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace NightPlatform.Core
{
    public class CafeGameController : MonoBehaviour
    {
        private enum GamePhase
        {
            EveningPrep,
            ShiftRunning,
            DawnSummary
        }

        private enum DialoguePhase
        {
            None,
            Intro,
            Reaction,
            Timeout
        }

        [Header("Content Catalogs")]
        [SerializeField] private List<IngredientSO> allIngredients = new List<IngredientSO>();
        [SerializeField] private List<RecipeSO> allRecipes = new List<RecipeSO>();
        [SerializeField] private List<CustomerSO> storyCustomers = new List<CustomerSO>();
        [SerializeField] private List<CustomerSO> genericCustomers = new List<CustomerSO>();
        [SerializeField] private List<UpgradeSO> allUpgrades = new List<UpgradeSO>();
        [SerializeField] private List<NightConfigSO> curatedNights = new List<NightConfigSO>();

        [Header("Views & Atmosphere")]
        [SerializeField] private HUDView hudView;
        [SerializeField] private CustomerCounterView customerCounterView;
        [SerializeField] private CraftStationView craftStationView;
        [SerializeField] private ShopOverlayView shopOverlayView;
        [SerializeField] private RecipeBookOverlayView recipeBookOverlayView;
        [SerializeField] private DawnSummaryView dawnSummaryView;
        [SerializeField] private NightAtmosphereView atmosphereView;
        [SerializeField] private AudioAtmosphereController audioController;
        [SerializeField] private FloatingFeedbackView floatingFeedbackView;
        [SerializeField] private FirstNightTutorialOverlay tutorialOverlay;

        [Header("Pause Menu Overlay")]
        [SerializeField] private GameObject pauseOverlayRoot;
        [SerializeField] private Button resumeButton;
        [SerializeField] private Button mainMenuButton;
        [SerializeField] private Toggle pauseSimplifiedBrewToggle;
        [SerializeField] private string mainMenuSceneName = "MainMenu";

        // Domain Services
        private CupState _cup;
        private DrinkEvaluator _drinkEvaluator;
        private BrewMiniGameModel _brewMiniGame;
        private TrainAndQueueScheduler _scheduler;
        private WalletService _wallet;
        private ReputationService _reputation;
        private ShopService _shopService;
        private RecipeBookService _recipeBook;
        private StoryProgressionService _storyService;
        private SaveData _saveData;

        // Session State
        private GamePhase _phase = GamePhase.EveningPrep;
        private DialoguePhase _dialoguePhase = DialoguePhase.None;
        private NightConfigSO _currentNightConfig;
        private NightConfigSO _runtimeEndlessConfig;
        private ActiveGuestTicket _currentTicket;
        private OrderSpec _currentOrder;
        private readonly List<string> _dialogueQueue = new List<string>();
        private int _dialogueIndex;
        private bool _suppressPauseToggleCallback;
        private System.Random _fallbackRng;

        // Per-Night Summary Stats
        private int _nightGuestsServed;
        private int _nightGuestsMissed;
        private int _nightRevenueCoins;
        private int _nightTipsCoins;
        private int _nightDiscoveryBonusCoins;
        private readonly List<string> _nightNewRecipes = new List<string>();
        private readonly List<string> _nightStoryNotes = new List<string>();

        private const string PausePrep = "prep";
        private const string PauseDialogue = "dialogue";
        private const string PauseRecipeBook = "recipe_book";
        private const string PauseShop = "shop";
        private const string PauseMenu = "pause_menu";
        private const string PauseDawn = "dawn";

        private void Awake()
        {
            _cup = new CupState();
            _drinkEvaluator = new DrinkEvaluator();
            _brewMiniGame = new BrewMiniGameModel();
            _scheduler = new TrainAndQueueScheduler();
            _wallet = new WalletService();
            _reputation = new ReputationService();
            _shopService = new ShopService(_wallet, allIngredients, allUpgrades);
            _recipeBook = new RecipeBookService();
            _storyService = new StoryProgressionService();
            _fallbackRng = new System.Random();

            WireUiEvents();
            WireServiceEvents();
        }

        private void Start()
        {
            LoadSaveState();
            BeginEveningPrep();
        }

        private void Update()
        {
            if (_phase != GamePhase.ShiftRunning)
                return;

            float dt = Time.deltaTime;
            _scheduler.Tick(dt);

            if (_brewMiniGame.IsHolding)
            {
                _brewMiniGame.Tick(dt);
                if (craftStationView != null)
                    craftStationView.UpdateBrewBar(_brewMiniGame, IsSimplifiedBrewing(), _cup.Base != null);
            }

            RefreshLiveShiftHud();
        }

        private void OnDestroy()
        {
            if (_runtimeEndlessConfig != null)
                Destroy(_runtimeEndlessConfig);
        }

        private void WireUiEvents()
        {
            if (hudView != null)
            {
                hudView.OnRecipeBookClicked += HandleOpenRecipeBook;
                hudView.OnShopClicked += HandleOpenShopDuringShift;
                hudView.OnPauseClicked += HandleOpenPauseMenu;
            }

            if (customerCounterView != null)
                customerCounterView.OnDialogueAdvanceClicked += HandleAdvanceDialogue;

            if (craftStationView != null)
            {
                craftStationView.OnIngredientClicked += HandleIngredientClicked;
                craftStationView.OnIceToggled += HandleIceToggled;
                craftStationView.OnBrewHoldStarted += HandleBrewHoldStarted;
                craftStationView.OnBrewHoldReleased += HandleBrewHoldReleased;
                craftStationView.OnDumpClicked += HandleDumpCup;
                craftStationView.OnServeClicked += HandleServeCup;
            }

            if (shopOverlayView != null)
            {
                shopOverlayView.OnPurchaseRequested += HandlePurchaseUpgrade;
                shopOverlayView.OnStartShiftClicked += HandleStartShiftFromPrep;
                shopOverlayView.OnCloseClicked += HandleCloseShopOverlay;
                shopOverlayView.OnSimplifiedBrewToggled += HandleSimplifiedBrewChanged;
            }

            if (recipeBookOverlayView != null)
                recipeBookOverlayView.OnCloseClicked += HandleCloseRecipeBook;

            if (dawnSummaryView != null)
                dawnSummaryView.OnContinueClicked += HandleContinueAfterDawn;

            if (atmosphereView != null)
                atmosphereView.OnCatPetted += HandleCatPetted;

            if (resumeButton != null)
                resumeButton.onClick.AddListener(HandleClosePauseMenu);
            if (mainMenuButton != null)
                mainMenuButton.onClick.AddListener(HandleReturnToMainMenu);
            if (pauseSimplifiedBrewToggle != null)
            {
                pauseSimplifiedBrewToggle.onValueChanged.AddListener(val =>
                {
                    if (!_suppressPauseToggleCallback)
                        HandleSimplifiedBrewChanged(val);
                });
            }
        }

        private void WireServiceEvents()
        {
            _wallet.OnBalanceChanged += balance =>
            {
                if (hudView != null) hudView.SetMoney(balance);
                if (shopOverlayView != null && shopOverlayView.IsOpen)
                    shopOverlayView.Refresh(balance, _shopService.GetPurchasableUpgrades(), _shopService);
            };

            _reputation.OnReputationChanged += stars =>
            {
                if (hudView != null) hudView.SetReputation(stars);
            };

            _scheduler.OnTrainPassing += trainIdx =>
            {
                if (atmosphereView != null) atmosphereView.TriggerTrainPass(trainIdx);
                if (audioController != null) audioController.PlayTrainPass();
            };

            _scheduler.OnGuestArrivedAtCounter += HandleGuestArrived;
            _scheduler.OnGuestTimedOut += HandleGuestTimedOut;
            _scheduler.OnNightCompleted += HandleNightCompleted;
        }

        private void LoadSaveState()
        {
            _saveData = SaveSystem.LoadOrDefault(SaveSystem.DefaultSavePath);
            if (_saveData.settings == null)
                _saveData.settings = new SaveSettings();

            _wallet.SetBalance(_saveData.money);
            _reputation.SetStars(_saveData.reputation);
            _shopService.LoadOwnedState(
                _saveData.unlockedIngredientIds,
                _saveData.unlockedUpgradeIds,
                _saveData.storyRewardIds);
            _recipeBook.LoadDiscovered(_saveData.discoveredRecipeIds);
            _storyService.LoadStages(_saveData.GetStoryStagesDictionary());

            if (audioController != null)
            {
                audioController.ApplyVolumeSettings(
                    _saveData.settings.masterVolume,
                    _saveData.settings.musicVolume,
                    _saveData.settings.sfxVolume);
                audioController.SelectVinylTrack(_saveData.selectedVinylId);
            }

            if (hudView != null)
            {
                hudView.SetMoney(_wallet.Balance);
                hudView.SetReputation(_reputation.Stars);
            }

            if (atmosphereView != null)
                atmosphereView.RefreshDecor(_shopService);

            if (craftStationView != null)
                craftStationView.RebuildIngredientButtons(allIngredients, _shopService);

            if (pauseOverlayRoot != null)
                pauseOverlayRoot.SetActive(false);
            if (recipeBookOverlayView != null)
                recipeBookOverlayView.Close();
            if (dawnSummaryView != null)
                dawnSummaryView.Hide();
        }

        private void PersistSaveState()
        {
            if (_saveData == null)
                _saveData = new SaveData();
            if (_saveData.settings == null)
                _saveData.settings = new SaveSettings();

            _saveData.money = _wallet.Balance;
            _saveData.reputation = _reputation.Stars;
            _saveData.unlockedIngredientIds = new List<string>(_shopService.GetUnlockedIngredientIds());
            _saveData.unlockedUpgradeIds = new List<string>(_shopService.GetUnlockedUpgradeIds());
            _saveData.storyRewardIds = new List<string>(_shopService.GetStoryRewardIds());
            _saveData.discoveredRecipeIds = new List<string>(_recipeBook.DiscoveredIds);
            _saveData.SetStoryStages(_storyService.ExportStages());

            SaveSystem.Save(_saveData, SaveSystem.DefaultSavePath);
        }

        private void BeginEveningPrep()
        {
            _phase = GamePhase.EveningPrep;
            _dialoguePhase = DialoguePhase.None;
            _currentTicket = null;
            _currentOrder = null;

            int nightNum = Mathf.Max(1, _saveData.currentNight);
            bool isEndless = nightNum > 12;
            _currentNightConfig = ResolveNightConfig(nightNum);

            _scheduler.Clock.ClearPauses();
            _scheduler.Clock.PushPause(PausePrep);

            _cup.Clear();
            _brewMiniGame.Reset();

            if (hudView != null)
            {
                hudView.SetClock("22:00");
                hudView.SetNight(nightNum, isEndless, _currentNightConfig != null ? _currentNightConfig.nightTitle : string.Empty);
                hudView.SetWeather(_currentNightConfig != null ? _currentNightConfig.weather : WeatherType.Clear);
                hudView.SetEvent(_currentNightConfig != null ? _currentNightConfig.eventType : NightEventType.None);
                hudView.SetQueueCount(0);
                hudView.SetShopButtonInteractable(false);
            }

            if (atmosphereView != null)
            {
                atmosphereView.SetWeather(_currentNightConfig != null ? _currentNightConfig.weather : WeatherType.Clear);
                atmosphereView.SetNightProgress(0f);
                atmosphereView.RefreshDecor(_shopService);
            }

            if (audioController != null && _currentNightConfig != null)
                audioController.SetWeatherAmbient(_currentNightConfig.weather);

            if (customerCounterView != null)
                customerCounterView.ShowEmptyCounter("Готовим стойку к открытию смены в 22:00…");

            if (craftStationView != null)
            {
                craftStationView.RebuildIngredientButtons(allIngredients, _shopService);
                craftStationView.SetInteractable(false);
                craftStationView.RefreshCupVisual(_cup, false);
                craftStationView.UpdateBrewBar(_brewMiniGame, IsSimplifiedBrewing(), false);
            }

            string nightHeader = isEndless
                ? $"Бесконечная ночь {nightNum}"
                : $"Ночь {nightNum}/12";
            string forecast = BuildPrepForecastText(_currentNightConfig);

            if (shopOverlayView != null)
            {
                shopOverlayView.Open(
                    true,
                    nightHeader,
                    forecast,
                    _wallet.Balance,
                    _shopService.GetPurchasableUpgrades(),
                    _shopService,
                    IsSimplifiedBrewing());
            }
        }

        private void HandleStartShiftFromPrep()
        {
            if (audioController != null) audioController.PlayUiClick();
            if (shopOverlayView != null) shopOverlayView.Close();

            _nightGuestsServed = 0;
            _nightGuestsMissed = 0;
            _nightRevenueCoins = 0;
            _nightTipsCoins = 0;
            _nightDiscoveryBonusCoins = 0;
            _nightNewRecipes.Clear();
            _nightStoryNotes.Clear();

            _phase = GamePhase.ShiftRunning;
            _scheduler.Clock.ClearPauses();
            _scheduler.StartNight(
                _currentNightConfig,
                genericCustomers,
                _shopService,
                allRecipes,
                storyOrderResolver: c => _storyService.GetCurrentStageData(c)?.scriptedOrder,
                storyPatienceResolver: c =>
                {
                    var st = _storyService.GetCurrentStageData(c);
                    return (st != null && st.usePatienceOverride) ? (PatienceType?)st.stagePatienceOverride : null;
                },
                rng: _fallbackRng);

            if (hudView != null)
                hudView.SetShopButtonInteractable(true);

            if (craftStationView != null)
            {
                craftStationView.RebuildIngredientButtons(allIngredients, _shopService);
                craftStationView.SetInteractable(true);
                craftStationView.RefreshCupVisual(_cup, false);
                craftStationView.UpdateBrewBar(_brewMiniGame, IsSimplifiedBrewing(), false);
            }

            if (customerCounterView != null)
            {
                string welcome = _saveData.currentNight == 1
                    ? "Смена открыта! Скоро придёт первый поезд — выбирайте ингредиенты тапом, пролейте кофе и нажмите «Подать»."
                    : "Смена открыта. За окном шумит ночной перрон — ждём гостей.";
                customerCounterView.ShowEmptyCounter(welcome);
            }

            if (tutorialOverlay != null)
                tutorialOverlay.BeginIfFirstNight(Mathf.Max(1, _saveData.currentNight));
        }

        private void HandleGuestArrived(ActiveGuestTicket ticket)
        {
            if (ticket == null) return;
            _currentTicket = ticket;
            _cup.Clear();
            _brewMiniGame.Reset();

            CustomerSO customer = ticket.Customer;
            CustomerDialogueStage stageData = customer != null && customer.isStoryCharacter
                ? _storyService.GetCurrentStageData(customer)
                : null;

            _currentOrder = ResolveOrderForGuest(ticket, stageData);

            _dialogueQueue.Clear();
            _dialogueIndex = 0;

            if (stageData != null && stageData.introLines != null && stageData.introLines.Length > 0)
            {
                for (int i = 0; i < stageData.introLines.Length; i++)
                {
                    if (!string.IsNullOrWhiteSpace(stageData.introLines[i]))
                        _dialogueQueue.Add(stageData.introLines[i]);
                }
            }

            if (_currentOrder != null && !string.IsNullOrWhiteSpace(_currentOrder.displayPrompt))
                _dialogueQueue.Add(_currentOrder.displayPrompt);

            if (_dialogueQueue.Count == 0)
                _dialogueQueue.Add("Добрый вечер! Согреете чем-нибудь вкусным?");

            if (_dialogueQueue.Count > 1)
            {
                _dialoguePhase = DialoguePhase.Intro;
                _scheduler.Clock.PushPause(PauseDialogue);
                if (craftStationView != null) craftStationView.SetInteractable(false);

                if (customerCounterView != null)
                {
                    customerCounterView.ShowGuest(
                        customer,
                        CustomerMood.Neutral,
                        ticket.Patience,
                        _dialogueQueue[0],
                        string.Empty,
                        true);
                }
            }
            else
            {
                _dialoguePhase = DialoguePhase.None;
                EnterCraftingForActiveGuest();
            }
        }

        private void EnterCraftingForActiveGuest()
        {
            if (_currentTicket == null) return;

            string orderLine = _dialogueQueue.Count > 0
                ? _dialogueQueue[_dialogueQueue.Count - 1]
                : (_currentOrder != null ? _currentOrder.displayPrompt : "Мне бы чего-нибудь горячего.");
            string hint = _currentOrder != null ? _currentOrder.hintSummary : string.Empty;
            if (_currentOrder != null && _currentOrder.wantsPastry && !string.IsNullOrEmpty(hint))
                hint += " + Выпечка";

            if (customerCounterView != null)
            {
                customerCounterView.ShowGuest(
                    _currentTicket.Customer,
                    CustomerMood.Neutral,
                    _currentTicket.Patience,
                    orderLine,
                    hint,
                    false);
                customerCounterView.UpdatePatience(
                    _currentTicket.Patience,
                    _scheduler.ActivePatience.HasTimer,
                    _scheduler.ActivePatience.RemainingNormalized);
            }

            if (craftStationView != null)
            {
                craftStationView.SetInteractable(true);
                craftStationView.RefreshCupVisual(_cup, true);
                craftStationView.UpdateBrewBar(_brewMiniGame, IsSimplifiedBrewing(), _cup.Base != null);
            }
        }

        private void HandleAdvanceDialogue()
        {
            if (_dialoguePhase == DialoguePhase.None) return;
            if (audioController != null) audioController.PlayUiClick();

            _dialogueIndex++;

            if (_dialoguePhase == DialoguePhase.Intro)
            {
                if (_dialogueIndex < _dialogueQueue.Count - 1)
                {
                    if (customerCounterView != null && _currentTicket != null)
                    {
                        customerCounterView.UpdateDialogueLine(
                            _dialogueQueue[_dialogueIndex],
                            CustomerMood.Thoughtful,
                            _currentTicket.Customer,
                            string.Empty,
                            true);
                    }
                    return;
                }

                // Last line is the order prompt -> resume shift & start crafting!
                _dialoguePhase = DialoguePhase.None;
                _scheduler.Clock.PopPause(PauseDialogue);
                EnterCraftingForActiveGuest();
                return;
            }

            // Reaction or Timeout goodbye finished -> complete guest!
            _dialoguePhase = DialoguePhase.None;
            _scheduler.Clock.PopPause(PauseDialogue);
            _currentTicket = null;
            _currentOrder = null;

            if (customerCounterView != null)
                customerCounterView.ShowEmptyCounter("За окном проплывают огни состава…");

            _scheduler.CompleteCurrentGuest();
        }

        private void HandleIngredientClicked(IngredientSO ingredient)
        {
            if (_phase != GamePhase.ShiftRunning || _dialoguePhase != DialoguePhase.None || ingredient == null)
                return;

            bool added = _cup.TryAddIngredient(ingredient);
            if (!added) return;

            if (audioController != null)
                audioController.PlayPour(ingredient.pourSfx);

            if (ingredient.category == IngredientCategory.Base && tutorialOverlay != null)
                tutorialOverlay.NotifyBaseAdded();

            // Auto-mark foam perfect if simplified mode and milk foam was added
            if (ingredient.id == "liq_foam" && IsSimplifiedBrewing())
                _cup.SetFoamQuality(true);

            if (craftStationView != null)
            {
                craftStationView.RefreshCupVisual(_cup, _currentTicket != null);
                craftStationView.UpdateBrewBar(_brewMiniGame, IsSimplifiedBrewing(), _cup.Base != null);
            }
        }

        private void HandleIceToggled()
        {
            if (_phase != GamePhase.ShiftRunning || _dialoguePhase != DialoguePhase.None)
                return;
            if (!_shopService.IsIceUnlocked)
                return;

            _cup.SetIce(!_cup.HasIce);
            if (audioController != null) audioController.PlayUiClick();

            if (craftStationView != null)
                craftStationView.RefreshCupVisual(_cup, _currentTicket != null);
        }

        private void HandleBrewHoldStarted()
        {
            if (_phase != GamePhase.ShiftRunning || _dialoguePhase != DialoguePhase.None || _cup.Base == null)
                return;

            bool simplified = IsSimplifiedBrewing();
            float bonusWidth = _shopService.GetBrewSweetSpotBonus();
            _brewMiniGame.BeginHold(simplified, bonusWidth);

            if (audioController != null) audioController.PlayBrewSteam();

            if (simplified)
            {
                // Instant cozy 1-tap perfect extraction in simplified mode
                bool perfect = _brewMiniGame.ReleaseHold();
                _cup.SetBrewQuality(perfect);
                if (_cup.Liquid != null && _cup.Liquid.id == "liq_foam")
                    _cup.SetFoamQuality(true);
                if (tutorialOverlay != null)
                    tutorialOverlay.NotifyBrewCompleted();
            }

            if (craftStationView != null)
            {
                craftStationView.RefreshCupVisual(_cup, _currentTicket != null);
                craftStationView.UpdateBrewBar(_brewMiniGame, simplified, _cup.Base != null);
            }
        }

        private void HandleBrewHoldReleased()
        {
            if (!_brewMiniGame.IsHolding)
                return;

            bool perfect = _brewMiniGame.ReleaseHold();
            _cup.SetBrewQuality(perfect);
            if (_cup.Liquid != null && _cup.Liquid.id == "liq_foam")
                _cup.SetFoamQuality(perfect);

            if (tutorialOverlay != null)
                tutorialOverlay.NotifyBrewCompleted();

            if (craftStationView != null)
            {
                craftStationView.RefreshCupVisual(_cup, _currentTicket != null);
                craftStationView.UpdateBrewBar(_brewMiniGame, IsSimplifiedBrewing(), _cup.Base != null);
            }
        }

        private void HandleDumpCup()
        {
            if (_phase != GamePhase.ShiftRunning || _dialoguePhase != DialoguePhase.None)
                return;

            _cup.Clear();
            _brewMiniGame.Reset();
            if (audioController != null) audioController.PlayUiClick();

            if (craftStationView != null)
            {
                craftStationView.RefreshCupVisual(_cup, _currentTicket != null);
                craftStationView.UpdateBrewBar(_brewMiniGame, IsSimplifiedBrewing(), false);
            }
        }

        private void HandleServeCup()
        {
            if (_phase != GamePhase.ShiftRunning || _dialoguePhase != DialoguePhase.None)
                return;
            if (_currentTicket == null || _currentOrder == null || !_cup.CanServe)
                return;

            DrinkEvaluationResult eval = _drinkEvaluator.Evaluate(_cup, _currentOrder, allRecipes);

            // Check recipe book auto-discovery
            RecipeSO matched = eval.MatchedRecipe != null
                ? eval.MatchedRecipe
                : _drinkEvaluator.FindExactRecipe(_cup, allRecipes);

            int discoveryBonus = 0;
            if (matched != null && _recipeBook.TryDiscover(matched))
            {
                discoveryBonus = RecipeBookService.DiscoveryBonusCoins;
                _nightDiscoveryBonusCoins += discoveryBonus;
                _nightNewRecipes.Add(matched.displayName);
            }

            // Compute payout & tips
            int subtotal = eval.BasePrice + (eval.PastryMatched ? eval.PastryBonusPrice : 0);
            float fastBonus = _scheduler.ActivePatience.QualifiesForFastTip
                ? _scheduler.ActivePatience.FastTipBonus
                : 0f;
            float repBonus = _reputation.GetPassiveTipBonus();
            float decorBonus = _shopService.GetTotalDecorTipBonus();
            float totalTipMultiplier = eval.OrderTipMultiplier + eval.QualityTipBonus + fastBonus + repBonus + decorBonus;

            int tips = eval.Tier == SatisfactionTier.Mismatch
                ? 0
                : Mathf.RoundToInt(subtotal * Mathf.Max(0f, totalTipMultiplier));

            _wallet.Add(subtotal + tips + discoveryBonus);
            float prevStars = _reputation.Stars;
            _reputation.ApplyServeResult(eval.Tier);
            float starDelta = _reputation.Stars - prevStars;

            if (tutorialOverlay != null)
                tutorialOverlay.NotifyDrinkServed();
            if (floatingFeedbackView != null)
            {
                floatingFeedbackView.ShowServeReward(subtotal + tips, starDelta, eval.Tier == SatisfactionTier.Ideal);
                if (discoveryBonus > 0 && matched != null)
                    floatingFeedbackView.ShowRecipeDiscovered(matched.displayName);
            }
            if (customerCounterView != null)
                customerCounterView.PlayGuestReaction(eval.Tier);

            _nightGuestsServed++;
            _nightRevenueCoins += subtotal;
            _nightTipsCoins += tips;

            if (audioController != null)
            {
                audioController.PlayServeChime(eval.Tier);
                audioController.PlayCoin();
            }

            // Story reaction & progression
            CustomerSO customer = _currentTicket.Customer;
            string reactionLine = customer != null && customer.isStoryCharacter
                ? _storyService.GetReactionLine(customer, eval.Tier)
                : FormatGenericReaction(eval.Tier);

            if (customer != null && customer.isStoryCharacter)
            {
                string grantedReward = _storyService.AdvanceStageAndGetReward(customer);
                if (!string.IsNullOrEmpty(grantedReward))
                {
                    _shopService.GrantStoryReward(grantedReward);
                    if (atmosphereView != null) atmosphereView.RefreshDecor(_shopService);

                    if (grantedReward == "reward_station_cat")
                    {
                        _nightStoryNotes.Add("Вера Павловна принесла станционного кота Рыжика — теперь он живёт на подоконнике!");
                        reactionLine += " Кстати, познакомьтесь — Рыжик теперь останется греться у вашего окна!";
                    }
                    else if (grantedReward == "reward_vinyl_ilya")
                    {
                        _saveData.selectedVinylId = "reward_vinyl_ilya";
                        if (audioController != null) audioController.SelectVinylTrack(_saveData.selectedVinylId);
                        _nightStoryNotes.Add("Илья подарил свою авторскую виниловую пластинку!");
                        reactionLine += " Держите мою пластинку — поставьте её как-нибудь в тихую ночь.";
                    }
                }
                else
                {
                    _nightStoryNotes.Add($"{customer.displayName} заглянул(а) на огонёк и поделился(лась) историей.");
                }
            }

            // Reset cup visuals and show guest reaction dialogue
            _cup.Clear();
            _brewMiniGame.Reset();
            if (craftStationView != null)
            {
                craftStationView.SetInteractable(false);
                craftStationView.RefreshCupVisual(_cup, false);
                craftStationView.UpdateBrewBar(_brewMiniGame, IsSimplifiedBrewing(), false);
            }

            string feedbackSummary = FormatServeBadge(eval.Tier, subtotal + tips, discoveryBonus, matched);
            CustomerMood reactionMood = eval.Tier == SatisfactionTier.Ideal
                ? CustomerMood.Happy
                : (eval.Tier == SatisfactionTier.Good ? CustomerMood.Neutral : CustomerMood.Tired);

            _dialoguePhase = DialoguePhase.Reaction;
            _dialogueQueue.Clear();
            _dialogueQueue.Add(reactionLine);
            _dialogueIndex = 0;
            _scheduler.Clock.PushPause(PauseDialogue);

            if (customerCounterView != null)
            {
                customerCounterView.UpdateDialogueLine(
                    reactionLine,
                    reactionMood,
                    customer,
                    feedbackSummary,
                    true);
            }
        }

        private void HandleGuestTimedOut(ActiveGuestTicket ticket)
        {
            if (ticket == null) return;
            _nightGuestsMissed++;
            _reputation.ApplyMissedGuest();

            CustomerSO customer = ticket.Customer;
            string byeLine = customer != null && customer.isStoryCharacter
                ? _storyService.GetTimeoutLine(customer)
                : "Ой, мой поезд уже объявляют! Простите, не успеваю — загляну в другой раз!";

            _cup.Clear();
            _brewMiniGame.Reset();
            if (craftStationView != null)
            {
                craftStationView.SetInteractable(false);
                craftStationView.RefreshCupVisual(_cup, false);
                craftStationView.UpdateBrewBar(_brewMiniGame, IsSimplifiedBrewing(), false);
            }

            _dialoguePhase = DialoguePhase.Timeout;
            _dialogueQueue.Clear();
            _dialogueQueue.Add(byeLine);
            _dialogueIndex = 0;
            _scheduler.Clock.PushPause(PauseDialogue);

            if (customerCounterView != null)
            {
                customerCounterView.ShowGuest(
                    customer,
                    CustomerMood.Tired,
                    ticket.Patience,
                    byeLine,
                    "Гость поспешил на посадку (-0.1 ★)",
                    true);
            }
        }

        private void HandleNightCompleted()
        {
            _phase = GamePhase.DawnSummary;
            _scheduler.Clock.PushPause(PauseDawn);

            int completedNight = Mathf.Max(1, _saveData.currentNight);
            bool isEndless = completedNight > 12;
            bool reachedFinale = completedNight == 12;

            // Advance save to next night & auto-save immediately at dawn
            _saveData.currentNight = completedNight + 1;
            PersistSaveState();

            if (atmosphereView != null)
                atmosphereView.SetNightProgress(1f);

            var summary = new DawnSummaryData
            {
                nightNumber = completedNight,
                isEndless = isEndless,
                guestsServed = _nightGuestsServed,
                guestsMissed = _nightGuestsMissed,
                revenueCoins = _nightRevenueCoins,
                tipsCoins = _nightTipsCoins,
                discoveryBonusCoins = _nightDiscoveryBonusCoins,
                reputationStars = _reputation.Stars,
                newlyDiscoveredRecipes = new List<string>(_nightNewRecipes),
                storyUpdates = new List<string>(_nightStoryNotes),
                reachedCampaignFinale = reachedFinale
            };

            if (dawnSummaryView != null)
                dawnSummaryView.Show(summary);
        }

        private void HandleContinueAfterDawn()
        {
            if (audioController != null) audioController.PlayUiClick();
            if (dawnSummaryView != null) dawnSummaryView.Hide();
            BeginEveningPrep();
        }

        private void HandleOpenRecipeBook()
        {
            if (audioController != null) audioController.PlayUiClick();
            if (recipeBookOverlayView == null || recipeBookOverlayView.IsOpen) return;

            _scheduler.Clock.PushPause(PauseRecipeBook);
            recipeBookOverlayView.Open(allRecipes, _recipeBook);
        }

        private void HandleCloseRecipeBook()
        {
            if (audioController != null) audioController.PlayUiClick();
            if (recipeBookOverlayView == null || !recipeBookOverlayView.IsOpen) return;

            recipeBookOverlayView.Close();
            _scheduler.Clock.PopPause(PauseRecipeBook);
        }

        private void HandleOpenShopDuringShift()
        {
            if (_phase != GamePhase.ShiftRunning || shopOverlayView == null || shopOverlayView.IsOpen)
                return;

            if (audioController != null) audioController.PlayUiClick();
            _scheduler.Clock.PushPause(PauseShop);

            int nightNum = Mathf.Max(1, _saveData.currentNight);
            string header = nightNum > 12 ? $"Бесконечная ночь {nightNum}" : $"Ночь {nightNum}/12";
            shopOverlayView.Open(
                false,
                header,
                "Купленные ингредиенты и декор сразу появятся за стойкой.",
                _wallet.Balance,
                _shopService.GetPurchasableUpgrades(),
                _shopService,
                IsSimplifiedBrewing());
        }

        private void HandleCloseShopOverlay()
        {
            if (audioController != null) audioController.PlayUiClick();
            if (shopOverlayView == null || !shopOverlayView.IsOpen) return;

            shopOverlayView.Close();
            _scheduler.Clock.PopPause(PauseShop);
        }

        private void HandlePurchaseUpgrade(UpgradeSO upgrade)
        {
            if (upgrade == null || upgrade.isStoryOnly) return;

            bool purchased = _shopService.TryPurchase(upgrade);
            if (!purchased) return;

            if (audioController != null) audioController.PlayCoin();

            if (upgrade.type == UpgradeType.Music)
            {
                _saveData.selectedVinylId = upgrade.id;
                if (audioController != null) audioController.SelectVinylTrack(upgrade.id);
            }

            if (craftStationView != null)
                craftStationView.RebuildIngredientButtons(allIngredients, _shopService);
            if (atmosphereView != null)
                atmosphereView.RefreshDecor(_shopService);
            if (shopOverlayView != null && shopOverlayView.IsOpen)
                shopOverlayView.Refresh(_wallet.Balance, _shopService.GetPurchasableUpgrades(), _shopService);

            PersistSaveState();
        }

        private void HandleOpenPauseMenu()
        {
            if (audioController != null) audioController.PlayUiClick();
            if (pauseOverlayRoot == null || pauseOverlayRoot.activeSelf) return;

            _scheduler.Clock.PushPause(PauseMenu);
            pauseOverlayRoot.SetActive(true);

            if (pauseSimplifiedBrewToggle != null)
            {
                _suppressPauseToggleCallback = true;
                pauseSimplifiedBrewToggle.isOn = IsSimplifiedBrewing();
                _suppressPauseToggleCallback = false;
            }
        }

        private void HandleClosePauseMenu()
        {
            if (audioController != null) audioController.PlayUiClick();
            if (pauseOverlayRoot == null || !pauseOverlayRoot.activeSelf) return;

            pauseOverlayRoot.SetActive(false);
            _scheduler.Clock.PopPause(PauseMenu);
        }

        private void HandleReturnToMainMenu()
        {
            if (audioController != null) audioController.PlayUiClick();
            PersistSaveState();
            SceneManager.LoadScene(mainMenuSceneName);
        }

        private void HandleSimplifiedBrewChanged(bool enabled)
        {
            if (_saveData.settings == null)
                _saveData.settings = new SaveSettings();
            _saveData.settings.simplifiedBrewMode = enabled;
            PersistSaveState();

            if (craftStationView != null)
                craftStationView.UpdateBrewBar(_brewMiniGame, enabled, _cup.Base != null);
        }

        private void HandleCatPetted()
        {
            if (audioController != null) audioController.PlayCatPurr();
            if (floatingFeedbackView != null) floatingFeedbackView.ShowCatPurr();
        }

        private void RefreshLiveShiftHud()
        {
            if (hudView != null)
            {
                hudView.SetClock(_scheduler.Clock.FormattedTime);
                hudView.SetQueueCount(_scheduler.WaitingCount);
            }

            if (atmosphereView != null)
                atmosphereView.SetNightProgress(_scheduler.Clock.NormalizedProgress);

            if (_currentTicket != null && _dialoguePhase == DialoguePhase.None && customerCounterView != null)
            {
                customerCounterView.UpdatePatience(
                    _currentTicket.Patience,
                    _scheduler.ActivePatience.HasTimer,
                    _scheduler.ActivePatience.RemainingNormalized);
            }
        }

        private NightConfigSO ResolveNightConfig(int nightNumber)
        {
            if (curatedNights != null)
            {
                for (int i = 0; i < curatedNights.Count; i++)
                {
                    if (curatedNights[i] != null && curatedNights[i].nightNumber == nightNumber)
                        return curatedNights[i];
                }
            }

            // Procedural Endless Mode config for Night 13+
            if (_runtimeEndlessConfig != null)
                Destroy(_runtimeEndlessConfig);

            _runtimeEndlessConfig = ScriptableObject.CreateInstance<NightConfigSO>();
            _runtimeEndlessConfig.nightNumber = nightNumber;
            _runtimeEndlessConfig.nightTitle = "Ночной маршрут";
            _runtimeEndlessConfig.weather = (WeatherType)_fallbackRng.Next(0, 4);
            _runtimeEndlessConfig.eventType = (NightEventType)_fallbackRng.Next(0, 4);
            _runtimeEndlessConfig.trainArrivalHours = new[] { 22.6f, 24.0f, 25.5f, 27.1f };
            _runtimeEndlessConfig.genericGuestCount = 4;
            _runtimeEndlessConfig.realSecondsPerGameHour = 34f;
            _runtimeEndlessConfig.forecastNote = "Свободная бесконечная смена: случайная погода и гости со всего маршрута.";

            if (storyCustomers != null && storyCustomers.Count > 0)
            {
                int idx = _fallbackRng.Next(0, storyCustomers.Count);
                _runtimeEndlessConfig.scheduledStoryCustomers = new List<CustomerSO> { storyCustomers[idx] };
            }

            return _runtimeEndlessConfig;
        }

        private OrderSpec ResolveOrderForGuest(ActiveGuestTicket ticket, CustomerDialogueStage stageData)
        {
            if (stageData != null && stageData.scriptedOrder != null)
                return stageData.scriptedOrder;

            if (ticket.Order != null)
                return ticket.Order;

            // Fallback weather-aware order from unlocked recipes
            var unlockedRecipes = new List<RecipeSO>();
            for (int i = 0; i < allRecipes.Count; i++)
            {
                RecipeSO r = allRecipes[i];
                if (r == null || r.requiredBase == null) continue;
                if (!_shopService.IsUnlocked(r.requiredBase.id)) continue;
                if (r.requiredLiquid != null && !_shopService.IsUnlocked(r.requiredLiquid.id)) continue;
                if (r.requiresIce && !_shopService.IsIceUnlocked) continue;

                bool allAddInsOk = true;
                if (r.requiredAddIns != null)
                {
                    for (int a = 0; a < r.requiredAddIns.Count; a++)
                    {
                        if (r.requiredAddIns[a] != null && !_shopService.IsUnlocked(r.requiredAddIns[a].id))
                        {
                            allAddInsOk = false;
                            break;
                        }
                    }
                }
                if (allAddInsOk) unlockedRecipes.Add(r);
            }

            bool wantsPastry = _shopService.IsPastryUnlocked && _fallbackRng.NextDouble() < 0.35;

            if (unlockedRecipes.Count > 0 && _fallbackRng.NextDouble() < 0.65)
            {
                RecipeSO chosen = unlockedRecipes[_fallbackRng.Next(0, unlockedRecipes.Count)];
                string prompt = wantsPastry
                    ? $"Добрый вечер! Можно мне «{chosen.displayName}» и что-нибудь из выпечки?"
                    : $"Здравствуйте! Сделайте, пожалуйста, «{chosen.displayName}».";
                return OrderSpec.FromRecipe(chosen, prompt, wantsPastry);
            }

            WeatherType weather = _currentNightConfig != null ? _currentNightConfig.weather : WeatherType.Rain;
            if (weather == WeatherType.Rain || weather == WeatherType.Snowstorm)
            {
                var c = FlavorConstraint.Unconstrained;
                c.minWarmth = 3;
                c.minSpice = 1;
                return OrderSpec.FromMood(
                    c,
                    "На перроне пробирает до костей! Сделайте что-нибудь согревающее и немного пряное.",
                    "Тепло ≥ 3 · Пряность ≥ 1",
                    155,
                    wantsPastry);
            }
            else
            {
                var c = FlavorConstraint.Unconstrained;
                c.minEnergy = 2;
                c.minSmoothness = 2;
                return OrderSpec.FromMood(
                    c,
                    "Впереди долгая дорога. Хочется мягкого, но бодрящего напитка.",
                    "Бодрость ≥ 2 · Мягкость ≥ 2",
                    145,
                    wantsPastry);
            }
        }

        private bool IsSimplifiedBrewing()
        {
            return _saveData != null && _saveData.settings != null && _saveData.settings.simplifiedBrewMode;
        }

        private static string BuildPrepForecastText(NightConfigSO cfg)
        {
            if (cfg == null) return "Готовимся к ночной смене.";
            string weather = HUDView.FormatWeather(cfg.weather);
            string ev = HUDView.FormatEvent(cfg.eventType);
            string note = string.IsNullOrEmpty(cfg.forecastNote) ? string.Empty : $"\n{cfg.forecastNote}";
            return string.IsNullOrEmpty(ev)
                ? $"Прогноз: {weather}{note}"
                : $"Прогноз: {weather} · {ev}{note}";
        }

        private static string FormatGenericReaction(SatisfactionTier tier)
        {
            switch (tier)
            {
                case SatisfactionTier.Ideal:
                    return "Вот это вкус! Точно то, что нужно этой ночью. Спасибо большое!";
                case SatisfactionTier.Good:
                    return "Очень приятно и тепло, благодарю! Хорошей смены.";
                default:
                    return "Немного не то, что я ожидал(а), но всё равно спасибо за тепло.";
            }
        }

        private static string FormatServeBadge(SatisfactionTier tier, int earnedCoins, int discoveryBonus, RecipeSO matched)
        {
            string rating = tier == SatisfactionTier.Ideal
                ? "✦ Идеально!"
                : (tier == SatisfactionTier.Good ? "✓ Хорошо" : "○ Не совсем то");
            string recipeNote = matched != null ? $" · {matched.displayName}" : string.Empty;
            string discNote = discoveryBonus > 0 ? $" (+₽{discoveryBonus} новый рецепт!)" : string.Empty;
            return $"{rating}{recipeNote} · +₽ {earnedCoins}{discNote}";
        }
    }
}
