using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace ShapeOfDreamsDreamPact.Core
{
    public sealed class PersistedLockState
    {
        public string RunId = string.Empty;
        public List<uint> LockedNetIds = new List<uint>();
        public List<string> LockedSlotFallbacks = new List<string>();
    }

    /// <summary>
    /// Pure-C# Personal Equipment Lock registry.
    /// Keys primarily by Actor.netId (so locks follow items automatically across Q<->E swaps),
    /// with deterministic slot fallback keys for save/continue reload reconciliation.
    /// </summary>
    public sealed class EquipmentLockStore
    {
        private readonly HashSet<uint> _lockedNetIds = new HashSet<uint>();
        private readonly HashSet<string> _lockedSlotKeys = new HashSet<string>(StringComparer.Ordinal);
        private string _runId = string.Empty;

        public string RunId
        {
            get { return _runId; }
        }

        public int LockedCount
        {
            get { return _lockedNetIds.Count; }
        }

        public void BindRun(string runId)
        {
            string normalized = runId ?? string.Empty;
            if (!string.Equals(_runId, normalized, StringComparison.Ordinal))
            {
                _runId = normalized;
                _lockedNetIds.Clear();
                _lockedSlotKeys.Clear();
            }
        }

        public void Clear()
        {
            _lockedNetIds.Clear();
            _lockedSlotKeys.Clear();
        }

        public static string SkillSlotKey(PactSkillSlot slot)
        {
            return "S:" + ((int)slot).ToString();
        }

        public static string GemSlotKey(PactSkillSlot slot, int index)
        {
            return "G:" + ((int)slot).ToString() + ":" + index.ToString();
        }

        public bool ToggleLock(uint netId, string slotKey)
        {
            if (netId == 0) return false;
            if (_lockedNetIds.Contains(netId))
            {
                _lockedNetIds.Remove(netId);
                if (!string.IsNullOrEmpty(slotKey)) _lockedSlotKeys.Remove(slotKey);
                return false;
            }
            _lockedNetIds.Add(netId);
            if (!string.IsNullOrEmpty(slotKey)) _lockedSlotKeys.Add(slotKey);
            return true;
        }

        public void SetLocked(uint netId, string slotKey, bool locked)
        {
            if (netId == 0) return;
            if (locked)
            {
                _lockedNetIds.Add(netId);
                if (!string.IsNullOrEmpty(slotKey)) _lockedSlotKeys.Add(slotKey);
            }
            else
            {
                _lockedNetIds.Remove(netId);
                if (!string.IsNullOrEmpty(slotKey)) _lockedSlotKeys.Remove(slotKey);
            }
        }

        public bool IsLocked(uint netId, string slotKey)
        {
            if (netId != 0 && _lockedNetIds.Contains(netId)) return true;
            if (netId == 0 && !string.IsNullOrEmpty(slotKey) && _lockedSlotKeys.Contains(slotKey)) return true;
            return false;
        }

        public bool IsLockedByNetId(uint netId)
        {
            return netId != 0 && _lockedNetIds.Contains(netId);
        }

        /// <summary>
        /// Refreshes fallback slot keys from live equipped netIds (e.g. after swaps or continues).
        /// On a fresh scene load where old netIds were re-spawned, re-binds slot fallbacks to new netIds.
        /// </summary>
        public void ReconcileEquipped(Dictionary<string, uint> currentSlotToNetId)
        {
            if (currentSlotToNetId == null) return;

            // If we have slot fallbacks but none of our netIds match live objects (post-reload), re-hydrate by slot key
            bool anyNetIdLive = false;
            foreach (KeyValuePair<string, uint> kv in currentSlotToNetId)
            {
                if (kv.Value != 0 && _lockedNetIds.Contains(kv.Value))
                {
                    anyNetIdLive = true;
                    break;
                }
            }

            if (!anyNetIdLive && _lockedSlotKeys.Count > 0)
            {
                _lockedNetIds.Clear();
                foreach (KeyValuePair<string, uint> kv in currentSlotToNetId)
                {
                    if (kv.Value != 0 && _lockedSlotKeys.Contains(kv.Key))
                    {
                        _lockedNetIds.Add(kv.Value);
                    }
                }
            }
            else
            {
                // Rebuild fallback slot keys to follow moved netIds
                _lockedSlotKeys.Clear();
                foreach (KeyValuePair<string, uint> kv in currentSlotToNetId)
                {
                    if (kv.Value != 0 && _lockedNetIds.Contains(kv.Value))
                    {
                        _lockedSlotKeys.Add(kv.Key);
                    }
                }
            }
        }

        public bool ShouldBlockAction(uint netId, string slotKey, PactLockAction action, bool lockBlocksDestructiveShrines)
        {
            if (!IsLocked(netId, slotKey)) return false;
            if (action == PactLockAction.DestructiveShrine && !lockBlocksDestructiveShrines)
            {
                return false;
            }
            return true;
        }

        /// <summary>
        /// Evaluates a cooperative constraint chain (e.g. DreamPact + BuildWhileDown) without clobbering prior delegates.
        /// </summary>
        public static bool EvaluateChainedConstraint(bool isItemLocked, Func<bool> previousConstraint)
        {
            if (isItemLocked) return false;
            if (previousConstraint != null && !previousConstraint()) return false;
            return true;
        }

        public string ToJson()
        {
            PersistedLockState dto = new PersistedLockState();
            dto.RunId = _runId ?? string.Empty;
            foreach (uint id in _lockedNetIds) dto.LockedNetIds.Add(id);
            foreach (string key in _lockedSlotKeys) dto.LockedSlotFallbacks.Add(key);
            return JsonConvert.SerializeObject(dto, Formatting.Indented);
        }

        public bool LoadFromJson(string json, string expectedRunId)
        {
            if (string.IsNullOrEmpty(json)) return false;
            try
            {
                PersistedLockState dto = JsonConvert.DeserializeObject<PersistedLockState>(json);
                if (dto == null) return false;
                if (!string.IsNullOrEmpty(expectedRunId)
                    && !string.Equals(dto.RunId ?? string.Empty, expectedRunId, StringComparison.Ordinal))
                {
                    return false;
                }
                _runId = dto.RunId ?? string.Empty;
                _lockedNetIds.Clear();
                _lockedSlotKeys.Clear();
                if (dto.LockedNetIds != null)
                {
                    for (int i = 0; i < dto.LockedNetIds.Count; i++)
                    {
                        if (dto.LockedNetIds[i] != 0) _lockedNetIds.Add(dto.LockedNetIds[i]);
                    }
                }
                if (dto.LockedSlotFallbacks != null)
                {
                    for (int i = 0; i < dto.LockedSlotFallbacks.Count; i++)
                    {
                        if (!string.IsNullOrEmpty(dto.LockedSlotFallbacks[i]))
                        {
                            _lockedSlotKeys.Add(dto.LockedSlotFallbacks[i]);
                        }
                    }
                }
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
