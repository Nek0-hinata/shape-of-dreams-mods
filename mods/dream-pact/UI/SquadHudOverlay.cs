using System;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ShapeOfDreamsDreamPact.AntiCheat;
using ShapeOfDreamsDreamPact.Core;
using UObject = UnityEngine.Object;

namespace ShapeOfDreamsDreamPact.UI
{
    /// <summary>
    /// Compact Top-Left draggable/lockable Squad Status & Fair-Play HUD (100% Pure Client Safe).
    /// Displays per-teammate Hero accent, Name, Integrity Badge, HP/Shield bar, Ult R readiness,
    /// Active Curse count, Gold & Dream Dust, plus crimson Stealth-Modded Lobby warning banner.
    /// Clicking any row opens the 4-tab Forensic Inspector for that player.
    /// </summary>
    internal sealed class SquadHudOverlay : IDisposable
    {
        private const int MaxHudRows = 4;

        private sealed class HudRow
        {
            public GameObject Root;
            public Button RowButton;
            public Image AccentBar;
            public TextMeshProUGUI NameText;
            public TextMeshProUGUI BadgeText;
            public Image BadgeBg;
            public Image HpFill;
            public Image ShieldFill;
            public TextMeshProUGUI HpText;
            public TextMeshProUGUI MetaText;
            public string BoundGuid = string.Empty;
        }

        private readonly Func<ModConfig> _getConfig;
        private readonly AntiCheatService _antiCheat;
        private readonly Action<string> _onInspectPlayer;

        private Canvas _canvas;
        private RectTransform _container;
        private CanvasGroup _canvasGroup;
        private GameObject _stealthBanner;
        private TextMeshProUGUI _stealthBannerText;
        private TextMeshProUGUI _headerText;
        private readonly HudRow[] _rows = new HudRow[MaxHudRows];
        private float _nextRefreshAt;

        public SquadHudOverlay(Func<ModConfig> getConfig, AntiCheatService antiCheat, Action<string> onInspectPlayer)
        {
            _getConfig = getConfig;
            _antiCheat = antiCheat;
            _onInspectPlayer = onInspectPlayer;
        }

        public void Initialize()
        {
            _canvas = PactUiPrimitives.CreateOverlayCanvas("DreamPact_SquadHudCanvas", 30880);

            Image bg = PactUiPrimitives.CreatePanel(_canvas.transform, "SquadHud", PactTheme.Surface);
            _container = bg.rectTransform;
            _container.anchorMin = new Vector2(0f, 1f);
            _container.anchorMax = new Vector2(0f, 1f);
            _container.pivot = new Vector2(0f, 1f);

            ModConfig cfg = _getConfig();
            Vector2 pos = cfg != null ? new Vector2(cfg.Data.SquadHudPosX, cfg.Data.SquadHudPosY) : new Vector2(18f, -120f);
            _container.anchoredPosition = pos;
            _container.sizeDelta = new Vector2(304f, 40f);

            _canvasGroup = bg.gameObject.AddComponent<CanvasGroup>();

            VerticalLayoutGroup vlg = bg.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(8, 8, 6, 8);
            vlg.spacing = 4f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            ContentSizeFitter csf = bg.gameObject.AddComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // Header bar (drag handle)
            GameObject headerGo = new GameObject("Header", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            headerGo.transform.SetParent(_container, false);
            headerGo.GetComponent<Image>().color = new Color(0.08f, 0.12f, 0.17f, 0.90f);
            headerGo.GetComponent<LayoutElement>().preferredHeight = 24f;

            PactDragHandle drag = headerGo.AddComponent<PactDragHandle>();
            drag.Target = _container;
            drag.CanDrag = delegate
            {
                ModConfig c = _getConfig();
                return c == null || !c.Data.SquadHudLocked;
            };
            drag.OnDragCompleted = delegate(Vector2 newPos)
            {
                ModConfig c = _getConfig();
                if (c != null)
                {
                    c.Data.SquadHudPosX = newPos.x;
                    c.Data.SquadHudPosY = newPos.y;
                    c.Save();
                }
            };

            _headerText = PactUiPrimitives.CreateText(headerGo.transform, "Title",
                Loc.T("梦境契约 · 小队护航 (F10)", "DreamPact · Squad (F10)"), 12f, PactTheme.Accent, TextAlignmentOptions.MidlineLeft);
            PactUiPrimitives.Stretch(_headerText.rectTransform, 8f, 0f, 8f, 0f);

            // Stealth-modded lobby crimson alert banner
            Image stealthImg = PactUiPrimitives.CreatePanel(_container, "StealthBanner", PactTheme.CrimsonBg);
            _stealthBanner = stealthImg.gameObject;
            _stealthBanner.AddComponent<LayoutElement>().preferredHeight = 24f;
            _stealthBannerText = PactUiPrimitives.CreateText(_stealthBanner.transform, "Text",
                Loc.T("! 未标注MOD房间（检测到篡改）", "! STEALTH MODDED / TAMPERED LOBBY"), 11f, PactTheme.Crimson, TextAlignmentOptions.Center);
            PactUiPrimitives.Stretch(_stealthBannerText.rectTransform, 4f, 0f, 4f, 0f);
            _stealthBanner.SetActive(false);

            for (int i = 0; i < MaxHudRows; i++)
            {
                _rows[i] = CreateRow(_container, i);
                _rows[i].Root.SetActive(false);
            }

            _container.gameObject.SetActive(false);
        }

        public void Update()
        {
            if (_container == null) return;
            if (Time.unscaledTime < _nextRefreshAt) return;
            _nextRefreshAt = Time.unscaledTime + 0.25f;

            ModConfig cfg = _getConfig();
            if (cfg == null || !cfg.Data.SquadHudEnabled)
            {
                if (_container.gameObject.activeSelf) _container.gameObject.SetActive(false);
                return;
            }

            List<DewPlayer> players = DewPlayer.gamePlayers;
            if (players == null || players.Count == 0)
            {
                if (_container.gameObject.activeSelf) _container.gameObject.SetActive(false);
                return;
            }

            List<DewPlayer> displayList = new List<DewPlayer>();
            for (int i = 0; i < players.Count; i++)
            {
                DewPlayer p = players[i];
                if (p == null || !p.isHumanPlayer) continue;
                if (!cfg.Data.SquadHudShowSelf && p == DewPlayer.local) continue;
                displayList.Add(p);
            }

            if (displayList.Count == 0)
            {
                if (_container.gameObject.activeSelf) _container.gameObject.SetActive(false);
                return;
            }

            if (!_container.gameObject.activeSelf) _container.gameObject.SetActive(true);

            float scale = cfg.Data.SquadHudScale;
            _container.localScale = new Vector3(scale, scale, 1f);

            bool anyInCombat = IsAnyPlayerInCombat(players);
            _canvasGroup.alpha = (cfg.Data.SquadHudFadeOutOfCombat && !anyInCombat) ? 0.60f : 1.0f;
            _canvasGroup.blocksRaycasts = !cfg.Data.SquadHudLocked;

            bool stealth = _antiCheat != null && _antiCheat.Policy.IsStealthModdedLobby && cfg.Data.DetectStealthModdedLobbies;
            if (_stealthBanner != null && _stealthBanner.activeSelf != stealth)
            {
                _stealthBanner.SetActive(stealth);
            }

            for (int i = 0; i < MaxHudRows; i++)
            {
                if (i < displayList.Count)
                {
                    _rows[i].Root.SetActive(true);
                    UpdateRow(_rows[i], displayList[i]);
                }
                else
                {
                    _rows[i].Root.SetActive(false);
                }
            }
        }

        public void RefreshLocalization()
        {
            if (_headerText != null) _headerText.text = Loc.T("梦境契约 · 小队护航 (F10)", "DreamPact · Squad (F10)");
            if (_stealthBannerText != null) _stealthBannerText.text = Loc.T("! 未标注MOD房间（检测到篡改）", "! STEALTH MODDED / TAMPERED LOBBY");
        }

        public void Dispose()
        {
            if (_canvas != null)
            {
                UObject.Destroy(_canvas.gameObject);
                _canvas = null;
            }
            _container = null;
        }

        private HudRow CreateRow(Transform parent, int idx)
        {
            HudRow row = new HudRow();
            Image card = PactUiPrimitives.CreatePanel(parent, "SquadRow_" + idx, PactTheme.SurfaceCard);
            row.Root = card.gameObject;
            row.Root.AddComponent<LayoutElement>().preferredHeight = 46f;

            row.RowButton = row.Root.AddComponent<Button>();
            row.RowButton.targetGraphic = card;
            HudRow captured = row;
            row.RowButton.onClick.AddListener(delegate
            {
                if (_onInspectPlayer != null && !string.IsNullOrEmpty(captured.BoundGuid))
                {
                    _onInspectPlayer(captured.BoundGuid);
                }
            });

            // Hero class color strip
            GameObject accentGo = new GameObject("Accent", typeof(RectTransform), typeof(Image));
            accentGo.transform.SetParent(row.Root.transform, false);
            row.AccentBar = accentGo.GetComponent<Image>();
            RectTransform aRt = row.AccentBar.rectTransform;
            aRt.anchorMin = new Vector2(0f, 0.1f);
            aRt.anchorMax = new Vector2(0f, 0.9f);
            aRt.pivot = new Vector2(0f, 0.5f);
            aRt.anchoredPosition = new Vector2(4f, 0f);
            aRt.sizeDelta = new Vector2(4f, 0f);

            row.NameText = PactUiPrimitives.CreateText(row.Root.transform, "Name", "", 13f, PactTheme.Text, TextAlignmentOptions.MidlineLeft);
            row.NameText.rectTransform.anchorMin = new Vector2(0f, 0.52f);
            row.NameText.rectTransform.anchorMax = new Vector2(0.72f, 0.96f);
            row.NameText.rectTransform.offsetMin = new Vector2(14f, 0f);
            row.NameText.rectTransform.offsetMax = Vector2.zero;

            // Integrity badge pill
            row.BadgeBg = PactUiPrimitives.CreatePanel(row.Root.transform, "Badge", new Color(0.10f, 0.34f, 0.22f, 0.95f));
            RectTransform bRt = row.BadgeBg.rectTransform;
            bRt.anchorMin = new Vector2(0.73f, 0.54f);
            bRt.anchorMax = new Vector2(0.98f, 0.94f);
            bRt.offsetMin = Vector2.zero;
            bRt.offsetMax = Vector2.zero;
            row.BadgeText = PactUiPrimitives.CreateText(row.BadgeBg.transform, "Text", "OK", 10.5f, PactTheme.Emerald, TextAlignmentOptions.Center);
            PactUiPrimitives.Stretch(row.BadgeText.rectTransform, 2f, 0f, 2f, 0f);

            // HP + Shield bar
            Image hpTrack = PactUiPrimitives.CreatePanel(row.Root.transform, "HpTrack", PactTheme.BarTrack);
            hpTrack.rectTransform.anchorMin = new Vector2(0f, 0.28f);
            hpTrack.rectTransform.anchorMax = new Vector2(0.54f, 0.48f);
            hpTrack.rectTransform.offsetMin = new Vector2(14f, 0f);
            hpTrack.rectTransform.offsetMax = Vector2.zero;

            row.HpFill = PactUiPrimitives.CreatePanel(hpTrack.transform, "HpFill", PactTheme.HpBar);
            PactUiPrimitives.Stretch(row.HpFill.rectTransform, 0f, 0f, 0f, 0f);

            row.ShieldFill = PactUiPrimitives.CreatePanel(hpTrack.transform, "ShieldFill", PactTheme.ShieldBar);
            row.ShieldFill.rectTransform.anchorMin = new Vector2(0f, 0f);
            row.ShieldFill.rectTransform.anchorMax = new Vector2(0f, 0.35f);
            row.ShieldFill.rectTransform.offsetMin = Vector2.zero;
            row.ShieldFill.rectTransform.offsetMax = Vector2.zero;

            row.HpText = PactUiPrimitives.CreateText(row.Root.transform, "HpText", "", 10.5f, PactTheme.TextMuted, TextAlignmentOptions.MidlineLeft);
            row.HpText.rectTransform.anchorMin = new Vector2(0.56f, 0.24f);
            row.HpText.rectTransform.anchorMax = new Vector2(0.98f, 0.50f);
            row.HpText.rectTransform.offsetMin = Vector2.zero;
            row.HpText.rectTransform.offsetMax = Vector2.zero;

            // Meta line: Ult R | Curses | Gold | Dust
            row.MetaText = PactUiPrimitives.CreateText(row.Root.transform, "Meta", "", 10.5f, PactTheme.TextMuted, TextAlignmentOptions.MidlineLeft);
            row.MetaText.rectTransform.anchorMin = new Vector2(0f, 0.02f);
            row.MetaText.rectTransform.anchorMax = new Vector2(0.98f, 0.26f);
            row.MetaText.rectTransform.offsetMin = new Vector2(14f, 0f);
            row.MetaText.rectTransform.offsetMax = Vector2.zero;

            return row;
        }

        private void UpdateRow(HudRow row, DewPlayer p)
        {
            row.BoundGuid = p.guid ?? string.Empty;
            Hero hero = p.hero;
            row.AccentBar.color = hero != null ? hero.mainColor : PactTheme.Accent;

            string downedTag = (hero != null && hero.isKnockedOut) ? Loc.T(" [倒地]", " [DOWN]") : string.Empty;
            row.NameText.text = (p.playerName ?? "Player") + downedTag;

            // Integrity badge
            IntegrityLevel level = IntegrityLevel.Verified;
            if (_antiCheat != null)
            {
                PlayerAuditState st = _antiCheat.Policy.GetOrCreatePlayer(p.guid, p.playerName, p.selectedHeroType, p.isHostPlayer, p == DewPlayer.local);
                level = st.Integrity;
            }
            ApplyBadge(row, level);

            // HP + Shield
            if (hero != null && hero.Status != null)
            {
                float maxHp = Math.Max(1f, hero.Status.maxHealth);
                float curHp = Mathf.Clamp(hero.Status.currentHealth, 0f, maxHp);
                float shield = Math.Max(0f, hero.Status.currentShield);
                row.HpFill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(curHp / maxHp), 1f);
                row.HpFill.color = hero.isKnockedOut ? PactTheme.Crimson : PactTheme.HpBar;
                row.ShieldFill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(shield / maxHp), 0.38f);
                row.HpText.text = shield > 1f
                    ? string.Format(CultureInfo.InvariantCulture, "{0:0}/{1:0} (+{2:0})", curHp, maxHp, shield)
                    : string.Format(CultureInfo.InvariantCulture, "{0:0}/{1:0}", curHp, maxHp);
            }
            else
            {
                row.HpFill.rectTransform.anchorMax = new Vector2(0f, 1f);
                row.ShieldFill.rectTransform.anchorMax = new Vector2(0f, 0.38f);
                row.HpText.text = "--";
            }

            // Ult R + Curses + Gold + Dust
            string ultStr = "R:--";
            if (hero != null && hero.Skill != null && hero.Skill.R != null)
            {
                SkillTrigger rSkill = hero.Skill.R;
                if (rSkill.currentConfigCurrentCharge > 0 || rSkill.currentConfigCooldownTime <= 0.1f)
                {
                    ultStr = Loc.T("R:就绪", "R:RDY");
                }
                else
                {
                    ultStr = string.Format(CultureInfo.InvariantCulture, "R:{0:0}s", rSkill.currentConfigCooldownTime);
                }
            }

            int curses = CountCurses(hero);
            string curseStr = curses > 0
                ? string.Format(Loc.T(" 诅咒:{0}", " C:{0}"), curses)
                : string.Empty;

            row.MetaText.text = string.Format(
                CultureInfo.InvariantCulture,
                "{0}{1}  G:{2}  D:{3}",
                ultStr,
                curseStr,
                p.gold,
                p.dreamDust);
        }

        private static void ApplyBadge(HudRow row, IntegrityLevel level)
        {
            if (level == IntegrityLevel.Tampered)
            {
                row.BadgeBg.color = PactTheme.CrimsonBg;
                row.BadgeText.color = PactTheme.Crimson;
                row.BadgeText.text = Loc.T("异常!", "TAMPER");
            }
            else if (level == IntegrityLevel.Advisory)
            {
                row.BadgeBg.color = new Color(0.32f, 0.22f, 0.06f, 0.95f);
                row.BadgeText.color = PactTheme.Amber;
                row.BadgeText.text = Loc.T("提示", "WARN");
            }
            else if (level == IntegrityLevel.ModdedContext)
            {
                row.BadgeBg.color = new Color(0.08f, 0.22f, 0.36f, 0.95f);
                row.BadgeText.color = PactTheme.Sky;
                row.BadgeText.text = "MOD";
            }
            else
            {
                row.BadgeBg.color = new Color(0.08f, 0.30f, 0.18f, 0.95f);
                row.BadgeText.color = PactTheme.Emerald;
                row.BadgeText.text = Loc.T("正常", "OK");
            }
        }

        private static int CountCurses(Hero hero)
        {
            if (hero == null || hero.Status == null || hero.Status.statusEffects == null) return 0;
            int count = 0;
            List<StatusEffect> list = hero.Status.statusEffects;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] is CurseStatusEffect && list[i].isActive) count++;
            }
            return count;
        }

        private static bool IsAnyPlayerInCombat(List<DewPlayer> players)
        {
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i] != null && players[i].hero != null && players[i].hero.isInCombat) return true;
            }
            return false;
        }
    }
}
