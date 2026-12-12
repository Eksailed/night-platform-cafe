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
        [SerializeField] private LatteArtOverlayView latteArtOverlayView;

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
        private IngredientStockService _stockService;
        private RecipeBookService _recipeBook;
        private StoryProgressionService _storyService;
        private NightQuestService _nightQuests;
        private ShiftEventDirector _shiftEvents;
        private BaristaStatsService _statsService;
        private BaristaJournalOverlayView _baristaJournal;
        private SaveData _saveData;

        // Session State
        private GamePhase _phase = GamePhase.EveningPrep;
        private DialoguePhase _dialoguePhase = DialoguePhase.None;
        private NightConfigSO _currentNightConfig;
        private NightConfigSO _runtimeEndlessConfig;
        private readonly ActiveGuestTicket[] _counterSlots = new ActiveGuestTicket[TrainAndQueueScheduler.MaxConcurrentCounterGuests];
        private readonly OrderSpec[] _slotOrders = new OrderSpec[TrainAndQueueScheduler.MaxConcurrentCounterGuests];
        private readonly List<string>[] _slotIntroLines = new List<string>[TrainAndQueueScheduler.MaxConcurrentCounterGuests];
        private readonly bool[] _slotNeedsIntro = new bool[TrainAndQueueScheduler.MaxConcurrentCounterGuests];
        private readonly int[] _slotGroupCompletedCount = new int[TrainAndQueueScheduler.MaxConcurrentCounterGuests];
        private readonly int[] _slotGroupSubtotal = new int[TrainAndQueueScheduler.MaxConcurrentCounterGuests];
        private readonly int[] _slotGroupTips = new int[TrainAndQueueScheduler.MaxConcurrentCounterGuests];
        private readonly int[] _slotGroupMismatchCount = new int[TrainAndQueueScheduler.MaxConcurrentCounterGuests];
        private int _selectedSlotIndex = -1;
        private int _dialogueSlotIndex = -1;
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
        private const string PauseLatteArt = "latte_art";
        private const string PauseJournal = "journal";

        private void Awake()
        {
            _cup = new CupState();
            _drinkEvaluator = new DrinkEvaluator();
            _brewMiniGame = new BrewMiniGameModel();
            _scheduler = new TrainAndQueueScheduler();
            _wallet = new WalletService();
            _reputation = new ReputationService();
            _shopService = new ShopService(_wallet, allIngredients, allUpgrades);
            _stockService = new IngredientStockService(allIngredients);
            _recipeBook = new RecipeBookService();
            _storyService = new StoryProgressionService();
            _nightQuests = new NightQuestService();
            _shiftEvents = new ShiftEventDirector();
            _statsService = new BaristaStatsService();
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
            float patienceDrainScale = _shiftEvents != null ? _shiftEvents.GetPatienceDrainMultiplier() : 1f;
            _scheduler.Tick(dt, patienceDrainScale);

            if (!_scheduler.Clock.IsPaused && _shiftEvents != null)
            {
                _shiftEvents.Tick(dt, _scheduler.Clock.NormalizedProgress);
            }

            if (_brewMiniGame.IsHolding)
            {
                float brewSpeedMultiplier = 1f + _shopService.GetTotalBrewSpeedBonus();
                _brewMiniGame.Tick(dt * brewSpeedMultiplier);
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
                hudView.OnJournalClicked += HandleOpenBaristaJournal;
            }

            if (customerCounterView != null)
            {
                customerCounterView.OnDialogueAdvanceClicked += HandleAdvanceDialogue;
                customerCounterView.OnGuestSlotSelected += HandleGuestSlotSelected;
            }

            if (craftStationView != null)
            {
                craftStationView.OnIngredientClicked += HandleIngredientClicked;
                craftStationView.OnIceToggled += HandleIceToggled;
                craftStationView.OnHotWaterClicked += HandleHotWaterClicked;
                craftStationView.OnBrewHoldStarted += HandleBrewHoldStarted;
                craftStationView.OnBrewHoldReleased += HandleBrewHoldReleased;
                craftStationView.OnDumpClicked += HandleDumpCup;
                craftStationView.OnServeClicked += HandleServeCup;
                craftStationView.OnGrindChanged += HandleGrindChanged;
                craftStationView.OnLatteArtClicked += HandleOpenLatteArt;
            }

            if (latteArtOverlayView != null)
            {
                latteArtOverlayView.OnLatteArtCompleted += HandleLatteArtCompleted;
                latteArtOverlayView.OnLatteArtSkipped += HandleLatteArtSkipped;
            }

            if (shopOverlayView != null)
            {
                shopOverlayView.OnPurchaseRequested += HandlePurchaseUpgrade;
                shopOverlayView.OnRestockIngredientRequested += HandleRestockIngredient;
                shopOverlayView.OnRestockAllRequested += HandleRestockAll;
                shopOverlayView.OnEmergencySupplyRequested += HandleEmergencySupply;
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

            _scheduler.OnGuestArrivedAtSlot += HandleGuestArrivedAtSlot;
            _scheduler.OnGuestTimedOutAtSlot += HandleGuestTimedOutAtSlot;
            _scheduler.OnNightCompleted += HandleNightCompleted;

            _nightQuests.OnQuestCompleted += HandleNightQuestCompleted;
            _shiftEvents.OnEventStarted += HandleDynamicShiftEventStarted;
            _shiftEvents.OnEventEnded += HandleDynamicShiftEventEnded;
            _statsService.OnAchievementUnlocked += HandleAchievementUnlocked;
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
            _stockService.LoadStocks(
                _saveData.GetIngredientStocksDictionary(),
                _shopService,
                _saveData.hasInitializedStocks);
            _recipeBook.LoadDiscovered(_saveData.discoveredRecipeIds);
            _storyService.LoadStages(_saveData.GetStoryStagesDictionary());
            _statsService.LoadFrom(_saveData.careerStats);
            EnsureBaristaJournalReady();

            if (shopOverlayView != null)
                shopOverlayView.ConfigureSupplies(allIngredients, _stockService);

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
            {
                craftStationView.RebuildIngredientButtons(allIngredients, _shopService, _stockService);
                craftStationView.SetGrindDisplay(_cup.Grind, _shopService.IsUpgradeOwned("equip_grinder_mk2"));
                craftStationView.SetLatteArtStatus(false, LatteArtPattern.None, 0f);
            }

            if (pauseOverlayRoot != null)
                pauseOverlayRoot.SetActive(false);
            if (recipeBookOverlayView != null)
                recipeBookOverlayView.Close();
            if (dawnSummaryView != null)
                dawnSummaryView.Hide();
            if (latteArtOverlayView != null)
                latteArtOverlayView.Close();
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
            _saveData.SetIngredientStocks(_stockService.ExportStocks());
            if (_statsService != null)
                _saveData.careerStats = _statsService.Stats;

            SaveSystem.Save(_saveData, SaveSystem.DefaultSavePath);
        }

        private void BeginEveningPrep()
        {
            _phase = GamePhase.EveningPrep;
            _dialoguePhase = DialoguePhase.None;
            ClearAllSlotStates();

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
                hudView.SetJournalButtonVisible(false);
                hudView.SetDynamicShiftEventBanner(false, null, null, 0f);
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
                craftStationView.RebuildIngredientButtons(allIngredients, _shopService, _stockService);
                craftStationView.SetGrindDisplay(_cup.Grind, _shopService.IsUpgradeOwned("equip_grinder_mk2"));
                craftStationView.SetLatteArtStatus(false, LatteArtPattern.None, 0f);
                craftStationView.SetInteractable(false);
                craftStationView.RefreshCupVisual(_cup, false);
                craftStationView.UpdateBrewBar(_brewMiniGame, IsSimplifiedBrewing(), false);
            }

            string nightHeader = isEndless
                ? $"Бесконечная ночь {nightNum}"
                : $"Ночь {nightNum}/12";
            string forecast = BuildPrepForecastText(_currentNightConfig);

            if (audioController != null) audioController.PlayClipboardOpen();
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
            _dialoguePhase = DialoguePhase.None;
            ClearAllSlotStates();
            _scheduler.Clock.ClearPauses();

            int shiftNightNum = Mathf.Max(1, _saveData.currentNight);
            _nightQuests.StartNight(shiftNightNum, shiftNightNum * 131 + _wallet.Balance);
            _shiftEvents.ConfigureNight(
                shiftNightNum,
                _currentNightConfig != null ? _currentNightConfig.weather : WeatherType.Clear,
                shiftNightNum * 97);

            if (hudView != null)
            {
                hudView.SetJournalButtonVisible(true);
                hudView.SetJournalQuestBadge(0, _nightQuests.ActiveQuests.Count);
                hudView.SetDynamicShiftEventBanner(false, null, null, 0f);
            }

            float patienceMultiplier = 1f + _shopService.GetTotalPatienceBonusPercent();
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
                rng: _fallbackRng,
                maxConcurrentCounterGuests: TrainAndQueueScheduler.MaxConcurrentCounterGuests,
                patienceMultiplier: patienceMultiplier);

            if (hudView != null)
                hudView.SetShopButtonInteractable(true);

            if (craftStationView != null)
            {
                craftStationView.RebuildIngredientButtons(allIngredients, _shopService, _stockService);
                craftStationView.SetGrindDisplay(_cup.Grind, _shopService.IsUpgradeOwned("equip_grinder_mk2"));
                craftStationView.SetLatteArtStatus(false, LatteArtPattern.None, 0f);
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

        private void HandleGuestArrivedAtSlot(int slotIndex, ActiveGuestTicket ticket)
        {
            if (ticket == null || slotIndex < 0 || slotIndex >= _counterSlots.Length)
                return;

            if (atmosphereView != null)
                atmosphereView.NotifyGuestApproaching();
            if (audioController != null)
            {
                audioController.PlayDoorBell();
                audioController.PlayFootstepsEnter();
            }

            _counterSlots[slotIndex] = ticket;

            CustomerSO customer = ticket.Customer;
            CustomerDialogueStage stageData = customer != null && customer.isStoryCharacter
                ? _storyService.GetCurrentStageData(customer)
                : null;

            OrderSpec resolvedOrder = ResolveOrderForGuest(ticket, stageData);
            ticket.Order = resolvedOrder;
            _slotOrders[slotIndex] = resolvedOrder;

            var introLines = new List<string>();
            if (stageData != null && stageData.introLines != null && stageData.introLines.Length > 0)
            {
                for (int i = 0; i < stageData.introLines.Length; i++)
                {
                    if (!string.IsNullOrWhiteSpace(stageData.introLines[i]))
                        introLines.Add(stageData.introLines[i]);
                }
            }

            _slotIntroLines[slotIndex] = introLines;
            _slotNeedsIntro[slotIndex] = introLines.Count > 0;

            if (_dialoguePhase == DialoguePhase.None && (_selectedSlotIndex < 0 || GetSelectedTicket() == null))
            {
                SelectCounterSlot(slotIndex);
            }
            else
            {
                RefreshCounterSlotsView();
            }
        }

        private void HandleGuestSlotSelected(int slotIndex)
        {
            if (_phase != GamePhase.ShiftRunning || _dialoguePhase != DialoguePhase.None || _brewMiniGame.IsHolding)
                return;
            if (slotIndex < 0 || slotIndex >= _counterSlots.Length || _counterSlots[slotIndex] == null)
                return;
            if (slotIndex == _selectedSlotIndex)
                return;

            if (audioController != null) audioController.PlayTicketSlide();
            SelectCounterSlot(slotIndex);
        }

        private void SelectCounterSlot(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= _counterSlots.Length || _counterSlots[slotIndex] == null)
            {
                _selectedSlotIndex = -1;
                RefreshCounterSlotsView();
                return;
            }

            _selectedSlotIndex = slotIndex;
            ActiveGuestTicket ticket = _counterSlots[slotIndex];
            OrderSpec order = _slotOrders[slotIndex];

            if (_slotNeedsIntro[slotIndex] && _slotIntroLines[slotIndex] != null && _slotIntroLines[slotIndex].Count > 0)
            {
                _dialogueQueue.Clear();
                _dialogueIndex = 0;
                for (int i = 0; i < _slotIntroLines[slotIndex].Count; i++)
                    _dialogueQueue.Add(_slotIntroLines[slotIndex][i]);

                string prompt = order != null && !string.IsNullOrWhiteSpace(order.displayPrompt)
                    ? order.displayPrompt
                    : "Добрый вечер! Согреете чем-нибудь вкусным?";
                _dialogueQueue.Add(prompt);

                _dialoguePhase = DialoguePhase.Intro;
                _dialogueSlotIndex = slotIndex;
                _scheduler.Clock.PushPause(PauseDialogue);
                if (craftStationView != null) craftStationView.SetInteractable(false);

                if (customerCounterView != null)
                {
                    customerCounterView.ShowGuest(
                        ticket.Customer,
                        CustomerMood.Neutral,
                        ticket.Patience,
                        _dialogueQueue[0],
                        string.Empty,
                        true);
                }

                RefreshCounterSlotsView();
                return;
            }

            _dialoguePhase = DialoguePhase.None;
            _dialogueSlotIndex = -1;
            EnterCraftingForSelectedGuest();
        }

        private void EnterCraftingForSelectedGuest()
        {
            ActiveGuestTicket ticket = GetSelectedTicket();
            if (ticket == null)
                return;

            OrderSpec order = GetSelectedOrder();
            int completedInGroup = _selectedSlotIndex >= 0 && _selectedSlotIndex < _slotGroupCompletedCount.Length
                ? _slotGroupCompletedCount[_selectedSlotIndex]
                : 0;
            OrderSpec activeSubOrder = GetActiveSubOrderForSlot(_selectedSlotIndex);

            string orderLine = order != null && !string.IsNullOrWhiteSpace(order.displayPrompt)
                ? order.displayPrompt
                : "Добрый вечер! Согреете чем-нибудь вкусным?";

            string hint;
            if (order != null && order.IsGroupOrder && activeSubOrder != null)
            {
                string subHint = activeSubOrder.hintSummary ?? string.Empty;
                if (activeSubOrder.wantsPastry && !string.IsNullOrEmpty(subHint) && !subHint.Contains("Выпечка"))
                    subHint += " + Выпечка";
                hint = $"Сейчас ({completedInGroup + 1}/{order.TotalItemCount}): {subHint}";
            }
            else
            {
                hint = order != null ? order.hintSummary : string.Empty;
                if (order != null && order.wantsPastry && !string.IsNullOrEmpty(hint) && !hint.Contains("Выпечка"))
                    hint += " + Выпечка";
            }

            CustomerPatienceTracker tracker = _scheduler.GetSlotPatience(_selectedSlotIndex);

            if (customerCounterView != null)
            {
                customerCounterView.ShowGuest(
                    ticket.Customer,
                    CustomerMood.Neutral,
                    ticket.Patience,
                    orderLine,
                    hint,
                    false);
                customerCounterView.UpdateGroupOrderProgress(order, completedInGroup);
                if (tracker != null)
                {
                    customerCounterView.UpdatePatience(
                        ticket.Patience,
                        tracker.HasTimer,
                        tracker.RemainingNormalized);
                }
            }

            RefreshCounterSlotsView();

            if (craftStationView != null)
            {
                craftStationView.SetInteractable(true);
                craftStationView.RefreshIngredientStocks(_stockService);
                craftStationView.SetGrindDisplay(_cup.Grind, _shopService.IsUpgradeOwned("equip_grinder_mk2"));
                craftStationView.RefreshCupVisual(_cup, true);
                craftStationView.SetLatteArtStatus(_cup.IsEligibleForLatteArt, _cup.LatteArt, _cup.LatteArtScore);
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
                ActiveGuestTicket introTicket = _dialogueSlotIndex >= 0 && _dialogueSlotIndex < _counterSlots.Length
                    ? _counterSlots[_dialogueSlotIndex]
                    : GetSelectedTicket();

                if (_dialogueIndex < _dialogueQueue.Count - 1)
                {
                    if (customerCounterView != null && introTicket != null)
                    {
                        customerCounterView.UpdateDialogueLine(
                            _dialogueQueue[_dialogueIndex],
                            CustomerMood.Thoughtful,
                            introTicket.Customer,
                            string.Empty,
                            true);
                        RefreshCounterSlotsView();
                    }
                    return;
                }

                // Last line is the order prompt -> resume shift & start crafting!
                if (_dialogueSlotIndex >= 0 && _dialogueSlotIndex < _slotNeedsIntro.Length)
                    _slotNeedsIntro[_dialogueSlotIndex] = false;

                _dialoguePhase = DialoguePhase.None;
                _dialogueSlotIndex = -1;
                _scheduler.Clock.PopPause(PauseDialogue);
                EnterCraftingForSelectedGuest();
                _scheduler.FillOpenCounterSlots();
                RefreshCounterSlotsView();
                return;
            }

            bool wasReaction = _dialoguePhase == DialoguePhase.Reaction;
            int finishedSlot = _dialogueSlotIndex;

            _dialoguePhase = DialoguePhase.None;
            _dialogueSlotIndex = -1;
            _selectedSlotIndex = -1;
            _scheduler.Clock.PopPause(PauseDialogue);

            if (wasReaction && finishedSlot >= 0 && finishedSlot < _counterSlots.Length)
            {
                if (audioController != null) audioController.PlayGuestLeave();
                ClearSlotState(finishedSlot);
                _scheduler.CompleteGuestInSlot(finishedSlot);
            }

            _scheduler.FillOpenCounterSlots();

            if (_phase != GamePhase.ShiftRunning)
                return;

            if (_dialoguePhase == DialoguePhase.None && (_selectedSlotIndex < 0 || GetSelectedTicket() == null))
            {
                int nextOccupied = FindFirstOccupiedSlot();
                if (nextOccupied >= 0)
                {
                    SelectCounterSlot(nextOccupied);
                }
                else
                {
                    if (customerCounterView != null)
                        customerCounterView.ShowEmptyCounter("За окном проплывают огни состава…");
                    if (craftStationView != null)
                    {
                        craftStationView.SetInteractable(true);
                        craftStationView.RefreshCupVisual(_cup, false);
                        craftStationView.UpdateBrewBar(_brewMiniGame, IsSimplifiedBrewing(), _cup.Base != null);
                    }
                }
            }
        }

        private void HandleHotWaterClicked()
        {
            if (_phase != GamePhase.ShiftRunning || _dialoguePhase != DialoguePhase.None)
                return;

            IngredientSO water = FindIngredientById("liq_water");
            if (water == null)
                return;

            HandleIngredientClicked(water);
        }

        private void HandleIngredientClicked(IngredientSO ingredient)
        {
            if (_phase != GamePhase.ShiftRunning || _dialoguePhase != DialoguePhase.None || ingredient == null)
                return;

            if (_stockService != null && !_stockService.HasStock(ingredient.id))
            {
                if (audioController != null) audioController.PlayServeChime(SatisfactionTier.Mismatch);
                if (floatingFeedbackView != null)
                {
                    floatingFeedbackView.SpawnBadge(
                        $"Закончилось: {ingredient.displayName} (откройте «Магазин → Закупка»)",
                        new Color(0.95f, 0.56f, 0.36f, 1f));
                }
                return;
            }

            bool added = _cup.TryAddIngredient(ingredient);
            if (!added) return;

            if (_stockService != null)
                _stockService.TryConsume(ingredient.id);

            if (audioController != null)
                audioController.PlayIngredientAdd(ingredient);

            if (ingredient.category == IngredientCategory.Base && tutorialOverlay != null)
                tutorialOverlay.NotifyBaseAdded();

            // Auto-mark foam perfect if simplified mode and milk foam was added
            if (ingredient.id == "liq_foam" && IsSimplifiedBrewing())
                _cup.SetFoamQuality(true);

            if (craftStationView != null)
            {
                craftStationView.RefreshIngredientStocks(_stockService);
                craftStationView.RefreshCupVisual(_cup, GetSelectedTicket() != null);
                craftStationView.SetLatteArtStatus(_cup.IsEligibleForLatteArt, _cup.LatteArt, _cup.LatteArtScore);
                craftStationView.UpdateBrewBar(_brewMiniGame, IsSimplifiedBrewing(), _cup.Base != null);
            }
        }

        private void HandleGrindChanged(GrindSetting grind)
        {
            if (_phase != GamePhase.ShiftRunning || _dialoguePhase != DialoguePhase.None || _brewMiniGame.IsHolding)
                return;

            _cup.SetGrind(grind);
            if (audioController != null)
                audioController.PlayGrinder();

            if (craftStationView != null)
            {
                craftStationView.SetGrindDisplay(grind, _shopService.IsUpgradeOwned("equip_grinder_mk2"));
                craftStationView.RefreshCupVisual(_cup, GetSelectedTicket() != null);
            }
        }

        private void HandleOpenLatteArt()
        {
            if (_phase != GamePhase.ShiftRunning || _dialoguePhase != DialoguePhase.None || _brewMiniGame.IsHolding)
                return;
            if (latteArtOverlayView == null || latteArtOverlayView.IsOpen)
                return;
            if (!_cup.IsEligibleForLatteArt)
                return;

            _scheduler.Clock.PushPause(PauseLatteArt);
            if (audioController != null) audioController.PlayUiClick();

            RecipeSO matched = _drinkEvaluator.FindExactRecipe(_cup, allRecipes);
            string drinkName = matched != null && !string.IsNullOrEmpty(matched.displayName)
                ? matched.displayName
                : "Кофе с молочной пенкой";

            LatteArtPattern initialPattern = _cup.LatteArt != LatteArtPattern.None
                ? _cup.LatteArt
                : LatteArtPattern.Heart;
            latteArtOverlayView.Open(drinkName, IsSimplifiedBrewing(), initialPattern);
        }

        private void HandleLatteArtCompleted(LatteArtResult result)
        {
            if (latteArtOverlayView != null)
                latteArtOverlayView.Close();
            _scheduler.Clock.PopPause(PauseLatteArt);

            _cup.SetLatteArt(result.Pattern, result.AccuracyNormalized);

            if (audioController != null)
                audioController.PlayServeChime(result.Stars >= 2 ? SatisfactionTier.Ideal : SatisfactionTier.Good);

            if (floatingFeedbackView != null)
            {
                int pct = Mathf.RoundToInt(result.AccuracyNormalized * 100f);
                Color col = result.Stars >= 2
                    ? new Color(1.0f, 0.86f, 0.44f, 1f)
                    : new Color(0.92f, 0.84f, 0.68f, 1f);
                floatingFeedbackView.SpawnBadge(
                    $"♥ {LatteArtEvaluator.GetPatternDisplayName(result.Pattern)} {pct}% · {result.RussianFeedback}",
                    col);
            }

            if (craftStationView != null)
            {
                craftStationView.RefreshCupVisual(_cup, GetSelectedTicket() != null);
                craftStationView.SetLatteArtStatus(_cup.IsEligibleForLatteArt, _cup.LatteArt, _cup.LatteArtScore);
            }
        }

        private void HandleLatteArtSkipped()
        {
            if (latteArtOverlayView != null)
                latteArtOverlayView.Close();
            _scheduler.Clock.PopPause(PauseLatteArt);
        }

        private void HandleIceToggled()
        {
            if (_phase != GamePhase.ShiftRunning || _dialoguePhase != DialoguePhase.None)
                return;
            if (!_shopService.IsIceUnlocked)
                return;

            _cup.SetIce(!_cup.HasIce);
            if (audioController != null) audioController.PlayIceClink();

            if (craftStationView != null)
            {
                craftStationView.RefreshCupVisual(_cup, GetSelectedTicket() != null);
                craftStationView.SetLatteArtStatus(_cup.IsEligibleForLatteArt, _cup.LatteArt, _cup.LatteArtScore);
            }
        }

        private void HandleBrewHoldStarted()
        {
            if (_phase != GamePhase.ShiftRunning || _dialoguePhase != DialoguePhase.None || _cup.Base == null)
                return;

            bool simplified = IsSimplifiedBrewing();
            float bonusWidth = _shopService.GetBrewSweetSpotBonus();
            bool hasGrinderMk2 = _shopService.IsUpgradeOwned("equip_grinder_mk2");
            _brewMiniGame.BeginHold(simplified, bonusWidth, _cup.Grind, hasGrinderMk2);

            if (audioController != null)
            {
                if (_shopService.IsUpgradeOwned("equip_grinder_mk2"))
                    audioController.PlayGrinder();
                audioController.PlayBrewSteam();
            }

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
                craftStationView.RefreshCupVisual(_cup, GetSelectedTicket() != null);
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
                craftStationView.RefreshCupVisual(_cup, GetSelectedTicket() != null);
                craftStationView.UpdateBrewBar(_brewMiniGame, IsSimplifiedBrewing(), _cup.Base != null);
            }
        }

        private void HandleDumpCup()
        {
            if (_phase != GamePhase.ShiftRunning || _dialoguePhase != DialoguePhase.None)
                return;

            _cup.Clear();
            _brewMiniGame.Reset();
            if (audioController != null) audioController.PlayDumpSink();

            if (craftStationView != null)
            {
                craftStationView.RefreshCupVisual(_cup, GetSelectedTicket() != null);
                craftStationView.SetLatteArtStatus(false, LatteArtPattern.None, 0f);
                craftStationView.UpdateBrewBar(_brewMiniGame, IsSimplifiedBrewing(), false);
            }
        }

        private void HandleServeCup()
        {
            if (_phase != GamePhase.ShiftRunning || _dialoguePhase != DialoguePhase.None)
                return;

            ActiveGuestTicket selectedTicket = GetSelectedTicket();
            OrderSpec rootOrder = GetSelectedOrder();
            OrderSpec activeOrder = GetActiveSubOrderForSlot(_selectedSlotIndex);
            if (selectedTicket == null || rootOrder == null || activeOrder == null || !_cup.CanServe)
                return;

            DrinkEvaluationResult eval = _drinkEvaluator.Evaluate(_cup, activeOrder, allRecipes);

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

            // Compute payout & tips (including Latte Art, Fine Grind & Dynamic Shift Event bonuses!)
            bool hasSpicedOrWarm = CupHasSpicedOrWarmProfile();
            bool hasLatteArt = _cup.HasLatteArt;
            bool isPerfectBrew = _cup.IsPerfectBrew;
            bool isHurried = selectedTicket.Patience == PatienceType.Rushed;

            int subtotal = eval.BasePrice + (eval.PastryMatched ? eval.PastryBonusPrice : 0);
            float spiceEventMult = _shiftEvents != null ? _shiftEvents.GetSpiceRevenueMultiplier(hasSpicedOrWarm) : 1f;
            if (spiceEventMult > 1.001f)
                subtotal = Mathf.RoundToInt(subtotal * spiceEventMult);

            CustomerPatienceTracker selectedPatience = _scheduler.GetSlotPatience(_selectedSlotIndex);
            float fastBonus = selectedPatience != null && selectedPatience.QualifiesForFastTip
                ? selectedPatience.FastTipBonus
                : 0f;
            float repBonus = _reputation.GetPassiveTipBonus();
            float decorBonus = _shopService.GetTotalDecorTipBonus();
            float totalTipMultiplier = eval.OrderTipMultiplier + eval.QualityTipBonus + fastBonus + repBonus + decorBonus;

            int tips = eval.Tier == SatisfactionTier.Mismatch
                ? 0
                : Mathf.RoundToInt(subtotal * Mathf.Max(0f, totalTipMultiplier));
            if (tips > 0 && _shiftEvents != null)
            {
                float eventTipMult = _shiftEvents.GetTipMultiplier(isHurried, hasLatteArt);
                if (eventTipMult > 1.001f)
                    tips = Mathf.RoundToInt(tips * eventTipMult);
            }

            // Record every served cup for Career Stats & Night Quests
            string servedDrinkLabel = matched != null && !string.IsNullOrEmpty(matched.displayName)
                ? matched.displayName
                : (_cup.Base != null ? _cup.Base.displayName : "Напиток");
            bool satisfied = eval.Tier != SatisfactionTier.Mismatch;
            if (_statsService != null)
            {
                _statsService.RecordDrinkServed(servedDrinkLabel, satisfied, isPerfectBrew, hasLatteArt, subtotal + tips + discoveryBonus);
            }
            if (_nightQuests != null)
            {
                int streakNow = _statsService != null ? _statsService.Stats.currentStreak : 0;
                _nightQuests.RecordDrinkServed(eval.Tier == SatisfactionTier.Ideal, satisfied, isPerfectBrew, hasLatteArt, hasSpicedOrWarm, streakNow);
                if (hudView != null)
                    hudView.SetJournalQuestBadge(_nightQuests.CompletedCount, _nightQuests.ActiveQuests.Count);
            }

            // Handle Multi-Item Company / Combo Order progression on the brass serving tray!
            if (rootOrder.IsGroupOrder)
            {
                int slot = _selectedSlotIndex;
                _slotGroupCompletedCount[slot]++;
                _slotGroupSubtotal[slot] += subtotal;
                _slotGroupTips[slot] += tips;
                if (eval.Tier == SatisfactionTier.Mismatch)
                    _slotGroupMismatchCount[slot]++;

                int doneCount = _slotGroupCompletedCount[slot];
                int totalItems = rootOrder.TotalItemCount;

                if (doneCount < totalItems)
                {
                    // Partial serve onto the tray — immediate reward & seamlessly advance to next drink!
                    _wallet.Add(subtotal + tips + discoveryBonus);
                    _nightRevenueCoins += subtotal;
                    _nightTipsCoins += tips;

                    if (audioController != null)
                    {
                        audioController.PlayMugServe();
                        audioController.PlayServeChime(eval.Tier);
                        audioController.PlayCoin();
                    }

                    if (floatingFeedbackView != null)
                    {
                        string stepRating = eval.Tier == SatisfactionTier.Ideal ? "✦ Идеально" : (eval.Tier == SatisfactionTier.Good ? "✓ Хорошо" : "○ Промах");
                        floatingFeedbackView.SpawnBadge(
                            $"Поднос {doneCount}/{totalItems}: {stepRating} · +₽ {subtotal + tips}",
                            eval.Tier == SatisfactionTier.Mismatch ? new Color(0.94f, 0.56f, 0.44f, 1f) : new Color(0.98f, 0.86f, 0.48f, 1f));
                        if (discoveryBonus > 0 && matched != null)
                            floatingFeedbackView.ShowRecipeDiscovered(matched.displayName);
                    }

                    _cup.Clear();
                    _brewMiniGame.Reset();
                    EnterCraftingForSelectedGuest();
                    return;
                }

                // Final drink of Company Combo completed! Award Combo Completion Bonus if zero mismatches!
                int comboBonus = 0;
                if (_slotGroupMismatchCount[slot] == 0)
                {
                    float comboRate = totalItems >= 3 ? 0.35f : 0.25f;
                    comboBonus = Mathf.RoundToInt(_slotGroupSubtotal[slot] * comboRate);
                    tips += comboBonus;
                }

                if (comboBonus > 0 && floatingFeedbackView != null)
                {
                    floatingFeedbackView.SpawnBadge(
                        $"✦ КОМБО ×{totalItems} ВЫПОЛНЕНО! +₽ {comboBonus}",
                        new Color(1.0f, 0.84f, 0.36f, 1f));
                }

                if (_slotGroupMismatchCount[slot] == 0)
                {
                    _nightQuests?.RecordComboCompleted();
                    _statsService?.RecordComboCompleted();
                    if (hudView != null && _nightQuests != null)
                        hudView.SetJournalQuestBadge(_nightQuests.CompletedCount, _nightQuests.ActiveQuests.Count);
                }
            }

            // Dynamic Shift Event: Secret Night Critic bonus
            if (_shiftEvents != null && _shiftEvents.TryConsumeCriticBonus(eval.Tier == SatisfactionTier.Ideal, out int criticCoins, out float criticRep))
            {
                tips += criticCoins;
                _reputation.SetStars(Mathf.Clamp(_reputation.Stars + criticRep, 1f, 5f));
                if (floatingFeedbackView != null)
                {
                    floatingFeedbackView.SpawnBadge(
                        $"✦ Тайный критик оценил подачу! +₽ {criticCoins} · +{criticRep:0.00} ★",
                        new Color(1.0f, 0.86f, 0.40f, 1f));
                }
            }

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
                audioController.PlayMugServe();
                audioController.PlayServeChime(eval.Tier);
                audioController.PlayCoin();
            }

            // Story reaction & progression
            CustomerSO customer = selectedTicket.Customer;
            string reactionLine = customer != null && customer.isStoryCharacter
                ? _storyService.GetReactionLine(customer, eval.Tier)
                : FormatGenericReaction(eval.Tier, customer);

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
                    _nightStoryNotes.Add(FormatStoryVisitNote(customer));
                }
            }

            if (_statsService != null)
                _statsService.EvaluateExternalMilestones(_recipeBook.DiscoveredIds.Count, CountCompletedStoryArcs());

            // Reset cup visuals and show guest reaction dialogue
            _cup.Clear();
            _brewMiniGame.Reset();
            if (craftStationView != null)
            {
                craftStationView.SetInteractable(false);
                craftStationView.RefreshCupVisual(_cup, false);
                craftStationView.SetLatteArtStatus(false, LatteArtPattern.None, 0f);
                craftStationView.UpdateBrewBar(_brewMiniGame, IsSimplifiedBrewing(), false);
            }

            string feedbackSummary = FormatServeBadge(eval.Tier, subtotal + tips, discoveryBonus, matched);
            CustomerMood reactionMood = eval.Tier == SatisfactionTier.Ideal
                ? CustomerMood.Happy
                : (eval.Tier == SatisfactionTier.Good ? CustomerMood.Neutral : CustomerMood.Tired);

            _dialoguePhase = DialoguePhase.Reaction;
            _dialogueSlotIndex = _selectedSlotIndex;
            _dialogueQueue.Clear();
            _dialogueQueue.Add(reactionLine);
            _dialogueIndex = 0;
            _scheduler.Clock.PushPause(PauseDialogue);

            if (customerCounterView != null)
            {
                customerCounterView.UpdateGroupOrderProgress(null, 0);
                customerCounterView.UpdateDialogueLine(
                    reactionLine,
                    reactionMood,
                    customer,
                    feedbackSummary,
                    true);
                RefreshCounterSlotsView();
            }
        }

        private void HandleGuestTimedOutAtSlot(int slotIndex, ActiveGuestTicket ticket)
        {
            if (ticket == null) return;
            if (audioController != null) audioController.PlayGuestLeave();
            _nightGuestsMissed++;
            _reputation.ApplyMissedGuest();
            _statsService?.RecordGuestMissed();

            bool wasSelected = slotIndex == _selectedSlotIndex;
            ClearSlotState(slotIndex);

            CustomerSO customer = ticket.Customer;
            string guestName = customer != null && !string.IsNullOrEmpty(customer.displayName)
                ? customer.displayName
                : "Пассажир";

            if (!wasSelected)
            {
                if (floatingFeedbackView != null)
                {
                    string leftVerb = IsFeminineCustomer(customer) ? "ушла" : "ушёл";
                    floatingFeedbackView.SpawnBadge(
                        $"{guestName} {leftVerb} на поезд (-0.1 ★)",
                        new Color(0.92f, 0.52f, 0.44f, 1f));
                }

                RefreshCounterSlotsView();
                return;
            }

            string byeLine = customer != null && customer.isStoryCharacter
                ? _storyService.GetTimeoutLine(customer)
                : FormatGenericTimeoutLine(customer);

            if (FindFirstOccupiedSlot() < 0)
            {
                _cup.Clear();
                _brewMiniGame.Reset();
            }

            if (craftStationView != null)
            {
                craftStationView.SetInteractable(false);
                craftStationView.RefreshCupVisual(_cup, false);
                craftStationView.UpdateBrewBar(_brewMiniGame, IsSimplifiedBrewing(), _cup.Base != null);
            }

            _dialoguePhase = DialoguePhase.Timeout;
            _dialogueSlotIndex = slotIndex;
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
                RefreshCounterSlotsView();
            }
        }

        private void HandleNightCompleted()
        {
            _phase = GamePhase.DawnSummary;
            _scheduler.Clock.PushPause(PauseDawn);

            int completedNight = Mathf.Max(1, _saveData.currentNight);
            bool isEndless = completedNight > 12;
            bool reachedFinale = completedNight == 12;

            if (_baristaJournal != null && _baristaJournal.IsOpen)
                _baristaJournal.Hide();
            if (hudView != null)
            {
                hudView.SetJournalButtonVisible(false);
                hudView.SetDynamicShiftEventBanner(false, null, null, 0f);
            }

            // Evaluate end-of-shift quests & career milestones before dawn auto-save
            _nightQuests?.EvaluateEndOfShiftQuests(_reputation.Stars);
            int totalShiftTake = _nightRevenueCoins + _nightTipsCoins + _nightDiscoveryBonusCoins;
            _statsService?.RecordShiftFinished(completedNight, totalShiftTake);
            _statsService?.EvaluateExternalMilestones(_recipeBook.DiscoveredIds.Count, CountCompletedStoryArcs());

            if (_nightQuests != null && _nightQuests.ActiveQuests.Count > 0)
            {
                _nightStoryNotes.Insert(0,
                    $"Задания смены: выполнено {_nightQuests.CompletedCount} из {_nightQuests.ActiveQuests.Count} (+₽ {_nightQuests.TotalRewardCoinsEarned})");
            }

            // Advance save to next night & auto-save immediately at dawn
            _saveData.currentNight = completedNight + 1;
            PersistSaveState();

            if (atmosphereView != null)
                atmosphereView.SetNightProgress(1f);
            if (audioController != null)
                audioController.PlayDawnChime();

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
            if (recipeBookOverlayView == null || recipeBookOverlayView.IsOpen) return;
            if (audioController != null) audioController.PlayPageFlip();

            _scheduler.Clock.PushPause(PauseRecipeBook);
            recipeBookOverlayView.Open(allRecipes, _recipeBook);
        }

        private void EnsureBaristaJournalReady()
        {
            if (_baristaJournal != null)
                return;

            Canvas rootCanvas = hudView != null ? hudView.GetComponentInParent<Canvas>() : FindFirstObjectByType<Canvas>();
            if (rootCanvas == null)
                return;

            var hostGo = new GameObject("BaristaJournalOverlayHost", typeof(RectTransform));
            hostGo.transform.SetParent(rootCanvas.transform, false);
            var rt = hostGo.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            _baristaJournal = hostGo.AddComponent<BaristaJournalOverlayView>();
            _baristaJournal.EnsureBuilt(rootCanvas.transform);
            _baristaJournal.OnCloseClicked += HandleCloseBaristaJournal;
        }

        private void HandleOpenBaristaJournal()
        {
            EnsureBaristaJournalReady();
            if (_baristaJournal == null || _baristaJournal.IsOpen)
                return;
            if (audioController != null) audioController.PlayPageFlip();

            _scheduler.Clock.PushPause(PauseJournal);
            _baristaJournal.Show(BuildBaristaJournalSnapshot(), BaristaJournalTab.Quests);
        }

        private void HandleCloseBaristaJournal()
        {
            if (_baristaJournal == null || !_baristaJournal.IsOpen)
                return;
            if (audioController != null) audioController.PlayPageFlip();

            _baristaJournal.Hide();
            _scheduler.Clock.PopPause(PauseJournal);
        }

        private void HandleNightQuestCompleted(NightQuestState quest)
        {
            if (quest == null || quest.RewardClaimed)
                return;

            quest.RewardClaimed = true;
            _wallet.Add(quest.RewardCoins);
            _statsService?.RecordQuestCompleted();

            if (audioController != null)
            {
                audioController.PlayWaxStamp();
                audioController.PlayCoin();
            }
            if (floatingFeedbackView != null)
            {
                floatingFeedbackView.SpawnBadge(
                    $"✓ Задание: {quest.Title} (+₽ {quest.RewardCoins})",
                    new Color(0.76f, 0.96f, 0.66f, 1f));
            }
            if (hudView != null && _nightQuests != null)
                hudView.SetJournalQuestBadge(_nightQuests.CompletedCount, _nightQuests.ActiveQuests.Count);
        }

        private void HandleDynamicShiftEventStarted(DynamicShiftEventInfo info)
        {
            if (info == null) return;
            if (audioController != null) audioController.PlayDawnChime();
            if (hudView != null)
                hudView.SetDynamicShiftEventBanner(true, info.Title, info.ShortRule, info.RemainingSeconds);
            if (floatingFeedbackView != null)
            {
                floatingFeedbackView.SpawnBadge(
                    $"✦ Событие ночи: {info.Title} ({info.ShortRule})",
                    new Color(1.0f, 0.86f, 0.44f, 1f));
            }
        }

        private void HandleDynamicShiftEventEnded(DynamicShiftEventInfo info)
        {
            if (hudView != null)
                hudView.SetDynamicShiftEventBanner(false, null, null, 0f);
            _statsService?.RecordShiftEventCompleted();
            if (info != null && floatingFeedbackView != null)
            {
                floatingFeedbackView.SpawnBadge(
                    $"Событие «{info.Title}» завершено",
                    new Color(0.86f, 0.80f, 0.68f, 1f));
            }
        }

        private void HandleAchievementUnlocked(BaristaAchievementDefinition ach)
        {
            if (ach == null) return;
            _wallet.Add(ach.RewardCoins);
            _nightStoryNotes.Add($"★ Открыто достижение: «{ach.Title}» (+₽ {ach.RewardCoins})");
            if (audioController != null)
            {
                audioController.PlayServeChime(SatisfactionTier.Ideal);
                audioController.PlayCoin();
            }
            if (floatingFeedbackView != null)
            {
                floatingFeedbackView.SpawnBadge(
                    $"★ Достижение: «{ach.Title}» (+₽ {ach.RewardCoins})",
                    new Color(1.0f, 0.88f, 0.42f, 1f));
            }
        }

        private bool CupHasSpicedOrWarmProfile()
        {
            if (_cup == null) return false;
            if (_cup.AddIns != null)
            {
                for (int i = 0; i < _cup.AddIns.Count; i++)
                {
                    var addIn = _cup.AddIns[i];
                    if (addIn != null && (addIn.category == IngredientCategory.AddIn && addIn.flavorVector.spice > 0))
                        return true;
                }
            }
            FlavorProfile p = _cup.ComputeFlavorProfile();
            return p.spice >= 1 || p.warmth >= 4;
        }

        private int CountCompletedStoryArcs()
        {
            if (storyCustomers == null || _storyService == null)
                return 0;
            int count = 0;
            for (int i = 0; i < storyCustomers.Count; i++)
            {
                CustomerSO c = storyCustomers[i];
                if (c == null) continue;
                int maxStages = c.dialogueStages != null && c.dialogueStages.Count > 0 ? c.dialogueStages.Count : 1;
                if (_storyService.GetStage(c.id) >= maxStages)
                    count++;
            }
            return count;
        }

        private BaristaJournalSnapshot BuildBaristaJournalSnapshot()
        {
            int nightNum = _saveData != null ? Mathf.Max(1, _saveData.currentNight) : 1;
            var snapshot = new BaristaJournalSnapshot
            {
                NightNumber = nightNum,
                IsEndless = nightNum > 12,
                Quests = new List<JournalQuestEntry>(),
                StoryGuests = new List<JournalGuestEntry>(),
                Achievements = new List<JournalAchievementEntry>()
            };

            if (_nightQuests != null)
            {
                var active = _nightQuests.ActiveQuests;
                for (int i = 0; i < active.Count; i++)
                {
                    var q = active[i];
                    snapshot.Quests.Add(new JournalQuestEntry
                    {
                        Title = q.Title,
                        Description = q.Description,
                        Current = q.Current,
                        Target = q.Target,
                        RewardCoins = q.RewardCoins,
                        IsCompleted = q.IsCompleted
                    });
                }
            }

            if (_shiftEvents != null)
            {
                var ev = _shiftEvents.ActiveEvent;
                bool activeNow = ev != null && ev.IsActive;
                snapshot.ShiftEvent = new JournalEventEntry
                {
                    HasActiveEvent = activeNow,
                    HasUpcomingEvent = !activeNow && !_shiftEvents.HasTriggeredThisNight && _shiftEvents.PlannedEventType != DynamicShiftEventType.None,
                    Title = activeNow ? ev.Title : ShiftEventDirector.GetEventTitle(_shiftEvents.PlannedEventType),
                    Description = activeNow ? ev.Description : ShiftEventDirector.GetEventDescription(_shiftEvents.PlannedEventType),
                    ShortRule = activeNow ? ev.ShortRule : ShiftEventDirector.GetEventRule(_shiftEvents.PlannedEventType),
                    RemainingSeconds = activeNow ? ev.RemainingSeconds : 0f,
                    DurationSeconds = activeNow ? ev.DurationSeconds : 0f
                };
            }

            if (storyCustomers != null)
            {
                for (int i = 0; i < storyCustomers.Count; i++)
                {
                    CustomerSO c = storyCustomers[i];
                    if (c == null) continue;
                    int stage = _storyService != null ? _storyService.GetStage(c.id) : 0;
                    int maxStages = c.dialogueStages != null && c.dialogueStages.Count > 0 ? c.dialogueStages.Count : 3;
                    bool hasMet = stage > 0;
                    var chapters = new List<string>();
                    string favHint = "Любит уютные ночные напитки";
                    string rewardName = null;
                    bool rewardUnlocked = false;

                    if (c.dialogueStages != null)
                    {
                        for (int s = 0; s < c.dialogueStages.Count; s++)
                        {
                            var st = c.dialogueStages[s];
                            if (st == null) continue;
                            if (s == 0 && st.scriptedOrder != null)
                            {
                                if (st.scriptedOrder.targetRecipe != null)
                                    favHint = st.scriptedOrder.targetRecipe.displayName;
                                else if (!string.IsNullOrEmpty(st.scriptedOrder.hintSummary))
                                    favHint = st.scriptedOrder.hintSummary;
                            }
                            if (!string.IsNullOrEmpty(st.storyRewardId))
                            {
                                rewardName = st.storyRewardId == "reward_station_cat"
                                    ? "Станционный кот Рыжик"
                                    : (st.storyRewardId == "reward_vinyl_ilya" ? "Авторская пластинка Ильи" : "Памятный подарок");
                                rewardUnlocked = _shopService != null && _shopService.IsUpgradeOwned(st.storyRewardId);
                            }
                            if (s < stage && st.introLines != null && st.introLines.Length > 0 && !string.IsNullOrWhiteSpace(st.introLines[0]))
                            {
                                chapters.Add(st.introLines[0].Trim());
                            }
                        }
                    }

                    snapshot.StoryGuests.Add(new JournalGuestEntry
                    {
                        Id = c.id,
                        DisplayName = c.displayName,
                        RoleSubtitle = c.roleSubtitle,
                        Portrait = c.GetPortrait(CustomerMood.Neutral),
                        CurrentStage = Mathf.Min(stage, maxStages),
                        MaxStages = maxStages,
                        HasMet = hasMet,
                        FavoriteHint = favHint,
                        UnlockedChapters = chapters,
                        StoryRewardName = rewardName,
                        RewardUnlocked = rewardUnlocked,
                        AccentColor = c.accentColor
                    });
                }
            }

            int discoveredRecipes = _recipeBook != null ? _recipeBook.DiscoveredIds.Count : 0;
            int completedArcs = CountCompletedStoryArcs();

            if (_statsService != null)
            {
                var st = _statsService.Stats;
                snapshot.Career = new JournalCareerSummary
                {
                    TotalDrinks = st.totalDrinksServed,
                    PerfectBrews = st.totalPerfectBrews,
                    LatteArtCount = st.totalLatteArtServed,
                    CombosCompleted = st.totalCombosCompleted,
                    QuestsCompleted = st.totalQuestsCompleted,
                    BestStreak = st.bestStreak,
                    BestShiftRevenue = st.bestShiftRevenue,
                    HighestNight = st.highestNightReached,
                    FavoriteDrink = _statsService.GetFavoriteDrinkSummary(),
                    UnlockedAchievements = _statsService.GetUnlockedCount(),
                    TotalAchievements = _statsService.TotalAchievementCount
                };

                var progressList = _statsService.GetAllAchievementProgress(discoveredRecipes, completedArcs);
                for (int i = 0; i < progressList.Count; i++)
                {
                    var p = progressList[i];
                    snapshot.Achievements.Add(new JournalAchievementEntry
                    {
                        Title = p.Definition.Title,
                        Description = p.Definition.Description,
                        Current = p.CurrentValue,
                        Target = p.Definition.TargetValue,
                        RewardCoins = p.Definition.RewardCoins,
                        IsUnlocked = p.IsUnlocked
                    });
                }
            }

            return snapshot;
        }

        private void HandleCloseRecipeBook()
        {
            if (recipeBookOverlayView == null || !recipeBookOverlayView.IsOpen) return;
            if (audioController != null) audioController.PlayPageFlip();

            recipeBookOverlayView.Close();
            _scheduler.Clock.PopPause(PauseRecipeBook);
        }

        private void HandleOpenShopDuringShift()
        {
            if (_phase != GamePhase.ShiftRunning || shopOverlayView == null || shopOverlayView.IsOpen)
                return;

            if (audioController != null) audioController.PlayClipboardOpen();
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

            if (audioController != null)
            {
                audioController.PlayShopBuy();
                audioController.PlayWaxStamp();
            }

            if (upgrade.type == UpgradeType.Ingredient && !string.IsNullOrEmpty(upgrade.targetId))
            {
                _stockService?.GrantWelcomeStockForUnlocked(upgrade.targetId);
            }
            else if (upgrade.targetId == ShopService.PastryCaseTargetId)
            {
                _stockService?.GrantWelcomeStockForAllPastries();
            }

            if (upgrade.type == UpgradeType.Music)
            {
                _saveData.selectedVinylId = upgrade.id;
                if (audioController != null) audioController.SelectVinylTrack(upgrade.id);
            }

            _scheduler.SetPatienceMultiplier(1f + _shopService.GetTotalPatienceBonusPercent());

            if (craftStationView != null)
            {
                craftStationView.RebuildIngredientButtons(allIngredients, _shopService, _stockService);
                craftStationView.SetGrindDisplay(_cup.Grind, _shopService.IsUpgradeOwned("equip_grinder_mk2"));
            }
            if (atmosphereView != null)
                atmosphereView.RefreshDecor(_shopService);
            if (shopOverlayView != null && shopOverlayView.IsOpen)
                shopOverlayView.Refresh(_wallet.Balance, _shopService.GetPurchasableUpgrades(), _shopService);

            PersistSaveState();
        }

        private void HandleRestockIngredient(IngredientSO ingredient)
        {
            if (ingredient == null || _stockService == null) return;
            if (!_stockService.TryRestockPack(ingredient, _wallet)) return;

            if (audioController != null) audioController.PlayShopBuy();
            if (craftStationView != null) craftStationView.RefreshIngredientStocks(_stockService);
            if (shopOverlayView != null && shopOverlayView.IsOpen)
                shopOverlayView.Refresh(_wallet.Balance, _shopService.GetPurchasableUpgrades(), _shopService);

            PersistSaveState();
        }

        private void HandleRestockAll()
        {
            if (_stockService == null) return;
            if (!_stockService.TryRestockAll(_shopService, _wallet)) return;

            if (audioController != null)
            {
                audioController.PlayShopBuy();
                audioController.PlayWaxStamp();
            }
            if (craftStationView != null) craftStationView.RefreshIngredientStocks(_stockService);
            if (shopOverlayView != null && shopOverlayView.IsOpen)
                shopOverlayView.Refresh(_wallet.Balance, _shopService.GetPurchasableUpgrades(), _shopService);

            PersistSaveState();
        }

        private void HandleEmergencySupply()
        {
            if (_stockService == null) return;
            if (!_stockService.TryGrantEmergencyBaseStock()) return;

            if (audioController != null) audioController.PlayClipboardOpen();
            if (floatingFeedbackView != null)
                floatingFeedbackView.SpawnBadge("+6 эспрессо · аванс поставщика (0 ₽)", new Color(0.95f, 0.84f, 0.48f, 1f));
            if (craftStationView != null) craftStationView.RefreshIngredientStocks(_stockService);
            if (shopOverlayView != null && shopOverlayView.IsOpen)
                shopOverlayView.Refresh(_wallet.Balance, _shopService.GetPurchasableUpgrades(), _shopService);

            PersistSaveState();
        }

        private void HandleOpenPauseMenu()
        {
            if (pauseOverlayRoot == null || pauseOverlayRoot.activeSelf) return;
            if (audioController != null) audioController.PlayPauseSign();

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
                if (_shiftEvents != null && _shiftEvents.ActiveEvent != null && _shiftEvents.ActiveEvent.IsActive)
                {
                    hudView.SetDynamicShiftEventBanner(
                        true,
                        _shiftEvents.ActiveEvent.Title,
                        _shiftEvents.ActiveEvent.ShortRule,
                        _shiftEvents.ActiveEvent.RemainingSeconds);
                }
            }

            if (atmosphereView != null)
                atmosphereView.SetNightProgress(_scheduler.Clock.NormalizedProgress);

            if (customerCounterView != null)
            {
                ActiveGuestTicket selected = GetSelectedTicket();
                if (selected != null && _dialoguePhase == DialoguePhase.None)
                {
                    CustomerPatienceTracker tracker = _scheduler.GetSlotPatience(_selectedSlotIndex);
                    if (tracker != null)
                    {
                        customerCounterView.UpdatePatience(
                            selected.Patience,
                            tracker.HasTimer,
                            tracker.RemainingNormalized);
                    }
                }

                RefreshCounterSlotsView();
            }
        }

        private void RefreshCounterSlotsView()
        {
            if (customerCounterView != null)
                customerCounterView.RefreshGuestSlots(_counterSlots, _selectedSlotIndex);
        }

        private ActiveGuestTicket GetSelectedTicket()
        {
            if (_selectedSlotIndex < 0 || _selectedSlotIndex >= _counterSlots.Length)
                return null;
            return _counterSlots[_selectedSlotIndex];
        }

        private OrderSpec GetSelectedOrder()
        {
            if (_selectedSlotIndex < 0 || _selectedSlotIndex >= _slotOrders.Length)
                return null;
            return _slotOrders[_selectedSlotIndex];
        }

        private OrderSpec GetActiveSubOrderForSlot(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= _slotOrders.Length)
                return null;
            OrderSpec root = _slotOrders[slotIndex];
            if (root == null) return null;
            if (!root.IsGroupOrder) return root;
            return root.GetItemAt(_slotGroupCompletedCount[slotIndex]);
        }

        private int FindFirstOccupiedSlot()
        {
            for (int i = 0; i < _counterSlots.Length; i++)
            {
                if (_counterSlots[i] != null)
                    return i;
            }
            return -1;
        }

        private void ClearSlotState(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= _counterSlots.Length)
                return;

            _counterSlots[slotIndex] = null;
            _slotOrders[slotIndex] = null;
            _slotIntroLines[slotIndex] = null;
            _slotNeedsIntro[slotIndex] = false;
            _slotGroupCompletedCount[slotIndex] = 0;
            _slotGroupSubtotal[slotIndex] = 0;
            _slotGroupTips[slotIndex] = 0;
            _slotGroupMismatchCount[slotIndex] = 0;
        }

        private void ClearAllSlotStates()
        {
            for (int i = 0; i < _counterSlots.Length; i++)
                ClearSlotState(i);
            _selectedSlotIndex = -1;
            _dialogueSlotIndex = -1;
        }

        private IngredientSO FindIngredientById(string ingredientId)
        {
            if (allIngredients == null || string.IsNullOrEmpty(ingredientId))
                return null;

            for (int i = 0; i < allIngredients.Count; i++)
            {
                IngredientSO ing = allIngredients[i];
                if (ing != null && string.Equals(ing.id, ingredientId, StringComparison.Ordinal))
                    return ing;
            }

            return null;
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
            _runtimeEndlessConfig.genericGuestCount = 6;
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

        private static bool IsFeminineCustomer(CustomerSO customer)
        {
            return GuestSpeechPersona.IsFemale(GuestSpeechPersona.Resolve(customer));
        }

        private static string FormatStoryVisitNote(CustomerSO customer)
        {
            string name = customer != null && !string.IsNullOrWhiteSpace(customer.displayName)
                ? customer.displayName
                : "Гость";
            return IsFeminineCustomer(customer)
                ? $"{name} заглянула на огонёк и поделилась историей."
                : $"{name} заглянул на огонёк и поделился историей.";
        }

        private static string FormatGenericTimeoutLine(CustomerSO customer)
        {
            switch (GuestSpeechPersona.Resolve(customer))
            {
                case GuestPersona.ElderlyWoman:
                    return "Ой, батюшки, мой поезд уже объявляют! Не успела, милок — в другой раз загляну!";
                case GuestPersona.ElderlyMan:
                    return "Эх, объявляют мой состав, дружок! Пойду к вагону — в следующий раз посидим!";
                case GuestPersona.Female:
                    return "Ой, мой поезд уже объявляют! Простите, не успеваю — обязательно загляну снова!";
                default:
                    return "Ой, мой поезд уже объявляют! Простите, не успеваю — загляну в другой раз!";
            }
        }

        private static string FormatGenericReaction(SatisfactionTier tier, CustomerSO customer = null)
        {
            GuestPersona persona = GuestSpeechPersona.Resolve(customer);
            switch (tier)
            {
                case SatisfactionTier.Ideal:
                    switch (persona)
                    {
                        case GuestPersona.ElderlyWoman:
                            return "Ах, какая благодать, милок! Прямо на душе потеплело, дай тебе бог здоровья!";
                        case GuestPersona.ElderlyMan:
                            return "Вот это мастерство, дружок! Давно такого душевного напитка не пробовал, спасибо!";
                        case GuestPersona.Female:
                            return "Боже, какой аромат и вкус! Именно то, о чём я мечтала этой ночью, спасибо!";
                        default:
                            return "Вот это вкус! Точно то, что нужно этой ночью. Спасибо большое!";
                    }
                case SatisfactionTier.Good:
                    switch (persona)
                    {
                        case GuestPersona.ElderlyWoman:
                            return "Спасибо, родной, хорошо согрел старушку! Доброй тебе смены.";
                        case GuestPersona.ElderlyMan:
                            return "Ладно сварено, голубчик, согрелся как следует. Хорошей тебе смены!";
                        case GuestPersona.Female:
                            return "Очень приятно и уютно, спасибо большое! Хорошей вам смены.";
                        default:
                            return "Очень приятно и тепло, благодарю! Хорошей смены.";
                    }
                default:
                    switch (persona)
                    {
                        case GuestPersona.ElderlyWoman:
                            return "Немного не то я загадала, милый, но всё равно спасибо за доброту и тепло.";
                        case GuestPersona.ElderlyMan:
                            return "Чуть не то я ожидал, дружок, но за тепло в такую ночь всё равно благодарю.";
                        case GuestPersona.Female:
                            return "Немного не то, что я ожидала, но всё равно спасибо за тепло.";
                        default:
                            return "Немного не то, что я ожидал, но всё равно спасибо за тепло.";
                    }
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
