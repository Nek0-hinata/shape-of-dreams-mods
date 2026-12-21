using System;
using System.Collections.Generic;

namespace ShapeOfDreamsSkillControl
{
    public enum PredictionMode
    {
        TelemetryCalibrated = 0,
        NativeExact = 1,
        ColdStartModel = 2,
    }

    public enum MetricKind
    {
        Damage = 0,
        Dps = 1,
        Heal = 2,
        Shield = 3,
        Cooldown = 4,
        Percent = 5,
        Number = 6,
        Stat = 7,
    }

    public sealed class MetricChange
    {
        public string Label;
        public MetricKind Kind;
        public float Current;
        public float Next;
        public float Delta;
        public float RelativePercent;
        public bool HasChange;

        public static MetricChange Create(string label, MetricKind kind, float current, float next)
        {
            MetricChange m = new MetricChange();
            m.Label = label;
            m.Kind = kind;
            m.Current = current;
            m.Next = next;
            m.Delta = next - current;
            m.HasChange = Math.Abs(m.Delta) > 0.0001f;
            if (Math.Abs(current) > 0.0001f)
            {
                m.RelativePercent = (next - current) / Math.Abs(current) * 100f;
            }
            return m;
        }
    }

    public sealed class ImpactReport
    {
        public string HeaderTitle;
        public PredictionMode Mode;
        public int SampleCount;
        public bool IsUpgrade;

        public float? WholeBuildDpsPercent;
        public float? SlotOutputPercent;
        public int BuildRank;
        public int BuildRankTotal;
        public int DreamDustCost;
        public float? DustRoiPercentPer100;

        public MetricChange PrimaryHit;
        public MetricChange CooldownChange;
        public MetricChange CycleDpsChange;

        public readonly List<MetricChange> StatChanges = new List<MetricChange>();
        public readonly List<MetricChange> PrimaryMetrics = new List<MetricChange>();
        public readonly List<MetricChange> DetailMetrics = new List<MetricChange>();
        public readonly List<string> Notes = new List<string>();

        public bool HasContent
        {
            get
            {
                return WholeBuildDpsPercent.HasValue
                    || SlotOutputPercent.HasValue
                    || PrimaryHit != null
                    || CooldownChange != null
                    || CycleDpsChange != null
                    || StatChanges.Count > 0
                    || PrimaryMetrics.Count > 0
                    || DetailMetrics.Count > 0
                    || Notes.Count > 0;
            }
        }
    }

    public sealed class UpgradeRecommendation
    {
        public bool IsSkill;
        public bool IsCalibrated;
        public int Slot;
        public int GemIndex;
        public int InstanceId;
        public string TypeKey;
        public string DisplayName;
        public int CurrentValue;
        public int NextValue;
        public int DreamDustCost;
        public float? DustRoiPercentPer100;
        public float ScorePercent;
        public float SecondaryPercent;
        public ImpactReport Report;
    }

    public sealed class SocketSwapRecommendation
    {
        public string GemTypeKey;
        public string GemDisplayName;
        public int FromSlot;
        public int ToSlot;
        public string FromSkillName;
        public string ToSkillName;
        public float BuildDpsGainPercent;
        public float FromSlotImpactPercent;
        public float ToSlotImpactPercent;
        public string Reason;
    }

    public sealed class GroundGemAdvice
    {
        public string GemDisplayName;
        public bool IsGlobal;
        public bool IsCalibrated;
        public int BestSlot;
        public string BestSkillName;
        public float BestBuildDpsPercent;
        public int RunnerUpSlot;
        public string RunnerUpSkillName;
        public float RunnerUpBuildDpsPercent;
        public string StatSummary;
    }
}
