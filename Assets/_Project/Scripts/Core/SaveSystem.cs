using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace NightPlatform.Core
{
    public static class SaveSystem
    {
        public const string DefaultFileName = "night_platform_save.json";
        private const string WebGlPrefsKey = "night_platform_save_v1";

        public static string DefaultSavePath => Path.Combine(Application.persistentDataPath, DefaultFileName);

        public static bool HasSave(string path = null)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            if (string.IsNullOrEmpty(path) || string.Equals(path, DefaultSavePath, StringComparison.Ordinal))
            {
                return PlayerPrefs.HasKey(WebGlPrefsKey) && !string.IsNullOrWhiteSpace(PlayerPrefs.GetString(WebGlPrefsKey, string.Empty));
            }
#endif
            string targetPath = ResolvePath(path);
            return File.Exists(targetPath);
        }

        public static void Save(SaveData data, string path = null)
        {
            string targetPath = ResolvePath(path);
            SaveData payload = data ?? SaveData.CreateDefault();
            payload.EnsureInitialized();
            payload.saveVersion = SaveData.CurrentVersion;
            string json = JsonUtility.ToJson(payload, true);

#if UNITY_WEBGL && !UNITY_EDITOR
            if (string.IsNullOrEmpty(path) || string.Equals(path, DefaultSavePath, StringComparison.Ordinal))
            {
                PlayerPrefs.SetString(WebGlPrefsKey, json);
                PlayerPrefs.Save();
                return;
            }
#endif

            string directory = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string tempPath = targetPath + ".tmp";

            File.WriteAllText(tempPath, json, Encoding.UTF8);

            if (File.Exists(targetPath))
            {
                try
                {
                    File.Replace(tempPath, targetPath, null);
                }
                catch (Exception)
                {
                    File.Delete(targetPath);
                    File.Move(tempPath, targetPath);
                }
            }
            else
            {
                File.Move(tempPath, targetPath);
            }
        }

        public static SaveData LoadOrDefault(string path = null)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            if (string.IsNullOrEmpty(path) || string.Equals(path, DefaultSavePath, StringComparison.Ordinal))
            {
                string webJson = PlayerPrefs.GetString(WebGlPrefsKey, string.Empty);
                return ParseOrDefault(webJson);
            }
#endif
            string targetPath = ResolvePath(path);
            if (!File.Exists(targetPath))
            {
                return SaveData.CreateDefault();
            }

            try
            {
                string json = File.ReadAllText(targetPath, Encoding.UTF8);
                return ParseOrDefault(json);
            }
            catch (Exception)
            {
                return SaveData.CreateDefault();
            }
        }

        private static SaveData ParseOrDefault(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return SaveData.CreateDefault();

            try
            {
                string trimmed = json.Trim();
                if (!trimmed.StartsWith("{", StringComparison.Ordinal)
                    || !trimmed.EndsWith("}", StringComparison.Ordinal))
                {
                    return SaveData.CreateDefault();
                }

                SaveData loaded = JsonUtility.FromJson<SaveData>(trimmed);
                if (loaded == null)
                    return SaveData.CreateDefault();

                loaded.EnsureInitialized();
                return loaded;
            }
            catch (Exception)
            {
                return SaveData.CreateDefault();
            }
        }

        public static void DeleteSave(string path = null)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            if (string.IsNullOrEmpty(path) || string.Equals(path, DefaultSavePath, StringComparison.Ordinal))
            {
                PlayerPrefs.DeleteKey(WebGlPrefsKey);
                PlayerPrefs.Save();
                return;
            }
#endif
            string targetPath = ResolvePath(path);
            string tempPath = targetPath + ".tmp";

            try
            {
                if (File.Exists(targetPath))
                {
                    File.Delete(targetPath);
                }

                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }
            }
            catch (Exception)
            {
                // Ignore IO cleanup errors when deleting non-essential save files.
            }
        }

        private static string ResolvePath(string path)
        {
            return string.IsNullOrEmpty(path) ? DefaultSavePath : path;
        }
    }
}
