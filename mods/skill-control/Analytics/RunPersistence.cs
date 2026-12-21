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
    /// Non-blocking background persistence bound to GameManager.runId (Schema v2).
    /// Main thread only captures an immutable snapshot; serialization & atomic replace run on ThreadPool.
    /// </summary>
    internal sealed class RunPersistence : IDisposable
    {
        private const int SchemaVersion = 2;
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
        private bool _writeInFlight;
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
                    _savedRevision = _ledger.Revision;
                    _queuedRevision = _ledger.Revision;
                }
                _wasAuthoritative = false;
                return;
            }

            _wasAuthoritative = true;
            BindCurrentRun();
            if (!string.IsNullOrEmpty(_boundRunId)
                && !_ledger.UsesRemoteData
                && _ledger.Revision != _savedRevision
                && _ledger.Revision != _queuedRevision
                && !_writeInFlight
                && Time.unscaledTime >= _nextSaveAt)
            {
                QueueAsyncSave();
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
            if (string.IsNullOrEmpty(_boundRunId) || _ledger.UsesRemoteData || _ledger.Revision == _savedRevision)
            {
                return;
            }
            CombatRunFile file = BuildFile(_boundRunId, _ledger.CreateSnapshot(ScopeKeys.Run));
            long rev = _ledger.Revision;
            string path = GetRunPath(_boundRunId);
            WriteFileAtomic(path, file);
            _savedRevision = rev;
            _queuedRevision = rev;
            _nextSaveAt = Time.unscaledTime + SaveInterval;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            SaveSync();
        }

        private void QueueAsyncSave()
        {
            string runId = _boundRunId;
            long rev = _ledger.Revision;
            string path = GetRunPath(runId);
            CombatRunFile file = BuildFile(runId, _ledger.CreateSnapshot(ScopeKeys.Run));
            _queuedRevision = rev;
            _writeInFlight = true;
            _nextSaveAt = Time.unscaledTime + SaveInterval;

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    WriteFileAtomic(path, file);
                    _savedRevision = rev;
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[ShapeOfDreamsSkillControl] Async run save failed: " + ex.Message);
                }
                finally
                {
                    _writeInFlight = false;
                }
            });
        }

        private void BindCurrentRun()
        {
            string runId = GetCurrentRunId();
            if (string.IsNullOrEmpty(runId) || string.Equals(runId, _boundRunId, StringComparison.Ordinal))
            {
                return;
            }

            SaveSync();
            _boundRunId = runId;
            _ledger.ResetAll();

            bool restored = false;
            string path = GetRunPath(runId);
            if (File.Exists(path))
            {
                try
                {
                    CombatRunFile file = JsonConvert.DeserializeObject<CombatRunFile>(File.ReadAllText(path));
                    if (file == null || file.SchemaVersion != SchemaVersion
                        || !string.Equals(file.RunId, runId, StringComparison.Ordinal) || file.Run == null)
                    {
                        throw new InvalidDataException("Schema version or run id mismatch.");
                    }
                    _ledger.RestoreRunSnapshot(file.Run);
                    restored = true;
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[ShapeOfDreamsSkillControl] Run restore skipped: " + ex.Message);
                    _setStatus(Loc.T("此局旧版或损坏统计已跳过，从空白开始。", "Previous/invalid run ledger skipped; started fresh."));
                }
            }

            _savedRevision = _ledger.Revision;
            _queuedRevision = _ledger.Revision;
            _nextSaveAt = Time.unscaledTime + SaveInterval;
            if (restored)
            {
                _setStatus(Loc.T("已恢复当前对局统计。", "Restored statistics for this run."));
            }
        }

        private CombatRunFile BuildFile(string runId, ScopeSnapshot snap)
        {
            CombatRunFile file = new CombatRunFile();
            file.SchemaVersion = SchemaVersion;
            file.RunId = runId;
            file.SavedUtc = DateTime.UtcNow.ToString("O");
            file.Run = snap;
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
            for (int i = 0; i < 16; i++)
            {
                sb.Append(hash[i].ToString("x2"));
            }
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
