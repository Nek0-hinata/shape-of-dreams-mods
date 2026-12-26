using System;
using System.Collections.Generic;
using Mirror;
using UnityEngine;
using ShapeOfDreamsDreamPact.Core;

namespace ShapeOfDreamsDreamPact.Network
{
    public struct DreamPactClientMsg
    {
        public string payload;
    }

    public struct DreamPactServerMsg
    {
        public string payload;
    }

    /// <summary>
    /// Opt-in CustomRpc transport over ActorManager.instance.serverActor.
    /// Sends ZERO packets to vanilla clients; handles Host handshake (Modded Host detection for Quick Dismantle),
    /// Quick Dismantle requests, and live client Merchant UI open state for Rift Readiness.
    /// </summary>
    internal sealed class PactSyncService : IDisposable
    {
        private readonly Func<ModConfig> _getConfig;
        private readonly Dictionary<string, bool> _remoteShopUiOpen = new Dictionary<string, bool>(StringComparer.Ordinal);
        private readonly HashSet<string> _moddedSubscribers = new HashSet<string>(StringComparer.Ordinal);

        private Actor _serverActor;
        private Actor _clientActor;
        private float _lastHelloSentAt = -100f;
        private float _lastShopSendAt = -100f;
        private bool _lastLocalShopOpen;
        private bool _hostHasDreamPact;
        private bool _hostAllowsQuickDismantle;

        public event Action<DewPlayer, bool, HeroSkillLocation, int, uint> QuickDismantleRequested;

        public bool HostSupportsQuickDismantle
        {
            get
            {
                ModConfig cfg = _getConfig();
                if (NetworkServer.active || !NetworkClient.active)
                {
                    if (ShapeOfDreamsDreamPact.IsHostingCrossPlayLobbySafe()) return false;
                    return cfg != null && !cfg.Data.PureClientCrossPlayMode && cfg.Data.InInventoryDismantleHostEnabled;
                }
                return _hostHasDreamPact && _hostAllowsQuickDismantle;
            }
        }

        public bool IsConnectedToModdedHost
        {
            get { return NetworkServer.active || _hostHasDreamPact; }
        }

        public PactSyncService(Func<ModConfig> getConfig)
        {
            _getConfig = getConfig;
        }

        public void Dispose()
        {
            UnregisterServer();
            UnregisterClient();
            _remoteShopUiOpen.Clear();
            _moddedSubscribers.Clear();
            _hostHasDreamPact = false;
            _hostAllowsQuickDismantle = false;
        }

        public bool IsPlayerModdedClient(string playerGuid)
        {
            return !string.IsNullOrEmpty(playerGuid) && _moddedSubscribers.Contains(playerGuid);
        }

        public bool TryGetReportedShopUiOpen(string playerGuid, out bool isOpen)
        {
            isOpen = false;
            if (string.IsNullOrEmpty(playerGuid) || !_moddedSubscribers.Contains(playerGuid)) return false;
            return _remoteShopUiOpen.TryGetValue(playerGuid, out isOpen);
        }

        public void Update()
        {
            if (NetworkServer.active)
            {
                UnregisterClient();
                _hostHasDreamPact = true;
                ModConfig cfg = _getConfig();
                _hostAllowsQuickDismantle = cfg != null
                    && !cfg.Data.PureClientCrossPlayMode
                    && cfg.Data.InInventoryDismantleHostEnabled
                    && !ShapeOfDreamsDreamPact.IsHostingCrossPlayLobbySafe();
                EnsureServerHandler();
                return;
            }

            UnregisterServer();
            if (!NetworkClient.active)
            {
                UnregisterClient();
                _hostHasDreamPact = false;
                _hostAllowsQuickDismantle = false;
                return;
            }

            EnsureClientHandler();
            if (_clientActor != null && NetworkClient.ready)
            {
                float now = Time.unscaledTime;
                if (!_hostHasDreamPact && now - _lastHelloSentAt >= 6.0f)
                {
                    SendHello(now);
                }
                if (_hostHasDreamPact && now - _lastShopSendAt >= 0.4f)
                {
                    bool shopOpen = IsLocalMerchantWindowOpen();
                    if (shopOpen != _lastLocalShopOpen)
                    {
                        _lastLocalShopOpen = shopOpen;
                        _lastShopSendAt = now;
                        SendClientShopState(shopOpen);
                    }
                }
            }
        }

        public bool RequestRemoteQuickDismantle(bool isGem, HeroSkillLocation slot, int gemIndex, uint expectedNetId)
        {
            if (!NetworkClient.active || NetworkServer.active || !_hostHasDreamPact || !_hostAllowsQuickDismantle)
            {
                return false;
            }
            Actor actor = GetServerActor();
            if (actor == null) return false;
            try
            {
                PactRpcEnvelope env = new PactRpcEnvelope();
                env.Kind = PactRpcKind.QuickDismantleRequest;
                env.FlagA = isGem;
                env.IntA = (int)slot;
                env.IntB = gemIndex;
                env.NetId = expectedNetId;
                DreamPactClientMsg msg = new DreamPactClientMsg();
                msg.payload = PactProtocolCodec.EncodeRpc(env);
                actor.CustomRpc_SendMessageToServer(msg);
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[DreamPact] Failed to send QuickDismantle RPC: " + ex.Message);
                return false;
            }
        }

        private void EnsureServerHandler()
        {
            Actor actor = GetServerActor();
            if (actor == null || ReferenceEquals(actor, _serverActor)) return;
            UnregisterServer();
            _remoteShopUiOpen.Clear();
            _moddedSubscribers.Clear();
            try
            {
                actor.CustomRpc_RegisterServerMessageHandler<DreamPactClientMsg>(typeof(DreamPactClientMsg).Name, OnServerReceive);
                _serverActor = actor;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[DreamPact] Server CustomRpc register failed: " + ex.Message);
            }
        }

        private void UnregisterServer()
        {
            if (_serverActor != null)
            {
                try { _serverActor.CustomRpc_UnregisterServerMessageHandler<DreamPactClientMsg>(OnServerReceive); }
                catch { }
                _serverActor = null;
            }
        }

        private void EnsureClientHandler()
        {
            Actor actor = GetServerActor();
            if (actor == null || ReferenceEquals(actor, _clientActor)) return;
            UnregisterClient();
            _hostHasDreamPact = false;
            _hostAllowsQuickDismantle = false;
            _lastLocalShopOpen = false;
            try
            {
                actor.CustomRpc_RegisterClientMessageHandler<DreamPactServerMsg>(OnClientReceive);
                _clientActor = actor;
                if (NetworkClient.ready) SendHello(Time.unscaledTime);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[DreamPact] Client CustomRpc register failed: " + ex.Message);
            }
        }

        private void UnregisterClient()
        {
            if (_clientActor != null)
            {
                try { _clientActor.CustomRpc_UnregisterClientMessageHandler<DreamPactServerMsg>(OnClientReceive); }
                catch { }
                _clientActor = null;
            }
        }

        private void SendHello(float now)
        {
            _lastHelloSentAt = now;
            Actor actor = GetServerActor();
            if (actor == null) return;
            try
            {
                PactRpcEnvelope env = new PactRpcEnvelope();
                env.Kind = PactRpcKind.Hello;
                DreamPactClientMsg msg = new DreamPactClientMsg();
                msg.payload = PactProtocolCodec.EncodeRpc(env);
                actor.CustomRpc_SendMessageToServer(msg);
            }
            catch
            {
            }
        }

        private void SendClientShopState(bool isOpen)
        {
            Actor actor = GetServerActor();
            if (actor == null) return;
            try
            {
                PactRpcEnvelope env = new PactRpcEnvelope();
                env.Kind = PactRpcKind.ClientShopState;
                env.FlagA = isOpen;
                DreamPactClientMsg msg = new DreamPactClientMsg();
                msg.payload = PactProtocolCodec.EncodeRpc(env);
                actor.CustomRpc_SendMessageToServer(msg);
            }
            catch
            {
            }
        }

        private void OnServerReceive(DreamPactClientMsg msg, DewPlayer sender)
        {
            if (!NetworkServer.active || sender == null) return;
            PactRpcEnvelope env;
            if (!PactProtocolCodec.TryDecodeRpc(msg.payload, out env)) return;

            string guid = sender.guid ?? string.Empty;
            if (!string.IsNullOrEmpty(guid)) _moddedSubscribers.Add(guid);

            if (env.Kind == PactRpcKind.Hello)
            {
                ModConfig cfg = _getConfig();
                bool allowDismantle = cfg != null
                    && !cfg.Data.PureClientCrossPlayMode
                    && cfg.Data.InInventoryDismantleHostEnabled
                    && !ShapeOfDreamsDreamPact.IsHostingCrossPlayLobbySafe();
                SendToClient(sender, new PactRpcEnvelope
                {
                    Kind = PactRpcKind.HelloAck,
                    FlagA = allowDismantle
                });
            }
            else if (env.Kind == PactRpcKind.ClientShopState)
            {
                if (!string.IsNullOrEmpty(guid))
                {
                    _remoteShopUiOpen[guid] = env.FlagA;
                }
            }
            else if (env.Kind == PactRpcKind.QuickDismantleRequest)
            {
                Action<DewPlayer, bool, HeroSkillLocation, int, uint> handler = QuickDismantleRequested;
                if (handler != null)
                {
                    handler(sender, env.FlagA, (HeroSkillLocation)env.IntA, env.IntB, env.NetId);
                }
            }
        }

        private void OnClientReceive(DreamPactServerMsg msg)
        {
            PactRpcEnvelope env;
            if (!PactProtocolCodec.TryDecodeRpc(msg.payload, out env)) return;
            if (env.Kind == PactRpcKind.HelloAck)
            {
                _hostHasDreamPact = true;
                _hostAllowsQuickDismantle = env.FlagA;
            }
        }

        private void SendToClient(DewPlayer target, PactRpcEnvelope env)
        {
            Actor actor = GetServerActor();
            if (actor == null || target == null) return;
            try
            {
                DreamPactServerMsg msg = new DreamPactServerMsg();
                msg.payload = PactProtocolCodec.EncodeRpc(env);
                actor.CustomRpc_SendMessageToClient(target, msg);
            }
            catch
            {
            }
        }

        private static bool IsLocalMerchantWindowOpen()
        {
            try
            {
                FloatingWindowManager fwm = ManagerBase<FloatingWindowManager>.softInstance;
                return fwm != null && fwm.currentTarget is PropEnt_Merchant_Base;
            }
            catch
            {
                return false;
            }
        }

        private static Actor GetServerActor()
        {
            ActorManager am = NetworkedManagerBase<ActorManager>.softInstance;
            return am != null ? am.serverActor : null;
        }
    }
}
