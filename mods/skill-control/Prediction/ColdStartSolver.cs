using System;
using System.Collections.Generic;

namespace ShapeOfDreamsSkillControl
{
    public sealed class ColdStartGemSpec
    {
        public string Key;
        public string Name;
        public float FlatBonus;
        public float AmpFactor;
        public float RedFactor;
        public float Ratio;
        public float ProcProb;
        public float HealRatio;
        public float ShieldRatio;
        public bool IsGlobal;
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
        public float ShieldGranted;
        public int Events;
        public bool Complete;
    }

    public static class ColdStartSolver
    {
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

        private struct SimEvent
        {
            public int Kind; // 0 dmg, 1 heal, 2 shield
            public float Amount;
            public int Target; // 0 primary, 1 nearby
            public int Element; // -1 none, 0 Fire, 1 Cold, 2 Light, 3 Dark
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
                                SimEvent h = new SimEvent();
                                h.Kind = 1;
                                h.Amount = ev.Amount * g.HealRatio;
                                h.Target = 0;
                                h.Reacted = ev.Reacted | bit;
                                h.Modified = ev.Modified;
                                q.Add(h);
                            }
                        }
                    }
                }
                else if (ev.Kind == 1)
                {
                    result.SelfHealing += ev.Amount;
                    for (int i = 0; i < gems.Count; i++)
                    {
                        ColdStartGemSpec g = gems[i];
                        ulong bit = 1UL << i;
                        if ((ev.Reacted & bit) != 0 || g.ShieldRatio <= 0f) continue;
                        SimEvent s = new SimEvent();
                        s.Kind = 2;
                        s.Amount = ev.Amount * g.ShieldRatio;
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
            FinalStats stats)
        {
            ImpactReport report = new ImpactReport();
            report.Mode = PredictionMode.ColdStartModel;
            report.IsUpgrade = true;
            report.HeaderTitle = Loc.T("升级预估 · 理论模型", "Upgrade Impact · Cold-start");

            List<EvaluatedDescExpr> exprs = NativeExpressionEvaluator.ReadSkillExpressions(skill, curLevel, stats, nextLevel, stats);
            float curDmgSum, nextDmgSum;
            int dmgCount;
            bool hasDmg = TryAggregateDirectDamage(exprs, out curDmgSum, out nextDmgSum, out dmgCount);
            bool hasCdChange = curCooldown > 0.01f && nextCooldown > 0.01f && Math.Abs(nextCooldown - curCooldown) > 0.005f;
            if (hasCdChange)
            {
                report.CooldownChange = MetricChange.Create(Loc.T("冷却时间", "Cooldown"), MetricKind.Cooldown, curCooldown, nextCooldown);
            }

            if (hasDmg && curDmgSum > 0.001f)
            {
                int elem = InferElementFromTags((int)skill.tags);
                float elemAmp = ElementAmpMultiplier(elem, stats);
                List<ColdStartGemSpec> specs = BuildGemSpecs(hero, skill, null, 0, stats, null);
                bool twoTargets = HasSplash(specs);
                ColdStartHitResult curRes = SimulateHit(curDmgSum * elemAmp, elem, twoTargets, specs);
                ColdStartHitResult nextRes = SimulateHit(nextDmgSum * elemAmp, elem, twoTargets, specs);
                if (curRes.Complete && nextRes.Complete && curRes.TotalDamage > 0.001f)
                {
                    string hitLbl = dmgCount > 1
                        ? Loc.T("多段合计伤害（冷启动）", "Total hit sum (cold-start)")
                        : Loc.T("单次命中（含已建模精粹）", "Single hit (modeled build)");
                    report.PrimaryHit = MetricChange.Create(hitLbl, MetricKind.Damage, curRes.PrimaryDamage, nextRes.PrimaryDamage);
                    if (curCooldown > 0.01f && nextCooldown > 0.01f)
                    {
                        float curDps = curRes.TotalDamage / curCooldown;
                        float nextDps = nextRes.TotalDamage / nextCooldown;
                        report.CycleDpsChange = MetricChange.Create(Loc.T("理论循环 DPS", "Theoretical cycle DPS"), MetricKind.Dps, curDps, nextDps);
                        report.SlotOutputPercent = (nextDps - curDps) / curDps * 100f;
                    }
                    else
                    {
                        report.SlotOutputPercent = (nextRes.TotalDamage - curRes.TotalDamage) / curRes.TotalDamage * 100f;
                    }
                    if (nextRes.SelfHealing > 0.01f)
                        report.DetailMetrics.Add(MetricChange.Create(Loc.T("附带自疗", "Self heal"), MetricKind.Heal, curRes.SelfHealing, nextRes.SelfHealing));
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
            PlayerEpochSnapshot epoch)
        {
            ImpactReport report = new ImpactReport();
            report.Mode = PredictionMode.ColdStartModel;
            report.IsUpgrade = true;
            report.HeaderTitle = Loc.T("精粹预估 · 理论模型", "Essence Impact · Cold-start");

            SkillTrigger skill = gem.skill;
            List<EvaluatedDescExpr> exprs = NativeExpressionEvaluator.ReadGemExpressions(gem, curQ, projected.Current, nextQ, projected.Next);

            if (projected.HasAnyStatChange) AppendStatChanges(report, projected.Current, projected.Next);

            if (skill != null)
            {
                List<EvaluatedDescExpr> skillExprs = NativeExpressionEvaluator.ReadSkillExpressions(
                    skill, skill.level, projected.Current, skill.level, projected.Next);
                float cDmg, nDmg;
                int dmgCount;
                if (TryAggregateDirectDamage(skillExprs, out cDmg, out nDmg, out dmgCount) && cDmg > 0.001f)
                {
                    int elem = InferElementFromTags((int)skill.tags);
                    float eAmp0 = ElementAmpMultiplier(elem, projected.Current);
                    float eAmp1 = ElementAmpMultiplier(elem, projected.Next);
                    List<ColdStartGemSpec> curSpecs = BuildGemSpecs(hero, skill, gem, curQ, projected.Current, epoch);
                    List<ColdStartGemSpec> nextSpecs = BuildGemSpecs(hero, skill, gem, nextQ, projected.Next, epoch);
                    bool twoTargets = HasSplash(curSpecs) || HasSplash(nextSpecs);
                    ColdStartHitResult curRes = SimulateHit(cDmg * eAmp0, elem, twoTargets, curSpecs);
                    ColdStartHitResult nextRes = SimulateHit(nDmg * eAmp1, elem, twoTargets, nextSpecs);
                    if (curRes.Complete && nextRes.Complete && curRes.TotalDamage > 0.001f
                        && Math.Abs(nextRes.TotalDamage - curRes.TotalDamage) > 0.01f)
                    {
                        report.PrimaryHit = MetricChange.Create(Loc.T("绑定技能单次命中", "Bound hit total"), MetricKind.Damage, curRes.PrimaryDamage, nextRes.PrimaryDamage);
                        report.SlotOutputPercent = (nextRes.TotalDamage - curRes.TotalDamage) / curRes.TotalDamage * 100f;
                    }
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
            List<ColdStartGemSpec> specs = new List<ColdStartGemSpec>();
            if (hero == null || hero.Skill == null || hero.Skill.gems == null) return specs;
            foreach (KeyValuePair<GemLocation, Gem> pair in hero.Skill.gems)
            {
                Gem g = pair.Value;
                if (g == null) continue;
                string key = g.GetType().Name;
                bool sameSlot = g.skill == skill;
                if (!sameSlot && key != "Gem_E_Apathy") continue;

                int q = g == candidate ? candidateQuality : g.quality;
                int lvl = Math.Max(1, q) + 1;
                ColdStartGemSpec s = CreateGemSpec(g, key, lvl, stats, epoch);
                if (s != null) specs.Add(s);
            }
            return specs;
        }

        private static ColdStartGemSpec CreateGemSpec(Gem gem, string key, int lvl, FinalStats stats, PlayerEpochSnapshot epoch)
        {
            ColdStartGemSpec s = new ColdStartGemSpec();
            s.Key = key;
            float v, v2;

            switch (key)
            {
                case "Gem_C_Sulfur":
                    s.ConvertElement = 0;
                    if (NativeExpressionEvaluator.TryReadField(gem, null, "ampAmount", lvl, stats, out v)) s.AmpFactor = 1f + v;
                    return s;
                case "Gem_R_Abyss":
                    s.ConvertElement = 3;
                    return s;
                case "Gem_E_Inversion":
                    s.ConvertElement = -2;
                    if (NativeExpressionEvaluator.TryReadField(gem, null, "dmgAmp", lvl, stats, out v)) s.AmpFactor = 1f + v;
                    return s;
                case "Gem_C_Talc":
                    if (NativeExpressionEvaluator.TryReadField(gem, null, "addedDamage", lvl, stats, out v)) s.FlatBonus = v;
                    return s;
                case "Gem_C_Shatter":
                    if (NativeExpressionEvaluator.TryReadField(gem, null, "dmgAmp", lvl, stats, out v)) s.AmpFactor = 1f + v;
                    if (NativeExpressionEvaluator.TryReadField(gem, null, "dmgAmpLight", lvl, stats, out v2)) s.LightAmpOverride = 1f + v2;
                    return s;
                case "Gem_E_Overload":
                    if (NativeExpressionEvaluator.TryReadField(gem, null, "amp", lvl, stats, out v)) s.AmpFactor = 1f + v;
                    return s;
                case "Gem_E_Might":
                    if (NativeExpressionEvaluator.TryReadField(gem, null, "dmgAmpPerUnitHealth", lvl, stats, out v)
                        && NativeExpressionEvaluator.TryReadField(gem, null, "unitHealthAmount", lvl, stats, out v2)
                        && v2 > 0.001f)
                    {
                        s.AmpFactor = 1f + (stats.maxHealth / v2) * v * 0.01f;
                    }
                    return s;
                case "Gem_E_Umbra":
                    if (NativeExpressionEvaluator.TryReadField(gem, null, "dmgAmpCritConversionRatio", lvl, stats, out v))
                        s.AmpFactor = 1f + v * stats.critChance;
                    return s;
                case "Gem_E_Apathy":
                    s.IsGlobal = true;
                    if (NativeExpressionEvaluator.TryReadField(gem, null, "reducedDamageRatio", lvl, stats, out v))
                        s.RedFactor = Math.Max(0f, 1f - Clamp01(v));
                    return s;
                case "Gem_R_Lightweight":
                    if (NativeExpressionEvaluator.TryReadField(gem, null, "damageReduction", lvl, stats, out v))
                        s.RedFactor = Math.Max(0f, 1f - Clamp01(v));
                    return s;
                case "Gem_R_Slippery":
                    if (NativeExpressionEvaluator.TryReadField(gem, null, "dmgPerMoveSpeedRatio", lvl, stats, out v))
                        s.AmpFactor = 1f + Math.Max(0f, stats.movementSpeedMultiplier - 1f) * v;
                    return s;
                case "Gem_E_Blossom":
                    s.IsRepeatModifier = true;
                    if (NativeExpressionEvaluator.TryReadField(gem, null, "damageReduction", lvl, stats, out v))
                        s.RedFactor = Math.Max(0f, 1f - Clamp01(v));
                    return s;
                case "Gem_E_Clemency":
                    if (NativeExpressionEvaluator.TryReadField(gem, null, "conversionRatio", lvl, stats, out v)) s.HealRatio = v;
                    return s;
                case "Gem_C_Guidance":
                    if (NativeExpressionEvaluator.TryReadField(gem, null, "shieldRatio", lvl, stats, out v)) s.ShieldRatio = v;
                    return s;
                case "Gem_E_Pain":
                    s.IsAmountChain = true;
                    s.IsOtherTarget = true;
                    if (NativeExpressionEvaluator.TryReadField(gem, null, "damageRatio", lvl, stats, out v)) s.Ratio = v;
                    return s;
                case "Gem_R_Accuracy":
                    s.IsAmountChain = true;
                    s.IsOtherTarget = false;
                    if (NativeExpressionEvaluator.TryReadField(gem, null, "damageRatio", lvl, stats, out v)) s.Ratio = v;
                    return s;
                case "Gem_R_Ricochet":
                    s.IsAmountChain = true;
                    s.IsOtherTarget = true;
                    if (NativeExpressionEvaluator.TryReadField(null, "Ai_Gem_R_Ricochet", "ricochetRatio", lvl, stats, out v)) s.Ratio = v;
                    s.ProcProb = 1f - 1f / (1f + Math.Max(0, lvl - 1) * 0.01f);
                    return s;
                case "Gem_R_Glass":
                    if (NativeExpressionEvaluator.TryReadField(gem, null, "healByShieldRatio", lvl, stats, out v)) s.HealRatio = v;
                    return s;
                default:
                    {
                        GemUpgradeProfile prof = GemCatalogAnalyzer.Analyze(gem, lvl - 1, lvl - 1, stats, stats, epoch);
                        if (prof.CurModValue.HasValue)
                        {
                            if (prof.IsReductionMod) s.RedFactor = Math.Max(0f, 1f - Clamp01(prof.CurModValue.Value));
                            else s.AmpFactor = 1f + prof.CurModValue.Value;
                            return s;
                        }
                        return null;
                    }
            }
        }

        private static bool HasSplash(List<ColdStartGemSpec> specs)
        {
            for (int i = 0; i < specs.Count; i++) if (specs[i].IsAmountChain && specs[i].IsOtherTarget) return true;
            return false;
        }

        public static EvaluatedDescExpr FindSingleDirectDamage(List<EvaluatedDescExpr> exprs)
        {
            List<EvaluatedDescExpr> direct = FindDirectDamageExpressions(exprs);
            return direct.Count == 1 ? direct[0] : null;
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
                    || combined.IndexOf("received", StringComparison.Ordinal) >= 0
                    || rawLower.IndexOf("amp", StringComparison.Ordinal) >= 0)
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
            switch (tags & 15)
            {
                case 1: return 0; // Fire
                case 2: return 1; // Cold
                case 4: return 3; // Dark
                case 8: return 2; // Light
                default: return -1;
            }
        }

        private static float ElementAmpMultiplier(int element, FinalStats stats)
        {
            if (element == 0) return 1f + Math.Max(0f, stats.fireEffectAmp);
            if (element == 1) return 1f + Math.Max(0f, stats.coldEffectAmp);
            if (element == 2) return 1f + Math.Max(0f, stats.lightEffectAmp);
            if (element == 3) return 1f + Math.Max(0f, stats.darkEffectAmp);
            return 1f;
        }

        private static void AppendStatChanges(ImpactReport r, FinalStats a, FinalStats b)
        {
            if (Math.Abs(b.attackDamage - a.attackDamage) > 0.05f)
                r.StatChanges.Add(MetricChange.Create(Loc.T("攻击力", "Attack Damage"), MetricKind.Stat, a.attackDamage, b.attackDamage));
            if (Math.Abs(b.abilityPower - a.abilityPower) > 0.05f)
                r.StatChanges.Add(MetricChange.Create(Loc.T("法术强度", "Ability Power"), MetricKind.Stat, a.abilityPower, b.abilityPower));
            if (Math.Abs(b.maxHealth - a.maxHealth) > 0.5f)
                r.StatChanges.Add(MetricChange.Create(Loc.T("最大生命", "Max Health"), MetricKind.Stat, a.maxHealth, b.maxHealth));
            if (Math.Abs(b.critChance - a.critChance) > 0.001f)
                r.StatChanges.Add(MetricChange.Create(Loc.T("暴击率", "Crit Chance"), MetricKind.Percent, a.critChance, b.critChance));
            if (Math.Abs(b.abilityHaste - a.abilityHaste) > 0.1f)
                r.StatChanges.Add(MetricChange.Create(Loc.T("记忆急速", "Ability Haste"), MetricKind.Stat, a.abilityHaste, b.abilityHaste));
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
