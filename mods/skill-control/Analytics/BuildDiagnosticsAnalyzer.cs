using System;
using System.Collections.Generic;
using System.Text;

namespace ShapeOfDreamsSkillControl
{
    public enum DiagnosticSeverity
    {
        Info = 0,
        Tip = 1,
        Warning = 2,
    }

    public sealed class DiagnosticInsight
    {
        public DiagnosticSeverity Severity;
        public string Text;
    }

    /// <summary>
    /// Stateless Build Diagnostic Radar producing up to 4 concise, actionable combat insights.
    /// Scopes scaling &amp; modifier analysis to the focused/local player in co-op and aggregates
    /// cross-skill modifiers (e.g. Apathy, Curses) before checking drag thresholds.
    /// </summary>
    internal static class BuildDiagnosticsAnalyzer
    {
        private sealed class AggregatedMod
        {
            public string DisplayName;
            public float ShapleySum;
        }

        public static List<DiagnosticInsight> Analyze(
            ScopeSummary sum,
            IList<DamageSourceRow> sources,
            IList<ModifierAttributionRow> modifiers,
            SocketSwapRecommendation topSwap)
        {
            return Analyze(sum, sources, modifiers, topSwap, null);
        }

        public static List<DiagnosticInsight> Analyze(
            ScopeSummary sum,
            IList<DamageSourceRow> sources,
            IList<ModifierAttributionRow> modifiers,
            SocketSwapRecommendation topSwap,
            string focusPlayerKey)
        {
            List<DiagnosticInsight> list = new List<DiagnosticInsight>();
            if (sum == null || sum.EffectiveDamage <= 1f) return list;

            string playerFilter = ResolvePlayerFilter(focusPlayerKey, sources);

            // 1. Free socket optimization alert (1-way move, 2-way swap, or multi-slot cycle)
            if (topSwap != null && topSwap.BuildDpsGainPercent >= 2f)
            {
                string swapText;
                if (topSwap.IsCycleSwap && topSwap.CycleSteps != null && topSwap.CycleSteps.Count >= 2)
                {
                    StringBuilder csb = new StringBuilder(96);
                    for (int c = 0; c < topSwap.CycleSteps.Count; c++)
                    {
                        SocketCycleStep st = topSwap.CycleSteps[c];
                        if (st == null) continue;
                        if (csb.Length > 0) csb.Append(" | ");
                        csb.Append(st.GemDisplayName)
                            .Append('[').Append(SkillSlotIds.Label(st.FromSlot))
                            .Append('→').Append(SkillSlotIds.Label(st.ToSlot)).Append(']');
                    }
                    swapText = string.Format(
                        Loc.T("免费换槽 +{0:0.#}% DPS：{1}", "Free swap +{0:0.#}% DPS: {1}"),
                        topSwap.BuildDpsGainPercent,
                        csb.ToString());
                }
                else if (topSwap.IsTwoWaySwap && !string.IsNullOrEmpty(topSwap.SwapBackGemDisplayName))
                {
                    string pairDesc = string.Format(
                        "{0} [{1}] <-> {2} [{3}]",
                        topSwap.GemDisplayName,
                        SkillSlotIds.Label(topSwap.FromSlot),
                        topSwap.SwapBackGemDisplayName,
                        SkillSlotIds.Label(topSwap.ToSlot));
                    swapText = string.Format(
                        Loc.T("免费换槽 +{0:0.#}% DPS：{1}", "Free swap +{0:0.#}% DPS: {1}"),
                        topSwap.BuildDpsGainPercent,
                        pairDesc);
                }
                else
                {
                    swapText = string.Format(
                        Loc.T("免费换槽 +{0:0.#}% DPS：{1} ({2}→{3})", "Free swap +{0:0.#}% DPS: {1} ({2}→{3})"),
                        topSwap.BuildDpsGainPercent,
                        topSwap.GemDisplayName,
                        SkillSlotIds.Label(topSwap.FromSlot),
                        SkillSlotIds.Label(topSwap.ToSlot));
                }

                list.Add(new DiagnosticInsight
                {
                    Severity = DiagnosticSeverity.Tip,
                    Text = swapText
                });
            }

            // 2. Dominant stat scaling axis (scoped to focused/local player, including Crit%)
            double playerEffDamage = 0.0;
            if (sources != null && sources.Count > 0)
            {
                double fAd = 0, fAp = 0, fArm = 0, fHp = 0, fCrit = 0, fTot = 0;
                for (int i = 0; i < sources.Count; i++)
                {
                    DamageSourceRow s = sources[i];
                    if (s == null) continue;
                    if (!MatchesPlayer(playerFilter, s.PlayerKey)) continue;
                    playerEffDamage += s.EffectiveDamage;
                    if (s.FormulaSamples <= 0) continue;
                    fAd += s.FormulaAd;
                    fAp += s.FormulaAp;
                    fArm += s.FormulaArmor;
                    fHp += s.FormulaBonusHp;
                    fCrit += s.FormulaCrit;
                    fTot += s.FormulaBase + s.FormulaLevel + s.FormulaAd + s.FormulaAp + s.FormulaArmor + s.FormulaBonusHp + s.FormulaCrit;
                }
                if (fTot > 0.01)
                {
                    double best = Math.Max(Math.Max(Math.Max(fAd, fAp), Math.Max(fArm, fHp)), fCrit);
                    double ratio = best / fTot;
                    if (ratio >= 0.45)
                    {
                        string statName;
                        if (best == fAp) statName = "AP";
                        else if (best == fAd) statName = "AD";
                        else if (best == fArm) statName = Loc.T("护甲", "Armor");
                        else if (best == fHp) statName = Loc.T("生命", "HP");
                        else statName = Loc.T("暴击", "Crit");
                        list.Add(new DiagnosticInsight
                        {
                            Severity = DiagnosticSeverity.Info,
                            Text = string.Format(
                                Loc.T("主缩放轴：{0} 占公式伤害 {1:0.#}%", "Primary scaling: {0} ({1:0.#}% of formula)"),
                                statName,
                                ratio * 100.0)
                        });
                    }
                }
            }

            // 3. Heavy armor mitigation warning
            if (sum.AttemptedDamage > 1f && (sum.ArmorPrevented / sum.AttemptedDamage) >= 0.25f)
            {
                list.Add(new DiagnosticInsight
                {
                    Severity = DiagnosticSeverity.Warning,
                    Text = string.Format(
                        Loc.T("护甲损耗偏高：{0:0.#}% 伤害被抵消", "High armor loss: {0:0.#}% mitigated"),
                        sum.ArmorPrevented / sum.AttemptedDamage * 100f)
                });
            }

            // 4. Negative modifier drag warning (aggregated across skills for global drags like Apathy / Curses)
            if (modifiers != null && modifiers.Count > 0)
            {
                Dictionary<string, AggregatedMod> agg = new Dictionary<string, AggregatedMod>(StringComparer.Ordinal);
                for (int i = 0; i < modifiers.Count; i++)
                {
                    ModifierAttributionRow m = modifiers[i];
                    if (m == null) continue;
                    if (!MatchesPlayer(playerFilter, m.PlayerKey)) continue;
                    string key = NormalizeModifierGroupKey(m.SourceKey) + "|" + (m.Stage ?? string.Empty);
                    AggregatedMod entry;
                    if (!agg.TryGetValue(key, out entry))
                    {
                        entry = new AggregatedMod { DisplayName = m.DisplaySourceName(), ShapleySum = 0f };
                        agg[key] = entry;
                    }
                    entry.ShapleySum += m.ShapleyDelta;
                }

                AggregatedMod worst = null;
                foreach (AggregatedMod entry in agg.Values)
                {
                    if (worst == null || entry.ShapleySum < worst.ShapleySum) worst = entry;
                }
                float denom = playerEffDamage > 1.0 ? (float)playerEffDamage : sum.EffectiveDamage;
                if (worst != null && worst.ShapleySum < -0.05f * denom)
                {
                    list.Add(new DiagnosticInsight
                    {
                        Severity = DiagnosticSeverity.Warning,
                        Text = string.Format(
                            Loc.T("负向乘区：{0} ({1})", "Damage drag: {0} ({1})"),
                            worst.DisplayName,
                            UiFactory.FormatSigned(worst.ShapleySum))
                    });
                }
            }

            // 5. High overkill waste tip
            if (list.Count < 4)
            {
                float rawHit = sum.EffectiveDamage + sum.OverkillDamage;
                if (rawHit > 1f && (sum.OverkillDamage / rawHit) >= 0.35f)
                {
                    list.Add(new DiagnosticInsight
                    {
                        Severity = DiagnosticSeverity.Tip,
                        Text = string.Format(
                            Loc.T("溢出较高：{0:0.#}% 伤害打在残血怪上", "High overkill: {0:0.#}% wasted"),
                            sum.OverkillDamage / rawHit * 100f)
                    });
                }
            }

            while (list.Count > 4) list.RemoveAt(list.Count - 1);
            return list;
        }

        private static string ResolvePlayerFilter(string explicitKey, IList<DamageSourceRow> sources)
        {
            string candidate = explicitKey;
            if (string.IsNullOrEmpty(candidate))
            {
                try
                {
                    if (DewPlayer.local != null) candidate = IdentityResolver.PlayerKey(DewPlayer.local);
                }
                catch { }
            }
            if (string.IsNullOrEmpty(candidate) || sources == null || sources.Count == 0) return null;
            for (int i = 0; i < sources.Count; i++)
            {
                DamageSourceRow s = sources[i];
                if (s != null && string.Equals(s.PlayerKey, candidate, StringComparison.Ordinal))
                {
                    return candidate;
                }
            }
            return null;
        }

        private static bool MatchesPlayer(string filter, string rowPlayerKey)
        {
            return string.IsNullOrEmpty(filter) || string.Equals(filter, rowPlayerKey, StringComparison.Ordinal);
        }

        private static string NormalizeModifierGroupKey(string sourceKey)
        {
            if (string.IsNullOrEmpty(sourceKey)) return string.Empty;
            int at = sourceKey.IndexOf('@');
            return at >= 0 ? sourceKey.Substring(0, at) : sourceKey;
        }
    }
}
