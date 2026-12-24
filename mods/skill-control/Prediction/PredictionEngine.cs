using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace ShapeOfDreamsSkillControl
{
    internal sealed class PredictionEngine
    {
        private const float CacheSeconds = 0.25f;
        private const float RankCacheSeconds = 0.50f;
        private const int MaxCacheEntries = 48;
        private const int MaxBudgetSteps = 24;

        private static readonly HeroSkillLocation[] UpgradeSlots =
        {
            HeroSkillLocation.Q,
            HeroSkillLocation.W,
            HeroSkillLocation.E,
            HeroSkillLocation.R,
            HeroSkillLocation.Identity,
            HeroSkillLocation.Movement,
        };

        private sealed class CacheEntry
        {
            public float Expiry;
            public ImpactReport Report;
        }

        private sealed class BudgetCandidate
        {
            public bool IsSkill;
            public int Slot;
            public SkillTrigger Skill;
            public Gem Gem;
            public string TypeKey;
            public string DisplayName;
            public int VirtualValue;
        }

        private readonly CombatLedger _ledger;
        private readonly Dictionary<string, CacheEntry> _cache = new Dictionary<string, CacheEntry>(StringComparer.Ordinal);
        private readonly List<string> _cacheOrder = new List<string>(MaxCacheEntries + 2);

        private string _rankCacheKey;
        private float _rankCacheExpiry;
        private List<UpgradeRecommendation> _rankCacheList;

        public PredictionEngine(CombatLedger ledger)
        {
            _ledger = ledger;
        }

        public ImpactReport PredictSkillUpgrade(DewPlayer player, SkillTrigger skill, int nextLevel, int knownCost = -1)
        {
            return PredictSkillUpgrade(player, skill, nextLevel, knownCost, 0, knownCost == 0 ? "Free" : null);
        }

        public ImpactReport PredictSkillUpgrade(
            DewPlayer player,
            SkillTrigger skill,
            int nextLevel,
            int knownDustCost,
            int knownGoldCost,
            string costCurrency)
        {
            if (skill == null) return null;
            int curLevel;
            try { curLevel = skill.level; } catch { return null; }
            if (nextLevel <= curLevel) return null;

            string pk = player != null ? IdentityResolver.PlayerKey(player) : string.Empty;
            PlayerEpochSnapshot epoch = _ledger.Epochs.GetSnapshot(pk);

            int dustCost;
            int goldCost;
            string currency;
            ResolveUpgradeCost(true, skill, null, curLevel, nextLevel, knownDustCost, knownGoldCost, costCurrency, out dustCost, out goldCost, out currency);

            return PredictSkillUpgradeRange(player, skill, curLevel, nextLevel, dustCost, goldCost, currency, epoch, true);
        }

        public ImpactReport PredictGemUpgrade(DewPlayer player, Gem gem, int nextQuality, int knownCost = -1)
        {
            return PredictGemUpgrade(player, gem, nextQuality, knownCost, 0, knownCost == 0 ? "Free" : null);
        }

        public ImpactReport PredictGemUpgrade(
            DewPlayer player,
            Gem gem,
            int nextQuality,
            int knownDustCost,
            int knownGoldCost,
            string costCurrency)
        {
            if (gem == null) return null;
            int curQ;
            try { curQ = gem.quality; } catch { return null; }
            if (nextQuality <= curQ) return null;

            string pk = player != null ? IdentityResolver.PlayerKey(player) : string.Empty;
            PlayerEpochSnapshot epoch = _ledger.Epochs.GetSnapshot(pk);

            int dustCost;
            int goldCost;
            string currency;
            ResolveUpgradeCost(false, null, gem, curQ, nextQuality, knownDustCost, knownGoldCost, costCurrency, out dustCost, out goldCost, out currency);

            return PredictGemUpgradeRange(player, gem, curQ, nextQuality, dustCost, goldCost, currency, epoch, true);
        }

        private ImpactReport PredictSkillUpgradeRange(
            DewPlayer player,
            SkillTrigger skill,
            int fromLevel,
            int toLevel,
            int dustCost,
            int goldCost,
            string currency,
            PlayerEpochSnapshot epoch,
            bool useCache)
        {
            if (skill == null || toLevel <= fromLevel) return null;

            Hero hero = skill.owner != null ? skill.owner : (player != null ? player.hero : null);
            string cacheKey = null;
            if (useCache)
            {
                cacheKey = BuildCacheKey("sk", skill.GetInstanceID(), fromLevel, toLevel, currency, dustCost, goldCost, epoch, hero, player);
                ImpactReport cached = TryGetCache(cacheKey);
                if (cached != null) return cached;
            }

            ImpactReport report = null;
            try
            {
                float curCd = GetSkillCooldownOnLevel(skill, fromLevel);
                float nextCd = GetSkillCooldownOnLevel(skill, toLevel);
                bool canCdr = GetSkillCanReceiveCdr(skill);
                FinalStats curStats = hero != null && hero.Status != null ? hero.Status.finalStats : default(FinalStats);
                float effectiveBonusHp = NativeStatProjector.GetEffectiveBonusHealth(hero != null ? hero.Status : null, curStats);

                float fallbackRatio = 0f;
                List<EvaluatedDescExpr> exprs = NativeExpressionEvaluator.ReadSkillExpressions(
                    skill, fromLevel, curStats, effectiveBonusHp, toLevel, curStats, effectiveBonusHp);
                float cSum, nSum;
                int cnt;
                if (ColdStartSolver.TryAggregateDirectDamage(exprs, out cSum, out nSum, out cnt) && cSum > 0.0001f)
                {
                    fallbackRatio = nSum / cSum;
                }

                int slot = (int)skill.skillType;
                AbilityTimingConstraints timing = AbilityTimingConstraints.FromSkill(skill);
                report = EmpiricalImpactSolver.SolveSkillUpgradeWithStats(
                    epoch, slot, fromLevel, toLevel, curStats, effectiveBonusHp, curCd, nextCd, canCdr, timing, fallbackRatio,
                    Loc.T("升级收益", "Upgrade Impact"));

                if (report == null)
                {
                    report = ColdStartSolver.SolveSkillUpgrade(hero, skill, fromLevel, toLevel, curCd, nextCd, canCdr, curStats);
                }

                if (report != null) AttachCostAndRoi(report, dustCost, goldCost, currency);
            }
            catch
            {
                report = null;
            }

            if (useCache && report != null && cacheKey != null) StoreCache(cacheKey, report);
            return report;
        }

        private ImpactReport PredictGemUpgradeRange(
            DewPlayer player,
            Gem gem,
            int fromQ,
            int toQ,
            int dustCost,
            int goldCost,
            string currency,
            PlayerEpochSnapshot epoch,
            bool useCache)
        {
            if (gem == null || toQ <= fromQ) return null;

            Hero hero = gem.owner != null ? gem.owner : (player != null ? player.hero : null);
            string cacheKey = null;
            if (useCache)
            {
                cacheKey = BuildCacheKey("gm", gem.GetInstanceID(), fromQ, toQ, currency, dustCost, goldCost, epoch, hero, player);
                ImpactReport cached = TryGetCache(cacheKey);
                if (cached != null) return cached;
            }

            ImpactReport report = null;
            try
            {
                BonusStats delta = NativeStatProjector.ComputeGemStatDelta(gem, hero, fromQ, toQ, epoch);
                ProjectedStats projected = NativeStatProjector.Project(hero, delta);
                float curBonusHp = EmpiricalImpactSolver.ResolveProjectedBonusHp(projected, true);
                float nextBonusHp = EmpiricalImpactSolver.ResolveProjectedBonusHp(projected, false);
                SkillTrigger skill = gem.skill;
                int boundSlot = skill != null ? (int)skill.skillType : SkillSlotIds.Unknown;
                bool canCdr = GetSkillCanReceiveCdr(skill);

                float curHasteCd = AbilityTrigger.GetCooldownTimeMultiplierByAbilityHaste(projected.Current.abilityHaste);
                float nextHasteCd = AbilityTrigger.GetCooldownTimeMultiplierByAbilityHaste(projected.Next.abilityHaste);

                GemUpgradeProfile prof = GemCatalogAnalyzer.Analyze(
                    gem, fromQ, toQ, projected.Current, projected.Next, curBonusHp, nextBonusHp, epoch, hero);

                float boundCurCd = skill != null ? GetSkillCooldownOnLevel(skill, skill.level) : 0f;
                AbilityTimingConstraints boundTiming = AbilityTimingConstraints.FromSkill(skill);
                Dictionary<int, float> slotCurCds = null;
                Dictionary<int, AbilityTimingConstraints> slotTimings = null;
                List<CoupledGemState> coupledGems = null;
                if (projected.HasAnyStatChange)
                {
                    CollectSlotTimings(hero, out slotCurCds, out slotTimings);
                    coupledGems = EmpiricalImpactSolver.CollectCoupledGems(hero, gem, projected, epoch);
                }

                report = EmpiricalImpactSolver.SolveGemUpgradeCore(
                    epoch,
                    gem.GetType().Name,
                    boundSlot,
                    projected,
                    projected.HasAnyStatChange,
                    curHasteCd,
                    nextHasteCd,
                    prof,
                    canCdr,
                    boundCurCd,
                    boundTiming,
                    slotCurCds,
                    slotTimings,
                    coupledGems,
                    Loc.T("精粹升级收益", "Essence Upgrade Impact"));

                if (report != null && projected.HasAnyStatChange)
                {
                    AppendProjectedStats(report, projected.Current, projected.Next);
                }

                if (report == null)
                {
                    report = ColdStartSolver.SolveGemUpgrade(hero, gem, fromQ, toQ, projected, prof, epoch);
                }

                if (report != null) AttachCostAndRoi(report, dustCost, goldCost, currency);
            }
            catch
            {
                report = null;
            }

            if (useCache && report != null && cacheKey != null) StoreCache(cacheKey, report);
            return report;
        }

        public ImpactReport InspectSkill(DewPlayer player, SkillTrigger skill)
        {
            if (skill == null || skill.owner == null) return null;
            string pk = player != null ? IdentityResolver.PlayerKey(player) : IdentityResolver.PlayerKey(skill.owner.owner);
            PlayerEpochSnapshot epoch = _ledger.Epochs.GetSnapshot(pk);
            if (epoch == null || epoch.TotalBuildDamage <= 0.001f) return null;
            SlotEpochStats s;
            if (!epoch.Slots.TryGetValue((int)skill.skillType, out s) || s == null || s.TotalDamage <= 0.001f) return null;

            ImpactReport r = new ImpactReport();
            r.HeaderTitle = Loc.T("当前配装实测", "Live Loadout Results");
            r.Mode = PredictionMode.TelemetryCalibrated;
            r.SampleCount = s.TotalHits;
            r.IsUpgrade = false;

            float epochSec = Math.Max(1f, epoch.ActiveCombatSeconds);
            float buildDps = epoch.CalibrationTotalBuildDps;
            float share = buildDps > 0.001f
                ? (s.CalibrationTotalDps(epochSec) / buildDps * 100f)
                : (s.TotalDamage / epoch.TotalBuildDamage * 100f);

            r.Notes.Add(string.Format(
                Loc.T("本槽总伤 {0}（占整套 {1:0.#}%）", "Slot total {0} ({1:0.#}% of build)"),
                UiFactory.FormatAmount(s.TotalDamage),
                share));
            r.DetailMetrics.Add(MetricChange.Create(Loc.T("直伤", "Direct"), MetricKind.Damage, s.DirectDamage, s.DirectDamage));
            if (s.RatioChainDamage > 0.01f)
                r.DetailMetrics.Add(MetricChange.Create(Loc.T("源伤派生连锁", "Ratio chains"), MetricKind.Damage, s.RatioChainDamage, s.RatioChainDamage));
            if (s.IndependentProcDamage > 0.01f)
                r.DetailMetrics.Add(MetricChange.Create(Loc.T("独立触发精粹", "Independent procs"), MetricKind.Damage, s.IndependentProcDamage, s.IndependentProcDamage));
            if (s.EffectiveHealing > 0.01f)
                r.DetailMetrics.Add(MetricChange.Create(Loc.T("有效治疗", "Effective heal"), MetricKind.Heal, s.EffectiveHealing, s.EffectiveHealing));
            if (s.ShieldGranted > 0.01f)
                r.DetailMetrics.Add(MetricChange.Create(Loc.T("授予护盾", "Shields granted"), MetricKind.Shield, s.ShieldGranted, s.ShieldGranted));
            return r;
        }

        public ImpactReport InspectGem(DewPlayer player, Gem gem)
        {
            if (gem == null || gem.owner == null) return null;
            string pk = player != null ? IdentityResolver.PlayerKey(player) : IdentityResolver.PlayerKey(gem.owner.owner);
            PlayerEpochSnapshot epoch = _ledger.Epochs.GetSnapshot(pk);
            if (epoch == null) return null;

            string key = gem.GetType().Name;
            int slot = gem.skill != null ? (int)gem.skill.skillType : SkillSlotIds.Unknown;
            GemEpochStats slotGs = null;
            if (slot != SkillSlotIds.Unknown) epoch.Gems.TryGetValue(LoadoutEpochTracker.GemEpochKey(key, slot), out slotGs);
            GemEpochStats globalGs = null;
            epoch.Gems.TryGetValue(LoadoutEpochTracker.GemEpochKey(key, SkillSlotIds.Unknown), out globalGs);

            GemEpochStats gs = slotGs != null ? slotGs : globalGs;
            if (gs == null) gs = epoch.FindGem(key, slot);
            if (gs == null) return null;

            int affectedHits = gs.AffectedHits;
            int procHits = gs.ProcHits;
            float procDmg = gs.DirectProcDamage + gs.DirectProcChainDamage;
            float effHeal = gs.EffectiveHealing;
            float shield = gs.ShieldGranted;
            float meanMult = gs.GeometricMeanMultiplier;

            if (slotGs != null && globalGs != null && !ReferenceEquals(slotGs, globalGs))
            {
                procHits += globalGs.ProcHits;
                procDmg += globalGs.DirectProcDamage + globalGs.DirectProcChainDamage;
                effHeal += globalGs.EffectiveHealing;
                shield += globalGs.ShieldGranted;
                if (affectedHits == 0 && globalGs.AffectedHits > 0)
                {
                    affectedHits = globalGs.AffectedHits;
                    meanMult = globalGs.GeometricMeanMultiplier;
                }
            }

            if (affectedHits == 0 && procHits == 0 && effHeal <= 0.01f && shield <= 0.01f) return null;

            ImpactReport r = new ImpactReport();
            r.HeaderTitle = Loc.T("精粹当前实测", "Live Essence Results");
            r.Mode = PredictionMode.TelemetryCalibrated;
            r.SampleCount = Math.Max(affectedHits, procHits);
            r.IsUpgrade = false;
            if (affectedHits > 0)
                r.PrimaryMetrics.Add(MetricChange.Create(Loc.T("实测均倍率", "Observed mean mult"), MetricKind.Number, meanMult, meanMult));
            if (procDmg > 0.01f)
                r.PrimaryMetrics.Add(MetricChange.Create(Loc.T("直接触发伤害", "Direct proc damage"), MetricKind.Damage, procDmg, procDmg));
            if (effHeal > 0.01f)
                r.PrimaryMetrics.Add(MetricChange.Create(Loc.T("有效治疗", "Effective heal"), MetricKind.Heal, effHeal, effHeal));
            if (shield > 0.01f)
                r.PrimaryMetrics.Add(MetricChange.Create(Loc.T("授予护盾", "Shields granted"), MetricKind.Shield, shield, shield));
            return r;
        }

        public List<SocketSwapRecommendation> OptimizeSockets(DewPlayer player)
        {
            Hero hero = player != null ? player.hero : null;
            if (hero == null) return new List<SocketSwapRecommendation>();
            string pk = IdentityResolver.PlayerKey(player);
            PlayerEpochSnapshot epoch = _ledger.Epochs.GetSnapshot(pk);
            return SocketOptimizer.OptimizeEquippedSockets(hero, epoch);
        }

        public GroundGemAdvice EvaluateGroundGem(DewPlayer player, Gem gem, int overrideQuality = -1, int shopGoldCost = -1)
        {
            Hero hero = player != null ? player.hero : null;
            if (hero == null || gem == null) return null;
            string pk = IdentityResolver.PlayerKey(player);
            PlayerEpochSnapshot epoch = _ledger.Epochs.GetSnapshot(pk);
            return SocketOptimizer.EvaluateGroundGem(hero, gem, epoch, overrideQuality, shopGoldCost, player, this);
        }

        public ImpactReport EvaluateGemEquipDelta(DewPlayer player, SkillTrigger targetSkill, Gem prevGem, Gem newGem)
        {
            Hero hero = player != null ? player.hero : null;
            if (hero == null || targetSkill == null || newGem == null) return null;
            string pk = IdentityResolver.PlayerKey(player);
            PlayerEpochSnapshot epoch = _ledger.Epochs.GetSnapshot(pk);
            return SocketOptimizer.EvaluateGemEquipDelta(hero, targetSkill, prevGem, newGem, epoch, player, this);
        }

        public ImpactReport EvaluateSkillEquipDelta(DewPlayer player, SkillTrigger prevSkill, SkillTrigger newSkill)
        {
            Hero hero = player != null ? player.hero : null;
            if (hero == null || newSkill == null || prevSkill == null || ReferenceEquals(prevSkill, newSkill)) return null;

            try
            {
                // Same-type higher-level replacement acts like an upgrade comparison.
                if (prevSkill.GetType() == newSkill.GetType() && newSkill.level > prevSkill.level)
                {
                    ImpactReport sameRep = PredictSkillUpgrade(player, prevSkill, newSkill.level, 0, 0, "Free");
                    if (sameRep != null)
                    {
                        sameRep.HeaderTitle = Loc.T("记忆替换对比", "Memory Swap Preview");
                        return sameRep;
                    }
                }

                FinalStats stats = hero.Status != null ? hero.Status.finalStats : default(FinalStats);
                float bonusHp = NativeStatProjector.GetEffectiveBonusHealth(hero.Status, stats);
                string pk = IdentityResolver.PlayerKey(player);
                PlayerEpochSnapshot epoch = _ledger.Epochs.GetSnapshot(pk);

                float prevCd = GetSkillCooldownOnLevel(prevSkill, Math.Max(1, prevSkill.level));
                float newCd = GetSkillCooldownOnLevel(newSkill, Math.Max(1, newSkill.level));
                bool prevIsUlt = prevSkill.type == SkillType.Ultimate;
                bool newIsUlt = newSkill.type == SkillType.Ultimate;
                float prevCycle = EstimateSkillColdCycleDps(prevSkill, stats, bonusHp, prevCd);
                float newCycle = EstimateSkillColdCycleDps(newSkill, stats, bonusHp, newCd);
                if (prevCycle <= 0.001f || newCycle <= 0.001f) return null;

                float slotPct = (newCycle / prevCycle - 1f) * 100f;
                float? buildPct = null;
                bool calibrated = false;
                int samples = 0;

                if (epoch != null && epoch.CalibrationTotalBuildDps > 0.001f && prevSkill.owner == hero)
                {
                    SlotEpochStats prevSlot;
                    if (epoch.Slots.TryGetValue((int)prevSkill.skillType, out prevSlot) && prevSlot != null)
                    {
                        float slotDps = prevSlot.CalibrationTotalDps(Math.Max(1f, epoch.ActiveCombatSeconds));
                        if (slotDps > 0.001f)
                        {
                            buildPct = (slotDps / epoch.CalibrationTotalBuildDps) * slotPct;
                            calibrated = true;
                            samples = prevSlot.TotalHits;
                        }
                    }
                }

                ImpactReport report = new ImpactReport();
                report.HeaderTitle = Loc.T("记忆替换对比", "Memory Swap Preview");
                report.Mode = calibrated ? PredictionMode.TelemetryCalibrated : PredictionMode.ColdStartModel;
                report.SampleCount = samples;
                report.IsUpgrade = false;
                report.SlotOutputPercent = slotPct;
                report.WholeBuildDpsPercent = buildPct;
                report.CycleDpsChange = MetricChange.Create(Loc.T("理论循环 DPS", "Theoretical cycle DPS"), MetricKind.Dps, prevCycle, newCycle);
                // Never compare Ultimate charge points (70-150 pts) as normal cooldown seconds ("100s -> 8s").
                if (!prevIsUlt && !newIsUlt && prevCd > 0.05f && newCd > 0.05f && Math.Abs(newCd - prevCd) > 0.02f)
                {
                    report.CooldownChange = MetricChange.Create(Loc.T("冷却时间", "Cooldown"), MetricKind.Cooldown, prevCd, newCd);
                }
                report.Notes.Add(Loc.T("按两项记忆理论循环输出对比（继承现有精粹槽）。", "Compares theoretical cycle DPS across both memories (keeps socketed essences)."));
                return report;
            }
            catch
            {
                return null;
            }
        }

        public List<UpgradeRecommendation> RankBuildUpgrades(DewPlayer player, int skillDelta, int gemQualityDelta, string sortMode = AdvisorSortModes.BuildDps)
        {
            List<UpgradeRecommendation> empty = new List<UpgradeRecommendation>();
            Hero hero = player != null ? player.hero : null;
            if (hero == null || hero.Skill == null) return empty;
            skillDelta = Math.Max(1, skillDelta);
            gemQualityDelta = Math.Max(10, gemQualityDelta);
            if (!AdvisorSortModes.IsValid(sortMode)) sortMode = AdvisorSortModes.BuildDps;

            string pk = IdentityResolver.PlayerKey(player);
            PlayerEpochSnapshot epoch = _ledger.Epochs.GetSnapshot(pk);
            int epVer = epoch == null ? -1 : epoch.EpochVersion;
            string rankKey = BuildRankCacheKey(pk, epVer, skillDelta, gemQualityDelta, sortMode, hero, player, epoch);
            if (_rankCacheList != null && Time.unscaledTime <= _rankCacheExpiry && _rankCacheKey == rankKey)
            {
                return _rankCacheList;
            }

            List<UpgradeRecommendation> list = new List<UpgradeRecommendation>();
            for (int i = 0; i < UpgradeSlots.Length; i++)
            {
                try
                {
                    SkillTrigger skill = hero.Skill.GetSkill(UpgradeSlots[i]);
                    if (skill == null || ActorCheck.IsNullOrInactive(skill) || !skill.isLevelUpEnabled) continue;
                    int nextLvl = skill.level + skillDelta;
                    ImpactReport rep = PredictSkillUpgrade(player, skill, nextLvl);
                    if (rep == null || !rep.HasContent) continue;
                    UpgradeRecommendation rec = new UpgradeRecommendation();
                    rec.IsSkill = true;
                    rec.IsCalibrated = rep.Mode == PredictionMode.TelemetryCalibrated;
                    rec.Slot = (int)UpgradeSlots[i];
                    rec.GemIndex = -1;
                    rec.InstanceId = skill.GetInstanceID();
                    rec.TypeKey = skill.GetType().Name;
                    rec.DisplayName = IdentityResolver.LocalizeSkill(skill, skill.currentConfigIndex);
                    rec.CurrentValue = skill.level;
                    rec.NextValue = nextLvl;
                    rec.DreamDustCost = rep.DreamDustCost;
                    rec.DustRoiPercentPer100 = rep.DustRoiPercentPer100;
                    rec.SecondaryPercent = rep.SlotOutputPercent.HasValue ? rep.SlotOutputPercent.Value : 0f;
                    rec.ScorePercent = rep.WholeBuildDpsPercent.HasValue ? rep.WholeBuildDpsPercent.Value : (rec.IsCalibrated ? 0f : rec.SecondaryPercent);
                    rec.Report = rep;
                    list.Add(rec);
                }
                catch
                {
                }
            }

            if (hero.Skill.gems != null)
            {
                foreach (KeyValuePair<GemLocation, Gem> pair in hero.Skill.gems)
                {
                    try
                    {
                        Gem gem = pair.Value;
                        if (gem == null || ActorCheck.IsNullOrInactive(gem)) continue;
                        int nextQ = gem.quality + gemQualityDelta;
                        ImpactReport rep = PredictGemUpgrade(player, gem, nextQ);
                        if (rep == null || !rep.HasContent) continue;
                        UpgradeRecommendation rec = new UpgradeRecommendation();
                        rec.IsSkill = false;
                        rec.IsCalibrated = rep.Mode == PredictionMode.TelemetryCalibrated;
                        rec.Slot = (int)pair.Key.skill;
                        rec.GemIndex = pair.Key.index;
                        rec.InstanceId = gem.GetInstanceID();
                        rec.TypeKey = gem.GetType().Name;
                        rec.DisplayName = IdentityResolver.LocalizeGem(gem);
                        rec.CurrentValue = gem.quality;
                        rec.NextValue = nextQ;
                        rec.DreamDustCost = rep.DreamDustCost;
                        rec.DustRoiPercentPer100 = rep.DustRoiPercentPer100;
                        rec.SecondaryPercent = rep.SlotOutputPercent.HasValue ? rep.SlotOutputPercent.Value : 0f;
                        rec.ScorePercent = rep.WholeBuildDpsPercent.HasValue ? rep.WholeBuildDpsPercent.Value : (rec.IsCalibrated ? 0f : rec.SecondaryPercent);
                        rec.Report = rep;
                        list.Add(rec);
                    }
                    catch
                    {
                    }
                }
            }

            bool byRoi = sortMode == AdvisorSortModes.DustRoi;
            list.Sort(delegate(UpgradeRecommendation a, UpgradeRecommendation b)
            {
                // Strict calibration-first ordering so cold-start estimates never usurp real combat #1.
                if (a.IsCalibrated != b.IsCalibrated) return b.IsCalibrated ? 1 : -1;
                if (byRoi)
                {
                    bool aRoi = a.DustRoiPercentPer100.HasValue;
                    bool bRoi = b.DustRoiPercentPer100.HasValue;
                    if (aRoi != bRoi) return bRoi ? 1 : -1;
                    if (aRoi)
                    {
                        int rcmp = b.DustRoiPercentPer100.Value.CompareTo(a.DustRoiPercentPer100.Value);
                        if (rcmp != 0) return rcmp;
                    }
                }
                int cmp = b.ScorePercent.CompareTo(a.ScorePercent);
                if (cmp != 0) return cmp;
                return b.SecondaryPercent.CompareTo(a.SecondaryPercent);
            });

            _rankCacheKey = rankKey;
            _rankCacheList = list;
            _rankCacheExpiry = Time.unscaledTime + RankCacheSeconds;
            return list;
        }

        /// <summary>
        /// S6: Plans the globally optimal multi-step Dream Dust upgrade allocation via exact 2-layer DP
        /// (outer global-stat BFS projection + inner intra-slot 2D Pareto frontier + cross-slot additive knapsack),
        /// falling back to build-share-normalized cold-start greedy when no live combat telemetry exists yet.
        /// </summary>
        public DustBudgetPlan PlanDustBudget(DewPlayer player, int availableDust, int gemQualityStep = 50)
        {
            DustBudgetPlan plan = new DustBudgetPlan();
            plan.AvailableDust = Math.Max(0, availableDust);
            plan.RemainingDust = plan.AvailableDust;

            Hero hero = player != null ? player.hero : null;
            if (hero == null || hero.Skill == null || plan.AvailableDust <= 0) return plan;

            int stepQ = gemQualityStep > 0 ? gemQualityStep : GetDefaultGemUpgradeStep(50);
            string pk = IdentityResolver.PlayerKey(player);
            PlayerEpochSnapshot epoch = _ledger.Epochs.GetSnapshot(pk);
            bool hasCalibratedBuild = epoch != null && epoch.CalibrationTotalBuildDps > 0.001f;

            if (hasCalibratedBuild)
            {
                try
                {
                    DustBudgetPlan exact = DustBudgetSolver.PlanHeroDustBudget(
                        player, hero, epoch, plan.AvailableDust, stepQ,
                        TryGetSkillDustCostRange, TryGetGemDustCostRange);
                    if (exact != null) return exact;
                }
                catch
                {
                }
            }

            // Cold-start fallback when no live combat data has been recorded yet:
            // normalize single-slot SlotOutputPercent onto build-DPS% scale via theoretical slot DPS shares.
            FinalStats stats = hero.Status != null ? hero.Status.finalStats : default(FinalStats);
            Dictionary<int, float> coldSlotWeights = ComputeColdSlotWeights(hero, stats);
            float totalColdBuildDps = EstimateColdBuildDps(hero, stats);

            List<BudgetCandidate> candidates = new List<BudgetCandidate>();
            for (int i = 0; i < UpgradeSlots.Length; i++)
            {
                try
                {
                    SkillTrigger skill = hero.Skill.GetSkill(UpgradeSlots[i]);
                    if (skill == null || ActorCheck.IsNullOrInactive(skill) || !skill.isLevelUpEnabled) continue;
                    BudgetCandidate c = new BudgetCandidate();
                    c.IsSkill = true;
                    c.Slot = (int)UpgradeSlots[i];
                    c.Skill = skill;
                    c.TypeKey = skill.GetType().Name;
                    c.DisplayName = IdentityResolver.LocalizeSkill(skill, skill.currentConfigIndex);
                    c.VirtualValue = skill.level;
                    candidates.Add(c);
                }
                catch { }
            }

            if (hero.Skill.gems != null)
            {
                foreach (KeyValuePair<GemLocation, Gem> pair in hero.Skill.gems)
                {
                    try
                    {
                        Gem gem = pair.Value;
                        if (gem == null || ActorCheck.IsNullOrInactive(gem)) continue;
                        BudgetCandidate c = new BudgetCandidate();
                        c.IsSkill = false;
                        c.Slot = (int)pair.Key.skill;
                        c.Gem = gem;
                        c.TypeKey = gem.GetType().Name;
                        c.DisplayName = IdentityResolver.LocalizeGem(gem);
                        c.VirtualValue = gem.quality;
                        candidates.Add(c);
                    }
                    catch { }
                }
            }

            if (candidates.Count == 0) return plan;

            int remaining = plan.AvailableDust;
            float sumGainPct = 0f;

            for (int iter = 0; iter < MaxBudgetSteps && remaining > 0; iter++)
            {
                BudgetCandidate best = null;
                int bestNextVal = 0;
                int bestCost = 0;
                float bestGainPct = 0f;
                float bestRoi = 0f;

                for (int i = 0; i < candidates.Count; i++)
                {
                    BudgetCandidate cand = candidates[i];
                    int nextVal = cand.IsSkill ? (cand.VirtualValue + 1) : (cand.VirtualValue + stepQ);
                    int cost = cand.IsSkill
                        ? TryGetSkillDustCostRange(cand.VirtualValue, nextVal)
                        : TryGetGemDustCostRange(cand.VirtualValue, nextVal);
                    if (cost <= 0 || cost > remaining) continue;

                    ImpactReport rep = cand.IsSkill
                        ? PredictSkillUpgradeRange(player, cand.Skill, cand.VirtualValue, nextVal, cost, 0, "Dust", epoch, false)
                        : PredictGemUpgradeRange(player, cand.Gem, cand.VirtualValue, nextVal, cost, 0, "Dust", epoch, false);

                    if (rep == null || rep.IsUtilityChargeOnly) continue;

                    float gainPct;
                    if (rep.WholeBuildDpsPercent.HasValue)
                    {
                        gainPct = rep.WholeBuildDpsPercent.Value;
                    }
                    else if (rep.SlotOutputPercent.HasValue)
                    {
                        float slotShare = 0.25f;
                        float slotW;
                        if (totalColdBuildDps > 0.001f && coldSlotWeights.TryGetValue(cand.Slot, out slotW) && slotW > 0.001f)
                        {
                            slotShare = Math.Min(1f, slotW / totalColdBuildDps);
                        }
                        gainPct = rep.SlotOutputPercent.Value * slotShare;
                    }
                    else continue;

                    if (gainPct <= 0.01f) continue;

                    float roi = gainPct / cost;
                    if (best == null || roi > bestRoi + 0.00001f || (Math.Abs(roi - bestRoi) <= 0.00001f && gainPct > bestGainPct))
                    {
                        best = cand;
                        bestNextVal = nextVal;
                        bestCost = cost;
                        bestGainPct = gainPct;
                        bestRoi = roi;
                    }
                }

                if (best == null) break;

                DustBudgetStep step = new DustBudgetStep();
                step.IsSkill = best.IsSkill;
                step.Slot = best.Slot;
                step.TypeKey = best.TypeKey;
                step.DisplayName = best.DisplayName;
                step.FromValue = best.VirtualValue;
                step.ToValue = bestNextVal;
                step.DustCost = bestCost;
                step.GainBuildDpsPercent = bestGainPct;
                plan.Steps.Add(step);

                best.VirtualValue = bestNextVal;
                remaining -= bestCost;
                plan.TotalDustSpent += bestCost;
                sumGainPct += bestGainPct;
            }

            plan.RemainingDust = remaining;
            plan.TotalBuildDpsPercent = sumGainPct;
            return plan;
        }

        /// <summary>
        /// A2: Exact IL-verified mapping from Shrine_Chaos.UserCode_CmdChoose to hero BonusStats delta.
        /// </summary>
        public static BonusStats MapChaosRewardToBonusStats(ChaosReward reward)
        {
            BonusStats delta = new BonusStats();
            switch (reward.type)
            {
                case ChaosRewardType.MaxHealth:
                    delta.maxHealthFlat += reward.quantity;
                    break;
                case ChaosRewardType.AttackDamage:
                    delta.attackDamageFlat += reward.quantity;
                    break;
                case ChaosRewardType.AttackSpeed:
                    delta.attackSpeedPercentage += reward.quantity;
                    break;
                case ChaosRewardType.AbilityPower:
                    delta.abilityPowerFlat += reward.quantity;
                    break;
                case ChaosRewardType.AbilityHaste:
                    delta.abilityHasteFlat += reward.quantity;
                    break;
                case ChaosRewardType.Armor:
                    delta.armorFlat += reward.quantity;
                    break;
            }
            return delta;
        }

        /// <summary>
        /// A2: Evaluates a Chaos Altar 3-choice reward against the player's live build via NativeStatProjector + EmpiricalImpactSolver.
        /// </summary>
        public ImpactReport PredictChaosReward(DewPlayer player, ChaosReward reward)
        {
            Hero hero = player != null ? player.hero : null;
            if (hero == null || hero.Status == null) return null;

            string pk = IdentityResolver.PlayerKey(player);
            PlayerEpochSnapshot epoch = _ledger.Epochs.GetSnapshot(pk);

            if (reward.type == ChaosRewardType.UpgradeSkill)
            {
                int lvlDelta = Math.Max(1, Mathf.RoundToInt(reward.quantity));
                return FindBestFreeChaosUpgrade(player, true, lvlDelta);
            }
            if (reward.type == ChaosRewardType.UpgradeGem)
            {
                int qDelta = Math.Max(10, Mathf.RoundToInt(reward.quantity));
                return FindBestFreeChaosUpgrade(player, false, qDelta);
            }

            BonusStats delta = MapChaosRewardToBonusStats(reward);
            if (NativeStatProjector.IsZeroDelta(delta)) return null;

            ProjectedStats projected = NativeStatProjector.Project(hero, delta);
            if (!projected.HasAnyStatChange) return null;

            Dictionary<int, float> slotCurCds;
            Dictionary<int, AbilityTimingConstraints> slotTimings;
            CollectSlotTimings(hero, out slotCurCds, out slotTimings);
            List<CoupledGemState> coupled = EmpiricalImpactSolver.CollectCoupledGems(hero, null, projected, epoch);

            ImpactReport report = EmpiricalImpactSolver.SolveGlobalStatDelta(
                epoch,
                projected,
                slotCurCds,
                slotTimings,
                coupled,
                Loc.T("混沌收益预估", "Chaos Impact"));

            if (report == null)
            {
                // Cold-start fallback when no live combat data has been recorded yet.
                report = BuildColdStartGlobalStatReport(hero, projected, Loc.T("混沌收益预估", "Chaos Impact"));
            }

            if (report != null)
            {
                // Add survivability EHP metric for defensive Chaos choices (Armor / MaxHealth).
                if (reward.type == ChaosRewardType.Armor || reward.type == ChaosRewardType.MaxHealth)
                {
                    float ehp0 = Math.Max(1f, projected.Current.maxHealth) * Math.Max(1f, 100f + projected.Current.armor) / 100f;
                    float ehp1 = Math.Max(1f, projected.Next.maxHealth) * Math.Max(1f, 100f + projected.Next.armor) / 100f;
                    if (Math.Abs(ehp1 - ehp0) > 0.5f)
                    {
                        report.PrimaryMetrics.Add(MetricChange.Create(Loc.T("有效生存 EHP", "Effective HP"), MetricKind.Stat, ehp0, ehp1));
                    }
                }
                AppendProjectedStats(report, projected.Current, projected.Next);
            }
            return report;
        }

        /// <summary>
        /// Evaluates a Corrupted Chaos Shrine reward (all 12 CorruptedChaosRewardType variants)
        /// using IL-verified Se_Shrine_Chaos_StatBonus values + NativeStatProjector + EmpiricalImpactSolver.
        /// </summary>
        public ImpactReport PredictCorruptedChaosReward(DewPlayer player, CorruptedChaosRewardType rewardType)
        {
            return PredictCorruptedChaosReward(player, rewardType, 0);
        }

        public ImpactReport PredictCorruptedChaosReward(DewPlayer player, CorruptedChaosRewardType rewardType, int index)
        {
            Hero hero = player != null ? player.hero : null;
            if (hero == null || hero.Status == null) return null;

            string pk = IdentityResolver.PlayerKey(player);
            PlayerEpochSnapshot epoch = _ledger.Epochs.GetSnapshot(pk);
            bool isCalibrated = epoch != null && epoch.CalibrationTotalBuildDps > 0.001f;
            string title = Loc.T("混沌收益预估", "Chaos Impact");

            Se_Shrine_Chaos_StatBonus activeBonus = FindActiveChaosBonus(hero);
            Se_Shrine_Chaos_StatBonus prefab = activeBonus;
            if (prefab == null)
            {
                try { prefab = DewResources.GetByType<Se_Shrine_Chaos_StatBonus>(ResourceLoadSettings.Light); }
                catch { prefab = null; }
            }

            switch (rewardType)
            {
                case CorruptedChaosRewardType.CritChance:
                case CorruptedChaosRewardType.FireAmp:
                case CorruptedChaosRewardType.ColdAmp:
                case CorruptedChaosRewardType.MovSpdSkillHaste:
                {
                    BonusStats delta = NativeStatProjector.MapCorruptedChaosRewardToBonusStats(rewardType, prefab);
                    ProjectedStats projected = NativeStatProjector.Project(hero, delta);
                    if (!projected.HasAnyStatChange) return null;

                    Dictionary<int, float> slotCurCds;
                    Dictionary<int, AbilityTimingConstraints> slotTimings;
                    CollectSlotTimings(hero, out slotCurCds, out slotTimings);
                    List<CoupledGemState> coupled = EmpiricalImpactSolver.CollectCoupledGems(hero, null, projected, epoch);

                    ImpactReport report = EmpiricalImpactSolver.SolveGlobalStatDelta(epoch, projected, slotCurCds, slotTimings, coupled, title);
                    if (report == null)
                    {
                        report = BuildColdStartGlobalStatReport(hero, projected, title);
                    }
                    if (report == null)
                    {
                        report = new ImpactReport
                        {
                            HeaderTitle = title,
                            Mode = isCalibrated ? PredictionMode.TelemetryCalibrated : PredictionMode.ColdStartModel,
                            IsUpgrade = true,
                        };
                    }
                    if (rewardType == CorruptedChaosRewardType.ColdAmp)
                    {
                        report.WholeBuildDpsPercent = null;
                        report.PrimaryMetrics.Add(MetricChange.Create(
                            Loc.T("寒冷增幅", "Cold Amp"),
                            MetricKind.Percent,
                            projected.Current.coldEffectAmp,
                            projected.Next.coldEffectAmp));
                    }
                    else if (rewardType == CorruptedChaosRewardType.MovSpdSkillHaste
                        && Math.Abs(projected.Next.movementSpeedMultiplier - projected.Current.movementSpeedMultiplier) > 0.001f)
                    {
                        report.PrimaryMetrics.Add(MetricChange.Create(
                            Loc.T("移速", "Move Spd"),
                            MetricKind.Percent,
                            projected.Current.movementSpeedMultiplier,
                            projected.Next.movementSpeedMultiplier));
                    }
                    AppendProjectedStats(report, projected.Current, projected.Next);
                    return report.HasContent ? report : null;
                }

                case CorruptedChaosRewardType.MaxLevel:
                {
                    int maxLvlGain = (prefab != null && prefab.maxLevelBonus > 0) ? prefab.maxLevelBonus : 3;
                    int immLvlGain = (prefab != null && prefab.immediateCurrentLevelBonus > 0) ? prefab.immediateCurrentLevelBonus : 1;
                    ProjectedStats projected = NativeStatProjector.ProjectHeroLevelDelta(hero, immLvlGain);

                    Dictionary<int, float> slotCurCds;
                    Dictionary<int, AbilityTimingConstraints> slotTimings;
                    CollectSlotTimings(hero, out slotCurCds, out slotTimings);
                    List<CoupledGemState> coupled = EmpiricalImpactSolver.CollectCoupledGems(hero, null, projected, epoch);

                    ImpactReport report = projected.HasAnyStatChange
                        ? EmpiricalImpactSolver.SolveGlobalStatDelta(epoch, projected, slotCurCds, slotTimings, coupled, title)
                        : null;
                    if (report == null && projected.HasAnyStatChange)
                    {
                        report = BuildColdStartGlobalStatReport(hero, projected, title);
                    }
                    if (report == null)
                    {
                        report = new ImpactReport
                        {
                            HeaderTitle = title,
                            Mode = isCalibrated ? PredictionMode.TelemetryCalibrated : PredictionMode.ColdStartModel,
                            IsUpgrade = true,
                        };
                    }

                    int curMaxLvl = 30;
                    try
                    {
                        if (hero.maxLevel > 0) curMaxLvl = hero.maxLevel;
                    }
                    catch { }
                    report.PrimaryMetrics.Add(MetricChange.Create(
                        Loc.T("等级上限", "Max Level"),
                        MetricKind.Number,
                        curMaxLvl,
                        curMaxLvl + maxLvlGain));

                    float ehp0 = Math.Max(1f, projected.Current.maxHealth) * Math.Max(1f, 100f + projected.Current.armor) / 100f;
                    float ehp1 = Math.Max(1f, projected.Next.maxHealth) * Math.Max(1f, 100f + projected.Next.armor) / 100f;
                    if (Math.Abs(ehp1 - ehp0) > 0.5f)
                    {
                        report.PrimaryMetrics.Add(MetricChange.Create(Loc.T("有效生存 EHP", "Effective HP"), MetricKind.Stat, ehp0, ehp1));
                    }
                    if (projected.HasAnyStatChange) AppendProjectedStats(report, projected.Current, projected.Next);
                    return report.HasContent ? report : null;
                }

                case CorruptedChaosRewardType.EveryFourAttackBonus:
                {
                    int addStart = (prefab != null && prefab.startIndexBonus > 0) ? prefab.startIndexBonus : 1;
                    int curStart = Math.Max(0, Math.Min(3, hero.Status.bonusStats.everyFourAttackStartIndexFlat));
                    int nextStart = Math.Min(3, curStart + addStart);
                    if (nextStart <= curStart) return null;

                    float curCycle = 4f - curStart;
                    float nextCycle = 4f - nextStart;
                    float cadenceRatio = curCycle / nextCycle;

                    ImpactReport report = new ImpactReport
                    {
                        HeaderTitle = title,
                        Mode = isCalibrated ? PredictionMode.TelemetryCalibrated : PredictionMode.ColdStartModel,
                        IsUpgrade = true,
                    };

                    if (isCalibrated && epoch.Gems != null)
                    {
                        float epochSec = Math.Max(1f, epoch.ActiveCombatSeconds);
                        float fourthDps = 0f;
                        foreach (KeyValuePair<string, GemEpochStats> kv in epoch.Gems)
                        {
                            GemEpochStats gs = kv.Value;
                            if (gs == null || gs.CalibrationDirectProcTotal <= 0.001f) continue;
                            if (gs.GemTypeName == "Gem_E_Crimson" || gs.GemTypeName == "Gem_R_Shock" || gs.GemTypeName == "Gem_E_Fangs")
                            {
                                SlotEpochStats slotStats = null;
                                if (gs.Slot != SkillSlotIds.Unknown) epoch.Slots.TryGetValue(gs.Slot, out slotStats);
                                float pSec = slotStats != null ? slotStats.EffectiveSlotSeconds(epochSec) : epochSec;
                                fourthDps += gs.CalibrationDirectProcTotal / pSec;
                            }
                        }
                        if (fourthDps > 0.001f)
                        {
                            report.WholeBuildDpsPercent = (fourthDps * (cadenceRatio - 1f)) / epoch.CalibrationTotalBuildDps * 100f;
                        }
                    }

                    report.PrimaryMetrics.Add(MetricChange.Create(
                        Loc.T("四击周期", "4th-Hit Cadence"),
                        MetricKind.Percent,
                        1f,
                        cadenceRatio));
                    return report;
                }

                case CorruptedChaosRewardType.DodgeCooldown:
                {
                    float addHaste = (prefab != null && prefab.dodgeHaste > 0f) ? prefab.dodgeHaste : 20f;
                    float curHaste = activeBonus != null ? Math.Max(0f, activeBonus.currentDodgeHaste) : 0f;
                    float curMult = 1f / (1f + curHaste * 0.01f);
                    float nextMult = 1f / (1f + (curHaste + addHaste) * 0.01f);

                    ImpactReport report = new ImpactReport
                    {
                        HeaderTitle = title,
                        Mode = PredictionMode.ColdStartModel,
                        IsUpgrade = true,
                    };
                    SkillTrigger dodge = hero.Skill != null ? hero.Skill.GetSkill(HeroSkillLocation.Movement) : null;
                    float curCd = dodge != null ? GetSkillCooldownOnLevel(dodge, dodge.level) : 0f;
                    if (curCd > 0.05f)
                    {
                        float nextCd = curCd * (nextMult / curMult);
                        report.PrimaryMetrics.Add(MetricChange.Create(Loc.T("闪避冷却", "Dodge CD"), MetricKind.Cooldown, curCd, nextCd));
                    }
                    else
                    {
                        report.PrimaryMetrics.Add(MetricChange.Create(Loc.T("闪避冷却", "Dodge CD"), MetricKind.Percent, 1f, curMult / nextMult));
                    }
                    return report;
                }

                case CorruptedChaosRewardType.DodgeCharge:
                {
                    int addCharges = (prefab != null && prefab.dodgeCharge > 0) ? prefab.dodgeCharge : 1;
                    int curCharges = 1;
                    try
                    {
                        SkillTrigger dodge = hero.Skill != null ? hero.Skill.GetSkill(HeroSkillLocation.Movement) : null;
                        if (dodge != null && dodge.configs != null && dodge.configs.Length > 0 && dodge.configs[0] != null)
                        {
                            curCharges = Math.Max(1, dodge.configs[0].maxCharges + (activeBonus != null ? activeBonus.currentDodgeAddedCharges : 0));
                        }
                    }
                    catch { }
                    ImpactReport report = new ImpactReport
                    {
                        HeaderTitle = title,
                        Mode = PredictionMode.ColdStartModel,
                        IsUpgrade = true,
                    };
                    report.PrimaryMetrics.Add(MetricChange.Create(
                        Loc.T("闪避充能", "Dodge Charge"),
                        MetricKind.Number,
                        curCharges,
                        curCharges + addCharges));
                    return report;
                }

                case CorruptedChaosRewardType.AttackRange:
                {
                    float addRange = (prefab != null && prefab.attackRangeBonus > 0f) ? prefab.attackRangeBonus : 0.5f;
                    float curRange = 2f;
                    try
                    {
                        if (hero.Ability != null && hero.Ability.attackAbility != null
                            && hero.Ability.attackAbility.configs != null && hero.Ability.attackAbility.configs.Length > 0
                            && hero.Ability.attackAbility.configs[0] != null)
                        {
                            curRange = Math.Max(0.5f, hero.Ability.attackAbility.configs[0].castMethod.GetEffectiveRange(hero.Ability.attackAbility));
                        }
                    }
                    catch { }
                    ImpactReport report = new ImpactReport
                    {
                        HeaderTitle = title,
                        Mode = PredictionMode.ColdStartModel,
                        IsUpgrade = true,
                    };
                    report.PrimaryMetrics.Add(MetricChange.Create(
                        Loc.T("攻击距离", "Atk Range"),
                        MetricKind.Number,
                        curRange,
                        curRange + addRange));
                    return report;
                }

                case CorruptedChaosRewardType.DarkMaxStack:
                {
                    int addStack = (prefab != null && prefab.addedMaxDarkStack > 0) ? prefab.addedMaxDarkStack : 2;
                    int curStack = 3 + (activeBonus != null ? Math.Max(0, activeBonus.currentAddedDarkMaxStack) : 0);
                    ImpactReport report = new ImpactReport
                    {
                        HeaderTitle = title,
                        Mode = PredictionMode.ColdStartModel,
                        IsUpgrade = true,
                    };
                    report.PrimaryMetrics.Add(MetricChange.Create(
                        Loc.T("暗影上限", "Dark Max Stack"),
                        MetricKind.Number,
                        curStack,
                        curStack + addStack));
                    return report;
                }

                case CorruptedChaosRewardType.LightMaxStack:
                {
                    int addStack = (prefab != null && prefab.addedMaxLightStack > 0) ? prefab.addedMaxLightStack : 2;
                    int curStack = 3 + (activeBonus != null ? Math.Max(0, activeBonus.currentAddedLightMaxStack) : 0);
                    ImpactReport report = new ImpactReport
                    {
                        HeaderTitle = title,
                        Mode = PredictionMode.ColdStartModel,
                        IsUpgrade = true,
                    };
                    report.PrimaryMetrics.Add(MetricChange.Create(
                        Loc.T("光辉上限", "Light Max Stack"),
                        MetricKind.Number,
                        curStack,
                        curStack + addStack));
                    return report;
                }

                case CorruptedChaosRewardType.AddedEssenceSlot:
                {
                    int addSlot = (prefab != null && prefab.addedGemSlot > 0) ? prefab.addedGemSlot : 1;
                    int curTotalSlots = 0;
                    if (hero.Skill != null)
                    {
                        for (int i = 0; i < UpgradeSlots.Length; i++)
                        {
                            try { curTotalSlots += Math.Max(0, hero.Skill.GetMaxGemCount(UpgradeSlots[i])); }
                            catch { }
                        }
                    }
                    if (curTotalSlots <= 0) curTotalSlots = 4;
                    ImpactReport report = new ImpactReport
                    {
                        HeaderTitle = title,
                        Mode = PredictionMode.ColdStartModel,
                        IsUpgrade = true,
                    };
                    report.PrimaryMetrics.Add(MetricChange.Create(
                        Loc.T("精粹槽位", "Essence Slot"),
                        MetricKind.Number,
                        curTotalSlots,
                        curTotalSlots + addSlot));
                    return report;
                }
            }

            return null;
        }

        private static Se_Shrine_Chaos_StatBonus FindActiveChaosBonus(Hero hero)
        {
            if (hero == null || hero.Status == null || hero.Status.statusEffects == null) return null;
            List<StatusEffect> effects = hero.Status.statusEffects;
            for (int i = 0; i < effects.Count; i++)
            {
                Se_Shrine_Chaos_StatBonus se = effects[i] as Se_Shrine_Chaos_StatBonus;
                if (se != null && se.isActive) return se;
            }
            return null;
        }

        private ImpactReport FindBestFreeChaosUpgrade(DewPlayer player, bool isSkill, int delta)
        {
            Hero hero = player != null ? player.hero : null;
            if (hero == null || hero.Skill == null) return null;

            ImpactReport bestRep = null;
            string bestName = null;
            int bestSlot = SkillSlotIds.Unknown;
            float bestScore = float.NegativeInfinity;
            bool bestCalibrated = false;

            if (isSkill)
            {
                for (int i = 0; i < UpgradeSlots.Length; i++)
                {
                    try
                    {
                        SkillTrigger st = hero.Skill.GetSkill(UpgradeSlots[i]);
                        if (st == null || ActorCheck.IsNullOrInactive(st) || !st.isLevelUpEnabled) continue;
                        ImpactReport rep = PredictSkillUpgrade(player, st, st.level + delta, 0, 0, "Free");
                        if (rep == null || rep.IsUtilityChargeOnly) continue;
                        bool cal = rep.Mode == PredictionMode.TelemetryCalibrated;
                        float score = rep.WholeBuildDpsPercent.HasValue ? rep.WholeBuildDpsPercent.Value
                            : (rep.SlotOutputPercent.HasValue ? rep.SlotOutputPercent.Value : float.NegativeInfinity);
                        if (bestRep == null || (cal && !bestCalibrated) || (cal == bestCalibrated && score > bestScore))
                        {
                            bestRep = rep;
                            bestName = IdentityResolver.LocalizeSkill(st, st.currentConfigIndex);
                            bestSlot = (int)UpgradeSlots[i];
                            bestScore = score;
                            bestCalibrated = cal;
                        }
                    }
                    catch { }
                }
            }
            else if (hero.Skill.gems != null)
            {
                foreach (KeyValuePair<GemLocation, Gem> pair in hero.Skill.gems)
                {
                    try
                    {
                        Gem g = pair.Value;
                        if (g == null || ActorCheck.IsNullOrInactive(g)) continue;
                        ImpactReport rep = PredictGemUpgrade(player, g, g.quality + delta, 0, 0, "Free");
                        if (rep == null || rep.IsUtilityChargeOnly) continue;
                        bool cal = rep.Mode == PredictionMode.TelemetryCalibrated;
                        float score = rep.WholeBuildDpsPercent.HasValue ? rep.WholeBuildDpsPercent.Value
                            : (rep.SlotOutputPercent.HasValue ? rep.SlotOutputPercent.Value : float.NegativeInfinity);
                        if (bestRep == null || (cal && !bestCalibrated) || (cal == bestCalibrated && score > bestScore))
                        {
                            bestRep = rep;
                            bestName = IdentityResolver.LocalizeGem(g);
                            bestSlot = (int)pair.Key.skill;
                            bestScore = score;
                            bestCalibrated = cal;
                        }
                    }
                    catch { }
                }
            }

            if (bestRep == null) return null;
            ImpactReport summary = new ImpactReport();
            summary.HeaderTitle = Loc.T("混沌收益预估", "Chaos Impact");
            summary.Mode = bestRep.Mode;
            summary.SampleCount = bestRep.SampleCount;
            summary.WholeBuildDpsPercent = bestRep.WholeBuildDpsPercent;
            summary.SlotOutputPercent = bestRep.SlotOutputPercent;
            summary.Notes.Add(string.Format(
                Loc.T("最佳目标：[{0}] {1}", "Best target: [{0}] {1}"),
                SkillSlotIds.Label(bestSlot),
                bestName ?? string.Empty));
            return summary;
        }

        internal static float GetEffectiveColdCycleSeconds(SkillTrigger skill, float rawCooldown)
        {
            if (skill != null && skill.type == SkillType.Ultimate)
            {
                // Ultimate cooldownTime is 70-150 charge points (NOT seconds); approximate ~15-30s real charge cycle.
                return rawCooldown > 0.05f ? Math.Max(5f, rawCooldown * 0.20f) : 15f;
            }
            return rawCooldown > 0.05f ? rawCooldown : 1f;
        }

        internal static Dictionary<int, float> ComputeColdSlotWeights(Hero hero, FinalStats stats)
        {
            Dictionary<int, float> map = new Dictionary<int, float>();
            if (hero == null || hero.Skill == null) return map;
            float bonusHp = NativeStatProjector.GetEffectiveBonusHealth(hero.Status, stats);
            for (int i = 0; i < UpgradeSlots.Length; i++)
            {
                try
                {
                    SkillTrigger st = hero.Skill.GetSkill(UpgradeSlots[i]);
                    if (st == null || ActorCheck.IsNullOrInactive(st)) continue;
                    float cd = GetSkillCooldownOnLevel(st, Math.Max(1, st.level));
                    float dps = EstimateSkillColdCycleDps(st, stats, bonusHp, cd);
                    if (dps > 0.001f) map[(int)UpgradeSlots[i]] = dps;
                }
                catch { }
            }
            return map;
        }

        internal static float EstimateColdBuildDps(Hero hero, FinalStats stats)
        {
            float sum = 0f;
            if (hero != null)
            {
                Dictionary<int, float> slots = ComputeColdSlotWeights(hero, stats);
                foreach (KeyValuePair<int, float> kv in slots) sum += kv.Value;
            }
            sum += stats.attackDamage
                * ColdStartSolver.BasicAttackCritMultiplier(stats.critChance, stats.critAmp)
                * Math.Max(0.1f, stats.attackSpeedMultiplier);
            return sum;
        }

        internal static ImpactReport BuildColdStartGlobalStatReport(Hero hero, ProjectedStats projected, string title)
        {
            if (hero == null || !projected.HasAnyStatChange) return null;

            float baseCycleSum = 0f;
            float nextCycleSum = 0f;
            float curBonusHp = EmpiricalImpactSolver.ResolveProjectedBonusHp(projected, true);
            float nextBonusHp = EmpiricalImpactSolver.ResolveProjectedBonusHp(projected, false);
            float curHasteCd = AbilityTrigger.GetCooldownTimeMultiplierByAbilityHaste(projected.Current.abilityHaste);
            float nextHasteCd = AbilityTrigger.GetCooldownTimeMultiplierByAbilityHaste(projected.Next.abilityHaste);
            float hasteRatio = nextHasteCd > 0.0001f ? (curHasteCd / nextHasteCd) : 1f;

            if (hero.Skill != null)
            {
                for (int i = 0; i < UpgradeSlots.Length; i++)
                {
                    try
                    {
                        SkillTrigger st = hero.Skill.GetSkill(UpgradeSlots[i]);
                        if (st == null || ActorCheck.IsNullOrInactive(st)) continue;
                        int lvl = Math.Max(1, st.level);
                        List<EvaluatedDescExpr> exprs = NativeExpressionEvaluator.ReadSkillExpressions(
                            st, lvl, projected.Current, curBonusHp, lvl, projected.Next, nextBonusHp);
                        float cSum, nSum;
                        int cnt;
                        if (!ColdStartSolver.TryAggregateDirectDamage(exprs, out cSum, out nSum, out cnt) || cSum <= 0.001f) continue;
                        float cd = GetSkillCooldownOnLevel(st, lvl);
                        float effCd = GetEffectiveColdCycleSeconds(st, cd);
                        bool canCdr = GetSkillCanReceiveCdr(st);
                        float critAsMult = EmpiricalImpactSolver.ComputeSkillCritAsMultiplierRatio(
                            st.GetType().Name, lvl, projected.Current, projected.Next, curBonusHp, nextBonusHp);
                        baseCycleSum += cSum / effCd;
                        nextCycleSum += (nSum * critAsMult / effCd) * (canCdr ? hasteRatio : 1f);
                    }
                    catch { }
                }
            }

            // Include basic attack theoretical DPS (AD * crit * atkSpd)
            float ba0 = projected.Current.attackDamage
                * ColdStartSolver.BasicAttackCritMultiplier(projected.Current.critChance, projected.Current.critAmp)
                * Math.Max(0.1f, projected.Current.attackSpeedMultiplier);
            float ba1 = projected.Next.attackDamage
                * ColdStartSolver.BasicAttackCritMultiplier(projected.Next.critChance, projected.Next.critAmp)
                * Math.Max(0.1f, projected.Next.attackSpeedMultiplier);
            baseCycleSum += ba0;
            nextCycleSum += ba1;

            if (baseCycleSum <= 0.001f) return null;

            ImpactReport r = new ImpactReport();
            r.HeaderTitle = title;
            r.Mode = PredictionMode.ColdStartModel;
            r.IsUpgrade = true;
            r.WholeBuildDpsPercent = (nextCycleSum / baseCycleSum - 1f) * 100f;
            return r;
        }

        public void AttachBuildRank(
            DewPlayer player,
            int instanceId,
            bool isSkill,
            ImpactReport report,
            int skillDelta,
            int gemQualityStep,
            string sortMode = AdvisorSortModes.BuildDps)
        {
            if (player == null || report == null) return;
            try
            {
                int step = gemQualityStep > 0 ? gemQualityStep : GetDefaultGemUpgradeStep(50);
                List<UpgradeRecommendation> ranked = RankBuildUpgrades(player, Math.Max(1, skillDelta), Math.Max(10, step), sortMode);
                if (ranked == null || ranked.Count < 2) return;
                for (int i = 0; i < ranked.Count; i++)
                {
                    if (ranked[i].IsSkill == isSkill && ranked[i].InstanceId == instanceId)
                    {
                        report.BuildRank = i + 1;
                        report.BuildRankTotal = ranked.Count;
                        return;
                    }
                }
            }
            catch
            {
            }
        }

        public static int GetDefaultGemUpgradeStep(int configFallback)
        {
            try
            {
                GameManager gm = GameManager.softInstance;
                if (gm != null)
                {
                    int nativeStep = gm.GetGemUpgradeAddedQuality();
                    if (nativeStep > 0) return nativeStep;
                }
            }
            catch { }
            return configFallback > 0 ? configFallback : 50;
        }

        /// <summary>
        /// Computes exact cumulative Dream Dust cost across multiple native Well clicks from fromQuality to toQuality.
        /// (Native Well adds gm.ges.gemAddedQualityOnUpgrade = +50% per click, so +100% costs cost(q) + cost(q+50).)
        /// </summary>
        public static int ComputeMultiStepGemDustCost(GameManager gm, int fromQuality, int toQuality)
        {
            if (gm == null || toQuality <= fromQuality) return 0;
            int nativeStep = 50;
            try
            {
                if (gm.ges != null && gm.ges.gemAddedQualityOnUpgrade > 0)
                {
                    nativeStep = gm.ges.gemAddedQualityOnUpgrade;
                }
                else
                {
                    int s = gm.GetGemUpgradeAddedQuality();
                    if (s > 0) nativeStep = s;
                }
            }
            catch
            {
            }

            int total = 0;
            int q = Math.Max(1, fromQuality);
            int guard = 0;
            while (q < toQuality && guard++ < 64)
            {
                int stepCost;
                try { stepCost = gm.GetGemUpgradeDreamDustCost(q); }
                catch { break; }
                if (stepCost <= 0) break;
                total += stepCost;
                q += nativeStep;
            }
            return total;
        }

        /// <summary>
        /// Computes exact cumulative Dream Dust cost across multiple skill level-ups from fromLevel to toLevel.
        /// </summary>
        public static int ComputeMultiStepSkillDustCost(GameManager gm, int fromLevel, int toLevel)
        {
            if (gm == null || toLevel <= fromLevel) return 0;
            int total = 0;
            int lvl = Math.Max(1, fromLevel);
            int guard = 0;
            while (lvl < toLevel && guard++ < 64)
            {
                int stepCost;
                try { stepCost = gm.GetSkillUpgradeDreamDustCost(lvl); }
                catch { break; }
                if (stepCost <= 0) break;
                total += stepCost;
                lvl++;
            }
            return total;
        }

        internal static bool GetSkillCanReceiveCdr(SkillTrigger skill)
        {
            if (skill == null || skill.configs == null || skill.configs.Length == 0) return false;
            int idx = skill.currentConfigIndex;
            if (idx < 0 || idx >= skill.configs.Length) idx = 0;
            return skill.configs[idx] != null && skill.configs[idx].canReceiveCooldownReduction;
        }

        /// <summary>
        /// Multi-config safe cooldown computation (native SkillTrigger.GetCooldownTimeOnLevel hardcodes configs[0]).
        /// </summary>
        internal static float GetSkillCooldownOnLevel(SkillTrigger skill, int level)
        {
            if (skill == null) return 0f;
            try
            {
                if (skill.configs == null || skill.configs.Length == 0)
                {
                    return skill.GetCooldownTimeOnLevel(level);
                }

                int idx = skill.currentConfigIndex;
                if (idx <= 0 || idx >= skill.configs.Length)
                {
                    return skill.GetCooldownTimeOnLevel(level);
                }

                TriggerConfig cfg = skill.configs[idx];
                if (cfg == null) return skill.GetCooldownTimeOnLevel(level);
                if (!cfg.canReceiveCooldownReduction)
                {
                    return Mathf.Max(0f, skill.GetMaxCooldownTime(idx, false));
                }

                Hero h = (skill.netIdentity != null && skill.owner != null)
                    ? skill.owner
                    : (DewPlayer.local != null ? DewPlayer.local.hero : null);
                float hasteMult = (h != null && h.Status != null)
                    ? AbilityTrigger.GetCooldownTimeMultiplierByAbilityHaste(h.Status.abilityHaste)
                    : 1f;
                float floor = 0f;
                GameManager gm = GameManager.softInstance;
                if (gm != null && gm.ges != null)
                {
                    floor = gm.ges.cooldownFloorRatioBySkillUpgrade;
                }
                float lvlMult = floor + (1f - floor) / (1f + skill.skillHastePerLevel * Math.Max(0, level - 1) * 0.01f);
                float raw = (cfg.cooldownTime + skill.sbCooldownOffset) * hasteMult * lvlMult * skill.sbCooldownMultiplier;
                float grantMult = skill.Network_skillHasteGrantedByLevelMultiplier;
                if (grantMult > 0.0001f) raw /= grantMult;
                return Mathf.Max(0f, raw);
            }
            catch
            {
                try { return skill.GetCooldownTimeOnLevel(level); } catch { return 0f; }
            }
        }

        internal static void CollectSlotTimings(
            Hero hero,
            out Dictionary<int, float> slotCurCds,
            out Dictionary<int, AbilityTimingConstraints> slotTimings)
        {
            slotCurCds = new Dictionary<int, float>();
            slotTimings = new Dictionary<int, AbilityTimingConstraints>();
            if (hero == null || hero.Skill == null) return;
            for (int i = 0; i < UpgradeSlots.Length; i++)
            {
                try
                {
                    SkillTrigger st = hero.Skill.GetSkill(UpgradeSlots[i]);
                    if (st == null || ActorCheck.IsNullOrInactive(st)) continue;
                    int slotId = (int)UpgradeSlots[i];
                    slotCurCds[slotId] = GetSkillCooldownOnLevel(st, st.level);
                    slotTimings[slotId] = AbilityTimingConstraints.FromSkill(st);
                }
                catch
                {
                }
            }
        }

        internal static void AppendProjectedStats(ImpactReport r, FinalStats a, FinalStats b)
        {
            if (r == null) return;
            if (Math.Abs(b.attackDamage - a.attackDamage) > 0.05f)
                r.StatChanges.Add(MetricChange.Create(Loc.T("攻击力", "AD"), MetricKind.Stat, a.attackDamage, b.attackDamage));
            if (Math.Abs(b.abilityPower - a.abilityPower) > 0.05f)
                r.StatChanges.Add(MetricChange.Create(Loc.T("法术强度", "AP"), MetricKind.Stat, a.abilityPower, b.abilityPower));
            if (Math.Abs(b.maxHealth - a.maxHealth) > 0.5f)
                r.StatChanges.Add(MetricChange.Create(Loc.T("最大生命", "Max HP"), MetricKind.Stat, a.maxHealth, b.maxHealth));
            if (Math.Abs(b.critChance - a.critChance) > 0.001f)
                r.StatChanges.Add(MetricChange.Create(Loc.T("暴击率", "Crit"), MetricKind.Percent, a.critChance, b.critChance));
            if (Math.Abs(b.critAmp - a.critAmp) > 0.001f)
                r.StatChanges.Add(MetricChange.Create(Loc.T("暴击增幅", "Crit Amp"), MetricKind.Percent, a.critAmp, b.critAmp));
            if (Math.Abs(b.abilityHaste - a.abilityHaste) > 0.1f)
                r.StatChanges.Add(MetricChange.Create(Loc.T("急速", "Haste"), MetricKind.Stat, a.abilityHaste, b.abilityHaste));
            if (Math.Abs(b.attackSpeedMultiplier - a.attackSpeedMultiplier) > 0.002f)
                r.StatChanges.Add(MetricChange.Create(Loc.T("攻速", "Atk Spd"), MetricKind.Percent, a.attackSpeedMultiplier, b.attackSpeedMultiplier));
            if (Math.Abs(b.movementSpeedMultiplier - a.movementSpeedMultiplier) > 0.002f)
                r.StatChanges.Add(MetricChange.Create(Loc.T("移速", "Move Spd"), MetricKind.Percent, a.movementSpeedMultiplier, b.movementSpeedMultiplier));
            if (Math.Abs(b.armor - a.armor) > 0.25f)
                r.StatChanges.Add(MetricChange.Create(Loc.T("护甲", "Armor"), MetricKind.Stat, a.armor, b.armor));
            if (Math.Abs(b.fireEffectAmp - a.fireEffectAmp) > 0.001f)
                r.StatChanges.Add(MetricChange.Create(Loc.T("火焰增幅", "Fire Amp"), MetricKind.Percent, a.fireEffectAmp, b.fireEffectAmp));
            if (Math.Abs(b.coldEffectAmp - a.coldEffectAmp) > 0.001f)
                r.StatChanges.Add(MetricChange.Create(Loc.T("寒冷增幅", "Cold Amp"), MetricKind.Percent, a.coldEffectAmp, b.coldEffectAmp));
            if (Math.Abs(b.darkEffectAmp - a.darkEffectAmp) > 0.001f)
                r.StatChanges.Add(MetricChange.Create(Loc.T("暗影增幅", "Dark Amp"), MetricKind.Percent, a.darkEffectAmp, b.darkEffectAmp));
            if (Math.Abs(b.lightEffectAmp - a.lightEffectAmp) > 0.001f)
                r.StatChanges.Add(MetricChange.Create(Loc.T("光辉增幅", "Light Amp"), MetricKind.Percent, a.lightEffectAmp, b.lightEffectAmp));
        }

        private static float EstimateSkillColdCycleDps(SkillTrigger skill, FinalStats stats, float bonusHp, float cooldown)
        {
            if (skill == null) return 0f;
            int lvl = Math.Max(1, skill.level);
            List<EvaluatedDescExpr> exprs = NativeExpressionEvaluator.ReadSkillExpressions(skill, lvl, stats, bonusHp, lvl, stats, bonusHp);
            float cSum, nSum;
            int cnt;
            if (!ColdStartSolver.TryAggregateDirectDamage(exprs, out cSum, out nSum, out cnt) || cSum <= 0.001f)
            {
                return 0f;
            }
            float effCd = GetEffectiveColdCycleSeconds(skill, cooldown);
            return cSum / effCd;
        }

        private static void ResolveUpgradeCost(
            bool isSkill,
            SkillTrigger skill,
            Gem gem,
            int curVal,
            int nextVal,
            int knownDustCost,
            int knownGoldCost,
            string costCurrency,
            out int dustCost,
            out int goldCost,
            out string currency)
        {
            if (string.Equals(costCurrency, "Free", StringComparison.Ordinal))
            {
                dustCost = 0;
                goldCost = 0;
                currency = "Free";
                return;
            }
            if (string.Equals(costCurrency, "Gold", StringComparison.Ordinal))
            {
                dustCost = 0;
                goldCost = Math.Max(0, knownGoldCost);
                currency = goldCost > 0 ? "Gold" : "Free";
                return;
            }
            if (string.Equals(costCurrency, "Dust", StringComparison.Ordinal))
            {
                dustCost = knownDustCost >= 0
                    ? knownDustCost
                    : (isSkill ? TryGetSkillDustCost(skill, curVal, nextVal) : TryGetGemDustCost(gem, curVal, nextVal));
                goldCost = 0;
                currency = dustCost > 0 ? "Dust" : "Free";
                return;
            }
            if (costCurrency != null && costCurrency.Length == 0)
            {
                dustCost = 0;
                goldCost = 0;
                currency = string.Empty;
                return;
            }

            if (knownGoldCost > 0 && knownDustCost <= 0)
            {
                dustCost = 0;
                goldCost = knownGoldCost;
                currency = "Gold";
                return;
            }
            if (knownDustCost == 0 && knownGoldCost <= 0)
            {
                dustCost = 0;
                goldCost = 0;
                currency = "Free";
                return;
            }

            dustCost = knownDustCost >= 0
                ? knownDustCost
                : (isSkill ? TryGetSkillDustCost(skill, curVal, nextVal) : TryGetGemDustCost(gem, curVal, nextVal));
            goldCost = 0;
            currency = dustCost > 0 ? "Dust" : string.Empty;
        }

        private static int TryGetSkillDustCost(SkillTrigger skill, int fromLevel, int toLevel)
        {
            try
            {
                GameManager gm = GameManager.softInstance;
                if (gm != null)
                {
                    if (fromLevel > 0 && toLevel > fromLevel + 1)
                    {
                        return ComputeMultiStepSkillDustCost(gm, fromLevel, toLevel);
                    }
                    if (skill != null && (fromLevel <= 0 || fromLevel == skill.level)) return gm.GetSkillUpgradeDreamDustCost(skill);
                    if (fromLevel > 0) return gm.GetSkillUpgradeDreamDustCost(fromLevel);
                }
            }
            catch { }
            return 0;
        }

        private static int TryGetGemDustCost(Gem gem, int fromQuality, int toQuality)
        {
            try
            {
                GameManager gm = GameManager.softInstance;
                if (gm != null)
                {
                    int nativeStep = GetDefaultGemUpgradeStep(50);
                    if (fromQuality > 0 && toQuality > fromQuality + nativeStep)
                    {
                        return ComputeMultiStepGemDustCost(gm, fromQuality, toQuality);
                    }
                    if (gem != null && (fromQuality <= 0 || fromQuality == gem.quality)) return gm.GetGemUpgradeDreamDustCost(gem);
                    if (fromQuality > 0) return gm.GetGemUpgradeDreamDustCost(fromQuality);
                }
            }
            catch { }
            return 0;
        }

        private static int TryGetSkillDustCostRange(int fromLevel, int toLevel)
        {
            try
            {
                GameManager gm = GameManager.softInstance;
                if (gm != null && fromLevel > 0 && toLevel > fromLevel)
                {
                    return ComputeMultiStepSkillDustCost(gm, fromLevel, toLevel);
                }
            }
            catch { }
            return 0;
        }

        private static int TryGetGemDustCostRange(int fromQuality, int toQuality)
        {
            try
            {
                GameManager gm = GameManager.softInstance;
                if (gm != null && fromQuality > 0 && toQuality > fromQuality)
                {
                    return ComputeMultiStepGemDustCost(gm, fromQuality, toQuality);
                }
            }
            catch { }
            return 0;
        }

        private static void AttachCostAndRoi(ImpactReport report, int dustCost, int goldCost, string currency)
        {
            if (report == null) return;
            report.CostCurrency = currency ?? string.Empty;
            report.DreamDustCost = Math.Max(0, dustCost);
            report.GoldCost = Math.Max(0, goldCost);
            report.DustRoiPercentPer100 = null;
            report.GoldRoiPercentPer100 = null;

            if (!report.WholeBuildDpsPercent.HasValue) return;

            if (string.Equals(report.CostCurrency, "Gold", StringComparison.Ordinal) && report.GoldCost > 0)
            {
                report.GoldRoiPercentPer100 = report.WholeBuildDpsPercent.Value / (report.GoldCost / 100f);
            }
            else if (report.DreamDustCost > 0 && !string.Equals(report.CostCurrency, "Free", StringComparison.Ordinal))
            {
                report.DustRoiPercentPer100 = report.WholeBuildDpsPercent.Value / (report.DreamDustCost / 100f);
            }
        }

        private static int ComputeRuntimeValuesHash(PlayerEpochSnapshot epoch)
        {
            if (epoch == null || epoch.ServerRuntimeValues == null || epoch.ServerRuntimeValues.Count == 0) return 0;
            unchecked
            {
                int acc = 17;
                foreach (KeyValuePair<string, float> kv in epoch.ServerRuntimeValues)
                {
                    int kh = kv.Key != null ? kv.Key.GetHashCode() : 0;
                    int vh = Mathf.RoundToInt(kv.Value * 100f);
                    // Order-independent combine so dictionary iteration order never invalidates cache.
                    acc ^= (kh * 397) ^ vh;
                }
                return acc;
            }
        }

        private static string ComputeHeroStatAndRuntimeSignature(Hero hero, DewPlayer player, PlayerEpochSnapshot epoch)
        {
            int ad = 0, ap = 0, hp = 0, crit = 0, haste = 0;
            int atkSpd = 0, critAmp = 0, moveSpd = 0, armor = 0, fireAmp = 0, darkAmp = 0, lightAmp = 0;
            if (hero != null && hero.Status != null)
            {
                FinalStats st = hero.Status.finalStats;
                ad = Mathf.RoundToInt(st.attackDamage);
                ap = Mathf.RoundToInt(st.abilityPower);
                hp = Mathf.RoundToInt(st.maxHealth);
                crit = Mathf.RoundToInt(st.critChance * 100f);
                haste = Mathf.RoundToInt(st.abilityHaste);
                atkSpd = Mathf.RoundToInt(st.attackSpeedMultiplier * 100f);
                critAmp = Mathf.RoundToInt(st.critAmp * 100f);
                moveSpd = Mathf.RoundToInt(st.movementSpeedMultiplier * 100f);
                armor = Mathf.RoundToInt(st.armor * 10f);
                fireAmp = Mathf.RoundToInt(st.fireEffectAmp * 100f);
                darkAmp = Mathf.RoundToInt(st.darkEffectAmp * 100f);
                lightAmp = Mathf.RoundToInt(st.lightEffectAmp * 100f);
            }
            int gold = 0;
            try
            {
                DewPlayer owner = player != null ? player : (hero != null ? hero.owner : null);
                if (owner != null) gold = owner.gold;
            }
            catch { }

            int rtHash = ComputeRuntimeValuesHash(epoch);
            return ad + ":" + ap + ":" + hp + ":" + crit + ":" + haste + ":" + atkSpd + ":" + critAmp + ":" + moveSpd + ":" + armor + ":" + fireAmp + ":" + darkAmp + ":" + lightAmp + ":" + gold + ":" + rtHash;
        }

        private static string BuildCacheKey(
            string kind,
            int id,
            int a,
            int b,
            string currency,
            int dustCost,
            int goldCost,
            PlayerEpochSnapshot epoch,
            Hero hero,
            DewPlayer player)
        {
            int epochVer = epoch == null ? -1 : epoch.EpochVersion;
            return kind + ":" + id + ":" + a + ":" + b + ":" + (currency ?? string.Empty) + ":" + dustCost + ":" + goldCost + ":" + epochVer
                + ":" + ComputeHeroStatAndRuntimeSignature(hero, player, epoch) + ":" + Loc.CurrentLanguage();
        }

        private static string BuildRankCacheKey(
            string pk,
            int epVer,
            int skillDelta,
            int gemQualityDelta,
            string sortMode,
            Hero hero,
            DewPlayer player,
            PlayerEpochSnapshot epoch)
        {
            StringBuilder sb = new StringBuilder(256);
            sb.Append(pk).Append(':').Append(epVer).Append(':').Append(skillDelta).Append(':').Append(gemQualityDelta)
                .Append(':').Append(sortMode).Append(':').Append(Loc.CurrentLanguage())
                .Append('|').Append(ComputeHeroStatAndRuntimeSignature(hero, player, epoch)).Append('|');

            if (hero != null && hero.Skill != null)
            {
                for (int i = 0; i < UpgradeSlots.Length; i++)
                {
                    try
                    {
                        SkillTrigger st = hero.Skill.GetSkill(UpgradeSlots[i]);
                        if (st != null && !ActorCheck.IsNullOrInactive(st))
                        {
                            sb.Append((int)UpgradeSlots[i]).Append('=').Append(st.GetInstanceID()).Append('@').Append(st.level).Append(':').Append(st.currentConfigIndex).Append(';');
                        }
                    }
                    catch { }
                }
                if (hero.Skill.gems != null)
                {
                    foreach (KeyValuePair<GemLocation, Gem> pair in hero.Skill.gems)
                    {
                        try
                        {
                            Gem g = pair.Value;
                            if (g != null && !ActorCheck.IsNullOrInactive(g))
                            {
                                sb.Append('g').Append((int)pair.Key.skill).Append('.').Append(pair.Key.index).Append('=').Append(g.GetInstanceID()).Append('@').Append(g.quality).Append(';');
                            }
                        }
                        catch { }
                    }
                }
            }
            return sb.ToString();
        }

        private ImpactReport TryGetCache(string key)
        {
            CacheEntry entry;
            if (_cache.TryGetValue(key, out entry))
            {
                if (Time.unscaledTime <= entry.Expiry)
                {
                    _cacheOrder.Remove(key);
                    _cacheOrder.Add(key);
                    return entry.Report;
                }
                _cache.Remove(key);
                _cacheOrder.Remove(key);
            }
            return null;
        }

        private void StoreCache(string key, ImpactReport report)
        {
            if (_cache.ContainsKey(key))
            {
                _cacheOrder.Remove(key);
            }
            else if (_cacheOrder.Count >= MaxCacheEntries)
            {
                string oldest = _cacheOrder[0];
                _cacheOrder.RemoveAt(0);
                _cache.Remove(oldest);
            }
            _cache[key] = new CacheEntry { Expiry = Time.unscaledTime + CacheSeconds, Report = report };
            _cacheOrder.Add(key);
        }
    }
}
