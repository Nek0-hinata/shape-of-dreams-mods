using System;
using System.Collections.Generic;
using System.Linq;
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
            for (int i = 0; i < _remoteTimeline.Length; i++) _remoteTimeline[i] = 0f;
            _clock.Reset(gameTime);
        }

        public void Tick(float gameTime, bool inCombat)
        {
            _clock.Tick(gameTime, inCombat);
        }

        public void RecordOutgoingDamage(TelemetryDamageEvent e, StepAttribution[] attributions, bool trackDelta)
        {
            DamageSourceRow row;
            if (!_damage.TryGetValue(e.Source.RowKey, out row))
            {
                row = new DamageSourceRow();
                _damage[e.Source.RowKey] = row;
            }
            row.Add(e);

            CausalSlotRow slotRow;
            if (!_slots.TryGetValue(e.Source.RootRowKey, out slotRow))
            {
                slotRow = new CausalSlotRow();
                _slots[e.Source.RootRowKey] = slotRow;
            }
            slotRow.AddDamage(e);

            if (trackDelta)
            {
                DamageSourceRow dRow;
                if (!PendingDelta.Damage.TryGetValue(e.Source.RowKey, out dRow))
                {
                    dRow = new DamageSourceRow();
                    PendingDelta.Damage[e.Source.RowKey] = dRow;
                }
                dRow.Add(e);

                CausalSlotRow dSlot;
                if (!PendingDelta.Slots.TryGetValue(e.Source.RootRowKey, out dSlot))
                {
                    dSlot = new CausalSlotRow();
                    PendingDelta.Slots[e.Source.RootRowKey] = dSlot;
                }
                dSlot.AddDamage(e);
            }

            _summary.Attempts++;
            if (e.EffectiveDamage > 0f)
            {
                _summary.Hits++;
                _clock.RecordDamageAt(e.GameTime, e.EffectiveDamage);
            }
            if (e.VictimIsBoss)
            {
                _summary.BossDamage += e.EffectiveDamage;
                if (!string.IsNullOrEmpty(e.VictimName)) LastBossName = e.VictimName;
            }
            if (e.IsCrit) _summary.Crits++;
            _summary.EffectiveDamage += e.EffectiveDamage;
            _summary.HealthDamage += e.HealthDamage;
            _summary.ShieldDamage += e.ShieldDamage;
            _summary.OverkillDamage += e.OverkillDamage;
            _summary.AttemptedDamage += e.PreDefenseDamage;
            _summary.ArmorPrevented += e.ArmorPrevented;
            _summary.ImmunityPrevented += e.ImmunityPrevented;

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
            _summary.DamageTaken += e.EffectiveDamage;
            _summary.ShieldAbsorbed += e.ShieldDamage;

            string key = e.VictimPlayerKey + "\u001f__taken";
            SupportRow row = GetOrCreateSupport(_support, key, e.VictimPlayerKey, e.VictimPlayerName, string.Empty, 0, string.Empty, true, "Taken", "Taken");
            row.DamageTaken += e.EffectiveDamage;
            row.ShieldAbsorbed += e.ShieldDamage;
            row.ArmorPrevented += e.ArmorPrevented;
            row.ImmunityPrevented += e.ImmunityPrevented;
            row.DamageTakenHits++;

            if (trackDelta)
            {
                SupportRow dRow = GetOrCreateSupport(PendingDelta.Support, key, e.VictimPlayerKey, e.VictimPlayerName, string.Empty, 0, string.Empty, true, "Taken", "Taken");
                dRow.DamageTaken += e.EffectiveDamage;
                dRow.ShieldAbsorbed += e.ShieldDamage;
                dRow.ArmorPrevented += e.ArmorPrevented;
                dRow.ImmunityPrevented += e.ImmunityPrevented;
                dRow.DamageTakenHits++;
                PendingDelta.HasChanges = true;
            }
        }

        public void RecordHeal(TelemetryHealEvent e, bool trackDelta)
        {
            _summary.EffectiveHealing += e.EffectiveAmount;
            _summary.Overhealing += e.OverhealAmount;
            if (e.IsSelfHeal) _summary.SelfHealing += e.EffectiveAmount;
            else if (e.HealerIsPlayer && e.TargetIsPlayer) _summary.AllyHealing += e.EffectiveAmount;

            string pk = e.HealerIsPlayer ? e.Source.PlayerKey : e.TargetPlayerKey;
            string pn = e.HealerIsPlayer ? e.Source.PlayerName : e.TargetPlayerName;
            string sName = e.Source.DisplayName(false, false);
            string key = pk + "\u001f" + e.Source.SkillKey + "\u001f" + e.Source.SecondaryKey;

            SupportRow row = GetOrCreateSupport(_support, key, pk, pn, e.Source.SkillKey, e.Source.SkillConfigIndex, e.Source.SecondaryKey, false, sName, e.Source.TechnicalName);
            row.EffectiveHeal += e.EffectiveAmount;
            row.Overheal += e.OverhealAmount;
            if (e.IsSelfHeal) row.SelfHeal += e.EffectiveAmount;
            else if (e.HealerIsPlayer && e.TargetIsPlayer) row.AllyHeal += e.EffectiveAmount;
            row.HealCount++;
            if (e.IsCrit) row.Crits++;

            if (trackDelta)
            {
                SupportRow dRow = GetOrCreateSupport(PendingDelta.Support, key, pk, pn, e.Source.SkillKey, e.Source.SkillConfigIndex, e.Source.SecondaryKey, false, sName, e.Source.TechnicalName);
                dRow.EffectiveHeal += e.EffectiveAmount;
                dRow.Overheal += e.OverhealAmount;
                if (e.IsSelfHeal) dRow.SelfHeal += e.EffectiveAmount;
                else if (e.HealerIsPlayer && e.TargetIsPlayer) dRow.AllyHeal += e.EffectiveAmount;
                dRow.HealCount++;
                if (e.IsCrit) dRow.Crits++;
                PendingDelta.HasChanges = true;
            }

            if (e.HealerIsPlayer)
            {
                CausalSlotRow sRow;
                if (!_slots.TryGetValue(e.Source.RootRowKey, out sRow))
                {
                    sRow = new CausalSlotRow();
                    _slots[e.Source.RootRowKey] = sRow;
                }
                sRow.AddHeal(e);

                if (trackDelta)
                {
                    CausalSlotRow dSlot;
                    if (!PendingDelta.Slots.TryGetValue(e.Source.RootRowKey, out dSlot))
                    {
                        dSlot = new CausalSlotRow();
                        PendingDelta.Slots[e.Source.RootRowKey] = dSlot;
                    }
                    dSlot.AddHeal(e);
                }
            }
        }

        public void RecordShield(TelemetryShieldEvent e, bool trackDelta)
        {
            _summary.ShieldGranted += e.GrantedAmount;

            string pk = e.CasterIsPlayer ? e.Source.PlayerKey : e.TargetPlayerKey;
            string pn = e.CasterIsPlayer ? e.Source.PlayerName : e.TargetPlayerName;
            string sName = e.Source.DisplayName(false, false);
            string key = pk + "\u001f" + e.Source.SkillKey + "\u001f" + e.Source.SecondaryKey;

            SupportRow row = GetOrCreateSupport(_support, key, pk, pn, e.Source.SkillKey, e.Source.SkillConfigIndex, e.Source.SecondaryKey, false, sName, e.Source.TechnicalName);
            row.ShieldGranted += e.GrantedAmount;
            row.ShieldCount++;

            if (trackDelta)
            {
                SupportRow dRow = GetOrCreateSupport(PendingDelta.Support, key, pk, pn, e.Source.SkillKey, e.Source.SkillConfigIndex, e.Source.SecondaryKey, false, sName, e.Source.TechnicalName);
                dRow.ShieldGranted += e.GrantedAmount;
                dRow.ShieldCount++;
                PendingDelta.HasChanges = true;
            }

            if (e.CasterIsPlayer)
            {
                CausalSlotRow sRow;
                if (!_slots.TryGetValue(e.Source.RootRowKey, out sRow))
                {
                    sRow = new CausalSlotRow();
                    _slots[e.Source.RootRowKey] = sRow;
                }
                sRow.AddShield(e);

                if (trackDelta)
                {
                    CausalSlotRow dSlot;
                    if (!PendingDelta.Slots.TryGetValue(e.Source.RootRowKey, out dSlot))
                    {
                        dSlot = new CausalSlotRow();
                        PendingDelta.Slots[e.Source.RootRowKey] = dSlot;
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
                s.ScopeSeconds = _clock.ScopeSeconds;
                s.WindowDps = _clock.GetWindowDps(gameTime, 5);
            }
            return s;
        }

        public List<DamageSourceRow> GetDamageRows(int maxRows)
        {
            return _damage.Values
                .OrderByDescending(r => r.EffectiveDamage)
                .ThenBy(r => r.SkillName)
                .Take(Math.Max(1, maxRows))
                .ToList();
        }

        public List<CausalSlotRow> GetSlotRows(int maxRows)
        {
            return _slots.Values
                .OrderByDescending(r => r.TotalDamage)
                .ThenByDescending(r => r.EffectiveHealing + r.ShieldGranted)
                .Take(Math.Max(1, maxRows))
                .ToList();
        }

        public List<ModifierAttributionRow> GetModifierRows(int maxRows, bool sortByShapley)
        {
            return _modifiers.Values
                .OrderByDescending(r => Math.Abs(sortByShapley ? r.ShapleyDelta : r.CounterfactualDelta))
                .Take(Math.Max(1, maxRows))
                .ToList();
        }

        public List<ModifierAttributionRow> GetModifiersForSkill(string playerKey, string skillKey, int maxRows, bool sortByShapley)
        {
            return _modifiers.Values
                .Where(r => string.Equals(r.PlayerKey, playerKey, StringComparison.Ordinal)
                    && string.Equals(r.SkillKey, skillKey, StringComparison.Ordinal))
                .OrderByDescending(r => Math.Abs(sortByShapley ? r.ShapleyDelta : r.CounterfactualDelta))
                .Take(Math.Max(1, maxRows))
                .ToList();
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
            return _support.Values
                .OrderByDescending(r => r.TotalValue)
                .Take(Math.Max(1, maxRows))
                .ToList();
        }

        public ScopeSnapshot CreateSnapshot(float gameTime, bool isRemote)
        {
            ScopeSnapshot snap = new ScopeSnapshot();
            snap.Summary = GetSummary(gameTime, isRemote);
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
            CopyRemoteTimeline(snap.TimelineBuckets);
            if (snap.Summary != null)
            {
                string scope = _summary.Scope;
                _summary.CopyFrom(snap.Summary);
                _summary.Scope = scope;
                _clock.Restore(gameTime, snap.Summary.ActiveCombatSeconds, snap.Summary.ScopeSeconds);
            }
            else
            {
                _clock.Reset(gameTime);
            }
        }

        public void ApplyDelta(ScopeSnapshot delta)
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
            CopyRemoteTimeline(delta.TimelineBuckets);
            if (delta.Summary != null)
            {
                string scope = _summary.Scope;
                _summary.CopyFrom(delta.Summary);
                _summary.Scope = scope;
            }
        }

        private void CopyRemoteTimeline(float[] buckets)
        {
            if (buckets == null || buckets.Length == 0) return;
            int n = Math.Min(buckets.Length, _remoteTimeline.Length);
            int srcOff = buckets.Length - n;
            for (int i = 0; i < _remoteTimeline.Length; i++) _remoteTimeline[i] = 0f;
            int dstOff = _remoteTimeline.Length - n;
            for (int i = 0; i < n; i++) _remoteTimeline[dstOff + i] = buckets[srcOff + i];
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
            r.SourceName = sourceName;
            r.TechnicalName = technicalName;
            return r;
        }
    }

    public sealed class CombatLedger
    {
        private const int MaxEncounters = 20;

        private readonly Func<ModConfig> _config;
        private readonly ScopeLedger _run = new ScopeLedger(ScopeKeys.Run);
        private readonly ScopeLedger _map = new ScopeLedger(ScopeKeys.Map);
        private readonly ScopeLedger _room = new ScopeLedger(ScopeKeys.Room);
        private readonly List<EncounterRecord> _encounters = new List<EncounterRecord>();
        private int _nextEncounterId = 1;

        public readonly LoadoutEpochTracker Epochs = new LoadoutEpochTracker();
        public bool TrackPendingDeltas { get; set; }
        public bool UsesRemoteData { get; private set; }
        public long Revision { get; private set; }
        public event Action ScopeReset;

        internal CombatLedger(Func<ModConfig> config)
        {
            _config = config;
        }

        public void Tick(float gameTime, bool anyHeroInCombat)
        {
            if (!UsesRemoteData)
            {
                _run.Tick(gameTime, anyHeroInCombat);
                _map.Tick(gameTime, anyHeroInCombat);
                _room.Tick(gameTime, anyHeroInCombat);
            }
            Epochs.Update(gameTime);
        }

        public void NotifyLoadoutChanged(Hero hero)
        {
            Epochs.NotifyHeroLoadoutChanged(hero, SafeTime());
        }

        public void RecordDamage(TelemetryDamageEvent e)
        {
            ModConfig cfg = _config();
            if (cfg == null || !cfg.EnableCombatInsight || e == null || e.Source == null) return;

            bool delta = TrackPendingDeltas;
            bool changed = false;
            if (e.VictimIsPlayer && (e.EffectiveDamage > 0f || e.ArmorPrevented > 0f || e.ImmunityPrevented > 0f))
            {
                _run.RecordDamageTaken(e, delta);
                _map.RecordDamageTaken(e, delta);
                _room.RecordDamageTaken(e, delta);
                changed = true;
            }

            if (ShouldIncludeOutgoing(e, cfg) && (e.EffectiveDamage > 0f || e.ImmunityPrevented > 0f))
            {
                StepAttribution[] attrs = null;
                if (e.Steps != null && e.Steps.Count > 0)
                {
                    attrs = new StepAttribution[e.Steps.Count];
                    AttributionMath.Compute(e.EntryOriginalAmount, e.PreDefenseDamage, e.EffectiveDamage, e.Steps, attrs);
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

        public void RecordHeal(TelemetryHealEvent e)
        {
            ModConfig cfg = _config();
            if (cfg == null || !cfg.EnableCombatInsight || e == null || e.Source == null) return;
            if (!e.HealerIsPlayer && !e.TargetIsPlayer) return;
            if (e.EffectiveAmount <= 0f && e.OverhealAmount <= 0f) return;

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
            if (e.GrantedAmount <= 0f && e.DiscardedAmount <= 0f) return;

            bool delta = TrackPendingDeltas;
            _run.RecordShield(e, delta);
            _map.RecordShield(e, delta);
            _room.RecordShield(e, delta);
            Epochs.RecordShield(e);
            UsesRemoteData = false;
            Revision++;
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
            if (records == null) return;
            for (int i = 0; i < records.Count && _encounters.Count < MaxEncounters; i++)
            {
                EncounterRecord r = records[i];
                if (r == null || r.Snapshot == null) continue;
                _encounters.Add(r);
                if (r.Id >= _nextEncounterId) _nextEncounterId = r.Id + 1;
            }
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
            for (int i = 0; i < deltas.Length; i++)
            {
                ScopeSnapshot d = deltas[i];
                if (d == null || d.Summary == null || !ScopeKeys.IsValid(d.Summary.Scope)) continue;
                GetScope(d.Summary.Scope).ApplyDelta(d);
            }
            UsesRemoteData = true;
            Revision++;
        }

        public void ClearRemoteData()
        {
            if (!UsesRemoteData) return;
            float now = SafeTime();
            _run.Reset(now);
            _map.Reset(now);
            _room.Reset(now);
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
            _nextEncounterId = 1;
            Epochs.ResetAll();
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
            Revision++;
            FireScopeReset();
        }

        public void ResetRoom()
        {
            ArchiveRoomEncounter();
            _room.Reset(SafeTime());
            Revision++;
            FireScopeReset();
        }

        public void ArchiveRoomEncounter()
        {
            if (UsesRemoteData) return;
            ScopeSummary sum = _room.GetSummary(SafeTime(), false);
            if (sum.EffectiveDamage <= 1f) return;

            int zIdx = 0;
            int rIdx = 0;
            try
            {
                ZoneManager zm = NetworkedManagerBase<ZoneManager>.softInstance;
                if (zm != null)
                {
                    zIdx = zm.currentZoneIndex + 1;
                    rIdx = zm.currentRoomIndex + 1;
                }
            }
            catch
            {
            }

            EncounterRecord rec = new EncounterRecord();
            rec.Id = _nextEncounterId++;
            rec.ZoneIndex = zIdx;
            rec.RoomIndex = rIdx;
            rec.HasBoss = sum.BossDamage > 0.01f;
            rec.BossName = _room.LastBossName ?? string.Empty;
            rec.Label = rec.HasBoss && !string.IsNullOrEmpty(rec.BossName)
                ? rec.BossName
                : string.Format("{0}-{1}", Math.Max(1, zIdx), Math.Max(1, rIdx));
            rec.ActiveCombatSeconds = sum.ActiveCombatSeconds;
            rec.TotalDamage = sum.EffectiveDamage;
            rec.BossDamage = sum.BossDamage;
            rec.ActiveDps = sum.ActiveDps;
            rec.Snapshot = _room.CreateSnapshot(SafeTime(), false);

            _encounters.Insert(0, rec);
            while (_encounters.Count > MaxEncounters) _encounters.RemoveAt(_encounters.Count - 1);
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
            try { return Time.time; } catch { return 0f; }
        }

        private static bool ShouldIncludeOutgoing(TelemetryDamageEvent e, ModConfig cfg)
        {
            if (e.IsNoTracking && !cfg.IncludeNoTrackingDamage) return false;
            if (e.IsFriendly && !cfg.IncludeFriendlyDamage) return false;
            if (e.IsEnvironment && !cfg.IncludeEnvironmentDamage) return false;
            if (e.IsProp && !cfg.IncludePropDamage) return e.IsTrainingTarget && cfg.IncludeTrainingTargets;
            if (e.IsTrainingTarget && !cfg.IncludeTrainingTargets) return false;
            return true;
        }
    }
}
