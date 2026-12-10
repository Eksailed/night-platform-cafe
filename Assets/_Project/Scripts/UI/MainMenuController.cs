using System.IO;
using NightPlatform.Core;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace NightPlatform.UI
{
    public class MainMenuController : MonoBehaviour
    {
        [Header("Buttons")]
        [SerializeField] private Button continueButton;
        [SerializeField] private Text continueButtonLabel;
        [SerializeField] private Button newGameButton;
        [SerializeField] private Button quitButton;

        [Header("Journal Page-Flip Navigation (Optional)")]
        [SerializeField] private GameObject menuPageRoot;
        [SerializeField] private GameObject settingsPageRoot;
        [SerializeField] private Button openSettingsButton;
        [SerializeField] private Button backFromSettingsButton;
        [SerializeField] private Text nightStampText;
        [SerializeField] private Text volumePercentText;

        [Header("Settings")]
        [SerializeField] private Toggle simplifiedBrewToggle;
        [SerializeField] private Slider masterVolumeSlider;
        [SerializeField] private Text statusNoteText;
        [SerializeField] private string cafeSceneName = "Cafe";

        private SaveData _loadedSave;
        private bool _hasExistingSave;

        private void Start()
        {
            _hasExistingSave = File.Exists(SaveSystem.DefaultSavePath);
            _loadedSave = SaveSystem.LoadOrDefault(SaveSystem.DefaultSavePath);
            if (_loadedSave.settings == null)
                _loadedSave.settings = new SaveSettings();

            if (continueButton != null)
            {
                continueButton.gameObject.SetActive(_hasExistingSave);
                continueButton.onClick.AddListener(OnContinueClicked);
            }

            if (continueButtonLabel != null && _hasExistingSave)
            {
                string nightStr = _loadedSave.currentNight > 12
                    ? $"Бесконечная ночь {_loadedSave.currentNight}"
                    : $"Ночь {_loadedSave.currentNight}/12";
                continueButtonLabel.text = $"I.  Продолжить ({nightStr})  →";
            }

            if (newGameButton != null)
                newGameButton.onClick.AddListener(OnNewGameClicked);

            if (quitButton != null)
                quitButton.onClick.AddListener(OnQuitClicked);

            if (openSettingsButton != null)
                openSettingsButton.onClick.AddListener(() => ShowSettingsPage(true));

            if (backFromSettingsButton != null)
                backFromSettingsButton.onClick.AddListener(() => ShowSettingsPage(false));

            ShowSettingsPage(false);

            if (simplifiedBrewToggle != null)
            {
                simplifiedBrewToggle.isOn = _loadedSave.settings.simplifiedBrewMode;
                simplifiedBrewToggle.onValueChanged.AddListener(val =>
                {
                    _loadedSave.settings.simplifiedBrewMode = val;
                    if (_hasExistingSave)
                        SaveSystem.Save(_loadedSave, SaveSystem.DefaultSavePath);
                });
            }

            float vol = Mathf.Clamp01(_loadedSave.settings.masterVolume);
            if (masterVolumeSlider != null)
            {
                masterVolumeSlider.value = vol;
                masterVolumeSlider.onValueChanged.AddListener(val =>
                {
                    _loadedSave.settings.masterVolume = val;
                    AudioListener.volume = val;
                    UpdateVolumeLabel(val);
                    if (_hasExistingSave)
                        SaveSystem.Save(_loadedSave, SaveSystem.DefaultSavePath);
                });
            }
            UpdateVolumeLabel(vol);
            AudioListener.volume = vol;

            if (nightStampText != null)
            {
                nightStampText.text = _hasExistingSave
                    ? (_loadedSave.currentNight > 12
                        ? $"Бесконечная ночь {_loadedSave.currentNight}"
                        : $"Ночь {_loadedSave.currentNight} из 12")
                    : "Первая смена · 22:00";
            }

            if (statusNoteText != null)
            {
                statusNoteText.text = _hasExistingSave
                    ? $"★ {_loadedSave.reputation:0.0}  ·  ₽ {_loadedSave.money}"
                    : "Добро пожаловать за стойку!";
            }
        }

        private void ShowSettingsPage(bool showSettings)
        {
            if (menuPageRoot != null)
                menuPageRoot.SetActive(!showSettings);
            if (settingsPageRoot != null)
                settingsPageRoot.SetActive(showSettings);
        }

        private void UpdateVolumeLabel(float value)
        {
            if (volumePercentText != null)
                volumePercentText.text = $"{Mathf.RoundToInt(Mathf.Clamp01(value) * 100f)}%";
        }

        private void OnContinueClicked()
        {
            SaveSystem.Save(_loadedSave, SaveSystem.DefaultSavePath);
            SceneManager.LoadScene(cafeSceneName);
        }

        private void OnNewGameClicked()
        {
            bool simplified = simplifiedBrewToggle != null && simplifiedBrewToggle.isOn;
            float masterVol = masterVolumeSlider != null ? masterVolumeSlider.value : 0.85f;

            SaveSystem.DeleteSave(SaveSystem.DefaultSavePath);
            SaveData fresh = SaveSystem.LoadOrDefault(SaveSystem.DefaultSavePath);
            if (fresh.settings == null)
                fresh.settings = new SaveSettings();
            fresh.settings.simplifiedBrewMode = simplified;
            fresh.settings.masterVolume = masterVol;
            SaveSystem.Save(fresh, SaveSystem.DefaultSavePath);

            SceneManager.LoadScene(cafeSceneName);
        }

        private void OnQuitClicked()
        {
            Application.Quit();
        }
    }
}
