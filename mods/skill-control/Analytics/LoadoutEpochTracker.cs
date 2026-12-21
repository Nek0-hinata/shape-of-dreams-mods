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
        public float DirectDamage;
        public float RatioChainDamage;
        public float IndependentProcDamage;
        public float PreDefenseDirect;
        public float EffectiveHealing;
        public float Overhealing;
        public float ShieldGranted;
        public int DirectHits;
        public int TotalHits;
        public int Crits;

        public int ScalingSamples;
        public double SumBaseCoeff;
        public double SumLvlCoeff;
        public double SumAdCoeff;
        public double SumApCoeff;
        public double SumArmorCoeff;
        public double SumAddedHpCoeff;
        public double SumCritPctCoeff;
        public double SumExtraMult;
        public int LastLevelingMode;
        public double SumAddedMultPerLevel;

        public float TotalDamage
        {
            get { return DirectDamage + RatioChainDamage + IndependentProcDamage; }
        }

        public float AverageDirectHit
        {
            get { return DirectHits <= 0 ? 0f : DirectDamage / DirectHits; }
        }

        public void AddScaling(ScalingVector sv)
        {
            if (!sv.HasData) return;
            ScalingSamples++;
            SumBaseCoeff += sv.BaseCoeff;
            SumLvlCoeff += sv.LvlCoeff;
            SumAdCoeff += sv.AdCoeff;
            SumApCoeff += sv.ApCoeff;
            SumArmorCoeff += sv.ArmorCoeff;
            SumAddedHpCoeff += sv.AddedHpCoeff;
            SumCritPctCoeff += sv.CritPctCoeff;
            SumExtraMult += sv.ExtraMultiplier;
            LastLevelingMode = sv.LevelingMode;
            SumAddedMultPerLevel += sv.AddedMultPerLevel;
        }

        public bool TryEvaluateMeanBase(int level, FinalStats stats, out float value)
        {
            value = 0f;
            if (ScalingSamples <= 0) return false;
            double n = ScalingSamples;
            double bonusHp = Math.Max(0.0, stats.maxHealth - stats.maxHealthWithoutBonus);
            double lvl = Math.Max(1, level);
            double mult = LastLevelingMode == 0 ? 1.0 : 1.0 + (SumAddedMultPerLevel / n) * Math.Max(0.0, lvl - 1.0);
            double sum = (SumBaseCoeff / n)
                + (SumLvlCoeff / n) * lvl
                + (SumAdCoeff / n) * stats.attackDamage
                + (SumApCoeff / n) * stats.abilityPower
                + (SumArmorCoeff / n) * stats.armor
                + (SumAddedHpCoeff / n) * bonusHp
                + (SumCritPctCoeff / n) * stats.critChance * 100.0;
            double v = sum * mult * (SumExtraMult / n);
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
        public float AffectedHitDamage;
        public int AffectedHits;
        public double LogMultiplierSum;
        public float EffectiveHealing;
        public float Overhealing;
        public float ShieldGranted;
        public int ProcHits;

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
        public float TotalBuildHealing;
        public float TotalBuildShield;
        public float MaxHealthBeforeOverride;
        public Dictionary<int, SlotEpochStats> Slots = new Dictionary<int, SlotEpochStats>();
        public Dictionary<string, GemEpochStats> Gems = new Dictionary<string, GemEpochStats>();
        public Dictionary<string, float> ServerCooldownFactors = new Dictionary<string, float>();
        public Dictionary<string, float> ServerRuntimeValues = new Dictionary<string, float>();

        public GemEpochStats FindGem(string gemTypeName, int slot)
        {
            if (string.IsNullOrEmpty(gemTypeName)) return null;
            string key = gemTypeName + "@slot:" + slot;
            GemEpochStats found;
            if (Gems.TryGetValue(key, out found)) return found;
            foreach (KeyValuePair<string, GemEpochStats> kv in Gems)
            {
                if (string.Equals(kv.Value.GemTypeName, gemTypeName, StringComparison.Ordinal))
                {
                    return kv.Value;
                }
            }
            return null;
        }
    }

    internal sealed class PlayerEpochState
    {
        public string PlayerKey;
        public string Fingerprint;
        public int EpochVersion;
        public float ActiveCombatSeconds;
        public float LastEventTime = -1000f;
        public float LastTickTime = -1f;
        public float TotalBuildDamage;
        public float TotalBuildHealing;
        public float TotalBuildShield;
        public float MaxHealthBeforeOverride;
        public bool Dirty;
        public readonly Dictionary<int, SlotEpochStats> Slots = new Dictionary<int, SlotEpochStats>();
        public readonly Dictionary<string, GemEpochStats> Gems = new Dictionary<string, GemEpochStats>();
        public readonly Dictionary<string, float> ServerCooldownFactors = new Dictionary<string, float>();
        public readonly Dictionary<string, float> ServerRuntimeValues = new Dictionary<string, float>();

        public void Reset(string fingerprint, float now)
        {
            Fingerprint = fingerprint ?? string.Empty;
            EpochVersion++;
            ActiveCombatSeconds = 0f;
            LastEventTime = -1000f;
            LastTickTime = now;
            TotalBuildDamage = 0f;
            TotalBuildHealing = 0f;
            TotalBuildShield = 0f;
            Slots.Clear();
            Gems.Clear();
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
            s.TotalBuildHealing = TotalBuildHealing;
            s.TotalBuildShield = TotalBuildShield;
            s.MaxHealthBeforeOverride = MaxHealthBeforeOverride;
            foreach (KeyValuePair<int, SlotEpochStats> kv in Slots)
            {
                s.Slots[kv.Key] = kv.Value.Clone();
            }
            foreach (KeyValuePair<string, GemEpochStats> kv in Gems)
            {
                s.Gems[kv.Key] = kv.Value.Clone();
            }
            foreach (KeyValuePair<string, float> kv in ServerCooldownFactors)
            {
                s.ServerCooldownFactors[kv.Key] = kv.Value;
            }
            foreach (KeyValuePair<string, float> kv in ServerRuntimeValues)
            {
                s.ServerRuntimeValues[kv.Key] = kv.Value;
            }
            return s;
        }
    }

    public sealed class LoadoutEpochTracker
    {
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
            state.Reset(newFingerprint, now);
        }

        public void Update(float gameTime)
        {
            if (!NetworkServer.active || gameTime < _nextFingerprintCheck)
            {
                return;
            }
            _nextFingerprintCheck = gameTime + 0.25f;

            try
            {
                if (DewPlayer.gamePlayers == null) return;
                for (int i = 0; i < DewPlayer.gamePlayers.Count; i++)
                {
                    DewPlayer p = DewPlayer.gamePlayers[i];
                    if (p == null || p.hero == null) continue;
                    string key = IdentityResolver.PlayerKey(p);
                    string fp = ComputeFingerprint(p.hero);
                    PlayerEpochState state = GetOrCreate(key);
                    if (state.Fingerprint != fp)
                    {
                        state.Reset(fp, gameTime);
                    }
                    RefreshServerRuntime(state, p.hero);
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
            string key = IdentityResolver.PlayerKey(hero.owner);
            string fp = ComputeFingerprint(hero);
            PlayerEpochState state = GetOrCreate(key);
            state.Reset(fp, gameTime);
            RefreshServerRuntime(state, hero);
        }

        public void RecordDamage(TelemetryDamageEvent e, StepAttribution[] attributions)
        {
            if (e == null || e.Source == null || e.IsEnvironment || e.IsFriendly || e.IsProp || e.IsNoTracking)
            {
                return;
            }
            string pk = e.Source.PlayerKey;
            if (string.IsNullOrEmpty(pk) || pk == "environment") return;

            PlayerEpochState state = GetOrCreate(pk);
            state.LastEventTime = e.GameTime;
            state.TotalBuildDamage += e.EffectiveDamage;
            state.Dirty = true;

            int rootSlot = e.Source.RootSkillSlot;
            if (rootSlot != SkillSlotIds.Unknown)
            {
                SlotEpochStats slot = GetOrCreateSlot(state, rootSlot, e.Source.RootSkillKey);
                if (e.Source.SkillLevel > slot.SkillLevel) slot.SkillLevel = e.Source.SkillLevel;
                if (e.EffectiveDamage > 0f) slot.TotalHits++;
                if (e.IsCrit) slot.Crits++;

                if (!e.Source.IsReactionProc)
                {
                    slot.DirectDamage += e.EffectiveDamage;
                    slot.PreDefenseDirect += e.PreDefenseDamage;
                    if (e.EffectiveDamage > 0f) slot.DirectHits++;
                    if (e.Scaling.HasData) slot.AddScaling(e.Scaling);
                }
                else if (e.Source.IsAmountDerived)
                {
                    slot.RatioChainDamage += e.EffectiveDamage;
                }
                else
                {
                    slot.IndependentProcDamage += e.EffectiveDamage;
                }
            }

            // Record direct gem proc damage.
            string secondary = e.Source.SecondaryKey;
            if (!string.IsNullOrEmpty(secondary) && secondary != "direct" && secondary.IndexOf("Gem_", StringComparison.Ordinal) >= 0)
            {
                string shortName = ExtractShortTypeName(secondary);
                int slotId = e.Source.SkillSlot != SkillSlotIds.Unknown ? e.Source.SkillSlot : rootSlot;
                GemEpochStats gemStats = GetOrCreateGem(state, shortName, slotId, e.Source.GemInstanceId);
                if (e.Source.IsAmountDerived) gemStats.DirectProcChainDamage += e.EffectiveDamage;
                else gemStats.DirectProcDamage += e.EffectiveDamage;
                if (e.EffectiveDamage > 0f) gemStats.ProcHits++;
            }

            // Record processor-modified hits for gems.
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
                        gs.AffectedHitDamage += e.EffectiveDamage;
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
                if (st != null)
                {
                    b.Append(st.GetInstanceID()).Append(':').Append(st.level).Append(':').Append(st.currentConfigIndex);
                }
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
                for (int i = 0; i < gemTokens.Count; i++)
                {
                    b.Append('|').Append(gemTokens[i]);
                }
            }
            return b.ToString();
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
                else if (gName == "Gem_C_Vengeance")
                {
                    object active = ReadField(gem, "_isAmpActive");
                    if (active is bool) state.ServerRuntimeValues[slotKey + ":active"] = ((bool)active) ? 1f : 0f;
                }
                else if (gName == "Gem_L_Supersymmetry")
                {
                    object baseHp = ReadField(gem, "_baseMaxHealth");
                    if (baseHp is float && (float)baseHp > 0f)
                    {
                        state.ServerRuntimeValues[slotKey + ":baseMaxHp"] = (float)baseHp;
                    }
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
                state.Fingerprint = string.Empty;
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
