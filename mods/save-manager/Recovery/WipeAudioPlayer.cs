using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;
using ShapeOfDreamsSaveManager.Core;

namespace ShapeOfDreamsSaveManager.Recovery
{
    public enum WipeAudioCue
    {
        CountdownBgm = 0,
        TickNormal = 1,
        TickUrgent = 2,
        VoteContinue = 3,
        VoteGiveUp = 4,
        VotePass = 5,
        VoteFail = 6
    }

    internal sealed class WipeAudioPlayer : IDisposable
    {
        private sealed class CueSlot
        {
            internal readonly WipeAudioCue Cue;
            internal readonly string Basename;
            internal AudioClip Clip;
            internal string LoadedPath = "";
            internal DateTime LoadedLastWriteUtc = DateTime.MinValue;
            internal string LoadingPath = "";
            internal DateTime LoadingLastWriteUtc = DateTime.MinValue;
            internal bool IsLoading;
            internal string LastError = "";

            internal CueSlot(WipeAudioCue cue, string basename)
            {
                Cue = cue;
                Basename = basename;
            }
        }

        private static readonly string[] SupportedExtensions = new string[] { ".ogg", ".wav", ".mp3" };
        private static readonly UnityEngine.AudioType[] SupportedAudioTypes = new UnityEngine.AudioType[]
        {
            UnityEngine.AudioType.OGGVORBIS,
            UnityEngine.AudioType.WAV,
            UnityEngine.AudioType.MPEG
        };

        private readonly MonoBehaviour _coroutineHost;
        private readonly ArchiveStore _store;
        private readonly Dictionary<WipeAudioCue, CueSlot> _slots = new Dictionary<WipeAudioCue, CueSlot>();

        private string _modDirectory;
        private GameObject _audioRoot;
        private AudioSource _musicSource;
        private AudioSource _sfxSource;
        private bool _wantMusicPlaying;
        private bool _musicConfigEnabled = true;
        private bool _isMusicMuted;
        private bool _disposed;

        internal WipeAudioPlayer(MonoBehaviour coroutineHost, ArchiveStore store, string modDirectory)
        {
            _coroutineHost = coroutineHost;
            _store = store;
            _modDirectory = modDirectory ?? "";

            RegisterCue(WipeAudioCue.CountdownBgm, "countdown-bgm");
            RegisterCue(WipeAudioCue.TickNormal, "tick-normal");
            RegisterCue(WipeAudioCue.TickUrgent, "tick-urgent");
            RegisterCue(WipeAudioCue.VoteContinue, "vote-continue");
            RegisterCue(WipeAudioCue.VoteGiveUp, "vote-giveup");
            RegisterCue(WipeAudioCue.VotePass, "vote-pass");
            RegisterCue(WipeAudioCue.VoteFail, "vote-fail");
        }

        internal bool IsMusicMuted
        {
            get { return _isMusicMuted; }
        }

        internal bool IsMusicPlaying
        {
            get { return !_disposed && _wantMusicPlaying && _musicConfigEnabled && !_isMusicMuted && _musicSource != null && _musicSource.isPlaying; }
        }

        internal int LoadedClipCount
        {
            get
            {
                int count = 0;
                foreach (KeyValuePair<WipeAudioCue, CueSlot> pair in _slots)
                {
                    if (pair.Value.Clip != null) count++;
                }
                return count;
            }
        }

        internal bool HasClipLoaded(WipeAudioCue cue)
        {
            CueSlot slot;
            return _slots.TryGetValue(cue, out slot) && slot.Clip != null;
        }

        internal string GetLoadedPath(WipeAudioCue cue)
        {
            CueSlot slot;
            return _slots.TryGetValue(cue, out slot) ? (slot.LoadedPath ?? "") : "";
        }

        internal string GetLastError(WipeAudioCue cue)
        {
            CueSlot slot;
            return _slots.TryGetValue(cue, out slot) ? (slot.LastError ?? "") : "";
        }

        internal void SetModDirectory(string modDirectory)
        {
            if (_disposed) return;
            string next = modDirectory ?? "";
            if (!string.Equals(_modDirectory, next, StringComparison.OrdinalIgnoreCase))
            {
                _modDirectory = next;
                PreloadAll();
            }
        }

        internal void PreloadAll()
        {
            if (_disposed || _coroutineHost == null) return;
            foreach (KeyValuePair<WipeAudioCue, CueSlot> pair in _slots)
            {
                RefreshCueIfChanged(pair.Value);
            }
        }

        internal void StartMusic(bool enabledByConfig)
        {
            if (_disposed) return;
            PreloadAll();
            _wantMusicPlaying = true;
            _musicConfigEnabled = enabledByConfig;
            SyncMusicPlayback();
        }

        internal void StopMusic()
        {
            _wantMusicPlaying = false;
            if (_musicSource != null && _musicSource.isPlaying)
            {
                _musicSource.Stop();
            }
        }

        internal void SetMusicMuted(bool muted, bool enabledByConfig)
        {
            if (_disposed) return;
            _isMusicMuted = muted;
            _musicConfigEnabled = enabledByConfig;
            SyncMusicPlayback();
        }

        internal void UpdateMusicVolume(bool enabledByConfig)
        {
            if (_disposed) return;
            _musicConfigEnabled = enabledByConfig;
            SyncMusicPlayback();
        }

        internal void PlaySfx(WipeAudioCue cue, bool enabledByConfig)
        {
            if (_disposed || !enabledByConfig) return;
            CueSlot slot;
            if (!_slots.TryGetValue(cue, out slot)) return;
            RefreshCueIfChanged(slot);
            if (slot.Clip == null) return;

            EnsureAudioSources();
            if (_sfxSource == null) return;

            float vol = ReadSfxVolume();
            if (vol <= 0.0001f) return;
            _sfxSource.PlayOneShot(slot.Clip, vol);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _wantMusicPlaying = false;

            if (_musicSource != null)
            {
                try { _musicSource.Stop(); }
                catch { }
            }
            if (_sfxSource != null)
            {
                try { _sfxSource.Stop(); }
                catch { }
            }

            foreach (KeyValuePair<WipeAudioCue, CueSlot> pair in _slots)
            {
                CueSlot slot = pair.Value;
                if (slot.Clip != null)
                {
                    try { UnityEngine.Object.Destroy(slot.Clip); }
                    catch { }
                    slot.Clip = null;
                }
                slot.LoadedPath = "";
                slot.LoadingPath = "";
                slot.IsLoading = false;
            }

            if (_audioRoot != null)
            {
                try { UnityEngine.Object.Destroy(_audioRoot); }
                catch { }
                _audioRoot = null;
                _musicSource = null;
                _sfxSource = null;
            }
        }

        private void RegisterCue(WipeAudioCue cue, string basename)
        {
            _slots[cue] = new CueSlot(cue, basename);
        }

        private void EnsureAudioSources()
        {
            if (_disposed || _audioRoot != null) return;
            _audioRoot = new GameObject("DreamtraceWipeAudio");
            if (_coroutineHost != null && _coroutineHost.transform != null)
            {
                _audioRoot.transform.SetParent(_coroutineHost.transform, false);
            }
            else
            {
                UnityEngine.Object.DontDestroyOnLoad(_audioRoot);
            }

            _musicSource = _audioRoot.AddComponent<AudioSource>();
            _musicSource.playOnAwake = false;
            _musicSource.loop = true;
            _musicSource.spatialBlend = 0f;
            _musicSource.ignoreListenerPause = true;

            _sfxSource = _audioRoot.AddComponent<AudioSource>();
            _sfxSource.playOnAwake = false;
            _sfxSource.loop = false;
            _sfxSource.spatialBlend = 0f;
            _sfxSource.ignoreListenerPause = true;
        }

        private void SyncMusicPlayback()
        {
            if (_disposed) return;
            bool shouldPlay = _wantMusicPlaying && _musicConfigEnabled && !_isMusicMuted;
            if (!shouldPlay)
            {
                if (_musicSource != null && _musicSource.isPlaying)
                {
                    _musicSource.Stop();
                }
                return;
            }

            CueSlot bgmSlot;
            if (!_slots.TryGetValue(WipeAudioCue.CountdownBgm, out bgmSlot) || bgmSlot.Clip == null)
            {
                return;
            }

            EnsureAudioSources();
            if (_musicSource == null) return;

            float vol = ReadMusicVolume();
            _musicSource.volume = vol;
            _musicSource.mute = (vol <= 0.0001f);
            if (!ReferenceEquals(_musicSource.clip, bgmSlot.Clip))
            {
                _musicSource.clip = bgmSlot.Clip;
            }
            if (!_musicSource.isPlaying)
            {
                _musicSource.Play();
            }
        }

        private void RefreshCueIfChanged(CueSlot slot)
        {
            if (_disposed || slot == null || _coroutineHost == null) return;

            UnityEngine.AudioType audioType;
            string resolvedPath = ResolveCueFilePath(slot.Basename, out audioType);
            if (string.IsNullOrEmpty(resolvedPath))
            {
                if (slot.Clip != null)
                {
                    if (slot.Cue == WipeAudioCue.CountdownBgm && _musicSource != null)
                    {
                        _musicSource.Stop();
                        _musicSource.clip = null;
                    }
                    try { UnityEngine.Object.Destroy(slot.Clip); }
                    catch { }
                    slot.Clip = null;
                }
                slot.LoadedPath = "";
                slot.LoadedLastWriteUtc = DateTime.MinValue;
                slot.LastError = "";
                return;
            }

            DateTime lastWriteUtc = SafeGetLastWriteUtc(resolvedPath);
            if (string.Equals(slot.LoadedPath, resolvedPath, StringComparison.OrdinalIgnoreCase) &&
                slot.LoadedLastWriteUtc == lastWriteUtc &&
                slot.Clip != null)
            {
                return;
            }
            if (slot.IsLoading &&
                string.Equals(slot.LoadingPath, resolvedPath, StringComparison.OrdinalIgnoreCase) &&
                slot.LoadingLastWriteUtc == lastWriteUtc)
            {
                return;
            }

            slot.IsLoading = true;
            slot.LoadingPath = resolvedPath;
            slot.LoadingLastWriteUtc = lastWriteUtc;
            _coroutineHost.StartCoroutine(LoadClipRoutine(slot, resolvedPath, audioType, lastWriteUtc));
        }

        private IEnumerator LoadClipRoutine(CueSlot slot, string filePath, UnityEngine.AudioType audioType, DateTime lastWriteUtc)
        {
            string uri;
            try
            {
                uri = new Uri(Path.GetFullPath(filePath)).AbsoluteUri;
            }
            catch (Exception ex)
            {
                slot.IsLoading = false;
                slot.LastError = ex.Message;
                Debug.LogWarning("[Dreamtrace] Invalid audio URI (" + filePath + "): " + ex.Message);
                yield break;
            }

            using (UnityWebRequest req = UnityWebRequestMultimedia.GetAudioClip(uri, audioType))
            {
                yield return req.SendWebRequest();

                slot.IsLoading = false;
                if (_disposed) yield break;

                if (req.result != UnityWebRequest.Result.Success)
                {
                    slot.LastError = req.error ?? req.result.ToString();
                    Debug.LogWarning("[Dreamtrace] Failed to load audio cue '" + slot.Basename + "' from " + filePath + ": " + slot.LastError);
                    yield break;
                }

                AudioClip clip = null;
                try
                {
                    clip = DownloadHandlerAudioClip.GetContent(req);
                }
                catch (Exception ex)
                {
                    slot.LastError = ex.Message;
                    Debug.LogWarning("[Dreamtrace] Failed to decode audio cue '" + slot.Basename + "' from " + filePath + ": " + ex.Message);
                    yield break;
                }

                if (clip == null)
                {
                    slot.LastError = "Decoded AudioClip was null.";
                    yield break;
                }

                clip.name = "Dreamtrace_" + slot.Basename;
                if (slot.Clip != null)
                {
                    if (slot.Cue == WipeAudioCue.CountdownBgm && _musicSource != null && ReferenceEquals(_musicSource.clip, slot.Clip))
                    {
                        _musicSource.Stop();
                        _musicSource.clip = null;
                    }
                    try { UnityEngine.Object.Destroy(slot.Clip); }
                    catch { }
                }

                slot.Clip = clip;
                slot.LoadedPath = filePath;
                slot.LoadedLastWriteUtc = lastWriteUtc;
                slot.LastError = "";

                if (slot.Cue == WipeAudioCue.CountdownBgm && _wantMusicPlaying)
                {
                    SyncMusicPlayback();
                }
            }
        }

        private string ResolveCueFilePath(string basename, out UnityEngine.AudioType audioType)
        {
            audioType = UnityEngine.AudioType.UNKNOWN;

            // Tier 1: User override folder (QuickSave/Dreamtrace/audio/) — survives Steam Workshop updates.
            string userRoot = _store == null ? "" : _store.RootDirectory;
            if (!string.IsNullOrEmpty(userRoot))
            {
                string userAudioDir = Path.Combine(userRoot, "audio");
                string found = FindCueInDirectory(userAudioDir, basename, out audioType);
                if (!string.IsNullOrEmpty(found)) return found;
            }

            // Tier 2: Bundled mod audio folder (Mods/ShapeOfDreamsSaveManager/audio/).
            if (!string.IsNullOrEmpty(_modDirectory))
            {
                string bundledAudioDir = Path.Combine(_modDirectory, "audio");
                string found = FindCueInDirectory(bundledAudioDir, basename, out audioType);
                if (!string.IsNullOrEmpty(found)) return found;
            }

            return null;
        }

        private static string FindCueInDirectory(string directory, string basename, out UnityEngine.AudioType audioType)
        {
            audioType = UnityEngine.AudioType.UNKNOWN;
            if (string.IsNullOrEmpty(directory)) return null;
            try
            {
                if (!Directory.Exists(directory)) return null;
                for (int i = 0; i < SupportedExtensions.Length; i++)
                {
                    string candidate = Path.Combine(directory, basename + SupportedExtensions[i]);
                    if (File.Exists(candidate))
                    {
                        audioType = SupportedAudioTypes[i];
                        return candidate;
                    }
                }
            }
            catch
            {
            }
            return null;
        }

        private static DateTime SafeGetLastWriteUtc(string path)
        {
            try
            {
                return File.GetLastWriteTimeUtc(path);
            }
            catch
            {
                return DateTime.MinValue;
            }
        }

        private static float ReadMusicVolume()
        {
            try
            {
                DewAudioSettings_User audio = DewSave.profileMain == null ? null : DewSave.profileMain.audio;
                if (audio == null) return 0.7f;
                return Mathf.Clamp01(audio.masterVolume) * Mathf.Clamp01(audio.musicVolume);
            }
            catch
            {
                return 0.7f;
            }
        }

        private static float ReadSfxVolume()
        {
            try
            {
                DewAudioSettings_User audio = DewSave.profileMain == null ? null : DewSave.profileMain.audio;
                if (audio == null) return 0.7f;
                return Mathf.Clamp01(audio.masterVolume) * Mathf.Clamp01(audio.sfxVolume);
            }
            catch
            {
                return 0.7f;
            }
        }
    }
}
