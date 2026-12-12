using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace NightPlatform.UI
{
    /// <summary>
    /// Central font provider that supplies the bundled Cyrillic + symbols TTF font
    /// (required for WebGL where OS fonts are unavailable and LegacyRuntime.ttf lacks Cyrillic).
    /// Also upgrades any legacy built-in font references automatically on scene load.
    /// </summary>
    public static class UiFontProvider
    {
        private const string BundledFontResourcePath = "Fonts/NightPlatformUI";
        private static Font _cachedFont;
        private static bool _hookRegistered;

        public static Font GetFont()
        {
            if (_cachedFont == null)
            {
                _cachedFont = Resources.Load<Font>(BundledFontResourcePath);
                if (_cachedFont == null)
                    _cachedFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            }
            return _cachedFont;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void InitSceneHook()
        {
            if (!_hookRegistered)
            {
                _hookRegistered = true;
                SceneManager.sceneLoaded += OnSceneLoaded;
            }
            ApplyToAllActiveSceneTexts();
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            ApplyToAllActiveSceneTexts();
        }

        public static void ApplyToAllActiveSceneTexts()
        {
            Font bundled = GetFont();
            if (bundled == null)
                return;

            Text[] allTexts = Object.FindObjectsByType<Text>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < allTexts.Length; i++)
            {
                Text t = allTexts[i];
                if (t == null) continue;
                if (t.font == null || t.font.name == "LegacyRuntime" || t.font.name == "Arial")
                {
                    t.font = bundled;
                }
            }
        }
    }
}
