using System;
using System.Collections.Generic;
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

        [Header("Idle Banner")]
        [SerializeField] private GameObject idleBannerRoot;
        [SerializeField] private Text idleBannerText;

        [Header("Polish Animation")]
        [SerializeField] private GuestSlideAnimator slideAnimator;

        private static readonly Color WarmFullColor = new Color(0.92f, 0.72f, 0.28f, 1f);
        private static readonly Color WarmMidColor = new Color(0.92f, 0.52f, 0.20f, 1f);
        private static readonly Color WarmLowColor = new Color(0.84f, 0.24f, 0.22f, 1f);
        private static readonly Color WarmLowPulseHighlight = new Color(0.98f, 0.36f, 0.28f, 1f);

        private static readonly Color MiniPatienceGreenColor = new Color(0.32f, 0.78f, 0.46f, 1f);
        private static readonly Color MiniPatienceAmberColor = new Color(0.95f, 0.68f, 0.22f, 1f);
        private static readonly Color MiniPatienceRedColor = new Color(0.88f, 0.24f, 0.22f, 1f);
        private static readonly Color SelectedSlotGoldColor = new Color(0.96f, 0.78f, 0.34f, 1f);
        private static readonly Color UnselectedPortraitTint = new Color(0.88f, 0.86f, 0.84f, 0.96f);

        private bool _isLowPatience;
        private float _lowPatiencePulsePhase;
        private Color _basePatienceColor = WarmFullColor;
        private CustomerMood _selectedGuestMood = CustomerMood.Neutral;

        public Color TicketInkColor => ticketInkColor;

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
            if (dialogueAdvanceButton != null)
            {
                EnsureOpaqueTicketButtonColors();
                dialogueAdvanceButton.onClick.AddListener(() => OnDialogueAdvanceClicked?.Invoke());
            }

            if (guestSlots != null)
            {
                for (int i = 0; i < guestSlots.Length; i++)
                {
                    CounterGuestSlotUI slot = guestSlots[i];
                    if (slot != null && slot.selectButton != null)
                    {
                        int capturedIndex = i;
                        slot.selectButton.onClick.AddListener(() => OnGuestSlotSelected?.Invoke(capturedIndex));
                    }
                }
            }
        }

        private void Update()
        {
            if (!_isLowPatience)
                return;

            float dt = Time.deltaTime;
            if (dt <= 0f)
                return;

            _lowPatiencePulsePhase += dt * 6.5f;
            float pulse = 0.5f + 0.5f * Mathf.Sin(_lowPatiencePulsePhase);

            if (patienceBarFill != null)
            {
                patienceBarFill.color = Color.Lerp(_basePatienceColor, WarmLowPulseHighlight, pulse * 0.65f);
                if (patienceClockIcon == null && patienceBarFill.fillMethod == Image.FillMethod.Radial360)
                {
                    float scale = 1f + pulse * 0.06f;
                    patienceBarFill.rectTransform.localScale = new Vector3(scale, scale, 1f);
                }
            }

            if (patienceClockIcon != null)
            {
                float scale = 1f + pulse * 0.08f;
                patienceClockIcon.rectTransform.localScale = new Vector3(scale, scale, 1f);
                patienceClockIcon.color = Color.Lerp(ticketInkColor, WarmLowColor, 0.55f + pulse * 0.45f);
            }
        }

        public void ShowEmptyCounter(string idleMessage = "За окном мерцают огни перрона… ждём следующий поезд.")
        {
            if (slideAnimator != null && guestRoot != null && guestRoot.activeSelf)
                slideAnimator.PlayExit();
            if (guestRoot != null) guestRoot.SetActive(false);
            if (guestSlots != null)
            {
                for (int i = 0; i < guestSlots.Length; i++)
                {
                    if (guestSlots[i] != null && guestSlots[i].slotRoot != null)
                        guestSlots[i].slotRoot.SetActive(false);
                }
            }
            if (speechBubbleRoot != null) speechBubbleRoot.SetActive(false);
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

            if (speechBubbleRoot != null) speechBubbleRoot.SetActive(true);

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

            UpdateDialogueLine(speechLine, mood, customer, hintSummary, showTapToContinue);
        }

        public void RefreshGuestSlots(IReadOnlyList<ActiveGuestTicket> activeSlots, int selectedIndex)
        {
            if (!HasMultiGuestSlots)
                return;

            if (guestRoot != null && guestRoot.activeSelf)
                guestRoot.SetActive(false);

            for (int i = 0; i < guestSlots.Length; i++)
            {
                CounterGuestSlotUI slotUi = guestSlots[i];
                if (slotUi == null)
                    continue;

                ActiveGuestTicket ticket = (activeSlots != null && i < activeSlots.Count) ? activeSlots[i] : null;
                bool occupied = ticket != null;

                if (slotUi.slotRoot != null)
                    slotUi.slotRoot.SetActive(occupied);

                if (slotUi.selectButton != null)
                    slotUi.selectButton.interactable = occupied;

                if (!occupied)
                    continue;

                bool isSelected = i == selectedIndex;
                if (slotUi.slotRoot != null)
                {
                    float scale = isSelected ? 1.06f : 0.94f;
                    slotUi.slotRoot.transform.localScale = new Vector3(scale, scale, 1f);
                }

                if (slotUi.selectionHighlight != null)
                {
                    slotUi.selectionHighlight.gameObject.SetActive(isSelected);
                    slotUi.selectionHighlight.color = SelectedSlotGoldColor;
                }

                CustomerSO customer = ticket.Customer;
                CustomerMood mood = isSelected ? _selectedGuestMood : CustomerMood.Neutral;
                Sprite sprite = customer != null ? customer.GetPortrait(mood) : null;
                bool hasSprite = sprite != null;

                if (slotUi.portraitImage != null)
                {
                    slotUi.portraitImage.gameObject.SetActive(hasSprite);
                    slotUi.portraitImage.sprite = sprite;
                    slotUi.portraitImage.preserveAspect = true;
                    slotUi.portraitImage.color = isSelected ? Color.white : UnselectedPortraitTint;
                }

                if (slotUi.fallbackBadge != null)
                {
                    slotUi.fallbackBadge.gameObject.SetActive(!hasSprite);
                    slotUi.fallbackBadge.color = customer != null
                        ? new Color(customer.accentColor.r * 0.45f, customer.accentColor.g * 0.45f, customer.accentColor.b * 0.45f, 0.96f)
                        : new Color(0.24f, 0.22f, 0.30f, 0.96f);
                }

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
                    }
                }
            }
        }

        public void UpdateDialogueLine(
            string line,
            CustomerMood mood,
            CustomerSO customer,
            string hintSummary,
            bool showTapToContinue)
        {
            _selectedGuestMood = mood;
            ApplyPortrait(customer, mood);

            if (speechText != null)
                speechText.text = string.IsNullOrEmpty(line) ? "…" : line;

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
            if (slideAnimator != null && !HasMultiGuestSlots)
                slideAnimator.PlayReaction(tier);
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
            Color targetColor;
            if (clamped >= 0.5f)
            {
                float t = (clamped - 0.5f) / 0.5f;
                targetColor = Color.Lerp(WarmMidColor, WarmFullColor, t);
            }
            else if (clamped >= 0.25f)
            {
                float t = (clamped - 0.25f) / 0.25f;
                targetColor = Color.Lerp(WarmLowColor, WarmMidColor, t);
            }
            else
            {
                targetColor = WarmLowColor;
            }

            _basePatienceColor = targetColor;
            bool lowNow = clamped < 0.25f;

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
                    float urgency = clamped < 0.5f ? (1f - ((clamped - 0.25f) / 0.25f)) * 0.55f : 0f;
                    patienceClockIcon.color = Color.Lerp(ticketInkColor, WarmMidColor, urgency);
                }
            }
        }

        private void ResetLowPatiencePulse()
        {
            _isLowPatience = false;
            _lowPatiencePulsePhase = 0f;

            if (patienceClockIcon != null)
            {
                patienceClockIcon.rectTransform.localScale = Vector3.one;
                patienceClockIcon.color = ticketInkColor;
            }

            if (patienceBarFill != null && patienceBarFill.fillMethod == Image.FillMethod.Radial360)
            {
                patienceBarFill.rectTransform.localScale = Vector3.one;
            }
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

            if (clamped >= 0.25f)
            {
                float t = (clamped - 0.25f) / 0.30f;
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
