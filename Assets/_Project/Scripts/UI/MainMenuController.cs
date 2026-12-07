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

        [Header("Settings")]
        [SerializeField] private Toggle simplifiedBrewToggle;
        [SerializeField] private Slider masterVolumeSlider;
        [SerializeField] private Text statusNoteText;
        [SerializeField] private string cafeSceneName = "Cafe";

        private SaveData _loadedSave;

        private void Start()
        {
            bool hasExistingSave = File.Exists(SaveSystem.DefaultSavePath);
            _loadedSave = SaveSystem.LoadOrDefault(SaveSystem.DefaultSavePath);
            if (_loadedSave.settings == null)
                _loadedSave.settings = new SaveSettings();

            if (continueButton != null)
            {
                continueButton.gameObject.SetActive(hasExistingSave);
                continueButton.onClick.AddListener(OnContinueClicked);
            }

            if (continueButtonLabel != null && hasExistingSave)
            {
                string nightStr = _loadedSave.currentNight > 12
                    ? $"Бесконечная ночь {_loadedSave.currentNight}"
                    : $"Ночь {_loadedSave.currentNight}/12";
                continueButtonLabel.text = $"Продолжить ({nightStr})";
            }

            if (newGameButton != null)
                newGameButton.onClick.AddListener(OnNewGameClicked);

            if (quitButton != null)
                quitButton.onClick.AddListener(OnQuitClicked);

            if (simplifiedBrewToggle != null)
            {
                simplifiedBrewToggle.isOn = _loadedSave.settings.simplifiedBrewMode;
                simplifiedBrewToggle.onValueChanged.AddListener(val =>
                {
                    _loadedSave.settings.simplifiedBrewMode = val;
                    if (hasExistingSave)
                        SaveSystem.Save(_loadedSave, SaveSystem.DefaultSavePath);
                });
            }

            if (masterVolumeSlider != null)
            {
                masterVolumeSlider.value = Mathf.Clamp01(_loadedSave.settings.masterVolume);
                masterVolumeSlider.onValueChanged.AddListener(val =>
                {
                    _loadedSave.settings.masterVolume = val;
                    AudioListener.volume = val;
                    if (hasExistingSave)
                        SaveSystem.Save(_loadedSave, SaveSystem.DefaultSavePath);
                });
            }

            AudioListener.volume = Mathf.Clamp01(_loadedSave.settings.masterVolume);

            if (statusNoteText != null)
            {
                statusNoteText.text = hasExistingSave
                    ? $"Сохранение найдено · ★ {_loadedSave.reputation:0.0} · ₽ {_loadedSave.money}"
                    : "Смена открывается в 22:00. Добро пожаловать за стойку!";
            }
        }

        private void OnContinueClicked()
        {
            SaveSystem.Save(_loadedSave, SaveSystem.DefaultSavePath);
            SceneManager.LoadScene(cafeSceneName);
        }

        private void OnNewGameClicked()
        {
            bool simplified = simplifiedBrewToggle != null && simplifiedBrewToggle.isOn;
            float masterVol = masterVolumeSlider != null ? masterVolumeSlider.value : 0.8f;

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
