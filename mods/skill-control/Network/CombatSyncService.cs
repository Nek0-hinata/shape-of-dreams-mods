using System;
using System.Collections.Generic;
using Mirror;
using UnityEngine;

namespace ShapeOfDreamsSkillControl
{
    /// <summary>
    /// On-demand bidirectional sync service using Actor.CustomRpc_*:
    /// - Server registers CombatSyncRequest handler and serves FullSnapshot/Epoch point-to-point.
    /// - Broadcasts compact binary per-scope deltas (never cross-contaminating Run/Map/Room).
    /// - Pushes PlayerEpochSnapshot directly to each remote player so clients enjoy host-parity predictions.
    /// </summary>
    internal sealed class CombatSyncService : IDisposable
    {
        private readonly CombatLedger _ledger;
        private readonly Func<ModConfig> _config;
        private readonly Action<string> _setStatus;
        private readonly ModDiagnostics _diagnostics;

        private Actor _serverRegisteredActor;
        private Actor _clientRegisteredActor;
        private float _lastRegisterAttempt;
        private float _lastDeltaSent;
        private float _lastRequestTime = -100f;
        private long _sequence;
        private long _lastReceivedSequence;
        private int _lastRemoteClients = -1;
        private bool _hasSnapshot;
        private bool _snapshotDirty;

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
        }

        public void Update()
        {
            if (NetworkServer.active)
            {
                UnregisterClient();
                EnsureServerHandler();
                ProcessServerTick();
                return;
            }

            UnregisterServer();
            if (NetworkClient.active)
            {
                EnsureClientHandler();
                return;
            }

            UnregisterClient();
            _hasSnapshot = false;
            _lastReceivedSequence = 0;
            _ledger.ClearRemoteData();
        }

        public void MarkDirty()
        {
            _snapshotDirty = true;
        }

        public void Dispose()
        {
            _ledger.ScopeReset -= OnScopeReset;
            UnregisterServer();
            UnregisterClient();
        }

        private void OnScopeReset()
        {
            if (NetworkServer.active)
            {
                _snapshotDirty = true;
            }
        }

        private void ProcessServerTick()
        {
            int remote = CountRemoteClients();
            if (remote != _lastRemoteClients)
            {
                _lastRemoteClients = remote;
                if (_diagnostics != null) _diagnostics.SetRemoteClientCount(remote);
                if (remote > 0) _snapshotDirty = true;
            }
            if (remote <= 0) return;

            Actor serverActor = GetServerActor();
            if (serverActor == null) return;

            float now = Time.unscaledTime;
            float interval = Mathf.Clamp(_config().MultiplayerSyncInterval, 1f, 5f);

            if (_snapshotDirty && now - _lastDeltaSent >= 0.4f)
            {
                BroadcastSnapshot(serverActor, remote, now);
                return;
            }

            if (now - _lastDeltaSent < interval) return;

            ScopeSnapshot[] deltas = _ledger.ConsumePendingDeltas();
            if (deltas.Length > 0)
            {
                SendDeltas(serverActor, deltas, remote, now);
            }

            // Push dirty player epochs point-to-point to their owning clients.
            List<PlayerEpochSnapshot> dirtyEpochs = _ledger.Epochs.ConsumeDirtySnapshots();
            if (dirtyEpochs.Count > 0 && DewPlayer.gamePlayers != null)
            {
                for (int i = 0; i < dirtyEpochs.Count; i++)
                {
                    PlayerEpochSnapshot ep = dirtyEpochs[i];
                    DewPlayer target = FindPlayerByKey(ep.PlayerKey);
                    if (target == null || target == DewPlayer.local) continue;
                    SendEpochToPlayer(serverActor, target, ep);
                }
            }
        }

        private void BroadcastSnapshot(Actor serverActor, int remote, float now)
        {
            float t0 = Time.realtimeSinceStartup;
            try
            {
                ScopeSnapshot[] scopes = _ledger.CreateAllSnapshots();
                string data = CombatSyncProtocol.EncodeScopes(scopes);
                CombatSyncPacket packet = new CombatSyncPacket();
                packet.protocol = CombatSyncProtocol.ProtocolVersion;
                packet.kind = CombatSyncProtocol.PacketSnapshot;
                packet.sequence = ++_sequence;
                packet.data = data;
                serverActor.CustomRpc_SendMessageToAllClients(packet);
                _ledger.ConsumePendingDeltas(); // cleared by full snapshot
                _snapshotDirty = false;
                _lastDeltaSent = now;
                if (_diagnostics != null)
                {
                    _diagnostics.RecordSyncSend("snapshot", data.Length, CountRows(scopes), (Time.realtimeSinceStartup - t0) * 1000f, remote);
                }
            }
            catch (Exception ex)
            {
                _lastDeltaSent = now;
                Debug.LogWarning("[ShapeOfDreamsSkillControl] Snapshot broadcast failed: " + ex.Message);
            }
        }

        private void SendSnapshotToPlayer(Actor serverActor, DewPlayer player)
        {
            if (player == null || player == DewPlayer.local) return;
            try
            {
                ScopeSnapshot[] scopes = _ledger.CreateAllSnapshots();
                string data = CombatSyncProtocol.EncodeScopes(scopes);
                CombatSyncPacket packet = new CombatSyncPacket();
                packet.protocol = CombatSyncProtocol.ProtocolVersion;
                packet.kind = CombatSyncProtocol.PacketSnapshot;
                packet.sequence = _sequence;
                packet.data = data;
                serverActor.CustomRpc_SendMessageToClient(player, packet);

                PlayerEpochSnapshot ep = _ledger.Epochs.GetSnapshot(IdentityResolver.PlayerKey(player));
                if (ep != null)
                {
                    SendEpochToPlayer(serverActor, player, ep);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ShapeOfDreamsSkillControl] Point-to-point snapshot failed: " + ex.Message);
            }
        }

        private void SendDeltas(Actor serverActor, ScopeSnapshot[] deltas, int remote, float now)
        {
            float t0 = Time.realtimeSinceStartup;
            try
            {
                string data = CombatSyncProtocol.EncodeScopes(deltas);
                CombatSyncPacket packet = new CombatSyncPacket();
                packet.protocol = CombatSyncProtocol.ProtocolVersion;
                packet.kind = CombatSyncProtocol.PacketDelta;
                packet.sequence = ++_sequence;
                packet.data = data;
                serverActor.CustomRpc_SendMessageToAllClients(packet);
                _lastDeltaSent = now;
                if (_diagnostics != null)
                {
                    _diagnostics.RecordSyncSend("delta", data.Length, CountRows(deltas), (Time.realtimeSinceStartup - t0) * 1000f, remote);
                }
            }
            catch (Exception ex)
            {
                _lastDeltaSent = now;
                Debug.LogWarning("[ShapeOfDreamsSkillControl] Delta sync failed: " + ex.Message);
            }
        }

        private void SendEpochToPlayer(Actor serverActor, DewPlayer player, PlayerEpochSnapshot epoch)
        {
            try
            {
                CombatSyncPacket packet = new CombatSyncPacket();
                packet.protocol = CombatSyncProtocol.ProtocolVersion;
                packet.kind = CombatSyncProtocol.PacketEpoch;
                packet.sequence = epoch.EpochVersion;
                packet.data = CombatSyncProtocol.EncodeEpoch(epoch);
                serverActor.CustomRpc_SendMessageToClient(player, packet);
            }
            catch
            {
            }
        }

        private void OnClientRequest(CombatSyncRequest req, DewPlayer sender)
        {
            if (req == null || sender == null || !NetworkServer.active) return;
            Actor serverActor = GetServerActor();
            if (serverActor == null) return;

            if (req.kind == CombatSyncProtocol.ReqFullSnapshot)
            {
                SendSnapshotToPlayer(serverActor, sender);
            }
            else if (req.kind == CombatSyncProtocol.ReqPlayerEpoch)
            {
                PlayerEpochSnapshot ep = _ledger.Epochs.GetSnapshot(IdentityResolver.PlayerKey(sender));
                if (ep != null) SendEpochToPlayer(serverActor, sender, ep);
            }
        }

        private void OnServerPacket(CombatSyncPacket packet)
        {
            if (packet == null || packet.protocol != CombatSyncProtocol.ProtocolVersion) return;
            float t0 = Time.realtimeSinceStartup;
            try
            {
                if (packet.kind == CombatSyncProtocol.PacketSnapshot)
                {
                    ScopeSnapshot[] scopes = CombatSyncProtocol.DecodeScopes(packet.data);
                    for (int i = 0; i < scopes.Length; i++)
                    {
                        if (scopes[i] != null && scopes[i].Summary != null && ScopeKeys.IsValid(scopes[i].Summary.Scope))
                        {
                            _ledger.ReplaceRemoteScope(scopes[i].Summary.Scope, scopes[i]);
                        }
                    }
                    _lastReceivedSequence = Math.Max(0L, packet.sequence);
                    _hasSnapshot = true;
                    _setStatus(Loc.T("多人战斗统计已同步。", "Multiplayer combat ledger synced."));
                    if (_diagnostics != null)
                    {
                        _diagnostics.RecordSyncReceive("snapshot", packet.data.Length, CountRows(scopes), (Time.realtimeSinceStartup - t0) * 1000f);
                    }
                }
                else if (packet.kind == CombatSyncProtocol.PacketDelta)
                {
                    if (!_hasSnapshot || packet.sequence != _lastReceivedSequence + 1)
                    {
                        if (packet.sequence > _lastReceivedSequence)
                        {
                            RequestSnapshot();
                        }
                        return;
                    }
                    ScopeSnapshot[] deltas = CombatSyncProtocol.DecodeScopes(packet.data);
                    _ledger.ApplyRemoteDeltas(deltas);
                    _lastReceivedSequence = packet.sequence;
                    if (_diagnostics != null)
                    {
                        _diagnostics.RecordSyncReceive("delta", packet.data.Length, CountRows(deltas), (Time.realtimeSinceStartup - t0) * 1000f);
                    }
                }
                else if (packet.kind == CombatSyncProtocol.PacketEpoch)
                {
                    PlayerEpochSnapshot ep = CombatSyncProtocol.DecodeEpoch(packet.data);
                    _ledger.Epochs.ApplyRemoteEpoch(ep);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ShapeOfDreamsSkillControl] Sync packet rejected: " + ex.Message);
                RequestSnapshot();
            }
        }

        private void RequestSnapshot()
        {
            Actor serverActor = GetServerActor();
            if (serverActor == null || Time.unscaledTime - _lastRequestTime < 1.5f) return;
            _lastRequestTime = Time.unscaledTime;
            try
            {
                CombatSyncRequest req = new CombatSyncRequest();
                req.protocol = CombatSyncProtocol.ProtocolVersion;
                req.kind = CombatSyncProtocol.ReqFullSnapshot;
                req.lastSequence = _lastReceivedSequence;
                serverActor.CustomRpc_SendMessageToServer(req);
            }
            catch
            {
            }
        }

        private void EnsureServerHandler()
        {
            Actor actor = GetServerActor();
            if (actor == null || ReferenceEquals(actor, _serverRegisteredActor)) return;
            UnregisterServer();
            try
            {
                actor.CustomRpc_RegisterServerMessageHandler<CombatSyncRequest>(typeof(CombatSyncRequest).Name, OnClientRequest);
                _serverRegisteredActor = actor;
            }
            catch
            {
            }
        }

        private void UnregisterServer()
        {
            if (_serverRegisteredActor == null) return;
            try { _serverRegisteredActor.CustomRpc_UnregisterServerMessageHandler<CombatSyncRequest>(OnClientRequest); } catch { }
            _serverRegisteredActor = null;
        }

        private void EnsureClientHandler()
        {
            float now = Time.unscaledTime;
            Actor actor = GetServerActor();
            if (actor == null) return;
            if (ReferenceEquals(actor, _clientRegisteredActor))
            {
                if (!_hasSnapshot && now - _lastRequestTime >= 3f) RequestSnapshot();
                return;
            }
            if (now - _lastRegisterAttempt < 1.5f) return;
            _lastRegisterAttempt = now;
            UnregisterClient();
            try
            {
                actor.CustomRpc_RegisterClientMessageHandler<CombatSyncPacket>(OnServerPacket);
                _clientRegisteredActor = actor;
                RequestSnapshot();
                _setStatus(Loc.T("已连接房主，正在拉取实时账本。", "Connected to host; requesting live ledger."));
            }
            catch
            {
            }
        }

        private void UnregisterClient()
        {
            if (_clientRegisteredActor == null) return;
            try { _clientRegisteredActor.CustomRpc_UnregisterClientMessageHandler<CombatSyncPacket>(OnServerPacket); } catch { }
            _clientRegisteredActor = null;
        }

        private static DewPlayer FindPlayerByKey(string key)
        {
            if (DewPlayer.gamePlayers == null || string.IsNullOrEmpty(key)) return null;
            for (int i = 0; i < DewPlayer.gamePlayers.Count; i++)
            {
                DewPlayer p = DewPlayer.gamePlayers[i];
                if (p != null && IdentityResolver.PlayerKey(p) == key) return p;
            }
            return null;
        }

        private static Actor GetServerActor()
        {
            try { return ActorManager.instance == null ? null : ActorManager.instance.serverActor; }
            catch { return null; }
        }

        private static int CountRemoteClients()
        {
            try
            {
                int count = NetworkServer.connections == null ? 0 : NetworkServer.connections.Count;
                if (NetworkServer.activeHost && count > 0) count--;
                return Math.Max(0, count);
            }
            catch { return 0; }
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
