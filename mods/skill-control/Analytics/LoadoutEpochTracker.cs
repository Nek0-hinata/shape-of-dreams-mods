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

        // Effective damage (displayed to players)
        public float DirectDamage;
        public float RatioChainDamage;
        public float IndependentProcDamage;

        // Post-armor damage (overkill-free calibration track)
        public float PostArmorDirect;
        public float PostArmorRatioChain;
        public float PostArmorIndependent;

        public float PreDefenseDirect;
        public float EffectiveHealing;
        public float Overhealing;
        public float ShieldGranted;
        public int DirectHits;
        public int TotalHits;
        public int Crits;

        // Bilinear weighted scaling sums eliminating Jensen covariance bias:
        //   val_k(L, x) = (sum_j c_{k,j} * x_j) * (e_k + e_k * a_k * max(0, L - 1))
        public int ScalingSamples;
        public double SumBaseW;
        public double SumLvlW;
        public double SumAdW;
        public double SumApW;
        public double SumArmorW;
        public double SumAddedHpW;
        public double SumCritPctW;
        public double SumBaseWL;
        public double SumLvlWL;
        public double SumAdWL;
        public double SumApWL;
        public double SumArmorWL;
        public double SumAddedHpWL;
        public double SumCritPctWL;

        public float TotalDamage
        {
            get { return DirectDamage + RatioChainDamage + IndependentProcDamage; }
        }

        public float TotalPostArmorDamage
        {
            get
            {
                float pa = PostArmorDirect + PostArmorRatioChain + PostArmorIndependent;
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
            if (double.IsNaN(e) || double.IsInfinity(e) || e < 0.0) return;

            ScalingSamples++;
            SumBaseW += sv.BaseCoeff * e;
            SumLvlW += sv.LvlCoeff * e;
            SumAdW += sv.AdCoeff * e;
            SumApW += sv.ApCoeff * e;
            SumArmorW += sv.ArmorCoeff * e;
            SumAddedHpW += sv.AddedHpCoeff * e;
            SumCritPctW += sv.CritPctCoeff * e;

            SumBaseWL += sv.BaseCoeff * ea;
            SumLvlWL += sv.LvlCoeff * ea;
            SumAdWL += sv.AdCoeff * ea;
            SumApWL += sv.ApCoeff * ea;
            SumArmorWL += sv.ArmorCoeff * ea;
            SumAddedHpWL += sv.AddedHpCoeff * ea;
            SumCritPctWL += sv.CritPctCoeff * ea;
        }

        public bool TryEvaluateMeanBase(int level, FinalStats stats, out float value)
        {
            value = 0f;
            if (ScalingSamples <= 0) return false;
            double invN = 1.0 / ScalingSamples;
            double lvl = Math.Max(1, level);
            double s = Math.Max(0.0, lvl - 1.0);
            double bonusHp = Math.Max(0.0, stats.maxHealth - stats.maxHealthWithoutBonus);
            double critPct = stats.critChance * 100.0;

            double v = ((SumBaseW + SumBaseWL * s)
                + (SumLvlW + SumLvlWL * s) * lvl
                + (SumAdW + SumAdWL * s) * stats.attackDamage
                + (SumApW + SumApWL * s) * stats.abilityPower
                + (SumArmorW + SumArmorWL * s) * stats.armor
                + (SumAddedHpW + SumAddedHpWL * s) * bonusHp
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
        public int GemInstanceId;
        public float DirectProcDamage;
        public float DirectProcChainDamage;
        public float PostArmorDirectProcDamage;
        public float PostArmorDirectProcChainDamage;
        public float AffectedHitDamage;
        public float PostArmorAffectedHitDamage;
        public int AffectedHits;
        public double LogMultiplierSum;
        public float EffectiveHealing;
        public float Overhealing;
        public float ShieldGranted;
        public int ProcHits;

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
        public float MaxHealthBeforeOverride;
        public Dictionary<int, SlotEpochStats> Slots = new Dictionary<int, SlotEpochStats>();
        public Dictionary<string, GemEpochStats> Gems = new Dictionary<string, GemEpochStats>();
        public Dictionary<string, float> ServerCooldownFactors = new Dictionary<string, float>();
        public Dictionary<string, float> ServerRuntimeValues = new Dictionary<string, float>();
        public Dictionary<int, bool> SlotCanReceiveCdr = new Dictionary<int, bool>();

        public float CalibrationTotalBuildDamage
        {
            get { return TotalBuildPostArmorDamage > 0.001f ? TotalBuildPostArmorDamage : TotalBuildDamage; }
        }

        public bool GetSlotCanReceiveCdr(int slot, bool fallback)
        {
            bool flag;
            return SlotCanReceiveCdr != null && SlotCanReceiveCdr.TryGetValue(slot, out flag) ? flag : fallback;
        }

        public GemEpochStats FindGem(string gemTypeName, int slot)
        {
            if (string.IsNullOrEmpty(gemTypeName)) return null;
            string key = gemTypeName + "@slot:" + slot;
            GemEpochStats found;
            if (Gems.TryGetValue(key, out found)) return found;
            foreach (KeyValuePair<string, GemEpochStats> kv in Gems)
            {
                if (string.Equals(kv.Value.GemTypeName, gemTypeName, StringComparison.Ordinal)) return kv.Value;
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
        public int EpochVersion;
        public float ActiveCombatSeconds;
        public float LastEventTime = -1000f;
        public float LastTickTime = -1f;
        public float TotalBuildDamage;
        public float TotalBuildPostArmorDamage;
        public float TotalBuildHealing;
        public float TotalBuildShield;
        public float MaxHealthBeforeOverride;
        public bool Dirty;
        public readonly Dictionary<int, string> SlotFingerprints = new Dictionary<int, string>();
        public readonly Dictionary<int, SlotEpochStats> Slots = new Dictionary<int, SlotEpochStats>();
        public readonly Dictionary<string, GemEpochStats> Gems = new Dictionary<string, GemEpochStats>();
        public readonly Dictionary<string, float> ServerCooldownFactors = new Dictionary<string, float>();
        public readonly Dictionary<string, float> ServerRuntimeValues = new Dictionary<string, float>();
        public readonly Dictionary<int, bool> SlotCanReceiveCdr = new Dictionary<int, bool>();

        public void ResetAll(string fingerprint, float now)
        {
            Fingerprint = fingerprint ?? string.Empty;
            EpochVersion++;
            ActiveCombatSeconds = 0f;
            LastEventTime = -1000f;
            LastTickTime = now;
            TotalBuildDamage = 0f;
            TotalBuildPostArmorDamage = 0f;
            TotalBuildHealing = 0f;
            TotalBuildShield = 0f;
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
                TotalBuildPostArmorDamage = Math.Max(0f, TotalBuildPostArmorDamage - (old.PostArmorDirect + old.PostArmorRatioChain + old.PostArmorIndependent));
                TotalBuildHealing = Math.Max(0f, TotalBuildHealing - old.EffectiveHealing);
                TotalBuildShield = Math.Max(0f, TotalBuildShield - old.ShieldGranted);
                Slots.Remove(slot);
            }
            List<string> removeGems = new List<string>();
            foreach (KeyValuePair<string, GemEpochStats> kv in Gems)
            {
                if (kv.Value.Slot == slot) removeGems.Add(kv.Key);
            }
            for (int i = 0; i < removeGems.Count; i++) Gems.Remove(removeGems[i]);
            EpochVersion++;
            Dirty = true;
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
            s.MaxHealthBeforeOverride = MaxHealthBeforeOverride;
            foreach (KeyValuePair<int, SlotEpochStats> kv in Slots) s.Slots[kv.Key] = kv.Value.Clone();
            foreach (KeyValuePair<string, GemEpochStats> kv in Gems) s.Gems[kv.Key] = kv.Value.Clone();
            foreach (KeyValuePair<string, float> kv in ServerCooldownFactors) s.ServerCooldownFactors[kv.Key] = kv.Value;
            foreach (KeyValuePair<string, float> kv in ServerRuntimeValues) s.ServerRuntimeValues[kv.Key] = kv.Value;
            foreach (KeyValuePair<int, bool> kv in SlotCanReceiveCdr) s.SlotCanReceiveCdr[kv.Key] = kv.Value;
            return s;
        }

        public void RestoreFromSnapshot(PlayerEpochSnapshot snap, float now)
        {
            if (snap == null) return;
            Fingerprint = snap.Fingerprint ?? string.Empty;
            EpochVersion = snap.EpochVersion;
            ActiveCombatSeconds = snap.ActiveCombatSeconds;
            LastTickTime = now;
            TotalBuildDamage = snap.TotalBuildDamage;
            TotalBuildPostArmorDamage = snap.TotalBuildPostArmorDamage;
            TotalBuildHealing = snap.TotalBuildHealing;
            TotalBuildShield = snap.TotalBuildShield;
            MaxHealthBeforeOverride = snap.MaxHealthBeforeOverride;
            Slots.Clear();
            Gems.Clear();
            ServerCooldownFactors.Clear();
            ServerRuntimeValues.Clear();
            SlotCanReceiveCdr.Clear();
            if (snap.Slots != null)
            {
                foreach (KeyValuePair<int, SlotEpochStats> kv in snap.Slots) Slots[kv.Key] = kv.Value.Clone();
            }
            if (snap.Gems != null)
            {
                foreach (KeyValuePair<string, GemEpochStats> kv in snap.Gems) Gems[kv.Key] = kv.Value.Clone();
            }
            if (snap.ServerCooldownFactors != null)
            {
                foreach (KeyValuePair<string, float> kv in snap.ServerCooldownFactors) ServerCooldownFactors[kv.Key] = kv.Value;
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
        private static readonly HashSet<string> GlobalGems = new HashSet<string>(StringComparer.Ordinal)
        {
            "Gem_E_Apathy",
            "Gem_L_Supersymmetry",
            "Gem_L_Perfect",
            "Gem_E_OurStory_Completed",
            "Gem_L_MetalCrystal",
            "Gem_C_Sulfur",
            "Gem_E_Domination",
            "Gem_L_DivineFaith",
        };

        private readonly Dictionary<string, PlayerEpochState> _states =
            new Dictionary<string, PlayerEpochState>(StringComparer.Ordinal);
        private readonly Dictionary<string, PlayerEpochSnapshot> _remoteCache =
            new Dictionary<string, PlayerEpochSnapshot>(StringComparer.Ordinal);
        private float _nextFingerprintCheck;

        public void ResetAll()
        {
            _states.Clear();
            _remoteCache.Clear();
        }

        public void ResetPlayer(string playerKey, string newFingerprint, float now)
        {
            if (string.IsNullOrEmpty(playerKey)) return;
            PlayerEpochState state = GetOrCreate(playerKey);
            state.ResetAll(newFingerprint, now);
        }

        public void Update(float gameTime)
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
                    TickState(state, gameTime, p.hero.isInCombat);
                }
            }
            catch
            {
            }
        }

        public void NotifyHeroLoadoutChanged(Hero hero, float gameTime)
        {
            if (hero == null || hero.owner == null) return;
            SyncHeroLoadout(hero, gameTime);
        }

        private void SyncHeroLoadout(Hero hero, float gameTime)
        {
            if (hero == null || hero.owner == null || hero.Skill == null) return;
            string key = IdentityResolver.PlayerKey(hero.owner);
            PlayerEpochState state = GetOrCreate(key);
            int heroId = hero.GetInstanceID();
            string fullFp = ComputeFingerprint(hero);
            string globalSig = ComputeGlobalGemSignature(hero);

            if (state.HeroInstanceId != heroId)
            {
                state.ResetAll(fullFp, gameTime);
                state.HeroInstanceId = heroId;
                state.GlobalGemSignature = globalSig;
                CaptureSlotFingerprints(state, hero);
                RefreshServerRuntime(state, hero);
                return;
            }

            if (state.GlobalGemSignature != globalSig)
            {
                // Only bump epoch version without throwing away unrelated slots if just quality changed
                bool structuralGlobal = StripNumbers(state.GlobalGemSignature) != StripNumbers(globalSig);
                state.GlobalGemSignature = globalSig;
                if (structuralGlobal)
                {
                    state.EpochVersion++;
                    state.Dirty = true;
                }
            }

            // Granular per-slot check: skill level / gem quality upgrades keep calibration intact!
            HeroSkillLocation[] locs =
            {
                HeroSkillLocation.Q,
                HeroSkillLocation.W,
                HeroSkillLocation.E,
                HeroSkillLocation.R,
                HeroSkillLocation.Identity,
                HeroSkillLocation.Movement,
            };
            for (int i = 0; i < locs.Length; i++)
            {
                int slot = (int)locs[i];
                string slotFp = ComputeSlotStructuralFingerprint(hero, locs[i]);
                string prevFp;
                if (state.SlotFingerprints.TryGetValue(slot, out prevFp))
                {
                    if (prevFp != slotFp)
                    {
                        state.ResetSlot(slot);
                        state.SlotFingerprints[slot] = slotFp;
                    }
                }
                else
                {
                    state.SlotFingerprints[slot] = slotFp;
                }

                SkillTrigger st = hero.Skill.GetSkill(locs[i]);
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

            state.Fingerprint = fullFp;
            RefreshServerRuntime(state, hero);
        }

        public void RecordDamage(TelemetryDamageEvent e, StepAttribution[] attributions)
        {
            if (e == null || e.Source == null || e.IsEnvironment || e.IsFriendly || e.IsProp || e.IsNoTracking) return;
            string pk = e.Source.PlayerKey;
            if (string.IsNullOrEmpty(pk) || pk == "environment") return;

            PlayerEpochState state = GetOrCreate(pk);
            float eff = e.EffectiveDamage;
            float postArmor = e.PostArmorDamage > 0.001f ? e.PostArmorDamage : eff;

            state.LastEventTime = e.GameTime;
            state.TotalBuildDamage += eff;
            state.TotalBuildPostArmorDamage += postArmor;
            state.Dirty = true;

            int rootSlot = e.Source.RootSkillSlot;
            if (rootSlot != SkillSlotIds.Unknown)
            {
                SlotEpochStats slot = GetOrCreateSlot(state, rootSlot, e.Source.RootSkillKey);
                if (e.Source.SkillLevel > slot.SkillLevel) slot.SkillLevel = e.Source.SkillLevel;
                if (eff > 0f) slot.TotalHits++;
                if (e.IsCrit) slot.Crits++;

                if (!e.Source.IsReactionProc)
                {
                    slot.DirectDamage += eff;
                    slot.PostArmorDirect += postArmor;
                    slot.PreDefenseDirect += e.PreDefenseDamage;
                    if (eff > 0f) slot.DirectHits++;
                    if (e.Scaling.HasData) slot.AddScaling(e.Scaling);
                }
                else if (e.Source.IsAmountDerived)
                {
                    slot.RatioChainDamage += eff;
                    slot.PostArmorRatioChain += postArmor;
                }
                else
                {
                    slot.IndependentProcDamage += eff;
                    slot.PostArmorIndependent += postArmor;
                }
            }

            string secondary = e.Source.SecondaryKey;
            if (!string.IsNullOrEmpty(secondary) && secondary != "direct" && secondary.IndexOf("Gem_", StringComparison.Ordinal) >= 0)
            {
                string shortName = ExtractShortTypeName(secondary);
                int slotId = e.Source.SkillSlot != SkillSlotIds.Unknown ? e.Source.SkillSlot : rootSlot;
                GemEpochStats gemStats = GetOrCreateGem(state, shortName, slotId, e.Source.GemInstanceId);
                if (e.Source.IsAmountDerived)
                {
                    gemStats.DirectProcChainDamage += eff;
                    gemStats.PostArmorDirectProcChainDamage += postArmor;
                }
                else
                {
                    gemStats.DirectProcDamage += eff;
                    gemStats.PostArmorDirectProcDamage += postArmor;
                }
                if (eff > 0f) gemStats.ProcHits++;
            }

            if (attributions != null && e.Steps != null)
            {
                for (int i = 0; i < e.Steps.Count; i++)
                {
                    ProcessorStep step = e.Steps[i];
                    if (string.IsNullOrEmpty(step.GemTypeName)) continue;
                    int slotId = ExtractSlotFromSourceKey(step.SourceKey);
                    GemEpochStats gs = GetOrCreateGem(state, step.GemTypeName, slotId, step.GemInstanceId);
                    float m = attributions[i].EffectiveMultiplier;
                    if (m > 0.00001f && !float.IsNaN(m) && !float.IsInfinity(m))
                    {
                        gs.AffectedHitDamage += eff;
                        gs.PostArmorAffectedHitDamage += postArmor;
                        gs.AffectedHits++;
                        gs.LogMultiplierSum += Math.Log(m);
                    }
                }
            }
        }

        public void RecordHeal(TelemetryHealEvent e)
        {
            if (e == null || e.Source == null || !e.HealerIsPlayer) return;
            PlayerEpochState state = GetOrCreate(e.Source.PlayerKey);
            state.TotalBuildHealing += e.EffectiveAmount;
            state.Dirty = true;
            if (e.Source.RootSkillSlot != SkillSlotIds.Unknown)
            {
                SlotEpochStats slot = GetOrCreateSlot(state, e.Source.RootSkillSlot, e.Source.RootSkillKey);
                slot.EffectiveHealing += e.EffectiveAmount;
                slot.Overhealing += e.OverhealAmount;
            }
            if (!string.IsNullOrEmpty(e.Source.SecondaryKey) && e.Source.SecondaryKey.IndexOf("Gem_", StringComparison.Ordinal) >= 0)
            {
                string shortName = ExtractShortTypeName(e.Source.SecondaryKey);
                GemEpochStats gs = GetOrCreateGem(state, shortName, e.Source.SkillSlot, e.Source.GemInstanceId);
                gs.EffectiveHealing += e.EffectiveAmount;
                gs.Overhealing += e.OverhealAmount;
            }
        }

        public void RecordShield(TelemetryShieldEvent e)
        {
            if (e == null || e.Source == null || !e.CasterIsPlayer) return;
            PlayerEpochState state = GetOrCreate(e.Source.PlayerKey);
            state.TotalBuildShield += e.GrantedAmount;
            state.Dirty = true;
            if (e.Source.RootSkillSlot != SkillSlotIds.Unknown)
            {
                SlotEpochStats slot = GetOrCreateSlot(state, e.Source.RootSkillSlot, e.Source.RootSkillKey);
                slot.ShieldGranted += e.GrantedAmount;
            }
            if (!string.IsNullOrEmpty(e.Source.SecondaryKey) && e.Source.SecondaryKey.IndexOf("Gem_", StringComparison.Ordinal) >= 0)
            {
                string shortName = ExtractShortTypeName(e.Source.SecondaryKey);
                GemEpochStats gs = GetOrCreateGem(state, shortName, e.Source.SkillSlot, e.Source.GemInstanceId);
                gs.ShieldGranted += e.GrantedAmount;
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
            b.Append(hero.GetInstanceID());
            HeroSkillLocation[] locs =
            {
                HeroSkillLocation.Q,
                HeroSkillLocation.W,
                HeroSkillLocation.E,
                HeroSkillLocation.R,
                HeroSkillLocation.Identity,
                HeroSkillLocation.Movement,
            };
            for (int i = 0; i < locs.Length; i++)
            {
                SkillTrigger st = hero.Skill.GetSkill(locs[i]);
                b.Append('|').Append((int)locs[i]).Append(':');
                if (st != null) b.Append(st.GetInstanceID()).Append(':').Append(st.level).Append(':').Append(st.currentConfigIndex);
            }
            if (hero.Skill.gems != null)
            {
                List<string> gemTokens = new List<string>();
                foreach (KeyValuePair<GemLocation, Gem> pair in hero.Skill.gems)
                {
                    if (pair.Value == null) continue;
                    gemTokens.Add(((int)pair.Key.skill) + ":" + pair.Key.index + ":" + pair.Value.GetInstanceID() + ":" + pair.Value.quality);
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
            if (st != null) b.Append(st.GetInstanceID()).Append(':').Append(st.currentConfigIndex);
            if (hero.Skill.gems != null)
            {
                List<string> tokens = new List<string>();
                foreach (KeyValuePair<GemLocation, Gem> pair in hero.Skill.gems)
                {
                    if (pair.Value == null || pair.Key.skill != loc) continue;
                    tokens.Add(pair.Key.index + ":" + pair.Value.GetInstanceID());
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
                if (GlobalGems.Contains(gName))
                {
                    tokens.Add(gName + ":" + pair.Value.GetInstanceID() + ":" + pair.Value.quality);
                }
            }
            tokens.Sort(StringComparer.Ordinal);
            return string.Join("|", tokens.ToArray());
        }

        private static string StripNumbers(string sig)
        {
            if (string.IsNullOrEmpty(sig)) return string.Empty;
            StringBuilder sb = new StringBuilder(sig.Length);
            bool skip = false;
            int colons = 0;
            for (int i = 0; i < sig.Length; i++)
            {
                char c = sig[i];
                if (c == '|') { colons = 0; skip = false; sb.Append(c); continue; }
                if (c == ':') { colons++; if (colons >= 2) skip = true; sb.Append(c); continue; }
                if (!skip) sb.Append(c);
            }
            return sb.ToString();
        }

        private static void CaptureSlotFingerprints(PlayerEpochState state, Hero hero)
        {
            HeroSkillLocation[] locs =
            {
                HeroSkillLocation.Q,
                HeroSkillLocation.W,
                HeroSkillLocation.E,
                HeroSkillLocation.R,
                HeroSkillLocation.Identity,
                HeroSkillLocation.Movement,
            };
            for (int i = 0; i < locs.Length; i++)
            {
                state.SlotFingerprints[(int)locs[i]] = ComputeSlotStructuralFingerprint(hero, locs[i]);
            }
        }

        private static void RefreshServerRuntime(PlayerEpochState state, Hero hero)
        {
            if (hero == null || hero.Status == null || hero.Skill == null) return;
            state.MaxHealthBeforeOverride = hero.Status.maxHealthBeforeOverride;
            state.ServerCooldownFactors.Clear();
            state.ServerRuntimeValues.Clear();

            if (hero.Skill.gems == null) return;
            foreach (KeyValuePair<GemLocation, Gem> pair in hero.Skill.gems)
            {
                Gem gem = pair.Value;
                if (gem == null) continue;
                string gName = gem.GetType().Name;
                string slotKey = gName + "@slot:" + ((int)pair.Key.skill);
                object bonusObj = ReadField(gem, "_bonus");
                SkillBonus sb = bonusObj as SkillBonus;
                if (sb != null)
                {
                    state.ServerCooldownFactors[slotKey] = sb.cooldownMultiplier;
                }
                if (gName == "Gem_L_DivineFaith")
                {
                    object stacks = ReadField(gem, "currentStack");
                    if (stacks is int) state.ServerRuntimeValues[slotKey + ":stack"] = (int)stacks;
                }
                else if (gName == "Gem_R_Crucible")
                {
                    object stacks = ReadField(gem, "_stacks");
                    if (stacks is int) state.ServerRuntimeValues[slotKey + ":stack"] = (int)stacks;
                }
                else if (gName == "Gem_C_Vengeance")
                {
                    object active = ReadField(gem, "_isAmpActive");
                    if (active is bool) state.ServerRuntimeValues[slotKey + ":active"] = ((bool)active) ? 1f : 0f;
                }
                else if (gName == "Gem_L_Embertail")
                {
                    object burning = ReadField(gem, "_burningEnemies");
                    if (burning is int) state.ServerRuntimeValues[slotKey + ":burning"] = (int)burning;
                }
                else if (gName == "Gem_L_Supersymmetry")
                {
                    object baseHp = ReadField(gem, "_baseMaxHealth");
                    if (baseHp is float && (float)baseHp > 0f) state.ServerRuntimeValues[slotKey + ":baseMaxHp"] = (float)baseHp;
                }
            }
        }

        private static object ReadField(object target, string fieldName)
        {
            if (target == null) return null;
            Type t = target.GetType();
            while (t != null)
            {
                FieldInfo f = t.GetField(fieldName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (f != null)
                {
                    try { return f.GetValue(target); } catch { return null; }
                }
                t = t.BaseType;
            }
            return null;
        }

        private static void TickState(PlayerEpochState state, float now, bool inCombat)
        {
            if (state.LastTickTime < 0f || now < state.LastTickTime)
            {
                state.LastTickTime = now;
                return;
            }
            float dt = Math.Min(1f, now - state.LastTickTime);
            state.LastTickTime = now;
            if (dt > 0f && (inCombat || (now - state.LastEventTime) <= CombatClock.CombatTailSeconds))
            {
                state.ActiveCombatSeconds += dt;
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
                state.Slots[slot] = s;
            }
            else if (!string.IsNullOrEmpty(skillKey))
            {
                s.SkillKey = skillKey;
            }
            return s;
        }

        private static GemEpochStats GetOrCreateGem(PlayerEpochState state, string gemTypeName, int slot, int instanceId)
        {
            string key = gemTypeName + "@slot:" + slot;
            GemEpochStats g;
            if (!state.Gems.TryGetValue(key, out g))
            {
                g = new GemEpochStats();
                g.GemKey = key;
                g.GemTypeName = gemTypeName;
                g.Slot = slot;
                g.GemInstanceId = instanceId;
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
