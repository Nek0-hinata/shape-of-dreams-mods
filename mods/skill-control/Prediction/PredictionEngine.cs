using System;
using System.Collections.Generic;
using UnityEngine;

namespace ShapeOfDreamsSkillControl
{
    /// <summary>
    /// Unified facade over Layer A (NativeStatProjector + NativeExpressionEvaluator),
    /// Layer B (EmpiricalImpactSolver — primary), and Layer C (ColdStartSolver — fallback).
    /// </summary>
    internal sealed class PredictionEngine
    {
        private const float CacheSeconds = 0.25f;
        private const float RankCacheSeconds = 0.50f;

        private readonly CombatLedger _ledger;
        private string _cacheKey;
        private float _cacheExpiry;
        private ImpactReport _cacheReport;
        private string _rankCacheKey;
        private float _rankCacheExpiry;
        private List<UpgradeRecommendation> _rankCacheList;

        public PredictionEngine(CombatLedger ledger)
        {
            _ledger = ledger;
        }

        public ImpactReport PredictSkillUpgrade(DewPlayer player, SkillTrigger skill, int nextLevel)
        {
            if (skill == null) return null;
            int curLevel;
            try { curLevel = skill.level; } catch { return null; }
            if (nextLevel <= curLevel) return null;

            Hero hero = skill.owner != null ? skill.owner : (player != null ? player.hero : null);
            string pk = player != null ? IdentityResolver.PlayerKey(player) : string.Empty;
            PlayerEpochSnapshot epoch = _ledger.Epochs.GetSnapshot(pk);

            string cacheKey = BuildCacheKey("sk", skill.GetInstanceID(), curLevel, nextLevel, epoch == null ? -1 : epoch.EpochVersion, hero);
            ImpactReport cached = TryGetCache(cacheKey);
            if (cached != null) return cached;

            ImpactReport report = null;
            try
            {
                float curCd = skill.GetCooldownTimeOnLevel(curLevel);
                float nextCd = skill.GetCooldownTimeOnLevel(nextLevel);
                bool canCdr = skill.configs != null && skill.configs.Length > 0 && skill.configs[0].canReceiveCooldownReduction;
                FinalStats curStats = hero != null && hero.Status != null ? hero.Status.finalStats : default(FinalStats);

                // Compute native fallback base ratio via in-memory AST.
                float fallbackRatio = 0f;
                List<EvaluatedDescExpr> exprs = NativeExpressionEvaluator.ReadSkillExpressions(skill, curLevel, curStats, nextLevel, curStats);
                EvaluatedDescExpr dmg = ColdStartSolver.FindSingleDirectDamage(exprs);
                if (dmg != null && dmg.Current > 0.0001f)
                {
                    fallbackRatio = dmg.Next / dmg.Current;
                }

                // Layer B (Primary): Empirical counterfactual calibration.
                int slot = (int)skill.skillType;
                report = EmpiricalImpactSolver.SolveSkillUpgradeWithStats(
                    epoch,
                    slot,
                    curLevel,
                    nextLevel,
                    curStats,
                    curCd,
                    nextCd,
                    canCdr,
                    fallbackRatio,
                    Loc.T("升级收益", "Upgrade Impact"));

                // Layer C (Fallback): Unified cold-start solver.
                if (report == null)
                {
                    report = ColdStartSolver.SolveSkillUpgrade(hero, skill, curLevel, nextLevel, curCd, nextCd, curStats);
                }
            }
            catch
            {
                report = null;
            }

            if (report != null) StoreCache(cacheKey, report);
            return report;
        }

        public ImpactReport PredictGemUpgrade(DewPlayer player, Gem gem, int nextQuality)
        {
            if (gem == null) return null;
            int curQ;
            try { curQ = gem.quality; } catch { return null; }
            if (nextQuality <= curQ) return null;

            Hero hero = gem.owner != null ? gem.owner : (player != null ? player.hero : null);
            string pk = player != null ? IdentityResolver.PlayerKey(player) : string.Empty;
            PlayerEpochSnapshot epoch = _ledger.Epochs.GetSnapshot(pk);

            string cacheKey = BuildCacheKey("gm", gem.GetInstanceID(), curQ, nextQuality, epoch == null ? -1 : epoch.EpochVersion, hero);
            ImpactReport cached = TryGetCache(cacheKey);
            if (cached != null) return cached;

            ImpactReport report = null;
            try
            {
                BonusStats delta = NativeStatProjector.ComputeGemStatDelta(gem, hero, curQ, nextQuality);
                ProjectedStats projected = NativeStatProjector.Project(hero, delta);
                SkillTrigger skill = gem.skill;
                int boundSlot = skill != null ? (int)skill.skillType : SkillSlotIds.Unknown;
                bool canCdr = skill != null && skill.configs != null && skill.currentConfigIndex >= 0
                    && skill.currentConfigIndex < skill.configs.Length
                    && skill.configs[skill.currentConfigIndex].canReceiveCooldownReduction;

                float curHasteCd = AbilityTrigger.GetCooldownTimeMultiplierByAbilityHaste(projected.Current.abilityHaste);
                float nextHasteCd = AbilityTrigger.GetCooldownTimeMultiplierByAbilityHaste(projected.Next.abilityHaste);

                float? oldCd;
                float? newCd;
                TryReadCooldownFactor(gem, curQ, nextQuality, projected.Current, projected.Next, out oldCd, out newCd);

                float? curMod;
                float? nextMod;
                bool isRed;
                TryReadModifierValues(gem, curQ, nextQuality, projected.Current, projected.Next, out curMod, out nextMod, out isRed);

                float? curProc;
                float? nextProc;
                TryReadFirstField(gem, new[] { "dmgFactor", "damage", "arrowDamage", "starDamage", "chainDamage", "damageRatio", "ricochetRatio" }, curQ, nextQuality, projected.Current, projected.Next, out curProc, out nextProc);

                float? curHeal;
                float? nextHeal;
                TryReadFirstField(gem, new[] { "healAmount", "healPerHit", "healPerStack", "conversionRatio", "healByShieldRatio", "healPerQuality", "healMaxHpRatio", "healMaxHealthRatio" }, curQ, nextQuality, projected.Current, projected.Next, out curHeal, out nextHeal);

                float? curShield;
                float? nextShield;
                TryReadFirstField(gem, new[] { "shieldAmount", "shieldRatio", "shieldHpRatio" }, curQ, nextQuality, projected.Current, projected.Next, out curShield, out nextShield);

                // Layer B (Primary): Empirical counterfactual calibration.
                report = EmpiricalImpactSolver.SolveGemUpgradeCore(
                    epoch,
                    gem.GetType().Name,
                    boundSlot,
                    projected,
                    projected.HasAnyStatChange,
                    curHasteCd,
                    nextHasteCd,
                    oldCd,
                    newCd,
                    canCdr,
                    curMod,
                    nextMod,
                    isRed,
                    curProc,
                    nextProc,
                    curHeal,
                    nextHeal,
                    curShield,
                    nextShield,
                    Loc.T("精粹升级收益", "Essence Upgrade Impact"));

                // Attach projected native stat changes if any.
                if (report != null && projected.HasAnyStatChange)
                {
                    AddProjectedStats(report, projected.Current, projected.Next);
                }

                // Layer C (Fallback): Unified cold-start solver.
                if (report == null)
                {
                    report = ColdStartSolver.SolveGemUpgrade(hero, gem, curQ, nextQuality, projected);
                }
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
            if (epoch == null || epoch.TotalBuildDamage <= 0.001f)
            {
                return null;
            }
            SlotEpochStats s;
            if (!epoch.Slots.TryGetValue((int)skill.skillType, out s) || s == null || s.TotalDamage <= 0.001f)
            {
                return null;
            }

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
            if (gs == null || (gs.AffectedHits == 0 && gs.ProcHits == 0 && gs.EffectiveHealing <= 0.01f && gs.ShieldGranted <= 0.01f))
            {
                return null;
            }

            ImpactReport r = new ImpactReport();
            r.HeaderTitle = Loc.T("精粹当前实测", "Live Essence Results");
            r.Mode = PredictionMode.TelemetryCalibrated;
            r.SampleCount = Math.Max(gs.AffectedHits, gs.ProcHits);
            r.IsUpgrade = false;
            if (gs.AffectedHits > 0)
            {
                r.PrimaryMetrics.Add(MetricChange.Create(
                    Loc.T("实测均倍率", "Observed mean mult"),
                    MetricKind.Number,
                    gs.GeometricMeanMultiplier,
                    gs.GeometricMeanMultiplier));
            }
            if ((gs.DirectProcDamage + gs.DirectProcChainDamage) > 0.01f)
            {
                r.PrimaryMetrics.Add(MetricChange.Create(
                    Loc.T("直接触发伤害", "Direct proc damage"),
                    MetricKind.Damage,
                    gs.DirectProcDamage + gs.DirectProcChainDamage,
                    gs.DirectProcDamage + gs.DirectProcChainDamage));
            }
            if (gs.EffectiveHealing > 0.01f)
            {
                r.PrimaryMetrics.Add(MetricChange.Create(Loc.T("有效治疗", "Effective heal"), MetricKind.Heal, gs.EffectiveHealing, gs.EffectiveHealing));
            }
            if (gs.ShieldGranted > 0.01f)
            {
                r.PrimaryMetrics.Add(MetricChange.Create(Loc.T("授予护盾", "Shields granted"), MetricKind.Shield, gs.ShieldGranted, gs.ShieldGranted));
            }
            return r;
        }

        public List<UpgradeRecommendation> RankBuildUpgrades(DewPlayer player, int skillDelta, int gemQualityDelta)
        {
            List<UpgradeRecommendation> empty = new List<UpgradeRecommendation>();
            Hero hero = player != null ? player.hero : null;
            if (hero == null || hero.Skill == null) return empty;
            skillDelta = Math.Max(1, skillDelta);
            gemQualityDelta = Math.Max(10, gemQualityDelta);

            string pk = IdentityResolver.PlayerKey(player);
            PlayerEpochSnapshot epoch = _ledger.Epochs.GetSnapshot(pk);
            int epVer = epoch == null ? -1 : epoch.EpochVersion;
            string rankKey = pk + ":" + epVer + ":" + skillDelta + ":" + gemQualityDelta + ":" + (Loc.IsChinese() ? "zh" : "en");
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
                    if (skill == null || ActorCheck.IsNullOrInactive(skill)) continue;
                    int nextLvl = skill.level + skillDelta;
                    ImpactReport rep = PredictSkillUpgrade(player, skill, nextLvl);
                    if (rep == null || !rep.HasContent) continue;
                    UpgradeRecommendation rec = new UpgradeRecommendation();
                    rec.IsSkill = true;
                    rec.Slot = (int)slots[i];
                    rec.GemIndex = -1;
                    rec.InstanceId = skill.GetInstanceID();
                    rec.TypeKey = skill.GetType().Name;
                    rec.DisplayName = IdentityResolver.LocalizeSkill(skill, skill.currentConfigIndex);
                    rec.CurrentValue = skill.level;
                    rec.NextValue = nextLvl;
                    rec.SecondaryPercent = rep.SlotOutputPercent.HasValue ? rep.SlotOutputPercent.Value : 0f;
                    rec.ScorePercent = rep.WholeBuildDpsPercent.HasValue
                        ? rep.WholeBuildDpsPercent.Value
                        : (rep.SlotOutputPercent.HasValue ? rep.SlotOutputPercent.Value * 0.25f : 0f);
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
                        rec.Slot = (int)pair.Key.skill;
                        rec.GemIndex = pair.Key.index;
                        rec.InstanceId = gem.GetInstanceID();
                        rec.TypeKey = gem.GetType().Name;
                        rec.DisplayName = IdentityResolver.LocalizeGem(gem);
                        rec.CurrentValue = gem.quality;
                        rec.NextValue = nextQ;
                        rec.SecondaryPercent = rep.SlotOutputPercent.HasValue ? rep.SlotOutputPercent.Value : 0f;
                        rec.ScorePercent = rep.WholeBuildDpsPercent.HasValue
                            ? rep.WholeBuildDpsPercent.Value
                            : (rep.SlotOutputPercent.HasValue ? rep.SlotOutputPercent.Value * 0.25f : 0f);
                        rec.Report = rep;
                        list.Add(rec);
                    }
                    catch
                    {
                    }
                }
            }

            list.Sort(delegate(UpgradeRecommendation a, UpgradeRecommendation b)
            {
                int cmp = b.ScorePercent.CompareTo(a.ScorePercent);
                if (cmp != 0) return cmp;
                bool aCal = a.Report != null && a.Report.Mode == PredictionMode.TelemetryCalibrated;
                bool bCal = b.Report != null && b.Report.Mode == PredictionMode.TelemetryCalibrated;
                if (aCal != bCal) return bCal ? 1 : -1;
                return b.SecondaryPercent.CompareTo(a.SecondaryPercent);
            });

            _rankCacheKey = rankKey;
            _rankCacheList = list;
            _rankCacheExpiry = Time.unscaledTime + RankCacheSeconds;
            return list;
        }

        public void AttachBuildRank(DewPlayer player, int instanceId, bool isSkill, ImpactReport report, int gemQualityStep)
        {
            if (player == null || report == null) return;
            try
            {
                List<UpgradeRecommendation> ranked = RankBuildUpgrades(player, 1, gemQualityStep);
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

        private static void TryReadCooldownFactor(
            Gem gem,
            int curQ,
            int nextQ,
            FinalStats curStats,
            FinalStats nextStats,
            out float? oldFactor,
            out float? newFactor)
        {
            oldFactor = null;
            newFactor = null;
            string key = gem.GetType().Name;
            string hasteField = null;
            bool isAmp = false;
            if (key == "Gem_C_Efficiency" || key == "Gem_L_Paranoia" || key == "Gem_R_Lightweight") hasteField = "skillHaste";
            else if (key == "Gem_R_Panic") hasteField = "memoryHaste";
            else if (key == "Gem_E_Inversion") { hasteField = "cooldownAmp"; isAmp = true; }
            else return;

            float a;
            float b;
            int l0 = Math.Max(1, curQ) + 1;
            int l1 = Math.Max(1, nextQ) + 1;
            if (!NativeExpressionEvaluator.TryReadField(gem, null, hasteField, l0, curStats, out a)) return;
            if (!NativeExpressionEvaluator.TryReadField(gem, null, hasteField, l1, nextStats, out b)) return;
            if (isAmp)
            {
                oldFactor = 1f + a;
                newFactor = 1f + b;
            }
            else
            {
                oldFactor = 1f / (1f + a * 0.01f);
                newFactor = 1f / (1f + b * 0.01f);
            }
        }

        private static void TryReadModifierValues(
            Gem gem,
            int curQ,
            int nextQ,
            FinalStats curStats,
            FinalStats nextStats,
            out float? curVal,
            out float? nextVal,
            out bool isReduction)
        {
            curVal = null;
            nextVal = null;
            isReduction = false;
            string key = gem.GetType().Name;
            string field = null;
            switch (key)
            {
                case "Gem_C_Sulfur": field = "ampAmount"; break;
                case "Gem_E_Inversion": field = "dmgAmp"; break;
                case "Gem_E_Overload": field = "amp"; break;
                case "Gem_C_Shatter": field = "dmgAmp"; break;
                case "Gem_R_Bleak": field = "dmgAmp"; break;
                case "Gem_R_Contempt": field = "amp"; break;
                case "Gem_C_Confidence": field = "dmgAmp"; break;
                case "Gem_C_Lethality": field = "dmgAmp"; break;
                case "Gem_E_Predation": field = "amp"; break;
                case "Gem_E_Apathy": field = "reducedDamageRatio"; isReduction = true; break;
                case "Gem_R_Lightweight": field = "damageReduction"; isReduction = true; break;
                case "Gem_E_Blossom": field = "damageReduction"; isReduction = true; break;
                default: return;
            }
            float a;
            float b;
            int l0 = Math.Max(1, curQ) + 1;
            int l1 = Math.Max(1, nextQ) + 1;
            if (NativeExpressionEvaluator.TryReadField(gem, null, field, l0, curStats, out a)
                && NativeExpressionEvaluator.TryReadField(gem, null, field, l1, nextStats, out b))
            {
                curVal = a;
                nextVal = b;
            }
        }

        private static void TryReadFirstField(
            Gem gem,
            string[] candidates,
            int curQ,
            int nextQ,
            FinalStats curStats,
            FinalStats nextStats,
            out float? curVal,
            out float? nextVal)
        {
            curVal = null;
            nextVal = null;
            int l0 = Math.Max(1, curQ) + 1;
            int l1 = Math.Max(1, nextQ) + 1;
            for (int i = 0; i < candidates.Length; i++)
            {
                float a;
                float b;
                if (NativeExpressionEvaluator.TryReadField(gem, null, candidates[i], l0, curStats, out a)
                    && NativeExpressionEvaluator.TryReadField(gem, null, candidates[i], l1, nextStats, out b))
                {
                    curVal = a;
                    nextVal = b;
                    return;
                }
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

        private static string BuildCacheKey(string kind, int id, int a, int b, int epochVer, Hero hero)
        {
            float ad = 0f;
            float ap = 0f;
            if (hero != null && hero.Status != null)
            {
                ad = Mathf.Round(hero.Status.attackDamage);
                ap = Mathf.Round(hero.Status.abilityPower);
            }
            return kind + ":" + id + ":" + a + ":" + b + ":" + epochVer + ":" + ad + ":" + ap + ":" + (Loc.IsChinese() ? "zh" : "en");
        }

        private ImpactReport TryGetCache(string key)
        {
            if (_cacheReport != null && Time.unscaledTime <= _cacheExpiry && _cacheKey == key)
            {
                return _cacheReport;
            }
            return null;
        }

        private void StoreCache(string key, ImpactReport report)
        {
            _cacheKey = key;
            _cacheReport = report;
            _cacheExpiry = Time.unscaledTime + CacheSeconds;
        }
    }
}
