using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace ShapeOfDreamsSkillControl
{
    public sealed class CombatSyncRequest
    {
        public int protocol = 6;
        public byte kind; // 1 = FullSnapshot, 2 = PlayerEpoch
        public long lastSequence;
    }

    public sealed class CombatSyncPacket
    {
        public int protocol = 6;
        public byte kind; // 1 = Snapshot, 2 = Delta, 3 = Epoch
        public long sequence;
        public string data;
    }

    public static class CombatSyncProtocol
    {
        public const int ProtocolVersion = 6;
        public const byte ReqFullSnapshot = 1;
        public const byte ReqPlayerEpoch = 2;
        public const byte PacketSnapshot = 1;
        public const byte PacketDelta = 2;
        public const byte PacketEpoch = 3;

        public static string EncodeScopes(ScopeSnapshot[] scopes)
        {
            using (MemoryStream raw = new MemoryStream())
            {
                using (BinaryWriter w = new BinaryWriter(raw, Encoding.UTF8, true))
                {
                    int n = scopes == null ? 0 : scopes.Length;
                    w.Write((byte)n);
                    for (int i = 0; i < n; i++) WriteScope(w, scopes[i]);
                }
                return CompressToBase64(raw.ToArray());
            }
        }

        public static ScopeSnapshot[] DecodeScopes(string base64)
        {
            byte[] data = DecompressFromBase64(base64);
            using (MemoryStream ms = new MemoryStream(data))
            using (BinaryReader r = new BinaryReader(ms, Encoding.UTF8))
            {
                int n = r.ReadByte();
                ScopeSnapshot[] result = new ScopeSnapshot[n];
                for (int i = 0; i < n; i++) result[i] = ReadScope(r);
                return result;
            }
        }

        public static string EncodeEpoch(PlayerEpochSnapshot epoch)
        {
            using (MemoryStream raw = new MemoryStream())
            {
                using (BinaryWriter w = new BinaryWriter(raw, Encoding.UTF8, true))
                {
                    WriteStr(w, epoch.PlayerKey);
                    WriteStr(w, epoch.Fingerprint);
                    w.Write(epoch.EpochVersion);
                    w.Write(epoch.ActiveCombatSeconds);
                    w.Write(epoch.TotalBuildDamage);
                    w.Write(epoch.TotalBuildPostArmorDamage);
                    w.Write(epoch.TotalBuildHealing);
                    w.Write(epoch.TotalBuildShield);
                    w.Write(epoch.MaxHealthBeforeOverride);

                    w.Write(epoch.Slots.Count);
                    foreach (KeyValuePair<int, SlotEpochStats> kv in epoch.Slots)
                    {
                        SlotEpochStats s = kv.Value;
                        w.Write(s.Slot);
                        WriteStr(w, s.SkillKey);
                        w.Write(s.SkillLevel);
                        w.Write(s.DirectDamage);
                        w.Write(s.RatioChainDamage);
                        w.Write(s.IndependentProcDamage);
                        w.Write(s.PostArmorDirect);
                        w.Write(s.PostArmorRatioChain);
                        w.Write(s.PostArmorIndependent);
                        w.Write(s.PreDefenseDirect);
                        w.Write(s.EffectiveHealing);
                        w.Write(s.Overhealing);
                        w.Write(s.ShieldGranted);
                        w.Write(s.DirectHits);
                        w.Write(s.TotalHits);
                        w.Write(s.Crits);
                        w.Write(s.ScalingSamples);
                        w.Write(s.SumBaseW);
                        w.Write(s.SumLvlW);
                        w.Write(s.SumAdW);
                        w.Write(s.SumApW);
                        w.Write(s.SumArmorW);
                        w.Write(s.SumAddedHpW);
                        w.Write(s.SumCritPctW);
                        w.Write(s.SumBaseWL);
                        w.Write(s.SumLvlWL);
                        w.Write(s.SumAdWL);
                        w.Write(s.SumApWL);
                        w.Write(s.SumArmorWL);
                        w.Write(s.SumAddedHpWL);
                        w.Write(s.SumCritPctWL);
                    }

                    w.Write(epoch.Gems.Count);
                    foreach (KeyValuePair<string, GemEpochStats> kv in epoch.Gems)
                    {
                        GemEpochStats g = kv.Value;
                        WriteStr(w, g.GemKey);
                        WriteStr(w, g.GemTypeName);
                        w.Write(g.Slot);
                        w.Write(g.GemInstanceId);
                        w.Write(g.DirectProcDamage);
                        w.Write(g.DirectProcChainDamage);
                        w.Write(g.PostArmorDirectProcDamage);
                        w.Write(g.PostArmorDirectProcChainDamage);
                        w.Write(g.AffectedHitDamage);
                        w.Write(g.PostArmorAffectedHitDamage);
                        w.Write(g.AffectedHits);
                        w.Write(g.LogMultiplierSum);
                        w.Write(g.EffectiveHealing);
                        w.Write(g.Overhealing);
                        w.Write(g.ShieldGranted);
                        w.Write(g.ProcHits);
                    }

                    w.Write(epoch.ServerCooldownFactors.Count);
                    foreach (KeyValuePair<string, float> kv in epoch.ServerCooldownFactors)
                    {
                        WriteStr(w, kv.Key);
                        w.Write(kv.Value);
                    }

                    w.Write(epoch.ServerRuntimeValues.Count);
                    foreach (KeyValuePair<string, float> kv in epoch.ServerRuntimeValues)
                    {
                        WriteStr(w, kv.Key);
                        w.Write(kv.Value);
                    }

                    w.Write(epoch.SlotCanReceiveCdr.Count);
                    foreach (KeyValuePair<int, bool> kv in epoch.SlotCanReceiveCdr)
                    {
                        w.Write(kv.Key);
                        w.Write(kv.Value);
                    }
                }
                return CompressToBase64(raw.ToArray());
            }
        }

        public static PlayerEpochSnapshot DecodeEpoch(string base64)
        {
            byte[] data = DecompressFromBase64(base64);
            using (MemoryStream ms = new MemoryStream(data))
            using (BinaryReader r = new BinaryReader(ms, Encoding.UTF8))
            {
                PlayerEpochSnapshot e = new PlayerEpochSnapshot();
                e.PlayerKey = ReadStr(r);
                e.Fingerprint = ReadStr(r);
                e.EpochVersion = r.ReadInt32();
                e.ActiveCombatSeconds = r.ReadSingle();
                e.TotalBuildDamage = r.ReadSingle();
                e.TotalBuildPostArmorDamage = r.ReadSingle();
                e.TotalBuildHealing = r.ReadSingle();
                e.TotalBuildShield = r.ReadSingle();
                e.MaxHealthBeforeOverride = r.ReadSingle();

                int slotCount = r.ReadInt32();
                for (int i = 0; i < slotCount; i++)
                {
                    SlotEpochStats s = new SlotEpochStats();
                    s.Slot = r.ReadInt32();
                    s.SkillKey = ReadStr(r);
                    s.SkillLevel = r.ReadInt32();
                    s.DirectDamage = r.ReadSingle();
                    s.RatioChainDamage = r.ReadSingle();
                    s.IndependentProcDamage = r.ReadSingle();
                    s.PostArmorDirect = r.ReadSingle();
                    s.PostArmorRatioChain = r.ReadSingle();
                    s.PostArmorIndependent = r.ReadSingle();
                    s.PreDefenseDirect = r.ReadSingle();
                    s.EffectiveHealing = r.ReadSingle();
                    s.Overhealing = r.ReadSingle();
                    s.ShieldGranted = r.ReadSingle();
                    s.DirectHits = r.ReadInt32();
                    s.TotalHits = r.ReadInt32();
                    s.Crits = r.ReadInt32();
                    s.ScalingSamples = r.ReadInt32();
                    s.SumBaseW = r.ReadDouble();
                    s.SumLvlW = r.ReadDouble();
                    s.SumAdW = r.ReadDouble();
                    s.SumApW = r.ReadDouble();
                    s.SumArmorW = r.ReadDouble();
                    s.SumAddedHpW = r.ReadDouble();
                    s.SumCritPctW = r.ReadDouble();
                    s.SumBaseWL = r.ReadDouble();
                    s.SumLvlWL = r.ReadDouble();
                    s.SumAdWL = r.ReadDouble();
                    s.SumApWL = r.ReadDouble();
                    s.SumArmorWL = r.ReadDouble();
                    s.SumAddedHpWL = r.ReadDouble();
                    s.SumCritPctWL = r.ReadDouble();
                    e.Slots[s.Slot] = s;
                }

                int gemCount = r.ReadInt32();
                for (int i = 0; i < gemCount; i++)
                {
                    GemEpochStats g = new GemEpochStats();
                    g.GemKey = ReadStr(r);
                    g.GemTypeName = ReadStr(r);
                    g.Slot = r.ReadInt32();
                    g.GemInstanceId = r.ReadInt32();
                    g.DirectProcDamage = r.ReadSingle();
                    g.DirectProcChainDamage = r.ReadSingle();
                    g.PostArmorDirectProcDamage = r.ReadSingle();
                    g.PostArmorDirectProcChainDamage = r.ReadSingle();
                    g.AffectedHitDamage = r.ReadSingle();
                    g.PostArmorAffectedHitDamage = r.ReadSingle();
                    g.AffectedHits = r.ReadInt32();
                    g.LogMultiplierSum = r.ReadDouble();
                    g.EffectiveHealing = r.ReadSingle();
                    g.Overhealing = r.ReadSingle();
                    g.ShieldGranted = r.ReadSingle();
                    g.ProcHits = r.ReadInt32();
                    e.Gems[g.GemKey] = g;
                }

                int cdCount = r.ReadInt32();
                for (int i = 0; i < cdCount; i++)
                {
                    string k = ReadStr(r);
                    e.ServerCooldownFactors[k] = r.ReadSingle();
                }

                int rtCount = r.ReadInt32();
                for (int i = 0; i < rtCount; i++)
                {
                    string k = ReadStr(r);
                    e.ServerRuntimeValues[k] = r.ReadSingle();
                }

                int cdrCount = r.ReadInt32();
                for (int i = 0; i < cdrCount; i++)
                {
                    int k = r.ReadInt32();
                    e.SlotCanReceiveCdr[k] = r.ReadBoolean();
                }
                return e;
            }
        }

        private static void WriteScope(BinaryWriter w, ScopeSnapshot s)
        {
            if (s == null)
            {
                w.Write(false);
                return;
            }
            w.Write(true);
            ScopeSummary sum = s.Summary ?? new ScopeSummary();
            w.Write(ScopeKeys.ToCode(sum.Scope));
            w.Write(sum.EffectiveDamage);
            w.Write(sum.BossDamage);
            w.Write(sum.HealthDamage);
            w.Write(sum.ShieldDamage);
            w.Write(sum.OverkillDamage);
            w.Write(sum.AttemptedDamage);
            w.Write(sum.ArmorPrevented);
            w.Write(sum.ImmunityPrevented);
            w.Write(sum.EffectiveHealing);
            w.Write(sum.Overhealing);
            w.Write(sum.SelfHealing);
            w.Write(sum.AllyHealing);
            w.Write(sum.ShieldGranted);
            w.Write(sum.ShieldAbsorbed);
            w.Write(sum.DamageTaken);
            w.Write(sum.Attempts);
            w.Write(sum.Hits);
            w.Write(sum.Crits);
            w.Write(sum.ActiveCombatSeconds);
            w.Write(sum.ScopeSeconds);
            w.Write(sum.WindowDps);

            int tn = s.TimelineBuckets == null ? 0 : Math.Min(30, s.TimelineBuckets.Length);
            w.Write((byte)tn);
            for (int i = 0; i < tn; i++) w.Write(s.TimelineBuckets[i]);

            int dn = s.Damage == null ? 0 : s.Damage.Count;
            w.Write(dn);
            for (int i = 0; i < dn; i++) WriteDamageRow(w, s.Damage[i]);

            int sn = s.Slots == null ? 0 : s.Slots.Count;
            w.Write(sn);
            for (int i = 0; i < sn; i++) WriteSlotRow(w, s.Slots[i]);

            int mn = s.Modifiers == null ? 0 : s.Modifiers.Count;
            w.Write(mn);
            for (int i = 0; i < mn; i++) WriteModifierRow(w, s.Modifiers[i]);

            int pn = s.Support == null ? 0 : s.Support.Count;
            w.Write(pn);
            for (int i = 0; i < pn; i++) WriteSupportRow(w, s.Support[i]);
        }

        private static ScopeSnapshot ReadScope(BinaryReader r)
        {
            if (!r.ReadBoolean()) return null;
            ScopeSnapshot s = new ScopeSnapshot();
            ScopeSummary sum = new ScopeSummary();
            sum.Scope = ScopeKeys.FromCode(r.ReadByte());
            sum.EffectiveDamage = r.ReadSingle();
            sum.BossDamage = r.ReadSingle();
            sum.HealthDamage = r.ReadSingle();
            sum.ShieldDamage = r.ReadSingle();
            sum.OverkillDamage = r.ReadSingle();
            sum.AttemptedDamage = r.ReadSingle();
            sum.ArmorPrevented = r.ReadSingle();
            sum.ImmunityPrevented = r.ReadSingle();
            sum.EffectiveHealing = r.ReadSingle();
            sum.Overhealing = r.ReadSingle();
            sum.SelfHealing = r.ReadSingle();
            sum.AllyHealing = r.ReadSingle();
            sum.ShieldGranted = r.ReadSingle();
            sum.ShieldAbsorbed = r.ReadSingle();
            sum.DamageTaken = r.ReadSingle();
            sum.Attempts = r.ReadInt32();
            sum.Hits = r.ReadInt32();
            sum.Crits = r.ReadInt32();
            sum.ActiveCombatSeconds = r.ReadSingle();
            sum.ScopeSeconds = r.ReadSingle();
            sum.WindowDps = r.ReadSingle();
            s.Summary = sum;

            int tn = r.ReadByte();
            if (tn > 0)
            {
                s.TimelineBuckets = new float[tn];
                for (int i = 0; i < tn; i++) s.TimelineBuckets[i] = r.ReadSingle();
            }

            int dn = r.ReadInt32();
            for (int i = 0; i < dn; i++) s.Damage.Add(ReadDamageRow(r));

            int sn = r.ReadInt32();
            for (int i = 0; i < sn; i++) s.Slots.Add(ReadSlotRow(r));

            int mn = r.ReadInt32();
            for (int i = 0; i < mn; i++) s.Modifiers.Add(ReadModifierRow(r));

            int pn = r.ReadInt32();
            for (int i = 0; i < pn; i++) s.Support.Add(ReadSupportRow(r));
            return s;
        }

        private static void WriteDamageRow(BinaryWriter w, DamageSourceRow d)
        {
            WriteStr(w, d.Key);
            WriteStr(w, d.PlayerKey);
            WriteStr(w, d.PlayerName);
            WriteStr(w, d.SkillKey);
            WriteStr(w, d.SkillName);
            WriteStr(w, d.SecondaryKey);
            WriteStr(w, d.SecondaryName);
            WriteStr(w, d.TechnicalName);
            w.Write(d.SkillLevel);
            w.Write(d.SkillConfigIndex);
            w.Write(d.SkillSlot);
            w.Write(d.GemQuality);
            w.Write(d.EffectiveDamage);
            w.Write(d.HealthDamage);
            w.Write(d.ShieldDamage);
            w.Write(d.OverkillDamage);
            w.Write(d.AttemptedDamage);
            w.Write(d.ArmorPrevented);
            w.Write(d.ImmunityPrevented);
            w.Write(d.PhysicalDamage);
            w.Write(d.MagicDamage);
            w.Write(d.PureDamage);
            w.Write(d.OtherDamage);
            w.Write(d.FireDamage);
            w.Write(d.ColdDamage);
            w.Write(d.LightDamage);
            w.Write(d.DarkDamage);
            w.Write(d.FormulaBase);
            w.Write(d.FormulaLevel);
            w.Write(d.FormulaAd);
            w.Write(d.FormulaAp);
            w.Write(d.FormulaArmor);
            w.Write(d.FormulaBonusHp);
            w.Write(d.FormulaCrit);
            w.Write(d.FormulaResidual);
            w.Write(d.FormulaTotal);
            w.Write(d.FormulaPreviousLevelTotal);
            w.Write(d.DirectLevelGain);
            w.Write(d.FormulaSamples);
            w.Write(d.FormulaMinLevel);
            w.Write(d.FormulaMaxLevel);
            w.Write(d.Attempts);
            w.Write(d.Hits);
            w.Write(d.Crits);
            w.Write(d.DotHits);
            w.Write(d.AoeHits);
            w.Write(d.ImmuneHits);
            w.Write(d.MaxHit);
            w.Write(d.LastHit);
        }

        private static DamageSourceRow ReadDamageRow(BinaryReader r)
        {
            DamageSourceRow d = new DamageSourceRow();
            d.Key = ReadStr(r);
            d.PlayerKey = ReadStr(r);
            d.PlayerName = ReadStr(r);
            d.SkillKey = ReadStr(r);
            d.SkillName = ReadStr(r);
            d.SecondaryKey = ReadStr(r);
            d.SecondaryName = ReadStr(r);
            d.TechnicalName = ReadStr(r);
            d.SkillLevel = r.ReadInt32();
            d.SkillConfigIndex = r.ReadInt32();
            d.SkillSlot = r.ReadInt32();
            d.GemQuality = r.ReadInt32();
            d.EffectiveDamage = r.ReadSingle();
            d.HealthDamage = r.ReadSingle();
            d.ShieldDamage = r.ReadSingle();
            d.OverkillDamage = r.ReadSingle();
            d.AttemptedDamage = r.ReadSingle();
            d.ArmorPrevented = r.ReadSingle();
            d.ImmunityPrevented = r.ReadSingle();
            d.PhysicalDamage = r.ReadSingle();
            d.MagicDamage = r.ReadSingle();
            d.PureDamage = r.ReadSingle();
            d.OtherDamage = r.ReadSingle();
            d.FireDamage = r.ReadSingle();
            d.ColdDamage = r.ReadSingle();
            d.LightDamage = r.ReadSingle();
            d.DarkDamage = r.ReadSingle();
            d.FormulaBase = r.ReadSingle();
            d.FormulaLevel = r.ReadSingle();
            d.FormulaAd = r.ReadSingle();
            d.FormulaAp = r.ReadSingle();
            d.FormulaArmor = r.ReadSingle();
            d.FormulaBonusHp = r.ReadSingle();
            d.FormulaCrit = r.ReadSingle();
            d.FormulaResidual = r.ReadSingle();
            d.FormulaTotal = r.ReadSingle();
            d.FormulaPreviousLevelTotal = r.ReadSingle();
            d.DirectLevelGain = r.ReadSingle();
            d.FormulaSamples = r.ReadInt32();
            d.FormulaMinLevel = r.ReadInt32();
            d.FormulaMaxLevel = r.ReadInt32();
            d.Attempts = r.ReadInt32();
            d.Hits = r.ReadInt32();
            d.Crits = r.ReadInt32();
            d.DotHits = r.ReadInt32();
            d.AoeHits = r.ReadInt32();
            d.ImmuneHits = r.ReadInt32();
            d.MaxHit = r.ReadSingle();
            d.LastHit = r.ReadSingle();
            return d;
        }

        private static void WriteSlotRow(BinaryWriter w, CausalSlotRow s)
        {
            WriteStr(w, s.Key);
            WriteStr(w, s.PlayerKey);
            WriteStr(w, s.PlayerName);
            WriteStr(w, s.RootSkillKey);
            WriteStr(w, s.RootSkillName);
            w.Write(s.RootSkillConfigIndex);
            w.Write(s.RootSkillSlot);
            w.Write(s.DirectDamage);
            w.Write(s.RatioChainDamage);
            w.Write(s.IndependentProcDamage);
            w.Write(s.EffectiveHealing);
            w.Write(s.ShieldGranted);
            w.Write(s.Hits);
            w.Write(s.DirectHits);
            w.Write(s.Crits);
            w.Write(s.PhysicalDamage);
            w.Write(s.MagicDamage);
            w.Write(s.PureDamage);
            w.Write(s.OtherDamage);
        }

        private static CausalSlotRow ReadSlotRow(BinaryReader r)
        {
            CausalSlotRow s = new CausalSlotRow();
            s.Key = ReadStr(r);
            s.PlayerKey = ReadStr(r);
            s.PlayerName = ReadStr(r);
            s.RootSkillKey = ReadStr(r);
            s.RootSkillName = ReadStr(r);
            s.RootSkillConfigIndex = r.ReadInt32();
            s.RootSkillSlot = r.ReadInt32();
            s.DirectDamage = r.ReadSingle();
            s.RatioChainDamage = r.ReadSingle();
            s.IndependentProcDamage = r.ReadSingle();
            s.EffectiveHealing = r.ReadSingle();
            s.ShieldGranted = r.ReadSingle();
            s.Hits = r.ReadInt32();
            s.DirectHits = r.ReadInt32();
            s.Crits = r.ReadInt32();
            s.PhysicalDamage = r.ReadSingle();
            s.MagicDamage = r.ReadSingle();
            s.PureDamage = r.ReadSingle();
            s.OtherDamage = r.ReadSingle();
            return s;
        }

        private static void WriteModifierRow(BinaryWriter w, ModifierAttributionRow m)
        {
            WriteStr(w, m.Key);
            WriteStr(w, m.PlayerKey);
            WriteStr(w, m.PlayerName);
            WriteStr(w, m.SkillKey);
            WriteStr(w, m.SkillName);
            WriteStr(w, m.SourceKey);
            WriteStr(w, m.SourceName);
            WriteStr(w, m.TechnicalName);
            WriteStr(w, m.Stage);
            w.Write(m.Count);
            w.Write(m.CounterfactualDelta);
            w.Write(m.ShapleyDelta);
            w.Write(m.PositiveShapley);
            w.Write(m.NegativeShapley);
            w.Write(m.LogMultiplierSum);
            w.Write(m.LastMultiplier);
            w.Write(m.GemInstanceId);
        }

        private static ModifierAttributionRow ReadModifierRow(BinaryReader r)
        {
            ModifierAttributionRow m = new ModifierAttributionRow();
            m.Key = ReadStr(r);
            m.PlayerKey = ReadStr(r);
            m.PlayerName = ReadStr(r);
            m.SkillKey = ReadStr(r);
            m.SkillName = ReadStr(r);
            m.SourceKey = ReadStr(r);
            m.SourceName = ReadStr(r);
            m.TechnicalName = ReadStr(r);
            m.Stage = ReadStr(r);
            m.Count = r.ReadInt32();
            m.CounterfactualDelta = r.ReadSingle();
            m.ShapleyDelta = r.ReadSingle();
            m.PositiveShapley = r.ReadSingle();
            m.NegativeShapley = r.ReadSingle();
            m.LogMultiplierSum = r.ReadDouble();
            m.LastMultiplier = r.ReadSingle();
            m.GemInstanceId = r.ReadInt32();
            return m;
        }

        private static void WriteSupportRow(BinaryWriter w, SupportRow p)
        {
            WriteStr(w, p.Key);
            WriteStr(w, p.PlayerKey);
            WriteStr(w, p.PlayerName);
            WriteStr(w, p.SkillKey);
            w.Write(p.SkillConfigIndex);
            WriteStr(w, p.SecondaryKey);
            w.Write(p.IsTakenRow);
            WriteStr(w, p.SourceName);
            WriteStr(w, p.TechnicalName);
            w.Write(p.EffectiveHeal);
            w.Write(p.Overheal);
            w.Write(p.SelfHeal);
            w.Write(p.AllyHeal);
            w.Write(p.ShieldGranted);
            w.Write(p.ShieldAbsorbed);
            w.Write(p.DamageTaken);
            w.Write(p.ArmorPrevented);
            w.Write(p.ImmunityPrevented);
            w.Write(p.HealCount);
            w.Write(p.ShieldCount);
            w.Write(p.DamageTakenHits);
            w.Write(p.Crits);
        }

        private static SupportRow ReadSupportRow(BinaryReader r)
        {
            SupportRow p = new SupportRow();
            p.Key = ReadStr(r);
            p.PlayerKey = ReadStr(r);
            p.PlayerName = ReadStr(r);
            p.SkillKey = ReadStr(r);
            p.SkillConfigIndex = r.ReadInt32();
            p.SecondaryKey = ReadStr(r);
            p.IsTakenRow = r.ReadBoolean();
            p.SourceName = ReadStr(r);
            p.TechnicalName = ReadStr(r);
            p.EffectiveHeal = r.ReadSingle();
            p.Overheal = r.ReadSingle();
            p.SelfHeal = r.ReadSingle();
            p.AllyHeal = r.ReadSingle();
            p.ShieldGranted = r.ReadSingle();
            p.ShieldAbsorbed = r.ReadSingle();
            p.DamageTaken = r.ReadSingle();
            p.ArmorPrevented = r.ReadSingle();
            p.ImmunityPrevented = r.ReadSingle();
            p.HealCount = r.ReadInt32();
            p.ShieldCount = r.ReadInt32();
            p.DamageTakenHits = r.ReadInt32();
            p.Crits = r.ReadInt32();
            return p;
        }

        private static void WriteStr(BinaryWriter w, string s) { w.Write(s ?? string.Empty); }
        private static string ReadStr(BinaryReader r) { return r.ReadString(); }

        private static string CompressToBase64(byte[] input)
        {
            using (MemoryStream output = new MemoryStream())
            {
                using (DeflateStream ds = new DeflateStream(output, CompressionLevel.Fastest, true))
                {
                    ds.Write(input, 0, input.Length);
                }
                return Convert.ToBase64String(output.ToArray());
            }
        }

        private static byte[] DecompressFromBase64(string base64)
        {
            if (string.IsNullOrEmpty(base64)) throw new InvalidDataException("Empty sync payload.");
            byte[] compressed = Convert.FromBase64String(base64);
            using (MemoryStream input = new MemoryStream(compressed))
            using (DeflateStream ds = new DeflateStream(input, CompressionMode.Decompress))
            using (MemoryStream output = new MemoryStream())
            {
                byte[] buffer = new byte[4096];
                int read;
                while ((read = ds.Read(buffer, 0, buffer.Length)) > 0)
                {
                    output.Write(buffer, 0, read);
                    if (output.Length > 4 * 1024 * 1024) throw new InvalidDataException("Sync payload exceeds safety limit.");
                }
                return output.ToArray();
            }
        }
    }
}
