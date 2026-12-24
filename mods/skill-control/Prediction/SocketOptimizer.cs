using System;
using System.Collections.Generic;
using System.Text;

namespace ShapeOfDreamsSkillControl
{
    /// <summary>
    /// S7: Pure-data descriptor of an equipped skill slot for exact deconvolved global socket optimization.
    /// </summary>
    public sealed class SocketSlotModel
    {
        public int SlotId;
        public string SkillName;
        public int MaxCapacity;
        public int BaseElement = -1;
        public int SkillTags;
        public bool CanReceiveCdr = true;
        public float ObservedBaseDps;
        public float ObservedCastRate = 1f;
        public float ObservedHitRate = 1f;
        public float CurrentCooldown;
        public AbilityTimingConstraints Timing;
        public int ObservedCasts;
        public float SlotSeconds = 10f;
    }

    /// <summary>
    /// S7: Pure-data descriptor of an equipped essence for exact deconvolved global socket optimization.
    /// </summary>
    public sealed class SocketGemModel
    {
        public string TypeKey;
        public string DisplayName;
        public int CurrentSlotIndex;
        public bool IsSlotAgnostic;
        public GemUpgradeProfile Profile;
        public float ObservedUptime = 1f;
        public float ObservedProcDps;
        public float FallbackProcDamagePerTrigger;
        public bool TriggersOnHit = true;
    }

    /// <summary>
    /// S7 &amp; A2:
    /// - Bare-slot deconvolution B_s = D_s / prod(M_{g,s}) so penalty gems (e.g. Blossom 0.3x) never hide main DPS slots.
    /// - Real ICD-capped proc frequency valuation replacing the legacy 1.05x heuristic.
    /// - Exact branch-and-bound global assignment solver (&lt; 0.2 ms for &lt;= 12 movable gems) supporting elemental
    ///   conversion x synergy coupling, global-gem capacity offloading, 1-way moves, 2-way swaps, and 3+ slot cycles.
    /// - Ground/Shop Essence Advisor with calibrated/cold-start % DPS for Global essences (A2), Duplicate Merge,
    ///   Dismantle ROI, and Shop Gold ROI.
    /// </summary>
    public static class SocketOptimizer
    {
        private const float ConditionalFallbackUptime = 0.55f;
        private const float MinSwapGainPercent = 1.5f;
        private const int MaxBranchNodes = 32000;

        private static readonly HeroSkillLocation[] Slots =
        {
            HeroSkillLocation.Q,
            HeroSkillLocation.W,
            HeroSkillLocation.E,
            HeroSkillLocation.R,
            HeroSkillLocation.Identity,
            HeroSkillLocation.Movement,
        };

        private sealed class PreparedSlot
        {
            public SocketSlotModel Model;
            public float BareBaseDps;
            public float BareCastRate;
            public float BareHitRate;
            public float BareCooldown;
        }

        private sealed class PreparedGem
        {
            public SocketGemModel Model;
            public int Index;
            public float CalibratedDamagePerProc;
            public float MaxPositiveMult;
            public float MinPenaltyMult;
            public float MaxCdMult;
            public float MaxProcDps;
            public float SortPriority;
        }

        private sealed class BranchSearchState
        {
            public PreparedSlot[] Slots;
            public PreparedGem[] MovableGems;
            public int[] MovableOrder;
            public int[] RemainingCap;
            public int TotalGlobalGems;
            public int TotalCapacity;
            public List<PreparedGem>[] SlotAssigned;
            public int[] CurrentAssign;
            public int[] BestAssign;
            public float BestTotalDps;
            public int NodesVisited;
            public bool[] SlotHasRelevantData;
        }

        /// <summary>
        /// Pure-C# S7 exact global socket optimization solver, directly unit-testable without Unity runtime objects.
        /// </summary>
        public static List<SocketSwapRecommendation> SolveOptimalSocketsCore(
            IList<SocketSlotModel> slots,
            IList<SocketGemModel> gems,
            float buildDps)
        {
            List<SocketSwapRecommendation> results = new List<SocketSwapRecommendation>();
            if (slots == null || slots.Count == 0 || gems == null || gems.Count == 0 || buildDps <= 0.001f)
            {
                return results;
            }

            int sCount = slots.Count;
            PreparedSlot[] pSlots = new PreparedSlot[sCount];
            List<SocketGemModel>[] curGemsBySlot = new List<SocketGemModel>[sCount];
            int totalCapacity = 0;

            for (int s = 0; s < sCount; s++)
            {
                curGemsBySlot[s] = new List<SocketGemModel>();
                pSlots[s] = new PreparedSlot { Model = slots[s] };
                totalCapacity += Math.Max(0, slots[s].MaxCapacity);
            }

            List<SocketGemModel> agnosticGems = new List<SocketGemModel>();
            List<SocketGemModel> activeGems = new List<SocketGemModel>();

            for (int i = 0; i < gems.Count; i++)
            {
                SocketGemModel g = gems[i];
                if (g == null || g.CurrentSlotIndex < 0 || g.CurrentSlotIndex >= sCount) continue;
                curGemsBySlot[g.CurrentSlotIndex].Add(g);
                if (g.IsSlotAgnostic || g.Profile == null || !HasSocketRelevantEffect(g.Profile))
                {
                    agnosticGems.Add(g);
                }
                else
                {
                    activeGems.Add(g);
                }
            }

            if (activeGems.Count == 0) return results;

            // Step 1: Bare-slot deconvolution B_s = D_s / prod(M_{g,s}) and bare trigger rate deconvolution.
            int[] curSlotEffElem = new int[sCount];
            float[] curSlotCdFactorProd = new float[sCount];
            for (int s = 0; s < sCount; s++)
            {
                SocketSlotModel sm = slots[s];
                int effElem = ResolveEffectiveElement(sm.BaseElement, curGemsBySlot[s]);
                curSlotEffElem[s] = effElem;

                float dirProd = 1f;
                float cdFactorProd = 1f;
                for (int gi = 0; gi < curGemsBySlot[s].Count; gi++)
                {
                    SocketGemModel gm = curGemsBySlot[s][gi];
                    if (gm.IsSlotAgnostic || gm.Profile == null) continue;
                    dirProd *= ComputeDirectMultiplier(gm.Profile, effElem, sm.BaseElement, sm.SkillTags, gm.ObservedUptime);
                    cdFactorProd *= ComputeCdFactor(gm.Profile, sm.CanReceiveCdr, sm.Timing.IsUltimate);
                }

                curSlotCdFactorProd[s] = Math.Max(0.05f, cdFactorProd);
                float bareCd = (sm.CurrentCooldown > 0.01f && curSlotCdFactorProd[s] > 0.05f)
                    ? (sm.CurrentCooldown / curSlotCdFactorProd[s])
                    : sm.CurrentCooldown;
                float curCdMult = ComputeCadenceMultiplier(bareCd, curSlotCdFactorProd[s], sm.CanReceiveCdr, sm.Timing, sm.ObservedCasts, sm.SlotSeconds);
                if (curCdMult < 0.05f) curCdMult = 0.05f;

                pSlots[s].BareCooldown = bareCd;
                pSlots[s].BareBaseDps = sm.ObservedBaseDps / Math.Max(0.02f, dirProd * curCdMult);
                pSlots[s].BareCastRate = Math.Max(0.05f, sm.ObservedCastRate) / curCdMult;
                pSlots[s].BareHitRate = Math.Max(0.05f, sm.ObservedHitRate) / curCdMult;
            }

            // Step 2: Calibrate per-proc damage & precompute strictly admissible upper-bound stats for each movable gem.
            int mCount = activeGems.Count;
            PreparedGem[] pGems = new PreparedGem[mCount];
            int[] initialAssign = new int[mCount];

            // Pre-pass: compute max achievable combined CDR cadence boost across all movable gems (for strictly admissible MaxProcDps).
            float[] maxCdMultPerGem = new float[mCount];
            float totalMaxCdProd = 1f;
            for (int i = 0; i < mCount; i++)
            {
                SocketGemModel gm = activeGems[i];
                float bestCdM = 1f;
                for (int s = 0; s < sCount; s++)
                {
                    if (slots[s].MaxCapacity <= 0) continue;
                    float cdFac = ComputeCdFactor(gm.Profile, slots[s].CanReceiveCdr, slots[s].Timing.IsUltimate);
                    float cdMult = ComputeCadenceMultiplier(pSlots[s].BareCooldown, cdFac, slots[s].CanReceiveCdr, slots[s].Timing, slots[s].ObservedCasts, slots[s].SlotSeconds);
                    if (cdMult > bestCdM) bestCdM = cdMult;
                }
                maxCdMultPerGem[i] = bestCdM;
                if (bestCdM > 1f) totalMaxCdProd = Math.Min(20f, totalMaxCdProd * bestCdM);
            }
            float maxProcCdBoost = Math.Max(3f, totalMaxCdProd);

            for (int i = 0; i < mCount; i++)
            {
                SocketGemModel gm = activeGems[i];
                initialAssign[i] = gm.CurrentSlotIndex;
                PreparedGem pg = new PreparedGem
                {
                    Model = gm,
                    Index = i,
                    MaxPositiveMult = 1f,
                    MinPenaltyMult = 1f,
                    MaxCdMult = maxCdMultPerGem[i],
                    MaxProcDps = 0f,
                };

                bool isGlobalOrBaProc = IsGlobalOrBasicAttackProc(gm.Profile);
                if (gm.Profile != null && !gm.Profile.IsAmountChain && !isGlobalOrBaProc)
                {
                    SocketSlotModel curSm = slots[gm.CurrentSlotIndex];
                    float curRate = gm.TriggersOnHit ? curSm.ObservedHitRate : curSm.ObservedCastRate;
                    float effRate = ApplyIcdCap(curRate, gm.Profile.EffectiveDamageIcdSeconds);
                    float curElemFactor = ComputeElementProcFactor(gm.Profile, curSlotEffElem[gm.CurrentSlotIndex], curSm.BaseElement, curSm.SkillTags);
                    if (gm.ObservedProcDps > 0.001f && effRate > 0.001f && curElemFactor > 0.001f)
                    {
                        pg.CalibratedDamagePerProc = gm.ObservedProcDps / (effRate * curElemFactor);
                    }
                    else if (gm.FallbackProcDamagePerTrigger > 0.001f)
                    {
                        pg.CalibratedDamagePerProc = gm.FallbackProcDamagePerTrigger;
                    }
                }

                // Compute conservative strictly admissible upper bounds over all slots and all possible converted elements (-1..3).
                float maxPos = 1f;
                float minPen = 1f;
                float maxProc = 0f;
                for (int s = 0; s < sCount; s++)
                {
                    if (slots[s].MaxCapacity <= 0) continue;
                    float cdFac = ComputeCdFactor(gm.Profile, slots[s].CanReceiveCdr, slots[s].Timing.IsUltimate);
                    float cdMult = ComputeCadenceMultiplier(pSlots[s].BareCooldown, cdFac, slots[s].CanReceiveCdr, slots[s].Timing, slots[s].ObservedCasts, slots[s].SlotSeconds);
                    for (int elem = -1; elem <= 3; elem++)
                    {
                        float up = (s == gm.CurrentSlotIndex) ? gm.ObservedUptime : (gm.Profile.IsConditionalMod ? ConditionalFallbackUptime : 1f);
                        float dm = ComputeDirectMultiplier(gm.Profile, elem, slots[s].BaseElement, slots[s].SkillTags, up);
                        float totalM = dm * cdMult;
                        if (totalM > maxPos) maxPos = totalM;
                        if (totalM < minPen) minPen = totalM;

                        if (pg.CalibratedDamagePerProc > 0.001f)
                        {
                            float rate = ApplyIcdCap((gm.TriggersOnHit ? pSlots[s].BareHitRate : pSlots[s].BareCastRate) * maxProcCdBoost, gm.Profile.EffectiveDamageIcdSeconds);
                            float pd = pg.CalibratedDamagePerProc * rate * ComputeElementProcFactor(gm.Profile, elem, slots[s].BaseElement, slots[s].SkillTags);
                            if (pd > maxProc) maxProc = pd;
                        }
                    }
                }

                pg.MaxPositiveMult = maxPos;
                pg.MinPenaltyMult = minPen;
                pg.MaxProcDps = maxProc;
                bool isConverter = gm.Profile.ConvertElement != -1;
                pg.SortPriority = (isConverter ? 100f : 0f) + Math.Abs(maxPos - 1f) * 20f + Math.Abs(1f - minPen) * 25f + (maxProc / Math.Max(1f, buildDps)) * 30f;
                pGems[i] = pg;
            }

            // Evaluate exact baseline total DPS across all slots under initialAssign.
            float baselineTotal = EvaluateLayoutTotalDps(pSlots, pGems, initialAssign);

            // Step 3: Exact Branch-and-Bound global assignment search over movable non-global gems.
            int[] order = new int[mCount];
            for (int i = 0; i < mCount; i++) order[i] = i;
            Array.Sort(order, delegate(int a, int b) { return pGems[b].SortPriority.CompareTo(pGems[a].SortPriority); });

            BranchSearchState state = new BranchSearchState
            {
                Slots = pSlots,
                MovableGems = pGems,
                MovableOrder = order,
                RemainingCap = new int[sCount],
                TotalGlobalGems = agnosticGems.Count,
                TotalCapacity = totalCapacity,
                SlotAssigned = new List<PreparedGem>[sCount],
                CurrentAssign = new int[mCount],
                BestAssign = new int[mCount],
                BestTotalDps = baselineTotal,
                NodesVisited = 0,
                SlotHasRelevantData = new bool[sCount],
            };
            for (int s = 0; s < sCount; s++)
            {
                state.RemainingCap[s] = Math.Max(0, slots[s].MaxCapacity);
                state.SlotAssigned[s] = new List<PreparedGem>(4);
                state.SlotHasRelevantData[s] = pSlots[s].BareBaseDps > 0.001f || slots[s].ObservedCastRate > 0.05f;
            }
            Array.Copy(initialAssign, state.BestAssign, mCount);

            if (mCount <= 12)
            {
                SearchOptimalAssignment(state, 0);
            }
            else
            {
                // Safety fallback for modded >12-gem inventories: hill-climb 1-way + 2-way + 3-way cycles to convergence.
                HillClimbFallback(state);
            }

            float optimalGainPct = (state.BestTotalDps - baselineTotal) / buildDps * 100f;
            if (optimalGainPct < MinSwapGainPercent)
            {
                return results;
            }

            // Step 4: Assign displaced slot-agnostic (global) gems into leftover capacity with minimal moves.
            List<SocketGemModel> allGems = new List<SocketGemModel>(mCount + agnosticGems.Count);
            int[] finalSlotForAll = new int[mCount + agnosticGems.Count];
            int[] assignedCountBySlot = new int[sCount];

            for (int i = 0; i < mCount; i++)
            {
                allGems.Add(activeGems[i]);
                finalSlotForAll[i] = state.BestAssign[i];
                assignedCountBySlot[state.BestAssign[i]]++;
            }

            // Keep agnostic gems in their current slot if space remains; otherwise move them into any open slot.
            List<int> displacedAgnosticIndices = new List<int>();
            for (int i = 0; i < agnosticGems.Count; i++)
            {
                int idx = mCount + i;
                allGems.Add(agnosticGems[i]);
                int curS = agnosticGems[i].CurrentSlotIndex;
                if (assignedCountBySlot[curS] < slots[curS].MaxCapacity)
                {
                    finalSlotForAll[idx] = curS;
                    assignedCountBySlot[curS]++;
                }
                else
                {
                    finalSlotForAll[idx] = -1;
                    displacedAgnosticIndices.Add(idx);
                }
            }
            for (int di = 0; di < displacedAgnosticIndices.Count; di++)
            {
                int idx = displacedAgnosticIndices[di];
                int placed = -1;
                for (int s = 0; s < sCount; s++)
                {
                    if (assignedCountBySlot[s] < slots[s].MaxCapacity)
                    {
                        placed = s;
                        assignedCountBySlot[s]++;
                        break;
                    }
                }
                finalSlotForAll[idx] = placed >= 0 ? placed : allGems[idx].CurrentSlotIndex;
            }

            // Step 5: Decompose optimal displacement graph into minimal 2-way swaps, 3+ slot cycles, and 1-way moves.
            DecomposeMovesIntoRecommendations(pSlots, pGems, activeGems, allGems, initialAssign, finalSlotForAll, buildDps, results);

            results.Sort(delegate(SocketSwapRecommendation x, SocketSwapRecommendation y)
            {
                return y.BuildDpsGainPercent.CompareTo(x.BuildDpsGainPercent);
            });
            return results;
        }

        private static void SearchOptimalAssignment(BranchSearchState st, int depth)
        {
            if (st.NodesVisited >= MaxBranchNodes) return;
            st.NodesVisited++;

            int mCount = st.MovableGems.Length;
            if (depth == mCount)
            {
                float total = 0f;
                for (int s = 0; s < st.Slots.Length; s++)
                {
                    total += EvaluateSingleSlot(st.Slots[s], s, st.SlotAssigned[s]);
                }
                if (total > st.BestTotalDps + 0.0005f)
                {
                    st.BestTotalDps = total;
                    Array.Copy(st.CurrentAssign, st.BestAssign, mCount);
                }
                return;
            }

            // Admissible upper bound pruning (strictly >= true achievable optimum).
            if (depth > 0 && ComputeUpperBound(st, depth) <= st.BestTotalDps + 0.0005f)
            {
                return;
            }

            int gemIdx = st.MovableOrder[depth];
            PreparedGem pg = st.MovableGems[gemIdx];
            int sCount = st.Slots.Length;

            // Try the gem's current slot first so good incumbents are found immediately.
            int prefSlot = pg.Model.CurrentSlotIndex;
            bool triedZeroUtilitySlot = false;

            for (int pass = 0; pass < sCount; pass++)
            {
                int s = (prefSlot + pass) % sCount;
                if (st.RemainingCap[s] <= 0) continue;

                // Symmetry break: if a slot has 0 bare DPS, 0 proc potential, no assigned gems, and no element/CDR distinction, only branch once.
                if (st.Slots[s].BareBaseDps <= 0.001f && st.SlotAssigned[s].Count == 0 && pg.CalibratedDamagePerProc <= 0.001f && st.Slots[s].Model.BaseElement < 0)
                {
                    if (triedZeroUtilitySlot) continue;
                    triedZeroUtilitySlot = true;
                }

                st.RemainingCap[s]--;
                st.SlotAssigned[s].Add(pg);
                st.CurrentAssign[gemIdx] = s;

                SearchOptimalAssignment(st, depth + 1);

                st.SlotAssigned[s].RemoveAt(st.SlotAssigned[s].Count - 1);
                st.RemainingCap[s]++;
            }
        }

        private static float ComputeUpperBound(BranchSearchState st, int depth)
        {
            int sCount = st.Slots.Length;
            float maxSlotDps = 0f;
            float sumBase = 0f;
            float sumProc = 0f;

            for (int s = 0; s < sCount; s++)
            {
                float slotBase;
                float slotProc;
                EvaluateSingleSlotParts(st.Slots[s], s, st.SlotAssigned[s], out slotBase, out slotProc);
                sumBase += slotBase;
                sumProc += slotProc;
                if (slotBase > maxSlotDps) maxSlotDps = slotBase;
            }

            float posMultProd = 1f;
            float remCdMultProd = 1f;
            float remProcMax = 0f;

            for (int d = depth; d < st.MovableGems.Length; d++)
            {
                PreparedGem rg = st.MovableGems[st.MovableOrder[d]];
                if (rg.Model.Profile != null && rg.Model.Profile.ConvertElement != -1)
                {
                    // Converters are sorted first; never prune until all converters are assigned.
                    return float.MaxValue;
                }
                if (rg.MaxPositiveMult > 1f) posMultProd *= rg.MaxPositiveMult;
                if (rg.MaxCdMult > 1f) remCdMultProd *= rg.MaxCdMult;
                remProcMax += rg.MaxProcDps;
            }

            // Strictly admissible upper bound:
            // - All remaining positive multipliers concentrated onto the highest-DPS slot (maxSlotDps * posMultProd + otherBase)
            // - Already-assigned proc DPS can still be boosted by any remaining unassigned CDR gems (* remCdMultProd)
            // - Plus sum of maximum possible proc DPS across remaining unassigned gems.
            float otherBase = Math.Max(0f, sumBase - maxSlotDps);
            float optimisticBase = maxSlotDps * posMultProd + otherBase;
            return optimisticBase + sumProc * remCdMultProd + remProcMax;
        }

        private static void HillClimbFallback(BranchSearchState st)
        {
            int m = st.MovableGems.Length;
            int sCount = st.Slots.Length;
            int[] assign = new int[m];
            Array.Copy(st.BestAssign, assign, m);
            int[] occ = new int[sCount];
            for (int i = 0; i < m; i++) occ[assign[i]]++;

            bool improved = true;
            for (int iter = 0; iter < 8 && improved; iter++)
            {
                improved = false;
                for (int i = 0; i < m; i++)
                {
                    int from = assign[i];
                    for (int to = 0; to < sCount; to++)
                    {
                        if (to == from || occ[to] >= st.Slots[to].Model.MaxCapacity) continue;
                        assign[i] = to;
                        float cand = EvaluateLayoutTotalDps(st.Slots, st.MovableGems, assign);
                        if (cand > st.BestTotalDps + 0.0005f)
                        {
                            st.BestTotalDps = cand;
                            occ[from]--;
                            occ[to]++;
                            from = to;
                            improved = true;
                            Array.Copy(assign, st.BestAssign, m);
                        }
                        else
                        {
                            assign[i] = from;
                        }
                    }
                }
                for (int i = 0; i < m; i++)
                {
                    for (int j = i + 1; j < m; j++)
                    {
                        if (assign[i] == assign[j]) continue;
                        int a = assign[i], b = assign[j];
                        assign[i] = b; assign[j] = a;
                        float cand = EvaluateLayoutTotalDps(st.Slots, st.MovableGems, assign);
                        if (cand > st.BestTotalDps + 0.0005f)
                        {
                            st.BestTotalDps = cand;
                            improved = true;
                            Array.Copy(assign, st.BestAssign, m);
                        }
                        else
                        {
                            assign[i] = a; assign[j] = b;
                        }
                    }
                }
            }
        }

        private static void DecomposeMovesIntoRecommendations(
            PreparedSlot[] pSlots,
            PreparedGem[] pGems,
            List<SocketGemModel> activeGems,
            List<SocketGemModel> allGems,
            int[] initialActiveAssign,
            int[] finalAllAssign,
            float buildDps,
            List<SocketSwapRecommendation> results)
        {
            int activeCount = activeGems.Count;
            int totalCount = allGems.Count;
            int sCount = pSlots.Length;

            bool[] used = new bool[totalCount];
            List<int> movedIndices = new List<int>();
            for (int i = 0; i < totalCount; i++)
            {
                if (allGems[i].CurrentSlotIndex != finalAllAssign[i])
                {
                    movedIndices.Add(i);
                }
            }
            if (movedIndices.Count == 0) return;

            int[] workingActive = new int[activeCount];
            Array.Copy(initialActiveAssign, workingActive, activeCount);
            float curDps = EvaluateLayoutTotalDps(pSlots, pGems, workingActive);

            // 1. Extract all 2-cycles (A <-> B)
            for (int a = 0; a < movedIndices.Count; a++)
            {
                int i = movedIndices[a];
                if (used[i]) continue;
                int fromI = allGems[i].CurrentSlotIndex;
                int toI = finalAllAssign[i];

                for (int b = a + 1; b < movedIndices.Count; b++)
                {
                    int j = movedIndices[b];
                    if (used[j]) continue;
                    if (allGems[j].CurrentSlotIndex == toI && finalAllAssign[j] == fromI)
                    {
                        used[i] = true;
                        used[j] = true;
                        int[] nextActive = (int[])workingActive.Clone();
                        if (i < activeCount) nextActive[i] = toI;
                        if (j < activeCount) nextActive[j] = fromI;
                        float nextDps = EvaluateLayoutTotalDps(pSlots, pGems, nextActive);
                        float gainPct = (nextDps - curDps) / buildDps * 100f;

                        // Only commit workingActive/curDps when the move is actually emitted!
                        if (gainPct >= MinSwapGainPercent)
                        {
                            workingActive = nextActive;
                            curDps = nextDps;
                            // Put active (non-agnostic) gem first if one is global.
                            int primary = (i < activeCount || j >= activeCount) ? i : j;
                            int secondary = (primary == i) ? j : i;
                            SocketGemModel g1 = allGems[primary];
                            SocketGemModel g2 = allGems[secondary];
                            SocketSlotModel sFrom = pSlots[g1.CurrentSlotIndex].Model;
                            SocketSlotModel sTo = pSlots[finalAllAssign[primary]].Model;

                            results.Add(new SocketSwapRecommendation
                            {
                                GemTypeKey = g1.TypeKey,
                                GemDisplayName = g1.DisplayName,
                                FromSlot = sFrom.SlotId,
                                ToSlot = sTo.SlotId,
                                FromSkillName = sFrom.SkillName,
                                ToSkillName = sTo.SkillName,
                                BuildDpsGainPercent = gainPct,
                                Reason = Loc.T("对调收益更高", "Higher net DPS via 2-way swap"),
                                IsTwoWaySwap = true,
                                SwapBackGemTypeKey = g2.TypeKey,
                                SwapBackGemDisplayName = g2.DisplayName,
                            });
                        }
                        break;
                    }
                }
            }

            // 2. Extract 3+ cycles (A -> B -> C -> ... -> A)
            bool foundCycle = true;
            while (foundCycle)
            {
                foundCycle = false;
                List<int> cycleEdgeIdx = FindDirectedCycle(allGems, finalAllAssign, movedIndices, used, sCount);
                if (cycleEdgeIdx != null && cycleEdgeIdx.Count >= 3)
                {
                    foundCycle = true;
                    int[] nextActive = (int[])workingActive.Clone();
                    for (int c = 0; c < cycleEdgeIdx.Count; c++)
                    {
                        int idx = cycleEdgeIdx[c];
                        used[idx] = true;
                        if (idx < activeCount) nextActive[idx] = finalAllAssign[idx];
                    }
                    float nextDps = EvaluateLayoutTotalDps(pSlots, pGems, nextActive);
                    float gainPct = (nextDps - curDps) / buildDps * 100f;

                    if (gainPct >= MinSwapGainPercent)
                    {
                        workingActive = nextActive;
                        curDps = nextDps;
                        int firstIdx = cycleEdgeIdx[0];
                        SocketGemModel g0 = allGems[firstIdx];
                        SocketSlotModel s0From = pSlots[g0.CurrentSlotIndex].Model;
                        SocketSlotModel s0To = pSlots[finalAllAssign[firstIdx]].Model;

                        SocketSwapRecommendation rec = new SocketSwapRecommendation
                        {
                            GemTypeKey = g0.TypeKey,
                            GemDisplayName = g0.DisplayName,
                            FromSlot = s0From.SlotId,
                            ToSlot = s0To.SlotId,
                            FromSkillName = s0From.SkillName,
                            ToSkillName = s0To.SkillName,
                            BuildDpsGainPercent = gainPct,
                            Reason = string.Format(Loc.T("{0}槽轮换达全局最优", "{0}-slot rotation reaches global optimum"), cycleEdgeIdx.Count),
                            IsCycleSwap = true,
                        };
                        for (int c = 0; c < cycleEdgeIdx.Count; c++)
                        {
                            int idx = cycleEdgeIdx[c];
                            SocketGemModel gc = allGems[idx];
                            SocketSlotModel sf = pSlots[gc.CurrentSlotIndex].Model;
                            SocketSlotModel stSlot = pSlots[finalAllAssign[idx]].Model;
                            rec.CycleSteps.Add(new SocketCycleStep
                            {
                                GemTypeKey = gc.TypeKey,
                                GemDisplayName = gc.DisplayName,
                                FromSlot = sf.SlotId,
                                ToSlot = stSlot.SlotId,
                                FromSkillName = sf.SkillName,
                                ToSkillName = stSlot.SkillName,
                            });
                        }
                        results.Add(rec);
                    }
                }
            }

            // 3. Remaining acyclic moves (including capacity-chained moves where an agnostic gem vacates a full slot)
            List<int> remList = new List<int>();
            for (int m = 0; m < movedIndices.Count; m++)
            {
                if (!used[movedIndices[m]]) remList.Add(movedIndices[m]);
            }

            // Group connected chains (e.g. GlobalGem: Q -> Dash followed by AmpGem: W -> Q) so zero-loss vacates aren't dropped!
            for (int r = 0; r < remList.Count; r++)
            {
                int idx = remList[r];
                if (used[idx]) continue;

                // Try to walk chain starting at an edge whose target has no remaining outgoing edge (the vacate step goes first!).
                List<int> chain = ExtractAcyclicChain(allGems, finalAllAssign, remList, used, idx);
                int[] nextActive = (int[])workingActive.Clone();
                for (int c = 0; c < chain.Count; c++)
                {
                    int ci = chain[c];
                    used[ci] = true;
                    if (ci < activeCount) nextActive[ci] = finalAllAssign[ci];
                }
                float nextDps = EvaluateLayoutTotalDps(pSlots, pGems, nextActive);
                float gainPct = (nextDps - curDps) / buildDps * 100f;

                if (gainPct < MinSwapGainPercent) continue;
                workingActive = nextActive;
                curDps = nextDps;

                if (chain.Count == 1)
                {
                    int only = chain[0];
                    SocketGemModel g = allGems[only];
                    SocketSlotModel sf = pSlots[g.CurrentSlotIndex].Model;
                    SocketSlotModel stSlot = pSlots[finalAllAssign[only]].Model;
                    results.Add(new SocketSwapRecommendation
                    {
                        GemTypeKey = g.TypeKey,
                        GemDisplayName = g.DisplayName,
                        FromSlot = sf.SlotId,
                        ToSlot = stSlot.SlotId,
                        FromSkillName = sf.SkillName,
                        ToSkillName = stSlot.SkillName,
                        BuildDpsGainPercent = gainPct,
                        Reason = PickSingleMoveReason(g, sf, stSlot),
                    });
                }
                else
                {
                    // Multi-step vacate chain (e.g. move Perfection Q->Dash, then move Amp W->Q)
                    int primary = chain[chain.Count - 1];
                    SocketGemModel gp = allGems[primary];
                    SocketSlotModel sfp = pSlots[gp.CurrentSlotIndex].Model;
                    SocketSlotModel stp = pSlots[finalAllAssign[primary]].Model;
                    SocketSwapRecommendation rec = new SocketSwapRecommendation
                    {
                        GemTypeKey = gp.TypeKey,
                        GemDisplayName = gp.DisplayName,
                        FromSlot = sfp.SlotId,
                        ToSlot = stp.SlotId,
                        FromSkillName = sfp.SkillName,
                        ToSkillName = stp.SkillName,
                        BuildDpsGainPercent = gainPct,
                        Reason = Loc.T("腾槽连移达全局最优", "Multi-step move reaches global optimum"),
                        IsCycleSwap = true,
                    };
                    for (int c = 0; c < chain.Count; c++)
                    {
                        int ci = chain[c];
                        SocketGemModel gc = allGems[ci];
                        SocketSlotModel sf = pSlots[gc.CurrentSlotIndex].Model;
                        SocketSlotModel stSlot = pSlots[finalAllAssign[ci]].Model;
                        rec.CycleSteps.Add(new SocketCycleStep
                        {
                            GemTypeKey = gc.TypeKey,
                            GemDisplayName = gc.DisplayName,
                            FromSlot = sf.SlotId,
                            ToSlot = stSlot.SlotId,
                            FromSkillName = sf.SkillName,
                            ToSkillName = stSlot.SkillName,
                        });
                    }
                    results.Add(rec);
                }
            }
        }

        private static List<int> FindDirectedCycle(
            List<SocketGemModel> allGems,
            int[] finalAllAssign,
            List<int> movedIndices,
            bool[] used,
            int sCount)
        {
            List<int>[] outEdges = new List<int>[sCount];
            for (int s = 0; s < sCount; s++) outEdges[s] = new List<int>();
            for (int i = 0; i < movedIndices.Count; i++)
            {
                int idx = movedIndices[i];
                if (used[idx]) continue;
                outEdges[allGems[idx].CurrentSlotIndex].Add(idx);
            }

            int[] state = new int[sCount]; // 0=unvisited, 1=visiting, 2=done
            int[] parentEdge = new int[sCount];
            for (int s = 0; s < sCount; s++) parentEdge[s] = -1;

            for (int start = 0; start < sCount; start++)
            {
                if (state[start] != 0 || outEdges[start].Count == 0) continue;
                List<int> found = DfsCycle(start, allGems, finalAllAssign, outEdges, state, parentEdge);
                if (found != null) return found;
            }
            return null;
        }

        private static List<int> DfsCycle(
            int u,
            List<SocketGemModel> allGems,
            int[] finalAllAssign,
            List<int>[] outEdges,
            int[] state,
            int[] parentEdge)
        {
            state[u] = 1;
            for (int i = 0; i < outEdges[u].Count; i++)
            {
                int edgeIdx = outEdges[u][i];
                int v = finalAllAssign[edgeIdx];
                if (state[v] == 1)
                {
                    // Reconstruct cycle from v -> ... -> u -> v
                    List<int> rev = new List<int>();
                    rev.Add(edgeIdx);
                    int cur = u;
                    int guard = 0;
                    while (cur != v && guard++ < 16)
                    {
                        int pe = parentEdge[cur];
                        if (pe < 0) break;
                        rev.Add(pe);
                        cur = allGems[pe].CurrentSlotIndex;
                    }
                    rev.Reverse();
                    return rev;
                }
                if (state[v] == 0)
                {
                    parentEdge[v] = edgeIdx;
                    List<int> sub = DfsCycle(v, allGems, finalAllAssign, outEdges, state, parentEdge);
                    if (sub != null) return sub;
                }
            }
            state[u] = 2;
            return null;
        }

        private static List<int> ExtractAcyclicChain(
            List<SocketGemModel> allGems,
            int[] finalAllAssign,
            List<int> remList,
            bool[] used,
            int seedIdx)
        {
            // Walk downstream (toSlot -> outgoing edge) and upstream (fromSlot <- incoming edge), ordering downstream (vacating move) first!
            List<int> chain = new List<int>();
            HashSet<int> inChain = new HashSet<int>();
            chain.Add(seedIdx);
            inChain.Add(seedIdx);

            // Walk downstream (prepend so vacating move executes first!)
            int head = seedIdx;
            for (int g = 0; g < 8; g++)
            {
                int targetSlot = finalAllAssign[head];
                int nextEdge = -1;
                for (int i = 0; i < remList.Count; i++)
                {
                    int cand = remList[i];
                    if (used[cand] || inChain.Contains(cand)) continue;
                    if (allGems[cand].CurrentSlotIndex == targetSlot)
                    {
                        nextEdge = cand;
                        break;
                    }
                }
                if (nextEdge < 0) break;
                chain.Insert(0, nextEdge);
                inChain.Add(nextEdge);
                head = nextEdge;
            }

            // Walk upstream (append moves that enter freed slots)
            int tail = seedIdx;
            for (int g = 0; g < 8; g++)
            {
                int sourceSlot = allGems[tail].CurrentSlotIndex;
                int prevEdge = -1;
                for (int i = 0; i < remList.Count; i++)
                {
                    int cand = remList[i];
                    if (used[cand] || inChain.Contains(cand)) continue;
                    if (finalAllAssign[cand] == sourceSlot)
                    {
                        prevEdge = cand;
                        break;
                    }
                }
                if (prevEdge < 0) break;
                chain.Add(prevEdge);
                inChain.Add(prevEdge);
                tail = prevEdge;
            }
            return chain;
        }

        private static string PickSingleMoveReason(SocketGemModel g, SocketSlotModel fromSlot, SocketSlotModel toSlot)
        {
            if (g.Profile != null)
            {
                if (g.Profile.IsReductionMod && !IsGlobalModifier(g.Profile))
                    return Loc.T("减伤词条移至低占比槽", "Moves damage penalty off main DPS slot");
                if (g.Profile.OldCdFactor.HasValue && Math.Abs(g.Profile.OldCdFactor.Value - 1f) > 0.01f
                    && g.Profile.RequiresCdr && !fromSlot.CanReceiveCdr && toSlot.CanReceiveCdr)
                    return Loc.T("原槽不吃冷却急速", "Source ignores CDR");
                if (g.Profile.SynergyElement >= 0 && MatchesElement(toSlot.BaseElement, toSlot.BaseElement, toSlot.SkillTags, g.Profile.SynergyElement))
                    return Loc.T("元素联动收益更高", "Stronger elemental synergy");
                if (g.ObservedProcDps > 0.001f && !g.Profile.IsAmountChain && !IsGlobalOrBasicAttackProc(g.Profile))
                    return Loc.T("高频施法槽触发更多", "Higher trigger cadence slot");
            }
            return Loc.T("高占比输出槽收益更高", "Higher DPS share slot");
        }

        private static float EvaluateLayoutTotalDps(PreparedSlot[] pSlots, PreparedGem[] pGems, int[] assign)
        {
            int sCount = pSlots.Length;
            List<PreparedGem>[] perSlot = new List<PreparedGem>[sCount];
            for (int s = 0; s < sCount; s++) perSlot[s] = new List<PreparedGem>(4);
            for (int i = 0; i < pGems.Length; i++)
            {
                int s = assign[i];
                if (s >= 0 && s < sCount) perSlot[s].Add(pGems[i]);
            }
            float total = 0f;
            for (int s = 0; s < sCount; s++)
            {
                total += EvaluateSingleSlot(pSlots[s], s, perSlot[s]);
            }
            return total;
        }

        private static float EvaluateSingleSlot(PreparedSlot ps, int slotIdx, List<PreparedGem> assigned)
        {
            float baseDps, procDps;
            EvaluateSingleSlotParts(ps, slotIdx, assigned, out baseDps, out procDps);
            return baseDps + procDps;
        }

        private static void EvaluateSingleSlotParts(
            PreparedSlot ps,
            int slotIdx,
            List<PreparedGem> assigned,
            out float baseDps,
            out float procDps)
        {
            SocketSlotModel sm = ps.Model;
            int effElem = sm.BaseElement;
            if (assigned != null && assigned.Count > 0)
            {
                effElem = ResolveEffectiveElementPrepared(sm.BaseElement, assigned);
            }

            float dirProd = 1f;
            float cdFactorProd = 1f;
            if (assigned != null)
            {
                for (int i = 0; i < assigned.Count; i++)
                {
                    PreparedGem pg = assigned[i];
                    if (pg.Model.Profile == null) continue;
                    float up = (pg.Model.CurrentSlotIndex == slotIdx)
                        ? pg.Model.ObservedUptime
                        : (pg.Model.Profile.IsConditionalMod ? ConditionalFallbackUptime : 1f);
                    dirProd *= ComputeDirectMultiplier(pg.Model.Profile, effElem, sm.BaseElement, sm.SkillTags, up);
                    cdFactorProd *= ComputeCdFactor(pg.Model.Profile, sm.CanReceiveCdr, sm.Timing.IsUltimate);
                }
            }

            float cdMult = ComputeCadenceMultiplier(ps.BareCooldown, cdFactorProd, sm.CanReceiveCdr, sm.Timing, sm.ObservedCasts, sm.SlotSeconds);
            baseDps = ps.BareBaseDps * dirProd * cdMult;

            procDps = 0f;
            if (assigned != null)
            {
                for (int i = 0; i < assigned.Count; i++)
                {
                    PreparedGem pg = assigned[i];
                    if (pg.CalibratedDamagePerProc <= 0.001f || pg.Model.Profile == null) continue;
                    float rate = (pg.Model.TriggersOnHit ? ps.BareHitRate : ps.BareCastRate) * cdMult;
                    float cappedRate = ApplyIcdCap(rate, pg.Model.Profile.EffectiveDamageIcdSeconds);
                    float elemFactor = ComputeElementProcFactor(pg.Model.Profile, effElem, sm.BaseElement, sm.SkillTags);
                    procDps += pg.CalibratedDamagePerProc * cappedRate * elemFactor;
                }
            }
        }

        private static int ResolveEffectiveElement(int baseElement, List<SocketGemModel> gems)
        {
            int elem = baseElement;
            bool invert = false;
            for (int i = 0; i < gems.Count; i++)
            {
                GemUpgradeProfile p = gems[i].Profile;
                if (p == null) continue;
                if (p.ConvertElement >= 0) elem = p.ConvertElement;
                else if (p.ConvertElement == -2) invert = !invert;
            }
            return invert ? InvertElement(elem) : elem;
        }

        private static int ResolveEffectiveElementPrepared(int baseElement, List<PreparedGem> gems)
        {
            int elem = baseElement;
            bool invert = false;
            for (int i = 0; i < gems.Count; i++)
            {
                GemUpgradeProfile p = gems[i].Model.Profile;
                if (p == null) continue;
                if (p.ConvertElement >= 0) elem = p.ConvertElement;
                else if (p.ConvertElement == -2) invert = !invert;
            }
            return invert ? InvertElement(elem) : elem;
        }

        private static int InvertElement(int elem)
        {
            if (elem == GemRegistry.ElementFire) return GemRegistry.ElementCold;
            if (elem == GemRegistry.ElementCold) return GemRegistry.ElementFire;
            if (elem == GemRegistry.ElementLight) return GemRegistry.ElementDark;
            if (elem == GemRegistry.ElementDark) return GemRegistry.ElementLight;
            return elem;
        }

        private static bool MatchesElement(int effElem, int baseElem, int skillTags, int targetElem)
        {
            if (effElem == targetElem) return true;
            // Support multi-element skills (e.g. St_R_Smite = Fire|Light) when no converter overwrote the element.
            if (effElem == baseElem && ColdStartSolver.TagsMatchElement(skillTags, targetElem)) return true;
            return false;
        }

        private static bool IsOnCastProc(GemUpgradeProfile prof, string gemKey)
        {
            if (prof != null && prof.TriggersOnCast) return true;
            string key = !string.IsNullOrEmpty(gemKey) ? gemKey : (prof != null ? prof.GemKey : null);
            GemDescriptor d = GemRegistry.GetDescriptor(key);
            return d != null && d.TriggersOnCast;
        }

        private static bool IsGlobalModifier(GemUpgradeProfile prof)
        {
            if (prof == null) return false;
            if (prof.IsGlobalModifier) return true;
            GemDescriptor d = GemRegistry.GetDescriptor(prof.GemKey);
            return d != null && d.IsGlobalModifier;
        }

        private static bool IsGlobalOrBasicAttackProc(GemUpgradeProfile prof)
        {
            if (prof == null) return false;
            if (prof.IsGlobalProc || prof.IsBasicAttackProc) return true;
            GemDescriptor d = GemRegistry.GetDescriptor(prof.GemKey);
            return d != null && (d.IsGlobalProc || d.IsBasicAttackProc);
        }

        private static float ApplyIcdCap(float rawRate, float icdSeconds)
        {
            float r = Math.Max(0f, rawRate);
            if (icdSeconds > 0.05f)
            {
                float maxRate = 1f / icdSeconds;
                if (r > maxRate) r = maxRate;
            }
            return r;
        }

        private static float ComputeElementProcFactor(GemUpgradeProfile prof, int effElem, int baseElem, int skillTags)
        {
            if (prof == null) return 1f;
            if (prof.GemKey == "Gem_R_Frost")
            {
                // IL verified: Gem_R_Frost ONLY triggers on Cold damage.
                return MatchesElement(effElem, baseElem, skillTags, GemRegistry.ElementCold) ? 1f : 0f;
            }
            if (prof.GemKey == "Gem_E_Fever" || prof.GemKey == "Gem_R_Lava")
            {
                // IL verified: Gem_E_Fever & Gem_R_Lava ONLY trigger on Fire damage (0% proc on non-Fire slots).
                return MatchesElement(effElem, baseElem, skillTags, GemRegistry.ElementFire) ? 1f : 0f;
            }
            if (prof.GemKey == "Gem_C_Charcoal")
            {
                // IL verified: Charcoal uses stronger fireDamage formula when target has fireStack.
                return MatchesElement(effElem, baseElem, skillTags, GemRegistry.ElementFire) ? 1.65f : 1f;
            }
            if (prof.SynergyElement >= 0)
            {
                bool match = MatchesElement(effElem, baseElem, skillTags, prof.SynergyElement);
                if (prof.GemKey == "Gem_E_Apathy" || prof.GemKey == "Gem_R_Rigidity" || prof.GemKey == "Gem_U_GlacialCore")
                {
                    return match ? 1.15f : 0.75f;
                }
                if (match) return 1.10f;
            }
            return 1f;
        }

        private static float ComputeDirectMultiplier(GemUpgradeProfile prof, int effElem, int baseElem, int skillTags, float uptime)
        {
            if (prof == null) return 1f;
            float m = 1f;
            // IL verified (Gem_E_Apathy::OnEquipSkill): owner.dealtDamageProcessor applies -25% globally regardless of slot,
            // so global modifiers must NEVER be treated as slot-local multipliers in socket optimization!
            if (prof.CurModValue.HasValue && !IsGlobalModifier(prof))
            {
                float v = prof.CurModValue.Value;
                if (MatchesElement(effElem, baseElem, skillTags, GemRegistry.ElementLight) && prof.LightAmpOverride.HasValue)
                {
                    v = prof.LightAmpOverride.Value;
                }
                float eff = prof.IsConditionalMod ? (v * uptime) : v;
                if (prof.GemKey == "Gem_R_Bleak"
                    && (MatchesElement(effElem, baseElem, skillTags, GemRegistry.ElementCold) || (skillTags & (int)DescriptionTags.HardCC) != 0))
                {
                    eff = v * 0.85f;
                }
                else if (prof.GemKey == "Gem_U_EternalFlame" && !MatchesElement(effElem, baseElem, skillTags, GemRegistry.ElementFire))
                {
                    eff = v * 0.25f;
                }
                // Note: IL verified Gem_E_Umbra::Amplify applies critChance * dmgAmpCritConversionRatio to ALL damage
                // regardless of element (only its heal is Dark-gated), so NO non-Dark damage penalty here!
                m *= prof.IsReductionMod
                    ? Math.Max(0.05f, 1f - Math.Max(0f, Math.Min(0.95f, eff)))
                    : Math.Max(0.05f, 1f + eff);
            }

            if (prof.IsAmountChain && prof.CurProcValue.HasValue && prof.CurProcValue.Value > 0.005f)
            {
                float chainVal = prof.CurProcValue.Value;
                if (prof.GemKey == "Gem_L_PureWhite")
                {
                    // PureWhite fires 3 + Light stacks projectiles on 10s ICD empowered cast.
                    float lightBonus = MatchesElement(effElem, baseElem, skillTags, GemRegistry.ElementLight) ? 1.33f : 1f;
                    chainVal *= 3f * 0.35f * lightBonus;
                }
                float chainWeight = prof.IsOtherTarget ? 0.65f : 0.75f;
                m *= 1f + chainVal * chainWeight;
            }
            return m;
        }

        private static float ComputeCdFactor(GemUpgradeProfile prof, bool canCdr, bool isUltimate)
        {
            if (prof == null || !prof.OldCdFactor.HasValue || prof.OldCdFactor.Value <= 0.05f) return 1f;
            if (prof.RequiresCdr && !canCdr) return 1f;
            if (prof.UltimateOnlyCdr && !isUltimate) return 1f;
            return prof.OldCdFactor.Value;
        }

        private static float ComputeCadenceMultiplier(
            float bareCooldown,
            float cdFactorProd,
            bool canCdr,
            AbilityTimingConstraints timing,
            int observedCasts,
            float slotSeconds)
        {
            if (!canCdr || Math.Abs(cdFactorProd - 1f) <= 0.0001f) return 1f;
            return EmpiricalImpactSolver.ComputeEffectiveCadenceFromFactor(
                bareCooldown, 1f, Math.Max(0.05f, cdFactorProd), timing, observedCasts, slotSeconds);
        }

        public static List<SocketSwapRecommendation> OptimizeEquippedSockets(Hero hero, PlayerEpochSnapshot epoch)
        {
            List<SocketSwapRecommendation> results = new List<SocketSwapRecommendation>();
            if (hero == null || hero.Skill == null || hero.Skill.gems == null || epoch == null || epoch.CalibrationTotalBuildDps <= 0.001f)
            {
                return results;
            }

            FinalStats stats = hero.Status != null ? hero.Status.finalStats : default(FinalStats);
            float buildDps = epoch.CalibrationTotalBuildDps;
            float epochSec = Math.Max(1f, epoch.ActiveCombatSeconds);

            List<SocketSlotModel> slotModels = new List<SocketSlotModel>();
            Dictionary<int, int> slotIdToIndex = new Dictionary<int, int>();

            for (int s = 0; s < Slots.Length; s++)
            {
                SkillTrigger st = hero.Skill.GetSkill(Slots[s]);
                if (st == null || ActorCheck.IsNullOrInactive(st)) continue;
                int cap = SafeGetMaxGemCount(hero.Skill, Slots[s]);
                int slotId = (int)Slots[s];

                SlotEpochStats ss;
                epoch.Slots.TryGetValue(slotId, out ss);
                float slotSec = ss != null ? ss.EffectiveSlotSeconds(epochSec) : epochSec;
                float curCd = PredictionEngine.GetSkillCooldownOnLevel(st, st.level);
                AbilityTimingConstraints timing = AbilityTimingConstraints.FromSkill(st);

                float obsCastRate = (ss != null && ss.ObservedCasts >= 2)
                    ? (ss.ObservedCasts / slotSec)
                    : (1f / Math.Max(0.25f, PredictionEngine.GetEffectiveColdCycleSeconds(st, curCd) + timing.ChannelDuration));
                float obsHitRate = (ss != null && ss.DirectHits >= 2)
                    ? (ss.DirectHits / slotSec)
                    : obsCastRate;

                SocketSlotModel sm = new SocketSlotModel
                {
                    SlotId = slotId,
                    SkillName = IdentityResolver.LocalizeSkill(st, st.currentConfigIndex),
                    MaxCapacity = cap,
                    BaseElement = ColdStartSolver.InferElementFromTags((int)st.tags),
                    SkillTags = (int)st.tags,
                    CanReceiveCdr = PredictionEngine.GetSkillCanReceiveCdr(st),
                    ObservedBaseDps = ss != null ? (ss.CalibrationDirectDps(epochSec) + ss.CalibrationRatioChainDps(epochSec)) : 0f,
                    ObservedCastRate = Math.Max(0.05f, obsCastRate),
                    ObservedHitRate = Math.Max(0.05f, obsHitRate),
                    CurrentCooldown = curCd,
                    Timing = timing,
                    ObservedCasts = ss != null ? ss.ObservedCasts : 0,
                    SlotSeconds = slotSec,
                };
                slotIdToIndex[slotId] = slotModels.Count;
                slotModels.Add(sm);
            }

            if (slotModels.Count < 2) return results;

            List<SocketGemModel> gemModels = new List<SocketGemModel>();
            foreach (KeyValuePair<GemLocation, Gem> pair in hero.Skill.gems)
            {
                Gem gem = pair.Value;
                if (gem == null || ActorCheck.IsNullOrInactive(gem)) continue;
                int slotId = (int)pair.Key.skill;
                int slotIdx;
                if (!slotIdToIndex.TryGetValue(slotId, out slotIdx)) continue;

                string key = gem.GetType().Name;
                bool isGlobalOnly = GemRegistry.IsGlobalOnly(key);
                GemUpgradeProfile prof = isGlobalOnly ? null : GemCatalogAnalyzer.Analyze(gem, gem.quality, gem.quality, stats, stats, epoch, hero);
                bool isGlobalOrBaProc = IsGlobalOrBasicAttackProc(prof);

                SlotEpochStats fromStats;
                epoch.Slots.TryGetValue(slotId, out fromStats);
                float slotSec = fromStats != null ? fromStats.EffectiveSlotSeconds(epochSec) : epochSec;

                float obsUptime = prof != null ? ComputeObservedUptime(epoch, key, slotId, fromStats, prof, epochSec) : 1f;
                float obsProcDps = 0f;
                GemEpochStats gs;
                if (!isGlobalOnly && !isGlobalOrBaProc && epoch.Gems.TryGetValue(LoadoutEpochTracker.GemEpochKey(key, slotId), out gs) && gs != null && gs.CalibrationDirectProcTotal > 0.001f)
                {
                    obsProcDps = gs.CalibrationDirectProcTotal / slotSec;
                }

                float fallbackProcPerTrig = 0f;
                if (!isGlobalOnly && !isGlobalOrBaProc && obsProcDps <= 0.001f && prof != null && !prof.IsAmountChain && prof.CurProcValue.HasValue && prof.CurProcValue.Value > 0.001f)
                {
                    // Frost / Fever / Lava / Charcoal stranded on wrong-element slot: estimate per-proc damage cleanly.
                    fallbackProcPerTrig = (key == "Gem_R_Frost" && stats.maxHealth > 1f)
                        ? (prof.CurProcValue.Value * stats.maxHealth * 0.5f)
                        : prof.CurProcValue.Value;
                }

                gemModels.Add(new SocketGemModel
                {
                    TypeKey = key,
                    DisplayName = IdentityResolver.LocalizeGem(gem),
                    CurrentSlotIndex = slotIdx,
                    IsSlotAgnostic = isGlobalOnly || prof == null || !HasSocketRelevantEffect(prof),
                    Profile = prof,
                    ObservedUptime = obsUptime,
                    ObservedProcDps = obsProcDps,
                    FallbackProcDamagePerTrigger = fallbackProcPerTrig,
                    TriggersOnHit = !IsOnCastProc(prof, key),
                });
            }

            return SolveOptimalSocketsCore(slotModels, gemModels, buildDps);
        }

        public static GroundGemAdvice EvaluateGroundGem(Hero hero, Gem gem, PlayerEpochSnapshot epoch)
        {
            return EvaluateGroundGem(hero, gem, epoch, -1, -1, hero != null ? hero.owner : DewPlayer.local, null);
        }

        internal static GroundGemAdvice EvaluateGroundGem(
            Hero hero,
            Gem gem,
            PlayerEpochSnapshot epoch,
            int overrideQuality,
            int shopGoldCost,
            DewPlayer player,
            PredictionEngine engine)
        {
            if (hero == null || hero.Skill == null || gem == null) return null;
            if (player == null) player = hero.owner != null ? hero.owner : DewPlayer.local;

            int effectiveQ = overrideQuality > 0 ? overrideQuality : gem.quality;
            FinalStats stats = hero.Status != null ? hero.Status.finalStats : default(FinalStats);
            GemUpgradeProfile prof = GemCatalogAnalyzer.Analyze(gem, effectiveQ, effectiveQ, stats, stats, epoch, hero);

            GroundGemAdvice advice = new GroundGemAdvice();
            advice.GemDisplayName = IdentityResolver.LocalizeGem(gem);
            advice.IsGlobal = prof.IsGlobal;
            advice.BestSlot = SkillSlotIds.Unknown;
            advice.RunnerUpSlot = SkillSlotIds.Unknown;
            advice.DuplicateSlot = SkillSlotIds.Unknown;

            // 1. Check duplicate-gem merge rule (IL: HeroSkill.EquipGem forbids duplicates and merges via Gem.GetMergedQuality).
            GemLocation dupLoc;
            Gem dupGem;
            if (hero.Skill.TryGetEquippedGemOfSameType(gem.GetType(), out dupLoc, out dupGem) && dupGem != null)
            {
                advice.HasDuplicateEquipped = true;
                advice.DuplicateSlot = (int)dupLoc.skill;
                SkillTrigger dupSkill = hero.Skill.GetSkill(dupLoc.skill);
                advice.DuplicateSkillName = dupSkill != null
                    ? IdentityResolver.LocalizeSkill(dupSkill, dupSkill.currentConfigIndex)
                    : SkillSlotIds.Label(advice.DuplicateSlot);
                advice.DuplicateCurrentQuality = dupGem.quality;
                advice.MergedQuality = Gem.GetMergedQuality(dupGem.quality, effectiveQ);
                advice.IsCalibrated = epoch != null && epoch.CalibrationTotalBuildDps > 0.001f;

                if (engine != null && advice.MergedQuality > dupGem.quality)
                {
                    ImpactReport mergeRep = engine.PredictGemUpgrade(player, dupGem, advice.MergedQuality, 0, 0, "Free");
                    if (mergeRep != null)
                    {
                        advice.MergeBuildDpsPercent = mergeRep.WholeBuildDpsPercent.HasValue
                            ? mergeRep.WholeBuildDpsPercent
                            : mergeRep.SlotOutputPercent;
                        advice.IsCalibrated = mergeRep.Mode == PredictionMode.TelemetryCalibrated;
                    }
                }
            }
            else if (prof.IsGlobal)
            {
                // A2: Real % DPS projection for ground/shop Global essences (BOTH stat essences AND global proc essences!).
                float totalGlobalPct = 0f;
                bool hasGlobalPct = false;
                bool isCal = false;

                BonusStats equipDelta = NativeStatProjector.ComputeGemEquipStatDelta(gem, hero, effectiveQ, epoch);
                if (!NativeStatProjector.IsZeroDelta(equipDelta))
                {
                    ProjectedStats projected = NativeStatProjector.Project(hero, equipDelta);
                    if (projected.HasAnyStatChange)
                    {
                        ImpactReport gRep = EvaluateGlobalEquipStats(hero, projected, epoch, Loc.T("全局精粹预估", "Global Essence Impact"));
                        if (gRep != null && gRep.WholeBuildDpsPercent.HasValue)
                        {
                            totalGlobalPct += gRep.WholeBuildDpsPercent.Value;
                            hasGlobalPct = true;
                            isCal = gRep.Mode == PredictionMode.TelemetryCalibrated;
                        }
                        advice.StatSummary = BuildCompactStatSummary(projected.Current, projected.Next);
                    }
                }

                float procPct;
                bool procCal;
                if (TryEstimateGlobalProcBuildPercent(hero, gem, prof, stats, epoch, out procPct, out procCal))
                {
                    totalGlobalPct += procPct;
                    hasGlobalPct = true;
                    if (procCal) isCal = true;
                }

                if (hasGlobalPct)
                {
                    advice.GlobalBuildDpsPercent = totalGlobalPct;
                    advice.IsCalibrated = isCal;
                }
                if (string.IsNullOrEmpty(advice.StatSummary))
                {
                    advice.StatSummary = Loc.T("全局生效（任意槽位均可）", "Global effect (any socket)");
                }
            }
            else
            {
                // Hybrid essences (Sulfur, Might, DivineFaith, Crucible, Embertail, SolarEye, Slippery, Fangs, Vengeance, GlacialCore):
                // include their global stat delta AND global/BasicAttack proc value in ground/shop advice!
                float hybridGlobalPct = 0f;
                bool hasHybridGlobalPct = false;
                if (prof.HasGlobalEffect)
                {
                    BonusStats equipDelta = NativeStatProjector.ComputeGemEquipStatDelta(gem, hero, effectiveQ, epoch);
                    if (!NativeStatProjector.IsZeroDelta(equipDelta))
                    {
                        ProjectedStats projected = NativeStatProjector.Project(hero, equipDelta);
                        if (projected.HasAnyStatChange)
                        {
                            ImpactReport gRep = EvaluateGlobalEquipStats(hero, projected, epoch, Loc.T("全局精粹预估", "Global Essence Impact"));
                            if (gRep != null && gRep.WholeBuildDpsPercent.HasValue)
                            {
                                hybridGlobalPct += gRep.WholeBuildDpsPercent.Value;
                                hasHybridGlobalPct = true;
                            }
                            advice.StatSummary = BuildCompactStatSummary(projected.Current, projected.Next);
                        }
                    }

                    float procPct;
                    bool procCal;
                    if (IsGlobalOrBasicAttackProc(prof) && TryEstimateGlobalProcBuildPercent(hero, gem, prof, stats, epoch, out procPct, out procCal))
                    {
                        hybridGlobalPct += procPct;
                        hasHybridGlobalPct = true;
                    }
                }

                bool hasCalibrated = epoch != null && epoch.CalibrationTotalBuildDps > 0.001f;
                List<KeyValuePair<int, float>> scores = new List<KeyValuePair<int, float>>();
                List<string> skillNames = new List<string>();
                if (hasCalibrated)
                {
                    FillGroundScores(hero, epoch, prof, stats, true, scores, skillNames);
                }
                if (scores.Count == 0)
                {
                    hasCalibrated = false;
                    FillGroundScores(hero, epoch, prof, stats, false, scores, skillNames);
                }
                advice.IsCalibrated = hasCalibrated;

                // Fold hybrid global DPS% into calibrated per-slot scores (same build-DPS% units) and record GlobalBuildDpsPercent.
                if (hasHybridGlobalPct && Math.Abs(hybridGlobalPct) >= 0.05f)
                {
                    advice.GlobalBuildDpsPercent = hybridGlobalPct;
                    if (hasCalibrated)
                    {
                        for (int i = 0; i < scores.Count; i++)
                        {
                            scores[i] = new KeyValuePair<int, float>(scores[i].Key, scores[i].Value + hybridGlobalPct);
                        }
                    }
                }

                if (scores.Count > 0)
                {
                    int bestIdx = 0;
                    int runIdx = -1;
                    for (int i = 1; i < scores.Count; i++)
                    {
                        if (scores[i].Value > scores[bestIdx].Value)
                        {
                            runIdx = bestIdx;
                            bestIdx = i;
                        }
                        else if (runIdx < 0 || scores[i].Value > scores[runIdx].Value)
                        {
                            runIdx = i;
                        }
                    }

                    if (hasCalibrated || Math.Abs(scores[bestIdx].Value) >= 0.05f || prof.SynergyElement >= 0 || hasHybridGlobalPct)
                    {
                        advice.BestSlot = scores[bestIdx].Key;
                        advice.BestSkillName = skillNames[bestIdx];
                        advice.BestBuildDpsPercent = scores[bestIdx].Value;
                        if (runIdx >= 0 && runIdx != bestIdx)
                        {
                            advice.RunnerUpSlot = scores[runIdx].Key;
                            advice.RunnerUpSkillName = skillNames[runIdx];
                            advice.RunnerUpBuildDpsPercent = scores[runIdx].Value;
                        }
                    }
                }
            }

            // 2. Native Dismantle value comparison (exact Gem::GetDismantleAmount formula evaluated at effectiveQ!).
            int dismantleDust = TryGetDismantleDust(gem, player, effectiveQ);
            if (dismantleDust > 0)
            {
                advice.DismantleDustAmount = dismantleDust;
                if (engine != null && player != null)
                {
                    int gemStep = PredictionEngine.GetDefaultGemUpgradeStep(50);
                    List<UpgradeRecommendation> ranked = engine.RankBuildUpgrades(player, 1, gemStep, AdvisorSortModes.DustRoi);
                    if (ranked != null)
                    {
                        for (int i = 0; i < ranked.Count; i++)
                        {
                            UpgradeRecommendation r = ranked[i];
                            if (r != null && r.DreamDustCost > 0 && r.Report != null && r.Report.WholeBuildDpsPercent.HasValue && r.Report.WholeBuildDpsPercent.Value > 0.01f)
                            {
                                advice.BestUpgradeWithDismantleName = r.DisplayName;
                                advice.DismantleEquivalentBuildDpsPercent = r.Report.WholeBuildDpsPercent.Value * (dismantleDust / (float)r.DreamDustCost);
                                break;
                            }
                        }
                    }
                }
            }

            // 3. Shop Gold ROI (supports Global stat, Global proc, Hybrid, and SlotLocal essences!)
            if (shopGoldCost > 0)
            {
                advice.ShopGoldCost = shopGoldCost;
                float? gainPct = advice.HasDuplicateEquipped
                    ? advice.MergeBuildDpsPercent
                    : (advice.IsGlobal
                        ? advice.GlobalBuildDpsPercent
                        : (advice.BestSlot != SkillSlotIds.Unknown
                            ? (float?)advice.BestBuildDpsPercent
                            : advice.GlobalBuildDpsPercent));
                if (gainPct.HasValue)
                {
                    advice.ShopGoldRoiPer100 = gainPct.Value / (shopGoldCost / 100f);
                }
            }

            if (!advice.HasDuplicateEquipped && !advice.IsGlobal && advice.BestSlot == SkillSlotIds.Unknown
                && !advice.GlobalBuildDpsPercent.HasValue && advice.DismantleDustAmount <= 0)
            {
                return null;
            }
            return advice;
        }

        private static ImpactReport EvaluateGlobalEquipStats(
            Hero hero,
            ProjectedStats projected,
            PlayerEpochSnapshot epoch,
            string title)
        {
            Dictionary<int, float> slotCurCds;
            Dictionary<int, AbilityTimingConstraints> slotTimings;
            PredictionEngine.CollectSlotTimings(hero, out slotCurCds, out slotTimings);
            List<CoupledGemState> coupled = EmpiricalImpactSolver.CollectCoupledGems(hero, null, projected, epoch);
            ImpactReport gRep = EmpiricalImpactSolver.SolveGlobalStatDelta(epoch, projected, slotCurCds, slotTimings, coupled, title);
            if (gRep == null)
            {
                gRep = PredictionEngine.BuildColdStartGlobalStatReport(hero, projected, title);
            }
            return gRep;
        }

        private static bool TryEstimateGlobalProcBuildPercent(
            Hero hero,
            Gem gem,
            GemUpgradeProfile prof,
            FinalStats stats,
            PlayerEpochSnapshot epoch,
            out float buildPct,
            out bool isCalibrated)
        {
            buildPct = 0f;
            isCalibrated = false;
            if (prof == null || prof.IsAmountChain || !prof.CurProcValue.HasValue || prof.CurProcValue.Value <= 0.001f) return false;
            if (!IsGlobalOrBasicAttackProc(prof)) return false;

            float procDps = EstimateGlobalProcDps(hero, gem, prof, stats, epoch);
            if (procDps <= 0.001f) return false;

            float buildDps = 0f;
            if (epoch != null && epoch.CalibrationTotalBuildDps > 0.001f)
            {
                buildDps = epoch.CalibrationTotalBuildDps;
                isCalibrated = true;
            }
            else
            {
                buildDps = PredictionEngine.EstimateColdBuildDps(hero, stats);
            }
            if (buildDps <= 0.001f) return false;

            buildPct = procDps / buildDps * 100f;
            return Math.Abs(buildPct) >= 0.05f;
        }

        private static float EstimateGlobalProcDps(
            Hero hero,
            Gem gem,
            GemUpgradeProfile prof,
            FinalStats stats,
            PlayerEpochSnapshot epoch)
        {
            string key = prof.GemKey;
            float val = prof.CurProcValue.Value;
            float atkRate = 1.2f * Math.Max(0.5f, stats.attackSpeedMultiplier);
            if (epoch != null && epoch.Slots != null)
            {
                SlotEpochStats ba;
                if (epoch.Slots.TryGetValue(SkillSlotIds.BasicAttack, out ba) && ba != null && ba.DirectHits >= 3)
                {
                    float r = ba.DirectHits / ba.EffectiveSlotSeconds(Math.Max(1f, epoch.ActiveCombatSeconds));
                    if (r >= 0.3f && r <= 12f) atkRate = r;
                }
            }

            if (key == "Gem_R_Spiral")
            {
                // CurProcValue already includes * clamped shootSpeed (fireballs/sec).
                return val;
            }
            if (key == "Gem_R_Shock" || key == "Gem_E_Crimson")
            {
                int startIdx = (hero != null && hero.Status != null)
                    ? Math.Max(0, Math.Min(3, hero.Status.bonusStats.everyFourAttackStartIndexFlat))
                    : 0;
                float cycle = Math.Max(1f, 4f - startIdx);
                float dmgPerTrig = val;
                if (key == "Gem_R_Shock")
                {
                    dmgPerTrig *= GemCatalogAnalyzer.EstimateShockHitCount(gem, stats.critChance);
                }
                return dmgPerTrig * (atkRate / cycle);
            }
            if (key == "Gem_L_Embertail")
            {
                // Bounces on every attack effect triggered.
                return val * atkRate;
            }
            if (key == "Gem_E_Fangs")
            {
                // Launches 2 fangs on basic attack critical strikes (every 4th basic attack guaranteed crit).
                float critRate = Math.Max(0.25f, Math.Min(1f, stats.critChance));
                return val * 2f * atkRate * critRate;
            }
            if (key == "Gem_R_Snow")
            {
                // Periodic snowballs (~0.4/s conservative average interval).
                return val * 0.4f;
            }
            if (key == "Gem_E_Reflex")
            {
                // On-take-damage ice jet (~0.25/s conservative combat trigger rate).
                return val * 0.25f;
            }
            if (key == "Gem_C_Vengeance")
            {
                // On-take-damage 2 blades (~0.25/s conservative trigger rate).
                return val * 2f * 0.25f;
            }
            return 0f;
        }

        private static string BuildCompactStatSummary(FinalStats a, FinalStats b)
        {
            StringBuilder sb = new StringBuilder(96);
            AppendCompactStat(sb, b.attackDamage - a.attackDamage, Loc.T("攻击力", "AD"), false);
            AppendCompactStat(sb, b.abilityPower - a.abilityPower, Loc.T("法术强度", "AP"), false);
            AppendCompactStat(sb, b.maxHealth - a.maxHealth, Loc.T("最大生命", "Max HP"), false);
            AppendCompactStat(sb, (b.critChance - a.critChance) * 100f, Loc.T("暴击率", "Crit"), true);
            AppendCompactStat(sb, (b.critAmp - a.critAmp) * 100f, Loc.T("暴击增幅", "Crit Amp"), true);
            AppendCompactStat(sb, b.abilityHaste - a.abilityHaste, Loc.T("急速", "Haste"), false);
            AppendCompactStat(sb, (b.attackSpeedMultiplier - a.attackSpeedMultiplier) * 100f, Loc.T("攻速", "Atk Spd"), true);
            AppendCompactStat(sb, (b.movementSpeedMultiplier - a.movementSpeedMultiplier) * 100f, Loc.T("移速", "Move Spd"), true);
            AppendCompactStat(sb, (b.fireEffectAmp - a.fireEffectAmp) * 100f, Loc.T("火焰增幅", "Fire Amp"), true);
            if (sb.Length == 0) return null;
            return sb.ToString();
        }

        private static void AppendCompactStat(StringBuilder sb, float delta, string label, bool pct)
        {
            if (Math.Abs(delta) < 0.5f) return;
            if (sb.Length > 0) sb.Append(" · ");
            sb.Append(delta >= 0f ? "+" : string.Empty);
            sb.Append(Math.Round(delta).ToString("0"));
            if (pct) sb.Append('%');
            sb.Append(' ').Append(label);
        }

        /// <summary>
        /// Live drag-and-drop preview when hovering a dragged gem over a skill slot / existing gem.
        /// Properly deconvolves removed gems before applying incoming gems and accounts for net global stat deltas
        /// when equipping or replacing global/hybrid stat essences.
        /// </summary>
        internal static ImpactReport EvaluateGemEquipDelta(
            Hero hero,
            SkillTrigger targetSkill,
            Gem prevGem,
            Gem newGem,
            PlayerEpochSnapshot epoch,
            DewPlayer player,
            PredictionEngine engine)
        {
            if (hero == null || targetSkill == null || newGem == null) return null;

            // Duplicate merge drag
            if (prevGem != null && prevGem.GetType() == newGem.GetType() && engine != null)
            {
                int mergedQ = Gem.GetMergedQuality(prevGem.quality, newGem.quality);
                if (mergedQ > prevGem.quality)
                {
                    ImpactReport mergeRep = engine.PredictGemUpgrade(player, prevGem, mergedQ, 0, 0, "Free");
                    if (mergeRep != null)
                    {
                        mergeRep.HeaderTitle = Loc.T("合并升级预估", "Merge Upgrade");
                        return mergeRep;
                    }
                }
            }

            FinalStats stats = hero.Status != null ? hero.Status.finalStats : default(FinalStats);
            GemUpgradeProfile newProf = GemCatalogAnalyzer.Analyze(newGem, newGem.quality, newGem.quality, stats, stats, epoch, hero);
            GemUpgradeProfile prevProf = (prevGem != null && prevGem != newGem)
                ? GemCatalogAnalyzer.Analyze(prevGem, prevGem.quality, prevGem.quality, stats, stats, epoch, hero)
                : null;
            bool newAlreadyOnHero = newGem.owner == hero && newGem.skill != null;
            int toSlot = (int)targetSkill.skillType;
            int fromSlot = newAlreadyOnHero ? (int)newGem.skill.skillType : SkillSlotIds.Unknown;
            if (newAlreadyOnHero && fromSlot == toSlot) return null;

            // Compute net global stat delta whenever an unequipped gem enters the hero (and/or replaces an equipped gem).
            ProjectedStats netGlobalProj = default(ProjectedStats);
            ImpactReport globalStatRep = null;
            if (!newAlreadyOnHero)
            {
                BonusStats addGlobal = NativeStatProjector.ComputeGemEquipStatDelta(newGem, hero, newGem.quality, epoch);
                BonusStats subGlobal = (prevGem != null && prevGem != newGem)
                    ? NativeStatProjector.ComputeGemEquipStatDelta(prevGem, hero, prevGem.quality, epoch)
                    : new BonusStats();
                BonusStats netGlobal = NativeStatProjector.SubtractBonusStats(addGlobal, subGlobal);
                if (!NativeStatProjector.IsZeroDelta(netGlobal))
                {
                    netGlobalProj = NativeStatProjector.Project(hero, netGlobal);
                    if (netGlobalProj.HasAnyStatChange)
                    {
                        globalStatRep = EvaluateGlobalEquipStats(
                            hero, netGlobalProj, epoch, Loc.T("精粹替换对比", "Essence Swap Preview"));
                    }
                }
            }

            bool isCalibrated = epoch != null && epoch.CalibrationTotalBuildDps > 0.001f;
            if (!isCalibrated)
            {
                int tags = (int)targetSkill.tags;
                int elem = ColdStartSolver.InferElementFromTags(tags);
                bool canCdr = PredictionEngine.GetSkillCanReceiveCdr(targetSkill);
                bool isUlt = targetSkill.type == SkillType.Ultimate;

                float newMult = newProf.IsGlobal
                    ? 1f
                    : (ComputeDirectMultiplier(newProf, elem, elem, tags, newProf.IsConditionalMod ? ConditionalFallbackUptime : 1f)
                        / ComputeCdFactor(newProf, canCdr, isUlt));
                float prevMult = 1f;
                if (prevProf != null && !prevProf.IsGlobal)
                {
                    prevMult = ComputeDirectMultiplier(prevProf, elem, elem, tags, prevProf.IsConditionalMod ? ConditionalFallbackUptime : 1f)
                        / ComputeCdFactor(prevProf, canCdr, isUlt);
                }
                if (prevMult <= 0.05f) prevMult = 0.05f;
                float slotShiftPct = (newMult / prevMult - 1f) * 100f;
                float? globalPct = (globalStatRep != null && globalStatRep.WholeBuildDpsPercent.HasValue)
                    ? globalStatRep.WholeBuildDpsPercent
                    : null;

                // Include unequipped global proc gem estimate in cold-start preview too.
                if (!newAlreadyOnHero)
                {
                    float gProcAdd = 0f;
                    bool dummyCal;
                    if (IsGlobalOrBasicAttackProc(newProf) && TryEstimateGlobalProcBuildPercent(hero, newGem, newProf, stats, null, out gProcAdd, out dummyCal))
                    {
                        globalPct = (globalPct ?? 0f) + gProcAdd;
                    }
                    float gProcSub = 0f;
                    if (prevProf != null && IsGlobalOrBasicAttackProc(prevProf) && TryEstimateGlobalProcBuildPercent(hero, prevGem, prevProf, stats, null, out gProcSub, out dummyCal))
                    {
                        globalPct = (globalPct ?? 0f) - gProcSub;
                    }
                }

                if (Math.Abs(slotShiftPct) < 0.05f && (!globalPct.HasValue || Math.Abs(globalPct.Value) < 0.05f))
                {
                    return null;
                }

                ImpactReport coldRep = new ImpactReport();
                coldRep.HeaderTitle = Loc.T("精粹替换对比", "Essence Swap Preview");
                coldRep.Mode = PredictionMode.ColdStartModel;
                coldRep.IsUpgrade = false;
                if (globalPct.HasValue && Math.Abs(globalPct.Value) >= 0.05f)
                {
                    coldRep.WholeBuildDpsPercent = globalPct.Value;
                }
                if (Math.Abs(slotShiftPct) >= 0.05f)
                {
                    coldRep.SlotOutputPercent = slotShiftPct;
                }
                if (netGlobalProj.HasAnyStatChange)
                {
                    PredictionEngine.AppendProjectedStats(coldRep, netGlobalProj.Current, netGlobalProj.Next);
                }
                coldRep.Notes.Add(Loc.T("当前无实战样本，按本槽理论倍率变化预估。", "No live samples yet; shows theoretical slot multiplier shift."));
                return coldRep;
            }

            SlotEpochStats toStats;
            epoch.Slots.TryGetValue(toSlot, out toStats);
            float buildDps = epoch.CalibrationTotalBuildDps;
            float epochSec = Math.Max(1f, epoch.ActiveCombatSeconds);

            float netDps = 0f;
            float toSlotDeltaDps = 0f;

            // Deconvolved evaluation on target slot: remove prevProf first, then apply newProf on bare slot DPS!
            toSlotDeltaDps = EvaluateSingleSlotReplacementDeltaDps(
                targetSkill, toStats, epoch, stats,
                prevProf != null && !prevProf.IsGlobal ? prevProf : null,
                !newProf.IsGlobal ? newProf : null,
                epochSec);
            netDps += toSlotDeltaDps;

            // If dragging an already-equipped gem from fromSlot (1-way move or 2-way swap), deconvolve newProf off fromSlot
            // and apply prevProf onto fromSlot (if 2-way swap).
            if (newAlreadyOnHero && fromSlot != SkillSlotIds.Unknown)
            {
                SlotEpochStats fromStats;
                epoch.Slots.TryGetValue(fromSlot, out fromStats);
                float fromSlotDeltaDps = EvaluateSingleSlotReplacementDeltaDps(
                    newGem.skill, fromStats, epoch, stats,
                    !newProf.IsGlobal ? newProf : null,
                    prevProf != null && !prevProf.IsGlobal ? prevProf : null,
                    epochSec);
                netDps += fromSlotDeltaDps;
            }

            // Add net global stat shift and global/BasicAttack proc shift when equipping/unequipping across hero boundary.
            if (!newAlreadyOnHero)
            {
                if (globalStatRep != null && globalStatRep.WholeBuildDpsPercent.HasValue)
                {
                    netDps += globalStatRep.WholeBuildDpsPercent.Value * 0.01f * buildDps;
                }
                if (IsGlobalOrBasicAttackProc(newProf))
                {
                    netDps += EstimateGlobalProcDps(hero, newGem, newProf, stats, epoch);
                }
                if (prevProf != null && IsGlobalOrBasicAttackProc(prevProf))
                {
                    GemEpochStats prevGs = epoch.FindGem(prevProf.GemKey, prevProf.IsBasicAttackProc ? SkillSlotIds.BasicAttack : SkillSlotIds.Unknown);
                    if (prevGs != null && prevGs.CalibrationDirectProcTotal > 0.001f)
                    {
                        SlotEpochStats pSlot = null;
                        if (prevGs.Slot != SkillSlotIds.Unknown) epoch.Slots.TryGetValue(prevGs.Slot, out pSlot);
                        float pSec = pSlot != null ? pSlot.EffectiveSlotSeconds(epochSec) : epochSec;
                        netDps -= prevGs.CalibrationDirectProcTotal / pSec;
                    }
                    else
                    {
                        netDps -= EstimateGlobalProcDps(hero, prevGem, prevProf, stats, epoch);
                    }
                }
            }

            if (Math.Abs(netDps) <= 0.001f && Math.Abs(toSlotDeltaDps) <= 0.001f) return null;

            ImpactReport report = new ImpactReport();
            report.HeaderTitle = Loc.T("精粹替换对比", "Essence Swap Preview");
            report.Mode = PredictionMode.TelemetryCalibrated;
            report.IsUpgrade = false;
            report.SampleCount = toStats != null ? toStats.TotalHits : 0;
            report.WholeBuildDpsPercent = netDps / buildDps * 100f;
            if (toStats != null && toStats.CalibrationTotalDps(epochSec) > 0.001f && Math.Abs(toSlotDeltaDps) > 0.001f)
            {
                report.SlotOutputPercent = toSlotDeltaDps / toStats.CalibrationTotalDps(epochSec) * 100f;
            }
            if (netGlobalProj.HasAnyStatChange)
            {
                PredictionEngine.AppendProjectedStats(report, netGlobalProj.Current, netGlobalProj.Next);
            }
            report.Notes.Add(Loc.T("替换后整套 DPS 预估变化。", "Projected build DPS shift from this socket change."));
            return report;
        }

        /// <summary>
        /// Exact deconvolved slot replacement delta: strips removeProf from observed slot DPS first
        /// (preventing Blossom -70% distortion), then applies addProf to the bare slot DPS and cadence.
        /// </summary>
        private static float EvaluateSingleSlotReplacementDeltaDps(
            SkillTrigger skill,
            SlotEpochStats slotStats,
            PlayerEpochSnapshot epoch,
            FinalStats stats,
            GemUpgradeProfile removeProf,
            GemUpgradeProfile addProf,
            float epochSec)
        {
            if (slotStats == null || slotStats.TotalPostArmorDamage <= 0.001f) return 0f;
            if (removeProf == null && addProf == null) return 0f;

            int slot = slotStats.Slot;
            int tags = skill != null ? (int)skill.tags : 0;
            int baseElem = ColdStartSolver.InferElementFromTags(tags);
            bool canCdr = skill != null ? PredictionEngine.GetSkillCanReceiveCdr(skill) : epoch.GetSlotCanReceiveCdr(slot, slot != SkillSlotIds.Movement);
            bool isUlt = skill != null && skill.type == SkillType.Ultimate;
            float slotSec = slotStats.EffectiveSlotSeconds(epochSec);
            float curCd = skill != null ? PredictionEngine.GetSkillCooldownOnLevel(skill, skill.level) : 0f;
            AbilityTimingConstraints timing = AbilityTimingConstraints.FromSkill(skill);

            float obsBaseDps = slotStats.CalibrationDirectDps(epochSec) + slotStats.CalibrationRatioChainDps(epochSec);
            float obsIndepDps = slotStats.CalibrationIndependentDps(epochSec);

            // Step 1: Deconvolve removeProf off observed DPS & cooldown
            float bareBaseDps = obsBaseDps;
            float bareIndepDps = obsIndepDps;
            float bareCd = curCd;
            float removedProcDps = 0f;

            if (removeProf != null)
            {
                float remUptime = ComputeObservedUptime(epoch, removeProf.GemKey, slot, slotStats, removeProf, epochSec);
                int remElem = removeProf.ConvertElement >= 0 ? removeProf.ConvertElement : (removeProf.ConvertElement == -2 ? InvertElement(baseElem) : baseElem);
                float remDir = Math.Max(0.05f, ComputeDirectMultiplier(removeProf, remElem, baseElem, tags, remUptime));
                float remCdFac = ComputeCdFactor(removeProf, canCdr, isUlt);
                bareCd = (curCd > 0.01f && remCdFac > 0.05f) ? (curCd / remCdFac) : curCd;
                float remCdMult = Math.Max(0.05f, ComputeCadenceMultiplier(bareCd, remCdFac, canCdr, timing, slotStats.ObservedCasts, slotSec));

                bareBaseDps = obsBaseDps / Math.Max(0.05f, remDir * remCdMult);
                bareIndepDps = obsIndepDps / remCdMult;

                GemEpochStats gs;
                if (!removeProf.IsAmountChain && !IsGlobalOrBasicAttackProc(removeProf)
                    && epoch.Gems.TryGetValue(LoadoutEpochTracker.GemEpochKey(removeProf.GemKey, slot), out gs)
                    && gs != null && gs.CalibrationDirectProcTotal > 0.001f)
                {
                    removedProcDps = gs.CalibrationDirectProcTotal / slotSec;
                }
            }

            // Step 2: Apply addProf onto deconvolved bareBaseDps / bareIndepDps / bareCd
            float nextBaseDps = bareBaseDps;
            float nextIndepDps = bareIndepDps;
            float addedProcDps = 0f;

            if (addProf != null)
            {
                float addUptime = addProf.IsConditionalMod ? ConditionalFallbackUptime : 1f;
                int addElem = addProf.ConvertElement >= 0 ? addProf.ConvertElement : (addProf.ConvertElement == -2 ? InvertElement(baseElem) : baseElem);
                float addDir = ComputeDirectMultiplier(addProf, addElem, baseElem, tags, addUptime);
                float addCdFac = ComputeCdFactor(addProf, canCdr, isUlt);
                float addCdMult = ComputeCadenceMultiplier(bareCd, addCdFac, canCdr, timing, slotStats.ObservedCasts, slotSec);

                nextBaseDps = bareBaseDps * addDir * addCdMult;
                nextIndepDps = bareIndepDps * addCdMult;

                if (!addProf.IsAmountChain && !IsGlobalOrBasicAttackProc(addProf)
                    && addProf.CurProcValue.HasValue && addProf.CurProcValue.Value > 0.001f)
                {
                    float elemFac = ComputeElementProcFactor(addProf, addElem, baseElem, tags);
                    if (elemFac > 0.001f)
                    {
                        bool onHit = !IsOnCastProc(addProf, addProf.GemKey);
                        float rawRate = onHit
                            ? (slotStats.DirectHits >= 2 ? slotStats.DirectHits / slotSec : 1f / Math.Max(0.25f, PredictionEngine.GetEffectiveColdCycleSeconds(skill, bareCd) + timing.ChannelDuration))
                            : (slotStats.ObservedCasts >= 2 ? slotStats.ObservedCasts / slotSec : 1f / Math.Max(0.25f, PredictionEngine.GetEffectiveColdCycleSeconds(skill, bareCd) + timing.ChannelDuration));
                        float cappedRate = ApplyIcdCap(rawRate * addCdMult, addProf.EffectiveDamageIcdSeconds);
                        float perProcDmg = (addProf.GemKey == "Gem_R_Frost" && stats.maxHealth > 1f)
                            ? (addProf.CurProcValue.Value * stats.maxHealth)
                            : addProf.CurProcValue.Value;
                        addedProcDps = perProcDmg * cappedRate * elemFac;
                    }
                }
            }

            return (nextBaseDps - obsBaseDps) + (nextIndepDps - obsIndepDps) + (addedProcDps - removedProcDps);
        }

        private static void FillGroundScores(
            Hero hero,
            PlayerEpochSnapshot epoch,
            GemUpgradeProfile prof,
            FinalStats stats,
            bool useCalibrated,
            List<KeyValuePair<int, float>> scores,
            List<string> skillNames)
        {
            float buildDps = useCalibrated ? epoch.CalibrationTotalBuildDps : 0f;
            float epochSec = useCalibrated ? Math.Max(1f, epoch.ActiveCombatSeconds) : 1f;
            float uptime = prof.IsConditionalMod ? ConditionalFallbackUptime : 1f;

            for (int s = 0; s < Slots.Length; s++)
            {
                if (SafeGetMaxGemCount(hero.Skill, Slots[s]) <= 0) continue;
                SkillTrigger st = hero.Skill.GetSkill(Slots[s]);
                if (st == null) continue;
                int slot = (int)Slots[s];

                float pct;
                if (useCalibrated)
                {
                    SlotEpochStats ss;
                    if (!epoch.Slots.TryGetValue(slot, out ss) || ss == null || ss.TotalPostArmorDamage <= 0.001f) continue;
                    float gainDps = EstimateAddGainDps(prof, st, ss, epoch, stats, uptime, epochSec);
                    pct = gainDps / buildDps * 100f;
                }
                else
                {
                    int tags = (int)st.tags;
                    int elem = ColdStartSolver.InferElementFromTags(tags);
                    bool canCdr = PredictionEngine.GetSkillCanReceiveCdr(st);
                    bool isUlt = st.type == SkillType.Ultimate;
                    float mult = ComputeDirectMultiplier(prof, elem, elem, tags, uptime) / ComputeCdFactor(prof, canCdr, isUlt);
                    if (prof.GemKey == "Gem_R_Frost" && !MatchesElement(elem, elem, tags, GemRegistry.ElementCold)) mult = 1f;
                    if ((prof.GemKey == "Gem_E_Fever" || prof.GemKey == "Gem_R_Lava") && !MatchesElement(elem, elem, tags, GemRegistry.ElementFire)) mult = 1f;
                    pct = (mult - 1f) * 100f;
                }
                scores.Add(new KeyValuePair<int, float>(slot, pct));
                skillNames.Add(IdentityResolver.LocalizeSkill(st, st.currentConfigIndex));
            }
        }

        private static float EstimateRemoveLossDps(
            GemUpgradeProfile prof,
            SkillTrigger skill,
            SlotEpochStats slotStats,
            PlayerEpochSnapshot epoch,
            float uptime,
            float epochSec)
        {
            if (slotStats == null || slotStats.TotalPostArmorDamage <= 0.001f) return 0f;
            int slot = slotStats.Slot;
            int tags = skill != null ? (int)skill.tags : 0;
            int elem = ColdStartSolver.InferElementFromTags(tags);
            bool canCdr = skill != null ? PredictionEngine.GetSkillCanReceiveCdr(skill) : epoch.GetSlotCanReceiveCdr(slot, slot != SkillSlotIds.Movement);
            bool isUlt = skill != null && skill.type == SkillType.Ultimate;
            float slotSec = slotStats.EffectiveSlotSeconds(epochSec);

            float dirMult = Math.Max(0.05f, ComputeDirectMultiplier(prof, elem, elem, tags, uptime));
            float cdFac = ComputeCdFactor(prof, canCdr, isUlt);
            float curCd = skill != null ? PredictionEngine.GetSkillCooldownOnLevel(skill, skill.level) : 0f;
            AbilityTimingConstraints timing = AbilityTimingConstraints.FromSkill(skill);
            float cdMult = ComputeCadenceMultiplier(curCd / Math.Max(0.05f, cdFac), cdFac, canCdr, timing, slotStats.ObservedCasts, slotSec);

            float baseDps = slotStats.CalibrationDirectDps(epochSec) + slotStats.CalibrationRatioChainDps(epochSec);
            float indepDps = slotStats.CalibrationIndependentDps(epochSec);
            float loss = baseDps * (1f - 1f / Math.Max(0.05f, dirMult * cdMult)) + indepDps * (1f - 1f / Math.Max(0.05f, cdMult));

            GemEpochStats gs;
            if (!prof.IsAmountChain && !IsGlobalOrBasicAttackProc(prof)
                && epoch.Gems.TryGetValue(LoadoutEpochTracker.GemEpochKey(prof.GemKey, slot), out gs)
                && gs != null && gs.CalibrationDirectProcTotal > 0.001f)
            {
                loss += gs.CalibrationDirectProcTotal / slotSec;
            }
            return loss;
        }

        private static float EstimateAddGainDps(
            GemUpgradeProfile prof,
            SkillTrigger skill,
            SlotEpochStats slotStats,
            PlayerEpochSnapshot epoch,
            FinalStats stats,
            float uptime,
            float epochSec)
        {
            if (slotStats == null || slotStats.TotalPostArmorDamage <= 0.001f) return 0f;
            int slot = slotStats.Slot;
            int tags = skill != null ? (int)skill.tags : 0;
            int elem = ColdStartSolver.InferElementFromTags(tags);
            bool canCdr = skill != null ? PredictionEngine.GetSkillCanReceiveCdr(skill) : epoch.GetSlotCanReceiveCdr(slot, slot != SkillSlotIds.Movement);
            bool isUlt = skill != null && skill.type == SkillType.Ultimate;
            float slotSec = slotStats.EffectiveSlotSeconds(epochSec);

            float dirMult = ComputeDirectMultiplier(prof, elem, elem, tags, uptime);
            float cdFac = ComputeCdFactor(prof, canCdr, isUlt);
            float curCd = skill != null ? PredictionEngine.GetSkillCooldownOnLevel(skill, skill.level) : 0f;
            AbilityTimingConstraints timing = AbilityTimingConstraints.FromSkill(skill);
            float cdMult = ComputeCadenceMultiplier(curCd, cdFac, canCdr, timing, slotStats.ObservedCasts, slotSec);

            float baseDps = slotStats.CalibrationDirectDps(epochSec) + slotStats.CalibrationRatioChainDps(epochSec);
            float indepDps = slotStats.CalibrationIndependentDps(epochSec);
            float gain = baseDps * (dirMult * cdMult - 1f) + indepDps * (cdMult - 1f);

            // Real trigger-rate proc estimate for unequipped slot-local proc gems (excludes global/BasicAttack procs).
            if (!prof.IsAmountChain && !IsGlobalOrBasicAttackProc(prof)
                && prof.CurProcValue.HasValue && prof.CurProcValue.Value > 0.001f)
            {
                float elemFac = ComputeElementProcFactor(prof, elem, elem, tags);
                if (elemFac > 0.001f)
                {
                    bool onHit = !IsOnCastProc(prof, prof.GemKey);
                    float effCycle = PredictionEngine.GetEffectiveColdCycleSeconds(skill, curCd);
                    float rawRate = onHit
                        ? (slotStats.DirectHits >= 2 ? slotStats.DirectHits / slotSec : 1f / Math.Max(0.25f, effCycle + timing.ChannelDuration))
                        : (slotStats.ObservedCasts >= 2 ? slotStats.ObservedCasts / slotSec : 1f / Math.Max(0.25f, effCycle + timing.ChannelDuration));
                    float cappedRate = ApplyIcdCap(rawRate * cdMult, prof.EffectiveDamageIcdSeconds);
                    float perProcDmg = (prof.GemKey == "Gem_R_Frost" && stats.maxHealth > 1f)
                        ? (prof.CurProcValue.Value * stats.maxHealth)
                        : prof.CurProcValue.Value;
                    gain += perProcDmg * cappedRate * elemFac;
                }
            }
            return gain;
        }

        private static bool HasSocketRelevantEffect(GemUpgradeProfile prof)
        {
            if (prof == null || prof.IsGlobal || prof.IsBurstChargeOnly) return false;
            if (prof.ConvertElement != -1) return true;
            if (prof.CurModValue.HasValue && !IsGlobalModifier(prof) && Math.Abs(prof.CurModValue.Value) > 0.005f) return true;
            if (prof.OldCdFactor.HasValue && Math.Abs(prof.OldCdFactor.Value - 1f) > 0.01f) return true;
            if (prof.IsAmountChain && prof.CurProcValue.HasValue && prof.CurProcValue.Value > 0.005f) return true;
            if (!IsGlobalOrBasicAttackProc(prof) && prof.CurProcValue.HasValue && prof.CurProcValue.Value > 0.005f) return true;
            if (prof.SynergyElement >= 0 && (prof.CurHealValue.HasValue || prof.CurShieldValue.HasValue)) return true;
            return false;
        }

        private static float ComputeObservedUptime(
            PlayerEpochSnapshot epoch,
            string gemKey,
            int slotId,
            SlotEpochStats slotStats,
            GemUpgradeProfile prof,
            float epochSec)
        {
            if (!prof.IsConditionalMod) return 1f;
            if (epoch == null || slotStats == null) return ConditionalFallbackUptime;
            float baseDps = slotStats.CalibrationDirectDps(epochSec) + slotStats.CalibrationRatioChainDps(epochSec);
            if (baseDps <= 0.001f) return ConditionalFallbackUptime;

            GemEpochStats gs;
            if (epoch.Gems.TryGetValue(LoadoutEpochTracker.GemEpochKey(gemKey, slotId), out gs) && gs != null && gs.AffectedHits > 0)
            {
                float slotSec = slotStats.EffectiveSlotSeconds(epochSec);
                float cov = (gs.CalibrationAffectedHitDamage / slotSec) / baseDps;
                if (cov > 0.05f) return Math.Min(1f, cov);
            }
            return ConditionalFallbackUptime;
        }

        private static int SafeGetMaxGemCount(HeroSkill heroSkill, HeroSkillLocation loc)
        {
            if (heroSkill == null) return 0;
            try { return heroSkill.GetMaxGemCount(loc); }
            catch { return 0; }
        }

        /// <summary>
        /// IL-exact replication of Gem::GetDismantleAmount(DewPlayer) evaluated at overrideQuality
        /// (since native Gem.GetDismantleAmount reads gem.quality directly and ignores ScalingValue.levelOverride).
        /// </summary>
        internal static int TryGetDismantleDust(Gem gem, DewPlayer player, int overrideQuality)
        {
            if (gem == null) return 0;
            try
            {
                if (gem.dismantleDreamDustOverride.HasValue)
                {
                    return gem.dismantleDreamDustOverride.Value;
                }
                GameManager gm = GameManager.softInstance;
                if (gm != null && gm.ges != null)
                {
                    float q = overrideQuality > 0 ? overrideQuality : gem.quality;
                    float val = gm.ges.gemDismantleDreamDustByQuality.Evaluate(q);
                    val *= gm.ges.gemDismantleDreamDustMultiplier.Get(gem.rarity);
                    if (player != null)
                    {
                        val *= player.dismantleDreamDustMultiplier * player.dismantleGemDreamDustMultiplier;
                    }
                    if (DewBuildProfile.current != null)
                    {
                        val *= DewBuildProfile.current.dismantleDreamDustMultiplier;
                    }
                    return Math.Max(1, (int)Math.Round(val, MidpointRounding.AwayFromZero));
                }
                return gem.GetDismantleAmount(player);
            }
            catch
            {
                return 0;
            }
        }
    }
}
