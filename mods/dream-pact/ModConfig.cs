using System;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using UnityEngine;
using ShapeOfDreamsDreamPact.Core;

namespace ShapeOfDreamsDreamPact
{
    /// <summary>
    /// Runtime Unity wrapper around pure-C# PactConfigData with atomic JSON persistence and KeyCode resolution.
    /// </summary>
    internal sealed class ModConfig
    {
        private readonly string _configPath;
        private readonly string _backupPath;

        public PactConfigData Data { get; private set; }

        public KeyCode ToggleWindowKey
        {
            get { return ParseKey(Data.ToggleWindowKeyName, KeyCode.F10); }
            set { Data.ToggleWindowKeyName = value.ToString(); }
        }

        public KeyCode ToggleSquadHudKey
        {
            get { return ParseKey(Data.ToggleSquadHudKeyName, KeyCode.None); }
            set { Data.ToggleSquadHudKeyName = value.ToString(); }
        }

        public KeyCode QuickDismantleKey
        {
            get { return ParseKey(Data.QuickDismantleKeyName, KeyCode.Delete); }
            set { Data.QuickDismantleKeyName = value.ToString(); }
        }

        public bool IsAlteringGameplay
        {
            get { return PactConfigData.ComputeIsAlteringGameplay(Data); }
        }

        public ModConfig(string dataFolder)
        {
            string folder = string.IsNullOrEmpty(dataFolder) ? "." : dataFolder;
            _configPath = Path.Combine(folder, "config.json");
            _backupPath = Path.Combine(folder, "config.json.bak");
            Data = new PactConfigData();
            Load();
        }

        public void Load()
        {
            PactConfigData loaded = TryRead(_configPath);
            if (loaded == null)
            {
                loaded = TryRead(_backupPath);
            }
            if (loaded == null)
            {
                loaded = new PactConfigData();
                loaded.ApplyPureClientCrossPlayPreset();
            }
            loaded.Sanitize();
            Data = loaded;
        }

        public void Save()
        {
            try
            {
                Data.Sanitize();
                string dir = Path.GetDirectoryName(_configPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                string json = JsonConvert.SerializeObject(Data, Formatting.Indented);
                string tmp = _configPath + ".tmp";
                File.WriteAllText(tmp, json, Encoding.UTF8);
                if (File.Exists(_configPath))
                {
                    try { File.Copy(_configPath, _backupPath, true); } catch { }
                    File.Delete(_configPath);
                }
                File.Move(tmp, _configPath);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[DreamPact] Failed to save config: " + ex.Message);
            }
        }

        public static KeyCode ParseKey(string name, KeyCode fallback)
        {
            if (string.IsNullOrEmpty(name)) return fallback;
            try
            {
                object parsed = Enum.Parse(typeof(KeyCode), name, true);
                if (parsed is KeyCode) return (KeyCode)parsed;
            }
            catch
            {
            }
            return fallback;
        }

        private static PactConfigData TryRead(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                string raw = File.ReadAllText(path, Encoding.UTF8);
                if (string.IsNullOrEmpty(raw)) return null;
                return JsonConvert.DeserializeObject<PactConfigData>(raw);
            }
            catch
            {
                return null;
            }
        }
    }
}
