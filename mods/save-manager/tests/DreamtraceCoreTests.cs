using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using ShapeOfDreamsSaveManager.Core;

namespace ShapeOfDreamsSaveManager.Tests
{
    internal static class DreamtraceCoreTests
    {
        private static int _passed;
        private static readonly List<string> _failures = new List<string>();
        private static string _fixturePath = "";

        private static int Main(string[] args)
        {
            if (args != null && args.Length > 0 && !string.IsNullOrEmpty(args[0]))
            {
                _fixturePath = args[0];
            }

            Run("I18n_EmbeddedParityAndValues", TestI18nParityAndValues);
            Run("I18n_TagKindFormatAndDynamicSwitch", TestI18nFormattingAndSwitch);
            Run("ArchiveCodec_GZipRoundTripAndRealFixture", TestArchiveCodecRoundTripAndFixture);
            Run("ArchiveCodec_Sha256VerifyAndTamperReject", TestArchiveCodecIntegrity);
            Run("ArchiveCodec_AtomicWriteAndSafeFileName", TestArchiveCodecAtomicAndTraversal);
            Run("BackgroundWriteQueue_FifoOrderAndIsolation", TestBackgroundWriteQueue);
            Run("ArchiveStore_PersistenceAndAsyncEnqueue", TestArchiveStorePersistence);
            Run("ArchiveStore_AutoSaveRotationPerRun", TestArchiveStoreAutoSaveRotation);
            Run("ArchiveStore_BackupLimitAndGuards", TestArchiveStoreBackupsAndGuards);
            Run("ArchiveStore_RenameProtectClearExportImportRebuild", TestArchiveStoreOperations);
            Run("SnapshotValidator_StageEntryAndMidRun", TestSnapshotValidatorStageAndMidRun);
            Run("SnapshotValidator_StageEntryRevisitAndMidRunReject", TestSnapshotValidatorStageEntryRevisitAndMidRunReject);
            Run("SnapshotValidator_RosterAndVerifyPlayers", TestSnapshotValidatorRosterAndVerify);
            Run("LobbyRejoinTracker_AllReadyAndWaiting", TestLobbyRejoinReadyAndWaiting);
            Run("LobbyRejoinTracker_TimeoutsAndEdgeCases", TestLobbyRejoinTimeoutsAndEdgeCases);
            Run("WipeVoteSession_ThresholdsAndClamping", TestWipeThresholdsAndClamping);
            Run("WipeVoteSession_EarlyPassFailAndIdempotence", TestWipeEarlyPassFailAndIdempotence);
            Run("WipeVoteSession_AdvanceTimeoutAndAutoRollback", TestWipeAdvanceTimeoutAndAutoRollback);
            Run("WipeVoteSession_ChatVoteParser", TestWipeChatVoteParser);
            Run("WipeVoteSession_SelectTargetSlot", TestWipeSelectTargetSlot);
            Run("ManagerConfig_WipeDefaultsNormalizeCloneAndCompat", TestManagerConfigWipeSettings);
            Run("ManagerConfig_PassiveDefaultAndV21Migration", TestManagerConfigPassiveDefaultAndV21Migration);

            Console.WriteLine("Passed: " + _passed + ", Failed: " + _failures.Count);
            if (_failures.Count > 0)
            {
                for (int i = 0; i < _failures.Count; i++)
                {
                    Console.WriteLine("FAIL: " + _failures[i]);
                }
                return 1;
            }
            return 0;
        }

        private static void Run(string name, Action body)
        {
            try
            {
                body();
                _passed++;
                Console.WriteLine("PASS: " + name);
            }
            catch (Exception ex)
            {
                _failures.Add(name + " -> " + ex.Message);
            }
        }

        private static void AssertTrue(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        private static void AssertEqual(object expected, object actual, string message)
        {
            if (!object.Equals(expected, actual))
            {
                throw new Exception(message + " (expected: " + (expected ?? "<null>") + ", actual: " + (actual ?? "<null>") + ")");
            }
        }

        private static void AssertThrows(Action action, string message)
        {
            bool threw = false;
            try { action(); }
            catch { threw = true; }
            if (!threw) throw new Exception(message);
        }

        private static string CreateTempDir(string tag)
        {
            string dir = Path.Combine(Path.GetTempPath(), "dreamtrace_tests_" + tag + "_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        private static void CleanupDir(string dir)
        {
            try
            {
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) Directory.Delete(dir, true);
            }
            catch { }
        }

        private static ArchiveEnvelope MakeEnvelope(string runId, string name, SaveReason reason, SlotKind kind, string createdUtc, bool isProtected)
        {
            SlotRecord rec = new SlotRecord();
            rec.Name = name;
            rec.RunId = runId;
            rec.Reason = reason;
            rec.Kind = kind;
            rec.Tag = reason == SaveReason.Stage ? "Auto" : (reason == SaveReason.Quick ? "Quick" : "Manual");
            rec.CreatedUtc = createdUtc;
            rec.IsProtected = isProtected;
            rec.ProfileGuid = "prof-1";
            rec.ZoneIndex = 0;
            rec.NodeIndex = 1;
            rec.ZoneName = "Zone_Forest";
            rec.DifficultyName = "Diff_Normal";
            rec.HasCurrentRoomData = (kind == SlotKind.MidRun);

            ArchiveEnvelope env = new ArchiveEnvelope();
            env.Record = rec;
            env.ContinueDataJson = "{\"runId\":\"" + runId + "\",\"name\":\"" + name + "\"}";
            env.RunAchievementsJson = "[{\"runId\":\"" + runId + "\",\"id\":\"ach_1\"}]";
            env.ContinueEpoch = 10;
            env.ContinueStampUnix = 1700000000;
            return env;
        }

        private static void TestI18nParityAndValues()
        {
            Dictionary<string, string> zh = I18n.GetTableCopy("zh-CN");
            Dictionary<string, string> en = I18n.GetTableCopy("en-US");
            AssertTrue(zh.Count > 50, "zh-CN table should contain embedded keys.");
            AssertTrue(en.Count > 50, "en-US table should contain embedded keys.");

            List<string> missingInEn = new List<string>();
            List<string> missingInZh = new List<string>();
            foreach (KeyValuePair<string, string> pair in zh)
            {
                AssertTrue(!string.IsNullOrWhiteSpace(pair.Value), "zh-CN empty value for key: " + pair.Key);
                if (!en.ContainsKey(pair.Key)) missingInEn.Add(pair.Key);
            }
            foreach (KeyValuePair<string, string> pair in en)
            {
                AssertTrue(!string.IsNullOrWhiteSpace(pair.Value), "en-US empty value for key: " + pair.Key);
                if (!zh.ContainsKey(pair.Key)) missingInZh.Add(pair.Key);
            }

            AssertTrue(missingInEn.Count == 0, "Missing in en-US: " + string.Join(", ", missingInEn.ToArray()));
            AssertTrue(missingInZh.Count == 0, "Missing in zh-CN: " + string.Join(", ", missingInZh.ToArray()));
        }

        private static void TestI18nFormattingAndSwitch()
        {
            string currentLang = "zh-CN";
            I18n.LanguageProvider = delegate { return currentLang; };
            try
            {
                LocalizedText localized = I18n.FromKey("ui.title");
                string zhVal = localized.Value;
                currentLang = "en-US";
                string enVal = localized.Value;
                AssertTrue(!string.IsNullOrEmpty(zhVal) && !string.IsNullOrEmpty(enVal), "LocalizedText values should not be empty.");
                AssertTrue(!string.Equals(zhVal, enVal, StringComparison.Ordinal), "LocalizedText should switch across zh-CN and en-US.");

                AssertEqual("MyCustomTag", I18n.TagDisplay("MyCustomTag"), "Custom tag should render verbatim.");
                AssertEqual(I18n.T("tag.coop"), I18n.TagDisplay("co-op"), "co-op tag should map to tag.coop.");
                AssertEqual(I18n.T("tag.manual"), I18n.TagDisplay("Manual"), "Built-in tag should localize.");

                AssertEqual(I18n.T("ui.kind.stageentry"), I18n.KindDisplay(SlotKind.StageEntry), "KindDisplay StageEntry mismatch.");
                AssertEqual(I18n.T("ui.kind.backup"), I18n.KindDisplay(SlotKind.Backup), "KindDisplay Backup mismatch.");
                AssertEqual("01:02:03", I18n.FormatDuration(3723), "FormatDuration mismatch.");
                AssertEqual("02:05", I18n.FormatCountdown(125.2f), "FormatCountdown mismatch.");

                currentLang = "zh-CN";
                AssertTrue(I18n.FormatDate("2026-05-01T12:30:45Z").Contains("2026-05-01"), "zh-CN date should use yyyy-MM-dd format.");

                currentLang = "en-US";
                AssertTrue(I18n.FormatDate("2026-05-01T12:30:45Z").Contains("2026"), "en-US date should contain year.");
            }
            finally
            {
                I18n.LanguageProvider = null;
            }
        }

        private static void TestArchiveCodecRoundTripAndFixture()
        {
            string sample = "{\"hello\":\"世界\",\"arr\":[1,2,3],\"repeat\":\"" + new string('A', 2000) + "\"}";
            byte[] gz = ArchiveCodec.CompressUtf8(sample);
            AssertEqual(sample, ArchiveCodec.DecompressUtf8(gz), "GZip UTF-8 round-trip failed.");

            if (!string.IsNullOrEmpty(_fixturePath) && File.Exists(_fixturePath))
            {
                byte[] raw = File.ReadAllBytes(_fixturePath);
                byte[] compressed = ArchiveCodec.CompressBytes(raw);
                double ratio = raw.Length / (double)Math.Max(1, compressed.Length);
                Console.WriteLine("  Fixture compression: " + raw.Length + " -> " + compressed.Length + " bytes (" + ratio.ToString("0.0") + "x)");
                AssertTrue(ratio > 8.0, "Real fixture compression ratio should exceed 8x, got " + ratio.ToString("0.0"));
            }
        }

        private static void TestArchiveCodecIntegrity()
        {
            string dir = CreateTempDir("codec");
            try
            {
                string path = Path.Combine(dir, "sample.dtz");
                ArchiveEnvelope env = MakeEnvelope("run-1", "Boss", SaveReason.Manual, SlotKind.MidRun, "2026-01-01T00:00:00Z", false);
                string sha;
                long rawBytes;
                long gzBytes;
                ArchiveCodec.WriteArchive(path, env, out sha, out rawBytes, out gzBytes);

                AssertTrue(!string.IsNullOrEmpty(sha) && sha.Length == 64, "SHA-256 hex length should be 64.");
                AssertTrue(rawBytes > 0 && gzBytes > 0, "Byte counts must be positive.");

                ArchiveEnvelope loaded = ArchiveCodec.ReadArchive(path, sha);
                AssertEqual(env.ContinueDataJson, loaded.ContinueDataJson, "Archive ContinueDataJson round-trip failed.");
                AssertEqual(sha, loaded.Record.PayloadSha256, "Loaded SHA-256 should match.");

                byte[] bytes = File.ReadAllBytes(path);
                bytes[bytes.Length - 1] = (byte)(bytes[bytes.Length - 1] ^ 0xFF);
                File.WriteAllBytes(path, bytes);
                AssertThrows(delegate { ArchiveCodec.ReadArchive(path, sha); }, "Tampered archive should be rejected.");
            }
            finally
            {
                CleanupDir(dir);
            }
        }

        private static void TestArchiveCodecAtomicAndTraversal()
        {
            string dir = CreateTempDir("atomic");
            try
            {
                string path = Path.Combine(dir, "state.json");
                ArchiveCodec.WriteAtomicText(path, "first");
                AssertEqual("first", File.ReadAllText(path, Encoding.UTF8), "Initial atomic write failed.");

                ArchiveCodec.WriteAtomicText(path, "second-overwrite");
                AssertEqual("second-overwrite", File.ReadAllText(path, Encoding.UTF8), "Atomic overwrite failed.");

                AssertEqual(0, Directory.GetFiles(dir, "*.tmp").Length, "Atomic write left temporary files behind.");

                ArchiveCodec.ValidateSafeFileName("sav_20260101_000000_000.dtz");
                AssertThrows(delegate { ArchiveCodec.ValidateSafeFileName("../evil.dtz"); }, "Should reject parent traversal.");
                AssertThrows(delegate { ArchiveCodec.ValidateSafeFileName("sub/evil.dtz"); }, "Should reject forward slash.");
                AssertThrows(delegate { ArchiveCodec.ValidateSafeFileName("sub\\evil.dtz"); }, "Should reject backslash.");
                AssertThrows(delegate { ArchiveCodec.ValidateSafeFileName("C:evil.dtz"); }, "Should reject colon.");
                AssertThrows(delegate { ArchiveCodec.ValidateSafeFileName(""); }, "Should reject empty filename.");
            }
            finally
            {
                CleanupDir(dir);
            }
        }

        private static void TestBackgroundWriteQueue()
        {
            List<int> order = new List<int>();
            List<string> errors = new List<string>();
            object gate = new object();

            using (BackgroundWriteQueue queue = new BackgroundWriteQueue("TestQueue"))
            {
                for (int i = 0; i < 50; i++)
                {
                    int captured = i;
                    queue.Enqueue(
                        delegate
                        {
                            if (captured == 17) throw new InvalidOperationException("boom-17");
                            lock (gate) { order.Add(captured); }
                        },
                        delegate(Exception ex)
                        {
                            lock (gate) { errors.Add(ex.Message); }
                        });
                }
                AssertTrue(queue.Flush(5000), "Flush timed out.");
                AssertEqual(0, queue.PendingCount, "PendingCount should be 0 after Flush.");
            }

            AssertEqual(49, order.Count, "Expected 49 completed jobs after 1 failing job.");
            AssertEqual(1, errors.Count, "Expected exactly 1 error callback.");
            AssertEqual("boom-17", errors[0], "Unexpected error message.");
            for (int i = 0; i < order.Count; i++)
            {
                int expected = i < 17 ? i : i + 1;
                AssertEqual(expected, order[i], "FIFO order violated at index " + i);
            }
        }

        private static void TestArchiveStorePersistence()
        {
            string dir = CreateTempDir("store_persist");
            try
            {
                string savedId;
                using (ArchiveStore store = new ArchiveStore(null))
                {
                    store.BindDirectory(dir);
                    ArchiveEnvelope env = MakeEnvelope("run-alpha", "Manual 1", SaveReason.Manual, SlotKind.MidRun, "2026-01-01T10:00:00Z", false);
                    SlotRecord completed = null;
                    Exception failed = null;
                    store.EnqueueArchive(env, delegate(SlotRecord r) { completed = r; }, delegate(Exception ex) { failed = ex; });
                    AssertTrue(store.FlushPending(5000), "EnqueueArchive flush timed out.");
                    AssertTrue(failed == null, "EnqueueArchive failed: " + (failed == null ? "" : failed.Message));
                    AssertTrue(completed != null, "Completed callback should receive SlotRecord.");
                    savedId = completed.Id;
                }

                string indexPath = Path.Combine(dir, ArchiveStore.RootFolderName, "index.json");
                AssertTrue(File.Exists(indexPath), "index.json must exist after write.");

                using (ArchiveStore reopened = new ArchiveStore(null))
                {
                    reopened.BindDirectory(dir);
                    AssertEqual(1, reopened.SlotCount, "Reopened store should load saved slot from index.json.");
                    SlotRecord loaded = reopened.FindSlot(savedId);
                    AssertTrue(loaded != null, "Should find saved slot by ID.");
                    AssertTrue(reopened.ReadArchive(loaded).ContinueDataJson.Contains("run-alpha"), "Reloaded archive content mismatch.");
                }
            }
            finally
            {
                CleanupDir(dir);
            }
        }

        private static void TestArchiveStoreAutoSaveRotation()
        {
            string dir = CreateTempDir("store_rotate");
            try
            {
                using (ArchiveStore store = new ArchiveStore(null))
                {
                    store.BindDirectory(dir);
                    ManagerConfig cfg = store.ConfigSnapshot;
                    cfg.AutoSaveLimitPerRun = 2;
                    store.SaveConfig(cfg);

                    store.EnqueueArchive(MakeEnvelope("run-A", "A-Prot", SaveReason.Stage, SlotKind.StageEntry, "2026-01-01T00:00:01Z", true), null, null);
                    store.EnqueueArchive(MakeEnvelope("run-A", "A-Man", SaveReason.Manual, SlotKind.MidRun, "2026-01-01T00:00:02Z", false), null, null);
                    store.EnqueueArchive(MakeEnvelope("run-B", "B-Auto", SaveReason.Stage, SlotKind.StageEntry, "2026-01-01T00:00:03Z", false), null, null);
                    store.EnqueueArchive(MakeEnvelope("run-A", "A-Auto-1", SaveReason.Stage, SlotKind.StageEntry, "2026-01-01T00:00:10Z", false), null, null);
                    store.EnqueueArchive(MakeEnvelope("run-A", "A-Auto-2", SaveReason.Timer, SlotKind.MidRun, "2026-01-01T00:00:11Z", false), null, null);
                    store.EnqueueArchive(MakeEnvelope("run-A", "A-Auto-3", SaveReason.Stage, SlotKind.StageEntry, "2026-01-01T00:00:12Z", false), null, null);
                    store.EnqueueArchive(MakeEnvelope("run-A", "A-Auto-4", SaveReason.Timer, SlotKind.MidRun, "2026-01-01T00:00:13Z", false), null, null);
                    AssertTrue(store.FlushPending(5000), "Rotation flush timed out.");

                    List<SlotRecord> slots = store.GetSlotsSnapshot();
                    HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
                    for (int i = 0; i < slots.Count; i++) names.Add(slots[i].Name);

                    AssertTrue(names.Contains("A-Prot"), "Protected auto-save must survive.");
                    AssertTrue(names.Contains("A-Man"), "Manual save must survive.");
                    AssertTrue(names.Contains("B-Auto"), "Other run's auto-save must survive.");
                    AssertTrue(names.Contains("A-Auto-3") && names.Contains("A-Auto-4"), "Newest 2 unprotected auto-saves must survive.");
                    AssertTrue(!names.Contains("A-Auto-1") && !names.Contains("A-Auto-2"), "Older unprotected auto-saves must be pruned.");
                    AssertEqual(5, slots.Count, "Unexpected total slot count after rotation.");
                }
            }
            finally
            {
                CleanupDir(dir);
            }
        }

        private static void TestArchiveStoreBackupsAndGuards()
        {
            string dir = CreateTempDir("store_bak");
            try
            {
                using (ArchiveStore store = new ArchiveStore(null))
                {
                    store.BindDirectory(dir);
                    ManagerConfig cfg = store.ConfigSnapshot;
                    cfg.BackupLimit = 2;
                    store.SaveConfig(cfg);

                    SlotRecord b1 = store.SaveBackupSync(MakeEnvelope("run-1", "Bak1", SaveReason.PreRestoreBackup, SlotKind.Backup, "2026-01-01T00:00:01Z", false));
                    SlotRecord b2 = store.SaveBackupSync(MakeEnvelope("run-1", "Bak2", SaveReason.PreRestoreBackup, SlotKind.Backup, "2026-01-01T00:00:02Z", false));
                    SlotRecord b3 = store.SaveBackupSync(MakeEnvelope("run-1", "Bak3", SaveReason.PreRestoreBackup, SlotKind.Backup, "2026-01-01T00:00:03Z", false));

                    AssertEqual(2, store.BackupCount, "Backup count should be capped at 2.");
                    AssertEqual(b3.Id, store.LastRestoreBackupId, "LastRestoreBackupId should point to latest backup.");
                    AssertTrue(store.FindSlot(b1.Id) == null, "Oldest backup should be pruned.");
                    AssertTrue(store.FindSlot(b2.Id) != null && store.FindSlot(b3.Id) != null, "Newest backups should remain.");

                    AssertThrows(delegate { store.DeleteSlot(b3.Id); }, "Backup cannot be deleted directly.");
                    AssertThrows(delegate { store.ToggleProtection(b3.Id); }, "Backup protection cannot be toggled.");

                    SlotRecord manual = store.StoreImportedSync(MakeEnvelope("run-1", "Man", SaveReason.Manual, SlotKind.MidRun, "2026-01-01T00:00:04Z", true), null);
                    AssertThrows(delegate { store.DeleteSlot(manual.Id); }, "Protected slot cannot be deleted directly.");
                }
            }
            finally
            {
                CleanupDir(dir);
            }
        }

        private static void TestArchiveStoreOperations()
        {
            string dir = CreateTempDir("store_ops");
            try
            {
                using (ArchiveStore store = new ArchiveStore(null))
                {
                    store.BindDirectory(dir);
                    SlotRecord manual = store.StoreImportedSync(MakeEnvelope("run-x", "Original", SaveReason.Manual, SlotKind.MidRun, "2026-01-01T00:00:01Z", false), null);
                    store.StoreImportedSync(MakeEnvelope("run-x", "AutoUnprot", SaveReason.Stage, SlotKind.StageEntry, "2026-01-01T00:00:02Z", false), null);
                    store.StoreImportedSync(MakeEnvelope("run-x", "AutoProt", SaveReason.Stage, SlotKind.StageEntry, "2026-01-01T00:00:03Z", true), null);

                    SlotRecord renamed = store.RenameSlot(manual.Id, "Renamed Boss", "Boss");
                    AssertEqual("Renamed Boss", renamed.Name, "RenameSlot name mismatch.");
                    AssertEqual("Boss", renamed.Tag, "RenameSlot tag mismatch.");

                    SlotRecord protectedNow = store.ToggleProtection(manual.Id);
                    AssertTrue(protectedNow.IsProtected, "ToggleProtection should enable protection.");
                    AssertTrue(!store.ToggleProtection(manual.Id).IsProtected, "ToggleProtection should disable protection.");

                    string exported = store.ExportSlot(manual.Id, null);
                    AssertTrue(File.Exists(exported), "Exported .dtz file should exist.");

                    SlotRecord reimported = store.ImportArchiveFile(exported);
                    AssertTrue(reimported != null && reimported.Id != manual.Id, "Imported archive should get a fresh slot ID.");
                    AssertEqual("Renamed Boss", reimported.Name, "Imported archive should preserve name.");

                    AssertEqual(1, store.ClearAutoSaves("run-x"), "ClearAutoSaves should delete only unprotected auto-save.");

                    store.DeleteSlot(manual.Id);
                    AssertTrue(store.FindSlot(manual.Id) == null, "DeleteSlot should remove unprotected manual slot.");

                    string indexPath = Path.Combine(dir, ArchiveStore.RootFolderName, "index.json");
                    File.WriteAllText(indexPath, "{corrupt json");
                    store.RebuildIndexFromDisk();
                    SlotRecord rebuilt = store.FindSlot(reimported.Id);
                    AssertTrue(rebuilt != null, "RebuildIndexFromDisk should recover archive from disk.");
                    AssertEqual("Renamed Boss", rebuilt.Name, "Rebuilt index should preserve synced rename.");
                }
            }
            finally
            {
                CleanupDir(dir);
            }
        }

        private static SnapshotView MakeSnapshot(string runId, int zoneIndex, int nodeIndex, bool targetRoomPresent, bool targetRoomTokenValid)
        {
            SnapshotView view = new SnapshotView();
            view.RunId = runId;
            view.ZoneIndex = zoneIndex;
            view.NodeIndex = nodeIndex;
            view.HasLoadNodeSettings = true;
            view.AdvanceTurn = true;
            view.IsLoadingFromSave = false;
            view.HasZoneManager = true;
            view.HasPlayGameManager = true;
            view.VisitedRoomCount = nodeIndex + 1;
            view.TargetRoomPresent = targetRoomPresent;
            view.TargetRoomTokenValid = targetRoomTokenValid;

            PlayerSnapshotView p1 = new PlayerSnapshotView();
            p1.PlayerGuid = "p1";
            p1.HeroType = "Hero_Lacerta";
            p1.IsKnockedOut = false;
            p1.HasPlayerData = true;
            p1.HasHeroData = true;
            p1.HasSkills = true;
            p1.HasGems = true;
            p1.HasStatusEffects = true;
            p1.Currencies["DewPlayer::gold"] = "100";
            p1.Currencies["DewPlayer::dreamDust"] = "25";
            p1.ItemKeys.Add("St_Q_HandCannon");
            p1.ProgressValues["Hero::level"] = "4";
            view.Players.Add(p1);
            return view;
        }

        private static void TestSnapshotValidatorStageAndMidRun()
        {
            string[] expected = new[] { "p1" };

            SnapshotView stageOk = MakeSnapshot("run-1", 0, 2, false, true);
            SnapshotValidator.ValidateStageEntry(stageOk, expected, "run-1", 0, 2);

            SnapshotView badLoad = MakeSnapshot("run-1", 0, 2, false, true);
            badLoad.IsLoadingFromSave = true;
            AssertThrows(delegate { SnapshotValidator.ValidateStageEntry(badLoad, expected, "run-1", 0, 2); }, "Must reject IsLoadingFromSave=true.");

            SnapshotView badAdvance = MakeSnapshot("run-1", 0, 2, false, true);
            badAdvance.AdvanceTurn = false;
            AssertThrows(delegate { SnapshotValidator.ValidateStageEntry(badAdvance, expected, "run-1", 0, 2); }, "Must reject AdvanceTurn=false.");

            AssertThrows(delegate { SnapshotValidator.ValidateStageEntry(stageOk, expected, "run-2", 0, 2); }, "Must reject wrong RunId.");
            AssertThrows(delegate { SnapshotValidator.ValidateStageEntry(stageOk, expected, "run-1", 1, 2); }, "Must reject wrong ZoneIndex.");
            AssertThrows(delegate { SnapshotValidator.ValidateStageEntry(stageOk, expected, "run-1", 0, 1); }, "Must reject wrong NodeIndex.");

            SnapshotView badToken = MakeSnapshot("run-1", 0, 2, false, false);
            AssertThrows(delegate { SnapshotValidator.ValidateStageEntry(badToken, expected, "run-1", 0, 2); }, "Must reject invalid room token.");

            SnapshotView midOk = MakeSnapshot("run-1", 0, 2, true, true);
            SnapshotValidator.ValidateMidRun(midOk, expected);
            AssertThrows(delegate { SnapshotValidator.ValidateMidRun(stageOk, expected); }, "MidRun must reject missing target room.");
        }

        private static void TestSnapshotValidatorStageEntryRevisitAndMidRunReject()
        {
            string[] expected = new[] { "p1" };

            // Fresh high-index node entry (mirrors node 0 -> 12 with 19 visited slots and null target room).
            SnapshotView highNodeEntry = MakeSnapshot("run-stage3", 0, 12, false, true);
            highNodeEntry.VisitedRoomCount = 19;
            SnapshotValidator.ValidateStageEntry(highNodeEntry, expected, "run-stage3", 0, 12);

            // Revisit stage-advance entry (target room already populated with a JObject).
            SnapshotView revisitEntry = MakeSnapshot("run-stage3", 0, 12, true, true);
            revisitEntry.VisitedRoomCount = 19;
            SnapshotValidator.ValidateStageEntry(revisitEntry, expected, "run-stage3", 0, 12);

            // Out-of-bounds VisitedRoomCount must be rejected.
            SnapshotView oobRooms = MakeSnapshot("run-stage3", 0, 12, false, true);
            oobRooms.VisitedRoomCount = 12;
            AssertThrows(
                delegate { SnapshotValidator.ValidateStageEntry(oobRooms, expected, "run-stage3", 0, 12); },
                "Must reject VisitedRoomCount <= expectedNodeIndex.");

            // Native mid-run continue payload (isLoadingFromSave=true, advanceTurn=false) must NEVER pass StageEntry validation.
            SnapshotView midRunContinue = MakeSnapshot("run-stage3", 0, 12, true, true);
            midRunContinue.VisitedRoomCount = 19;
            midRunContinue.IsLoadingFromSave = true;
            midRunContinue.AdvanceTurn = false;
            AssertThrows(
                delegate { SnapshotValidator.ValidateStageEntry(midRunContinue, expected, "run-stage3", 0, 12); },
                "Settled-transition validator must reject native mid-run continue payloads.");

            // Verify ArchiveStore preserves StageEntry metadata and round-trips through disk.
            string dir = CreateTempDir("stage_entry_store");
            try
            {
                using (ArchiveStore store = new ArchiveStore(null))
                {
                    store.BindDirectory(dir);
                    ArchiveEnvelope env = MakeEnvelope("run-stage3", "Entry · Node 13", SaveReason.Stage, SlotKind.StageEntry, "2026-12-23T13:00:00Z", false);
                    env.Record.NodeIndex = 12;
                    env.Record.HasCurrentRoomData = false;
                    SlotRecord saved = null;
                    Exception err = null;
                    store.EnqueueArchive(env, delegate(SlotRecord r) { saved = r; }, delegate(Exception ex) { err = ex; });
                    AssertTrue(store.FlushPending(5000), "StageEntry archive flush timed out.");
                    AssertTrue(err == null && saved != null, "StageEntry archive enqueue failed.");
                    AssertEqual(SlotKind.StageEntry, saved.Kind, "Saved StageEntry Kind mismatch.");
                    AssertEqual(SaveReason.Stage, saved.Reason, "Saved StageEntry Reason mismatch.");
                    AssertEqual(12, saved.NodeIndex, "Saved StageEntry NodeIndex mismatch.");
                    AssertTrue(!saved.HasCurrentRoomData, "Fresh StageEntry HasCurrentRoomData should be false.");
                    AssertTrue(saved.IsAutoSave, "StageEntry must count as IsAutoSave.");
                }
            }
            finally
            {
                CleanupDir(dir);
            }
        }

        private static void TestSnapshotValidatorRosterAndVerify()
        {
            SnapshotValidator.ValidateRosterMatch(new[] { "p1", "p2" }, new[] { "p2", "p1" }, false);
            AssertThrows(delegate { SnapshotValidator.ValidateRosterMatch(new[] { "p1", "p2" }, new[] { "p1" }, false); }, "Exact roster must reject subset.");

            SnapshotValidator.ValidateRosterMatch(new[] { "p1", "p2" }, new[] { "p1" }, true);
            AssertThrows(delegate { SnapshotValidator.ValidateRosterMatch(new[] { "p1", "p2" }, new[] { "p1", "p3" }, true); }, "Partial roster must reject unknown player.");

            SnapshotView expected = MakeSnapshot("run-1", 0, 2, true, true);
            SnapshotView actual = MakeSnapshot("run-1", 0, 2, true, true);
            SnapshotValidator.VerifyRestoredPlayers(expected, actual, new[] { "p1" });

            SnapshotView diffGold = MakeSnapshot("run-1", 0, 2, true, true);
            diffGold.Players[0].Currencies["DewPlayer::gold"] = "999";
            AssertThrows(delegate { SnapshotValidator.VerifyRestoredPlayers(expected, diffGold, new[] { "p1" }); }, "Must reject changed gold.");

            SnapshotView diffItem = MakeSnapshot("run-1", 0, 2, true, true);
            diffItem.Players[0].ItemKeys.Add("Gem_Extra");
            AssertThrows(delegate { SnapshotValidator.VerifyRestoredPlayers(expected, diffItem, new[] { "p1" }); }, "Must reject changed inventory.");

            SnapshotView diffLevel = MakeSnapshot("run-1", 0, 2, true, true);
            diffLevel.Players[0].ProgressValues["Hero::level"] = "9";
            AssertThrows(delegate { SnapshotValidator.VerifyRestoredPlayers(expected, diffLevel, new[] { "p1" }); }, "Must reject changed level.");

            SnapshotView diffKo = MakeSnapshot("run-1", 0, 2, true, true);
            diffKo.Players[0].IsKnockedOut = true;
            AssertThrows(delegate { SnapshotValidator.VerifyRestoredPlayers(expected, diffKo, new[] { "p1" }); }, "Must reject changed knocked-out state.");
        }

        private static void TestLobbyRejoinReadyAndWaiting()
        {
            LobbyRejoinTracker tracker = new LobbyRejoinTracker(new[] { "p1", "p2", "p1", "" }, false, 25f, 100f);
            AssertEqual(2, tracker.ExpectedCount, "Expected GUIDs should be deduplicated and ignore empty entries.");

            RejoinStatus initial = tracker.Evaluate(new[] { "p1", "p1", "stranger" }, 105f);
            AssertEqual(RejoinDecision.Waiting, initial.Decision, "Should wait while p2 is missing before timeout.");
            AssertEqual(1, initial.ReadyCount, "Duplicate and unknown ready GUIDs must not inflate count.");
            AssertEqual(1, initial.MissingGuids.Count, "Should report exactly 1 missing GUID.");
            AssertEqual("p2", initial.MissingGuids[0], "Missing GUID mismatch.");

            RejoinStatus allReady = tracker.Evaluate(new[] { "p2", "p1" }, 110f);
            AssertEqual(RejoinDecision.AllReady, allReady.Decision, "Should report AllReady when all expected peers rejoin.");
            AssertEqual(2, allReady.ReadyCount, "ReadyCount mismatch.");
            AssertEqual(0, allReady.MissingGuids.Count, "MissingGuids should be empty when AllReady.");
        }

        private static void TestLobbyRejoinTimeoutsAndEdgeCases()
        {
            LobbyRejoinTracker strict = new LobbyRejoinTracker(new[] { "p1", "p2" }, false, 25f, 10f);
            RejoinStatus strictTimeout = strict.Evaluate(new[] { "p1" }, 35f);
            AssertEqual(RejoinDecision.TimedOutNeedsHostDecision, strictTimeout.Decision, "Strict mode should ask host on timeout.");

            LobbyRejoinTracker partial = new LobbyRejoinTracker(new[] { "p1", "p2" }, true, 25f, 10f);
            RejoinStatus partialTimeout = partial.Evaluate(new[] { "p1" }, 35f);
            AssertEqual(RejoinDecision.TimedOutPartialReady, partialTimeout.Decision, "Partial mode should auto-launch with ready subset on timeout.");

            RejoinStatus partialNone = partial.Evaluate(new string[0], 35f);
            AssertEqual(RejoinDecision.TimedOutNeedsHostDecision, partialNone.Decision, "Partial mode with 0 ready players must ask host.");

            LobbyRejoinTracker empty = new LobbyRejoinTracker(new string[0], false, 25f, 0f);
            AssertEqual(RejoinDecision.AllReady, empty.Evaluate(new string[0], 0f).Decision, "Empty expected roster should be AllReady immediately.");

            AssertEqual(SessionRecoveryState.Idle, (SessionRecoveryState)0, "SessionRecoveryState.Idle should be default 0.");
        }

        private static List<WipeVoteParticipant> MakeParticipants(params string[] guids)
        {
            List<WipeVoteParticipant> list = new List<WipeVoteParticipant>();
            for (int i = 0; i < guids.Length; i++)
            {
                WipeVoteParticipant p = new WipeVoteParticipant();
                p.Guid = guids[i];
                p.Name = "Player_" + guids[i];
                p.HeroType = "Hero_Lacerta";
                list.Add(p);
            }
            return list;
        }

        private static SlotRecord MakeSlot(
            string id,
            string runId,
            string profileGuid,
            SlotKind kind,
            bool isBackup,
            string createdUtc,
            int nodeIndex,
            bool hasCurrentRoomData)
        {
            SlotRecord s = new SlotRecord();
            s.Id = id;
            s.Name = "Slot_" + id;
            s.FileName = id + ".dtz";
            s.RunId = runId;
            s.ProfileGuid = profileGuid;
            s.Kind = kind;
            s.IsBackup = isBackup;
            s.CreatedUtc = createdUtc;
            s.NodeIndex = nodeIndex;
            s.HasCurrentRoomData = hasCurrentRoomData;
            return s;
        }

        private static void TestWipeThresholdsAndClamping()
        {
            // Any-1 (0%) always requires 1 vote regardless of party size.
            AssertEqual(1, WipeVoteSession.ComputeRequiredVotes(1, 0), "Any-1 for 1 player.");
            AssertEqual(1, WipeVoteSession.ComputeRequiredVotes(2, 0), "Any-1 for 2 players.");
            AssertEqual(1, WipeVoteSession.ComputeRequiredVotes(3, 0), "Any-1 for 3 players.");
            AssertEqual(1, WipeVoteSession.ComputeRequiredVotes(4, 0), "Any-1 for 4 players.");

            // 50% threshold
            AssertEqual(1, WipeVoteSession.ComputeRequiredVotes(1, 50), "50% for 1 player.");
            AssertEqual(1, WipeVoteSession.ComputeRequiredVotes(2, 50), "50% for 2 players.");
            AssertEqual(2, WipeVoteSession.ComputeRequiredVotes(3, 50), "50% for 3 players.");
            AssertEqual(2, WipeVoteSession.ComputeRequiredVotes(4, 50), "50% for 4 players.");

            // 67% threshold (Ceiling)
            AssertEqual(1, WipeVoteSession.ComputeRequiredVotes(1, 67), "67% for 1 player.");
            AssertEqual(2, WipeVoteSession.ComputeRequiredVotes(2, 67), "67% for 2 players.");
            AssertEqual(3, WipeVoteSession.ComputeRequiredVotes(3, 67), "67% for 3 players.");
            AssertEqual(3, WipeVoteSession.ComputeRequiredVotes(4, 67), "67% for 4 players.");

            // 100% threshold
            AssertEqual(1, WipeVoteSession.ComputeRequiredVotes(1, 100), "100% for 1 player.");
            AssertEqual(2, WipeVoteSession.ComputeRequiredVotes(2, 100), "100% for 2 players.");
            AssertEqual(3, WipeVoteSession.ComputeRequiredVotes(3, 100), "100% for 3 players.");
            AssertEqual(4, WipeVoteSession.ComputeRequiredVotes(4, 100), "100% for 4 players.");

            // Clamping & deduplication
            WipeVoteSession session = new WipeVoteSession();
            session.StartVote(MakeParticipants("p1", "p2", "p1", ""), 1, -20);
            AssertEqual(5f, session.TotalSeconds, "Countdown below min must clamp to 5.");
            AssertEqual(0, session.ThresholdPercent, "Negative threshold must clamp to 0.");
            AssertEqual(2, session.ParticipantCount, "Duplicate and empty GUIDs must be ignored.");
            AssertEqual(1, session.RequiredVotes, "Clamped 0% threshold requires 1 vote.");

            session.StartVote(MakeParticipants("p1", "p2", "p3"), 99, 150);
            AssertEqual(30f, session.TotalSeconds, "Countdown above max must clamp to 30.");
            AssertEqual(100, session.ThresholdPercent, "Threshold above 100 must clamp to 100.");
            AssertEqual(3, session.RequiredVotes, "100% threshold of 3 players requires 3 votes.");
        }

        private static void TestWipeEarlyPassFailAndIdempotence()
        {
            // 4 players, 50% (required = 2) -> early pass
            WipeVoteSession passSession = new WipeVoteSession();
            passSession.StartVote(MakeParticipants("p1", "p2", "p3", "p4"), 10, 50);
            AssertEqual(WipeSessionPhase.Voting, passSession.Phase, "Initial phase must be Voting.");
            AssertEqual(2, passSession.RequiredVotes, "Required votes for 4p @ 50% must be 2.");

            AssertTrue(!passSession.CastVote("unknown", WipeVoteChoice.Continue), "Unknown player must be rejected.");
            AssertTrue(!passSession.CastVote("p1", WipeVoteChoice.Pending), "Pending vote must be rejected.");
            AssertTrue(passSession.CastVote("p1", WipeVoteChoice.Continue), "First vote must change state.");
            AssertTrue(!passSession.CastVote("p1", WipeVoteChoice.Continue), "Duplicate identical vote must be idempotent.");
            AssertEqual(WipeSessionPhase.Voting, passSession.Phase, "1/2 must stay Voting.");
            AssertEqual(1, passSession.ContinueCount, "ContinueCount must be 1.");
            AssertEqual(3, passSession.PendingCount, "PendingCount must be 3.");

            AssertTrue(passSession.CastVote("p2", WipeVoteChoice.Continue), "Second continue vote must change state.");
            AssertEqual(WipeSessionPhase.Passing, passSession.Phase, "2/2 must immediately transition to Passing.");
            AssertTrue(!passSession.CastVote("p3", WipeVoteChoice.GiveUp), "Votes after Passing must be ignored.");

            // 4 players, 50% (required = 2) -> early fail when Continue + Pending < Required
            WipeVoteSession failSession = new WipeVoteSession();
            failSession.StartVote(MakeParticipants("p1", "p2", "p3", "p4"), 10, 50);
            AssertTrue(failSession.CastVote("p1", WipeVoteChoice.GiveUp), "p1 GiveUp.");
            AssertTrue(failSession.CastVote("p2", WipeVoteChoice.GiveUp), "p2 GiveUp.");
            AssertEqual(WipeSessionPhase.Voting, failSession.Phase, "0 continue + 2 pending >= 2 must stay Voting.");
            AssertTrue(failSession.CastVote("p3", WipeVoteChoice.GiveUp), "p3 GiveUp.");
            AssertEqual(WipeSessionPhase.Failed, failSession.Phase, "0 continue + 1 pending < 2 must immediately early-fail.");

            // Any-1 (0%): 3 players GiveUp leaves 1 pending -> stays Voting until last player votes Continue!
            WipeVoteSession anyOne = new WipeVoteSession();
            anyOne.StartVote(MakeParticipants("p1", "p2", "p3", "p4"), 10, 0);
            AssertTrue(anyOne.CastVote("p1", WipeVoteChoice.GiveUp), "p1 GiveUp.");
            AssertTrue(anyOne.CastVote("p2", WipeVoteChoice.GiveUp), "p2 GiveUp.");
            AssertTrue(anyOne.CastVote("p3", WipeVoteChoice.GiveUp), "p3 GiveUp.");
            AssertEqual(WipeSessionPhase.Voting, anyOne.Phase, "Any-1 with 1 pending must still allow that player to Continue.");
            AssertTrue(anyOne.CastVote("p4", WipeVoteChoice.Continue), "p4 Continue.");
            AssertEqual(WipeSessionPhase.Passing, anyOne.Phase, "Any-1 must pass immediately when 1 player votes Continue.");

            // Changing vote from GiveUp to Continue while still Voting
            WipeVoteSession flip = new WipeVoteSession();
            flip.StartVote(MakeParticipants("p1", "p2"), 10, 100);
            AssertTrue(flip.CastVote("p1", WipeVoteChoice.Continue), "p1 Continue.");
            AssertEqual(WipeSessionPhase.Voting, flip.Phase, "1/2 at 100% stays Voting.");
            AssertTrue(flip.CastVote("p1", WipeVoteChoice.GiveUp), "p1 switches to GiveUp.");
            AssertEqual(WipeSessionPhase.Failed, flip.Phase, "0 continue + 1 pending < 2 fails immediately.");
        }

        private static void TestWipeAdvanceTimeoutAndAutoRollback()
        {
            WipeVoteSession vote = new WipeVoteSession();
            vote.StartVote(MakeParticipants("p1", "p2"), 10, 100);
            AssertEqual(10, vote.LastWholeSecond, "Initial whole second should be 10.");

            AssertTrue(!vote.Advance(0.4f), "9.6s should not trigger whole-second tick.");
            AssertEqual(10, vote.DisplaySeconds, "9.6s displays as 10.");

            AssertTrue(vote.Advance(0.6f), "Reaching 9.0s should trigger whole-second tick.");
            AssertEqual(9, vote.LastWholeSecond, "Whole second should step to 9.");

            int tickCount = 0;
            for (int i = 0; i < 8; i++)
            {
                if (vote.Advance(1.0f)) tickCount++;
            }
            AssertEqual(8, tickCount, "Advancing 8 full seconds (8..1) should produce 8 ticks.");
            AssertEqual(1, vote.LastWholeSecond, "Remaining whole second should be 1.");
            AssertEqual(WipeSessionPhase.Voting, vote.Phase, "Should still be Voting at 1.0s.");

            AssertTrue(!vote.Advance(1.0f), "Final timeout step returns false (timeout transitions to Failed).");
            AssertEqual(WipeSessionPhase.Failed, vote.Phase, "Vote timeout must transition to Failed.");
            AssertEqual(0f, vote.RemainingSeconds, "RemainingSeconds must clamp to 0.");

            // AutoRollback with 3s delay
            WipeVoteSession auto3 = new WipeVoteSession();
            auto3.StartAutoRollback(MakeParticipants("p1"), 3);
            AssertEqual(WipeSessionPhase.AutoCountdown, auto3.Phase, "3s AutoRollback starts in AutoCountdown.");
            AssertTrue(auto3.Advance(1.0f), "3 -> 2 tick.");
            AssertEqual(2, auto3.LastWholeSecond, "Whole second 2.");
            AssertTrue(auto3.Advance(1.0f), "2 -> 1 tick.");
            AssertEqual(1, auto3.LastWholeSecond, "Whole second 1.");
            AssertTrue(!auto3.Advance(1.0f), "1 -> 0 passes.");
            AssertEqual(WipeSessionPhase.Passing, auto3.Phase, "AutoCountdown at 0 must transition to Passing.");

            // AutoRollback with 0s delay passes immediately
            WipeVoteSession auto0 = new WipeVoteSession();
            auto0.StartAutoRollback(MakeParticipants("p1"), 0);
            AssertEqual(WipeSessionPhase.Passing, auto0.Phase, "0s AutoRollback must transition to Passing immediately.");

            // Remote sync helper
            WipeVoteSession remote = new WipeVoteSession();
            remote.SyncFromRemote(WipeSessionPhase.Voting, 10f, 7.2f, 2, 50, MakeParticipants("p1", "p2", "p3"));
            AssertEqual(WipeSessionPhase.Voting, remote.Phase, "Remote sync phase.");
            AssertEqual(8, remote.LastWholeSecond, "Remote sync whole second ceiling.");
            AssertEqual(2, remote.RequiredVotes, "Remote sync required votes.");
            AssertEqual(3, remote.ParticipantCount, "Remote sync participant count.");
        }

        private static void TestWipeChatVoteParser()
        {
            string[] continueInputs = new string[]
            {
                "1", "r", "R", "y", "yes", "YES", "retry", "Continue",
                "\u91cd\u6765", "\u7ee7\u7eed", "\u518d\u6765", "\u590d\u6d3b", "+1",
                "<noparse>1</noparse>", "<noparse>retry!</noparse>", "  \u91cd\u6765\uff01  "
            };
            for (int i = 0; i < continueInputs.Length; i++)
            {
                WipeVoteChoice c;
                AssertTrue(
                    WipeVoteSession.TryParseChatVote(continueInputs[i], out c) && c == WipeVoteChoice.Continue,
                    "Expected Continue for chat input: '" + continueInputs[i] + "'");
            }

            string[] giveUpInputs = new string[]
            {
                "0", "n", "N", "no", "NO", "giveup", "QUIT",
                "\u653e\u5f03", "\u7b97\u4e86", "\u7ed3\u7b97",
                "<noparse>0</noparse>", "<noparse>\u653e\u5f03\uff01</noparse>", "  no.  "
            };
            for (int i = 0; i < giveUpInputs.Length; i++)
            {
                WipeVoteChoice c;
                AssertTrue(
                    WipeVoteSession.TryParseChatVote(giveUpInputs[i], out c) && c == WipeVoteChoice.GiveUp,
                    "Expected GiveUp for chat input: '" + giveUpInputs[i] + "'");
            }

            string[] ignoredInputs = new string[]
            {
                null, "", "   ", "wait 1 second", "let's retry later", "no problem",
                "yes please", "hello", "gg", "\u7ee7\u7eed\u6253\u5427", "123", "00", "don't giveup", "<noparse>gg</noparse>"
            };
            for (int i = 0; i < ignoredInputs.Length; i++)
            {
                WipeVoteChoice c;
                AssertTrue(
                    !WipeVoteSession.TryParseChatVote(ignoredInputs[i], out c),
                    "Normal chat must be ignored: '" + (ignoredInputs[i] ?? "<null>") + "'");
            }
        }

        private static void TestWipeSelectTargetSlot()
        {
            List<SlotRecord> slots = new List<SlotRecord>
            {
                // Ignored: backup, other run, other profile, invalid MidRun without room data
                MakeSlot("bak1", "run-1", "prof-A", SlotKind.Backup, true, "2026-12-24T12:00:00Z", 5, true),
                MakeSlot("other-run", "run-2", "prof-A", SlotKind.MidRun, false, "2026-12-24T12:00:00Z", 5, true),
                MakeSlot("other-prof", "run-1", "prof-B", SlotKind.MidRun, false, "2026-12-24T12:00:00Z", 5, true),
                MakeSlot("broken-mid", "run-1", "prof-A", SlotKind.MidRun, false, "2026-12-24T11:59:00Z", 4, false),
                // Valid current run slots
                MakeSlot("stage-old", "run-1", "prof-A", SlotKind.StageEntry, false, "2026-12-24T10:00:00Z", 1, false),
                MakeSlot("stage-new", "run-1", "prof-A", SlotKind.StageEntry, false, "2026-12-24T11:00:00Z", 3, false),
                MakeSlot("mid-newest", "run-1", "prof-A", SlotKind.MidRun, false, "2026-12-24T11:30:00Z", 3, true)
            };

            SlotRecord latestAny = WipeVoteSession.SelectTargetSlot(slots, "run-1", "prof-A", WipeSavePreference.LatestAny);
            AssertTrue(latestAny != null, "LatestAny should find a valid slot.");
            AssertEqual("mid-newest", latestAny.Id, "LatestAny should pick newest valid non-backup slot.");

            SlotRecord preferStage = WipeVoteSession.SelectTargetSlot(slots, "run-1", "prof-A", WipeSavePreference.PreferStageEntry);
            AssertTrue(preferStage != null, "PreferStageEntry should find a valid slot.");
            AssertEqual("stage-new", preferStage.Id, "PreferStageEntry should prefer newest StageEntry over newer MidRun.");

            // Fallback to MidRun when PreferStageEntry has no StageEntry in current run
            List<SlotRecord> midOnly = new List<SlotRecord>
            {
                MakeSlot("other-stage", "run-2", "prof-A", SlotKind.StageEntry, false, "2026-12-24T12:00:00Z", 5, false),
                MakeSlot("mid-1", "run-1", "prof-A", SlotKind.MidRun, false, "2026-12-24T11:00:00Z", 2, true)
            };
            SlotRecord fallback = WipeVoteSession.SelectTargetSlot(midOnly, "run-1", "prof-A", WipeSavePreference.PreferStageEntry);
            AssertTrue(fallback != null, "PreferStageEntry should fall back to valid MidRun in same run.");
            AssertEqual("mid-1", fallback.Id, "PreferStageEntry fallback mismatch.");

            // None when only backups / other runs exist
            List<SlotRecord> noneList = new List<SlotRecord>
            {
                MakeSlot("bak-only", "run-1", "prof-A", SlotKind.Backup, true, "2026-12-24T12:00:00Z", 3, true),
                MakeSlot("other-run", "run-2", "prof-A", SlotKind.StageEntry, false, "2026-12-24T12:00:00Z", 3, false)
            };
            AssertTrue(
                WipeVoteSession.SelectTargetSlot(noneList, "run-1", "prof-A", WipeSavePreference.LatestAny) == null,
                "Must return null when no non-backup current-run slot exists.");
        }

        private static void TestManagerConfigWipeSettings()
        {
            ManagerConfig def = new ManagerConfig();
            AssertEqual(WipeRecoveryMode.Off, def.WipeMode, "Default WipeMode must be Off.");
            AssertEqual(10, def.WipeCountdownSeconds, "Default WipeCountdownSeconds must be 10.");
            AssertEqual(3, def.WipeAutoDelaySeconds, "Default WipeAutoDelaySeconds must be 3.");
            AssertEqual(50, def.WipeVoteThresholdPercent, "Default WipeVoteThresholdPercent must be 50.");
            AssertEqual(WipeSavePreference.LatestAny, def.WipeTargetPreference, "Default WipeTargetPreference must be LatestAny.");
            AssertTrue(def.WipePlayMusic, "Default WipePlayMusic must be true.");
            AssertTrue(def.WipePlaySfx, "Default WipePlaySfx must be true.");

            ManagerConfig dirty = new ManagerConfig();
            dirty.WipeMode = (WipeRecoveryMode)99;
            dirty.WipeCountdownSeconds = 2;
            dirty.WipeAutoDelaySeconds = 40;
            dirty.WipeVoteThresholdPercent = -5;
            dirty.WipeTargetPreference = (WipeSavePreference)77;
            dirty.WipePlayMusic = false;
            dirty.WipePlaySfx = false;
            dirty.Normalize();

            AssertEqual(WipeRecoveryMode.Off, dirty.WipeMode, "Invalid WipeMode normalizes to Off.");
            AssertEqual(5, dirty.WipeCountdownSeconds, "WipeCountdownSeconds clamps to min 5.");
            AssertEqual(10, dirty.WipeAutoDelaySeconds, "WipeAutoDelaySeconds clamps to max 10.");
            AssertEqual(0, dirty.WipeVoteThresholdPercent, "WipeVoteThresholdPercent clamps to min 0.");
            AssertEqual(WipeSavePreference.LatestAny, dirty.WipeTargetPreference, "Invalid WipeTargetPreference normalizes to LatestAny.");

            ManagerConfig cloned = dirty.Clone();
            AssertEqual(dirty.WipeMode, cloned.WipeMode, "Clone WipeMode.");
            AssertEqual(dirty.WipeCountdownSeconds, cloned.WipeCountdownSeconds, "Clone WipeCountdownSeconds.");
            AssertEqual(dirty.WipeAutoDelaySeconds, cloned.WipeAutoDelaySeconds, "Clone WipeAutoDelaySeconds.");
            AssertEqual(dirty.WipeVoteThresholdPercent, cloned.WipeVoteThresholdPercent, "Clone WipeVoteThresholdPercent.");
            AssertEqual(dirty.WipeTargetPreference, cloned.WipeTargetPreference, "Clone WipeTargetPreference.");
            AssertEqual(false, cloned.WipePlayMusic, "Clone WipePlayMusic.");
            AssertEqual(false, cloned.WipePlaySfx, "Clone WipePlaySfx.");

            // v2.0 config.json backward compatibility
            string legacyJson = "{\"SchemaVersion\":2,\"AutoSaveOnStageAdvance\":false,\"BackupLimit\":20}";
            ManagerConfig migrated = Newtonsoft.Json.JsonConvert.DeserializeObject<ManagerConfig>(legacyJson);
            migrated.Normalize();
            AssertEqual(false, migrated.AutoSaveOnStageAdvance, "Legacy field preserved.");
            AssertEqual(20, migrated.BackupLimit, "Legacy BackupLimit preserved.");
            AssertEqual(WipeRecoveryMode.Off, migrated.WipeMode, "Missing WipeMode defaults to Off.");
            AssertEqual(10, migrated.WipeCountdownSeconds, "Missing WipeCountdownSeconds defaults to 10.");
            AssertTrue(migrated.WipePlayMusic && migrated.WipePlaySfx, "Missing audio toggles default to true.");
        }

        private static void TestManagerConfigPassiveDefaultAndV21Migration()
        {
            // 1) Fresh install defaults to Passive Archive Mode (isAlteringGameplay = false)
            ManagerConfig fresh = new ManagerConfig();
            AssertEqual(3, fresh.SchemaVersion, "Fresh ManagerConfig SchemaVersion must be 3.");
            AssertTrue(!fresh.EnableActiveRecovery, "Fresh install must default EnableActiveRecovery=false.");
            AssertTrue(!fresh.IsGameplayAltering, "Fresh install IsGameplayAltering must be false.");
            AssertTrue(fresh.AutoSaveOnStageAdvance, "Passive stage-entry archiving stays enabled by default.");
            AssertEqual(WipeRecoveryMode.Off, fresh.WipeMode, "Default WipeMode must be Off.");

            // 2) Legacy v2.1 config with WipeMode == Off stays Passive (false)
            string legacyOffJson = "{\"SchemaVersion\":2,\"WipeMode\":0,\"AutoSaveOnStageAdvance\":true}";
            ManagerConfig legacyOff = Newtonsoft.Json.JsonConvert.DeserializeObject<ManagerConfig>(legacyOffJson);
            legacyOff.Normalize();
            AssertEqual(3, legacyOff.SchemaVersion, "Legacy v2.1 Off must migrate to SchemaVersion 3.");
            AssertTrue(!legacyOff.EnableActiveRecovery, "Legacy v2.1 WipeMode=Off must stay Passive (EnableActiveRecovery=false).");
            AssertTrue(!legacyOff.IsGameplayAltering, "Legacy v2.1 WipeMode=Off must keep IsGameplayAltering=false.");

            // 3) Legacy v2.1 config with explicit WipeMode == Vote migrates with EnableActiveRecovery == true
            string legacyVoteJson = "{\"SchemaVersion\":2,\"WipeMode\":1,\"WipeCountdownSeconds\":12}";
            ManagerConfig legacyVote = Newtonsoft.Json.JsonConvert.DeserializeObject<ManagerConfig>(legacyVoteJson);
            legacyVote.Normalize();
            AssertEqual(3, legacyVote.SchemaVersion, "Legacy v2.1 Vote must migrate to SchemaVersion 3.");
            AssertTrue(legacyVote.EnableActiveRecovery, "Legacy v2.1 WipeMode=Vote must preserve EnableActiveRecovery=true.");
            AssertTrue(legacyVote.IsGameplayAltering, "Legacy v2.1 WipeMode=Vote must set IsGameplayAltering=true.");
            AssertEqual(12, legacyVote.WipeCountdownSeconds, "Legacy WipeCountdownSeconds preserved.");

            // 4) Legacy v2.1 config with explicit WipeMode == AutoRollback migrates with EnableActiveRecovery == true
            string legacyAutoJson = "{\"SchemaVersion\":2,\"WipeMode\":2,\"WipeAutoDelaySeconds\":5}";
            ManagerConfig legacyAuto = Newtonsoft.Json.JsonConvert.DeserializeObject<ManagerConfig>(legacyAutoJson);
            legacyAuto.Normalize();
            AssertEqual(3, legacyAuto.SchemaVersion, "Legacy v2.1 AutoRollback must migrate to SchemaVersion 3.");
            AssertTrue(legacyAuto.EnableActiveRecovery, "Legacy v2.1 WipeMode=AutoRollback must preserve EnableActiveRecovery=true.");
            AssertEqual(5, legacyAuto.WipeAutoDelaySeconds, "Legacy WipeAutoDelaySeconds preserved.");

            // 5) SchemaVersion 3 config with EnableActiveRecovery == false and saved WipeMode == Vote stays Passive (false)
            string v3PausedJson = "{\"SchemaVersion\":3,\"EnableActiveRecovery\":false,\"WipeMode\":1}";
            ManagerConfig v3Paused = Newtonsoft.Json.JsonConvert.DeserializeObject<ManagerConfig>(v3PausedJson);
            v3Paused.Normalize();
            AssertTrue(!v3Paused.EnableActiveRecovery, "SchemaVersion 3 explicit EnableActiveRecovery=false must not be overridden.");
            AssertEqual(WipeRecoveryMode.Vote, v3Paused.WipeMode, "Saved WipeMode preference preserved while paused in Passive Mode.");

            // 6) Clone preserves EnableActiveRecovery
            ManagerConfig active = new ManagerConfig();
            active.EnableActiveRecovery = true;
            ManagerConfig cloned = active.Clone();
            AssertTrue(cloned.EnableActiveRecovery, "Clone must copy EnableActiveRecovery.");
            AssertTrue(cloned.IsGameplayAltering, "Cloned IsGameplayAltering must match.");

            // 7) ArchiveStore disk round-trip migration for legacy v2.1 config.json
            string dir = CreateTempDir("v21_migrate");
            try
            {
                string dtDir = Path.Combine(dir, ArchiveStore.RootFolderName);
                Directory.CreateDirectory(dtDir);
                File.WriteAllText(Path.Combine(dtDir, "config.json"), legacyVoteJson, Encoding.UTF8);

                using (ArchiveStore store = new ArchiveStore(delegate(Action a) { a(); }))
                {
                    store.BindDirectory(dir);
                    ManagerConfig loaded = store.ConfigSnapshot;
                    AssertEqual(3, loaded.SchemaVersion, "ArchiveStore must migrate legacy config.json to SchemaVersion 3.");
                    AssertTrue(loaded.EnableActiveRecovery, "ArchiveStore must preserve EnableActiveRecovery=true for v2.1 WipeMode=Vote.");
                    AssertEqual(WipeRecoveryMode.Vote, loaded.WipeMode, "ArchiveStore must preserve WipeMode=Vote.");
                }
            }
            finally
            {
                CleanupDir(dir);
            }
        }
    }
}
