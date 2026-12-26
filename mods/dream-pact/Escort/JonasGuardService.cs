using System;
using System.Collections.Generic;
using Mirror;
using UnityEngine;
using ShapeOfDreamsDreamPact.Core;

namespace ShapeOfDreamsDreamPact.Escort
{
    /// <summary>
    /// Host-only Jonas Shopkeeper Anti-Grief guard.
    /// Blocks stray/accidental hits for 3s (default) while naming attackers in chat,
    /// supports !jonas zero-client-mod chat unlock vote, and Strict Invulnerable mode.
    /// </summary>
    internal sealed class JonasGuardService : IDisposable
    {
        private readonly Func<ModConfig> _getConfig;
        private readonly JonasGuardLedger _ledger = new JonasGuardLedger();
        private readonly ReadyCheckSession _jonasVote = new ReadyCheckSession();
        private int _voteCounter;

        public ReadyCheckSession ActiveVote
        {
            get { return _jonasVote; }
        }

        public JonasGuardService(Func<ModConfig> getConfig)
        {
            _getConfig = getConfig;
        }

        public void Dispose()
        {
            _ledger.Clear();
            _jonasVote.Reset();
        }

        public void OnRoomChanged()
        {
            _ledger.Clear();
            _jonasVote.Reset();
        }

        /// <summary>
        /// Called from Actor.DealDamage Prefix on server. Returns false to negate damage to Jonas.
        /// </summary>
        public bool OnBeforeDealDamage(Actor source, Entity target)
        {
            if (!NetworkServer.active || source == null || target == null) return true;
            if (ShapeOfDreamsDreamPact.IsHostingCrossPlayLobbySafe()) return true;
            if (!(target is PropEnt_Merchant_Jonas) || (target is PropEnt_Merchant_Unmanned)) return true;

            ModConfig cfg = _getConfig();
            if (cfg == null || cfg.Data.PureClientCrossPlayMode || cfg.Data.JonasGuardMode == JonasGuardMode.Off)
            {
                return true;
            }

            Entity attackerEnt = source.firstEntity;
            DewPlayer attacker = attackerEnt != null ? attackerEnt.owner : null;
            if (attacker == null || !attacker.isHumanPlayer) return true;

            JonasHitDecision decision = _ledger.EvaluateHit(
                target.netId,
                attacker.isHostPlayer,
                cfg.Data.JonasGuardMode,
                cfg.Data.JonasGraceShieldSeconds,
                Time.unscaledTime);

            if (decision == JonasHitDecision.AllowDamage) return true;

            if (decision == JonasHitDecision.BlockAndWarnChat)
            {
                string msg;
                if (cfg.Data.JonasGuardMode == JonasGuardMode.StrictInvulnerable)
                {
                    msg = string.Format(
                        Loc.T("[梦境契约] {0} 攻击了商人乔纳斯（已启用严格保护，伤害已免疫）。", "[DreamPact] {0} attacked Jonas (Strict Protection active; damage negated)."),
                        attacker.playerName);
                }
                else if (cfg.Data.JonasGuardMode == JonasGuardMode.ChatVoteUnlock)
                {
                    msg = string.Format(
                        Loc.T("[梦境契约] {0} 攻击了商人乔纳斯！输入 !jonas 可发起全队解锁投票。", "[DreamPact] {0} struck Jonas! Type !jonas in chat to vote to unlock."),
                        attacker.playerName);
                }
                else
                {
                    msg = string.Format(
                        Loc.T("[梦境契约] {0} 误伤了商人乔纳斯！护盾已拦截误触（{1:0.#}秒保护期）。", "[DreamPact] {0} struck Jonas! Grace shield blocking stray hits ({1:0.#}s)."),
                        attacker.playerName,
                        cfg.Data.JonasGraceShieldSeconds);
                }
                BroadcastChat(msg, null);
            }

            return false;
        }

        public void HandleChatMessage(DewPlayer sender, string content)
        {
            if (!NetworkServer.active || sender == null || string.IsNullOrEmpty(content)) return;
            if (ShapeOfDreamsDreamPact.IsHostingCrossPlayLobbySafe()) return;
            ModConfig cfg = _getConfig();
            if (cfg == null || cfg.Data.PureClientCrossPlayMode || cfg.Data.JonasGuardMode == JonasGuardMode.Off) return;

            if (ReadyCheckSession.IsJonasVoteCommand(content))
            {
                if (sender.isHostPlayer)
                {
                    _ledger.UnlockAllForRoom();
                    _jonasVote.Reset();
                    BroadcastChat(
                        Loc.T("[梦境契约] 房主已解除本房间商人乔纳斯的攻击保护。", "[DreamPact] Host lifted Jonas protection for this room."),
                        PactProtocolCodec.BuildReadyEndArgs("host", ReadyCheckKind.JonasUnlock, ReadyCheckPhase.Passed));
                    return;
                }

                if (cfg.Data.JonasGuardMode == JonasGuardMode.ChatVoteUnlock && !_jonasVote.IsActive)
                {
                    StartJonasVote(sender);
                }
                return;
            }

            if (_jonasVote.IsActive)
            {
                ReadyVoteChoice choice = ReadyCheckSession.ParseChatChoice(content);
                if (choice != ReadyVoteChoice.Pending && _jonasVote.CastVote(sender.guid, choice))
                {
                    CheckVoteResolution();
                }
            }
        }

        public void Update()
        {
            if (!NetworkServer.active || !_jonasVote.IsActive) return;
            _jonasVote.Tick(Time.unscaledDeltaTime);
            if (!_jonasVote.IsActive)
            {
                CheckVoteResolution();
            }
        }

        private void StartJonasVote(DewPlayer initiator)
        {
            List<ReadyParticipant> participants = CollectAliveHumanParticipants();
            if (participants.Count <= 1)
            {
                _ledger.UnlockAllForRoom();
                return;
            }

            _voteCounter++;
            string sid = "jonas-" + _voteCounter;
            _jonasVote.Start(sid, ReadyCheckKind.JonasUnlock, "Jonas", participants, 15.0, false, false, initiator.guid);

            BroadcastChat(
                string.Format(
                    Loc.T("[梦境契约] {0} 发起解除乔纳斯保护投票（15秒）：聊天输入 1 同意 / 0 拒绝（需 {1} 票）。",
                        "[DreamPact] {0} started a vote to unlock Jonas (15s): type 1 (Yes) / 0 (No) ({1} votes needed)."),
                    initiator.playerName,
                    _jonasVote.RequiredVotes),
                PactProtocolCodec.BuildReadyStartArgs(sid, ReadyCheckKind.JonasUnlock, 15, "Jonas"));

            CheckVoteResolution();
        }

        private void CheckVoteResolution()
        {
            if (_jonasVote.Phase == ReadyCheckPhase.Active || _jonasVote.Phase == ReadyCheckPhase.Idle) return;

            ReadyCheckPhase finalPhase = _jonasVote.Phase;
            string sid = _jonasVote.SessionId;
            if (finalPhase == ReadyCheckPhase.Passed)
            {
                _ledger.UnlockAllForRoom();
                BroadcastChat(
                    Loc.T("[梦境契约] 投票通过：本房间商人乔纳斯保护已解除。", "[DreamPact] Vote passed: Jonas protection lifted for this room."),
                    PactProtocolCodec.BuildReadyEndArgs(sid, ReadyCheckKind.JonasUnlock, finalPhase));
            }
            else
            {
                BroadcastChat(
                    Loc.T("[梦境契约] 投票未通过：商人乔纳斯保持受保护状态。", "[DreamPact] Vote did not pass: Jonas remains protected."),
                    PactProtocolCodec.BuildReadyEndArgs(sid, ReadyCheckKind.JonasUnlock, finalPhase));
            }
            _jonasVote.Reset();
        }

        private static List<ReadyParticipant> CollectAliveHumanParticipants()
        {
            List<ReadyParticipant> list = new List<ReadyParticipant>();
            List<DewPlayer> players = DewPlayer.gamePlayers;
            if (players == null) return list;
            for (int i = 0; i < players.Count; i++)
            {
                DewPlayer p = players[i];
                if (p != null && p.isHumanPlayer)
                {
                    ReadyParticipant rp = new ReadyParticipant();
                    rp.Guid = p.guid ?? string.Empty;
                    rp.Name = p.playerName ?? string.Empty;
                    list.Add(rp);
                }
            }
            return list;
        }

        private static void BroadcastChat(string content, string[] args)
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
