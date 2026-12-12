using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace NightPlatform.UI
{
    public enum BaristaJournalTab
    {
        Quests = 0,
        GuestAlbum = 1,
        Achievements = 2
    }

    public struct JournalQuestEntry
    {
        public string Title;
        public string Description;
        public int Current;
        public int Target;
        public int RewardCoins;
        public bool IsCompleted;
    }

    public struct JournalEventEntry
    {
        public bool HasActiveEvent;
        public bool HasUpcomingEvent;
        public string Title;
        public string Description;
        public string ShortRule;
        public float RemainingSeconds;
        public float DurationSeconds;
    }

    public struct JournalGuestEntry
    {
        public string Id;
        public string DisplayName;
        public string RoleSubtitle;
        public Sprite Portrait;
        public int CurrentStage;
        public int MaxStages;
        public bool HasMet;
        public string FavoriteHint;
        public List<string> UnlockedChapters;
        public string StoryRewardName;
        public bool RewardUnlocked;
        public Color AccentColor;
    }

    public struct JournalAchievementEntry
    {
        public string Title;
        public string Description;
        public int Current;
        public int Target;
        public int RewardCoins;
        public bool IsUnlocked;
    }

    public struct JournalCareerSummary
    {
        public int TotalDrinks;
        public int PerfectBrews;
        public int LatteArtCount;
        public int CombosCompleted;
        public int QuestsCompleted;
        public int BestStreak;
        public int BestShiftRevenue;
        public int HighestNight;
        public string FavoriteDrink;
        public int UnlockedAchievements;
        public int TotalAchievements;
    }

    public sealed class BaristaJournalSnapshot
    {
        public int NightNumber;
        public bool IsEndless;
        public List<JournalQuestEntry> Quests;
        public JournalEventEntry ShiftEvent;
        public List<JournalGuestEntry> StoryGuests;
        public JournalCareerSummary Career;
        public List<JournalAchievementEntry> Achievements;
    }

    /// <summary>
    /// Option 3 ("Крафт-доска бариста и мел"):
    /// Warm oak-framed corkboard modal with dark matte chalkboard header & tabs,
    /// pinned kraft-paper quest slips with copper thumbtacks & emerald checkmark stamps,
    /// 2-column photo-postcard guest album with crimson wax-heart badges,
    /// and chalkboard career strip + embossed gold/padlock achievement stamp cards.
    /// </summary>
    public class BaristaJournalOverlayView : MonoBehaviour
    {
        // Palette — Option 3 Kraft Board & Chalkboard
        private static readonly Color BackdropDim = new Color(0.05f, 0.03f, 0.02f, 0.78f);
        private static readonly Color CorkFallbackBg = new Color(0.76f, 0.64f, 0.49f, 1f);
        private static readonly Color OakFrameBorder = new Color(0.32f, 0.19f, 0.10f, 1f);
        private static readonly Color ChalkSlateBg = new Color(0.16f, 0.19f, 0.20f, 0.98f);
        private static readonly Color ChalkTabActiveBg = new Color(0.17f, 0.21f, 0.22f, 1f);
        private static readonly Color ChalkTabInactiveBg = new Color(0.33f, 0.23f, 0.15f, 0.94f);
        private static readonly Color ChalkCreamText = new Color(0.97f, 0.94f, 0.86f, 1f);
        private static readonly Color ChalkGoldAccent = new Color(0.95f, 0.78f, 0.40f, 1f);
        private static readonly Color KraftCardFallback = new Color(0.92f, 0.85f, 0.72f, 1f);
        private static readonly Color PostcardCreamBg = new Color(0.98f, 0.95f, 0.89f, 1f);
        private static readonly Color CottonCardBg = new Color(0.97f, 0.94f, 0.87f, 1f);
        private static readonly Color CottonLockedBg = new Color(0.91f, 0.86f, 0.78f, 0.96f);
        private static readonly Color InkDark = new Color(0.19f, 0.12f, 0.07f, 1f);
        private static readonly Color InkMuted = new Color(0.42f, 0.31f, 0.22f, 1f);
        private static readonly Color CaramelTrack = new Color(0.28f, 0.20f, 0.13f, 0.30f);
        private static readonly Color CaramelFill = new Color(0.78f, 0.49f, 0.18f, 1f);
        private static readonly Color EmeraldDoneFill = new Color(0.23f, 0.54f, 0.32f, 1f);
        private static readonly Color RewardPillBg = new Color(0.89f, 0.74f, 0.42f, 1f);
        private static readonly Color CloseBtnBg = new Color(0.56f, 0.18f, 0.15f, 0.96f);
        private static readonly Color UnmetSilhouetteTint = new Color(0.14f, 0.11f, 0.09f, 0.88f);
        private static readonly Color CopperPinColor = new Color(0.76f, 0.42f, 0.20f, 1f);

        private GameObject _root;
        private RectTransform _modalPanel;
        private ModalTransitionAnimator _modalAnimator;
        private Text _headerTitleText;
        private ScrollRect _scrollRect;
        private RectTransform _contentRoot;

        private readonly Button[] _tabButtons = new Button[3];
        private readonly Image[] _tabBgImages = new Image[3];
        private readonly Text[] _tabLabelTexts = new Text[3];
        private readonly Image[] _tabUnderlineImages = new Image[3];

        // Loaded Option 3 sprites
        private Sprite _corkBoardSprite;
        private Sprite _chalkHeaderSprite;
        private Sprite _kraftCardSprite;
        private Sprite _doneStampSprite;
        private Sprite _waxHeartSprite;
        private Sprite _medalUnlockedSprite;
        private Sprite _medalLockedSprite;
        private Sprite _eventRibbonSprite;

        private BaristaJournalSnapshot _snapshot;
        private BaristaJournalTab _activeTab = BaristaJournalTab.Quests;
        private bool _built;

        public bool IsOpen => _root != null && _root.activeSelf;
        public event Action OnCloseClicked;

        public void EnsureBuilt(Transform canvasRoot)
        {
            if (_built || canvasRoot == null)
                return;

            _built = true;
            LoadSprites();
            Font font = UiFontProvider.GetFont();

            // Full-screen dim backdrop
            _root = new GameObject("BaristaJournalOverlay", typeof(RectTransform), typeof(Image));
            _root.transform.SetParent(canvasRoot, false);
            var rootRt = _root.GetComponent<RectTransform>();
            StretchFull(rootRt);
            var dimImg = _root.GetComponent<Image>();
            dimImg.color = BackdropDim;
            dimImg.raycastTarget = true;

            // Main oak-framed corkboard panel
            var panelGo = new GameObject("CorkBoardModal", typeof(RectTransform), typeof(Image), typeof(Outline));
            panelGo.transform.SetParent(_root.transform, false);
            _modalPanel = panelGo.GetComponent<RectTransform>();
            _modalPanel.anchorMin = new Vector2(0.06f, 0.05f);
            _modalPanel.anchorMax = new Vector2(0.94f, 0.95f);
            _modalPanel.offsetMin = Vector2.zero;
            _modalPanel.offsetMax = Vector2.zero;

            var panelBg = panelGo.GetComponent<Image>();
            if (_corkBoardSprite != null)
            {
                panelBg.sprite = _corkBoardSprite;
                panelBg.type = Image.Type.Simple;
                panelBg.color = Color.white;
            }
            else
            {
                panelBg.color = CorkFallbackBg;
            }

            var panelOutline = panelGo.GetComponent<Outline>();
            panelOutline.effectColor = OakFrameBorder;
            panelOutline.effectDistance = new Vector2(3f, -3f);
            panelOutline.enabled = _corkBoardSprite == null;

            _modalAnimator = panelGo.AddComponent<ModalTransitionAnimator>();

            // Inner layout container cleanly inset inside the wooden frame border!
            var innerGo = new GameObject("BoardInterior", typeof(RectTransform));
            innerGo.transform.SetParent(panelGo.transform, false);
            var innerRt = innerGo.GetComponent<RectTransform>();
            innerRt.anchorMin = new Vector2(0.036f, 0.055f);
            innerRt.anchorMax = new Vector2(0.964f, 0.945f);
            innerRt.offsetMin = Vector2.zero;
            innerRt.offsetMax = Vector2.zero;

            // 1. FIXED COMPACT CHALKBOARD HEADER (anchored top 14% of interior — NEVER stretches!)
            var headerGo = new GameObject("ChalkHeader", typeof(RectTransform), typeof(Image));
            headerGo.transform.SetParent(innerGo.transform, false);
            var headerRt = headerGo.GetComponent<RectTransform>();
            headerRt.anchorMin = new Vector2(0f, 0.865f);
            headerRt.anchorMax = new Vector2(1f, 1f);
            headerRt.offsetMin = Vector2.zero;
            headerRt.offsetMax = Vector2.zero;

            var headerImg = headerGo.GetComponent<Image>();
            if (_chalkHeaderSprite != null)
            {
                headerImg.sprite = _chalkHeaderSprite;
                headerImg.type = Image.Type.Simple;
                headerImg.color = Color.white;
            }
            else
            {
                headerImg.color = ChalkSlateBg;
            }

            var titleGo = new GameObject("TitleText", typeof(RectTransform), typeof(Text));
            titleGo.transform.SetParent(headerGo.transform, false);
            var titleRt = titleGo.GetComponent<RectTransform>();
            titleRt.anchorMin = new Vector2(0.05f, 0.08f);
            titleRt.anchorMax = new Vector2(0.80f, 0.92f);
            titleRt.offsetMin = Vector2.zero;
            titleRt.offsetMax = Vector2.zero;

            _headerTitleText = titleGo.GetComponent<Text>();
            _headerTitleText.font = font;
            _headerTitleText.fontSize = 26;
            _headerTitleText.fontStyle = FontStyle.Bold;
            _headerTitleText.resizeTextForBestFit = true;
            _headerTitleText.resizeTextMinSize = 18;
            _headerTitleText.resizeTextMaxSize = 28;
            _headerTitleText.alignment = TextAnchor.MiddleLeft;
            _headerTitleText.color = ChalkCreamText;
            _headerTitleText.raycastTarget = false;
            _headerTitleText.text = "✦  ЖУРНАЛ БАРИСТА · НОЧЬ 1";

            // Compact close button pinned top-right inside chalkboard header
            var closeGo = new GameObject("CloseButton", typeof(RectTransform), typeof(Image), typeof(Button), typeof(Outline));
            closeGo.transform.SetParent(headerGo.transform, false);
            var closeRt = closeGo.GetComponent<RectTransform>();
            closeRt.anchorMin = new Vector2(0.83f, 0.18f);
            closeRt.anchorMax = new Vector2(0.975f, 0.82f);
            closeRt.offsetMin = Vector2.zero;
            closeRt.offsetMax = Vector2.zero;

            var closeImg = closeGo.GetComponent<Image>();
            closeImg.color = CloseBtnBg;
            var closeOut = closeGo.GetComponent<Outline>();
            closeOut.effectColor = ChalkGoldAccent;
            closeOut.effectDistance = new Vector2(1.2f, -1.2f);

            var closeBtn = closeGo.GetComponent<Button>();
            closeBtn.targetGraphic = closeImg;
            closeBtn.onClick.AddListener(() =>
            {
                UiSoundFeedbackManager.Instance?.PlayClickTick();
                OnCloseClicked?.Invoke();
            });
            closeGo.AddComponent<TactileFeelAnimator>();

            var closeLbl = CreateText(closeGo.transform, "Label", "✕ Закрыть", font, 17, FontStyle.Bold, ChalkCreamText, TextAnchor.MiddleCenter);
            StretchFull(closeLbl.rectTransform);
            closeLbl.resizeTextForBestFit = true;
            closeLbl.resizeTextMinSize = 12;
            closeLbl.resizeTextMaxSize = 18;

            // 2. FIXED COMPACT TAB BAR (anchored 0.775..0.855 — 8% height!)
            var tabBarGo = new GameObject("TabBar", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            tabBarGo.transform.SetParent(innerGo.transform, false);
            var tabBarRt = tabBarGo.GetComponent<RectTransform>();
            tabBarRt.anchorMin = new Vector2(0f, 0.778f);
            tabBarRt.anchorMax = new Vector2(1f, 0.856f);
            tabBarRt.offsetMin = Vector2.zero;
            tabBarRt.offsetMax = Vector2.zero;

            var tabHlg = tabBarGo.GetComponent<HorizontalLayoutGroup>();
            tabHlg.spacing = 10f;
            tabHlg.childControlWidth = true;
            tabHlg.childControlHeight = true;
            tabHlg.childForceExpandWidth = true;
            tabHlg.childForceExpandHeight = true;

            string[] tabTitles = { "✦ Задания смены", "♥ Альбом гостей", "★ Достижения" };
            for (int i = 0; i < 3; i++)
            {
                int tabIdx = i;
                var tabGo = new GameObject($"Tab_{i}", typeof(RectTransform), typeof(Image), typeof(Button), typeof(Outline));
                tabGo.transform.SetParent(tabBarGo.transform, false);

                var bg = tabGo.GetComponent<Image>();
                bg.color = ChalkTabInactiveBg;
                var outl = tabGo.GetComponent<Outline>();
                outl.effectColor = new Color(0.86f, 0.70f, 0.36f, 0.75f);
                outl.effectDistance = new Vector2(1.2f, -1.2f);

                var btn = tabGo.GetComponent<Button>();
                btn.targetGraphic = bg;
                btn.onClick.AddListener(() => SelectTab((BaristaJournalTab)tabIdx, playSound: true));
                tabGo.AddComponent<TactileFeelAnimator>();

                var lbl = CreateText(tabGo.transform, "Label", tabTitles[i], font, 18, FontStyle.Bold, ChalkCreamText, TextAnchor.MiddleCenter);
                StretchFull(lbl.rectTransform, 6f, 4f);
                lbl.resizeTextForBestFit = true;
                lbl.resizeTextMinSize = 13;
                lbl.resizeTextMaxSize = 19;

                // Crisp gold underline indicator for active tab
                var ulGo = new GameObject("ActiveUnderline", typeof(RectTransform), typeof(Image));
                ulGo.transform.SetParent(tabGo.transform, false);
                var ulRt = ulGo.GetComponent<RectTransform>();
                ulRt.anchorMin = new Vector2(0.06f, 0f);
                ulRt.anchorMax = new Vector2(0.94f, 0.12f);
                ulRt.offsetMin = Vector2.zero;
                ulRt.offsetMax = Vector2.zero;
                var ulImg = ulGo.GetComponent<Image>();
                ulImg.color = ChalkGoldAccent;
                ulImg.raycastTarget = false;

                _tabButtons[i] = btn;
                _tabBgImages[i] = bg;
                _tabLabelTexts[i] = lbl;
                _tabUnderlineImages[i] = ulImg;
            }

            // 3. HUGE SCROLLABLE CORKBOARD VIEWPORT (anchored 0.00..0.766 — 76.6% of the entire modal!)
            var scrollGo = new GameObject("ScrollArea", typeof(RectTransform), typeof(ScrollRect));
            scrollGo.transform.SetParent(innerGo.transform, false);
            var scrollRt = scrollGo.GetComponent<RectTransform>();
            scrollRt.anchorMin = new Vector2(0f, 0f);
            scrollRt.anchorMax = new Vector2(1f, 0.766f);
            scrollRt.offsetMin = Vector2.zero;
            scrollRt.offsetMax = Vector2.zero;

            var viewportGo = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
            viewportGo.transform.SetParent(scrollGo.transform, false);
            var vpRt = viewportGo.GetComponent<RectTransform>();
            vpRt.anchorMin = new Vector2(0f, 0f);
            vpRt.anchorMax = new Vector2(0.985f, 1f);
            vpRt.offsetMin = Vector2.zero;
            vpRt.offsetMax = Vector2.zero;
            var vpImg = viewportGo.GetComponent<Image>();
            vpImg.color = new Color(0f, 0f, 0f, 0.01f);
            vpImg.raycastTarget = true;

            var contentGo = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            contentGo.transform.SetParent(viewportGo.transform, false);
            _contentRoot = contentGo.GetComponent<RectTransform>();
            _contentRoot.anchorMin = new Vector2(0f, 1f);
            _contentRoot.anchorMax = new Vector2(1f, 1f);
            _contentRoot.pivot = new Vector2(0.5f, 1f);
            _contentRoot.offsetMin = Vector2.zero;
            _contentRoot.offsetMax = Vector2.zero;

            var contentVlg = contentGo.GetComponent<VerticalLayoutGroup>();
            contentVlg.padding = new RectOffset(8, 12, 8, 16);
            contentVlg.spacing = 12f;
            contentVlg.childAlignment = TextAnchor.UpperCenter;
            contentVlg.childControlWidth = true;
            contentVlg.childControlHeight = true;
            contentVlg.childForceExpandWidth = true;
            contentVlg.childForceExpandHeight = false;

            var csf = contentGo.GetComponent<ContentSizeFitter>();
            csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // Slim vertical scrollbar on right edge
            var sbGo = new GameObject("Scrollbar", typeof(RectTransform), typeof(Image), typeof(Scrollbar));
            sbGo.transform.SetParent(scrollGo.transform, false);
            var sbRt = sbGo.GetComponent<RectTransform>();
            sbRt.anchorMin = new Vector2(0.988f, 0.01f);
            sbRt.anchorMax = new Vector2(1f, 0.99f);
            sbRt.offsetMin = Vector2.zero;
            sbRt.offsetMax = Vector2.zero;
            sbGo.GetComponent<Image>().color = new Color(0.20f, 0.13f, 0.08f, 0.35f);

            var handleGo = new GameObject("Handle", typeof(RectTransform), typeof(Image));
            handleGo.transform.SetParent(sbGo.transform, false);
            var handleRt = handleGo.GetComponent<RectTransform>();
            StretchFull(handleRt);
            var handleImg = handleGo.GetComponent<Image>();
            handleImg.color = new Color(0.46f, 0.30f, 0.16f, 0.85f);

            var scrollbar = sbGo.GetComponent<Scrollbar>();
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            scrollbar.handleRect = handleRt;
            scrollbar.targetGraphic = handleImg;

            _scrollRect = scrollGo.GetComponent<ScrollRect>();
            _scrollRect.content = _contentRoot;
            _scrollRect.viewport = vpRt;
            _scrollRect.horizontal = false;
            _scrollRect.vertical = true;
            _scrollRect.movementType = ScrollRect.MovementType.Clamped;
            _scrollRect.scrollSensitivity = 36f;
            _scrollRect.verticalScrollbar = scrollbar;
            _scrollRect.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;

            _root.SetActive(false);
        }

        public void Show(BaristaJournalSnapshot snapshot, BaristaJournalTab initialTab = BaristaJournalTab.Quests)
        {
            _snapshot = snapshot;
            if (_root == null)
                return;

            _root.transform.SetAsLastSibling();
            _root.SetActive(true);
            UpdateHeaderTitle();
            SelectTab(initialTab, playSound: false);

            if (_modalAnimator != null)
                _modalAnimator.PlayOpen();
        }

        public void RefreshIfOpen(BaristaJournalSnapshot snapshot)
        {
            _snapshot = snapshot;
            if (!IsOpen)
                return;

            float savedScroll = _scrollRect != null ? _scrollRect.verticalNormalizedPosition : 1f;
            UpdateHeaderTitle();
            RebuildActiveTab();
            if (_scrollRect != null)
                _scrollRect.verticalNormalizedPosition = savedScroll;
        }

        public void Hide()
        {
            if (_root != null)
                _root.SetActive(false);
        }

        private void LoadSprites()
        {
            _corkBoardSprite = Resources.Load<Sprite>("UI/Journal/ui_journal_cork_board");
            _chalkHeaderSprite = Resources.Load<Sprite>("UI/Journal/ui_journal_chalk_header");
            _kraftCardSprite = Resources.Load<Sprite>("UI/Journal/ui_journal_kraft_card");
            _doneStampSprite = Resources.Load<Sprite>("UI/Journal/ui_journal_done_stamp");
            _waxHeartSprite = Resources.Load<Sprite>("UI/Journal/ui_journal_wax_heart");
            _medalUnlockedSprite = Resources.Load<Sprite>("UI/Journal/ui_journal_medal_unlocked");
            _medalLockedSprite = Resources.Load<Sprite>("UI/Journal/ui_journal_medal_locked");
            _eventRibbonSprite = Resources.Load<Sprite>("UI/Journal/ui_journal_event_ribbon");
        }

        private void UpdateHeaderTitle()
        {
            if (_headerTitleText == null || _snapshot == null)
                return;

            string nightPart = _snapshot.IsEndless
                ? $"БЕСКОНЕЧНАЯ НОЧЬ {_snapshot.NightNumber}"
                : $"НОЧЬ {_snapshot.NightNumber}/12";
            _headerTitleText.text = $"✦  ЖУРНАЛ БАРИСТА · {nightPart}";
        }

        private void SelectTab(BaristaJournalTab tab, bool playSound)
        {
            if (playSound && _activeTab != tab)
                UiSoundFeedbackManager.Instance?.PlayPageFlip();

            _activeTab = tab;
            for (int i = 0; i < 3; i++)
            {
                bool active = i == (int)tab;
                if (_tabBgImages[i] != null)
                    _tabBgImages[i].color = active ? ChalkTabActiveBg : ChalkTabInactiveBg;
                if (_tabLabelTexts[i] != null)
                    _tabLabelTexts[i].color = active ? ChalkGoldAccent : ChalkCreamText;
                if (_tabUnderlineImages[i] != null)
                    _tabUnderlineImages[i].gameObject.SetActive(active);
            }

            RebuildActiveTab();
            if (_scrollRect != null)
                _scrollRect.verticalNormalizedPosition = 1f;
        }

        private void RebuildActiveTab()
        {
            if (_contentRoot == null)
                return;

            for (int i = _contentRoot.childCount - 1; i >= 0; i--)
                Destroy(_contentRoot.GetChild(i).gameObject);

            if (_snapshot == null)
                return;

            switch (_activeTab)
            {
                case BaristaJournalTab.Quests:
                    BuildQuestsTab();
                    break;
                case BaristaJournalTab.GuestAlbum:
                    BuildGuestAlbumTab();
                    break;
                case BaristaJournalTab.Achievements:
                    BuildAchievementsTab();
                    break;
            }

            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(_contentRoot);
        }

        // =========================================================================
        // TAB 1: ЗАДАНИЯ СМЕНЫ (Pinned Amber Event Ribbon + 3 Kraft-Paper Slips)
        // =========================================================================
        private void BuildQuestsTab()
        {
            Font font = UiFontProvider.GetFont();
            BuildShiftEventBannerCard(font);

            var quests = _snapshot.Quests;
            if (quests == null || quests.Count == 0)
            {
                CreateChalkSectionBanner("На эту ночь пока нет активных заданий.", font);
                return;
            }

            for (int i = 0; i < quests.Count; i++)
            {
                BuildKraftQuestSlip(quests[i], font);
            }
        }

        private void BuildShiftEventBannerCard(Font font)
        {
            var ev = _snapshot.ShiftEvent;
            var cardGo = new GameObject("ShiftEventCard", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            cardGo.transform.SetParent(_contentRoot, false);

            var le = cardGo.GetComponent<LayoutElement>();
            le.minHeight = 96f;
            le.preferredHeight = 104f;

            var bg = cardGo.GetComponent<Image>();
            if (_eventRibbonSprite != null)
            {
                bg.sprite = _eventRibbonSprite;
                bg.type = Image.Type.Simple;
                bg.color = ev.HasActiveEvent ? Color.white : new Color(0.92f, 0.87f, 0.79f, 0.92f);
            }
            else
            {
                bg.color = ev.HasActiveEvent ? new Color(0.95f, 0.82f, 0.54f, 1f) : KraftCardFallback;
            }

            var hlg = cardGo.GetComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(46, 46, 12, 12);
            hlg.spacing = 14f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            var textCol = new GameObject("TextCol", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            textCol.transform.SetParent(cardGo.transform, false);
            textCol.GetComponent<LayoutElement>().flexibleWidth = 1f;
            var vlg = textCol.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 4f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandHeight = false;

            string heading;
            string body;
            string badgeText;
            Color badgeColor;

            if (ev.HasActiveEvent)
            {
                int secs = Mathf.Max(0, Mathf.CeilToInt(ev.RemainingSeconds));
                heading = $"✦ СОБЫТИЕ НОЧИ: {ev.Title}";
                body = !string.IsNullOrEmpty(ev.ShortRule) ? $"{ev.Description} ({ev.ShortRule})" : ev.Description;
                badgeText = $"Осталось {secs} сек";
                badgeColor = new Color(0.68f, 0.24f, 0.12f, 1f);
            }
            else if (ev.HasUpcomingEvent)
            {
                heading = "✦ СОБЫТИЕ НОЧИ — ОЖИДАЕТСЯ ПО ХОДУ СМЕНЫ";
                body = !string.IsNullOrEmpty(ev.Title)
                    ? $"По прогнозу диспетчера возможен «{ev.Title}» — держите стойку наготове!"
                    : "Диспетчер передаст объявление, когда ночь войдёт в разгар.";
                badgeText = "Скоро";
                badgeColor = new Color(0.45f, 0.30f, 0.16f, 1f);
            }
            else
            {
                heading = "✦ СОБЫТИЕ НОЧИ — СПОКОЙНАЯ СМЕНА";
                body = "Ночное событие этой смены уже завершилось. Дорабатываем до рассвета в уютном ритме.";
                badgeText = "Завершено";
                badgeColor = EmeraldDoneFill;
            }

            var hTxt = CreateText(textCol.transform, "Heading", heading, font, 18, FontStyle.Bold, InkDark, TextAnchor.MiddleLeft);
            hTxt.gameObject.AddComponent<LayoutElement>().minHeight = 24f;
            var bTxt = CreateText(textCol.transform, "Body", body, font, 15, FontStyle.Italic, InkMuted, TextAnchor.UpperLeft);
            bTxt.horizontalOverflow = HorizontalWrapMode.Wrap;
            bTxt.gameObject.AddComponent<LayoutElement>().minHeight = 36f;

            // Right status badge pill
            var pillGo = new GameObject("StatusPill", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            pillGo.transform.SetParent(cardGo.transform, false);
            var pLe = pillGo.GetComponent<LayoutElement>();
            pLe.minWidth = 148f;
            pLe.preferredWidth = 158f;
            pLe.minHeight = 38f;
            pLe.preferredHeight = 38f;
            pillGo.GetComponent<Image>().color = badgeColor;
            var pTxt = CreateText(pillGo.transform, "Text", badgeText, font, 15, FontStyle.Bold, ChalkCreamText, TextAnchor.MiddleCenter);
            StretchFull(pTxt.rectTransform, 6f, 2f);
        }

        private void BuildKraftQuestSlip(JournalQuestEntry q, Font font)
        {
            var cardGo = new GameObject("KraftQuestSlip", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            cardGo.transform.SetParent(_contentRoot, false);

            var le = cardGo.GetComponent<LayoutElement>();
            le.minHeight = 114f;
            le.preferredHeight = 118f;

            var bg = cardGo.GetComponent<Image>();
            if (_kraftCardSprite != null)
            {
                bg.sprite = _kraftCardSprite;
                bg.type = Image.Type.Simple;
                bg.color = q.IsCompleted ? new Color(0.95f, 0.99f, 0.93f, 1f) : Color.white;
            }
            else
            {
                bg.color = KraftCardFallback;
            }

            var hlg = cardGo.GetComponent<HorizontalLayoutGroup>();
            // Generous top padding (26px) so the copper thumbtack sits neatly above the title!
            hlg.padding = new RectOffset(28, 28, 26, 14);
            hlg.spacing = 16f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            // Left column: Title + Description + Caramel Progress Bar
            var infoCol = new GameObject("InfoCol", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            infoCol.transform.SetParent(cardGo.transform, false);
            infoCol.GetComponent<LayoutElement>().flexibleWidth = 1f;
            var vlg = infoCol.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 6f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandHeight = false;

            var tTxt = CreateText(infoCol.transform, "Title", q.Title, font, 20, FontStyle.Bold, InkDark, TextAnchor.MiddleLeft);
            tTxt.gameObject.AddComponent<LayoutElement>().minHeight = 25f;

            var dTxt = CreateText(infoCol.transform, "Desc", q.Description, font, 15, FontStyle.Normal, InkMuted, TextAnchor.MiddleLeft);
            dTxt.horizontalOverflow = HorizontalWrapMode.Wrap;
            dTxt.gameObject.AddComponent<LayoutElement>().minHeight = 20f;

            float progress01 = q.Target > 0 ? Mathf.Clamp01((float)q.Current / q.Target) : (q.IsCompleted ? 1f : 0f);
            BuildProgressBar(infoCol.transform, progress01, $"{Mathf.Min(q.Current, q.Target)} / {q.Target}", q.IsCompleted, font);

            // Right column: Reward Coin Pill + Emerald Stamp when completed
            var rightCol = new GameObject("RightCol", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            rightCol.transform.SetParent(cardGo.transform, false);
            var rLe = rightCol.GetComponent<LayoutElement>();
            rLe.minWidth = q.IsCompleted ? 172f : 112f;
            rLe.preferredWidth = q.IsCompleted ? 180f : 118f;
            rLe.minHeight = 68f;
            var rHlg = rightCol.GetComponent<HorizontalLayoutGroup>();
            rHlg.spacing = 10f;
            rHlg.childAlignment = TextAnchor.MiddleRight;
            rHlg.childControlWidth = true;
            rHlg.childControlHeight = true;
            rHlg.childForceExpandWidth = false;
            rHlg.childForceExpandHeight = false;

            var rewardPill = new GameObject("RewardPill", typeof(RectTransform), typeof(Image), typeof(LayoutElement), typeof(Outline));
            rewardPill.transform.SetParent(rightCol.transform, false);
            var rpLe = rewardPill.GetComponent<LayoutElement>();
            rpLe.minWidth = 96f;
            rpLe.preferredWidth = 104f;
            rpLe.minHeight = 40f;
            rpLe.preferredHeight = 40f;
            rewardPill.GetComponent<Image>().color = RewardPillBg;
            var rpOut = rewardPill.GetComponent<Outline>();
            rpOut.effectColor = new Color(0.55f, 0.36f, 0.14f, 0.85f);
            rpOut.effectDistance = new Vector2(1.2f, -1.2f);
            var rpTxt = CreateText(rewardPill.transform, "RewardText", $"+{q.RewardCoins} ₽", font, 17, FontStyle.Bold, InkDark, TextAnchor.MiddleCenter);
            StretchFull(rpTxt.rectTransform);

            if (q.IsCompleted)
            {
                var stampGo = new GameObject("DoneStamp", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
                stampGo.transform.SetParent(rightCol.transform, false);
                var sLe = stampGo.GetComponent<LayoutElement>();
                sLe.minWidth = 64f;
                sLe.preferredWidth = 64f;
                sLe.minHeight = 64f;
                sLe.preferredHeight = 64f;
                var sImg = stampGo.GetComponent<Image>();
                if (_doneStampSprite != null)
                {
                    sImg.sprite = _doneStampSprite;
                    sImg.preserveAspect = true;
                    sImg.color = Color.white;
                }
                else
                {
                    sImg.color = EmeraldDoneFill;
                }
            }
        }

        // =========================================================================
        // TAB 2: АЛЬБОМ ГОСТЕЙ (Chalkboard Counter + 2-Column Pinned Photo Postcards)
        // =========================================================================
        private void BuildGuestAlbumTab()
        {
            Font font = UiFontProvider.GetFont();
            var guests = _snapshot.StoryGuests;
            int total = guests != null ? guests.Count : 0;
            int met = 0;
            int finished = 0;
            if (guests != null)
            {
                for (int i = 0; i < guests.Count; i++)
                {
                    if (guests[i].HasMet) met++;
                    if (guests[i].MaxStages > 0 && guests[i].CurrentStage >= guests[i].MaxStages) finished++;
                }
            }

            CreateChalkSectionBanner(
                $"Постоянные гости перрона  ·  Встречено {met} из {total}  ·  Историй завершено: {finished}",
                font);

            if (guests == null || guests.Count == 0)
                return;

            // Render neatly in 2-column postcard rows!
            for (int i = 0; i < guests.Count; i += 2)
            {
                var rowGo = new GameObject($"GuestRow_{i}", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
                rowGo.transform.SetParent(_contentRoot, false);
                var rLe = rowGo.GetComponent<LayoutElement>();
                rLe.minHeight = 148f;

                var hlg = rowGo.GetComponent<HorizontalLayoutGroup>();
                hlg.spacing = 12f;
                hlg.childControlWidth = true;
                hlg.childControlHeight = true;
                hlg.childForceExpandWidth = true;
                hlg.childForceExpandHeight = true;

                BuildGuestPostcard(rowGo.transform, guests[i], font);
                if (i + 1 < guests.Count)
                {
                    BuildGuestPostcard(rowGo.transform, guests[i + 1], font);
                }
                else
                {
                    var spacer = new GameObject("EmptySpacer", typeof(RectTransform), typeof(LayoutElement));
                    spacer.transform.SetParent(rowGo.transform, false);
                    spacer.GetComponent<LayoutElement>().flexibleWidth = 1f;
                }
            }
        }

        private void BuildGuestPostcard(Transform parent, JournalGuestEntry g, Font font)
        {
            var cardGo = new GameObject($"Postcard_{g.Id}", typeof(RectTransform), typeof(Image), typeof(Outline), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            cardGo.transform.SetParent(parent, false);
            cardGo.GetComponent<LayoutElement>().minHeight = 148f;

            var bg = cardGo.GetComponent<Image>();
            bg.color = g.HasMet ? PostcardCreamBg : new Color(0.93f, 0.89f, 0.82f, 0.96f);

            var outl = cardGo.GetComponent<Outline>();
            outl.effectColor = new Color(0.48f, 0.34f, 0.22f, 0.70f);
            outl.effectDistance = new Vector2(1.5f, -1.5f);

            var hlg = cardGo.GetComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(12, 12, 12, 12);
            hlg.spacing = 12f;
            hlg.childAlignment = TextAnchor.UpperLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            // Left portrait Polaroid frame with crimson wax heart badge in bottom-right corner
            var frameGo = new GameObject("PhotoFrame", typeof(RectTransform), typeof(Image), typeof(Outline), typeof(LayoutElement));
            frameGo.transform.SetParent(cardGo.transform, false);
            var fLe = frameGo.GetComponent<LayoutElement>();
            fLe.minWidth = 96f;
            fLe.preferredWidth = 96f;
            fLe.minHeight = 114f;
            fLe.preferredHeight = 114f;
            frameGo.GetComponent<Image>().color = new Color(0.24f, 0.17f, 0.12f, 1f);
            var fOut = frameGo.GetComponent<Outline>();
            fOut.effectColor = new Color(0.84f, 0.76f, 0.62f, 1f);
            fOut.effectDistance = new Vector2(2f, -2f);

            var pGo = new GameObject("Portrait", typeof(RectTransform), typeof(Image));
            pGo.transform.SetParent(frameGo.transform, false);
            StretchFull(pGo.GetComponent<RectTransform>(), 4f, 4f);
            var pImg = pGo.GetComponent<Image>();
            pImg.sprite = g.Portrait;
            pImg.preserveAspect = true;
            pImg.color = g.HasMet ? Color.white : UnmetSilhouetteTint;

            // Small copper pin dot at top-center of photo
            var pinGo = new GameObject("Pin", typeof(RectTransform), typeof(Image));
            pinGo.transform.SetParent(frameGo.transform, false);
            var pinRt = pinGo.GetComponent<RectTransform>();
            pinRt.anchorMin = new Vector2(0.42f, 0.90f);
            pinRt.anchorMax = new Vector2(0.58f, 1.04f);
            pinRt.offsetMin = Vector2.zero;
            pinRt.offsetMax = Vector2.zero;
            pinGo.GetComponent<Image>().color = CopperPinColor;

            // Crimson wax heart friendship seal at bottom-right of photo
            var heartGo = new GameObject("WaxHeartSeal", typeof(RectTransform), typeof(Image));
            heartGo.transform.SetParent(frameGo.transform, false);
            var hRt = heartGo.GetComponent<RectTransform>();
            hRt.anchorMin = new Vector2(0.62f, -0.04f);
            hRt.anchorMax = new Vector2(1.06f, 0.34f);
            hRt.offsetMin = Vector2.zero;
            hRt.offsetMax = Vector2.zero;
            var hImg = heartGo.GetComponent<Image>();
            if (_waxHeartSprite != null)
            {
                hImg.sprite = _waxHeartSprite;
                hImg.preserveAspect = true;
                hImg.color = g.HasMet ? Color.white : new Color(0.55f, 0.45f, 0.42f, 0.80f);
            }
            else
            {
                hImg.color = new Color(0.75f, 0.18f, 0.18f, 1f);
            }
            var hLbl = CreateText(heartGo.transform, "Stage", $"{g.CurrentStage}", font, 13, FontStyle.Bold, ChalkCreamText, TextAnchor.MiddleCenter);
            StretchFull(hLbl.rectTransform);

            // Right info column
            var infoCol = new GameObject("Info", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            infoCol.transform.SetParent(cardGo.transform, false);
            infoCol.GetComponent<LayoutElement>().flexibleWidth = 1f;
            var vlg = infoCol.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 4f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandHeight = false;

            string displayTitle = g.HasMet ? g.DisplayName : "Незнакомый пассажир";
            var nameTxt = CreateText(infoCol.transform, "Name", displayTitle, font, 17, FontStyle.Bold, InkDark, TextAnchor.MiddleLeft);
            nameTxt.gameObject.AddComponent<LayoutElement>().minHeight = 22f;

            string heartsLine = BuildHeartsString(g.CurrentStage, g.MaxStages);
            var roleTxt = CreateText(infoCol.transform, "Role", $"{g.RoleSubtitle}  ·  {heartsLine}", font, 13, FontStyle.Italic, InkMuted, TextAnchor.MiddleLeft);
            roleTxt.supportRichText = true;
            roleTxt.horizontalOverflow = HorizontalWrapMode.Wrap;
            roleTxt.gameObject.AddComponent<LayoutElement>().minHeight = 18f;

            string favLine = !string.IsNullOrEmpty(g.FavoriteHint) ? $"Вкус: {g.FavoriteHint}" : "Вкус: уточняется";
            var favTxt = CreateText(infoCol.transform, "Fav", favLine, font, 13, FontStyle.Bold, new Color(0.45f, 0.25f, 0.11f, 1f), TextAnchor.MiddleLeft);
            favTxt.horizontalOverflow = HorizontalWrapMode.Wrap;
            favTxt.gameObject.AddComponent<LayoutElement>().minHeight = 18f;

            string chapterText;
            if (g.UnlockedChapters != null && g.UnlockedChapters.Count > 0)
            {
                string latest = g.UnlockedChapters[g.UnlockedChapters.Count - 1];
                if (latest.Length > 92) latest = latest.Substring(0, 89) + "…";
                chapterText = $"«{latest}»";
            }
            else
            {
                chapterText = "Ещё не заходил на перрон — ждите на ночных рейсах.";
            }

            var chapTxt = CreateText(infoCol.transform, "Chapter", chapterText, font, 12, FontStyle.Italic, InkMuted, TextAnchor.UpperLeft);
            chapTxt.horizontalOverflow = HorizontalWrapMode.Wrap;
            chapTxt.gameObject.AddComponent<LayoutElement>().minHeight = 36f;

            if (!string.IsNullOrEmpty(g.StoryRewardName))
            {
                string rewPrefix = g.RewardUnlocked ? "★ Подарок получен: " : "Подарок за дружбу: ";
                Color rewColor = g.RewardUnlocked ? EmeraldDoneFill : new Color(0.54f, 0.36f, 0.14f, 1f);
                var rewTxt = CreateText(infoCol.transform, "Reward", rewPrefix + g.StoryRewardName, font, 12, FontStyle.Bold, rewColor, TextAnchor.MiddleLeft);
                rewTxt.gameObject.AddComponent<LayoutElement>().minHeight = 16f;
            }
        }

        // =========================================================================
        // TAB 3: ДОСТИЖЕНИЯ И СТАТИСТИКА (Chalkboard Stats Strip + 2-Column Stamp Cards)
        // =========================================================================
        private void BuildAchievementsTab()
        {
            Font font = UiFontProvider.GetFont();
            var c = _snapshot.Career;

            // Compact dark espresso chalkboard career stats panel
            var statsPanel = new GameObject("ChalkCareerPanel", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            statsPanel.transform.SetParent(_contentRoot, false);
            var spLe = statsPanel.GetComponent<LayoutElement>();
            spLe.minHeight = 128f;

            var spImg = statsPanel.GetComponent<Image>();
            spImg.color = ChalkSlateBg;
            var spOut = statsPanel.AddComponent<Outline>();
            spOut.effectColor = ChalkGoldAccent;
            spOut.effectDistance = new Vector2(1.5f, -1.5f);

            var spVlg = statsPanel.GetComponent<VerticalLayoutGroup>();
            spVlg.padding = new RectOffset(14, 14, 10, 12);
            spVlg.spacing = 8f;
            spVlg.childControlWidth = true;
            spVlg.childControlHeight = true;
            spVlg.childForceExpandHeight = false;

            var hdr = CreateText(statsPanel.transform, "StatsTitle",
                $"✦ КАРЬЕРА БАРИСТА  ·  РЕКОРДНАЯ НОЧЬ: {Mathf.Max(1, c.HighestNight)}  ·  ОТКРЫТО ДОСТИЖЕНИЙ: {c.UnlockedAchievements} ИЗ {c.TotalAchievements}",
                font, 15, FontStyle.Bold, ChalkGoldAccent, TextAnchor.MiddleCenter);
            hdr.gameObject.AddComponent<LayoutElement>().minHeight = 22f;

            BuildStatRow(statsPanel.transform, font,
                ("Всего напитков", c.TotalDrinks.ToString()),
                ("Идеальный пролив", c.PerfectBrews.ToString()),
                ("Латте-арт", c.LatteArtCount.ToString()),
                ("Комбо-заказы", c.CombosCompleted.ToString()));

            BuildStatRow(statsPanel.transform, font,
                ("Лучшая серия", c.BestStreak.ToString()),
                ("Заданий выполнено", c.QuestsCompleted.ToString()),
                ("Лучшая смена", $"{c.BestShiftRevenue} ₽"),
                ("Любимый напиток", string.IsNullOrEmpty(c.FavoriteDrink) ? "—" : c.FavoriteDrink));

            var achievements = _snapshot.Achievements;
            if (achievements == null || achievements.Count == 0)
                return;

            // 2-column embossed cotton-paper achievement stamp cards!
            for (int i = 0; i < achievements.Count; i += 2)
            {
                var rowGo = new GameObject($"AchRow_{i}", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
                rowGo.transform.SetParent(_contentRoot, false);
                rowGo.GetComponent<LayoutElement>().minHeight = 104f;

                var hlg = rowGo.GetComponent<HorizontalLayoutGroup>();
                hlg.spacing = 12f;
                hlg.childControlWidth = true;
                hlg.childControlHeight = true;
                hlg.childForceExpandWidth = true;
                hlg.childForceExpandHeight = true;

                BuildAchievementStampCard(rowGo.transform, achievements[i], font);
                if (i + 1 < achievements.Count)
                {
                    BuildAchievementStampCard(rowGo.transform, achievements[i + 1], font);
                }
                else
                {
                    var spacer = new GameObject("EmptySpacer", typeof(RectTransform), typeof(LayoutElement));
                    spacer.transform.SetParent(rowGo.transform, false);
                    spacer.GetComponent<LayoutElement>().flexibleWidth = 1f;
                }
            }
        }

        private void BuildStatRow(Transform parent, Font font, params (string label, string value)[] items)
        {
            var rowGo = new GameObject("StatRow", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            rowGo.transform.SetParent(parent, false);
            rowGo.GetComponent<LayoutElement>().minHeight = 42f;
            var hlg = rowGo.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 8f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            for (int i = 0; i < items.Length; i++)
            {
                var tile = new GameObject($"Tile_{i}", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup));
                tile.transform.SetParent(rowGo.transform, false);
                tile.GetComponent<Image>().color = new Color(0.24f, 0.27f, 0.28f, 0.85f);
                var vlg = tile.GetComponent<VerticalLayoutGroup>();
                vlg.padding = new RectOffset(6, 6, 4, 4);
                vlg.spacing = 1f;
                vlg.childAlignment = TextAnchor.MiddleCenter;
                vlg.childControlWidth = true;
                vlg.childControlHeight = true;

                var valTxt = CreateText(tile.transform, "Val", items[i].value, font, 16, FontStyle.Bold, ChalkCreamText, TextAnchor.MiddleCenter);
                valTxt.resizeTextForBestFit = true;
                valTxt.resizeTextMinSize = 11;
                valTxt.resizeTextMaxSize = 17;

                var lblTxt = CreateText(tile.transform, "Lbl", items[i].label, font, 11, FontStyle.Normal, new Color(0.80f, 0.77f, 0.69f, 0.92f), TextAnchor.MiddleCenter);
                lblTxt.resizeTextForBestFit = true;
                lblTxt.resizeTextMinSize = 9;
                lblTxt.resizeTextMaxSize = 12;
            }
        }

        private void BuildAchievementStampCard(Transform parent, JournalAchievementEntry a, Font font)
        {
            var cardGo = new GameObject("AchStampCard", typeof(RectTransform), typeof(Image), typeof(Outline), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            cardGo.transform.SetParent(parent, false);
            cardGo.GetComponent<LayoutElement>().minHeight = 104f;

            cardGo.GetComponent<Image>().color = a.IsUnlocked ? CottonCardBg : CottonLockedBg;
            var outl = cardGo.GetComponent<Outline>();
            outl.effectColor = a.IsUnlocked
                ? new Color(0.82f, 0.60f, 0.22f, 0.95f)
                : new Color(0.54f, 0.44f, 0.34f, 0.55f);
            outl.effectDistance = new Vector2(1.6f, -1.6f);

            var hlg = cardGo.GetComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(12, 12, 10, 10);
            hlg.spacing = 12f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            // Left embossed medallion sprite (gold cup if unlocked, bronze padlock if locked!)
            var medalGo = new GameObject("Medal", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            medalGo.transform.SetParent(cardGo.transform, false);
            var mLe = medalGo.GetComponent<LayoutElement>();
            mLe.minWidth = 68f;
            mLe.preferredWidth = 68f;
            mLe.minHeight = 68f;
            mLe.preferredHeight = 68f;
            var mImg = medalGo.GetComponent<Image>();
            Sprite medalSp = a.IsUnlocked ? _medalUnlockedSprite : _medalLockedSprite;
            if (medalSp != null)
            {
                mImg.sprite = medalSp;
                mImg.preserveAspect = true;
                mImg.color = Color.white;
            }
            else
            {
                mImg.color = a.IsUnlocked ? ChalkGoldAccent : InkMuted;
            }

            // Right details column
            var colGo = new GameObject("Details", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            colGo.transform.SetParent(cardGo.transform, false);
            colGo.GetComponent<LayoutElement>().flexibleWidth = 1f;
            var vlg = colGo.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 4f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandHeight = false;

            var topRow = new GameObject("TopRow", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            topRow.transform.SetParent(colGo.transform, false);
            topRow.GetComponent<LayoutElement>().minHeight = 22f;
            var tHlg = topRow.GetComponent<HorizontalLayoutGroup>();
            tHlg.spacing = 6f;
            tHlg.childControlWidth = true;
            tHlg.childControlHeight = true;
            tHlg.childForceExpandWidth = false;

            string titlePrefix = a.IsUnlocked ? "★ " : "";
            var titleTxt = CreateText(topRow.transform, "Title", titlePrefix + a.Title, font, 16, FontStyle.Bold, a.IsUnlocked ? InkDark : InkMuted, TextAnchor.MiddleLeft);
            titleTxt.resizeTextForBestFit = true;
            titleTxt.resizeTextMinSize = 12;
            titleTxt.resizeTextMaxSize = 16;
            titleTxt.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

            var badgeGo = new GameObject("RewardBadge", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            badgeGo.transform.SetParent(topRow.transform, false);
            var bLe = badgeGo.GetComponent<LayoutElement>();
            bLe.minWidth = a.IsUnlocked ? 82f : 64f;
            bLe.preferredWidth = a.IsUnlocked ? 88f : 68f;
            bLe.minHeight = 22f;
            badgeGo.GetComponent<Image>().color = a.IsUnlocked ? EmeraldDoneFill : RewardPillBg;
            var bTxt = CreateText(badgeGo.transform, "Txt", a.IsUnlocked ? "★ Открыто" : $"+{a.RewardCoins} ₽", font, 12, FontStyle.Bold, a.IsUnlocked ? ChalkCreamText : InkDark, TextAnchor.MiddleCenter);
            StretchFull(bTxt.rectTransform, 3f, 1f);

            var descTxt = CreateText(colGo.transform, "Desc", a.Description, font, 13, FontStyle.Normal, InkMuted, TextAnchor.MiddleLeft);
            descTxt.horizontalOverflow = HorizontalWrapMode.Wrap;
            descTxt.gameObject.AddComponent<LayoutElement>().minHeight = 18f;

            float prog = a.Target > 0 ? Mathf.Clamp01((float)a.Current / a.Target) : (a.IsUnlocked ? 1f : 0f);
            BuildProgressBar(colGo.transform, prog, $"{Mathf.Min(a.Current, a.Target)} / {a.Target}", a.IsUnlocked, font);
        }

        // =========================================================================
        // HELPERS
        // =========================================================================
        private void CreateChalkSectionBanner(string text, Font font)
        {
            var banner = new GameObject("ChalkBanner", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            banner.transform.SetParent(_contentRoot, false);
            var le = banner.GetComponent<LayoutElement>();
            le.minHeight = 36f;
            le.preferredHeight = 38f;
            banner.GetComponent<Image>().color = ChalkSlateBg;
            var txt = CreateText(banner.transform, "Text", text, font, 15, FontStyle.Bold, ChalkCreamText, TextAnchor.MiddleCenter);
            StretchFull(txt.rectTransform, 12f, 2f);
        }

        private static void BuildProgressBar(Transform parent, float progress01, string label, bool completed, Font font)
        {
            var track = new GameObject("ProgressTrack", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            track.transform.SetParent(parent, false);
            var le = track.GetComponent<LayoutElement>();
            le.minHeight = 20f;
            le.preferredHeight = 20f;
            track.GetComponent<Image>().color = CaramelTrack;

            var fill = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fill.transform.SetParent(track.transform, false);
            var fRt = fill.GetComponent<RectTransform>();
            fRt.anchorMin = Vector2.zero;
            fRt.anchorMax = new Vector2(Mathf.Clamp01(progress01), 1f);
            fRt.offsetMin = Vector2.zero;
            fRt.offsetMax = Vector2.zero;
            fill.GetComponent<Image>().color = completed ? EmeraldDoneFill : CaramelFill;

            var lbl = CreateText(track.transform, "ProgressText", label, font, 12, FontStyle.Bold,
                progress01 > 0.45f ? ChalkCreamText : InkDark, TextAnchor.MiddleCenter);
            StretchFull(lbl.rectTransform);
        }

        private static string BuildHeartsString(int current, int max)
        {
            int total = Mathf.Clamp(max > 0 ? max : 3, 1, 5);
            int filled = Mathf.Clamp(current, 0, total);
            string solid = filled > 0 ? $"<color=#B82D24>{new string('♥', filled)}</color>" : string.Empty;
            string empty = filled < total ? $"<color=#9B8572>{new string('♡', total - filled)}</color>" : string.Empty;
            return solid + empty;
        }

        private static Text CreateText(Transform parent, string name, string content, Font font, int size, FontStyle style, Color color, TextAnchor align)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var txt = go.GetComponent<Text>();
            txt.font = font;
            txt.fontSize = size;
            txt.fontStyle = style;
            txt.color = color;
            txt.alignment = align;
            txt.raycastTarget = false;
            txt.text = content;
            return txt;
        }

        private static void StretchFull(RectTransform rt, float padX = 0f, float padY = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(padX, padY);
            rt.offsetMax = new Vector2(-padX, -padY);
        }
    }
}
