using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Newtonsoft.Json;

namespace ShapeOfDreamsStarChart.Core
{
    /// <summary>
    /// Lossless profile-scoped JSONL run archive (bypasses vanilla DewProfile.lastGameResults 20-run pruning).
    /// Supports background append/upsert by RunId, vanilla backfill dedupe, and corrupt-line tolerance.
    /// </summary>
    public sealed class RunHistoryStore : IDisposable
    {
        private const string HistoryFileName = "run-history.jsonl";

        private readonly object _sync = new object();
        private readonly BackgroundWriteQueue _writeQueue = new BackgroundWriteQueue("StarChartHistoryIO");
        private readonly UTF8Encoding _utf8 = new UTF8Encoding(false);
        private readonly List<ArchivedRunRecord> _runs = new List<ArchivedRunRecord>();
        private readonly Dictionary<string, int> _byRunId = new Dictionary<string, int>(StringComparer.Ordinal);

        private string _profileDir = string.Empty;
        private string _historyPath = string.Empty;
        private bool _loaded;
        private int _version;

        public string LastError { get; private set; }
        public int CorruptLinesSkipped { get; private set; }

        public int Version
        {
            get { lock (_sync) { return _version; } }
        }

        public int Count
        {
            get { lock (_sync) { return _runs.Count; } }
        }

        public bool IsLoaded
        {
            get { lock (_sync) { return _loaded; } }
        }

        public void BindProfileDirectory(string rootDir, string profileGuid)
        {
            if (string.IsNullOrEmpty(rootDir)) throw new ArgumentException("rootDir is required.", "rootDir");
            string safeGuid = SanitizeFolderName(string.IsNullOrEmpty(profileGuid) ? "default" : profileGuid);
            string dir = Path.Combine(Path.Combine(rootDir, "profiles"), safeGuid);
            string path = Path.Combine(dir, HistoryFileName);

            lock (_sync)
            {
                if (string.Equals(_historyPath, path, StringComparison.OrdinalIgnoreCase)) return;
                _profileDir = dir;
                _historyPath = path;
                _runs.Clear();
                _byRunId.Clear();
                _loaded = false;
                CorruptLinesSkipped = 0;
                _version++;
            }
        }

        /// <summary>
        /// Lazy-loads the JSONL archive on demand (called only when Career/History opens or before backfill).
        /// Guarantees zero Hero-Select / Title FPS hit.
        /// </summary>
        public void EnsureLoaded()
        {
            lock (_sync)
            {
                if (_loaded || string.IsNullOrEmpty(_historyPath)) return;
                LoadFromDiskLocked();
                _loaded = true;
                _version++;
            }
        }

        public List<ArchivedRunRecord> GetRunsSnapshot()
        {
            EnsureLoaded();
            lock (_sync)
            {
                List<ArchivedRunRecord> copy = new List<ArchivedRunRecord>(_runs);
                copy.Sort(CompareRunsDescending);
                return copy;
            }
        }

        public bool UpsertRun(ArchivedRunRecord record)
        {
            if (record == null || string.IsNullOrEmpty(record.RunId)) return false;
            EnsureLoaded();

            lock (_sync)
            {
                int existingIdx;
                bool existed = _byRunId.TryGetValue(record.RunId, out existingIdx);
                if (existed)
                {
                    // Preserve user favorite & enriched lucid dreams if incoming update omits them
                    ArchivedRunRecord prev = _runs[existingIdx];
                    if (prev != null)
                    {
                        if (prev.Favorite) record.Favorite = true;
                        if ((record.LucidDreams == null || record.LucidDreams.Count == 0) &&
                            prev.LucidDreams != null && prev.LucidDreams.Count > 0)
                        {
                            record.LucidDreams = new List<string>(prev.LucidDreams);
                        }
                        if (string.IsNullOrEmpty(record.LocalDejavuItem) && !string.IsNullOrEmpty(prev.LocalDejavuItem))
                        {
                            record.LocalDejavuItem = prev.LocalDejavuItem;
                        }
                    }
                    _runs[existingIdx] = record;
                    _version++;
                    ScheduleRewriteAllLocked();
                    return true;
                }

                _byRunId[record.RunId] = _runs.Count;
                _runs.Add(record);
                _version++;
                ScheduleAppendLocked(record);
                return true;
            }
        }

        public int BackfillMissing(IList<ArchivedRunRecord> candidates)
        {
            if (candidates == null || candidates.Count == 0) return 0;
            EnsureLoaded();

            List<ArchivedRunRecord> added = new List<ArchivedRunRecord>();
            lock (_sync)
            {
                for (int i = 0; i < candidates.Count; i++)
                {
                    ArchivedRunRecord rec = candidates[i];
                    if (rec == null || string.IsNullOrEmpty(rec.RunId)) continue;
                    if (_byRunId.ContainsKey(rec.RunId)) continue;
                    _byRunId[rec.RunId] = _runs.Count;
                    _runs.Add(rec);
                    added.Add(rec);
                }

                if (added.Count > 0)
                {
                    _version++;
                    ScheduleAppendBatchLocked(added);
                }
            }
            return added.Count;
        }

        public bool ToggleFavorite(string runId)
        {
            if (string.IsNullOrEmpty(runId)) return false;
            EnsureLoaded();
            lock (_sync)
            {
                int idx;
                if (!_byRunId.TryGetValue(runId, out idx)) return false;
                _runs[idx].Favorite = !_runs[idx].Favorite;
                _version++;
                ScheduleRewriteAllLocked();
                return true;
            }
        }

        public bool Flush(int timeoutMs)
        {
            return _writeQueue.Flush(timeoutMs);
        }

        private void LoadFromDiskLocked()
        {
            _runs.Clear();
            _byRunId.Clear();
            CorruptLinesSkipped = 0;

            string loadPath = _historyPath;
            if (!File.Exists(loadPath))
            {
                string bakPath = _historyPath + ".bak";
                if (!File.Exists(bakPath)) return;
                loadPath = bakPath;
            }
            try
            {
                using (StreamReader sr = new StreamReader(loadPath, _utf8))
                {
                    string line;
                    while ((line = sr.ReadLine()) != null)
                    {
                        if (string.IsNullOrWhiteSpace(line)) continue;
                        try
                        {
                            ArchivedRunRecord rec = JsonConvert.DeserializeObject<ArchivedRunRecord>(line);
                            if (rec == null || string.IsNullOrEmpty(rec.RunId))
                            {
                                CorruptLinesSkipped++;
                                continue;
                            }
                            int existingIdx;
                            if (_byRunId.TryGetValue(rec.RunId, out existingIdx))
                            {
                                _runs[existingIdx] = rec;
                            }
                            else
                            {
                                _byRunId[rec.RunId] = _runs.Count;
                                _runs.Add(rec);
                            }
                        }
                        catch
                        {
                            CorruptLinesSkipped++;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
            }
        }

        private void ScheduleAppendLocked(ArchivedRunRecord record)
        {
            if (string.IsNullOrEmpty(_historyPath)) return;
            string line = JsonConvert.SerializeObject(record, Formatting.None) + "\n";
            string dir = _profileDir;
            string path = _historyPath;
            _writeQueue.Enqueue(
                delegate
                {
                    Directory.CreateDirectory(dir);
                    File.AppendAllText(path, line, _utf8);
                },
                delegate(Exception ex) { LastError = ex.Message; });
        }

        private void ScheduleAppendBatchLocked(List<ArchivedRunRecord> batch)
        {
            if (string.IsNullOrEmpty(_historyPath) || batch.Count == 0) return;
            StringBuilder sb = new StringBuilder(batch.Count * 512);
            for (int i = 0; i < batch.Count; i++)
            {
                sb.Append(JsonConvert.SerializeObject(batch[i], Formatting.None)).Append('\n');
            }
            string payload = sb.ToString();
            string dir = _profileDir;
            string path = _historyPath;
            _writeQueue.Enqueue(
                delegate
                {
                    Directory.CreateDirectory(dir);
                    File.AppendAllText(path, payload, _utf8);
                },
                delegate(Exception ex) { LastError = ex.Message; });
        }

        private void ScheduleRewriteAllLocked()
        {
            if (string.IsNullOrEmpty(_historyPath)) return;
            StringBuilder sb = new StringBuilder(_runs.Count * 512);
            for (int i = 0; i < _runs.Count; i++)
            {
                sb.Append(JsonConvert.SerializeObject(_runs[i], Formatting.None)).Append('\n');
            }
            string payload = sb.ToString();
            string dir = _profileDir;
            string path = _historyPath;
            _writeQueue.Enqueue(
                delegate
                {
                    Directory.CreateDirectory(dir);
                    string tmp = path + ".tmp";
                    string bak = path + ".bak";
                    File.WriteAllText(tmp, payload, _utf8);
                    if (File.Exists(path))
                    {
                        File.Copy(path, bak, true);
                        File.Delete(path);
                    }
                    File.Move(tmp, path);
                },
                delegate(Exception ex) { LastError = ex.Message; });
        }

        private static int CompareRunsDescending(ArchivedRunRecord a, ArchivedRunRecord b)
        {
            int cmp = b.StartTimestamp.CompareTo(a.StartTimestamp);
            if (cmp != 0) return cmp;
            return string.Compare(b.RunId, a.RunId, StringComparison.Ordinal);
        }

        private static string SanitizeFolderName(string raw)
        {
            StringBuilder sb = new StringBuilder(raw.Length);
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '-' || c == '_')
                {
                    sb.Append(c);
                }
            }
            string s = sb.ToString();
            return string.IsNullOrEmpty(s) ? "default" : s;
        }

        public void Dispose()
        {
            _writeQueue.Flush(2500);
            _writeQueue.Dispose();
        }
    }
}
