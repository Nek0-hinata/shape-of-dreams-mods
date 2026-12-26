using System;
using System.Collections.Generic;
using System.Globalization;
using Mirror;
using UnityEngine;
using ShapeOfDreamsDreamPact.Core;

namespace ShapeOfDreamsDreamPact.Escort
{
    /// <summary>
    /// Host-driven Boss Pre-Fight Ready Check using zero-client-mod ChatManager voting (1/r vs 0/wait),
    /// with a synced client banner state for modded peers.
    /// </summary>
    internal sealed class BossReadyCheckService : IDisposable
    {
        private readonly Func<ModConfig> _getConfig;
        private readonly RiftReadinessService _riftReadiness;
        private readonly JonasGuardService _jonasGuard;
        private readonly ReadyCheckSession _session = new ReadyCheckSession();

        private ZoneManager _boundZoneManager;
        private ChatManager _boundChatManager;
        private Func<EventInfoTravelToNodeInterrupt, bool> _interruptDelegate;

        private bool _hasPendingTravel;
        private EventInfoTravelToNodeInterrupt _pendingTravel;
        private bool _bypassNextInterrupt;
        private int _sessionSeq;

        public ReadyCheckSession Session
        {
            get { return _session; }
        }

        public BossReadyCheckService(
            Func<ModConfig> getConfig,
            RiftReadinessService riftReadiness,
            JonasGuardService jonasGuard)
        {
            _getConfig = getConfig;
            _riftReadiness = riftReadiness;
            _jonasGuard = jonasGuard;
            _interruptDelegate = OnTravelToNodeInterrupt;
            DewPlayer.onGamePlayerRemoved += OnPlayerRemoved;
        }

        public void Dispose()
        {
            DewPlayer.onGamePlayerRemoved -= OnPlayerRemoved;
            UnbindZoneManager();
            UnbindChatManager();
            _session.Reset();
            _hasPendingTravel = false;
        }

        public void Update()
        {
            EnsureBindings();

            if (_session.IsActive)
            {
                _session.Tick(Time.unscaledDeltaTime);
                if (NetworkServer.active && !_session.IsActive)
                {
                    FinalizeHostSession();
                }
            }
        }

        public void SubmitLocalVote(ReadyVoteChoice choice)
        {
            if (!_session.IsActive || choice == ReadyVoteChoice.Pending) return;
            DewPlayer local = DewPlayer.local;
            if (local == null) return;

            if (NetworkServer.active)
            {
                if (_session.CastVote(local.guid, choice))
                {
                    BroadcastVoteUpdate(local.playerName, local.guid, choice);
                    if (!_session.IsActive) FinalizeHostSession();
                }
                return;
            }

            try
            {
                ChatManager cm = NetworkedManagerBase<ChatManager>.softInstance;
                if (cm != null)
                {
                    cm.CmdSendChatMessage(choice == ReadyVoteChoice.Ready ? "1" : "0");
                }
            }
            catch
            {
            }
        }

        public void HostForceProceed()
        {
            if (!NetworkServer.active) return;
            if (_session.IsActive)
            {
                _session.ForcePass();
                FinalizeHostSession();
            }
            else
            {
                TriggerManualBossReadyCheck();
            }
        }

        public void TriggerManualBossReadyCheck()
        {
            if (!NetworkServer.active || _session.IsActive) return;
            List<ReadyParticipant> parts = CollectParticipants();
            if (parts.Count <= 1) return;

            ModConfig cfg = _getConfig();
            int timeout = cfg != null ? cfg.Data.BossReadyCheckTimeoutSeconds : 15;
            bool proceedOnTimeout = cfg != null && cfg.Data.BossReadyCheckProceedOnTimeout;
            _sessionSeq++;
            string sid = "boss-" + _sessionSeq;
            string label = Loc.T("首领战准备确认", "Boss Ready Check");

            _hasPendingTravel = false;
            _session.Start(sid, ReadyCheckKind.BossFight, label, parts, timeout, true, proceedOnTimeout,
                DewPlayer.local != null ? DewPlayer.local.guid : null);

            BroadcastRaw(
                string.Format(
                    Loc.T("[梦境契约] 首领战准备确认（{0}秒）：聊天输入 1/准备 就绪，或 0/等 暂停。",
                        "[DreamPact] Boss Ready Check ({0}s): type 1/r (Ready) or 0/wait (Pause)."),
                    timeout),
                PactProtocolCodec.BuildReadyStartArgs(sid, ReadyCheckKind.BossFight, timeout, label));
        }

        private bool OnTravelToNodeInterrupt(EventInfoTravelToNodeInterrupt ev)
        {
            if (!NetworkServer.active) return false;
            if (_bypassNextInterrupt)
            {
                _bypassNextInterrupt = false;
                return false;
            }

            // First check general Rift Readiness (Advisory or SoftGate)
            if (_riftReadiness != null && _riftReadiness.OnTravelInterrupt(ev))
            {
                return true;
            }

            // Second check Boss Pre-Fight Ready Check (only when multiplayer and heading to ExitBoss or new Zone)
            ModConfig cfg = _getConfig();
            if (cfg == null || cfg.Data.PureClientCrossPlayMode || !cfg.Data.BossReadyCheckEnabled || ShapeOfDreamsDreamPact.IsHostingCrossPlayLobbySafe())
            {
                return false;
            }
            if (_session.IsActive) return true;

            ZoneManager zm = NetworkedManagerBase<ZoneManager>.softInstance;
            if (zm == null) return false;

            bool isBossDestination = ev.newZone != null;
            if (!isBossDestination && ev.to >= 0 && zm.nodes != null && ev.to < zm.nodes.Count)
            {
                isBossDestination = zm.nodes[ev.to].type == WorldNodeType.ExitBoss;
            }
            if (!isBossDestination) return false;

            List<ReadyParticipant> parts = CollectParticipants();
            if (parts.Count <= 1) return false;

            _pendingTravel = ev;
            _hasPendingTravel = true;
            _sessionSeq++;
            string sid = "boss-" + _sessionSeq;
            int timeout = cfg.Data.BossReadyCheckTimeoutSeconds;
            string label = ev.newZone != null
                ? Loc.T("下一梦境/首领战", "Next World / Boss")
                : Loc.T("首领战", "Boss Encounter");

            _session.Start(sid, ReadyCheckKind.BossFight, label, parts, timeout, true, cfg.Data.BossReadyCheckProceedOnTimeout, null);

            BroadcastRaw(
                string.Format(
                    Loc.T("[梦境契约] 即将进入【{0}】！准备确认（{1}秒）：输入 1/r 就绪，0/wait 暂缓。",
                        "[DreamPact] Entering [{0}]! Ready Check ({1}s): type 1/r (Ready) or 0/wait (Hold)."),
                    label,
                    timeout),
                PactProtocolCodec.BuildReadyStartArgs(sid, ReadyCheckKind.BossFight, timeout, label));

            return true;
        }

        private void OnChatMessageReceived(ChatManager.Message msg)
        {
            // Sync modded client UI from host DP_READY_* raw notices
            if (msg.type == ChatManager.MessageType.Raw && msg.args != null && msg.args.Length > 0)
            {
                if (!NetworkServer.active)
                {
                    ApplyClientSyncFromArgs(msg.args);
                }
                return;
            }

            if (!NetworkServer.active) return;

            DewPlayer sender = ResolveChatSender(msg);
            if (sender == null) return;

            string text = ExtractChatBody(msg.content);
            if (string.IsNullOrEmpty(text)) return;

            if (_jonasGuard != null)
            {
                _jonasGuard.HandleChatMessage(sender, text);
            }

            if (_session.IsActive)
            {
                ReadyVoteChoice choice = ReadyCheckSession.ParseChatChoice(text);
                if (choice != ReadyVoteChoice.Pending && _session.CastVote(sender.guid, choice))
                {
                    BroadcastVoteUpdate(sender.playerName, sender.guid, choice);
                    if (!_session.IsActive)
                    {
                        FinalizeHostSession();
                    }
                }
            }
        }

        private void ApplyClientSyncFromArgs(string[] args)
        {
            string tag = args[0];
            if ((tag == PactProtocolCodec.ChatTagReadyStart || tag == PactProtocolCodec.ChatTagJonasVoteStart) && args.Length >= 4)
            {
                int dur;
                if (!int.TryParse(args[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out dur)) dur = 15;
                ReadyCheckKind kind = tag == PactProtocolCodec.ChatTagJonasVoteStart ? ReadyCheckKind.JonasUnlock : ReadyCheckKind.BossFight;
                _session.Start(args[1], kind, args[3], CollectParticipants(), dur, kind == ReadyCheckKind.BossFight, false, null);
            }
            else if (tag == PactProtocolCodec.ChatTagReadyVote && args.Length >= 4)
            {
                int ch;
                if (int.TryParse(args[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out ch))
                {
                    _session.CastVote(args[2], (ReadyVoteChoice)ch);
                }
            }
            else if (tag == PactProtocolCodec.ChatTagReadyEnd || tag == PactProtocolCodec.ChatTagJonasVoteEnd)
            {
                _session.Reset();
            }
        }

        private void BroadcastVoteUpdate(string voterName, string voterGuid, ReadyVoteChoice choice)
        {
            string line = choice == ReadyVoteChoice.Ready
                ? string.Format(
                    Loc.T("[梦境契约] {0} 已就绪（{1}/{2}）。", "[DreamPact] {0} is Ready ({1}/{2})."),
                    voterName,
                    _session.ReadyCount,
                    _session.RequiredVotes)
                : string.Format(
                    Loc.T("[梦境契约] {0} 请求暂缓出发。", "[DreamPact] {0} asked to Wait."),
                    voterName);

            BroadcastRaw(line, PactProtocolCodec.BuildReadyVoteArgs(
                _session.SessionId,
                voterGuid,
                choice,
                _session.ReadyCount,
                _session.RequiredVotes));
        }

        private void FinalizeHostSession()
        {
            ReadyCheckPhase phase = _session.Phase;
            string sid = _session.SessionId;
            bool shouldProceed = phase == ReadyCheckPhase.Passed || phase == ReadyCheckPhase.TimedOutProceed;

            string msg = shouldProceed
                ? Loc.T("[梦境契约] 全员就绪，立即出发！", "[DreamPact] Squad ready — proceeding now!")
                : Loc.T("[梦境契约] 准备确认已暂缓，全员准备好后请再次激活裂隙。", "[DreamPact] Ready Check paused — activate Rift when everyone is ready.");

            BroadcastRaw(msg, PactProtocolCodec.BuildReadyEndArgs(sid, ReadyCheckKind.BossFight, phase));
            _session.Reset();

            if (shouldProceed && _hasPendingTravel)
            {
                EventInfoTravelToNodeInterrupt ev = _pendingTravel;
                _hasPendingTravel = false;
                ResumeTravel(ev);
            }
            else
            {
                _hasPendingTravel = false;
            }
        }

        private void ResumeTravel(EventInfoTravelToNodeInterrupt ev)
        {
            ZoneManager zm = NetworkedManagerBase<ZoneManager>.softInstance;
            if (zm == null || zm.isInAnyTransition) return;
            _bypassNextInterrupt = true;
            try
            {
                if (ev.newZone != null)
                {
                    zm.TravelToZone(ev.newZone, false);
                }
                else if (ev.to >= 0)
                {
                    zm.TravelToNode(ev.to, true, false, true);
                }
            }
            catch (Exception ex)
            {
                _bypassNextInterrupt = false;
                Debug.LogWarning("[DreamPact] ResumeTravel failed: " + ex.Message);
            }
        }

        private void OnPlayerRemoved(DewPlayer p)
        {
            if (p != null && _session.IsActive)
            {
                _session.RemoveParticipant(p.guid);
                if (NetworkServer.active && !_session.IsActive)
                {
                    FinalizeHostSession();
                }
            }
        }

        private void EnsureBindings()
        {
            ZoneManager zm = NetworkedManagerBase<ZoneManager>.softInstance;
            if (!ReferenceEquals(zm, _boundZoneManager))
            {
                UnbindZoneManager();
                _boundZoneManager = zm;
                if (_boundZoneManager != null)
                {
                    _boundZoneManager.AddTravelToNodeInterrupt(_interruptDelegate);
                    _boundZoneManager.ClientEvent_OnRoomLoaded += OnRoomLoaded;
                }
            }

            ChatManager cm = NetworkedManagerBase<ChatManager>.softInstance;
            if (!ReferenceEquals(cm, _boundChatManager))
            {
                UnbindChatManager();
                _boundChatManager = cm;
                if (_boundChatManager != null)
                {
                    _boundChatManager.ClientEvent_OnMessageReceived += OnChatMessageReceived;
                }
            }
        }

        private void OnRoomLoaded(EventInfoLoadRoom ev)
        {
            if (_riftReadiness != null) _riftReadiness.ResetRoom();
            if (_jonasGuard != null) _jonasGuard.OnRoomChanged();
            ShapeOfDreamsDreamPact mod = ShapeOfDreamsDreamPact.Instance;
            if (mod != null && mod.AntiYoink != null) mod.AntiYoink.UnlockAllForRoomTransition();
        }

        private void UnbindZoneManager()
        {
            if (_boundZoneManager != null)
            {
                try
                {
                    _boundZoneManager.RemoveTravelToNodeInterrupt(_interruptDelegate);
                    _boundZoneManager.ClientEvent_OnRoomLoaded -= OnRoomLoaded;
                }
                catch { }
                _boundZoneManager = null;
            }
        }

        private void UnbindChatManager()
        {
            if (_boundChatManager != null)
            {
                try { _boundChatManager.ClientEvent_OnMessageReceived -= OnChatMessageReceived; }
                catch { }
                _boundChatManager = null;
            }
        }

        private static List<ReadyParticipant> CollectParticipants()
        {
            List<ReadyParticipant> list = new List<ReadyParticipant>();
            List<DewPlayer> players = DewPlayer.gamePlayers;
            if (players == null) return list;
            for (int i = 0; i < players.Count; i++)
            {
                DewPlayer p = players[i];
                if (p != null && p.isHumanPlayer && (p.hero == null || !p.hero.isKnockedOut))
                {
                    ReadyParticipant rp = new ReadyParticipant();
                    rp.Guid = p.guid ?? string.Empty;
                    rp.Name = p.playerName ?? string.Empty;
                    list.Add(rp);
                }
            }
            return list;
        }

        private static DewPlayer ResolveChatSender(ChatManager.Message msg)
        {
            if (msg.type != ChatManager.MessageType.Chat) return null;
            List<DewPlayer> players = DewPlayer.gamePlayers;
            if (players == null || msg.args == null || msg.args.Length == 0) return null;
            uint netId;
            if (uint.TryParse(msg.args[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out netId))
            {
                for (int i = 0; i < players.Count; i++)
                {
                    if (players[i] != null && players[i].netId == netId) return players[i];
                }
            }
            for (int i = 0; i < players.Count; i++)
            {
                DewPlayer p = players[i];
                if (p != null && !string.IsNullOrEmpty(p.playerName)
                    && msg.args[0].IndexOf(p.playerName, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return p;
                }
            }
            return null;
        }

        private static string ExtractChatBody(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;
            int idx = raw.IndexOf(':');
            if (idx >= 0 && idx + 1 < raw.Length && raw.IndexOf('<') >= 0)
            {
                return StripRichText(raw.Substring(idx + 1)).Trim();
            }
            return StripRichText(raw).Trim();
        }

        private static string StripRichText(string input)
        {
            if (string.IsNullOrEmpty(input) || input.IndexOf('<') < 0) return input ?? string.Empty;
            char[] buf = new char[input.Length];
            int len = 0;
            bool inTag = false;
            for (int i = 0; i < input.Length; i++)
            {
                char c = input[i];
                if (c == '<') { inTag = true; continue; }
                if (c == '>') { inTag = false; continue; }
                if (!inTag) buf[len++] = c;
            }
            return new string(buf, 0, len);
        }

        private static void BroadcastRaw(string content, string[] args)
        {
            try
            {
                ChatManager cm = NetworkedManagerBase<ChatManager>.softInstance;
                if (cm == null) return;
                ChatManager.Message msg = new ChatManager.Message();
                msg.type = ChatManager.MessageType.Raw;
                msg.content = content;
                msg.args = args;
                cm.BroadcastMessage(msg);
            }
            catch
            {
            }
        }
    }
}
