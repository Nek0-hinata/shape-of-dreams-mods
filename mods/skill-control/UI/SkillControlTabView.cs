using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ShapeOfDreamsSkillControl
{
    /// <summary>
    /// Tab 3: Auto-Cast Skill Control — rewrite stats, toggles, HybridAllyHealThreshold slider, and CSV rules.
    /// </summary>
    internal sealed class SkillControlTabView
    {
        private readonly CombatInsightWindow _host;
        private readonly ShapeOfDreamsSkillControl _mod;
        private readonly TextMeshProUGUI _skillStats;
        private readonly Button _clearSkillBtn;
        private readonly Transform _content;
        private readonly List<Action> _refreshBindings = new List<Action>();
        private TextMeshProUGUI _modeBadgeText;
        private Image _modeBadgeBg;
        private bool _suppress;

        public SkillControlTabView(CombatInsightWindow host, Transform pageRoot)
        {
            _host = host;
            _mod = host.Mod;

            GameObject skillTop = UiFactory.Card("SkillTop", pageRoot, UiTheme.SurfaceCardAlt, false);
            UiFactory.SetLayout(skillTop, -1f, 38f, 1f, 0f);
            GameObject skillTopRow = UiFactory.Horizontal("Row", skillTop.transform, 8f, new RectOffset(12, 8, 4, 4), TextAnchor.MiddleLeft);
            UiFactory.Stretch(skillTopRow.GetComponent<RectTransform>(), 0f, 0f);
            _skillStats = UiFactory.Text("SkillStats", skillTopRow.transform, string.Empty, 12.5f, TextAlignmentOptions.MidlineLeft, UiTheme.Text, false, false);
            UiFactory.SetLayout(_skillStats.gameObject, -1f, -1f, 1f, 0f);
            _clearSkillBtn = UiFactory.Button("ClearSkillCounters", skillTopRow.transform, string.Empty, 12f, 104f, 26f, delegate
            {
                _mod.AutoCast.ResetCounters();
                RefreshStats();
            });

            GameObject scrollGo;
            UiFactory.ScrollView(pageRoot, "SkillScroll", out scrollGo, out _content);
            UiFactory.SetLayout(scrollGo, -1f, -1f, 1f, 1f);
        }

        public void RefreshStats()
        {
            AutoCastController ac = _mod.AutoCast;
            _skillStats.text = string.Format(
                "{0}: {1}    {2}: {3}    {4}: {5}",
                Loc.T("观察自动施法", "Seen"), ac.AutoCastsSeen,
                Loc.T("改写目标", "Rewritten"), ac.TargetsRewritten,
                Loc.T("最近", "Last"), string.IsNullOrEmpty(ac.LastRewrite) ? "-" : ac.LastRewrite);
            RefreshModeBanner();
        }

        public void RebuildControls()
        {
            UiFactory.SetButtonText(_clearSkillBtn, Loc.T("清零计数", "Clear"));
            UiFactory.ClearChildrenImmediateSafe(_content);
            _refreshBindings.Clear();
            _modeBadgeText = null;
            _modeBadgeBg = null;

            ModConfig cfg = _mod.Config;

            GameObject modeCard = UiFactory.Card("ModeStatusCard", _content, UiTheme.SurfaceCardAlt, false);
            _modeBadgeBg = modeCard.GetComponent<Image>();
            VerticalLayoutGroup mvl = modeCard.AddComponent<VerticalLayoutGroup>();
            mvl.spacing = 4f;
            mvl.padding = new RectOffset(12, 12, 9, 9);
            mvl.childControlWidth = true;
            mvl.childControlHeight = true;
            mvl.childForceExpandWidth = true;
            mvl.childForceExpandHeight = false;
            _modeBadgeText = UiFactory.Text("ModeBadgeText", modeCard.transform, string.Empty, 12.5f, TextAlignmentOptions.MidlineLeft, UiTheme.Text, false, true);
            UiFactory.SetLayout(_modeBadgeText.gameObject, -1f, -1f, 1f, 0f);

            GameObject card = UiFactory.Card("ToggleCard", _content, UiTheme.SurfaceCard, false);
            VerticalLayoutGroup cvl = card.AddComponent<VerticalLayoutGroup>();
            cvl.spacing = 4f;
            cvl.padding = new RectOffset(12, 12, 10, 10);
            cvl.childControlWidth = true;
            cvl.childControlHeight = true;
            cvl.childForceExpandWidth = true;
            cvl.childForceExpandHeight = false;

            GameObject twoCols = UiFactory.Horizontal("TwoCols", card.transform, 10f, null, TextAnchor.UpperLeft);
            GameObject colA = UiFactory.Vertical("ColA", twoCols.transform, 6f, null, TextAnchor.UpperLeft);
            UiFactory.SetLayout(colA, -1f, -1f, 0.5f, 0f);
            GameObject colB = UiFactory.Vertical("ColB", twoCols.transform, 6f, null, TextAnchor.UpperLeft);
            UiFactory.SetLayout(colB, -1f, -1f, 0.5f, 0f);

            AddToggle(colA.transform, Loc.T("启用自动施法目标控制", "Enable auto-cast control"), delegate { return cfg.EnableSkillControl; }, delegate(bool v)
            {
                cfg.EnableSkillControl = v;
                _mod.SyncGameplayAlteringState(true);
                RefreshModeBanner();
                if (_host != null) _host.UpdateStatusText();
            });
            AddToggle(colA.transform, Loc.T("仅在房主/服务端改写", "Server-only rewrite"), delegate { return cfg.AutoCastServerOnly; }, delegate(bool v) { cfg.AutoCastServerOnly = v; });
            AddToggle(colA.transform, Loc.T("群体净化强制对自身释放", "Force MassCleanse to self"), delegate { return cfg.ForceMassCleanseToSelf; }, delegate(bool v) { cfg.ForceMassCleanseToSelf = v; });

            AddToggle(colB.transform, Loc.T("净化类技能优先自身", "Prefer self for cleanse"), delegate { return cfg.PreferSelfForCleanse; }, delegate(bool v) { cfg.PreferSelfForCleanse = v; });
            AddToggle(colB.transform, Loc.T("辅助技能优先低血量队友", "Prefer lowest-HP ally"), delegate { return cfg.PreferLowestHealthAlly; }, delegate(bool v) { cfg.PreferLowestHealthAlly = v; });
            AddToggle(colB.transform, Loc.T("显示改写通知日志", "Log rewrite notifications"), delegate { return cfg.ShowRewriteNotifications; }, delegate(bool v) { cfg.ShowRewriteNotifications = v; });

            AddSlider(
                card.transform,
                Loc.T("混合技能优先治疗队友血线", "Hybrid ally-heal HP threshold"),
                10f,
                95f,
                true,
                "0'%'",
                delegate { return Mathf.Round(cfg.HybridAllyHealThreshold * 100f); },
                delegate(float v) { cfg.HybridAllyHealThreshold = Mathf.Clamp(v / 100f, 0.10f, 0.95f); });

            GameObject inputCard = UiFactory.Card("InputCard", _content, UiTheme.SurfaceCard, false);
            VerticalLayoutGroup ivl = inputCard.AddComponent<VerticalLayoutGroup>();
            ivl.spacing = 6f;
            ivl.padding = new RectOffset(12, 12, 10, 12);
            ivl.childControlWidth = true;
            ivl.childControlHeight = true;
            ivl.childForceExpandWidth = true;
            ivl.childForceExpandHeight = false;

            AddInput(inputCard.transform, Loc.T("友方技能关键词（逗号分隔）", "Friendly skill keywords (CSV)"), delegate { return cfg.FriendlySkillKeywords; }, delegate(string v) { cfg.FriendlySkillKeywords = v; });
            AddInput(inputCard.transform, Loc.T("强制自身关键词（逗号分隔）", "Self-target keywords (CSV)"), delegate { return cfg.SelfSkillKeywords; }, delegate(string v) { cfg.SelfSkillKeywords = v; });
            AddInput(inputCard.transform, Loc.T("禁止改写关键词（逗号分隔）", "Never-rewrite keywords (CSV)"), delegate { return cfg.NeverRewriteKeywords; }, delegate(string v) { cfg.NeverRewriteKeywords = v; });

            RefreshControlsFromConfig();
            RefreshModeBanner();
        }

        public void RefreshControlsFromConfig()
        {
            _suppress = true;
            try
            {
                for (int i = 0; i < _refreshBindings.Count; i++) _refreshBindings[i]();
            }
            finally { _suppress = false; }
            RefreshModeBanner();
        }

        private void RefreshModeBanner()
        {
            if (_modeBadgeText == null || _mod == null || _mod.Config == null) return;
            bool active = _mod.Config.EnableSkillControl;
            if (!active)
            {
                _modeBadgeText.color = UiTheme.Positive;
                _modeBadgeText.text = Loc.T(
                    "跨平台安全 · 无 [MOD] 标记（isAlteringGameplay = false）：自动施法补丁未注入；全部 DPS、因果归因、升级军师与悬浮窗分析正常生效。",
                    "Cross-Play Safe · Zero [MOD] Tag (isAlteringGameplay = false): Auto-cast hooks unpatched; all DPS, attribution, advisor & tooltip analytics stay active.");
                if (_modeBadgeBg != null) _modeBadgeBg.color = UiTheme.SurfaceCardAlt;
            }
            else if (ShapeOfDreamsSkillControl.IsHostingCrossPlayLobby())
            {
                _modeBadgeText.color = UiTheme.Gold;
                _modeBadgeText.text = Loc.T(
                    "修改玩法 · [MOD] 标记（当前跨平台大厅已暂停改写）：请重建非跨平台大厅使自动施法生效。",
                    "Gameplay-Altering · [MOD] Tag (paused in active Cross-Play lobby): Recreate a non-Cross-Play lobby for auto-cast rewrites to engage.");
                if (_modeBadgeBg != null) _modeBadgeBg.color = UiTheme.SelfDamageBg;
            }
            else
            {
                _modeBadgeText.color = UiTheme.Gold;
                _modeBadgeText.text = Loc.T(
                    "修改玩法 · [MOD] 标记（isAlteringGameplay = true）：自动施法补丁已激活；建房将显示 [MOD] 图标并限制跨平台建房（切换后重建大厅生效，无需重载 Mod）。",
                    "Gameplay-Altering · [MOD] Tag (isAlteringGameplay = true): Auto-cast hooks active; hosted lobbies show [MOD] and disable Cross-Play hosting (recreate lobby if already hosting).");
                if (_modeBadgeBg != null) _modeBadgeBg.color = UiTheme.SelfDamageBg;
            }
        }

        private void AddToggle(Transform parent, string label, Func<bool> getter, Action<bool> setter)
        {
            TextMeshProUGUI lbl;
            Toggle t = UiFactory.ToggleRow(parent, label, 12.5f, getter, delegate(bool v) { if (!_suppress) setter(v); }, out lbl);
            _refreshBindings.Add(delegate { t.isOn = getter(); });
        }

        private void AddSlider(Transform parent, string label, float min, float max, bool whole, string fmt, Func<float> getter, Action<float> setter)
        {
            TextMeshProUGUI lbl, val;
            Slider s = UiFactory.SliderRow(parent, label, min, max, whole, fmt, 12.5f, getter, delegate(float v) { if (!_suppress) setter(v); }, out lbl, out val);
            _refreshBindings.Add(delegate { float cur = getter(); s.value = cur; val.text = cur.ToString(fmt); });
        }

        private void AddInput(Transform parent, string label, Func<string> getter, Action<string> setter)
        {
            TextMeshProUGUI lbl;
            TMP_InputField input = UiFactory.InputRow(parent, label, 12.5f, getter, delegate(string v) { if (!_suppress) setter(v); }, out lbl);
            _refreshBindings.Add(delegate { input.text = getter() ?? string.Empty; });
        }
    }
}
