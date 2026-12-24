using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ShapeOfDreamsSkillControl
{
    /// <summary>
    /// Tab 2: Survival & Support — Flexible summary card with Shield Efficiency,
    /// 5s Death/KO Recap timeline, and 2-column Output vs Incoming/Self-Damage breakdown.
    /// </summary>
    internal sealed class SupportTabView
    {
        private readonly ShapeOfDreamsSkillControl _mod;

        private readonly TextMeshProUGUI _supportSummary;
        private readonly GameObject _deathRecapCard;
        private readonly TextMeshProUGUI _deathRecapTitle;
        private readonly TextMeshProUGUI _deathRecapBody;

        private readonly ScrollRect _supLeftScroll;
        private readonly ScrollRect _supRightScroll;
        private readonly Transform _supLeftContent;
        private readonly Transform _supRightContent;
        private readonly TextMeshProUGUI _supLeftHeader;
        private readonly TextMeshProUGUI _supRightHeader;
        private readonly List<SupportCardView> _supLeftPool = new List<SupportCardView>();
        private readonly List<SupportCardView> _supRightPool = new List<SupportCardView>();
        private readonly TextMeshProUGUI _supLeftEmpty;
        private readonly TextMeshProUGUI _supRightEmpty;

        private sealed class SupportCardView
        {
            public GameObject Root;
            public Image Bg;
            public Image IconBorder;
            public Image Icon;
            public TextMeshProUGUI Glyph;
            public TextMeshProUGUI Left;
            public TextMeshProUGUI Right;
            public TextMeshProUGUI Sub;
            public RectTransform[] Segs;
        }

        public SupportTabView(CombatInsightWindow host, Transform pageRoot)
        {
            _mod = host.Mod;

            // Flexible-height summary card so verbose 3-line locales never clip.
            GameObject supHeadCard = UiFactory.Card("SupSummaryCard", pageRoot, UiTheme.SurfaceCardAlt, false);
            VerticalLayoutGroup shvl = supHeadCard.AddComponent<VerticalLayoutGroup>();
            shvl.padding = new RectOffset(12, 12, 8, 8);
            shvl.childControlWidth = true;
            shvl.childControlHeight = true;
            shvl.childForceExpandWidth = true;
            shvl.childForceExpandHeight = false;
            ContentSizeFitter shcsf = supHeadCard.AddComponent<ContentSizeFitter>();
            shcsf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            _supportSummary = UiFactory.Text("SupportSummary", supHeadCard.transform, string.Empty, 12.5f, TextAlignmentOptions.MidlineLeft, UiTheme.Text, false, true);

            // 5s Death / KO Recap Card (auto-hidden when zero recorded KOs)
            _deathRecapCard = UiFactory.Card("DeathRecapCard", pageRoot, UiTheme.WarningBg, false);
            Outline dOut = _deathRecapCard.AddComponent<Outline>();
            dOut.effectColor = new Color(UiTheme.Negative.r, UiTheme.Negative.g, UiTheme.Negative.b, 0.55f);
            dOut.effectDistance = new Vector2(1f, -1f);
            VerticalLayoutGroup dvl = _deathRecapCard.AddComponent<VerticalLayoutGroup>();
            dvl.spacing = 4f;
            dvl.padding = new RectOffset(12, 12, 8, 8);
            dvl.childControlWidth = true;
            dvl.childControlHeight = true;
            dvl.childForceExpandWidth = true;
            dvl.childForceExpandHeight = false;
            ContentSizeFitter dcsf = _deathRecapCard.AddComponent<ContentSizeFitter>();
            dcsf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            _deathRecapTitle = UiFactory.Text("DeathTitle", _deathRecapCard.transform, string.Empty, 12.5f, TextAlignmentOptions.MidlineLeft, UiTheme.Negative, true, false);
            _deathRecapBody = UiFactory.Text("DeathBody", _deathRecapCard.transform, string.Empty, 11f, TextAlignmentOptions.TopLeft, UiTheme.Text, false, true);
            _deathRecapCard.SetActive(false);

            GameObject supCols = UiFactory.Horizontal("SupCols", pageRoot, 10f, null, TextAnchor.UpperLeft);
            UiFactory.SetLayout(supCols, -1f, -1f, 1f, 1f);

            GameObject supL = UiFactory.Card("SupOutput", supCols.transform, new Color(0.036f, 0.050f, 0.074f, 0.85f), false);
            UiFactory.SetLayout(supL, -1f, -1f, 0.5f, 1f);
            VerticalLayoutGroup slvl = supL.AddComponent<VerticalLayoutGroup>();
            slvl.padding = new RectOffset(8, 8, 8, 8);
            slvl.spacing = 4f;
            slvl.childControlWidth = true;
            slvl.childControlHeight = true;
            slvl.childForceExpandWidth = true;
            slvl.childForceExpandHeight = true;
            GameObject supLScrollGo;
            _supLeftScroll = UiFactory.ScrollView(supL.transform, "SupLScroll", out supLScrollGo, out _supLeftContent);
            UiFactory.SetLayout(supLScrollGo, -1f, -1f, 1f, 1f);
            _supLeftHeader = UiFactory.Text("SupLHeader", _supLeftContent, string.Empty, 12f, TextAlignmentOptions.MidlineLeft, UiTheme.Accent, true, false);
            UiFactory.SetLayout(_supLeftHeader.gameObject, -1f, 22f, 1f, 0f);
            _supLeftEmpty = UiFactory.Text("SupLEmpty", _supLeftContent, string.Empty, 12f, TextAlignmentOptions.Center, UiTheme.TextMuted, false, true);
            UiFactory.SetLayout(_supLeftEmpty.gameObject, -1f, 36f, 1f, 0f);

            GameObject supR = UiFactory.Card("SupDefense", supCols.transform, new Color(0.036f, 0.050f, 0.074f, 0.85f), false);
            UiFactory.SetLayout(supR, -1f, -1f, 0.5f, 1f);
            VerticalLayoutGroup srvl = supR.AddComponent<VerticalLayoutGroup>();
            srvl.padding = new RectOffset(8, 8, 8, 8);
            srvl.spacing = 4f;
            srvl.childControlWidth = true;
            srvl.childControlHeight = true;
            srvl.childForceExpandWidth = true;
            srvl.childForceExpandHeight = true;
            GameObject supRScrollGo;
            _supRightScroll = UiFactory.ScrollView(supR.transform, "SupRScroll", out supRScrollGo, out _supRightContent);
            UiFactory.SetLayout(supRScrollGo, -1f, -1f, 1f, 1f);
            _supRightHeader = UiFactory.Text("SupRHeader", _supRightContent, string.Empty, 12f, TextAlignmentOptions.MidlineLeft, UiTheme.Accent, true, false);
            UiFactory.SetLayout(_supRightHeader.gameObject, -1f, 22f, 1f, 0f);
            _supRightEmpty = UiFactory.Text("SupREmpty", _supRightContent, string.Empty, 12f, TextAlignmentOptions.Center, UiTheme.TextMuted, false, true);
            UiFactory.SetLayout(_supRightEmpty.gameObject, -1f, 36f, 1f, 0f);
        }

        public void ResetScrolls()
        {
            UiFactory.ResetScrollTop(_supLeftScroll);
            UiFactory.ResetScrollTop(_supRightScroll);
        }

        public void RefreshLocalization()
        {
            _supLeftHeader.text = Loc.T("治疗与护盾产出", "HEALING & SHIELD OUTPUT");
            _supRightHeader.text = Loc.T("承伤与防御抵消", "DAMAGE TAKEN & MITIGATION");
        }

        public void Refresh()
        {
            ModConfig cfg = _mod.Config;
            ScopeSummary sum = _mod.Combat.GetSummary(cfg.DetailScope);
            float healTotal = sum.EffectiveHealing + sum.Overhealing;
            float healEff = healTotal > 0.01f ? (sum.EffectiveHealing / healTotal * 100f) : 0f;
            float shieldEff = sum.ShieldEfficiency * 100f;

            _supportSummary.text = string.Format(
                "{0} {1} ({2:0.#}% {3})   ·   {4} {5}   ·   {6} {7} / {8} {9}\n{10} {11} ({12:0.#}% {13})   ·   {14} {15}   ·   {16} {17}",
                Loc.T("有效治疗", "Heal"), UiFactory.FormatAmount(sum.EffectiveHealing), healEff, Loc.T("利用", "eff"),
                Loc.T("过量", "Over"), UiFactory.FormatAmount(sum.Overhealing),
                Loc.T("自疗", "Self"), UiFactory.FormatAmount(sum.SelfHealing),
                Loc.T("友疗", "Ally"), UiFactory.FormatAmount(sum.AllyHealing),
                Loc.T("赋予护盾", "Shield"), UiFactory.FormatAmount(sum.ShieldGranted), shieldEff, Loc.T("吸收率", "used"),
                Loc.T("实际承伤", "Taken"), UiFactory.FormatAmount(sum.DamageTaken),
                Loc.T("护甲/免疫", "Mit"), UiFactory.FormatAmount(sum.TakenMitigated));

            RefreshDeathRecapCard();

            List<SupportRow> rows = _mod.Combat.GetSupportRows(cfg.DetailScope, cfg.DetailRows);
            bool multiSup = HasMultiSupportPlayers(rows);
            Hero liveHero = DewPlayer.local != null ? DewPlayer.local.hero : null;

            float maxOut = 1f, maxDef = 1f;
            List<SupportRow> outRows = new List<SupportRow>();
            List<SupportRow> defRows = new List<SupportRow>();
            for (int i = 0; i < rows.Count; i++)
            {
                float o = rows[i].EffectiveHeal + rows[i].Overheal + rows[i].ShieldGranted;
                float d = rows[i].DamageTaken + rows[i].ShieldAbsorbed + rows[i].ArmorPrevented + rows[i].ImmunityPrevented;
                if (o > 0.01f) { outRows.Add(rows[i]); if (o > maxOut) maxOut = o; }
                if (d > 0.01f) { defRows.Add(rows[i]); if (d > maxDef) maxDef = d; }
            }
            outRows.Sort(delegate(SupportRow a, SupportRow b)
            {
                float av = a.EffectiveHeal + a.ShieldGranted;
                float bv = b.EffectiveHeal + b.ShieldGranted;
                int cmp = bv.CompareTo(av);
                if (cmp != 0) return cmp;
                return (b.EffectiveHeal + b.Overheal + b.ShieldGranted).CompareTo(a.EffectiveHeal + a.Overheal + a.ShieldGranted);
            });
            defRows.Sort(delegate(SupportRow a, SupportRow b)
            {
                float av = a.DamageTaken + a.ShieldAbsorbed + a.ArmorPrevented + a.ImmunityPrevented;
                float bv = b.DamageTaken + b.ShieldAbsorbed + b.ArmorPrevented + b.ImmunityPrevented;
                return bv.CompareTo(av);
            });

            BindSupportPool(_supLeftContent, _supLeftPool, _supLeftEmpty, outRows, true, maxOut, multiSup && cfg.IncludePlayerName, liveHero);
            BindSupportPool(_supRightContent, _supRightPool, _supRightEmpty, defRows, false, maxDef, multiSup && cfg.IncludePlayerName, liveHero);
        }

        private void RefreshDeathRecapCard()
        {
            List<DeathRecapRecord> recaps = _mod.Combat.GetDeathRecaps();
            if (recaps == null || recaps.Count == 0)
            {
                _deathRecapCard.SetActive(false);
                return;
            }
            _deathRecapCard.SetActive(true);

            DeathRecapRecord latest = recaps[0];
            string killer = string.IsNullOrEmpty(latest.KillerName) ? Loc.T("未知来源", "Unknown source") : latest.KillerName;
            string who = string.IsNullOrEmpty(latest.PlayerName) ? Loc.T("玩家", "Player") : latest.PlayerName;
            _deathRecapTitle.text = string.Format(
                Loc.T("[KO] 5秒倒地回放 · {0} ({1}-{2}) · 致命来源：{3} · 5s 总承伤 {4}", "[KO] 5s Death Recap · {0} ({1}-{2}) · Fatal: {3} · 5s Total {4}"),
                who,
                Math.Max(1, latest.ZoneIndex),
                Math.Max(1, latest.RoomIndex),
                killer,
                UiFactory.FormatAmount(latest.TotalWindowDamage));

            StringBuilder sb = new StringBuilder(256);
            if (latest.Events != null && latest.Events.Count > 0)
            {
                int start = Math.Max(0, latest.Events.Count - 5);
                for (int i = start; i < latest.Events.Count; i++)
                {
                    DeathRecapEvent ev = latest.Events[i];
                    if (ev == null) continue;
                    if (sb.Length > 0) sb.Append("   ·   ");
                    float dt = Math.Max(0f, latest.GameTime - ev.GameTime);
                    string selfTag = ev.IsSelfDamage ? ("<color=#ffd65c>" + Loc.T("[自伤] ", "[Self] ") + "</color>") : string.Empty;
                    string dmgCol = ev.IsFatal ? "#ff6b6b" : "#f2f7fc";
                    string fatalMark = ev.IsFatal ? " [KO]" : string.Empty;
                    string evSourceName = !string.IsNullOrEmpty(ev.SourceKey)
                        ? IdentityResolver.LocalizeSkillKey(ev.SourceKey, 0, ev.SourceName)
                        : ev.SourceName;
                    sb.AppendFormat(
                        "<color=#9eb5c7>-{0:0.0}s</color> {1}{2} <color={3}><b>-{4}</b>{5}</color>",
                        dt,
                        selfTag,
                        UiFactory.Trim(evSourceName, 18),
                        dmgCol,
                        UiFactory.FormatAmount(ev.Damage),
                        fatalMark);
                }
            }
            else
            {
                sb.Append(Loc.T("无最近 5 秒承伤明细。", "No incoming hit log within 5s window."));
            }
            _deathRecapBody.text = sb.ToString();
        }

        private static void BindSupportPool(
            Transform parent,
            List<SupportCardView> pool,
            TextMeshProUGUI emptyNote,
            List<SupportRow> rows,
            bool isOutput,
            float maxVal,
            bool includePlayer,
            Hero liveHero)
        {
            while (pool.Count < rows.Count)
            {
                GameObject card = UiFactory.Card("SupCard" + pool.Count, parent, UiTheme.SurfaceCard, false);
                UiFactory.SetLayout(card, -1f, 58f, 1f, 0f);
                HorizontalLayoutGroup hl = card.AddComponent<HorizontalLayoutGroup>();
                hl.spacing = 8f;
                hl.padding = new RectOffset(8, 10, 5, 5);
                hl.childAlignment = TextAnchor.MiddleLeft;
                hl.childControlWidth = true;
                hl.childControlHeight = true;
                hl.childForceExpandWidth = false;

                SupportCardView v = new SupportCardView { Root = card, Bg = card.GetComponent<Image>() };
                UiFactory.IconBadge(card.transform, 28f, out v.IconBorder, out v.Icon, out v.Glyph);
                GameObject col = UiFactory.Vertical("Col", card.transform, 2f, null, TextAnchor.MiddleLeft);
                UiFactory.SetLayout(col, -1f, -1f, 1f, 0f);
                GameObject top = UiFactory.Horizontal("Top", col.transform, 6f, null, TextAnchor.MiddleLeft);
                UiFactory.SetLayout(top, -1f, 20f, 1f, 0f);
                v.Left = UiFactory.Text("Left", top.transform, string.Empty, 12f, TextAlignmentOptions.MidlineLeft, UiTheme.Text, false, false);
                UiFactory.SetLayout(v.Left.gameObject, -1f, -1f, 1f, 0f);
                v.Right = UiFactory.Text("Right", top.transform, string.Empty, 12f, TextAlignmentOptions.MidlineRight, UiTheme.Gold, false, false);
                UiFactory.SetLayout(v.Right.gameObject, 72f, -1f, 0f, 0f);
                v.Sub = UiFactory.Text("Sub", col.transform, string.Empty, 10.5f, TextAlignmentOptions.MidlineLeft, UiTheme.TextMuted, false, false);
                v.Sub.enableAutoSizing = true;
                v.Sub.fontSizeMin = 8f;
                v.Sub.fontSizeMax = 10.5f;
                UiFactory.SetLayout(v.Sub.gameObject, -1f, 18f, 1f, 0f);
                Color[] cols = isOutput
                    ? new[] { UiTheme.Heal, UiTheme.Shield, new Color(0.50f, 0.56f, 0.62f, 0.7f) }
                    : new[] { UiTheme.Negative, UiTheme.Shield, UiTheme.Accent };
                UiFactory.SegmentBar(col.transform, 3.5f, out v.Segs, cols);
                pool.Add(v);
            }

            for (int i = 0; i < pool.Count; i++)
            {
                SupportCardView v = pool[i];
                if (i >= rows.Count) { v.Root.SetActive(false); continue; }
                v.Root.SetActive(true);
                SupportRow r = rows[i];
                string title = r.DisplayName(includePlayer);
                v.Left.text = (i + 1) + ". " + title;

                Hero ownerHero = PinnedCombatHud.ResolveHeroForPlayerKey(r.PlayerKey, liveHero);
                if (isOutput)
                {
                    v.Bg.color = i % 2 == 0 ? UiTheme.SurfaceCard : UiTheme.SurfaceCardAlt;
                    float outVal = r.EffectiveHeal + r.Overheal + r.ShieldGranted;
                    v.Right.text = UiFactory.FormatAmount(r.EffectiveHeal + r.ShieldGranted);
                    v.Sub.text = string.Format(
                        "{0} {1} ({2} {3}) · {4} {5}",
                        Loc.T("有效疗", "H"), UiFactory.FormatAmount(r.EffectiveHeal),
                        Loc.T("过", "OH"), UiFactory.FormatAmount(r.Overheal),
                        Loc.T("盾", "S"), UiFactory.FormatAmount(r.ShieldGranted));
                    UiFactory.ApplyIcon(v.IconBorder, v.Icon, v.Glyph, UiIconCache.ResolveSkill(!string.IsNullOrEmpty(r.SkillKey) ? r.SkillKey : r.TechnicalName, r.SkillConfigIndex, ownerHero));
                    float scale = Mathf.Clamp01(outVal / maxVal);
                    float d = Math.Max(0.01f, outVal);
                    float c0 = scale * r.EffectiveHeal / d;
                    float c1 = scale * r.ShieldGranted / d;
                    float c2 = scale * r.Overheal / d;
                    UiFactory.SetSegment(v.Segs[0], 0f, c0);
                    UiFactory.SetSegment(v.Segs[1], c0, c0 + c1);
                    UiFactory.SetSegment(v.Segs[2], c0 + c1, c0 + c1 + c2);
                }
                else
                {
                    v.Bg.color = r.IsSelfDamage
                        ? UiTheme.SelfDamageBg
                        : (i % 2 == 0 ? UiTheme.SurfaceCard : UiTheme.SurfaceCardAlt);
                    float defVal = r.DamageTaken + r.ShieldAbsorbed + r.ArmorPrevented + r.ImmunityPrevented;
                    v.Right.text = UiFactory.FormatAmount(defVal);
                    v.Sub.text = string.Format(
                        "{0} {1} · {2} {3} · {4} {5}",
                        Loc.T("掉血", "HP"), UiFactory.FormatAmount(r.DamageTaken),
                        Loc.T("盾吸", "Abs"), UiFactory.FormatAmount(r.ShieldAbsorbed),
                        Loc.T("甲/免", "Mit"), UiFactory.FormatAmount(r.ArmorPrevented + r.ImmunityPrevented));
                    UiIconInfo defIcon = r.IsSelfDamage
                        ? UiIconCache.ResolveSkill(!string.IsNullOrEmpty(r.SkillKey) ? r.SkillKey : r.TechnicalName, r.SkillConfigIndex, ownerHero)
                        : new UiIconInfo { RarityColor = UiTheme.Negative, FallbackGlyph = Loc.T("防", "D") };
                    if (r.IsSelfDamage && defIcon.Icon == null)
                    {
                        defIcon.RarityColor = UiTheme.Gold;
                        defIcon.FallbackGlyph = "!";
                    }
                    UiFactory.ApplyIcon(v.IconBorder, v.Icon, v.Glyph, defIcon);
                    float scale = Mathf.Clamp01(defVal / maxVal);
                    float d = Math.Max(0.01f, defVal);
                    float c0 = scale * r.DamageTaken / d;
                    float c1 = scale * r.ShieldAbsorbed / d;
                    float c2 = scale * (r.ArmorPrevented + r.ImmunityPrevented) / d;
                    UiFactory.SetSegment(v.Segs[0], 0f, c0);
                    UiFactory.SetSegment(v.Segs[1], c0, c0 + c1);
                    UiFactory.SetSegment(v.Segs[2], c0 + c1, c0 + c1 + c2);
                }
            }
            emptyNote.gameObject.SetActive(rows.Count == 0);
            emptyNote.text = isOutput
                ? Loc.T("暂无治疗或护盾产出。", "No healing or shield output yet.")
                : Loc.T("暂无承伤或防御抵消记录。", "No damage taken or mitigation yet.");
            emptyNote.transform.SetAsLastSibling();
        }

        private static bool HasMultiSupportPlayers(List<SupportRow> rows)
        {
            string first = null;
            for (int i = 0; i < rows.Count; i++)
            {
                string pk = rows[i].PlayerKey;
                if (string.IsNullOrEmpty(pk) || pk == "environment") continue;
                if (first == null) first = pk;
                else if (first != pk) return true;
            }
            return false;
        }
    }
}
