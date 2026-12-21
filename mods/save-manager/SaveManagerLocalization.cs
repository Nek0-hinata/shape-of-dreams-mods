using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Newtonsoft.Json;

namespace ShapeOfDreamsSaveManager
{
    // English source text is the stable key; resource failures always retain readable UI.
    internal static class SaveManagerLocalization
    {
        [ThreadStatic] private static string overrideLanguage;
        private static readonly Dictionary<string, Dictionary<string, string>> Catalog = LoadCatalog();

        internal static string Language
        {
            get { return overrideLanguage ?? Normalize(GameLanguage); }
        }

        internal static string GameLanguage
        {
            get
            {
                try
                {
                    string selected = DewSave.profileMain == null ? null : DewSave.profileMain.language;
                    if (!string.IsNullOrWhiteSpace(selected)) return selected;
                    return DewLocalization.GetRecommendedSupportedLanguage() ?? "en-US";
                }
                catch { return "en-US"; }
            }
        }

        internal static string Normalize(string language)
        {
            string key = (language ?? "").Trim().Replace('_', '-').ToLowerInvariant();
            if (key == "zh" || key.StartsWith("zh-") || key == "schinese" || key == "tchinese") return "zh-CN";
            return "en-US";
        }

        internal static string Text(string zh, string en)
        {
            string language = Language;
            Dictionary<string, string> entry;
            string value;
            if (Catalog.TryGetValue((zh ?? "") + "\u001f" + (en ?? ""), out entry) && entry.TryGetValue(language, out value) && value != null) return value;
            return language == "zh-CN" ? (zh ?? en ?? "") : (en ?? zh ?? "");
        }

        internal static CultureInfo Culture { get { return CultureInfo.GetCultureInfo(Language); } }

        internal static string FormatDate(string value)
        {
            DateTimeOffset date;
            if (!DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out date)) return value ?? "";
            return date.ToLocalTime().ToString(Language == "en-US" ? "MMM d, yyyy HH:mm:ss" : "yyyy-MM-dd HH:mm:ss", Culture);
        }

        // Capture arguments now, not when the player later changes language. This keeps
        // old notifications stable and avoids retaining game objects or running actions again.
        internal static LocalizedMessage Capture(Func<string> render)
        {
            string previous = overrideLanguage;
            try
            {
                overrideLanguage = "en-US"; string en = render();
                overrideLanguage = "zh-CN"; string zh = render();
                return new LocalizedMessage(en, zh);
            }
            finally { overrideLanguage = previous; }
        }

        private static Dictionary<string, Dictionary<string, string>> LoadCatalog()
        {
            try
            {
                using (Stream stream = typeof(SaveManagerLocalization).Assembly.GetManifestResourceStream("Dreamtrace.Localization.json"))
                using (StreamReader reader = new StreamReader(stream))
                    return JsonConvert.DeserializeObject<Dictionary<string, Dictionary<string, string>>>(reader.ReadToEnd())
                        ?? new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
            }
            catch { return new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal); }
        }
    }

    internal sealed class LocalizedMessage
    {
        private readonly string en, zh;
        internal LocalizedMessage(string en, string zh) { this.en = en; this.zh = zh; }
        internal string Value { get { return SaveManagerLocalization.Language == "zh-CN" ? zh : en; } }
    }
}
