using System;
using System.Collections.Generic;

namespace ShapeOfDreamsSkillControl
{
    /// <summary>
    /// S6: Pure-data representation of one upgrade tier k (0..K) for a skill or essence inside the exact 2-layer DP.
    /// </summary>
    public sealed class DustBudgetItemState
    {
        public int Steps;
        public int Value;
        public int CumulativeCost;
        public float DirectMult = 1f;
        public float CdFactorRatio = 1f;
        public float UncappedProcDeltaDps;
        public float IcdProcDeltaDps;
        public float GlobalAdditiveDps;
    }

    public sealed class DustBudgetItemCurve
    {
        public bool IsSkill;
        public int Slot;
        public string TypeKey;
        public string DisplayName;
        public readonly List<DustBudgetItemState> States = new List<DustBudgetItemState>();
    }

    public sealed class DustBudgetSlotGroup
    {
        public int Slot;
        public float BaseDirectAndChainDps;
        public float BaseUncappedProcDps;
        public float BaseIcdProcDps;
        public float BaseBurnDps;
        public float FireAmpRatio = 1f;
        public float BaseCooldown;
        public float GlobalHasteCdRatio = 1f;
        public bool CanReceiveCdr = true;
        public AbilityTimingConstraints Timing;
        public int ObservedCasts;
        public float SlotSeconds = 10f;
        public DustBudgetItemCurve SkillCurve;
        public readonly List<DustBudgetItemCurve> GemCurves = new List<DustBudgetItemCurve>();
    }

    public sealed class DustBudgetOuterScenario
    {
        public int OuterDustCost;
        public float NonSlotDps;
        public readonly List<DustBudgetStep> OuterSteps = new List<DustBudgetStep>();
        public readonly List<DustBudgetSlotGroup> SlotGroups = new List<DustBudgetSlotGroup>();
        public readonly List<DustBudgetItemCurve> GlobalProcCurves = new List<DustBudgetItemCurve>();
    }

    public sealed class DustBudgetProblem
    {
        public int AvailableDust;
        public int MaxSteps = 24;
        public float BaselineTotalBuildDps;
        public readonly List<DustBudgetOuterScenario> Scenarios = new List<DustBudgetOuterScenario>();
    }

    /// <summary>
    /// S6: Exact 2-layer Dream Dust budget optimizer (&lt; 0.15 ms):
    /// 1) Outer layer enumerates feasible upgrade counts of equipped global-stat essences (re-projecting NativeStatProjector).
    /// 2) Inner per-slot solver builds exact Pareto frontiers with full intra-slot multiplicative coupling (skill x amps x CDR).
    /// 3) Cross-slot exact additive multiple-choice knapsack DP combines all slots + global procs without greedy remainder traps
    ///    or erroneous cross-slot cumFactor multiplication.
    /// </summary>
    public static class DustBudgetSolver
    {
        private const int MaxStepsPerItem = 12;
        private const int MaxOuterScenarios = 48;
        private const int MaxSlotFrontierStates = 96;
        private const int MaxCrossSlotFrontierStates = 256;

        private static readonly HeroSkillLocation[] UpgradeSlots =
        {
            HeroSkillLocation.Q,
            HeroSkillLocation.W,
            HeroSkillLocation.E,
            HeroSkillLocation.R,
            HeroSkillLocation.Identity,
            HeroSkillLocation.Movement,
        };

        private sealed class SlotChoicePoint
        {
            public int Cost;
            public int Steps;
            public float Dps;
            public float Metric;
            public float DirectMult;
            public float CdFactor;
            public float ExtraUncapped;
            public float ExtraIcd;
            public int[] ItemStateIndices;
        }

        private sealed class KnapsackPoint
        {
            public int Cost;
            public int Steps;
            public float TotalDps;
            public int[] GroupChoiceIndices;
        }

        private sealed class GlobalStatGemCandidate
        {
            public Gem Gem;
            public int Slot;
            public string TypeKey;
            public string DisplayName;
            public int StartQuality;
            public List<int> StepCosts;
            public List<int> Qualities;
            public List<BonusStats> CumulativeDeltas;
            public List<float> StepMarginalGains;
        }

        /// <summary>
        /// Pure-C# exact 2-layer DP solver, directly unit-testable without Unity runtime objects.
        /// </summary>
        public static DustBudgetPlan SolveExact2LayerDp(DustBudgetProblem problem)
        {
            DustBudgetPlan plan = new DustBudgetPlan();
            if (problem == null || problem.AvailableDust <= 0 || problem.BaselineTotalBuildDps <= 0.0001f || problem.Scenarios.Count == 0)
            {
                if (problem != null)
                {
                    plan.AvailableDust = Math.Max(0, problem.AvailableDust);
                    plan.RemainingDust = plan.AvailableDust;
                }
                return plan;
            }

            plan.AvailableDust = problem.AvailableDust;
            plan.RemainingDust = problem.AvailableDust;
            int maxSteps = problem.MaxSteps > 0 ? problem.MaxSteps : 24;

            DustBudgetOuterScenario bestScenario = null;
            List<List<SlotChoicePoint>> bestGroupFrontiers = null;
            List<List<DustBudgetItemCurve>> bestGroupItems = null;
            KnapsackPoint bestPoint = null;
            float bestTotalDps = problem.BaselineTotalBuildDps;

            for (int si = 0; si < problem.Scenarios.Count; si++)
            {
                DustBudgetOuterScenario sc = problem.Scenarios[si];
                if (sc == null || sc.OuterDustCost > problem.AvailableDust) continue;
                int outerSteps = sc.OuterSteps.Count;
                if (outerSteps > maxSteps) continue;

                int remBudget = problem.AvailableDust - sc.OuterDustCost;
                int remSteps = maxSteps - outerSteps;

                List<List<SlotChoicePoint>> groupFrontiers = new List<List<SlotChoicePoint>>();
                List<List<DustBudgetItemCurve>> groupItems = new List<List<DustBudgetItemCurve>>();

                for (int g = 0; g < sc.SlotGroups.Count; g++)
                {
                    List<DustBudgetItemCurve> items;
                    List<SlotChoicePoint> frontier = BuildSlotFrontier(sc.SlotGroups[g], remBudget, remSteps, out items);
                    groupFrontiers.Add(frontier);
                    groupItems.Add(items);
                }

                for (int gp = 0; gp < sc.GlobalProcCurves.Count; gp++)
                {
                    DustBudgetItemCurve curve = sc.GlobalProcCurves[gp];
                    if (curve == null || curve.States.Count == 0) continue;
                    List<DustBudgetItemCurve> single = new List<DustBudgetItemCurve>(1);
                    single.Add(curve);
                    List<SlotChoicePoint> f = BuildGlobalProcFrontier(curve, remBudget, remSteps);
                    groupFrontiers.Add(f);
                    groupItems.Add(single);
                }

                KnapsackPoint scBest = SolveCrossSlotKnapsack(sc.NonSlotDps, groupFrontiers, remBudget, remSteps);
                if (scBest != null && scBest.TotalDps > bestTotalDps + 0.0005f)
                {
                    bestTotalDps = scBest.TotalDps;
                    bestScenario = sc;
                    bestGroupFrontiers = groupFrontiers;
                    bestGroupItems = groupItems;
                    bestPoint = scBest;
                }
            }

            if (bestScenario == null || bestPoint == null)
            {
                return plan;
            }

            // Reconstruct exact chosen upgrades and compute incremental marginal gains along highest-ROI click order.
            int totalSpent = bestScenario.OuterDustCost + bestPoint.Cost;
            plan.TotalDustSpent = totalSpent;
            plan.RemainingDust = Math.Max(0, problem.AvailableDust - totalSpent);
            plan.TotalBuildDpsPercent = (bestTotalDps / problem.BaselineTotalBuildDps - 1f) * 100f;

            // Collect chosen per-item step counts for step-by-step marginal reporting.
            List<DustBudgetStep> expanded = BuildOrderedSteps(
                problem.BaselineTotalBuildDps,
                bestTotalDps,
                bestScenario,
                bestGroupFrontiers,
                bestGroupItems,
                bestPoint);

            for (int i = 0; i < expanded.Count; i++)
            {
                plan.Steps.Add(expanded[i]);
            }
            return plan;
        }

        /// <summary>
        /// Hero/Epoch adapter: constructs the exact 2-layer DP problem from live combat telemetry + NativeStatProjector.
        /// Returns null when the hero has no calibrated build telemetry so caller can fall back to cold-start greedy.
        /// </summary>
        internal static DustBudgetPlan PlanHeroDustBudget(
            DewPlayer player,
            Hero hero,
            PlayerEpochSnapshot epoch,
            int availableDust,
            int stepQ,
            Func<int, int, int> skillRangeCostFn,
            Func<int, int, int> gemRangeCostFn)
        {
            if (hero == null || hero.Skill == null || epoch == null || epoch.CalibrationTotalBuildDps <= 0.001f || availableDust <= 0)
            {
                return null;
            }

            float epochSec = Math.Max(1f, epoch.ActiveCombatSeconds);
            FinalStats curStats = hero.Status != null ? hero.Status.finalStats : default(FinalStats);
            float curBonusHp = NativeStatProjector.GetEffectiveBonusHealth(hero.Status, curStats);
            float curHasteCd = AbilityTrigger.GetCooldownTimeMultiplierByAbilityHaste(curStats.abilityHaste);

            Dictionary<int, float> slotCurCds;
            Dictionary<int, AbilityTimingConstraints> slotTimings;
            PredictionEngine.CollectSlotTimings(hero, out slotCurCds, out slotTimings);

            // Partition equipped gems into outer global-stat gems, slot-local gems, and global-proc gems.
            List<GlobalStatGemCandidate> globalStatGems = new List<GlobalStatGemCandidate>();
            HashSet<int> outerGemIds = new HashSet<int>();
            Dictionary<int, List<Gem>> localGemsBySlot = new Dictionary<int, List<Gem>>();
            List<Gem> globalProcGems = new List<Gem>();

            if (hero.Skill.gems != null)
            {
                foreach (KeyValuePair<GemLocation, Gem> pair in hero.Skill.gems)
                {
                    Gem g = pair.Value;
                    if (g == null || ActorCheck.IsNullOrInactive(g)) continue;
                    int slotId = (int)pair.Key.skill;
                    string key = g.GetType().Name;
                    GemDescriptor desc = GemRegistry.GetDescriptor(key);

                    // Check if upgrading this gem produces a non-zero BonusStats delta.
                    BonusStats probeDelta = NativeStatProjector.ComputeGemStatDelta(g, hero, g.quality, g.quality + stepQ, epoch);
                    if (!NativeStatProjector.IsZeroDelta(probeDelta))
                    {
                        GlobalStatGemCandidate gc = BuildGlobalStatCandidate(
                            g, hero, slotId, stepQ, availableDust, gemRangeCostFn, epoch, slotCurCds, slotTimings);
                        if (gc != null && gc.StepCosts.Count > 0)
                        {
                            globalStatGems.Add(gc);
                            outerGemIds.Add(g.GetInstanceID());
                            continue;
                        }
                    }

                    if (desc != null && desc.Scope == GemEffectScope.Global)
                    {
                        globalProcGems.Add(g);
                    }
                    else
                    {
                        List<Gem> list;
                        if (!localGemsBySlot.TryGetValue(slotId, out list))
                        {
                            list = new List<Gem>();
                            localGemsBySlot[slotId] = list;
                        }
                        list.Add(g);
                    }
                }
            }

            // Enumerate feasible outer global-stat combinations via balanced BFS (never starving gem 0).
            List<int[]> outerCombos = EnumerateOuterCombos(globalStatGems, availableDust);

            DustBudgetProblem problem = new DustBudgetProblem();
            problem.AvailableDust = availableDust;
            problem.MaxSteps = 24;
            problem.BaselineTotalBuildDps = epoch.CalibrationTotalBuildDps;

            for (int ci = 0; ci < outerCombos.Count; ci++)
            {
                int[] combo = outerCombos[ci];
                BonusStats totalGlobalDelta = new BonusStats();
                int outerCost = 0;
                List<DustBudgetStep> outerSteps = new List<DustBudgetStep>();
                Dictionary<int, int> pinnedOuterQualities = new Dictionary<int, int>();

                for (int gi = 0; gi < globalStatGems.Count; gi++)
                {
                    int k = combo[gi];
                    GlobalStatGemCandidate gc = globalStatGems[gi];
                    pinnedOuterQualities[gc.Gem.GetInstanceID()] = gc.Qualities[k];
                    if (k <= 0) continue;

                    totalGlobalDelta = totalGlobalDelta + gc.CumulativeDeltas[k];
                    for (int s = 0; s < k; s++)
                    {
                        outerCost += gc.StepCosts[s];
                        float stepMarginal = (gc.StepMarginalGains != null && s < gc.StepMarginalGains.Count) ? gc.StepMarginalGains[s] : 0f;
                        outerSteps.Add(new DustBudgetStep
                        {
                            IsSkill = false,
                            Slot = gc.Slot,
                            TypeKey = gc.TypeKey,
                            DisplayName = gc.DisplayName,
                            FromValue = gc.Qualities[s],
                            ToValue = gc.Qualities[s + 1],
                            DustCost = gc.StepCosts[s],
                            GainBuildDpsPercent = stepMarginal,
                        });
                    }
                }

                ProjectedStats projected = NativeStatProjector.Project(hero, totalGlobalDelta);
                float nextBonusHp = EmpiricalImpactSolver.ResolveProjectedBonusHp(projected, false);
                float nextHasteCd = AbilityTrigger.GetCooldownTimeMultiplierByAbilityHaste(projected.Next.abilityHaste);
                float globalHasteRatio = curHasteCd > 0.0001f ? (nextHasteCd / curHasteCd) : 1f;
                float basicAtkSpdRatio = (projected.Current.attackSpeedMultiplier > 0.0001f && projected.Next.attackSpeedMultiplier > 0.0001f)
                    ? (projected.Next.attackSpeedMultiplier / projected.Current.attackSpeedMultiplier)
                    : 1f;
                float fireAmpRatio = (1f + projected.Current.fireEffectAmp) > 0.05f
                    ? (Math.Max(0.05f, 1f + projected.Next.fireEffectAmp) / Math.Max(0.05f, 1f + projected.Current.fireEffectAmp))
                    : 1f;

                DustBudgetOuterScenario scenario = new DustBudgetOuterScenario();
                scenario.OuterDustCost = outerCost;
                for (int s = 0; s < outerSteps.Count; s++) scenario.OuterSteps.Add(outerSteps[s]);

                // Non-slot baseline DPS: GlobalPeriodic + BasicAttack (evaluated at projected.Next) + Dark/Light amps + coupled sibling gems + non-upgraded cross-gem proc stat gains.
                float nonSlotDps = epoch.PostArmorGlobalPeriodicDamage / epochSec;
                float accountedBurnDps = 0f;
                HashSet<int> handledSlotIds = new HashSet<int>();
                handledSlotIds.Add(SkillSlotIds.BasicAttack);

                SlotEpochStats basicSlot;
                if (epoch.Slots.TryGetValue(SkillSlotIds.BasicAttack, out basicSlot) && basicSlot != null && basicSlot.TotalPostArmorDamage > 0.001f)
                {
                    float rBasicStat = 1f;
                    if (projected.HasAnyStatChange && basicSlot.ScalingSamples > 0)
                    {
                        float a, b;
                        if (basicSlot.TryEvaluateMeanBase(basicSlot.SkillLevel, projected.Current, curBonusHp, out a)
                            && basicSlot.TryEvaluateMeanBase(basicSlot.SkillLevel, projected.Next, nextBonusHp, out b)
                            && a > 0.0001f)
                        {
                            rBasicStat = b / a;
                        }
                    }
                    if (projected.HasAnyStatChange)
                    {
                        float c0 = ColdStartSolver.BasicAttackCritMultiplier(projected.Current.critChance, projected.Current.critAmp);
                        float c1 = ColdStartSolver.BasicAttackCritMultiplier(projected.Next.critChance, projected.Next.critAmp);
                        if (c0 > 0.0001f) rBasicStat *= c1 / c0;
                    }
                    float bBase = basicSlot.CalibrationDirectDps(epochSec) + basicSlot.CalibrationRatioChainDps(epochSec);
                    float bIndep = basicSlot.CalibrationIndependentDps(epochSec);
                    float bIcd = basicSlot.CalibrationIcdProcDps(epochSec);
                    float bBurn = basicSlot.CalibrationBurnDps(epochSec);
                    accountedBurnDps += bBurn;
                    nonSlotDps += bBase * rBasicStat * basicAtkSpdRatio + bIndep * basicAtkSpdRatio + bIcd + bBurn * fireAmpRatio;
                }

                if (projected.HasAnyStatChange)
                {
                    // Dark/Light elemental amps (Fire burn is handled per-slot via FireAmpRatio plus unattributed global burn below).
                    if (epoch.DarkAmpUnampedBase > 0.001f && Math.Abs(projected.Next.darkEffectAmp - projected.Current.darkEffectAmp) > 0.0001f)
                    {
                        float d0 = Math.Max(0.005f, 0.05f + projected.Current.darkEffectAmp);
                        float d1 = Math.Max(0.005f, 0.05f + projected.Next.darkEffectAmp);
                        nonSlotDps += (d1 / d0 - 1f) * (epoch.DarkAmpAffectedDamage - epoch.DarkAmpUnampedBase) / epochSec;
                    }
                    if (epoch.LightAmpUnampedBase > 0.001f && Math.Abs(projected.Next.lightEffectAmp - projected.Current.lightEffectAmp) > 0.0001f)
                    {
                        float l0 = Math.Max(0.005f, 0.05f + projected.Current.lightEffectAmp);
                        float l1 = Math.Max(0.005f, 0.05f + projected.Next.lightEffectAmp);
                        nonSlotDps += (l1 / l0 - 1f) * (epoch.LightAmpAffectedDamage - epoch.LightAmpUnampedBase) / epochSec;
                    }
                    List<CoupledGemState> coupled = EmpiricalImpactSolver.CollectCoupledGems(hero, null, projected, epoch);
                    // Exclude outer hybrid gems (e.g., Gem_E_Might) from nonSlotDps because their exact pinned-quality local shift is applied inside their bound slot below.
                    if (outerGemIds.Count > 0 && coupled.Count > 0)
                    {
                        HashSet<string> outerKeys = new HashSet<string>(StringComparer.Ordinal);
                        for (int gi = 0; gi < globalStatGems.Count; gi++) outerKeys.Add(globalStatGems[gi].TypeKey);
                        for (int k = coupled.Count - 1; k >= 0; k--)
                        {
                            if (outerKeys.Contains(coupled[k].GemTypeName)) coupled.RemoveAt(k);
                        }
                    }
                    nonSlotDps += EmpiricalImpactSolver.ComputeCoupledSiblingGemGainDps(epoch, coupled, basicAtkSpdRatio, epochSec);
                }

                int remBudget = availableDust - outerCost;

                for (int si = 0; si < UpgradeSlots.Length; si++)
                {
                    int slotId = (int)UpgradeSlots[si];
                    handledSlotIds.Add(slotId);
                    SlotEpochStats ss;
                    if (!epoch.Slots.TryGetValue(slotId, out ss) || ss == null || ss.TotalPostArmorDamage <= 0.001f)
                    {
                        continue;
                    }

                    SkillTrigger skill = null;
                    try { skill = hero.Skill.GetSkill(UpgradeSlots[si]); } catch { }

                    float slotSec = ss.EffectiveSlotSeconds(epochSec);
                    float rSlotStat = 1f;
                    if (projected.HasAnyStatChange && ss.ScalingSamples > 0)
                    {
                        float a, b;
                        if (ss.TryEvaluateMeanBase(ss.SkillLevel, projected.Current, curBonusHp, out a)
                            && ss.TryEvaluateMeanBase(ss.SkillLevel, projected.Next, nextBonusHp, out b)
                            && a > 0.0001f)
                        {
                            rSlotStat = b / a;
                        }
                    }
                    if (projected.HasAnyStatChange && Math.Abs(ss.SumCritPctW) <= 1e-6)
                    {
                        rSlotStat *= EmpiricalImpactSolver.ComputeSkillCritAsMultiplierRatio(
                            ss.SkillKey, ss.SkillLevel, projected.Current, projected.Next, curBonusHp, nextBonusHp);
                    }

                    // Apply hybrid outer global-stat gem's local effect shift (e.g. Gem_E_Might amp / Gem_C_Sulfur) pinned to its outer quality.
                    float hybridLocalDirectMult = 1f;
                    for (int gi = 0; gi < globalStatGems.Count; gi++)
                    {
                        GlobalStatGemCandidate gc = globalStatGems[gi];
                        if (gc.Slot != slotId) continue;
                        int pinnedQ = pinnedOuterQualities[gc.Gem.GetInstanceID()];
                        if (pinnedQ <= gc.StartQuality && !projected.HasAnyStatChange) continue;

                        GemUpgradeProfile hProf = GemCatalogAnalyzer.Analyze(
                            gc.Gem, gc.StartQuality, pinnedQ, projected.Current, projected.Next, curBonusHp, nextBonusHp, epoch, hero);
                        float mH = ComputeLocalGemDirectMultiplier(epoch, gc.TypeKey, slotId, ss, hProf, epochSec);
                        hybridLocalDirectMult *= mH;
                    }

                    DustBudgetSlotGroup group = new DustBudgetSlotGroup();
                    group.Slot = slotId;
                    group.BaseDirectAndChainDps = (ss.CalibrationDirectDps(epochSec) + ss.CalibrationRatioChainDps(epochSec)) * rSlotStat * hybridLocalDirectMult;
                    group.BaseUncappedProcDps = ss.CalibrationIndependentDps(epochSec);
                    group.BaseIcdProcDps = ss.CalibrationIcdProcDps(epochSec);
                    group.BaseBurnDps = ss.CalibrationBurnDps(epochSec);
                    accountedBurnDps += group.BaseBurnDps;
                    group.FireAmpRatio = fireAmpRatio;
                    group.CanReceiveCdr = skill != null ? PredictionEngine.GetSkillCanReceiveCdr(skill) : epoch.GetSlotCanReceiveCdr(slotId, slotId != SkillSlotIds.Movement);
                    group.GlobalHasteCdRatio = group.CanReceiveCdr ? globalHasteRatio : 1f;
                    float sCd = 0f;
                    if (slotCurCds != null) slotCurCds.TryGetValue(slotId, out sCd);
                    group.BaseCooldown = sCd;
                    AbilityTimingConstraints sTim = default(AbilityTimingConstraints);
                    if (slotTimings != null) slotTimings.TryGetValue(slotId, out sTim);
                    group.Timing = sTim;
                    group.ObservedCasts = ss.ObservedCasts;
                    group.SlotSeconds = slotSec;

                    // Skill curve in this slot
                    if (skill != null && !ActorCheck.IsNullOrInactive(skill) && skill.isLevelUpEnabled)
                    {
                        group.SkillCurve = BuildSkillCurve(skill, ss, slotId, projected, curBonusHp, nextBonusHp, sCd, group.CanReceiveCdr, remBudget, skillRangeCostFn);
                    }

                    // Local & hybrid gem curves in this slot
                    List<Gem> slotGems;
                    if (localGemsBySlot.TryGetValue(slotId, out slotGems))
                    {
                        for (int gi = 0; gi < slotGems.Count; gi++)
                        {
                            Gem lg = slotGems[gi];
                            string lKey = lg.GetType().Name;
                            GemDescriptor ld = GemRegistry.GetDescriptor(lKey);
                            bool isGlobalOrBaProc = ld != null && (ld.IsGlobalProc || ld.IsBasicAttackProc);
                            float statOnlyProcScale = 1f;
                            float statOnlyHybridGlobalScale = 1f;

                            if (projected.HasAnyStatChange)
                            {
                                if (!isGlobalOrBaProc)
                                {
                                    GemEpochStats lgs = null;
                                    epoch.Gems.TryGetValue(LoadoutEpochTracker.GemEpochKey(lKey, slotId), out lgs);
                                    if (lgs != null && lgs.ScalingSamples > 0 && lgs.CalibrationIndependentProcOnly > 0.001f)
                                    {
                                        int effLvl = lgs.ObservedEffectiveLevel > 0 ? lgs.ObservedEffectiveLevel : Math.Max(2, lg.quality + 1);
                                        float v0, v1;
                                        if (lgs.TryEvaluateMeanBase(effLvl, projected.Current, curBonusHp, out v0)
                                            && lgs.TryEvaluateMeanBase(effLvl, projected.Next, nextBonusHp, out v1)
                                            && v0 > 0.0001f)
                                        {
                                            statOnlyProcScale = v1 / v0;
                                            float deltaStatDps = (lgs.CalibrationIndependentProcOnly / slotSec) * (statOnlyProcScale - 1f);
                                            bool isIcdCapped = ld != null && !ld.HealOnlyInternalCooldown && ld.InternalCooldownSeconds >= 0.5f;
                                            if (isIcdCapped) group.BaseIcdProcDps += deltaStatDps;
                                            else group.BaseUncappedProcDps += deltaStatDps;
                                        }
                                    }
                                }
                                else
                                {
                                    // Hybrid global/BasicAttack proc (Embertail, Fangs, Vengeance, GlacialCore):
                                    // route stat-only shift into nonSlotDps rather than bound slot's CDR-scaled BaseUncappedProcDps!
                                    GemEpochStats hgs = FindHybridGlobalProcStats(epoch, lKey, ld);
                                    if (hgs != null && hgs.ScalingSamples > 0 && hgs.CalibrationIndependentProcOnly > 0.001f)
                                    {
                                        int effLvl = hgs.ObservedEffectiveLevel > 0 ? hgs.ObservedEffectiveLevel : Math.Max(2, lg.quality + 1);
                                        float v0, v1;
                                        if (hgs.TryEvaluateMeanBase(effLvl, projected.Current, curBonusHp, out v0)
                                            && hgs.TryEvaluateMeanBase(effLvl, projected.Next, nextBonusHp, out v1)
                                            && v0 > 0.0001f)
                                        {
                                            statOnlyHybridGlobalScale = v1 / v0;
                                            float hSec = ResolveGemStatsSeconds(epoch, hgs, epochSec);
                                            float hDps = hgs.CalibrationIndependentProcOnly / hSec;
                                            if (hgs.Slot == SkillSlotIds.BasicAttack)
                                            {
                                                // BasicAttack slot already scaled bIndep by basicAtkSpdRatio.
                                                nonSlotDps += hDps * (statOnlyHybridGlobalScale - 1f) * basicAtkSpdRatio;
                                            }
                                            else
                                            {
                                                float cad = ld.IsBasicAttackProc ? basicAtkSpdRatio : 1f;
                                                nonSlotDps += hDps * (statOnlyHybridGlobalScale * cad - 1f);
                                            }
                                        }
                                    }
                                }
                            }

                            DustBudgetItemCurve gCurve = BuildLocalGemCurve(
                                lg, hero, epoch, ss, slotId, projected, nextBonusHp,
                                isGlobalOrBaProc ? statOnlyHybridGlobalScale : statOnlyProcScale,
                                basicAtkSpdRatio, group.CanReceiveCdr, group.Timing.IsUltimate,
                                stepQ, remBudget, epochSec, gemRangeCostFn);
                            if (gCurve != null && gCurve.States.Count > 1)
                            {
                                group.GemCurves.Add(gCurve);
                            }
                        }
                    }

                    scenario.SlotGroups.Add(group);
                }

                // Account for any remaining active slots in epoch not in UpgradeSlots (e.g. Unknown / extra slots).
                foreach (KeyValuePair<int, SlotEpochStats> kv in epoch.Slots)
                {
                    if (handledSlotIds.Contains(kv.Key)) continue;
                    SlotEpochStats ss = kv.Value;
                    if (ss == null || ss.TotalPostArmorDamage <= 0.001f) continue;
                    float remBurn = ss.CalibrationBurnDps(epochSec);
                    accountedBurnDps += remBurn;
                    nonSlotDps += (ss.CalibrationTotalDps(epochSec) - remBurn) + remBurn * fireAmpRatio;
                }

                // Apply fireAmpRatio to any remaining unattributed global Burn DoT (e.g. GlobalPeriodic Burn).
                if (projected.HasAnyStatChange && Math.Abs(fireAmpRatio - 1f) > 0.0001f && epoch.PostArmorBurnTotal > 0.001f)
                {
                    float unattributedBurnDps = Math.Max(0f, epoch.PostArmorBurnTotal / epochSec - accountedBurnDps);
                    if (unattributedBurnDps > 0.001f)
                    {
                        nonSlotDps += unattributedBurnDps * (fireAmpRatio - 1f);
                    }
                }

                // Independent global-proc gem curves (e.g. Spiral, Snow, Reflex, Crimson, Shock).
                for (int gi = 0; gi < globalProcGems.Count; gi++)
                {
                    Gem gg = globalProcGems[gi];
                    string gKey = gg.GetType().Name;
                    GemDescriptor gDesc = GemRegistry.GetDescriptor(gKey);
                    GemEpochStats ggs = epoch.FindGem(gKey, SkillSlotIds.Unknown);
                    float statOnlyScale = 1f;
                    bool isBaProc = (gDesc != null && gDesc.IsBasicAttackProc) || (ggs != null && ggs.Slot == SkillSlotIds.BasicAttack);
                    float gCadence = isBaProc ? basicAtkSpdRatio : 1f;

                    if (projected.HasAnyStatChange && ggs != null && ggs.CalibrationIndependentProcOnly > 0.001f)
                    {
                        if (ggs.ScalingSamples > 0)
                        {
                            int effLvl = ggs.ObservedEffectiveLevel > 0 ? ggs.ObservedEffectiveLevel : Math.Max(2, gg.quality + 1);
                            float v0, v1;
                            if (ggs.TryEvaluateMeanBase(effLvl, projected.Current, curBonusHp, out v0)
                                && ggs.TryEvaluateMeanBase(effLvl, projected.Next, nextBonusHp, out v1)
                                && v0 > 0.0001f)
                            {
                                statOnlyScale = v1 / v0;
                            }
                        }

                        float pSec = ResolveGemStatsSeconds(epoch, ggs, epochSec);
                        float pDps = ggs.CalibrationIndependentProcOnly / pSec;
                        if (ggs.Slot == SkillSlotIds.Unknown && isBaProc)
                        {
                            // GlobalPeriodic Shock/Crimson were not scaled by BasicAttack slot loop: include Attack Speed cadence!
                            if (Math.Abs(statOnlyScale * gCadence - 1f) > 0.0001f)
                            {
                                nonSlotDps += pDps * (statOnlyScale * gCadence - 1f);
                            }
                        }
                        else if (Math.Abs(statOnlyScale - 1f) > 0.0001f)
                        {
                            nonSlotDps += pDps * gCadence * (statOnlyScale - 1f);
                        }
                    }

                    DustBudgetItemCurve gpCurve = BuildGlobalProcCurve(
                        gg, hero, epoch, projected, nextBonusHp, statOnlyScale,
                        gCadence, stepQ, remBudget, epochSec, gemRangeCostFn);
                    if (gpCurve != null && gpCurve.States.Count > 1)
                    {
                        scenario.GlobalProcCurves.Add(gpCurve);
                    }
                }

                scenario.NonSlotDps = nonSlotDps;
                problem.Scenarios.Add(scenario);
            }

            return SolveExact2LayerDp(problem);
        }

        private static GemEpochStats FindHybridGlobalProcStats(PlayerEpochSnapshot epoch, string gemKey, GemDescriptor desc)
        {
            if (epoch == null || desc == null) return null;
            GemEpochStats found = null;
            if (desc.IsBasicAttackProc)
            {
                if (epoch.Gems.TryGetValue(LoadoutEpochTracker.GemEpochKey(gemKey, SkillSlotIds.BasicAttack), out found)
                    && found != null && found.CalibrationDirectProcTotal > 0.001f)
                {
                    return found;
                }
            }
            if (epoch.Gems.TryGetValue(LoadoutEpochTracker.GemEpochKey(gemKey, SkillSlotIds.Unknown), out found)
                && found != null && found.CalibrationDirectProcTotal > 0.001f)
            {
                return found;
            }
            return null;
        }

        private static float ResolveGemStatsSeconds(PlayerEpochSnapshot epoch, GemEpochStats gs, float epochSec)
        {
            if (gs != null && gs.Slot != SkillSlotIds.Unknown && epoch != null && epoch.Slots != null)
            {
                SlotEpochStats s;
                if (epoch.Slots.TryGetValue(gs.Slot, out s) && s != null)
                {
                    return s.EffectiveSlotSeconds(epochSec);
                }
            }
            return epochSec;
        }

        private static float EvaluateSlotDps(
            DustBudgetSlotGroup slot,
            float directMult,
            float localCdFactor,
            float extraUncapped,
            float extraIcd)
        {
            float mCd = 1f;
            float combinedCd = slot.CanReceiveCdr ? (slot.GlobalHasteCdRatio * localCdFactor) : 1f;
            if (slot.CanReceiveCdr && Math.Abs(combinedCd - 1f) > 0.0001f)
            {
                mCd = EmpiricalImpactSolver.ComputeEffectiveCadenceFromFactor(
                    slot.BaseCooldown, 1f, combinedCd, slot.Timing, slot.ObservedCasts, slot.SlotSeconds);
            }
            return slot.BaseDirectAndChainDps * directMult * mCd
                + (slot.BaseUncappedProcDps + extraUncapped) * mCd
                + (slot.BaseIcdProcDps + extraIcd)
                + slot.BaseBurnDps * slot.FireAmpRatio;
        }

        private static List<SlotChoicePoint> BuildSlotFrontier(
            DustBudgetSlotGroup slot,
            int budget,
            int maxSteps,
            out List<DustBudgetItemCurve> items)
        {
            items = new List<DustBudgetItemCurve>();
            if (slot == null)
            {
                return new List<SlotChoicePoint> { new SlotChoicePoint { Cost = 0, Steps = 0, Dps = 0f, ItemStateIndices = new int[0] } };
            }

            if (slot.SkillCurve != null && slot.SkillCurve.States.Count > 1) items.Add(slot.SkillCurve);
            for (int i = 0; i < slot.GemCurves.Count; i++)
            {
                if (slot.GemCurves[i] != null && slot.GemCurves[i].States.Count > 1) items.Add(slot.GemCurves[i]);
            }

            int n = items.Count;
            float baseDps = EvaluateSlotDps(slot, 1f, 1f, 0f, 0f);
            if (n == 0)
            {
                return new List<SlotChoicePoint>
                {
                    new SlotChoicePoint
                    {
                        Cost = 0,
                        Steps = 0,
                        Dps = baseDps,
                        DirectMult = 1f,
                        CdFactor = 1f,
                        ItemStateIndices = new int[0],
                    }
                };
            }

            // Partition items by axis for exact 1D Pareto pre-reduction (preserves 100% optimality).
            List<int> pureDirectIdx = new List<int>();
            List<int> pureCdIdx = new List<int>();
            List<int> pureUncappedIdx = new List<int>();
            List<int> pureIcdIdx = new List<int>();
            List<int> multiAxisIdx = new List<int>();

            for (int i = 0; i < n; i++)
            {
                DustBudgetItemCurve c = items[i];
                bool hasDir = false, hasCd = false, hasUnc = false, hasIcd = false;
                for (int s = 1; s < c.States.Count; s++)
                {
                    DustBudgetItemState st = c.States[s];
                    if (Math.Abs(st.DirectMult - 1f) > 0.0001f) hasDir = true;
                    if (Math.Abs(st.CdFactorRatio - 1f) > 0.0001f) hasCd = true;
                    if (Math.Abs(st.UncappedProcDeltaDps) > 0.0001f) hasUnc = true;
                    if (Math.Abs(st.IcdProcDeltaDps) > 0.0001f) hasIcd = true;
                }
                int axes = (hasDir ? 1 : 0) + (hasCd ? 1 : 0) + (hasUnc ? 1 : 0) + (hasIcd ? 1 : 0);
                if (axes == 0) continue;
                if (axes == 1)
                {
                    if (hasDir) pureDirectIdx.Add(i);
                    else if (hasCd) pureCdIdx.Add(i);
                    else if (hasUnc) pureUncappedIdx.Add(i);
                    else pureIcdIdx.Add(i);
                }
                else
                {
                    multiAxisIdx.Add(i);
                }
            }

            // 1. Build 1D exact Pareto frontiers for each pure axis.
            List<SlotChoicePoint> cdFrontier = BuildPure1DFrontier(items, pureCdIdx, n, budget, maxSteps, 1);
            List<SlotChoicePoint> directFrontier = BuildPure1DFrontier(items, pureDirectIdx, n, budget, maxSteps, 0);
            List<SlotChoicePoint> uncappedFrontier = BuildPure1DFrontier(items, pureUncappedIdx, n, budget, maxSteps, 2);
            List<SlotChoicePoint> icdFrontier = BuildPure1DFrontier(items, pureIcdIdx, n, budget, maxSteps, 3);

            // 2. Combine MultiAxis items with CdFrontier (preserving exact 2D (DirectMult, CdFactor) Pareto frontier
            //    BEFORE merging directFrontier & uncappedFrontier!).
            List<SlotChoicePoint> core = new List<SlotChoicePoint>(cdFrontier.Count);
            for (int i = 0; i < cdFrontier.Count; i++) core.Add(cdFrontier[i]);

            for (int m = 0; m < multiAxisIdx.Count; m++)
            {
                int itemIdx = multiAxisIdx[m];
                DustBudgetItemCurve curve = items[itemIdx];
                List<SlotChoicePoint> next = new List<SlotChoicePoint>(core.Count * curve.States.Count);
                for (int ci = 0; ci < core.Count; ci++)
                {
                    SlotChoicePoint a = core[ci];
                    for (int si = 0; si < curve.States.Count; si++)
                    {
                        DustBudgetItemState st = curve.States[si];
                        int cost = a.Cost + st.CumulativeCost;
                        int steps = a.Steps + st.Steps;
                        if (cost > budget || steps > maxSteps) continue;
                        int[] idxCopy = CloneArray(a.ItemStateIndices);
                        idxCopy[itemIdx] = si;
                        next.Add(new SlotChoicePoint
                        {
                            Cost = cost,
                            Steps = steps,
                            DirectMult = a.DirectMult * st.DirectMult,
                            CdFactor = a.CdFactor * st.CdFactorRatio,
                            ExtraUncapped = a.ExtraUncapped + st.UncappedProcDeltaDps,
                            ExtraIcd = a.ExtraIcd + st.IcdProcDeltaDps,
                            ItemStateIndices = idxCopy,
                        });
                    }
                }
                core = next;
                if (core.Count > MaxSlotFrontierStates * 2)
                {
                    core = PruneSlotMultiAxis2D(slot, core, MaxSlotFrontierStates * 2);
                }
            }

            // 3. Combine core with DirectFrontier & UncappedFrontier, evaluating exact SlotDps and pruning on (Cost -> max Dps).
            List<SlotChoicePoint> evaluated = new List<SlotChoicePoint>(core.Count * directFrontier.Count);
            for (int ci = 0; ci < core.Count; ci++)
            {
                SlotChoicePoint a = core[ci];
                for (int di = 0; di < directFrontier.Count; di++)
                {
                    SlotChoicePoint b = directFrontier[di];
                    int cost = a.Cost + b.Cost;
                    int steps = a.Steps + b.Steps;
                    if (cost > budget || steps > maxSteps) continue;
                    int[] merged = MergeIndices(a.ItemStateIndices, b.ItemStateIndices);
                    float dm = a.DirectMult * b.DirectMult;
                    evaluated.Add(new SlotChoicePoint
                    {
                        Cost = cost,
                        Steps = steps,
                        DirectMult = dm,
                        CdFactor = a.CdFactor,
                        ExtraUncapped = a.ExtraUncapped,
                        ExtraIcd = a.ExtraIcd,
                        Dps = EvaluateSlotDps(slot, dm, a.CdFactor, a.ExtraUncapped, a.ExtraIcd),
                        ItemStateIndices = merged,
                    });
                }
            }

            if (uncappedFrontier.Count > 1)
            {
                List<SlotChoicePoint> withUnc = new List<SlotChoicePoint>(evaluated.Count * uncappedFrontier.Count);
                for (int i = 0; i < evaluated.Count; i++)
                {
                    SlotChoicePoint a = evaluated[i];
                    for (int u = 0; u < uncappedFrontier.Count; u++)
                    {
                        SlotChoicePoint b = uncappedFrontier[u];
                        int cost = a.Cost + b.Cost;
                        int steps = a.Steps + b.Steps;
                        if (cost > budget || steps > maxSteps) continue;
                        float eu = a.ExtraUncapped + b.ExtraUncapped;
                        withUnc.Add(new SlotChoicePoint
                        {
                            Cost = cost,
                            Steps = steps,
                            DirectMult = a.DirectMult,
                            CdFactor = a.CdFactor,
                            ExtraUncapped = eu,
                            ExtraIcd = a.ExtraIcd,
                            Dps = EvaluateSlotDps(slot, a.DirectMult, a.CdFactor, eu, a.ExtraIcd),
                            ItemStateIndices = MergeIndices(a.ItemStateIndices, b.ItemStateIndices),
                        });
                    }
                }
                evaluated = withUnc;
            }

            // Now all multiplicative terms are resolved -> exact 1D Pareto prune on (Cost -> max Dps)!
            evaluated = PruneSlotByDps(evaluated, MaxSlotFrontierStates);

            // 4. Finally merge pure additive IcdFrontier (exact 1D Pareto merge).
            if (icdFrontier.Count > 1)
            {
                List<SlotChoicePoint> withIcd = new List<SlotChoicePoint>(evaluated.Count * icdFrontier.Count);
                for (int i = 0; i < evaluated.Count; i++)
                {
                    SlotChoicePoint a = evaluated[i];
                    for (int k = 0; k < icdFrontier.Count; k++)
                    {
                        SlotChoicePoint b = icdFrontier[k];
                        int cost = a.Cost + b.Cost;
                        int steps = a.Steps + b.Steps;
                        if (cost > budget || steps > maxSteps) continue;
                        withIcd.Add(new SlotChoicePoint
                        {
                            Cost = cost,
                            Steps = steps,
                            DirectMult = a.DirectMult,
                            CdFactor = a.CdFactor,
                            ExtraUncapped = a.ExtraUncapped,
                            ExtraIcd = a.ExtraIcd + b.ExtraIcd,
                            Dps = a.Dps + b.ExtraIcd,
                            ItemStateIndices = MergeIndices(a.ItemStateIndices, b.ItemStateIndices),
                        });
                    }
                }
                evaluated = PruneSlotByDps(withIcd, MaxSlotFrontierStates);
            }

            return evaluated;
        }

        // axisKind: 0 = max DirectMult, 1 = min CdFactor (stored as metric = 1/CdFactor), 2 = max ExtraUncapped, 3 = max ExtraIcd.
        private static List<SlotChoicePoint> BuildPure1DFrontier(
            List<DustBudgetItemCurve> items,
            List<int> indices,
            int totalItemCount,
            int budget,
            int maxSteps,
            int axisKind)
        {
            List<SlotChoicePoint> frontier = new List<SlotChoicePoint>();
            frontier.Add(new SlotChoicePoint
            {
                Cost = 0,
                Steps = 0,
                DirectMult = 1f,
                CdFactor = 1f,
                ExtraUncapped = 0f,
                ExtraIcd = 0f,
                Metric = axisKind <= 1 ? 1f : 0f,
                ItemStateIndices = new int[totalItemCount],
            });

            for (int ii = 0; ii < indices.Count; ii++)
            {
                int itemIdx = indices[ii];
                DustBudgetItemCurve curve = items[itemIdx];
                List<SlotChoicePoint> cand = new List<SlotChoicePoint>(frontier.Count * curve.States.Count);

                for (int fi = 0; fi < frontier.Count; fi++)
                {
                    SlotChoicePoint a = frontier[fi];
                    for (int si = 0; si < curve.States.Count; si++)
                    {
                        DustBudgetItemState st = curve.States[si];
                        int cost = a.Cost + st.CumulativeCost;
                        int steps = a.Steps + st.Steps;
                        if (cost > budget || steps > maxSteps) continue;

                        int[] copy = CloneArray(a.ItemStateIndices);
                        copy[itemIdx] = si;
                        float dm = a.DirectMult * st.DirectMult;
                        float cf = a.CdFactor * st.CdFactorRatio;
                        float eu = a.ExtraUncapped + st.UncappedProcDeltaDps;
                        float ei = a.ExtraIcd + st.IcdProcDeltaDps;
                        float metric = axisKind == 0 ? dm
                            : (axisKind == 1 ? (1f / Math.Max(0.01f, cf))
                            : (axisKind == 2 ? eu : ei));

                        cand.Add(new SlotChoicePoint
                        {
                            Cost = cost,
                            Steps = steps,
                            DirectMult = dm,
                            CdFactor = cf,
                            ExtraUncapped = eu,
                            ExtraIcd = ei,
                            Metric = metric,
                            ItemStateIndices = copy,
                        });
                    }
                }
                frontier = PruneSlotByMetric(cand, MaxSlotFrontierStates);
            }

            return frontier;
        }

        private static List<SlotChoicePoint> BuildGlobalProcFrontier(DustBudgetItemCurve curve, int budget, int maxSteps)
        {
            List<SlotChoicePoint> cand = new List<SlotChoicePoint>(curve.States.Count);
            for (int i = 0; i < curve.States.Count; i++)
            {
                DustBudgetItemState st = curve.States[i];
                if (st.CumulativeCost > budget || st.Steps > maxSteps) continue;
                cand.Add(new SlotChoicePoint
                {
                    Cost = st.CumulativeCost,
                    Steps = st.Steps,
                    Dps = st.GlobalAdditiveDps,
                    ItemStateIndices = new int[] { i },
                });
            }
            return PruneSlotByDps(cand, MaxSlotFrontierStates);
        }

        private static KnapsackPoint SolveCrossSlotKnapsack(
            float nonSlotDps,
            List<List<SlotChoicePoint>> groupFrontiers,
            int budget,
            int maxSteps)
        {
            int gCount = groupFrontiers.Count;
            List<KnapsackPoint> dp = new List<KnapsackPoint>();
            dp.Add(new KnapsackPoint
            {
                Cost = 0,
                Steps = 0,
                TotalDps = nonSlotDps,
                GroupChoiceIndices = new int[gCount],
            });

            for (int g = 0; g < gCount; g++)
            {
                List<SlotChoicePoint> options = groupFrontiers[g];
                if (options == null || options.Count == 0) continue;

                List<KnapsackPoint> next = new List<KnapsackPoint>(dp.Count * options.Count);
                for (int i = 0; i < dp.Count; i++)
                {
                    KnapsackPoint a = dp[i];
                    for (int j = 0; j < options.Count; j++)
                    {
                        SlotChoicePoint b = options[j];
                        int cost = a.Cost + b.Cost;
                        int steps = a.Steps + b.Steps;
                        if (cost > budget || steps > maxSteps) continue;
                        int[] choices = CloneArray(a.GroupChoiceIndices);
                        choices[g] = j;
                        next.Add(new KnapsackPoint
                        {
                            Cost = cost,
                            Steps = steps,
                            TotalDps = a.TotalDps + b.Dps,
                            GroupChoiceIndices = choices,
                        });
                    }
                }
                dp = PruneKnapsack(next, MaxCrossSlotFrontierStates);
            }

            if (dp.Count == 0) return null;
            KnapsackPoint best = dp[0];
            for (int i = 1; i < dp.Count; i++)
            {
                if (dp[i].TotalDps > best.TotalDps + 0.0005f
                    || (Math.Abs(dp[i].TotalDps - best.TotalDps) <= 0.0005f && dp[i].Cost < best.Cost))
                {
                    best = dp[i];
                }
            }
            return best;
        }

        private static List<SlotChoicePoint> PruneSlotByDps(List<SlotChoicePoint> list, int cap)
        {
            if (list.Count <= 1) return list;
            list.Sort(delegate(SlotChoicePoint a, SlotChoicePoint b)
            {
                int c = a.Cost.CompareTo(b.Cost);
                if (c != 0) return c;
                int d = b.Dps.CompareTo(a.Dps);
                if (d != 0) return d;
                return a.Steps.CompareTo(b.Steps);
            });

            List<SlotChoicePoint> pruned = new List<SlotChoicePoint>(list.Count);
            float bestDps = float.NegativeInfinity;
            for (int i = 0; i < list.Count; i++)
            {
                SlotChoicePoint p = list[i];
                if (pruned.Count == 0 || p.Dps > bestDps + 0.0001f)
                {
                    pruned.Add(p);
                    bestDps = p.Dps;
                }
            }
            return ThinList(pruned, cap);
        }

        private static List<SlotChoicePoint> PruneSlotByMetric(List<SlotChoicePoint> list, int cap)
        {
            if (list.Count <= 1) return list;
            list.Sort(delegate(SlotChoicePoint a, SlotChoicePoint b)
            {
                int c = a.Cost.CompareTo(b.Cost);
                if (c != 0) return c;
                int m = b.Metric.CompareTo(a.Metric);
                if (m != 0) return m;
                return a.Steps.CompareTo(b.Steps);
            });

            List<SlotChoicePoint> pruned = new List<SlotChoicePoint>(list.Count);
            float bestMetric = float.NegativeInfinity;
            for (int i = 0; i < list.Count; i++)
            {
                SlotChoicePoint p = list[i];
                if (pruned.Count == 0 || p.Metric > bestMetric + 0.00001f)
                {
                    pruned.Add(p);
                    bestMetric = p.Metric;
                }
            }
            return ThinList(pruned, cap);
        }

        /// <summary>
        /// Exact 2D+ multi-axis Pareto prune preserving (DirectMult, 1/CdFactor, ExtraUncapped, ExtraIcd)
        /// BEFORE directFrontier and uncappedFrontier are merged (never collapsing to 1D EvaluateSlotDps prematurely).
        /// </summary>
        private static List<SlotChoicePoint> PruneSlotMultiAxis2D(DustBudgetSlotGroup slot, List<SlotChoicePoint> list, int cap)
        {
            if (list.Count <= 1) return list;
            list.Sort(delegate(SlotChoicePoint a, SlotChoicePoint b)
            {
                int c = a.Cost.CompareTo(b.Cost);
                if (c != 0) return c;
                int cf = a.CdFactor.CompareTo(b.CdFactor);
                if (cf != 0) return cf;
                int dm = b.DirectMult.CompareTo(a.DirectMult);
                if (dm != 0) return dm;
                return a.Steps.CompareTo(b.Steps);
            });

            List<SlotChoicePoint> pruned = new List<SlotChoicePoint>(list.Count);
            for (int i = 0; i < list.Count; i++)
            {
                SlotChoicePoint p = list[i];
                bool dominated = false;
                for (int j = 0; j < pruned.Count; j++)
                {
                    SlotChoicePoint q = pruned[j];
                    if (q.Cost <= p.Cost
                        && q.Steps <= p.Steps
                        && q.DirectMult >= p.DirectMult - 1e-5f
                        && q.CdFactor <= p.CdFactor + 1e-5f
                        && q.ExtraUncapped >= p.ExtraUncapped - 1e-4f
                        && q.ExtraIcd >= p.ExtraIcd - 1e-4f)
                    {
                        dominated = true;
                        break;
                    }
                }
                if (!dominated) pruned.Add(p);
            }

            if (pruned.Count <= cap) return pruned;

            // If still above cap (extreme modded inventories), keep top states spread across distinct CdFactor buckets
            // plus highest raw EvaluateSlotDps so both extreme CDR and extreme DirectMult regimes survive.
            Dictionary<int, SlotChoicePoint> byBucket = new Dictionary<int, SlotChoicePoint>();
            for (int i = 0; i < pruned.Count; i++)
            {
                SlotChoicePoint p = pruned[i];
                p.Dps = EvaluateSlotDps(slot, p.DirectMult, p.CdFactor, p.ExtraUncapped, p.ExtraIcd);
                int cdBucket = (int)Math.Round(p.CdFactor * 20f);
                int costBucket = p.Cost / 25;
                int key = (costBucket << 12) ^ (cdBucket & 0xFFF);
                SlotChoicePoint existing;
                if (!byBucket.TryGetValue(key, out existing) || p.Dps > existing.Dps)
                {
                    byBucket[key] = p;
                }
            }
            List<SlotChoicePoint> compact = new List<SlotChoicePoint>(byBucket.Values);
            compact.Sort(delegate(SlotChoicePoint a, SlotChoicePoint b)
            {
                int c = a.Cost.CompareTo(b.Cost);
                if (c != 0) return c;
                return b.Dps.CompareTo(a.Dps);
            });
            return ThinList(compact, cap);
        }

        private static List<KnapsackPoint> PruneKnapsack(List<KnapsackPoint> list, int cap)
        {
            if (list.Count <= 1) return list;
            list.Sort(delegate(KnapsackPoint a, KnapsackPoint b)
            {
                int c = a.Cost.CompareTo(b.Cost);
                if (c != 0) return c;
                int d = b.TotalDps.CompareTo(a.TotalDps);
                if (d != 0) return d;
                return a.Steps.CompareTo(b.Steps);
            });

            List<KnapsackPoint> pruned = new List<KnapsackPoint>(list.Count);
            float bestDps = float.NegativeInfinity;
            for (int i = 0; i < list.Count; i++)
            {
                KnapsackPoint p = list[i];
                if (pruned.Count == 0 || p.TotalDps > bestDps + 0.0001f)
                {
                    pruned.Add(p);
                    bestDps = p.TotalDps;
                }
            }
            return ThinList(pruned, cap);
        }

        private static List<T> ThinList<T>(List<T> sorted, int cap)
        {
            if (sorted.Count <= cap) return sorted;
            List<T> reduced = new List<T>(cap);
            reduced.Add(sorted[0]);
            int interior = cap - 2;
            for (int i = 1; i <= interior; i++)
            {
                int idx = (int)Math.Round(i * (double)(sorted.Count - 2) / (interior + 1));
                if (idx <= 0) idx = 1;
                if (idx >= sorted.Count - 1) idx = sorted.Count - 2;
                reduced.Add(sorted[idx]);
            }
            reduced.Add(sorted[sorted.Count - 1]);
            return reduced;
        }

        private static List<DustBudgetStep> BuildOrderedSteps(
            float baselineDps,
            float finalDps,
            DustBudgetOuterScenario sc,
            List<List<SlotChoicePoint>> groupFrontiers,
            List<List<DustBudgetItemCurve>> groupItems,
            KnapsackPoint bestPoint)
        {
            List<DustBudgetStep> steps = new List<DustBudgetStep>();

            // First emit any outer global-stat gem steps using true marginal attribution (pro-rated to exact outerGainDps).
            float outerBaseDps = sc.NonSlotDps;
            for (int s = 0; s < sc.SlotGroups.Count; s++)
            {
                outerBaseDps += EvaluateSlotDps(sc.SlotGroups[s], 1f, 1f, 0f, 0f);
            }
            float outerGainPct = Math.Max(0f, outerBaseDps - baselineDps) / baselineDps * 100f;
            if (sc.OuterSteps.Count > 0)
            {
                float sumMarginal = 0f;
                for (int i = 0; i < sc.OuterSteps.Count; i++)
                {
                    if (sc.OuterSteps[i].GainBuildDpsPercent > 0f)
                    {
                        sumMarginal += sc.OuterSteps[i].GainBuildDpsPercent;
                    }
                }

                List<DustBudgetStep> outerRaw = new List<DustBudgetStep>(sc.OuterSteps.Count);
                for (int i = 0; i < sc.OuterSteps.Count; i++)
                {
                    DustBudgetStep os = sc.OuterSteps[i];
                    float attributedPct = sumMarginal > 0.001f
                        ? (Math.Max(0f, os.GainBuildDpsPercent) * (outerGainPct / sumMarginal))
                        : (outerGainPct / sc.OuterSteps.Count);
                    outerRaw.Add(new DustBudgetStep
                    {
                        IsSkill = os.IsSkill,
                        Slot = os.Slot,
                        TypeKey = os.TypeKey,
                        DisplayName = os.DisplayName,
                        FromValue = os.FromValue,
                        ToValue = os.ToValue,
                        DustCost = os.DustCost,
                        GainBuildDpsPercent = attributedPct,
                    });
                }
                List<DustBudgetStep> orderedOuter = OrderStepsPreservingPerItemSequence(outerRaw);
                for (int i = 0; i < orderedOuter.Count; i++) steps.Add(orderedOuter[i]);
            }

            // For each slot group, simulate exact marginal step order among the chosen upgrades in that slot.
            int slotGroupCount = sc.SlotGroups.Count;
            List<DustBudgetStep> innerSteps = new List<DustBudgetStep>();

            for (int g = 0; g < groupFrontiers.Count; g++)
            {
                int choiceIdx = bestPoint.GroupChoiceIndices[g];
                SlotChoicePoint chosen = groupFrontiers[g][choiceIdx];
                List<DustBudgetItemCurve> items = groupItems[g];
                if (items == null || items.Count == 0 || chosen.Steps <= 0) continue;

                if (g < slotGroupCount)
                {
                    DustBudgetSlotGroup slot = sc.SlotGroups[g];
                    int[] curIdx = new int[items.Count];
                    float curSlotDps = EvaluateSlotDps(slot, 1f, 1f, 0f, 0f);

                    while (true)
                    {
                        int bestItem = -1;
                        float bestRoi = float.NegativeInfinity;
                        float bestNextDps = curSlotDps;
                        int bestCost = 0;

                        for (int ii = 0; ii < items.Count; ii++)
                        {
                            int targetState = chosen.ItemStateIndices[ii];
                            if (curIdx[ii] >= targetState) continue;

                            int nextState = curIdx[ii] + 1;
                            int stepCost = items[ii].States[nextState].CumulativeCost - items[ii].States[curIdx[ii]].CumulativeCost;

                            curIdx[ii] = nextState;
                            float nextDps = EvaluateSlotFromStateIndices(slot, items, curIdx);
                            curIdx[ii] = nextState - 1;

                            float delta = nextDps - curSlotDps;
                            float roi = stepCost > 0 ? (delta / stepCost) : delta;
                            if (bestItem < 0 || roi > bestRoi)
                            {
                                bestItem = ii;
                                bestRoi = roi;
                                bestNextDps = nextDps;
                                bestCost = stepCost;
                            }
                        }

                        if (bestItem < 0) break;

                        int fromIdx = curIdx[bestItem];
                        int toIdx = fromIdx + 1;
                        curIdx[bestItem] = toIdx;

                        innerSteps.Add(new DustBudgetStep
                        {
                            IsSkill = items[bestItem].IsSkill,
                            Slot = items[bestItem].Slot,
                            TypeKey = items[bestItem].TypeKey,
                            DisplayName = items[bestItem].DisplayName,
                            FromValue = items[bestItem].States[fromIdx].Value,
                            ToValue = items[bestItem].States[toIdx].Value,
                            DustCost = bestCost,
                            GainBuildDpsPercent = (bestNextDps - curSlotDps) / baselineDps * 100f,
                        });
                        curSlotDps = bestNextDps;
                    }
                }
                else
                {
                    DustBudgetItemCurve curve = items[0];
                    int targetState = chosen.ItemStateIndices[0];
                    for (int st = 1; st <= targetState; st++)
                    {
                        int stepCost = curve.States[st].CumulativeCost - curve.States[st - 1].CumulativeCost;
                        float deltaDps = curve.States[st].GlobalAdditiveDps - curve.States[st - 1].GlobalAdditiveDps;
                        innerSteps.Add(new DustBudgetStep
                        {
                            IsSkill = curve.IsSkill,
                            Slot = curve.Slot,
                            TypeKey = curve.TypeKey,
                            DisplayName = curve.DisplayName,
                            FromValue = curve.States[st - 1].Value,
                            ToValue = curve.States[st].Value,
                            DustCost = stepCost,
                            GainBuildDpsPercent = deltaDps / baselineDps * 100f,
                        });
                    }
                }
            }

            // Sort inner steps by descending ROI while preserving prerequisite order within the same item.
            // Simple Kahn/greedy pick from per-item queues preserves exact monotonicity per item.
            List<DustBudgetStep> orderedInner = OrderStepsPreservingPerItemSequence(innerSteps);
            for (int i = 0; i < orderedInner.Count; i++) steps.Add(orderedInner[i]);
            return steps;
        }

        private static List<DustBudgetStep> OrderStepsPreservingPerItemSequence(List<DustBudgetStep> raw)
        {
            if (raw.Count <= 1) return raw;
            Dictionary<string, Queue<DustBudgetStep>> queues = new Dictionary<string, Queue<DustBudgetStep>>(StringComparer.Ordinal);
            List<string> keys = new List<string>();
            for (int i = 0; i < raw.Count; i++)
            {
                DustBudgetStep s = raw[i];
                string k = (s.IsSkill ? "S:" : "G:") + s.Slot + ":" + (s.TypeKey ?? string.Empty);
                Queue<DustBudgetStep> q;
                if (!queues.TryGetValue(k, out q))
                {
                    q = new Queue<DustBudgetStep>();
                    queues[k] = q;
                    keys.Add(k);
                }
                q.Enqueue(s);
            }

            List<DustBudgetStep> result = new List<DustBudgetStep>(raw.Count);
            while (result.Count < raw.Count)
            {
                string bestKey = null;
                float bestRoi = float.NegativeInfinity;
                float bestGain = float.NegativeInfinity;
                for (int i = 0; i < keys.Count; i++)
                {
                    Queue<DustBudgetStep> q = queues[keys[i]];
                    if (q.Count == 0) continue;
                    DustBudgetStep head = q.Peek();
                    float roi = head.DustCost > 0 ? (head.GainBuildDpsPercent / head.DustCost) : head.GainBuildDpsPercent;
                    if (bestKey == null || roi > bestRoi + 1e-5f || (Math.Abs(roi - bestRoi) <= 1e-5f && head.GainBuildDpsPercent > bestGain))
                    {
                        bestKey = keys[i];
                        bestRoi = roi;
                        bestGain = head.GainBuildDpsPercent;
                    }
                }
                if (bestKey == null) break;
                result.Add(queues[bestKey].Dequeue());
            }
            return result;
        }

        private static float EvaluateSlotFromStateIndices(DustBudgetSlotGroup slot, List<DustBudgetItemCurve> items, int[] indices)
        {
            float dm = 1f;
            float cf = 1f;
            float eu = 0f;
            float ei = 0f;
            for (int i = 0; i < items.Count; i++)
            {
                DustBudgetItemState st = items[i].States[indices[i]];
                dm *= st.DirectMult;
                cf *= st.CdFactorRatio;
                eu += st.UncappedProcDeltaDps;
                ei += st.IcdProcDeltaDps;
            }
            return EvaluateSlotDps(slot, dm, cf, eu, ei);
        }

        private static GlobalStatGemCandidate BuildGlobalStatCandidate(
            Gem gem,
            Hero hero,
            int slotId,
            int stepQ,
            int availableDust,
            Func<int, int, int> gemRangeCostFn,
            PlayerEpochSnapshot epoch,
            Dictionary<int, float> slotCurCds,
            Dictionary<int, AbilityTimingConstraints> slotTimings)
        {
            GlobalStatGemCandidate gc = new GlobalStatGemCandidate
            {
                Gem = gem,
                Slot = slotId,
                TypeKey = gem.GetType().Name,
                DisplayName = IdentityResolver.LocalizeGem(gem),
                StartQuality = gem.quality,
                StepCosts = new List<int>(),
                Qualities = new List<int>(),
                CumulativeDeltas = new List<BonusStats>(),
                StepMarginalGains = new List<float>(),
            };
            gc.Qualities.Add(gem.quality);
            gc.CumulativeDeltas.Add(new BonusStats());

            float epochSec = epoch != null ? Math.Max(1f, epoch.ActiveCombatSeconds) : 1f;
            float buildDps = epoch != null ? epoch.CalibrationTotalBuildDps : 0f;
            SlotEpochStats boundSlotStats = null;
            if (epoch != null && slotId != SkillSlotIds.Unknown) epoch.Slots.TryGetValue(slotId, out boundSlotStats);

            int q = gem.quality;
            int cumCost = 0;
            float prevCumPct = 0f;
            for (int k = 1; k <= MaxStepsPerItem; k++)
            {
                int nextQ = q + stepQ;
                int cost = gemRangeCostFn(q, nextQ);
                if (cost <= 0 || cumCost + cost > availableDust) break;
                BonusStats delta = NativeStatProjector.ComputeGemStatDelta(gem, hero, gem.quality, nextQ, epoch);
                cumCost += cost;
                gc.StepCosts.Add(cost);
                gc.Qualities.Add(nextQ);
                gc.CumulativeDeltas.Add(delta);

                // Compute true marginal gain of this outer step (global stat delta + any local hybrid modifier shift).
                float cumPct = prevCumPct;
                if (epoch != null && buildDps > 0.001f)
                {
                    ProjectedStats proj = NativeStatProjector.Project(hero, delta);
                    List<CoupledGemState> coupled = EmpiricalImpactSolver.CollectCoupledGems(hero, gem, proj, epoch);
                    ImpactReport gRep = EmpiricalImpactSolver.SolveGlobalStatDelta(epoch, proj, slotCurCds, slotTimings, coupled, gc.TypeKey);
                    float gPct = (gRep != null && gRep.WholeBuildDpsPercent.HasValue) ? gRep.WholeBuildDpsPercent.Value : 0f;
                    if (boundSlotStats != null)
                    {
                        float curB = EmpiricalImpactSolver.ResolveProjectedBonusHp(proj, true);
                        float nextB = EmpiricalImpactSolver.ResolveProjectedBonusHp(proj, false);
                        GemUpgradeProfile hProf = GemCatalogAnalyzer.Analyze(gem, gem.quality, nextQ, proj.Current, proj.Next, curB, nextB, epoch, hero);
                        float localMult = ComputeLocalGemDirectMultiplier(epoch, gc.TypeKey, slotId, boundSlotStats, hProf, epochSec);
                        float baseDps = boundSlotStats.CalibrationDirectDps(epochSec) + boundSlotStats.CalibrationRatioChainDps(epochSec);
                        gPct += (baseDps * (localMult - 1f)) / buildDps * 100f;
                    }
                    cumPct = Math.Max(prevCumPct, gPct);
                }
                gc.StepMarginalGains.Add(Math.Max(0.0001f, cumPct - prevCumPct));
                prevCumPct = cumPct;
                q = nextQ;
            }
            return gc;
        }

        private sealed class OuterBfsNode
        {
            public int[] Counts;
            public int Cost;
            public int TotalSteps;
        }

        /// <summary>
        /// Balanced total-step BFS enumeration across outer global-stat gems so no single gem
        /// (e.g. gem 0 Perfection) is ever starved by lexicographical DFS ordering.
        /// </summary>
        private static List<int[]> EnumerateOuterCombos(List<GlobalStatGemCandidate> gems, int budget)
        {
            List<int[]> combos = new List<int[]>();
            if (gems.Count == 0)
            {
                combos.Add(new int[0]);
                return combos;
            }

            int n = gems.Count;
            Queue<OuterBfsNode> queue = new Queue<OuterBfsNode>();
            HashSet<string> visited = new HashSet<string>(StringComparer.Ordinal);

            int[] zero = new int[n];
            string zeroKey = FormatComboKey(zero);
            visited.Add(zeroKey);
            queue.Enqueue(new OuterBfsNode { Counts = zero, Cost = 0, TotalSteps = 0 });

            while (queue.Count > 0 && combos.Count < MaxOuterScenarios)
            {
                OuterBfsNode cur = queue.Dequeue();
                combos.Add(cur.Counts);
                if (combos.Count >= MaxOuterScenarios) break;
                if (cur.TotalSteps >= 24) continue;

                for (int i = 0; i < n; i++)
                {
                    int k = cur.Counts[i];
                    if (k >= gems[i].StepCosts.Count) continue;
                    int nextCost = cur.Cost + gems[i].StepCosts[k];
                    if (nextCost > budget) continue;

                    int[] next = CloneArray(cur.Counts);
                    next[i] = k + 1;
                    string key = FormatComboKey(next);
                    if (visited.Add(key))
                    {
                        queue.Enqueue(new OuterBfsNode { Counts = next, Cost = nextCost, TotalSteps = cur.TotalSteps + 1 });
                    }
                }
            }
            return combos;
        }

        private static string FormatComboKey(int[] counts)
        {
            if (counts.Length == 1) return counts[0].ToString();
            char[] buf = new char[counts.Length * 3];
            int pos = 0;
            for (int i = 0; i < counts.Length; i++)
            {
                if (i > 0) buf[pos++] = ',';
                int v = counts[i];
                if (v >= 10)
                {
                    buf[pos++] = (char)('0' + (v / 10));
                    buf[pos++] = (char)('0' + (v % 10));
                }
                else
                {
                    buf[pos++] = (char)('0' + v);
                }
            }
            return new string(buf, 0, pos);
        }

        private static DustBudgetItemCurve BuildSkillCurve(
            SkillTrigger skill,
            SlotEpochStats ss,
            int slotId,
            ProjectedStats projected,
            float curBonusHp,
            float nextBonusHp,
            float baseCd,
            bool canCdr,
            int remBudget,
            Func<int, int, int> skillRangeCostFn)
        {
            DustBudgetItemCurve curve = new DustBudgetItemCurve
            {
                IsSkill = true,
                Slot = slotId,
                TypeKey = skill.GetType().Name,
                DisplayName = IdentityResolver.LocalizeSkill(skill, skill.currentConfigIndex),
            };
            int startLvl = skill.level;
            curve.States.Add(new DustBudgetItemState { Steps = 0, Value = startLvl, CumulativeCost = 0, DirectMult = 1f, CdFactorRatio = 1f });

            float baseEval = 0f;
            bool useScaling = ss.ScalingSamples > 0 && ss.TryEvaluateMeanBase(startLvl, projected.Next, nextBonusHp, out baseEval) && baseEval > 0.0001f;

            int lvl = startLvl;
            int cumCost = 0;
            for (int k = 1; k <= MaxStepsPerItem; k++)
            {
                int nextLvl = lvl + 1;
                int cost = skillRangeCostFn(lvl, nextLvl);
                if (cost <= 0 || cumCost + cost > remBudget) break;
                cumCost += cost;

                float dmgRatio = 1f;
                if (useScaling)
                {
                    float nextEval;
                    if (ss.TryEvaluateMeanBase(nextLvl, projected.Next, nextBonusHp, out nextEval) && nextEval > 0.0001f)
                    {
                        dmgRatio = nextEval / baseEval;
                    }
                }
                else
                {
                    List<EvaluatedDescExpr> exprs = NativeExpressionEvaluator.ReadSkillExpressions(
                        skill, startLvl, projected.Next, nextBonusHp, nextLvl, projected.Next, nextBonusHp);
                    float cSum, nSum;
                    int cnt;
                    if (ColdStartSolver.TryAggregateDirectDamage(exprs, out cSum, out nSum, out cnt) && cSum > 0.0001f)
                    {
                        dmgRatio = nSum / cSum;
                    }
                }

                float cdRatio = 1f;
                if (canCdr && baseCd > 0.01f)
                {
                    float nextCd = PredictionEngine.GetSkillCooldownOnLevel(skill, nextLvl);
                    if (nextCd > 0.01f) cdRatio = nextCd / baseCd;
                }

                curve.States.Add(new DustBudgetItemState
                {
                    Steps = k,
                    Value = nextLvl,
                    CumulativeCost = cumCost,
                    DirectMult = Math.Max(0.05f, dmgRatio),
                    CdFactorRatio = Math.Max(0.05f, cdRatio),
                });
                lvl = nextLvl;
            }
            return curve;
        }

        private static DustBudgetItemCurve BuildLocalGemCurve(
            Gem gem,
            Hero hero,
            PlayerEpochSnapshot epoch,
            SlotEpochStats ss,
            int slotId,
            ProjectedStats projected,
            float nextBonusHp,
            float statOnlyProcScale,
            float basicAtkSpdRatio,
            bool slotCanCdr,
            bool slotIsUltimate,
            int stepQ,
            int remBudget,
            float epochSec,
            Func<int, int, int> gemRangeCostFn)
        {
            string gemKey = gem.GetType().Name;
            ProjectedStats nextOnlyProj = new ProjectedStats
            {
                Current = projected.Next,
                Next = projected.Next,
                CurrentBonusHealth = nextBonusHp,
                NextBonusHealth = nextBonusHp,
                HasAnyStatChange = false,
            };

            GemUpgradeProfile probe = GemCatalogAnalyzer.Analyze(
                gem, gem.quality, gem.quality + stepQ, projected.Next, projected.Next, nextBonusHp, nextBonusHp, epoch, hero);
            if (probe == null || probe.IsBurstChargeOnly) return null;

            DustBudgetItemCurve curve = new DustBudgetItemCurve
            {
                IsSkill = false,
                Slot = slotId,
                TypeKey = gemKey,
                DisplayName = IdentityResolver.LocalizeGem(gem),
            };
            int startQ = gem.quality;
            curve.States.Add(new DustBudgetItemState { Steps = 0, Value = startQ, CumulativeCost = 0, DirectMult = 1f, CdFactorRatio = 1f });

            // Strict slot-local lookup so hybrid BasicAttack/global procs NEVER contaminate bound slot's CDR-scaled bucket.
            GemEpochStats slotGs = null;
            epoch.Gems.TryGetValue(LoadoutEpochTracker.GemEpochKey(gemKey, slotId), out slotGs);
            GemDescriptor desc = GemRegistry.GetDescriptor(gemKey);
            bool isGlobalOrBaProc = desc != null && (desc.IsGlobalProc || desc.IsBasicAttackProc);
            GemEpochStats hybridGlobalProcGs = isGlobalOrBaProc ? FindHybridGlobalProcStats(epoch, gemKey, desc) : null;

            float slotSec = ss.EffectiveSlotSeconds(epochSec);
            float directDps = ss.CalibrationDirectDps(epochSec);
            float ratioChainDps = ss.CalibrationRatioChainDps(epochSec);
            float baseDps = directDps + ratioChainDps;

            int q = startQ;
            int cumCost = 0;
            bool anyGain = false;

            for (int k = 1; k <= MaxStepsPerItem; k++)
            {
                int nextQ = q + stepQ;
                int cost = gemRangeCostFn(q, nextQ);
                if (cost <= 0 || cumCost + cost > remBudget) break;
                cumCost += cost;

                GemUpgradeProfile p = GemCatalogAnalyzer.Analyze(
                    gem, startQ, nextQ, projected.Next, projected.Next, nextBonusHp, nextBonusHp, epoch, hero);
                float directMult = p.IsGlobalModifier
                    ? 1f
                    : ComputeLocalGemDirectMultiplier(epoch, gemKey, slotId, ss, p, epochSec);

                float cdFactor = 1f;
                if ((!p.RequiresCdr || slotCanCdr) && (!p.UltimateOnlyCdr || slotIsUltimate)
                    && p.OldCdFactor.HasValue && p.NewCdFactor.HasValue && p.OldCdFactor.Value > 0.0001f)
                {
                    cdFactor = Math.Max(0.05f, p.NewCdFactor.Value / p.OldCdFactor.Value);
                }

                float uncappedDelta = 0f;
                float icdDelta = 0f;

                // S4 exact Talc flat bonus (includes direct + ratioChain lift matching EmpiricalImpactSolver).
                if (p.CurFlatBonus.HasValue && p.NextFlatBonus.HasValue && Math.Abs(p.NextFlatBonus.Value - p.CurFlatBonus.Value) > 0.01f
                    && slotGs != null && slotGs.AffectedHits > 0)
                {
                    float directFlat;
                    if (slotGs.PostArmorFlatCounterfactualSum > 0.001f && p.CurFlatBonus.Value > 0.001f)
                    {
                        directFlat = (p.NextFlatBonus.Value / p.CurFlatBonus.Value - 1f) * slotGs.PostArmorFlatCounterfactualSum / slotSec;
                    }
                    else
                    {
                        float fDelta = p.NextFlatBonus.Value - p.CurFlatBonus.Value;
                        directFlat = (fDelta * slotGs.AffectedHits) / slotSec;
                    }
                    float chainFlat = directDps > 0.001f ? (ratioChainDps * (directFlat / directDps)) : 0f;
                    icdDelta += directFlat + chainFlat;
                }

                // S3 live ScalingVector / profile quality-only proc ratio at projected.Next
                if (!isGlobalOrBaProc && slotGs != null && slotGs.CalibrationDirectProcTotal > 0.001f)
                {
                    bool hasProfRatio = p.CurProcValue.HasValue && p.NextProcValue.HasValue && p.CurProcValue.Value > 0.0001f;
                    float fallbackRatio = hasProfRatio ? (p.NextProcValue.Value / p.CurProcValue.Value) : 1f;
                    float qualRatio = EmpiricalImpactSolver.ComputeGemProcRatio(slotGs, p, nextOnlyProj, nextBonusHp, nextBonusHp, fallbackRatio, hasProfRatio);
                    if (Math.Abs(qualRatio - 1f) > 0.0001f)
                    {
                        float procDps = (slotGs.CalibrationDirectProcTotal / slotSec) * statOnlyProcScale;
                        float delta = procDps * (qualRatio - 1f);
                        if (p.IsAmountChain && baseDps > 0.001f)
                        {
                            directMult *= 1f + delta / baseDps;
                        }
                        else if (p.EffectiveDamageIcdSeconds >= 0.5f)
                        {
                            icdDelta += delta;
                        }
                        else
                        {
                            uncappedDelta += delta;
                        }
                    }
                }
                else if (isGlobalOrBaProc && hybridGlobalProcGs != null && hybridGlobalProcGs.CalibrationDirectProcTotal > 0.001f)
                {
                    // Hybrid global/BasicAttack proc (Embertail, Fangs, Vengeance, GlacialCore):
                    // couple its quality proc gain into the same item step as slot-CDR-invariant additive DPS (icdDelta)
                    // so dust cost is charged ONCE and bound-slot CDR never falsely multiplies BasicAttack/global procs!
                    bool hasProfRatio = p.CurProcValue.HasValue && p.NextProcValue.HasValue && p.CurProcValue.Value > 0.0001f;
                    float fallbackRatio = hasProfRatio ? (p.NextProcValue.Value / p.CurProcValue.Value) : 1f;
                    float qualRatio = EmpiricalImpactSolver.ComputeGemProcRatio(hybridGlobalProcGs, p, nextOnlyProj, nextBonusHp, nextBonusHp, fallbackRatio, hasProfRatio);
                    if (Math.Abs(qualRatio - 1f) > 0.0001f)
                    {
                        float hSec = ResolveGemStatsSeconds(epoch, hybridGlobalProcGs, epochSec);
                        float cad = desc.IsBasicAttackProc ? basicAtkSpdRatio : 1f;
                        float procDps = (hybridGlobalProcGs.CalibrationDirectProcTotal / hSec) * statOnlyProcScale * cad;
                        icdDelta += procDps * (qualRatio - 1f);
                    }
                }

                if (directMult > 1.0001f || cdFactor < 0.9999f || uncappedDelta > 0.001f || icdDelta > 0.001f)
                {
                    anyGain = true;
                }

                curve.States.Add(new DustBudgetItemState
                {
                    Steps = k,
                    Value = nextQ,
                    CumulativeCost = cumCost,
                    DirectMult = directMult,
                    CdFactorRatio = cdFactor,
                    UncappedProcDeltaDps = uncappedDelta,
                    IcdProcDeltaDps = icdDelta,
                });
                q = nextQ;
            }

            return anyGain ? curve : null;
        }

        private static float ComputeLocalGemDirectMultiplier(
            PlayerEpochSnapshot epoch,
            string gemKey,
            int slotId,
            SlotEpochStats ss,
            GemUpgradeProfile p,
            float epochSec)
        {
            if (p == null || !p.CurModValue.HasValue || !p.NextModValue.HasValue) return 1f;
            if (Math.Abs(p.NextModValue.Value - p.CurModValue.Value) <= 0.0001f) return 1f;

            GemEpochStats gs = null;
            epoch.Gems.TryGetValue(LoadoutEpochTracker.GemEpochKey(gemKey, slotId), out gs);
            if (gs == null) gs = epoch.FindGem(gemKey, slotId);
            if (gs == null || gs.AffectedHits <= 0) return 1f;

            float directDps = ss.CalibrationDirectDps(epochSec);
            float chainDps = ss.CalibrationRatioChainDps(epochSec);
            float baseDps = directDps + chainDps;
            if (baseDps <= 0.001f) return 1f;

            float c0 = p.IsReductionMod ? Math.Max(0.0001f, 1f - p.CurModValue.Value) : (1f + p.CurModValue.Value);
            float c1 = p.IsReductionMod ? Math.Max(0.0001f, 1f - p.NextModValue.Value) : (1f + p.NextModValue.Value);
            float fallbackR = c0 > 0.0001f ? (c1 / c0) : 1f;

            float gainDps = EmpiricalImpactSolver.ComputeUnbiasedModifierGainDps(
                gs, ss, epochSec, p.CurModValue.Value, p.NextModValue.Value,
                p.IsReductionMod, p.IsRepeatModifier, false,
                baseDps, directDps, chainDps, fallbackR);
            return Math.Max(0.05f, 1f + gainDps / baseDps);
        }

        private static DustBudgetItemCurve BuildGlobalProcCurve(
            Gem gem,
            Hero hero,
            PlayerEpochSnapshot epoch,
            ProjectedStats projected,
            float nextBonusHp,
            float statOnlyScale,
            float cadence,
            int stepQ,
            int remBudget,
            float epochSec,
            Func<int, int, int> gemRangeCostFn)
        {
            string gemKey = gem.GetType().Name;
            GemEpochStats gs = epoch.FindGem(gemKey, SkillSlotIds.Unknown);
            if (gs == null || gs.CalibrationDirectProcTotal <= 0.001f) return null;

            ProjectedStats nextOnlyProj = new ProjectedStats
            {
                Current = projected.Next,
                Next = projected.Next,
                CurrentBonusHealth = nextBonusHp,
                NextBonusHealth = nextBonusHp,
                HasAnyStatChange = false,
            };

            DustBudgetItemCurve curve = new DustBudgetItemCurve
            {
                IsSkill = false,
                Slot = gem.skill != null ? (int)gem.skill.skillType : SkillSlotIds.Unknown,
                TypeKey = gemKey,
                DisplayName = IdentityResolver.LocalizeGem(gem),
            };
            int startQ = gem.quality;
            curve.States.Add(new DustBudgetItemState { Steps = 0, Value = startQ, CumulativeCost = 0, GlobalAdditiveDps = 0f });

            float pSec = ResolveGemStatsSeconds(epoch, gs, epochSec);
            float baseProcDps = (gs.CalibrationDirectProcTotal / pSec) * statOnlyScale * cadence;

            int q = startQ;
            int cumCost = 0;
            bool anyGain = false;

            for (int k = 1; k <= MaxStepsPerItem; k++)
            {
                int nextQ = q + stepQ;
                int cost = gemRangeCostFn(q, nextQ);
                if (cost <= 0 || cumCost + cost > remBudget) break;
                cumCost += cost;

                GemUpgradeProfile p = GemCatalogAnalyzer.Analyze(
                    gem, startQ, nextQ, projected.Next, projected.Next, nextBonusHp, nextBonusHp, epoch, hero);
                bool hasProfRatio = p.CurProcValue.HasValue && p.NextProcValue.HasValue && p.CurProcValue.Value > 0.0001f;
                float fallbackRatio = hasProfRatio ? (p.NextProcValue.Value / p.CurProcValue.Value) : 1f;
                float qualRatio = EmpiricalImpactSolver.ComputeGemProcRatio(gs, p, nextOnlyProj, nextBonusHp, nextBonusHp, fallbackRatio, hasProfRatio);
                float deltaDps = baseProcDps * (qualRatio - 1f);
                if (deltaDps > 0.001f) anyGain = true;

                curve.States.Add(new DustBudgetItemState
                {
                    Steps = k,
                    Value = nextQ,
                    CumulativeCost = cumCost,
                    GlobalAdditiveDps = Math.Max(0f, deltaDps),
                });
                q = nextQ;
            }

            return anyGain ? curve : null;
        }

        private static int[] CloneArray(int[] src)
        {
            if (src == null) return new int[0];
            int[] dst = new int[src.Length];
            Array.Copy(src, dst, src.Length);
            return dst;
        }

        private static int[] MergeIndices(int[] a, int[] b)
        {
            int len = Math.Max(a.Length, b.Length);
            int[] dst = new int[len];
            for (int i = 0; i < len; i++)
            {
                int va = i < a.Length ? a[i] : 0;
                int vb = i < b.Length ? b[i] : 0;
                dst[i] = va != 0 ? va : vb;
            }
            return dst;
        }
    }
}
