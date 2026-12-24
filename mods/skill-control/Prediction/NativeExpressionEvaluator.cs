using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using DewInternal;

namespace ShapeOfDreamsSkillControl
{
    public static class ExpressionMath
    {
        public static bool TryEvaluate(string expression, out float value)
        {
            return TryEvaluate(expression, null, out value);
        }

        public static bool TryEvaluate(string expression, Func<string, float?> resolver, out float value)
        {
            value = 0f;
            if (string.IsNullOrWhiteSpace(expression) || expression.Length > 512) return false;
            try
            {
                Parser p = new Parser(expression, resolver);
                float r = p.ParseSum();
                p.SkipSpaces();
                if (p.Pos != expression.Length || float.IsNaN(r) || float.IsInfinity(r)) return false;
                value = r;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private sealed class Parser
        {
            private readonly string _s;
            private readonly Func<string, float?> _resolve;
            public int Pos;
            private int _depth;

            public Parser(string s, Func<string, float?> resolve)
            {
                _s = s;
                _resolve = resolve;
            }

            public void SkipSpaces()
            {
                while (Pos < _s.Length && char.IsWhiteSpace(_s[Pos])) Pos++;
            }

            private bool Match(char c)
            {
                SkipSpaces();
                if (Pos < _s.Length && _s[Pos] == c)
                {
                    Pos++;
                    return true;
                }
                return false;
            }

            public float ParseSum()
            {
                float left = ParseProduct();
                while (true)
                {
                    if (Match('+')) left += ParseProduct();
                    else if (Match('-')) left -= ParseProduct();
                    else return left;
                }
            }

            private float ParseProduct()
            {
                float left = ParseUnary();
                while (true)
                {
                    if (Match('*')) left *= ParseUnary();
                    else if (Match('/'))
                    {
                        float right = ParseUnary();
                        if (Math.Abs(right) < 1e-7f) throw new DivideByZeroException();
                        left /= right;
                    }
                    else return left;
                }
            }

            private float ParseUnary()
            {
                if (++_depth > 32) throw new FormatException();
                try
                {
                    if (Match('+')) return ParseUnary();
                    if (Match('-')) return -ParseUnary();
                    return ParsePrimary();
                }
                finally
                {
                    _depth--;
                }
            }

            private float ParsePrimary()
            {
                if (Match('('))
                {
                    float inner = ParseSum();
                    if (!Match(')')) throw new FormatException();
                    return inner;
                }
                SkipSpaces();
                int start = Pos;
                bool isNum = start < _s.Length && (char.IsDigit(_s[start]) || _s[start] == '.');
                while (Pos < _s.Length)
                {
                    char c = _s[Pos];
                    if (isNum)
                    {
                        if (char.IsDigit(c) || c == '.') Pos++;
                        else if ((c == 'e' || c == 'E') && Pos > start)
                        {
                            Pos++;
                            if (Pos < _s.Length && (_s[Pos] == '+' || _s[Pos] == '-')) Pos++;
                        }
                        else break;
                    }
                    else
                    {
                        if (char.IsLetterOrDigit(c) || c == '_' || c == '.' || c == ':') Pos++;
                        else break;
                    }
                }
                if (Pos == start) throw new FormatException();
                string token = _s.Substring(start, Pos - start);
                if (isNum) return float.Parse(token, NumberStyles.Float, CultureInfo.InvariantCulture);
                if (_resolve == null) throw new FormatException();
                float? val = _resolve(token);
                if (!val.HasValue || float.IsNaN(val.Value) || float.IsInfinity(val.Value)) throw new FormatException();
                return val.Value;
            }
        }
    }

    public sealed class EvaluatedDescExpr
    {
        public string Raw;
        public string Format;
        public string ContextText;
        public bool IsPercent;
        public float Current;
        public float Next;

        public bool HasChange
        {
            get { return Math.Abs(Next - Current) > 0.0001f; }
        }
    }

    internal static class NativeExpressionEvaluator
    {
        private static readonly Dictionary<string, object> ResourceCache =
            new Dictionary<string, object>(StringComparer.Ordinal);

        private static readonly Dictionary<Type, FieldInfo[]> ScalingFieldCache =
            new Dictionary<Type, FieldInfo[]>();

        public static void ClearResourceCache()
        {
            ResourceCache.Clear();
        }

        public static FieldInfo[] EnumerateTypeScalingFields(Type type)
        {
            if (type == null) return new FieldInfo[0];
            FieldInfo[] cached;
            if (ScalingFieldCache.TryGetValue(type, out cached)) return cached;
            List<FieldInfo> list = new List<FieldInfo>();
            Type cur = type;
            while (cur != null && cur != typeof(object))
            {
                FieldInfo[] fs = cur.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                for (int i = 0; i < fs.Length; i++)
                {
                    if (fs[i].FieldType == typeof(ScalingValue)) list.Add(fs[i]);
                }
                cur = cur.BaseType;
            }
            cached = list.ToArray();
            ScalingFieldCache[type] = cached;
            return cached;
        }

        public static List<EvaluatedDescExpr> ReadSkillExpressions(
            SkillTrigger skill,
            int curLevel,
            FinalStats curStats,
            int nextLevel,
            FinalStats nextStats)
        {
            float curBonusHp = ResolveBonusHealth(skill, curStats);
            float nextBonusHp = ResolveBonusHealth(skill, nextStats);
            return ReadSkillExpressions(skill, curLevel, curStats, curBonusHp, nextLevel, nextStats, nextBonusHp);
        }

        public static List<EvaluatedDescExpr> ReadSkillExpressions(
            SkillTrigger skill,
            int curLevel,
            FinalStats curStats,
            float curBonusHp,
            int nextLevel,
            FinalStats nextStats,
            float nextBonusHp)
        {
            if (skill == null) return new List<EvaluatedDescExpr>();
            try
            {
                string key = DewLocalization.GetSkillKey(skill.GetType());
                int cfgIdx = skill.currentConfigIndex;
                IReadOnlyList<LocaleNode> nodes = DewLocalization.GetSkillDescription(key, cfgIdx);
                List<EvaluatedDescExpr> list = ReadDescriptionNodes(nodes, skill, curLevel, curStats, curBonusHp, nextLevel, nextStats, nextBonusHp, 1f);
                if (list.Count == 0 && cfgIdx != 0)
                {
                    IReadOnlyList<LocaleNode> fallbackNodes = DewLocalization.GetSkillDescription(key, 0);
                    list = ReadDescriptionNodes(fallbackNodes, skill, curLevel, curStats, curBonusHp, nextLevel, nextStats, nextBonusHp, 1f);
                }
                return list;
            }
            catch
            {
                return new List<EvaluatedDescExpr>();
            }
        }

        public static List<EvaluatedDescExpr> ReadGemExpressions(
            Gem gem,
            int curQuality,
            FinalStats curStats,
            int nextQuality,
            FinalStats nextStats)
        {
            float curBonusHp = ResolveBonusHealth(gem, curStats);
            float nextBonusHp = ResolveBonusHealth(gem, nextStats);
            return ReadGemExpressions(gem, curQuality, curStats, curBonusHp, nextQuality, nextStats, nextBonusHp);
        }

        public static List<EvaluatedDescExpr> ReadGemExpressions(
            Gem gem,
            int curQuality,
            FinalStats curStats,
            float curBonusHp,
            int nextQuality,
            FinalStats nextStats,
            float nextBonusHp)
        {
            if (gem == null) return new List<EvaluatedDescExpr>();
            try
            {
                string key = DewLocalization.GetGemKey(gem.GetType());
                IReadOnlyList<LocaleNode> nodes = DewLocalization.GetGemDescription(key);
                int curLvl = Math.Max(1, curQuality) + 1;
                int nextLvl = Math.Max(1, nextQuality) + 1;
                return ReadDescriptionNodes(nodes, gem, curLvl, curStats, curBonusHp, nextLvl, nextStats, nextBonusHp, 1f);
            }
            catch
            {
                return new List<EvaluatedDescExpr>();
            }
        }

        public static List<EvaluatedDescExpr> ReadDescriptionNodes(
            IReadOnlyList<LocaleNode> nodes,
            object contextObject,
            int curLevel,
            FinalStats curStats,
            int nextLevel,
            FinalStats nextStats,
            float starStrength)
        {
            float curBonusHp = ResolveBonusHealth(contextObject, curStats);
            float nextBonusHp = ResolveBonusHealth(contextObject, nextStats);
            return ReadDescriptionNodes(nodes, contextObject, curLevel, curStats, curBonusHp, nextLevel, nextStats, nextBonusHp, starStrength);
        }

        public static List<EvaluatedDescExpr> ReadDescriptionNodes(
            IReadOnlyList<LocaleNode> nodes,
            object contextObject,
            int curLevel,
            FinalStats curStats,
            float curBonusHp,
            int nextLevel,
            FinalStats nextStats,
            float nextBonusHp,
            float starStrength)
        {
            List<EvaluatedDescExpr> list = new List<EvaluatedDescExpr>();
            if (nodes == null) return list;

            bool isInGame = IsInGameContext();
            bool isEquipped = isInGame && IsEquippedContext(contextObject);
            bool inIngame = false;
            bool inEquipped = false;

            for (int i = 0; i < nodes.Count; i++)
            {
                LocaleNode node = nodes[i];
                if (node == null) continue;

                if (node.type == LocaleNodeType.Tag)
                {
                    string tag = node.textData;
                    if (tag == "equipped") inEquipped = true;
                    else if (tag == "/equipped") inEquipped = false;
                    else if (tag == "ingame") inIngame = true;
                    else if (tag == "/ingame") inIngame = false;
                    continue;
                }

                if ((inIngame && !isInGame) || (inEquipped && !isEquipped)) continue;
                if (node.type != LocaleNodeType.Expression || node.expressionData == null) continue;

                ExpressionData exp = node.expressionData;
                float curVal;
                float nextVal;
                if (!TryEvaluateExpression(exp, contextObject, curLevel, curStats, curBonusHp, starStrength, out curVal)) continue;
                if (!TryEvaluateExpression(exp, contextObject, nextLevel, nextStats, nextBonusHp, starStrength, out nextVal)) continue;

                string fmt = exp.format ?? string.Empty;
                bool isPercent = fmt.StartsWith("P", StringComparison.OrdinalIgnoreCase) || fmt.IndexOf('%') >= 0;
                bool scaledByHundred = isPercent && (fmt.IndexOf("'%'", StringComparison.Ordinal) >= 0 || fmt.IndexOf("\\%", StringComparison.Ordinal) >= 0);

                // Detect trailing standalone "%" text node (e.g. "{value}%" in localized templates)
                if (!isPercent && i + 1 < nodes.Count && nodes[i + 1] != null && nodes[i + 1].type == LocaleNodeType.Text)
                {
                    string nextTxt = StripRichTextTags(nodes[i + 1].textData ?? string.Empty);
                    string trimmed = nextTxt.TrimStart();
                    if (trimmed.StartsWith("%", StringComparison.Ordinal))
                    {
                        isPercent = true;
                        scaledByHundred = true;
                    }
                }

                if (scaledByHundred)
                {
                    curVal /= 100f;
                    nextVal /= 100f;
                }

                EvaluatedDescExpr item = new EvaluatedDescExpr();
                item.Raw = exp.raw ?? string.Empty;
                item.Format = fmt;
                item.IsPercent = isPercent;
                item.Current = curVal;
                item.Next = nextVal;
                item.ContextText = BuildNeighborText(nodes, i);
                list.Add(item);
            }
            return list;
        }

        public static bool TryEvaluateExpression(
            ExpressionData exp,
            object contextObject,
            int level,
            FinalStats stats,
            float starStrength,
            out float result)
        {
            float bonusHp = ResolveBonusHealth(contextObject, stats);
            return TryEvaluateExpression(exp, contextObject, level, stats, bonusHp, starStrength, out result);
        }

        public static bool TryEvaluateExpression(
            ExpressionData exp,
            object contextObject,
            int level,
            FinalStats stats,
            float explicitBonusHp,
            float starStrength,
            out float result)
        {
            result = 0f;
            if (exp == null || exp.nodes == null || exp.nodes.Count == 0) return false;

            IReadOnlyDictionary<string, DewFieldInfo> fieldInfos;
            try { fieldInfos = DewLocalization.buildData.fieldInfos; }
            catch { return false; }
            if (fieldInfos == null) return false;

            level = Math.Max(1, level);
            StringBuilder expr = new StringBuilder(64);
            float bonusHp = Math.Max(0f, explicitBonusHp);

            for (int i = 0; i < exp.nodes.Count; i++)
            {
                ExpressionChildNode child = exp.nodes[i];
                if (child == null) continue;
                if (child.type == ExpressionChildNodeType.Expression)
                {
                    expr.Append(child.value);
                    continue;
                }

                DewFieldInfo info;
                if (!fieldInfos.TryGetValue(child.value, out info) || info.valueGetters == null || info.valueGetters.Length == 0)
                {
                    return false;
                }

                object rawVal;
                if (!TryInvokeFieldInfo(child.value, info, contextObject, level, out rawVal)) return false;

                float num;
                if (!TryConvertValue(rawVal, level, stats, bonusHp, starStrength, out num)) return false;
                expr.Append(num.ToString("R", CultureInfo.InvariantCulture));
            }

            return ExpressionMath.TryEvaluate(expr.ToString(), out result);
        }

        public static bool TryReadField(
            object contextObject,
            string explicitTypeName,
            string fieldPath,
            int level,
            FinalStats stats,
            out float result)
        {
            float bonusHp = ResolveBonusHealth(contextObject, stats);
            return TryReadField(contextObject, explicitTypeName, fieldPath, level, stats, bonusHp, out result);
        }

        public static bool TryReadField(
            object contextObject,
            string explicitTypeName,
            string fieldPath,
            int level,
            FinalStats stats,
            float explicitBonusHp,
            out float result)
        {
            result = 0f;
            if (string.IsNullOrEmpty(fieldPath)) return false;
            level = Math.Max(1, level);
            float bonusHp = Math.Max(0f, explicitBonusHp);

            string typeName = explicitTypeName;
            string path = fieldPath;
            int sep = fieldPath.IndexOf("::", StringComparison.Ordinal);
            if (sep >= 0)
            {
                typeName = fieldPath.Substring(0, sep);
                path = fieldPath.Substring(sep + 2);
            }
            else if (string.IsNullOrEmpty(typeName) && contextObject != null)
            {
                typeName = contextObject.GetType().Name;
            }

            string fullKey = string.IsNullOrEmpty(typeName) ? path : (typeName + "::" + path);
            try
            {
                IReadOnlyDictionary<string, DewFieldInfo> infos = DewLocalization.buildData.fieldInfos;
                DewFieldInfo info;
                if (infos != null && infos.TryGetValue(fullKey, out info) && info.valueGetters != null && info.valueGetters.Length > 0)
                {
                    object raw;
                    if (TryInvokeFieldInfo(fullKey, info, contextObject, level, out raw)
                        && TryConvertValue(raw, level, stats, bonusHp, 1f, out result))
                    {
                        return true;
                    }
                }
            }
            catch
            {
            }

            object target = contextObject;
            if (!string.IsNullOrEmpty(typeName) && (target == null || target.GetType().Name != typeName))
            {
                target = GetResourcePrefab(typeName);
            }
            object value = ReadFieldPath(target, path);
            if (value == null) return false;
            return TryConvertValue(value, level, stats, bonusHp, 1f, out result);
        }

        public static object ReadFieldPath(object target, string path)
        {
            if (target == null || string.IsNullOrEmpty(path)) return null;
            string[] parts = path.Split('.');
            for (int i = 0; i < parts.Length; i++)
            {
                if (target == null || string.IsNullOrEmpty(parts[i])) return null;
                FieldInfo field = null;
                PropertyInfo prop = null;
                Type t = target.GetType();
                while (t != null && field == null && prop == null)
                {
                    field = t.GetField(parts[i], BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                    if (field == null)
                    {
                        PropertyInfo p = t.GetProperty(parts[i], BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                        if (p != null && p.GetIndexParameters().Length == 0)
                        {
                            prop = p;
                        }
                    }
                    t = t.BaseType;
                }
                if (field != null)
                {
                    try { target = field.GetValue(target); } catch { return null; }
                }
                else if (prop != null)
                {
                    try { target = prop.GetValue(target, null); } catch { return null; }
                }
                else
                {
                    return null;
                }
            }
            return target;
        }

        public static object GetResourcePrefab(string shortTypeName)
        {
            if (string.IsNullOrEmpty(shortTypeName)) return null;
            object cached;
            if (ResourceCache.TryGetValue(shortTypeName, out cached)) return cached;
            object found = null;
            try
            {
                UnityEngine.Object res = DewResources.GetByShortTypeName(shortTypeName, ResourceLoadSettings.Light);
                Type t = Dew.GetTypeFromShortName(shortTypeName);
                found = (res != null && t != null) ? DewResources.Convert(res, t) : res;
            }
            catch
            {
                found = null;
            }
            if (found != null)
            {
                ResourceCache[shortTypeName] = found;
            }
            return found;
        }

        internal static bool TryConvertScaling(object raw, int level, FinalStats stats, out float result)
        {
            float bonusHp = ResolveBonusHealth(null, stats);
            return TryConvertValue(raw, Math.Max(1, level), stats, bonusHp, 1f, out result);
        }

        internal static bool TryConvertScaling(object raw, int level, FinalStats stats, float explicitBonusHp, out float result)
        {
            return TryConvertValue(raw, Math.Max(1, level), stats, Math.Max(0f, explicitBonusHp), 1f, out result);
        }

        /// <summary>
        /// Resolves bonus health via EntityStatus.GetBonusHealth() when an entity context matches
        /// (preserving bonus HP under Gem_L_Supersymmetry where maxHealth == 1), with safe fallback
        /// to max(0, maxHealth - maxHealthWithoutBonus).
        /// </summary>
        internal static float ResolveBonusHealth(object contextObject, FinalStats stats)
        {
            EntityStatus status = TryGetMatchingStatus(contextObject, stats);
            return NativeStatProjector.GetEffectiveBonusHealth(status, stats);
        }

        private static EntityStatus TryGetMatchingStatus(object contextObject, FinalStats stats)
        {
            try
            {
                Entity owner = null;
                SkillTrigger st = contextObject as SkillTrigger;
                if (st != null && st.owner != null) owner = st.owner;
                else
                {
                    Gem g = contextObject as Gem;
                    if (g != null && g.owner != null) owner = g.owner;
                    else owner = contextObject as Entity;
                }

                if (owner != null && owner.Status != null)
                {
                    return owner.Status;
                }

                DewPlayer local = DewPlayer.local;
                if (local != null && local.hero != null && local.hero.Status != null)
                {
                    FinalStats ls = local.hero.Status.finalStats;
                    if (Math.Abs(stats.maxHealth - ls.maxHealth) < 0.5f
                        && Math.Abs(stats.maxHealthWithoutBonus - ls.maxHealthWithoutBonus) < 0.5f)
                    {
                        return local.hero.Status;
                    }
                }
            }
            catch
            {
            }
            return null;
        }

        private static bool IsInGameContext()
        {
            try
            {
                return GameManager.softInstance != null;
            }
            catch
            {
                return false;
            }
        }

        private static bool IsEquippedContext(object contextObject)
        {
            if (contextObject == null) return false;
            try
            {
                SkillTrigger st = contextObject as SkillTrigger;
                if (st != null)
                {
                    return st.netIdentity != null && st.owner != null;
                }
                Gem g = contextObject as Gem;
                if (g != null)
                {
                    return g.netIdentity != null && g.owner != null;
                }
            }
            catch
            {
            }
            return false;
        }

        private static bool TryInvokeFieldInfo(string key, DewFieldInfo info, object contextObject, int level, out object result)
        {
            result = null;
            object target = null;
            if (info.requiresTarget)
            {
                int sep = key.IndexOf("::", StringComparison.Ordinal);
                string typeName = sep >= 0 ? key.Substring(0, sep) : string.Empty;
                if (typeName.StartsWith("Star_", StringComparison.Ordinal))
                {
                    target = null;
                }
                else if (contextObject != null && contextObject.GetType().Name == typeName)
                {
                    target = contextObject;
                }
                else
                {
                    target = GetResourcePrefab(typeName);
                    if (target == null) return false;
                }
            }

            int? prevOverride = ScalingValue.levelOverride;
            try
            {
                ScalingValue.levelOverride = level;
                object cur = target;
                Func<object, object>[] getters = info.valueGetters;
                if (getters != null)
                {
                    for (int i = 0; i < getters.Length; i++) cur = getters[i](cur);
                }
                result = cur;
                return result != null;
            }
            catch
            {
                return false;
            }
            finally
            {
                ScalingValue.levelOverride = prevOverride;
            }
        }

        private static bool TryConvertValue(object raw, int level, FinalStats stats, float bonusHp, float starStrength, out float result)
        {
            result = 0f;
            if (raw == null) return false;
            if (raw is ScalingValue)
            {
                ScalingValue sv = (ScalingValue)raw;
                int? prev = ScalingValue.levelOverride;
                try
                {
                    ScalingValue.levelOverride = null;
                    result = sv.GetValue(level, stats.attackDamage, stats.abilityPower, stats.armor, bonusHp, stats.critChance);
                }
                finally
                {
                    ScalingValue.levelOverride = prev;
                }
                return IsFinite(result);
            }
            if (raw is StarScalingValue)
            {
                int? prev = ScalingValue.levelOverride;
                try
                {
                    ScalingValue.levelOverride = null;
                    result = ((StarScalingValue)raw).GetValue(level, starStrength);
                }
                finally
                {
                    ScalingValue.levelOverride = prev;
                }
                return IsFinite(result);
            }
            if (raw is int[])
            {
                int[] arr = (int[])raw;
                if (arr.Length == 0) return false;
                result = arr[ClampIndex(level - 1, arr.Length)];
                return IsFinite(result);
            }
            if (raw is float[])
            {
                float[] arr = (float[])raw;
                if (arr.Length == 0) return false;
                result = arr[ClampIndex(level - 1, arr.Length)];
                return IsFinite(result);
            }
            if (raw is double[])
            {
                double[] arr = (double[])raw;
                if (arr.Length == 0) return false;
                result = (float)arr[ClampIndex(level - 1, arr.Length)];
                return IsFinite(result);
            }
            try
            {
                result = Convert.ToSingle(raw, CultureInfo.InvariantCulture);
                return IsFinite(result);
            }
            catch
            {
                return false;
            }
        }

        private static int ClampIndex(int index, int length)
        {
            if (index < 0) return 0;
            if (index >= length) return length - 1;
            return index;
        }

        private static bool IsFinite(float x)
        {
            return !float.IsNaN(x) && !float.IsInfinity(x);
        }

        internal static string StripRichTextTags(string text)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOf('<') < 0) return text ?? string.Empty;
            StringBuilder sb = new StringBuilder(text.Length);
            bool inTag = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '<')
                {
                    inTag = true;
                    continue;
                }
                if (c == '>')
                {
                    if (inTag)
                    {
                        inTag = false;
                        continue;
                    }
                }
                if (!inTag) sb.Append(c);
            }
            return sb.ToString();
        }

        private static string BuildNeighborText(IReadOnlyList<LocaleNode> nodes, int index)
        {
            StringBuilder prevSb = new StringBuilder(32);
            for (int i = index - 1; i >= 0 && prevSb.Length < 24; i--)
            {
                LocaleNode n = nodes[i];
                if (n == null) continue;
                if (n.type == LocaleNodeType.Expression) break;
                if (n.type != LocaleNodeType.Text) continue;
                string cleaned = StripRichTextTags(n.textData ?? string.Empty);
                if (cleaned.Length == 0) continue;
                if (prevSb.Length == 0) prevSb.Append(cleaned);
                else prevSb.Insert(0, cleaned);
            }
            string prev = prevSb.ToString();
            if (prev.Length > 24) prev = prev.Substring(prev.Length - 24);

            StringBuilder nextSb = new StringBuilder(32);
            for (int i = index + 1; i < nodes.Count && nextSb.Length < 24; i++)
            {
                LocaleNode n = nodes[i];
                if (n == null) continue;
                if (n.type == LocaleNodeType.Expression) break;
                if (n.type != LocaleNodeType.Text) continue;
                string cleaned = StripRichTextTags(n.textData ?? string.Empty);
                if (cleaned.Length == 0) continue;
                nextSb.Append(cleaned);
            }
            string next = nextSb.ToString();
            if (next.Length > 24) next = next.Substring(0, 24);

            return prev + " " + next;
        }
    }
}
