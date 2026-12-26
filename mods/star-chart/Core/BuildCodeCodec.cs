using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace ShapeOfDreamsStarChart.Core
{
    public enum BuildCodeDecodeStatus
    {
        Ok = 0,
        Empty = 1,
        NotFound = 2,
        UnsupportedVersion = 3,
        Truncated = 4,
        ChecksumMismatch = 5,
        SizeLimitExceeded = 6,
        MalformedPayload = 7
    }

    public sealed class BuildCodeDecodeResult
    {
        public BuildCodeDecodeStatus Status;
        public BuildCodeKind Kind;
        public string ExtractedCode;
        public string ErrorDetail;
        public LobbyPresetData LobbyPreset;
        public RunSnapshotData RunSnapshot;

        public bool IsOk
        {
            get { return Status == BuildCodeDecodeStatus.Ok; }
        }
    }

    /// <summary>
    /// Compact, resilient, versioned copy-paste build code codec:
    ///   SC1-L-&lt;Base64Url&gt;-&lt;CRC32Hex8&gt;  (Lobby Meta-Loadout Preset + optional PlannedBuild)
    ///   SC1-R-&lt;Base64Url&gt;-&lt;CRC32Hex8&gt;  (Full Run Build Snapshot)
    /// Binary framing with canonical prefix dictionary + raw Deflate + Base64Url + CRC32 + 16 KiB zip-bomb guard.
    /// </summary>
    public static class BuildCodeCodec
    {
        public const int WireSchemaVersion = 1;
        public const int MaxEncodedLength = 4096;
        public const int MaxInflatedBytes = 16384;
        public const int MaxTitleChars = 64;
        public const int MaxKeyChars = 96;
        public const int MaxStarsPerCategory = 16;
        public const int MaxObliterationBans = 20;
        public const int MaxLucidDreams = 32;
        public const int MaxAccessories = 4;
        public const int MaxPlannedSlots = 6;
        public const int MaxPlannedGemsPerSlot = 6;
        public const int MaxRunSkills = 8;
        public const int MaxRunGems = 32;

        private const byte LobbyFlagTitle = 0x01;
        private const byte LobbyFlagSkills = 0x02;
        private const byte LobbyFlagStars = 0x04;
        private const byte LobbyFlagDejavu = 0x08;
        private const byte LobbyFlagBans = 0x10;
        private const byte LobbyFlagLucids = 0x20;
        private const byte LobbyFlagCosmetics = 0x40;
        private const byte LobbyFlagPlanned = 0x80;

        private const byte RunFlagTitle = 0x01;
        private const byte RunFlagStars = 0x02;
        private const byte RunFlagLucids = 0x04;
        private const byte RunFlagDejavu = 0x08;
        private const byte RunFlagCombat = 0x10;
        private const byte RunFlagMeta = 0x20;

        private static readonly string[] CanonicalPrefixes =
        {
            string.Empty, // 0x00 raw UTF-8 fallback (100% forward-compatible)
            "Hero_",      // 0x01
            "St_Q_",      // 0x02
            "St_R_",      // 0x03
            "St_D_",      // 0x04
            "St_M_",      // 0x05
            "St_C_",      // 0x06
            "St_E_",      // 0x07
            "St_L_",      // 0x08
            "St_U_",      // 0x09
            "St_",        // 0x0A
            "Gem_C_",     // 0x0B
            "Gem_R_",     // 0x0C
            "Gem_E_",     // 0x0D
            "Gem_L_",     // 0x0E
            "Gem_U_",     // 0x0F
            "Se_Star_",   // 0x10
            "LucidDream_",// 0x11
            "Skin_",      // 0x12
            "Acc_",       // 0x13
            "diff",       // 0x14
            "Gem_"        // 0x15
        };

        private static readonly Regex FullCodeRegex = new Regex(
            @"(?<![A-Za-z0-9_-])SC([0-9]+)-([LR])-([A-Za-z0-9_-]{4,3900})-([0-9A-Fa-f]{8})(?![A-Za-z0-9_-])",
            RegexOptions.Compiled);

        private static readonly Regex TruncatedProbeRegex = new Regex(
            @"(?<![A-Za-z0-9_-])SC([0-9]+)-([LR])-([A-Za-z0-9_-]{4,})",
            RegexOptions.Compiled);

        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);

        public static bool TryExtractCode(string rawText, out string extracted)
        {
            extracted = string.Empty;
            if (string.IsNullOrEmpty(rawText)) return false;
            Match m = FullCodeRegex.Match(rawText);
            if (!m.Success) return false;
            extracted = m.Value;
            return true;
        }

        public static bool IsValidKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return true;
            if (key.Length > MaxKeyChars) return false;
            for (int i = 0; i < key.Length; i++)
            {
                char c = key[i];
                bool ok = (c >= 'A' && c <= 'Z') ||
                          (c >= 'a' && c <= 'z') ||
                          (c >= '0' && c <= '9') ||
                          c == '_';
                if (!ok) return false;
            }
            return true;
        }

        public static string EncodeLobbyPreset(LobbyPresetData preset, bool includeCosmetics)
        {
            if (preset == null) throw new ArgumentNullException("preset");
            preset.EnsureLists();
            if (string.IsNullOrEmpty(preset.HeroKey) || !IsValidKey(preset.HeroKey))
            {
                throw new ArgumentException("Valid HeroKey is required.", "preset");
            }

            byte flags = 0;
            string trimmedTitle = TrimTitle(preset.Name);
            if (!string.IsNullOrEmpty(trimmedTitle)) flags |= LobbyFlagTitle;
            if (preset.HasTravelerSkills) flags |= LobbyFlagSkills;
            if (preset.HasConstellations) flags |= LobbyFlagStars;
            if (preset.HasDejavu) flags |= LobbyFlagDejavu;
            if (preset.HasObliterationBans) flags |= LobbyFlagBans;
            if (preset.HasLucidDreams) flags |= LobbyFlagLucids;
            if (includeCosmetics && preset.HasCosmetics) flags |= LobbyFlagCosmetics;
            if (preset.Planned != null && !preset.Planned.IsEmpty) flags |= LobbyFlagPlanned;

            byte[] raw;
            using (MemoryStream ms = new MemoryStream())
            using (BinaryWriter w = new BinaryWriter(ms, StrictUtf8))
            {
                w.Write((byte)WireSchemaVersion);
                w.Write(flags);
                WriteKey(w, preset.HeroKey);

                if ((flags & LobbyFlagTitle) != 0)
                {
                    WriteUtf8String(w, trimmedTitle);
                }

                if ((flags & LobbyFlagSkills) != 0)
                {
                    WriteKey(w, preset.SkillQKey);
                    WriteKey(w, preset.SkillRKey);
                    WriteKey(w, preset.SkillIdentityKey);
                    WriteKey(w, preset.SkillMovementKey);
                }

                if ((flags & LobbyFlagStars) != 0)
                {
                    WriteKeyList(w, preset.StarsDestruction, MaxStarsPerCategory);
                    WriteKeyList(w, preset.StarsLife, MaxStarsPerCategory);
                    WriteKeyList(w, preset.StarsImagination, MaxStarsPerCategory);
                    WriteKeyList(w, preset.StarsFlexible, MaxStarsPerCategory);
                }

                if ((flags & LobbyFlagDejavu) != 0)
                {
                    WriteKey(w, preset.DejavuItemKey);
                }

                if ((flags & LobbyFlagBans) != 0)
                {
                    WriteKeyList(w, preset.BannedGameItems, MaxObliterationBans);
                }

                if ((flags & LobbyFlagLucids) != 0)
                {
                    WriteKeyList(w, preset.LucidDreams, MaxLucidDreams);
                }

                if ((flags & LobbyFlagCosmetics) != 0)
                {
                    WriteKey(w, preset.SkinKey);
                    WriteKeyList(w, preset.AccessoryKeys, MaxAccessories);
                }

                if ((flags & LobbyFlagPlanned) != 0)
                {
                    WritePlannedBuild(w, preset.Planned);
                }

                w.Flush();
                raw = ms.ToArray();
            }

            return WrapEnvelope("L", raw);
        }

        public static string EncodeRunSnapshot(RunSnapshotData snapshot)
        {
            if (snapshot == null) throw new ArgumentNullException("snapshot");
            snapshot.EnsureLists();
            if (string.IsNullOrEmpty(snapshot.HeroKey) || !IsValidKey(snapshot.HeroKey))
            {
                throw new ArgumentException("Valid HeroKey is required.", "snapshot");
            }

            byte flags = 0;
            string trimmedTitle = TrimTitle(snapshot.Title);
            if (!string.IsNullOrEmpty(trimmedTitle)) flags |= RunFlagTitle;
            if (snapshot.HasConstellations) flags |= RunFlagStars;
            if (snapshot.LucidDreams != null && snapshot.LucidDreams.Count > 0) flags |= RunFlagLucids;
            if (!string.IsNullOrEmpty(snapshot.DejavuItemKey)) flags |= RunFlagDejavu;
            if (snapshot.HasCombatHeadline) flags |= RunFlagCombat;
            if (snapshot.HasMeta) flags |= RunFlagMeta;

            byte[] raw;
            using (MemoryStream ms = new MemoryStream())
            using (BinaryWriter w = new BinaryWriter(ms, StrictUtf8))
            {
                w.Write((byte)WireSchemaVersion);
                w.Write(flags);
                WriteKey(w, snapshot.HeroKey);
                WriteVarUInt(w, (ulong)ClampInt(snapshot.HeroLevel, 0, 65535));

                if ((flags & RunFlagTitle) != 0)
                {
                    WriteUtf8String(w, trimmedTitle);
                }

                if ((flags & RunFlagMeta) != 0)
                {
                    WriteKey(w, snapshot.DifficultyKey);
                    w.Write((byte)ClampInt(snapshot.LimboDepth, 0, 255));
                    w.Write((byte)ClampInt(snapshot.LoopIndex, 0, 255));
                    WriteVarUInt(w, (ulong)ClampInt(snapshot.VisitedWorlds, 0, 65535));
                    WriteVarUInt(w, (ulong)ClampInt(snapshot.VisitedLocations, 0, 65535));
                    WriteVarUInt(w, (ulong)ClampInt(snapshot.ElapsedSeconds, 0, int.MaxValue));
                    w.Write((byte)ClampInt((int)snapshot.Outcome, 0, 255));
                }

                List<RunSkillEntry> validSkills = new List<RunSkillEntry>();
                for (int i = 0; i < snapshot.Skills.Count && validSkills.Count < MaxRunSkills; i++)
                {
                    RunSkillEntry sk = snapshot.Skills[i];
                    if (sk != null && !string.IsNullOrEmpty(sk.SkillKey) && IsValidKey(sk.SkillKey))
                    {
                        validSkills.Add(sk);
                    }
                }
                w.Write((byte)validSkills.Count);
                for (int i = 0; i < validSkills.Count; i++)
                {
                    RunSkillEntry sk = validSkills[i];
                    w.Write((byte)ClampInt((int)sk.Location, 0, 15));
                    WriteKey(w, sk.SkillKey);
                    WriteVarUInt(w, (ulong)ClampInt(sk.Level, 0, 999999));
                }

                List<RunGemEntry> validGems = new List<RunGemEntry>();
                for (int i = 0; i < snapshot.Gems.Count && validGems.Count < MaxRunGems; i++)
                {
                    RunGemEntry gm = snapshot.Gems[i];
                    if (gm != null && !string.IsNullOrEmpty(gm.GemKey) && IsValidKey(gm.GemKey))
                    {
                        validGems.Add(gm);
                    }
                }
                w.Write((byte)validGems.Count);
                for (int i = 0; i < validGems.Count; i++)
                {
                    RunGemEntry gm = validGems[i];
                    w.Write((byte)ClampInt((int)gm.SkillLocation, 0, 15));
                    w.Write((byte)ClampInt(gm.SlotIndex, 0, 15));
                    WriteKey(w, gm.GemKey);
                    WriteVarUInt(w, (ulong)ClampInt(gm.Quality, 0, 9999999));
                }

                if ((flags & RunFlagStars) != 0)
                {
                    WriteStarEntryList(w, snapshot.StarsDestruction, MaxStarsPerCategory);
                    WriteStarEntryList(w, snapshot.StarsLife, MaxStarsPerCategory);
                    WriteStarEntryList(w, snapshot.StarsImagination, MaxStarsPerCategory);
                    WriteStarEntryList(w, snapshot.StarsFlexible, MaxStarsPerCategory);
                }

                if ((flags & RunFlagLucids) != 0)
                {
                    WriteKeyList(w, snapshot.LucidDreams, MaxLucidDreams);
                }

                if ((flags & RunFlagDejavu) != 0)
                {
                    WriteKey(w, snapshot.DejavuItemKey);
                }

                if ((flags & RunFlagCombat) != 0)
                {
                    WriteVarUInt(w, snapshot.TotalDamage > 0 ? (ulong)snapshot.TotalDamage : 0UL);
                    WriteVarUInt(w, snapshot.MaxSingleHit > 0 ? (ulong)snapshot.MaxSingleHit : 0UL);
                    WriteVarUInt(w, snapshot.Kills > 0 ? (ulong)snapshot.Kills : 0UL);
                }

                w.Flush();
                raw = ms.ToArray();
            }

            return WrapEnvelope("R", raw);
        }

        public static BuildCodeDecodeResult Decode(string rawText)
        {
            BuildCodeDecodeResult res = new BuildCodeDecodeResult();
            if (string.IsNullOrWhiteSpace(rawText))
            {
                res.Status = BuildCodeDecodeStatus.Empty;
                res.ErrorDetail = "Empty input.";
                return res;
            }

            Match m = FullCodeRegex.Match(rawText);
            if (!m.Success)
            {
                Match trunc = TruncatedProbeRegex.Match(rawText);
                if (trunc.Success)
                {
                    int verProbe;
                    if (int.TryParse(trunc.Groups[1].Value, out verProbe) && verProbe != WireSchemaVersion)
                    {
                        res.Status = BuildCodeDecodeStatus.UnsupportedVersion;
                        res.ErrorDetail = "Unsupported code version SC" + verProbe + ".";
                        return res;
                    }
                    res.Status = BuildCodeDecodeStatus.Truncated;
                    res.ErrorDetail = "Build code appears truncated (missing 8-char checksum suffix).";
                    return res;
                }
                res.Status = BuildCodeDecodeStatus.NotFound;
                res.ErrorDetail = "No SC1-L or SC1-R build code found in text.";
                return res;
            }

            string matched = m.Value;
            res.ExtractedCode = matched;
            if (matched.Length > MaxEncodedLength)
            {
                res.Status = BuildCodeDecodeStatus.SizeLimitExceeded;
                res.ErrorDetail = "Encoded build code exceeds maximum allowed length.";
                return res;
            }

            int envelopeVer;
            if (!int.TryParse(m.Groups[1].Value, out envelopeVer) || envelopeVer != WireSchemaVersion)
            {
                res.Status = BuildCodeDecodeStatus.UnsupportedVersion;
                res.ErrorDetail = "Unsupported code version SC" + m.Groups[1].Value + ".";
                return res;
            }

            string kindStr = m.Groups[2].Value;
            res.Kind = kindStr == "L" ? BuildCodeKind.Lobby : BuildCodeKind.Run;
            string payloadB64 = m.Groups[3].Value;
            string crcHex = m.Groups[4].Value;

            byte[] compressed;
            if (!TryDecodeBase64Url(payloadB64, out compressed))
            {
                res.Status = BuildCodeDecodeStatus.MalformedPayload;
                res.ErrorDetail = "Invalid Base64Url encoding.";
                return res;
            }

            string expectedCrc = Crc32.FormatHex8(Crc32.Compute("SC1-" + kindStr + "-", compressed));
            if (!string.Equals(expectedCrc, crcHex, StringComparison.OrdinalIgnoreCase))
            {
                res.Status = BuildCodeDecodeStatus.ChecksumMismatch;
                res.ErrorDetail = "Checksum mismatch (expected " + expectedCrc + ", got " + crcHex.ToUpperInvariant() + ").";
                return res;
            }

            byte[] raw;
            BuildCodeDecodeStatus inflateStatus = TryInflateBounded(compressed, MaxInflatedBytes, out raw);
            if (inflateStatus != BuildCodeDecodeStatus.Ok)
            {
                res.Status = inflateStatus;
                res.ErrorDetail = inflateStatus == BuildCodeDecodeStatus.SizeLimitExceeded
                    ? "Decompressed payload exceeds 16 KiB safety cap."
                    : "Corrupted compressed payload.";
                return res;
            }

            try
            {
                using (MemoryStream ms = new MemoryStream(raw))
                using (BinaryReader r = new BinaryReader(ms, StrictUtf8))
                {
                    byte wireVer = r.ReadByte();
                    if (wireVer != WireSchemaVersion)
                    {
                        res.Status = BuildCodeDecodeStatus.UnsupportedVersion;
                        res.ErrorDetail = "Unsupported inner wire schema v" + wireVer + ".";
                        return res;
                    }

                    if (res.Kind == BuildCodeKind.Lobby)
                    {
                        res.LobbyPreset = DecodeLobbyPayload(r);
                    }
                    else
                    {
                        res.RunSnapshot = DecodeRunPayload(r);
                    }

                    if (ms.Position != ms.Length)
                    {
                        res.Status = BuildCodeDecodeStatus.MalformedPayload;
                        res.ErrorDetail = "Trailing unread bytes in payload.";
                        res.LobbyPreset = null;
                        res.RunSnapshot = null;
                        return res;
                    }
                }
                res.Status = BuildCodeDecodeStatus.Ok;
                return res;
            }
            catch (Exception ex)
            {
                res.Status = BuildCodeDecodeStatus.MalformedPayload;
                res.ErrorDetail = ex.Message;
                res.LobbyPreset = null;
                res.RunSnapshot = null;
                return res;
            }
        }

        public static LobbyPresetData ConvertRunToLobbyPreset(RunSnapshotData run, string presetName)
        {
            if (run == null) return null;
            run.EnsureLists();
            LobbyPresetData preset = new LobbyPresetData();
            preset.HeroKey = run.HeroKey;
            preset.Name = !string.IsNullOrEmpty(presetName) ? presetName : run.Title;
            preset.HasTravelerSkills = true;

            PlannedBuild planned = new PlannedBuild();
            Dictionary<SkillSlotLocation, PlannedSkillSlot> slotMap = new Dictionary<SkillSlotLocation, PlannedSkillSlot>();

            for (int i = 0; i < run.Skills.Count; i++)
            {
                RunSkillEntry sk = run.Skills[i];
                if (sk == null || string.IsNullOrEmpty(sk.SkillKey)) continue;
                if (sk.Location == SkillSlotLocation.Q) preset.SkillQKey = sk.SkillKey;
                else if (sk.Location == SkillSlotLocation.R) preset.SkillRKey = sk.SkillKey;
                else if (sk.Location == SkillSlotLocation.Identity) preset.SkillIdentityKey = sk.SkillKey;
                else if (sk.Location == SkillSlotLocation.Movement) preset.SkillMovementKey = sk.SkillKey;

                if (sk.Location != SkillSlotLocation.Movement)
                {
                    PlannedSkillSlot ps = new PlannedSkillSlot();
                    ps.Location = sk.Location;
                    ps.SkillKey = sk.SkillKey;
                    ps.IsCore = (sk.Location == SkillSlotLocation.Q || sk.Location == SkillSlotLocation.R);
                    slotMap[sk.Location] = ps;
                }
            }

            for (int i = 0; i < run.Gems.Count; i++)
            {
                RunGemEntry gm = run.Gems[i];
                if (gm == null || string.IsNullOrEmpty(gm.GemKey)) continue;
                PlannedSkillSlot ps;
                if (!slotMap.TryGetValue(gm.SkillLocation, out ps))
                {
                    ps = new PlannedSkillSlot();
                    ps.Location = gm.SkillLocation;
                    slotMap[gm.SkillLocation] = ps;
                }
                ps.Gems.Add(new PlannedGemSlot(gm.SlotIndex, gm.GemKey, gm.Quality >= 200));
            }

            SkillSlotLocation[] order =
            {
                SkillSlotLocation.Q,
                SkillSlotLocation.W,
                SkillSlotLocation.E,
                SkillSlotLocation.R,
                SkillSlotLocation.Identity
            };
            for (int i = 0; i < order.Length; i++)
            {
                PlannedSkillSlot ps;
                if (slotMap.TryGetValue(order[i], out ps))
                {
                    planned.Slots.Add(ps);
                }
            }
            preset.Planned = planned;

            preset.HasConstellations = run.HasConstellations;
            CopyStarKeys(run.StarsDestruction, preset.StarsDestruction);
            CopyStarKeys(run.StarsLife, preset.StarsLife);
            CopyStarKeys(run.StarsImagination, preset.StarsImagination);
            CopyStarKeys(run.StarsFlexible, preset.StarsFlexible);

            if (!string.IsNullOrEmpty(run.DejavuItemKey))
            {
                preset.HasDejavu = true;
                preset.DejavuItemKey = run.DejavuItemKey;
            }
            if (run.LucidDreams != null && run.LucidDreams.Count > 0)
            {
                preset.HasLucidDreams = true;
                preset.LucidDreams = new List<string>(run.LucidDreams);
            }
            return preset;
        }

        private static void CopyStarKeys(List<StarEntry> src, List<string> dst)
        {
            if (src == null) return;
            for (int i = 0; i < src.Count; i++)
            {
                if (src[i] != null && !string.IsNullOrEmpty(src[i].StarKey))
                {
                    dst.Add(src[i].StarKey);
                }
            }
        }

        private static LobbyPresetData DecodeLobbyPayload(BinaryReader r)
        {
            byte flags = r.ReadByte();
            LobbyPresetData preset = new LobbyPresetData();
            preset.HeroKey = ReadKey(r, true);

            if ((flags & LobbyFlagTitle) != 0)
            {
                preset.Name = ReadUtf8String(r, MaxTitleChars * 4);
                if (preset.Name.Length > MaxTitleChars) preset.Name = preset.Name.Substring(0, MaxTitleChars);
            }

            if ((flags & LobbyFlagSkills) != 0)
            {
                preset.HasTravelerSkills = true;
                preset.SkillQKey = ReadKey(r, false);
                preset.SkillRKey = ReadKey(r, false);
                preset.SkillIdentityKey = ReadKey(r, false);
                preset.SkillMovementKey = ReadKey(r, false);
            }

            if ((flags & LobbyFlagStars) != 0)
            {
                preset.HasConstellations = true;
                preset.StarsDestruction = ReadKeyList(r, MaxStarsPerCategory);
                preset.StarsLife = ReadKeyList(r, MaxStarsPerCategory);
                preset.StarsImagination = ReadKeyList(r, MaxStarsPerCategory);
                preset.StarsFlexible = ReadKeyList(r, MaxStarsPerCategory);
            }

            if ((flags & LobbyFlagDejavu) != 0)
            {
                preset.HasDejavu = true;
                preset.DejavuItemKey = ReadKey(r, false);
            }

            if ((flags & LobbyFlagBans) != 0)
            {
                preset.HasObliterationBans = true;
                preset.BannedGameItems = ReadKeyList(r, MaxObliterationBans);
            }

            if ((flags & LobbyFlagLucids) != 0)
            {
                preset.HasLucidDreams = true;
                preset.LucidDreams = ReadKeyList(r, MaxLucidDreams);
            }

            if ((flags & LobbyFlagCosmetics) != 0)
            {
                preset.HasCosmetics = true;
                preset.SkinKey = ReadKey(r, false);
                preset.AccessoryKeys = ReadKeyList(r, MaxAccessories);
            }

            if ((flags & LobbyFlagPlanned) != 0)
            {
                preset.Planned = ReadPlannedBuild(r);
            }

            return preset;
        }

        private static RunSnapshotData DecodeRunPayload(BinaryReader r)
        {
            byte flags = r.ReadByte();
            RunSnapshotData snap = new RunSnapshotData();
            snap.HeroKey = ReadKey(r, true);
            snap.HeroLevel = (int)ReadVarUInt(r, 65535UL);

            if ((flags & RunFlagTitle) != 0)
            {
                snap.Title = ReadUtf8String(r, MaxTitleChars * 4);
                if (snap.Title.Length > MaxTitleChars) snap.Title = snap.Title.Substring(0, MaxTitleChars);
            }

            if ((flags & RunFlagMeta) != 0)
            {
                snap.HasMeta = true;
                snap.DifficultyKey = ReadKey(r, false);
                snap.LimboDepth = r.ReadByte();
                snap.LoopIndex = r.ReadByte();
                snap.VisitedWorlds = (int)ReadVarUInt(r, 65535UL);
                snap.VisitedLocations = (int)ReadVarUInt(r, 65535UL);
                snap.ElapsedSeconds = (int)ReadVarUInt(r, (ulong)int.MaxValue);
                byte outcomeByte = r.ReadByte();
                snap.Outcome = outcomeByte <= (byte)RunOutcome.StarlessPath
                    ? (RunOutcome)outcomeByte
                    : RunOutcome.UnknownFate;
            }

            int skillCount = r.ReadByte();
            if (skillCount > MaxRunSkills) throw new InvalidDataException("Too many skills.");
            for (int i = 0; i < skillCount; i++)
            {
                byte locByte = r.ReadByte();
                if (locByte > (byte)SkillSlotLocation.Movement) throw new InvalidDataException("Invalid skill location.");
                string key = ReadKey(r, true);
                int level = (int)ReadVarUInt(r, 999999UL);
                snap.Skills.Add(new RunSkillEntry((SkillSlotLocation)locByte, key, level));
            }

            int gemCount = r.ReadByte();
            if (gemCount > MaxRunGems) throw new InvalidDataException("Too many gems.");
            for (int i = 0; i < gemCount; i++)
            {
                byte locByte = r.ReadByte();
                if (locByte > (byte)SkillSlotLocation.Movement) throw new InvalidDataException("Invalid gem skill location.");
                byte idxByte = r.ReadByte();
                if (idxByte > 15) throw new InvalidDataException("Invalid gem slot index.");
                string key = ReadKey(r, true);
                int quality = (int)ReadVarUInt(r, 9999999UL);
                snap.Gems.Add(new RunGemEntry((SkillSlotLocation)locByte, idxByte, key, quality));
            }

            if ((flags & RunFlagStars) != 0)
            {
                snap.HasConstellations = true;
                snap.StarsDestruction = ReadStarEntryList(r, MaxStarsPerCategory);
                snap.StarsLife = ReadStarEntryList(r, MaxStarsPerCategory);
                snap.StarsImagination = ReadStarEntryList(r, MaxStarsPerCategory);
                snap.StarsFlexible = ReadStarEntryList(r, MaxStarsPerCategory);
            }

            if ((flags & RunFlagLucids) != 0)
            {
                snap.LucidDreams = ReadKeyList(r, MaxLucidDreams);
            }

            if ((flags & RunFlagDejavu) != 0)
            {
                snap.DejavuItemKey = ReadKey(r, false);
            }

            if ((flags & RunFlagCombat) != 0)
            {
                snap.HasCombatHeadline = true;
                snap.TotalDamage = (long)ReadVarUInt(r, (ulong)long.MaxValue);
                snap.MaxSingleHit = (long)ReadVarUInt(r, (ulong)long.MaxValue);
                snap.Kills = (int)ReadVarUInt(r, (ulong)int.MaxValue);
            }

            return snap;
        }

        private static string WrapEnvelope(string kindChar, byte[] raw)
        {
            if (raw.Length > MaxInflatedBytes)
            {
                throw new InvalidOperationException("Build payload exceeds 16 KiB limit.");
            }
            byte[] compressed;
            using (MemoryStream ms = new MemoryStream())
            {
                using (DeflateStream ds = new DeflateStream(ms, CompressionMode.Compress, true))
                {
                    ds.Write(raw, 0, raw.Length);
                }
                compressed = ms.ToArray();
            }

            string b64 = EncodeBase64Url(compressed);
            string crcHex = Crc32.FormatHex8(Crc32.Compute("SC1-" + kindChar + "-", compressed));
            string code = "SC1-" + kindChar + "-" + b64 + "-" + crcHex;
            if (code.Length > MaxEncodedLength)
            {
                throw new InvalidOperationException("Encoded build code exceeds 4096 characters.");
            }
            return code;
        }

        private static BuildCodeDecodeStatus TryInflateBounded(byte[] compressed, int maxBytes, out byte[] inflated)
        {
            inflated = null;
            try
            {
                using (MemoryStream input = new MemoryStream(compressed))
                using (DeflateStream ds = new DeflateStream(input, CompressionMode.Decompress))
                using (MemoryStream output = new MemoryStream())
                {
                    byte[] buf = new byte[1024];
                    int total = 0;
                    while (true)
                    {
                        int read = ds.Read(buf, 0, buf.Length);
                        if (read <= 0) break;
                        total += read;
                        if (total > maxBytes)
                        {
                            return BuildCodeDecodeStatus.SizeLimitExceeded;
                        }
                        output.Write(buf, 0, read);
                    }
                    inflated = output.ToArray();
                    return BuildCodeDecodeStatus.Ok;
                }
            }
            catch
            {
                return BuildCodeDecodeStatus.MalformedPayload;
            }
        }

        private static string EncodeBase64Url(byte[] bytes)
        {
            return Convert.ToBase64String(bytes).Replace('+', '-').Replace('/', '_').TrimEnd('=');
        }

        private static bool TryDecodeBase64Url(string text, out byte[] bytes)
        {
            bytes = null;
            if (string.IsNullOrEmpty(text)) return false;
            string s = text.Replace('-', '+').Replace('_', '/');
            int mod = s.Length % 4;
            if (mod == 1) return false;
            if (mod == 2) s += "==";
            else if (mod == 3) s += "=";
            try
            {
                bytes = Convert.FromBase64String(s);
                return bytes.Length > 0;
            }
            catch
            {
                return false;
            }
        }

        private static void WriteKey(BinaryWriter w, string key)
        {
            string k = key ?? string.Empty;
            if (!IsValidKey(k)) throw new ArgumentException("Invalid resource key: " + k);
            if (k.Length == 0)
            {
                w.Write((byte)0);
                WriteVarUInt(w, 0UL);
                return;
            }

            byte token = 0;
            int bestLen = 0;
            for (int i = 1; i < CanonicalPrefixes.Length; i++)
            {
                string pref = CanonicalPrefixes[i];
                if (pref.Length > bestLen && k.StartsWith(pref, StringComparison.Ordinal))
                {
                    token = (byte)i;
                    bestLen = pref.Length;
                }
            }

            string tail = bestLen > 0 ? k.Substring(bestLen) : k;
            byte[] utf8 = StrictUtf8.GetBytes(tail);
            w.Write(token);
            WriteVarUInt(w, (ulong)utf8.Length);
            w.Write(utf8);
        }

        private static string ReadKey(BinaryReader r, bool required)
        {
            byte token = r.ReadByte();
            if (token >= CanonicalPrefixes.Length) throw new InvalidDataException("Unknown key prefix token.");
            int byteLen = (int)ReadVarUInt(r, (ulong)MaxKeyChars);
            byte[] utf8 = byteLen > 0 ? r.ReadBytes(byteLen) : new byte[0];
            if (utf8.Length != byteLen) throw new EndOfStreamException("Unexpected end of key bytes.");
            string tail = byteLen > 0 ? StrictUtf8.GetString(utf8) : string.Empty;
            string full = token == 0 ? tail : (CanonicalPrefixes[token] + tail);
            if (required && string.IsNullOrEmpty(full)) throw new InvalidDataException("Required key is empty.");
            if (!IsValidKey(full)) throw new InvalidDataException("Invalid key characters.");
            return full;
        }

        private static void WriteUtf8String(BinaryWriter w, string value)
        {
            byte[] utf8 = string.IsNullOrEmpty(value) ? new byte[0] : StrictUtf8.GetBytes(value);
            WriteVarUInt(w, (ulong)utf8.Length);
            if (utf8.Length > 0) w.Write(utf8);
        }

        private static string ReadUtf8String(BinaryReader r, int maxBytes)
        {
            int byteLen = (int)ReadVarUInt(r, (ulong)maxBytes);
            if (byteLen == 0) return string.Empty;
            byte[] utf8 = r.ReadBytes(byteLen);
            if (utf8.Length != byteLen) throw new EndOfStreamException("Unexpected end of UTF-8 string.");
            return StrictUtf8.GetString(utf8);
        }

        private static void WriteKeyList(BinaryWriter w, List<string> items, int maxCount)
        {
            List<string> valid = new List<string>();
            if (items != null)
            {
                for (int i = 0; i < items.Count && valid.Count < maxCount; i++)
                {
                    if (!string.IsNullOrEmpty(items[i]) && IsValidKey(items[i]))
                    {
                        valid.Add(items[i]);
                    }
                }
            }
            w.Write((byte)valid.Count);
            for (int i = 0; i < valid.Count; i++)
            {
                WriteKey(w, valid[i]);
            }
        }

        private static List<string> ReadKeyList(BinaryReader r, int maxCount)
        {
            int count = r.ReadByte();
            if (count > maxCount) throw new InvalidDataException("Key list exceeds safety cap.");
            List<string> list = new List<string>(count);
            for (int i = 0; i < count; i++)
            {
                list.Add(ReadKey(r, true));
            }
            return list;
        }

        private static void WriteStarEntryList(BinaryWriter w, List<StarEntry> items, int maxCount)
        {
            List<StarEntry> valid = new List<StarEntry>();
            if (items != null)
            {
                for (int i = 0; i < items.Count && valid.Count < maxCount; i++)
                {
                    if (items[i] != null && !string.IsNullOrEmpty(items[i].StarKey) && IsValidKey(items[i].StarKey))
                    {
                        valid.Add(items[i]);
                    }
                }
            }
            w.Write((byte)valid.Count);
            for (int i = 0; i < valid.Count; i++)
            {
                WriteKey(w, valid[i].StarKey);
                w.Write((byte)ClampInt(valid[i].Level, 0, 255));
            }
        }

        private static List<StarEntry> ReadStarEntryList(BinaryReader r, int maxCount)
        {
            int count = r.ReadByte();
            if (count > maxCount) throw new InvalidDataException("Star list exceeds safety cap.");
            List<StarEntry> list = new List<StarEntry>(count);
            for (int i = 0; i < count; i++)
            {
                string key = ReadKey(r, true);
                int lv = r.ReadByte();
                list.Add(new StarEntry(key, lv));
            }
            return list;
        }

        private static void WritePlannedBuild(BinaryWriter w, PlannedBuild planned)
        {
            List<PlannedSkillSlot> slots = new List<PlannedSkillSlot>();
            if (planned != null && planned.Slots != null)
            {
                for (int i = 0; i < planned.Slots.Count && slots.Count < MaxPlannedSlots; i++)
                {
                    PlannedSkillSlot s = planned.Slots[i];
                    if (s == null) continue;
                    if (!string.IsNullOrEmpty(s.SkillKey) || (s.Gems != null && s.Gems.Count > 0))
                    {
                        slots.Add(s);
                    }
                }
            }
            w.Write((byte)slots.Count);
            for (int i = 0; i < slots.Count; i++)
            {
                PlannedSkillSlot s = slots[i];
                byte locAndFlags = (byte)((((int)s.Location) & 0x07) | (s.IsCore ? 0x08 : 0x00));
                w.Write(locAndFlags);
                WriteKey(w, s.SkillKey);

                List<PlannedGemSlot> gems = new List<PlannedGemSlot>();
                if (s.Gems != null)
                {
                    for (int g = 0; g < s.Gems.Count && gems.Count < MaxPlannedGemsPerSlot; g++)
                    {
                        if (s.Gems[g] != null && !string.IsNullOrEmpty(s.Gems[g].GemKey) && IsValidKey(s.Gems[g].GemKey))
                        {
                            gems.Add(s.Gems[g]);
                        }
                    }
                }
                w.Write((byte)gems.Count);
                for (int g = 0; g < gems.Count; g++)
                {
                    byte idxAndCore = (byte)((gems[g].SlotIndex & 0x0F) | (gems[g].IsCore ? 0x10 : 0x00));
                    w.Write(idxAndCore);
                    WriteKey(w, gems[g].GemKey);
                }
            }
        }

        private static PlannedBuild ReadPlannedBuild(BinaryReader r)
        {
            PlannedBuild planned = new PlannedBuild();
            int count = r.ReadByte();
            if (count > MaxPlannedSlots) throw new InvalidDataException("Too many planned slots.");
            for (int i = 0; i < count; i++)
            {
                byte locAndFlags = r.ReadByte();
                int loc = locAndFlags & 0x07;
                if (loc > (int)SkillSlotLocation.Movement) throw new InvalidDataException("Invalid planned skill slot.");
                PlannedSkillSlot slot = new PlannedSkillSlot();
                slot.Location = (SkillSlotLocation)loc;
                slot.IsCore = (locAndFlags & 0x08) != 0;
                slot.SkillKey = ReadKey(r, false);

                int gemCount = r.ReadByte();
                if (gemCount > MaxPlannedGemsPerSlot) throw new InvalidDataException("Too many planned gems.");
                for (int g = 0; g < gemCount; g++)
                {
                    byte idxAndCore = r.ReadByte();
                    int idx = idxAndCore & 0x0F;
                    bool isCore = (idxAndCore & 0x10) != 0;
                    string gKey = ReadKey(r, true);
                    slot.Gems.Add(new PlannedGemSlot(idx, gKey, isCore));
                }
                planned.Slots.Add(slot);
            }
            return planned;
        }

        private static void WriteVarUInt(BinaryWriter w, ulong value)
        {
            while (value >= 0x80UL)
            {
                w.Write((byte)((value & 0x7FUL) | 0x80UL));
                value >>= 7;
            }
            w.Write((byte)value);
        }

        private static ulong ReadVarUInt(BinaryReader r, ulong maxAllowed)
        {
            ulong result = 0UL;
            int shift = 0;
            while (true)
            {
                if (shift >= 64) throw new InvalidDataException("Varint overflow.");
                byte b = r.ReadByte();
                result |= ((ulong)(b & 0x7F)) << shift;
                if ((b & 0x80) == 0) break;
                shift += 7;
            }
            if (result > maxAllowed) throw new InvalidDataException("Integer exceeds safe range.");
            return result;
        }

        private static int ClampInt(int value, int min, int max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        private static string TrimTitle(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
            string s = raw.Trim();
            if (s.Length > MaxTitleChars) s = s.Substring(0, MaxTitleChars);
            return s;
        }
    }
}
