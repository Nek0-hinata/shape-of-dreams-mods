using System;
using System.Collections.Generic;

namespace ShapeOfDreamsDreamPact.Core
{
    public sealed class TrackedGroundItem
    {
        public uint ItemNetId;
        public string OwnerGuid = string.Empty;
        public bool OwnerPrefersVanillaPrivate;
        public bool IsLockedToOwner;
        public bool SharedByOwner;
        public double LockExpiresAt;
        public double RelockAt;
        public double DismantleGraceUntil;
    }

    /// <summary>
    /// Pure-C# Host Anti-Yoink state machine cooperating seamlessly with v1.4 DewPlayer.shareItemsWhenDropped.
    /// - If owner.shareItemsWhenDropped == false: respects vanilla permanent privacy (never unlocks on timer),
    ///   still adds 3s post-share dismantle grace on owner Ping + disconnect auto-unlock.
    /// - If owner.shareItemsWhenDropped == true (vanilla default): applies timed protection (5-60s) or
    ///   PrivateUntilPing mode, unlocks immediately on owner Ping, and prevents room-exit/DC softlocks.
    /// </summary>
    public sealed class AntiYoinkLedger
    {
        private readonly Dictionary<uint, TrackedGroundItem> _items = new Dictionary<uint, TrackedGroundItem>();

        public int TrackedCount
        {
            get { return _items.Count; }
        }

        public void Clear()
        {
            _items.Clear();
        }

        public bool TryGet(uint itemNetId, out TrackedGroundItem entry)
        {
            return _items.TryGetValue(itemNetId, out entry);
        }

        /// <summary>
        /// Registers a newly dropped or purchased ground item and returns true if host should set tempOwner = owner.
        /// </summary>
        public bool RegisterDrop(
            uint itemNetId,
            string ownerGuid,
            bool ownerShareItemsWhenDropped,
            AntiYoinkMode mode,
            int lockSeconds,
            double nowSeconds)
        {
            if (itemNetId == 0 || string.IsNullOrEmpty(ownerGuid)) return false;

            TrackedGroundItem item = new TrackedGroundItem();
            item.ItemNetId = itemNetId;
            item.OwnerGuid = ownerGuid;
            item.OwnerPrefersVanillaPrivate = !ownerShareItemsWhenDropped;
            item.IsLockedToOwner = true;
            item.SharedByOwner = false;
            item.RelockAt = 0.0;
            item.DismantleGraceUntil = 0.0;

            if (item.OwnerPrefersVanillaPrivate || mode == AntiYoinkMode.PrivateUntilPing)
            {
                // Private until owner pings (never prematurely timer-unlocked)
                item.LockExpiresAt = double.PositiveInfinity;
            }
            else
            {
                int sec = lockSeconds < 5 ? 5 : (lockSeconds > 60 ? 60 : lockSeconds);
                item.LockExpiresAt = nowSeconds + sec;
            }

            _items[itemNetId] = item;
            return true;
        }

        /// <summary>
        /// Handles an owner Ping on a ground item. Returns true if the item transitioned to shared.
        /// </summary>
        public bool OnOwnerPing(
            uint itemNetId,
            string senderGuid,
            int relockAfterPingSeconds,
            int postShareDismantleGraceSeconds,
            double nowSeconds)
        {
            TrackedGroundItem item;
            if (!_items.TryGetValue(itemNetId, out item)) return false;
            if (!string.Equals(item.OwnerGuid, senderGuid, StringComparison.Ordinal)) return false;

            item.IsLockedToOwner = false;
            item.SharedByOwner = true;
            item.LockExpiresAt = 0.0;

            if (postShareDismantleGraceSeconds > 0)
            {
                item.DismantleGraceUntil = nowSeconds + postShareDismantleGraceSeconds;
            }
            if (relockAfterPingSeconds > 0 && item.OwnerPrefersVanillaPrivate)
            {
                item.RelockAt = nowSeconds + relockAfterPingSeconds;
            }
            else
            {
                item.RelockAt = 0.0;
            }
            return true;
        }

        /// <summary>
        /// Checks whether a non-owner teammate's ground dismantle attempt should be blocked during the post-share grace window.
        /// Owner can ALWAYS dismantle immediately.
        /// </summary>
        public bool ShouldBlockDismantleForGrace(uint itemNetId, string actorGuid, double nowSeconds)
        {
            TrackedGroundItem item;
            if (!_items.TryGetValue(itemNetId, out item)) return false;
            if (string.Equals(item.OwnerGuid, actorGuid, StringComparison.Ordinal)) return false;
            if (item.IsLockedToOwner) return true;
            return item.DismantleGraceUntil > nowSeconds;
        }

        public void OnItemPickedUpOrDestroyed(uint itemNetId)
        {
            _items.Remove(itemNetId);
        }

        /// <summary>
        /// Advances timers and returns itemNetIds to unlock (tempOwner = null) and itemNetIds to relock.
        /// </summary>
        public void Tick(double nowSeconds, List<uint> toUnlock, List<uint> toRelock)
        {
            if (toUnlock != null) toUnlock.Clear();
            if (toRelock != null) toRelock.Clear();

            List<uint> removeKeys = null;
            foreach (KeyValuePair<uint, TrackedGroundItem> kv in _items)
            {
                TrackedGroundItem item = kv.Value;
                if (item.IsLockedToOwner && !double.IsPositiveInfinity(item.LockExpiresAt) && nowSeconds >= item.LockExpiresAt)
                {
                    item.IsLockedToOwner = false;
                    item.LockExpiresAt = 0.0;
                    if (toUnlock != null) toUnlock.Add(kv.Key);
                }
                else if (!item.IsLockedToOwner && item.RelockAt > 0.0 && nowSeconds >= item.RelockAt)
                {
                    item.IsLockedToOwner = true;
                    item.SharedByOwner = false;
                    item.RelockAt = 0.0;
                    item.LockExpiresAt = double.PositiveInfinity;
                    if (toRelock != null) toRelock.Add(kv.Key);
                }

                // Prune completely expired unlocked entries once grace is over
                if (!item.IsLockedToOwner && item.RelockAt <= 0.0 && item.DismantleGraceUntil <= nowSeconds)
                {
                    if (removeKeys == null) removeKeys = new List<uint>();
                    removeKeys.Add(kv.Key);
                }
            }

            if (removeKeys != null)
            {
                for (int i = 0; i < removeKeys.Count; i++)
                {
                    _items.Remove(removeKeys[i]);
                }
            }
        }

        /// <summary>
        /// Unlocks all items owned by a disconnecting player so teammates are never softlocked.
        /// </summary>
        public List<uint> UnlockAllForOwner(string ownerGuid)
        {
            List<uint> unlocked = new List<uint>();
            if (string.IsNullOrEmpty(ownerGuid)) return unlocked;

            List<uint> toRemove = new List<uint>();
            foreach (KeyValuePair<uint, TrackedGroundItem> kv in _items)
            {
                if (string.Equals(kv.Value.OwnerGuid, ownerGuid, StringComparison.Ordinal))
                {
                    if (kv.Value.IsLockedToOwner) unlocked.Add(kv.Key);
                    toRemove.Add(kv.Key);
                }
            }
            for (int i = 0; i < toRemove.Count; i++)
            {
                _items.Remove(toRemove[i]);
            }
            return unlocked;
        }

        /// <summary>
        /// Clears all timed locks when leaving a room (respects vanilla private preference only if still active, or clears all on room unload).
        /// </summary>
        public List<uint> UnlockAllForRoomTransition()
        {
            List<uint> unlocked = new List<uint>();
            foreach (KeyValuePair<uint, TrackedGroundItem> kv in _items)
            {
                if (kv.Value.IsLockedToOwner)
                {
                    unlocked.Add(kv.Key);
                }
            }
            _items.Clear();
            return unlocked;
        }
    }
}
