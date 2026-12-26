using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Newtonsoft.Json;

namespace ShapeOfDreamsStarChart.Core
{
    public sealed class PresetLibraryDocument
    {
        public int SchemaVersion = 1;
        public List<LobbyPresetData> Presets = new List<LobbyPresetData>();
        // HeroKey -> up to 5 custom display labels for vanilla slots A..E (stored purely in StarChart JSON!)
        public Dictionary<string, string[]> VanillaSlotAliases =
            new Dictionary<string, string[]>(StringComparer.Ordinal);
    }

    /// <summary>
    /// Cross-Save-safe unlimited preset repository stored in atomic presets.json + presets.json.bak.
    /// Never writes into DewProfile; manages unlimited presets, A-E custom labels, and transactional Undo.
    /// </summary>
    public sealed class PresetStore : IDisposable
    {
        public const int MaxPresetCount = 500;
        public const int VanillaSlotCount = 5;
        private const string PresetsFileName = "presets.json";

        private readonly object _sync = new object();
        private readonly BackgroundWriteQueue _writeQueue = new BackgroundWriteQueue("StarChartPresetIO");
        private readonly UTF8Encoding _utf8 = new UTF8Encoding(false);

        private string _rootDir = string.Empty;
        private string _presetsPath = string.Empty;
        private PresetLibraryDocument _doc = new PresetLibraryDocument();
        private UndoLobbySnapshot _lastUndo;
        private int _version;

        public bool RecoveredFromBackup { get; private set; }
        public string LastError { get; private set; }

        public int Version
        {
            get { lock (_sync) { return _version; } }
        }

        public int Count
        {
            get { lock (_sync) { return _doc.Presets.Count; } }
        }

        public bool HasUndoSnapshot
        {
            get { lock (_sync) { return _lastUndo != null; } }
        }

        public void BindDirectory(string rootDir)
        {
            if (string.IsNullOrEmpty(rootDir)) throw new ArgumentException("rootDir is required.", "rootDir");
            lock (_sync)
            {
                _rootDir = rootDir;
                _presetsPath = Path.Combine(rootDir, PresetsFileName);
                Directory.CreateDirectory(rootDir);
                LoadLocked();
            }
        }

        public List<LobbyPresetData> GetAllSnapshot(string heroFilter, string searchQuery, string tagFilter)
        {
            lock (_sync)
            {
                List<LobbyPresetData> result = new List<LobbyPresetData>();
                string q = string.IsNullOrWhiteSpace(searchQuery) ? string.Empty : searchQuery.Trim();
                string tag = string.IsNullOrWhiteSpace(tagFilter) ? string.Empty : tagFilter.Trim();

                for (int i = 0; i < _doc.Presets.Count; i++)
                {
                    LobbyPresetData p = _doc.Presets[i];
                    if (p == null) continue;
                    if (!string.IsNullOrEmpty(heroFilter) &&
                        !string.Equals(p.HeroKey, heroFilter, StringComparison.Ordinal))
                    {
                        continue;
                    }
                    if (!string.IsNullOrEmpty(tag) && !HasTag(p, tag))
                    {
                        continue;
                    }
                    if (!string.IsNullOrEmpty(q) && !MatchesSearch(p, q))
                    {
                        continue;
                    }
                    result.Add(p.Clone());
                }

                result.Sort(ComparePresets);
                return result;
            }
        }

        public LobbyPresetData GetById(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            lock (_sync)
            {
                for (int i = 0; i < _doc.Presets.Count; i++)
                {
                    if (string.Equals(_doc.Presets[i].Id, id, StringComparison.Ordinal))
                    {
                        return _doc.Presets[i].Clone();
                    }
                }
                return null;
            }
        }

        public LobbyPresetData SaveOrUpdate(LobbyPresetData input)
        {
            if (input == null) throw new ArgumentNullException("input");
            LobbyPresetData copy = input.Clone();
            copy.EnsureLists();
            long now = NowUnix();

            lock (_sync)
            {
                if (string.IsNullOrEmpty(copy.Id))
                {
                    copy.Id = Guid.NewGuid().ToString("N");
                    copy.CreatedUnix = now;
                }
                if (copy.CreatedUnix <= 0) copy.CreatedUnix = now;
                copy.UpdatedUnix = now;
                if (string.IsNullOrWhiteSpace(copy.Name)) copy.Name = copy.HeroKey;
                if (copy.Name.Length > BuildCodeCodec.MaxTitleChars)
                {
                    copy.Name = copy.Name.Substring(0, BuildCodeCodec.MaxTitleChars);
                }

                int existingIdx = FindIndexLocked(copy.Id);
                if (existingIdx >= 0)
                {
                    _doc.Presets[existingIdx] = copy;
                }
                else
                {
                    if (_doc.Presets.Count >= MaxPresetCount)
                    {
                        throw new InvalidOperationException("Preset limit reached (" + MaxPresetCount + ").");
                    }
                    _doc.Presets.Add(copy);
                }
                _version++;
                ScheduleSaveLocked();
                return copy.Clone();
            }
        }

        public LobbyPresetData Duplicate(string id, string newName)
        {
            lock (_sync)
            {
                int idx = FindIndexLocked(id);
                if (idx < 0) return null;
                if (_doc.Presets.Count >= MaxPresetCount) return null;
                LobbyPresetData copy = _doc.Presets[idx].Clone();
                copy.Id = Guid.NewGuid().ToString("N");
                copy.Name = string.IsNullOrWhiteSpace(newName) ? (copy.Name + " (Copy)") : newName.Trim();
                if (copy.Name.Length > BuildCodeCodec.MaxTitleChars)
                {
                    copy.Name = copy.Name.Substring(0, BuildCodeCodec.MaxTitleChars);
                }
                long now = NowUnix();
                copy.CreatedUnix = now;
                copy.UpdatedUnix = now;
                copy.Favorite = false;
                _doc.Presets.Add(copy);
                _version++;
                ScheduleSaveLocked();
                return copy.Clone();
            }
        }

        public bool Rename(string id, string newName)
        {
            if (string.IsNullOrWhiteSpace(newName)) return false;
            lock (_sync)
            {
                int idx = FindIndexLocked(id);
                if (idx < 0) return false;
                string trimmed = newName.Trim();
                if (trimmed.Length > BuildCodeCodec.MaxTitleChars)
                {
                    trimmed = trimmed.Substring(0, BuildCodeCodec.MaxTitleChars);
                }
                _doc.Presets[idx].Name = trimmed;
                _doc.Presets[idx].UpdatedUnix = NowUnix();
                _version++;
                ScheduleSaveLocked();
                return true;
            }
        }

        public bool ToggleFavorite(string id)
        {
            lock (_sync)
            {
                int idx = FindIndexLocked(id);
                if (idx < 0) return false;
                _doc.Presets[idx].Favorite = !_doc.Presets[idx].Favorite;
                _doc.Presets[idx].UpdatedUnix = NowUnix();
                _version++;
                ScheduleSaveLocked();
                return true;
            }
        }

        public bool Delete(string id)
        {
            lock (_sync)
            {
                int idx = FindIndexLocked(id);
                if (idx < 0) return false;
                _doc.Presets.RemoveAt(idx);
                _version++;
                ScheduleSaveLocked();
                return true;
            }
        }

        public string GetVanillaSlotAlias(string heroKey, int slotIndex)
        {
            if (string.IsNullOrEmpty(heroKey) || slotIndex < 0 || slotIndex >= VanillaSlotCount) return string.Empty;
            lock (_sync)
            {
                string[] arr;
                if (_doc.VanillaSlotAliases.TryGetValue(heroKey, out arr) && arr != null && slotIndex < arr.Length)
                {
                    return arr[slotIndex] ?? string.Empty;
                }
                return string.Empty;
            }
        }

        public void SetVanillaSlotAlias(string heroKey, int slotIndex, string alias)
        {
            if (string.IsNullOrEmpty(heroKey) || slotIndex < 0 || slotIndex >= VanillaSlotCount) return;
            lock (_sync)
            {
                string[] arr;
                if (!_doc.VanillaSlotAliases.TryGetValue(heroKey, out arr) || arr == null || arr.Length != VanillaSlotCount)
                {
                    arr = new string[VanillaSlotCount];
                    _doc.VanillaSlotAliases[heroKey] = arr;
                }
                string clean = string.IsNullOrWhiteSpace(alias) ? string.Empty : alias.Trim();
                if (clean.Length > 24) clean = clean.Substring(0, 24);
                arr[slotIndex] = clean;
                _version++;
                ScheduleSaveLocked();
            }
        }

        public void StoreUndoSnapshot(UndoLobbySnapshot snapshot)
        {
            lock (_sync)
            {
                _lastUndo = snapshot;
                _version++;
            }
        }

        public UndoLobbySnapshot PeekUndoSnapshot()
        {
            lock (_sync)
            {
                return _lastUndo;
            }
        }

        public UndoLobbySnapshot PopUndoSnapshot()
        {
            lock (_sync)
            {
                UndoLobbySnapshot snap = _lastUndo;
                _lastUndo = null;
                _version++;
                return snap;
            }
        }

        public bool Flush(int timeoutMs)
        {
            return _writeQueue.Flush(timeoutMs);
        }

        public void SaveSync()
        {
            string json;
            string path;
            lock (_sync)
            {
                if (string.IsNullOrEmpty(_presetsPath)) return;
                json = JsonConvert.SerializeObject(_doc, Formatting.Indented);
                path = _presetsPath;
            }
            WriteAtomic(path, json);
        }

        private void LoadLocked()
        {
            RecoveredFromBackup = false;
            LastError = string.Empty;
            _doc = new PresetLibraryDocument();

            if (TryLoadFile(_presetsPath, out _doc))
            {
                SanitizeLoadedDocLocked();
                _version++;
                return;
            }

            string bakPath = _presetsPath + ".bak";
            if (File.Exists(bakPath) && TryLoadFile(bakPath, out _doc))
            {
                RecoveredFromBackup = true;
                SanitizeLoadedDocLocked();
                _version++;
                ScheduleSaveLocked();
                return;
            }

            _doc = new PresetLibraryDocument();
            _version++;
        }

        private bool TryLoadFile(string path, out PresetLibraryDocument doc)
        {
            doc = null;
            if (!File.Exists(path)) return false;
            try
            {
                string json = File.ReadAllText(path, _utf8);
                if (string.IsNullOrWhiteSpace(json)) return false;
                PresetLibraryDocument parsed = JsonConvert.DeserializeObject<PresetLibraryDocument>(json);
                if (parsed == null) return false;
                doc = parsed;
                return true;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                return false;
            }
        }

        private void SanitizeLoadedDocLocked()
        {
            if (_doc == null) _doc = new PresetLibraryDocument();
            if (_doc.Presets == null) _doc.Presets = new List<LobbyPresetData>();
            if (_doc.VanillaSlotAliases == null)
            {
                _doc.VanillaSlotAliases = new Dictionary<string, string[]>(StringComparer.Ordinal);
            }
            for (int i = _doc.Presets.Count - 1; i >= 0; i--)
            {
                LobbyPresetData p = _doc.Presets[i];
                if (p == null || string.IsNullOrEmpty(p.HeroKey))
                {
                    _doc.Presets.RemoveAt(i);
                    continue;
                }
                p.EnsureLists();
                if (string.IsNullOrEmpty(p.Id)) p.Id = Guid.NewGuid().ToString("N");
            }
        }

        private void ScheduleSaveLocked()
        {
            if (string.IsNullOrEmpty(_presetsPath)) return;
            string json = JsonConvert.SerializeObject(_doc, Formatting.Indented);
            string path = _presetsPath;
            _writeQueue.Enqueue(
                delegate { WriteAtomic(path, json); },
                delegate(Exception ex) { LastError = ex.Message; });
        }

        private void WriteAtomic(string targetPath, string json)
        {
            string dir = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string tmpPath = targetPath + ".tmp";
            string bakPath = targetPath + ".bak";

            File.WriteAllText(tmpPath, json, _utf8);

            // Verify temp file before rotating primary -> backup
            string verify = File.ReadAllText(tmpPath, _utf8);
            if (string.IsNullOrEmpty(verify))
            {
                throw new IOException("Atomic write verification failed (empty temp file).");
            }

            if (File.Exists(targetPath))
            {
                File.Copy(targetPath, bakPath, true);
                File.Delete(targetPath);
            }
            File.Move(tmpPath, targetPath);
        }

        private int FindIndexLocked(string id)
        {
            if (string.IsNullOrEmpty(id)) return -1;
            for (int i = 0; i < _doc.Presets.Count; i++)
            {
                if (string.Equals(_doc.Presets[i].Id, id, StringComparison.Ordinal)) return i;
            }
            return -1;
        }

        private static bool HasTag(LobbyPresetData p, string tag)
        {
            if (p.Tags == null) return false;
            for (int i = 0; i < p.Tags.Count; i++)
            {
                if (string.Equals(p.Tags[i], tag, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static bool MatchesSearch(LobbyPresetData p, string query)
        {
            if (!string.IsNullOrEmpty(p.Name) && p.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (!string.IsNullOrEmpty(p.HeroKey) && p.HeroKey.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (!string.IsNullOrEmpty(p.Notes) && p.Notes.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (p.Tags != null)
            {
                for (int i = 0; i < p.Tags.Count; i++)
                {
                    if (!string.IsNullOrEmpty(p.Tags[i]) && p.Tags[i].IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private static int ComparePresets(LobbyPresetData a, LobbyPresetData b)
        {
            if (a.Favorite != b.Favorite) return a.Favorite ? -1 : 1;
            int timeCmp = b.UpdatedUnix.CompareTo(a.UpdatedUnix);
            if (timeCmp != 0) return timeCmp;
            return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
        }

        private static long NowUnix()
        {
            DateTime epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            return (long)(DateTime.UtcNow - epoch).TotalSeconds;
        }

        public void Dispose()
        {
            _writeQueue.Flush(2500);
            _writeQueue.Dispose();
        }
    }
}
