using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using UnityEngine;

namespace ShapeOfDreamsSkillControl
{
    /// <summary>
    /// Full 13-official-language localization engine aligned with DewSave.profileMain.language.
    /// Loads embedded catalog.json via Newtonsoft.Json and merges optional external Localization/&lt;lang&gt;.json overrides.
    /// </summary>
    internal static class Loc
    {
        public const string ResourceName = "ShapeOfDreamsSkillControl.Localization.json";

        public static readonly string[] SupportedLanguages =
        {
            "en-US",
            "zh-CN",
            "zh-TW",
            "ja-JP",
            "ko-KR",
            "ru-RU",
            "de-DE",
            "fr-FR",
            "es-MX",
            "it-IT",
            "pt-BR",
            "pl-PL",
            "tr-TR",
        };

        private static readonly Dictionary<string, string> DisplayNames =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "en-US", "English" },
                { "zh-CN", "简体中文" },
                { "zh-TW", "繁體中文" },
                { "ja-JP", "日本語" },
                { "ko-KR", "한국어" },
                { "ru-RU", "Русский" },
                { "de-DE", "Deutsch" },
                { "fr-FR", "Français" },
                { "es-MX", "Español" },
                { "it-IT", "Italiano" },
                { "pt-BR", "Português" },
                { "pl-PL", "Polski" },
                { "tr-TR", "Türkçe" },
            };

        private static readonly Dictionary<string, Dictionary<string, string>> EmbeddedCatalog = LoadEmbeddedCatalog();
        private static readonly HashSet<string> AmbiguousEnglishKeys = BuildAmbiguousEnglishSet(EmbeddedCatalog);
        private static readonly Dictionary<string, Dictionary<string, string>> ExternalOverrides =
            new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

        private static Func<string> _overrideProvider;
        private static string _dataFolder;

        [ThreadStatic]
        private static string _threadLanguageOverride;

        public static string LastOverrideError { get; private set; }
        public static int ExternalOverrideCount { get; private set; }

        public static void Initialize(string dataFolder, Func<string> overrideProvider)
        {
            _dataFolder = dataFolder;
            _overrideProvider = overrideProvider;
            ReloadExternalOverrides(dataFolder);
        }

        internal static void SetThreadLanguage(string lang)
        {
            _threadLanguageOverride = string.IsNullOrEmpty(lang) ? null : NormalizeLanguage(lang);
        }

        public static void ReloadExternalOverrides(string dataFolder)
        {
            ExternalOverrides.Clear();
            LastOverrideError = string.Empty;
            ExternalOverrideCount = 0;
            if (string.IsNullOrEmpty(dataFolder)) return;

            List<string> errors = null;
            try
            {
                string locDir = Path.Combine(dataFolder, "Localization");
                if (!Directory.Exists(locDir)) return;
                string[] files = Directory.GetFiles(locDir, "*.json");
                for (int i = 0; i < files.Length; i++)
                {
                    string filePath = files[i];
                    string fileName = Path.GetFileName(filePath);
                    string lang = NormalizeLanguage(Path.GetFileNameWithoutExtension(filePath));
                    try
                    {
                        string json = File.ReadAllText(filePath, Encoding.UTF8);
                        Dictionary<string, string> entries = JsonConvert.DeserializeObject<Dictionary<string, string>>(json);
                        if (entries == null)
                        {
                            AppendError(ref errors, fileName + ": null JSON object");
                            continue;
                        }
                        Dictionary<string, string> map;
                        if (!ExternalOverrides.TryGetValue(lang, out map))
                        {
                            map = new Dictionary<string, string>(StringComparer.Ordinal);
                            ExternalOverrides[lang] = map;
                        }
                        foreach (KeyValuePair<string, string> kv in entries)
                        {
                            if (!string.IsNullOrEmpty(kv.Key) && kv.Value != null)
                            {
                                map[kv.Key] = kv.Value;
                                ExternalOverrideCount++;
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        string msg = fileName + ": " + ex.Message;
                        AppendError(ref errors, msg);
                        try { Debug.LogWarning("[ShapeOfDreamsSkillControl] Localization override parse error in " + msg); } catch { }
                    }
                }
            }
            catch (Exception ex)
            {
                AppendError(ref errors, ex.Message);
                try { Debug.LogWarning("[ShapeOfDreamsSkillControl] Localization override load failed: " + ex.Message); } catch { }
            }

            if (errors != null && errors.Count > 0)
            {
                LastOverrideError = string.Join("; ", errors.ToArray());
            }
        }

        public static string ReloadExternalOverrides()
        {
            ReloadExternalOverrides(_dataFolder);
            return CurrentLanguage();
        }

        public static bool IsSupportedCode(string code)
        {
            if (string.IsNullOrWhiteSpace(code)) return false;
            return DisplayNames.ContainsKey(code.Trim());
        }

        public static string LanguageDisplayName(string code)
        {
            if (string.IsNullOrWhiteSpace(code) || string.Equals(code, "auto", StringComparison.OrdinalIgnoreCase))
            {
                return T("跟随游戏", "Auto (Game)");
            }
            string norm = NormalizeLanguage(code);
            string label;
            return DisplayNames.TryGetValue(norm, out label) ? label : norm;
        }

        public static string NextLanguageOverride(string current)
        {
            if (string.IsNullOrWhiteSpace(current) || string.Equals(current, "auto", StringComparison.OrdinalIgnoreCase))
            {
                return SupportedLanguages[0];
            }
            string norm = NormalizeLanguage(current);
            for (int i = 0; i < SupportedLanguages.Length; i++)
            {
                if (string.Equals(SupportedLanguages[i], norm, StringComparison.OrdinalIgnoreCase))
                {
                    if (i + 1 >= SupportedLanguages.Length) return "auto";
                    return SupportedLanguages[i + 1];
                }
            }
            return "auto";
        }

        public static string GameLanguage()
        {
            try
            {
                if (DewSave.profileMain != null && !string.IsNullOrWhiteSpace(DewSave.profileMain.language))
                {
                    return NormalizeLanguage(DewSave.profileMain.language);
                }
            }
            catch
            {
            }
            try
            {
                string rec = DewLocalization.GetRecommendedSupportedLanguage();
                if (!string.IsNullOrWhiteSpace(rec))
                {
                    return NormalizeLanguage(rec);
                }
            }
            catch
            {
            }
            return "en-US";
        }

        public static string CurrentLanguage()
        {
            if (!string.IsNullOrEmpty(_threadLanguageOverride))
            {
                return _threadLanguageOverride;
            }
            try
            {
                if (_overrideProvider != null)
                {
                    string ov = _overrideProvider();
                    if (!string.IsNullOrWhiteSpace(ov) && !string.Equals(ov, "auto", StringComparison.OrdinalIgnoreCase))
                    {
                        return NormalizeLanguage(ov);
                    }
                }
            }
            catch
            {
            }
            return GameLanguage();
        }

        public static string NormalizeLanguage(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "en-US";
            string s = raw.Trim().Replace('_', '-');
            string lower = s.ToLowerInvariant();

            if (DisplayNames.ContainsKey(s))
            {
                for (int i = 0; i < SupportedLanguages.Length; i++)
                {
                    if (string.Equals(SupportedLanguages[i], s, StringComparison.OrdinalIgnoreCase))
                    {
                        return SupportedLanguages[i];
                    }
                }
            }

            if (lower == "zh-cn" || lower == "zh-sg" || lower == "zh-hans" || lower == "schinese" || lower == "chinese" || lower == "zh")
            {
                return "zh-CN";
            }
            if (lower == "zh-tw" || lower == "zh-hk" || lower == "zh-mo" || lower == "zh-hant" || lower == "tchinese")
            {
                return "zh-TW";
            }
            if (lower.StartsWith("zh-hant", StringComparison.Ordinal)) return "zh-TW";
            if (lower.StartsWith("zh", StringComparison.Ordinal)) return "zh-CN";
            if (lower.StartsWith("ja", StringComparison.Ordinal)) return "ja-JP";
            if (lower.StartsWith("ko", StringComparison.Ordinal)) return "ko-KR";
            if (lower.StartsWith("ru", StringComparison.Ordinal)) return "ru-RU";
            if (lower.StartsWith("de", StringComparison.Ordinal)) return "de-DE";
            if (lower.StartsWith("fr", StringComparison.Ordinal)) return "fr-FR";
            if (lower.StartsWith("es", StringComparison.Ordinal)) return "es-MX";
            if (lower.StartsWith("it", StringComparison.Ordinal)) return "it-IT";
            if (lower.StartsWith("pt", StringComparison.Ordinal)) return "pt-BR";
            if (lower.StartsWith("pl", StringComparison.Ordinal)) return "pl-PL";
            if (lower.StartsWith("tr", StringComparison.Ordinal)) return "tr-TR";
            return "en-US";
        }

        public static string T(string zh, string en)
        {
            string lang = CurrentLanguage();
            string key = (zh ?? string.Empty) + "\u001f" + (en ?? string.Empty);

            Dictionary<string, string> extMap;
            string extVal;
            if (ExternalOverrides.TryGetValue(lang, out extMap) && extMap != null)
            {
                if (extMap.TryGetValue(key, out extVal) && extVal != null)
                {
                    return extVal;
                }
                // Only fall back to plain English key when it uniquely identifies one catalog entry.
                if (!string.IsNullOrEmpty(en) && !AmbiguousEnglishKeys.Contains(en)
                    && extMap.TryGetValue(en, out extVal) && extVal != null)
                {
                    return extVal;
                }
            }

            Dictionary<string, string> entry;
            string val;
            if (EmbeddedCatalog.TryGetValue(key, out entry))
            {
                if (entry.TryGetValue(lang, out val) && val != null) return val;
                if (lang == "zh-TW" && entry.TryGetValue("zh-CN", out val) && val != null) return val;
            }

            if (lang == "zh-CN" || lang == "zh-TW") return zh ?? en ?? string.Empty;
            return en ?? zh ?? string.Empty;
        }

        public static int EmbeddedKeyCount
        {
            get { return EmbeddedCatalog.Count; }
        }

        public static string Scope(string scope)
        {
            if (scope == ScopeKeys.Map) return T("地图", "Map");
            if (scope == ScopeKeys.Room) return T("房间", "Room");
            return T("整局", "Run");
        }

        private static void AppendError(ref List<string> errors, string message)
        {
            if (errors == null) errors = new List<string>();
            errors.Add(message);
        }

        private static Dictionary<string, Dictionary<string, string>> LoadEmbeddedCatalog()
        {
            Dictionary<string, Dictionary<string, string>> result =
                new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
            try
            {
                using (Stream stream = typeof(Loc).Assembly.GetManifestResourceStream(ResourceName))
                {
                    if (stream == null) return result;
                    using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                    {
                        Dictionary<string, Dictionary<string, string>> raw =
                            JsonConvert.DeserializeObject<Dictionary<string, Dictionary<string, string>>>(reader.ReadToEnd());
                        if (raw == null) return result;
                        foreach (KeyValuePair<string, Dictionary<string, string>> kv in raw)
                        {
                            if (kv.Key == null || kv.Value == null) continue;
                            Dictionary<string, string> inner = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                            foreach (KeyValuePair<string, string> langKv in kv.Value)
                            {
                                if (langKv.Key != null && langKv.Value != null)
                                {
                                    inner[langKv.Key] = langKv.Value;
                                }
                            }
                            result[kv.Key] = inner;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                try { Debug.LogWarning("[ShapeOfDreamsSkillControl] Embedded catalog load failed: " + ex.Message); } catch { }
            }
            return result;
        }

        private static HashSet<string> BuildAmbiguousEnglishSet(Dictionary<string, Dictionary<string, string>> catalog)
        {
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            HashSet<string> dupes = new HashSet<string>(StringComparer.Ordinal);
            foreach (string key in catalog.Keys)
            {
                int sep = key.IndexOf('\u001f');
                if (sep < 0 || sep + 1 >= key.Length) continue;
                string en = key.Substring(sep + 1);
                if (!seen.Add(en))
                {
                    dupes.Add(en);
                }
            }
            return dupes;
        }
    }
}
