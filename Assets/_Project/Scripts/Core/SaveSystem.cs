using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace NightPlatform.Core
{
    public static class SaveSystem
    {
        public const string DefaultFileName = "night_platform_save.json";

        public static string DefaultSavePath => Path.Combine(Application.persistentDataPath, DefaultFileName);

        public static void Save(SaveData data, string path = null)
        {
            string targetPath = ResolvePath(path);
            SaveData payload = data ?? SaveData.CreateDefault();
            payload.EnsureInitialized();
            payload.saveVersion = SaveData.CurrentVersion;

            string directory = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string json = JsonUtility.ToJson(payload, true);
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
            string targetPath = ResolvePath(path);
            if (!File.Exists(targetPath))
            {
                return SaveData.CreateDefault();
            }

            try
            {
                string json = File.ReadAllText(targetPath, Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(json))
                {
                    return SaveData.CreateDefault();
                }

                string trimmed = json.Trim();
                if (!trimmed.StartsWith("{", StringComparison.Ordinal)
                    || !trimmed.EndsWith("}", StringComparison.Ordinal))
                {
                    return SaveData.CreateDefault();
                }

                SaveData loaded = JsonUtility.FromJson<SaveData>(trimmed);
                if (loaded == null)
                {
                    return SaveData.CreateDefault();
                }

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
