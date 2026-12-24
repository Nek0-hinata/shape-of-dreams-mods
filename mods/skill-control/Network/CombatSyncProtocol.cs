using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace ShapeOfDreamsSkillControl
{
    public sealed class CombatSyncRequest
    {
        public int protocol = CombatSyncProtocol.ProtocolVersion;
        public byte kind; // 1 = FullSnapshot, 2 = PlayerEpoch, 3 = Hello
        public long lastSequence;
    }

    public sealed class CombatSyncPacket
    {
        public int protocol = CombatSyncProtocol.ProtocolVersion;
        public byte kind; // 1 = Snapshot, 2 = Delta, 3 = Epoch, 4 = Encounters, 5 = DeathRecaps, 6 = VersionMismatch
        public long sequence;
        public int transferId;
        public short chunkIndex;
        public short chunkCount;
        public string data;
    }

    internal sealed class SyncChunkReassembler
    {
        private const int MaxPendingTransfers = 8;
        private const float TransferTimeoutSeconds = 12f;

        private sealed class PendingTransfer
        {
            public byte Kind;
            public long Sequence;
            public int TransferId;
            public string[] Chunks;
            public int Received;
            public float CreatedAt;
        }

        private readonly Dictionary<int, PendingTransfer> _pending = new Dictionary<int, PendingTransfer>();

        public void Clear()
        {
            _pending.Clear();
        }

        public void Prune(float now)
        {
            if (_pending.Count == 0) return;
            List<int> expired = null;
            foreach (KeyValuePair<int, PendingTransfer> kv in _pending)
            {
                if (now - kv.Value.CreatedAt > TransferTimeoutSeconds)
                {
                    if (expired == null) expired = new List<int>();
                    expired.Add(kv.Key);
                }
            }
            if (expired != null)
            {
                for (int i = 0; i < expired.Count; i++) _pending.Remove(expired[i]);
            }
        }

        /// <summary>
        /// Accepts a single packet or chunk. Returns true with full payload when complete.
        /// </summary>
        public bool TryAccept(CombatSyncPacket packet, float now, out string completeData)
        {
            completeData = null;
            if (packet == null) return false;

            // Single-chunk fast path (zero buffer allocation).
            if (packet.chunkCount <= 1)
            {
                if (packet.chunkIndex != 0) return false;
                completeData = packet.data ?? string.Empty;
                return true;
            }

            if (packet.chunkCount > CombatSyncProtocol.MaxChunksPerTransfer
                || packet.chunkIndex < 0
                || packet.chunkIndex >= packet.chunkCount
                || packet.transferId == 0)
            {
                throw new InvalidDataException("Invalid sync chunk header.");
            }

            Prune(now);

            PendingTransfer transfer;
            if (!_pending.TryGetValue(packet.transferId, out transfer))
            {
                if (_pending.Count >= MaxPendingTransfers)
                {
                    EvictOldest();
                }
                transfer = new PendingTransfer();
                transfer.Kind = packet.kind;
                transfer.Sequence = packet.sequence;
                transfer.TransferId = packet.transferId;
                transfer.Chunks = new string[packet.chunkCount];
                transfer.Received = 0;
                transfer.CreatedAt = now;
                _pending[packet.transferId] = transfer;
            }
            else if (transfer.Kind != packet.kind
                || transfer.Sequence != packet.sequence
                || transfer.Chunks.Length != packet.chunkCount)
            {
                _pending.Remove(packet.transferId);
                throw new InvalidDataException("Conflicting sync chunk metadata.");
            }

            if (transfer.Chunks[packet.chunkIndex] == null)
            {
                transfer.Chunks[packet.chunkIndex] = packet.data ?? string.Empty;
                transfer.Received++;
            }

            if (transfer.Received < transfer.Chunks.Length)
            {
                return false;
            }

            _pending.Remove(packet.transferId);
            completeData = string.Concat(transfer.Chunks);
            return true;
        }

        private void EvictOldest()
        {
            int oldestKey = 0;
            float oldestTime = float.MaxValue;
            bool found = false;
            foreach (KeyValuePair<int, PendingTransfer> kv in _pending)
            {
                if (kv.Value.CreatedAt < oldestTime)
                {
                    oldestTime = kv.Value.CreatedAt;
                    oldestKey = kv.Key;
                    found = true;
                }
            }
            if (found) _pending.Remove(oldestKey);
        }
    }

    public static class CombatSyncProtocol
    {
        public const int ProtocolVersion = 8;

        public const byte ReqFullSnapshot = 1;
        public const byte ReqPlayerEpoch = 2;
        public const byte ReqHello = 3;

        public const byte PacketSnapshot = 1;
        public const byte PacketDelta = 2;
        public const byte PacketEpoch = 3;
        public const byte PacketEncounters = 4;
        public const byte PacketDeathRecaps = 5;
        public const byte PacketVersionMismatch = 6;

        // Well below Mirror's 65,534-byte NetworkWriter.WriteString hard cap (leaving ample JSON envelope margin).
        public const int MaxChunkChars = 40000;
        public const int MaxChunksPerTransfer = 64;

        private const int MaxScopesPerPacket = 8;
        private const int MaxRowsPerSection = 4096;
        private const int MaxEpochSlots = 32;
        private const int MaxEpochGems = 128;
        private const int MaxRuntimeValues = 128;
        private const int MaxEncounters = 20;
        private const int MaxDeathRecaps = 10;
        private const int MaxDeathEvents = 32;

        // Compact caps for archived encounter snapshots sent to clients.
        private const int CompactEncounterDamageRows = 24;
        private const int CompactEncounterSlotRows = 64;
        private const int CompactEncounterModifierRows = 32;
        private const int CompactEncounterSupportRows = 20;

        public static CombatSyncPacket[] SplitIntoPackets(byte kind, long sequence, int transferId, string data)
        {
            string payload = data ?? string.Empty;
            if (payload.Length <= MaxChunkChars)
            {
                CombatSyncPacket single = new CombatSyncPacket();
                single.protocol = ProtocolVersion;
                single.kind = kind;
                single.sequence = sequence;
                single.transferId = transferId;
                single.chunkIndex = 0;
                single.chunkCount = 1;
                single.data = payload;
                return new[] { single };
            }

            int totalChunks = (payload.Length + MaxChunkChars - 1) / MaxChunkChars;
            if (totalChunks > MaxChunksPerTransfer)
            {
                throw new InvalidDataException("Sync payload exceeds maximum chunk limit (" + totalChunks + " chunks).");
            }

            CombatSyncPacket[] packets = new CombatSyncPacket[totalChunks];
            for (int i = 0; i < totalChunks; i++)
            {
                int start = i * MaxChunkChars;
                int len = Math.Min(MaxChunkChars, payload.Length - start);
                CombatSyncPacket p = new CombatSyncPacket();
                p.protocol = ProtocolVersion;
                p.kind = kind;
                p.sequence = sequence;
                p.transferId = transferId;
                p.chunkIndex = (short)i;
                p.chunkCount = (short)totalChunks;
                p.data = payload.Substring(start, len);
                packets[i] = p;
            }
            return packets;
        }

        public static string EncodeScopes(ScopeSnapshot[] scopes)
        {
            using (MemoryStream raw = new MemoryStream())
            {
                using (BinaryWriter w = new BinaryWriter(raw, Encoding.UTF8, true))
                {
                    int n = scopes == null ? 0 : Math.Min(MaxScopesPerPacket, scopes.Length);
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
                int n = ReadBoundedCount(r.ReadByte(), MaxScopesPerPacket, "scopes");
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
                    w.Write(epoch.GlobalPeriodicDamage);
                    w.Write(epoch.PostArmorGlobalPeriodicDamage);
                    w.Write(epoch.PostArmorBurnTotal);
                    w.Write(epoch.DarkAmpAffectedDamage);
                    w.Write(epoch.DarkAmpUnampedBase);
                    w.Write(epoch.LightAmpAffectedDamage);
                    w.Write(epoch.LightAmpUnampedBase);

                    int slotCount = epoch.Slots == null ? 0 : epoch.Slots.Count;
                    w.Write(slotCount);
                    if (epoch.Slots != null)
                    {
                        foreach (KeyValuePair<int, SlotEpochStats> kv in epoch.Slots)
                        {
                            SlotEpochStats s = kv.Value;
                            w.Write(s.Slot);
                            WriteStr(w, s.SkillKey);
                            w.Write(s.SkillLevel);
                            w.Write(s.SlotActiveSeconds);
                            w.Write(s.DirectDamage);
                            w.Write(s.RatioChainDamage);
                            w.Write(s.IndependentProcDamage);
                            w.Write(s.IcdProcDamage);
                            w.Write(s.BurnDamage);
                            w.Write(s.PostArmorDirect);
                            w.Write(s.PostArmorRatioChain);
                            w.Write(s.PostArmorIndependent);
                            w.Write(s.PostArmorIcdProc);
                            w.Write(s.PostArmorBurn);
                            w.Write(s.EffectiveHealing);
                            w.Write(s.Overhealing);
                            w.Write(s.ShieldGranted);
                            w.Write(s.DirectHits);
                            w.Write(s.TotalHits);
                            w.Write(s.Crits);
                            w.Write(s.ObservedCasts);
                            w.Write(s.ScalingSamples);
                            w.Write(s.SumBaseW);
                            w.Write(s.SumLvlW);
                            w.Write(s.SumAdW);
                            w.Write(s.SumApW);
                            w.Write(s.SumArmorW);
                            w.Write(s.SumAddedHpW);
                            w.Write(s.SumMaxHpW);
                            w.Write(s.SumCritPctW);
                            w.Write(s.SumBaseWL);
                            w.Write(s.SumLvlWL);
                            w.Write(s.SumAdWL);
                            w.Write(s.SumApWL);
                            w.Write(s.SumArmorWL);
                            w.Write(s.SumAddedHpWL);
                            w.Write(s.SumMaxHpWL);
                            w.Write(s.SumCritPctWL);
                        }
                    }

                    int gemCount = epoch.Gems == null ? 0 : epoch.Gems.Count;
                    w.Write(gemCount);
                    if (epoch.Gems != null)
                    {
                        foreach (KeyValuePair<string, GemEpochStats> kv in epoch.Gems)
                        {
                            GemEpochStats g = kv.Value;
                            WriteStr(w, g.GemKey);
                            WriteStr(w, g.GemTypeName);
                            w.Write(g.Slot);
                            w.Write(g.DirectProcDamage);
                            w.Write(g.DirectProcChainDamage);
                            w.Write(g.PostArmorDirectProcDamage);
                            w.Write(g.PostArmorDirectProcChainDamage);
                            w.Write(g.AffectedHitDamage);
                            w.Write(g.PostArmorAffectedHitDamage);
                            w.Write(g.PostArmorAffectedUnampedBase);
                            w.Write(g.PostArmorAffectedDirectDamage);
                            w.Write(g.PostArmorAffectedDirectUnampedBase);
                            w.Write(g.PostArmorFlatCounterfactualSum);
                            w.Write(g.AffectedHits);
                            w.Write(g.LogMultiplierSum);
                            w.Write(g.EffectiveHealing);
                            w.Write(g.Overhealing);
                            w.Write(g.ShieldGranted);
                            w.Write(g.ProcHits);
                            w.Write(g.ObservedEffectiveLevel);
                            w.Write(g.ScalingSamples);
                            w.Write(g.SumBaseW);
                            w.Write(g.SumLvlW);
                            w.Write(g.SumAdW);
                            w.Write(g.SumApW);
                            w.Write(g.SumArmorW);
                            w.Write(g.SumAddedHpW);
                            w.Write(g.SumMaxHpW);
                            w.Write(g.SumCritPctW);
                            w.Write(g.SumBaseWL);
                            w.Write(g.SumLvlWL);
                            w.Write(g.SumAdWL);
                            w.Write(g.SumApWL);
                            w.Write(g.SumArmorWL);
                            w.Write(g.SumAddedHpWL);
                            w.Write(g.SumMaxHpWL);
                            w.Write(g.SumCritPctWL);
                        }
                    }

                    int rtCount = epoch.ServerRuntimeValues == null ? 0 : epoch.ServerRuntimeValues.Count;
                    w.Write(rtCount);
                    if (epoch.ServerRuntimeValues != null)
                    {
                        foreach (KeyValuePair<string, float> kv in epoch.ServerRuntimeValues)
                        {
                            WriteStr(w, kv.Key);
                            w.Write(kv.Value);
                        }
                    }

                    int cdrCount = epoch.SlotCanReceiveCdr == null ? 0 : epoch.SlotCanReceiveCdr.Count;
                    w.Write(cdrCount);
                    if (epoch.SlotCanReceiveCdr != null)
                    {
                        foreach (KeyValuePair<int, bool> kv in epoch.SlotCanReceiveCdr)
                        {
                            w.Write(kv.Key);
                            w.Write(kv.Value);
                        }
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
                e.GlobalPeriodicDamage = r.ReadSingle();
                e.PostArmorGlobalPeriodicDamage = r.ReadSingle();
                e.PostArmorBurnTotal = r.ReadSingle();
                e.DarkAmpAffectedDamage = r.ReadSingle();
                e.DarkAmpUnampedBase = r.ReadSingle();
                e.LightAmpAffectedDamage = r.ReadSingle();
                e.LightAmpUnampedBase = r.ReadSingle();

                int slotCount = ReadBoundedCount(r.ReadInt32(), MaxEpochSlots, "epoch slots");
                for (int i = 0; i < slotCount; i++)
                {
                    SlotEpochStats s = new SlotEpochStats();
                    s.Slot = r.ReadInt32();
                    s.SkillKey = ReadStr(r);
                    s.SkillLevel = r.ReadInt32();
                    s.SlotActiveSeconds = r.ReadSingle();
                    s.DirectDamage = r.ReadSingle();
                    s.RatioChainDamage = r.ReadSingle();
                    s.IndependentProcDamage = r.ReadSingle();
                    s.IcdProcDamage = r.ReadSingle();
                    s.BurnDamage = r.ReadSingle();
                    s.PostArmorDirect = r.ReadSingle();
                    s.PostArmorRatioChain = r.ReadSingle();
                    s.PostArmorIndependent = r.ReadSingle();
                    s.PostArmorIcdProc = r.ReadSingle();
                    s.PostArmorBurn = r.ReadSingle();
                    s.EffectiveHealing = r.ReadSingle();
                    s.Overhealing = r.ReadSingle();
                    s.ShieldGranted = r.ReadSingle();
                    s.DirectHits = r.ReadInt32();
                    s.TotalHits = r.ReadInt32();
                    s.Crits = r.ReadInt32();
                    s.ObservedCasts = r.ReadInt32();
                    s.ScalingSamples = r.ReadInt32();
                    s.SumBaseW = r.ReadDouble();
                    s.SumLvlW = r.ReadDouble();
                    s.SumAdW = r.ReadDouble();
                    s.SumApW = r.ReadDouble();
                    s.SumArmorW = r.ReadDouble();
                    s.SumAddedHpW = r.ReadDouble();
                    s.SumMaxHpW = r.ReadDouble();
                    s.SumCritPctW = r.ReadDouble();
                    s.SumBaseWL = r.ReadDouble();
                    s.SumLvlWL = r.ReadDouble();
                    s.SumAdWL = r.ReadDouble();
                    s.SumApWL = r.ReadDouble();
                    s.SumArmorWL = r.ReadDouble();
                    s.SumAddedHpWL = r.ReadDouble();
                    s.SumMaxHpWL = r.ReadDouble();
                    s.SumCritPctWL = r.ReadDouble();
                    e.Slots[s.Slot] = s;
                }

                int gemCount = ReadBoundedCount(r.ReadInt32(), MaxEpochGems, "epoch gems");
                for (int i = 0; i < gemCount; i++)
                {
                    GemEpochStats g = new GemEpochStats();
                    g.GemKey = ReadStr(r);
                    g.GemTypeName = ReadStr(r);
                    g.Slot = r.ReadInt32();
                    g.DirectProcDamage = r.ReadSingle();
                    g.DirectProcChainDamage = r.ReadSingle();
                    g.PostArmorDirectProcDamage = r.ReadSingle();
                    g.PostArmorDirectProcChainDamage = r.ReadSingle();
                    g.AffectedHitDamage = r.ReadSingle();
                    g.PostArmorAffectedHitDamage = r.ReadSingle();
                    g.PostArmorAffectedUnampedBase = r.ReadSingle();
                    g.PostArmorAffectedDirectDamage = r.ReadSingle();
                    g.PostArmorAffectedDirectUnampedBase = r.ReadSingle();
                    g.PostArmorFlatCounterfactualSum = r.ReadSingle();
                    g.AffectedHits = r.ReadInt32();
                    g.LogMultiplierSum = r.ReadDouble();
                    g.EffectiveHealing = r.ReadSingle();
                    g.Overhealing = r.ReadSingle();
                    g.ShieldGranted = r.ReadSingle();
                    g.ProcHits = r.ReadInt32();
                    g.ObservedEffectiveLevel = r.ReadInt32();
                    g.ScalingSamples = r.ReadInt32();
                    g.SumBaseW = r.ReadDouble();
                    g.SumLvlW = r.ReadDouble();
                    g.SumAdW = r.ReadDouble();
                    g.SumApW = r.ReadDouble();
                    g.SumArmorW = r.ReadDouble();
                    g.SumAddedHpW = r.ReadDouble();
                    g.SumMaxHpW = r.ReadDouble();
                    g.SumCritPctW = r.ReadDouble();
                    g.SumBaseWL = r.ReadDouble();
                    g.SumLvlWL = r.ReadDouble();
                    g.SumAdWL = r.ReadDouble();
                    g.SumApWL = r.ReadDouble();
                    g.SumArmorWL = r.ReadDouble();
                    g.SumAddedHpWL = r.ReadDouble();
                    g.SumMaxHpWL = r.ReadDouble();
                    g.SumCritPctWL = r.ReadDouble();
                    e.Gems[g.GemKey] = g;
                }

                int rtCount = ReadBoundedCount(r.ReadInt32(), MaxRuntimeValues, "epoch runtime values");
                for (int i = 0; i < rtCount; i++)
                {
                    string k = ReadStr(r);
                    e.ServerRuntimeValues[k] = r.ReadSingle();
                }

                int cdrCount = ReadBoundedCount(r.ReadInt32(), MaxEpochSlots, "epoch cdr flags");
                for (int i = 0; i < cdrCount; i++)
                {
                    int k = r.ReadInt32();
                    e.SlotCanReceiveCdr[k] = r.ReadBoolean();
                }
                return e;
            }
        }

        public static string EncodeEncounters(List<EncounterRecord> encounters)
        {
            using (MemoryStream raw = new MemoryStream())
            {
                using (BinaryWriter w = new BinaryWriter(raw, Encoding.UTF8, true))
                {
                    int count = encounters == null ? 0 : Math.Min(MaxEncounters, encounters.Count);
                    w.Write((byte)count);
                    for (int i = 0; i < count; i++)
                    {
                        EncounterRecord rec = encounters[i];
                        if (rec == null)
                        {
                            w.Write(false);
                            continue;
                        }
                        w.Write(true);
                        w.Write(rec.Id);
                        WriteStr(w, rec.Label);
                        w.Write(rec.ZoneIndex);
                        w.Write(rec.RoomIndex);
                        w.Write(rec.HasBoss);
                        WriteStr(w, rec.BossName);
                        w.Write(rec.BossTtkSeconds);
                        w.Write(rec.ActiveCombatSeconds);
                        w.Write(rec.TotalDamage);
                        w.Write(rec.BossDamage);
                        w.Write(rec.ActiveDps);
                        WriteScope(w, CompactEncounterSnapshot(rec.Snapshot));
                    }
                }
                return CompressToBase64(raw.ToArray());
            }
        }

        public static List<EncounterRecord> DecodeEncounters(string base64)
        {
            byte[] data = DecompressFromBase64(base64);
            using (MemoryStream ms = new MemoryStream(data))
            using (BinaryReader r = new BinaryReader(ms, Encoding.UTF8))
            {
                int count = ReadBoundedCount(r.ReadByte(), MaxEncounters, "encounters");
                List<EncounterRecord> list = new List<EncounterRecord>(count);
                for (int i = 0; i < count; i++)
                {
                    if (!r.ReadBoolean()) continue;
                    EncounterRecord rec = new EncounterRecord();
                    rec.Id = r.ReadInt32();
                    rec.Label = ReadStr(r);
                    rec.ZoneIndex = r.ReadInt32();
                    rec.RoomIndex = r.ReadInt32();
                    rec.HasBoss = r.ReadBoolean();
                    rec.BossName = ReadStr(r);
                    rec.BossTtkSeconds = r.ReadSingle();
                    rec.ActiveCombatSeconds = r.ReadSingle();
                    rec.TotalDamage = r.ReadSingle();
                    rec.BossDamage = r.ReadSingle();
                    rec.ActiveDps = r.ReadSingle();
                    rec.Snapshot = ReadScope(r);
                    list.Add(rec);
                }
                return list;
            }
        }

        public static string EncodeDeathRecaps(List<DeathRecapRecord> recaps)
        {
            using (MemoryStream raw = new MemoryStream())
            {
                using (BinaryWriter w = new BinaryWriter(raw, Encoding.UTF8, true))
                {
                    int count = recaps == null ? 0 : Math.Min(MaxDeathRecaps, recaps.Count);
                    w.Write((byte)count);
                    for (int i = 0; i < count; i++)
                    {
                        DeathRecapRecord rec = recaps[i];
                        if (rec == null)
                        {
                            w.Write(false);
                            continue;
                        }
                        w.Write(true);
                        w.Write(rec.Id);
                        w.Write(rec.GameTime);
                        WriteStr(w, rec.PlayerKey);
                        WriteStr(w, rec.PlayerName);
                        w.Write(rec.ZoneIndex);
                        w.Write(rec.RoomIndex);
                        WriteStr(w, rec.KillerName);
                        w.Write(rec.TotalWindowDamage);

                        int evCount = rec.Events == null ? 0 : Math.Min(MaxDeathEvents, rec.Events.Count);
                        w.Write((byte)evCount);
                        for (int j = 0; j < evCount; j++)
                        {
                            DeathRecapEvent ev = rec.Events[j];
                            if (ev == null)
                            {
                                w.Write(false);
                                continue;
                            }
                            w.Write(true);
                            w.Write(ev.GameTime);
                            WriteStr(w, ev.SourceKey);
                            WriteStr(w, ev.SourceName);
                            w.Write(ev.Damage);
                            w.Write(ev.IsSelfDamage);
                            w.Write(ev.IsFatal);
                            w.Write(ev.HpAfter);
                        }
                    }
                }
                return CompressToBase64(raw.ToArray());
            }
        }

        public static List<DeathRecapRecord> DecodeDeathRecaps(string base64)
        {
            byte[] data = DecompressFromBase64(base64);
            using (MemoryStream ms = new MemoryStream(data))
            using (BinaryReader r = new BinaryReader(ms, Encoding.UTF8))
            {
                int count = ReadBoundedCount(r.ReadByte(), MaxDeathRecaps, "death recaps");
                List<DeathRecapRecord> list = new List<DeathRecapRecord>(count);
                for (int i = 0; i < count; i++)
                {
                    if (!r.ReadBoolean()) continue;
                    DeathRecapRecord rec = new DeathRecapRecord();
                    rec.Id = r.ReadInt32();
                    rec.GameTime = r.ReadSingle();
                    rec.PlayerKey = ReadStr(r);
                    rec.PlayerName = ReadStr(r);
                    rec.ZoneIndex = r.ReadInt32();
                    rec.RoomIndex = r.ReadInt32();
                    rec.KillerName = ReadStr(r);
                    rec.TotalWindowDamage = r.ReadSingle();

                    int evCount = ReadBoundedCount(r.ReadByte(), MaxDeathEvents, "death recap events");
                    for (int j = 0; j < evCount; j++)
                    {
                        if (!r.ReadBoolean()) continue;
                        DeathRecapEvent ev = new DeathRecapEvent();
                        ev.GameTime = r.ReadSingle();
                        ev.SourceKey = ReadStr(r);
                        ev.SourceName = ReadStr(r);
                        ev.Damage = r.ReadSingle();
                        ev.IsSelfDamage = r.ReadBoolean();
                        ev.IsFatal = r.ReadBoolean();
                        ev.HpAfter = r.ReadSingle();
                        rec.Events.Add(ev);
                    }
                    list.Add(rec);
                }
                return list;
            }
        }

        private static ScopeSnapshot CompactEncounterSnapshot(ScopeSnapshot src)
        {
            if (src == null) return null;
            ScopeSnapshot dst = new ScopeSnapshot();
            dst.Summary = src.Summary != null ? src.Summary.Clone() : new ScopeSummary();
            dst.LastBossName = src.LastBossName ?? string.Empty;
            if (src.TimelineBuckets != null && src.TimelineBuckets.Length > 0)
            {
                int n = Math.Min(30, src.TimelineBuckets.Length);
                dst.TimelineBuckets = new float[n];
                Array.Copy(src.TimelineBuckets, src.TimelineBuckets.Length - n, dst.TimelineBuckets, 0, n);
            }

            if (src.Damage != null && src.Damage.Count > 0)
            {
                List<DamageSourceRow> sorted = new List<DamageSourceRow>(src.Damage);
                sorted.Sort(delegate(DamageSourceRow a, DamageSourceRow b)
                {
                    return b.EffectiveDamage.CompareTo(a.EffectiveDamage);
                });
                int limit = Math.Min(CompactEncounterDamageRows, sorted.Count);
                for (int i = 0; i < limit; i++) dst.Damage.Add(sorted[i]);
            }

            if (src.Slots != null && src.Slots.Count > 0)
            {
                List<CausalSlotRow> sorted = new List<CausalSlotRow>(src.Slots);
                sorted.Sort(delegate(CausalSlotRow a, CausalSlotRow b)
                {
                    int cmp = b.TotalDamage.CompareTo(a.TotalDamage);
                    return cmp != 0 ? cmp : (b.EffectiveHealing + b.ShieldGranted).CompareTo(a.EffectiveHealing + a.ShieldGranted);
                });
                int limit = Math.Min(CompactEncounterSlotRows, sorted.Count);
                for (int i = 0; i < limit; i++) dst.Slots.Add(sorted[i]);
            }

            if (src.Modifiers != null && src.Modifiers.Count > 0)
            {
                List<ModifierAttributionRow> sorted = new List<ModifierAttributionRow>(src.Modifiers);
                sorted.Sort(delegate(ModifierAttributionRow a, ModifierAttributionRow b)
                {
                    return Math.Abs(b.CounterfactualDelta).CompareTo(Math.Abs(a.CounterfactualDelta));
                });
                int limit = Math.Min(CompactEncounterModifierRows, sorted.Count);
                for (int i = 0; i < limit; i++) dst.Modifiers.Add(sorted[i]);
            }

            if (src.Support != null && src.Support.Count > 0)
            {
                List<SupportRow> sorted = new List<SupportRow>(src.Support);
                sorted.Sort(delegate(SupportRow a, SupportRow b)
                {
                    return b.TotalValue.CompareTo(a.TotalValue);
                });
                int limit = Math.Min(CompactEncounterSupportRows, sorted.Count);
                for (int i = 0; i < limit; i++) dst.Support.Add(sorted[i]);
            }

            return dst;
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
            w.Write(sum.BossCombatSeconds);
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
            w.Write(sum.WindowDps);
            WriteStr(w, s.LastBossName);

            int tn = s.TimelineBuckets == null ? 0 : Math.Min(30, s.TimelineBuckets.Length);
            w.Write((byte)tn);
            for (int i = 0; i < tn; i++) w.Write(s.TimelineBuckets[i]);

            int dn = s.Damage == null ? 0 : Math.Min(MaxRowsPerSection, s.Damage.Count);
            w.Write(dn);
            for (int i = 0; i < dn; i++) WriteDamageRow(w, s.Damage[i]);

            int sn = s.Slots == null ? 0 : Math.Min(MaxRowsPerSection, s.Slots.Count);
            w.Write(sn);
            for (int i = 0; i < sn; i++) WriteSlotRow(w, s.Slots[i]);

            int mn = s.Modifiers == null ? 0 : Math.Min(MaxRowsPerSection, s.Modifiers.Count);
            w.Write(mn);
            for (int i = 0; i < mn; i++) WriteModifierRow(w, s.Modifiers[i]);

            int pn = s.Support == null ? 0 : Math.Min(MaxRowsPerSection, s.Support.Count);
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
            sum.BossCombatSeconds = r.ReadSingle();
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
            sum.WindowDps = r.ReadSingle();
            s.Summary = sum;
            s.LastBossName = ReadStr(r);

            int tn = ReadBoundedCount(r.ReadByte(), 30, "timeline");
            if (tn > 0)
            {
                s.TimelineBuckets = new float[tn];
                for (int i = 0; i < tn; i++) s.TimelineBuckets[i] = r.ReadSingle();
            }

            int dn = ReadBoundedCount(r.ReadInt32(), MaxRowsPerSection, "damage rows");
            for (int i = 0; i < dn; i++) s.Damage.Add(ReadDamageRow(r));

            int sn = ReadBoundedCount(r.ReadInt32(), MaxRowsPerSection, "slot rows");
            for (int i = 0; i < sn; i++) s.Slots.Add(ReadSlotRow(r));

            int mn = ReadBoundedCount(r.ReadInt32(), MaxRowsPerSection, "modifier rows");
            for (int i = 0; i < mn; i++) s.Modifiers.Add(ReadModifierRow(r));

            int pn = ReadBoundedCount(r.ReadInt32(), MaxRowsPerSection, "support rows");
            float takenArm = 0f;
            float takenImm = 0f;
            for (int i = 0; i < pn; i++)
            {
                SupportRow sr = ReadSupportRow(r);
                s.Support.Add(sr);
                if (sr.IsTakenRow)
                {
                    takenArm += sr.ArmorPrevented;
                    takenImm += sr.ImmunityPrevented;
                }
            }
            sum.TakenArmorPrevented = takenArm;
            sum.TakenImmunityPrevented = takenImm;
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
            w.Write(d.FormulaTotal);
            w.Write(d.DirectLevelGain);
            w.Write(d.FormulaSamples);
            w.Write(d.Attempts);
            w.Write(d.Hits);
            w.Write(d.Crits);
            w.Write(d.MaxHit);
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
            d.FormulaTotal = r.ReadSingle();
            d.DirectLevelGain = r.ReadSingle();
            d.FormulaSamples = r.ReadInt32();
            d.Attempts = r.ReadInt32();
            d.Hits = r.ReadInt32();
            d.Crits = r.ReadInt32();
            d.MaxHit = r.ReadSingle();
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
            w.Write(m.ValidMultCount);
            w.Write(m.CounterfactualDelta);
            w.Write(m.ShapleyDelta);
            w.Write(m.LogMultiplierSum);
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
            m.ValidMultCount = r.ReadInt32();
            m.CounterfactualDelta = r.ReadSingle();
            m.ShapleyDelta = r.ReadSingle();
            m.LogMultiplierSum = r.ReadDouble();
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
            w.Write(p.IsSelfDamage);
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
            p.IsSelfDamage = r.ReadBoolean();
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
            p.Crits = r.ReadInt32();
            return p;
        }

        private static int ReadBoundedCount(int count, int max, string label)
        {
            if (count < 0 || count > max)
            {
                throw new InvalidDataException("Invalid " + label + " count: " + count);
            }
            return count;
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
