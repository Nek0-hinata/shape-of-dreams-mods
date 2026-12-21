using System;
using System.Collections.Generic;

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
    /// </summary>
    internal static class BuildDiagnosticsAnalyzer
    {
        public static List<DiagnosticInsight> Analyze(
            ScopeSummary sum,
            IList<DamageSourceRow> sources,
            IList<ModifierAttributionRow> modifiers,
            SocketSwapRecommendation topSwap)
        {
            List<DiagnosticInsight> list = new List<DiagnosticInsight>();
            if (sum == null || sum.EffectiveDamage <= 1f) return list;

            // 1. Free socket optimization alert
            if (topSwap != null && topSwap.BuildDpsGainPercent >= 2f)
            {
                list.Add(new DiagnosticInsight
                {
                    Severity = DiagnosticSeverity.Tip,
                    Text = string.Format(
                        Loc.T("免费换槽 +{0:0.#}% DPS：{1} ({2}→{3})", "Free swap +{0:0.#}% DPS: {1} ({2}→{3})"),
                        topSwap.BuildDpsGainPercent,
                        topSwap.GemDisplayName,
                        SkillSlotIds.Label(topSwap.FromSlot),
                        SkillSlotIds.Label(topSwap.ToSlot))
                });
            }

            // 2. Dominant stat scaling axis
            if (sources != null && sources.Count > 0)
            {
                double fAd = 0, fAp = 0, fArm = 0, fHp = 0, fTot = 0;
                for (int i = 0; i < sources.Count; i++)
                {
                    DamageSourceRow s = sources[i];
                    if (s == null || s.FormulaSamples <= 0) continue;
                    fAd += s.FormulaAd;
                    fAp += s.FormulaAp;
                    fArm += s.FormulaArmor;
                    fHp += s.FormulaBonusHp;
                    fTot += s.FormulaBase + s.FormulaLevel + s.FormulaAd + s.FormulaAp + s.FormulaArmor + s.FormulaBonusHp + s.FormulaCrit;
                }
                if (fTot > 0.01)
                {
                    double best = Math.Max(Math.Max(fAd, fAp), Math.Max(fArm, fHp));
                    double ratio = best / fTot;
                    if (ratio >= 0.45)
                    {
                        string statName = best == fAp ? "AP" : (best == fAd ? "AD" : (best == fArm ? Loc.T("护甲", "Armor") : Loc.T("生命", "HP")));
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

            // 4. Negative modifier drag warning
            if (modifiers != null)
            {
                ModifierAttributionRow worst = null;
                for (int i = 0; i < modifiers.Count; i++)
                {
                    ModifierAttributionRow m = modifiers[i];
                    if (m == null) continue;
                    if (worst == null || m.ShapleyDelta < worst.ShapleyDelta) worst = m;
                }
                if (worst != null && worst.ShapleyDelta < -0.05f * sum.EffectiveDamage)
                {
                    list.Add(new DiagnosticInsight
                    {
                        Severity = DiagnosticSeverity.Warning,
                        Text = string.Format(
                            Loc.T("负向乘区：{0} ({1})", "Damage drag: {0} ({1})"),
                            worst.DisplaySourceName(),
                            UiFactory.FormatSigned(worst.ShapleyDelta))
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
    }
}
