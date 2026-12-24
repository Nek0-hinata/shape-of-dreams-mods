using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Mirror;
using UnityEngine;

namespace ShapeOfDreamsSkillControl
{
    public sealed class SlotEpochStats
    {
        public int Slot;
        public string SkillKey;
        public int SkillLevel;
        public float SlotActiveSeconds;

        // Effective damage (displayed to players)
        public float DirectDamage;
        public float RatioChainDamage;
        public float IndependentProcDamage;
        public float IcdProcDamage;
        public float BurnDamage;

        // Post-armor damage (overkill-free calibration track)
        public float PostArmorDirect;
        public float PostArmorRatioChain;
        public float PostArmorIndependent;
        public float PostArmorIcdProc;
        public float PostArmorBurn;

        public float EffectiveHealing;
        public float Overhealing;
        public float ShieldGranted;
        public int DirectHits;
        public int TotalHits;
        public int Crits;
        public int ObservedCasts;

        // Bilinear weighted scaling sums eliminating Jensen covariance bias:
        //   val_k(L, x) = (sum_j c_{k,j} * x_j) * (e_k + e_k * a_k * max(0, L - 1))
        public int ScalingSamples;
        public double SumBaseW;
        public double SumLvlW;
        public double SumAdW;
        public double SumApW;
        public double SumArmorW;
        public double SumAddedHpW;
        public double SumMaxHpW;
        public double SumCritPctW;
        public double SumBaseWL;
        public double SumLvlWL;
        public double SumAdWL;
        public double SumApWL;
        public double SumArmorWL;
        public double SumAddedHpWL;
        public double SumMaxHpWL;
        public double SumCritPctWL;

        public float TotalDamage
        {
            get { return DirectDamage + RatioChainDamage + IndependentProcDamage + IcdProcDamage + BurnDamage; }
        }

        public float TotalPostArmorDamage
        {
            get
            {
                float pa = PostArmorDirect + PostArmorRatioChain + PostArmorIndependent + PostArmorIcdProc + PostArmorBurn;
                return pa > 0.001f ? pa : TotalDamage;
            }
        }

        public float CalibrationDirect
        {
            get { return PostArmorDirect > 0.001f ? PostArmorDirect : DirectDamage; }
        }

        public float CalibrationRatioChain
        {
            get { return PostArmorRatioChain > 0.001f ? PostArmorRatioChain : RatioChainDamage; }
        }

        public float CalibrationIndependent
        {
            get { return PostArmorIndependent > 0.001f ? PostArmorIndependent : IndependentProcDamage; }
        }

        public float CalibrationIcdProc
        {
            get { return PostArmorIcdProc > 0.001f ? PostArmorIcdProc : IcdProcDamage; }
        }

        public float CalibrationBurn
        {
            get { return PostArmorBurn > 0.001f ? PostArmorBurn : BurnDamage; }
        }

        public float EffectiveSlotSeconds(float epochSeconds)
        {
            return SlotActiveSeconds > 0.01f ? Math.Max(1f, SlotActiveSeconds) : Math.Max(1f, epochSeconds);
        }

        public float CalibrationDirectDps(float epochSeconds)
        {
            return CalibrationDirect / EffectiveSlotSeconds(epochSeconds);
        }

        public float CalibrationRatioChainDps(float epochSeconds)
        {
            return CalibrationRatioChain / EffectiveSlotSeconds(epochSeconds);
        }

        public float CalibrationIndependentDps(float epochSeconds)
        {
            return CalibrationIndependent / EffectiveSlotSeconds(epochSeconds);
        }

        public float CalibrationIcdProcDps(float epochSeconds)
        {
            return CalibrationIcdProc / EffectiveSlotSeconds(epochSeconds);
        }

        public float CalibrationBurnDps(float epochSeconds)
        {
            return CalibrationBurn / EffectiveSlotSeconds(epochSeconds);
        }

        public float CalibrationTotalDps(float epochSeconds)
        {
            return TotalPostArmorDamage / EffectiveSlotSeconds(epochSeconds);
        }

        public float AverageDirectHit
        {
            get { return DirectHits <= 0 ? 0f : DirectDamage / DirectHits; }
        }

        public void AddScaling(ScalingVector sv)
        {
            if (!sv.HasData) return;
            double e = sv.ExtraMultiplier;
            double a = sv.LevelingMode == 0 ? 0.0 : sv.AddedMultPerLevel;
            double ea = e * a;
            if (double.IsNaN(e) || double.IsInfinity(e) || e < 0.0 || double.IsNaN(ea) || double.IsInfinity(ea)) return;

            ScalingSamples++;
            SumBaseW += sv.BaseCoeff * e;
            SumLvlW += sv.LvlCoeff * e;
            SumAdW += sv.AdCoeff * e;
            SumApW += sv.ApCoeff * e;
            SumArmorW += sv.ArmorCoeff * e;
            SumAddedHpW += sv.AddedHpCoeff * e;
            SumMaxHpW += sv.MaxHpCoeff * e;
            SumCritPctW += sv.CritPctCoeff * e;

            SumBaseWL += sv.BaseCoeff * ea;
            SumLvlWL += sv.LvlCoeff * ea;
            SumAdWL += sv.AdCoeff * ea;
            SumApWL += sv.ApCoeff * ea;
            SumArmorWL += sv.ArmorCoeff * ea;
            SumAddedHpWL += sv.AddedHpCoeff * ea;
            SumMaxHpWL += sv.MaxHpCoeff * ea;
            SumCritPctWL += sv.CritPctCoeff * ea;
        }

        public bool TryEvaluateMeanBase(int level, FinalStats stats, out float value)
        {
            float fallbackBonusHp = Math.Max(0f, stats.maxHealth - stats.maxHealthWithoutBonus);
            return TryEvaluateMeanBase(level, stats, fallbackBonusHp, out value);
        }

        public bool TryEvaluateMeanBase(int level, FinalStats stats, float effectiveBonusHp, out float value)
        {
            value = 0f;
            if (ScalingSamples <= 0) return false;
            double invN = 1.0 / ScalingSamples;
            double lvl = Math.Max(1, level);
            double s = Math.Max(0.0, lvl - 1.0);
            double bonusHp = Math.Max(0.0, effectiveBonusHp);
            double maxHp = Math.Max(0.0, stats.maxHealth);
            double critPct = stats.critChance * 100.0;

            double v = ((SumBaseW + SumBaseWL * s)
                + (SumLvlW + SumLvlWL * s) * lvl
                + (SumAdW + SumAdWL * s) * stats.attackDamage
                + (SumApW + SumApWL * s) * stats.abilityPower
                + (SumArmorW + SumArmorWL * s) * stats.armor
                + (SumAddedHpW + SumAddedHpWL * s) * bonusHp
                + (SumMaxHpW + SumMaxHpWL * s) * maxHp
                + (SumCritPctW + SumCritPctWL * s) * critPct) * invN;

            if (double.IsNaN(v) || double.IsInfinity(v) || v < 0.0) return false;
            value = (float)v;
            return true;
        }

        public SlotEpochStats Clone()
        {
            return (SlotEpochStats)MemberwiseClone();
        }
    }

    public sealed class GemEpochStats
    {
        public string GemKey;
        public string GemTypeName;
        public int Slot;
        public float DirectProcDamage;
        public float DirectProcChainDamage;
        public float PostArmorDirectProcDamage;
        public float PostArmorDirectProcChainDamage;
        public float AffectedHitDamage;
        public float PostArmorAffectedHitDamage;
        public float PostArmorAffectedUnampedBase;
        public float PostArmorAffectedDirectDamage;
        public float PostArmorAffectedDirectUnampedBase;
        public float PostArmorFlatCounterfactualSum;
        public int AffectedHits;
        public double LogMultiplierSum;
        public float EffectiveHealing;
        public float Overhealing;
        public float ShieldGranted;
        public int ProcHits;

        // S3: Live bilinear ScalingVector accumulators for proc essences (eliminates registry/multi-formula drift & unlocks global stat coupling).
        public int ObservedEffectiveLevel;
        public int ScalingSamples;
        public double SumBaseW;
        public double SumLvlW;
        public double SumAdW;
        public double SumApW;
        public double SumArmorW;
        public double SumAddedHpW;
        public double SumMaxHpW;
        public double SumCritPctW;
        public double SumBaseWL;
        public double SumLvlWL;
        public double SumAdWL;
        public double SumApWL;
        public double SumArmorWL;
        public double SumAddedHpWL;
        public double SumMaxHpWL;
        public double SumCritPctWL;

        public float CalibrationAffectedHitDamage
        {
            get { return PostArmorAffectedHitDamage > 0.001f ? PostArmorAffectedHitDamage : AffectedHitDamage; }
        }

        public float CalibrationDirectProcTotal
        {
            get
            {
                float pa = PostArmorDirectProcDamage + PostArmorDirectProcChainDamage;
                return pa > 0.001f ? pa : (DirectProcDamage + DirectProcChainDamage);
            }
        }

        public float CalibrationIndependentProcOnly
        {
            get
            {
                return PostArmorDirectProcDamage > 0.001f ? PostArmorDirectProcDamage : DirectProcDamage;
            }
        }

        public float GeometricMeanMultiplier
        {
            get
            {
                if (AffectedHits <= 0) return 1f;
                double avg = LogMultiplierSum / AffectedHits;
                if (double.IsNaN(avg) || double.IsInfinity(avg)) return 1f;
                return (float)Math.Exp(Math.Max(-20.0, Math.Min(20.0, avg)));
            }
        }

        public void AddScaling(ScalingVector sv)
        {
            if (!sv.HasData) return;
            double e = sv.ExtraMultiplier;
            double a = sv.LevelingMode == 0 ? 0.0 : sv.AddedMultPerLevel;
            double ea = e * a;
            if (double.IsNaN(e) || double.IsInfinity(e) || e < 0.0 || double.IsNaN(ea) || double.IsInfinity(ea)) return;

            ScalingSamples++;
            SumBaseW += sv.BaseCoeff * e;
            SumLvlW += sv.LvlCoeff * e;
            SumAdW += sv.AdCoeff * e;
            SumApW += sv.ApCoeff * e;
            SumArmorW += sv.ArmorCoeff * e;
            SumAddedHpW += sv.AddedHpCoeff * e;
            SumMaxHpW += sv.MaxHpCoeff * e;
            SumCritPctW += sv.CritPctCoeff * e;

            SumBaseWL += sv.BaseCoeff * ea;
            SumLvlWL += sv.LvlCoeff * ea;
            SumAdWL += sv.AdCoeff * ea;
            SumApWL += sv.ApCoeff * ea;
            SumArmorWL += sv.ArmorCoeff * ea;
            SumAddedHpWL += sv.AddedHpCoeff * ea;
            SumMaxHpWL += sv.MaxHpCoeff * ea;
            SumCritPctWL += sv.CritPctCoeff * ea;
        }

        public bool TryEvaluateMeanBase(int effectiveLevel, FinalStats stats, out float value)
        {
            float fallbackBonusHp = Math.Max(0f, stats.maxHealth - stats.maxHealthWithoutBonus);
            return TryEvaluateMeanBase(effectiveLevel, stats, fallbackBonusHp, out value);
        }

        public bool TryEvaluateMeanBase(int effectiveLevel, FinalStats stats, float effectiveBonusHp, out float value)
        {
            value = 0f;
            if (ScalingSamples <= 0) return false;
            double invN = 1.0 / ScalingSamples;
            double lvl = Math.Max(1, effectiveLevel);
            double s = Math.Max(0.0, lvl - 1.0);
            double bonusHp = Math.Max(0.0, effectiveBonusHp);
            double maxHp = Math.Max(0.0, stats.maxHealth);
            double critPct = stats.critChance * 100.0;

            double v = ((SumBaseW + SumBaseWL * s)
                + (SumLvlW + SumLvlWL * s) * lvl
                + (SumAdW + SumAdWL * s) * stats.attackDamage
                + (SumApW + SumApWL * s) * stats.abilityPower
                + (SumArmorW + SumArmorWL * s) * stats.armor
                + (SumAddedHpW + SumAddedHpWL * s) * bonusHp
                + (SumMaxHpW + SumMaxHpWL * s) * maxHp
                + (SumCritPctW + SumCritPctWL * s) * critPct) * invN;

            if (double.IsNaN(v) || double.IsInfinity(v) || v < 0.0) return false;
            value = (float)v;
            return true;
        }

        public GemEpochStats Clone()
        {
            return (GemEpochStats)MemberwiseClone();
        }
    }

    public sealed class PlayerEpochSnapshot
    {
        public string PlayerKey;
        public string Fingerprint;
        public int EpochVersion;
        public float ActiveCombatSeconds;
        public float TotalBuildDamage;
        public float TotalBuildPostArmorDamage;
        public float TotalBuildHealing;
        public float TotalBuildShield;
        public float GlobalPeriodicDamage;
        public float PostArmorGlobalPeriodicDamage;
        public float PostArmorBurnTotal;
        public float DarkAmpAffectedDamage;
        public float DarkAmpUnampedBase;
        public float LightAmpAffectedDamage;
        public float LightAmpUnampedBase;
        public Dictionary<int, SlotEpochStats> Slots = new Dictionary<int, SlotEpochStats>();
        public Dictionary<string, GemEpochStats> Gems = new Dictionary<string, GemEpochStats>();
        public Dictionary<string, float> ServerRuntimeValues = new Dictionary<string, float>();
        public Dictionary<int, bool> SlotCanReceiveCdr = new Dictionary<int, bool>();

        public float CalibrationTotalBuildDamage
        {
            get { return TotalBuildPostArmorDamage > 0.001f ? TotalBuildPostArmorDamage : TotalBuildDamage; }
        }

        public float CalibrationGlobalPeriodicDps
        {
            get
            {
                float g = PostArmorGlobalPeriodicDamage > 0.001f ? PostArmorGlobalPeriodicDamage : GlobalPeriodicDamage;
                return g / Math.Max(1f, ActiveCombatSeconds);
            }
        }

        public float CalibrationTotalBuildDps
        {
            get
            {
                float sum = 0f;
                if (Slots != null && Slots.Count > 0)
                {
                    foreach (KeyValuePair<int, SlotEpochStats> kv in Slots)
                    {
                        if (kv.Value != null)
                        {
                            sum += kv.Value.CalibrationTotalDps(ActiveCombatSeconds);
                        }
                    }
                }
                sum += CalibrationGlobalPeriodicDps;
                if (sum > 0.001f) return sum;
                return CalibrationTotalBuildDamage / Math.Max(1f, ActiveCombatSeconds);
            }
        }

        public bool GetSlotCanReceiveCdr(int slot, bool fallback)
        {
            bool flag;
            return SlotCanReceiveCdr != null && SlotCanReceiveCdr.TryGetValue(slot, out flag) ? flag : fallback;
        }

        public GemEpochStats FindGem(string gemTypeName, int slot)
        {
            if (string.IsNullOrEmpty(gemTypeName)) return null;
            string key = LoadoutEpochTracker.GemEpochKey(gemTypeName, slot);
            GemEpochStats found;
            if (Gems.TryGetValue(key, out found)) return found;
            if (slot != SkillSlotIds.Unknown)
            {
                string globalKey = LoadoutEpochTracker.GemEpochKey(gemTypeName, SkillSlotIds.Unknown);
                if (Gems.TryGetValue(globalKey, out found)) return found;
            }
            foreach (KeyValuePair<string, GemEpochStats> kv in Gems)
            {
                if (kv.Value != null && string.Equals(kv.Value.GemTypeName, gemTypeName, StringComparison.Ordinal)) return kv.Value;
            }
            return null;
        }
    }

    internal sealed class PlayerEpochState
    {
        public string PlayerKey;
        public string Fingerprint = string.Empty;
        public string GlobalGemSignature = string.Empty;
        public int HeroInstanceId;
        public bool NeedsAdoption;
        public int EpochVersion;
        public float ActiveCombatSeconds;
        public float LastEventTime = -1000f;
        public float LastTickTime = -1f;
        public float TotalBuildDamage;
        public float TotalBuildPostArmorDamage;
        public float TotalBuildHealing;
        public float TotalBuildShield;
        public float GlobalPeriodicDamage;
        public float PostArmorGlobalPeriodicDamage;
        public float PostArmorBurnTotal;
        public float DarkAmpAffectedDamage;
        public float DarkAmpUnampedBase;
        public float LightAmpAffectedDamage;
        public float LightAmpUnampedBase;
        public int RuntimeSignature;
        public bool HasRuntimeSignature;
        public bool Dirty;
        public readonly Dictionary<int, string> SlotFingerprints = new Dictionary<int, string>();
        public readonly Dictionary<int, SlotEpochStats> Slots = new Dictionary<int, SlotEpochStats>();
        public readonly Dictionary<string, GemEpochStats> Gems = new Dictionary<string, GemEpochStats>();
        public readonly Dictionary<string, float> ServerRuntimeValues = new Dictionary<string, float>();
        public readonly Dictionary<int, bool> SlotCanReceiveCdr = new Dictionary<int, bool>();

        public void ResetAll(string fingerprint, float now)
        {
            Fingerprint = fingerprint ?? string.Empty;
            NeedsAdoption = false;
            HasRuntimeSignature = false;
            RuntimeSignature = 0;
            EpochVersion++;
            ActiveCombatSeconds = 0f;
            LastEventTime = -1000f;
            LastTickTime = now;
            TotalBuildDamage = 0f;
            TotalBuildPostArmorDamage = 0f;
            TotalBuildHealing = 0f;
            TotalBuildShield = 0f;
            GlobalPeriodicDamage = 0f;
            PostArmorGlobalPeriodicDamage = 0f;
            PostArmorBurnTotal = 0f;
            DarkAmpAffectedDamage = 0f;
            DarkAmpUnampedBase = 0f;
            LightAmpAffectedDamage = 0f;
            LightAmpUnampedBase = 0f;
            SlotFingerprints.Clear();
            Slots.Clear();
            Gems.Clear();
            Dirty = true;
        }

        public void ResetSlot(int slot)
        {
            SlotEpochStats old;
            if (Slots.TryGetValue(slot, out old))
            {
                TotalBuildDamage = Math.Max(0f, TotalBuildDamage - old.TotalDamage);
                TotalBuildPostArmorDamage = Math.Max(0f, TotalBuildPostArmorDamage - (old.PostArmorDirect + old.PostArmorRatioChain + old.PostArmorIndependent + old.PostArmorIcdProc + old.PostArmorBurn));
                PostArmorBurnTotal = Math.Max(0f, PostArmorBurnTotal - old.PostArmorBurn);
                TotalBuildHealing = Math.Max(0f, TotalBuildHealing - old.EffectiveHealing);
                TotalBuildShield = Math.Max(0f, TotalBuildShield - old.ShieldGranted);
                Slots.Remove(slot);
            }
            // Clear Dark/Light elemental amp exposures when any slot's skill or gem composition changes.
            DarkAmpAffectedDamage = 0f;
            DarkAmpUnampedBase = 0f;
            LightAmpAffectedDamage = 0f;
            LightAmpUnampedBase = 0f;

            List<string> removeGems = new List<string>();
            foreach (KeyValuePair<string, GemEpochStats> kv in Gems)
            {
                if (kv.Value.Slot == slot) removeGems.Add(kv.Key);
            }
            for (int i = 0; i < removeGems.Count; i++) Gems.Remove(removeGems[i]);
            EpochVersion++;
            Dirty = true;
        }

        public bool PurgeUnequippedGlobalAndBasicAttackGems(HashSet<string> equippedGemTypes)
        {
            if (Gems.Count == 0) return false;
            List<string> staleKeys = null;
            foreach (KeyValuePair<string, GemEpochStats> kv in Gems)
            {
                GemEpochStats g = kv.Value;
                if (g == null) continue;
                if (g.Slot != SkillSlotIds.Unknown && g.Slot != SkillSlotIds.BasicAttack) continue;
                if (equippedGemTypes != null && equippedGemTypes.Contains(g.GemTypeName)) continue;
                if (staleKeys == null) staleKeys = new List<string>();
                staleKeys.Add(kv.Key);
            }
            if (staleKeys == null || staleKeys.Count == 0) return false;

            for (int i = 0; i < staleKeys.Count; i++)
            {
                GemEpochStats g;
                if (!Gems.TryGetValue(staleKeys[i], out g) || g == null) continue;
                Gems.Remove(staleKeys[i]);

                float gEff = LoadoutEpochTracker.SanitizeNonNegative(g.DirectProcDamage)
                    + LoadoutEpochTracker.SanitizeNonNegative(g.DirectProcChainDamage);
                float gPa = LoadoutEpochTracker.SanitizeNonNegative(g.PostArmorDirectProcDamage)
                    + LoadoutEpochTracker.SanitizeNonNegative(g.PostArmorDirectProcChainDamage);

                TotalBuildDamage = Math.Max(0f, TotalBuildDamage - gEff);
                TotalBuildPostArmorDamage = Math.Max(0f, TotalBuildPostArmorDamage - gPa);
                TotalBuildHealing = Math.Max(0f, TotalBuildHealing - LoadoutEpochTracker.SanitizeNonNegative(g.EffectiveHealing));
                TotalBuildShield = Math.Max(0f, TotalBuildShield - LoadoutEpochTracker.SanitizeNonNegative(g.ShieldGranted));

                bool isBasicAttackProc = g.Slot == SkillSlotIds.BasicAttack
                    || IdentityResolver.IsBasicAttackProcGemName(g.GemTypeName);
                if (isBasicAttackProc)
                {
                    SlotEpochStats baSlot;
                    if (Slots.TryGetValue(SkillSlotIds.BasicAttack, out baSlot) && baSlot != null)
                    {
                        baSlot.IndependentProcDamage = Math.Max(0f, baSlot.IndependentProcDamage - LoadoutEpochTracker.SanitizeNonNegative(g.DirectProcDamage));
                        baSlot.PostArmorIndependent = Math.Max(0f, baSlot.PostArmorIndependent - LoadoutEpochTracker.SanitizeNonNegative(g.PostArmorDirectProcDamage));
                        baSlot.RatioChainDamage = Math.Max(0f, baSlot.RatioChainDamage - LoadoutEpochTracker.SanitizeNonNegative(g.DirectProcChainDamage));
                        baSlot.PostArmorRatioChain = Math.Max(0f, baSlot.PostArmorRatioChain - LoadoutEpochTracker.SanitizeNonNegative(g.PostArmorDirectProcChainDamage));
                        baSlot.EffectiveHealing = Math.Max(0f, baSlot.EffectiveHealing - LoadoutEpochTracker.SanitizeNonNegative(g.EffectiveHealing));
                        baSlot.ShieldGranted = Math.Max(0f, baSlot.ShieldGranted - LoadoutEpochTracker.SanitizeNonNegative(g.ShieldGranted));
                    }
                }
                else if (g.Slot == SkillSlotIds.Unknown)
                {
                    GlobalPeriodicDamage = Math.Max(0f, GlobalPeriodicDamage - gEff);
                    PostArmorGlobalPeriodicDamage = Math.Max(0f, PostArmorGlobalPeriodicDamage - gPa);
                }
            }
            return true;
        }

        public PlayerEpochSnapshot ToSnapshot()
        {
            PlayerEpochSnapshot s = new PlayerEpochSnapshot();
            s.PlayerKey = PlayerKey;
            s.Fingerprint = Fingerprint;
            s.EpochVersion = EpochVersion;
            s.ActiveCombatSeconds = ActiveCombatSeconds;
            s.TotalBuildDamage = TotalBuildDamage;
            s.TotalBuildPostArmorDamage = TotalBuildPostArmorDamage;
            s.TotalBuildHealing = TotalBuildHealing;
            s.TotalBuildShield = TotalBuildShield;
            s.GlobalPeriodicDamage = GlobalPeriodicDamage;
            s.PostArmorGlobalPeriodicDamage = PostArmorGlobalPeriodicDamage;
            s.PostArmorBurnTotal = PostArmorBurnTotal;
            s.DarkAmpAffectedDamage = DarkAmpAffectedDamage;
            s.DarkAmpUnampedBase = DarkAmpUnampedBase;
            s.LightAmpAffectedDamage = LightAmpAffectedDamage;
            s.LightAmpUnampedBase = LightAmpUnampedBase;
            foreach (KeyValuePair<int, SlotEpochStats> kv in Slots) s.Slots[kv.Key] = kv.Value.Clone();
            foreach (KeyValuePair<string, GemEpochStats> kv in Gems) s.Gems[kv.Key] = kv.Value.Clone();
            foreach (KeyValuePair<string, float> kv in ServerRuntimeValues) s.ServerRuntimeValues[kv.Key] = kv.Value;
            foreach (KeyValuePair<int, bool> kv in SlotCanReceiveCdr) s.SlotCanReceiveCdr[kv.Key] = kv.Value;
            return s;
        }

        public void RestoreFromSnapshot(PlayerEpochSnapshot snap, float now)
        {
            if (snap == null) return;
            Fingerprint = snap.Fingerprint ?? string.Empty;
            HeroInstanceId = 0;
            NeedsAdoption = true;
            HasRuntimeSignature = false;
            RuntimeSignature = 0;
            EpochVersion = snap.EpochVersion;
            ActiveCombatSeconds = LoadoutEpochTracker.SanitizeNonNegative(snap.ActiveCombatSeconds);
            LastTickTime = now;
            LastEventTime = -1000f;
            TotalBuildDamage = LoadoutEpochTracker.SanitizeNonNegative(snap.TotalBuildDamage);
            TotalBuildPostArmorDamage = LoadoutEpochTracker.SanitizeNonNegative(snap.TotalBuildPostArmorDamage);
            TotalBuildHealing = LoadoutEpochTracker.SanitizeNonNegative(snap.TotalBuildHealing);
            TotalBuildShield = LoadoutEpochTracker.SanitizeNonNegative(snap.TotalBuildShield);
            GlobalPeriodicDamage = LoadoutEpochTracker.SanitizeNonNegative(snap.GlobalPeriodicDamage);
            PostArmorGlobalPeriodicDamage = LoadoutEpochTracker.SanitizeNonNegative(snap.PostArmorGlobalPeriodicDamage);
            PostArmorBurnTotal = LoadoutEpochTracker.SanitizeNonNegative(snap.PostArmorBurnTotal);
            DarkAmpAffectedDamage = LoadoutEpochTracker.SanitizeNonNegative(snap.DarkAmpAffectedDamage);
            DarkAmpUnampedBase = LoadoutEpochTracker.SanitizeNonNegative(snap.DarkAmpUnampedBase);
            LightAmpAffectedDamage = LoadoutEpochTracker.SanitizeNonNegative(snap.LightAmpAffectedDamage);
            LightAmpUnampedBase = LoadoutEpochTracker.SanitizeNonNegative(snap.LightAmpUnampedBase);
            SlotFingerprints.Clear();
            Slots.Clear();
            Gems.Clear();
            ServerRuntimeValues.Clear();
            SlotCanReceiveCdr.Clear();
            if (snap.Slots != null)
            {
                foreach (KeyValuePair<int, SlotEpochStats> kv in snap.Slots)
                {
                    if (kv.Value == null) continue;
                    SlotEpochStats clone = kv.Value.Clone();
                    if (clone.SlotActiveSeconds <= 0.01f && ActiveCombatSeconds > 0.01f && clone.TotalPostArmorDamage > 0.001f)
                    {
                        clone.SlotActiveSeconds = ActiveCombatSeconds;
                    }
                    else if (clone.SlotActiveSeconds < 0f || float.IsNaN(clone.SlotActiveSeconds) || float.IsInfinity(clone.SlotActiveSeconds))
                    {
                        clone.SlotActiveSeconds = 0f;
                    }
                    Slots[kv.Key] = clone;
                }
            }
            if (snap.Gems != null)
            {
                foreach (KeyValuePair<string, GemEpochStats> kv in snap.Gems)
                {
                    if (kv.Value == null) continue;
                    GemEpochStats clone = kv.Value.Clone();
                    // S2: Normalize any legacy "@slot:-1" keys from pre-v5 snapshots to "@global".
                    string normKey = !string.IsNullOrEmpty(clone.GemTypeName)
                        ? LoadoutEpochTracker.GemEpochKey(clone.GemTypeName, clone.Slot)
                        : kv.Key;
                    clone.GemKey = normKey;
                    Gems[normKey] = clone;
                }
            }
            if (snap.ServerRuntimeValues != null)
            {
                foreach (KeyValuePair<string, float> kv in snap.ServerRuntimeValues) ServerRuntimeValues[kv.Key] = kv.Value;
            }
            if (snap.SlotCanReceiveCdr != null)
            {
                foreach (KeyValuePair<int, bool> kv in snap.SlotCanReceiveCdr) SlotCanReceiveCdr[kv.Key] = kv.Value;
            }
            Dirty = false;
        }
    }

    public sealed class LoadoutEpochTracker
    {
        private static readonly HeroSkillLocation[] AllLocations =
        {
            HeroSkillLocation.Q,
            HeroSkillLocation.W,
            HeroSkillLocation.E,
            HeroSkillLocation.R,
            HeroSkillLocation.Identity,
            HeroSkillLocation.Movement,
        };

        private static readonly Dictionary<string, FieldInfo> FieldCache =
            new Dictionary<string, FieldInfo>(StringComparer.Ordinal);

        private readonly Dictionary<string, PlayerEpochState> _states =
            new Dictionary<string, PlayerEpochState>(StringComparer.Ordinal);
        private readonly Dictionary<string, PlayerEpochSnapshot> _remoteCache =
            new Dictionary<string, PlayerEpochSnapshot>(StringComparer.Ordinal);
        private float _nextFingerprintCheck;

        public event Action LocalClientLoadoutChanged;

        internal static float SanitizeNonNegative(float v)
        {
            return (!float.IsNaN(v) && !float.IsInfinity(v) && v > 0f) ? v : 0f;
        }

        public void ResetAll()
        {
            _states.Clear();
            _remoteCache.Clear();
        }

        public void ClearRemoteCache()
        {
            _remoteCache.Clear();
        }

        public void Update(float gameTime)
        {
            Update(gameTime, false);
        }

        public void Update(float gameTime, bool paused)
        {
            if (!NetworkServer.active || gameTime < _nextFingerprintCheck) return;
            _nextFingerprintCheck = gameTime + 0.25f;

            try
            {
                if (DewPlayer.gamePlayers == null) return;
                for (int i = 0; i < DewPlayer.gamePlayers.Count; i++)
                {
                    DewPlayer p = DewPlayer.gamePlayers[i];
                    if (p == null || p.hero == null) continue;
                    SyncHeroLoadout(p.hero, gameTime);
                    PlayerEpochState state = GetOrCreate(IdentityResolver.PlayerKey(p));
                    TickState(state, gameTime, p.hero.isInCombat, paused);
                }
            }
            catch
            {
            }
        }

        public void NotifyHeroLoadoutChanged(Hero hero, float gameTime)
        {
            if (hero == null || hero.owner == null) return;
            if (!NetworkServer.active)
            {
                if (NetworkClient.active && hero.owner == DewPlayer.local)
                {
                    Action cb = LocalClientLoadoutChanged;
                    if (cb != null) cb();
                }
                return;
            }
            SyncHeroLoadout(hero, gameTime);
        }

        public static string GemEpochKey(string gemTypeName, int slot)
        {
            return slot == SkillSlotIds.Unknown ? (gemTypeName + "@global") : (gemTypeName + "@slot:" + slot);
        }

        public void RecordCastComplete(Hero hero, int slot, float gameTime)
        {
            if (hero == null || hero.owner == null || slot == SkillSlotIds.Unknown) return;
            string pk = IdentityResolver.PlayerKey(hero.owner);
            if (string.IsNullOrEmpty(pk) || pk == "environment") return;

            PlayerEpochState state = GetOrCreate(pk);
            string skillKey = string.Empty;
            try
            {
                if (hero.Skill != null && slot >= 0 && slot <= 5)
                {
                    SkillTrigger st = hero.Skill.GetSkill((HeroSkillLocation)slot);
                    if (st != null) skillKey = st.GetType().FullName ?? st.GetType().Name;
                }
            }
            catch { }

            SlotEpochStats ss = GetOrCreateSlot(state, slot, skillKey);
            ss.ObservedCasts++;
            state.LastEventTime = gameTime;
            state.Dirty = true;
        }

        private void SyncHeroLoadout(Hero hero, float gameTime)
        {
            if (hero == null || hero.owner == null || hero.Skill == null) return;
            string key = IdentityResolver.PlayerKey(hero.owner);
            PlayerEpochState state = GetOrCreate(key);
            int heroId = hero.GetInstanceID();
            string stableFp = ComputeFingerprint(hero);
            string globalSig = ComputeGlobalGemSignature(hero);

            if (state.HeroInstanceId != heroId)
            {
                if (state.NeedsAdoption && CanAdoptRestoredHero(state, hero, stableFp))
                {
                    state.HeroInstanceId = heroId;
                    state.NeedsAdoption = false;
                    state.GlobalGemSignature = globalSig;

                    if (string.Equals(state.Fingerprint, stableFp, StringComparison.Ordinal))
                    {
                        CaptureSlotFingerprints(state, hero);
                    }
                    else
                    {
                        AdoptCompatibleSlots(state, hero);
                        state.Fingerprint = stableFp;
                    }
                    state.PurgeUnequippedGlobalAndBasicAttackGems(CollectEquippedGemTypes(hero));
                    PreRegisterEquippedSlots(state, hero);
                    UpdateSlotCdrAndLevels(state, hero);
                    RefreshServerRuntime(state, hero);
                    UpdateRuntimeSignature(state, hero, false);
                    state.Dirty = true;
                    return;
                }

                state.ResetAll(stableFp, gameTime);
                state.HeroInstanceId = heroId;
                state.GlobalGemSignature = globalSig;
                CaptureSlotFingerprints(state, hero);
                PreRegisterEquippedSlots(state, hero);
                UpdateSlotCdrAndLevels(state, hero);
                RefreshServerRuntime(state, hero);
                UpdateRuntimeSignature(state, hero, false);
                return;
            }

            HashSet<string> equippedGemTypes = null;
            bool globalSigChanged = !string.Equals(state.GlobalGemSignature, globalSig, StringComparison.Ordinal);
            if (globalSigChanged)
            {
                state.GlobalGemSignature = globalSig;
                equippedGemTypes = CollectEquippedGemTypes(hero);
                state.PurgeUnequippedGlobalAndBasicAttackGems(equippedGemTypes);
                state.EpochVersion++;
                state.Dirty = true;
            }

            // Granular per-slot check: skill level / gem quality / stance configIndex upgrades keep calibration intact!
            bool anySlotReset = false;
            for (int i = 0; i < AllLocations.Length; i++)
            {
                int slot = (int)AllLocations[i];
                string slotFp = ComputeSlotStructuralFingerprint(hero, AllLocations[i]);
                string prevFp;
                if (state.SlotFingerprints.TryGetValue(slot, out prevFp))
                {
                    if (!string.Equals(prevFp, slotFp, StringComparison.Ordinal))
                    {
                        state.ResetSlot(slot);
                        state.SlotFingerprints[slot] = slotFp;
                        anySlotReset = true;
                    }
                }
                else
                {
                    state.SlotFingerprints[slot] = slotFp;
                }
            }

            if (anySlotReset && !globalSigChanged)
            {
                if (equippedGemTypes == null) equippedGemTypes = CollectEquippedGemTypes(hero);
                state.PurgeUnequippedGlobalAndBasicAttackGems(equippedGemTypes);
            }

            // S1: Pre-register all currently equipped slots (+ BasicAttack) so SlotActiveSeconds starts from equip time, not first-hit time!
            PreRegisterEquippedSlots(state, hero);
            UpdateSlotCdrAndLevels(state, hero);
            state.Fingerprint = stableFp;
            RefreshServerRuntime(state, hero);
            UpdateRuntimeSignature(state, hero, true);
        }

        private static HashSet<string> CollectEquippedGemTypes(Hero hero)
        {
            HashSet<string> set = new HashSet<string>(StringComparer.Ordinal);
            if (hero != null && hero.Skill != null && hero.Skill.gems != null)
            {
                foreach (KeyValuePair<GemLocation, Gem> pair in hero.Skill.gems)
                {
                    if (pair.Value != null) set.Add(pair.Value.GetType().Name);
                }
            }
            return set;
        }

        /// <summary>
        /// S1: Pre-registers BasicAttack and every currently equipped skill slot so combat time accumulates
        /// uniformly from equip time rather than delaying until a slot's first hit (prevents 5x+ late-cast R inflation).
        /// </summary>
        private static void PreRegisterEquippedSlots(PlayerEpochState state, Hero hero)
        {
            if (state == null || hero == null || hero.Skill == null) return;
            GetOrCreateSlot(state, SkillSlotIds.BasicAttack, "builtin:basic_attack");
            for (int i = 0; i < AllLocations.Length; i++)
            {
                int slot = (int)AllLocations[i];
                SkillTrigger st = hero.Skill.GetSkill(AllLocations[i]);
                if (st != null)
                {
                    string skillKey = st.GetType().FullName ?? st.GetType().Name;
                    SlotEpochStats ss = GetOrCreateSlot(state, slot, skillKey);
                    if (st.level > 0) ss.SkillLevel = st.level;
                }
            }
        }

        private static bool CanAdoptRestoredHero(PlayerEpochState state, Hero hero, string stableFp)
        {
            if (string.Equals(state.Fingerprint, stableFp, StringComparison.Ordinal)) return true;
            string heroPrefix = hero.GetType().Name + "|";
            if (!string.IsNullOrEmpty(state.Fingerprint)
                && state.Fingerprint.StartsWith(heroPrefix, StringComparison.Ordinal))
            {
                return true;
            }
            // Schema v3 restored snapshots had integer InstanceID prefix; check if any equipped skill type matches.
            if (state.Slots.Count > 0)
            {
                for (int i = 0; i < AllLocations.Length; i++)
                {
                    SkillTrigger st = hero.Skill.GetSkill(AllLocations[i]);
                    SlotEpochStats ss;
                    if (st != null && state.Slots.TryGetValue((int)AllLocations[i], out ss) && ss != null)
                    {
                        string liveType = st.GetType().FullName ?? st.GetType().Name;
                        if (string.Equals(ss.SkillKey, liveType, StringComparison.Ordinal))
                        {
                            return true;
                        }
                    }
                }
            }
            return false;
        }

        private static void AdoptCompatibleSlots(PlayerEpochState state, Hero hero)
        {
            for (int i = 0; i < AllLocations.Length; i++)
            {
                int slot = (int)AllLocations[i];
                string slotFp = ComputeSlotStructuralFingerprint(hero, AllLocations[i]);
                SkillTrigger st = hero.Skill.GetSkill(AllLocations[i]);
                SlotEpochStats ss;
                if (state.Slots.TryGetValue(slot, out ss) && ss != null)
                {
                    string liveType = st == null ? string.Empty : (st.GetType().FullName ?? st.GetType().Name);
                    if (!string.Equals(ss.SkillKey, liveType, StringComparison.Ordinal))
                    {
                        state.ResetSlot(slot);
                    }
                }
                state.SlotFingerprints[slot] = slotFp;
            }
        }

        private static void UpdateSlotCdrAndLevels(PlayerEpochState state, Hero hero)
        {
            for (int i = 0; i < AllLocations.Length; i++)
            {
                int slot = (int)AllLocations[i];
                SkillTrigger st = hero.Skill.GetSkill(AllLocations[i]);
                if (st != null)
                {
                    bool canCdr = false;
                    int idx = st.currentConfigIndex;
                    if (st.configs != null && st.configs.Length > 0)
                    {
                        if (idx < 0 || idx >= st.configs.Length) idx = 0;
                        if (st.configs[idx] != null) canCdr = st.configs[idx].canReceiveCooldownReduction;
                    }
                    state.SlotCanReceiveCdr[slot] = canCdr;
                    SlotEpochStats ss;
                    if (state.Slots.TryGetValue(slot, out ss) && st.level > 0)
                    {
                        ss.SkillLevel = st.level;
                    }
                }
            }
        }

        public void RecordDamage(TelemetryDamageEvent e, StepAttribution[] attributions)
        {
            if (e == null || e.Source == null || e.IsEnvironment || e.IsFriendly || e.IsProp || e.IsNoTracking || e.WasImmune || e.IsZeroed) return;
            string pk = e.Source.PlayerKey;
            if (string.IsNullOrEmpty(pk) || pk == "environment") return;

            PlayerEpochState state = GetOrCreate(pk);
            float eff = SanitizeNonNegative(e.EffectiveDamage);
            float rawPostArmor = SanitizeNonNegative(e.PostArmorDamage);
            float postArmor = rawPostArmor > 0.001f ? Math.Max(rawPostArmor, eff) : eff;
            if (eff <= 0f && postArmor <= 0f) return;

            state.LastEventTime = e.GameTime;
            state.TotalBuildDamage += eff;
            state.TotalBuildPostArmorDamage += postArmor;
            state.Dirty = true;

            bool isBurnEvent = IsFireBurnSource(e.Source);
            if (isBurnEvent)
            {
                state.PostArmorBurnTotal += postArmor;
            }

            int rootSlot = e.Source.RootSkillSlot;
            if (rootSlot != SkillSlotIds.Unknown)
            {
                SlotEpochStats slot = GetOrCreateSlot(state, rootSlot, e.Source.RootSkillKey);
                if (e.Source.SkillLevel > slot.SkillLevel) slot.SkillLevel = e.Source.SkillLevel;
                if (eff > 0f)
                {
                    slot.TotalHits++;
                    if (e.IsCrit) slot.Crits++;
                }

                if (!e.Source.IsReactionProc)
                {
                    slot.DirectDamage += eff;
                    slot.PostArmorDirect += postArmor;
                    if (eff > 0f) slot.DirectHits++;
                    if (e.Scaling.HasData) slot.AddScaling(e.Scaling);
                }
                else if (e.Source.IsAmountDerived || e.Source.ProcBucket == ProcCadenceBucket.RatioChain)
                {
                    slot.RatioChainDamage += eff;
                    slot.PostArmorRatioChain += postArmor;
                }
                else if (isBurnEvent || e.Source.ProcBucket == ProcCadenceBucket.GlobalPeriodicOrBurn)
                {
                    slot.BurnDamage += eff;
                    slot.PostArmorBurn += postArmor;
                }
                else if (e.Source.ProcBucket == ProcCadenceBucket.IcdCappedProc)
                {
                    slot.IcdProcDamage += eff;
                    slot.PostArmorIcdProc += postArmor;
                }
                else
                {
                    slot.IndependentProcDamage += eff;
                    slot.PostArmorIndependent += postArmor;
                }
            }
            else if (e.Source.ProcBucket == ProcCadenceBucket.GlobalPeriodicOrBurn || e.Source.IsReactionProc)
            {
                state.GlobalPeriodicDamage += eff;
                state.PostArmorGlobalPeriodicDamage += postArmor;
            }

            string secondary = e.Source.SecondaryKey;
            if (!string.IsNullOrEmpty(secondary) && secondary != "direct" && secondary.IndexOf("Gem_", StringComparison.Ordinal) >= 0)
            {
                string shortName = ExtractShortTypeName(secondary);
                int slotId = e.Source.SkillSlot != SkillSlotIds.Unknown ? e.Source.SkillSlot : rootSlot;
                if (e.Source.ProcBucket == ProcCadenceBucket.GlobalPeriodicOrBurn || GemRegistry.IsGlobalOnly(shortName))
                {
                    slotId = SkillSlotIds.Unknown;
                }
                GemEpochStats gemStats = GetOrCreateGem(state, shortName, slotId);
                if (e.Source.IsAmountDerived)
                {
                    gemStats.DirectProcChainDamage += eff;
                    gemStats.PostArmorDirectProcChainDamage += postArmor;
                }
                else
                {
                    gemStats.DirectProcDamage += eff;
                    gemStats.PostArmorDirectProcDamage += postArmor;
                    // S3: Capture live ScalingVector for independent proc gems (filter out SetAmountOrigin chains & level mismatches).
                    if (e.Scaling.HasData)
                    {
                        int expectedEffLvl = e.Source.GemQuality > 0 ? (Math.Max(1, e.Source.GemQuality) + 1) : 0;
                        if (expectedEffLvl == 0 || e.Scaling.EffectiveLevel == expectedEffLvl)
                        {
                            gemStats.AddScaling(e.Scaling);
                            if (expectedEffLvl > 0) gemStats.ObservedEffectiveLevel = expectedEffLvl;
                        }
                    }
                }
                if (eff > 0f) gemStats.ProcHits++;
            }

            if (attributions != null && e.Steps != null)
            {
                for (int i = 0; i < e.Steps.Count; i++)
                {
                    ProcessorStep step = e.Steps[i];
                    float m = attributions[i].EffectiveMultiplier;

                    // A1: Track Se_Elm_Dark & Se_Elm_Light amplification bases for exact darkEffectAmp/lightEffectAmp projection.
                    if (!string.IsNullOrEmpty(step.SourceKey) && m > 0.001f && !float.IsNaN(m) && !float.IsInfinity(m))
                    {
                        float unampedElem = SanitizeNonNegative(postArmor / m);
                        if (step.SourceKey.EndsWith("Se_Elm_Dark", StringComparison.Ordinal))
                        {
                            state.DarkAmpAffectedDamage += postArmor;
                            state.DarkAmpUnampedBase += unampedElem;
                        }
                        else if (step.SourceKey.EndsWith("Se_Elm_Light", StringComparison.Ordinal))
                        {
                            state.LightAmpAffectedDamage += postArmor;
                            state.LightAmpUnampedBase += unampedElem;
                        }
                    }

                    if (string.IsNullOrEmpty(step.GemTypeName)) continue;
                    int slotId = step.IsGlobal ? SkillSlotIds.Unknown : ExtractSlotFromSourceKey(step.SourceKey);
                    GemEpochStats gs = GetOrCreateGem(state, step.GemTypeName, slotId);
                    if (m > 0.00001f && !float.IsNaN(m) && !float.IsInfinity(m))
                    {
                        gs.AffectedHitDamage += eff;
                        gs.PostArmorAffectedHitDamage += postArmor;
                        gs.AffectedHits++;
                        gs.LogMultiplierSum += Math.Log(m);

                        // S4: Unbiased affected base B_aff = sum(D_h / m_h) for zero-Jensen modifier upgrade estimation.
                        if (m > 0.001f)
                        {
                            float unamped = SanitizeNonNegative(postArmor / m);
                            gs.PostArmorAffectedUnampedBase += unamped;
                            if (!e.Source.IsReactionProc)
                            {
                                gs.PostArmorAffectedDirectDamage += postArmor;
                                gs.PostArmorAffectedDirectUnampedBase += unamped;
                            }
                        }
                    }

                    // S4: Exact post-armor flat bonus counterfactual sum (fixes Gem_C_Talc 2x-5x underestimation).
                    if (Math.Abs(step.FlatDelta) > 0.0001f)
                    {
                        float cfPa = AttributionMath.ComputePostArmorStepCounterfactual(
                            e.EntryOriginalAmount,
                            e.EntryFlat,
                            e.EntryAmp,
                            e.EntryRed,
                            e.PreDefenseDamage,
                            postArmor,
                            e.Steps,
                            i);
                        if (cfPa > 0f && !float.IsNaN(cfPa) && !float.IsInfinity(cfPa))
                        {
                            gs.PostArmorFlatCounterfactualSum += cfPa;
                        }
                    }
                }
            }
        }

        private static bool IsFireBurnSource(SourceIdentity src)
        {
            if (src == null) return false;
            if (!string.IsNullOrEmpty(src.SecondaryKey) && src.SecondaryKey.EndsWith("Se_Elm_Fire", StringComparison.Ordinal)) return true;
            if (!string.IsNullOrEmpty(src.SkillKey) && src.SkillKey.EndsWith("Se_Elm_Fire", StringComparison.Ordinal)) return true;
            return false;
        }

        public void RecordHeal(TelemetryHealEvent e)
        {
            if (e == null || e.Source == null || !e.HealerIsPlayer) return;
            float eff = SanitizeNonNegative(e.EffectiveAmount);
            float over = SanitizeNonNegative(e.OverhealAmount);
            if (eff <= 0f && over <= 0f) return;

            PlayerEpochState state = GetOrCreate(e.Source.PlayerKey);
            state.TotalBuildHealing += eff;
            state.Dirty = true;
            if (e.Source.RootSkillSlot != SkillSlotIds.Unknown)
            {
                SlotEpochStats slot = GetOrCreateSlot(state, e.Source.RootSkillSlot, e.Source.RootSkillKey);
                slot.EffectiveHealing += eff;
                slot.Overhealing += over;
            }
            if (!string.IsNullOrEmpty(e.Source.SecondaryKey) && e.Source.SecondaryKey.IndexOf("Gem_", StringComparison.Ordinal) >= 0)
            {
                string shortName = ExtractShortTypeName(e.Source.SecondaryKey);
                GemEpochStats gs = GetOrCreateGem(state, shortName, e.Source.SkillSlot);
                gs.EffectiveHealing += eff;
                gs.Overhealing += over;
            }
        }

        public void RecordShield(TelemetryShieldEvent e)
        {
            if (e == null || e.Source == null || !e.CasterIsPlayer) return;
            float granted = SanitizeNonNegative(e.GrantedAmount);
            if (granted <= 0f) return;

            PlayerEpochState state = GetOrCreate(e.Source.PlayerKey);
            state.TotalBuildShield += granted;
            state.Dirty = true;
            if (e.Source.RootSkillSlot != SkillSlotIds.Unknown)
            {
                SlotEpochStats slot = GetOrCreateSlot(state, e.Source.RootSkillSlot, e.Source.RootSkillKey);
                slot.ShieldGranted += granted;
            }
            if (!string.IsNullOrEmpty(e.Source.SecondaryKey) && e.Source.SecondaryKey.IndexOf("Gem_", StringComparison.Ordinal) >= 0)
            {
                string shortName = ExtractShortTypeName(e.Source.SecondaryKey);
                GemEpochStats gs = GetOrCreateGem(state, shortName, e.Source.SkillSlot);
                gs.ShieldGranted += granted;
            }
        }

        public PlayerEpochSnapshot GetSnapshot(string playerKey)
        {
            if (string.IsNullOrEmpty(playerKey)) return null;
            if (NetworkServer.active)
            {
                PlayerEpochState state;
                return _states.TryGetValue(playerKey, out state) ? state.ToSnapshot() : null;
            }
            PlayerEpochSnapshot remote;
            return _remoteCache.TryGetValue(playerKey, out remote) ? remote : null;
        }

        public List<PlayerEpochSnapshot> ExportAllSnapshots()
        {
            List<PlayerEpochSnapshot> list = new List<PlayerEpochSnapshot>();
            foreach (KeyValuePair<string, PlayerEpochState> kv in _states)
            {
                list.Add(kv.Value.ToSnapshot());
            }
            return list;
        }

        public void RestoreSnapshots(List<PlayerEpochSnapshot> snapshots, float now)
        {
            if (snapshots == null) return;
            for (int i = 0; i < snapshots.Count; i++)
            {
                PlayerEpochSnapshot s = snapshots[i];
                if (s == null || string.IsNullOrEmpty(s.PlayerKey)) continue;
                PlayerEpochState st = GetOrCreate(s.PlayerKey);
                st.RestoreFromSnapshot(s, now);
            }
        }

        public List<PlayerEpochSnapshot> ConsumeDirtySnapshots()
        {
            List<PlayerEpochSnapshot> result = new List<PlayerEpochSnapshot>();
            foreach (KeyValuePair<string, PlayerEpochState> kv in _states)
            {
                if (kv.Value.Dirty)
                {
                    kv.Value.Dirty = false;
                    result.Add(kv.Value.ToSnapshot());
                }
            }
            return result;
        }

        public void ApplyRemoteEpoch(PlayerEpochSnapshot snapshot)
        {
            if (snapshot == null || string.IsNullOrEmpty(snapshot.PlayerKey)) return;
            _remoteCache[snapshot.PlayerKey] = snapshot;
        }

        public static string ComputeFingerprint(Hero hero)
        {
            if (hero == null || hero.Skill == null) return string.Empty;
            StringBuilder b = new StringBuilder(128);
            b.Append(hero.GetType().Name);
            for (int i = 0; i < AllLocations.Length; i++)
            {
                SkillTrigger st = hero.Skill.GetSkill(AllLocations[i]);
                b.Append('|').Append((int)AllLocations[i]).Append(':');
                if (st != null) b.Append(st.GetType().Name);
            }
            if (hero.Skill.gems != null)
            {
                List<string> gemTokens = new List<string>();
                foreach (KeyValuePair<GemLocation, Gem> pair in hero.Skill.gems)
                {
                    if (pair.Value == null) continue;
                    gemTokens.Add(((int)pair.Key.skill) + ":" + pair.Value.GetType().Name);
                }
                gemTokens.Sort(StringComparer.Ordinal);
                for (int i = 0; i < gemTokens.Count; i++) b.Append('|').Append(gemTokens[i]);
            }
            return b.ToString();
        }

        private static string ComputeSlotStructuralFingerprint(Hero hero, HeroSkillLocation loc)
        {
            StringBuilder b = new StringBuilder(64);
            SkillTrigger st = hero.Skill.GetSkill(loc);
            if (st != null) b.Append(st.GetType().Name);
            if (hero.Skill.gems != null)
            {
                List<string> tokens = new List<string>();
                foreach (KeyValuePair<GemLocation, Gem> pair in hero.Skill.gems)
                {
                    if (pair.Value == null || pair.Key.skill != loc) continue;
                    string gName = pair.Value.GetType().Name;
                    // Moving 100% socket-agnostic Global essences between slots never alters slot-local calibration.
                    if (GemRegistry.IsGlobalOnly(gName)) continue;
                    tokens.Add(gName);
                }
                tokens.Sort(StringComparer.Ordinal);
                for (int i = 0; i < tokens.Count; i++) b.Append('|').Append(tokens[i]);
            }
            return b.ToString();
        }

        private static string ComputeGlobalGemSignature(Hero hero)
        {
            if (hero.Skill == null || hero.Skill.gems == null) return string.Empty;
            List<string> tokens = new List<string>();
            foreach (KeyValuePair<GemLocation, Gem> pair in hero.Skill.gems)
            {
                if (pair.Value == null) continue;
                string gName = pair.Value.GetType().Name;
                GemDescriptor gd = GemRegistry.GetDescriptor(gName);
                bool isGlobal = GemRegistry.HasGlobalEffect(gName)
                    || (gd != null && (gd.IsGlobalModifier || gd.IsGlobalProc || gd.IsBasicAttackProc));
                if (!isGlobal)
                {
                    try { isGlobal = pair.Value.enableStatBonus; } catch { }
                }
                if (isGlobal)
                {
                    tokens.Add(gName);
                }
            }
            tokens.Sort(StringComparer.Ordinal);
            return string.Join("|", tokens.ToArray());
        }

        private static void CaptureSlotFingerprints(PlayerEpochState state, Hero hero)
        {
            for (int i = 0; i < AllLocations.Length; i++)
            {
                state.SlotFingerprints[(int)AllLocations[i]] = ComputeSlotStructuralFingerprint(hero, AllLocations[i]);
            }
        }

        private static void RefreshServerRuntime(PlayerEpochState state, Hero hero)
        {
            if (hero == null || hero.Status == null || hero.Skill == null) return;
            state.ServerRuntimeValues.Clear();

            if (hero.Skill.gems == null) return;
            foreach (KeyValuePair<GemLocation, Gem> pair in hero.Skill.gems)
            {
                Gem gem = pair.Value;
                if (gem == null) continue;
                string gName = gem.GetType().Name;
                string slotKey = gName + "@slot:" + ((int)pair.Key.skill);
                if (gName == "Gem_L_DivineFaith")
                {
                    object stacks = ReadFieldCached(gem, "currentStack");
                    if (stacks is int) state.ServerRuntimeValues[slotKey + ":stack"] = (int)stacks;
                }
                else if (gName == "Gem_R_Crucible")
                {
                    object stacks = ReadFieldCached(gem, "_stacks");
                    if (stacks is int) state.ServerRuntimeValues[slotKey + ":stack"] = (int)stacks;
                }
                else if (gName == "Gem_C_Vengeance")
                {
                    object active = ReadFieldCached(gem, "_isAmpActive");
                    if (active is bool) state.ServerRuntimeValues[slotKey + ":active"] = ((bool)active) ? 1f : 0f;
                }
                else if (gName == "Gem_L_Embertail")
                {
                    object burning = ReadFieldCached(gem, "_burningEnemies");
                    if (burning is int) state.ServerRuntimeValues[slotKey + ":burning"] = (int)burning;
                }
                else if (gName == "Gem_L_Supersymmetry")
                {
                    object baseHp = ReadFieldCached(gem, "_baseMaxHealth");
                    if (baseHp is float && (float)baseHp > 0f) state.ServerRuntimeValues[slotKey + ":baseMaxHp"] = (float)baseHp;
                }
                else if (gName == "Gem_E_Domination")
                {
                    object gained = ReadFieldCached(gem, "gainedCritAmp");
                    if (gained is float) state.ServerRuntimeValues[slotKey + ":critAmp"] = (float)gained;
                }
            }
        }

        private static void UpdateRuntimeSignature(PlayerEpochState state, Hero hero, bool markDirtyOnChange)
        {
            int sig = ComputeRuntimeSignature(state, hero);
            if (!state.HasRuntimeSignature)
            {
                state.RuntimeSignature = sig;
                state.HasRuntimeSignature = true;
                return;
            }
            if (sig != state.RuntimeSignature)
            {
                state.RuntimeSignature = sig;
                if (markDirtyOnChange)
                {
                    state.EpochVersion++;
                    state.Dirty = true;
                }
            }
        }

        private static int ComputeRuntimeSignature(PlayerEpochState state, Hero hero)
        {
            unchecked
            {
                int hash = 17;
                if (hero != null && hero.Skill != null)
                {
                    for (int i = 0; i < AllLocations.Length; i++)
                    {
                        int slot = (int)AllLocations[i];
                        SkillTrigger st = hero.Skill.GetSkill(AllLocations[i]);
                        int lvl = st != null ? st.level : 0;
                        bool canCdr;
                        state.SlotCanReceiveCdr.TryGetValue(slot, out canCdr);
                        hash = hash * 31 + slot;
                        hash = hash * 31 + lvl;
                        hash = hash * 31 + (canCdr ? 1 : 0);
                    }

                    if (hero.Skill.gems != null)
                    {
                        int gemAcc = 0;
                        foreach (KeyValuePair<GemLocation, Gem> pair in hero.Skill.gems)
                        {
                            Gem gem = pair.Value;
                            if (gem == null) continue;
                            int entry = 23;
                            entry = entry * 31 + (int)pair.Key.skill;
                            entry = entry * 31 + pair.Key.index;
                            entry = entry * 31 + StringComparer.Ordinal.GetHashCode(gem.GetType().Name);
                            entry = entry * 31 + gem.quality;
                            gemAcc += entry;
                        }
                        hash = hash * 31 + gemAcc;
                    }
                }

                int rtAcc = 0;
                foreach (KeyValuePair<string, float> kv in state.ServerRuntimeValues)
                {
                    int entry = 29;
                    entry = entry * 31 + StringComparer.Ordinal.GetHashCode(kv.Key);
                    // Quantize floats to 0.01 precision to avoid spurious churn on sub-cent jitter.
                    entry = entry * 31 + Mathf.RoundToInt(kv.Value * 100f);
                    rtAcc += entry;
                }
                hash = hash * 31 + rtAcc;
                return hash;
            }
        }

        private static object ReadFieldCached(object target, string fieldName)
        {
            if (target == null) return null;
            Type type = target.GetType();
            string cacheKey = type.FullName + "::" + fieldName;
            FieldInfo f;
            if (!FieldCache.TryGetValue(cacheKey, out f))
            {
                Type walk = type;
                while (walk != null && f == null)
                {
                    f = walk.GetField(fieldName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                    walk = walk.BaseType;
                }
                FieldCache[cacheKey] = f;
            }
            if (f == null) return null;
            try { return f.GetValue(target); } catch { return null; }
        }

        internal void PreRegisterSlot(string playerKey, int slot, string skillKey)
        {
            if (string.IsNullOrEmpty(playerKey) || slot == SkillSlotIds.Unknown) return;
            PlayerEpochState state = GetOrCreate(playerKey);
            GetOrCreateSlot(state, slot, skillKey);
        }

        internal void TickPlayerForTest(string playerKey, float now, bool inCombat)
        {
            PlayerEpochState state = GetOrCreate(playerKey);
            TickState(state, now, inCombat, false);
        }

        private static void TickState(PlayerEpochState state, float now, bool inCombat, bool paused)
        {
            if (state.LastTickTime < 0f || now < state.LastTickTime)
            {
                state.LastTickTime = now;
                return;
            }
            float dt = Math.Min(1f, now - state.LastTickTime);
            state.LastTickTime = now;
            if (!paused && dt > 0f && (inCombat || (now - state.LastEventTime) <= CombatClock.CombatTailSeconds))
            {
                state.ActiveCombatSeconds += dt;
                foreach (KeyValuePair<int, SlotEpochStats> kv in state.Slots)
                {
                    if (kv.Value != null)
                    {
                        kv.Value.SlotActiveSeconds = Math.Max(0f, kv.Value.SlotActiveSeconds + dt);
                    }
                }
            }
        }

        private PlayerEpochState GetOrCreate(string playerKey)
        {
            PlayerEpochState state;
            if (!_states.TryGetValue(playerKey, out state))
            {
                state = new PlayerEpochState();
                state.PlayerKey = playerKey;
                _states[playerKey] = state;
            }
            return state;
        }

        private static SlotEpochStats GetOrCreateSlot(PlayerEpochState state, int slot, string skillKey)
        {
            SlotEpochStats s;
            if (!state.Slots.TryGetValue(slot, out s))
            {
                s = new SlotEpochStats();
                s.Slot = slot;
                s.SkillKey = skillKey;
                s.SlotActiveSeconds = 0f;
                state.Slots[slot] = s;
            }
            else if (!string.IsNullOrEmpty(skillKey))
            {
                s.SkillKey = skillKey;
            }
            return s;
        }

        private static GemEpochStats GetOrCreateGem(PlayerEpochState state, string gemTypeName, int slot)
        {
            string key = GemEpochKey(gemTypeName, slot);
            GemEpochStats g;
            if (!state.Gems.TryGetValue(key, out g))
            {
                g = new GemEpochStats();
                g.GemKey = key;
                g.GemTypeName = gemTypeName;
                g.Slot = slot;
                state.Gems[key] = g;
            }
            return g;
        }

        private static string ExtractShortTypeName(string fullKey)
        {
            int idx = fullKey.LastIndexOf('.');
            return idx >= 0 && idx + 1 < fullKey.Length ? fullKey.Substring(idx + 1) : fullKey;
        }

        private static int ExtractSlotFromSourceKey(string sourceKey)
        {
            if (string.IsNullOrEmpty(sourceKey)) return SkillSlotIds.Unknown;
            int idx = sourceKey.LastIndexOf("@slot:", StringComparison.Ordinal);
            if (idx < 0) return SkillSlotIds.Unknown;
            int slot;
            if (int.TryParse(sourceKey.Substring(idx + 6), out slot)) return slot;
            return SkillSlotIds.Unknown;
        }
    }
}
