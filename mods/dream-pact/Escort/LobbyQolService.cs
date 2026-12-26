using System;
using System.Globalization;
using System.Reflection;
using HarmonyLib;
using Mirror;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ShapeOfDreamsDreamPact.Core;
using UObject = UnityEngine.Object;

namespace ShapeOfDreamsDreamPact.Escort
{
    /// <summary>
    /// Lobby QoL:
    /// 1) Fair-play 2p / 3p / 4p custom max-player cap cloned cleanly onto UI_Title_CreateLobbyView.
    /// 2) Host elapsed-time timestamp fix on GameSettingsManager.Lobby_UpdateGameStartTimestamp
    ///    and client guard on UI_Title_FindLobby_LobbyItem.Setup.
    /// </summary>
    internal sealed class LobbyQolService : IDisposable
    {
        private const string MaxPlayersRowName = "DreamPact_MaxPlayersRow";

        private static readonly FieldInfo CreateLobbyStateField =
            AccessTools.Field(typeof(UI_Title_CreateLobbyView), "_state");
        private static readonly FieldInfo FindLobbyInstanceField =
            AccessTools.Field(typeof(UI_Title_FindLobby_LobbyItem), "_lobby");

        private readonly Func<ModConfig> _getConfig;
        private GameObject _createdRow;
        private Button[] _capButtons;
        private TMP_Text _rowLabel;
        private UI_Title_CreateLobbyView _boundView;

        public LobbyQolService(Func<ModConfig> getConfig)
        {
            _getConfig = getConfig;
        }

        public void Dispose()
        {
            if (_createdRow != null)
            {
                UObject.Destroy(_createdRow);
                _createdRow = null;
            }
            _capButtons = null;
            _rowLabel = null;
            _boundView = null;
        }

        public int GetConfiguredMaxPlayers()
        {
            ModConfig cfg = _getConfig();
            if (cfg == null || cfg.Data.PureClientCrossPlayMode) return 4;
            return LobbyTimeMath.ClampMaxPlayers(cfg.Data.CustomMaxPlayers);
        }

        public void ApplyToStartSettings(DewNetworkStartSettings settings)
        {
            if (settings == null) return;
            ModConfig cfg = _getConfig();
            if (cfg == null || cfg.Data.PureClientCrossPlayMode) return;
            settings.maxPlayers = LobbyTimeMath.ClampMaxPlayers(cfg.Data.CustomMaxPlayers);
        }

        public void AttachCreateLobbyUi(UI_Title_CreateLobbyView view)
        {
            if (view == null || view.lobbyNameObject == null) return;
            _boundView = view;

            Transform parent = view.lobbyNameObject.transform.parent;
            if (parent == null) return;

            Transform existing = parent.Find(MaxPlayersRowName);
            if (existing != null)
            {
                _createdRow = existing.gameObject;
                RefreshCapButtonVisuals();
                ApplyMaxPlayersToViewState(view);
                return;
            }

            try
            {
                GameObject row = new GameObject(MaxPlayersRowName, typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
                row.layer = view.gameObject.layer;
                row.transform.SetParent(parent, false);
                row.transform.SetSiblingIndex(view.lobbyNameObject.transform.GetSiblingIndex() + 1);

                LayoutElement le = row.GetComponent<LayoutElement>();
                le.preferredHeight = 42f;
                le.minHeight = 36f;

                HorizontalLayoutGroup hlg = row.GetComponent<HorizontalLayoutGroup>();
                hlg.spacing = 8f;
                hlg.childAlignment = TextAnchor.MiddleLeft;
                hlg.childControlWidth = true;
                hlg.childControlHeight = true;
                hlg.childForceExpandWidth = false;
                hlg.childForceExpandHeight = true;
                hlg.padding = new RectOffset(8, 8, 4, 4);

                TMP_FontAsset font = FindReferenceFont(view);

                GameObject labelGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI), typeof(LayoutElement));
                labelGo.transform.SetParent(row.transform, false);
                LayoutElement labelLe = labelGo.GetComponent<LayoutElement>();
                labelLe.flexibleWidth = 1f;
                _rowLabel = labelGo.GetComponent<TextMeshProUGUI>();
                if (font != null) _rowLabel.font = font;
                _rowLabel.fontSize = 18f;
                _rowLabel.color = new Color(0.92f, 0.96f, 0.99f, 1f);
                _rowLabel.alignment = TextAlignmentOptions.MidlineLeft;
                _rowLabel.text = Loc.T("房间人数上限", "Max Players");

                _capButtons = new Button[3];
                for (int i = 0; i < 3; i++)
                {
                    int cap = i + 2; // 2, 3, 4
                    _capButtons[i] = CreateCapButton(row.transform, cap, font, delegate { SelectCap(cap); });
                }

                _createdRow = row;
                RefreshCapButtonVisuals();
                ApplyMaxPlayersToViewState(view);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[DreamPact] AttachCreateLobbyUi failed: " + ex.Message);
            }
        }

        public void OnCreateLobbyShown(UI_Title_CreateLobbyView view)
        {
            AttachCreateLobbyUi(view);
            if (_rowLabel != null)
            {
                _rowLabel.text = Loc.T("房间人数上限", "Max Players");
            }
            RefreshCapButtonVisuals();
            ApplyMaxPlayersToViewState(view);
        }

        public void FixHostStartTimestamp(GameSettingsManager gsm)
        {
            ModConfig cfg = _getConfig();
            if (cfg == null || !cfg.Data.FixLobbyElapsedTime || !NetworkServer.active) return;

            GameManager gm = NetworkedManagerBase<GameManager>.softInstance;
            LobbyManager lm = ManagerBase<LobbyManager>.softInstance;
            if (gm == null || lm == null || lm.service == null || !lm.isLobbyLeader) return;
            if (gm.elapsedGameTime < 5f) return;

            try
            {
                long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                long accurateStart = LobbyTimeMath.ComputeAccurateStartUnixTimestamp(nowUnix, gm.elapsedGameTime);
                lm.service.SetLobbyAttribute("gameStartTimestamp", accurateStart);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[DreamPact] Lobby timestamp fix failed: " + ex.Message);
            }
        }

        public void PolishFindLobbyItem(UI_Title_FindLobby_LobbyItem item)
        {
            ModConfig cfg = _getConfig();
            if (cfg == null || !cfg.Data.FixLobbyElapsedTime || item == null) return;
            if (FindLobbyInstanceField == null) return;

            try
            {
                LobbyInstance lobby = FindLobbyInstanceField.GetValue(item) as LobbyInstance;
                if (lobby == null) return;

                if (item.elapsedTimeText != null && lobby.hasGameStarted && lobby.gameStartTimestamp > 0L)
                {
                    long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                    long elapsed = LobbyTimeMath.ComputeSafeElapsedSeconds(nowUnix, lobby.gameStartTimestamp);
                    item.elapsedTimeText.text = LobbyTimeMath.FormatElapsedShort(elapsed);
                }

                if (item.memberText != null && lobby.maxPlayers > 0)
                {
                    item.memberText.text = string.Format(
                        CultureInfo.InvariantCulture,
                        "{0}/{1}",
                        lobby.currentPlayers,
                        lobby.maxPlayers);
                }
            }
            catch
            {
            }
        }

        private void SelectCap(int cap)
        {
            ModConfig cfg = _getConfig();
            if (cfg == null) return;
            cfg.Data.CustomMaxPlayers = LobbyTimeMath.ClampMaxPlayers(cap);
            if (cfg.Data.CustomMaxPlayers != 4 && cfg.Data.PureClientCrossPlayMode)
            {
                cfg.Data.PureClientCrossPlayMode = false;
            }
            cfg.Save();

            ShapeOfDreamsDreamPact mod = ShapeOfDreamsDreamPact.Instance;
            if (mod != null) mod.RefreshGameplayAlteringFlag();

            RefreshCapButtonVisuals();
            if (_boundView != null) ApplyMaxPlayersToViewState(_boundView);
        }

        private void ApplyMaxPlayersToViewState(UI_Title_CreateLobbyView view)
        {
            if (view == null || CreateLobbyStateField == null) return;
            try
            {
                DewNetworkStartSettings state = CreateLobbyStateField.GetValue(view) as DewNetworkStartSettings;
                if (state != null)
                {
                    state.maxPlayers = GetConfiguredMaxPlayers();
                }
            }
            catch
            {
            }
        }

        private void RefreshCapButtonVisuals()
        {
            if (_capButtons == null) return;
            int activeCap = GetConfiguredMaxPlayers();
            for (int i = 0; i < _capButtons.Length; i++)
            {
                if (_capButtons[i] == null) continue;
                int cap = i + 2;
                Image img = _capButtons[i].GetComponent<Image>();
                if (img != null)
                {
                    img.color = cap == activeCap
                        ? new Color(0.14f, 0.48f, 0.58f, 1f)
                        : new Color(0.09f, 0.13f, 0.18f, 0.95f);
                }
            }
        }

        private static Button CreateCapButton(Transform parent, int cap, TMP_FontAsset font, Action onClick)
        {
            GameObject go = new GameObject("Cap_" + cap, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            LayoutElement le = go.GetComponent<LayoutElement>();
            le.preferredWidth = 54f;
            le.minWidth = 48f;

            Image img = go.GetComponent<Image>();
            img.color = new Color(0.09f, 0.13f, 0.18f, 0.95f);

            Button btn = go.GetComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener(delegate { onClick(); });

            GameObject txtGo = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            txtGo.transform.SetParent(go.transform, false);
            RectTransform tr = txtGo.GetComponent<RectTransform>();
            tr.anchorMin = Vector2.zero;
            tr.anchorMax = Vector2.one;
            tr.offsetMin = Vector2.zero;
            tr.offsetMax = Vector2.zero;

            TextMeshProUGUI tmp = txtGo.GetComponent<TextMeshProUGUI>();
            if (font != null) tmp.font = font;
            tmp.fontSize = 16f;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = Color.white;
            tmp.text = cap.ToString(CultureInfo.InvariantCulture) + "P";
            tmp.raycastTarget = false;
            return btn;
        }

        private static TMP_FontAsset FindReferenceFont(UI_Title_CreateLobbyView view)
        {
            if (view != null && view.gameModeDescriptionText != null && view.gameModeDescriptionText.font != null)
            {
                return view.gameModeDescriptionText.font;
            }
            if (view != null)
            {
                TMP_Text t = view.GetComponentInChildren<TMP_Text>(true);
                if (t != null) return t.font;
            }
            return null;
        }
    }
}
