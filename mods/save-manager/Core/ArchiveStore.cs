using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;

namespace ShapeOfDreamsSaveManager.Core
{
    public sealed class ArchiveStore : IDisposable
    {
        public const string RootFolderName = "Dreamtrace";
        private const string ArchivesFolderName = "archives";
        private const string BackupsFolderName = "backups";
        private const string ExportsFolderName = "exports";
        private const string IndexFileName = "index.json";
        private const string ConfigFileName = "config.json";

        private readonly object _sync = new object();
        private readonly BackgroundWriteQueue _writeQueue = new BackgroundWriteQueue("DreamtraceIO");
        private readonly Action<Action> _dispatchToMain;

        private string _saveDirectory = "";
        private string _rootDir = "";
        private string _archivesDir = "";
        private string _backupsDir = "";
        private string _exportsDir = "";
        private string _indexPath = "";
        private string _configPath = "";
        private SaveIndex _index = new SaveIndex();
        private ManagerConfig _config = new ManagerConfig();
        private int _version;

        public ArchiveStore(Action<Action> dispatchToMain)
        {
            _dispatchToMain = dispatchToMain;
        }

        public bool IsBound
        {
            get
            {
                lock (_sync) { return !string.IsNullOrEmpty(_rootDir); }
            }
        }

        public string SaveDirectory
        {
            get { lock (_sync) { return _saveDirectory; } }
        }

        public string RootDirectory
        {
            get { lock (_sync) { return _rootDir; } }
        }

        public string ExportsDirectory
        {
            get { lock (_sync) { return _exportsDir; } }
        }

        public int Version
        {
            get { lock (_sync) { return _version; } }
        }

        public int PendingWrites
        {
            get { return _writeQueue.PendingCount; }
        }

        public string LastRestoreBackupId
        {
            get { lock (_sync) { return _index.LastRestoreBackupId ?? ""; } }
        }

        public ManagerConfig ConfigSnapshot
        {
            get { lock (_sync) { return _config.Clone(); } }
        }

        public int SlotCount
        {
            get { lock (_sync) { return _index.Slots.Count; } }
        }

        public int BackupCount
        {
            get
            {
                lock (_sync)
                {
                    int count = 0;
                    for (int i = 0; i < _index.Slots.Count; i++)
                    {
                        if (_index.Slots[i].IsBackup) count++;
                    }
                    return count;
                }
            }
        }

        public long TotalDiskBytes
        {
            get
            {
                lock (_sync)
                {
                    long total = 0;
                    for (int i = 0; i < _index.Slots.Count; i++)
                    {
                        total += Math.Max(0L, _index.Slots[i].CompressedBytes);
                    }
                    return total;
                }
            }
        }

        public void BindDirectory(string saveDirectory)
        {
            if (string.IsNullOrEmpty(saveDirectory)) throw new ArgumentException("saveDirectory is required.", "saveDirectory");

            lock (_sync)
            {
                if (string.Equals(_saveDirectory, saveDirectory, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(_rootDir))
                {
                    return;
                }

                _saveDirectory = saveDirectory;
                _rootDir = Path.Combine(saveDirectory, RootFolderName);
                _archivesDir = Path.Combine(_rootDir, ArchivesFolderName);
                _backupsDir = Path.Combine(_rootDir, BackupsFolderName);
                _exportsDir = Path.Combine(_rootDir, ExportsFolderName);
                _indexPath = Path.Combine(_rootDir, IndexFileName);
                _configPath = Path.Combine(_rootDir, ConfigFileName);

                Directory.CreateDirectory(_archivesDir);
                Directory.CreateDirectory(_backupsDir);
                Directory.CreateDirectory(_exportsDir);

                LoadConfigLocked();
                LoadOrRebuildIndexLocked();
                _version++;
            }
        }

        public List<SlotRecord> GetSlotsSnapshot()
        {
            lock (_sync)
            {
                List<SlotRecord> list = new List<SlotRecord>(_index.Slots.Count);
                for (int i = 0; i < _index.Slots.Count; i++)
                {
                    list.Add(_index.Slots[i].Clone());
                }
                return list;
            }
        }

        public SlotRecord FindSlot(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            lock (_sync)
            {
                for (int i = 0; i < _index.Slots.Count; i++)
                {
                    if (string.Equals(_index.Slots[i].Id, id, StringComparison.Ordinal))
                    {
                        return _index.Slots[i].Clone();
                    }
                }
                return null;
            }
        }

        public bool HasSlotId(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            lock (_sync)
            {
                for (int i = 0; i < _index.Slots.Count; i++)
                {
                    if (string.Equals(_index.Slots[i].Id, id, StringComparison.Ordinal)) return true;
                }
                return false;
            }
        }

        public int CountAutoSavesForRun(string runId)
        {
            lock (_sync)
            {
                int count = 0;
                for (int i = 0; i < _index.Slots.Count; i++)
                {
                    SlotRecord s = _index.Slots[i];
                    if (!s.IsAutoSave) continue;
                    if (runId == null || string.Equals(s.RunId, runId, StringComparison.Ordinal))
                    {
                        count++;
                    }
                }
                return count;
            }
        }

        public void SaveConfig(ManagerConfig config)
        {
            if (config == null) return;
            ManagerConfig normalized = config.Clone();
            normalized.Normalize();
            string path;
            string json;
            lock (_sync)
            {
                _config = normalized;
                path = _configPath;
                json = ArchiveCodec.SerializeIndented(_config);
                _version++;
            }
            if (!string.IsNullOrEmpty(path))
            {
                ArchiveCodec.WriteAtomicText(path, json);
            }
        }

        public void EnqueueArchive(
            ArchiveEnvelope envelope,
            Action<SlotRecord> onCompleted,
            Action<Exception> onError)
        {
            if (envelope == null || envelope.Record == null)
            {
                throw new ArgumentNullException("envelope");
            }

            string id = AllocateId(false);
            envelope.Record.SchemaVersion = 2;
            envelope.Record.Id = id;
            envelope.Record.IsBackup = false;
            envelope.Record.FileName = id + ArchiveCodec.ArchiveExtension;
            if (string.IsNullOrEmpty(envelope.Record.CreatedUtc))
            {
                envelope.Record.CreatedUtc = DateTime.UtcNow.ToString("o");
            }

            _writeQueue.Enqueue(
                delegate
                {
                    SlotRecord saved = WriteAndIndexSync(envelope, false, false);
                    PostToMain(delegate
                    {
                        if (onCompleted != null) onCompleted(saved);
                    });
                },
                delegate(Exception ex)
                {
                    PostToMain(delegate
                    {
                        if (onError != null) onError(ex);
                    });
                });
        }

        public SlotRecord SaveBackupSync(ArchiveEnvelope envelope)
        {
            if (envelope == null || envelope.Record == null)
            {
                throw new ArgumentNullException("envelope");
            }
            EnsureIdleOrThrow();
            string id = AllocateId(true);
            envelope.Record.SchemaVersion = 2;
            envelope.Record.Id = id;
            envelope.Record.IsBackup = true;
            envelope.Record.Kind = SlotKind.Backup;
            envelope.Record.Reason = SaveReason.PreRestoreBackup;
            envelope.Record.Tag = "Backup";
            envelope.Record.FileName = id + ArchiveCodec.ArchiveExtension;
            if (string.IsNullOrEmpty(envelope.Record.CreatedUtc))
            {
                envelope.Record.CreatedUtc = DateTime.UtcNow.ToString("o");
            }
            return WriteAndIndexSync(envelope, true, true);
        }

        public SlotRecord StoreImportedSync(ArchiveEnvelope envelope, string forcedId)
        {
            if (envelope == null || envelope.Record == null)
            {
                throw new ArgumentNullException("envelope");
            }
            bool isBackup = envelope.Record.IsBackup;
            string id = string.IsNullOrEmpty(forcedId) ? AllocateId(isBackup) : SanitizeId(forcedId);
            if (HasSlotId(id)) id = AllocateId(isBackup);

            envelope.Record.SchemaVersion = 2;
            envelope.Record.Id = id;
            envelope.Record.FileName = id + ArchiveCodec.ArchiveExtension;
            if (string.IsNullOrEmpty(envelope.Record.CreatedUtc))
            {
                envelope.Record.CreatedUtc = DateTime.UtcNow.ToString("o");
            }
            return WriteAndIndexSync(envelope, isBackup, false);
        }

        public ArchiveEnvelope ReadArchive(SlotRecord slot)
        {
            if (slot == null) throw new ArgumentNullException("slot");
            FlushPending(5000);
            string fullPath = GetSlotPath(slot);
            return ArchiveCodec.ReadArchive(fullPath, slot.PayloadSha256);
        }

        public SlotRecord GetLastRestoreBackup()
        {
            string id = LastRestoreBackupId;
            return string.IsNullOrEmpty(id) ? null : FindSlot(id);
        }

        public void DeleteSlot(string id)
        {
            string pathToDelete = null;
            lock (_sync)
            {
                int idx = FindIndexLocked(id);
                if (idx < 0) throw new FileNotFoundException("Slot not found: " + id);
                SlotRecord slot = _index.Slots[idx];
                if (slot.IsBackup || slot.IsProtected)
                {
                    throw new InvalidOperationException("Protected saves and safety backups cannot be deleted directly.");
                }
                pathToDelete = GetSlotPathLocked(slot);
                _index.Slots.RemoveAt(idx);
                SaveIndexLocked();
                _version++;
            }
            SafeDeleteFile(pathToDelete);
        }

        public SlotRecord ToggleProtection(string id)
        {
            FlushPending(5000);
            lock (_sync)
            {
                int idx = FindIndexLocked(id);
                if (idx < 0) throw new FileNotFoundException("Slot not found: " + id);
                SlotRecord slot = _index.Slots[idx];
                if (slot.IsBackup) throw new InvalidOperationException("Safety backups are managed by their retention limit.");
                slot.IsProtected = !slot.IsProtected;
                SyncArchiveRecordLocked(slot);
                SaveIndexLocked();
                _version++;
                return slot.Clone();
            }
        }

        public SlotRecord RenameSlot(string id, string newName, string newTag)
        {
            FlushPending(5000);
            lock (_sync)
            {
                int idx = FindIndexLocked(id);
                if (idx < 0) throw new FileNotFoundException("Slot not found: " + id);
                SlotRecord slot = _index.Slots[idx];
                if (!string.IsNullOrWhiteSpace(newName)) slot.Name = newName.Trim();
                if (!string.IsNullOrWhiteSpace(newTag)) slot.Tag = newTag.Trim();
                SyncArchiveRecordLocked(slot);
                SaveIndexLocked();
                _version++;
                return slot.Clone();
            }
        }

        public int ClearAutoSaves(string runIdOrNull)
        {
            List<string> toDelete = new List<string>();
            lock (_sync)
            {
                for (int i = _index.Slots.Count - 1; i >= 0; i--)
                {
                    SlotRecord s = _index.Slots[i];
                    if (!s.IsAutoSave || s.IsProtected) continue;
                    if (runIdOrNull != null && !string.Equals(s.RunId, runIdOrNull, StringComparison.Ordinal)) continue;
                    toDelete.Add(GetSlotPathLocked(s));
                    _index.Slots.RemoveAt(i);
                }
                if (toDelete.Count > 0)
                {
                    SaveIndexLocked();
                    _version++;
                }
            }
            for (int i = 0; i < toDelete.Count; i++) SafeDeleteFile(toDelete[i]);
            return toDelete.Count;
        }

        public string ExportSlot(string id, string targetPathOrNull)
        {
            SlotRecord slot = FindSlot(id);
            if (slot == null) throw new FileNotFoundException("Slot not found: " + id);
            FlushPending(5000);
            string sourcePath = GetSlotPath(slot);
            if (!File.Exists(sourcePath)) throw new FileNotFoundException("Archive file missing.", sourcePath);

            string dest = targetPathOrNull;
            if (string.IsNullOrEmpty(dest))
            {
                string exports;
                lock (_sync) { exports = _exportsDir; }
                Directory.CreateDirectory(exports);
                string safeName = SanitizeFileSegment(slot.Name);
                dest = Path.Combine(exports, safeName + "_" + slot.Id + ArchiveCodec.ArchiveExtension);
            }
            ArchiveCodec.WriteAtomic(dest, File.ReadAllBytes(sourcePath));
            return dest;
        }

        public SlotRecord ImportArchiveFile(string sourcePath)
        {
            string actualPath = sourcePath;
            if (string.IsNullOrWhiteSpace(actualPath))
            {
                string exports;
                lock (_sync) { exports = _exportsDir; }
                if (!Directory.Exists(exports)) throw new FileNotFoundException("No .dtz archive found to import.");
                string[] files = Directory.GetFiles(exports, "*" + ArchiveCodec.ArchiveExtension);
                if (files.Length == 0) throw new FileNotFoundException("No .dtz archive found to import.");
                Array.Sort(files, delegate(string a, string b)
                {
                    return File.GetLastWriteTimeUtc(b).CompareTo(File.GetLastWriteTimeUtc(a));
                });
                actualPath = files[0];
            }

            ArchiveEnvelope envelope = ArchiveCodec.ReadArchive(actualPath, null);
            envelope.Record.IsBackup = false;
            if (envelope.Record.Reason == SaveReason.PreRestoreBackup) envelope.Record.Reason = SaveReason.Imported;
            if (envelope.Record.Kind == SlotKind.Backup) envelope.Record.Kind = SlotKind.MidRun;
            if (string.IsNullOrEmpty(envelope.Record.Tag)) envelope.Record.Tag = "Imported";
            return StoreImportedSync(envelope, null);
        }

        public void RebuildIndexFromDisk()
        {
            lock (_sync)
            {
                if (string.IsNullOrEmpty(_rootDir)) return;
                LoadOrRebuildIndexLocked(true);
                _version++;
            }
        }

        public bool FlushPending(int timeoutMs)
        {
            return _writeQueue.Flush(timeoutMs);
        }

        private SlotRecord WriteAndIndexSync(ArchiveEnvelope envelope, bool isBackup, bool markLastRestoreBackup)
        {
            string targetDir;
            lock (_sync)
            {
                targetDir = isBackup ? _backupsDir : _archivesDir;
            }
            Directory.CreateDirectory(targetDir);

            ArchiveCodec.ValidateSafeFileName(envelope.Record.FileName);
            string fullPath = Path.Combine(targetDir, envelope.Record.FileName);
            string sha256;
            long rawBytes;
            long gzBytes;
            ArchiveCodec.WriteArchive(fullPath, envelope, out sha256, out rawBytes, out gzBytes);

            List<string> prunedPaths = new List<string>();
            SlotRecord result;
            lock (_sync)
            {
                SlotRecord stored = envelope.Record.Clone();
                stored.PayloadSha256 = sha256;
                stored.UncompressedBytes = rawBytes;
                stored.CompressedBytes = gzBytes;
                stored.IsBackup = isBackup;
                _index.Slots.Add(stored);
                if (markLastRestoreBackup)
                {
                    _index.LastRestoreBackupId = stored.Id;
                }
                SortSlotsLocked();

                if (isBackup)
                {
                    PruneBackupsLocked(prunedPaths);
                }
                else if (stored.IsAutoSave && !string.IsNullOrEmpty(stored.RunId))
                {
                    PruneAutoSavesLocked(stored.RunId, prunedPaths);
                }

                SaveIndexLocked();
                _version++;
                result = stored.Clone();
            }

            for (int i = 0; i < prunedPaths.Count; i++) SafeDeleteFile(prunedPaths[i]);
            return result;
        }

        private void PruneAutoSavesLocked(string runId, List<string> deletedPaths)
        {
            int keep = Math.Max(1, _config.AutoSaveLimitPerRun);
            int seen = 0;
            for (int i = 0; i < _index.Slots.Count; i++)
            {
                SlotRecord s = _index.Slots[i];
                if (!s.IsAutoSave || s.IsProtected || !string.Equals(s.RunId, runId, StringComparison.Ordinal))
                {
                    continue;
                }
                seen++;
                if (seen > keep)
                {
                    deletedPaths.Add(GetSlotPathLocked(s));
                    _index.Slots.RemoveAt(i);
                    i--;
                }
            }
        }

        private void PruneBackupsLocked(List<string> deletedPaths)
        {
            int keep = Math.Max(1, _config.BackupLimit);
            int seen = 0;
            for (int i = 0; i < _index.Slots.Count; i++)
            {
                SlotRecord s = _index.Slots[i];
                if (!s.IsBackup) continue;
                seen++;
                if (seen > keep)
                {
                    if (string.Equals(_index.LastRestoreBackupId, s.Id, StringComparison.Ordinal))
                    {
                        _index.LastRestoreBackupId = "";
                    }
                    deletedPaths.Add(GetSlotPathLocked(s));
                    _index.Slots.RemoveAt(i);
                    i--;
                }
            }
        }

        private void LoadConfigLocked()
        {
            try
            {
                if (File.Exists(_configPath))
                {
                    ManagerConfig parsed = JsonConvert.DeserializeObject<ManagerConfig>(File.ReadAllText(_configPath));
                    if (parsed != null)
                    {
                        parsed.Normalize();
                        _config = parsed;
                        return;
                    }
                }
            }
            catch
            {
            }
            _config = new ManagerConfig();
            ArchiveCodec.WriteAtomicText(_configPath, ArchiveCodec.SerializeIndented(_config));
        }

        private void LoadOrRebuildIndexLocked()
        {
            LoadOrRebuildIndexLocked(false);
        }

        private void LoadOrRebuildIndexLocked(bool forceScan)
        {
            SaveIndex loaded = null;
            if (!forceScan && File.Exists(_indexPath))
            {
                try
                {
                    loaded = JsonConvert.DeserializeObject<SaveIndex>(File.ReadAllText(_indexPath));
                }
                catch
                {
                    loaded = null;
                }
            }

            if (loaded != null && loaded.Slots != null)
            {
                _index = loaded;
                SortSlotsLocked();
                return;
            }

            string prevLastBackup = _index == null ? "" : (_index.LastRestoreBackupId ?? "");
            SaveIndex rebuilt = new SaveIndex();
            rebuilt.LastRestoreBackupId = prevLastBackup;
            ScanArchiveFolderLocked(_archivesDir, false, rebuilt.Slots);
            ScanArchiveFolderLocked(_backupsDir, true, rebuilt.Slots);
            _index = rebuilt;
            SortSlotsLocked();
            SaveIndexLocked();
        }

        private void ScanArchiveFolderLocked(string folder, bool isBackup, List<SlotRecord> output)
        {
            if (!Directory.Exists(folder)) return;
            string[] files = Directory.GetFiles(folder, "*" + ArchiveCodec.ArchiveExtension);
            for (int i = 0; i < files.Length; i++)
            {
                try
                {
                    ArchiveEnvelope env = ArchiveCodec.ReadArchive(files[i], null);
                    SlotRecord rec = env.Record ?? new SlotRecord();
                    rec.FileName = Path.GetFileName(files[i]);
                    if (string.IsNullOrEmpty(rec.Id)) rec.Id = Path.GetFileNameWithoutExtension(files[i]);
                    rec.IsBackup = isBackup;
                    if (string.IsNullOrEmpty(rec.CreatedUtc))
                    {
                        rec.CreatedUtc = File.GetCreationTimeUtc(files[i]).ToString("o");
                    }
                    output.Add(rec);
                }
                catch
                {
                }
            }
        }

        private void SaveIndexLocked()
        {
            ArchiveCodec.WriteAtomicText(_indexPath, ArchiveCodec.SerializeIndented(_index));
        }

        private void SyncArchiveRecordLocked(SlotRecord slot)
        {
            string fullPath = GetSlotPathLocked(slot);
            if (!File.Exists(fullPath)) return;
            ArchiveEnvelope envelope = ArchiveCodec.ReadArchive(fullPath, slot.PayloadSha256);
            envelope.Record = slot.Clone();
            string sha256;
            long rawBytes;
            long gzBytes;
            ArchiveCodec.WriteArchive(fullPath, envelope, out sha256, out rawBytes, out gzBytes);
            slot.PayloadSha256 = sha256;
            slot.UncompressedBytes = rawBytes;
            slot.CompressedBytes = gzBytes;
        }

        private void SortSlotsLocked()
        {
            _index.Slots.Sort(delegate(SlotRecord a, SlotRecord b)
            {
                return string.CompareOrdinal(b.CreatedUtc ?? "", a.CreatedUtc ?? "");
            });
        }

        private int FindIndexLocked(string id)
        {
            if (string.IsNullOrEmpty(id)) return -1;
            for (int i = 0; i < _index.Slots.Count; i++)
            {
                if (string.Equals(_index.Slots[i].Id, id, StringComparison.Ordinal)) return i;
            }
            return -1;
        }

        private string GetSlotPath(SlotRecord slot)
        {
            lock (_sync) { return GetSlotPathLocked(slot); }
        }

        private string GetSlotPathLocked(SlotRecord slot)
        {
            ArchiveCodec.ValidateSafeFileName(slot.FileName);
            return Path.Combine(slot.IsBackup ? _backupsDir : _archivesDir, slot.FileName);
        }

        private string AllocateId(bool isBackup)
        {
            string stamp = (isBackup ? "bak_" : "sav_") + DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff");
            string candidate = stamp;
            int suffix = 1;
            lock (_sync)
            {
                while (FindIndexLocked(candidate) >= 0)
                {
                    candidate = stamp + "_" + suffix.ToString();
                    suffix++;
                }
            }
            return candidate;
        }

        private void EnsureIdleOrThrow()
        {
            _writeQueue.Flush(5000);
        }

        private void PostToMain(Action action)
        {
            if (action == null) return;
            if (_dispatchToMain != null) _dispatchToMain(action);
            else action();
        }

        private static string SanitizeId(string raw)
        {
            char[] invalid = Path.GetInvalidFileNameChars();
            string result = raw;
            for (int i = 0; i < invalid.Length; i++) result = result.Replace(invalid[i], '_');
            return result.Replace('.', '_').Replace(':', '_');
        }

        private static string SanitizeFileSegment(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "dreamtrace";
            string s = raw.Trim();
            char[] invalid = Path.GetInvalidFileNameChars();
            for (int i = 0; i < invalid.Length; i++) s = s.Replace(invalid[i], '_');
            s = s.Replace(' ', '_');
            if (s.Length > 32) s = s.Substring(0, 32);
            return s;
        }

        private static void SafeDeleteFile(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch
            {
            }
        }

        public void Dispose()
        {
            _writeQueue.Flush(5000);
            _writeQueue.Dispose();
        }
    }
}
