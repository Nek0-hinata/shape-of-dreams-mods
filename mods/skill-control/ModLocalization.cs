using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace ShapeOfDreamsSkillControl
{
    /// <summary>
    /// Full 13-official-language localization engine aligned with DewSave.profileMain.language.
    /// Loads embedded catalog.json and merges optional external Localization/&lt;lang&gt;.json overrides.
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
        private static readonly Dictionary<string, Dictionary<string, string>> ExternalOverrides =
            new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

        private static Func<string> _overrideProvider;
        private static string _dataFolder;

        [ThreadStatic]
        private static string _threadLanguageOverride;

        public static void Initialize(string dataFolder, Func<string> overrideProvider)
        {
            _dataFolder = dataFolder;
            _overrideProvider = overrideProvider;
            ReloadExternalOverrides(dataFolder);
        }

        public static void SetOverrideProvider(Func<string> provider)
        {
            _overrideProvider = provider;
        }

        public static void SetThreadLanguage(string lang)
        {
            _threadLanguageOverride = string.IsNullOrEmpty(lang) ? null : NormalizeLanguage(lang);
        }

        public static void ReloadExternalOverrides(string dataFolder)
        {
            ExternalOverrides.Clear();
            if (string.IsNullOrEmpty(dataFolder)) return;
            try
            {
                string locDir = Path.Combine(dataFolder, "Localization");
                if (!Directory.Exists(locDir)) return;
                string[] files = Directory.GetFiles(locDir, "*.json");
                for (int i = 0; i < files.Length; i++)
                {
                    string fileName = Path.GetFileNameWithoutExtension(files[i]);
                    string lang = NormalizeLanguage(fileName);
                    try
                    {
                        string json = File.ReadAllText(files[i], Encoding.UTF8);
                        Dictionary<string, string> entries = SimpleJsonParser.ParseStringMap(json);
                        if (entries == null) continue;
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
                            }
                        }
                    }
                    catch
                    {
                    }
                }
            }
            catch
            {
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

        public static bool IsChinese()
        {
            return CurrentLanguage().StartsWith("zh-", StringComparison.OrdinalIgnoreCase);
        }

        public static string NormalizeLanguage(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "en-US";
            string s = raw.Trim().Replace('_', '-');
            string lower = s.ToLowerInvariant();

            if (DisplayNames.ContainsKey(s))
            {
                foreach (string code in SupportedLanguages)
                {
                    if (string.Equals(code, s, StringComparison.OrdinalIgnoreCase)) return code;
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
            if (ExternalOverrides.TryGetValue(lang, out extMap) && extMap.TryGetValue(key, out extVal) && extVal != null)
            {
                return extVal;
            }
            if (extMap != null && !string.IsNullOrEmpty(en) && extMap.TryGetValue(en, out extVal) && extVal != null)
            {
                return extVal;
            }

            Dictionary<string, string> entry;
            string val;
            if (EmbeddedCatalog.TryGetValue(key, out entry))
            {
                if (entry.TryGetValue(lang, out val) && val != null) return val;
                if (lang == "zh-TW" && entry.TryGetValue("zh-CN", out val) && val != null) return val;
            }

            return lang == "zh-CN" ? (zh ?? en ?? string.Empty) : (en ?? zh ?? string.Empty);
        }

        public static int EmbeddedKeyCount
        {
            get { return EmbeddedCatalog.Count; }
        }

        public static bool HasEmbeddedTranslation(string key, string lang)
        {
            Dictionary<string, string> entry;
            string val;
            return EmbeddedCatalog.TryGetValue(key, out entry)
                && entry.TryGetValue(lang, out val)
                && !string.IsNullOrEmpty(val);
        }

        public static string Scope(string scope)
        {
            if (scope == ScopeKeys.Map) return T("地图", "Map");
            if (scope == ScopeKeys.Room) return T("房间", "Room");
            return T("整局", "Run");
        }

        public static string DamageType(string value)
        {
            if (value == "Physical") return T("物理", "Physical");
            if (value == "Magic") return T("魔法", "Magic");
            if (value == "Pure") return T("纯粹", "Pure");
            return T("其他", "Other");
        }

        public static string Element(string value)
        {
            if (value == "Fire") return T("火", "Fire");
            if (value == "Cold") return T("冰", "Cold");
            if (value == "Light") return T("光", "Light");
            if (value == "Dark") return T("暗", "Dark");
            return T("无", "None");
        }

        private static Dictionary<string, Dictionary<string, string>> LoadEmbeddedCatalog()
        {
            try
            {
                using (Stream stream = typeof(Loc).Assembly.GetManifestResourceStream(ResourceName))
                {
                    if (stream == null)
                    {
                        return new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
                    }
                    using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                    {
                        Dictionary<string, Dictionary<string, string>> parsed =
                            SimpleJsonParser.ParseCatalog(reader.ReadToEnd());
                        return parsed ?? new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
                    }
                }
            }
            catch
            {
                return new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
            }
        }

        private sealed class SimpleJsonParser
        {
            private readonly string _src;
            private int _pos;

            private SimpleJsonParser(string src)
            {
                _src = src ?? string.Empty;
                _pos = 0;
                if (_src.Length > 0 && _src[0] == '\uFEFF') _pos = 1;
            }

            public static Dictionary<string, string> ParseStringMap(string json)
            {
                if (string.IsNullOrEmpty(json)) return null;
                SimpleJsonParser p = new SimpleJsonParser(json);
                p.SkipWs();
                if (!p.Consume('{')) return null;
                Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.Ordinal);
                p.SkipWs();
                if (p.Consume('}')) return map;
                while (p._pos < p._src.Length)
                {
                    p.SkipWs();
                    string k = p.ReadString();
                    if (k == null) return map;
                    p.SkipWs();
                    if (!p.Consume(':')) return map;
                    p.SkipWs();
                    if (p.Peek() == '"')
                    {
                        string v = p.ReadString();
                        if (v != null) map[k] = v;
                    }
                    else
                    {
                        p.SkipValue();
                    }
                    p.SkipWs();
                    if (p.Consume(',')) continue;
                    p.Consume('}');
                    return map;
                }
                return map;
            }

            public static Dictionary<string, Dictionary<string, string>> ParseCatalog(string json)
            {
                if (string.IsNullOrEmpty(json)) return null;
                SimpleJsonParser p = new SimpleJsonParser(json);
                p.SkipWs();
                if (!p.Consume('{')) return null;
                Dictionary<string, Dictionary<string, string>> cat =
                    new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
                p.SkipWs();
                if (p.Consume('}')) return cat;
                while (p._pos < p._src.Length)
                {
                    p.SkipWs();
                    string outerKey = p.ReadString();
                    if (outerKey == null) return cat;
                    p.SkipWs();
                    if (!p.Consume(':')) return cat;
                    p.SkipWs();
                    if (p.Peek() == '{')
                    {
                        Dictionary<string, string> inner = p.ReadInnerMap();
                        if (inner != null) cat[outerKey] = inner;
                    }
                    else
                    {
                        p.SkipValue();
                    }
                    p.SkipWs();
                    if (p.Consume(',')) continue;
                    p.Consume('}');
                    return cat;
                }
                return cat;
            }

            private Dictionary<string, string> ReadInnerMap()
            {
                if (!Consume('{')) return null;
                Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                SkipWs();
                if (Consume('}')) return map;
                while (_pos < _src.Length)
                {
                    SkipWs();
                    string k = ReadString();
                    if (k == null) return map;
                    SkipWs();
                    if (!Consume(':')) return map;
                    SkipWs();
                    if (Peek() == '"')
                    {
                        string v = ReadString();
                        if (v != null) map[k] = v;
                    }
                    else
                    {
                        SkipValue();
                    }
                    SkipWs();
                    if (Consume(',')) continue;
                    Consume('}');
                    return map;
                }
                return map;
            }

            private string ReadString()
            {
                if (!Consume('"')) return null;
                StringBuilder sb = new StringBuilder(32);
                while (_pos < _src.Length)
                {
                    char c = _src[_pos++];
                    if (c == '"') return sb.ToString();
                    if (c == '\\' && _pos < _src.Length)
                    {
                        char e = _src[_pos++];
                        if (e == '"' || e == '\\' || e == '/') sb.Append(e);
                        else if (e == 'b') sb.Append('\b');
                        else if (e == 'f') sb.Append('\f');
                        else if (e == 'n') sb.Append('\n');
                        else if (e == 'r') sb.Append('\r');
                        else if (e == 't') sb.Append('\t');
                        else if (e == 'u' && _pos + 4 <= _src.Length)
                        {
                            int code;
                            if (TryParseHex4(_src, _pos, out code))
                            {
                                sb.Append((char)code);
                                _pos += 4;
                            }
                        }
                        else sb.Append(e);
                    }
                    else
                    {
                        sb.Append(c);
                    }
                }
                return null;
            }

            private void SkipValue()
            {
                SkipWs();
                char c = Peek();
                if (c == '"') { ReadString(); return; }
                if (c == '{')
                {
                    _pos++;
                    int depth = 1;
                    while (_pos < _src.Length && depth > 0)
                    {
                        char ch = _src[_pos];
                        if (ch == '"') ReadString();
                        else { _pos++; if (ch == '{') depth++; else if (ch == '}') depth--; }
                    }
                    return;
                }
                if (c == '[')
                {
                    _pos++;
                    int depth = 1;
                    while (_pos < _src.Length && depth > 0)
                    {
                        char ch = _src[_pos];
                        if (ch == '"') ReadString();
                        else { _pos++; if (ch == '[') depth++; else if (ch == ']') depth--; }
                    }
                    return;
                }
                while (_pos < _src.Length)
                {
                    char ch = _src[_pos];
                    if (ch == ',' || ch == '}' || ch == ']' || ch == ' ' || ch == '\t' || ch == '\r' || ch == '\n') break;
                    _pos++;
                }
            }

            private static bool TryParseHex4(string s, int start, out int val)
            {
                val = 0;
                for (int i = 0; i < 4; i++)
                {
                    char c = s[start + i];
                    int d;
                    if (c >= '0' && c <= '9') d = c - '0';
                    else if (c >= 'a' && c <= 'f') d = 10 + (c - 'a');
                    else if (c >= 'A' && c <= 'F') d = 10 + (c - 'A');
                    else return false;
                    val = (val << 4) | d;
                }
                return true;
            }

            private void SkipWs()
            {
                while (_pos < _src.Length)
                {
                    char c = _src[_pos];
                    if (c == ' ' || c == '\t' || c == '\r' || c == '\n') _pos++;
                    else break;
                }
            }

            private char Peek()
            {
                return _pos < _src.Length ? _src[_pos] : '\0';
            }

            private bool Consume(char expected)
            {
                if (_pos < _src.Length && _src[_pos] == expected)
                {
                    _pos++;
                    return true;
                }
                return false;
            }
        }
    }
}
