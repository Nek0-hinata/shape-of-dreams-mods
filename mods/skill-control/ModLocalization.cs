using System;

namespace ShapeOfDreamsSkillControl
{
    internal static class Loc
    {
        public static string T(string zh, string en)
        {
            return IsChinese() ? zh : en;
        }

        public static string Scope(string scope)
        {
            if (scope == ScopeKeys.Map)
            {
                return T("地图", "Map");
            }
            if (scope == ScopeKeys.Room)
            {
                return T("房间", "Room");
            }
            return T("整局", "Run");
        }

        public static string DamageType(string value)
        {
            if (value == "Physical")
            {
                return T("物理", "Physical");
            }
            if (value == "Magic")
            {
                return T("魔法", "Magic");
            }
            if (value == "Pure")
            {
                return T("纯粹", "Pure");
            }
            return T("其他", "Other");
        }

        public static string Element(string value)
        {
            if (value == "Fire")
            {
                return T("火", "Fire");
            }
            if (value == "Cold")
            {
                return T("冰", "Cold");
            }
            if (value == "Light")
            {
                return T("光", "Light");
            }
            if (value == "Dark")
            {
                return T("暗", "Dark");
            }
            return T("无", "None");
        }

        public static bool IsChinese()
        {
            try
            {
                string language = DewLocalization.GetRecommendedSupportedLanguage();
                if (string.IsNullOrEmpty(language))
                {
                    return false;
                }

                string lower = language.ToLowerInvariant();
                return lower.IndexOf("zh", StringComparison.OrdinalIgnoreCase) >= 0
                    || lower.IndexOf("chinese", StringComparison.OrdinalIgnoreCase) >= 0
                    || lower.IndexOf("china", StringComparison.OrdinalIgnoreCase) >= 0
                    || lower.IndexOf("hans", StringComparison.OrdinalIgnoreCase) >= 0
                    || lower.IndexOf("hant", StringComparison.OrdinalIgnoreCase) >= 0
                    || language.IndexOf("中", StringComparison.OrdinalIgnoreCase) >= 0
                    || language.IndexOf("汉", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            catch
            {
                return false;
            }
        }
    }
}
