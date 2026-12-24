using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Mirror;
using Newtonsoft.Json;
using UnityEngine;

namespace ShapeOfDreamsSkillControl
{
    /// <summary>
    /// Thread-safe background persistence bound to GameManager.runId (Schema v5, backward-loads v3/v4).
    /// Main thread captures deep-cloned immutable snapshots; ThreadPool writes atomically under _writeGate
    /// with monotonic revision guards and .bak recovery.
    /// </summary>
    internal sealed class RunPersistence : IDisposable
    {
        private const int SchemaVersion = 5;
        private const int MinSupportedSchemaVersion = 3;
        private const int MaxRunFiles = 25;
        private const float SaveInterval = 4f;

        private readonly CombatLedger _ledger;
        private readonly Action<string> _setStatus;
        private readonly string _runsDir;
        private readonly object _writeGate = new object();

        private string _boundRunId = string.Empty;
        private string _lastWrittenPath = string.Empty;
        private long _lastWrittenRevision = -1;
        private long _sessionToken;
        private long _savedRevision = -1;
        private long _queuedRevision = -1;
        private float _nextSaveAt;
        private bool _wasAuthoritative;
        private int _writeInFlight;
        private bool _disposed;

        internal RunPersistence(CombatLedger ledger, Action<string> setStatus)
        {
            _ledger = ledger;
            _setStatus = setStatus;
            _runsDir = Path.Combine(Application.persistentDataPath, "ShapeOfDreamsSkillControl", "Runs");
        }

        public void Update()
        {
            if (_disposed) return;

            bool auth = NetworkServer.active;
            if (!auth)
            {
                if (_wasAuthoritative)
                {
                    SaveSync();
                    lock (_writeGate)
                    {
                        _sessionToken++;
                        _boundRunId = string.Empty;
                        _lastWrittenPath = string.Empty;
                        _lastWrittenRevision = -1;
                    }
                    _ledger.ResetAll();
                    long rev = _ledger.Revision;
                    Interlocked.Exchange(ref _savedRevision, rev);
                    Interlocked.Exchange(ref _queuedRevision, rev);
                }
                _wasAuthoritative = false;
                return;
            }

            _wasAuthoritative = true;
            BindCurrentRun();
            long curRev = _ledger.Revision;
            if (!string.IsNullOrEmpty(_boundRunId)
                && !_ledger.UsesRemoteData
                && Time.unscaledTime >= _nextSaveAt
                && curRev != Interlocked.Read(ref _savedRevision)
                && curRev != Interlocked.Read(ref _queuedRevision)
                && Interlocked.CompareExchange(ref _writeInFlight, 1, 0) == 0)
            {
                QueueAsyncSave(curRev);
            }
        }

        public void NotifyRunStarted()
        {
            if (NetworkServer.active)
            {
                _wasAuthoritative = true;
                BindCurrentRun();
            }
        }

        public void SaveSync()
        {
            if (string.IsNullOrEmpty(_boundRunId) || _ledger.UsesRemoteData) return;
            long rev = _ledger.Revision;
            if (rev == Interlocked.Read(ref _savedRevision)) return;
            try
            {
                CombatRunFile file = BuildFile(_boundRunId);
                string path = GetRunPath(_boundRunId);
                WriteFileAtomic(path, file, rev, 0, true);
                Interlocked.Exchange(ref _savedRevision, rev);
                Interlocked.Exchange(ref _queuedRevision, rev);
                _nextSaveAt = Time.unscaledTime + SaveInterval;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ShapeOfDreamsSkillControl] Sync run save failed: " + ex.Message);
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            SaveSync();
            lock (_writeGate)
            {
                _sessionToken++;
            }
        }

        private void QueueAsyncSave(long rev)
        {
            string runId = _boundRunId;
            string path = GetRunPath(runId);
            long token;
            lock (_writeGate)
            {
                token = _sessionToken;
            }
            CombatRunFile file;
            try
            {
                file = BuildFile(runId);
            }
            catch
            {
                Interlocked.Exchange(ref _writeInFlight, 0);
                return;
            }
            Interlocked.Exchange(ref _queuedRevision, rev);
            _nextSaveAt = Time.unscaledTime + SaveInterval;

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    if (WriteFileAtomic(path, file, rev, token, false))
                    {
                        AdvanceSavedRevision(rev);
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[ShapeOfDreamsSkillControl] Async run save failed: " + ex.Message);
                }
                finally
                {
                    Interlocked.Exchange(ref _writeInFlight, 0);
                }
            });
        }

        private void AdvanceSavedRevision(long rev)
        {
            while (true)
            {
                long cur = Interlocked.Read(ref _savedRevision);
                if (rev <= cur) return;
                if (Interlocked.CompareExchange(ref _savedRevision, rev, cur) == cur) return;
            }
        }

        private void BindCurrentRun()
        {
            string runId = GetCurrentRunId();
            if (string.IsNullOrEmpty(runId) || string.Equals(runId, _boundRunId, StringComparison.Ordinal)) return;

            SaveSync();
            lock (_writeGate)
            {
                _sessionToken++;
                _boundRunId = runId;
                _lastWrittenPath = GetRunPath(runId);
                _lastWrittenRevision = -1;
            }
            _ledger.ResetAll();

            bool restored = false;
            string path = GetRunPath(runId);
            CombatRunFile loaded = TryLoadRunFileWithBackup(path, runId);
            if (loaded != null)
            {
                _ledger.RestoreRunSnapshot(loaded.Run);
                if (loaded.Epochs != null) _ledger.Epochs.RestoreSnapshots(loaded.Epochs, Time.time);
                if (loaded.Encounters != null) _ledger.LoadEncounters(loaded.Encounters);
                if (loaded.SchemaVersion >= 4 && loaded.DeathRecaps != null) _ledger.LoadDeathRecaps(loaded.DeathRecaps);
                restored = true;
            }

            long rev = _ledger.Revision;
            Interlocked.Exchange(ref _savedRevision, rev);
            Interlocked.Exchange(ref _queuedRevision, rev);
            _nextSaveAt = Time.unscaledTime + SaveInterval;
            if (restored) _setStatus(Loc.T("已恢复当前对局统计。", "Restored statistics for this run."));
        }

        private CombatRunFile TryLoadRunFileWithBackup(string path, string expectedRunId)
        {
            string bakPath = path + ".bak";
            bool primaryExisted = false;
            bool bakExisted = false;
            Exception primaryErr = null;
            Exception bakErr = null;

            lock (_writeGate)
            {
                primaryExisted = File.Exists(path);
                if (primaryExisted)
                {
                    CombatRunFile primary = TryReadValidatedFile(path, expectedRunId, out primaryErr);
                    if (primary != null) return primary;
                }

                bakExisted = File.Exists(bakPath);
                if (bakExisted)
                {
                    CombatRunFile bak = TryReadValidatedFile(bakPath, expectedRunId, out bakErr);
                    if (bak != null)
                    {
                        Debug.LogWarning("[ShapeOfDreamsSkillControl] Primary run ledger corrupted; restored from .bak.");
                        return bak;
                    }
                }
            }

            if (primaryExisted || bakExisted)
            {
                string msg = primaryErr != null ? primaryErr.Message : (bakErr != null ? bakErr.Message : "Invalid run file.");
                Debug.LogWarning("[ShapeOfDreamsSkillControl] Run restore skipped: " + msg);
                _setStatus(Loc.T("此局旧版或损坏统计已跳过，从空白开始。", "Previous/invalid run ledger skipped; started fresh."));
            }
            return null;
        }

        private static CombatRunFile TryReadValidatedFile(string filePath, string expectedRunId, out Exception error)
        {
            error = null;
            try
            {
                CombatRunFile file = JsonConvert.DeserializeObject<CombatRunFile>(File.ReadAllText(filePath, Encoding.UTF8));
                if (file == null
                    || file.SchemaVersion < MinSupportedSchemaVersion
                    || file.SchemaVersion > SchemaVersion
                    || !string.Equals(file.RunId, expectedRunId, StringComparison.Ordinal)
                    || file.Run == null)
                {
                    error = new InvalidDataException("Schema version or run id mismatch.");
                    return null;
                }
                return file;
            }
            catch (Exception ex)
            {
                error = ex;
                return null;
            }
        }

        private CombatRunFile BuildFile(string runId)
        {
            CombatRunFile file = new CombatRunFile();
            file.SchemaVersion = SchemaVersion;
            file.RunId = runId;
            file.SavedUtc = DateTime.UtcNow.ToString("O");
            file.Run = _ledger.CreateSnapshot(ScopeKeys.Run);
            file.Epochs = _ledger.Epochs.ExportAllSnapshots();
            file.Encounters = _ledger.GetEncounters();
            file.DeathRecaps = _ledger.GetDeathRecaps();
            return file;
        }

        private bool WriteFileAtomic(string path, CombatRunFile file, long rev, long token, bool isSync)
        {
            lock (_writeGate)
            {
                // Monotonic session & revision guard: prevent delayed ThreadPool writes from overwriting newer saves.
                if (!isSync && token != _sessionToken)
                {
                    return false;
                }
                if (!isSync && string.Equals(path, _lastWrittenPath, StringComparison.Ordinal) && rev <= _lastWrittenRevision)
                {
                    return false;
                }

                Directory.CreateDirectory(_runsDir);
                string tmp = path + ".tmp";
                string json = JsonConvert.SerializeObject(file, Formatting.None);
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                if (File.Exists(path))
                {
                    File.Replace(tmp, path, path + ".bak", true);
                }
                else
                {
                    File.Move(tmp, path);
                }
                _lastWrittenPath = path;
                _lastWrittenRevision = rev;
                PruneOldRunFiles(_runsDir);
                return true;
            }
        }

        private static void PruneOldRunFiles(string dir)
        {
            try
            {
                string[] tmps = Directory.GetFiles(dir, "*.tmp");
                DateTime cutoff = DateTime.UtcNow.AddMinutes(-5);
                for (int i = 0; i < tmps.Length; i++)
                {
                    try
                    {
                        if (File.GetLastWriteTimeUtc(tmps[i]) < cutoff) File.Delete(tmps[i]);
                    }
                    catch { }
                }

                string[] files = Directory.GetFiles(dir, "*.json");
                if (files.Length <= MaxRunFiles) return;
                Array.Sort(files, delegate(string a, string b)
                {
                    return File.GetLastWriteTimeUtc(b).CompareTo(File.GetLastWriteTimeUtc(a));
                });
                for (int i = MaxRunFiles; i < files.Length; i++)
                {
                    try { File.Delete(files[i]); } catch { }
                    try { File.Delete(files[i] + ".bak"); } catch { }
                }
            }
            catch
            {
            }
        }

        private string GetRunPath(string runId)
        {
            byte[] hash;
            using (SHA256 sha = SHA256.Create())
            {
                hash = sha.ComputeHash(Encoding.UTF8.GetBytes(runId));
            }
            StringBuilder sb = new StringBuilder(32);
            for (int i = 0; i < 16; i++) sb.Append(hash[i].ToString("x2"));
            return Path.Combine(_runsDir, sb.ToString() + ".json");
        }

        private static string GetCurrentRunId()
        {
            try
            {
                GameManager gm = GameManager.softInstance;
                return gm == null || gm.runId == null ? string.Empty : gm.runId;
            }
            catch
            {
                return string.Empty;
            }
        }
    }
}
