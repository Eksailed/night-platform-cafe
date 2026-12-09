using System;
using NightPlatform.Data;
using UnityEngine;
using UnityEngine.UI;

namespace NightPlatform.UI
{
    public class CustomerCounterView : MonoBehaviour
    {
        [Header("Guest Card")]
        [SerializeField] private GameObject guestRoot;
        [SerializeField] private Image portraitImage;
        [SerializeField] private Image portraitFallbackCard;
        [SerializeField] private Text portraitInitialsText;
        [SerializeField] private Text customerNameText;
        [SerializeField] private Text customerSubtitleText;
        [SerializeField] private Text patienceBadgeText;

        [Header("Patience Bar (hidden for Relaxed)")]
        [SerializeField] private GameObject patienceBarRoot;
        [SerializeField] private Image patienceBarFill;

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

        private static readonly Color WarmFullColor = new Color(0.92f, 0.72f, 0.34f, 1f);
        private static readonly Color WarmMidColor = new Color(0.92f, 0.56f, 0.28f, 1f);
        private static readonly Color WarmLowColor = new Color(0.86f, 0.38f, 0.32f, 1f);

        public event Action OnDialogueAdvanceClicked;

        private void Awake()
        {
            if (dialogueAdvanceButton != null)
                dialogueAdvanceButton.onClick.AddListener(() => OnDialogueAdvanceClicked?.Invoke());
        }

        public void ShowEmptyCounter(string idleMessage = "За окном мерцают огни перрона… ждём следующий поезд.")
        {
            if (slideAnimator != null && guestRoot != null && guestRoot.activeSelf)
                slideAnimator.PlayExit();
            if (guestRoot != null) guestRoot.SetActive(false);
            if (speechBubbleRoot != null) speechBubbleRoot.SetActive(false);
            if (patienceBarRoot != null) patienceBarRoot.SetActive(false);
            if (idleBannerRoot != null) idleBannerRoot.SetActive(true);
            if (idleBannerText != null) idleBannerText.text = idleMessage;
        }

        public void ShowGuest(
            CustomerSO customer,
            CustomerMood mood,
            PatienceType patience,
            string speechLine,
            string hintSummary,
            bool showTapToContinue)
        {
            bool wasHidden = guestRoot == null || !guestRoot.activeSelf;
            if (idleBannerRoot != null) idleBannerRoot.SetActive(false);
            if (guestRoot != null) guestRoot.SetActive(true);
            if (speechBubbleRoot != null) speechBubbleRoot.SetActive(true);
            if (wasHidden && slideAnimator != null) slideAnimator.PlayEnter();

            ApplyPortrait(customer, mood);

            if (customerNameText != null)
                customerNameText.text = customer != null ? customer.displayName : "Пассажир";
            if (customerSubtitleText != null)
                customerSubtitleText.text = customer != null ? customer.roleSubtitle : string.Empty;
            if (patienceBadgeText != null)
                patienceBadgeText.text = FormatPatienceLabel(patience);

            if (patienceBarRoot != null)
                patienceBarRoot.SetActive(patience != PatienceType.Relaxed);

            UpdateDialogueLine(speechLine, mood, customer, hintSummary, showTapToContinue);
        }

        public void UpdateDialogueLine(
            string line,
            CustomerMood mood,
            CustomerSO customer,
            string hintSummary,
            bool showTapToContinue)
        {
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
                dialogueAdvanceButton.interactable = showTapToContinue;
        }

        public void PlayGuestReaction(SatisfactionTier tier)
        {
            if (slideAnimator != null)
                slideAnimator.PlayReaction(tier);
        }

        public void UpdatePatience(PatienceType patienceType, bool hasTimer, float remainingNormalized)
        {
            if (patienceBarRoot == null) return;

            bool shouldShow = patienceType != PatienceType.Relaxed && hasTimer;
            patienceBarRoot.SetActive(shouldShow);

            if (!shouldShow || patienceBarFill == null) return;

            float clamped = Mathf.Clamp01(remainingNormalized);
            patienceBarFill.fillAmount = clamped;
            if (clamped >= 0.5f)
                patienceBarFill.color = WarmFullColor;
            else if (clamped >= 0.25f)
                patienceBarFill.color = WarmMidColor;
            else
                patienceBarFill.color = WarmLowColor;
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
                {
                    string name = customer != null && !string.IsNullOrEmpty(customer.displayName)
                        ? customer.displayName.Trim()
                        : "П";
                    portraitInitialsText.text = name.Length >= 2 ? name.Substring(0, 2).ToUpperInvariant() : name.ToUpperInvariant();
                }
            }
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
