using System;
using UnityEngine;
using UnityEngine.UI;

namespace NightPlatform.UI
{
    /// <summary>
    /// Gentle, non-blocking 4-step Night 1 tutorial banner that guides the player through
    /// adding a base, brewing, serving, and watching guest patience. Automatically hides once
    /// dismissed or on Night >= 2.
    /// </summary>
    public class FirstNightTutorialOverlay : MonoBehaviour
    {
        public const int StepCount = 4;

        private static readonly string[] StepTexts =
        {
            "Подсказка 1/4: Нажмите на базу (Эспрессо / Чай / Какао) и при желании добавьте жидкость и специи.",
            "Подсказка 2/4: Зажмите кнопку «Пролив» и отпустите в золотой зоне — или включите упрощённую варку в настройках.",
            "Подсказка 3/4: Нажмите «Подать», чтобы угостить пассажира и получить оплату и чаевые.",
            "Подсказка 4/4: Следите за полоской ожидания у спешащих гостей. Неспешные завсегдатаи никуда не торопятся!"
        };

        [Header("Banner UI")]
        [SerializeField] private GameObject bannerRoot;
        [SerializeField] private Text hintText;
        [SerializeField] private Text stepCounterText;
        [SerializeField] private Button dismissButton;
        [SerializeField] private CanvasGroup canvasGroup;
        [SerializeField] private float fadeDuration = 0.22f;

        private int _currentStep = -1;
        private bool _isActive;
        private bool _isDismissed;
        private bool _isFading;
        private float _fadeTarget;

        public int CurrentStep => _currentStep;
        public bool IsActive => _isActive;
        public bool IsDismissed => _isDismissed;
        public string CurrentHintText => _currentStep >= 0 && _currentStep < StepTexts.Length ? StepTexts[_currentStep] : string.Empty;

        public event Action<int> OnStepChanged;
        public event Action OnDismissed;

        private void Awake()
        {
            WireDismissButton();
            ApplyNonBlockingDefaults();
            HideImmediate();
        }

        public static string GetStepText(int stepIndex)
        {
            if (stepIndex < 0 || stepIndex >= StepTexts.Length)
                return string.Empty;

            return StepTexts[stepIndex];
        }

        public void Configure(GameObject root, Text text, Button dismissBtn, CanvasGroup group = null, Text counterText = null)
        {
            bannerRoot = root;
            hintText = text;
            stepCounterText = counterText;
            dismissButton = dismissBtn;
            canvasGroup = group;

            WireDismissButton();
            ApplyNonBlockingDefaults();
        }

        public void BeginIfFirstNight(int currentNight)
        {
            if (currentNight >= 2 || currentNight < 1)
            {
                _isActive = false;
                _currentStep = -1;
                HideImmediate();
                return;
            }

            if (_isDismissed)
            {
                _isActive = false;
                _currentStep = -1;
                HideImmediate();
                return;
            }

            _isActive = true;
            SetStep(0);
            ShowBanner();
        }

        public void NotifyBaseAdded()
        {
            if (!_isActive || _isDismissed)
                return;

            if (_currentStep == 0)
                SetStep(1);
        }

        public void NotifyBrewCompleted()
        {
            if (!_isActive || _isDismissed)
                return;

            if (_currentStep <= 1)
                SetStep(2);
        }

        public void NotifyDrinkServed()
        {
            if (!_isActive || _isDismissed)
                return;

            if (_currentStep <= 2)
                SetStep(3);
        }

        public void Dismiss()
        {
            if (_isDismissed && !_isActive)
            {
                HideImmediate();
                return;
            }

            _isDismissed = true;
            _isActive = false;
            _currentStep = -1;

            if (canvasGroup != null && gameObject.activeInHierarchy && fadeDuration > 0.01f)
            {
                _fadeTarget = 0f;
                _isFading = true;
            }
            else
            {
                HideImmediate();
            }

            OnDismissed?.Invoke();
        }

        private void Update()
        {
            if (!_isFading || canvasGroup == null)
                return;

            float step = Time.unscaledDeltaTime / Mathf.Max(0.05f, fadeDuration);
            canvasGroup.alpha = Mathf.MoveTowards(canvasGroup.alpha, _fadeTarget, step);

            if (Mathf.Approximately(canvasGroup.alpha, _fadeTarget))
            {
                _isFading = false;
                if (_fadeTarget <= 0f)
                    SetBannerRootActive(false);
            }
        }

        private void SetStep(int stepIndex)
        {
            int clamped = Mathf.Clamp(stepIndex, 0, StepTexts.Length - 1);
            if (_currentStep == clamped && _isActive)
                return;

            _currentStep = clamped;

            if (hintText != null)
                hintText.text = StepTexts[_currentStep];

            if (stepCounterText != null)
                stepCounterText.text = $"{_currentStep + 1}/{StepCount}";

            OnStepChanged?.Invoke(_currentStep);
        }

        private void ShowBanner()
        {
            SetBannerRootActive(true);
            ApplyNonBlockingDefaults();

            if (canvasGroup != null)
            {
                if (gameObject.activeInHierarchy && fadeDuration > 0.01f)
                {
                    canvasGroup.alpha = 0f;
                    _fadeTarget = 1f;
                    _isFading = true;
                }
                else
                {
                    canvasGroup.alpha = 1f;
                    _isFading = false;
                }
            }
        }

        private void HideImmediate()
        {
            _isFading = false;
            if (canvasGroup != null)
                canvasGroup.alpha = 0f;
            SetBannerRootActive(false);
        }

        private void SetBannerRootActive(bool active)
        {
            if (bannerRoot != null)
                bannerRoot.SetActive(active);
        }

        private void WireDismissButton()
        {
            if (dismissButton != null)
            {
                dismissButton.onClick.RemoveListener(Dismiss);
                dismissButton.onClick.AddListener(Dismiss);
            }
        }

        private void ApplyNonBlockingDefaults()
        {
            // Keep the hint text non-raycast so only the optional dismiss button intercepts clicks.
            if (hintText != null)
                hintText.raycastTarget = false;
            if (stepCounterText != null)
                stepCounterText.raycastTarget = false;
        }
    }
}
