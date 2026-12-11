using System.Collections.Generic;
using NightPlatform.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace NightPlatform.UI
{
    /// <summary>
    /// Global tactile UI click & hover-tick sound provider.
    /// Automatically hooks every Selectable (Button, Toggle, Slider) and HoldPointerTrigger
    /// across both MainMenu and Cafe scenes — including dynamically spawned Shop cards,
    /// Recipe Book entries, Ingredient jars, and Tabs — so every selection plays a crisp,
    /// warm mechanical tick.
    /// </summary>
    public class UiSoundFeedbackManager : MonoBehaviour
    {
        [Header("Audio")]
        [SerializeField] private AudioSource sfxSource;
        [SerializeField] private AudioClip hoverTickClip;
        [SerializeField] private AudioClip clickTickClip;
        [SerializeField] private AudioClip pageFlipClip;

        [Header("Tuning")]
        [SerializeField] [Range(0f, 1f)] private float hoverVolume = 0.52f;
        [SerializeField] [Range(0f, 1f)] private float clickVolume = 0.72f;
        [SerializeField] [Range(0f, 1f)] private float pageFlipVolume = 0.78f;
        [SerializeField] private float minHoverInterval = 0.045f;
        [SerializeField] private float minClickInterval = 0.045f;
        [SerializeField] private float scanIntervalSeconds = 0.40f;

        private static UiSoundFeedbackManager _instance;
        public static UiSoundFeedbackManager Instance => _instance;

        private readonly HashSet<int> _hookedIds = new HashSet<int>();
        private float _lastHoverTime = -10f;
        private float _lastClickTime = -10f;
        private float _nextScanTime;
        private float _sfxVolumeScale = 0.85f;

        private void Awake()
        {
            _instance = this;
            EnsureAudioSource();
            SyncSavedVolume();
            HookAllUiControls();
        }

        private void OnEnable()
        {
            _instance = this;
            _nextScanTime = 0f;
            HookAllUiControls();
        }

        private void OnDestroy()
        {
            if (_instance == this)
                _instance = null;
        }

        private void Update()
        {
            if (Time.unscaledTime >= _nextScanTime)
            {
                _nextScanTime = Time.unscaledTime + scanIntervalSeconds;
                HookAllUiControls();
            }
        }

        public void SetSfxVolumeScale(float sfxScale)
        {
            _sfxVolumeScale = Mathf.Clamp01(sfxScale);
        }

        public void PlayHoverTick()
        {
            if (hoverTickClip == null) return;
            float now = Time.unscaledTime;
            if (now - _lastHoverTime < minHoverInterval) return;
            _lastHoverTime = now;

            EnsureAudioSource();
            if (sfxSource == null) return;
            sfxSource.pitch = Random.Range(0.96f, 1.05f);
            sfxSource.PlayOneShot(hoverTickClip, hoverVolume * _sfxVolumeScale);
        }

        public void PlayClickTick()
        {
            if (clickTickClip == null) return;
            float now = Time.unscaledTime;
            if (now - _lastClickTime < minClickInterval) return;
            _lastClickTime = now;

            EnsureAudioSource();
            if (sfxSource == null) return;
            sfxSource.pitch = Random.Range(0.97f, 1.03f);
            sfxSource.PlayOneShot(clickTickClip, clickVolume * _sfxVolumeScale);
        }

        public void PlayPageFlip()
        {
            AudioClip clip = pageFlipClip != null ? pageFlipClip : clickTickClip;
            if (clip == null) return;

            EnsureAudioSource();
            if (sfxSource == null) return;
            sfxSource.pitch = Random.Range(0.98f, 1.02f);
            sfxSource.PlayOneShot(clip, pageFlipVolume * _sfxVolumeScale);
        }

        private void EnsureAudioSource()
        {
            if (sfxSource == null)
                sfxSource = GetComponent<AudioSource>();
            if (sfxSource == null)
                sfxSource = gameObject.AddComponent<AudioSource>();

            sfxSource.playOnAwake = false;
            sfxSource.loop = false;
            sfxSource.spatialBlend = 0f;
        }

        private void SyncSavedVolume()
        {
            SaveData save = SaveSystem.LoadOrDefault(SaveSystem.DefaultSavePath);
            if (save != null && save.settings != null)
            {
                _sfxVolumeScale = Mathf.Clamp01(save.settings.sfxVolume);
            }
        }

        private void HookAllUiControls()
        {
            Selectable[] selectables = FindObjectsByType<Selectable>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < selectables.Length; i++)
            {
                Selectable sel = selectables[i];
                if (sel == null) continue;
                int id = sel.gameObject.GetInstanceID();
                if (_hookedIds.Add(id))
                {
                    UiSelectableSoundTrigger trigger = sel.GetComponent<UiSelectableSoundTrigger>();
                    if (trigger == null)
                        trigger = sel.gameObject.AddComponent<UiSelectableSoundTrigger>();
                    trigger.Bind(this, sel);
                }
            }

            HoldPointerTrigger[] holdTriggers = FindObjectsByType<HoldPointerTrigger>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < holdTriggers.Length; i++)
            {
                HoldPointerTrigger hold = holdTriggers[i];
                if (hold == null) continue;
                int id = hold.gameObject.GetInstanceID();
                if (_hookedIds.Add(id))
                {
                    UiSelectableSoundTrigger trigger = hold.GetComponent<UiSelectableSoundTrigger>();
                    if (trigger == null)
                        trigger = hold.gameObject.AddComponent<UiSelectableSoundTrigger>();
                    trigger.Bind(this, null);
                }
            }
        }
    }

    /// <summary>
    /// Attached automatically to every UI Selectable and HoldPointerTrigger in the scene
    /// to emit subtle hover ticks when pointing/selecting and crisp clicks when pressing.
    /// </summary>
    [DisallowMultipleComponent]
    public class UiSelectableSoundTrigger : MonoBehaviour, IPointerEnterHandler, IPointerDownHandler, ISelectHandler
    {
        private UiSoundFeedbackManager _manager;
        private Selectable _selectable;

        public void Bind(UiSoundFeedbackManager manager, Selectable selectable)
        {
            _manager = manager;
            _selectable = selectable;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (!CanEmitSound()) return;
            ResolveManager()?.PlayHoverTick();
        }

        public void OnSelect(BaseEventData eventData)
        {
            if (!CanEmitSound()) return;
            // Avoid double-firing when clicking already triggers OnPointerDown
            if (eventData is PointerEventData) return;
            ResolveManager()?.PlayHoverTick();
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (!CanEmitSound()) return;
            ResolveManager()?.PlayClickTick();
        }

        private bool CanEmitSound()
        {
            if (!isActiveAndEnabled) return false;
            if (_selectable != null && !_selectable.IsInteractable()) return false;
            return true;
        }

        private UiSoundFeedbackManager ResolveManager()
        {
            if (_manager == null)
                _manager = UiSoundFeedbackManager.Instance;
            return _manager;
        }
    }
}
