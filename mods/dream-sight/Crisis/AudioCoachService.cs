using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;
using ShapeOfDreamsDreamSight.Core;
using UObject = UnityEngine.Object;

namespace ShapeOfDreamsDreamSight.Crisis
{
    /// <summary>
    /// Zero-AssetBundle Audio Coach service:
    /// - Tier 1: Optional user drop-in override files (<persistentDataPath>/ShapeOfDreamsDreamSight/audio/<cue>.{ogg,wav,mp3})
    ///   loaded asynchronously via UnityWebRequestMultimedia.GetAudioClip (hot-reloaded on file change).
    /// - Tier 2: Built-in pure-C# procedural 44.1kHz PCM AudioClips synthesized via AudioSynthCore (zero external files needed!).
    /// Respects DewSave.profileMain.audio.{masterVolume, sfxVolume}, per-cue toggles, and anti-spam cooldowns.
    /// </summary>
    internal sealed class AudioCoachService : IDisposable
    {
        private sealed class CueSlot
        {
            public CrisisAudioCue Cue;
            public string Basename;
            public AudioClip SynthClip;
            public AudioClip CustomClip;
            public string LoadedPath;
            public DateTime LoadedLastWriteUtc;
            public bool IsLoading;
            public string LastError;

            public AudioClip EffectiveClip
            {
                get { return CustomClip != null ? CustomClip : SynthClip; }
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
        private readonly Func<DreamSightConfig> _configProvider;
        private readonly string _userDataDir;
        private readonly string _modDir;
        private readonly AudioCooldownGate _cooldownGate = new AudioCooldownGate();
        private readonly Dictionary<CrisisAudioCue, CueSlot> _slots = new Dictionary<CrisisAudioCue, CueSlot>();

        private GameObject _audioRoot;
        private AudioSource _sfxSource;
        private bool _disposed;

        public string UserAudioDirectory
        {
            get { return string.IsNullOrEmpty(_userDataDir) ? string.Empty : Path.Combine(_userDataDir, "audio"); }
        }

        public AudioCoachService(MonoBehaviour coroutineHost, Func<DreamSightConfig> configProvider, string userDataDir, string modDir)
        {
            _coroutineHost = coroutineHost;
            _configProvider = configProvider;
            _userDataDir = userDataDir ?? string.Empty;
            _modDir = modDir ?? string.Empty;

            RegisterCue(CrisisAudioCue.OspTriggered);
            RegisterCue(CrisisAudioCue.OspBlocked);
            RegisterCue(CrisisAudioCue.FatalCurse);
            RegisterCue(CrisisAudioCue.HardCc);
            RegisterCue(CrisisAudioCue.LowHp);
            RegisterCue(CrisisAudioCue.PillarSpawn);
        }

        public void Initialize()
        {
            if (_disposed) return;
            EnsureAudioSource();
            BuildProceduralClips();
            RefreshCustomOverrides();
        }

        public void RefreshCustomOverrides()
        {
            if (_disposed || _coroutineHost == null) return;
            foreach (KeyValuePair<CrisisAudioCue, CueSlot> kv in _slots)
            {
                RefreshCueIfChanged(kv.Value);
            }
        }

        public bool HasCustomOverride(CrisisAudioCue cue)
        {
            CueSlot slot;
            return _slots.TryGetValue(cue, out slot) && slot.CustomClip != null;
        }

        public void PlayCue(CrisisAudioCue cue, bool isPreviewTest)
        {
            if (_disposed) return;
            DreamSightConfig cfg = _configProvider != null ? _configProvider() : null;
            if (!isPreviewTest)
            {
                if (cfg == null || !cfg.EnableAudioCoach || !IsCueEnabled(cfg, cue)) return;
            }

            if (!_cooldownGate.TryAcquire(cue, Time.unscaledTime, isPreviewTest)) return;

            CueSlot slot;
            if (!_slots.TryGetValue(cue, out slot) || slot == null) return;
            if (isPreviewTest) RefreshCueIfChanged(slot);

            AudioClip clip = slot.EffectiveClip;
            if (clip == null) return;

            EnsureAudioSource();
            if (_sfxSource == null) return;

            _sfxSource.ignoreListenerPause = isPreviewTest;
            float vol = ReadEffectiveVolume(cfg);
            if (vol <= 0.0005f) return;

            _sfxSource.PlayOneShot(clip, vol);
        }

        public void ResetCooldowns()
        {
            _cooldownGate.Reset();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            if (_sfxSource != null)
            {
                try { _sfxSource.Stop(); }
                catch { }
            }

            foreach (KeyValuePair<CrisisAudioCue, CueSlot> kv in _slots)
            {
                CueSlot slot = kv.Value;
                if (slot.CustomClip != null)
                {
                    try { UObject.Destroy(slot.CustomClip); }
                    catch { }
                    slot.CustomClip = null;
                }
                if (slot.SynthClip != null)
                {
                    try { UObject.Destroy(slot.SynthClip); }
                    catch { }
                    slot.SynthClip = null;
                }
            }
            _slots.Clear();

            if (_audioRoot != null)
            {
                try { UObject.Destroy(_audioRoot); }
                catch { }
                _audioRoot = null;
                _sfxSource = null;
            }
        }

        private void RegisterCue(CrisisAudioCue cue)
        {
            CueSlot slot = new CueSlot();
            slot.Cue = cue;
            slot.Basename = AudioSynthCore.GetCueBasename(cue);
            slot.LoadedPath = string.Empty;
            slot.LoadedLastWriteUtc = DateTime.MinValue;
            slot.LastError = string.Empty;
            _slots[cue] = slot;
        }

        private void EnsureAudioSource()
        {
            if (_disposed || _audioRoot != null) return;
            _audioRoot = new GameObject("DreamSightAudioCoach");
            if (_coroutineHost != null && _coroutineHost.transform != null)
            {
                _audioRoot.transform.SetParent(_coroutineHost.transform, false);
            }
            else
            {
                UObject.DontDestroyOnLoad(_audioRoot);
            }

            _sfxSource = _audioRoot.AddComponent<AudioSource>();
            _sfxSource.playOnAwake = false;
            _sfxSource.loop = false;
            _sfxSource.spatialBlend = 0f;
            _sfxSource.ignoreListenerPause = false;
        }

        private void BuildProceduralClips()
        {
            foreach (KeyValuePair<CrisisAudioCue, CueSlot> kv in _slots)
            {
                CueSlot slot = kv.Value;
                if (slot.SynthClip != null) continue;
                try
                {
                    float[] samples = AudioSynthCore.Synthesize(slot.Cue);
                    AudioClip clip = AudioClip.Create("DreamSight_Synth_" + slot.Basename, samples.Length, 1, AudioSynthCore.SampleRate, false);
                    if (clip != null)
                    {
                        clip.hideFlags = HideFlags.DontSave;
                        clip.SetData(samples, 0);
                        slot.SynthClip = clip;
                    }
                }
                catch (Exception ex)
                {
                    slot.LastError = ex.Message;
                }
            }
        }

        private void RefreshCueIfChanged(CueSlot slot)
        {
            if (_disposed || slot == null || _coroutineHost == null) return;

            UnityEngine.AudioType audioType;
            string resolved = ResolveCustomCuePath(slot.Basename, out audioType);
            if (string.IsNullOrEmpty(resolved))
            {
                if (slot.CustomClip != null)
                {
                    try { UObject.Destroy(slot.CustomClip); }
                    catch { }
                    slot.CustomClip = null;
                }
                slot.LoadedPath = string.Empty;
                slot.LoadedLastWriteUtc = DateTime.MinValue;
                return;
            }

            DateTime writeTime = SafeLastWriteUtc(resolved);
            if (string.Equals(slot.LoadedPath, resolved, StringComparison.OrdinalIgnoreCase) &&
                slot.LoadedLastWriteUtc == writeTime &&
                slot.CustomClip != null)
            {
                return;
            }
            if (slot.IsLoading) return;

            slot.IsLoading = true;
            _coroutineHost.StartCoroutine(LoadCustomClipRoutine(slot, resolved, audioType, writeTime));
        }

        private IEnumerator LoadCustomClipRoutine(CueSlot slot, string filePath, UnityEngine.AudioType audioType, DateTime writeTime)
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
                    yield break;
                }

                if (clip == null) yield break;
                clip.name = "DreamSight_Custom_" + slot.Basename;
                clip.hideFlags = HideFlags.DontSave;

                if (slot.CustomClip != null)
                {
                    try { UObject.Destroy(slot.CustomClip); }
                    catch { }
                }

                slot.CustomClip = clip;
                slot.LoadedPath = filePath;
                slot.LoadedLastWriteUtc = writeTime;
                slot.LastError = string.Empty;
            }
        }

        private string ResolveCustomCuePath(string basename, out UnityEngine.AudioType audioType)
        {
            audioType = UnityEngine.AudioType.UNKNOWN;

            string userAudioDir = UserAudioDirectory;
            string found = FindInDirectory(userAudioDir, basename, out audioType);
            if (!string.IsNullOrEmpty(found)) return found;

            if (!string.IsNullOrEmpty(_modDir))
            {
                string bundled = Path.Combine(_modDir, "audio");
                found = FindInDirectory(bundled, basename, out audioType);
                if (!string.IsNullOrEmpty(found)) return found;
            }

            return null;
        }

        private static string FindInDirectory(string dir, string basename, out UnityEngine.AudioType audioType)
        {
            audioType = UnityEngine.AudioType.UNKNOWN;
            if (string.IsNullOrEmpty(dir)) return null;
            try
            {
                if (!Directory.Exists(dir)) return null;
                for (int i = 0; i < SupportedExtensions.Length; i++)
                {
                    string candidate = Path.Combine(dir, basename + SupportedExtensions[i]);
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

        private static DateTime SafeLastWriteUtc(string path)
        {
            try { return File.GetLastWriteTimeUtc(path); }
            catch { return DateTime.MinValue; }
        }

        private static bool IsCueEnabled(DreamSightConfig cfg, CrisisAudioCue cue)
        {
            switch (cue)
            {
                case CrisisAudioCue.OspTriggered: return cfg.AudioCueOspTriggered;
                case CrisisAudioCue.OspBlocked: return cfg.AudioCueOspBlocked;
                case CrisisAudioCue.FatalCurse: return cfg.AudioCueFatalCurse;
                case CrisisAudioCue.HardCc: return cfg.AudioCueHardCc;
                case CrisisAudioCue.LowHp: return cfg.AudioCueLowHp;
                case CrisisAudioCue.PillarSpawn: return cfg.AudioCuePillarSpawn;
                default: return true;
            }
        }

        private static float ReadEffectiveVolume(DreamSightConfig cfg)
        {
            float modGain = cfg == null ? 0.85f : Mathf.Clamp01(cfg.AudioCoachVolume);
            try
            {
                DewAudioSettings_User audio = DewSave.profileMain == null ? null : DewSave.profileMain.audio;
                if (audio == null) return 0.7f * modGain;
                return Mathf.Clamp01(audio.masterVolume) * Mathf.Clamp01(audio.sfxVolume) * modGain;
            }
            catch
            {
                return 0.7f * modGain;
            }
        }
    }
}
