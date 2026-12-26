using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Mirror;
using UnityEngine;
using ShapeOfDreamsSaveManager.Capture;
using ShapeOfDreamsSaveManager.Core;

namespace ShapeOfDreamsSaveManager.Recovery
{
    public sealed class WipeOverlayState
    {
        public bool IsActive;
        public bool IsPreview;
        public WipeSessionPhase Phase;
        public float RemainingSeconds;
        public float TotalSeconds;
        public int DisplaySeconds;
        public int TickSequence;
        public string TargetSlotId = "";
        public string TargetSlotName = "";
        public string TargetZoneNodeText = "";
        public int ThresholdPercent;
        public int RequiredVotes;
        public int ContinueVotes;
        public int GiveUpVotes;
        public int PendingVotes;
        public List<WipeVoteParticipant> Participants = new List<WipeVoteParticipant>();
        public string LocalPlayerGuid = "";
        public WipeVoteChoice LocalPlayerChoice;
        public bool IsHost;
        public bool IsMultiplayer;
        public bool IsMusicPlaying;
        public bool IsAudioMuted;
        public bool CanCancelAuto;
    }

    internal sealed class WipeRecoveryService : IDisposable
    {
        private const string SyncStartTag = "DT_WIPE_START";
        private const string SyncVoteTag = "DT_WIPE_VOTE";
        private const string SyncEndTag = "DT_WIPE_END";

        private const float LivePassingBeatSeconds = 0.45f;
        private const float PreviewPassingBeatSeconds = 0.90f;
        private const float PreviewAllyAutoVoteDelaySeconds = 0.65f;
        private const float ClientPassingTimeoutSeconds = 6.0f;

        internal static WipeRecoveryService ActiveInstance { get; private set; }

        private readonly MonoBehaviour _coroutineHost;
        private readonly ArchiveStore _store;
        private readonly SessionRecoveryService _recovery;
        private readonly Action<LocalizedText> _setStatus;
        private readonly WipeAudioPlayer _audio;
        private readonly WipeVoteSession _session = new WipeVoteSession();

        private ChatManager _subscribedChat;
        private GameManager _trackedGameManager;
        private string _trackedRunId = "";
        private string _lastAudioStoreRoot = "";

        private SlotRecord _targetSlot;
        private string _targetSlotId = "";
        private string _targetSlotName = "";
        private string _targetZoneNodeText = "";

        private bool _isPreview;
        private bool _isHostSession;
        private bool _isMultiplayerSession;
        private bool _declinedForCurrentWipe;
        private bool _notifiedUnavailableForWipe;
        private bool _passingPending;
        private float _passingElapsed;
        private float _passingTargetSeconds;
        private bool _previewAllyPendingVote;
        private float _previewAllyVoteTimer;
        private string _previewLocalGuid = "preview-local";
        private string _previewAllyGuid = "preview-ally";
        private int _tickSequence;
        private bool _disposed;

        internal int StateVersion { get; private set; }

        internal WipeAudioPlayer Audio
        {
            get { return _audio; }
        }

        internal bool IsPreviewMode
        {
            get { return _isPreview && IsOverlayActive; }
        }

        internal bool IsOverlayActive
        {
            get { return !_disposed && (_session.IsActive || _passingPending); }
        }

        internal WipeRecoveryService(
            MonoBehaviour coroutineHost,
            ArchiveStore store,
            SessionRecoveryService recovery,
            Action<LocalizedText> setStatus)
            : this(coroutineHost, store, recovery, setStatus, null)
        {
        }

        internal WipeRecoveryService(
            MonoBehaviour coroutineHost,
            ArchiveStore store,
            SessionRecoveryService recovery,
            Action<LocalizedText> setStatus,
            string modDirectory)
        {
            _coroutineHost = coroutineHost;
            _store = store;
            _recovery = recovery;
            _setStatus = setStatus;

            string resolvedModDir = ResolveModDirectory(coroutineHost, modDirectory);
            _audio = new WipeAudioPlayer(coroutineHost, store, resolvedModDir);
            _audio.PreloadAll();

            ActiveInstance = this;
        }

        internal void SetModDirectory(string modDirectory)
        {
            if (_disposed) return;
            _audio.SetModDirectory(ResolveModDirectory(_coroutineHost, modDirectory));
        }

        internal WipeOverlayState GetOverlayState()
        {
            WipeOverlayState state = new WipeOverlayState();
            state.IsActive = IsOverlayActive;
            state.IsPreview = _isPreview && state.IsActive;
            state.Phase = _session.Phase;
            state.RemainingSeconds = _session.RemainingSeconds;
            state.TotalSeconds = _session.TotalSeconds;
            state.DisplaySeconds = _session.DisplaySeconds;
            state.TickSequence = _tickSequence;
            state.TargetSlotId = _targetSlotId ?? "";
            state.TargetSlotName = _targetSlotName ?? "";
            state.TargetZoneNodeText = _targetZoneNodeText ?? "";
            state.ThresholdPercent = _session.ThresholdPercent;
            state.RequiredVotes = _session.RequiredVotes;
            state.ContinueVotes = _session.ContinueCount;
            state.GiveUpVotes = _session.GiveUpCount;
            state.PendingVotes = _session.PendingCount;
            state.Participants = _session.GetParticipantsSnapshot();

            string localGuid = _isPreview ? _previewLocalGuid : GetLocalPlayerGuid();
            state.LocalPlayerGuid = localGuid;
            WipeVoteParticipant localPart = _session.FindParticipant(localGuid);
            state.LocalPlayerChoice = localPart == null ? WipeVoteChoice.Pending : localPart.Choice;

            state.IsHost = _isPreview || _isHostSession;
            state.IsMultiplayer = _isPreview ? (state.Participants.Count > 1) : _isMultiplayerSession;
            state.IsMusicPlaying = _audio.IsMusicPlaying;
            state.IsAudioMuted = _audio.IsMusicMuted;
            state.CanCancelAuto = state.Phase == WipeSessionPhase.AutoCountdown && state.IsHost;
            return state;
        }

        internal bool OnCheckGameOverPrefix(GameManager gm)
        {
            if (_disposed || gm == null || !gm.isServer)
            {
                return true;
            }

            if (DewNetworkManager.softInstance == null || DewNetworkManager.softInstance.hasSessionEnded)
            {
                if (!_isPreview && (_session.IsActive || _passingPending))
                {
                    ClearLiveSession(false);
                }
                return true;
            }

            if (!gm.isGameOverEnabled || !gm.IsContinueSaveSupported())
            {
                if (!_isPreview && (_session.IsActive || _passingPending))
                {
                    ClearLiveSession(false);
                }
                return true;
            }

            ActorManager actors = ActorManager.softInstance;
            if (actors == null || actors.allHeroes == null || actors.allHeroes.Count == 0)
            {
                if (!_isPreview && (_session.IsActive || _passingPending))
                {
                    ClearLiveSession(false);
                }
                return true;
            }

            ZoneManager zone = ZoneManager.softInstance;
            if (zone == null || zone.isInAnyTransition)
            {
                return true;
            }

            bool anyAlive = false;
            for (int i = 0; i < actors.allHeroes.Count; i++)
            {
                Hero hero = actors.allHeroes[i];
                if (hero != null && !hero.isKnockedOut)
                {
                    anyAlive = true;
                    break;
                }
            }

            if (anyAlive)
            {
                if (!_isPreview && (_session.IsActive || _passingPending))
                {
                    bool wasMulti = _isMultiplayerSession;
                    ClearLiveSession(false);
                    if (wasMulti)
                    {
                        BroadcastRawNotice(I18n.T("wipe.chat.revived"), new string[] { SyncEndTag, "CANCEL" });
                    }
                    NotifyStatus(I18n.FromKey("wipe.status.revived"));
                }
                _declinedForCurrentWipe = false;
                _notifiedUnavailableForWipe = false;
                return true;
            }

            // All heroes are knocked out.
            // If a recovery restart is already in flight, hold CheckGameOver so vanilla never wipes profileContinue or concludes mid-restart.
            if (_recovery != null && _recovery.IsBusy)
            {
                if (!_isPreview && (_session.IsActive || _passingPending))
                {
                    ClearLiveSession(false);
                }
                return false;
            }

            if (_declinedForCurrentWipe)
            {
                return true;
            }

            ManagerConfig cfg = _store == null ? new ManagerConfig() : _store.ConfigSnapshot;
            if (!cfg.EnableActiveRecovery || cfg.WipeMode == WipeRecoveryMode.Off || ShapeOfDreamsSaveManager.IsHostingCrossPlayLobby())
            {
                return true;
            }

            if (_isPreview)
            {
                StopSettingsPreview();
            }

            if (_session.IsActive || _passingPending)
            {
                return false;
            }

            return !TryBeginLiveWipeSession(gm, cfg);
        }

        internal void CancelLiveSessionIfActive()
        {
            if (!_disposed && !_isPreview && (_session.IsActive || _passingPending))
            {
                ClearLiveSession(false);
            }
        }

        internal void CastLocalVote(WipeVoteChoice choice)
        {
            if (_disposed || !IsOverlayActive) return;
            if (choice != WipeVoteChoice.Continue && choice != WipeVoteChoice.GiveUp) return;

            if (_isPreview)
            {
                HandlePreviewLocalVote(choice);
                return;
            }

            if (_session.Phase != WipeSessionPhase.Voting) return;

            if (_isHostSession && NetworkServer.active)
            {
                string localGuid = GetLocalPlayerGuid();
                if (!string.IsNullOrEmpty(localGuid))
                {
                    ApplyHostVote(localGuid, choice, _isMultiplayerSession);
                }
                return;
            }

            // Modded non-host client: send native chat vote ("1" / "0") — zero custom RPCs.
            if (NetworkClient.active && ChatManager.softInstance != null)
            {
                string token = choice == WipeVoteChoice.Continue ? "1" : "0";
                try
                {
                    ChatManager.softInstance.CmdSendChatMessage(token, null);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[Dreamtrace] Failed to send chat vote: " + ex.Message);
                }
            }
        }

        internal void HostForceRestoreNow()
        {
            if (_disposed || !IsOverlayActive) return;

            if (_isPreview)
            {
                if (_session.IsActive)
                {
                    _session.ForcePass();
                    BeginPassingTransition(PreviewPassingBeatSeconds, false);
                }
                return;
            }

            if (!_isHostSession || !NetworkServer.active || !_session.IsActive) return;

            _session.ForcePass();
            BeginPassingTransition(LivePassingBeatSeconds, _isMultiplayerSession);
        }

        internal void HostCancelAndEndRun()
        {
            if (_disposed || !IsOverlayActive) return;

            if (_isPreview)
            {
                ManagerConfig previewCfg = _store == null ? new ManagerConfig() : _store.ConfigSnapshot;
                _audio.PlaySfx(WipeAudioCue.VoteGiveUp, previewCfg.WipePlaySfx);
                StopSettingsPreview();
                return;
            }

            if (_isHostSession && NetworkServer.active)
            {
                if (_session.IsActive)
                {
                    _session.ForceFail();
                }
                FailLiveHostSession(true);
                return;
            }

            // Non-host client canceling in Vote mode votes GiveUp via chat; otherwise closes local overlay.
            if (_session.Phase == WipeSessionPhase.Voting)
            {
                CastLocalVote(WipeVoteChoice.GiveUp);
            }
            else
            {
                ClearLiveSession(false);
            }
        }

        internal void ToggleOverlayMusicMute()
        {
            if (_disposed) return;
            ManagerConfig cfg = _store == null ? new ManagerConfig() : _store.ConfigSnapshot;
            _audio.SetMusicMuted(!_audio.IsMusicMuted, cfg.WipePlayMusic);
            StateVersion++;
        }

        internal void StartSettingsPreview()
        {
            if (_disposed) return;
            if (!_isPreview && (_session.IsActive || _passingPending))
            {
                // Do not interrupt a live combat wipe countdown with a preview.
                return;
            }

            ManagerConfig cfg = _store == null ? new ManagerConfig() : _store.ConfigSnapshot;
            _audio.PreloadAll();

            _isPreview = true;
            _isHostSession = true;
            _isMultiplayerSession = true;
            _passingPending = false;
            _passingElapsed = 0f;
            _passingTargetSeconds = PreviewPassingBeatSeconds;
            _previewAllyPendingVote = false;
            _previewAllyVoteTimer = 0f;

            _targetSlot = null;
            _targetSlotId = "preview";
            _targetSlotName = I18n.T("wipe.preview.slot_name");
            _targetZoneNodeText = I18n.T("wipe.preview.zone_node");

            string localGuid = GetLocalPlayerGuid();
            _previewLocalGuid = string.IsNullOrEmpty(localGuid) ? "preview-local" : localGuid;
            string localName = GetLocalPlayerName();
            string localHero = GetLocalHeroType();

            List<WipeVoteParticipant> participants = new List<WipeVoteParticipant>();
            WipeVoteParticipant p1 = new WipeVoteParticipant();
            p1.Guid = _previewLocalGuid;
            p1.Name = localName;
            p1.HeroType = localHero;
            p1.Choice = WipeVoteChoice.Pending;
            participants.Add(p1);

            WipeVoteParticipant p2 = new WipeVoteParticipant();
            p2.Guid = _previewAllyGuid;
            p2.Name = I18n.T("wipe.preview.ally_name");
            p2.HeroType = string.Equals(localHero, "Hero_Mist", StringComparison.Ordinal) ? "Hero_Lacerta" : "Hero_Mist";
            p2.Choice = WipeVoteChoice.Pending;
            participants.Add(p2);

            if (cfg.WipeMode == WipeRecoveryMode.AutoRollback)
            {
                int previewDelay = Math.Max(3, cfg.WipeAutoDelaySeconds);
                _session.StartAutoRollback(participants, previewDelay);
            }
            else
            {
                _session.StartVote(participants, cfg.WipeCountdownSeconds, cfg.WipeVoteThresholdPercent);
            }

            _tickSequence++;
            StateVersion++;

            _audio.StartMusic(cfg.WipePlayMusic);
            PlayTickCue(_session.LastWholeSecond, cfg.WipePlaySfx);
        }

        internal void StopSettingsPreview()
        {
            if (!_isPreview) return;
            _isPreview = false;
            _isHostSession = false;
            _isMultiplayerSession = false;
            _passingPending = false;
            _passingElapsed = 0f;
            _previewAllyPendingVote = false;
            _previewAllyVoteTimer = 0f;
            _targetSlot = null;
            _targetSlotId = "";
            _targetSlotName = "";
            _targetZoneNodeText = "";
            _session.Reset();
            _audio.StopMusic();
            StateVersion++;
        }

        internal void OnRunStarted()
        {
            if (_disposed) return;
            _declinedForCurrentWipe = false;
            _notifiedUnavailableForWipe = false;
            GameManager gm = GameManager.softInstance;
            _trackedGameManager = gm;
            _trackedRunId = gm == null ? "" : (gm.runId ?? "");
            if (!_isPreview)
            {
                ClearLiveSession(false);
            }
        }

        internal void Tick()
        {
            if (_disposed) return;

            SyncStoreAudioDir();
            SyncChatSubscription();
            ObserveRunLifecycle();

            if (!IsOverlayActive) return;

            ManagerConfig cfg = _store == null ? new ManagerConfig() : _store.ConfigSnapshot;
            _audio.UpdateMusicVolume(cfg.WipePlayMusic);

            float dt = Time.unscaledDeltaTime;
            if (dt < 0f) dt = 0f;
            if (dt > 0.25f) dt = 0.25f;

            if (_passingPending)
            {
                _passingElapsed += dt;
                if (_passingElapsed >= _passingTargetSeconds)
                {
                    CompletePassingTransition(cfg);
                }
                return;
            }

            if (_isPreview && _previewAllyPendingVote && _session.Phase == WipeSessionPhase.Voting)
            {
                _previewAllyVoteTimer -= dt;
                if (_previewAllyVoteTimer <= 0f)
                {
                    _previewAllyPendingVote = false;
                    if (_session.CastVote(_previewAllyGuid, WipeVoteChoice.Continue))
                    {
                        StateVersion++;
                        _audio.PlaySfx(WipeAudioCue.VoteContinue, cfg.WipePlaySfx);
                        if (_session.Phase == WipeSessionPhase.Passing)
                        {
                            BeginPassingTransition(PreviewPassingBeatSeconds, false);
                            return;
                        }
                    }
                }
            }

            if (_session.IsActive)
            {
                bool ticked = _session.Advance(dt);
                if (ticked)
                {
                    _tickSequence++;
                    StateVersion++;
                    PlayTickCue(_session.LastWholeSecond, cfg.WipePlaySfx);
                }

                if (_session.Phase == WipeSessionPhase.Passing)
                {
                    if (_isPreview)
                    {
                        BeginPassingTransition(PreviewPassingBeatSeconds, false);
                    }
                    else if (_isHostSession && NetworkServer.active)
                    {
                        BeginPassingTransition(LivePassingBeatSeconds, _isMultiplayerSession);
                    }
                    else
                    {
                        // Non-host client reached 0 on AutoCountdown: wait briefly for host restart.
                        _passingPending = true;
                        _passingElapsed = 0f;
                        _passingTargetSeconds = ClientPassingTimeoutSeconds;
                        _audio.StopMusic();
                        _audio.PlaySfx(WipeAudioCue.VotePass, cfg.WipePlaySfx);
                        StateVersion++;
                    }
                }
                else if (_session.Phase == WipeSessionPhase.Failed)
                {
                    if (_isPreview)
                    {
                        _audio.PlaySfx(WipeAudioCue.VoteFail, cfg.WipePlaySfx);
                        StopSettingsPreview();
                    }
                    else if (_isHostSession && NetworkServer.active)
                    {
                        FailLiveHostSession(true);
                    }
                    else
                    {
                        _audio.PlaySfx(WipeAudioCue.VoteFail, cfg.WipePlaySfx);
                        ClearLiveSession(false);
                    }
                }
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            UnsubscribeChat();
            _session.Reset();
            _passingPending = false;
            _isPreview = false;
            _audio.Dispose();
            if (ReferenceEquals(ActiveInstance, this))
            {
                ActiveInstance = null;
            }
        }

        private bool TryBeginLiveWipeSession(GameManager gm, ManagerConfig cfg)
        {
            bool isMultiplayer = DewNetworkManager.startSettings != null &&
                                 DewNetworkManager.startSettings.networkMode != DewNetworkMode.Singleplayer;

            if (isMultiplayer &&
                (DewNetworkManager.startSettings.lanMode ||
                 LobbyManager.softInstance == null ||
                 !LobbyManager.softInstance.isLobbyLeader))
            {
                if (!_notifiedUnavailableForWipe)
                {
                    _notifiedUnavailableForWipe = true;
                    NotifyStatus(I18n.FromKey("wipe.status.lan_unsupported"));
                }
                _declinedForCurrentWipe = true;
                return false;
            }

            string runId = gm.runId ?? "";
            string profileGuid = DewSave.profileMain == null ? "" : (DewSave.profileMain.guid ?? "");
            List<SlotRecord> slots = _store == null ? new List<SlotRecord>() : _store.GetSlotsSnapshot();
            SlotRecord target = WipeVoteSession.SelectTargetSlot(slots, runId, profileGuid, cfg.WipeTargetPreference);

            if (target == null)
            {
                if (!_notifiedUnavailableForWipe)
                {
                    _notifiedUnavailableForWipe = true;
                    NotifyStatus(I18n.FromKey("wipe.status.no_slot"));
                }
                _declinedForCurrentWipe = true;
                return false;
            }

            List<WipeVoteParticipant> participants = CollectLiveParticipants();
            if (participants.Count == 0)
            {
                _declinedForCurrentWipe = true;
                return false;
            }

            _audio.PreloadAll();
            _isPreview = false;
            _isHostSession = true;
            _isMultiplayerSession = isMultiplayer;
            _passingPending = false;
            _passingElapsed = 0f;
            _targetSlot = target;
            _targetSlotId = target.Id ?? "";
            _targetSlotName = target.Name ?? "";
            _targetZoneNodeText = BuildZoneNodeText(target);

            if (cfg.WipeMode == WipeRecoveryMode.AutoRollback)
            {
                _session.StartAutoRollback(participants, cfg.WipeAutoDelaySeconds);
                if (_session.Phase == WipeSessionPhase.Passing)
                {
                    BeginPassingTransition(0.15f, isMultiplayer);
                    return true;
                }
            }
            else
            {
                _session.StartVote(participants, cfg.WipeCountdownSeconds, cfg.WipeVoteThresholdPercent);
            }

            _tickSequence++;
            StateVersion++;

            _audio.StartMusic(cfg.WipePlayMusic);
            PlayTickCue(_session.LastWholeSecond, cfg.WipePlaySfx);

            if (isMultiplayer)
            {
                BroadcastSessionStart();
            }

            return true;
        }

        private void HandlePreviewLocalVote(WipeVoteChoice choice)
        {
            ManagerConfig cfg = _store == null ? new ManagerConfig() : _store.ConfigSnapshot;
            if (_session.Phase != WipeSessionPhase.Voting)
            {
                if (choice == WipeVoteChoice.Continue && _session.Phase == WipeSessionPhase.AutoCountdown)
                {
                    _audio.PlaySfx(WipeAudioCue.VoteContinue, cfg.WipePlaySfx);
                    _session.ForcePass();
                    BeginPassingTransition(PreviewPassingBeatSeconds, false);
                }
                else if (choice == WipeVoteChoice.GiveUp)
                {
                    _audio.PlaySfx(WipeAudioCue.VoteGiveUp, cfg.WipePlaySfx);
                    StopSettingsPreview();
                }
                return;
            }

            if (choice == WipeVoteChoice.GiveUp)
            {
                _audio.PlaySfx(WipeAudioCue.VoteGiveUp, cfg.WipePlaySfx);
                StopSettingsPreview();
                return;
            }

            if (!_session.CastVote(_previewLocalGuid, WipeVoteChoice.Continue)) return;

            StateVersion++;
            _audio.PlaySfx(WipeAudioCue.VoteContinue, cfg.WipePlaySfx);

            if (_session.Phase == WipeSessionPhase.Passing)
            {
                BeginPassingTransition(PreviewPassingBeatSeconds, false);
            }
            else if (_session.Phase == WipeSessionPhase.Voting)
            {
                // Let the simulated teammate follow up so the host can preview multi-vote confirmation too.
                _previewAllyPendingVote = true;
                _previewAllyVoteTimer = PreviewAllyAutoVoteDelaySeconds;
            }
        }

        private void ApplyHostVote(string playerGuid, WipeVoteChoice choice, bool broadcastToChat)
        {
            if (_isPreview || !_isHostSession || !NetworkServer.active) return;
            if (_session.Phase != WipeSessionPhase.Voting) return;

            if (!_session.CastVote(playerGuid, choice)) return;

            ManagerConfig cfg = _store == null ? new ManagerConfig() : _store.ConfigSnapshot;
            StateVersion++;

            if (choice == WipeVoteChoice.Continue)
            {
                _audio.PlaySfx(WipeAudioCue.VoteContinue, cfg.WipePlaySfx);
            }
            else if (choice == WipeVoteChoice.GiveUp)
            {
                _audio.PlaySfx(WipeAudioCue.VoteGiveUp, cfg.WipePlaySfx);
            }

            if (broadcastToChat)
            {
                WipeVoteParticipant voter = _session.FindParticipant(playerGuid);
                string voterName = voter == null || string.IsNullOrEmpty(voter.Name) ? playerGuid : voter.Name;
                string message = choice == WipeVoteChoice.Continue
                    ? I18n.F("wipe.chat.vote_continue", voterName, _session.ContinueCount, _session.RequiredVotes)
                    : I18n.F("wipe.chat.vote_giveup", voterName);
                string[] syncArgs = new string[]
                {
                    SyncVoteTag,
                    playerGuid,
                    ((int)choice).ToString(CultureInfo.InvariantCulture),
                    _session.ContinueCount.ToString(CultureInfo.InvariantCulture),
                    _session.RequiredVotes.ToString(CultureInfo.InvariantCulture),
                    _session.RemainingSeconds.ToString("0.###", CultureInfo.InvariantCulture)
                };
                BroadcastRawNotice(message, syncArgs);
            }

            if (_session.Phase == WipeSessionPhase.Passing)
            {
                BeginPassingTransition(LivePassingBeatSeconds, broadcastToChat);
            }
            else if (_session.Phase == WipeSessionPhase.Failed)
            {
                FailLiveHostSession(broadcastToChat);
            }
        }

        private void BeginPassingTransition(float beatSeconds, bool broadcastToChat)
        {
            ManagerConfig cfg = _store == null ? new ManagerConfig() : _store.ConfigSnapshot;
            _passingPending = true;
            _passingElapsed = 0f;
            _passingTargetSeconds = beatSeconds < 0.05f ? 0.05f : beatSeconds;
            _audio.StopMusic();
            _audio.PlaySfx(WipeAudioCue.VotePass, cfg.WipePlaySfx);
            StateVersion++;

            if (broadcastToChat && !_isPreview && NetworkServer.active)
            {
                string message = I18n.F("wipe.chat.passed", _targetSlotName);
                BroadcastRawNotice(message, new string[] { SyncEndTag, "PASS" });
            }
        }

        private void CompletePassingTransition(ManagerConfig cfg)
        {
            _passingPending = false;
            _passingElapsed = 0f;

            if (_isPreview)
            {
                StopSettingsPreview();
                return;
            }

            if (!_isHostSession || !NetworkServer.active)
            {
                ClearLiveSession(false);
                return;
            }

            SlotRecord slotToRestore = _targetSlot;
            bool allowPartial = cfg != null && cfg.AllowPartialPartyRestore;

            bool started = false;
            if (slotToRestore != null && _recovery != null)
            {
                try
                {
                    started = _recovery.RestoreSlot(slotToRestore, allowPartial);
                }
                catch (Exception ex)
                {
                    Debug.LogException(ex);
                    started = false;
                }
            }

            if (started)
            {
                ClearLiveSession(false);
            }
            else
            {
                NotifyStatus(I18n.FromKey("wipe.status.restore_failed"));
                FailLiveHostSession(_isMultiplayerSession);
            }
        }

        private void FailLiveHostSession(bool broadcastToChat)
        {
            ManagerConfig cfg = _store == null ? new ManagerConfig() : _store.ConfigSnapshot;
            _audio.StopMusic();
            _audio.PlaySfx(WipeAudioCue.VoteFail, cfg.WipePlaySfx);
            _declinedForCurrentWipe = true;

            if (broadcastToChat && NetworkServer.active)
            {
                BroadcastRawNotice(I18n.T("wipe.chat.failed"), new string[] { SyncEndTag, "FAIL" });
            }

            ClearLiveSession(false);
        }

        private void ClearLiveSession(bool resetDeclined)
        {
            _passingPending = false;
            _passingElapsed = 0f;
            _isHostSession = false;
            _isMultiplayerSession = false;
            _targetSlot = null;
            _targetSlotId = "";
            _targetSlotName = "";
            _targetZoneNodeText = "";
            _session.Reset();
            _audio.StopMusic();
            if (resetDeclined)
            {
                _declinedForCurrentWipe = false;
                _notifiedUnavailableForWipe = false;
            }
            StateVersion++;
        }

        private void ObserveRunLifecycle()
        {
            GameManager gm = GameManager.softInstance;
            string currentRunId = gm == null ? "" : (gm.runId ?? "");
            bool changed = !ReferenceEquals(gm, _trackedGameManager) ||
                           !string.Equals(currentRunId, _trackedRunId, StringComparison.Ordinal);

            if (changed)
            {
                _trackedGameManager = gm;
                _trackedRunId = currentRunId;
                _declinedForCurrentWipe = false;
                _notifiedUnavailableForWipe = false;
                if (!_isPreview && (_session.IsActive || _passingPending))
                {
                    ClearLiveSession(true);
                }
                return;
            }

            if (!_isPreview && gm != null && gm.isGameConcluded && (_session.IsActive || _passingPending))
            {
                ClearLiveSession(false);
            }
        }

        private void SyncStoreAudioDir()
        {
            string root = _store == null ? "" : (_store.RootDirectory ?? "");
            if (!string.Equals(root, _lastAudioStoreRoot, StringComparison.OrdinalIgnoreCase))
            {
                _lastAudioStoreRoot = root;
                _audio.PreloadAll();
            }
        }

        private void SyncChatSubscription()
        {
            ChatManager current = ChatManager.softInstance;
            if (ReferenceEquals(current, _subscribedChat)) return;

            UnsubscribeChat();
            if (current != null && current.ClientEvent_OnMessageReceived != null)
            {
                current.ClientEvent_OnMessageReceived += OnChatMessageReceived;
                _subscribedChat = current;
            }
        }

        private void UnsubscribeChat()
        {
            if (_subscribedChat != null)
            {
                try
                {
                    if (_subscribedChat.ClientEvent_OnMessageReceived != null)
                    {
                        _subscribedChat.ClientEvent_OnMessageReceived -= OnChatMessageReceived;
                    }
                }
                catch
                {
                }
                _subscribedChat = null;
            }
        }

        private void OnChatMessageReceived(ChatManager.Message msg)
        {
            if (_disposed) return;

            // 1. Authoritative host parses player chat votes (works for 100% unmodded AND modded teammates).
            if (msg.type == ChatManager.MessageType.Chat)
            {
                if (_isPreview || !_isHostSession || !NetworkServer.active) return;
                if (_session.Phase != WipeSessionPhase.Voting) return;
                if (msg.args == null || msg.args.Length < 1) return;

                WipeVoteChoice choice;
                if (!WipeVoteSession.TryParseChatVote(msg.content, out choice)) return;

                uint senderNetId;
                if (!uint.TryParse(msg.args[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out senderNetId))
                {
                    return;
                }

                DewPlayer sender = FindPlayerByNetId(senderNetId);
                if (sender == null || string.IsNullOrEmpty(sender.guid)) return;

                ApplyHostVote(sender.guid, choice, true);
                return;
            }

            // 2. Modded non-host clients sync overlay & audio from host's readable MessageType.Raw broadcast.
            if (msg.type == ChatManager.MessageType.Raw && msg.args != null && msg.args.Length >= 1)
            {
                if (NetworkServer.active || !NetworkClient.active) return;
                HandleRemoteSyncBroadcast(msg.args);
            }
        }

        private void HandleRemoteSyncBroadcast(string[] args)
        {
            string tag = args[0];
            ManagerConfig cfg = _store == null ? new ManagerConfig() : _store.ConfigSnapshot;

            if (string.Equals(tag, SyncStartTag, StringComparison.Ordinal))
            {
                if (args.Length < 8) return;
                int phaseInt;
                float totalSec;
                float remSec;
                int reqVotes;
                int pct;
                if (!int.TryParse(args[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out phaseInt)) return;
                if (!float.TryParse(args[2], NumberStyles.Float, CultureInfo.InvariantCulture, out totalSec)) return;
                if (!float.TryParse(args[3], NumberStyles.Float, CultureInfo.InvariantCulture, out remSec)) return;
                if (!int.TryParse(args[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out reqVotes)) return;
                if (!int.TryParse(args[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out pct)) return;

                List<WipeVoteParticipant> participants = new List<WipeVoteParticipant>();
                for (int i = 8; i + 3 < args.Length; i += 4)
                {
                    int choiceInt;
                    int.TryParse(args[i + 3], NumberStyles.Integer, CultureInfo.InvariantCulture, out choiceInt);
                    WipeVoteParticipant p = new WipeVoteParticipant();
                    p.Guid = args[i] ?? "";
                    p.Name = args[i + 1] ?? "";
                    p.HeroType = args[i + 2] ?? "";
                    p.Choice = (WipeVoteChoice)choiceInt;
                    participants.Add(p);
                }

                if (_isPreview) StopSettingsPreview();

                _audio.PreloadAll();
                _isPreview = false;
                _isHostSession = false;
                _isMultiplayerSession = true;
                _passingPending = false;
                _passingElapsed = 0f;
                _targetSlot = null;
                _targetSlotId = "";
                _targetSlotName = args[6] ?? "";
                _targetZoneNodeText = args[7] ?? "";

                _session.SyncFromRemote((WipeSessionPhase)phaseInt, totalSec, remSec, reqVotes, pct, participants);
                _tickSequence++;
                StateVersion++;

                _audio.StartMusic(cfg.WipePlayMusic);
                PlayTickCue(_session.LastWholeSecond, cfg.WipePlaySfx);
                return;
            }

            if (string.Equals(tag, SyncVoteTag, StringComparison.Ordinal))
            {
                if (args.Length < 3 || _isPreview || !_session.IsActive) return;
                string voterGuid = args[1] ?? "";
                int choiceInt;
                if (!int.TryParse(args[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out choiceInt)) return;
                WipeVoteChoice choice = (WipeVoteChoice)choiceInt;

                if (_session.CastVote(voterGuid, choice))
                {
                    StateVersion++;
                    if (choice == WipeVoteChoice.Continue)
                    {
                        _audio.PlaySfx(WipeAudioCue.VoteContinue, cfg.WipePlaySfx);
                    }
                    else if (choice == WipeVoteChoice.GiveUp)
                    {
                        _audio.PlaySfx(WipeAudioCue.VoteGiveUp, cfg.WipePlaySfx);
                    }
                }
                return;
            }

            if (string.Equals(tag, SyncEndTag, StringComparison.Ordinal))
            {
                if (args.Length < 2 || _isPreview) return;
                string outcome = args[1] ?? "";
                if (string.Equals(outcome, "PASS", StringComparison.Ordinal))
                {
                    _session.ForcePass();
                    _passingPending = true;
                    _passingElapsed = 0f;
                    _passingTargetSeconds = ClientPassingTimeoutSeconds;
                    _audio.StopMusic();
                    _audio.PlaySfx(WipeAudioCue.VotePass, cfg.WipePlaySfx);
                    StateVersion++;
                }
                else if (string.Equals(outcome, "FAIL", StringComparison.Ordinal))
                {
                    _audio.StopMusic();
                    _audio.PlaySfx(WipeAudioCue.VoteFail, cfg.WipePlaySfx);
                    ClearLiveSession(false);
                }
                else
                {
                    ClearLiveSession(false);
                }
            }
        }

        private void BroadcastSessionStart()
        {
            if (!NetworkServer.active) return;

            List<WipeVoteParticipant> parts = _session.GetParticipantsSnapshot();
            string content;
            if (_session.Phase == WipeSessionPhase.AutoCountdown)
            {
                content = I18n.F("wipe.chat.auto_start", _session.DisplaySeconds, _targetSlotName);
            }
            else
            {
                content = I18n.F(
                    "wipe.chat.vote_start",
                    _session.DisplaySeconds,
                    _targetSlotName,
                    _session.RequiredVotes,
                    Math.Max(1, parts.Count));
            }

            string[] syncArgs = new string[8 + parts.Count * 4];
            syncArgs[0] = SyncStartTag;
            syncArgs[1] = ((int)_session.Phase).ToString(CultureInfo.InvariantCulture);
            syncArgs[2] = _session.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture);
            syncArgs[3] = _session.RemainingSeconds.ToString("0.###", CultureInfo.InvariantCulture);
            syncArgs[4] = _session.RequiredVotes.ToString(CultureInfo.InvariantCulture);
            syncArgs[5] = _session.ThresholdPercent.ToString(CultureInfo.InvariantCulture);
            syncArgs[6] = _targetSlotName ?? "";
            syncArgs[7] = _targetZoneNodeText ?? "";
            for (int i = 0; i < parts.Count; i++)
            {
                int offset = 8 + i * 4;
                syncArgs[offset] = parts[i].Guid ?? "";
                syncArgs[offset + 1] = parts[i].Name ?? "";
                syncArgs[offset + 2] = parts[i].HeroType ?? "";
                syncArgs[offset + 3] = ((int)parts[i].Choice).ToString(CultureInfo.InvariantCulture);
            }

            BroadcastRawNotice(content, syncArgs);
        }

        private void BroadcastRawNotice(string content, string[] syncArgs)
        {
            if (!NetworkServer.active || ChatManager.softInstance == null) return;
            try
            {
                ChatManager.Message msg = new ChatManager.Message();
                msg.type = ChatManager.MessageType.Raw;
                msg.content = content ?? "";
                msg.args = syncArgs;
                ChatManager.softInstance.BroadcastMessage(msg);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Dreamtrace] Failed to broadcast wipe chat notice: " + ex.Message);
            }
        }

        private void PlayTickCue(int wholeSeconds, bool enabledByConfig)
        {
            if (wholeSeconds <= 0) return;
            WipeAudioCue cue = wholeSeconds <= 3 ? WipeAudioCue.TickUrgent : WipeAudioCue.TickNormal;
            _audio.PlaySfx(cue, enabledByConfig);
        }

        private void NotifyStatus(LocalizedText message)
        {
            if (_setStatus != null && message != null)
            {
                _setStatus(message);
            }
        }

        private static List<WipeVoteParticipant> CollectLiveParticipants()
        {
            List<WipeVoteParticipant> list = new List<WipeVoteParticipant>();
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);

            IList<DewPlayer> source = null;
            if (DewPlayer.allHumanPlayers != null && DewPlayer.allHumanPlayers.Count > 0)
            {
                source = DewPlayer.allHumanPlayers;
            }
            else if (DewPlayer.gamePlayers != null && DewPlayer.gamePlayers.Count > 0)
            {
                source = DewPlayer.gamePlayers;
            }

            if (source != null)
            {
                for (int i = 0; i < source.Count; i++)
                {
                    DewPlayer p = source[i];
                    if (p == null || string.IsNullOrEmpty(p.guid) || !seen.Add(p.guid)) continue;
                    list.Add(BuildParticipantFromPlayer(p));
                }
            }

            if (list.Count == 0 && DewPlayer.local != null && !string.IsNullOrEmpty(DewPlayer.local.guid))
            {
                list.Add(BuildParticipantFromPlayer(DewPlayer.local));
            }

            return list;
        }

        private static WipeVoteParticipant BuildParticipantFromPlayer(DewPlayer p)
        {
            WipeVoteParticipant item = new WipeVoteParticipant();
            item.Guid = p.guid ?? "";
            item.Name = string.IsNullOrWhiteSpace(p.playerName) ? p.guid : p.playerName;
            item.HeroType = p.hero == null ? "" : p.hero.GetType().Name;
            item.Choice = WipeVoteChoice.Pending;
            return item;
        }

        private static DewPlayer FindPlayerByNetId(uint netId)
        {
            if (DewPlayer.allHumanPlayers != null)
            {
                for (int i = 0; i < DewPlayer.allHumanPlayers.Count; i++)
                {
                    DewPlayer p = DewPlayer.allHumanPlayers[i];
                    if (p != null && p.netId == netId) return p;
                }
            }
            if (DewPlayer.gamePlayers != null)
            {
                for (int i = 0; i < DewPlayer.gamePlayers.Count; i++)
                {
                    DewPlayer p = DewPlayer.gamePlayers[i];
                    if (p != null && p.netId == netId) return p;
                }
            }
            return null;
        }

        private static string BuildZoneNodeText(SlotRecord slot)
        {
            if (slot == null) return "";
            string zone = GameDataAdapter.GetLocalizedZoneName(slot.ZoneName);
            string node = slot.NodeIndex >= 0 ? I18n.F("ui.label.node", slot.NodeIndex + 1) : "";
            if (!string.IsNullOrEmpty(zone) && !string.IsNullOrEmpty(node))
            {
                return zone + " \u00b7 " + node;
            }
            if (!string.IsNullOrEmpty(zone)) return zone;
            return node;
        }

        private static string GetLocalPlayerGuid()
        {
            try
            {
                if (DewPlayer.local != null && !string.IsNullOrEmpty(DewPlayer.local.guid))
                {
                    return DewPlayer.local.guid;
                }
                if (DewSave.profileMain != null && !string.IsNullOrEmpty(DewSave.profileMain.guid))
                {
                    return DewSave.profileMain.guid;
                }
            }
            catch
            {
            }
            return "";
        }

        private static string GetLocalPlayerName()
        {
            try
            {
                if (DewPlayer.local != null && !string.IsNullOrWhiteSpace(DewPlayer.local.playerName))
                {
                    return DewPlayer.local.playerName;
                }
                if (DewSave.profileMain != null && !string.IsNullOrWhiteSpace(DewSave.profileMain.name))
                {
                    return DewSave.profileMain.name;
                }
            }
            catch
            {
            }
            return "Dreamer";
        }

        private static string GetLocalHeroType()
        {
            try
            {
                if (DewPlayer.local != null && DewPlayer.local.hero != null)
                {
                    return DewPlayer.local.hero.GetType().Name;
                }
            }
            catch
            {
            }
            return "Hero_Lacerta";
        }

        private static string ResolveModDirectory(MonoBehaviour coroutineHost, string explicitDirectory)
        {
            if (!string.IsNullOrWhiteSpace(explicitDirectory))
            {
                return explicitDirectory.Trim();
            }
            try
            {
                ModBehaviour mb = coroutineHost as ModBehaviour;
                if (mb != null)
                {
                    if (mb.mod != null && !string.IsNullOrWhiteSpace(mb.mod.path))
                    {
                        return mb.mod.path;
                    }
                    if (mb.instance != null && mb.instance.mod != null && !string.IsNullOrWhiteSpace(mb.instance.mod.path))
                    {
                        return mb.instance.mod.path;
                    }
                }
            }
            catch
            {
            }
            try
            {
                string loc = typeof(WipeRecoveryService).Assembly.Location;
                if (!string.IsNullOrWhiteSpace(loc))
                {
                    return Path.GetDirectoryName(loc) ?? "";
                }
            }
            catch
            {
            }
            return "";
        }
    }
}
