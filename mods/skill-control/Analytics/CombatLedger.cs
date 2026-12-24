using System;
using System.Collections.Generic;
using UnityEngine;

namespace ShapeOfDreamsSkillControl
{
    public sealed class ScopeDeltaBuffer
    {
        public string Scope;
        public readonly Dictionary<string, DamageSourceRow> Damage = new Dictionary<string, DamageSourceRow>();
        public readonly Dictionary<string, CausalSlotRow> Slots = new Dictionary<string, CausalSlotRow>();
        public readonly Dictionary<string, ModifierAttributionRow> Modifiers = new Dictionary<string, ModifierAttributionRow>();
        public readonly Dictionary<string, SupportRow> Support = new Dictionary<string, SupportRow>();
        public bool HasChanges;

        public void Clear()
        {
            Damage.Clear();
            Slots.Clear();
            Modifiers.Clear();
            Support.Clear();
            HasChanges = false;
        }
    }

    internal sealed class ScopeLedger
    {
        private readonly Dictionary<string, DamageSourceRow> _damage = new Dictionary<string, DamageSourceRow>();
        private readonly Dictionary<string, CausalSlotRow> _slots = new Dictionary<string, CausalSlotRow>();
        private readonly Dictionary<string, ModifierAttributionRow> _modifiers = new Dictionary<string, ModifierAttributionRow>();
        private readonly Dictionary<string, SupportRow> _support = new Dictionary<string, SupportRow>();
        private readonly ScopeSummary _summary;
        private readonly CombatClock _clock = new CombatClock();
        private float[] _remoteTimeline = new float[30];
        private float _remoteTimelineLastTick = -1f;
        private float _remoteTimelineCarry;
        private float _bossFirstHitTime = -1f;
        private float _bossLastHitTime = -1f;
        public string LastBossName = string.Empty;
        public readonly ScopeDeltaBuffer PendingDelta = new ScopeDeltaBuffer();

        public ScopeLedger(string scope)
        {
            _summary = new ScopeSummary();
            _summary.Scope = scope;
            PendingDelta.Scope = scope;
        }

        public void Reset(float gameTime)
        {
            _damage.Clear();
            _slots.Clear();
            _modifiers.Clear();
            _support.Clear();
            PendingDelta.Clear();
            string scope = _summary.Scope;
            _summary.CopyFrom(new ScopeSummary());
            _summary.Scope = scope;
            LastBossName = string.Empty;
            _bossFirstHitTime = -1f;
            _bossLastHitTime = -1f;
            _remoteTimelineLastTick = gameTime;
            _remoteTimelineCarry = 0f;
            for (int i = 0; i < _remoteTimeline.Length; i++) _remoteTimeline[i] = 0f;
            _clock.Reset(gameTime);
        }

        public void ClearTail()
        {
            _clock.ClearTail();
        }

        public void Tick(float gameTime, bool inCombat, bool paused)
        {
            _clock.Tick(gameTime, inCombat, paused);
        }

        public bool TickRemoteTimeline(float gameTime, bool paused)
        {
            if (float.IsNaN(gameTime) || float.IsInfinity(gameTime)) return false;
            if (_remoteTimelineLastTick < 0f || gameTime < _remoteTimelineLastTick)
            {
                _remoteTimelineLastTick = gameTime;
                return false;
            }
            float dt = gameTime - _remoteTimelineLastTick;
            _remoteTimelineLastTick = gameTime;
            if (paused || dt <= 0f) return false;
            if (dt > 5f) dt = 5f;

            _remoteTimelineCarry += dt;
            if (_remoteTimelineCarry < 1f) return false;

            int shift = (int)Math.Floor(_remoteTimelineCarry);
            _remoteTimelineCarry -= shift;
            if (shift <= 0) return false;

            bool hadNonZero = _summary.WindowDps > 0.01f;
            int len = _remoteTimeline.Length;
            for (int i = 0; i < len; i++)
            {
                if (_remoteTimeline[i] > 0.001f)
                {
                    hadNonZero = true;
                    break;
                }
            }
            if (!hadNonZero) return false;

            if (shift >= len)
            {
                for (int i = 0; i < len; i++) _remoteTimeline[i] = 0f;
            }
            else
            {
                for (int i = 0; i < len - shift; i++)
                {
                    _remoteTimeline[i] = _remoteTimeline[i + shift];
                }
                for (int i = len - shift; i < len; i++)
                {
                    _remoteTimeline[i] = 0f;
                }
            }

            float windowSum = 0f;
            int start = Math.Max(0, len - 5);
            for (int i = start; i < len; i++)
            {
                windowSum += _remoteTimeline[i];
            }
            float denom = Math.Max(0.25f, 4f + _remoteTimelineCarry);
            _summary.WindowDps = windowSum > 0.001f ? (windowSum / denom) : 0f;
            return true;
        }

        public void RecordOutgoingDamage(TelemetryDamageEvent e, StepAttribution[] attributions, bool trackDelta)
        {
            string rowKey = e.Source.RowKey;
            string rootRowKey = e.Source.RootRowKey;

            DamageSourceRow row;
            if (!_damage.TryGetValue(rowKey, out row))
            {
                row = new DamageSourceRow();
                _damage[rowKey] = row;
            }
            row.Add(e);

            CausalSlotRow slotRow;
            if (!_slots.TryGetValue(rootRowKey, out slotRow))
            {
                slotRow = new CausalSlotRow();
                _slots[rootRowKey] = slotRow;
            }
            slotRow.AddDamage(e);

            if (trackDelta)
            {
                DamageSourceRow dRow;
                if (!PendingDelta.Damage.TryGetValue(rowKey, out dRow))
                {
                    dRow = new DamageSourceRow();
                    PendingDelta.Damage[rowKey] = dRow;
                }
                dRow.Add(e);

                CausalSlotRow dSlot;
                if (!PendingDelta.Slots.TryGetValue(rootRowKey, out dSlot))
                {
                    dSlot = new CausalSlotRow();
                    PendingDelta.Slots[rootRowKey] = dSlot;
                }
                dSlot.AddDamage(e);
            }

            float eff = SanitizeNonNegative(e.EffectiveDamage);
            float health = SanitizeNonNegative(e.HealthDamage);
            float shield = SanitizeNonNegative(e.ShieldDamage);
            float overkill = SanitizeNonNegative(e.OverkillDamage);
            float preDef = SanitizeNonNegative(e.PreDefenseDamage);
            float armorPrev = SanitizeNonNegative(e.ArmorPrevented);
            float immPrev = SanitizeNonNegative(e.ImmunityPrevented);

            _summary.Attempts++;
            if (eff > 0f)
            {
                _summary.Hits++;
                if (e.IsCrit) _summary.Crits++;
                _clock.RecordDamageAt(e.GameTime, eff);
            }
            if (e.VictimIsBoss)
            {
                _summary.BossDamage += eff;
                if (!string.IsNullOrEmpty(e.VictimName)) LastBossName = e.VictimName;
                if (eff > 0f)
                {
                    if (_bossFirstHitTime < 0f || e.GameTime < _bossFirstHitTime) _bossFirstHitTime = e.GameTime;
                    if (e.GameTime > _bossLastHitTime) _bossLastHitTime = e.GameTime;
                    _summary.BossCombatSeconds = Math.Max(0f, _bossLastHitTime - _bossFirstHitTime);
                }
            }
            _summary.EffectiveDamage += eff;
            _summary.HealthDamage += health;
            _summary.ShieldDamage += shield;
            _summary.OverkillDamage += overkill;
            _summary.AttemptedDamage += preDef;
            _summary.ArmorPrevented += armorPrev;
            _summary.ImmunityPrevented += immPrev;

            if (attributions != null && e.Steps != null)
            {
                for (int i = 0; i < e.Steps.Count; i++)
                {
                    ProcessorStep step = e.Steps[i];
                    string mKey = e.Source.PlayerKey + "\u001f" + e.Source.SkillKey + "\u001f"
                        + step.SourceKey + "\u001f" + (step.Stage == TracePhase.Incoming ? "Incoming" : "Outgoing");
                    ModifierAttributionRow mRow;
                    if (!_modifiers.TryGetValue(mKey, out mRow))
                    {
                        mRow = new ModifierAttributionRow();
                        mRow.Key = mKey;
                        _modifiers[mKey] = mRow;
                    }
                    mRow.Add(e, step, attributions[i]);

                    if (trackDelta)
                    {
                        ModifierAttributionRow dmRow;
                        if (!PendingDelta.Modifiers.TryGetValue(mKey, out dmRow))
                        {
                            dmRow = new ModifierAttributionRow();
                            dmRow.Key = mKey;
                            PendingDelta.Modifiers[mKey] = dmRow;
                        }
                        dmRow.Add(e, step, attributions[i]);
                    }
                }
            }
            if (trackDelta) PendingDelta.HasChanges = true;
        }

        public void RecordDamageTaken(TelemetryDamageEvent e, bool trackDelta)
        {
            float eff = SanitizeNonNegative(e.EffectiveDamage);
            float shield = SanitizeNonNegative(e.ShieldDamage);
            // Clamp ArmorPrevented for IsNoTracking executes (e.g. Se_Curse_Fragility 9,999,999 hit).
            float armorPrev = e.IsNoTracking ? 0f : SanitizeNonNegative(e.ArmorPrevented);
            float immPrev = SanitizeNonNegative(e.ImmunityPrevented);

            _summary.DamageTaken += eff;
            _summary.ShieldAbsorbed += shield;
            _summary.TakenArmorPrevented += armorPrev;
            _summary.TakenImmunityPrevented += immPrev;

            string skillKey = (e.Source != null && !string.IsNullOrEmpty(e.Source.SkillKey)) ? e.Source.SkillKey : string.Empty;
            int cfgIdx = e.Source != null ? e.Source.SkillConfigIndex : 0;
            string secKey = (e.Source != null && e.Source.SecondaryKey != "direct") ? e.Source.SecondaryKey : string.Empty;
            string srcName = e.Source != null ? e.Source.DisplayName(false, false) : Loc.T("未知来源", "Unknown source");
            string techName = (e.Source != null && !string.IsNullOrEmpty(e.Source.TechnicalName)) ? e.Source.TechnicalName : "Taken";
            string key = e.VictimPlayerKey + "\u001f__taken\u001f" + (e.IsSelfDamage ? "self\u001f" : "ext\u001f") + skillKey;

            SupportRow row = GetOrCreateSupport(_support, key, e.VictimPlayerKey, e.VictimPlayerName, skillKey, cfgIdx, secKey, true, e.IsSelfDamage, srcName, techName);
            row.DamageTaken += eff;
            row.ShieldAbsorbed += shield;
            row.ArmorPrevented += armorPrev;
            row.ImmunityPrevented += immPrev;

            if (trackDelta)
            {
                SupportRow dRow = GetOrCreateSupport(PendingDelta.Support, key, e.VictimPlayerKey, e.VictimPlayerName, skillKey, cfgIdx, secKey, true, e.IsSelfDamage, srcName, techName);
                dRow.DamageTaken += eff;
                dRow.ShieldAbsorbed += shield;
                dRow.ArmorPrevented += armorPrev;
                dRow.ImmunityPrevented += immPrev;
                PendingDelta.HasChanges = true;
            }
        }

        private static float SanitizeNonNegative(float v)
        {
            return (!float.IsNaN(v) && !float.IsInfinity(v) && v > 0f) ? v : 0f;
        }

        public void RecordHeal(TelemetryHealEvent e, bool trackDelta)
        {
            float eff = SanitizeNonNegative(e.EffectiveAmount);
            float over = SanitizeNonNegative(e.OverhealAmount);
            _summary.EffectiveHealing += eff;
            _summary.Overhealing += over;
            if (e.IsSelfHeal) _summary.SelfHealing += eff;
            else if (e.HealerIsPlayer && e.TargetIsPlayer) _summary.AllyHealing += eff;

            string pk = e.HealerIsPlayer ? e.Source.PlayerKey : e.TargetPlayerKey;
            string pn = e.HealerIsPlayer ? e.Source.PlayerName : e.TargetPlayerName;
            string sName = e.Source.DisplayName(false, false);
            string key = pk + "\u001f" + e.Source.SkillKey + "\u001f" + e.Source.SecondaryKey;

            SupportRow row = GetOrCreateSupport(_support, key, pk, pn, e.Source.SkillKey, e.Source.SkillConfigIndex, e.Source.SecondaryKey, false, false, sName, e.Source.TechnicalName);
            row.EffectiveHeal += eff;
            row.Overheal += over;
            if (e.IsSelfHeal) row.SelfHeal += eff;
            else if (e.HealerIsPlayer && e.TargetIsPlayer) row.AllyHeal += eff;
            if (e.IsCrit) row.Crits++;

            if (trackDelta)
            {
                SupportRow dRow = GetOrCreateSupport(PendingDelta.Support, key, pk, pn, e.Source.SkillKey, e.Source.SkillConfigIndex, e.Source.SecondaryKey, false, false, sName, e.Source.TechnicalName);
                dRow.EffectiveHeal += eff;
                dRow.Overheal += over;
                if (e.IsSelfHeal) dRow.SelfHeal += eff;
                else if (e.HealerIsPlayer && e.TargetIsPlayer) dRow.AllyHeal += eff;
                if (e.IsCrit) dRow.Crits++;
                PendingDelta.HasChanges = true;
            }

            if (e.HealerIsPlayer)
            {
                string rootKey = e.Source.RootRowKey;
                CausalSlotRow sRow;
                if (!_slots.TryGetValue(rootKey, out sRow))
                {
                    sRow = new CausalSlotRow();
                    _slots[rootKey] = sRow;
                }
                sRow.AddHeal(e);

                if (trackDelta)
                {
                    CausalSlotRow dSlot;
                    if (!PendingDelta.Slots.TryGetValue(rootKey, out dSlot))
                    {
                        dSlot = new CausalSlotRow();
                        PendingDelta.Slots[rootKey] = dSlot;
                    }
                    dSlot.AddHeal(e);
                }
            }
        }

        public void RecordShield(TelemetryShieldEvent e, bool trackDelta)
        {
            float granted = SanitizeNonNegative(e.GrantedAmount);
            _summary.ShieldGranted += granted;

            string pk = e.CasterIsPlayer ? e.Source.PlayerKey : e.TargetPlayerKey;
            string pn = e.CasterIsPlayer ? e.Source.PlayerName : e.TargetPlayerName;
            string sName = e.Source.DisplayName(false, false);
            string key = pk + "\u001f" + e.Source.SkillKey + "\u001f" + e.Source.SecondaryKey;

            SupportRow row = GetOrCreateSupport(_support, key, pk, pn, e.Source.SkillKey, e.Source.SkillConfigIndex, e.Source.SecondaryKey, false, false, sName, e.Source.TechnicalName);
            row.ShieldGranted += granted;

            if (trackDelta)
            {
                SupportRow dRow = GetOrCreateSupport(PendingDelta.Support, key, pk, pn, e.Source.SkillKey, e.Source.SkillConfigIndex, e.Source.SecondaryKey, false, false, sName, e.Source.TechnicalName);
                dRow.ShieldGranted += granted;
                PendingDelta.HasChanges = true;
            }

            if (e.CasterIsPlayer)
            {
                string rootKey = e.Source.RootRowKey;
                CausalSlotRow sRow;
                if (!_slots.TryGetValue(rootKey, out sRow))
                {
                    sRow = new CausalSlotRow();
                    _slots[rootKey] = sRow;
                }
                sRow.AddShield(e);

                if (trackDelta)
                {
                    CausalSlotRow dSlot;
                    if (!PendingDelta.Slots.TryGetValue(rootKey, out dSlot))
                    {
                        dSlot = new CausalSlotRow();
                        PendingDelta.Slots[rootKey] = dSlot;
                    }
                    dSlot.AddShield(e);
                }
            }
        }

        public ScopeSummary GetSummary(float gameTime, bool isRemote)
        {
            ScopeSummary s = _summary.Clone();
            if (!isRemote)
            {
                s.ActiveCombatSeconds = _clock.ActiveCombatSeconds;
                s.WindowDps = _clock.GetWindowDps(gameTime, 5);
            }
            return s;
        }

        public List<DamageSourceRow> GetDamageRows(int maxRows)
        {
            List<DamageSourceRow> list = new List<DamageSourceRow>(_damage.Count);
            foreach (DamageSourceRow r in _damage.Values) list.Add(r);
            list.Sort(delegate(DamageSourceRow a, DamageSourceRow b)
            {
                int cmp = b.EffectiveDamage.CompareTo(a.EffectiveDamage);
                return cmp != 0 ? cmp : string.Compare(a.SkillName, b.SkillName, StringComparison.Ordinal);
            });
            int limit = Math.Max(1, maxRows);
            if (list.Count > limit) list.RemoveRange(limit, list.Count - limit);
            return list;
        }

        public List<CausalSlotRow> GetSlotRows(int maxRows)
        {
            List<CausalSlotRow> list = new List<CausalSlotRow>(_slots.Count);
            foreach (CausalSlotRow r in _slots.Values) list.Add(r);
            list.Sort(delegate(CausalSlotRow a, CausalSlotRow b)
            {
                int cmp = b.TotalDamage.CompareTo(a.TotalDamage);
                if (cmp != 0) return cmp;
                return (b.EffectiveHealing + b.ShieldGranted).CompareTo(a.EffectiveHealing + a.ShieldGranted);
            });
            int limit = Math.Max(1, maxRows);
            if (list.Count > limit) list.RemoveRange(limit, list.Count - limit);
            return list;
        }

        public List<ModifierAttributionRow> GetModifierRows(int maxRows, bool sortByShapley)
        {
            List<ModifierAttributionRow> list = new List<ModifierAttributionRow>(_modifiers.Count);
            foreach (ModifierAttributionRow r in _modifiers.Values) list.Add(r);
            list.Sort(delegate(ModifierAttributionRow a, ModifierAttributionRow b)
            {
                float av = Math.Abs(sortByShapley ? a.ShapleyDelta : a.CounterfactualDelta);
                float bv = Math.Abs(sortByShapley ? b.ShapleyDelta : b.CounterfactualDelta);
                return bv.CompareTo(av);
            });
            int limit = Math.Max(1, maxRows);
            if (list.Count > limit) list.RemoveRange(limit, list.Count - limit);
            return list;
        }

        public List<ModifierAttributionRow> GetModifiersForSkill(string playerKey, string skillKey, int maxRows, bool sortByShapley)
        {
            List<ModifierAttributionRow> list = new List<ModifierAttributionRow>();
            foreach (ModifierAttributionRow r in _modifiers.Values)
            {
                if (string.Equals(r.PlayerKey, playerKey, StringComparison.Ordinal)
                    && string.Equals(r.SkillKey, skillKey, StringComparison.Ordinal))
                {
                    list.Add(r);
                }
            }
            list.Sort(delegate(ModifierAttributionRow a, ModifierAttributionRow b)
            {
                float av = Math.Abs(sortByShapley ? a.ShapleyDelta : a.CounterfactualDelta);
                float bv = Math.Abs(sortByShapley ? b.ShapleyDelta : b.CounterfactualDelta);
                return bv.CompareTo(av);
            });
            int limit = Math.Max(1, maxRows);
            if (list.Count > limit) list.RemoveRange(limit, list.Count - limit);
            return list;
        }

        public DamageSourceRow FindPrimarySourceForSlot(string playerKey, int slot, string rootSkillKey)
        {
            DamageSourceRow best = null;
            foreach (DamageSourceRow r in _damage.Values)
            {
                if (!string.Equals(r.PlayerKey, playerKey, StringComparison.Ordinal)) continue;
                bool match = string.Equals(r.SkillKey, rootSkillKey, StringComparison.Ordinal)
                    || (slot != SkillSlotIds.Unknown && r.SkillSlot == slot);
                if (!match) continue;
                if (best == null || r.EffectiveDamage > best.EffectiveDamage) best = r;
            }
            return best;
        }

        public void CopyTimeline(float gameTime, bool isRemote, float[] dest)
        {
            if (dest == null || dest.Length == 0) return;
            if (isRemote)
            {
                int n = Math.Min(dest.Length, _remoteTimeline.Length);
                int offset = dest.Length - n;
                for (int i = 0; i < offset; i++) dest[i] = 0f;
                for (int i = 0; i < n; i++) dest[offset + i] = _remoteTimeline[i];
                return;
            }
            _clock.CopyRecentBuckets(gameTime, dest);
        }

        public List<SupportRow> GetSupportRows(int maxRows)
        {
            List<SupportRow> list = new List<SupportRow>(_support.Count);
            foreach (SupportRow r in _support.Values) list.Add(r);
            list.Sort(delegate(SupportRow a, SupportRow b)
            {
                return b.TotalValue.CompareTo(a.TotalValue);
            });
            int limit = Math.Max(1, maxRows);
            if (list.Count > limit) list.RemoveRange(limit, list.Count - limit);
            return list;
        }

        public ScopeSnapshot CreateSnapshot(float gameTime, bool isRemote)
        {
            ScopeSnapshot snap = new ScopeSnapshot();
            snap.Summary = GetSummary(gameTime, isRemote);
            snap.LastBossName = LastBossName ?? string.Empty;
            snap.TimelineBuckets = new float[30];
            CopyTimeline(gameTime, isRemote, snap.TimelineBuckets);
            foreach (DamageSourceRow r in _damage.Values) snap.Damage.Add(r.Clone());
            foreach (CausalSlotRow r in _slots.Values) snap.Slots.Add(r.Clone());
            foreach (ModifierAttributionRow r in _modifiers.Values) snap.Modifiers.Add(r.Clone());
            foreach (SupportRow r in _support.Values) snap.Support.Add(r.Clone());
            return snap;
        }

        public void RestoreSnapshot(ScopeSnapshot snap, float gameTime)
        {
            _damage.Clear();
            _slots.Clear();
            _modifiers.Clear();
            _support.Clear();
            PendingDelta.Clear();
            _bossFirstHitTime = -1f;
            _bossLastHitTime = -1f;
            if (snap == null)
            {
                Reset(gameTime);
                return;
            }
            if (snap.Damage != null)
            {
                for (int i = 0; i < snap.Damage.Count; i++)
                {
                    DamageSourceRow r = snap.Damage[i];
                    if (r != null && !string.IsNullOrEmpty(r.Key)) _damage[r.Key] = r.Clone();
                }
            }
            if (snap.Slots != null)
            {
                for (int i = 0; i < snap.Slots.Count; i++)
                {
                    CausalSlotRow r = snap.Slots[i];
                    if (r != null && !string.IsNullOrEmpty(r.Key)) _slots[r.Key] = r.Clone();
                }
            }
            if (snap.Modifiers != null)
            {
                for (int i = 0; i < snap.Modifiers.Count; i++)
                {
                    ModifierAttributionRow r = snap.Modifiers[i];
                    if (r != null && !string.IsNullOrEmpty(r.Key)) _modifiers[r.Key] = r.Clone();
                }
            }
            if (snap.Support != null)
            {
                for (int i = 0; i < snap.Support.Count; i++)
                {
                    SupportRow r = snap.Support[i];
                    if (r != null && !string.IsNullOrEmpty(r.Key)) _support[r.Key] = r.Clone();
                }
            }
            LastBossName = snap.LastBossName ?? string.Empty;
            CopyRemoteTimeline(snap.TimelineBuckets, gameTime);
            if (snap.Summary != null)
            {
                string scope = _summary.Scope;
                _summary.CopyFrom(snap.Summary);
                _summary.Scope = scope;
                BackfillTakenMitigationFromSupport();
                _clock.Restore(gameTime, snap.Summary.ActiveCombatSeconds, snap.Summary.ActiveCombatSeconds);
            }
            else
            {
                BackfillTakenMitigationFromSupport();
                _clock.Reset(gameTime);
            }
        }

        public void ApplyDelta(ScopeSnapshot delta, float gameTime)
        {
            if (delta == null) return;
            if (delta.Damage != null)
            {
                for (int i = 0; i < delta.Damage.Count; i++)
                {
                    DamageSourceRow d = delta.Damage[i];
                    if (d == null || string.IsNullOrEmpty(d.Key)) continue;
                    DamageSourceRow target;
                    if (!_damage.TryGetValue(d.Key, out target))
                    {
                        target = new DamageSourceRow();
                        _damage[d.Key] = target;
                    }
                    target.Merge(d);
                }
            }
            if (delta.Slots != null)
            {
                for (int i = 0; i < delta.Slots.Count; i++)
                {
                    CausalSlotRow d = delta.Slots[i];
                    if (d == null || string.IsNullOrEmpty(d.Key)) continue;
                    CausalSlotRow target;
                    if (!_slots.TryGetValue(d.Key, out target))
                    {
                        target = new CausalSlotRow();
                        _slots[d.Key] = target;
                    }
                    target.Merge(d);
                }
            }
            if (delta.Modifiers != null)
            {
                for (int i = 0; i < delta.Modifiers.Count; i++)
                {
                    ModifierAttributionRow d = delta.Modifiers[i];
                    if (d == null || string.IsNullOrEmpty(d.Key)) continue;
                    ModifierAttributionRow target;
                    if (!_modifiers.TryGetValue(d.Key, out target))
                    {
                        target = new ModifierAttributionRow();
                        _modifiers[d.Key] = target;
                    }
                    target.Merge(d);
                }
            }
            if (delta.Support != null)
            {
                for (int i = 0; i < delta.Support.Count; i++)
                {
                    SupportRow d = delta.Support[i];
                    if (d == null || string.IsNullOrEmpty(d.Key)) continue;
                    SupportRow target;
                    if (!_support.TryGetValue(d.Key, out target))
                    {
                        target = new SupportRow();
                        _support[d.Key] = target;
                    }
                    target.Merge(d);
                }
            }
            if (!string.IsNullOrEmpty(delta.LastBossName))
            {
                LastBossName = delta.LastBossName;
            }
            CopyRemoteTimeline(delta.TimelineBuckets, gameTime);
            if (delta.Summary != null)
            {
                string scope = _summary.Scope;
                _summary.CopyFrom(delta.Summary);
                _summary.Scope = scope;
                RecomputeTakenMitigationFromSupport();
            }
        }

        private void BackfillTakenMitigationFromSupport()
        {
            if (_summary.TakenArmorPrevented > 0f || _summary.TakenImmunityPrevented > 0f) return;
            RecomputeTakenMitigationFromSupport();
        }

        private void RecomputeTakenMitigationFromSupport()
        {
            float arm = 0f;
            float imm = 0f;
            foreach (SupportRow r in _support.Values)
            {
                if (r != null && r.IsTakenRow)
                {
                    arm += r.ArmorPrevented;
                    imm += r.ImmunityPrevented;
                }
            }
            _summary.TakenArmorPrevented = arm;
            _summary.TakenImmunityPrevented = imm;
        }

        private void CopyRemoteTimeline(float[] buckets, float gameTime)
        {
            if (buckets == null || buckets.Length == 0) return;
            int n = Math.Min(buckets.Length, _remoteTimeline.Length);
            int srcOff = buckets.Length - n;
            for (int i = 0; i < _remoteTimeline.Length; i++) _remoteTimeline[i] = 0f;
            int dstOff = _remoteTimeline.Length - n;
            for (int i = 0; i < n; i++) _remoteTimeline[dstOff + i] = buckets[srcOff + i];
            _remoteTimelineLastTick = gameTime;
            _remoteTimelineCarry = 0f;
        }

        private static SupportRow GetOrCreateSupport(
            Dictionary<string, SupportRow> map,
            string key,
            string playerKey,
            string playerName,
            string skillKey,
            int configIndex,
            string secondaryKey,
            bool isTaken,
            bool isSelfDamage,
            string sourceName,
            string technicalName)
        {
            SupportRow r;
            if (!map.TryGetValue(key, out r))
            {
                r = new SupportRow();
                r.Key = key;
                map[key] = r;
            }
            r.PlayerKey = playerKey;
            r.PlayerName = playerName;
            r.SkillKey = skillKey;
            r.SkillConfigIndex = configIndex;
            r.SecondaryKey = secondaryKey;
            r.IsTakenRow = isTaken;
            r.IsSelfDamage = isSelfDamage;
            r.SourceName = sourceName;
            r.TechnicalName = technicalName;
            return r;
        }
    }

    public sealed class CombatLedger
    {
        private const int MaxEncounters = 20;
        private const int MaxDeathRecaps = 10;
        private const float DeathRecapWindowSeconds = 5f;
        private const int MaxRecentIncomingEvents = 32;

        [ThreadStatic]
        private static StepAttribution[] _attrScratch;

        private readonly Func<ModConfig> _config;
        private readonly ScopeLedger _run = new ScopeLedger(ScopeKeys.Run);
        private readonly ScopeLedger _map = new ScopeLedger(ScopeKeys.Map);
        private readonly ScopeLedger _room = new ScopeLedger(ScopeKeys.Room);
        private readonly List<EncounterRecord> _encounters = new List<EncounterRecord>();
        private readonly List<DeathRecapRecord> _deathRecaps = new List<DeathRecapRecord>();
        private readonly Dictionary<string, List<DeathRecapEvent>> _recentIncoming =
            new Dictionary<string, List<DeathRecapEvent>>(StringComparer.Ordinal);
        private readonly Dictionary<string, float> _lastDownedTime =
            new Dictionary<string, float>(StringComparer.Ordinal);

        private int _nextEncounterId = 1;
        private int _nextDeathRecapId = 1;
        private int _activeZoneIndex = 1;
        private int _activeRoomIndex = 1;
        private bool _hasCapturedRoomLocation;

        public readonly LoadoutEpochTracker Epochs = new LoadoutEpochTracker();
        public bool TrackPendingDeltas { get; set; }
        public bool UsesRemoteData { get; private set; }
        public long Revision { get; private set; }
        public int EncountersRevision { get; private set; }
        public int DeathRecapsRevision { get; private set; }
        public event Action ScopeReset;

        public List<DeathRecapRecord> DeathRecaps
        {
            get { return GetDeathRecaps(); }
        }

        internal CombatLedger(Func<ModConfig> config)
        {
            _config = config;
        }

        public void Tick(float gameTime, bool anyHeroInCombat)
        {
            bool paused = IsGameClockPaused();
            if (!UsesRemoteData)
            {
                _run.Tick(gameTime, anyHeroInCombat, paused);
                _map.Tick(gameTime, anyHeroInCombat, paused);
                _room.Tick(gameTime, anyHeroInCombat, paused);
            }
            else
            {
                TickRemoteTimeline(gameTime, paused);
            }
            Epochs.Update(gameTime, paused);
        }

        public void TickRemoteTimeline(float gameTime, bool paused)
        {
            bool changed = false;
            if (_run.TickRemoteTimeline(gameTime, paused)) changed = true;
            if (_map.TickRemoteTimeline(gameTime, paused)) changed = true;
            if (_room.TickRemoteTimeline(gameTime, paused)) changed = true;
            if (changed) Revision++;
        }

        public string GetLastBossName(string scope)
        {
            return GetScope(scope).LastBossName ?? string.Empty;
        }

        public void NotifyLoadoutChanged(Hero hero)
        {
            Epochs.NotifyHeroLoadoutChanged(hero, SafeTime());
        }

        public void RecordCastComplete(Hero hero, int slot)
        {
            ModConfig cfg = _config();
            if (cfg == null || !cfg.EnableCombatInsight || hero == null) return;
            Epochs.RecordCastComplete(hero, slot, SafeTime());
        }

        public void RecordDamage(TelemetryDamageEvent e)
        {
            ModConfig cfg = _config();
            if (cfg == null || !cfg.EnableCombatInsight || e == null || e.Source == null) return;

            if (!_hasCapturedRoomLocation)
            {
                CaptureCurrentRoomLocation();
            }

            bool delta = TrackPendingDeltas;
            bool changed = false;
            float eff = SanitizeNonNegative(e.EffectiveDamage);
            float armorPrev = e.IsNoTracking ? 0f : SanitizeNonNegative(e.ArmorPrevented);
            float immPrev = SanitizeNonNegative(e.ImmunityPrevented);

            if (e.VictimIsPlayer && (eff > 0f || armorPrev > 0f || immPrev > 0f))
            {
                _run.RecordDamageTaken(e, delta);
                _map.RecordDamageTaken(e, delta);
                _room.RecordDamageTaken(e, delta);
                if (eff > 0f)
                {
                    AppendRecentIncoming(e);
                }
                changed = true;
            }

            if (ShouldIncludeOutgoing(e, cfg) && (eff > 0f || immPrev > 0f || e.IsZeroed))
            {
                StepAttribution[] attrs = null;
                if (e.Steps != null && e.Steps.Count > 0)
                {
                    attrs = AcquireAttrScratch(e.Steps.Count);
                    AttributionMath.Compute(
                        SanitizeNonNegative(e.EntryOriginalAmount),
                        IsFinite(e.EntryFlat) ? e.EntryFlat : 0f,
                        IsFinite(e.EntryAmp) && e.EntryAmp >= 0f ? e.EntryAmp : 1f,
                        IsFinite(e.EntryRed) && e.EntryRed >= 0f ? e.EntryRed : 1f,
                        SanitizeNonNegative(e.PreDefenseDamage),
                        eff,
                        e.Steps,
                        attrs);
                }

                _run.RecordOutgoingDamage(e, attrs, delta);
                _map.RecordOutgoingDamage(e, attrs, delta);
                _room.RecordOutgoingDamage(e, attrs, delta);
                Epochs.RecordDamage(e, attrs);
                changed = true;
            }

            if (changed)
            {
                UsesRemoteData = false;
                Revision++;
            }
        }

        public void RecordHeroDowned(string playerKey, string playerName, string killerName, float gameTime)
        {
            if (string.IsNullOrEmpty(playerKey)) return;
            float lastTime;
            if (_lastDownedTime.TryGetValue(playerKey, out lastTime) && (gameTime - lastTime) < 0.5f)
            {
                return;
            }
            _lastDownedTime[playerKey] = gameTime;

            if (!_hasCapturedRoomLocation)
            {
                CaptureCurrentRoomLocation();
            }

            DeathRecapRecord rec = new DeathRecapRecord();
            rec.Id = _nextDeathRecapId++;
            rec.GameTime = gameTime;
            rec.PlayerKey = playerKey;
            rec.PlayerName = playerName ?? string.Empty;
            rec.ZoneIndex = Math.Max(1, _activeZoneIndex);
            rec.RoomIndex = Math.Max(1, _activeRoomIndex);
            rec.KillerName = killerName ?? string.Empty;

            List<DeathRecapEvent> buffer;
            if (_recentIncoming.TryGetValue(playerKey, out buffer) && buffer != null)
            {
                float cutoff = gameTime - DeathRecapWindowSeconds;
                float totalDmg = 0f;
                for (int i = 0; i < buffer.Count; i++)
                {
                    DeathRecapEvent ev = buffer[i];
                    if (ev == null || ev.GameTime < cutoff) continue;
                    rec.Events.Add(ev);
                    totalDmg += ev.Damage;
                }
                buffer.Clear();
                rec.TotalWindowDamage = totalDmg;
                if (rec.Events.Count > 0)
                {
                    DeathRecapEvent last = rec.Events[rec.Events.Count - 1];
                    last.IsFatal = true;
                    if (string.IsNullOrEmpty(rec.KillerName))
                    {
                        rec.KillerName = last.SourceName;
                    }
                }
            }

            _deathRecaps.Insert(0, rec);
            while (_deathRecaps.Count > MaxDeathRecaps)
            {
                _deathRecaps.RemoveAt(_deathRecaps.Count - 1);
            }
            UsesRemoteData = false;
            DeathRecapsRevision++;
            Revision++;
        }

        public void RecordHeal(TelemetryHealEvent e)
        {
            ModConfig cfg = _config();
            if (cfg == null || !cfg.EnableCombatInsight || e == null || e.Source == null) return;
            if (!e.HealerIsPlayer && !e.TargetIsPlayer) return;
            if (SanitizeNonNegative(e.EffectiveAmount) <= 0f && SanitizeNonNegative(e.OverhealAmount) <= 0f) return;

            bool delta = TrackPendingDeltas;
            _run.RecordHeal(e, delta);
            _map.RecordHeal(e, delta);
            _room.RecordHeal(e, delta);
            Epochs.RecordHeal(e);
            UsesRemoteData = false;
            Revision++;
        }

        public void RecordShield(TelemetryShieldEvent e)
        {
            ModConfig cfg = _config();
            if (cfg == null || !cfg.EnableCombatInsight || e == null || e.Source == null) return;
            if (!e.CasterIsPlayer && !e.TargetIsPlayer) return;
            if (SanitizeNonNegative(e.GrantedAmount) <= 0f) return;

            bool delta = TrackPendingDeltas;
            _run.RecordShield(e, delta);
            _map.RecordShield(e, delta);
            _room.RecordShield(e, delta);
            Epochs.RecordShield(e);
            UsesRemoteData = false;
            Revision++;
        }

        private static bool IsFinite(float v)
        {
            return !float.IsNaN(v) && !float.IsInfinity(v);
        }

        private static float SanitizeNonNegative(float v)
        {
            return (!float.IsNaN(v) && !float.IsInfinity(v) && v > 0f) ? v : 0f;
        }

        public ScopeSummary GetSummary(string scope)
        {
            return GetScope(scope).GetSummary(SafeTime(), UsesRemoteData);
        }

        public List<DamageSourceRow> GetDamageRows(string scope, int maxRows)
        {
            return GetScope(scope).GetDamageRows(maxRows);
        }

        public List<CausalSlotRow> GetSlotRows(string scope, int maxRows)
        {
            return GetScope(scope).GetSlotRows(maxRows);
        }

        public List<ModifierAttributionRow> GetModifierRows(string scope, int maxRows, bool sortByShapley)
        {
            return GetScope(scope).GetModifierRows(maxRows, sortByShapley);
        }

        public List<ModifierAttributionRow> GetModifiersForSkill(string scope, string playerKey, string skillKey, int maxRows, bool sortByShapley)
        {
            return GetScope(scope).GetModifiersForSkill(playerKey, skillKey, maxRows, sortByShapley);
        }

        public DamageSourceRow FindPrimarySourceForSlot(string scope, string playerKey, int slot, string rootSkillKey)
        {
            return GetScope(scope).FindPrimarySourceForSlot(playerKey, slot, rootSkillKey);
        }

        public void CopyWindowTimeline(string scope, float[] dest)
        {
            GetScope(scope).CopyTimeline(SafeTime(), UsesRemoteData, dest);
        }

        public List<SupportRow> GetSupportRows(string scope, int maxRows)
        {
            return GetScope(scope).GetSupportRows(maxRows);
        }

        public List<EncounterRecord> GetEncounters()
        {
            return new List<EncounterRecord>(_encounters);
        }

        public EncounterRecord FindEncounter(int id)
        {
            for (int i = 0; i < _encounters.Count; i++)
            {
                if (_encounters[i].Id == id) return _encounters[i];
            }
            return null;
        }

        public void LoadEncounters(List<EncounterRecord> records)
        {
            _encounters.Clear();
            _nextEncounterId = 1;
            if (records != null)
            {
                for (int i = 0; i < records.Count && _encounters.Count < MaxEncounters; i++)
                {
                    EncounterRecord r = records[i];
                    if (r == null || r.Snapshot == null) continue;
                    _encounters.Add(r);
                    if (r.Id >= _nextEncounterId) _nextEncounterId = r.Id + 1;
                }
            }
            EncountersRevision++;
        }

        public void ApplyRemoteEncounters(List<EncounterRecord> records)
        {
            _encounters.Clear();
            _nextEncounterId = 1;
            if (records != null)
            {
                for (int i = 0; i < records.Count && _encounters.Count < MaxEncounters; i++)
                {
                    EncounterRecord r = records[i];
                    if (r == null) continue;
                    _encounters.Add(r);
                    if (r.Id >= _nextEncounterId) _nextEncounterId = r.Id + 1;
                }
            }
            EncountersRevision++;
            UsesRemoteData = true;
            Revision++;
        }

        public List<DeathRecapRecord> GetDeathRecaps()
        {
            List<DeathRecapRecord> copy = new List<DeathRecapRecord>(_deathRecaps.Count);
            for (int i = 0; i < _deathRecaps.Count; i++)
            {
                copy.Add(_deathRecaps[i].Clone());
            }
            return copy;
        }

        public void LoadDeathRecaps(List<DeathRecapRecord> records)
        {
            _deathRecaps.Clear();
            _nextDeathRecapId = 1;
            if (records != null)
            {
                for (int i = 0; i < records.Count && _deathRecaps.Count < MaxDeathRecaps; i++)
                {
                    DeathRecapRecord r = records[i];
                    if (r == null) continue;
                    _deathRecaps.Add(r.Clone());
                    if (r.Id >= _nextDeathRecapId) _nextDeathRecapId = r.Id + 1;
                }
            }
            DeathRecapsRevision++;
        }

        public void ApplyRemoteDeathRecaps(List<DeathRecapRecord> records)
        {
            LoadDeathRecaps(records);
            UsesRemoteData = true;
            Revision++;
        }

        public ScopeSnapshot CreateSnapshot(string scope)
        {
            return GetScope(scope).CreateSnapshot(SafeTime(), UsesRemoteData);
        }

        public ScopeSnapshot[] CreateAllSnapshots()
        {
            float now = SafeTime();
            return new[]
            {
                _run.CreateSnapshot(now, UsesRemoteData),
                _map.CreateSnapshot(now, UsesRemoteData),
                _room.CreateSnapshot(now, UsesRemoteData),
            };
        }

        public ScopeSnapshot[] ConsumePendingDeltas()
        {
            float now = SafeTime();
            ScopeLedger[] all = { _run, _map, _room };
            List<ScopeSnapshot> list = new List<ScopeSnapshot>();
            for (int i = 0; i < all.Length; i++)
            {
                ScopeDeltaBuffer buf = all[i].PendingDelta;
                if (!buf.HasChanges) continue;
                ScopeSnapshot snap = new ScopeSnapshot();
                snap.Summary = all[i].GetSummary(now, false);
                snap.LastBossName = all[i].LastBossName ?? string.Empty;
                snap.TimelineBuckets = new float[30];
                all[i].CopyTimeline(now, false, snap.TimelineBuckets);
                foreach (DamageSourceRow r in buf.Damage.Values) snap.Damage.Add(r.Clone());
                foreach (CausalSlotRow r in buf.Slots.Values) snap.Slots.Add(r.Clone());
                foreach (ModifierAttributionRow r in buf.Modifiers.Values) snap.Modifiers.Add(r.Clone());
                foreach (SupportRow r in buf.Support.Values) snap.Support.Add(r.Clone());
                buf.Clear();
                list.Add(snap);
            }
            return list.ToArray();
        }

        public void RestoreRunSnapshot(ScopeSnapshot snap)
        {
            float now = SafeTime();
            _run.RestoreSnapshot(snap, now);
            _map.Reset(now);
            _room.Reset(now);
            CaptureCurrentRoomLocation();
            UsesRemoteData = false;
            Revision++;
            FireScopeReset();
        }

        public void ReplaceRemoteScope(string scope, ScopeSnapshot snap)
        {
            GetScope(scope).RestoreSnapshot(snap, SafeTime());
            UsesRemoteData = true;
            Revision++;
        }

        public void ApplyRemoteDeltas(ScopeSnapshot[] deltas)
        {
            if (deltas == null) return;
            float now = SafeTime();
            for (int i = 0; i < deltas.Length; i++)
            {
                ScopeSnapshot d = deltas[i];
                if (d == null || d.Summary == null || !ScopeKeys.IsValid(d.Summary.Scope)) continue;
                GetScope(d.Summary.Scope).ApplyDelta(d, now);
            }
            UsesRemoteData = true;
            Revision++;
        }

        public void ClearRemoteData()
        {
            if (!UsesRemoteData) return;
            ClearRemoteState();
        }

        public void ClearRemoteState()
        {
            float now = SafeTime();
            _run.Reset(now);
            _map.Reset(now);
            _room.Reset(now);
            _encounters.Clear();
            _deathRecaps.Clear();
            _nextEncounterId = 1;
            _nextDeathRecapId = 1;
            EncountersRevision++;
            DeathRecapsRevision++;
            Epochs.ResetAll();
            UsesRemoteData = false;
            Revision++;
        }

        public void ResetAll()
        {
            float now = SafeTime();
            _run.Reset(now);
            _map.Reset(now);
            _room.Reset(now);
            _encounters.Clear();
            _deathRecaps.Clear();
            _recentIncoming.Clear();
            _lastDownedTime.Clear();
            _nextEncounterId = 1;
            _nextDeathRecapId = 1;
            EncountersRevision++;
            DeathRecapsRevision++;
            Epochs.ResetAll();
            TelemetryRuntime.ClearTransientCaches();
            CaptureCurrentRoomLocation();
            UsesRemoteData = false;
            Revision++;
            FireScopeReset();
        }

        public void ResetMap()
        {
            ArchiveRoomEncounter();
            float now = SafeTime();
            _map.Reset(now);
            _room.Reset(now);
            _run.ClearTail();
            _recentIncoming.Clear();
            TelemetryRuntime.ClearTransientCaches();
            CaptureCurrentRoomLocation();
            Revision++;
            FireScopeReset();
        }

        public void ResetRoom()
        {
            ArchiveRoomEncounter();
            _room.Reset(SafeTime());
            _run.ClearTail();
            _map.ClearTail();
            _recentIncoming.Clear();
            TelemetryRuntime.ClearTransientCaches();
            CaptureCurrentRoomLocation();
            Revision++;
            FireScopeReset();
        }

        public void ArchiveRoomEncounter()
        {
            if (UsesRemoteData) return;
            ScopeSummary sum = _room.GetSummary(SafeTime(), false);
            if (sum.EffectiveDamage <= 1f) return;

            int zIdx = Math.Max(1, _activeZoneIndex);
            int rIdx = Math.Max(1, _activeRoomIndex);

            EncounterRecord rec = new EncounterRecord();
            rec.Id = _nextEncounterId++;
            rec.ZoneIndex = zIdx;
            rec.RoomIndex = rIdx;
            rec.HasBoss = sum.BossDamage > 0.01f;
            rec.BossName = _room.LastBossName ?? string.Empty;
            rec.BossTtkSeconds = sum.BossTtkSeconds;
            rec.Label = rec.HasBoss && !string.IsNullOrEmpty(rec.BossName)
                ? rec.BossName
                : string.Format("{0}-{1}", zIdx, rIdx);
            rec.ActiveCombatSeconds = sum.ActiveCombatSeconds;
            rec.TotalDamage = sum.EffectiveDamage;
            rec.BossDamage = sum.BossDamage;
            rec.ActiveDps = sum.ActiveDps;
            rec.Snapshot = _room.CreateSnapshot(SafeTime(), false);

            _encounters.Insert(0, rec);
            while (_encounters.Count > MaxEncounters) _encounters.RemoveAt(_encounters.Count - 1);
            EncountersRevision++;
        }

        private void CaptureCurrentRoomLocation()
        {
            try
            {
                ZoneManager zm = NetworkedManagerBase<ZoneManager>.softInstance;
                if (zm != null)
                {
                    _activeZoneIndex = Math.Max(1, zm.currentZoneIndex + 1);
                    _activeRoomIndex = Math.Max(1, zm.currentRoomIndex + 1);
                    _hasCapturedRoomLocation = true;
                }
            }
            catch
            {
            }
        }

        private void AppendRecentIncoming(TelemetryDamageEvent e)
        {
            if (string.IsNullOrEmpty(e.VictimPlayerKey)) return;
            List<DeathRecapEvent> buffer;
            if (!_recentIncoming.TryGetValue(e.VictimPlayerKey, out buffer))
            {
                buffer = new List<DeathRecapEvent>(16);
                _recentIncoming[e.VictimPlayerKey] = buffer;
            }
            float cutoff = e.GameTime - DeathRecapWindowSeconds;
            int drop = 0;
            while (drop < buffer.Count && ((buffer.Count - drop) >= MaxRecentIncomingEvents || buffer[drop].GameTime < cutoff))
            {
                drop++;
            }
            if (drop > 0)
            {
                buffer.RemoveRange(0, drop);
            }

            DeathRecapEvent item = new DeathRecapEvent();
            item.GameTime = e.GameTime;
            item.SourceKey = e.Source != null ? e.Source.SkillKey : string.Empty;
            item.SourceName = e.Source != null ? e.Source.DisplayName(false, false) : Loc.T("未知来源", "Unknown source");
            item.Damage = SanitizeNonNegative(e.EffectiveDamage);
            item.IsSelfDamage = e.IsSelfDamage;
            item.IsFatal = false;
            item.HpAfter = SanitizeNonNegative(e.VictimHpAfter);
            buffer.Add(item);
        }

        private static StepAttribution[] AcquireAttrScratch(int count)
        {
            if (_attrScratch == null || _attrScratch.Length < count)
            {
                _attrScratch = new StepAttribution[Math.Max(16, count)];
            }
            return _attrScratch;
        }

        private static bool IsGameClockPaused()
        {
            try
            {
                GameManager gm = GameManager.softInstance;
                if (gm != null && gm.isGameTimePaused) return true;
            }
            catch { }
            try
            {
                ZoneManager zm = NetworkedManagerBase<ZoneManager>.softInstance;
                if (zm != null && zm.isInAnyTransition) return true;
            }
            catch { }
            return false;
        }

        private ScopeLedger GetScope(string scope)
        {
            if (scope == ScopeKeys.Map) return _map;
            if (scope == ScopeKeys.Room) return _room;
            return _run;
        }

        private void FireScopeReset()
        {
            if (ScopeReset != null) ScopeReset();
        }

        private static float SafeTime()
        {
            try { return ReadUnityTime(); } catch { return 0f; }
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static float ReadUnityTime()
        {
            return Time.time;
        }

        private static bool ShouldIncludeOutgoing(TelemetryDamageEvent e, ModConfig cfg)
        {
            if (e.IsNoTracking && !cfg.IncludeNoTrackingDamage) return false;
            if (e.IsFriendly && !cfg.IncludeFriendlyDamage) return false;
            if (e.IsEnvironment && !cfg.IncludeEnvironmentDamage) return false;
            if (e.IsProp && !cfg.IncludePropDamage) return false;
            return true;
        }
    }
}
