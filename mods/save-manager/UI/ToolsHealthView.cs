using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ShapeOfDreamsSaveManager.Core;
using ShapeOfDreamsSaveManager.Patches;

namespace ShapeOfDreamsSaveManager.UI
{
    internal sealed class ToolsHealthView
    {
        private sealed class CapabilityRow
        {
            internal GameObject Root;
            internal Image Dot;
            internal TMP_Text NameText;
            internal UiBadge StatusBadge;
            internal TMP_Text ErrorText;
        }

        private readonly ShapeOfDreamsSaveManager _owner;
        private readonly SaveManagerWindow _window;
        private readonly List<LocalizedBinding> _bindings;
        private readonly List<CapabilityRow> _capRows = new List<CapabilityRow>();

        private Transform _capContainer;
        private TMP_Text _modeText;
        private TMP_Text _slotsStatVal;
        private TMP_Text _backupsStatVal;
        private TMP_Text _diskStatVal;
        private TMP_Text _queueText;
        private TMP_Text _pathText;

        internal ToolsHealthView(ShapeOfDreamsSaveManager owner, SaveManagerWindow window, List<LocalizedBinding> bindings)
        {
            _owner = owner;
            _window = window;
            _bindings = bindings;
        }

        internal void ClearReferences()
        {
            _capRows.Clear();
            _capContainer = null;
            _modeText = null;
            _slotsStatVal = null;
            _backupsStatVal = null;
            _diskStatVal = null;
            _queueText = null;
            _pathText = null;
        }

        internal void Build(Transform parent)
        {
            HorizontalLayoutGroup cols = UiPrimitives.CreateRow(parent, "ToolsDashboard", 0f, 16f, TextAnchor.UpperLeft);
            cols.childForceExpandHeight = true;
            UiPrimitives.SetLayout(cols.gameObject, -1f, -1f, 1f, -1f, -1f, 1f);

            // Left column (54%): Architecture Health + Hotkey Cheat Sheet
            VerticalLayoutGroup left = UiPrimitives.CreateColumn(cols.transform, "LeftColumn", 14f);
            UiPrimitives.SetLayout(left.gameObject, 420f, -1f, 0.54f, -1f, -1f, 1f);
            BuildHealthCard(left.transform);
            BuildHotkeysCard(left.transform);

            // Right column (46%): Storage Telemetry + Import + Maintenance
            VerticalLayoutGroup right = UiPrimitives.CreateColumn(cols.transform, "RightColumn", 14f);
            UiPrimitives.SetLayout(right.gameObject, 360f, -1f, 0.46f, -1f, -1f, 1f);
            BuildStorageCard(right.transform);
            BuildImportCard(right.transform);
            BuildMaintenanceCard(right.transform);
        }

        internal void Refresh()
        {
            if (_capContainer == null) return;

            if (_modeText != null)
            {
                _modeText.text = I18n.T(_owner.IsActiveRecoveryEnabled ? "ui.tools.recovery_mode" : "ui.tools.passive_mode");
            }

            IList<CapabilityStatus> caps = _owner.Patches.Capabilities;
            while (_capRows.Count < caps.Count)
            {
                _capRows.Add(CreateCapabilityRow(_capContainer));
            }
            for (int i = 0; i < _capRows.Count; i++)
            {
                CapabilityRow row = _capRows[i];
                if (i >= caps.Count)
                {
                    row.Root.SetActive(false);
                    continue;
                }
                CapabilityStatus c = caps[i];
                row.Root.SetActive(true);
                bool standby = c.IsActiveModeOnly && !c.IsInstalled;
                Color statusCol = standby ? UiTheme.AccentCyan : (c.IsHealthy ? UiTheme.AccentEmerald : UiTheme.AccentRose);
                row.Dot.color = statusCol;
                row.NameText.text = I18n.T(c.Key);
                string badgeKey = standby ? "ui.tools.health_standby" : (c.IsHealthy ? "ui.tools.health_ok" : "ui.tools.health_fail");
                row.StatusBadge.Set(
                    I18n.T(badgeKey),
                    UiTheme.WithAlpha(statusCol, 0.16f),
                    UiTheme.WithAlpha(statusCol, 0.50f),
                    statusCol);
                bool hasErr = !standby && !string.IsNullOrEmpty(c.ErrorSummary);
                row.ErrorText.gameObject.SetActive(hasErr);
                if (hasErr) row.ErrorText.text = c.ErrorSummary;
            }

            if (_slotsStatVal != null) _slotsStatVal.text = _owner.Store.SlotCount.ToString();
            if (_backupsStatVal != null) _backupsStatVal.text = _owner.Store.BackupCount.ToString();
            if (_diskStatVal != null)
            {
                _diskStatVal.text = Math.Round(_owner.Store.TotalDiskBytes / 1024.0, 1).ToString("0.0") + " KB";
            }
            if (_queueText != null) _queueText.text = I18n.F("ui.tools.stat_queue", _owner.Store.PendingWrites);
            if (_pathText != null)
            {
                string dir = string.IsNullOrEmpty(_owner.Store.RootDirectory) ? "-" : _owner.Store.RootDirectory;
                _pathText.text = dir;
            }
        }

        private void BuildHealthCard(Transform parent)
        {
            VerticalLayoutGroup card = UiPrimitives.CreateCard(
                parent, "HealthCard", UiTheme.CardBg, UiTheme.CardBorder, UiTheme.Rounded12, UiTheme.Border12, 20, 16, 12f);

            TextMeshProUGUI heading = UiPrimitives.CreateText(
                card.transform, "Heading", "", UiTheme.HeadingBoldFont, 16f, UiTheme.AccentCyan, TextAlignmentOptions.MidlineLeft, false);
            UiPrimitives.BindLocalized(_bindings, heading, "ui.tools.heading_health");
            UiPrimitives.SetLayout(heading.gameObject, -1f, -1f, 1f, 24f, 24f, 0f);

            UiPrimitives.CreateDivider(card.transform, "Div", 1f);

            // Recovery architecture strip
            Image modeBox = UiPrimitives.CreatePanel(card.transform, "RecoveryModeBox", UiTheme.WithAlpha(UiTheme.AccentCyan, 0.09f), UiTheme.Rounded8, false);
            UiPrimitives.AddBorderOverlay(modeBox.transform, UiTheme.Border8, UiTheme.WithAlpha(UiTheme.AccentCyan, 0.35f));
            HorizontalLayoutGroup modePad = modeBox.gameObject.AddComponent<HorizontalLayoutGroup>();
            modePad.padding = new RectOffset(12, 12, 10, 10);
            modePad.childControlWidth = true;
            modePad.childControlHeight = true;
            modePad.childForceExpandWidth = true;
            modePad.childForceExpandHeight = false;

            _modeText = UiPrimitives.CreateText(
                modeBox.transform, "ModeText", "", UiTheme.BodyFont, 13.5f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, true);

            VerticalLayoutGroup list = UiPrimitives.CreateColumn(card.transform, "CapabilityList", 8f);
            _capContainer = list.transform;
        }

        private void BuildHotkeysCard(Transform parent)
        {
            VerticalLayoutGroup card = UiPrimitives.CreateCard(
                parent, "HotkeysCard", UiTheme.CardBg, UiTheme.CardBorder, UiTheme.Rounded12, UiTheme.Border12, 20, 16, 10f);

            TextMeshProUGUI heading = UiPrimitives.CreateText(
                card.transform, "Heading", "", UiTheme.HeadingBoldFont, 16f, UiTheme.AccentCyan, TextAlignmentOptions.MidlineLeft, false);
            UiPrimitives.BindLocalized(_bindings, heading, "ui.tools.heading_hotkeys");
            UiPrimitives.SetLayout(heading.gameObject, -1f, -1f, 1f, 24f, 24f, 0f);

            UiPrimitives.CreateDivider(card.transform, "Div", 1f);

            AddHotkeyRow(card.transform, "F9", "ui.tools.hotkey_f9");
            AddHotkeyRow(card.transform, "F5", "ui.tools.hotkey_f5");
            AddHotkeyRow(card.transform, "F8", "ui.tools.hotkey_f8");
            AddHotkeyRow(card.transform, "R / N", "ui.tools.hotkey_wipe");
            AddHotkeyRow(card.transform, "Esc", "ui.tools.hotkey_esc");
        }

        private void AddHotkeyRow(Transform parent, string keyText, string descKey)
        {
            HorizontalLayoutGroup row = UiPrimitives.CreateRow(parent, "Key_" + keyText, 30f, 12f, TextAnchor.MiddleLeft);

            Image keycap = UiPrimitives.CreatePanel(row.transform, "Keycap", UiTheme.WellBg, UiTheme.Rounded6, false);
            UiPrimitives.AddBorderOverlay(keycap.transform, UiTheme.Border6, UiTheme.SecondaryBorder);
            UiPrimitives.SetLayout(keycap.gameObject, 66f, 66f, 0f, 26f, 26f, 0f);
            TextMeshProUGUI capLbl = UiPrimitives.CreateText(keycap.transform, "Key", keyText, UiTheme.HeadingFont, 13f, UiTheme.AccentCyan, TextAlignmentOptions.Center, false);
            capLbl.fontStyle = FontStyles.Bold;
            UiPrimitives.Stretch(capLbl.rectTransform, 0f);

            TextMeshProUGUI desc = UiPrimitives.CreateText(row.transform, "Desc", "", UiTheme.BodyFont, 14f, UiTheme.TextSecondary, TextAlignmentOptions.MidlineLeft, false);
            UiPrimitives.BindLocalized(_bindings, desc, descKey);
            UiPrimitives.SetLayout(desc.gameObject, 80f, -1f, 1f, 24f, 24f, 0f);
        }

        private void BuildStorageCard(Transform parent)
        {
            VerticalLayoutGroup card = UiPrimitives.CreateCard(
                parent, "StorageCard", UiTheme.CardBg, UiTheme.CardBorder, UiTheme.Rounded12, UiTheme.Border12, 20, 16, 12f);

            HorizontalLayoutGroup hdr = UiPrimitives.CreateRow(card.transform, "Header", 32f, 10f, TextAnchor.MiddleLeft);
            TextMeshProUGUI heading = UiPrimitives.CreateText(
                hdr.transform, "Heading", "", UiTheme.HeadingBoldFont, 16f, UiTheme.AccentCyan, TextAlignmentOptions.MidlineLeft, false);
            UiPrimitives.BindLocalized(_bindings, heading, "ui.tools.heading_storage");
            UiPrimitives.SetLayout(heading.gameObject, 80f, -1f, 1f, 24f, 24f, 0f);

            UiPrimitives.CreateFittedButton(
                hdr.transform, "Btn_ToolsRefresh", _bindings, "ui.action.refresh", UiButtonStyle.Ghost, 30f, 13f, 12, delegate
                {
                    _owner.Store.RebuildIndexFromDisk();
                    _owner.SetStatus(I18n.FromKey("status.index_refreshed", _owner.Store.SlotCount));
                });

            UiPrimitives.CreateDivider(card.transform, "Div", 1f);

            HorizontalLayoutGroup statsRow = UiPrimitives.CreateRow(card.transform, "StatsRow", 66f, 10f, TextAnchor.MiddleLeft);
            statsRow.childForceExpandWidth = true;
            _slotsStatVal = CreateStatTile(statsRow.transform, "SlotsTile", "ui.tools.stat_slots", UiTheme.AccentCyan);
            _backupsStatVal = CreateStatTile(statsRow.transform, "BackupsTile", "ui.tools.stat_backups", UiTheme.AccentAmber);
            _diskStatVal = CreateStatTile(statsRow.transform, "DiskTile", "ui.tools.stat_disk", UiTheme.TextPrimary);

            _queueText = UiPrimitives.CreateText(
                card.transform, "QueueText", "", UiTheme.BodyFont, 13f, UiTheme.TextSecondary, TextAlignmentOptions.MidlineLeft, false);
            UiPrimitives.SetLayout(_queueText.gameObject, -1f, -1f, 1f, 20f, 20f, 0f);

            // Recessed path box
            Image pathWell = UiPrimitives.CreatePanel(card.transform, "PathWell", UiTheme.WellBg, UiTheme.Rounded8, false);
            UiPrimitives.AddBorderOverlay(pathWell.transform, UiTheme.Border8, UiTheme.WellBorder);
            HorizontalLayoutGroup pathPad = pathWell.gameObject.AddComponent<HorizontalLayoutGroup>();
            pathPad.padding = new RectOffset(12, 12, 8, 8);
            pathPad.childControlWidth = true;
            pathPad.childControlHeight = true;
            pathPad.childForceExpandWidth = true;
            pathPad.childForceExpandHeight = false;

            _pathText = UiPrimitives.CreateText(
                pathWell.transform, "PathText", "-", UiTheme.BodyFont, 12.5f, UiTheme.TextMuted, TextAlignmentOptions.MidlineLeft, true);
        }

        private void BuildImportCard(Transform parent)
        {
            VerticalLayoutGroup card = UiPrimitives.CreateCard(
                parent, "ImportCard", UiTheme.CardBg, UiTheme.CardBorder, UiTheme.Rounded12, UiTheme.Border12, 20, 14, 10f);

            TextMeshProUGUI heading = UiPrimitives.CreateText(
                card.transform, "Heading", "", UiTheme.HeadingBoldFont, 15.5f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, false);
            UiPrimitives.BindLocalized(_bindings, heading, "ui.tools.heading_transfer");
            UiPrimitives.SetLayout(heading.gameObject, -1f, -1f, 1f, 22f, 22f, 0f);

            TextMeshProUGUI desc = UiPrimitives.CreateText(
                card.transform, "Desc", "", UiTheme.BodyFont, 13f, UiTheme.TextMuted, TextAlignmentOptions.MidlineLeft, true);
            UiPrimitives.BindLocalized(_bindings, desc, "ui.tools.transfer_desc");

            HorizontalLayoutGroup actRow = UiPrimitives.CreateRow(card.transform, "Actions", 40f, 10f, TextAnchor.MiddleLeft);
            UiPrimitives.CreateFittedButton(
                actRow.transform, "Btn_ImportDtz", _bindings, "ui.action.import_dtz", UiButtonStyle.Secondary, 38f, 14f, 18, ShowImportDialog);
        }

        private void BuildMaintenanceCard(Transform parent)
        {
            VerticalLayoutGroup card = UiPrimitives.CreateCard(
                parent, "MaintenanceCard", UiTheme.CardBg, UiTheme.CardBorder, UiTheme.Rounded12, UiTheme.Border12, 20, 14, 10f);

            TextMeshProUGUI heading = UiPrimitives.CreateText(
                card.transform, "Heading", "", UiTheme.HeadingBoldFont, 15.5f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, false);
            UiPrimitives.BindLocalized(_bindings, heading, "ui.tools.heading_recovery");
            UiPrimitives.SetLayout(heading.gameObject, -1f, -1f, 1f, 22f, 22f, 0f);

            TextMeshProUGUI desc = UiPrimitives.CreateText(
                card.transform, "Desc", "", UiTheme.BodyFont, 13f, UiTheme.TextMuted, TextAlignmentOptions.MidlineLeft, true);
            UiPrimitives.BindLocalized(_bindings, desc, "ui.tools.maint_desc");

            HorizontalLayoutGroup actRow = UiPrimitives.CreateRow(card.transform, "Actions", 40f, 10f, TextAnchor.MiddleLeft);
            UiPrimitives.CreateFittedButton(
                actRow.transform, "Btn_ReloadMods", _bindings, "ui.action.reload_mods", UiButtonStyle.Danger, 38f, 14f, 18, ConfirmReloadMods);
        }

        private TMP_Text CreateStatTile(Transform parent, string name, string labelKey, Color valueColor)
        {
            VerticalLayoutGroup box = UiPrimitives.CreateCard(
                parent, name, UiTheme.WellBg, UiTheme.WellBorder, UiTheme.Rounded8, UiTheme.Border8, 12, 8, 2f);
            UiPrimitives.SetLayout(box.gameObject, 0f, 0f, 1f, 66f, 66f, 0f);

            TextMeshProUGUI val = UiPrimitives.CreateText(
                box.transform, "Value", "0", UiTheme.HeadingBoldFont, 20f, valueColor, TextAlignmentOptions.MidlineLeft, false);
            UiPrimitives.SetLayout(val.gameObject, -1f, -1f, 1f, 28f, 28f, 0f);

            TextMeshProUGUI lbl = UiPrimitives.CreateText(
                box.transform, "Label", "", UiTheme.BodyFont, 11.5f, UiTheme.TextMuted, TextAlignmentOptions.MidlineLeft, false);
            lbl.fontStyle = FontStyles.Bold;
            UiPrimitives.BindLocalized(_bindings, lbl, labelKey);
            UiPrimitives.SetLayout(lbl.gameObject, -1f, -1f, 1f, 16f, 16f, 0f);

            return val;
        }

        private static CapabilityRow CreateCapabilityRow(Transform parent)
        {
            VerticalLayoutGroup box = UiPrimitives.CreateCard(
                parent, "CapabilityRow", UiTheme.WellBg, UiTheme.WellBorder, UiTheme.Rounded8, UiTheme.Border8, 12, 8, 4f);

            HorizontalLayoutGroup top = UiPrimitives.CreateRow(box.transform, "Top", 24f, 10f, TextAnchor.MiddleLeft);
            Image dot = UiPrimitives.CreateDot(top.transform, "Dot", 9f, UiTheme.AccentEmerald);
            TextMeshProUGUI name = UiPrimitives.CreateText(
                top.transform, "Name", "", UiTheme.BodyFont, 14.5f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, false);
            name.fontStyle = FontStyles.Bold;
            UiPrimitives.SetLayout(name.gameObject, 80f, -1f, 1f, 22f, 22f, 0f);

            UiBadge badge = UiPrimitives.CreateBadge(top.transform, "StatusBadge", 11.5f, 9, 2);

            TextMeshProUGUI err = UiPrimitives.CreateText(
                box.transform, "Error", "", UiTheme.BodyFont, 12f, UiTheme.AccentRose, TextAlignmentOptions.MidlineLeft, true);
            err.gameObject.SetActive(false);

            CapabilityRow row = new CapabilityRow();
            row.Root = box.gameObject;
            row.Dot = dot;
            row.NameText = name;
            row.StatusBadge = badge;
            row.ErrorText = err;
            return row;
        }

        private void ConfirmReloadMods()
        {
            _window.ShowConfirmation(
                I18n.FromKey("dialog.reload_mods.title"),
                I18n.FromKey("dialog.reload_mods.body"),
                I18n.FromKey("dialog.reload_mods.confirm"),
                true,
                _owner.ReloadAllMods);
        }

        private void ShowImportDialog()
        {
            _window.ShowInputDialog(
                I18n.FromKey("dialog.import_dtz.title"),
                "ui.placeholder.path",
                "",
                I18n.FromKey("dialog.import_dtz.confirm"),
                delegate(string path)
                {
                    try
                    {
                        SlotRecord imported = _owner.Store.ImportArchiveFile(path);
                        _owner.SetStatus(I18n.FromKey("status.imported", imported.Name));
                    }
                    catch (Exception ex)
                    {
                        _owner.SetStatus(I18n.FromKey("err.import_failed", ex.Message));
                    }
                });
        }
    }
}
