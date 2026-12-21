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
    /// Thread-safe background persistence bound to GameManager.runId (Schema v3).
    /// Main thread strictly captures deep-cloned immutable snapshots; ThreadPool handles JSON &amp; atomic write.
    /// </summary>
    internal sealed class RunPersistence : IDisposable
    {
        private const int SchemaVersion = 3;
        private const int MaxRunFiles = 25;
        private const float SaveInterval = 4f;

        private readonly CombatLedger _ledger;
        private readonly Action<string> _setStatus;
        private readonly string _runsDir;
        private readonly object _writeGate = new object();

        private string _boundRunId = string.Empty;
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
                    _boundRunId = string.Empty;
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
            CombatRunFile file = BuildFile(_boundRunId);
            string path = GetRunPath(_boundRunId);
            WriteFileAtomic(path, file);
            Interlocked.Exchange(ref _savedRevision, rev);
            Interlocked.Exchange(ref _queuedRevision, rev);
            _nextSaveAt = Time.unscaledTime + SaveInterval;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            SaveSync();
        }

        private void QueueAsyncSave(long rev)
        {
            string runId = _boundRunId;
            string path = GetRunPath(runId);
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
                    WriteFileAtomic(path, file);
                    Interlocked.Exchange(ref _savedRevision, rev);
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

        private void BindCurrentRun()
        {
            string runId = GetCurrentRunId();
            if (string.IsNullOrEmpty(runId) || string.Equals(runId, _boundRunId, StringComparison.Ordinal)) return;

            SaveSync();
            _boundRunId = runId;
            _ledger.ResetAll();

            bool restored = false;
            string path = GetRunPath(runId);
            if (File.Exists(path))
            {
                try
                {
                    CombatRunFile file = JsonConvert.DeserializeObject<CombatRunFile>(File.ReadAllText(path, Encoding.UTF8));
                    if (file == null || (file.SchemaVersion != 2 && file.SchemaVersion != SchemaVersion)
                        || !string.Equals(file.RunId, runId, StringComparison.Ordinal) || file.Run == null)
                    {
                        throw new InvalidDataException("Schema version or run id mismatch.");
                    }
                    _ledger.RestoreRunSnapshot(file.Run);
                    if (file.SchemaVersion >= 3)
                    {
                        if (file.Epochs != null) _ledger.Epochs.RestoreSnapshots(file.Epochs, Time.time);
                        if (file.Encounters != null) _ledger.LoadEncounters(file.Encounters);
                    }
                    restored = true;
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[ShapeOfDreamsSkillControl] Run restore skipped: " + ex.Message);
                    _setStatus(Loc.T("此局旧版或损坏统计已跳过，从空白开始。", "Previous/invalid run ledger skipped; started fresh."));
                }
            }

            long rev = _ledger.Revision;
            Interlocked.Exchange(ref _savedRevision, rev);
            Interlocked.Exchange(ref _queuedRevision, rev);
            _nextSaveAt = Time.unscaledTime + SaveInterval;
            if (restored) _setStatus(Loc.T("已恢复当前对局统计。", "Restored statistics for this run."));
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
            return file;
        }

        private void WriteFileAtomic(string path, CombatRunFile file)
        {
            lock (_writeGate)
            {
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
                PruneOldRunFiles(_runsDir);
            }
        }

        private static void PruneOldRunFiles(string dir)
        {
            try
            {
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
