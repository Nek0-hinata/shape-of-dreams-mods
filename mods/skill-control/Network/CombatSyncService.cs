using System;
using System.Collections.Generic;
using Mirror;
using UnityEngine;

namespace ShapeOfDreamsSkillControl
{
    internal sealed class CombatSyncService : IDisposable
    {
        private const float SnapshotDebounceSeconds = 0.4f;
        private const float MaxSendBackoffSeconds = 16f;
        private const float VersionMismatchCooldownSeconds = 30f;
        private const float EpochRequestThrottleSeconds = 0.35f;
        private const float RejectRecoveryCooldownSeconds = 10f;
        private const int MaxConsecutiveRejects = 3;
        private const int FastHelloRetryLimit = 4;

        private readonly CombatLedger _ledger;
        private readonly Func<ModConfig> _config;
        private readonly Action<string> _setStatus;
        private readonly ModDiagnostics _diagnostics;
        private readonly SyncChunkReassembler _reassembler = new SyncChunkReassembler();

        // Host-only opt-in mod subscriber roster (0 serialization & 0 RPC overhead in vanilla co-op lobbies).
        private readonly Dictionary<uint, DewPlayer> _subscribers = new Dictionary<uint, DewPlayer>();
        private readonly Dictionary<uint, float> _mismatchNotifiedAt = new Dictionary<uint, float>();
        private readonly List<uint> _pruneScratch = new List<uint>();

        private Actor _serverRegisteredActor;
        private Actor _clientRegisteredActor;
        private bool _wasServer;
        private bool _wasClient;

        private float _lastRegisterAttempt = -100f;
        private float _lastDeltaSent = -100f;
        private float _lastRequestTime = -100f;
        private float _lastEpochRequestTime = -100f;
        private float _lastWarnLogTime = -100f;
        private float _nextAllowedSendTime;
        private float _rejectBackoffUntil;

        private long _sequence;
        private long _lastReceivedSequence;
        private int _nextTransferId = 1;
        private int _lastSubscriberCount = -1;
        private int _lastSyncedEncountersRev = -1;
        private int _lastSyncedDeathRecapsRev = -1;
        private int _consecutiveSendErrors;
        private int _consecutiveRejects;
        private int _helloAttempts;

        private bool _hasSnapshot;
        private bool _snapshotDirty;
        private bool _helloSent;
        private bool _versionMismatchDetected;
        private bool _pendingEpochRequest;

        public CombatSyncService(
            CombatLedger ledger,
            Func<ModConfig> config,
            Action<string> setStatus,
            ModDiagnostics diagnostics)
        {
            _ledger = ledger;
            _config = config;
            _setStatus = setStatus;
            _diagnostics = diagnostics;
            _ledger.ScopeReset += OnScopeReset;
            _ledger.Epochs.LocalClientLoadoutChanged += OnLocalClientLoadoutChanged;
        }

        public void Update()
        {
            if (NetworkServer.active)
            {
                if (_wasClient || _ledger.UsesRemoteData)
                {
                    // Clean role transition (e.g., host migration or creating a new lobby after being a client).
                    UnregisterClient();
                    ResetClientState(true);
                    ResetServerSessionState();
                }
                _wasServer = true;
                _wasClient = false;

                EnsureServerHandler();
                ProcessServerTick();
                return;
            }

            _ledger.TrackPendingDeltas = false;
            if (_wasServer)
            {
                UnregisterServer();
                ResetServerSessionState();
                _wasServer = false;
            }

            if (NetworkClient.active)
            {
                _wasClient = true;
                EnsureClientHandler();
                ProcessClientTick();
                return;
            }

            if (_wasClient || _clientRegisteredActor != null || _hasSnapshot || _ledger.UsesRemoteData)
            {
                UnregisterClient();
                ResetClientState(true);
            }
            _wasClient = false;
        }

        public void MarkDirty()
        {
            if (NetworkServer.active)
            {
                _snapshotDirty = true;
            }
        }

        public void OnLocalResetRequested()
        {
            if (NetworkServer.active)
            {
                _snapshotDirty = true;
                return;
            }
            if (!NetworkClient.active) return;

            _hasSnapshot = false;
            _lastReceivedSequence = 0;
            _consecutiveRejects = 0;
            _rejectBackoffUntil = 0f;
            _pendingEpochRequest = false;
            _reassembler.Clear();

            if (!_versionMismatchDetected)
            {
                RequestFullSnapshot(true);
            }
        }

        public void Dispose()
        {
            _ledger.ScopeReset -= OnScopeReset;
            _ledger.Epochs.LocalClientLoadoutChanged -= OnLocalClientLoadoutChanged;
            UnregisterServer();
            UnregisterClient();
            ResetServerSessionState();
            _reassembler.Clear();
        }

        private void OnScopeReset()
        {
            if (NetworkServer.active)
            {
                _snapshotDirty = true;
            }
            else if (NetworkClient.active)
            {
                OnLocalResetRequested();
            }
        }

        private void OnLocalClientLoadoutChanged()
        {
            if (NetworkServer.active || !NetworkClient.active || _versionMismatchDetected) return;
            _pendingEpochRequest = true;
            TrySendPendingEpochRequest(Time.unscaledTime);
        }

        private void ProcessServerTick()
        {
            int subscribers = PruneSubscribers();
            _ledger.TrackPendingDeltas = subscribers > 0;
            if (subscribers != _lastSubscriberCount)
            {
                _lastSubscriberCount = subscribers;
                if (_diagnostics != null) _diagnostics.SetRemoteClientCount(subscribers);
            }
            if (subscribers <= 0) return;

            Actor serverActor = GetServerActor();
            if (serverActor == null) return;

            float now = Time.unscaledTime;
            if (now < _nextAllowedSendTime) return;

            float interval = Mathf.Clamp(_config().MultiplayerSyncInterval, 1f, 5f);

            // Suppress delta broadcasts while a full snapshot is pending (prevents mixing pre/post-reset deltas).
            if (_snapshotDirty)
            {
                if (now - _lastDeltaSent >= SnapshotDebounceSeconds)
                {
                    BroadcastSnapshotToSubscribers(serverActor, subscribers, now);
                }
                return;
            }

            if (now - _lastDeltaSent < interval) return;
            _lastDeltaSent = now;

            ScopeSnapshot[] deltas = _ledger.ConsumePendingDeltas();
            if (deltas.Length > 0)
            {
                int delivered;
                if (!BroadcastDeltasToSubscribers(serverActor, deltas, subscribers, now, null, out delivered))
                {
                    // Delta failed after draining PendingDelta; schedule full snapshot recovery after backoff.
                    _snapshotDirty = true;
                    return;
                }
            }

            if (_ledger.EncountersRevision != _lastSyncedEncountersRev)
            {
                if (BroadcastEncountersToSubscribers(serverActor, subscribers, now))
                {
                    _lastSyncedEncountersRev = _ledger.EncountersRevision;
                }
            }

            if (_ledger.DeathRecapsRevision != _lastSyncedDeathRecapsRev)
            {
                if (BroadcastDeathRecapsToSubscribers(serverActor, subscribers, now))
                {
                    _lastSyncedDeathRecapsRev = _ledger.DeathRecapsRevision;
                }
            }

            FlushDirtyEpochsToSubscribers(serverActor);
        }

        private void ProcessClientTick()
        {
            if (_clientRegisteredActor == null || !NetworkClient.ready) return;

            float now = Time.unscaledTime;
            _reassembler.Prune(now);

            if (_versionMismatchDetected) return;

            if (!_helloSent)
            {
                SendHello(now);
                return;
            }

            if (!_hasSnapshot)
            {
                float retryDelay = _helloAttempts < FastHelloRetryLimit ? 3f : 15f;
                if (now - _lastRequestTime >= retryDelay)
                {
                    SendHello(now);
                }
                return;
            }

            // Reject-recovery cooldown: prevents permanent sync freeze after > MaxConsecutiveRejects.
            if (_consecutiveRejects >= MaxConsecutiveRejects && now >= _rejectBackoffUntil)
            {
                _consecutiveRejects = 0;
                _rejectBackoffUntil = now + RejectRecoveryCooldownSeconds;
                RequestFullSnapshot(false);
            }

            if (_pendingEpochRequest)
            {
                TrySendPendingEpochRequest(now);
            }
        }

        private bool BroadcastSnapshotToSubscribers(Actor serverActor, int subscriberCount, float now)
        {
            float t0 = Time.realtimeSinceStartup;
            try
            {
                ScopeSnapshot[] scopes = _ledger.CreateAllSnapshots();
                string data = CombatSyncProtocol.EncodeScopes(scopes);
                long nextSeq = _sequence + 1;
                int transferId = NextTransferId();
                CombatSyncPacket[] chunks = CombatSyncProtocol.SplitIntoPackets(
                    CombatSyncProtocol.PacketSnapshot,
                    nextSeq,
                    transferId,
                    data);

                int delivered = SendChunksToAllSubscribers(serverActor, chunks);
                if (delivered <= 0)
                {
                    RecordSendFailure(now, "Snapshot broadcast had 0 reachable subscribers.");
                    return false;
                }

                // Commit sequence and clear pending deltas ONLY after send succeeds.
                _sequence = nextSeq;
                _ledger.ConsumePendingDeltas();
                _snapshotDirty = false;
                _lastDeltaSent = now;
                ResetSendBackoff();

                if (_diagnostics != null)
                {
                    _diagnostics.RecordSyncSend(
                        "snapshot",
                        data.Length,
                        CountRows(scopes),
                        (Time.realtimeSinceStartup - t0) * 1000f,
                        subscriberCount);
                }

                // Keep encounters, death recaps, and dirty epochs aligned immediately after room/map/run resets.
                if (_ledger.EncountersRevision != _lastSyncedEncountersRev)
                {
                    if (BroadcastEncountersToSubscribers(serverActor, subscriberCount, now))
                    {
                        _lastSyncedEncountersRev = _ledger.EncountersRevision;
                    }
                }
                if (_ledger.DeathRecapsRevision != _lastSyncedDeathRecapsRev)
                {
                    if (BroadcastDeathRecapsToSubscribers(serverActor, subscriberCount, now))
                    {
                        _lastSyncedDeathRecapsRev = _ledger.DeathRecapsRevision;
                    }
                }
                FlushDirtyEpochsToSubscribers(serverActor);
                return true;
            }
            catch (Exception ex)
            {
                RecordSendFailure(now, "Snapshot broadcast failed: " + ex.Message);
                return false;
            }
        }

        private bool BroadcastDeltasToSubscribers(
            Actor serverActor,
            ScopeSnapshot[] deltas,
            int subscriberCount,
            float now,
            DewPlayer excludePlayer,
            out int delivered)
        {
            delivered = 0;
            float t0 = Time.realtimeSinceStartup;
            try
            {
                string data = CombatSyncProtocol.EncodeScopes(deltas);
                long nextSeq = _sequence + 1;
                int transferId = NextTransferId();
                CombatSyncPacket[] chunks = CombatSyncProtocol.SplitIntoPackets(
                    CombatSyncProtocol.PacketDelta,
                    nextSeq,
                    transferId,
                    data);

                delivered = SendChunksToAllSubscribers(serverActor, chunks, excludePlayer);
                if (delivered <= 0)
                {
                    if (excludePlayer == null)
                    {
                        RecordSendFailure(now, "Delta broadcast had 0 reachable subscribers.");
                    }
                    return false;
                }

                // Increment sequence ONLY AFTER send succeeds.
                _sequence = nextSeq;
                ResetSendBackoff();
                if (_diagnostics != null)
                {
                    _diagnostics.RecordSyncSend(
                        "delta",
                        data.Length,
                        CountRows(deltas),
                        (Time.realtimeSinceStartup - t0) * 1000f,
                        delivered);
                }
                return true;
            }
            catch (Exception ex)
            {
                if (excludePlayer == null)
                {
                    RecordSendFailure(now, "Delta sync failed: " + ex.Message);
                }
                else
                {
                    LogWarningThrottled(now, "Delta flush for existing subscribers failed: " + ex.Message);
                }
                return false;
            }
        }

        private bool BroadcastEncountersToSubscribers(Actor serverActor, int subscriberCount, float now)
        {
            float t0 = Time.realtimeSinceStartup;
            try
            {
                List<EncounterRecord> encounters = _ledger.GetEncounters();
                string data = CombatSyncProtocol.EncodeEncounters(encounters);
                int transferId = NextTransferId();
                CombatSyncPacket[] chunks = CombatSyncProtocol.SplitIntoPackets(
                    CombatSyncProtocol.PacketEncounters,
                    _ledger.EncountersRevision,
                    transferId,
                    data);
                int delivered = SendChunksToAllSubscribers(serverActor, chunks);
                if (delivered > 0 && _diagnostics != null)
                {
                    _diagnostics.RecordSyncSend(
                        "encounters",
                        data.Length,
                        encounters.Count,
                        (Time.realtimeSinceStartup - t0) * 1000f,
                        subscriberCount);
                }
                return delivered > 0;
            }
            catch (Exception ex)
            {
                LogWarningThrottled(now, "Encounter sync broadcast failed: " + ex.Message);
                return false;
            }
        }

        private bool BroadcastDeathRecapsToSubscribers(Actor serverActor, int subscriberCount, float now)
        {
            float t0 = Time.realtimeSinceStartup;
            try
            {
                List<DeathRecapRecord> recaps = _ledger.GetDeathRecaps();
                string data = CombatSyncProtocol.EncodeDeathRecaps(recaps);
                int transferId = NextTransferId();
                CombatSyncPacket[] chunks = CombatSyncProtocol.SplitIntoPackets(
                    CombatSyncProtocol.PacketDeathRecaps,
                    _ledger.DeathRecapsRevision,
                    transferId,
                    data);
                int delivered = SendChunksToAllSubscribers(serverActor, chunks);
                if (delivered > 0 && _diagnostics != null)
                {
                    _diagnostics.RecordSyncSend(
                        "deathrecaps",
                        data.Length,
                        recaps.Count,
                        (Time.realtimeSinceStartup - t0) * 1000f,
                        subscriberCount);
                }
                return delivered > 0;
            }
            catch (Exception ex)
            {
                LogWarningThrottled(now, "Death recap sync broadcast failed: " + ex.Message);
                return false;
            }
        }

        private void FlushDirtyEpochsToSubscribers(Actor serverActor)
        {
            if (serverActor == null || _subscribers.Count == 0) return;
            List<PlayerEpochSnapshot> dirtyEpochs = _ledger.Epochs.ConsumeDirtySnapshots();
            if (dirtyEpochs.Count == 0) return;
            for (int i = 0; i < dirtyEpochs.Count; i++)
            {
                PlayerEpochSnapshot ep = dirtyEpochs[i];
                if (ep != null) BroadcastEpochToSubscribers(serverActor, ep);
            }
        }

        private void BroadcastEpochToSubscribers(Actor serverActor, PlayerEpochSnapshot epoch)
        {
            if (epoch == null || _subscribers.Count == 0) return;
            try
            {
                string data = CombatSyncProtocol.EncodeEpoch(epoch);
                CombatSyncPacket[] chunks = CombatSyncProtocol.SplitIntoPackets(
                    CombatSyncProtocol.PacketEpoch,
                    epoch.EpochVersion,
                    NextTransferId(),
                    data);
                SendChunksToAllSubscribers(serverActor, chunks);
            }
            catch (Exception ex)
            {
                LogWarningThrottled(Time.unscaledTime, "Epoch broadcast failed for " + epoch.PlayerKey + ": " + ex.Message);
            }
        }

        private void SendFullStateToPlayer(Actor serverActor, DewPlayer player)
        {
            if (!IsReachableRemotePlayer(player)) return;
            float now = Time.unscaledTime;
            float t0 = Time.realtimeSinceStartup;
            try
            {
                // Flush pending deltas to OTHER subscribers BEFORE capturing full snapshot.
                // If any other subscriber fails or is transiently !isReady after draining PendingDelta,
                // mark _snapshotDirty so existing subscribers never silently lose those deltas.
                if (!_snapshotDirty)
                {
                    PruneSubscribers();
                    int otherSubscribers = CountOtherSubscribers(player);
                    ScopeSnapshot[] pending = _ledger.ConsumePendingDeltas();
                    if (pending.Length > 0 && otherSubscribers > 0)
                    {
                        int delivered;
                        if (!BroadcastDeltasToSubscribers(serverActor, pending, otherSubscribers, now, player, out delivered)
                            || delivered < otherSubscribers)
                        {
                            _snapshotDirty = true;
                        }
                    }
                }

                ScopeSnapshot[] scopes = _ledger.CreateAllSnapshots();
                string data = CombatSyncProtocol.EncodeScopes(scopes);
                CombatSyncPacket[] chunks = CombatSyncProtocol.SplitIntoPackets(
                    CombatSyncProtocol.PacketSnapshot,
                    _sequence,
                    NextTransferId(),
                    data);
                SendChunksToPlayer(serverActor, player, chunks);

                if (_diagnostics != null)
                {
                    _diagnostics.RecordSyncSend(
                        "snapshot_p2p",
                        data.Length,
                        CountRows(scopes),
                        (Time.realtimeSinceStartup - t0) * 1000f,
                        1);
                }

                // Send ALL players' epochs so co-op clients also see teammates' calibrated tooltips on the Scoreboard.
                List<PlayerEpochSnapshot> allEpochs = _ledger.Epochs.ExportAllSnapshots();
                for (int i = 0; i < allEpochs.Count; i++)
                {
                    if (allEpochs[i] != null) SendEpochToPlayer(serverActor, player, allEpochs[i]);
                }

                List<EncounterRecord> encounters = _ledger.GetEncounters();
                if (encounters.Count > 0)
                {
                    string encData = CombatSyncProtocol.EncodeEncounters(encounters);
                    CombatSyncPacket[] encChunks = CombatSyncProtocol.SplitIntoPackets(
                        CombatSyncProtocol.PacketEncounters,
                        _ledger.EncountersRevision,
                        NextTransferId(),
                        encData);
                    SendChunksToPlayer(serverActor, player, encChunks);
                }

                List<DeathRecapRecord> recaps = _ledger.GetDeathRecaps();
                if (recaps.Count > 0)
                {
                    string drData = CombatSyncProtocol.EncodeDeathRecaps(recaps);
                    CombatSyncPacket[] drChunks = CombatSyncProtocol.SplitIntoPackets(
                        CombatSyncProtocol.PacketDeathRecaps,
                        _ledger.DeathRecapsRevision,
                        NextTransferId(),
                        drData);
                    SendChunksToPlayer(serverActor, player, drChunks);
                }
            }
            catch (Exception ex)
            {
                LogWarningThrottled(now, "Point-to-point snapshot failed: " + ex.Message);
            }
        }

        private void SendEpochToPlayer(Actor serverActor, DewPlayer player, PlayerEpochSnapshot epoch)
        {
            if (!IsReachableRemotePlayer(player) || epoch == null) return;
            try
            {
                string data = CombatSyncProtocol.EncodeEpoch(epoch);
                CombatSyncPacket[] chunks = CombatSyncProtocol.SplitIntoPackets(
                    CombatSyncProtocol.PacketEpoch,
                    epoch.EpochVersion,
                    NextTransferId(),
                    data);
                SendChunksToPlayer(serverActor, player, chunks);
            }
            catch (Exception ex)
            {
                LogWarningThrottled(Time.unscaledTime, "Epoch sync failed for " + epoch.PlayerKey + ": " + ex.Message);
            }
        }

        private void SendVersionMismatch(Actor serverActor, DewPlayer player, int clientProtocol)
        {
            if (!IsReachableRemotePlayer(player)) return;
            float now = Time.unscaledTime;
            float lastNotified;
            if (_mismatchNotifiedAt.TryGetValue(player.netId, out lastNotified)
                && (now - lastNotified) < VersionMismatchCooldownSeconds)
            {
                return;
            }
            _mismatchNotifiedAt[player.netId] = now;

            try
            {
                CombatSyncPacket packet = new CombatSyncPacket();
                packet.protocol = CombatSyncProtocol.ProtocolVersion;
                packet.kind = CombatSyncProtocol.PacketVersionMismatch;
                packet.sequence = 0;
                packet.transferId = 0;
                packet.chunkIndex = 0;
                packet.chunkCount = 1;
                packet.data = CombatSyncProtocol.ProtocolVersion.ToString();
                serverActor.CustomRpc_SendMessageToClient(player, packet);
                LogWarningThrottled(now, string.Format(
                    "Rejected sync client protocol v{0} (host is v{1}); sent VersionMismatch.",
                    clientProtocol,
                    CombatSyncProtocol.ProtocolVersion));
            }
            catch (Exception ex)
            {
                LogWarningThrottled(now, "Failed sending VersionMismatch: " + ex.Message);
            }
        }

        private void OnClientRequest(CombatSyncRequest req, DewPlayer sender)
        {
            if (req == null || sender == null || !NetworkServer.active || sender == DewPlayer.local) return;
            Actor serverActor = GetServerActor();
            if (serverActor == null) return;

            if (req.protocol != CombatSyncProtocol.ProtocolVersion)
            {
                _subscribers.Remove(sender.netId);
                SendVersionMismatch(serverActor, sender, req.protocol);
                return;
            }

            if (IsReachableRemotePlayer(sender))
            {
                _subscribers[sender.netId] = sender;
                _ledger.TrackPendingDeltas = true;
                if (_subscribers.Count != _lastSubscriberCount)
                {
                    _lastSubscriberCount = _subscribers.Count;
                    if (_diagnostics != null) _diagnostics.SetRemoteClientCount(_lastSubscriberCount);
                }
            }

            if (req.kind == CombatSyncProtocol.ReqHello || req.kind == CombatSyncProtocol.ReqFullSnapshot)
            {
                SendFullStateToPlayer(serverActor, sender);
            }
            else if (req.kind == CombatSyncProtocol.ReqPlayerEpoch)
            {
                List<PlayerEpochSnapshot> allEpochs = _ledger.Epochs.ExportAllSnapshots();
                for (int i = 0; i < allEpochs.Count; i++)
                {
                    if (allEpochs[i] != null) SendEpochToPlayer(serverActor, sender, allEpochs[i]);
                }
            }
        }

        private void OnServerPacket(CombatSyncPacket packet)
        {
            if (packet == null) return;
            float now = Time.unscaledTime;

            if (packet.kind == CombatSyncProtocol.PacketVersionMismatch
                || packet.protocol != CombatSyncProtocol.ProtocolVersion)
            {
                if (!_versionMismatchDetected)
                {
                    _versionMismatchDetected = true;
                    _reassembler.Clear();
                    string msg = string.Format(
                        Loc.T(
                            "多人同步版本不匹配（本地 v{0} / 房主 v{1}），请更新 Mod。",
                            "Multiplayer sync version mismatch (local v{0} / host v{1}); please update mod."),
                        CombatSyncProtocol.ProtocolVersion,
                        packet.protocol);
                    _setStatus(msg);
                    Debug.LogWarning("[ShapeOfDreamsSkillControl] " + msg);
                }
                return;
            }

            float t0 = Time.realtimeSinceStartup;
            try
            {
                string completeData;
                if (!_reassembler.TryAccept(packet, now, out completeData))
                {
                    return;
                }

                if (packet.kind == CombatSyncProtocol.PacketSnapshot)
                {
                    ScopeSnapshot[] scopes = CombatSyncProtocol.DecodeScopes(completeData);
                    for (int i = 0; i < scopes.Length; i++)
                    {
                        if (scopes[i] != null && scopes[i].Summary != null && ScopeKeys.IsValid(scopes[i].Summary.Scope))
                        {
                            _ledger.ReplaceRemoteScope(scopes[i].Summary.Scope, scopes[i]);
                        }
                    }
                    _lastReceivedSequence = Math.Max(0L, packet.sequence);
                    _hasSnapshot = true;
                    _consecutiveRejects = 0;
                    _rejectBackoffUntil = 0f;
                    _helloAttempts = 0;
                    _setStatus(Loc.T("多人战斗统计已同步。", "Multiplayer combat ledger synced."));
                    if (_diagnostics != null)
                    {
                        _diagnostics.RecordSyncReceive(
                            "snapshot",
                            completeData.Length,
                            CountRows(scopes),
                            (Time.realtimeSinceStartup - t0) * 1000f);
                    }
                }
                else if (packet.kind == CombatSyncProtocol.PacketDelta)
                {
                    if (!_hasSnapshot || packet.sequence != _lastReceivedSequence + 1)
                    {
                        // Recover from ANY sequence mismatch (including lower sequence after host restart/migration),
                        // with backoff cooldown so > MaxConsecutiveRejects never permanently deadlocks sync.
                        if (_consecutiveRejects < MaxConsecutiveRejects)
                        {
                            _consecutiveRejects++;
                            RequestFullSnapshot(false);
                            if (_consecutiveRejects >= MaxConsecutiveRejects)
                            {
                                _rejectBackoffUntil = now + RejectRecoveryCooldownSeconds;
                            }
                        }
                        else if (now >= _rejectBackoffUntil)
                        {
                            _consecutiveRejects = 1;
                            _rejectBackoffUntil = now + RejectRecoveryCooldownSeconds;
                            RequestFullSnapshot(false);
                        }
                        return;
                    }
                    ScopeSnapshot[] deltas = CombatSyncProtocol.DecodeScopes(completeData);
                    _ledger.ApplyRemoteDeltas(deltas);
                    _lastReceivedSequence = packet.sequence;
                    _consecutiveRejects = 0;
                    _rejectBackoffUntil = 0f;
                    if (_diagnostics != null)
                    {
                        _diagnostics.RecordSyncReceive(
                            "delta",
                            completeData.Length,
                            CountRows(deltas),
                            (Time.realtimeSinceStartup - t0) * 1000f);
                    }
                }
                else if (packet.kind == CombatSyncProtocol.PacketEpoch)
                {
                    _ledger.Epochs.ApplyRemoteEpoch(CombatSyncProtocol.DecodeEpoch(completeData));
                    _consecutiveRejects = 0;
                    _rejectBackoffUntil = 0f;
                }
                else if (packet.kind == CombatSyncProtocol.PacketEncounters)
                {
                    List<EncounterRecord> encounters = CombatSyncProtocol.DecodeEncounters(completeData);
                    _ledger.ApplyRemoteEncounters(encounters);
                    _consecutiveRejects = 0;
                    _rejectBackoffUntil = 0f;
                    if (_diagnostics != null)
                    {
                        _diagnostics.RecordSyncReceive(
                            "encounters",
                            completeData.Length,
                            encounters.Count,
                            (Time.realtimeSinceStartup - t0) * 1000f);
                    }
                }
                else if (packet.kind == CombatSyncProtocol.PacketDeathRecaps)
                {
                    List<DeathRecapRecord> recaps = CombatSyncProtocol.DecodeDeathRecaps(completeData);
                    _ledger.ApplyRemoteDeathRecaps(recaps);
                    _consecutiveRejects = 0;
                    _rejectBackoffUntil = 0f;
                    if (_diagnostics != null)
                    {
                        _diagnostics.RecordSyncReceive(
                            "deathrecaps",
                            completeData.Length,
                            recaps.Count,
                            (Time.realtimeSinceStartup - t0) * 1000f);
                    }
                }
            }
            catch (Exception ex)
            {
                _consecutiveRejects++;
                LogWarningThrottled(now, "Sync packet rejected (#" + _consecutiveRejects + "): " + ex.Message);
                if (!_versionMismatchDetected)
                {
                    if (_consecutiveRejects <= MaxConsecutiveRejects)
                    {
                        RequestFullSnapshot(false);
                        if (_consecutiveRejects == MaxConsecutiveRejects)
                        {
                            _rejectBackoffUntil = now + RejectRecoveryCooldownSeconds;
                        }
                    }
                    else if (now >= _rejectBackoffUntil)
                    {
                        _rejectBackoffUntil = now + RejectRecoveryCooldownSeconds;
                        RequestFullSnapshot(false);
                    }
                }
            }
        }

        private void SendHello(float now)
        {
            if (!NetworkClient.active || !NetworkClient.ready || _versionMismatchDetected) return;
            Actor serverActor = GetServerActor();
            if (serverActor == null) return;
            if (_helloSent && now - _lastRequestTime < 1.5f) return;

            _lastRequestTime = now;
            _helloSent = true;
            _helloAttempts++;
            try
            {
                CombatSyncRequest req = new CombatSyncRequest();
                req.protocol = CombatSyncProtocol.ProtocolVersion;
                req.kind = CombatSyncProtocol.ReqHello;
                req.lastSequence = _lastReceivedSequence;
                serverActor.CustomRpc_SendMessageToServer(req);
            }
            catch (Exception ex)
            {
                _helloSent = false;
                LogWarningThrottled(now, "Sync hello failed: " + ex.Message);
            }
        }

        private void RequestFullSnapshot(bool forceImmediate)
        {
            if (!NetworkClient.active || !NetworkClient.ready || _versionMismatchDetected) return;
            Actor serverActor = GetServerActor();
            float now = Time.unscaledTime;
            if (serverActor == null || (!forceImmediate && now - _lastRequestTime < 1.5f)) return;

            _lastRequestTime = now;
            try
            {
                CombatSyncRequest req = new CombatSyncRequest();
                req.protocol = CombatSyncProtocol.ProtocolVersion;
                req.kind = CombatSyncProtocol.ReqFullSnapshot;
                req.lastSequence = _lastReceivedSequence;
                serverActor.CustomRpc_SendMessageToServer(req);
            }
            catch (Exception ex)
            {
                LogWarningThrottled(now, "RequestSnapshot failed: " + ex.Message);
            }
        }

        private void TrySendPendingEpochRequest(float now)
        {
            if (!_pendingEpochRequest || !NetworkClient.active || !NetworkClient.ready || _versionMismatchDetected) return;
            if (now - _lastEpochRequestTime < EpochRequestThrottleSeconds) return;

            Actor serverActor = GetServerActor();
            if (serverActor == null) return;

            _pendingEpochRequest = false;
            _lastEpochRequestTime = now;
            try
            {
                CombatSyncRequest req = new CombatSyncRequest();
                req.protocol = CombatSyncProtocol.ProtocolVersion;
                req.kind = CombatSyncProtocol.ReqPlayerEpoch;
                req.lastSequence = _lastReceivedSequence;
                serverActor.CustomRpc_SendMessageToServer(req);
            }
            catch (Exception ex)
            {
                LogWarningThrottled(now, "RequestPlayerEpoch failed: " + ex.Message);
            }
        }

        private void EnsureServerHandler()
        {
            Actor actor = GetServerActor();
            if (actor == null || ReferenceEquals(actor, _serverRegisteredActor)) return;
            UnregisterServer();
            ResetServerSessionState();
            try
            {
                actor.CustomRpc_RegisterServerMessageHandler<CombatSyncRequest>(typeof(CombatSyncRequest).Name, OnClientRequest);
                _serverRegisteredActor = actor;
            }
            catch (Exception ex)
            {
                LogWarningThrottled(Time.unscaledTime, "Server sync handler registration failed: " + ex.Message);
            }
        }

        private void UnregisterServer()
        {
            if (_serverRegisteredActor != null)
            {
                try
                {
                    _serverRegisteredActor.CustomRpc_UnregisterServerMessageHandler<CombatSyncRequest>(OnClientRequest);
                }
                catch (Exception ex)
                {
                    LogWarningThrottled(Time.unscaledTime, "Server sync handler unregister failed: " + ex.Message);
                }
                _serverRegisteredActor = null;
            }
        }

        private void EnsureClientHandler()
        {
            float now = Time.unscaledTime;
            Actor actor = GetServerActor();
            if (actor == null) return;
            if (ReferenceEquals(actor, _clientRegisteredActor)) return;
            if (now - _lastRegisterAttempt < 1.5f) return;

            _lastRegisterAttempt = now;
            UnregisterClient();
            // New serverActor (connect, reconnect, RestartSession, or host migration): wipe stale client state!
            ResetClientState(true);
            try
            {
                actor.CustomRpc_RegisterClientMessageHandler<CombatSyncPacket>(OnServerPacket);
                _clientRegisteredActor = actor;
                _setStatus(Loc.T("已连接房主，正在拉取实时账本。", "Connected to host; requesting live ledger."));
                if (NetworkClient.ready)
                {
                    SendHello(now);
                }
            }
            catch (Exception ex)
            {
                LogWarningThrottled(now, "Client sync handler registration failed: " + ex.Message);
            }
        }

        private void UnregisterClient()
        {
            if (_clientRegisteredActor != null)
            {
                try
                {
                    _clientRegisteredActor.CustomRpc_UnregisterClientMessageHandler<CombatSyncPacket>(OnServerPacket);
                }
                catch (Exception ex)
                {
                    LogWarningThrottled(Time.unscaledTime, "Client sync handler unregister failed: " + ex.Message);
                }
                _clientRegisteredActor = null;
            }
        }

        private void ResetClientState(bool clearLedger)
        {
            _hasSnapshot = false;
            _lastReceivedSequence = 0;
            _helloSent = false;
            _helloAttempts = 0;
            _versionMismatchDetected = false;
            _consecutiveRejects = 0;
            _rejectBackoffUntil = 0f;
            _pendingEpochRequest = false;
            _lastRequestTime = -100f;
            _lastEpochRequestTime = -100f;
            _reassembler.Clear();
            if (clearLedger)
            {
                _ledger.ClearRemoteState();
            }
        }

        private void ResetServerSessionState()
        {
            _subscribers.Clear();
            _mismatchNotifiedAt.Clear();
            _lastSubscriberCount = -1;
            _lastSyncedEncountersRev = -1;
            _lastSyncedDeathRecapsRev = -1;
            _snapshotDirty = false;
            _consecutiveSendErrors = 0;
            _nextAllowedSendTime = 0f;
            _ledger.TrackPendingDeltas = false;
            if (_diagnostics != null) _diagnostics.SetRemoteClientCount(0);
        }

        private int SendChunksToAllSubscribers(Actor serverActor, CombatSyncPacket[] chunks)
        {
            return SendChunksToAllSubscribers(serverActor, chunks, null);
        }

        private int SendChunksToAllSubscribers(Actor serverActor, CombatSyncPacket[] chunks, DewPlayer excludePlayer)
        {
            if (chunks == null || chunks.Length == 0 || _subscribers.Count == 0) return 0;
            int delivered = 0;
            Exception firstError = null;
            foreach (KeyValuePair<uint, DewPlayer> kv in _subscribers)
            {
                DewPlayer p = kv.Value;
                if (p == excludePlayer || !IsReachableRemotePlayer(p)) continue;
                try
                {
                    SendChunksToPlayer(serverActor, p, chunks);
                    delivered++;
                }
                catch (Exception ex)
                {
                    if (firstError == null) firstError = ex;
                }
            }
            if (delivered == 0 && firstError != null)
            {
                throw firstError;
            }
            return delivered;
        }

        private static void SendChunksToPlayer(Actor serverActor, DewPlayer player, CombatSyncPacket[] chunks)
        {
            for (int i = 0; i < chunks.Length; i++)
            {
                serverActor.CustomRpc_SendMessageToClient(player, chunks[i]);
            }
        }

        private int PruneSubscribers()
        {
            if (_subscribers.Count == 0) return 0;
            _pruneScratch.Clear();
            foreach (KeyValuePair<uint, DewPlayer> kv in _subscribers)
            {
                if (!IsReachableRemotePlayer(kv.Value))
                {
                    _pruneScratch.Add(kv.Key);
                }
            }
            for (int i = 0; i < _pruneScratch.Count; i++)
            {
                _subscribers.Remove(_pruneScratch[i]);
            }
            return _subscribers.Count;
        }

        private int CountOtherSubscribers(DewPlayer excludePlayer)
        {
            int count = 0;
            foreach (KeyValuePair<uint, DewPlayer> kv in _subscribers)
            {
                if (kv.Value != null && kv.Value != excludePlayer) count++;
            }
            return count;
        }

        private static bool IsReachableRemotePlayer(DewPlayer player)
        {
            if (player == null || player == DewPlayer.local) return false;
            try
            {
                if (player.connectionToClient == null || !player.connectionToClient.isReady) return false;
                if (DewPlayer.gamePlayers != null && !DewPlayer.gamePlayers.Contains(player)) return false;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private void RecordSendFailure(float now, string message)
        {
            _consecutiveSendErrors = Math.Min(_consecutiveSendErrors + 1, 6);
            float backoff = Math.Min(MaxSendBackoffSeconds, (float)(1 << (_consecutiveSendErrors - 1)));
            _nextAllowedSendTime = now + backoff;
            _lastDeltaSent = now;
            LogWarningThrottled(now, message + " (backoff " + backoff.ToString("0") + "s)");
        }

        private void ResetSendBackoff()
        {
            _consecutiveSendErrors = 0;
            _nextAllowedSendTime = 0f;
        }

        private void LogWarningThrottled(float now, string message)
        {
            if (now - _lastWarnLogTime < 2f) return;
            _lastWarnLogTime = now;
            Debug.LogWarning("[ShapeOfDreamsSkillControl] " + message);
        }

        private int NextTransferId()
        {
            int id = _nextTransferId++;
            if (id <= 0)
            {
                id = 1;
                _nextTransferId = 2;
            }
            return id;
        }

        private static Actor GetServerActor()
        {
            try { return ActorManager.instance == null ? null : ActorManager.instance.serverActor; }
            catch { return null; }
        }

        private static int CountRows(ScopeSnapshot[] scopes)
        {
            int c = 0;
            if (scopes == null) return 0;
            for (int i = 0; i < scopes.Length; i++)
            {
                if (scopes[i] == null) continue;
                c += scopes[i].Damage.Count + scopes[i].Slots.Count + scopes[i].Modifiers.Count + scopes[i].Support.Count;
            }
            return c;
        }
    }
}
