using System;
using System.Collections.Generic;
using Mirror;
using UnityEngine;
using ShapeOfDreamsDreamPact.Core;
using ShapeOfDreamsDreamPact.Network;

namespace ShapeOfDreamsDreamPact.Escort
{
    /// <summary>
    /// Host-only Rift / Portal Readiness Check via ZoneManager.AddTravelToNodeInterrupt.
    /// Detects unclaimed Chaos/Choice shrines, unspent Dream Dust at available Upgrade Wells,
    /// active Merchant shopping (exact CustomRpc for modded clients + proximity/interact heuristic
    /// for 100% unmodded vanilla clients), and unpicked Legendary/Unique ground drops.
    /// </summary>
    internal sealed class RiftReadinessService : IDisposable
    {
        private const double VanillaShopActivityWindowSeconds = 12.0;
        private const float VanillaShopProximityMeters = 8.0f;

        private readonly Func<ModConfig> _getConfig;
        private readonly PactSyncService _sync;
        private readonly RiftReadinessEvaluator _evaluator = new RiftReadinessEvaluator();
        private readonly Dictionary<string, double> _lastMerchantInteractAt = new Dictionary<string, double>(StringComparer.Ordinal);
        private readonly Dictionary<string, PropEnt_Merchant_Base> _lastMerchant = new Dictionary<string, PropEnt_Merchant_Base>(StringComparer.Ordinal);

        public RiftReadinessService(Func<ModConfig> getConfig, PactSyncService sync)
        {
            _getConfig = getConfig;
            _sync = sync;
        }

        public void Dispose()
        {
            ResetRoom();
        }

        public void ResetRoom()
        {
            _evaluator.Reset();
            _lastMerchantInteractAt.Clear();
            _lastMerchant.Clear();
        }

        public void RecordMerchantActivity(PropEnt_Merchant_Base merchant, DewPlayer player)
        {
            if (!NetworkServer.active || merchant == null || player == null || string.IsNullOrEmpty(player.guid)) return;
            _lastMerchantInteractAt[player.guid] = Time.unscaledTime;
            _lastMerchant[player.guid] = merchant;
        }

        /// <summary>
        /// Evaluates room readiness on travel interrupt. Returns true to interrupt travel (SoftGate only).
        /// </summary>
        public bool OnTravelInterrupt(EventInfoTravelToNodeInterrupt ev)
        {
            if (!NetworkServer.active) return false;
            ModConfig cfg = _getConfig();
            if (cfg == null || cfg.Data.RiftReadinessMode == RiftReadinessMode.Off)
            {
                return false;
            }
            RiftReadinessMode effectiveMode = (cfg.Data.PureClientCrossPlayMode || ShapeOfDreamsDreamPact.IsHostingCrossPlayLobbySafe())
                && cfg.Data.RiftReadinessMode == RiftReadinessMode.SoftGate
                ? RiftReadinessMode.Advisory
                : cfg.Data.RiftReadinessMode;

            List<DewPlayer> players = DewPlayer.gamePlayers;
            if (players == null || players.Count <= 1) return false;

            RoomReadinessSnapshot snap = ScanRoomReadiness(players);
            RiftReadinessDecision decision = _evaluator.Evaluate(
                snap,
                effectiveMode,
                ev.to,
                cfg.Data.RiftSoftGateOverrideSeconds,
                Time.unscaledTime);

            if (decision.ShouldBroadcastNotice)
            {
                string summary = Loc.IsChinese() ? decision.SummaryZh : decision.SummaryEn;
                string line = decision.ShouldInterruptTravel
                    ? string.Format(
                        Loc.T("[梦境契约] 稍等？{0}（{1:0}秒内再次交互裂隙可强制出发）",
                            "[DreamPact] Wait? {0} (interact Rift again within {1:0}s to travel anyway)"),
                        summary,
                        cfg.Data.RiftSoftGateOverrideSeconds)
                    : string.Format(
                        Loc.T("[梦境契约] 离房提醒：{0}", "[DreamPact] Room check: {0}"),
                        summary);
                BroadcastChat(line);
            }

            return decision.ShouldInterruptTravel;
        }

        private RoomReadinessSnapshot ScanRoomReadiness(List<DewPlayer> players)
        {
            RoomReadinessSnapshot snap = new RoomReadinessSnapshot();
            GameManager gm = NetworkedManagerBase<GameManager>.softInstance;
            double now = Time.unscaledTime;

            // Collect active shrines in current room
            List<Shrine> allShrines = new List<Shrine>();
            ListReturnHandle<Shrine> shrineHandle;
            try
            {
                List<Shrine> found = Dew.FindAllActorsOfType<Shrine>(out shrineHandle);
                if (found != null)
                {
                    for (int i = 0; i < found.Count; i++)
                    {
                        if (found[i] != null && found[i].isActive && found[i].isAvailable)
                        {
                            allShrines.Add(found[i]);
                        }
                    }
                }
                shrineHandle.Return();
            }
            catch
            {
            }

            // Count unpicked Legendary / Unique ground items
            ListReturnHandle<SkillTrigger> skHandle;
            try
            {
                List<SkillTrigger> skills = Dew.FindAllActorsOfType<SkillTrigger>(out skHandle);
                if (skills != null)
                {
                    for (int i = 0; i < skills.Count; i++)
                    {
                        SkillTrigger st = skills[i];
                        if (st != null && st.isActive && st.owner == null && st.handOwner == null && st.rarity >= Rarity.Legendary)
                        {
                            snap.UnpickedHighRarityDrops++;
                        }
                    }
                }
                skHandle.Return();
            }
            catch
            {
            }

            ListReturnHandle<Gem> gemHandle;
            try
            {
                List<Gem> gems = Dew.FindAllActorsOfType<Gem>(out gemHandle);
                if (gems != null)
                {
                    for (int i = 0; i < gems.Count; i++)
                    {
                        Gem g = gems[i];
                        if (g != null && g.isActive && g.owner == null && g.handOwner == null && g.rarity >= Rarity.Legendary)
                        {
                            snap.UnpickedHighRarityDrops++;
                        }
                    }
                }
                gemHandle.Return();
            }
            catch
            {
            }

            // Evaluate each alive human player
            for (int i = 0; i < players.Count; i++)
            {
                DewPlayer p = players[i];
                if (p == null || !p.isHumanPlayer || p.hero == null || p.hero.isKnockedOut) continue;

                PlayerReadinessItem item = new PlayerReadinessItem();
                item.PlayerName = p.playerName ?? string.Empty;
                item.DreamDust = p.dreamDust;

                int minUpgradeCost = ComputeCheapestUpgradeCost(p.hero, gm);

                for (int s = 0; s < allShrines.Count; s++)
                {
                    Shrine sh = allShrines[s];
                    if (sh.maxUseCountPerPlayer > 0 && sh.GetUseCountByPlayer(p) >= sh.maxUseCountPerPlayer)
                    {
                        continue;
                    }
                    if (sh is ChoiceShrine || sh is Shrine_Chaos || sh is Shrine_CorruptedChaos)
                    {
                        item.HasUnclaimedChaosOrChoice = true;
                    }
                    else if (sh is EditSkillShrine && !Protection.EquipmentLockService.IsDestructiveEditShrine((EditSkillShrine)sh))
                    {
                        if (minUpgradeCost > 0 && p.dreamDust >= minUpgradeCost)
                        {
                            item.HasUnspentDustAtWell = true;
                        }
                    }
                }

                item.IsShoppingAtMerchant = IsPlayerShopping(p, now);

                if (item.HasUnclaimedChaosOrChoice || item.HasUnspentDustAtWell || item.IsShoppingAtMerchant)
                {
                    snap.Players.Add(item);
                }
            }

            return snap;
        }

        private bool IsPlayerShopping(DewPlayer p, double now)
        {
            bool reportedOpen;
            if (_sync != null && _sync.TryGetReportedShopUiOpen(p.guid, out reportedOpen))
            {
                return reportedOpen;
            }

            // Local host exact check
            if (p == DewPlayer.local)
            {
                try
                {
                    FloatingWindowManager fwm = ManagerBase<FloatingWindowManager>.softInstance;
                    if (fwm != null && fwm.currentTarget is PropEnt_Merchant_Base) return true;
                }
                catch { }
            }

            // 100% unmodded vanilla client fallback heuristic
            double lastAt;
            PropEnt_Merchant_Base merchant;
            if (!string.IsNullOrEmpty(p.guid)
                && _lastMerchantInteractAt.TryGetValue(p.guid, out lastAt)
                && (now - lastAt) <= VanillaShopActivityWindowSeconds
                && _lastMerchant.TryGetValue(p.guid, out merchant)
                && merchant != null && merchant.isActive && p.hero != null)
            {
                float dist = Vector3.Distance(p.hero.agentPosition, merchant.agentPosition);
                return dist <= VanillaShopProximityMeters;
            }
            return false;
        }

        private static int ComputeCheapestUpgradeCost(Hero hero, GameManager gm)
        {
            if (hero == null || hero.Skill == null || gm == null) return 60;
            int minCost = int.MaxValue;
            try
            {
                HeroSkillLocation[] locs = new HeroSkillLocation[] { HeroSkillLocation.Q, HeroSkillLocation.W, HeroSkillLocation.E, HeroSkillLocation.R };
                for (int i = 0; i < locs.Length; i++)
                {
                    SkillTrigger st = hero.Skill.GetSkill(locs[i]);
                    if (st != null && st.isLevelUpEnabled)
                    {
                        int c = gm.GetSkillUpgradeDreamDustCost(st);
                        if (c > 0 && c < minCost) minCost = c;
                    }
                }
                if (hero.Skill.gems != null)
                {
                    foreach (KeyValuePair<GemLocation, Gem> kv in hero.Skill.gems)
                    {
                        if (kv.Value != null)
                        {
                            int c = gm.GetGemUpgradeDreamDustCost(kv.Value);
                            if (c > 0 && c < minCost) minCost = c;
                        }
                    }
                }
            }
            catch
            {
            }
            return minCost == int.MaxValue ? 60 : minCost;
        }

        private static void BroadcastChat(string content)
        {
            try
            {
                ChatManager cm = NetworkedManagerBase<ChatManager>.softInstance;
                if (cm == null) return;
                ChatManager.Message msg = new ChatManager.Message();
                msg.type = ChatManager.MessageType.Raw;
                msg.content = content;
                cm.BroadcastMessage(msg);
            }
            catch
            {
            }
        }
    }
}
