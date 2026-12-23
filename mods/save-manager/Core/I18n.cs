using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Newtonsoft.Json;

namespace ShapeOfDreamsSaveManager.Core
{
    public static class I18n
    {
        public static Func<string> LanguageProvider;

        [ThreadStatic]
        private static string _overrideLanguage;

        private static Dictionary<string, string> _zh = LoadEmbedded("Dreamtrace.Localization.zh-CN.json");
        private static Dictionary<string, string> _en = LoadEmbedded("Dreamtrace.Localization.en-US.json");

        public static string RawGameLanguage
        {
            get
            {
                if (LanguageProvider != null)
                {
                    try
                    {
                        string provided = LanguageProvider();
                        if (!string.IsNullOrEmpty(provided)) return provided;
                    }
                    catch
                    {
                    }
                }
                return "en-US";
            }
        }

        public static string CurrentLanguage
        {
            get { return _overrideLanguage ?? NormalizeLanguage(RawGameLanguage); }
        }

        public static CultureInfo Culture
        {
            get { return CultureInfo.GetCultureInfo(CurrentLanguage); }
        }

        public static string NormalizeLanguage(string language)
        {
            string key = (language ?? "").Trim().Replace('_', '-').ToLowerInvariant();
            if (key == "zh" || key.StartsWith("zh-", StringComparison.Ordinal) || key == "schinese" || key == "tchinese")
            {
                return "zh-CN";
            }
            return "en-US";
        }

        public static void LoadFromDictionaries(Dictionary<string, string> zh, Dictionary<string, string> en)
        {
            _zh = zh == null ? new Dictionary<string, string>(StringComparer.Ordinal) : new Dictionary<string, string>(zh, StringComparer.Ordinal);
            _en = en == null ? new Dictionary<string, string>(StringComparer.Ordinal) : new Dictionary<string, string>(en, StringComparer.Ordinal);
        }

        public static Dictionary<string, string> GetTableCopy(string language)
        {
            Dictionary<string, string> source = NormalizeLanguage(language) == "zh-CN" ? _zh : _en;
            return new Dictionary<string, string>(source, StringComparer.Ordinal);
        }

        public static string T(string key)
        {
            if (string.IsNullOrEmpty(key)) return "";
            string lang = CurrentLanguage;
            string value;
            if (lang == "zh-CN" && _zh.TryGetValue(key, out value) && value != null) return value;
            if (_en.TryGetValue(key, out value) && value != null) return value;
            if (_zh.TryGetValue(key, out value) && value != null) return value;
            return key;
        }

        public static string F(string key, params object[] args)
        {
            string pattern = T(key);
            if (args == null || args.Length == 0) return pattern;
            try
            {
                return string.Format(Culture, pattern, args);
            }
            catch
            {
                return pattern;
            }
        }

        public static string TagDisplay(string tag)
        {
            if (string.IsNullOrEmpty(tag)) return T("tag.custom");
            string trimmed = tag.Trim();
            string lower = trimmed.ToLowerInvariant();
            if (lower == "co-op") lower = "coop";
            string key = "tag." + lower;
            string value;
            if (CurrentLanguage == "zh-CN" && _zh.TryGetValue(key, out value) && value != null) return value;
            if (_en.TryGetValue(key, out value) && value != null) return value;
            return trimmed;
        }

        public static string KindDisplay(SlotKind kind)
        {
            switch (kind)
            {
                case SlotKind.StageEntry: return T("ui.kind.stageentry");
                case SlotKind.Backup: return T("ui.kind.backup");
                default: return T("ui.kind.midrun");
            }
        }

        public static string FormatDate(string isoUtc)
        {
            DateTimeOffset parsed;
            if (!DateTimeOffset.TryParse(isoUtc, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out parsed))
            {
                return isoUtc ?? "";
            }
            return parsed.ToLocalTime().ToString(
                CurrentLanguage == "zh-CN" ? "yyyy-MM-dd HH:mm:ss" : "MMM d, yyyy HH:mm:ss",
                Culture);
        }

        public static string FormatShortDate(string isoUtc)
        {
            DateTimeOffset parsed;
            if (!DateTimeOffset.TryParse(isoUtc, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out parsed))
            {
                return isoUtc ?? "";
            }
            return parsed.ToLocalTime().ToString(
                CurrentLanguage == "zh-CN" ? "MM-dd HH:mm" : "MMM d HH:mm",
                Culture);
        }

        public static string FormatDuration(int totalSeconds)
        {
            if (totalSeconds < 0) totalSeconds = 0;
            TimeSpan span = TimeSpan.FromSeconds(totalSeconds);
            return ((int)span.TotalHours).ToString("00") + ":" + span.Minutes.ToString("00") + ":" + span.Seconds.ToString("00");
        }

        public static string FormatCountdown(float seconds)
        {
            int total = seconds <= 0f ? 0 : (int)Math.Round(seconds);
            return (total / 60).ToString("00") + ":" + (total % 60).ToString("00");
        }

        public static LocalizedText Capture(Func<string> render)
        {
            string previous = _overrideLanguage;
            try
            {
                _overrideLanguage = "en-US";
                string en = render == null ? "" : (render() ?? "");
                _overrideLanguage = "zh-CN";
                string zh = render == null ? "" : (render() ?? "");
                return new LocalizedText(en, zh);
            }
            finally
            {
                _overrideLanguage = previous;
            }
        }

        public static LocalizedText FromKey(string key, params object[] args)
        {
            return Capture(delegate { return F(key, args); });
        }

        private static Dictionary<string, string> LoadEmbedded(string resourceName)
        {
            try
            {
                Stream stream = typeof(I18n).Assembly.GetManifestResourceStream(resourceName);
                if (stream == null) return new Dictionary<string, string>(StringComparer.Ordinal);
                using (stream)
                using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                {
                    Dictionary<string, string> parsed = JsonConvert.DeserializeObject<Dictionary<string, string>>(reader.ReadToEnd());
                    return parsed == null
                        ? new Dictionary<string, string>(StringComparer.Ordinal)
                        : new Dictionary<string, string>(parsed, StringComparer.Ordinal);
                }
            }
            catch
            {
                return new Dictionary<string, string>(StringComparer.Ordinal);
            }
        }
    }

    public sealed class LocalizedText
    {
        private readonly string _en;
        private readonly string _zh;

        public LocalizedText(string en, string zh)
        {
            _en = en ?? "";
            _zh = zh ?? _en;
        }

        public string Value
        {
            get { return I18n.CurrentLanguage == "zh-CN" ? _zh : _en; }
        }
    }
}
