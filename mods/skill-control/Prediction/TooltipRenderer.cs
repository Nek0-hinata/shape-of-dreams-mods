using System;
using System.Text;

namespace ShapeOfDreamsSkillControl
{
    internal static class TooltipRenderer
    {
        private const string Accent = "#45c5d2";
        private const string Positive = "#7ee787";
        private const string Negative = "#ff8a80";
        private const string Gold = "#ffd35a";
        private const string Muted = "#9aa8ad";

        public static string Render(ImpactReport report)
        {
            if (report == null || !report.HasContent) return null;

            bool details = IsShowDetailsHeld();
            StringBuilder sb = new StringBuilder(384);

            string badge = report.Mode == PredictionMode.TelemetryCalibrated
                ? string.Format(Loc.T("实战校准 · {0}次", "Calibrated · {0} hits"), report.SampleCount)
                : Loc.T("理论预估", "Cold-start");

            sb.Append("<color=").Append(Accent).Append("><b>")
                .Append(report.HeaderTitle ?? Loc.T("收益分析", "Impact"))
                .Append("</b></color> <size=80%><color=").Append(Muted).Append(">[")
                .Append(badge).Append("]</color></size>");

            if (report.BuildRank > 0 && report.BuildRankTotal >= 2)
            {
                if (report.BuildRank == 1)
                {
                    sb.Append(" <size=82%><color=").Append(Gold).Append("><b>")
                        .Append(string.Format(Loc.T("★ 全身 #1/{0}", "★ #1/{0} Best"), report.BuildRankTotal))
                        .Append("</b></color></size>");
                }
                else if (report.BuildRank <= 3)
                {
                    sb.Append(" <size=82%><color=").Append(Accent).Append("><b>")
                        .Append(string.Format("#{0}/{1}", report.BuildRank, report.BuildRankTotal))
                        .Append("</b></color></size>");
                }
                else
                {
                    sb.Append(" <size=80%><color=").Append(Muted).Append(">")
                        .Append(string.Format("#{0}/{1}", report.BuildRank, report.BuildRankTotal))
                        .Append("</color></size>");
                }
            }

            if (report.WholeBuildDpsPercent.HasValue || report.SlotOutputPercent.HasValue || report.DustRoiPercentPer100.HasValue)
            {
                sb.Append('\n');
                bool first = true;
                if (report.WholeBuildDpsPercent.HasValue)
                {
                    float pct = report.WholeBuildDpsPercent.Value;
                    sb.Append(Loc.T("整套 DPS ", "Build DPS "))
                        .Append("<color=").Append(pct >= 0f ? Positive : Negative).Append("><b>")
                        .Append(pct.ToString("+0.#;-0.#;0")).Append("%</b></color>");
                    first = false;
                }
                if (report.SlotOutputPercent.HasValue)
                {
                    if (!first) sb.Append("  ·  ");
                    float pct = report.SlotOutputPercent.Value;
                    sb.Append(Loc.T("本槽 ", "Slot "))
                        .Append("<color=").Append(pct >= 0f ? Positive : Negative).Append("><b>")
                        .Append(pct.ToString("+0.#;-0.#;0")).Append("%</b></color>");
                    first = false;
                }
                if (report.DustRoiPercentPer100.HasValue && report.DreamDustCost > 0)
                {
                    if (!first) sb.Append("  ·  ");
                    sb.Append("<color=").Append(Gold).Append(">")
                        .Append(report.DustRoiPercentPer100.Value.ToString("+0.#;-0.#;0"))
                        .Append(Loc.T("%/100尘", "%/100 dust"))
                        .Append("</color>");
                }
            }

            if (report.PrimaryHit != null) AppendMetric(sb, report.PrimaryHit);
            if (report.CooldownChange != null) AppendMetric(sb, report.CooldownChange);
            if (report.CycleDpsChange != null) AppendMetric(sb, report.CycleDpsChange);

            for (int i = 0; i < report.StatChanges.Count; i++) AppendMetric(sb, report.StatChanges[i]);
            for (int i = 0; i < report.PrimaryMetrics.Count; i++) AppendMetric(sb, report.PrimaryMetrics[i]);

            if (details)
            {
                for (int i = 0; i < report.DetailMetrics.Count; i++) AppendMetric(sb, report.DetailMetrics[i]);
                for (int i = 0; i < report.Notes.Count; i++)
                {
                    sb.Append("\n<size=80%><color=").Append(Muted).Append(">").Append(report.Notes[i]).Append("</color></size>");
                }
            }
            else if (report.DetailMetrics.Count > 0 || report.Notes.Count > 0)
            {
                sb.Append("\n<size=78%><color=").Append(Muted).Append(">")
                    .Append(Loc.T("按住“显示详情”展开因果拆解", "Hold Show Details for breakdown"))
                    .Append("</color></size>");
            }

            return sb.ToString();
        }

        public static string RenderGroundGemAdvice(GroundGemAdvice advice)
        {
            if (advice == null) return null;
            StringBuilder sb = new StringBuilder(192);
            sb.Append("<color=").Append(Accent).Append("><b>")
                .Append(Loc.T("最佳镶嵌槽位", "Best Socket"))
                .Append("</b></color>");
            if (advice.IsGlobal)
            {
                sb.Append('\n').Append(advice.StatSummary);
                return sb.ToString();
            }
            if (advice.BestSlot == SkillSlotIds.Unknown) return null;

            string tag = advice.IsCalibrated
                ? Loc.T("整套 DPS", "Build DPS")
                : Loc.T("槽位倍率", "Slot mult");
            sb.Append(" <size=80%><color=").Append(Muted).Append(">[")
                .Append(advice.IsCalibrated ? Loc.T("实战校准", "Calibrated") : Loc.T("理论预估", "Cold-start"))
                .Append("]</color></size>");
            sb.Append('\n').Append("<color=").Append(Gold).Append("><b>★ ")
                .Append(SkillSlotIds.Label(advice.BestSlot)).Append(" · ").Append(advice.BestSkillName)
                .Append("</b></color>  <color=").Append(advice.BestBuildDpsPercent >= 0f ? Positive : Negative).Append("><b>")
                .Append(advice.BestBuildDpsPercent.ToString("+0.#;-0.#;0")).Append("%</b></color> <size=82%><color=").Append(Muted).Append(">")
                .Append(tag).Append("</color></size>");

            if (advice.RunnerUpSlot != SkillSlotIds.Unknown)
            {
                sb.Append("\n<size=85%><color=").Append(Muted).Append(">#2 ")
                    .Append(SkillSlotIds.Label(advice.RunnerUpSlot)).Append(" · ").Append(advice.RunnerUpSkillName)
                    .Append(" (").Append(advice.RunnerUpBuildDpsPercent.ToString("+0.#;-0.#;0")).Append("%)</color></size>");
            }
            return sb.ToString();
        }

        private static void AppendMetric(StringBuilder sb, MetricChange m)
        {
            if (m == null) return;
            sb.Append('\n').Append(m.Label).Append(": ");
            string curStr = FormatMetricValue(m.Kind, m.Current);
            if (!m.HasChange)
            {
                sb.Append("<color=").Append(Gold).Append(">").Append(curStr).Append("</color>");
                return;
            }
            string nextStr = FormatMetricValue(m.Kind, m.Next);
            bool good = m.Kind == MetricKind.Cooldown ? m.Delta < 0f : m.Delta > 0f;
            string col = good ? Positive : Negative;
            sb.Append(curStr).Append(" → <color=").Append(col).Append(">").Append(nextStr).Append("</color>");
            if (Math.Abs(m.Current) > 0.0001f && m.Kind != MetricKind.Percent)
            {
                sb.Append(" <size=85%><color=").Append(col).Append(">(")
                    .Append(m.RelativePercent.ToString("+0.#;-0.#;0")).Append("%)</color></size>");
            }
            else if (m.Kind == MetricKind.Percent)
            {
                sb.Append(" <size=85%><color=").Append(col).Append(">(")
                    .Append((m.Delta * 100f).ToString("+0.#;-0.#;0")).Append(Loc.T("pp", "pp")).Append(")</color></size>");
            }
        }

        private static string FormatMetricValue(MetricKind kind, float value)
        {
            if (kind == MetricKind.Percent) return (value * 100f).ToString("0.#") + "%";
            if (kind == MetricKind.Cooldown) return value.ToString("0.##") + Loc.T("秒", "s");
            if (kind == MetricKind.Damage || kind == MetricKind.Dps || kind == MetricKind.Heal || kind == MetricKind.Shield)
                return UiFactory.FormatAmount(value);
            if (Math.Abs(value) >= 100f) return value.ToString("0");
            return value.ToString("0.##");
        }

        private static bool IsShowDetailsHeld()
        {
            try
            {
                return DewSave.profileMain != null
                    && DewInput.GetButton(DewSave.profileMain.controls.showDetails, false);
            }
            catch
            {
                return false;
            }
        }
    }
}
