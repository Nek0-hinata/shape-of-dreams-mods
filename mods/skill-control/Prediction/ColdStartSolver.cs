using System;
using System.Collections.Generic;

namespace ShapeOfDreamsSkillControl
{
    public sealed class ColdStartGemSpec
    {
        public string Key;
        public float FlatBonus;
        public float AmpFactor;
        public float RedFactor;
        public float Ratio;
        public float ProcProb;
        public float HealRatio;
        public float HealAmp;
        public float ShieldRatio;
        public bool HealIsExcessOnly;
        public bool HealRequiresDark;
        public bool HealIsAllyOnly;
        public bool IsRepeatModifier;
        public bool IsAmountChain;
        public bool IsOtherTarget;
        public int ConvertElement; // -1 none, 0 Fire, 1 Cold, 2 Light, 3 Dark, -2 Invert
        public float LightAmpOverride;

        public ColdStartGemSpec()
        {
            AmpFactor = 1f;
            RedFactor = 1f;
            ProcProb = 1f;
            ConvertElement = -1;
            LightAmpOverride = -1f;
        }
    }

    public sealed class ColdStartHitResult
    {
        public float PrimaryDamage;
        public float NearbyDamage;
        public float TotalDamage;
        public float SelfHealing;
        public float AllyHealing;
        public float ShieldGranted;
        public int Events;
        public bool Complete;
    }

    /// <summary>
    /// Cold-start theoretical model driven by GemRegistry + GemCatalogAnalyzer.
    /// Used before live combat telemetry exists for a slot/essence.
    /// </summary>
    public static class ColdStartSolver
    {
        // Conservative fraction of healing that becomes excess (discardedAmount) for Gem_C_Guidance.
        private const float GuidanceExcessHealFraction = 0.35f;

        private static readonly string[] DamageKeywords =
        {
            "damage", "dmg", "伤害", "傷害", "ダメージ", "피해", "урон",
            "schaden", "dégât", "degat", "daño", "dano", "danno", "obraż", "obraz", "hasar"
        };

        private static readonly string[] HealKeywords =
        {
            "heal", "治疗", "治療", "回復", "회복", "исцел", "heil",
            "soin", "curaci", "cura", "leczen", "iyileş", "iyiles"
        };

        // Non-damage field tokens inside raw expression identifiers that must never be summed as direct hit damage
        // even when adjacent text within 24 chars mentions "damage"/"伤害".
        private static readonly string[] NonDamageRawKeywords =
        {
            "shield", "heal", "duration", "interval", "count", "limit",
            "gain", "charge", "time", "cooldown", "delay", "range", "radius",
            "speed", "haste", "armor", "regen", "distance", "chance",
            "slow", "stun", "root", "threshold", "mana", "gold"
        };

        private struct SimEvent
        {
            public int Kind; // 0 dmg, 1 heal, 2 shield
            public float Amount;
            public int Target; // 0 primary, 1 nearby
            public int Element; // -1 none, 0 Fire, 1 Cold, 2 Light, 3 Dark
            public bool IsAllyHeal;
            public ulong Reacted;
            public ulong Modified;
        }

        public static float BasicAttackCritMultiplier(float critChance, float critAmp)
        {
            if (critChance <= 0f || float.IsNaN(critChance) || float.IsInfinity(critChance)) return 1f;
            if (critAmp < 0f || float.IsNaN(critAmp) || float.IsInfinity(critAmp)) critAmp = 0f;
            if (critChance <= 1f) return 1f + critChance * (1f + 2f * critAmp);
            return (1f + critChance) * (1f + critAmp);
        }

        public static ColdStartHitResult SimulateHit(
            float seedDamage,
            int seedElement,
            bool twoTargets,
            IList<ColdStartGemSpec> gems)
        {
            ColdStartHitResult result = new ColdStartHitResult();
            result.Complete = true;
            if (seedDamage < 0f || float.IsNaN(seedDamage) || float.IsInfinity(seedDamage))
            {
                result.Complete = false;
                return result;
            }
            if (gems == null || gems.Count > 32)
            {
                result.Complete = false;
                return result;
            }

            List<SimEvent> q = new List<SimEvent>();
            int head = 0;
            SimEvent seed = new SimEvent();
            seed.Kind = 0;
            seed.Amount = seedDamage;
            seed.Target = 0;
            seed.Element = seedElement;
            q.Add(seed);

            while (head < q.Count)
            {
                if (++result.Events > 256)
                {
                    result.Complete = false;
                    return result;
                }
                SimEvent ev = q[head++];
                if (float.IsNaN(ev.Amount) || float.IsInfinity(ev.Amount) || ev.Amount < 0f)
                {
                    result.Complete = false;
                    return result;
                }

                if (ev.Kind == 0)
                {
                    for (int i = 0; i < gems.Count; i++) if (gems[i].ConvertElement == 0) ev.Element = 0;
                    for (int i = 0; i < gems.Count; i++) if (gems[i].ConvertElement == 3) ev.Element = 3;
                    for (int i = 0; i < gems.Count; i++)
                    {
                        ulong bit = 1UL << i;
                        if (gems[i].ConvertElement == -2 && (ev.Modified & bit) == 0 && ev.Element >= 0 && ev.Element <= 3)
                        {
                            ev.Element ^= 1;
                        }
                    }

                    for (int i = 0; i < gems.Count; i++)
                    {
                        ulong bit = 1UL << i;
                        if (gems[i].FlatBonus > 0f && (ev.Modified & bit) == 0)
                        {
                            ev.Amount += gems[i].FlatBonus;
                            ev.Modified |= bit;
                        }
                    }

                    for (int i = 0; i < gems.Count; i++)
                    {
                        ColdStartGemSpec g = gems[i];
                        ulong bit = 1UL << i;
                        if ((ev.Modified & bit) != 0 && !g.IsRepeatModifier) continue;
                        float amp = (g.LightAmpOverride >= 0f && ev.Element == 2) ? g.LightAmpOverride : g.AmpFactor;
                        float factor = amp * g.RedFactor;
                        if (Math.Abs(factor - 1f) > 0.0001f)
                        {
                            ev.Amount *= factor;
                            ev.Modified |= bit;
                        }
                    }

                    if (ev.Target == 0) result.PrimaryDamage += ev.Amount;
                    else result.NearbyDamage += ev.Amount;

                    if (ev.Amount > 0.0001f)
                    {
                        for (int i = 0; i < gems.Count; i++)
                        {
                            ColdStartGemSpec g = gems[i];
                            ulong bit = 1UL << i;
                            if ((ev.Reacted & bit) != 0) continue;

                            if (g.IsAmountChain && g.Ratio > 0f)
                            {
                                if (g.IsOtherTarget && !twoTargets) continue;
                                SimEvent child = new SimEvent();
                                child.Kind = 0;
                                child.Amount = ev.Amount * g.Ratio * g.ProcProb;
                                child.Target = g.IsOtherTarget ? 1 - ev.Target : ev.Target;
                                child.Element = ev.Element;
                                child.Reacted = ev.Reacted | bit;
                                child.Modified = ev.Modified;
                                q.Add(child);
                            }
                            if (g.HealRatio > 0f && g.Key != "Gem_R_Glass")
                            {
                                if (g.HealRequiresDark && ev.Element != GemRegistry.ElementDark) continue;
                                SimEvent h = new SimEvent();
                                h.Kind = 1;
                                h.Amount = ev.Amount * g.HealRatio;
                                h.Target = 0;
                                h.IsAllyHeal = g.HealIsAllyOnly || g.Key == "Gem_E_Blossom";
                                h.Reacted = ev.Reacted | bit;
                                h.Modified = ev.Modified;
                                q.Add(h);
                            }
                        }
                    }
                }
                else if (ev.Kind == 1)
                {
                    float healAmt = ev.Amount;
                    for (int i = 0; i < gems.Count; i++)
                    {
                        if (gems[i].HealAmp > 0f) healAmt *= (1f + gems[i].HealAmp);
                    }
                    result.SelfHealing += healAmt;
                    if (ev.IsAllyHeal) result.AllyHealing += healAmt;
                    for (int i = 0; i < gems.Count; i++)
                    {
                        ColdStartGemSpec g = gems[i];
                        ulong bit = 1UL << i;
                        if ((ev.Reacted & bit) != 0 || g.ShieldRatio <= 0f) continue;
                        // IL verified (Gem_C_Guidance::OnDoHeal): only excess (discardedAmount) converts to Barrier.
                        float baseForShield = g.HealIsExcessOnly ? (healAmt * GuidanceExcessHealFraction) : healAmt;
                        if (baseForShield <= 0.0001f) continue;
                        SimEvent s = new SimEvent();
                        s.Kind = 2;
                        s.Amount = baseForShield * g.ShieldRatio;
                        s.Reacted = ev.Reacted | bit;
                        q.Add(s);
                    }
                }
                else if (ev.Kind == 2)
                {
                    result.ShieldGranted += ev.Amount;
                    for (int i = 0; i < gems.Count; i++)
                    {
                        ColdStartGemSpec g = gems[i];
                        ulong bit = 1UL << i;
                        if ((ev.Reacted & bit) != 0 || g.Key != "Gem_R_Glass" || g.HealRatio <= 0f) continue;
                        SimEvent h = new SimEvent();
                        h.Kind = 1;
                        h.Amount = ev.Amount * g.HealRatio;
                        h.Reacted = ev.Reacted | bit;
                        q.Add(h);
                    }
                }
            }

            result.TotalDamage = result.PrimaryDamage + result.NearbyDamage;
            return result;
        }

        public static ImpactReport SolveSkillUpgrade(
            Hero hero,
            SkillTrigger skill,
            int curLevel,
            int nextLevel,
            float curCooldown,
            float nextCooldown,
            bool canReceiveCdr,
            FinalStats stats)
        {
            ImpactReport report = new ImpactReport();
            report.Mode = PredictionMode.ColdStartModel;
            report.IsUpgrade = true;
            report.HeaderTitle = Loc.T("升级预估 · 理论模型", "Upgrade Impact · Cold-start");

            float bonusHp = NativeStatProjector.GetEffectiveBonusHealth(hero != null ? hero.Status : null, stats);
            List<EvaluatedDescExpr> exprs = NativeExpressionEvaluator.ReadSkillExpressions(
                skill, curLevel, stats, bonusHp, nextLevel, stats, bonusHp);
            float curDmgSum, nextDmgSum;
            int dmgCount;
            bool hasDmg = TryAggregateDirectDamage(exprs, out curDmgSum, out nextDmgSum, out dmgCount);
            bool isUlt = skill != null && skill.type == SkillType.Ultimate;
            bool hasCdChange = !isUlt && canReceiveCdr && curCooldown > 0.01f && nextCooldown > 0.01f && Math.Abs(nextCooldown - curCooldown) > 0.005f;
            if (hasCdChange)
            {
                report.CooldownChange = MetricChange.Create(Loc.T("冷却时间", "Cooldown"), MetricKind.Cooldown, curCooldown, nextCooldown);
            }

            if (hasDmg && curDmgSum > 0.001f)
            {
                int elem = InferElementFromTags((int)skill.tags);
                List<ColdStartGemSpec> specs = BuildGemSpecs(hero, skill, null, 0, stats, bonusHp, null);
                bool twoTargets = HasSplash(specs);
                // Direct hit damage is NOT multiplied by fire/cold/light/darkEffectAmp (IL: status effects only).
                ColdStartHitResult curRes = SimulateHit(curDmgSum, elem, twoTargets, specs);
                ColdStartHitResult nextRes = SimulateHit(nextDmgSum, elem, twoTargets, specs);
                if (curRes.Complete && nextRes.Complete && curRes.TotalDamage > 0.001f)
                {
                    string hitLbl = dmgCount > 1
                        ? Loc.T("多段合计伤害（冷启动）", "Total hit sum (cold-start)")
                        : Loc.T("单次命中（含已建模精粹）", "Single hit (modeled build)");
                    report.PrimaryHit = MetricChange.Create(hitLbl, MetricKind.Damage, curRes.PrimaryDamage, nextRes.PrimaryDamage);
                    float effCurCd = curCooldown;
                    float effNextCd = canReceiveCdr ? nextCooldown : curCooldown;
                    if (!isUlt && effCurCd > 0.01f && effNextCd > 0.01f)
                    {
                        float curDps = curRes.TotalDamage / effCurCd;
                        float nextDps = nextRes.TotalDamage / effNextCd;
                        report.CycleDpsChange = MetricChange.Create(Loc.T("理论循环 DPS", "Theoretical cycle DPS"), MetricKind.Dps, curDps, nextDps);
                        report.SlotOutputPercent = (nextDps - curDps) / curDps * 100f;
                    }
                    else
                    {
                        float cdScale = (isUlt && canReceiveCdr && effCurCd > 0.01f && effNextCd > 0.01f) ? (effCurCd / effNextCd) : 1f;
                        report.SlotOutputPercent = (nextRes.TotalDamage * cdScale - curRes.TotalDamage) / curRes.TotalDamage * 100f;
                    }
                    float curSelfOnly = Math.Max(0f, curRes.SelfHealing - curRes.AllyHealing);
                    float nextSelfOnly = Math.Max(0f, nextRes.SelfHealing - nextRes.AllyHealing);
                    if (nextSelfOnly > 0.01f)
                        report.DetailMetrics.Add(MetricChange.Create(Loc.T("附带自疗", "Self heal"), MetricKind.Heal, curSelfOnly, nextSelfOnly));
                    if (nextRes.AllyHealing > 0.01f)
                        report.DetailMetrics.Add(MetricChange.Create(Loc.T("附带友方治疗", "Ally heal"), MetricKind.Heal, curRes.AllyHealing, nextRes.AllyHealing));
                    if (nextRes.ShieldGranted > 0.01f)
                        report.DetailMetrics.Add(MetricChange.Create(Loc.T("附带护盾", "Barrier"), MetricKind.Shield, curRes.ShieldGranted, nextRes.ShieldGranted));
                }
            }

            bool hasHealTag = ((int)skill.tags & (int)DescriptionTags.Heal) != 0;
            for (int i = 0; i < exprs.Count && report.PrimaryMetrics.Count < 3; i++)
            {
                EvaluatedDescExpr e = exprs[i];
                if (!e.HasChange) continue;
                string lower = (e.Raw + " " + e.ContextText).ToLowerInvariant();
                if (ContainsAny(lower, HealKeywords) || (hasHealTag && !e.IsPercent && report.PrimaryMetrics.Count == 0 && !ContainsAny(lower, DamageKeywords)))
                {
                    report.PrimaryMetrics.Add(MetricChange.Create(Loc.T("治疗/恢复", "Heal/recovery"), e.IsPercent ? MetricKind.Percent : MetricKind.Heal, e.Current, e.Next));
                }
            }

            if (!report.HasContent) return null;
            report.Notes.Add(Loc.T(
                "当前无该槽实战样本，已使用原生公式与冷启动模型推演；战斗后将自动切换为实战校准。",
                "No live samples yet; using native formulas + cold-start model. Automatically calibrates after combat."));
            return report;
        }

        public static ImpactReport SolveGemUpgrade(
            Hero hero,
            Gem gem,
            int curQ,
            int nextQ,
            ProjectedStats projected,
            GemUpgradeProfile prof,
            PlayerEpochSnapshot epoch)
        {
            ImpactReport report = new ImpactReport();
            report.Mode = PredictionMode.ColdStartModel;
            report.IsUpgrade = true;
            report.HeaderTitle = Loc.T("精粹预估 · 理论模型", "Essence Impact · Cold-start");

            float curBonusHp = EmpiricalImpactSolver.ResolveProjectedBonusHp(projected, true);
            float nextBonusHp = EmpiricalImpactSolver.ResolveProjectedBonusHp(projected, false);

            if (prof == null)
            {
                prof = GemCatalogAnalyzer.Analyze(gem, curQ, nextQ, projected.Current, projected.Next, curBonusHp, nextBonusHp, epoch, hero);
            }

            // Burst-charge-only essence (Gem_E_Virtuousness): show burst capacity note, NOT fake sustained DPS%.
            if (prof.IsBurstChargeOnly)
            {
                if (prof.AddedChargesNext > prof.AddedChargesCur)
                {
                    report.IsUtilityChargeOnly = true;
                    report.PrimaryMetrics.Add(MetricChange.Create(
                        Loc.T("额外充能上限", "Bonus max charges"),
                        MetricKind.Number,
                        prof.AddedChargesCur,
                        prof.AddedChargesNext));
                    report.Notes.Add(Loc.T(
                        "增加充能上限以提升爆发窗口，不提高持续冷却回复速率。",
                        "Increases max charges for burst windows; does not increase sustained cooldown recovery rate."));
                    return report;
                }
                return null;
            }

            SkillTrigger skill = gem.skill;
            List<EvaluatedDescExpr> exprs = NativeExpressionEvaluator.ReadGemExpressions(
                gem, curQ, projected.Current, curBonusHp, nextQ, projected.Next, nextBonusHp);

            if (projected.HasAnyStatChange) PredictionEngine.AppendProjectedStats(report, projected.Current, projected.Next);

            bool canCdr = PredictionEngine.GetSkillCanReceiveCdr(skill);
            bool isUlt = skill != null && skill.type == SkillType.Ultimate;
            float cdCadenceRatio = 1f;
            if (skill != null && (!prof.RequiresCdr || canCdr) && (!prof.UltimateOnlyCdr || isUlt)
                && prof.OldCdFactor.HasValue && prof.NewCdFactor.HasValue
                && prof.OldCdFactor.Value > 0.0001f && prof.NewCdFactor.Value > 0.0001f
                && Math.Abs(prof.NewCdFactor.Value - prof.OldCdFactor.Value) > 0.0001f)
            {
                cdCadenceRatio *= prof.OldCdFactor.Value / prof.NewCdFactor.Value;
                report.DetailMetrics.Add(MetricChange.Create(
                    Loc.T("冷却频率增益", "Cooldown cadence gain"),
                    MetricKind.Percent,
                    1f,
                    prof.OldCdFactor.Value / prof.NewCdFactor.Value));
            }
            if (projected.HasAnyStatChange && canCdr)
            {
                float h0 = AbilityTrigger.GetCooldownTimeMultiplierByAbilityHaste(projected.Current.abilityHaste);
                float h1 = AbilityTrigger.GetCooldownTimeMultiplierByAbilityHaste(projected.Next.abilityHaste);
                if (h0 > 0.0001f && h1 > 0.0001f && Math.Abs(h1 - h0) > 0.0001f)
                {
                    cdCadenceRatio *= h0 / h1;
                }
            }

            bool setSlotPct = false;
            if (skill != null && !prof.IsGlobal)
            {
                List<EvaluatedDescExpr> skillExprs = NativeExpressionEvaluator.ReadSkillExpressions(
                    skill, skill.level, projected.Current, curBonusHp, skill.level, projected.Next, nextBonusHp);
                float cDmg, nDmg;
                int dmgCount;
                if (TryAggregateDirectDamage(skillExprs, out cDmg, out nDmg, out dmgCount) && cDmg > 0.001f)
                {
                    int elem = InferElementFromTags((int)skill.tags);
                    List<ColdStartGemSpec> curSpecs = BuildGemSpecs(hero, skill, gem, curQ, projected.Current, curBonusHp, epoch);
                    List<ColdStartGemSpec> nextSpecs = BuildGemSpecs(hero, skill, gem, nextQ, projected.Next, nextBonusHp, epoch);
                    bool twoTargets = HasSplash(curSpecs) || HasSplash(nextSpecs);
                    ColdStartHitResult curRes = SimulateHit(cDmg, elem, twoTargets, curSpecs);
                    ColdStartHitResult nextRes = SimulateHit(nDmg, elem, twoTargets, nextSpecs);
                    if (curRes.Complete && nextRes.Complete && curRes.TotalDamage > 0.001f)
                    {
                        float hitRatio = nextRes.TotalDamage / curRes.TotalDamage;
                        float totalRatio = hitRatio * cdCadenceRatio;
                        if (Math.Abs(nextRes.PrimaryDamage - curRes.PrimaryDamage) > 0.01f)
                        {
                            report.PrimaryHit = MetricChange.Create(Loc.T("绑定技能单次命中", "Bound hit total"), MetricKind.Damage, curRes.PrimaryDamage, nextRes.PrimaryDamage);
                        }
                        if (Math.Abs(totalRatio - 1f) > 0.0005f)
                        {
                            report.SlotOutputPercent = (totalRatio - 1f) * 100f;
                            setSlotPct = true;
                        }
                    }
                }
            }

            // Pure CDR gem on a skill whose tooltip damage couldn't be parsed: still emit cooldown cadence gain!
            if (!setSlotPct && !prof.IsGlobal && Math.Abs(cdCadenceRatio - 1f) > 0.0005f)
            {
                report.SlotOutputPercent = (cdCadenceRatio - 1f) * 100f;
            }

            // Global stat change cold-start whole-build estimate (e.g. Gem_L_Perfect before first combat)
            if (projected.HasAnyStatChange && hero != null)
            {
                ImpactReport coldGlobal = PredictionEngine.BuildColdStartGlobalStatReport(hero, projected, report.HeaderTitle);
                if (coldGlobal != null && coldGlobal.WholeBuildDpsPercent.HasValue)
                {
                    report.WholeBuildDpsPercent = coldGlobal.WholeBuildDpsPercent.Value;
                }
            }

            for (int i = 0; i < exprs.Count && report.PrimaryMetrics.Count < 4; i++)
            {
                EvaluatedDescExpr e = exprs[i];
                if (!e.HasChange && curQ != nextQ) continue;
                MetricKind kind = e.IsPercent ? MetricKind.Percent : MetricKind.Number;
                string label = ExtractShortLabel(e.Raw, e.ContextText);
                report.PrimaryMetrics.Add(MetricChange.Create(label, kind, e.Current, e.Next));
            }

            // Gem_R_Abyss hyperbolic attack-effect chance scaling (1 - 1/(1 + q*0.0075)) and Gem_U_SoulPrison quality-multiplied heal
            if (report.PrimaryMetrics.Count == 0 && prof.CurBuffValue.HasValue && prof.NextBuffValue.HasValue
                && Math.Abs(prof.NextBuffValue.Value - prof.CurBuffValue.Value) > 0.0001f)
            {
                report.PrimaryMetrics.Add(MetricChange.Create(Loc.T("数值", "Value"), MetricKind.Percent, prof.CurBuffValue.Value, prof.NextBuffValue.Value));
            }
            if (report.PrimaryMetrics.Count == 0 && prof.CurHealValue.HasValue && prof.NextHealValue.HasValue
                && Math.Abs(prof.NextHealValue.Value - prof.CurHealValue.Value) > 0.0001f)
            {
                report.PrimaryMetrics.Add(MetricChange.Create(Loc.T("治疗", "Heal"), MetricKind.Heal, prof.CurHealValue.Value, prof.NextHealValue.Value));
            }

            if (!report.HasContent) return null;
            report.Notes.Add(Loc.T(
                "基于原生记忆/精粹公式与单次命中联动模型计算；不含敌方护甲与未触发星辰。",
                "Uses native memory/essence formulas & single-hit model; excludes armor & unmodeled procs."));
            return report;
        }

        public static List<ColdStartGemSpec> BuildGemSpecs(
            Hero hero,
            SkillTrigger skill,
            Gem candidate,
            int candidateQuality,
            FinalStats stats,
            PlayerEpochSnapshot epoch)
        {
            float bonusHp = NativeStatProjector.GetEffectiveBonusHealth(hero != null ? hero.Status : null, stats);
            return BuildGemSpecs(hero, skill, candidate, candidateQuality, stats, bonusHp, epoch);
        }

        public static List<ColdStartGemSpec> BuildGemSpecs(
            Hero hero,
            SkillTrigger skill,
            Gem candidate,
            int candidateQuality,
            FinalStats stats,
            float bonusHp,
            PlayerEpochSnapshot epoch)
        {
            List<ColdStartGemSpec> specs = new List<ColdStartGemSpec>();
            if (hero == null || hero.Skill == null || hero.Skill.gems == null) return specs;
            foreach (KeyValuePair<GemLocation, Gem> pair in hero.Skill.gems)
            {
                Gem g = pair.Value;
                if (g == null) continue;
                string key = g.GetType().Name;
                bool sameSlot = g.skill == skill;
                // Gem_E_Apathy (-25% all Hero dmg) and Gem_R_Glass (global OnTakeShield -> heal) apply across all slots.
                if (!sameSlot && key != "Gem_E_Apathy" && key != "Gem_R_Glass") continue;

                int q = g == candidate ? candidateQuality : g.quality;
                ColdStartGemSpec s = CreateGemSpecFromProfile(g, q, stats, bonusHp, epoch, hero);
                if (s != null) specs.Add(s);
            }
            return specs;
        }

        private static ColdStartGemSpec CreateGemSpecFromProfile(
            Gem gem,
            int quality,
            FinalStats stats,
            float bonusHp,
            PlayerEpochSnapshot epoch,
            Hero hero)
        {
            GemUpgradeProfile prof = GemCatalogAnalyzer.Analyze(gem, quality, quality, stats, stats, bonusHp, bonusHp, epoch, hero);
            ColdStartGemSpec s = new ColdStartGemSpec();
            s.Key = prof.GemKey;
            s.ConvertElement = prof.ConvertElement;
            s.IsRepeatModifier = prof.IsRepeatModifier;
            s.IsAmountChain = prof.IsAmountChain;
            s.IsOtherTarget = prof.IsOtherTarget;
            s.HealIsExcessOnly = prof.HealIsExcessOnly;

            bool hasAny = prof.ConvertElement != -1;

            if (prof.CurFlatBonus.HasValue && prof.CurFlatBonus.Value > 0f)
            {
                s.FlatBonus = prof.CurFlatBonus.Value;
                hasAny = true;
            }
            if (prof.CurModValue.HasValue)
            {
                if (prof.IsReductionMod)
                {
                    s.RedFactor = Math.Max(0f, 1f - Clamp01(prof.CurModValue.Value));
                }
                else
                {
                    s.AmpFactor = 1f + prof.CurModValue.Value;
                }
                hasAny = true;
            }
            if (prof.LightAmpOverride.HasValue)
            {
                s.LightAmpOverride = 1f + prof.LightAmpOverride.Value;
                hasAny = true;
            }
            if (prof.IsAmountChain && prof.CurRawProcRatio.HasValue && prof.CurRawProcRatio.Value > 0f)
            {
                float ratio = prof.CurRawProcRatio.Value;
                if (prof.GemKey == "Gem_L_PureWhite")
                {
                    // IL verified (Gem_L_PureWhite): fires minProjectiles (3) + victim Light stacks projectiles per empowered cast (10s ICD).
                    int minProj = 3;
                    object mpObj = NativeExpressionEvaluator.ReadFieldPath(gem, "minProjectiles");
                    if (mpObj is int && (int)mpObj > 0) minProj = (int)mpObj;
                    ratio *= minProj;
                }
                s.Ratio = ratio;
                s.ProcProb = prof.CurProcProb;
                hasAny = true;
            }
            if (prof.CurHealValue.HasValue && prof.CurHealValue.Value > 0f)
            {
                if (prof.GemKey == "Gem_C_Guidance")
                {
                    s.HealAmp = prof.CurHealValue.Value;
                }
                else if (prof.GemKey == "Gem_E_Clemency" || prof.GemKey == "Gem_R_Glass" || prof.GemKey == "Gem_R_Rejuvenation")
                {
                    s.HealRatio = prof.CurHealValue.Value;
                }
                else if (prof.GemKey == "Gem_E_Blossom")
                {
                    s.HealRatio = prof.CurHealValue.Value;
                    s.HealIsAllyOnly = true;
                }
                else if (prof.GemKey == "Gem_E_Umbra")
                {
                    s.HealRatio = prof.CurHealValue.Value;
                    s.HealRequiresDark = true;
                }
                hasAny = true;
            }
            if (prof.CurShieldValue.HasValue && prof.CurShieldValue.Value > 0f && prof.GemKey == "Gem_C_Guidance")
            {
                s.ShieldRatio = prof.CurShieldValue.Value;
                hasAny = true;
            }

            return hasAny ? s : null;
        }

        private static bool HasSplash(List<ColdStartGemSpec> specs)
        {
            for (int i = 0; i < specs.Count; i++) if (specs[i].IsAmountChain && specs[i].IsOtherTarget) return true;
            return false;
        }

        public static List<EvaluatedDescExpr> FindDirectDamageExpressions(List<EvaluatedDescExpr> exprs)
        {
            List<EvaluatedDescExpr> direct = new List<EvaluatedDescExpr>();
            if (exprs == null) return direct;
            for (int i = 0; i < exprs.Count; i++)
            {
                EvaluatedDescExpr e = exprs[i];
                if (e == null || e.IsPercent) continue;
                string rawLower = (e.Raw ?? string.Empty).ToLowerInvariant();
                string ctxLower = (e.ContextText ?? string.Empty).ToLowerInvariant();
                string combined = rawLower + " " + ctxLower;

                if (combined.IndexOf("self", StringComparison.Ordinal) >= 0
                    || combined.IndexOf("reduction", StringComparison.Ordinal) >= 0
                    || combined.IndexOf("taken", StringComparison.Ordinal) >= 0
                    || combined.IndexOf("received", StringComparison.Ordinal) >= 0)
                {
                    continue;
                }

                // Allow composite direct-damage expressions such as St_R_GlacialHammer's "(1+centerDamageAmp)*dmgFactor",
                // while still rejecting pure amp terms (e.g. "dmgAmp", "centerDamageAmp").
                if (rawLower.IndexOf("amp", StringComparison.Ordinal) >= 0)
                {
                    bool hasCompositeDmgFactor = rawLower.IndexOf('*') >= 0
                        && (rawLower.IndexOf("dmgfactor", StringComparison.Ordinal) >= 0
                            || rawLower.IndexOf("damagefactor", StringComparison.Ordinal) >= 0
                            || rawLower.IndexOf("factor", StringComparison.Ordinal) >= 0);
                    if (!hasCompositeDmgFactor) continue;
                }

                // Exclude non-damage field identifiers (shields, heals, durations, counts, flat stat bonuses, etc.)
                // that previously false-matched when adjacent 24-char context contained "damage"/"伤害".
                if (IsNonDamageRawIdentifier(rawLower))
                {
                    continue;
                }

                if (ContainsAny(combined, DamageKeywords))
                {
                    direct.Add(e);
                }
            }
            return direct;
        }

        private static bool IsNonDamageRawIdentifier(string rawLower)
        {
            if (string.IsNullOrEmpty(rawLower)) return false;
            if (ContainsAny(rawLower, NonDamageRawKeywords)) return true;

            // Exclude stat-buff "bonus" fields (e.g. damageBonus, attackDamageBonus, apBonus) while preserving
            // genuine bonus-damage hits like adBonusDmg / bonusDamage.
            if (rawLower.IndexOf("bonus", StringComparison.Ordinal) >= 0)
            {
                bool isHitBonusDmg = rawLower.IndexOf("bonusdmg", StringComparison.Ordinal) >= 0
                    || rawLower.IndexOf("bonusdamage", StringComparison.Ordinal) >= 0
                    || rawLower.IndexOf("bonus_dmg", StringComparison.Ordinal) >= 0
                    || rawLower.IndexOf("bonus_damage", StringComparison.Ordinal) >= 0;
                if (!isHitBonusDmg) return true;
            }
            return false;
        }

        public static bool TryAggregateDirectDamage(List<EvaluatedDescExpr> exprs, out float curTotal, out float nextTotal, out int count)
        {
            curTotal = 0f;
            nextTotal = 0f;
            List<EvaluatedDescExpr> list = FindDirectDamageExpressions(exprs);
            count = list.Count;
            if (count == 0) return false;
            for (int i = 0; i < count; i++)
            {
                curTotal += Math.Max(0f, list[i].Current);
                nextTotal += Math.Max(0f, list[i].Next);
            }
            return curTotal > 0.0001f || nextTotal > 0.0001f;
        }

        private static bool ContainsAny(string text, string[] keywords)
        {
            if (string.IsNullOrEmpty(text)) return false;
            for (int i = 0; i < keywords.Length; i++)
            {
                if (text.IndexOf(keywords[i], StringComparison.Ordinal) >= 0) return true;
            }
            return false;
        }

        public static int InferElementFromTags(int tags)
        {
            int mask = tags & 15;
            switch (mask)
            {
                case 1: return 0; // Fire
                case 2: return 1; // Cold
                case 4: return 3; // Dark
                case 8: return 2; // Light
                default:
                    // Multi-element skills (e.g. St_R_Smite = Fire|Light = 9): return primary element instead of -1.
                    if ((mask & 1) != 0) return 0; // Fire
                    if ((mask & 2) != 0) return 1; // Cold
                    if ((mask & 8) != 0) return 2; // Light
                    if ((mask & 4) != 0) return 3; // Dark
                    return -1;
            }
        }

        public static bool TagsMatchElement(int tags, int elem)
        {
            if (elem == GemRegistry.ElementFire) return (tags & 1) != 0;
            if (elem == GemRegistry.ElementCold) return (tags & 2) != 0;
            if (elem == GemRegistry.ElementDark) return (tags & 4) != 0;
            if (elem == GemRegistry.ElementLight) return (tags & 8) != 0;
            return false;
        }

        private static string ExtractShortLabel(string raw, string context)
        {
            string lower = (raw ?? string.Empty).ToLowerInvariant();
            if (lower.IndexOf("damage", StringComparison.Ordinal) >= 0 || lower.IndexOf("dmg", StringComparison.Ordinal) >= 0) return Loc.T("伤害", "Damage");
            if (lower.IndexOf("heal", StringComparison.Ordinal) >= 0) return Loc.T("治疗", "Heal");
            if (lower.IndexOf("shield", StringComparison.Ordinal) >= 0) return Loc.T("护盾", "Barrier");
            if (lower.IndexOf("amp", StringComparison.Ordinal) >= 0) return Loc.T("增伤", "Amp");
            if (lower.IndexOf("reduction", StringComparison.Ordinal) >= 0 || lower.IndexOf("haste", StringComparison.Ordinal) >= 0) return Loc.T("冷却/急速", "CDR/Haste");
            if (lower.IndexOf("crit", StringComparison.Ordinal) >= 0) return Loc.T("暴击", "Crit");
            if (lower.IndexOf("armor", StringComparison.Ordinal) >= 0) return Loc.T("护甲", "Armor");
            if (!string.IsNullOrWhiteSpace(raw)) return raw;
            return Loc.T("数值", "Value");
        }

        private static float Clamp01(float v)
        {
            if (v < 0f) return 0f;
            if (v > 1f) return 1f;
            return v;
        }
    }
}
