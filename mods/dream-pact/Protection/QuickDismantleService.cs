using System;
using Mirror;
using UnityEngine;
using ShapeOfDreamsDreamPact.Core;
using ShapeOfDreamsDreamPact.Network;

namespace ShapeOfDreamsDreamPact.Protection
{
    /// <summary>
    /// Atomic In-Inventory Quick Dismantle service.
    /// Enabled strictly on Solo / Host / Modded-Host (via CustomRpc). Strictly disabled on vanilla hosts
    /// to prevent ground-exposure yoinking or P2P dismantle races.
    /// </summary>
    internal sealed class QuickDismantleService : IDisposable
    {
        private readonly Func<ModConfig> _getConfig;
        private readonly EquipmentLockService _locks;
        private readonly PactSyncService _sync;
        private readonly Action<string> _setStatus;

        private bool _isHolding;
        private bool _holdingIsGem;
        private HeroSkillLocation _holdingSkillSlot;
        private GemLocation _holdingGemLoc;
        private float _holdElapsed;
        private bool _hoverValid;
        private bool _hoverIsGem;
        private HeroSkillLocation _hoverSkillSlot;
        private GemLocation _hoverGemLoc;

        public float HoldProgress
        {
            get
            {
                ModConfig cfg = _getConfig();
                float target = cfg != null ? cfg.Data.QuickDismantleHoldSeconds : 0.35f;
                if (!_isHolding || target <= 0.01f) return 0f;
                return Mathf.Clamp01(_holdElapsed / target);
            }
        }

        public bool IsHolding
        {
            get { return _isHolding; }
        }

        public QuickDismantleService(
            Func<ModConfig> getConfig,
            EquipmentLockService locks,
            PactSyncService sync,
            Action<string> setStatus)
        {
            _getConfig = getConfig;
            _locks = locks;
            _sync = sync;
            _setStatus = setStatus;
            if (_sync != null)
            {
                _sync.QuickDismantleRequested += OnRemoteQuickDismantleRequested;
            }
        }

        public void Dispose()
        {
            if (_sync != null)
            {
                _sync.QuickDismantleRequested -= OnRemoteQuickDismantleRequested;
            }
            CancelHold();
        }

        public void SetHoverSkill(HeroSkillLocation slot)
        {
            _hoverValid = true;
            _hoverIsGem = false;
            _hoverSkillSlot = slot;
        }

        public void SetHoverGem(GemLocation loc)
        {
            _hoverValid = true;
            _hoverIsGem = true;
            _hoverGemLoc = loc;
        }

        public void ClearHover()
        {
            _hoverValid = false;
            CancelHold();
        }

        public void Update()
        {
            ModConfig cfg = _getConfig();
            if (cfg == null) return;

            EditSkillManager esm = ManagerBase<EditSkillManager>.softInstance;
            if (esm == null || esm.mode == EditSkillManager.ModeType.None || !_hoverValid || ControlManager.IsInputFieldFocused())
            {
                CancelHold();
                return;
            }

            KeyCode key = cfg.QuickDismantleKey;
            if (key == KeyCode.None || !Input.GetKey(key))
            {
                CancelHold();
                return;
            }

            if (!_sync.HostSupportsQuickDismantle)
            {
                if (Input.GetKeyDown(key) && _setStatus != null)
                {
                    _setStatus(Loc.T(
                        "背包内快速拆解需要房主安装梦境契约（为防地面被抢，原版房间已安全禁用）。",
                        "In-inventory Quick Dismantle requires Host with DreamPact (safely disabled on vanilla hosts)."));
                }
                CancelHold();
                return;
            }

            if (_hoverIsGem && _locks.ShouldBlockActionOnGem(_hoverGemLoc, PactLockAction.Dismantle))
            {
                CancelHold();
                return;
            }
            if (!_hoverIsGem && _locks.ShouldBlockActionOnSkill(_hoverSkillSlot, PactLockAction.Dismantle))
            {
                CancelHold();
                return;
            }

            if (!_isHolding || _holdingIsGem != _hoverIsGem
                || (!_hoverIsGem && _holdingSkillSlot != _hoverSkillSlot)
                || (_hoverIsGem && !_holdingGemLoc.Equals(_hoverGemLoc)))
            {
                _isHolding = true;
                _holdingIsGem = _hoverIsGem;
                _holdingSkillSlot = _hoverSkillSlot;
                _holdingGemLoc = _hoverGemLoc;
                _holdElapsed = 0f;
            }

            _holdElapsed += Time.unscaledDeltaTime;
            if (_holdElapsed >= cfg.Data.QuickDismantleHoldSeconds)
            {
                ExecuteLocalTrigger();
                CancelHold();
            }
        }

        private void ExecuteLocalTrigger()
        {
            DewPlayer local = DewPlayer.local;
            Hero hero = local != null ? local.hero : null;
            if (hero == null || hero.Skill == null || hero.isKnockedOut) return;

            if (_holdingIsGem)
            {
                Gem g = hero.Skill.GetGem(_holdingGemLoc);
                if (g == null || g.netId == 0) return;
                if (NetworkServer.active)
                {
                    ExecuteServerDismantleGem(local, _holdingGemLoc, g.netId);
                }
                else
                {
                    _sync.RequestRemoteQuickDismantle(true, _holdingGemLoc.skill, _holdingGemLoc.index, g.netId);
                }
            }
            else
            {
                SkillTrigger st = hero.Skill.GetSkill(_holdingSkillSlot);
                if (st == null || st.netId == 0 || !hero.Skill.CanReplaceSkill(_holdingSkillSlot)) return;
                if (NetworkServer.active)
                {
                    ExecuteServerDismantleSkill(local, _holdingSkillSlot, st.netId);
                }
                else
                {
                    _sync.RequestRemoteQuickDismantle(false, _holdingSkillSlot, 0, st.netId);
                }
            }
        }

        private void OnRemoteQuickDismantleRequested(DewPlayer sender, bool isGem, HeroSkillLocation slot, int gemIndex, uint expectedNetId)
        {
            if (!NetworkServer.active || sender == null) return;
            if (ShapeOfDreamsDreamPact.IsHostingCrossPlayLobbySafe()) return;
            ModConfig cfg = _getConfig();
            if (cfg == null || cfg.Data.PureClientCrossPlayMode || !cfg.Data.InInventoryDismantleHostEnabled) return;

            if (isGem)
            {
                GemLocation gLoc = new GemLocation { skill = slot, index = gemIndex };
                ExecuteServerDismantleGem(sender, gLoc, expectedNetId);
            }
            else
            {
                ExecuteServerDismantleSkill(sender, slot, expectedNetId);
            }
        }

        private void ExecuteServerDismantleSkill(DewPlayer owner, HeroSkillLocation slot, uint expectedNetId)
        {
            if (!NetworkServer.active || owner == null || owner.hero == null || owner.hero.Skill == null) return;
            if (owner.hero.isKnockedOut) return;
            ZoneManager zm = NetworkedManagerBase<ZoneManager>.softInstance;
            if (zm != null && zm.isInAnyTransition) return;

            HeroSkill hs = owner.hero.Skill;
            if (!hs.CanReplaceSkill(slot)) return;
            SkillTrigger st = hs.GetSkill(slot);
            if (st == null || st.netId != expectedNetId) return;

            ShapeOfDreamsDreamPact mod = ShapeOfDreamsDreamPact.Instance;
            if (mod != null && mod.AntiCheat != null) mod.AntiCheat.BeginCausalScope("QuickDismantle");
            try
            {
                SkillTrigger unequipped = hs.UnequipSkill(slot, owner.hero.agentPosition, false);
                if (unequipped != null && unequipped.isActive)
                {
                    unequipped.DismantleSkill();
                }
                if (owner == DewPlayer.local && _setStatus != null)
                {
                    _setStatus(Loc.T("已直接拆解所选记忆。", "Quick-dismantled selected Memory."));
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[DreamPact] QuickDismantleSkill error: " + ex.Message);
            }
            finally
            {
                if (mod != null && mod.AntiCheat != null) mod.AntiCheat.EndCausalScope("QuickDismantle");
            }
        }

        private void ExecuteServerDismantleGem(DewPlayer owner, GemLocation loc, uint expectedNetId)
        {
            if (!NetworkServer.active || owner == null || owner.hero == null || owner.hero.Skill == null) return;
            if (owner.hero.isKnockedOut) return;
            ZoneManager zm = NetworkedManagerBase<ZoneManager>.softInstance;
            if (zm != null && zm.isInAnyTransition) return;

            HeroSkill hs = owner.hero.Skill;
            Gem g = hs.GetGem(loc);
            if (g == null || g.netId != expectedNetId) return;

            ShapeOfDreamsDreamPact mod = ShapeOfDreamsDreamPact.Instance;
            if (mod != null && mod.AntiCheat != null) mod.AntiCheat.BeginCausalScope("QuickDismantle");
            try
            {
                Gem unequipped = hs.UnequipGem(loc, owner.hero.agentPosition);
                if (unequipped != null && unequipped.isActive)
                {
                    unequipped.DismantleGem();
                }
                if (owner == DewPlayer.local && _setStatus != null)
                {
                    _setStatus(Loc.T("已直接拆解所选精粹。", "Quick-dismantled selected Essence."));
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[DreamPact] QuickDismantleGem error: " + ex.Message);
            }
            finally
            {
                if (mod != null && mod.AntiCheat != null) mod.AntiCheat.EndCausalScope("QuickDismantle");
            }
        }

        private void CancelHold()
        {
            _isHolding = false;
            _holdElapsed = 0f;
        }
    }
}
