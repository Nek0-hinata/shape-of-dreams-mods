using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Mirror;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ShapeOfDreamsDreamPact.AntiCheat;
using ShapeOfDreamsDreamPact.Core;

namespace ShapeOfDreamsDreamPact.UI
{
    /// <summary>
    /// 4-Tab Teammate Forensic Inspector hosted inside the DreamPact F10 Hub:
    ///   [1] Gear & Sockets (shows ALL slots including hidden Identity slots >3 + duplicates)
    ///   [2] Constellations & Deja Vu (4 trees with count/max and level/max)
    ///   [3] Live vs Expected Stats (6-processor deterministic baseline diff)
    ///   [4] Forensic Log & Actions (Copy Report, Guest Leave Lobby, Host Warn/Kick with confirm)
    /// </summary>
    internal sealed class SquadInspectorView
    {
        private readonly AntiCheatService _antiCheat;
        private readonly Action<string> _setStatus;

        private Transform _playerListParent;
        private TextMeshProUGUI _detailTitle;
        private TextMeshProUGUI _detailBody;
        private Button[] _subTabButtons;
        private TextMeshProUGUI[] _subTabLabels;
        private Button _warnBtn;
        private Button _kickBtn;
        private Button _leaveBtn;
        private TextMeshProUGUI _kickBtnText;
        private TextMeshProUGUI _copyBtnText;
        private TextMeshProUGUI _warnBtnText;
        private TextMeshProUGUI _leaveBtnText;

        private string _selectedGuid = string.Empty;
        private int _activeSubTab;
        private bool _kickArmed;
        private float _kickArmedUntil;

        private readonly List<Button> _playerButtons = new List<Button>();
        private readonly List<TextMeshProUGUI> _playerButtonLabels = new List<TextMeshProUGUI>();
        private readonly List<string> _playerButtonGuids = new List<string>();

        public SquadInspectorView(AntiCheatService antiCheat, Action<string> setStatus)
        {
            _antiCheat = antiCheat;
            _setStatus = setStatus;
        }

        public void SelectPlayer(string guid)
        {
            _selectedGuid = guid ?? string.Empty;
            _kickArmed = false;
            Refresh();
        }

        public void Build(Transform parent)
        {
            // Left column: player roster (210px)
            Image leftPanel = PactUiPrimitives.CreatePanel(parent, "RosterCol", PactTheme.SurfaceCard);
            RectTransform lRt = leftPanel.rectTransform;
            lRt.anchorMin = new Vector2(0f, 0f);
            lRt.anchorMax = new Vector2(0f, 1f);
            lRt.pivot = new Vector2(0f, 0.5f);
            lRt.offsetMin = new Vector2(0f, 0f);
            lRt.offsetMax = new Vector2(210f, 0f);

            VerticalLayoutGroup lvlg = leftPanel.gameObject.AddComponent<VerticalLayoutGroup>();
            lvlg.padding = new RectOffset(8, 8, 8, 8);
            lvlg.spacing = 6f;
            lvlg.childControlWidth = true;
            lvlg.childControlHeight = true;
            lvlg.childForceExpandWidth = true;
            lvlg.childForceExpandHeight = false;
            _playerListParent = leftPanel.transform;

            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                TextMeshProUGUI lbl;
                Button b = PactUiPrimitives.CreateButton(_playerListParent, "PlayerSlot_" + i, "-", PactTheme.SurfaceRaised, 13f, delegate
                {
                    if (idx < _playerButtonGuids.Count) SelectPlayer(_playerButtonGuids[idx]);
                }, out lbl);
                b.gameObject.AddComponent<LayoutElement>().preferredHeight = 40f;
                lbl.alignment = TextAlignmentOptions.MidlineLeft;
                _playerButtons.Add(b);
                _playerButtonLabels.Add(lbl);
                _playerButtonGuids.Add(string.Empty);
                b.gameObject.SetActive(false);
            }

            // Right column: 4 sub-tabs + forensic detail + action footer
            Image rightPanel = PactUiPrimitives.CreatePanel(parent, "DetailCol", PactTheme.SurfaceCard);
            RectTransform rRt = rightPanel.rectTransform;
            rRt.anchorMin = new Vector2(0f, 0f);
            rRt.anchorMax = new Vector2(1f, 1f);
            rRt.offsetMin = new Vector2(220f, 0f);
            rRt.offsetMax = Vector2.zero;

            // Sub-tab bar
            GameObject subBar = new GameObject("SubTabs", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            subBar.transform.SetParent(rightPanel.transform, false);
            RectTransform sbRt = (RectTransform)subBar.transform;
            sbRt.anchorMin = new Vector2(0f, 1f);
            sbRt.anchorMax = new Vector2(1f, 1f);
            sbRt.pivot = new Vector2(0.5f, 1f);
            sbRt.offsetMin = new Vector2(10f, -42f);
            sbRt.offsetMax = new Vector2(-10f, -8f);
            HorizontalLayoutGroup shlg = subBar.GetComponent<HorizontalLayoutGroup>();
            shlg.spacing = 6f;
            shlg.childControlWidth = true;
            shlg.childControlHeight = true;
            shlg.childForceExpandWidth = true;

            _subTabButtons = new Button[4];
            _subTabLabels = new TextMeshProUGUI[4];
            for (int i = 0; i < 4; i++)
            {
                int tabIdx = i;
                TextMeshProUGUI lbl;
                _subTabButtons[i] = PactUiPrimitives.CreateButton(subBar.transform, "SubTab_" + i, "", PactTheme.SurfaceRaised, 13f, delegate
                {
                    _activeSubTab = tabIdx;
                    Refresh();
                }, out lbl);
                _subTabLabels[i] = lbl;
            }

            _detailTitle = PactUiPrimitives.CreateText(rightPanel.transform, "DetailTitle", "", 15f, PactTheme.Gold, TextAlignmentOptions.MidlineLeft);
            _detailTitle.rectTransform.anchorMin = new Vector2(0f, 1f);
            _detailTitle.rectTransform.anchorMax = new Vector2(1f, 1f);
            _detailTitle.rectTransform.offsetMin = new Vector2(12f, -72f);
            _detailTitle.rectTransform.offsetMax = new Vector2(-12f, -46f);

            _detailBody = PactUiPrimitives.CreateText(rightPanel.transform, "DetailBody", "", 13f, PactTheme.Text, TextAlignmentOptions.TopLeft);
            _detailBody.rectTransform.anchorMin = new Vector2(0f, 0f);
            _detailBody.rectTransform.anchorMax = new Vector2(1f, 1f);
            _detailBody.rectTransform.offsetMin = new Vector2(12f, 52f);
            _detailBody.rectTransform.offsetMax = new Vector2(-12f, -76f);

            // Footer action bar
            GameObject footer = new GameObject("Actions", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            footer.transform.SetParent(rightPanel.transform, false);
            RectTransform fRt = (RectTransform)footer.transform;
            fRt.anchorMin = new Vector2(0f, 0f);
            fRt.anchorMax = new Vector2(1f, 0f);
            fRt.pivot = new Vector2(0.5f, 0f);
            fRt.offsetMin = new Vector2(10f, 8f);
            fRt.offsetMax = new Vector2(-10f, 44f);
            HorizontalLayoutGroup fhlg = footer.GetComponent<HorizontalLayoutGroup>();
            fhlg.spacing = 8f;
            fhlg.childControlWidth = true;
            fhlg.childControlHeight = true;
            fhlg.childForceExpandWidth = true;

            PactUiPrimitives.CreateButton(footer.transform, "CopyBtn", "", PactTheme.SurfaceRaised, 13f, OnCopyReport, out _copyBtnText);
            _warnBtn = PactUiPrimitives.CreateButton(footer.transform, "WarnBtn", "", new Color(0.42f, 0.28f, 0.08f, 1f), 13f, OnWarnPlayer, out _warnBtnText);
            _kickBtn = PactUiPrimitives.CreateButton(footer.transform, "KickBtn", "", PactTheme.CrimsonBg, 13f, OnKickPlayer, out _kickBtnText);
            _leaveBtn = PactUiPrimitives.CreateButton(footer.transform, "LeaveBtn", "", PactTheme.CrimsonBg, 13f, OnLeaveLobby, out _leaveBtnText);

            RefreshLocalization();
        }

        public void RefreshLocalization()
        {
            if (_subTabLabels == null) return;
            _subTabLabels[0].text = Loc.T("装备与槽位", "Gear & Sockets");
            _subTabLabels[1].text = Loc.T("星座与既视感", "Constellations");
            _subTabLabels[2].text = Loc.T("面板公式核验", "Stats Audit");
            _subTabLabels[3].text = Loc.T("公平日志", "Forensics");
            if (_copyBtnText != null) _copyBtnText.text = Loc.T("复制审计报告", "Copy Report");
            if (_warnBtnText != null) _warnBtnText.text = Loc.T("聊天警告", "Warn in Chat");
            if (_leaveBtnText != null) _leaveBtnText.text = Loc.T("退出当前房间", "Leave Lobby");
            UpdateKickButtonLabel();
        }

        public void Refresh()
        {
            if (_detailBody == null) return;

            if (_kickArmed && Time.unscaledTime > _kickArmedUntil)
            {
                _kickArmed = false;
            }

            List<DewPlayer> players = DewPlayer.gamePlayers;
            if (players == null || players.Count == 0) players = DewPlayer.lobbyPlayers;

            List<DewPlayer> humans = new List<DewPlayer>();
            if (players != null)
            {
                for (int i = 0; i < players.Count; i++)
                {
                    if (players[i] != null && players[i].isHumanPlayer) humans.Add(players[i]);
                }
            }

            DewPlayer selected = null;
            for (int i = 0; i < humans.Count; i++)
            {
                if (string.Equals(humans[i].guid, _selectedGuid, StringComparison.Ordinal))
                {
                    selected = humans[i];
                    break;
                }
            }
            if (selected == null && humans.Count > 0)
            {
                selected = humans[0];
                _selectedGuid = selected.guid ?? string.Empty;
            }

            for (int i = 0; i < _playerButtons.Count; i++)
            {
                if (i < humans.Count)
                {
                    DewPlayer p = humans[i];
                    _playerButtons[i].gameObject.SetActive(true);
                    _playerButtonGuids[i] = p.guid ?? string.Empty;
                    PlayerAuditState st = _antiCheat.Policy.GetOrCreatePlayer(p.guid, p.playerName, p.selectedHeroType, p.isHostPlayer, p == DewPlayer.local);
                    string badge = st.Integrity == IntegrityLevel.Tampered ? "[!]" : (st.Integrity == IntegrityLevel.Advisory ? "[?]" : "[OK]");
                    _playerButtonLabels[i].text = badge + " " + p.playerName + (p.isHostPlayer ? " *" : "");
                    Image img = _playerButtons[i].GetComponent<Image>();
                    if (img != null)
                    {
                        img.color = ReferenceEquals(p, selected) ? PactTheme.SurfaceSelected : PactTheme.SurfaceRaised;
                    }
                }
                else
                {
                    _playerButtons[i].gameObject.SetActive(false);
                }
            }

            for (int i = 0; i < _subTabButtons.Length; i++)
            {
                Image img = _subTabButtons[i].GetComponent<Image>();
                if (img != null) img.color = i == _activeSubTab ? PactTheme.SurfaceSelected : PactTheme.SurfaceRaised;
            }

            bool isServer = NetworkServer.active;
            bool canModerateTarget = isServer && selected != null && !selected.isHostPlayer && selected != DewPlayer.local;
            if (_warnBtn != null) _warnBtn.gameObject.SetActive(isServer && selected != null);
            if (_kickBtn != null) _kickBtn.gameObject.SetActive(canModerateTarget);
            if (_leaveBtn != null) _leaveBtn.gameObject.SetActive(!isServer && NetworkClient.active);
            UpdateKickButtonLabel();

            if (selected == null)
            {
                _detailTitle.text = Loc.T("未加入联机或单局会话", "No active run or lobby session");
                _detailBody.text = Loc.T(
                    "进入大厅或对局后，可在此实时核验全队装备槽位、隐藏身份槽精粹、星座等级与面板公式偏差。",
                    "Enter a lobby or run to inspect teammates' sockets (including hidden Identity slots), Constellations, and stat formula residuals.");
                return;
            }

            PlayerAuditState audit = _antiCheat.Policy.GetOrCreatePlayer(
                selected.guid, selected.playerName, selected.selectedHeroType, selected.isHostPlayer, selected == DewPlayer.local);

            _detailTitle.text = string.Format(
                CultureInfo.InvariantCulture,
                "{0} ({1})  |  {2}  |  T1:{3} T2:{4} T3:{5}",
                selected.playerName,
                selected.selectedHeroType,
                FormatIntegrity(audit.Integrity),
                audit.Tier1Strikes,
                audit.Tier2Count,
                audit.Tier3Count);

            if (_activeSubTab == 0) _detailBody.text = BuildGearTab(selected);
            else if (_activeSubTab == 1) _detailBody.text = BuildConstellationsTab(selected);
            else if (_activeSubTab == 2) _detailBody.text = BuildStatsTab(selected, audit);
            else _detailBody.text = BuildForensicsTab(audit);
        }

        private string BuildGearTab(DewPlayer p)
        {
            if (p.hero == null || p.hero.Skill == null)
            {
                return Loc.T("角色尚未生成（大厅中）。", "Traveler not spawned yet (in lobby).");
            }

            HeroSkill hs = p.hero.Skill;
            StringBuilder sb = new StringBuilder();
            HeroSkillLocation[] slots = new HeroSkillLocation[]
            {
                HeroSkillLocation.Q, HeroSkillLocation.W, HeroSkillLocation.E, HeroSkillLocation.R,
                HeroSkillLocation.Identity, HeroSkillLocation.Movement
            };

            Dictionary<string, int> gemCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            if (hs.gems != null)
            {
                foreach (KeyValuePair<GemLocation, Gem> kv in hs.gems)
                {
                    if (kv.Value == null) continue;
                    string n = kv.Value.GetType().Name;
                    int c;
                    gemCounts.TryGetValue(n, out c);
                    gemCounts[n] = c + 1;
                }
            }

            for (int i = 0; i < slots.Length; i++)
            {
                HeroSkillLocation loc = slots[i];
                SkillTrigger st = hs.GetSkill(loc);
                int maxGems = hs.GetMaxGemCount(loc);
                string skName = st != null ? (st.GetActorReadableName() + " Lv." + st.level) : "-";
                string warn = ((loc == HeroSkillLocation.Movement && maxGems > 0) || maxGems > 4) ? " [!!]" : "";
                sb.AppendFormat(CultureInfo.InvariantCulture, "[{0}] {1}  (Slots: {2}){3}\n", loc, skName, maxGems, warn);

                if (hs.gems != null)
                {
                    foreach (KeyValuePair<GemLocation, Gem> kv in hs.gems)
                    {
                        if (kv.Key.skill != loc || kv.Value == null) continue;
                        int cnt;
                        gemCounts.TryGetValue(kv.Value.GetType().Name, out cnt);
                        string flags = string.Empty;
                        if (cnt > 1) flags += " [DUP]";
                        if (kv.Key.index >= maxGems || kv.Key.index >= 4) flags += " [OOB]";
                        sb.AppendFormat(CultureInfo.InvariantCulture, "    • [{0}] {1} ({2}%){3}\n",
                            kv.Key.index + 1, kv.Value.GetActorReadableName(), kv.Value.quality, flags);
                    }
                }
            }
            return sb.ToString();
        }

        private string BuildConstellationsTab(DewPlayer p)
        {
            HeroLoadoutData ld = (p.hero != null && p.hero.loadout != null) ? p.hero.loadout : p.selectedLoadout;
            if (ld == null) return Loc.T("暂无星座数据。", "No constellation data available.");

            Hero prefab = null;
            try { if (!string.IsNullOrEmpty(p.selectedHeroType)) prefab = DewResources.GetByShortTypeName<Hero>(p.selectedHeroType, ResourceLoadSettings.Light); }
            catch { }

            StringBuilder sb = new StringBuilder();
            if (!string.IsNullOrEmpty(p.selectedDejavuItem))
            {
                sb.Append(Loc.T("既视感道具：", "Deja Vu: ")).AppendLine(p.selectedDejavuItem);
            }
            AppendStarGroup(sb, Loc.T("毁灭", "Destruction"), ld.cDestruction, prefab != null ? prefab.GetConstellationSettings(StarType.Destruction) : null);
            AppendStarGroup(sb, Loc.T("生命", "Life"), ld.cLife, prefab != null ? prefab.GetConstellationSettings(StarType.Life) : null);
            AppendStarGroup(sb, Loc.T("想象", "Imagination"), ld.cImagination, prefab != null ? prefab.GetConstellationSettings(StarType.Imagination) : null);
            AppendStarGroup(sb, Loc.T("灵活", "Flexible"), ld.cFlexible, prefab != null ? prefab.GetConstellationSettings(StarType.Flexible) : null);
            return sb.ToString();
        }

        private static void AppendStarGroup(StringBuilder sb, string title, List<LoadoutStarItem> list, HeroConstellationSettings cfg)
        {
            int count = list != null ? list.Count : 0;
            int max = cfg != null ? cfg.maxCount : 4;
            string flag = count > max ? " [OVER]" : "";
            sb.AppendFormat(CultureInfo.InvariantCulture, "{0} ({1}/{2}){3}: ", title, count, max, flag);
            if (list == null || list.Count == 0)
            {
                sb.AppendLine("-");
                return;
            }
            for (int i = 0; i < list.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append(list[i].name).Append(" Lv.").Append(list[i].level);
            }
            sb.AppendLine();
        }

        private string BuildStatsTab(DewPlayer p, PlayerAuditState audit)
        {
            if (p.hero == null || p.hero.Status == null)
            {
                return Loc.T("角色尚未进入对局。", "Traveler not in combat scene.");
            }
            PureFinalStats exp = audit.LastExpectedStats;
            PureFinalStats act = audit.LastActualStats;
            StringBuilder sb = new StringBuilder();
            sb.AppendLine(Loc.T("属性         实时面板      公式预期      偏差", "Stat          Live          Expected      Delta"));
            AppendStatRow(sb, "MaxHP", act.MaxHealth, exp.MaxHealth);
            AppendStatRow(sb, "AD", act.AttackDamage, exp.AttackDamage);
            AppendStatRow(sb, "AP", act.AbilityPower, exp.AbilityPower);
            AppendStatRow(sb, "Armor", act.Armor, exp.Armor);
            AppendStatRow(sb, "Haste", act.AbilityHaste, exp.AbilityHaste);
            AppendStatRow(sb, "Crit%", act.CritChance * 100f, exp.CritChance * 100f);
            AppendStatRow(sb, "AtkSpd", act.AttackSpeedMultiplier, exp.AttackSpeedMultiplier);
            AppendStatRow(sb, "MoveSpd", act.MovementSpeedMultiplier, exp.MovementSpeedMultiplier);
            sb.AppendLine();
            sb.AppendFormat(CultureInfo.InvariantCulture, "Gold: {0}  |  DreamDust: {1}  |  Platinum: {2}", p.gold, p.dreamDust, p.platinumCoin);
            return sb.ToString();
        }

        private static void AppendStatRow(StringBuilder sb, string label, float act, float exp)
        {
            float delta = act - exp;
            sb.AppendFormat(CultureInfo.InvariantCulture, "{0,-12} {1,10:0.##}   {2,10:0.##}   {3:+0.##;-0.##;0}\n", label, act, exp, delta);
        }

        private string BuildForensicsTab(PlayerAuditState audit)
        {
            StringBuilder sb = new StringBuilder();
            HostModCompatibilityProfile compat = _antiCheat.Policy.Compat;
            if (_antiCheat.Policy.IsStealthModdedLobby)
            {
                sb.Append(Loc.T("[!] 检测到未标注MOD的篡改房间：", "[!] STEALTH MODDED LOBBY: "))
                  .AppendLine(_antiCheat.Policy.StealthModEvidence);
            }
            if (compat != null && compat.DetectedGameplayModIds.Count > 0)
            {
                sb.Append(Loc.T("房主兼容模式已识别玩法Mod：", "Host Mod Compat detected: "))
                  .AppendLine(string.Join(", ", compat.DetectedGameplayModIds.ToArray()));
            }
            if (audit.Anomalies.Count == 0)
            {
                sb.AppendLine(Loc.T("未检测到任何异常记录（所有原版不变量均通过）。", "No anomalies detected (all vanilla invariants verified)."));
                return sb.ToString();
            }
            bool zh = Loc.IsChinese();
            for (int i = 0; i < audit.Anomalies.Count; i++)
            {
                AnomalyRecord a = audit.Anomalies[i];
                sb.AppendFormat(CultureInfo.InvariantCulture, "[{0} / T{1}] {2}", a.RuleId, (int)a.Tier, zh ? a.SummaryZh : a.SummaryEn);
                if (!string.IsNullOrEmpty(a.Detail)) sb.Append(" — ").Append(a.Detail);
                if (a.Count > 1) sb.Append(" x").Append(a.Count);
                sb.AppendLine();
            }
            return sb.ToString();
        }

        private void OnCopyReport()
        {
            string report = _antiCheat.Policy.BuildForensicReport(_selectedGuid, Loc.IsChinese());
            bool ok = PactUiPrimitives.CopyToClipboard(report);
            if (_setStatus != null)
            {
                _setStatus(ok
                    ? Loc.T("已复制公平审计报告到剪贴板。", "Copied forensic report to clipboard.")
                    : Loc.T("剪贴板不可用，已输出报告至日志。", "Clipboard unavailable; wrote report to log."));
            }
            if (!ok) Debug.Log(report);
        }

        private void OnWarnPlayer()
        {
            _antiCheat.HostManualWarnInChat(_selectedGuid);
            if (_setStatus != null) _setStatus(Loc.T("已在房间聊天发送公平审计提醒。", "Sent fair-play warning to lobby chat."));
        }

        private void OnKickPlayer()
        {
            if (!_kickArmed || Time.unscaledTime > _kickArmedUntil)
            {
                _kickArmed = true;
                _kickArmedUntil = Time.unscaledTime + 4.0f;
                UpdateKickButtonLabel();
                return;
            }
            _kickArmed = false;
            UpdateKickButtonLabel();
            if (_antiCheat.HostManualKick(_selectedGuid) && _setStatus != null)
            {
                _setStatus(Loc.T("已将目标玩家移出房间。", "Removed selected player from lobby."));
            }
            Refresh();
        }

        private void OnLeaveLobby()
        {
            try
            {
                if (DewNetworkManager.softInstance != null)
                {
                    DewNetworkManager.softInstance.EndSession();
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[DreamPact] EndSession failed: " + ex.Message);
            }
        }

        private void UpdateKickButtonLabel()
        {
            if (_kickBtnText == null) return;
            _kickBtnText.text = _kickArmed
                ? Loc.T("再次点击确认踢出!", "Confirm Kick!")
                : Loc.T("移出房间 (房主)", "Kick Player");
        }

        private static string FormatIntegrity(IntegrityLevel lvl)
        {
            if (lvl == IntegrityLevel.Tampered) return Loc.T("已确认异常", "TAMPERED");
            if (lvl == IntegrityLevel.Advisory) return Loc.T("存在提示", "ADVISORY");
            if (lvl == IntegrityLevel.ModdedContext) return Loc.T("已声明MOD房", "MODDED LOBBY");
            return Loc.T("校验通过", "VERIFIED");
        }
    }
}
