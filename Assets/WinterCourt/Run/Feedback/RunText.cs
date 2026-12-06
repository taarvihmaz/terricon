using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace WinterCourtRun
{
    public static class RunText
    {
        const string LanguagePreference = "WinterCourt.Language";
        const string LocalePath = "WinterCourtLocale/";
        static Dictionary<string, string[]> translations;
        static string language;
        static Font font;

        public static event Action Changed;

        public static string Language => language ??= Normalize(PlayerPrefs.GetString(LanguagePreference, "ru"));
        public static Font Font => font == null ? font = Resources.Load<Font>(LocalePath + "RobotoMono-Regular") : font;

        public static void SetLanguage(string value)
        {
            string next = Normalize(value);
            if (next == Language) return;
            language = next;
            PlayerPrefs.SetString(LanguagePreference, next);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        public static string Get(string key, params object[] arguments)
        {
            if (string.IsNullOrEmpty(key)) return string.Empty;

            translations ??= Load();
            if (!translations.TryGetValue(key, out var row)) return key;

            int index = Language switch { "ru" => 0, "kk" => 1, _ => 2 };
            string value = string.IsNullOrEmpty(row[index]) ? row[2] : row[index];
            return arguments == null || arguments.Length == 0
                ? value
                : string.Format(CultureInfo.InvariantCulture, value, arguments);
        }

        static string Normalize(string value) => value switch
        {
            "kk" => "kk",
            "en" => "en",
            _ => "ru"
        };

        static Dictionary<string, string[]> Load()
        {
            var result = new Dictionary<string, string[]>(StringComparer.Ordinal);
            AddTable(result, "GameUI");
            AddTable(result, "SkillTree");
            AddTable(result, "Stage67");
            AddTable(result, "Stage8Story");
            AddTable(result, "Stage9UI");
            return result;
        }

        static void AddTable(Dictionary<string, string[]> target, string name)
        {
            var file = Resources.Load<TextAsset>(LocalePath + name);
            if (file == null)
            {
                Debug.LogError("Missing WinterCourt locale table " + name);
                return;
            }

            using var reader = new StringReader(file.text.TrimStart('\uFEFF'));
            string[] header = Fields(reader.ReadLine());
            int key = Array.IndexOf(header, "key");
            int russian = Array.IndexOf(header, "ru");
            int kazakh = Array.IndexOf(header, "kk");
            int english = Array.IndexOf(header, "en");
            if (key < 0 || russian < 0 || kazakh < 0 || english < 0)
            {
                Debug.LogError("WinterCourt locale table has an invalid header: " + name);
                return;
            }

            for (string line; (line = reader.ReadLine()) != null;)
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                string[] fields = Fields(line);
                if (fields.Length != header.Length)
                {
                    Debug.LogError("WinterCourt locale table has an invalid row: " + name);
                    continue;
                }
                target[fields[key]] = new[] { fields[russian], fields[kazakh], fields[english] };
            }
        }

        static string[] Fields(string line)
        {
            if (string.IsNullOrEmpty(line)) return Array.Empty<string>();
            var result = new List<string>(4);
            var field = new StringBuilder();
            bool quoted = false;
            for (int index = 0; index < line.Length; index++)
            {
                char character = line[index];
                if (character == '"')
                {
                    if (quoted && index + 1 < line.Length && line[index + 1] == '"')
                    {
                        field.Append('"');
                        index++;
                    }
                    else quoted = !quoted;
                }
                else if (character == ',' && !quoted)
                {
                    result.Add(field.ToString());
                    field.Clear();
                }
                else field.Append(character);
            }
            result.Add(field.ToString());
            return result.ToArray();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            translations = null;
            language = null;
            font = null;
            Changed = null;
        }
    }
}
