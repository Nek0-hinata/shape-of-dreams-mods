using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using ShapeOfDreamsDreamPact.Core;
using UObject = UnityEngine.Object;

namespace ShapeOfDreamsDreamPact.Protection
{
    /// <summary>
    /// Pure client-safe Personal Equipment Lock service (works on 100% vanilla / Cross-Play hosts).
    /// Cooperatively chains ControlManager.dropConstraint and dismantleConstraint without clobbering
    /// other mods (e.g. BuildWhileDown), and blocks accidental Replace, Merchant Sell, and destructive Shrines.
    /// </summary>
    internal sealed class EquipmentLockService : IDisposable
    {
        private readonly Func<ModConfig> _getConfig;
        private readonly Action<string> _setStatus;
        private readonly string _locksPath;
        private readonly EquipmentLockStore _store = new EquipmentLockStore();
        private readonly Dictionary<string, uint> _reconcileScratch = new Dictionary<string, uint>(StringComparer.Ordinal);

        private ControlManager _installedControl;
        private Func<UObject, bool> _prevDropConstraint;
        private Func<UObject, bool> _prevDismantleConstraint;
        private readonly Func<UObject, bool> _dropWrapper;
        private readonly Func<UObject, bool> _dismantleWrapper;

        private string _boundRunId = string.Empty;
        private float _nextReconcileAt;

        public EquipmentLockStore Store
        {
            get { return _store; }
        }

        public EquipmentLockService(Func<ModConfig> getConfig, Action<string> setStatus, string dataFolder)
        {
            _getConfig = getConfig;
            _setStatus = setStatus;
            _locksPath = Path.Combine(string.IsNullOrEmpty(dataFolder) ? "." : dataFolder, "locks.json");
            _dropWrapper = EvaluateDropConstraint;
            _dismantleWrapper = EvaluateDismantleConstraint;
        }

        public void Dispose()
        {
            RestoreConstraints();
            SaveLocks();
        }

        public void SyncControlConstraints(ControlManager control)
        {
            ModConfig cfg = _getConfig();
            if (control == null || cfg == null || !cfg.Data.EquipmentLockEnabled)
            {
                RestoreConstraints();
                return;
            }

            if (!ReferenceEquals(_installedControl, control))
            {
                RestoreConstraints();
                _installedControl = control;
            }

            // Cooperative chaining: if another mod (e.g. BuildWhileDown) replaced the field since last frame, re-wrap it!
            if (!ReferenceEquals(control.dropConstraint, _dropWrapper))
            {
                _prevDropConstraint = control.dropConstraint;
                control.dropConstraint = _dropWrapper;
            }
            if (!ReferenceEquals(control.dismantleConstraint, _dismantleWrapper))
            {
                _prevDismantleConstraint = control.dismantleConstraint;
                control.dismantleConstraint = _dismantleWrapper;
            }
        }

        public void Update()
        {
            EnsureRunBound();
            if (Time.unscaledTime >= _nextReconcileAt)
            {
                _nextReconcileAt = Time.unscaledTime + 1.0f;
                ReconcileWithLocalHero();
            }
        }

        public bool ToggleSkillLock(HeroSkillLocation slot)
        {
            ModConfig cfg = _getConfig();
            if (cfg == null || !cfg.Data.EquipmentLockEnabled) return false;
            Hero hero = GetLocalHero();
            if (hero == null || hero.Skill == null) return false;
            SkillTrigger st = hero.Skill.GetSkill(slot);
            if (st == null || st.netId == 0) return false;

            EnsureRunBound();
            bool nowLocked = _store.ToggleLock(st.netId, EquipmentLockStore.SkillSlotKey((PactSkillSlot)(int)slot));
            SaveLocks();
            PlayTick();
            if (_setStatus != null)
            {
                _setStatus(string.Format(
                    nowLocked
                        ? Loc.T("已锁定记忆：{0}", "Locked Memory: {0}")
                        : Loc.T("已解锁记忆：{0}", "Unlocked Memory: {0}"),
                    st.GetActorReadableName()));
            }
            return nowLocked;
        }

        public bool ToggleGemLock(GemLocation loc)
        {
            ModConfig cfg = _getConfig();
            if (cfg == null || !cfg.Data.EquipmentLockEnabled) return false;
            Hero hero = GetLocalHero();
            if (hero == null || hero.Skill == null) return false;
            Gem g = hero.Skill.GetGem(loc);
            if (g == null || g.netId == 0) return false;

            EnsureRunBound();
            bool nowLocked = _store.ToggleLock(g.netId, EquipmentLockStore.GemSlotKey((PactSkillSlot)(int)loc.skill, loc.index));
            SaveLocks();
            PlayTick();
            if (_setStatus != null)
            {
                _setStatus(string.Format(
                    nowLocked
                        ? Loc.T("已锁定精粹：{0}", "Locked Essence: {0}")
                        : Loc.T("已解锁精粹：{0}", "Unlocked Essence: {0}"),
                    g.GetActorReadableName()));
            }
            return nowLocked;
        }

        public bool IsSkillLocked(HeroSkillLocation slot)
        {
            Hero hero = GetLocalHero();
            if (hero == null || hero.Skill == null) return false;
            SkillTrigger st = hero.Skill.GetSkill(slot);
            if (st == null) return false;
            return _store.IsLocked(st.netId, EquipmentLockStore.SkillSlotKey((PactSkillSlot)(int)slot));
        }

        public bool IsGemLocked(GemLocation loc)
        {
            Hero hero = GetLocalHero();
            if (hero == null || hero.Skill == null) return false;
            Gem g = hero.Skill.GetGem(loc);
            if (g == null) return false;
            return _store.IsLocked(g.netId, EquipmentLockStore.GemSlotKey((PactSkillSlot)(int)loc.skill, loc.index));
        }

        public bool IsObjectLocked(UObject obj)
        {
            if (obj == null) return false;
            Actor actor = obj as Actor;
            if (actor != null && actor.netId != 0)
            {
                return _store.IsLockedByNetId(actor.netId);
            }
            return false;
        }

        public bool ShouldBlockActionOnSkill(HeroSkillLocation slot, PactLockAction action)
        {
            ModConfig cfg = _getConfig();
            if (cfg == null || !cfg.Data.EquipmentLockEnabled) return false;
            Hero hero = GetLocalHero();
            if (hero == null || hero.Skill == null) return false;
            SkillTrigger st = hero.Skill.GetSkill(slot);
            if (st == null) return false;

            bool blocked = _store.ShouldBlockAction(
                st.netId,
                EquipmentLockStore.SkillSlotKey((PactSkillSlot)(int)slot),
                action,
                cfg.Data.LockBlocksDestructiveShrines);
            if (blocked) NotifyBlocked(action, st.GetActorReadableName());
            return blocked;
        }

        public bool ShouldBlockActionOnGem(GemLocation loc, PactLockAction action)
        {
            ModConfig cfg = _getConfig();
            if (cfg == null || !cfg.Data.EquipmentLockEnabled) return false;
            Hero hero = GetLocalHero();
            if (hero == null || hero.Skill == null) return false;
            Gem g = hero.Skill.GetGem(loc);
            if (g == null) return false;

            bool blocked = _store.ShouldBlockAction(
                g.netId,
                EquipmentLockStore.GemSlotKey((PactSkillSlot)(int)loc.skill, loc.index),
                action,
                cfg.Data.LockBlocksDestructiveShrines);
            if (blocked) NotifyBlocked(action, g.GetActorReadableName());
            return blocked;
        }

        public bool ShouldBlockSell(UObject target)
        {
            ModConfig cfg = _getConfig();
            if (cfg == null || !cfg.Data.EquipmentLockEnabled) return false;
            if (!IsObjectLocked(target)) return false;
            Actor actor = target as Actor;
            NotifyBlocked(PactLockAction.Sell, actor != null ? actor.GetActorReadableName() : "");
            return true;
        }

        public static bool IsDestructiveEditShrine(EditSkillShrine shrine)
        {
            if (shrine == null) return false;
            string name = shrine.GetType().Name;
            return name.IndexOf("MawOfDoom", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("ScaredMaw", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Disintegration", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Entanglement", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private bool EvaluateDropConstraint(UObject obj)
        {
            bool locked = IsObjectLocked(obj);
            return EquipmentLockStore.EvaluateChainedConstraint(
                locked,
                _prevDropConstraint != null ? (Func<bool>)delegate { return _prevDropConstraint(obj); } : null);
        }

        private bool EvaluateDismantleConstraint(UObject obj)
        {
            bool locked = IsObjectLocked(obj);
            return EquipmentLockStore.EvaluateChainedConstraint(
                locked,
                _prevDismantleConstraint != null ? (Func<bool>)delegate { return _prevDismantleConstraint(obj); } : null);
        }

        private void RestoreConstraints()
        {
            if (_installedControl != null)
            {
                if (ReferenceEquals(_installedControl.dropConstraint, _dropWrapper))
                {
                    _installedControl.dropConstraint = _prevDropConstraint;
                }
                if (ReferenceEquals(_installedControl.dismantleConstraint, _dismantleWrapper))
                {
                    _installedControl.dismantleConstraint = _prevDismantleConstraint;
                }
            }
            _installedControl = null;
            _prevDropConstraint = null;
            _prevDismantleConstraint = null;
        }

        private void EnsureRunBound()
        {
            GameManager gm = NetworkedManagerBase<GameManager>.softInstance;
            string runId = gm != null ? (gm.runId ?? string.Empty) : string.Empty;
            if (string.IsNullOrEmpty(runId)) return;
            if (string.Equals(_boundRunId, runId, StringComparison.Ordinal)) return;

            _boundRunId = runId;
            _store.BindRun(runId);
            try
            {
                if (File.Exists(_locksPath))
                {
                    string json = File.ReadAllText(_locksPath, Encoding.UTF8);
                    _store.LoadFromJson(json, runId);
                }
            }
            catch
            {
            }
            ReconcileWithLocalHero();
        }

        private void ReconcileWithLocalHero()
        {
            Hero hero = GetLocalHero();
            if (hero == null || hero.Skill == null) return;
            _reconcileScratch.Clear();
            HeroSkillLocation[] locs = new HeroSkillLocation[] { HeroSkillLocation.Q, HeroSkillLocation.W, HeroSkillLocation.E, HeroSkillLocation.R };
            for (int i = 0; i < locs.Length; i++)
            {
                SkillTrigger st = hero.Skill.GetSkill(locs[i]);
                if (st != null && st.netId != 0)
                {
                    _reconcileScratch[EquipmentLockStore.SkillSlotKey((PactSkillSlot)(int)locs[i])] = st.netId;
                }
            }
            if (hero.Skill.gems != null)
            {
                foreach (KeyValuePair<GemLocation, Gem> kv in hero.Skill.gems)
                {
                    if (kv.Value != null && kv.Value.netId != 0)
                    {
                        _reconcileScratch[EquipmentLockStore.GemSlotKey((PactSkillSlot)(int)kv.Key.skill, kv.Key.index)] = kv.Value.netId;
                    }
                }
            }
            _store.ReconcileEquipped(_reconcileScratch);
        }

        private void SaveLocks()
        {
            if (string.IsNullOrEmpty(_store.RunId)) return;
            try
            {
                string dir = Path.GetDirectoryName(_locksPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(_locksPath, _store.ToJson(), Encoding.UTF8);
            }
            catch
            {
            }
        }

        private void NotifyBlocked(PactLockAction action, string itemName)
        {
            PlayTick();
            if (_setStatus == null) return;
            string verb;
            if (action == PactLockAction.Replace) verb = Loc.T("替换", "replace");
            else if (action == PactLockAction.Sell) verb = Loc.T("出售", "sell");
            else if (action == PactLockAction.DestructiveShrine) verb = Loc.T("风险祭坛操作", "destructive shrine use on");
            else if (action == PactLockAction.Dismantle) verb = Loc.T("拆解", "dismantle");
            else verb = Loc.T("丢弃", "drop");

            _setStatus(string.Format(
                Loc.T("已拦截对已锁定物品 [{0}] 的{1}操作（Alt+右键解锁）。", "Blocked {1} on locked item [{0}] (Alt+Right-Click to unlock)."),
                itemName,
                verb));
        }

        private static void PlayTick()
        {
            try
            {
                GlobalUIManager ui = ManagerBase<GlobalUIManager>.softInstance;
                if (ui != null) ui.PlayTickSFX();
            }
            catch
            {
            }
        }

        private static Hero GetLocalHero()
        {
            DewPlayer local = DewPlayer.local;
            return local != null ? local.hero : null;
        }
    }
}
