using System;
using System.Collections.Generic;
using System.Text;
using NightPlatform.Data;
using NightPlatform.Shift;
using UnityEngine;
using UnityEngine.UI;

namespace NightPlatform.UI
{
    public class CustomerCounterView : MonoBehaviour
    {
        [Serializable]
        public class CounterGuestSlotUI
        {
            public GameObject slotRoot;
            public Button selectButton;
            public Image selectionHighlight;
            public Image portraitImage;
            public Image fallbackBadge;
            public Text initialsText;
            public Text nameText;
            public Image miniPatienceRingFill;
            public GameObject miniRelaxedBadge;
        }

        private sealed class SlotAnimState
        {
            public bool Occupied;
            public bool IsSelected;
            public bool IsUrgentPatience;

            public bool HasCapturedPortraitRest;
            public Vector2 PortraitRestPos;
            public Vector3 PortraitRestScale = Vector3.one;
            public Quaternion PortraitRestRot = Quaternion.identity;

            public bool HasCapturedFallbackRest;
            public Vector2 FallbackRestPos;
            public Vector3 FallbackRestScale = Vector3.one;
            public Quaternion FallbackRestRot = Quaternion.identity;

            public Color TargetPortraitColor = Color.white;
            public Color TargetFallbackColor = Color.white;

            public bool ArrivalActive;
            public float ArrivalElapsed;
            public float ArrivalStartOffsetX;
            public Sprite LastPortraitSprite;

            public Image NameplateImage;
            public bool HasCheckedNameplate;

            public float IdleTime;
            public float PhaseOffset;
            public float FrequencyMultiplier = 1f;

            public bool ReactionActive;
            public float ReactionElapsed;
            public float ReactionDuration = 0.52f;
            public SatisfactionTier ReactionTier;

            public TactileFeelAnimator TactileFeel;
            public bool HasCheckedTactileFeel;
            public float LastAppliedSelectionScale = -1f;
        }

        private sealed class DepartingWalker
        {
            public GameObject Root;
            public RectTransform Rect;
            public CanvasGroup CanvasGroup;
            public Vector2 StartPos;
            public float TargetOffsetX;
            public float BaseScaleX;
            public float BaseScaleY;
            public float Elapsed;
            public float Duration;
            public float FadeDuration;
        }

        private sealed class ReactionSparkle
        {
            public GameObject Root;
            public RectTransform Rect;
            public Text Label;
            public CanvasGroup CanvasGroup;
            public Vector2 StartPos;
            public float Delay;
            public float Elapsed;
            public float Lifetime;
            public float RiseDistance;
            public float SwayAmplitude;
            public float SwayFrequency;
            public float SwayPhase;
            public float BaseScale;
        }

        [Header("Guest Card")]
        [SerializeField] private GameObject guestRoot;
        [SerializeField] private Image portraitImage;
        [SerializeField] private Image portraitFallbackCard;
        [SerializeField] private Text portraitInitialsText;
        [SerializeField] private Text customerNameText;
        [SerializeField] private Text customerSubtitleText;
        [SerializeField] private Text patienceBadgeText;

        [Header("Multi-Guest Slots (Up to 3 Simultaneous Visitors)")]
        [SerializeField] private CounterGuestSlotUI[] guestSlots;

        [Header("Patience Bar (hidden for Relaxed)")]
        [SerializeField] private GameObject patienceBarRoot;
        [SerializeField] private Image patienceBarFill;
        [SerializeField] private GameObject relaxedEmblemRoot;
        [SerializeField] private Image patienceClockIcon;
        [SerializeField] private Color ticketInkColor = new Color(0.20f, 0.14f, 0.09f, 1f);

        [Header("Speech Bubble")]
        [SerializeField] private GameObject speechBubbleRoot;
        [SerializeField] private Text speechText;
        [SerializeField] private Text orderHintText;
        [SerializeField] private GameObject tapToContinueHint;
        [SerializeField] private Button dialogueAdvanceButton;

        [Header("Company / Combo Order Progress (Optional)")]
        [SerializeField] private GameObject groupOrderStripRoot;
        [SerializeField] private Text groupOrderBadgeText;
        [SerializeField] private Text groupOrderProgressText;

        [Header("Idle Banner")]
        [SerializeField] private GameObject idleBannerRoot;
        [SerializeField] private Text idleBannerText;

        [Header("Polish Animation")]
        [SerializeField] private GuestSlideAnimator slideAnimator;

        [Header("Living Counter & Ticket Tuning")]
#pragma warning disable CS0414
        [SerializeField] private float guestArrivalDuration = 0.38f;
        [SerializeField] private float guestArrivalOffsetY = -42f;
#pragma warning restore CS0414
        [SerializeField] private float guestWalkInDuration = 0.85f;
        [SerializeField] private float guestWalkInDistance = 480f;
        [SerializeField] private float guestWalkInFadeDuration = 0.25f;
        [SerializeField] private float guestWalkOutDuration = 0.90f;
        [SerializeField] private float guestWalkOutDistance = 520f;
        [SerializeField] private float guestWalkOutFadeDuration = 0.30f;
        [SerializeField] private float guestIdleBobAmplitude = 2.4f;
        [SerializeField] private float guestIdleBobFrequency = 0.65f;
        [SerializeField] private float guestIdleBreathScale = 0.008f;
        [SerializeField] private float ticketSlideDuration = 0.22f;
        [SerializeField] private float ticketSlideOffsetX = 28f;
        [SerializeField] private float typewriterCharsPerSecond = 65f;
        [SerializeField] private float lowPatienceThreshold = 0.30f;
        [SerializeField] private float lowPatienceScaleAmplitude = 0.07f;

        private static readonly Color WarmFullColor = new Color(0.92f, 0.72f, 0.28f, 1f);
        private static readonly Color WarmMidColor = new Color(0.92f, 0.52f, 0.20f, 1f);
        private static readonly Color WarmLowColor = new Color(0.84f, 0.24f, 0.22f, 1f);
        private static readonly Color WarmLowPulseHighlight = new Color(0.98f, 0.36f, 0.28f, 1f);

        private static readonly Color MiniPatienceGreenColor = new Color(0.32f, 0.78f, 0.46f, 1f);
        private static readonly Color MiniPatienceAmberColor = new Color(0.95f, 0.68f, 0.22f, 1f);
        private static readonly Color MiniPatienceRedColor = new Color(0.88f, 0.24f, 0.22f, 1f);
        private static readonly Color SelectedNameplateColor = new Color(1.08f, 0.94f, 0.68f, 1f);
        private static readonly Color UnselectedNameplateColor = new Color(0.76f, 0.70f, 0.64f, 0.92f);
        private static readonly Color UnselectedPortraitTint = new Color(0.88f, 0.86f, 0.84f, 0.96f);

        private static readonly string[] IdealSparkleGlyphs = { "★", "♥", "★", "♥", "✦" };
        private static readonly Color[] IdealSparkleColors =
        {
            new Color(1.00f, 0.88f, 0.40f, 1f),
            new Color(0.98f, 0.56f, 0.48f, 1f),
            new Color(1.00f, 0.80f, 0.32f, 1f),
            new Color(1.00f, 0.68f, 0.44f, 1f),
            new Color(1.00f, 0.92f, 0.58f, 1f)
        };
        private static readonly Color SparkleOutlineColor = new Color(0.16f, 0.10f, 0.06f, 0.86f);

        private bool _isLowPatience;
        private float _lowPatiencePulsePhase;
        private Color _basePatienceColor = WarmFullColor;
        private CustomerMood _selectedGuestMood = CustomerMood.Neutral;

        // Multi-guest arrival, idle breathing, and reaction tracking
        private CustomerSO[] _slotLastCustomers;
        private SlotAnimState[] _slotAnims;
        private int _selectedSlotIndex = -1;
        private bool _middleSlotWalkInFromLeft = true;
        private bool _middleSlotWalkOutToRight = true;
        private readonly List<DepartingWalker> _departingWalkers = new List<DepartingWalker>();
        private readonly Vector3[] _walkerWorldCorners = new Vector3[4];

        // Railway ticket slide-in state
        private RectTransform _ticketRect;
        private CanvasGroup _ticketCanvasGroup;
        private Vector2 _ticketRestPos;
        private bool _ticketRestCaptured;
        private bool _ticketSlideActive;
        private float _ticketSlideElapsed;
        private CustomerSO _lastTicketCustomer;

        // Cozy dialogue typewriter state
        private string _typewriterFullText = string.Empty;
        private int _typewriterVisibleChars;
        private float _typewriterCharAccumulator;
        private bool _typewriterActive;

        // Pooled golden star/heart sparkles on Ideal serve
        private readonly List<ReactionSparkle> _activeSparkles = new List<ReactionSparkle>();
        private readonly Queue<ReactionSparkle> _pooledSparkles = new Queue<ReactionSparkle>();
        private Font _cachedFont;

        public Color TicketInkColor => ticketInkColor;
        public bool IsTypewriterActive => _typewriterActive;

        public bool HasMultiGuestSlots
        {
            get
            {
                if (guestSlots == null || guestSlots.Length == 0)
                    return false;

                for (int i = 0; i < guestSlots.Length; i++)
                {
                    if (guestSlots[i] != null && guestSlots[i].slotRoot != null)
                        return true;
                }

                return false;
            }
        }

        public event Action OnDialogueAdvanceClicked;
        public event Action<int> OnGuestSlotSelected;

        private void Awake()
        {
            EnsureSlotAnimStates();
            EnsureTicketReferences();

            if (dialogueAdvanceButton != null)
            {
                EnsureOpaqueTicketButtonColors();
                dialogueAdvanceButton.onClick.AddListener(() =>
                {
                    CompleteTypewriterImmediate();
                    OnDialogueAdvanceClicked?.Invoke();
                });
            }

            if (guestSlots != null)
            {
                for (int i = 0; i < guestSlots.Length; i++)
                {
                    CounterGuestSlotUI slot = guestSlots[i];
                    if (slot == null)
                        continue;

                    if (slot.selectionHighlight != null)
                    {
                        slot.selectionHighlight.color = Color.clear;
                        slot.selectionHighlight.gameObject.SetActive(false);
                    }

                    if (slot.selectButton != null)
                    {
                        int capturedIndex = i;
                        slot.selectButton.onClick.AddListener(() => OnGuestSlotSelected?.Invoke(capturedIndex));
                    }
                }
            }
        }

        private void OnDestroy()
        {
            ClearDepartingWalkers();
        }

        private void Update()
        {
            float unscaledDt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            float dt = Time.deltaTime;

            if (unscaledDt > 0f)
            {
                UpdateGuestSlotAnimations(unscaledDt);
                UpdateDepartingWalkers(unscaledDt);
                UpdateTicketSlideIn(unscaledDt);
                UpdateTypewriter(unscaledDt);
                UpdateReactionSparkles(unscaledDt);
            }

            UpdatePatiencePulse(dt > 0f ? dt : unscaledDt);
        }

        public void CompleteTypewriterImmediate()
        {
            if (!_typewriterActive)
                return;

            _typewriterActive = false;
            _typewriterVisibleChars = _typewriterFullText != null ? _typewriterFullText.Length : 0;
            if (speechText != null)
                speechText.text = _typewriterFullText ?? string.Empty;
        }

        public void ShowEmptyCounter(string idleMessage = "За окном мерцают огни перрона… ждём следующий поезд.")
        {
            if (slideAnimator != null && guestRoot != null && guestRoot.activeSelf)
                slideAnimator.PlayExit();
            if (guestRoot != null) guestRoot.SetActive(false);

            EnsureSlotAnimStates();
            if (guestSlots != null)
            {
                for (int i = 0; i < guestSlots.Length; i++)
                {
                    CounterGuestSlotUI slotUi = guestSlots[i];
                    if (slotUi != null
                        && _slotLastCustomers != null
                        && i < _slotLastCustomers.Length
                        && _slotLastCustomers[i] != null
                        && slotUi.slotRoot != null
                        && slotUi.slotRoot.activeInHierarchy)
                    {
                        SpawnDepartingWalker(i, slotUi, _slotAnims[i], _slotLastCustomers[i]);
                    }

                    ResetSlotState(i);
                    if (slotUi != null && slotUi.slotRoot != null)
                        slotUi.slotRoot.SetActive(false);
                }
            }

            _selectedSlotIndex = -1;
            _lastTicketCustomer = null;
            ResetTicketSlideImmediate();
            StopTypewriter();
            ClearReactionSparkles();

            if (speechBubbleRoot != null) speechBubbleRoot.SetActive(false);
            if (groupOrderStripRoot != null) groupOrderStripRoot.SetActive(false);
            if (groupOrderBadgeText != null) groupOrderBadgeText.text = string.Empty;
            if (groupOrderProgressText != null) groupOrderProgressText.text = string.Empty;
            if (patienceBarRoot != null) patienceBarRoot.SetActive(false);
            if (relaxedEmblemRoot != null) relaxedEmblemRoot.SetActive(false);
            if (idleBannerRoot != null) idleBannerRoot.SetActive(true);
            if (idleBannerText != null) idleBannerText.text = idleMessage;
            _selectedGuestMood = CustomerMood.Neutral;
            ResetLowPatiencePulse();
        }

        public void ShowGuest(
            CustomerSO customer,
            CustomerMood mood,
            PatienceType patience,
            string speechLine,
            string hintSummary,
            bool showTapToContinue)
        {
            _selectedGuestMood = mood;

            if (idleBannerRoot != null) idleBannerRoot.SetActive(false);

            if (HasMultiGuestSlots)
            {
                if (guestRoot != null) guestRoot.SetActive(false);
            }
            else
            {
                bool wasHidden = guestRoot == null || !guestRoot.activeSelf;
                if (guestRoot != null) guestRoot.SetActive(true);
                if (wasHidden && slideAnimator != null) slideAnimator.PlayEnter();
            }

            bool bubbleWasHidden = speechBubbleRoot != null && !speechBubbleRoot.activeSelf;
            bool guestSwitched = customer != _lastTicketCustomer;
            _lastTicketCustomer = customer;

            if (speechBubbleRoot != null)
            {
                EnsureTicketReferences();
                speechBubbleRoot.SetActive(true);
                if (bubbleWasHidden || guestSwitched)
                    StartTicketSlideIn();
            }

            ApplyPortrait(customer, mood);

            if (customerNameText != null)
                customerNameText.text = customer != null ? customer.displayName : "Пассажир";
            if (customerSubtitleText != null)
                customerSubtitleText.text = customer != null ? customer.roleSubtitle : string.Empty;
            if (patienceBadgeText != null)
                patienceBadgeText.text = FormatPatienceLabel(patience);

            bool isRelaxed = patience == PatienceType.Relaxed;
            if (patienceBarRoot != null)
                patienceBarRoot.SetActive(!isRelaxed);
            if (relaxedEmblemRoot != null)
                relaxedEmblemRoot.SetActive(isRelaxed);

            ResetLowPatiencePulse();

            UpdateDialogueLineInternal(speechLine, mood, customer, hintSummary, showTapToContinue, bubbleWasHidden || guestSwitched);
        }

        public void RefreshGuestSlots(IReadOnlyList<ActiveGuestTicket> activeSlots, int selectedIndex)
        {
            if (!HasMultiGuestSlots)
                return;

            EnsureSlotAnimStates();
            _selectedSlotIndex = selectedIndex;

            if (guestRoot != null && guestRoot.activeSelf)
                guestRoot.SetActive(false);

            for (int i = 0; i < guestSlots.Length; i++)
            {
                CounterGuestSlotUI slotUi = guestSlots[i];
                if (slotUi == null)
                    continue;

                SlotAnimState anim = _slotAnims[i];
                ActiveGuestTicket ticket = (activeSlots != null && i < activeSlots.Count) ? activeSlots[i] : null;
                bool occupied = ticket != null;
                CustomerSO incomingCustomer = occupied ? ticket.Customer : null;
                CustomerSO previousCustomer = _slotLastCustomers[i];

                bool guestDeparted = previousCustomer != null && (!occupied || incomingCustomer != previousCustomer);
                if (guestDeparted)
                {
                    SpawnDepartingWalker(i, slotUi, anim, previousCustomer);
                }

                if (slotUi.slotRoot != null)
                    slotUi.slotRoot.SetActive(occupied);

                if (slotUi.selectButton != null)
                    slotUi.selectButton.interactable = occupied;

                if (!occupied)
                {
                    if (anim.Occupied || previousCustomer != null)
                        ResetSlotState(i);
                    continue;
                }

                CaptureSlotRestPoseIfNeeded(slotUi, anim);

                CustomerSO customer = incomingCustomer;
                bool isNewGuest = !anim.Occupied || customer != previousCustomer;
                if (isNewGuest)
                {
                    _slotLastCustomers[i] = customer;
                    anim.Occupied = true;
                    anim.ArrivalActive = true;
                    anim.ArrivalElapsed = 0f;
                    anim.ArrivalStartOffsetX = ResolveWalkInStartOffsetX(i);
                    anim.ReactionActive = false;
                    anim.ReactionElapsed = 0f;
                    anim.LastPortraitSprite = null;
                }

                bool isSelected = i == selectedIndex;
                anim.IsSelected = isSelected;

                if (slotUi.slotRoot != null)
                {
                    float scale = isSelected ? 1.04f : 0.95f;
                    ApplySlotSelectionScale(slotUi, anim, scale);
                }

                if (slotUi.selectionHighlight != null)
                {
                    slotUi.selectionHighlight.color = Color.clear;
                    slotUi.selectionHighlight.gameObject.SetActive(false);
                }

                Image nameplateImg = ResolveNameplateImage(slotUi, anim);
                if (nameplateImg != null)
                {
                    nameplateImg.color = isSelected ? SelectedNameplateColor : UnselectedNameplateColor;
                }

                CustomerMood mood = isSelected ? _selectedGuestMood : CustomerMood.Neutral;
                Sprite sprite = customer != null ? customer.GetPortrait(mood) : null;
                bool hasSprite = sprite != null;
                anim.LastPortraitSprite = sprite;

                anim.TargetPortraitColor = isSelected ? Color.white : UnselectedPortraitTint;
                anim.TargetFallbackColor = customer != null
                    ? new Color(customer.accentColor.r * 0.45f, customer.accentColor.g * 0.45f, customer.accentColor.b * 0.45f, 0.96f)
                    : new Color(0.24f, 0.22f, 0.30f, 0.96f);

                if (slotUi.portraitImage != null)
                {
                    slotUi.portraitImage.gameObject.SetActive(hasSprite);
                    slotUi.portraitImage.sprite = sprite;
                    slotUi.portraitImage.preserveAspect = true;
                }

                if (slotUi.fallbackBadge != null)
                    slotUi.fallbackBadge.gameObject.SetActive(!hasSprite);

                if (slotUi.initialsText != null)
                {
                    slotUi.initialsText.gameObject.SetActive(!hasSprite);
                    if (!hasSprite)
                        slotUi.initialsText.text = FormatInitials(customer);
                }

                if (slotUi.nameText != null)
                    slotUi.nameText.text = customer != null ? customer.displayName : "Пассажир";

                bool isRelaxed = ticket.Patience == PatienceType.Relaxed
                    || (ticket.PatienceTracker != null && !ticket.PatienceTracker.HasTimer);

                if (slotUi.miniRelaxedBadge != null)
                    slotUi.miniRelaxedBadge.SetActive(isRelaxed);

                bool urgentPatience = false;
                if (slotUi.miniPatienceRingFill != null)
                {
                    slotUi.miniPatienceRingFill.gameObject.SetActive(!isRelaxed);
                    if (!isRelaxed)
                    {
                        float remaining = ticket.PatienceTracker != null
                            ? Mathf.Clamp01(ticket.PatienceTracker.RemainingNormalized)
                            : 1f;

                        if (slotUi.miniPatienceRingFill.type != Image.Type.Filled)
                        {
                            slotUi.miniPatienceRingFill.type = Image.Type.Filled;
                            slotUi.miniPatienceRingFill.fillMethod = Image.FillMethod.Radial360;
                        }

                        slotUi.miniPatienceRingFill.fillAmount = remaining;
                        slotUi.miniPatienceRingFill.color = EvaluateMiniPatienceColor(remaining);
                        urgentPatience = remaining < lowPatienceThreshold;
                    }
                    else
                    {
                        slotUi.miniPatienceRingFill.rectTransform.localScale = Vector3.one;
                    }
                }

                if (!urgentPatience && anim.IsUrgentPatience && slotUi.miniPatienceRingFill != null)
                    slotUi.miniPatienceRingFill.rectTransform.localScale = Vector3.one;
                anim.IsUrgentPatience = urgentPatience;

                // Apply current animation pose & fade immediately so new guests never flash at full alpha/rest pos
                ApplySlotVisualTransform(slotUi, anim);
            }
        }

        public void UpdateDialogueLine(
            string line,
            CustomerMood mood,
            CustomerSO customer,
            string hintSummary,
            bool showTapToContinue)
        {
            UpdateDialogueLineInternal(line, mood, customer, hintSummary, showTapToContinue, false);
        }

        public void UpdateGroupOrderProgress(OrderSpec order, int completedCount)
        {
            if (order == null || !order.IsGroupOrder)
            {
                if (groupOrderStripRoot != null)
                    groupOrderStripRoot.SetActive(false);
                if (groupOrderBadgeText != null)
                    groupOrderBadgeText.text = string.Empty;
                if (groupOrderProgressText != null)
                    groupOrderProgressText.text = string.Empty;
                return;
            }

            int total = order.TotalItemCount;
            int clampedCompleted = Mathf.Clamp(completedCount, 0, total);
            string badge = $"КОМБО ×{total}";
            string progress = FormatGroupOrderProgress(order, total, clampedCompleted);

            if (groupOrderStripRoot != null)
            {
                groupOrderStripRoot.SetActive(true);
                if (groupOrderBadgeText != null)
                    groupOrderBadgeText.text = badge;
                if (groupOrderProgressText != null)
                    groupOrderProgressText.text = progress;
            }
            else
            {
                if (groupOrderBadgeText != null)
                    groupOrderBadgeText.text = badge;
                if (groupOrderProgressText != null)
                    groupOrderProgressText.text = progress;

                if (orderHintText != null)
                {
                    orderHintText.gameObject.SetActive(true);
                    orderHintText.text = $"{badge}: {progress}";
                }
            }
        }

        private static string FormatGroupOrderProgress(OrderSpec order, int total, int completedCount)
        {
            var sb = new StringBuilder(total * 24);
            for (int i = 0; i < total; i++)
            {
                if (i > 0)
                    sb.Append("   ");

                string glyph = i < completedCount ? "✓" : (i == completedCount ? "▸" : "○");
                OrderSpec item = order.GetItemAt(i);
                string label;
                if (item != null && !string.IsNullOrEmpty(item.hintSummary))
                    label = item.hintSummary;
                else if (item != null && item.targetRecipe != null && !string.IsNullOrEmpty(item.targetRecipe.displayName))
                    label = item.targetRecipe.displayName;
                else
                    label = "Напиток";

                sb.Append(glyph);
                sb.Append(' ');
                sb.Append(i + 1);
                sb.Append(". ");
                sb.Append(label);
            }

            return sb.ToString();
        }

        private void UpdateDialogueLineInternal(
            string line,
            CustomerMood mood,
            CustomerSO customer,
            string hintSummary,
            bool showTapToContinue,
            bool forceRestartTypewriter)
        {
            _selectedGuestMood = mood;
            ApplyPortrait(customer, mood);

            string resolvedLine = string.IsNullOrEmpty(line) ? "…" : line;
            if (speechText != null)
                BeginTypewriter(resolvedLine, forceRestartTypewriter);

            if (orderHintText != null)
            {
                bool hasHint = !string.IsNullOrEmpty(hintSummary);
                orderHintText.gameObject.SetActive(hasHint);
                orderHintText.text = hasHint ? $"Заказ: {hintSummary}" : string.Empty;
            }

            if (tapToContinueHint != null)
                tapToContinueHint.SetActive(showTapToContinue);

            if (dialogueAdvanceButton != null)
            {
                EnsureOpaqueTicketButtonColors();
                dialogueAdvanceButton.interactable = showTapToContinue;
            }
        }

        private void EnsureOpaqueTicketButtonColors()
        {
            if (dialogueAdvanceButton == null)
                return;

            ColorBlock colors = dialogueAdvanceButton.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1f, 0.99f, 0.96f, 1f);
            colors.pressedColor = new Color(0.95f, 0.92f, 0.86f, 1f);
            colors.selectedColor = Color.white;
            colors.disabledColor = Color.white;
            colors.colorMultiplier = 1f;
            dialogueAdvanceButton.colors = colors;

            if (dialogueAdvanceButton.targetGraphic != null)
                dialogueAdvanceButton.targetGraphic.color = Color.white;
        }

        public void PlayGuestReaction(SatisfactionTier tier)
        {
            if (HasMultiGuestSlots)
            {
                EnsureSlotAnimStates();
                int targetSlot = ResolveFocusedSlotIndex();
                if (targetSlot >= 0 && targetSlot < _slotAnims.Length)
                {
                    SlotAnimState anim = _slotAnims[targetSlot];
                    anim.ReactionActive = true;
                    anim.ReactionElapsed = 0f;
                    anim.ReactionTier = tier;
                    anim.ReactionDuration = tier == SatisfactionTier.Ideal
                        ? 0.62f
                        : (tier == SatisfactionTier.Good ? 0.48f : 0.54f);

                    if (tier == SatisfactionTier.Ideal && guestSlots[targetSlot] != null && guestSlots[targetSlot].slotRoot != null)
                    {
                        RectTransform slotRt = guestSlots[targetSlot].slotRoot.transform as RectTransform;
                        if (slotRt != null)
                            SpawnIdealSparkles(slotRt);
                    }
                }
                return;
            }

            if (slideAnimator != null)
                slideAnimator.PlayReaction(tier);

            if (tier == SatisfactionTier.Ideal && guestRoot != null && guestRoot.activeInHierarchy)
            {
                RectTransform guestRt = guestRoot.transform as RectTransform;
                if (guestRt != null)
                    SpawnIdealSparkles(guestRt);
            }
        }

        public void UpdatePatience(PatienceType patienceType, bool hasTimer, float remainingNormalized)
        {
            bool isRelaxed = patienceType == PatienceType.Relaxed;
            bool shouldShowBar = !isRelaxed && hasTimer;

            if (relaxedEmblemRoot != null)
                relaxedEmblemRoot.SetActive(isRelaxed);

            if (patienceBarRoot != null)
                patienceBarRoot.SetActive(shouldShowBar);

            if (!shouldShowBar)
            {
                ResetLowPatiencePulse();
                return;
            }

            float clamped = Mathf.Clamp01(remainingNormalized);
            float threshold = Mathf.Clamp(lowPatienceThreshold, 0.1f, 0.5f);
            Color targetColor;
            if (clamped >= 0.55f)
            {
                float t = (clamped - 0.55f) / 0.45f;
                targetColor = Color.Lerp(WarmMidColor, WarmFullColor, t);
            }
            else if (clamped >= threshold)
            {
                float span = Mathf.Max(0.01f, 0.55f - threshold);
                float t = (clamped - threshold) / span;
                targetColor = Color.Lerp(WarmLowColor, WarmMidColor, t);
            }
            else
            {
                targetColor = WarmLowColor;
            }

            _basePatienceColor = targetColor;
            bool lowNow = clamped < threshold;

            if (patienceBarFill != null)
            {
                if (patienceBarFill.type != Image.Type.Filled)
                {
                    patienceBarFill.type = Image.Type.Filled;
                    patienceBarFill.fillMethod = Image.FillMethod.Horizontal;
                }

                patienceBarFill.fillAmount = clamped;
                if (!lowNow)
                    patienceBarFill.color = targetColor;
            }

            if (lowNow)
            {
                if (!_isLowPatience)
                {
                    _isLowPatience = true;
                    _lowPatiencePulsePhase = 0f;
                    if (patienceBarFill != null)
                        patienceBarFill.color = targetColor;
                }
            }
            else
            {
                ResetLowPatiencePulse();
                if (patienceClockIcon != null)
                {
                    float urgency = clamped < 0.55f
                        ? (1f - ((clamped - threshold) / Mathf.Max(0.01f, 0.55f - threshold))) * 0.55f
                        : 0f;
                    patienceClockIcon.color = Color.Lerp(ticketInkColor, WarmMidColor, urgency);
                }
            }
        }

        private void UpdatePatiencePulse(float dt)
        {
            if (dt <= 0f)
                return;

            bool anyUrgentSlot = HasAnyUrgentSlot();
            if (!_isLowPatience && !anyUrgentSlot)
                return;

            _lowPatiencePulsePhase += dt * 5.2f;
            float pulse = 0.5f + 0.5f * Mathf.Sin(_lowPatiencePulsePhase);
            float ringScale = 1f + pulse * lowPatienceScaleAmplitude;

            if (_isLowPatience)
            {
                if (patienceBarFill != null)
                    patienceBarFill.color = Color.Lerp(_basePatienceColor, WarmLowPulseHighlight, pulse * 0.55f);

                bool isRadialRing = patienceBarFill != null && patienceBarFill.fillMethod == Image.FillMethod.Radial360;
                if (patienceBarRoot != null && isRadialRing)
                {
                    patienceBarRoot.transform.localScale = new Vector3(ringScale, ringScale, 1f);
                }
                else if (patienceBarFill != null && isRadialRing)
                {
                    patienceBarFill.rectTransform.localScale = new Vector3(ringScale, ringScale, 1f);
                }

                if (patienceClockIcon != null)
                {
                    patienceClockIcon.color = Color.Lerp(ticketInkColor, WarmLowColor, 0.48f + pulse * 0.45f);
                    if (patienceBarRoot == null || !isRadialRing)
                        patienceClockIcon.rectTransform.localScale = new Vector3(ringScale, ringScale, 1f);
                }
            }

            if (anyUrgentSlot && guestSlots != null && _slotAnims != null)
            {
                for (int i = 0; i < guestSlots.Length && i < _slotAnims.Length; i++)
                {
                    CounterGuestSlotUI slotUi = guestSlots[i];
                    SlotAnimState anim = _slotAnims[i];
                    if (slotUi == null || slotUi.miniPatienceRingFill == null || !anim.Occupied)
                        continue;

                    if (anim.IsUrgentPatience)
                    {
                        float slotPulse = 0.5f + 0.5f * Mathf.Sin(_lowPatiencePulsePhase + i * 0.85f);
                        float slotScale = 1f + slotPulse * lowPatienceScaleAmplitude;
                        slotUi.miniPatienceRingFill.rectTransform.localScale = new Vector3(slotScale, slotScale, 1f);
                    }
                }
            }
        }

        private bool HasAnyUrgentSlot()
        {
            if (_slotAnims == null)
                return false;

            for (int i = 0; i < _slotAnims.Length; i++)
            {
                if (_slotAnims[i] != null && _slotAnims[i].Occupied && _slotAnims[i].IsUrgentPatience)
                    return true;
            }

            return false;
        }

        private void ResetLowPatiencePulse()
        {
            _isLowPatience = false;
            if (!HasAnyUrgentSlot())
                _lowPatiencePulsePhase = 0f;

            if (patienceBarRoot != null)
                patienceBarRoot.transform.localScale = Vector3.one;

            if (patienceClockIcon != null)
            {
                patienceClockIcon.rectTransform.localScale = Vector3.one;
                patienceClockIcon.color = ticketInkColor;
            }

            if (patienceBarFill != null && patienceBarFill.fillMethod == Image.FillMethod.Radial360)
                patienceBarFill.rectTransform.localScale = Vector3.one;
        }

        private void EnsureSlotAnimStates()
        {
            int count = guestSlots != null ? guestSlots.Length : 0;
            if (count <= 0)
                return;

            if (_slotLastCustomers != null && _slotLastCustomers.Length == count && _slotAnims != null && _slotAnims.Length == count)
                return;

            _slotLastCustomers = new CustomerSO[count];
            _slotAnims = new SlotAnimState[count];

            for (int i = 0; i < count; i++)
            {
                _slotAnims[i] = new SlotAnimState
                {
                    PhaseOffset = i * 2.15f,
                    FrequencyMultiplier = 0.95f + (i % 3) * 0.05f
                };
            }
        }

        private void CaptureSlotRestPoseIfNeeded(CounterGuestSlotUI slotUi, SlotAnimState anim)
        {
            if (slotUi.portraitImage != null && !anim.HasCapturedPortraitRest)
            {
                RectTransform rt = slotUi.portraitImage.rectTransform;
                anim.PortraitRestPos = rt.anchoredPosition;
                anim.PortraitRestScale = rt.localScale.sqrMagnitude > 0.0001f ? rt.localScale : Vector3.one;
                anim.PortraitRestRot = rt.localRotation;
                anim.HasCapturedPortraitRest = true;
            }

            if (slotUi.fallbackBadge != null && !anim.HasCapturedFallbackRest)
            {
                RectTransform rt = slotUi.fallbackBadge.rectTransform;
                anim.FallbackRestPos = rt.anchoredPosition;
                anim.FallbackRestScale = rt.localScale.sqrMagnitude > 0.0001f ? rt.localScale : Vector3.one;
                anim.FallbackRestRot = rt.localRotation;
                anim.HasCapturedFallbackRest = true;
            }
        }

        private void ResetSlotState(int index)
        {
            if (_slotLastCustomers == null || _slotAnims == null || index < 0 || index >= _slotAnims.Length)
                return;

            _slotLastCustomers[index] = null;
            SlotAnimState anim = _slotAnims[index];
            anim.Occupied = false;
            anim.IsSelected = false;
            anim.IsUrgentPatience = false;
            anim.ArrivalActive = false;
            anim.ArrivalElapsed = 0f;
            anim.ArrivalStartOffsetX = 0f;
            anim.LastPortraitSprite = null;
            anim.ReactionActive = false;
            anim.ReactionElapsed = 0f;

            if (guestSlots != null && index < guestSlots.Length && guestSlots[index] != null)
            {
                CounterGuestSlotUI slotUi = guestSlots[index];
                if (slotUi.selectionHighlight != null)
                {
                    slotUi.selectionHighlight.color = Color.clear;
                    slotUi.selectionHighlight.gameObject.SetActive(false);
                }
                if (slotUi.portraitImage != null && anim.HasCapturedPortraitRest)
                {
                    RectTransform rt = slotUi.portraitImage.rectTransform;
                    rt.anchoredPosition = anim.PortraitRestPos;
                    rt.localScale = anim.PortraitRestScale;
                    rt.localRotation = anim.PortraitRestRot;
                }
                if (slotUi.fallbackBadge != null && anim.HasCapturedFallbackRest)
                {
                    RectTransform rt = slotUi.fallbackBadge.rectTransform;
                    rt.anchoredPosition = anim.FallbackRestPos;
                    rt.localScale = anim.FallbackRestScale;
                    rt.localRotation = anim.FallbackRestRot;
                }
                if (slotUi.miniPatienceRingFill != null)
                    slotUi.miniPatienceRingFill.rectTransform.localScale = Vector3.one;
            }
        }

        private void ApplySlotSelectionScale(CounterGuestSlotUI slotUi, SlotAnimState anim, float scale)
        {
            if (!anim.HasCheckedTactileFeel)
            {
                anim.TactileFeel = slotUi.slotRoot.GetComponent<TactileFeelAnimator>();
                anim.HasCheckedTactileFeel = true;
            }

            if (Mathf.Approximately(anim.LastAppliedSelectionScale, scale))
                return;

            anim.LastAppliedSelectionScale = scale;
            Vector3 targetScale = new Vector3(scale, scale, 1f);
            if (anim.TactileFeel != null)
                anim.TactileFeel.SetBaseScale(targetScale);
            else
                slotUi.slotRoot.transform.localScale = targetScale;
        }

        private Image ResolveNameplateImage(CounterGuestSlotUI slotUi, SlotAnimState anim)
        {
            if (anim.HasCheckedNameplate)
                return anim.NameplateImage;

            anim.HasCheckedNameplate = true;
            if (slotUi == null)
                return null;

            if (slotUi.nameText != null && slotUi.nameText.transform.parent != null)
            {
                Transform parent = slotUi.nameText.transform.parent;
                if (slotUi.slotRoot == null || parent != slotUi.slotRoot.transform)
                    anim.NameplateImage = parent.GetComponent<Image>();
            }

            if (anim.NameplateImage == null && slotUi.slotRoot != null)
            {
                Transform plateTf = slotUi.slotRoot.transform.Find("Nameplate");
                if (plateTf != null)
                    anim.NameplateImage = plateTf.GetComponent<Image>();
            }

            return anim.NameplateImage;
        }

        private float ResolveWalkInStartOffsetX(int slotIndex)
        {
            float dist = Mathf.Max(80f, guestWalkInDistance);
            if (slotIndex == 0)
                return -dist;
            if (slotIndex >= 2)
                return dist;

            float offset = _middleSlotWalkInFromLeft ? -dist : dist;
            _middleSlotWalkInFromLeft = !_middleSlotWalkInFromLeft;
            return offset;
        }

        private float ResolveWalkOutOffsetX(int slotIndex)
        {
            float dist = Mathf.Max(80f, guestWalkOutDistance);
            if (slotIndex == 0)
                return -dist;
            if (slotIndex >= 2)
                return dist;

            float offset = _middleSlotWalkOutToRight ? dist : -dist;
            _middleSlotWalkOutToRight = !_middleSlotWalkOutToRight;
            return offset;
        }

        private void SpawnDepartingWalker(int slotIndex, CounterGuestSlotUI slotUi, SlotAnimState anim, CustomerSO departingCustomer)
        {
            if (!Application.isPlaying || !gameObject.activeInHierarchy || slotUi == null || slotUi.slotRoot == null || departingCustomer == null)
                return;

            Sprite sprite = anim != null && anim.LastPortraitSprite != null
                ? anim.LastPortraitSprite
                : (slotUi.portraitImage != null && slotUi.portraitImage.sprite != null
                    ? slotUi.portraitImage.sprite
                    : departingCustomer.GetPortrait(CustomerMood.Neutral));
            if (sprite == null)
                return;

            RectTransform parentRt = slotUi.slotRoot.transform.parent as RectTransform;
            if (parentRt == null)
                parentRt = transform as RectTransform;
            if (parentRt == null)
                return;

            Vector2 startPos = Vector2.zero;
            Vector2 size = new Vector2(220f, 340f);
            RectTransform sourceRt = slotUi.portraitImage != null
                ? slotUi.portraitImage.rectTransform
                : slotUi.slotRoot.transform as RectTransform;

            if (sourceRt != null)
            {
                sourceRt.GetWorldCorners(_walkerWorldCorners);
                Vector3 minLocal = parentRt.InverseTransformPoint(_walkerWorldCorners[0]);
                Vector3 maxLocal = parentRt.InverseTransformPoint(_walkerWorldCorners[2]);
                float width = Mathf.Abs(maxLocal.x - minLocal.x);
                float height = Mathf.Abs(maxLocal.y - minLocal.y);
                if (width > 4f && height > 4f)
                {
                    startPos = new Vector2((minLocal.x + maxLocal.x) * 0.5f, (minLocal.y + maxLocal.y) * 0.5f);
                    size = new Vector2(width, height);
                }
                else if (slotUi.slotRoot.transform is RectTransform slotRt)
                {
                    startPos = slotRt.anchoredPosition;
                    if (slotRt.rect.width > 4f && slotRt.rect.height > 4f)
                        size = slotRt.rect.size;
                }
            }

            var walkerGo = new GameObject($"DepartingGuest_{slotIndex}", typeof(RectTransform), typeof(CanvasGroup), typeof(Image));
            walkerGo.transform.SetParent(parentRt, false);
            walkerGo.transform.SetAsFirstSibling();

            var rt = walkerGo.GetComponent<RectTransform>();
            Vector2 parentPivot = parentRt.pivot;
            rt.anchorMin = parentPivot;
            rt.anchorMax = parentPivot;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = size;
            rt.anchoredPosition = startPos;

            var img = walkerGo.GetComponent<Image>();
            img.sprite = sprite;
            img.preserveAspect = true;
            img.color = Color.white;
            img.raycastTarget = false;

            var cg = walkerGo.GetComponent<CanvasGroup>();
            cg.alpha = 1f;
            cg.interactable = false;
            cg.blocksRaycasts = false;

            float targetOffsetX = ResolveWalkOutOffsetX(slotIndex);
            float baseScaleX = targetOffsetX >= 0f ? -1f : 1f;
            rt.localScale = new Vector3(baseScaleX, 1f, 1f);

            _departingWalkers.Add(new DepartingWalker
            {
                Root = walkerGo,
                Rect = rt,
                CanvasGroup = cg,
                StartPos = startPos,
                TargetOffsetX = targetOffsetX,
                BaseScaleX = baseScaleX,
                BaseScaleY = 1f,
                Elapsed = 0f,
                Duration = Mathf.Max(0.20f, guestWalkOutDuration),
                FadeDuration = Mathf.Max(0.05f, guestWalkOutFadeDuration)
            });
        }

        private void UpdateDepartingWalkers(float dt)
        {
            if (_departingWalkers.Count == 0)
                return;

            for (int i = _departingWalkers.Count - 1; i >= 0; i--)
            {
                DepartingWalker w = _departingWalkers[i];
                if (w == null || w.Root == null)
                {
                    _departingWalkers.RemoveAt(i);
                    continue;
                }

                w.Elapsed += dt;
                float dur = Mathf.Max(0.20f, w.Duration);
                float t = Mathf.Clamp01(w.Elapsed / dur);

                float moveT = t * (0.35f + 0.65f * t);
                float offsetX = Mathf.Lerp(0f, w.TargetOffsetX, moveT);

                float strideWave = Mathf.Sin(t * Mathf.PI * 5f);
                float strideHopY = Mathf.Abs(strideWave) * 11f;
                float strideLeanZ = strideWave * 2.2f * (w.TargetOffsetX >= 0f ? -1f : 1f);

                w.Rect.anchoredPosition = w.StartPos + new Vector2(offsetX, strideHopY);
                w.Rect.localScale = new Vector3(w.BaseScaleX, w.BaseScaleY, 1f);
                w.Rect.localRotation = Quaternion.Euler(0f, 0f, strideLeanZ);

                float fadeDur = Mathf.Clamp(w.FadeDuration, 0.05f, dur);
                float remaining = dur - w.Elapsed;
                w.CanvasGroup.alpha = remaining < fadeDur ? Mathf.Clamp01(remaining / fadeDur) : 1f;

                if (t >= 1f)
                {
                    Destroy(w.Root);
                    _departingWalkers.RemoveAt(i);
                }
            }
        }

        private void ClearDepartingWalkers()
        {
            for (int i = _departingWalkers.Count - 1; i >= 0; i--)
            {
                if (_departingWalkers[i] != null && _departingWalkers[i].Root != null)
                    Destroy(_departingWalkers[i].Root);
            }
            _departingWalkers.Clear();
        }

        private void UpdateGuestSlotAnimations(float dt)
        {
            if (guestSlots == null || _slotAnims == null)
                return;

            float arrivalDur = Mathf.Max(0.12f, guestWalkInDuration);

            for (int i = 0; i < guestSlots.Length && i < _slotAnims.Length; i++)
            {
                CounterGuestSlotUI slotUi = guestSlots[i];
                SlotAnimState anim = _slotAnims[i];
                if (slotUi == null || !anim.Occupied)
                    continue;
                if (slotUi.slotRoot != null && !slotUi.slotRoot.activeInHierarchy)
                    continue;

                anim.IdleTime += dt;

                if (anim.ArrivalActive)
                {
                    anim.ArrivalElapsed += dt;
                    if (anim.ArrivalElapsed >= arrivalDur)
                    {
                        anim.ArrivalElapsed = arrivalDur;
                        anim.ArrivalActive = false;
                    }
                }

                if (anim.ReactionActive)
                {
                    anim.ReactionElapsed += dt;
                    if (anim.ReactionElapsed >= anim.ReactionDuration)
                    {
                        anim.ReactionElapsed = anim.ReactionDuration;
                        anim.ReactionActive = false;
                    }
                }

                ApplySlotVisualTransform(slotUi, anim);
            }
        }

        private void ApplySlotVisualTransform(CounterGuestSlotUI slotUi, SlotAnimState anim)
        {
            float walkDur = Mathf.Max(0.12f, guestWalkInDuration);
            float arrivalT = anim.ArrivalActive ? Mathf.Clamp01(anim.ArrivalElapsed / walkDur) : 1f;
            float arrivalEase = EaseOutCubic(arrivalT);

            float walkOffsetX = anim.ArrivalActive ? Mathf.Lerp(anim.ArrivalStartOffsetX, 0f, arrivalEase) : 0f;
            float strideWave = anim.ArrivalActive ? Mathf.Sin(arrivalT * Mathf.PI * 5f) : 0f;
            float strideHopY = anim.ArrivalActive ? Mathf.Abs(strideWave) * 12f : 0f;
            float strideLeanZ = anim.ArrivalActive
                ? strideWave * 2.2f * (anim.ArrivalStartOffsetX < 0f ? -1f : 1f) * (1f - arrivalT * 0.25f)
                : 0f;

            float fadeDur = Mathf.Max(0.05f, guestWalkInFadeDuration);
            float arrivalAlpha = anim.ArrivalActive ? Mathf.Clamp01(anim.ArrivalElapsed / fadeDur) : 1f;

            // Gentle out-of-phase living breathing idle
            float idleBlend = anim.ArrivalActive ? arrivalEase * arrivalEase : 1f;
            float freq = Mathf.Max(0.1f, guestIdleBobFrequency) * anim.FrequencyMultiplier;
            float angle = anim.IdleTime * freq * Mathf.PI * 2f + anim.PhaseOffset;
            float bobY = Mathf.Sin(angle) * guestIdleBobAmplitude * idleBlend;
            float breath = Mathf.Sin(angle - 0.55f) * guestIdleBreathScale * idleBlend;

            Vector2 offset = new Vector2(walkOffsetX, strideHopY + bobY);
            float scaleX = 1f - breath * 0.45f;
            float scaleY = 1f + breath;
            float rotZ = strideLeanZ;

            if (anim.ReactionActive)
            {
                float rt = Mathf.Clamp01(anim.ReactionElapsed / Mathf.Max(0.1f, anim.ReactionDuration));
                EvaluateReactionMotion(anim.ReactionTier, rt, ref offset, ref scaleX, ref scaleY, ref rotZ);
            }

            if (slotUi.portraitImage != null && anim.HasCapturedPortraitRest)
            {
                RectTransform rt = slotUi.portraitImage.rectTransform;
                rt.anchoredPosition = anim.PortraitRestPos + offset;
                rt.localScale = new Vector3(
                    anim.PortraitRestScale.x * scaleX,
                    anim.PortraitRestScale.y * scaleY,
                    anim.PortraitRestScale.z);
                rt.localRotation = anim.PortraitRestRot * Quaternion.Euler(0f, 0f, rotZ);

                Color c = anim.TargetPortraitColor;
                c.a *= arrivalAlpha;
                slotUi.portraitImage.color = c;
            }

            if (slotUi.fallbackBadge != null && anim.HasCapturedFallbackRest)
            {
                RectTransform rt = slotUi.fallbackBadge.rectTransform;
                rt.anchoredPosition = anim.FallbackRestPos + offset;
                rt.localScale = new Vector3(
                    anim.FallbackRestScale.x * scaleX,
                    anim.FallbackRestScale.y * scaleY,
                    anim.FallbackRestScale.z);
                rt.localRotation = anim.FallbackRestRot * Quaternion.Euler(0f, 0f, rotZ);

                Color c = anim.TargetFallbackColor;
                c.a *= arrivalAlpha;
                slotUi.fallbackBadge.color = c;
            }
        }

        private static void EvaluateReactionMotion(
            SatisfactionTier tier,
            float t,
            ref Vector2 offset,
            ref float scaleX,
            ref float scaleY,
            ref float rotZ)
        {
            float damping = 1f - t;

            switch (tier)
            {
                case SatisfactionTier.Ideal:
                {
                    // Joyful double-hop bounce with playful squash-and-stretch
                    float hopWave = Mathf.Sin(t * Mathf.PI * 2f);
                    float hop = Mathf.Abs(hopWave) * (0.45f + 0.55f * damping) * 20f;
                    float stretch = hopWave * damping * 0.06f;
                    offset.y += hop;
                    scaleX *= 1f - stretch * 0.55f;
                    scaleY *= 1f + stretch;
                    rotZ += Mathf.Sin(t * Mathf.PI * 2f) * damping * 2.4f;
                    break;
                }

                case SatisfactionTier.Good:
                {
                    // Cozy warm appreciative nod/dip bounce
                    float dipAndLift = -Mathf.Sin(t * Mathf.PI * 2f) * (0.35f + 0.65f * damping) * 7.5f
                        + Mathf.Sin(t * Mathf.PI) * 5.5f;
                    float cozyBreath = Mathf.Sin(t * Mathf.PI) * 0.03f;
                    offset.y += dipAndLift;
                    scaleX *= 1f - cozyBreath * 0.35f;
                    scaleY *= 1f + cozyBreath;
                    rotZ += -Mathf.Sin(t * Mathf.PI) * 2.2f;
                    break;
                }

                default:
                {
                    // Gentle polite side-to-side head tilt shake (±5° damped)
                    float shake = Mathf.Sin(t * Mathf.PI * 3f) * damping;
                    rotZ += shake * 5f;
                    offset.x += shake * 3.5f;
                    break;
                }
            }
        }

        private int ResolveFocusedSlotIndex()
        {
            if (_slotAnims == null || _slotAnims.Length == 0)
                return -1;

            if (_selectedSlotIndex >= 0 && _selectedSlotIndex < _slotAnims.Length && _slotAnims[_selectedSlotIndex].Occupied)
                return _selectedSlotIndex;

            for (int i = 0; i < _slotAnims.Length; i++)
            {
                if (_slotAnims[i].Occupied)
                    return i;
            }

            return -1;
        }

        private void EnsureTicketReferences()
        {
            if (speechBubbleRoot == null)
                return;

            if (_ticketRect == null)
                _ticketRect = speechBubbleRoot.transform as RectTransform;

            if (_ticketRect != null && !_ticketRestCaptured)
            {
                _ticketRestPos = _ticketRect.anchoredPosition;
                _ticketRestCaptured = true;
            }

            if (_ticketCanvasGroup == null)
            {
                _ticketCanvasGroup = speechBubbleRoot.GetComponent<CanvasGroup>();
                if (_ticketCanvasGroup == null)
                    _ticketCanvasGroup = speechBubbleRoot.AddComponent<CanvasGroup>();
            }
        }

        private void StartTicketSlideIn()
        {
            EnsureTicketReferences();
            _ticketSlideActive = true;
            _ticketSlideElapsed = 0f;
            ApplyTicketSlidePose(0f);
        }

        private void ResetTicketSlideImmediate()
        {
            _ticketSlideActive = false;
            _ticketSlideElapsed = 0f;
            if (_ticketRect != null && _ticketRestCaptured)
                _ticketRect.anchoredPosition = _ticketRestPos;
            if (_ticketCanvasGroup != null)
                _ticketCanvasGroup.alpha = 1f;
        }

        private void UpdateTicketSlideIn(float dt)
        {
            if (!_ticketSlideActive)
                return;

            if (speechBubbleRoot == null || !speechBubbleRoot.activeInHierarchy)
            {
                ResetTicketSlideImmediate();
                return;
            }

            float dur = Mathf.Max(0.05f, ticketSlideDuration);
            _ticketSlideElapsed += dt;
            float t = Mathf.Clamp01(_ticketSlideElapsed / dur);
            ApplyTicketSlidePose(t);

            if (t >= 1f)
                _ticketSlideActive = false;
        }

        private void ApplyTicketSlidePose(float t)
        {
            float ease = EaseOutCubic(t);
            if (_ticketRect != null && _ticketRestCaptured)
                _ticketRect.anchoredPosition = _ticketRestPos + new Vector2(Mathf.Lerp(ticketSlideOffsetX, 0f, ease), 0f);
            if (_ticketCanvasGroup != null)
                _ticketCanvasGroup.alpha = Mathf.Clamp01(t / 0.85f);
        }

        private void BeginTypewriter(string fullLine, bool forceRestart)
        {
            if (speechText == null)
                return;

            if (!forceRestart && string.Equals(_typewriterFullText, fullLine, StringComparison.Ordinal))
            {
                if (!_typewriterActive)
                    speechText.text = fullLine;
                return;
            }

            _typewriterFullText = fullLine ?? string.Empty;
            if (_typewriterFullText.Length <= 1 || typewriterCharsPerSecond <= 0f)
            {
                _typewriterActive = false;
                _typewriterVisibleChars = _typewriterFullText.Length;
                speechText.text = _typewriterFullText;
                return;
            }

            _typewriterActive = true;
            _typewriterCharAccumulator = 0f;
            _typewriterVisibleChars = AdvanceVisibleCharCount(_typewriterFullText, 0, 1);
            speechText.text = _typewriterFullText.Substring(0, _typewriterVisibleChars);
        }

        private void StopTypewriter()
        {
            _typewriterActive = false;
            _typewriterFullText = string.Empty;
            _typewriterVisibleChars = 0;
            _typewriterCharAccumulator = 0f;
        }

        private void UpdateTypewriter(float dt)
        {
            if (!_typewriterActive || speechText == null)
                return;

            if (speechBubbleRoot != null && !speechBubbleRoot.activeInHierarchy)
                return;

            _typewriterCharAccumulator += dt * Mathf.Max(10f, typewriterCharsPerSecond);
            int step = Mathf.FloorToInt(_typewriterCharAccumulator);
            if (step <= 0)
                return;

            _typewriterCharAccumulator -= step;
            _typewriterVisibleChars = AdvanceVisibleCharCount(_typewriterFullText, _typewriterVisibleChars, step);

            if (_typewriterVisibleChars >= _typewriterFullText.Length)
            {
                _typewriterVisibleChars = _typewriterFullText.Length;
                _typewriterActive = false;
                speechText.text = _typewriterFullText;
            }
            else
            {
                speechText.text = _typewriterFullText.Substring(0, _typewriterVisibleChars);
            }
        }

        private static int AdvanceVisibleCharCount(string text, int current, int charsToReveal)
        {
            int idx = current;
            int revealed = 0;
            int len = text.Length;

            while (idx < len && revealed < charsToReveal)
            {
                if (text[idx] == '<')
                {
                    int close = text.IndexOf('>', idx);
                    if (close > idx)
                    {
                        idx = close + 1;
                        continue;
                    }
                }

                idx++;
                revealed++;
            }

            return Mathf.Min(idx, len);
        }

        private void SpawnIdealSparkles(RectTransform parentContainer)
        {
            if (parentContainer == null)
                return;

            EnsureFontLoaded();

            const int sparkleCount = 5;
            for (int i = 0; i < sparkleCount; i++)
            {
                ReactionSparkle sparkle = AcquireSparkle(parentContainer);
                string glyph = IdealSparkleGlyphs[i % IdealSparkleGlyphs.Length];
                Color color = IdealSparkleColors[i % IdealSparkleColors.Length];

                sparkle.Label.text = glyph;
                sparkle.Label.color = color;
                sparkle.Label.fontSize = (i % 2 == 0) ? 24 : 20;

                float spreadX = (i - 2) * 26f + UnityEngine.Random.Range(-7f, 7f);
                float startY = UnityEngine.Random.Range(-4f, 14f);

                sparkle.StartPos = new Vector2(spreadX, startY);
                sparkle.Delay = i * 0.055f;
                sparkle.Elapsed = 0f;
                sparkle.Lifetime = UnityEngine.Random.Range(1.05f, 1.32f);
                sparkle.RiseDistance = UnityEngine.Random.Range(56f, 80f);
                sparkle.SwayAmplitude = UnityEngine.Random.Range(7f, 14f);
                sparkle.SwayFrequency = UnityEngine.Random.Range(1.6f, 2.4f);
                sparkle.SwayPhase = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                sparkle.BaseScale = UnityEngine.Random.Range(0.88f, 1.12f);

                sparkle.Rect.anchorMin = new Vector2(0.5f, 0.72f);
                sparkle.Rect.anchorMax = new Vector2(0.5f, 0.72f);
                sparkle.Rect.pivot = new Vector2(0.5f, 0.5f);
                sparkle.Rect.anchoredPosition = sparkle.StartPos;
                sparkle.Rect.localScale = Vector3.one * 0.45f;
                sparkle.CanvasGroup.alpha = 0f;
                sparkle.Root.transform.SetAsLastSibling();
                sparkle.Root.SetActive(true);

                _activeSparkles.Add(sparkle);
            }
        }

        private void UpdateReactionSparkles(float dt)
        {
            if (_activeSparkles.Count == 0)
                return;

            for (int i = _activeSparkles.Count - 1; i >= 0; i--)
            {
                ReactionSparkle s = _activeSparkles[i];
                if (s == null || s.Root == null)
                {
                    _activeSparkles.RemoveAt(i);
                    continue;
                }

                if (s.Delay > 0f)
                {
                    s.Delay -= dt;
                    continue;
                }

                s.Elapsed += dt;
                float t = Mathf.Clamp01(s.Elapsed / Mathf.Max(0.15f, s.Lifetime));
                float ease = EaseOutCubic(t);

                float x = s.StartPos.x + Mathf.Sin(s.Elapsed * s.SwayFrequency + s.SwayPhase) * s.SwayAmplitude * t;
                float y = s.StartPos.y + s.RiseDistance * ease;
                s.Rect.anchoredPosition = new Vector2(x, y);

                float popScale = t < 0.22f
                    ? Mathf.Lerp(0.45f, 1.15f, t / 0.22f)
                    : Mathf.Lerp(1.15f, 0.80f, (t - 0.22f) / 0.78f);
                float finalScale = popScale * s.BaseScale;
                s.Rect.localScale = new Vector3(finalScale, finalScale, 1f);

                float alpha;
                if (t < 0.16f)
                {
                    alpha = t / 0.16f;
                }
                else if (t < 0.52f)
                {
                    alpha = 1f;
                }
                else
                {
                    float fadeInv = 1f - Mathf.Clamp01((t - 0.52f) / 0.48f);
                    alpha = fadeInv * fadeInv;
                }
                s.CanvasGroup.alpha = alpha;

                if (t >= 1f)
                {
                    _activeSparkles.RemoveAt(i);
                    RecycleSparkle(s);
                }
            }
        }

        private ReactionSparkle AcquireSparkle(RectTransform container)
        {
            while (_pooledSparkles.Count > 0)
            {
                ReactionSparkle pooled = _pooledSparkles.Dequeue();
                if (pooled != null && pooled.Root != null)
                {
                    if (pooled.Rect.parent != container)
                        pooled.Rect.SetParent(container, false);
                    return pooled;
                }
            }

            var go = new GameObject("IdealReactionSparkle", typeof(RectTransform), typeof(CanvasGroup), typeof(Text), typeof(Outline));
            go.transform.SetParent(container, false);

            var rect = go.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(44f, 44f);

            var group = go.GetComponent<CanvasGroup>();
            group.interactable = false;
            group.blocksRaycasts = false;

            var label = go.GetComponent<Text>();
            label.font = _cachedFont;
            label.fontSize = 22;
            label.fontStyle = FontStyle.Bold;
            label.alignment = TextAnchor.MiddleCenter;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.raycastTarget = false;

            var outline = go.GetComponent<Outline>();
            outline.effectColor = SparkleOutlineColor;
            outline.effectDistance = new Vector2(1.2f, -1.2f);

            go.SetActive(false);

            return new ReactionSparkle
            {
                Root = go,
                Rect = rect,
                Label = label,
                CanvasGroup = group
            };
        }

        private void RecycleSparkle(ReactionSparkle sparkle)
        {
            if (sparkle == null || sparkle.Root == null)
                return;

            sparkle.Root.SetActive(false);
            if (_pooledSparkles.Count < 18)
                _pooledSparkles.Enqueue(sparkle);
            else
                Destroy(sparkle.Root);
        }

        private void ClearReactionSparkles()
        {
            for (int i = _activeSparkles.Count - 1; i >= 0; i--)
                RecycleSparkle(_activeSparkles[i]);
            _activeSparkles.Clear();
        }

        private void EnsureFontLoaded()
        {
            if (_cachedFont == null)
                _cachedFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        private void ApplyPortrait(CustomerSO customer, CustomerMood mood)
        {
            Sprite sprite = customer != null ? customer.GetPortrait(mood) : null;
            bool hasSprite = sprite != null;

            if (portraitImage != null)
            {
                portraitImage.gameObject.SetActive(hasSprite);
                portraitImage.sprite = sprite;
                portraitImage.preserveAspect = true;
            }

            if (portraitFallbackCard != null)
            {
                portraitFallbackCard.gameObject.SetActive(!hasSprite);
                portraitFallbackCard.color = customer != null
                    ? new Color(customer.accentColor.r * 0.45f, customer.accentColor.g * 0.45f, customer.accentColor.b * 0.45f, 0.96f)
                    : new Color(0.24f, 0.22f, 0.30f, 0.96f);
            }

            if (portraitInitialsText != null)
            {
                portraitInitialsText.gameObject.SetActive(!hasSprite);
                if (!hasSprite)
                    portraitInitialsText.text = FormatInitials(customer);
            }
        }

        private static float EaseOutCubic(float t)
        {
            float inv = 1f - Mathf.Clamp01(t);
            return 1f - (inv * inv * inv);
        }

        private static string FormatInitials(CustomerSO customer)
        {
            string name = customer != null && !string.IsNullOrEmpty(customer.displayName)
                ? customer.displayName.Trim()
                : "П";
            return name.Length >= 2 ? name.Substring(0, 2).ToUpperInvariant() : name.ToUpperInvariant();
        }

        private static Color EvaluateMiniPatienceColor(float normalized)
        {
            float clamped = Mathf.Clamp01(normalized);
            if (clamped >= 0.55f)
            {
                float t = (clamped - 0.55f) / 0.45f;
                return Color.Lerp(MiniPatienceAmberColor, MiniPatienceGreenColor, t);
            }

            if (clamped >= 0.30f)
            {
                float t = (clamped - 0.30f) / 0.25f;
                return Color.Lerp(MiniPatienceRedColor, MiniPatienceAmberColor, t);
            }

            return MiniPatienceRedColor;
        }

        private static string FormatPatienceLabel(PatienceType patience)
        {
            switch (patience)
            {
                case PatienceType.Rushed: return "⏱ Скоро посадка";
                case PatienceType.Standard: return "☕ Обычное ожидание";
                case PatienceType.Relaxed: return "☽ Никуда не спешит";
                default: return string.Empty;
            }
        }
    }
}
