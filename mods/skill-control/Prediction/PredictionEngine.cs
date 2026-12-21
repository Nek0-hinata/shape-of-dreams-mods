using System;
using System.Collections.Generic;
using UnityEngine;

namespace ShapeOfDreamsSkillControl
{
    internal sealed class PredictionEngine
    {
        private const float CacheSeconds = 0.25f;
        private const float RankCacheSeconds = 0.50f;
        private const int MaxCacheEntries = 32;

        private sealed class CacheEntry
        {
            public float Expiry;
            public ImpactReport Report;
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
            if (skill == null) return null;
            int curLevel;
            try { curLevel = skill.level; } catch { return null; }
            if (nextLevel <= curLevel) return null;

            Hero hero = skill.owner != null ? skill.owner : (player != null ? player.hero : null);
            string pk = player != null ? IdentityResolver.PlayerKey(player) : string.Empty;
            PlayerEpochSnapshot epoch = _ledger.Epochs.GetSnapshot(pk);

            int dustCost = knownCost >= 0 ? knownCost : TryGetSkillDustCost(skill);
            string cacheKey = BuildCacheKey("sk", skill.GetInstanceID(), curLevel, nextLevel, dustCost, epoch == null ? -1 : epoch.EpochVersion, hero);
            ImpactReport cached = TryGetCache(cacheKey);
            if (cached != null) return cached;

            ImpactReport report = null;
            try
            {
                float curCd = skill.GetCooldownTimeOnLevel(curLevel);
                float nextCd = skill.GetCooldownTimeOnLevel(nextLevel);
                bool canCdr = GetSkillCanReceiveCdr(skill);
                FinalStats curStats = hero != null && hero.Status != null ? hero.Status.finalStats : default(FinalStats);

                float fallbackRatio = 0f;
                List<EvaluatedDescExpr> exprs = NativeExpressionEvaluator.ReadSkillExpressions(skill, curLevel, curStats, nextLevel, curStats);
                float cSum, nSum;
                int cnt;
                if (ColdStartSolver.TryAggregateDirectDamage(exprs, out cSum, out nSum, out cnt) && cSum > 0.0001f)
                {
                    fallbackRatio = nSum / cSum;
                }

                int slot = (int)skill.skillType;
                report = EmpiricalImpactSolver.SolveSkillUpgradeWithStats(
                    epoch, slot, curLevel, nextLevel, curStats, curCd, nextCd, canCdr, fallbackRatio,
                    Loc.T("升级收益", "Upgrade Impact"));

                if (report == null)
                {
                    report = ColdStartSolver.SolveSkillUpgrade(hero, skill, curLevel, nextLevel, curCd, nextCd, curStats);
                }

                if (report != null) AttachCostAndRoi(report, dustCost);
            }
            catch
            {
                report = null;
            }

            if (report != null) StoreCache(cacheKey, report);
            return report;
        }

        public ImpactReport PredictGemUpgrade(DewPlayer player, Gem gem, int nextQuality, int knownCost = -1)
        {
            if (gem == null) return null;
            int curQ;
            try { curQ = gem.quality; } catch { return null; }
            if (nextQuality <= curQ) return null;

            Hero hero = gem.owner != null ? gem.owner : (player != null ? player.hero : null);
            string pk = player != null ? IdentityResolver.PlayerKey(player) : string.Empty;
            PlayerEpochSnapshot epoch = _ledger.Epochs.GetSnapshot(pk);

            int dustCost = knownCost >= 0 ? knownCost : TryGetGemDustCost(gem);
            string cacheKey = BuildCacheKey("gm", gem.GetInstanceID(), curQ, nextQuality, dustCost, epoch == null ? -1 : epoch.EpochVersion, hero);
            ImpactReport cached = TryGetCache(cacheKey);
            if (cached != null) return cached;

            ImpactReport report = null;
            try
            {
                BonusStats delta = NativeStatProjector.ComputeGemStatDelta(gem, hero, curQ, nextQuality, epoch);
                ProjectedStats projected = NativeStatProjector.Project(hero, delta);
                SkillTrigger skill = gem.skill;
                int boundSlot = skill != null ? (int)skill.skillType : SkillSlotIds.Unknown;
                bool canCdr = GetSkillCanReceiveCdr(skill);

                float curHasteCd = AbilityTrigger.GetCooldownTimeMultiplierByAbilityHaste(projected.Current.abilityHaste);
                float nextHasteCd = AbilityTrigger.GetCooldownTimeMultiplierByAbilityHaste(projected.Next.abilityHaste);

                GemUpgradeProfile prof = GemCatalogAnalyzer.Analyze(gem, curQ, nextQuality, projected.Current, projected.Next, epoch);

                report = EmpiricalImpactSolver.SolveGemUpgradeCore(
                    epoch,
                    gem.GetType().Name,
                    boundSlot,
                    projected,
                    projected.HasAnyStatChange,
                    curHasteCd,
                    nextHasteCd,
                    prof.OldCdFactor,
                    prof.NewCdFactor,
                    canCdr,
                    prof.CurModValue,
                    prof.NextModValue,
                    prof.IsReductionMod,
                    prof.CurFlatBonus,
                    prof.NextFlatBonus,
                    prof.CurProcValue,
                    prof.NextProcValue,
                    prof.CurHealValue,
                    prof.NextHealValue,
                    prof.CurShieldValue,
                    prof.NextShieldValue,
                    Loc.T("精粹升级收益", "Essence Upgrade Impact"));

                if (report != null && projected.HasAnyStatChange)
                {
                    AddProjectedStats(report, projected.Current, projected.Next);
                }

                if (report == null)
                {
                    report = ColdStartSolver.SolveGemUpgrade(hero, gem, curQ, nextQuality, projected, epoch);
                }

                if (report != null) AttachCostAndRoi(report, dustCost);
            }
            catch
            {
                report = null;
            }

            if (report != null) StoreCache(cacheKey, report);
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
            float share = s.TotalDamage / epoch.TotalBuildDamage * 100f;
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
            int slot = gem.skill != null ? (int)gem.skill.skillType : SkillSlotIds.Unknown;
            GemEpochStats gs = epoch.FindGem(gem.GetType().Name, slot);
            if (gs == null || (gs.AffectedHits == 0 && gs.ProcHits == 0 && gs.EffectiveHealing <= 0.01f && gs.ShieldGranted <= 0.01f)) return null;

            ImpactReport r = new ImpactReport();
            r.HeaderTitle = Loc.T("精粹当前实测", "Live Essence Results");
            r.Mode = PredictionMode.TelemetryCalibrated;
            r.SampleCount = Math.Max(gs.AffectedHits, gs.ProcHits);
            r.IsUpgrade = false;
            if (gs.AffectedHits > 0)
                r.PrimaryMetrics.Add(MetricChange.Create(Loc.T("实测均倍率", "Observed mean mult"), MetricKind.Number, gs.GeometricMeanMultiplier, gs.GeometricMeanMultiplier));
            if ((gs.DirectProcDamage + gs.DirectProcChainDamage) > 0.01f)
                r.PrimaryMetrics.Add(MetricChange.Create(Loc.T("直接触发伤害", "Direct proc damage"), MetricKind.Damage, gs.DirectProcDamage + gs.DirectProcChainDamage, gs.DirectProcDamage + gs.DirectProcChainDamage));
            if (gs.EffectiveHealing > 0.01f)
                r.PrimaryMetrics.Add(MetricChange.Create(Loc.T("有效治疗", "Effective heal"), MetricKind.Heal, gs.EffectiveHealing, gs.EffectiveHealing));
            if (gs.ShieldGranted > 0.01f)
                r.PrimaryMetrics.Add(MetricChange.Create(Loc.T("授予护盾", "Shields granted"), MetricKind.Shield, gs.ShieldGranted, gs.ShieldGranted));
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

        public GroundGemAdvice EvaluateGroundGem(DewPlayer player, Gem gem)
        {
            Hero hero = player != null ? player.hero : null;
            if (hero == null || gem == null) return null;
            string pk = IdentityResolver.PlayerKey(player);
            PlayerEpochSnapshot epoch = _ledger.Epochs.GetSnapshot(pk);
            return SocketOptimizer.EvaluateGroundGem(hero, gem, epoch);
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
            string rankKey = pk + ":" + epVer + ":" + skillDelta + ":" + gemQualityDelta + ":" + sortMode + ":" + Loc.CurrentLanguage();
            if (_rankCacheList != null && Time.unscaledTime <= _rankCacheExpiry && _rankCacheKey == rankKey)
            {
                return _rankCacheList;
            }

            List<UpgradeRecommendation> list = new List<UpgradeRecommendation>();
            HeroSkillLocation[] slots =
            {
                HeroSkillLocation.Q,
                HeroSkillLocation.W,
                HeroSkillLocation.E,
                HeroSkillLocation.R,
                HeroSkillLocation.Identity,
                HeroSkillLocation.Movement,
            };
            for (int i = 0; i < slots.Length; i++)
            {
                try
                {
                    SkillTrigger skill = hero.Skill.GetSkill(slots[i]);
                    if (skill == null || ActorCheck.IsNullOrInactive(skill) || !skill.isLevelUpEnabled) continue;
                    int nextLvl = skill.level + skillDelta;
                    ImpactReport rep = PredictSkillUpgrade(player, skill, nextLvl);
                    if (rep == null || !rep.HasContent) continue;
                    UpgradeRecommendation rec = new UpgradeRecommendation();
                    rec.IsSkill = true;
                    rec.IsCalibrated = rep.Mode == PredictionMode.TelemetryCalibrated;
                    rec.Slot = (int)slots[i];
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
                List<UpgradeRecommendation> ranked = RankBuildUpgrades(player, Math.Max(1, skillDelta), Math.Max(10, gemQualityStep), sortMode);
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

        private static bool GetSkillCanReceiveCdr(SkillTrigger skill)
        {
            if (skill == null || skill.configs == null || skill.configs.Length == 0) return false;
            int idx = skill.currentConfigIndex;
            if (idx < 0 || idx >= skill.configs.Length) idx = 0;
            return skill.configs[idx] != null && skill.configs[idx].canReceiveCooldownReduction;
        }

        private static int TryGetSkillDustCost(SkillTrigger skill)
        {
            try
            {
                GameManager gm = GameManager.softInstance;
                if (gm != null && skill != null) return gm.GetSkillUpgradeDreamDustCost(skill);
            }
            catch { }
            return 0;
        }

        private static int TryGetGemDustCost(Gem gem)
        {
            try
            {
                GameManager gm = GameManager.softInstance;
                if (gm != null && gem != null) return gm.GetGemUpgradeDreamDustCost(gem);
            }
            catch { }
            return 0;
        }

        private static void AttachCostAndRoi(ImpactReport report, int dustCost)
        {
            if (dustCost <= 0) return;
            report.DreamDustCost = dustCost;
            if (report.WholeBuildDpsPercent.HasValue)
            {
                report.DustRoiPercentPer100 = report.WholeBuildDpsPercent.Value / (dustCost / 100f);
            }
        }

        private static void AddProjectedStats(ImpactReport r, FinalStats a, FinalStats b)
        {
            if (Math.Abs(b.attackDamage - a.attackDamage) > 0.05f)
                r.StatChanges.Add(MetricChange.Create(Loc.T("攻击力", "AD"), MetricKind.Stat, a.attackDamage, b.attackDamage));
            if (Math.Abs(b.abilityPower - a.abilityPower) > 0.05f)
                r.StatChanges.Add(MetricChange.Create(Loc.T("法术强度", "AP"), MetricKind.Stat, a.abilityPower, b.abilityPower));
            if (Math.Abs(b.maxHealth - a.maxHealth) > 0.5f)
                r.StatChanges.Add(MetricChange.Create(Loc.T("最大生命", "Max HP"), MetricKind.Stat, a.maxHealth, b.maxHealth));
            if (Math.Abs(b.critChance - a.critChance) > 0.001f)
                r.StatChanges.Add(MetricChange.Create(Loc.T("暴击率", "Crit"), MetricKind.Percent, a.critChance, b.critChance));
            if (Math.Abs(b.abilityHaste - a.abilityHaste) > 0.1f)
                r.StatChanges.Add(MetricChange.Create(Loc.T("急速", "Haste"), MetricKind.Stat, a.abilityHaste, b.abilityHaste));
        }

        private static string BuildCacheKey(string kind, int id, int a, int b, int cost, int epochVer, Hero hero)
        {
            int ad = 0, ap = 0, hp = 0, crit = 0, haste = 0;
            if (hero != null && hero.Status != null)
            {
                ad = Mathf.RoundToInt(hero.Status.attackDamage);
                ap = Mathf.RoundToInt(hero.Status.abilityPower);
                hp = Mathf.RoundToInt(hero.Status.maxHealth);
                crit = Mathf.RoundToInt(hero.Status.critChance * 100f);
                haste = Mathf.RoundToInt(hero.Status.abilityHaste);
            }
            return kind + ":" + id + ":" + a + ":" + b + ":" + cost + ":" + epochVer + ":" + ad + ":" + ap + ":" + hp + ":" + crit + ":" + haste + ":" + Loc.CurrentLanguage();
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
