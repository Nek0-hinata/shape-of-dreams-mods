using System;
using System.Collections.Generic;
using Mirror;
using UnityEngine;
using ShapeOfDreamsDreamPact.Core;

namespace ShapeOfDreamsDreamPact.Protection
{
    /// <summary>
    /// Host-only Anti-Yoink protection over vanilla IItem.tempOwner (works for 100% unmodded clients!).
    /// Cooperates natively with v1.4 DewPlayer.shareItemsWhenDropped, supports instant Ping share,
    /// 3s post-share dismantle grace, and zero-softlock disconnect/room-exit auto-unlock.
    /// </summary>
    internal sealed class AntiYoinkService : IDisposable
    {
        private readonly Func<ModConfig> _getConfig;
        private readonly AntiYoinkLedger _ledger = new AntiYoinkLedger();
        private readonly Dictionary<uint, Actor> _trackedActors = new Dictionary<uint, Actor>();
        private readonly List<uint> _unlockBuf = new List<uint>();
        private readonly List<uint> _relockBuf = new List<uint>();

        private float _nextTick;

        public AntiYoinkService(Func<ModConfig> getConfig)
        {
            _getConfig = getConfig;
            DewPlayer.onGamePlayerRemoved += OnPlayerRemoved;
        }

        public void Dispose()
        {
            DewPlayer.onGamePlayerRemoved -= OnPlayerRemoved;
            UnlockAllForRoomTransition();
            _trackedActors.Clear();
            _ledger.Clear();
        }

        private static readonly System.Reflection.PropertyInfo ShareItemsProp =
            HarmonyLib.AccessTools.Property(typeof(DewPlayer), "shareItemsWhenDropped");

        private static bool ReadShareItemsWhenDropped(DewPlayer owner)
        {
            if (owner == null || ShareItemsProp == null) return true;
            try
            {
                object v = ShareItemsProp.GetValue(owner, null);
                if (v is bool) return (bool)v;
            }
            catch
            {
            }
            return true;
        }

        public void OnItemDroppedOrPurchased(IItem item, DewPlayer owner)
        {
            if (!NetworkServer.active || item == null || owner == null) return;
            if (ShapeOfDreamsDreamPact.IsHostingCrossPlayLobbySafe()) return;
            ModConfig cfg = _getConfig();
            if (cfg == null || cfg.Data.PureClientCrossPlayMode || !cfg.Data.AntiYoinkEnabled) return;
            if (!IsGroundItem(item)) return;

            Actor actor = item as Actor;
            if (actor == null || actor.netId == 0) return;

            bool ownerSharePref = ReadShareItemsWhenDropped(owner);

            if (_ledger.RegisterDrop(
                actor.netId,
                owner.guid,
                ownerSharePref,
                cfg.Data.AntiYoinkMode,
                cfg.Data.AntiYoinkLockSeconds,
                Time.unscaledTime))
            {
                _trackedActors[actor.netId] = actor;
                if (item.tempOwner == null)
                {
                    item.tempOwner = owner;
                }
            }
        }

        public void OnOwnerPingItem(PingManager.Ping ping, DewPlayer sender)
        {
            if (!NetworkServer.active || sender == null) return;
            if (ShapeOfDreamsDreamPact.IsHostingCrossPlayLobbySafe()) return;
            ModConfig cfg = _getConfig();
            if (cfg == null || cfg.Data.PureClientCrossPlayMode || !cfg.Data.AntiYoinkEnabled) return;

            IItem item = ping.target as IItem;
            Actor actor = ping.target as Actor;
            if (item == null || actor == null || !IsGroundItem(item)) return;

            bool transitioned = _ledger.OnOwnerPing(
                actor.netId,
                sender.guid,
                cfg.Data.AntiYoinkRelockAfterPingSeconds,
                cfg.Data.AntiYoinkPostShareDismantleGraceSeconds,
                Time.unscaledTime);

            if (transitioned)
            {
                if (item.tempOwner != null)
                {
                    item.tempOwner = null;
                }
                if (cfg.Data.AntiYoinkAnnouncePingShare)
                {
                    BroadcastShareNotice(sender, actor);
                }
            }
        }

        public bool ShouldBlockGroundDismantle(IInteractable interactable, DewPlayer actorPlayer, bool isAlt)
        {
            if (!isAlt || !NetworkServer.active || actorPlayer == null) return false;
            if (ShapeOfDreamsDreamPact.IsHostingCrossPlayLobbySafe()) return false;
            ModConfig cfg = _getConfig();
            if (cfg == null || cfg.Data.PureClientCrossPlayMode || !cfg.Data.AntiYoinkEnabled) return false;

            Actor actor = interactable as Actor;
            IItem item = interactable as IItem;
            if (actor == null || item == null || !IsGroundItem(item)) return false;

            if (_ledger.ShouldBlockDismantleForGrace(actor.netId, actorPlayer.guid, Time.unscaledTime))
            {
                NotifyDismantleGraceBlocked(actorPlayer);
                return true;
            }
            return false;
        }

        public void OnItemPickedUpOrDestroyed(Actor actor)
        {
            if (actor == null || actor.netId == 0) return;
            _ledger.OnItemPickedUpOrDestroyed(actor.netId);
            _trackedActors.Remove(actor.netId);
        }

        public void UnlockAllForRoomTransition()
        {
            if (!NetworkServer.active)
            {
                _ledger.Clear();
                _trackedActors.Clear();
                return;
            }

            List<uint> unlocked = _ledger.UnlockAllForRoomTransition();
            for (int i = 0; i < unlocked.Count; i++)
            {
                ClearTempOwnerById(unlocked[i]);
            }
            _trackedActors.Clear();
        }

        public void Update()
        {
            if (!NetworkServer.active) return;
            if (Time.unscaledTime < _nextTick) return;
            _nextTick = Time.unscaledTime + 0.25f;

            _ledger.Tick(Time.unscaledTime, _unlockBuf, _relockBuf);

            for (int i = 0; i < _unlockBuf.Count; i++)
            {
                ClearTempOwnerById(_unlockBuf[i]);
            }

            for (int i = 0; i < _relockBuf.Count; i++)
            {
                RelockById(_relockBuf[i]);
            }
        }

        private void OnPlayerRemoved(DewPlayer player)
        {
            if (!NetworkServer.active || player == null) return;
            List<uint> unlocked = _ledger.UnlockAllForOwner(player.guid);
            for (int i = 0; i < unlocked.Count; i++)
            {
                ClearTempOwnerById(unlocked[i]);
                _trackedActors.Remove(unlocked[i]);
            }
        }

        private void ClearTempOwnerById(uint netId)
        {
            Actor actor;
            if (!_trackedActors.TryGetValue(netId, out actor)) return;
            IItem item = actor as IItem;
            if (actor != null && actor.isActive && item != null && IsGroundItem(item))
            {
                item.tempOwner = null;
            }
        }

        private void RelockById(uint netId)
        {
            Actor actor;
            TrackedGroundItem entry;
            if (!_trackedActors.TryGetValue(netId, out actor) || !_ledger.TryGet(netId, out entry)) return;
            IItem item = actor as IItem;
            if (actor == null || !actor.isActive || item == null || !IsGroundItem(item))
            {
                _ledger.OnItemPickedUpOrDestroyed(netId);
                _trackedActors.Remove(netId);
                return;
            }
            DewPlayer owner = FindPlayerByGuid(entry.OwnerGuid);
            if (owner != null)
            {
                item.tempOwner = owner;
            }
        }

        private static DewPlayer FindPlayerByGuid(string guid)
        {
            List<DewPlayer> list = DewPlayer.gamePlayers;
            if (list == null || string.IsNullOrEmpty(guid)) return null;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] != null && string.Equals(list[i].guid, guid, StringComparison.Ordinal))
                {
                    return list[i];
                }
            }
            return null;
        }

        private static bool IsGroundItem(IItem item)
        {
            Actor actor = item as Actor;
            if (item == null || actor == null || !actor.isActive) return false;
            return item.owner == null && item.handOwner == null;
        }

        private static void BroadcastShareNotice(DewPlayer owner, Actor actor)
        {
            try
            {
                ChatManager cm = NetworkedManagerBase<ChatManager>.softInstance;
                if (cm == null) return;
                ChatManager.Message msg = new ChatManager.Message();
                msg.type = ChatManager.MessageType.Raw;
                msg.content = string.Format(
                    Loc.T("[梦境契约] {0} 公开了地面物品：{1}", "[DreamPact] {0} shared ground item: {1}"),
                    owner.playerName,
                    actor.GetActorReadableName());
                cm.BroadcastMessage(msg);
            }
            catch
            {
            }
        }

        private static void NotifyDismantleGraceBlocked(DewPlayer target)
        {
            try
            {
                ChatManager cm = NetworkedManagerBase<ChatManager>.softInstance;
                if (cm == null || target == null || target.connectionToClient == null) return;
                ChatManager.Message msg = new ChatManager.Message();
                msg.type = ChatManager.MessageType.Raw;
                msg.content = Loc.T(
                    "[梦境契约] 该共享物品处于3秒防误拆保护期，请稍后再拆解。",
                    "[DreamPact] Newly shared item has a 3s anti-accidental-dismantle grace window.");
                cm.SendChatMessage(target.connectionToClient, msg);
            }
            catch
            {
            }
        }
    }
}
