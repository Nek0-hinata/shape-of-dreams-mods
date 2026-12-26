using System;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ShapeOfDreamsDreamSight.Core;
using ShapeOfDreamsDreamSight.Crisis;
using ShapeOfDreamsDreamSight.Performance;
using UObject = UnityEngine.Object;

namespace ShapeOfDreamsDreamSight.UI
{
    /// <summary>
    /// Click-through in-game survival HUD overlay (sortingOrder = 15):
    /// - Top-Center: Real-time P0/P1/P2/P3 Crisis Alert Pill Strip (Delusional, Oblivion, Curses, Hard CC, DoTs, Mirage).
    /// - Bottom-Center-Left: One-Shot Protection (OSP) Readiness Ring + Death-Interrupt Lifeline Badge.
    /// - Top-Right: Optional Mini FPS / Adaptive Budgeter Telemetry Pill.
    /// - Bottom-Center: Brief 2.5s status toast for quick hotkey/preset feedback.
    /// </summary>
    internal sealed class CrisisHudOverlay : IDisposable
    {
        private sealed class PillSlot
        {
            public GameObject Root;
            public Image Bg;
            public Image Border;
            public TextMeshProUGUI Label;
        }

        private const int MaxSlotPool = 8;

        private readonly GameObject _root;
        private readonly RectTransform _crisisContainer;
        private readonly List<PillSlot> _pillSlots = new List<PillSlot>();

        private readonly GameObject _ospRoot;
        private readonly RectTransform _ospRect;
        private readonly Image _ospRing;
        private readonly Image _ospCore;
        private readonly TextMeshProUGUI _ospTitle;
        private readonly TextMeshProUGUI _ospDetail;
        private readonly GameObject _lifelineBadge;
        private readonly TextMeshProUGUI _lifelineLabel;

        private readonly GameObject _perfPillRoot;
        private readonly Image _perfPillBg;
        private readonly TextMeshProUGUI _perfPillText;

        private readonly GameObject _toastRoot;
        private readonly TextMeshProUGUI _toastText;
        private float _toastUntil;
        private bool _disposed;

        public CrisisHudOverlay(Transform canvasParent)
        {
            _root = new GameObject("DreamSight_CrisisHud");
            _root.transform.SetParent(canvasParent, false);
            RectTransform rootRt = _root.AddComponent<RectTransform>();
            rootRt.anchorMin = Vector2.zero;
            rootRt.anchorMax = Vector2.one;
            rootRt.offsetMin = Vector2.zero;
            rootRt.offsetMax = Vector2.zero;

            // 1. Top-Center Crisis Alert Strip (zero overlap with DreamMeter's left/right DPS panel!)
            GameObject crisisGo = new GameObject("CrisisAlertStrip");
            crisisGo.transform.SetParent(_root.transform, false);
            _crisisContainer = crisisGo.AddComponent<RectTransform>();
            _crisisContainer.anchorMin = new Vector2(0.5f, 1f);
            _crisisContainer.anchorMax = new Vector2(0.5f, 1f);
            _crisisContainer.pivot = new Vector2(0.5f, 1f);
            _crisisContainer.anchoredPosition = new Vector2(0f, -24f);
            _crisisContainer.sizeDelta = new Vector2(560f, 220f);

            VerticalLayoutGroup vlg = crisisGo.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 6f;
            vlg.childAlignment = TextAnchor.UpperCenter;
            vlg.childControlWidth = false;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = false;
            vlg.childForceExpandHeight = false;

            for (int i = 0; i < MaxSlotPool; i++)
            {
                _pillSlots.Add(CreatePillSlot(_crisisContainer, i));
            }

            // 2. Bottom-Center-Left OSP Readiness & Lifeline Widget
            _ospRoot = UiPrimitives.CreatePanel(_root.transform, "OspWidget", new Color(0.04f, 0.06f, 0.09f, 0.88f));
            _ospRect = _ospRoot.GetComponent<RectTransform>();
            _ospRect.anchorMin = new Vector2(0.5f, 0f);
            _ospRect.anchorMax = new Vector2(0.5f, 0f);
            _ospRect.pivot = new Vector2(0.5f, 0f);
            _ospRect.anchoredPosition = new Vector2(-320f, 108f);
            _ospRect.sizeDelta = new Vector2(188f, 46f);

            GameObject ringGo = new GameObject("OspRing");
            ringGo.transform.SetParent(_ospRoot.transform, false);
            RectTransform ringRt = ringGo.AddComponent<RectTransform>();
            ringRt.anchorMin = new Vector2(0f, 0.5f);
            ringRt.anchorMax = new Vector2(0f, 0.5f);
            ringRt.pivot = new Vector2(0.5f, 0.5f);
            ringRt.anchoredPosition = new Vector2(24f, 0f);
            ringRt.sizeDelta = new Vector2(30f, 30f);
            _ospRing = ringGo.AddComponent<Image>();
            _ospRing.sprite = UiPrimitives.RingSprite;
            _ospRing.color = UiTheme.OspArmed;
            _ospRing.raycastTarget = false;

            GameObject coreGo = new GameObject("OspCore");
            coreGo.transform.SetParent(ringGo.transform, false);
            RectTransform coreRt = coreGo.AddComponent<RectTransform>();
            coreRt.anchorMin = new Vector2(0.5f, 0.5f);
            coreRt.anchorMax = new Vector2(0.5f, 0.5f);
            coreRt.sizeDelta = new Vector2(12f, 12f);
            _ospCore = coreGo.AddComponent<Image>();
            _ospCore.sprite = UiPrimitives.CircleSprite;
            _ospCore.color = UiTheme.OspArmed;
            _ospCore.raycastTarget = false;

            _ospTitle = UiPrimitives.CreateText(_ospRoot.transform, "OspTitle", "OSP", 13f, UiTheme.TextPrimary, TextAlignmentOptions.Left, true);
            _ospTitle.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            _ospTitle.rectTransform.anchorMax = new Vector2(1f, 1f);
            _ospTitle.rectTransform.offsetMin = new Vector2(46f, 0f);
            _ospTitle.rectTransform.offsetMax = new Vector2(-8f, -4f);

            _ospDetail = UiPrimitives.CreateText(_ospRoot.transform, "OspDetail", "", 11.5f, UiTheme.TextMuted, TextAlignmentOptions.Left, false);
            _ospDetail.rectTransform.anchorMin = new Vector2(0f, 0f);
            _ospDetail.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            _ospDetail.rectTransform.offsetMin = new Vector2(46f, 4f);
            _ospDetail.rectTransform.offsetMax = new Vector2(-8f, 0f);

            _lifelineBadge = UiPrimitives.CreatePanel(_ospRoot.transform, "LifelineBadge", new Color(0.10f, 0.24f, 0.28f, 0.94f));
            RectTransform llRt = _lifelineBadge.GetComponent<RectTransform>();
            llRt.anchorMin = new Vector2(0f, 1f);
            llRt.anchorMax = new Vector2(1f, 1f);
            llRt.pivot = new Vector2(0.5f, 0f);
            llRt.anchoredPosition = new Vector2(0f, 4f);
            llRt.sizeDelta = new Vector2(0f, 20f);
            _lifelineLabel = UiPrimitives.CreateText(_lifelineBadge.transform, "LifelineText", "", 11f, UiTheme.AccentEmerald, TextAlignmentOptions.Center, true);
            _lifelineLabel.rectTransform.anchorMin = Vector2.zero;
            _lifelineLabel.rectTransform.anchorMax = Vector2.one;
            _lifelineLabel.rectTransform.offsetMin = new Vector2(4f, 0f);
            _lifelineLabel.rectTransform.offsetMax = new Vector2(-4f, 0f);
            _lifelineBadge.SetActive(false);

            // 3. Top-Right Mini FPS / Budgeter Telemetry Pill (OFF by default in Balanced)
            _perfPillRoot = UiPrimitives.CreatePanel(_root.transform, "MiniPerfPill", new Color(0.04f, 0.06f, 0.09f, 0.84f));
            _perfPillBg = _perfPillRoot.GetComponent<Image>();
            RectTransform perfRt = _perfPillRoot.GetComponent<RectTransform>();
            perfRt.anchorMin = new Vector2(1f, 1f);
            perfRt.anchorMax = new Vector2(1f, 1f);
            perfRt.pivot = new Vector2(1f, 1f);
            perfRt.anchoredPosition = new Vector2(-18f, -18f);
            perfRt.sizeDelta = new Vector2(218f, 28f);

            _perfPillText = UiPrimitives.CreateText(_perfPillRoot.transform, "PerfText", "60 FPS | T0", 12.5f, UiTheme.AccentCyan, TextAlignmentOptions.Center, false);
            _perfPillText.rectTransform.anchorMin = Vector2.zero;
            _perfPillText.rectTransform.anchorMax = Vector2.one;
            _perfPillText.rectTransform.offsetMin = new Vector2(6f, 0f);
            _perfPillText.rectTransform.offsetMax = new Vector2(-6f, 0f);
            _perfPillRoot.SetActive(false);

            // 4. Brief Toast Notification
            _toastRoot = UiPrimitives.CreatePanel(_root.transform, "Toast", new Color(0.05f, 0.12f, 0.17f, 0.94f));
            RectTransform toastRt = _toastRoot.GetComponent<RectTransform>();
            toastRt.anchorMin = new Vector2(0.5f, 0f);
            toastRt.anchorMax = new Vector2(0.5f, 0f);
            toastRt.pivot = new Vector2(0.5f, 0f);
            toastRt.anchoredPosition = new Vector2(0f, 172f);
            toastRt.sizeDelta = new Vector2(420f, 34f);

            _toastText = UiPrimitives.CreateText(_toastRoot.transform, "ToastText", "", 14f, UiTheme.TextPrimary, TextAlignmentOptions.Center, true);
            _toastText.rectTransform.anchorMin = Vector2.zero;
            _toastText.rectTransform.anchorMax = Vector2.one;
            _toastText.rectTransform.offsetMin = new Vector2(10f, 2f);
            _toastText.rectTransform.offsetMax = new Vector2(-10f, -2f);
            _toastRoot.SetActive(false);
        }

        public void ShowToast(string message, float durationSeconds)
        {
            if (_disposed || _toastRoot == null || _toastText == null) return;
            _toastText.text = message ?? string.Empty;
            _toastUntil = Time.unscaledTime + Mathf.Max(0.8f, durationSeconds);
            _toastRoot.SetActive(true);
        }

        public void Refresh(
            DreamSightConfig cfg,
            CrisisMonitorService crisis,
            RuntimePerfController perf,
            DamageNumberRuntimeService dmgNumbers,
            bool inGame,
            bool livePreview)
        {
            if (_disposed || _root == null || cfg == null) return;

            bool showToast = _toastUntil > Time.unscaledTime;
            if (_toastRoot.activeSelf != showToast) _toastRoot.SetActive(showToast);

            float scale = Mathf.Clamp(cfg.HudScale, 0.70f, 1.50f);
            _crisisContainer.localScale = new Vector3(scale, scale, 1f);
            _crisisContainer.anchoredPosition = new Vector2(cfg.CrisisHudOffsetX, -24f + cfg.CrisisHudOffsetY);
            _ospRect.localScale = new Vector3(scale, scale, 1f);
            _ospRect.anchoredPosition = new Vector2(-320f + cfg.OspOffsetX, 108f + cfg.OspOffsetY);

            bool showSurvival = (inGame || livePreview) && cfg.EnableCrisisHud;
            RefreshCrisisPills(cfg, crisis, showSurvival, livePreview);
            RefreshOspWidget(cfg, crisis, showSurvival && cfg.ShowOspIndicator, livePreview);
            RefreshMiniPerfPill(cfg, perf, dmgNumbers, inGame || livePreview);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_root != null)
            {
                try { UObject.Destroy(_root); }
                catch { }
            }
            _pillSlots.Clear();
        }

        private void RefreshCrisisPills(DreamSightConfig cfg, CrisisMonitorService crisis, bool visible, bool livePreview)
        {
            if (!visible)
            {
                HideAllPills();
                return;
            }

            if (livePreview && (crisis == null || crisis.ActiveAlerts.Count == 0))
            {
                ShowPreviewPills();
                return;
            }

            IList<CrisisAlertItem> alerts = crisis != null ? crisis.ActiveAlerts : null;
            int count = alerts == null ? 0 : Math.Min(alerts.Count, Math.Min(MaxSlotPool, cfg.MaxCrisisPills));

            for (int i = 0; i < _pillSlots.Count; i++)
            {
                PillSlot slot = _pillSlots[i];
                if (i >= count)
                {
                    if (slot.Root.activeSelf) slot.Root.SetActive(false);
                    continue;
                }

                CrisisAlertItem item = alerts[i];
                if (!slot.Root.activeSelf) slot.Root.SetActive(true);
                ApplySeverityStyle(slot, item.Severity);
                slot.Label.text = FormatAlertText(item);
            }
        }

        private void ShowPreviewPills()
        {
            if (_pillSlots.Count < 2) return;
            _pillSlots[0].Root.SetActive(true);
            ApplySeverityStyle(_pillSlots[0], CrisisSeverity.P0Lethal);
            _pillSlots[0].Label.text = Loc.T("[预览] 妄想 · 治疗降低90% (8.5s)", "[Preview] Delusional · Heal -90% (8.5s)");

            _pillSlots[1].Root.SetActive(true);
            ApplySeverityStyle(_pillSlots[1], CrisisSeverity.P1Critical);
            _pillSlots[1].Label.text = Loc.T("[预览] 忘却 · 记忆与精粹已锁定 (4.0s)", "[Preview] Oblivion · Memories Locked (4.0s)");

            for (int i = 2; i < _pillSlots.Count; i++)
            {
                if (_pillSlots[i].Root.activeSelf) _pillSlots[i].Root.SetActive(false);
            }
        }

        private void HideAllPills()
        {
            for (int i = 0; i < _pillSlots.Count; i++)
            {
                if (_pillSlots[i].Root.activeSelf) _pillSlots[i].Root.SetActive(false);
            }
        }

        private void RefreshOspWidget(DreamSightConfig cfg, CrisisMonitorService crisis, bool visible, bool livePreview)
        {
            bool show = visible && (livePreview || (crisis != null && crisis.HasTrackedHero));
            if (_ospRoot.activeSelf != show) _ospRoot.SetActive(show);
            if (!show) return;

            OspSnapshot osp = (crisis != null && crisis.HasTrackedHero)
                ? crisis.LatestOsp
                : new OspSnapshot { State = OspState.Armed, ActiveHpRatio = 0.80f, HasDeathInterruptLifeline = livePreview };

            Color col = UiTheme.GetOspColor(osp.State);
            if (osp.State == OspState.BlockedByCurse || osp.State == OspState.ActiveGrace)
            {
                float pulse = 0.65f + 0.35f * Mathf.Sin(Time.unscaledTime * 10f);
                col.a = pulse;
            }
            _ospRing.color = col;
            _ospCore.color = col;

            switch (osp.State)
            {
                case OspState.Armed:
                    _ospTitle.text = Loc.T("防秒杀 就绪", "OSP ARMED");
                    _ospTitle.color = UiTheme.OspArmed;
                    _ospDetail.text = Loc.T("生命 ≥ 80% 保护生效", "HP >= 80% safe net");
                    break;
                case OspState.BelowThreshold:
                    _ospTitle.text = Loc.T("防秒杀 未激活", "OSP LOW HP");
                    _ospTitle.color = UiTheme.OspBelow;
                    int needPct = Math.Max(1, (int)Math.Ceiling(osp.HpDeficitToArmRatio * 100f));
                    _ospDetail.text = string.Format(Loc.T("需回复 +{0}% 生命", "Heal +{0}% HP to arm"), needPct);
                    break;
                case OspState.ActiveGrace:
                    _ospTitle.text = Loc.T("防秒杀 触发!", "OSP TRIGGERED!");
                    _ospTitle.color = UiTheme.OspGrace;
                    _ospDetail.text = string.Format(Loc.T("免死窗口 {0:0.0}s", "Grace {0:0.0}s"), osp.GraceRemainingSeconds);
                    break;
                case OspState.BlockedByCurse:
                    _ospTitle.text = Loc.T("防秒杀 已禁用!", "OSP DISABLED!");
                    _ospTitle.color = UiTheme.OspBlocked;
                    _ospDetail.text = string.IsNullOrEmpty(osp.BlockingCurseName)
                        ? Loc.T("受诅咒压制", "Blocked by Curse")
                        : osp.BlockingCurseName;
                    break;
                case OspState.UnknownUntilRift:
                    _ospTitle.text = Loc.T("防秒杀 未知", "OSP UNKNOWN");
                    _ospTitle.color = UiTheme.OspUnknown;
                    _ospDetail.text = Loc.T("过裂隙后同步", "Syncs on next Rift");
                    break;
                default:
                    _ospTitle.text = Loc.T("防秒杀 已消耗", "OSP SPENT");
                    _ospTitle.color = UiTheme.OspSpent;
                    _ospDetail.text = Loc.T("下个裂隙后充能", "Recharges next Rift");
                    break;
            }

            bool showLifeline = cfg.ShowLifelineBadge && osp.HasDeathInterruptLifeline;
            if (_lifelineBadge.activeSelf != showLifeline) _lifelineBadge.SetActive(showLifeline);
            if (showLifeline)
            {
                if (osp.LifelineSuppressedByOblivion)
                {
                    _lifelineLabel.text = Loc.T("免死道具被忘却封印!", "LIFELINE SEALED!");
                    _lifelineLabel.color = UiTheme.AccentCrimson;
                }
                else
                {
                    _lifelineLabel.text = Loc.T("免死护符 就绪", "LIFELINE READY");
                    _lifelineLabel.color = UiTheme.AccentEmerald;
                }
            }
        }

        private void RefreshMiniPerfPill(DreamSightConfig cfg, RuntimePerfController perf, DamageNumberRuntimeService dmgNumbers, bool allowShow)
        {
            bool show = allowShow && cfg.ShowMiniPerfPill && perf != null;
            if (_perfPillRoot.activeSelf != show) _perfPillRoot.SetActive(show);
            if (!show) return;

            PerfBudgetSnapshot snap = perf.CurrentSnapshot;
            int fps = Math.Max(0, (int)Math.Round(snap.EmaFps));
            string tier = "T" + ((int)snap.Tier).ToString(CultureInfo.InvariantCulture);
            long coalesced = dmgNumbers != null ? dmgNumbers.Coalescer.TotalCoalesced : 0;

            _perfPillText.text = string.Format(CultureInfo.InvariantCulture, "{0} FPS | {1} | L:{2} | -{3}#",
                fps, tier, perf.ActiveNonEnemyLightCount, coalesced);

            if (snap.Tier == PerfPressureTier.T0Normal) _perfPillText.color = UiTheme.AccentEmerald;
            else if (snap.Tier == PerfPressureTier.T1Trim) _perfPillText.color = UiTheme.AccentGold;
            else if (snap.Tier == PerfPressureTier.T2Aggressive) _perfPillText.color = UiTheme.AccentAmber;
            else _perfPillText.color = UiTheme.AccentCrimson;
        }

        private static PillSlot CreatePillSlot(Transform parent, int index)
        {
            GameObject go = UiPrimitives.CreatePanel(parent, "CrisisPill_" + index, UiTheme.P0Bg);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(460f, 34f);

            GameObject borderGo = new GameObject("AccentBar");
            borderGo.transform.SetParent(go.transform, false);
            RectTransform brt = borderGo.AddComponent<RectTransform>();
            brt.anchorMin = new Vector2(0f, 0f);
            brt.anchorMax = new Vector2(0f, 1f);
            brt.pivot = new Vector2(0f, 0.5f);
            brt.sizeDelta = new Vector2(5f, 0f);
            Image bImg = borderGo.AddComponent<Image>();
            bImg.color = UiTheme.P0Border;
            bImg.raycastTarget = false;

            TextMeshProUGUI lbl = UiPrimitives.CreateText(go.transform, "Text", "", 14.5f, UiTheme.TextPrimary, TextAlignmentOptions.Center, true);
            lbl.rectTransform.anchorMin = Vector2.zero;
            lbl.rectTransform.anchorMax = Vector2.one;
            lbl.rectTransform.offsetMin = new Vector2(14f, 2f);
            lbl.rectTransform.offsetMax = new Vector2(-10f, -2f);

            go.SetActive(false);

            PillSlot slot = new PillSlot();
            slot.Root = go;
            slot.Bg = go.GetComponent<Image>();
            slot.Border = bImg;
            slot.Label = lbl;
            return slot;
        }

        private static void ApplySeverityStyle(PillSlot slot, CrisisSeverity sev)
        {
            if (sev == CrisisSeverity.P0Lethal)
            {
                slot.Bg.color = UiTheme.P0Bg;
                slot.Border.color = UiTheme.P0Border;
                slot.Label.color = UiTheme.TextPrimary;
            }
            else if (sev == CrisisSeverity.P1Critical)
            {
                slot.Bg.color = UiTheme.P1Bg;
                slot.Border.color = UiTheme.P1Border;
                slot.Label.color = UiTheme.TextPrimary;
            }
            else if (sev == CrisisSeverity.P2Warning)
            {
                slot.Bg.color = UiTheme.P2Bg;
                slot.Border.color = UiTheme.P2Border;
                slot.Label.color = UiTheme.AccentGold;
            }
            else
            {
                slot.Bg.color = UiTheme.P3Bg;
                slot.Border.color = UiTheme.P3Border;
                slot.Label.color = UiTheme.AccentCyan;
            }
        }

        private static string FormatAlertText(CrisisAlertItem item)
        {
            string timer = item.RemainingSeconds > 0.05f
                ? string.Format(CultureInfo.InvariantCulture, " ({0:0.0}s)", item.RemainingSeconds)
                : string.Empty;

            switch (item.Kind)
            {
                case CrisisAlertKind.OspTriggered:
                    return Loc.T("防秒杀触发！立即脱离危险", "OSP TRIGGERED! EVADE NOW") + timer;
                case CrisisAlertKind.OspBlockedByCurse:
                    return string.Format(Loc.T("无防秒杀保护：{0}", "NO OSP PROTECTION: {0}"), item.DisplayName);
                case CrisisAlertKind.DelusionalHealCut:
                    return Loc.T("治疗降低90% · 妄想", "HEAL -90% · DELUSIONAL") + timer;
                case CrisisAlertKind.OblivionSkillLock:
                    return Loc.T("记忆与精粹已锁定 · 忘却", "MEMORIES LOCKED · OBLIVION") + timer;
                case CrisisAlertKind.DarkUrgeFriendlyFire:
                    return Loc.T("黑暗冲动 · 友军伤害开启！", "DARK URGE · FRIENDLY FIRE ON!");
                case CrisisAlertKind.DangerousCurse:
                    string prog = item.CurseRequired > 0
                        ? string.Format(CultureInfo.InvariantCulture, " [{0}/{1}]", item.CurseProgress, item.CurseRequired)
                        : string.Empty;
                    return string.Format(Loc.T("危险诅咒：{0}{1}", "CURSE: {0}{1}"), item.DisplayName, prog);
                case CrisisAlertKind.HardCrowdControl:
                    string cleanse = item.IsCleansable ? Loc.T(" [可净化]", " [Cleansable]") : string.Empty;
                    return TranslateTag(item.TagKey) + timer + cleanse;
                case CrisisAlertKind.HighStackDot:
                    return string.Format(Loc.T("高危持续伤害：{0} ×{1}", "HIGH DOT: {0} x{1}"), TranslateTag(item.TagKey), item.Stacks);
                case CrisisAlertKind.ArmorReduction:
                    return Loc.T("护甲削弱生效中", "ARMOR SHREDDED");
                case CrisisAlertKind.LowHealth:
                    return string.Format(Loc.T("生命危急：{0}%", "CRITICAL HP: {0}%"), item.Stacks);
                case CrisisAlertKind.NearbyMirageElite:
                    return string.Format(Loc.T("附近幻象精英：{0} ({1}m)", "NEARBY MIRAGE: {0} ({1}m)"), TranslateTag(item.TagKey), item.Stacks);
                default:
                    return item.DisplayName ?? item.TagKey ?? string.Empty;
            }
        }

        private static string TranslateTag(string tag)
        {
            switch (tag)
            {
                case "CC_STUN": return Loc.T("眩晕控制", "STUNNED");
                case "CC_SILENCE": return Loc.T("沉默禁技", "SILENCED");
                case "CC_ROOT": return Loc.T("禁锢定身", "ROOTED");
                case "CC_BLIND": return Loc.T("致盲失明", "BLINDED");
                case "DOT_FIRE": return Loc.T("灼烧", "Burn");
                case "DOT_DARK": return Loc.T("暗蚀", "Dark");
                case "MIRAGE_DELUSION": return Loc.T("妄想(禁疗)", "Delusion (-Heal)");
                case "MIRAGE_OBLIVION": return Loc.T("忘却(锁技)", "Oblivion (Lock)");
                case "MIRAGE_SANCTIFY": return Loc.T("庇护(无敌链)", "Sanctify (Immune)");
                case "MIRAGE_OPPRESSION": return Loc.T("压迫(眩晕)", "Oppression (Stun)");
                case "MIRAGE_PULVERIZE": return Loc.T("粉碎(破盾)", "Pulverize (Break)");
                default: return tag ?? string.Empty;
            }
        }
    }
}
