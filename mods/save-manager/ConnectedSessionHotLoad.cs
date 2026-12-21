using System;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using Mirror;
using UnityEngine;
using Newtonsoft.Json.Linq;

namespace ShapeOfDreamsSaveManager
{
    public partial class ShapeOfDreamsSaveManager
    {
        private ConnectedSessionHotLoad _connectedLoad;

        internal bool IsProtectedDirectRestoreActor(Actor actor)
        {
            return _connectedLoad != null && _connectedLoad.IsProtectedDirectActor(actor);
        }

        internal void CaptureDirectRestoreActors(LoadNodeSettings settings)
        {
            if (_connectedLoad != null) _connectedLoad.CaptureDirectActors(settings);
        }

        // Keep the official, already-registered TargetRPC/Command wire format.
        // Mirror disconnects a peer on an unknown custom message ID, so capability
        // discovery must not send a new NetworkMessage to an unverified client.
        private sealed class ConnectedSessionHotLoad
        {
            internal const string Marker = "Dreamtrace.Restore/1";
            private const string ReplyPrefix = "[Dreamtrace.Restore/1]|";
            private readonly ShapeOfDreamsSaveManager owner;
            private RestoreBarrier barrier;
            private List<DewPlayer> players;
            private List<NetworkConnectionToClient> peers;
            private string clientToken;
            private string clientPhase;
            private string failure;
            private bool committed;
            private bool releasing;
            private bool restoreFinished;
            private bool failureReported;
            private float commitStarted;
            private DewPersistence.GameData previousContinue;
            private DewPersistence.GameData pendingContinue;
            private DewLobbyType previousLobbyType;
            private string expectedRun;
            private int expectedNode;
            private GameLogicPackage oldPackage;
            private Room oldRoom;
            private RestoreMode mode;
            private bool awaitingDirectRoom;
            private LoadNodeSettings directRoomSettings;
            private readonly HashSet<Actor> directActors = new HashSet<Actor>();
            private NetworkLogicPackage networkPackage;
            private readonly Dictionary<int, uint> identities = new Dictionary<int, uint>();
            private readonly Dictionary<string, uint> playerIdentities = new Dictionary<string, uint>(StringComparer.Ordinal);

            internal ConnectedSessionHotLoad(ShapeOfDreamsSaveManager owner) { this.owner = owner; }
            internal bool IsBusy { get { return barrier != null || clientToken != null; } }
            internal bool HoldLoading { get { return committed && !releasing; } }
            internal bool IsDirect { get { return mode == RestoreMode.DirectApply; } }

            private static List<int> CurrentConnections()
            {
                List<int> ids = new List<int>();
                foreach (DewPlayer player in DewPlayer.allHumanPlayers)
                    if (player != null && player.connectionToClient != null && !player.isLocalPlayer)
                        ids.Add(player.connectionToClient.connectionId);
                return ids;
            }

            internal void Begin(SaveSlot slot, RestoreMode requestedMode = RestoreMode.RebuildScene)
            {
                if (IsBusy || owner._hotLoadInProgress) return;
                if (!owner.IsSessionRestoreReady())
                {
                    owner.SetStatus(delegate { return Text("请由房主在房间加载稳定后操作。", "The host can restore after the room finishes loading."); });
                    return;
                }
                try
                {
                    mode = requestedMode;
                    if (IsDirect && !DirectRestoreActorProtection.Available)
                        throw new InvalidOperationException(Text("当前游戏版本无法保护直接重载的房间奖励，请使用保持连接并加载。", "This game version does not support direct-restore room protection; use Restore Together."));
                    DewPersistence.GameData data = owner.TryReadGameData(SaveStorage.ResolveContinue(slot.directory, slot.manifest.continueFileName));
                    ValidateRoster(data);
                    if (!IsDirect)
                    {
                        try {
                            JObject json = JObject.Parse(DewPersistence.ToJson(data, null));
                            if (slot.manifest.snapshotKind == "StageEntry")
                                SnapshotContract.ValidateStageEntry(json, SavedIds(data), slot.manifest.runId, null, slot.manifest.nodeIndex);
                            else SnapshotContract.ValidateParty(json, SavedIds(data), true);
                        }
                        catch (Exception ex)
                        {
                            throw new InvalidOperationException(Text("该旧档缺少完整房间数据，无法保证完整重建。请设为继续游戏，或选择直接重载；房间可能重新生成。", "This legacy save lacks complete room data. Use Set as Continue or Direct Restore; the room may regenerate."), ex);
                        }
                    }
                    if (!CanRebuildGamePackage())
                        throw new InvalidOperationException(Text("游戏管理器结构与连接保留模式不兼容，未开始加载。", "The game-manager hierarchy is incompatible with connected recovery; loading was not started."));
                    if (ChatManager.softInstance == null || NetworkLogicPackage.softInstance == null ||
                        !ChatManager.softInstance.transform.IsChildOf(NetworkLogicPackage.softInstance.transform))
                        throw new InvalidOperationException(Text("当前版本的联机同步接口不兼容，未开始加载。", "The session control interface is incompatible; loading was not started."));
                    players = new List<DewPlayer>(DewPlayer.allHumanPlayers);
                    peers = new List<NetworkConnectionToClient>();
                    identities.Clear();
                    playerIdentities.Clear();
                    foreach (DewPlayer player in players)
                    {
                        identities.Add(player.connectionToClient.connectionId, player.netId);
                        playerIdentities.Add(player.guid, player.netId);
                        if (!player.isLocalPlayer) peers.Add(player.connectionToClient);
                    }
                    networkPackage = NetworkLogicPackage.softInstance;
                    oldPackage = GameLogicPackage.softInstance;
                    oldRoom = ZoneManager.softInstance.currentRoom;
                    expectedRun = GetCurrentRunId();
                    failure = null;
                    failureReported = false;
                    barrier = new RestoreBarrier(CurrentConnections());
                    barrier.BeginPhase("prepared");
                    owner._hotLoadInProgress = true;
                    owner._stageAutoSave.Reset();
                    owner.SetStatus(delegate { return Text("正在确认全员版本和加载准备状态……", "Checking everyone's version and readiness…"); });
                    SendAll(RestoreModeRules.PrepareCommand(mode));
                    owner.StartCoroutine(PrepareRoutine(slot));
                }
                catch (Exception ex)
                {
                    CancelBeforeCommit(ex.Message);
                }
            }

            internal static void ValidateRoster(DewPersistence.GameData data)
            {
                if (!ValidateGameData(data) || data.players == null || data.loadNodeSettings == null || data.loadNodeSettings.to < 0)
                    throw new InvalidOperationException(Text("该存档没有可用于局内恢复的完整数据。", "The save does not contain complete in-game recovery data."));
                HashSet<string> saved = new HashSet<string>(StringComparer.Ordinal);
                foreach (DewPersistence.PlayerData player in data.players)
                    if (player == null || string.IsNullOrEmpty(player.playerGuid) || !saved.Add(player.playerGuid))
                        throw new InvalidOperationException(Text("存档中的玩家身份不完整或重复。", "The save contains missing or duplicate player identities."));
                HashSet<string> connected = new HashSet<string>(StringComparer.Ordinal);
                foreach (DewPlayer player in DewPlayer.allHumanPlayers)
                {
                    if (player == null || player.connectionToClient == null || !player.connectionToClient.isReady ||
                        !DewPlayer.gamePlayers.Contains(player) || string.IsNullOrEmpty(player.guid) || !connected.Add(player.guid))
                        throw new InvalidOperationException(Text("有人正在加入、离开或加载，请稍后重试。", "Someone is joining, leaving or loading; try again shortly."));
                }
                if (!saved.SetEquals(connected))
                    throw new InvalidOperationException(Text("热加载需要当前队伍与存档中的玩家完全一致。", "Connected restore requires the same players as the saved party."));
                SnapshotContract.ValidateParty(JObject.Parse(DewPersistence.ToJson(data, null)), connected, false);
            }

            private static IEnumerable<string> SavedIds(DewPersistence.GameData data)
            {
                foreach (DewPersistence.PlayerData player in data.players) yield return player.playerGuid;
            }

            private bool RosterUnchanged()
            {
                if (!NetworkServer.active || NetworkLogicPackage.softInstance != networkPackage ||
                    !barrier.MatchesRoster(CurrentConnections()) || DewPlayer.allHumanPlayers.Count != identities.Count) return false;
                foreach (DewPlayer player in DewPlayer.allHumanPlayers)
                {
                    uint id;
                    if (player == null || player.connectionToClient == null ||
                        !identities.TryGetValue(player.connectionToClient.connectionId, out id) || id != player.netId) return false;
                }
                return true;
            }

            private static bool CanRebuildGamePackage()
            {
                GameLogicPackage package = GameLogicPackage.softInstance;
                return package != null && GameManager.softInstance != null && ZoneManager.softInstance != null && ActorManager.softInstance != null &&
                    GameManager.softInstance.transform.IsChildOf(package.transform) &&
                    ZoneManager.softInstance.transform.IsChildOf(package.transform) &&
                    ActorManager.softInstance.transform.IsChildOf(package.transform);
            }

            private IEnumerator WaitForBarrier(float timeout)
            {
                float started = Time.unscaledTime;
                while (barrier != null && !barrier.Complete && failure == null)
                {
                    if (!RosterUnchanged()) failure = Text("加载期间队伍发生变化。", "The party changed during recovery.");
                    else if (Time.unscaledTime - started >= timeout)
                        failure = Text("等待队友响应超时，请确认全员启用相同版本。", "A teammate did not respond; confirm everyone enabled the same version.");
                    if (failure != null) break;
                    yield return null;
                }
            }

            private IEnumerator PrepareRoutine(SaveSlot slot)
            {
                yield return WaitForBarrier(12f);
                if (barrier == null) yield break;
                if (failure != null || !RosterUnchanged() || GetCurrentRunId() != expectedRun)
                {
                    CancelBeforeCommit(failure ?? Text("对局已变化，加载已取消。", "The run changed; recovery was cancelled."));
                    yield break;
                }
                // Re-run file/profile/scene validation and make the fresh backup
                // only after all peers have acknowledged the exact version.
                owner._hotLoadInProgress = false;
                owner._confirmHotLoad = true;
                owner.SelectSlot(slot.manifest.id);
                owner.RestoreSnapshotCore(slot, true);
                owner._confirmHotLoad = false;
                if (!committed) CancelBeforeCommit(owner._status);
            }

            internal bool StartSceneRestore(DewPersistence.GameData data, string slotName)
            {
                if (barrier == null || barrier.Phase != "prepared" || !barrier.Complete || !RosterUnchanged()) return false;
                ValidateRoster(data);
                previousContinue = DewNetworkManager.startSettings.continueData;
                previousLobbyType = DewNetworkManager.startSettings.lobbyType;
                pendingContinue = data;
                expectedNode = data.loadNodeSettings.to;
                committed = true;
                releasing = false;
                commitStarted = Time.unscaledTime;
                restoreFinished = false;
                owner._hotLoadInProgress = true;
                owner._sessionRestartHotLoad = false;
                owner._pendingHotLoadSlotName = slotName;
                ++owner._hotLoadOperationId;
                try
                {
                    owner.StartCoroutine(GuardRoutine(SceneRestoreRoutine()));
                    return true;
                }
                catch (Exception ex)
                {
                    committed = false;
                    Debug.LogException(ex);
                    return false;
                }
            }

            // Flatten nested enumerators so an exception does not leave an
            // abandoned coroutine looking like an operation still in progress.
            private IEnumerator GuardRoutine(IEnumerator root)
            {
                yield return null;
                Stack<IEnumerator> stack = new Stack<IEnumerator>();
                stack.Push(root);
                while (stack.Count > 0)
                {
                    object current = null;
                    bool next = false;
                    Exception error = null;
                    try { next = stack.Peek().MoveNext(); if (next) current = stack.Peek().Current; }
                    catch (Exception ex) { error = ex; }
                    if (error != null) { FailAfterCommit(error.Message); yield break; }
                    if (!next) { stack.Pop(); continue; }
                    IEnumerator nested = current as IEnumerator;
                    if (nested != null) stack.Push(nested);
                    else yield return current;
                }
            }

            private IEnumerator SceneRestoreRoutine()
            {
                DewNetworkManager network = DewNetworkManager.softInstance;
                network.SetLoadingStatus(true, players);
                barrier.BeginPhase("cleared");
                SendAll(RestoreModeRules.CommitCommand(mode));
                if (!IsDirect) yield return ClearGameObjects(true);
                yield return WaitForBarrier(30f);
                if (failure != null) { FailAfterCommit(failure); yield break; }
                if (!RosterUnchanged()) { FailAfterCommit("The party changed during scene preparation."); yield break; }

                if (IsDirect) yield return DirectApplyRoutine();
                else yield return RebuildSceneRoutine();
                // Even after a timeout, finish the official scene enumerator so
                // its loading flag is released and network messages can resume.
                if (failure != null) yield break;
                float started = Time.unscaledTime;
                while (!restoreFinished || !RoomReady())
                {
                    if (failure != null) { FailAfterCommit(failure); yield break; }
                    if (!RosterUnchanged() || Time.unscaledTime - started > 120f)
                    {
                        FailAfterCommit(Text("场景恢复未完成，已保留连接和安全备份。", "Scene recovery did not finish; connections and safety backups were retained."));
                        yield break;
                    }
                    yield return null;
                }
                VerifyRestoredParty();
                barrier.BeginPhase("verified");
                SendAll("verify");
                yield return WaitForBarrier(30f);
                if (failure != null) { FailAfterCommit(failure); yield break; }
                releasing = true;
                SendAll("complete");
                network.SetLoadingStatus(false, players);
                RestoreStartSettings();
                barrier = null;
                committed = false;
                owner.CompleteHotLoad(owner._hotLoadOperationId, owner._pendingHotLoadSlotName);
                owner.SetStatus(delegate { return IsDirect
                    ? Text("直接局内重载完成，原游戏管理器与连接已保留。", "Direct restore complete; game managers and connections were retained.")
                    : Text("热加载完成，全员仍在原联机连接中。", "Restore complete; the party remained connected."); });
            }

            private IEnumerator DirectApplyRoutine()
            {
                // Legacy live-world path: retain game managers and let the game's
                // persistence routine replace actors and reload the target room.
                // Never destroy the game package or start a fresh PlayGame here.
                DewPersistence.GameData data = pendingContinue;
                awaitingDirectRoom = true;
                directActors.Clear();
                directRoomSettings = null;
                DewPersistence.ApplyGameData(data, delegate { OnApplyFinished(data); }, null);
                yield return null;
            }

            private IEnumerator RebuildSceneRoutine()
            {
                DewNetworkManager.startSettings.continueData = pendingContinue;
                DewNetworkManager.startSettings.lobbyType = pendingContinue.lobbyType;
                yield return DewNetworkManager.softInstance.LoadSceneAsync("PlayGame", players, delegate
                {
                    DewNetworkManager.startSettings.continueData = pendingContinue;
                    DewNetworkManager.startSettings.lobbyType = pendingContinue.lobbyType;
                });
            }

            private static IEnumerator ClearGameObjects(bool server)
            {
                // Never call CleanupActorsBeforeShutdown or destroy NetworkLogicPackage:
                // the persistent player objects and transport belong to that package.
                ActorManager manager = ActorManager.softInstance;
                if (server && manager != null)
                {
                    foreach (Actor actor in new List<Actor>(manager.allActors))
                        if (actor != null && actor.isActive) actor.Destroy();
                    foreach (DewPlayer player in DewPlayer.allHumanPlayers)
                    {
                        player.hero = null;
                        player.controllingEntity = null;
                    }
                }
                yield return null;
                GameLogicPackage package = GameLogicPackage.softInstance;
                if (package != null)
                {
                    if (server)
                    {
                        foreach (NetworkIdentity identity in package.GetComponentsInChildren<NetworkIdentity>(true))
                            if (identity != null && identity.netId != 0) NetworkServer.Destroy(identity.gameObject);
                    }
                    UnityEngine.Object.Destroy(package.gameObject);
                }
                yield return null;
            }

            private bool RoomReady()
            {
                ZoneManager zone = ZoneManager.softInstance;
                if (GameLogicPackage.softInstance == null || !RestoreModeRules.PackageMatches(mode, oldPackage, GameLogicPackage.softInstance) ||
                    GameManager.softInstance == null || zone == null || zone.currentRoom == null ||
                    zone.isInRoomTransition || NetworkClient.isLoadingScene || NetworkServer.isLoadingScene) return false;
                if (zone.currentRoom == oldRoom) return false;
                if (NetworkServer.active && (zone.lastLoadNodeSettings == null || !zone.lastLoadNodeSettings.isLoadingFromSave)) return false;
                if (zone.currentNodeIndex != expectedNode || DewPlayer.gamePlayers.Count != playerIdentities.Count) return false;
                foreach (DewPlayer player in DewPlayer.gamePlayers)
                {
                    uint originalId;
                    if (player == null || player.hero == null || !player.hero.isActive ||
                        !playerIdentities.TryGetValue(player.guid, out originalId) || originalId != player.netId) return false;
                }
                return true;
            }

            private void VerifyRestoredParty()
            {
                DewPersistence.GameData actual = new DewPersistence.GameData();
                foreach (DewPlayer player in DewPlayer.gamePlayers)
                    actual.players.Add(DewPersistence.SerializePlayerData(player));
                SnapshotContract.VerifyRestoredPlayers(JObject.Parse(DewPersistence.ToJson(pendingContinue, null)),
                    JObject.Parse(DewPersistence.ToJson(actual, null)));
                if (failure != null) throw new InvalidOperationException(failure);
            }

            internal void ObservePersistenceError(string condition, string stackTrace, LogType type)
            {
                if (!committed || failureReported || failure != null || (type != LogType.Exception && type != LogType.Error)) return;
                // Official persistence catches many exceptions and still calls its
                // completion callback. Never equate that callback with success.
                string trace = stackTrace ?? "";
                if (trace.IndexOf("DewPersistence", StringComparison.Ordinal) >= 0 ||
                    (trace.IndexOf("ZoneManager", StringComparison.Ordinal) >= 0 && trace.IndexOf("LoadNode", StringComparison.Ordinal) >= 0))
                    failure = Text("游戏恢复数据时报告异常：", "The game reported a persistence error: ") + condition;
            }

            internal void OnApplyFinished(DewPersistence.GameData data)
            {
                if (committed && ReferenceEquals(data, pendingContinue))
                {
                    restoreFinished = true;
                    awaitingDirectRoom = false;
                    directActors.Clear();
                    directRoomSettings = null;
                }
            }

            internal void CaptureDirectActors(LoadNodeSettings settings)
            {
                if (!IsDirect || !committed || failure != null || !awaitingDirectRoom || settings == null ||
                    !settings.isLoadingFromSave || settings.to != expectedNode || ActorManager.softInstance == null) return;
                awaitingDirectRoom = false;
                directRoomSettings = settings;
                foreach (Actor actor in ActorManager.softInstance.allActors)
                    if (actor != null && actor.isActive && !(actor is ServerActor)) directActors.Add(actor);
            }

            internal bool IsProtectedDirectActor(Actor actor)
            {
                ZoneManager zone = ZoneManager.softInstance;
                return IsDirect && committed && failure == null && !restoreFinished && zone != null && zone.isInRoomTransition &&
                    directRoomSettings != null && ReferenceEquals(zone.lastLoadNodeSettings, directRoomSettings) && directActors.Contains(actor);
            }

            private void SendAll(string command)
            {
                foreach (NetworkConnectionToClient peer in peers)
                {
                    if (peer == null || ChatManager.softInstance == null) continue;
                    ChatManager.softInstance.SendChatMessage(peer, new ChatManager.Message
                    {
                        type = ChatManager.MessageType.AdvText,
                        content = Text("房主正在检查存档热加载支持，请全员启用 Dreamtrace ", "The host is checking connected restore support. Everyone needs Dreamtrace ") + RestoreBarrier.Version + ".",
                        itemLevel = expectedNode,
                        args = new[] { Marker, RestoreBarrier.Version, barrier.Token, command }
                    });
                }
            }

            private void Reply(string phase)
            {
                if (ChatManager.softInstance != null && NetworkClient.isConnected)
                    ChatManager.softInstance.CmdSendChatMessage(ReplyPrefix + RestoreBarrier.Version + "|" + clientToken + "|" + phase, null);
            }

            internal bool ReceiveReply(string content, NetworkConnectionToClient sender)
            {
                if (content == null || !content.StartsWith(ReplyPrefix, StringComparison.Ordinal)) return false;
                string[] fields = content.Split('|');
                if (fields.Length != 4 || barrier == null || sender == null || !barrier.HasConnection(sender.connectionId) || fields[2] != barrier.Token) return true;
                if (fields[1] != RestoreBarrier.Version) failure = Text("队友的存档管理器版本不一致。", "A teammate has a different Save Manager version.");
                else if (fields[3] == "busy" || fields[3] == "failed") failure = Text("队友未能准备好恢复。", "A teammate could not prepare for recovery.");
                else barrier.Acknowledge(fields[2], fields[1], sender.connectionId, fields[3]);
                return true;
            }

            internal bool ReceiveHostMessage(ChatManager.Message message)
            {
                if (message.type != ChatManager.MessageType.AdvText || message.args == null || message.args.Length != 4 || message.args[0] != Marker) return false;
                if (NetworkServer.active) return true;
                string token = message.args[2];
                Guid nonce;
                if (!Guid.TryParseExact(token, "N", out nonce)) return true;
                string command = message.args[3];
                RestoreMode requestedMode;
                if (RestoreModeRules.TryReadPrepare(command, out requestedMode))
                {
                    if (clientToken != null)
                    {
                        if (clientToken == token && mode == requestedMode && clientPhase == "prepared") Reply("prepared");
                        return true;
                    }
                    clientToken = token;
                    clientPhase = "prepared";
                    oldPackage = GameLogicPackage.softInstance;
                    mode = requestedMode;
                    oldRoom = ZoneManager.softInstance == null ? null : ZoneManager.softInstance.currentRoom;
                    if (owner._hotLoadInProgress || !CanRebuildGamePackage() || ZoneManager.softInstance.isInRoomTransition)
                    {
                        Reply("busy"); clientToken = null; return true;
                    }
                    playerIdentities.Clear();
                    foreach (DewPlayer player in DewPlayer.allHumanPlayers)
                    {
                        if (player == null || string.IsNullOrEmpty(player.guid) || playerIdentities.ContainsKey(player.guid))
                        {
                            Reply("busy"); clientToken = null; return true;
                        }
                        playerIdentities.Add(player.guid, player.netId);
                    }
                    owner._hotLoadInProgress = true;
                    owner.SetStatus(delegate { return Text("房主正在准备热加载，正在核对全员状态……", "The host is preparing recovery and checking the party…"); });
                    Reply("prepared");
                    owner.StartCoroutine(ClientPreparationTimeout(token));
                    return true;
                }
                if (token != clientToken) return true;
                if (command == RestoreModeRules.CommitCommand(mode) && clientPhase == "prepared")
                {
                    if (IsDirect)
                    {
                        // The host's normal actor/room replication handles direct
                        // recovery. A direct client must not tear down its managers.
                        clientPhase = "cleared";
                        Reply("cleared");
                    }
                    else
                    {
                        clientPhase = "clearing";
                        owner.StartCoroutine(GuardClientClear(token));
                    }
                }
                else if (command == "verify" && clientPhase == "cleared")
                {
                    expectedNode = message.itemLevel;
                    clientPhase = "verifying";
                    owner.StartCoroutine(ClientVerify(token));
                }
                else if (command == "complete" && clientPhase == "verified")
                {
                    FinishClient();
                    owner.SetStatus(delegate { return Text("全员热加载完成，联机连接已保留。", "Party recovery completed with connections retained."); });
                    if (owner._config.closeWindowAfterHotLoad) { owner._showWindow = false; owner.HideRuntimeUI(); }
                }
                else if (command == "cancel" && clientPhase == "prepared")
                {
                    FinishClient();
                    owner.SetStatus(delegate { return Text("房主已取消热加载，当前对局未重建。", "The host cancelled recovery; the current run was not rebuilt."); });
                }
                else if (command == "failed")
                {
                    clientPhase = "failed";
                    owner.SetStatus(delegate { return Text("恢复未完成，连接已保留；请与房主确认后再继续。", "Recovery did not finish. You remain connected; coordinate with the host before continuing."); });
                }
                return true;
            }

            private IEnumerator GuardClientClear(string token)
            {
                IEnumerator cleanup = ClearGameObjects(false);
                while (true)
                {
                    bool next = false;
                    object current = null;
                    Exception error = null;
                    try { next = cleanup.MoveNext(); if (next) current = cleanup.Current; }
                    catch (Exception ex) { error = ex; }
                    if (error != null)
                    {
                        Reply("failed");
                        owner.SetStatus(delegate { return Text("无法准备场景恢复：", "Could not prepare scene recovery: ") + error.Message; });
                        yield break;
                    }
                    if (!next) break;
                    yield return current;
                }
                if (clientToken != token) yield break;
                if (GameLogicPackage.softInstance != null) { Reply("failed"); yield break; }
                clientPhase = "cleared";
                Reply("cleared");
            }

            private IEnumerator ClientVerify(string token)
            {
                float started = Time.unscaledTime;
                while (clientToken == token && !RoomReady() && Time.unscaledTime - started < 25f) yield return null;
                if (clientToken != token) yield break;
                if (!RoomReady()) { Reply("failed"); yield break; }
                clientPhase = "verified";
                Reply("verified");
            }

            private IEnumerator ClientPreparationTimeout(string token)
            {
                yield return new WaitForSecondsRealtime(18f);
                if (clientToken == token && clientPhase == "prepared")
                {
                    FinishClient();
                    owner.SetStatus(delegate { return Text("准备热加载已超时，当前对局未重建。", "Recovery preparation timed out; the current run was not rebuilt."); });
                }
            }

            private void FinishClient()
            {
                awaitingDirectRoom = false;
                directActors.Clear();
                directRoomSettings = null;
                clientToken = null;
                clientPhase = null;
                owner._hotLoadInProgress = false;
                owner.CaptureStageBaseline();
                owner.ResetAutoSaveTimer();
                owner.StartCoroutine(owner.RepairStatusEffectIconsAfterHotLoad(owner._hotLoadOperationId));
            }

            private void RestoreStartSettings()
            {
                if (DewNetworkManager.startSettings != null && ReferenceEquals(DewNetworkManager.startSettings.continueData, pendingContinue))
                {
                    DewNetworkManager.startSettings.continueData = previousContinue;
                    DewNetworkManager.startSettings.lobbyType = previousLobbyType;
                }
            }

            private void CancelBeforeCommit(string reason)
            {
                if (barrier != null && peers != null) SendAll("cancel");
                barrier = null;
                committed = false;
                owner._hotLoadInProgress = false;
                owner.CaptureStageBaseline();
                owner.ResetAutoSaveTimer();
                owner.SetStatus(delegate { return Text("热加载未开始：", "Recovery was not started: ") + reason; });
            }

            private void FailAfterCommit(string reason)
            {
                if (failureReported) return;
                failureReported = true;
                failure = reason;
                awaitingDirectRoom = false;
                directActors.Clear();
                directRoomSettings = null;
                releasing = true;
                if (barrier != null) SendAll("failed");
                if (DewNetworkManager.softInstance != null) DewNetworkManager.softInstance.SetLoadingStatus(false, players);
                // Keep save writes blocked: a partially restored world must never
                // overwrite the verified Continue or its pre-load safety backup.
                owner.SetStatus(delegate { return Text("恢复未完成，已保留连接并暂停存档写入。安全备份可在返回标题页后恢复。原因：", "Recovery incomplete. Connections are retained and save writes are paused. Restore a safety backup from the title screen. Reason: ") + reason; });
            }

            internal void Tick()
            {
                if (committed && failure != null && !failureReported) FailAfterCommit(failure);
                if (committed && failure == null && Time.unscaledTime - commitStarted > 180f)
                    FailAfterCommit(Text("等待场景恢复超时。", "Scene recovery timed out."));
                if (IsBusy && !NetworkClient.active && !NetworkServer.active)
                {
                    barrier = null;
                    committed = false;
                    FinishClient();
                }
            }
        }

        [HarmonyPatch(typeof(ChatManager), "UserCode_SendChatMessage__NetworkConnection__Message")]
        private static class ConnectedRestoreClientMessagePatch
        {
            private static bool Prefix(ChatManager.Message __1)
            {
                return Instance == null || Instance._connectedLoad == null || !Instance._connectedLoad.ReceiveHostMessage(__1);
            }
        }

        [HarmonyPatch(typeof(ChatManager), "UserCode_CmdSendChatMessage__String__NetworkConnectionToClient")]
        private static class ConnectedRestoreServerReplyPatch
        {
            private static bool Prefix(string __0, NetworkConnectionToClient __1)
            {
                return Instance == null || Instance._connectedLoad == null || !Instance._connectedLoad.ReceiveReply(__0, __1);
            }
        }

        [HarmonyPatch(typeof(DewPersistence), "ApplyGameData")]
        private static class ConnectedRestoreApplyCompletionPatch
        {
            private static void Prefix(DewPersistence.GameData __0, ref Action __1)
            {
                if (Instance == null || Instance._connectedLoad == null || !Instance._connectedLoad.HoldLoading) return;
                Action original = __1;
                DewPersistence.GameData data = __0;
                __1 = delegate
                {
                    if (original != null) original();
                    if (Instance != null && Instance._connectedLoad != null) Instance._connectedLoad.OnApplyFinished(data);
                };
            }
        }

        [HarmonyPatch(typeof(DewNetworkManager), "SetLoadingStatus")]
        private static class ConnectedRestoreLoadingScreenPatch
        {
            private static bool Prefix(bool __0)
            {
                return __0 || Instance == null || Instance._connectedLoad == null || !Instance._connectedLoad.HoldLoading;
            }
        }

        [HarmonyPatch(typeof(GameManager), "SaveContinueData")]
        private static class ConnectedRestoreOfficialSaveGuard
        {
            private static bool Prefix()
            {
                return Instance == null || Instance._connectedLoad == null || !Instance._connectedLoad.IsBusy;
            }
        }

        [HarmonyPatch(typeof(GameManager), "SaveContinueDataMidRun")]
        private static class ConnectedRestoreOfficialMidRunSaveGuard
        {
            private static bool Prefix()
            {
                return Instance == null || Instance._connectedLoad == null || !Instance._connectedLoad.IsBusy;
            }
        }
    }
}
