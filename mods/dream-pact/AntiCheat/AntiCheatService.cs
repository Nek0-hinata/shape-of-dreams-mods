using System;
using System.Collections.Generic;
using Mirror;
using UnityEngine;
using ShapeOfDreamsDreamPact.Core;

namespace ShapeOfDreamsDreamPact.AntiCheat
{
    /// <summary>
    /// Orchestrates both Host-side active fair-play enforcement and Guest-side pure-client Audit/Inspector mode.
    /// Runs a lightweight 1Hz audit loop + event/RPC hooks with zero SyncVar mutation in Guest/Monitor mode.
    /// </summary>
    internal sealed class AntiCheatService : IDisposable
    {
        private readonly Func<ModConfig> _getConfig;
        private readonly Action<string> _setStatus;
        private readonly Dictionary<string, double> _playerJoinTimes = new Dictionary<string, double>(StringComparer.Ordinal);
        private readonly Dictionary<string, Vector3> _lastPositions = new Dictionary<string, Vector3>(StringComparer.Ordinal);
        private readonly Dictionary<string, double> _lastPosTimes = new Dictionary<string, double>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _lastGold = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _lastDust = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _lastPlat = new Dictionary<string, int>(StringComparer.Ordinal);

        private float _nextAuditTick;
        private bool _isContinueSave;

        public AntiCheatPolicyEngine Policy { get; private set; }
        public CausalProvenanceLedger Ledger { get; private set; }

        public AntiCheatService(Func<ModConfig> getConfig, Action<string> setStatus)
        {
            _getConfig = getConfig;
            _setStatus = setStatus;
            Policy = new AntiCheatPolicyEngine();
            Ledger = new CausalProvenanceLedger();
            DewMod.onModLoadEnded += OnModsReloaded;
        }

        public void Dispose()
        {
            DewMod.onModLoadEnded -= OnModsReloaded;
            ResetSession();
        }

        private void OnModsReloaded()
        {
            HostModCompatDetector.Detect(Policy);
        }

        public void ResetSession()
        {
            Policy.Reset();
            Ledger.Reset();
            _playerJoinTimes.Clear();
            _lastPositions.Clear();
            _lastPosTimes.Clear();
            _lastGold.Clear();
            _lastDust.Clear();
            _lastPlat.Clear();
            _isContinueSave = false;
            HostModCompatDetector.Detect(Policy);
        }

        public void NotifyRunStarted()
        {
            ResetSession();
            try
            {
                _isContinueSave = DewNetworkManager.startSettings != null && DewNetworkManager.startSettings.continueData != null;
            }
            catch
            {
                _isContinueSave = false;
            }
            Ledger.SuppressUntil(Time.unscaledTime + 5.0);
        }

        public void BeginCausalScope(string scopeName)
        {
            Ledger.EnterScope(scopeName);
        }

        public void EndCausalScope(string scopeName)
        {
            Ledger.ExitScope(scopeName);
        }

        public void SuppressCausalForSeconds(double seconds)
        {
            Ledger.SuppressUntil(Time.unscaledTime + seconds);
        }

        public void OnHeroSpawnedServer(Hero hero)
        {
            if (hero == null || hero.owner == null) return;
            string guid = hero.owner.guid ?? string.Empty;
            if (!_playerJoinTimes.ContainsKey(guid))
            {
                _playerJoinTimes[guid] = Time.unscaledTime;
            }
            if (hero.Skill != null)
            {
                int[] init = new int[]
                {
                    hero.Skill.GetMaxGemCount(HeroSkillLocation.Q),
                    hero.Skill.GetMaxGemCount(HeroSkillLocation.W),
                    hero.Skill.GetMaxGemCount(HeroSkillLocation.E),
                    hero.Skill.GetMaxGemCount(HeroSkillLocation.R),
                    hero.Skill.GetMaxGemCount(HeroSkillLocation.Identity),
                    hero.Skill.GetMaxGemCount(HeroSkillLocation.Movement)
                };
                Ledger.InitializePlayerSlots(guid, init);
            }
        }

        public void OnCorruptedChaosSlotGranted(Hero hero, HeroSkillLocation loc)
        {
            if (hero == null || hero.owner == null) return;
            Ledger.GrantCorruptedChaosSlot(hero.owner.guid, (PactSkillSlot)(int)loc);
        }

        public void Update()
        {
            ModConfig cfg = _getConfig();
            if (cfg == null || !cfg.Data.AntiCheatEnabled) return;
            if (Time.unscaledTime < _nextAuditTick) return;
            _nextAuditTick = Time.unscaledTime + 1.0f;

            HostModCompatDetector.Detect(Policy);

            List<DewPlayer> players = DewPlayer.gamePlayers;
            if (players == null || players.Count == 0)
            {
                players = DewPlayer.lobbyPlayers;
            }
            if (players == null) return;

            bool isServer = NetworkServer.active;
            double now = Time.unscaledTime;

            for (int i = 0; i < players.Count; i++)
            {
                DewPlayer p = players[i];
                if (p == null || !p.isHumanPlayer) continue;
                AuditPlayerTick(p, isServer, cfg.Data, now);
            }
        }

        public bool ValidateIncomingLoadoutRpc(DewPlayer player, HeroLoadoutData newData)
        {
            ModConfig cfg = _getConfig();
            if (cfg == null || !cfg.Data.AntiCheatEnabled || !NetworkServer.active || player == null || newData == null)
            {
                return true;
            }
            if (player.isHostPlayer || player == DewPlayer.local) return true;

            double now = Time.unscaledTime;
            LoadoutAuditInput input = StatSnapshotAdapter.BuildLoadoutInput(player, GetJoinedElapsed(player.guid, now));
            if (input == null) return true;

            // Inspect the incoming payload specifically
            input.SkillQIndex = newData.skillQ;
            input.SkillRIndex = newData.skillR;
            input.SkillTraitIndex = newData.skillTrait;
            input.SkillMovementIndex = newData.skillMovement;
            input.Stars.Clear();
            PopulateIncomingStars(input, newData);

            SanitizedLoadoutPlan plan;
            List<AnomalyRecord> anomalies = ConstellationValidator.Validate(input, Policy.Compat, now, out plan);
            if (anomalies.Count == 0) return true;

            bool shouldSanitize = false;
            for (int i = 0; i < anomalies.Count; i++)
            {
                PactActionVerdict verdict = ProcessAnomaly(player, anomalies[i], cfg.Data, true, now);
                if (verdict == PactActionVerdict.SanitizeBlock || verdict == PactActionVerdict.KickPlayer)
                {
                    shouldSanitize = true;
                }
            }

            if (shouldSanitize && plan.WasModified)
            {
                ApplySanitizedLoadout(newData, plan);
                NotifyClientClamped(player);
            }
            return true;
        }

        public bool ValidateIncomingDejavuRpc(DewPlayer player, ref string itemName)
        {
            ModConfig cfg = _getConfig();
            if (cfg == null || !cfg.Data.AntiCheatEnabled || !NetworkServer.active || player == null || string.IsNullOrEmpty(itemName))
            {
                return true;
            }
            if (player.isHostPlayer || player == DewPlayer.local) return true;

            GameSettingsManager gsm = NetworkedManagerBase<GameSettingsManager>.softInstance;
            bool allowDejavu = gsm == null || gsm.allowDejavu;
            bool relaxLimbo = Policy.Compat != null && Policy.Compat.RelaxLimboDejavu;
            bool banned = gsm != null && gsm.bannedGameItems != null && gsm.bannedGameItems.Contains(itemName);
            bool included = true;
            try
            {
                included = Dew.IsSkillIncludedInGame(itemName) || Dew.IsGemIncludedInGame(itemName);
            }
            catch
            {
                included = true;
            }

            if ((!relaxLimbo && !allowDejavu) || banned || !included)
            {
                AnomalyRecord r = new AnomalyRecord();
                r.RuleId = "AC-L06";
                r.Tier = EvidenceTier.Tier1Deterministic;
                r.PlayerGuid = player.guid ?? string.Empty;
                r.PlayerName = player.playerName ?? string.Empty;
                r.SummaryZh = "拦截非法既视感道具请求";
                r.SummaryEn = "Blocked illegal Deja Vu item RPC";
                r.Detail = "Item=" + itemName;
                r.TimestampSeconds = Time.unscaledTime;

                PactActionVerdict verdict = ProcessAnomaly(player, r, cfg.Data, true, Time.unscaledTime);
                if (verdict == PactActionVerdict.SanitizeBlock || verdict == PactActionVerdict.KickPlayer)
                {
                    itemName = string.Empty;
                    NotifyClientClamped(player);
                    return false;
                }
            }
            return true;
        }

        public bool ValidateIncomingGiveCurrencyRpc(DewPlayer sender, int goldAmount, int dustAmount, DewPlayer target)
        {
            ModConfig cfg = _getConfig();
            if (cfg == null || !cfg.Data.AntiCheatEnabled || !NetworkServer.active || sender == null) return true;
            if (sender.isHostPlayer || sender == DewPlayer.local) return true;

            AnomalyRecord r = CausalProvenanceLedger.ValidateGiveCurrencyRpc(
                sender.guid,
                sender.playerName,
                sender.gold,
                sender.dreamDust,
                goldAmount,
                dustAmount,
                target != null ? target.guid : string.Empty,
                Time.unscaledTime);

            if (r == null) return true;

            PactActionVerdict verdict = ProcessAnomaly(sender, r, cfg.Data, true, Time.unscaledTime);
            return verdict != PactActionVerdict.SanitizeBlock && verdict != PactActionVerdict.KickPlayer;
        }

        public bool ValidateIncomingEquipGemRpc(HeroSkill skill, GemLocation loc, Gem gem)
        {
            ModConfig cfg = _getConfig();
            if (cfg == null || !cfg.Data.AntiCheatEnabled || !NetworkServer.active || skill == null || gem == null) return true;
            Hero hero = skill.entity as Hero;
            DewPlayer owner = hero != null ? hero.owner : null;
            if (owner == null || owner.isHostPlayer || owner == DewPlayer.local) return true;

            int[] auth = Ledger.GetOrCreateAuthorizedSlots(owner.guid);
            int slotIdx = (int)loc.skill;
            int authMax = (slotIdx >= 0 && slotIdx < auth.Length) ? auth[slotIdx] : 0;
            bool hasSame = skill.HasGemOfType(gem.GetType().Name);

            bool allowed = SlotAndEssenceValidator.IsEquipGemSlotAllowed(
                (PactSkillSlot)slotIdx,
                loc.index,
                Math.Max(authMax, skill.GetMaxGemCount(loc.skill)),
                hasSame,
                Policy.Compat);

            if (allowed) return true;

            AnomalyRecord r = new AnomalyRecord();
            r.RuleId = hasSame ? "AC-S03" : ((loc.skill == HeroSkillLocation.Identity || loc.skill == HeroSkillLocation.Movement) ? "AC-S02" : "AC-S01");
            r.Tier = EvidenceTier.Tier1Deterministic;
            r.PlayerGuid = owner.guid ?? string.Empty;
            r.PlayerName = owner.playerName ?? string.Empty;
            r.SummaryZh = hasSame ? "拦截重复精粹装备请求" : "拦截越界精粹槽装备请求";
            r.SummaryEn = hasSame ? "Blocked duplicate Essence equip RPC" : "Blocked out-of-bounds gem slot equip RPC";
            r.Detail = loc.skill.ToString() + "[" + loc.index + "]=" + gem.GetType().Name;
            r.TimestampSeconds = Time.unscaledTime;

            PactActionVerdict verdict = ProcessAnomaly(owner, r, cfg.Data, true, Time.unscaledTime);
            if (verdict == PactActionVerdict.SanitizeBlock || verdict == PactActionVerdict.KickPlayer)
            {
                NotifyClientClamped(owner);
                return false;
            }
            return true;
        }

        public bool ValidateIncomingCastRpc(EntityControl control, AbilityTrigger trigger, int configIndex, bool skipRangeCheck)
        {
            ModConfig cfg = _getConfig();
            if (cfg == null || !cfg.Data.AntiCheatEnabled || !NetworkServer.active || control == null) return true;
            Hero hero = control.entity as Hero;
            DewPlayer owner = hero != null ? hero.owner : null;
            if (owner == null || owner.isHostPlayer || owner == DewPlayer.local) return true;

            bool owned = trigger != null && ReferenceEquals(trigger.owner, hero);
            int cfgCount = (trigger != null && trigger.configs != null) ? trigger.configs.Length : 0;
            bool allowIgnore = trigger != null && trigger.ignoreRangeCheck;

            AnomalyRecord r = CausalProvenanceLedger.ValidateCastRpc(
                owner.guid,
                owner.playerName,
                owned,
                configIndex,
                cfgCount,
                skipRangeCheck,
                allowIgnore,
                Time.unscaledTime);

            if (r == null) return true;
            PactActionVerdict verdict = ProcessAnomaly(owner, r, cfg.Data, true, Time.unscaledTime);
            return verdict != PactActionVerdict.SanitizeBlock && verdict != PactActionVerdict.KickPlayer;
        }

        public bool ValidateIncomingServerConsoleRpc(NetworkConnectionToClient sender)
        {
            ModConfig cfg = _getConfig();
            if (cfg == null || !cfg.Data.AntiCheatEnabled || !NetworkServer.active || sender == null) return true;
            DewPlayer p = RpcResolver.ResolvePlayer(sender);
            if (p == null || p.isHostPlayer || p == DewPlayer.local) return true;

            AnomalyRecord r = new AnomalyRecord();
            r.RuleId = "AC-M02";
            r.Tier = EvidenceTier.Tier1Deterministic;
            r.PlayerGuid = p.guid ?? string.Empty;
            r.PlayerName = p.playerName ?? string.Empty;
            r.SummaryZh = "拦截非房主尝试执行服务端控制台指令";
            r.SummaryEn = "Blocked non-host attempt to execute server console command";
            r.Detail = "ExecuteServerCommand";
            r.TimestampSeconds = Time.unscaledTime;

            PactActionVerdict verdict = ProcessAnomaly(p, r, cfg.Data, true, Time.unscaledTime);
            return verdict != PactActionVerdict.SanitizeBlock && verdict != PactActionVerdict.KickPlayer;
        }

        public void OnGemQualityChangedServer(Gem gem, int oldQuality, int newQuality)
        {
            ModConfig cfg = _getConfig();
            if (cfg == null || !cfg.Data.AntiCheatEnabled || !NetworkServer.active || gem == null || gem.owner == null) return;
            DewPlayer owner = gem.owner.owner;
            if (owner == null) return;

            AnomalyRecord r = Ledger.AuditQualityDelta(owner.guid, owner.playerName, gem.GetType().Name, oldQuality, newQuality, Time.unscaledTime);
            if (r != null) ProcessAnomaly(owner, r, cfg.Data, true, Time.unscaledTime);
        }

        public void OnSkillLevelChangedServer(SkillTrigger skill, int oldLevel, int newLevel)
        {
            ModConfig cfg = _getConfig();
            if (cfg == null || !cfg.Data.AntiCheatEnabled || !NetworkServer.active || skill == null || skill.owner == null) return;
            DewPlayer owner = skill.owner.owner;
            if (owner == null) return;

            AnomalyRecord r = Ledger.AuditSkillLevelDelta(owner.guid, owner.playerName, skill.GetType().Name, oldLevel, newLevel, Time.unscaledTime);
            if (r != null) ProcessAnomaly(owner, r, cfg.Data, true, Time.unscaledTime);
        }

        public void HostManualWarnInChat(string playerGuid)
        {
            if (!NetworkServer.active) return;
            string report = Policy.BuildForensicReport(playerGuid, Loc.IsChinese());
            int nl = report.IndexOf('\n');
            string line = nl > 0 ? report.Substring(0, nl) : report;
            BroadcastChatRaw(line);
        }

        public bool HostManualKick(string playerGuid)
        {
            if (!NetworkServer.active || string.IsNullOrEmpty(playerGuid)) return false;
            List<DewPlayer> list = DewPlayer.allHumanPlayers;
            if (list == null) return false;
            for (int i = 0; i < list.Count; i++)
            {
                DewPlayer p = list[i];
                if (p != null && !p.isHostPlayer && p != DewPlayer.local && string.Equals(p.guid, playerGuid, StringComparison.Ordinal))
                {
                    BroadcastChatRaw(string.Format(
                        Loc.T("[梦境契约] 房主已将 {0} 移出房间（公平性审计）。", "[DreamPact] Host removed {0} from the lobby (fair-play audit)."),
                        p.playerName));
                    p.Kick();
                    return true;
                }
            }
            return false;
        }

        private void AuditPlayerTick(DewPlayer p, bool isServer, PactConfigData cfg, double now)
        {
            string guid = p.guid ?? string.Empty;
            if (!_playerJoinTimes.ContainsKey(guid))
            {
                _playerJoinTimes[guid] = now;
            }

            PlayerAuditState state = Policy.GetOrCreatePlayer(
                guid,
                p.playerName,
                p.selectedHeroType,
                p.isHostPlayer,
                p == DewPlayer.local);

            // 1. Loadout & Constellations (AC-L01..L07)
            LoadoutAuditInput loadoutInput = StatSnapshotAdapter.BuildLoadoutInput(p, GetJoinedElapsed(guid, now));
            if (loadoutInput != null)
            {
                SanitizedLoadoutPlan unusedPlan;
                List<AnomalyRecord> lAnom = ConstellationValidator.Validate(loadoutInput, Policy.Compat, now, out unusedPlan);
                for (int i = 0; i < lAnom.Count; i++)
                {
                    ProcessAnomaly(p, lAnom[i], cfg, isServer, now);
                }
            }

            // 2. Equipment Slots & Duplicate Essences (AC-S01..S04)
            EquipmentAuditInput eqInput = StatSnapshotAdapter.BuildEquipmentInput(p, Ledger, isServer, _isContinueSave);
            if (eqInput != null)
            {
                List<AnomalyRecord> sAnom = SlotAndEssenceValidator.Validate(eqInput, Policy.Compat, now);
                for (int i = 0; i < sAnom.Count; i++)
                {
                    ProcessAnomaly(p, sAnom[i], cfg, isServer, now);
                }
            }

            // 3. Stats, Prefab Base/Scaling, 6-Processor FinalStats Residual & Invuln (AC-E01..E05)
            StatAuditInput statInput = StatSnapshotAdapter.BuildStatInput(p, _isContinueSave);
            if (statInput != null)
            {
                List<AnomalyRecord> eAnom = StatAuditCalculator.Evaluate(statInput, state, Policy.Compat, now);
                for (int i = 0; i < eAnom.Count; i++)
                {
                    ProcessAnomaly(p, eAnom[i], cfg, isServer, now);
                }
            }

            // 4. Server-side currency delta and movement warp checks
            if (isServer && p.hero != null && p.hero.Control != null)
            {
                AuditCurrencyDelta(p, guid, cfg, now);
                AuditMovementStep(p, state, guid, cfg, now);
            }
        }

        private void AuditCurrencyDelta(DewPlayer p, string guid, PactConfigData cfg, double now)
        {
            int prevG, prevD, prevP;
            if (_lastGold.TryGetValue(guid, out prevG))
            {
                AnomalyRecord rg = Ledger.AuditCurrencyJump(guid, p.playerName, "Gold", prevG, p.gold, now);
                if (rg != null) ProcessAnomaly(p, rg, cfg, true, now);
            }
            if (_lastDust.TryGetValue(guid, out prevD))
            {
                AnomalyRecord rd = Ledger.AuditCurrencyJump(guid, p.playerName, "DreamDust", prevD, p.dreamDust, now);
                if (rd != null) ProcessAnomaly(p, rd, cfg, true, now);
            }
            if (_lastPlat.TryGetValue(guid, out prevP))
            {
                AnomalyRecord rp = Ledger.AuditCurrencyJump(guid, p.playerName, "Platinum", prevP, p.platinumCoin, now);
                if (rp != null) ProcessAnomaly(p, rp, cfg, true, now);
            }
            _lastGold[guid] = p.gold;
            _lastDust[guid] = p.dreamDust;
            _lastPlat[guid] = p.platinumCoin;
        }

        private void AuditMovementStep(DewPlayer p, PlayerAuditState state, string guid, PactConfigData cfg, double now)
        {
            ZoneManager zm = NetworkedManagerBase<ZoneManager>.softInstance;
            if (zm != null && zm.isInAnyTransition) return;

            EntityControl ctrl = p.hero.Control;
            Vector3 cur = ctrl.agentPosition;
            Vector3 prev;
            double prevT;
            if (_lastPositions.TryGetValue(guid, out prev) && _lastPosTimes.TryGetValue(guid, out prevT))
            {
                float dt = (float)(now - prevT);
                float dx = cur.x - prev.x;
                float dz = cur.z - prev.z;
                float horiz = (float)Math.Sqrt(dx * dx + dz * dz);
                bool exempt = ctrl.isDisplacing || ctrl.isDashing || ctrl.isDodging || p.hero.isKnockedOut;
                AnomalyRecord rw = CausalProvenanceLedger.ValidatePositionStep(state, horiz, dt, ctrl.currentMaxAgentSpeed, exempt, now);
                if (rw != null) ProcessAnomaly(p, rw, cfg, true, now);
            }
            _lastPositions[guid] = cur;
            _lastPosTimes[guid] = now;
        }

        private PactActionVerdict ProcessAnomaly(DewPlayer player, AnomalyRecord anomaly, PactConfigData cfg, bool isServer, double now)
        {
            bool effectiveServer = isServer && !ShapeOfDreamsDreamPact.IsHostingCrossPlayLobbySafe();
            bool broadcast;
            PactActionVerdict verdict = Policy.RecordAndDecide(anomaly, cfg, effectiveServer, now, out broadcast);
            if (verdict == PactActionVerdict.None) return verdict;

            if (broadcast && effectiveServer)
            {
                string summary = Loc.IsChinese() ? anomaly.SummaryZh : anomaly.SummaryEn;
                BroadcastChatRaw(string.Format(
                    Loc.T("[梦境契约·公平审计] {0} 触发 [{1}]：{2}", "[DreamPact Fair-Play] {0} flagged [{1}]: {2}"),
                    anomaly.PlayerName,
                    anomaly.RuleId,
                    summary));
            }

            if (verdict == PactActionVerdict.KickPlayer && effectiveServer && player != null && !player.isHostPlayer && player != DewPlayer.local)
            {
                if (cfg.AutoKickBroadcastNotice)
                {
                    BroadcastChatRaw(string.Format(
                        Loc.T("[梦境契约] 已自动移出 {0}（确认触发 {1}）。", "[DreamPact] Auto-removed {0} (confirmed {1})."),
                        player.playerName,
                        anomaly.RuleId));
                }
                player.Kick();
            }

            if (_setStatus != null && anomaly.Tier == EvidenceTier.Tier1Deterministic)
            {
                string sum = Loc.IsChinese() ? anomaly.SummaryZh : anomaly.SummaryEn;
                _setStatus(string.Format(
                    Loc.T("公平告警：{0} [{1}] {2}", "Integrity alert: {0} [{1}] {2}"),
                    anomaly.PlayerName,
                    anomaly.RuleId,
                    sum));
            }

            return verdict;
        }

        private double GetJoinedElapsed(string guid, double now)
        {
            double t;
            if (!string.IsNullOrEmpty(guid) && _playerJoinTimes.TryGetValue(guid, out t))
            {
                return Math.Max(0.0, now - t);
            }
            return 0.0;
        }

        private static void PopulateIncomingStars(LoadoutAuditInput input, HeroLoadoutData data)
        {
            Hero prefab = null;
            try
            {
                if (!string.IsNullOrEmpty(input.HeroTypeName))
                {
                    prefab = DewResources.GetByShortTypeName<Hero>(input.HeroTypeName, ResourceLoadSettings.Light);
                }
            }
            catch { }

            AddStarList(input.Stars, data.cDestruction, PactStarCategory.Destruction, prefab, data);
            AddStarList(input.Stars, data.cLife, PactStarCategory.Life, prefab, data);
            AddStarList(input.Stars, data.cImagination, PactStarCategory.Imagination, prefab, data);
            AddStarList(input.Stars, data.cFlexible, PactStarCategory.Flexible, prefab, data);
        }

        private static void AddStarList(List<StarEntrySnapshot> dst, List<LoadoutStarItem> src, PactStarCategory cat, Hero heroPrefab, HeroLoadoutData data)
        {
            if (src == null) return;
            for (int i = 0; i < src.Count; i++)
            {
                LoadoutStarItem item = src[i];
                StarEntrySnapshot s = new StarEntrySnapshot();
                s.Name = item.name ?? string.Empty;
                s.Level = item.level;
                s.ListCategory = cat;
                s.PrefabCategory = cat;
                s.MaxLevel = 1;
                try
                {
                    s.IsIncludedInGame = !string.IsNullOrEmpty(s.Name) && Dew.IsStarIncludedInGame(s.Name);
                    StarEffect p = DewResources.GetByShortTypeName<StarEffect>(s.Name, ResourceLoadSettings.Light);
                    if (p != null)
                    {
                        s.PrefabCategory = (PactStarCategory)(int)p.type;
                        s.MaxLevel = p.maxStarLevel > 0 ? p.maxStarLevel : 1;
                        s.RequiredMasteryLevel = p.requiredLevel;
                        if (p.heroType != null && heroPrefab != null) s.MatchesHero = p.heroType == heroPrefab.GetType();
                        if (heroPrefab != null) s.IsIncompatible = p.IsIncompatibleWith(heroPrefab, data);
                    }
                    else
                    {
                        s.IsIncludedInGame = false;
                    }
                }
                catch { }
                dst.Add(s);
            }
        }

        private static void ApplySanitizedLoadout(HeroLoadoutData data, SanitizedLoadoutPlan plan)
        {
            data.skillQ = plan.ClampedSkillQ;
            data.skillR = plan.ClampedSkillR;
            data.skillTrait = plan.ClampedSkillTrait;
            data.skillMovement = plan.ClampedSkillMovement;
            ReplaceStarList(data.cDestruction, plan.ValidDestruction);
            ReplaceStarList(data.cLife, plan.ValidLife);
            ReplaceStarList(data.cImagination, plan.ValidImagination);
            ReplaceStarList(data.cFlexible, plan.ValidFlexible);
        }

        private static void ReplaceStarList(List<LoadoutStarItem> target, List<StarEntrySnapshot> valid)
        {
            if (target == null) return;
            target.Clear();
            for (int i = 0; i < valid.Count; i++)
            {
                LoadoutStarItem item = new LoadoutStarItem();
                item.name = valid[i].Name;
                item.level = valid[i].Level;
                target.Add(item);
            }
        }

        private static void NotifyClientClamped(DewPlayer player)
        {
            if (player == null) return;
            try
            {
                ChatManager cm = NetworkedManagerBase<ChatManager>.softInstance;
                if (cm != null && player.connectionToClient != null)
                {
                    ChatManager.Message msg = new ChatManager.Message();
                    msg.type = ChatManager.MessageType.Raw;
                    msg.content = Loc.T(
                        "[梦境契约] 检测到超出原版规则的构筑/操作，房主已自动修正或拦截。",
                        "[DreamPact] Out-of-bounds loadout or action was clamped/blocked by Host fair-play guard.");
                    cm.SendChatMessage(player.connectionToClient, msg);
                }
            }
            catch
            {
            }
        }

        private static void BroadcastChatRaw(string content)
        {
            if (string.IsNullOrEmpty(content)) return;
            try
            {
                ChatManager cm = NetworkedManagerBase<ChatManager>.softInstance;
                if (cm != null && NetworkServer.active)
                {
                    ChatManager.Message msg = new ChatManager.Message();
                    msg.type = ChatManager.MessageType.Raw;
                    msg.content = content;
                    cm.BroadcastMessage(msg);
                }
            }
            catch
            {
            }
        }
    }
}
