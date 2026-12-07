using NightPlatform.Data;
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
        [SerializeField] private AudioClip catPurrSfx;
        [SerializeField] private AudioClip coinSfx;
        [SerializeField] private AudioClip uiClickSfx;

        private float _masterVolume = 0.8f;
        private float _musicVolume = 0.7f;
        private float _sfxVolume = 0.85f;

        private void Awake()
        {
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
            if (weatherAmbientSource == null) return;

            AudioClip target = stationAmbientClip;
            if (weather == WeatherType.Rain && rainLoopClip != null)
                target = rainLoopClip;
            else if (weather == WeatherType.Snowstorm && snowLoopClip != null)
                target = snowLoopClip;

            if (target == null)
            {
                if (weatherAmbientSource.isPlaying)
                    weatherAmbientSource.Stop();
                return;
            }

            if (weatherAmbientSource.clip == target && weatherAmbientSource.isPlaying)
                return;

            weatherAmbientSource.clip = target;
            weatherAmbientSource.loop = true;
            weatherAmbientSource.Play();
        }

        public void SelectVinylTrack(string vinylId)
        {
            if (musicSource == null) return;

            AudioClip target = defaultLoFiTrack;
            if (vinylId == "reward_vinyl_ilya" && ilyaVinylTrack != null)
                target = ilyaVinylTrack;
            else if (vinylId == "music_midnight_jazz" && midnightJazzTrack != null)
                target = midnightJazzTrack;

            if (target == null) return;
            if (musicSource.clip == target && musicSource.isPlaying) return;

            musicSource.clip = target;
            musicSource.loop = true;
            musicSource.Play();
        }

        public void PlayTrainPass() => PlayOneShotSafe(trainPassSfx, 0.9f);
        public void PlayPour(AudioClip overrideClip = null) => PlayOneShotSafe(overrideClip != null ? overrideClip : pourSfx, 0.85f);
        public void PlayBrewSteam() => PlayOneShotSafe(brewSteamSfx, 0.85f);
        public void PlayCatPurr() => PlayOneShotSafe(catPurrSfx, 0.9f);
        public void PlayCoin() => PlayOneShotSafe(coinSfx, 0.8f);
        public void PlayUiClick() => PlayOneShotSafe(uiClickSfx, 0.65f);

        public void PlayServeChime(SatisfactionTier tier)
        {
            AudioClip clip = tier == SatisfactionTier.Ideal && serveIdealSfx != null
                ? serveIdealSfx
                : serveStandardSfx;
            PlayOneShotSafe(clip, 0.9f);
        }

        private void PlayOneShotSafe(AudioClip clip, float scale)
        {
            if (sfxSource == null || clip == null) return;
            sfxSource.PlayOneShot(clip, Mathf.Clamp01(scale) * _sfxVolume * _masterVolume);
        }

        private void ApplyVolumesInternal()
        {
            AudioListener.volume = _masterVolume;
            if (musicSource != null)
                musicSource.volume = _musicVolume * 0.65f;
            if (weatherAmbientSource != null)
                weatherAmbientSource.volume = _sfxVolume * 0.55f;
            if (sfxSource != null)
                sfxSource.volume = _sfxVolume;
        }
    }
}
