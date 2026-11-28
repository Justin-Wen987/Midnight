using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Midnight
{
    static class GameData
    {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        public static string DirectoryPath => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "UserData"));
#else
        public static string DirectoryPath => Application.persistentDataPath;
#endif

        [Serializable]
        sealed class Entry
        {
            public string key;
            public string value;
            public bool deleted;
        }

        [Serializable]
        sealed class Contents
        {
            public List<Entry> entries = new();
        }

        static string FilePath => Path.Combine(DirectoryPath, "midnight-data.json");
        static Dictionary<string, Entry> values;
        static bool dirty;

        static Dictionary<string, Entry> Values => values ??= Load();

        static Dictionary<string, Entry> Load()
        {
            if (!File.Exists(FilePath)) return new();
            try
            {
                return JsonUtility.FromJson<Contents>(File.ReadAllText(FilePath))
                    .entries.ToDictionary(entry => entry.key);
            }
            catch (Exception ex)
            {
                Debug.LogError($"Cannot read Midnight data: {ex.Message}");
                return new();
            }
        }

        public static bool HasKey(string key) => Values.TryGetValue(key, out var entry)
            ? !entry.deleted : PlayerPrefs.HasKey(key);

        public static string GetString(string key)
        {
            if (Values.TryGetValue(key, out var entry)) return entry.deleted ? "" : entry.value;
            if (!PlayerPrefs.HasKey(key)) return "";
            var value = PlayerPrefs.GetString(key);
            SetString(key, value);
            Save();
            return value;
        }

        public static int GetInt(string key, int fallback = 0)
        {
            if (Values.TryGetValue(key, out var entry))
                return int.TryParse(entry.value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ? number : fallback;
            if (!PlayerPrefs.HasKey(key)) return fallback;
            var value = PlayerPrefs.GetInt(key, fallback);
            SetInt(key, value);
            return value;
        }

        public static float GetFloat(string key, float fallback = 0)
        {
            if (Values.TryGetValue(key, out var entry))
                return float.TryParse(entry.value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : fallback;
            if (!PlayerPrefs.HasKey(key)) return fallback;
            var value = PlayerPrefs.GetFloat(key, fallback);
            SetFloat(key, value);
            return value;
        }

        public static void SetInt(string key, int value) => SetString(key, value.ToString(CultureInfo.InvariantCulture));
        public static void SetFloat(string key, float value) => SetString(key, value.ToString("R", CultureInfo.InvariantCulture));
        public static void SetString(string key, string value)
        {
            Values[key] = new Entry { key = key, value = value };
            dirty = true;
        }

        public static void DeleteKey(string key)
        {
            Values[key] = new Entry { key = key, deleted = true };
            dirty = true;
        }

        public static void Save()
        {
            if (!dirty) return;
            try
            {
                Directory.CreateDirectory(DirectoryPath);
                var temporary = FilePath + ".tmp";
                File.WriteAllText(temporary, JsonUtility.ToJson(new Contents { entries = Values.Values.ToList() }, true));
                if (File.Exists(FilePath)) File.Replace(temporary, FilePath, null);
                else File.Move(temporary, FilePath);
                dirty = false;
            }
            catch (IOException ex)
            {
                Debug.LogError($"Cannot write Midnight data: {ex.Message}");
            }
            catch (UnauthorizedAccessException ex)
            {
                Debug.LogError($"Cannot write Midnight data: {ex.Message}");
            }
        }
    }
}
