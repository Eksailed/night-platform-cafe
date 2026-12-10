using System.Collections;
using NightPlatform.Core;
using NightPlatform.Data;
using NightPlatform.Economy;
using UnityEngine;

namespace NightPlatform.Atmosphere
{
    public class AudioAtmosphereController : MonoBehaviour
    {
        [Header("Audio Sources")]
        [SerializeField] private AudioSource musicSource;
        [SerializeField] private AudioSource weatherAmbientSource;
        [SerializeField] private AudioSource sfxSource;

        [Header("Music Clips (Optional CC0)")]
        [SerializeField] private AudioClip defaultLoFiTrack;
        [SerializeField] private AudioClip ilyaVinylTrack;
        [SerializeField] private AudioClip midnightJazzTrack;
        [SerializeField] private AudioClip rainyLofiTrack;
        [SerializeField] private AudioClip stationWaltzTrack;

        [Header("Ambient Loops (Optional CC0)")]
        [SerializeField] private AudioClip rainLoopClip;
        [SerializeField] private AudioClip snowLoopClip;
        [SerializeField] private AudioClip stationAmbientClip;

        [Header("One-Shot SFX (Optional CC0)")]
        [SerializeField] private AudioClip trainPassSfx;
        [SerializeField] private AudioClip pourSfx;
        [SerializeField] private AudioClip brewSteamSfx;
        [SerializeField] private AudioClip serveIdealSfx;
        [SerializeField] private AudioClip serveStandardSfx;
        [SerializeField] private AudioClip serveMismatchSfx;
        [SerializeField] private AudioClip catPurrSfx;
        [SerializeField] private AudioClip coinSfx;
        [SerializeField] private AudioClip uiClickSfx;

        [Header("Transitions")]
        [SerializeField] private float musicCrossfadeSeconds = 0.85f;
        [SerializeField] private float ambientCrossfadeSeconds = 1.1f;

        private const float MusicBaseGain = 0.65f;
        private const float AmbientBaseGain = 0.55f;

        private float _masterVolume = 0.8f;
        private float _musicVolume = 0.7f;
        private float _sfxVolume = 0.85f;

        private AudioSource _musicFadeOutSource;
        private AudioSource _ambientFadeOutSource;

        private float _musicFadeFactor = 1f;
        private float _musicFadeOutFactor;
        private float _ambientFadeFactor = 1f;
        private float _ambientFadeOutFactor;

        private Coroutine _musicFadeCoroutine;
        private Coroutine _ambientFadeCoroutine;
        private AudioClip _activeMusicClip;
        private AudioClip _activeAmbientClip;

        private void Awake()
        {
            EnsureAudioSources();
            ApplyVolumesInternal();
        }

        private void OnDisable()
        {
            if (_musicFadeCoroutine != null)
            {
                StopCoroutine(_musicFadeCoroutine);
                _musicFadeCoroutine = null;
                _musicFadeFactor = 1f;
                _musicFadeOutFactor = 0f;
                if (_musicFadeOutSource != null && _musicFadeOutSource.isPlaying)
                    _musicFadeOutSource.Stop();
            }

            if (_ambientFadeCoroutine != null)
            {
                StopCoroutine(_ambientFadeCoroutine);
                _ambientFadeCoroutine = null;
                _ambientFadeFactor = 1f;
                _ambientFadeOutFactor = 0f;
                if (_ambientFadeOutSource != null && _ambientFadeOutSource.isPlaying)
                    _ambientFadeOutSource.Stop();
            }

            ApplyVolumesInternal();
        }

        public void ApplyVolumeSettings(float master, float music, float sfx)
        {
            _masterVolume = Mathf.Clamp01(master);
            _musicVolume = Mathf.Clamp01(music);
            _sfxVolume = Mathf.Clamp01(sfx);
            ApplyVolumesInternal();
        }

        public void SetWeatherAmbient(WeatherType weather)
        {
            EnsureAudioSources();
            if (weatherAmbientSource == null) return;

            AudioClip target = stationAmbientClip;
            if (weather == WeatherType.Rain && rainLoopClip != null)
                target = rainLoopClip;
            else if (weather == WeatherType.Snowstorm && snowLoopClip != null)
                target = snowLoopClip;

            if (target == null)
            {
                _activeAmbientClip = null;
                if (weatherAmbientSource.isPlaying)
                {
                    if (isActiveAndEnabled && ambientCrossfadeSeconds > 0.01f)
                    {
                        if (_ambientFadeCoroutine != null)
                            StopCoroutine(_ambientFadeCoroutine);
                        _ambientFadeCoroutine = StartCoroutine(FadeOutAndStopAmbientCoroutine(ambientCrossfadeSeconds));
                    }
                    else
                    {
                        weatherAmbientSource.Stop();
                    }
                }
                return;
            }

            if (_activeAmbientClip == target && weatherAmbientSource.clip == target && weatherAmbientSource.isPlaying)
                return;

            _activeAmbientClip = target;
            TransitionLoopChannel(
                primary: weatherAmbientSource,
                fadeOutSource: EnsureFadeOutSource(ref _ambientFadeOutSource, "WeatherAmbientFadeOutSource"),
                targetClip: target,
                duration: ambientCrossfadeSeconds,
                isMusic: false);
        }

        public void SelectVinylTrack(string vinylId)
        {
            EnsureAudioSources();
            if (musicSource == null) return;

            AudioClip target = defaultLoFiTrack;
            if (vinylId == "reward_vinyl_ilya" && ilyaVinylTrack != null)
                target = ilyaVinylTrack;
            else if (vinylId == "music_midnight_jazz" && midnightJazzTrack != null)
                target = midnightJazzTrack;
            else if (vinylId == "music_rainy_lofi" && rainyLofiTrack != null)
                target = rainyLofiTrack;
            else if (vinylId == "music_station_waltz" && stationWaltzTrack != null)
                target = stationWaltzTrack;

            if (target == null) return;
            if (_activeMusicClip == target && musicSource.clip == target && musicSource.isPlaying) return;

            _activeMusicClip = target;
            TransitionLoopChannel(
                primary: musicSource,
                fadeOutSource: EnsureFadeOutSource(ref _musicFadeOutSource, "MusicFadeOutSource"),
                targetClip: target,
                duration: musicCrossfadeSeconds,
                isMusic: true);
        }

        public void SyncMusicSelection(string vinylId)
        {
            SelectVinylTrack(vinylId);
        }

        public void SyncMusicSelection(ShopService shopService, SaveData saveData)
        {
            string selectedId = saveData != null ? saveData.selectedVinylId : null;
            if (string.IsNullOrEmpty(selectedId) && shopService != null)
            {
                if (shopService.HasStoryReward("reward_vinyl_ilya"))
                    selectedId = "reward_vinyl_ilya";
                else if (shopService.IsUpgradeOwned("music_station_waltz"))
                    selectedId = "music_station_waltz";
                else if (shopService.IsUpgradeOwned("music_rainy_lofi"))
                    selectedId = "music_rainy_lofi";
                else if (shopService.IsUpgradeOwned("music_midnight_jazz"))
                    selectedId = "music_midnight_jazz";
            }

            SelectVinylTrack(selectedId);
        }

        public void PlayTrainPass() => PlayOneShotSafe(trainPassSfx, 0.9f);
        public void PlayPour(AudioClip overrideClip = null) => PlayOneShotSafe(overrideClip != null ? overrideClip : pourSfx, 0.85f);
        public void PlayBrewSteam() => PlayOneShotSafe(brewSteamSfx, 0.85f);
        public void PlayCatPurr() => PlayOneShotSafe(catPurrSfx, 0.9f);
        public void PlayCoin() => PlayOneShotSafe(coinSfx, 0.8f);
        public void PlayUiClick() => PlayOneShotSafe(uiClickSfx, 0.65f);

        public void PlayServeChime(SatisfactionTier tier)
        {
            AudioClip clip;
            if (tier == SatisfactionTier.Ideal && serveIdealSfx != null)
                clip = serveIdealSfx;
            else if (tier == SatisfactionTier.Mismatch && serveMismatchSfx != null)
                clip = serveMismatchSfx;
            else
                clip = serveStandardSfx;

            PlayOneShotSafe(clip, 0.9f);
        }

        private void PlayOneShotSafe(AudioClip clip, float scale)
        {
            if (clip == null) return;
            EnsureAudioSources();
            if (sfxSource == null) return;
            sfxSource.PlayOneShot(clip, Mathf.Clamp01(scale));
        }

        private void TransitionLoopChannel(AudioSource primary, AudioSource fadeOutSource, AudioClip targetClip, float duration, bool isMusic)
        {
            if (isMusic && _musicFadeCoroutine != null)
            {
                StopCoroutine(_musicFadeCoroutine);
                _musicFadeCoroutine = null;
            }
            else if (!isMusic && _ambientFadeCoroutine != null)
            {
                StopCoroutine(_ambientFadeCoroutine);
                _ambientFadeCoroutine = null;
            }

            if (!isActiveAndEnabled || duration <= 0.01f)
            {
                if (fadeOutSource != null && fadeOutSource.isPlaying)
                    fadeOutSource.Stop();

                primary.clip = targetClip;
                primary.loop = true;
                primary.time = 0f;

                if (isMusic)
                {
                    _musicFadeFactor = 1f;
                    _musicFadeOutFactor = 0f;
                }
                else
                {
                    _ambientFadeFactor = 1f;
                    _ambientFadeOutFactor = 0f;
                }

                ApplyVolumesInternal();
                primary.Play();
                return;
            }

            bool hasPrevious = primary.isPlaying && primary.clip != null && primary.clip != targetClip;
            float previousStartFactor = isMusic ? _musicFadeFactor : _ambientFadeFactor;

            if (hasPrevious && fadeOutSource != null)
            {
                fadeOutSource.clip = primary.clip;
                fadeOutSource.loop = true;
                fadeOutSource.time = Mathf.Clamp(primary.time, 0f, Mathf.Max(0f, primary.clip.length - 0.01f));
                fadeOutSource.Play();
            }
            else if (fadeOutSource != null && fadeOutSource.isPlaying)
            {
                fadeOutSource.Stop();
                previousStartFactor = 0f;
            }

            primary.clip = targetClip;
            primary.loop = true;
            primary.time = 0f;

            if (isMusic)
            {
                _musicFadeFactor = 0f;
                _musicFadeOutFactor = hasPrevious ? previousStartFactor : 0f;
                ApplyVolumesInternal();
                primary.Play();
                _musicFadeCoroutine = StartCoroutine(CrossfadeChannelCoroutine(fadeOutSource, duration, hasPrevious, previousStartFactor, true));
            }
            else
            {
                _ambientFadeFactor = 0f;
                _ambientFadeOutFactor = hasPrevious ? previousStartFactor : 0f;
                ApplyVolumesInternal();
                primary.Play();
                _ambientFadeCoroutine = StartCoroutine(CrossfadeChannelCoroutine(fadeOutSource, duration, hasPrevious, previousStartFactor, false));
            }
        }

        private IEnumerator CrossfadeChannelCoroutine(AudioSource fadeOutSource, float duration, bool hasPrevious, float previousStartFactor, bool isMusic)
        {
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                // Equal-power sinusoidal curve avoids any mid-transition volume dip.
                float fadeIn = Mathf.Sin(t * Mathf.PI * 0.5f);
                float fadeOut = hasPrevious ? Mathf.Cos(t * Mathf.PI * 0.5f) * previousStartFactor : 0f;

                if (isMusic)
                {
                    _musicFadeFactor = fadeIn;
                    _musicFadeOutFactor = fadeOut;
                }
                else
                {
                    _ambientFadeFactor = fadeIn;
                    _ambientFadeOutFactor = fadeOut;
                }

                ApplyVolumesInternal();
                yield return null;
            }

            if (fadeOutSource != null && fadeOutSource.isPlaying)
                fadeOutSource.Stop();

            if (isMusic)
            {
                _musicFadeFactor = 1f;
                _musicFadeOutFactor = 0f;
                _musicFadeCoroutine = null;
            }
            else
            {
                _ambientFadeFactor = 1f;
                _ambientFadeOutFactor = 0f;
                _ambientFadeCoroutine = null;
            }

            ApplyVolumesInternal();
        }

        private IEnumerator FadeOutAndStopAmbientCoroutine(float duration)
        {
            float startPrimary = _ambientFadeFactor;
            float startSecondary = _ambientFadeOutFactor;
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float decay = Mathf.Cos(t * Mathf.PI * 0.5f);
                _ambientFadeFactor = startPrimary * decay;
                _ambientFadeOutFactor = startSecondary * decay;
                ApplyVolumesInternal();
                yield return null;
            }

            if (weatherAmbientSource != null && weatherAmbientSource.isPlaying)
                weatherAmbientSource.Stop();
            if (_ambientFadeOutSource != null && _ambientFadeOutSource.isPlaying)
                _ambientFadeOutSource.Stop();

            _ambientFadeFactor = 1f;
            _ambientFadeOutFactor = 0f;
            _ambientFadeCoroutine = null;
            ApplyVolumesInternal();
        }

        private void EnsureAudioSources()
        {
            if (musicSource == null)
                musicSource = CreateFallbackSource("MusicSource", true);
            if (weatherAmbientSource == null)
                weatherAmbientSource = CreateFallbackSource("WeatherAmbientSource", true);
            if (sfxSource == null)
                sfxSource = CreateFallbackSource("SfxSource", false);
        }

        private AudioSource EnsureFadeOutSource(ref AudioSource slot, string childName)
        {
            if (slot == null)
                slot = CreateFallbackSource(childName, true);
            return slot;
        }

        private AudioSource CreateFallbackSource(string childName, bool loop)
        {
            Transform existing = transform.Find(childName);
            GameObject child = existing != null ? existing.gameObject : new GameObject(childName);
            if (existing == null)
                child.transform.SetParent(transform, false);

            AudioSource src = child.GetComponent<AudioSource>();
            if (src == null)
                src = child.AddComponent<AudioSource>();

            src.playOnAwake = false;
            src.loop = loop;
            src.spatialBlend = 0f;
            return src;
        }

        private void ApplyVolumesInternal()
        {
            AudioListener.volume = _masterVolume;

            float musicBase = _musicVolume * MusicBaseGain;
            if (musicSource != null)
                musicSource.volume = musicBase * _musicFadeFactor;
            if (_musicFadeOutSource != null)
                _musicFadeOutSource.volume = musicBase * _musicFadeOutFactor;

            float ambientBase = _sfxVolume * AmbientBaseGain;
            if (weatherAmbientSource != null)
                weatherAmbientSource.volume = ambientBase * _ambientFadeFactor;
            if (_ambientFadeOutSource != null)
                _ambientFadeOutSource.volume = ambientBase * _ambientFadeOutFactor;

            if (sfxSource != null)
                sfxSource.volume = _sfxVolume;
        }
    }
}
