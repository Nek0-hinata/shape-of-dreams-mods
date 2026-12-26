using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using ShapeOfDreamsStarChart.Core;

namespace ShapeOfDreamsStarChart.Tests
{
    public static class StarChartCoreTests
    {
        private static int _passed;
        private static int _failed;

        public static int Main(string[] args)
        {
            Run("Crc32_KnownVector", TestCrc32KnownVector);
            Run("BuildCode_LobbyMinimalRoundTrip", TestLobbyMinimalRoundTrip);
            Run("BuildCode_LobbyFullWithPlannedAndCosmetics", TestLobbyFullRoundTrip);
            Run("BuildCode_RunSnapshotFullRoundTrip", TestRunSnapshotRoundTrip);
            Run("BuildCode_ForwardCompatUnknownPrefix", TestUnknownPrefixFallback);
            Run("BuildCode_ProseRegexExtraction", TestProseRegexExtraction);
            Run("BuildCode_Crc32CorruptionRejected", TestCrc32Corruption);
            Run("BuildCode_TruncatedCodeDetected", TestTruncatedCode);
            Run("BuildCode_UnsupportedVersionDetected", TestUnsupportedVersion);
            Run("BuildCode_ZipBombRejected", TestZipBombRejected);
            Run("BuildCode_InvalidKeyCharsRejected", TestInvalidKeyCharsRejected);
            Run("BuildCode_RunToLobbyPresetConversion", TestRunToLobbyConversion);
            Run("BuildCardFormatter_PlainMarkdownBbCode", TestBuildCardFormatter);
            Run("ConstellationMath_CrossSlotStrengthMatrix", TestConstellationMathCrossSlot);
            Run("ConstellationMath_RestoredAndSlotAvailability", TestConstellationMathRestoredAndSlots);
            Run("ImportValidator_HostFullApplyAndCosmeticsOptIn", TestImportHostFullApply);
            Run("ImportValidator_GuestSkipsHostOnlySettings", TestImportGuestSkipsHostOnly);
            Run("ImportValidator_LockedHeroBlocksFatal", TestImportLockedHeroFatal);
            Run("ImportValidator_PartialApplySlotCapLockedIncompatibleDowngraded", TestImportPartialApplyEdgeCases);
            Run("ImportValidator_DejavuLimboBannedStardustAndClear", TestImportDejavuRules);
            Run("PresetStore_AtomicSaveBackupRecoveryAndAliases", TestPresetStoreAtomicAndRecovery);
            Run("PresetStore_UndoBufferLifecycle", TestPresetStoreUndoBuffer);
            Run("RunHistoryStore_JsonlUpsertBackfillAndCorruptLineTolerance", TestRunHistoryStore);
            Run("CareerAggregator_LazyCacheAndMultiOutcomeStats", TestCareerAggregator);
            Run("UnlockChecklistModel_BuildChecklistAndPinboardAndDeltas", TestUnlockChecklistAndSecrets);

            Console.WriteLine(string.Format("=== StarChartCoreTests: {0} passed, {1} failed ===", _passed, _failed));
            return _failed == 0 ? 0 : 1;
        }

        private static void Run(string name, Action test)
        {
            try
            {
                test();
                _passed++;
                Console.WriteLine("PASS: " + name);
            }
            catch (Exception ex)
            {
                _failed++;
                Console.WriteLine("FAIL: " + name + " -> " + ex.Message);
            }
        }

        private static void Assert(bool cond, string message)
        {
            if (!cond) throw new Exception(message);
        }

        private static void AssertEqual(object expected, object actual, string message)
        {
            if (expected == null && actual == null) return;
            if (expected != null && expected.Equals(actual)) return;
            throw new Exception(message + " (expected=" + expected + ", actual=" + actual + ")");
        }

        private static void TestCrc32KnownVector()
        {
            byte[] bytes = System.Text.Encoding.ASCII.GetBytes("123456789");
            uint crc = Crc32.Compute(bytes, 0, bytes.Length);
            AssertEqual(0xCBF43926u, crc, "Standard IEEE 802.3 CRC32 check vector mismatch");
            AssertEqual("CBF43926", Crc32.FormatHex8(crc), "Hex8 formatting mismatch");
        }

        private static void TestLobbyMinimalRoundTrip()
        {
            LobbyPresetData p = new LobbyPresetData();
            p.HeroKey = "Hero_Cetus";
            p.Name = "Frost Shield";
            p.HasTravelerSkills = true;
            p.SkillQKey = "St_Q_GlacierSpike";
            p.SkillRKey = "St_R_Permafrost";
            p.SkillIdentityKey = "St_D_ColdBlood";
            p.HasConstellations = true;
            p.StarsDestruction.Add("Se_Star_Cetus_D_StatsUpWhileShielded");
            p.StarsLife.Add("Se_Star_Cetus_L_ArmorBuffOnShield");
            p.HasDejavu = true;
            p.DejavuItemKey = "Gem_L_Paranoia";

            string code = BuildCodeCodec.EncodeLobbyPreset(p, false);
            Assert(code.StartsWith("SC1-L-", StringComparison.Ordinal), "Expected SC1-L prefix");
            Assert(code.Length < 220, "Minimal SC1-L code should stay compact (<220 chars), got " + code.Length);

            BuildCodeDecodeResult dec = BuildCodeCodec.Decode(code);
            Assert(dec.IsOk, "Decode failed: " + dec.ErrorDetail);
            AssertEqual(BuildCodeKind.Lobby, dec.Kind, "Kind mismatch");
            AssertEqual("Hero_Cetus", dec.LobbyPreset.HeroKey, "HeroKey mismatch");
            AssertEqual("Frost Shield", dec.LobbyPreset.Name, "Title mismatch");
            AssertEqual("St_Q_GlacierSpike", dec.LobbyPreset.SkillQKey, "Q mismatch");
            AssertEqual("Gem_L_Paranoia", dec.LobbyPreset.DejavuItemKey, "DejaVu mismatch");
            AssertEqual(1, dec.LobbyPreset.StarsDestruction.Count, "Destruction star count");
            AssertEqual(false, dec.LobbyPreset.HasCosmetics, "Cosmetics should not be included when includeCosmetics=false");
        }

        private static void TestLobbyFullRoundTrip()
        {
            LobbyPresetData p = new LobbyPresetData();
            p.HeroKey = "Hero_Husk";
            p.Name = "谢尔迷失域6无星速通";
            p.HasTravelerSkills = true;
            p.SkillQKey = "St_Q_Laceration";
            p.SkillRKey = "St_R_Annihilation";
            p.SkillIdentityKey = "St_D_SwiftEdge";
            p.SkillMovementKey = "St_M_ShadowStep";
            p.HasConstellations = true;
            p.StarsDestruction.Add("Se_Star_Husk_D_Crit");
            p.StarsLife.Add("Se_Star_Husk_L_Evasion");
            p.StarsImagination.Add("Se_Star_Husk_I_Dust");
            p.StarsFlexible.Add("Se_Star_Husk_F_DashReset");
            p.HasDejavu = true;
            p.DejavuItemKey = string.Empty; // Explicit clear!
            p.HasObliterationBans = true;
            p.BannedGameItems.Add("Gem_C_Weak");
            p.BannedGameItems.Add("St_C_Filler");
            p.HasLucidDreams = true;
            p.LucidDreams.Add("LucidDream_Wild");
            p.HasCosmetics = true;
            p.SkinKey = "Skin_Husk_Frost";
            p.AccessoryKeys.Add("Acc_Halo");

            PlannedSkillSlot ps = new PlannedSkillSlot();
            ps.Location = SkillSlotLocation.Q;
            ps.SkillKey = "St_Q_Laceration";
            ps.IsCore = true;
            ps.Gems.Add(new PlannedGemSlot(0, "Gem_E_Flow", true));
            ps.Gems.Add(new PlannedGemSlot(1, "Gem_L_Paranoia", false));
            p.Planned.Slots.Add(ps);

            string code = BuildCodeCodec.EncodeLobbyPreset(p, true);
            BuildCodeDecodeResult dec = BuildCodeCodec.Decode(code);
            Assert(dec.IsOk, "Full lobby decode failed: " + dec.ErrorDetail);
            LobbyPresetData d = dec.LobbyPreset;
            AssertEqual("谢尔迷失域6无星速通", d.Name, "CJK title roundtrip failed");
            Assert(d.HasDejavu && string.IsNullOrEmpty(d.DejavuItemKey), "Explicit Clear DejaVu lost");
            AssertEqual(2, d.BannedGameItems.Count, "Obliteration bans count mismatch");
            AssertEqual("LucidDream_Wild", d.LucidDreams[0], "LucidDream mismatch");
            Assert(d.HasCosmetics, "Cosmetics flag missing");
            AssertEqual("Skin_Husk_Frost", d.SkinKey, "Skin mismatch");
            AssertEqual("Acc_Halo", d.AccessoryKeys[0], "Accessory mismatch");
            AssertEqual(1, d.Planned.Slots.Count, "Planned build slot count mismatch");
            Assert(d.Planned.Slots[0].IsCore, "Planned skill core flag mismatch");
            AssertEqual("Gem_E_Flow", d.Planned.Slots[0].Gems[0].GemKey, "Planned gem mismatch");
            Assert(d.Planned.Slots[0].Gems[0].IsCore, "Planned gem core flag mismatch");
        }

        private static void TestRunSnapshotRoundTrip()
        {
            RunSnapshotData r = new RunSnapshotData();
            r.HeroKey = "Hero_Bismuth";
            r.HeroLevel = 32;
            r.Title = "Polaris Clear";
            r.HasMeta = true;
            r.DifficultyKey = "diffNightmare";
            r.LimboDepth = 6;
            r.LoopIndex = 2;
            r.VisitedWorlds = 11;
            r.VisitedLocations = 89;
            r.ElapsedSeconds = 2745;
            r.Outcome = RunOutcome.StarlessPath;
            r.Skills.Add(new RunSkillEntry(SkillSlotLocation.Q, "St_Q_BookStrike", 18));
            r.Skills.Add(new RunSkillEntry(SkillSlotLocation.W, "St_E_IceWall", 12));
            r.Skills.Add(new RunSkillEntry(SkillSlotLocation.Identity, "St_D_CommonFallenStar", 1));
            r.Gems.Add(new RunGemEntry(SkillSlotLocation.Q, 0, "Gem_L_Paranoia", 420));
            r.Gems.Add(new RunGemEntry(SkillSlotLocation.Q, 1, "Gem_U_GuidingCompass_Charged", 500));
            r.HasConstellations = true;
            r.StarsDestruction.Add(new StarEntry("Se_Star_Bismuth_D_Power", 5));
            r.LucidDreams.Add("LucidDream_MadLife");
            r.DejavuItemKey = "Gem_L_Paranoia";
            r.HasCombatHeadline = true;
            r.TotalDamage = 98765432L;
            r.MaxSingleHit = 1234567L;
            r.Kills = 1420;

            string code = BuildCodeCodec.EncodeRunSnapshot(r);
            Assert(code.StartsWith("SC1-R-", StringComparison.Ordinal), "Expected SC1-R prefix");
            BuildCodeDecodeResult dec = BuildCodeCodec.Decode(code);
            Assert(dec.IsOk, "Run snapshot decode failed: " + dec.ErrorDetail);
            AssertEqual(BuildCodeKind.Run, dec.Kind, "Expected Run kind");
            RunSnapshotData d = dec.RunSnapshot;
            AssertEqual("Hero_Bismuth", d.HeroKey, "Hero mismatch");
            AssertEqual(32, d.HeroLevel, "Level mismatch");
            AssertEqual(6, d.LimboDepth, "Limbo mismatch");
            AssertEqual(RunOutcome.StarlessPath, d.Outcome, "StarlessPath outcome mismatch");
            AssertEqual(3, d.Skills.Count, "Skill count mismatch");
            AssertEqual(2, d.Gems.Count, "Gem count mismatch");
            AssertEqual(500, d.Gems[1].Quality, "Gem quality mismatch");
            AssertEqual(5, d.StarsDestruction[0].Level, "Star showcase level mismatch");
            AssertEqual(98765432L, d.TotalDamage, "Damage headline mismatch");
            AssertEqual(1420, d.Kills, "Kills headline mismatch");
        }

        private static void TestUnknownPrefixFallback()
        {
            LobbyPresetData p = new LobbyPresetData();
            p.HeroKey = "FutureHeroV2_Solstice";
            p.HasTravelerSkills = true;
            p.SkillQKey = "CustomPrefixSkill_Nova";
            p.HasDejavu = true;
            p.DejavuItemKey = "RelicV2_AstralLens";

            string code = BuildCodeCodec.EncodeLobbyPreset(p, false);
            BuildCodeDecodeResult dec = BuildCodeCodec.Decode(code);
            Assert(dec.IsOk, "Forward-compat raw prefix failed: " + dec.ErrorDetail);
            AssertEqual("FutureHeroV2_Solstice", dec.LobbyPreset.HeroKey, "Future hero key mismatch");
            AssertEqual("CustomPrefixSkill_Nova", dec.LobbyPreset.SkillQKey, "Future skill key mismatch");
            AssertEqual("RelicV2_AstralLens", dec.LobbyPreset.DejavuItemKey, "Future dejavu key mismatch");
        }

        private static void TestProseRegexExtraction()
        {
            LobbyPresetData p = new LobbyPresetData();
            p.HeroKey = "Hero_Cetus";
            p.Name = "QQ Share";
            string code = BuildCodeCodec.EncodeLobbyPreset(p, false);

            string chatMsg = "【B站攻略】这套冰鲸迷失域6超稳！直接复制整段消息点导入即可：" + code + " 记得带护盾星座！";
            string extracted;
            Assert(BuildCodeCodec.TryExtractCode(chatMsg, out extracted), "Regex failed to extract code from prose");
            AssertEqual(code, extracted, "Extracted code mismatch");

            BuildCodeDecodeResult dec = BuildCodeCodec.Decode(chatMsg);
            Assert(dec.IsOk && dec.LobbyPreset.HeroKey == "Hero_Cetus", "Direct Decode(prose) failed");
        }

        private static void TestCrc32Corruption()
        {
            LobbyPresetData p = new LobbyPresetData();
            p.HeroKey = "Hero_Vesper";
            string code = BuildCodeCodec.EncodeLobbyPreset(p, false);

            // Flip 1 character inside payload
            char[] chars = code.ToCharArray();
            int pos = 8;
            chars[pos] = chars[pos] == 'A' ? 'B' : 'A';
            string corrupted = new string(chars);

            BuildCodeDecodeResult dec = BuildCodeCodec.Decode(corrupted);
            AssertEqual(BuildCodeDecodeStatus.ChecksumMismatch, dec.Status, "Expected ChecksumMismatch on 1-char flip");
        }

        private static void TestTruncatedCode()
        {
            LobbyPresetData p = new LobbyPresetData();
            p.HeroKey = "Hero_Lacerta";
            string code = BuildCodeCodec.EncodeLobbyPreset(p, false);
            string truncated = code.Substring(0, code.Length - 5);

            BuildCodeDecodeResult dec = BuildCodeCodec.Decode(truncated);
            AssertEqual(BuildCodeDecodeStatus.Truncated, dec.Status, "Expected Truncated status");
        }

        private static void TestUnsupportedVersion()
        {
            string future = "SC2-L-AAAAAAAAAAAAAAAA-DEADBEEF";
            BuildCodeDecodeResult dec = BuildCodeCodec.Decode(future);
            AssertEqual(BuildCodeDecodeStatus.UnsupportedVersion, dec.Status, "Expected UnsupportedVersion for SC2");
        }

        private static void TestZipBombRejected()
        {
            // Create 40 KiB of zeroes -> tiny compressed deflate stream (> 16 KiB inflated!)
            byte[] zeros = new byte[40000];
            byte[] compressed;
            using (MemoryStream ms = new MemoryStream())
            {
                using (DeflateStream ds = new DeflateStream(ms, CompressionMode.Compress, true))
                {
                    ds.Write(zeros, 0, zeros.Length);
                }
                compressed = ms.ToArray();
            }
            string b64 = Convert.ToBase64String(compressed).Replace('+', '-').Replace('/', '_').TrimEnd('=');
            string crc = Crc32.FormatHex8(Crc32.Compute("SC1-L-", compressed));
            string bomb = "SC1-L-" + b64 + "-" + crc;

            BuildCodeDecodeResult dec = BuildCodeCodec.Decode(bomb);
            AssertEqual(BuildCodeDecodeStatus.SizeLimitExceeded, dec.Status, "Zip-bomb payload must be rejected with SizeLimitExceeded");
        }

        private static void TestInvalidKeyCharsRejected()
        {
            Assert(!BuildCodeCodec.IsValidKey("Hero_Bad/Path"), "Slash must fail key validation");
            Assert(!BuildCodeCodec.IsValidKey("Hero_Bad Space"), "Space must fail key validation");
            Assert(BuildCodeCodec.IsValidKey("Hero_Cetus_2026"), "Alnum + underscore must pass");
        }

        private static void TestRunToLobbyConversion()
        {
            RunSnapshotData r = new RunSnapshotData();
            r.HeroKey = "Hero_Cetus";
            r.Title = "Frost Tank";
            r.Skills.Add(new RunSkillEntry(SkillSlotLocation.Q, "St_Q_Ice", 10));
            r.Skills.Add(new RunSkillEntry(SkillSlotLocation.W, "St_C_Blizzard", 8));
            r.Gems.Add(new RunGemEntry(SkillSlotLocation.W, 0, "Gem_E_Chill", 250));
            r.HasConstellations = true;
            r.StarsLife.Add(new StarEntry("Se_Star_Cetus_L_Shield", 4));
            r.LucidDreams.Add("LucidDream_Hard");

            LobbyPresetData conv = BuildCodeCodec.ConvertRunToLobbyPreset(r, "Converted");
            AssertEqual("Hero_Cetus", conv.HeroKey, "Converted Hero mismatch");
            AssertEqual("St_Q_Ice", conv.SkillQKey, "Converted Q mismatch");
            AssertEqual(1, conv.StarsLife.Count, "Converted Stars mismatch");
            AssertEqual(2, conv.Planned.Slots.Count, "Converted PlannedBuild slots mismatch");
            AssertEqual("Gem_E_Chill", conv.Planned.Slots[1].Gems[0].GemKey, "Converted PlannedBuild gem mismatch");
            Assert(conv.Planned.Slots[1].Gems[0].IsCore, "Quality >= 200 should flag Core gem");
        }

        private static void TestBuildCardFormatter()
        {
            LobbyPresetData p = new LobbyPresetData();
            p.HeroKey = "Hero_Cetus";
            p.Name = "Ice Tank";
            p.HasTravelerSkills = true;
            p.SkillQKey = "St_Q_Ice";
            p.HasDejavu = true;
            p.DejavuItemKey = "Gem_L_Paranoia";
            string code = BuildCodeCodec.EncodeLobbyPreset(p, false);

            MockResolver res = new MockResolver();
            string plain = BuildCardFormatter.FormatLobbyCard(p, code, BuildCardFormat.Plain, res, null);
            string md = BuildCardFormatter.FormatLobbyCard(p, code, BuildCardFormat.Markdown, res, null);
            string bb = BuildCardFormatter.FormatLobbyCard(p, code, BuildCardFormat.BbCode, res, null);

            Assert(plain.Contains(code) && plain.Contains("Cetus"), "Plain card missing code/hero");
            Assert(md.Contains("```") && md.Contains("### "), "Markdown card missing heading/code fence");
            Assert(bb.Contains("[code]" + code + "[/code]") && bb.Contains("[b]"), "BBCode card missing tags");
        }

        private static void TestConstellationMathCrossSlot()
        {
            AssertEqual(1f, ConstellationMath.GetCrossSlotStrength(StarCategory.Destruction, StarCategory.Destruction), "Same slot = 1.0");
            AssertEqual(1f, ConstellationMath.GetCrossSlotStrength(StarCategory.Flexible, StarCategory.Destruction), "Flex slot = 1.0");
            AssertEqual(1f, ConstellationMath.GetCrossSlotStrength(StarCategory.Life, StarCategory.Flexible), "Flex star = 1.0");
            AssertEqual(0.5f, ConstellationMath.GetCrossSlotStrength(StarCategory.Life, StarCategory.Destruction), "Cross-color = 0.5");
            Assert(ConstellationMath.IsCrossSlotPenalized(StarCategory.Imagination, StarCategory.Life), "Cross-color penalized");
            Assert(!ConstellationMath.IsCrossSlotPenalized(StarCategory.Flexible, StarCategory.Life), "Flexible not penalized");
        }

        private static void TestConstellationMathRestoredAndSlots()
        {
            Assert(ConstellationMath.IsRestoredLoadout(-1, -1, -1, -1), "All -1 must be restored loadout");
            Assert(!ConstellationMath.IsRestoredLoadout(0, -1, -1, -1), "Non -1 skill is not restored loadout");

            List<int> slots = ConstellationMath.ComputeAvailableSlotIndices(2, 5, new List<int> { 3 });
            AssertEqual(3, slots.Count, "2 default + 1 unlocked = 3 slots");
            AssertEqual(0, slots[0], "Slot 0");
            AssertEqual(1, slots[1], "Slot 1");
            AssertEqual(3, slots[2], "Unlocked slot 3");
        }

        private static void TestImportHostFullApply()
        {
            ProfileCapabilitySnapshot cap = CreateMockCapability(true);
            LobbyPresetData preset = CreateMockPreset();
            ImportSectionSelection sel = new ImportSectionSelection();
            Assert(!sel.ApplyCosmetics, "Cosmetics must default OFF for foreign imports");

            ImportPreviewPlan plan = ImportValidator.BuildPlan(preset, cap, sel);
            Assert(plan.CanApply, "Host full apply should be allowed");
            AssertEqual(0, plan.FatalCount, "Zero fatals");
            AssertEqual(1, plan.ResolvedSkillQIndex, "Q skill index resolved");
            AssertEqual(1, plan.ResolvedBannedItems.Count, "Host applies bans");
            AssertEqual(1, plan.ResolvedLucidDreams.Count, "Host applies lucid dreams");
            Assert(!plan.WillUpdateSkin, "Cosmetics skipped when toggle OFF");

            // Now enable Cosmetics explicitly
            sel.ApplyCosmetics = true;
            ImportPreviewPlan planWithCos = ImportValidator.BuildPlan(preset, cap, sel);
            Assert(planWithCos.WillUpdateSkin && planWithCos.ResolvedSkinKey == "Skin_Cetus_Ice", "Skin applies when opt-in ON");
        }

        private static void TestImportGuestSkipsHostOnly()
        {
            ProfileCapabilitySnapshot cap = CreateMockCapability(false); // Guest!
            LobbyPresetData preset = CreateMockPreset();
            ImportPreviewPlan plan = ImportValidator.BuildPlan(preset, cap, new ImportSectionSelection());

            Assert(plan.CanApply, "Guest should still be able to apply personal preset parts");
            Assert(!plan.WillUpdateBans, "Guest must NOT apply Obliteration bans");
            Assert(!plan.WillUpdateLucidDreams, "Guest must NOT apply Lucid Dreams");
            Assert(HasStatus(plan, ImportDiffStatus.SkippedGuestOnly), "Must show SkippedGuestOnly badge");
        }

        private static void TestImportLockedHeroFatal()
        {
            ProfileCapabilitySnapshot cap = CreateMockCapability(true);
            cap.UnlockedHeroes.Remove("Hero_Cetus");
            LobbyPresetData preset = CreateMockPreset();
            ImportPreviewPlan plan = ImportValidator.BuildPlan(preset, cap, new ImportSectionSelection());

            Assert(!plan.CanApply, "Locked Hero must block apply");
            Assert(plan.FatalCount >= 1, "Must record fatal entry");
        }

        private static void TestImportPartialApplyEdgeCases()
        {
            ProfileCapabilitySnapshot cap = CreateMockCapability(true);
            // Only 1 Destruction slot unlocked, lower star level (2/4), one locked star, one incompatible star
            cap.HeroUnlockedStarSlots["Hero_Cetus"][StarCategory.Destruction] = new List<int> { 0 };
            cap.OwnedStarLevels["Se_Star_A"] = 2; // MaxLevel=4 -> Downgraded!
            cap.OwnedStarLevels["Se_Star_Overflow"] = 4;
            cap.OwnedStarLevels["Se_Star_Incompat"] = 4;
            // Se_Star_Locked not owned -> SkippedLocked!
            cap.StarCatalog["Se_Star_A"] = new StarMetadataInfo { StarKey = "Se_Star_A", MaxLevel = 4, NativeCategory = StarCategory.Destruction };
            cap.StarCatalog["Se_Star_Overflow"] = new StarMetadataInfo { StarKey = "Se_Star_Overflow", MaxLevel = 4, NativeCategory = StarCategory.Destruction };
            cap.StarCatalog["Se_Star_Locked"] = new StarMetadataInfo { StarKey = "Se_Star_Locked", MaxLevel = 4, NativeCategory = StarCategory.Destruction };
            cap.StarCatalog["Se_Star_Incompat"] = new StarMetadataInfo { StarKey = "Se_Star_Incompat", MaxLevel = 4, NativeCategory = StarCategory.Destruction };
            cap.StarIncompatibilityCheck = delegate(string sk, string q, string r, string d, string m) { return sk == "Se_Star_Incompat"; };

            LobbyPresetData preset = CreateMockPreset();
            preset.StarsDestruction.Clear();
            preset.StarsDestruction.Add("Se_Star_Locked");
            preset.StarsDestruction.Add("Se_Star_Incompat");
            preset.StarsDestruction.Add("Se_Star_A");
            preset.StarsDestruction.Add("Se_Star_Overflow");

            ImportPreviewPlan plan = ImportValidator.BuildPlan(preset, cap, new ImportSectionSelection());
            Assert(plan.CanApply, "Partial apply should still be allowed");
            AssertEqual(1, plan.ResolvedStars[StarCategory.Destruction].Count, "Exactly 1 star fits in 1 unlocked slot");
            AssertEqual("Se_Star_A", plan.ResolvedStars[StarCategory.Destruction][0].Value.StarKey, "First eligible star placed");
            AssertEqual(2, plan.ResolvedStars[StarCategory.Destruction][0].Value.Level, "Star level clamped to local level 2");
            Assert(HasStatus(plan, ImportDiffStatus.Downgraded), "Must flag Downgraded star");
            Assert(HasStatus(plan, ImportDiffStatus.SkippedLocked), "Must flag SkippedLocked star");
            Assert(HasStatus(plan, ImportDiffStatus.SkippedIncompatible), "Must flag SkippedIncompatible star");
            Assert(HasStatus(plan, ImportDiffStatus.SkippedSlotCap), "Must flag SkippedSlotCap overflow");
        }

        private static void TestImportDejavuRules()
        {
            // 1. Limbo / Room disables DejaVu
            ProfileCapabilitySnapshot cap = CreateMockCapability(true);
            cap.AllowDejavu = false;
            LobbyPresetData preset = CreateMockPreset();
            ImportPreviewPlan plan = ImportValidator.BuildPlan(preset, cap, new ImportSectionSelection());
            Assert(!plan.WillUpdateDejavu, "Disabled room must skip DejaVu");
            Assert(HasStatus(plan, ImportDiffStatus.SkippedLimboOrRule), "Must flag SkippedLimboOrRule");

            // 2. DejaVu item banned by Obliteration Bans
            cap.AllowDejavu = true;
            cap.BannableItems.Add("Gem_L_Paranoia");
            preset.BannedGameItems.Add("Gem_L_Paranoia");
            plan = ImportValidator.BuildPlan(preset, cap, new ImportSectionSelection());
            Assert(!plan.WillUpdateDejavu, "Obliterated DejaVu item must be skipped");
            bool sawBanned = false;
            for (int i = 0; i < plan.Entries.Count; i++)
            {
                if (plan.Entries[i].DetailCode == "dejavu_banned" && plan.Entries[i].Status == ImportDiffStatus.SkippedLimboOrRule)
                {
                    sawBanned = true;
                    break;
                }
            }
            Assert(sawBanned, "Must record dejavu_banned SkippedLimboOrRule entry");
            preset.BannedGameItems.Remove("Gem_L_Paranoia");

            // 3. Insufficient Stardust
            cap.Stardust = 10;
            cap.DejavuCosts["Gem_L_Paranoia"] = 500;
            plan = ImportValidator.BuildPlan(preset, cap, new ImportSectionSelection());
            Assert(!plan.WillUpdateDejavu, "Insufficient stardust must skip DejaVu");

            // 4. Explicit Clear DejaVu always succeeds even with 0 stardust!
            preset.DejavuItemKey = string.Empty;
            plan = ImportValidator.BuildPlan(preset, cap, new ImportSectionSelection());
            Assert(plan.WillUpdateDejavu && string.IsNullOrEmpty(plan.ResolvedDejavuKey), "Explicit Clear DejaVu must succeed");
        }

        private static void TestPresetStoreAtomicAndRecovery()
        {
            string dir = Path.Combine(Path.GetTempPath(), "StarChartTest_" + Guid.NewGuid().ToString("N"));
            try
            {
                using (PresetStore store = new PresetStore())
                {
                    store.BindDirectory(dir);
                    LobbyPresetData p1 = CreateMockPreset();
                    p1.Name = "Limbo 6 Tank";
                    LobbyPresetData saved = store.SaveOrUpdate(p1);
                    store.SetVanillaSlotAlias("Hero_Cetus", 2, "Polaris");
                    Assert(store.Flush(3000), "Flush 1 failed");

                    // Second write creates .bak
                    store.Rename(saved.Id, "Limbo 6 Ice Tank");
                    Assert(store.Flush(3000), "Flush 2 failed");
                }

                string mainPath = Path.Combine(dir, "presets.json");
                string bakPath = mainPath + ".bak";
                Assert(File.Exists(mainPath) && File.Exists(bakPath), "Atomic write must produce primary and .bak");

                // Corrupt primary file -> verify automatic .bak recovery
                File.WriteAllText(mainPath, "{ CORRUPT JSON !!!");
                using (PresetStore recovered = new PresetStore())
                {
                    recovered.BindDirectory(dir);
                    Assert(recovered.RecoveredFromBackup, "Must recover from .bak on primary corruption");
                    AssertEqual(1, recovered.Count, "Recovered preset count mismatch");
                    AssertEqual("Polaris", recovered.GetVanillaSlotAlias("Hero_Cetus", 2), "Slot alias preserved");
                }
            }
            finally
            {
                try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
            }
        }

        private static void TestPresetStoreUndoBuffer()
        {
            using (PresetStore store = new PresetStore())
            {
                Assert(!store.HasUndoSnapshot, "Initially no undo snapshot");
                UndoLobbySnapshot snap = new UndoLobbySnapshot();
                snap.HeroKey = "Hero_Cetus";
                snap.VanillaSlotIndex = 3;
                snap.LocalDejavuCost = 250;
                snap.OverwrittenTargetHeroSlot = new UndoHeroSlotSnapshot
                {
                    HeroKey = "Hero_Husk",
                    VanillaSlotIndex = 1,
                    SkillQIndex = 2
                };
                store.StoreUndoSnapshot(snap);
                Assert(store.HasUndoSnapshot, "Undo snapshot stored");
                UndoLobbySnapshot popped = store.PopUndoSnapshot();
                AssertEqual(3, popped.VanillaSlotIndex, "Popped slot mismatch");
                AssertEqual(250, popped.LocalDejavuCost, "Popped DejaVu cost mismatch");
                Assert(popped.OverwrittenTargetHeroSlot != null && popped.OverwrittenTargetHeroSlot.HeroKey == "Hero_Husk", "Cross-hero overwritten slot preserved");
                Assert(!store.HasUndoSnapshot, "Buffer empty after pop");
            }
        }

        private static void TestRunHistoryStore()
        {
            string dir = Path.Combine(Path.GetTempPath(), "StarChartHist_" + Guid.NewGuid().ToString("N"));
            try
            {
                using (RunHistoryStore hs = new RunHistoryStore())
                {
                    hs.BindProfileDirectory(dir, "profile-abc-123");
                    ArchivedRunRecord r1 = MakeRun("run-1", 1000, RunOutcome.PureWhiteDream, 4, "Hero_Cetus");
                    r1.LucidDreams.Add("LucidDream_Wild");
                    hs.UpsertRun(r1);
                    hs.BackfillMissing(new List<ArchivedRunRecord>
                    {
                        MakeRun("run-1", 1000, RunOutcome.PureWhiteDream, 4, "Hero_Cetus"), // dup ignored
                        MakeRun("run-2", 2000, RunOutcome.StarlessPath, 6, "Hero_Husk")
                    });
                    // Trigger atomic rewrite so .bak is produced
                    hs.ToggleFavorite("run-2");
                    Assert(hs.Flush(3000), "History flush failed");
                    AssertEqual(2, hs.Count, "Expected 2 unique runs after dedupe");
                }

                // Append corrupt line manually -> reload must skip corrupt line cleanly
                string jsonl = Path.Combine(Path.Combine(Path.Combine(dir, "profiles"), "profile-abc-123"), "run-history.jsonl");
                File.AppendAllText(jsonl, "NOT VALID JSON LINE\n");

                using (RunHistoryStore hs2 = new RunHistoryStore())
                {
                    hs2.BindProfileDirectory(dir, "profile-abc-123");
                    List<ArchivedRunRecord> loaded = hs2.GetRunsSnapshot();
                    AssertEqual(2, loaded.Count, "Reloaded valid runs count");
                    AssertEqual(1, hs2.CorruptLinesSkipped, "Corrupt line skipped cleanly");
                    AssertEqual("run-2", loaded[0].RunId, "Runs sorted newest-first");
                }

                // Delete primary file -> verify automatic .bak fallback recovery!
                File.Delete(jsonl);
                Assert(File.Exists(jsonl + ".bak"), "Expected .bak file after rewrite");
                using (RunHistoryStore hs3 = new RunHistoryStore())
                {
                    hs3.BindProfileDirectory(dir, "profile-abc-123");
                    List<ArchivedRunRecord> recovered = hs3.GetRunsSnapshot();
                    AssertEqual(2, recovered.Count, "Recovered runs from .bak when primary missing");
                }
            }
            finally
            {
                try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
            }
        }

        private static void TestCareerAggregator()
        {
            CareerAggregator agg = new CareerAggregator();
            ProfileLifetimeStatsSnapshot ps = new ProfileLifetimeStatsSnapshot();
            ps.TotalPlayCount = 10;
            ps.TotalWins = 6;
            ps.TotalPlayTimeMinutes = 300;
            ps.Heroes.Add(new HeroLifetimeStatInput { HeroKey = "Hero_Cetus", PlayCount = 4, Wins = 3, MasteryLevel = 42, CompletedLimboDepth = 5 });
            ps.Skills.Add(new ItemLifetimeStatInput { ItemKey = "St_Q_Ice", PlayCount = 8, Wins = 5, UpgradeCount = 20 });

            List<ArchivedRunRecord> runs = new List<ArchivedRunRecord>
            {
                MakeRun("r1", 100, RunOutcome.PureWhiteDream, 5, "Hero_Cetus"),
                MakeRun("r2", 200, RunOutcome.StarlessPath, 6, "Hero_Cetus"),
                MakeRun("r3", 300, RunOutcome.GameOver, 6, "Hero_Husk")
            };

            CareerSummary s1 = agg.GetOrCompute(1, ps, runs);
            CareerSummary s2 = agg.GetOrCompute(1, ps, runs);
            Assert(ReferenceEquals(s1, s2), "Same version must return cached CareerSummary instance");
            AssertEqual(10L, s1.TotalRuns, "Total runs");
            AssertEqual(6, s1.BestLimboDepth, "Best Limbo depth from StarlessPath clear");
            AssertEqual(1, s1.PureWhiteCount, "PureWhite count");
            AssertEqual(1, s1.StarlessPathCount, "StarlessPath count");
            AssertEqual(1, s1.GameOverCount, "GameOver count");
            AssertEqual(2, s1.Travelers.Count, "Traveler count");
        }

        private static void TestUnlockChecklistAndSecrets()
        {
            PlannedBuild pb = new PlannedBuild();
            PlannedSkillSlot slot = new PlannedSkillSlot { Location = SkillSlotLocation.Q, SkillKey = "St_Q_Ice", IsCore = true };
            slot.Gems.Add(new PlannedGemSlot(0, "Gem_L_Paranoia", true));
            slot.Gems.Add(new PlannedGemSlot(1, "Gem_E_Flow", false));
            pb.Slots.Add(slot);

            LiveLoadoutSnapshot live = new LiveLoadoutSnapshot();
            live.OwnedSkills.Add("St_Q_Ice");
            live.OwnedGems.Add("Gem_L_Paranoia");

            ChecklistEvaluation eval = UnlockChecklistModel.EvaluateBuildChecklist(pb, live);
            AssertEqual(3, eval.TotalItems, "3 checklist items");
            AssertEqual(2, eval.AcquiredItems, "2 acquired");
            AssertEqual(2, eval.CoreTotal, "2 core items");
            AssertEqual(2, eval.CoreAcquired, "2 core acquired");

            SecretRunProgressInput sec = new SecretRunProgressInput();
            sec.CetusUnlocked = false;
            sec.SnowPilesDug = 5;
            sec.PolarisNodeUnlocked = true;
            sec.HasGuidingCompass = true;
            sec.GuidingCompassQuality = 350;
            sec.InStarrySkyZone = true;
            sec.HasConsortOfNightQuest = true;
            sec.ConsortOfNightProgress = "3/4";
            sec.HasObliviaxQuest = true;
            sec.ObliviaxRemainingTurns = 2;

            List<TrackedGoalState> goals = UnlockChecklistModel.BuildSecretGoals(sec);
            Assert(goals.Count >= 4, "Expected at least 4 active secret goals");

            UnlockChecklistModel model = new UnlockChecklistModel();
            List<TrackedGoalState> pinned = UnlockChecklistModel.SelectPinnedGoals(
                goals,
                new List<string> { "secret:cetus_snow", "secret:polaris_starless", "secret:erebos_ravens" },
                2);
            AssertEqual(2, pinned.Count, "MaxPins=2 must enforce cap");

            // First call seeds baseline -> 0 deltas
            AssertEqual(0, model.DetectProgressDeltas(pinned).Count, "Initial baseline emits 0 deltas");
            // Advance snow piles 5 -> 8 -> emits NewlyCompleted delta!
            pinned[0].Current = 8;
            pinned[0].Completed = true;
            List<GoalDeltaEvent> deltas = model.DetectProgressDeltas(pinned);
            AssertEqual(1, deltas.Count, "Progress increment must emit 1 delta");
            Assert(deltas[0].NewlyCompleted, "Completion must be flagged");
        }

        private static ProfileCapabilitySnapshot CreateMockCapability(bool isHost)
        {
            ProfileCapabilitySnapshot cap = new ProfileCapabilitySnapshot();
            cap.IsInLobby = true;
            cap.IsServerHost = isHost;
            cap.AllowDejavu = true;
            cap.Stardust = 1000;
            cap.TotalMasteryLevel = 80;
            cap.MaxObliterationSlots = 10;
            cap.CurrentHeroKey = "Hero_Cetus";
            cap.KnownHeroes.Add("Hero_Cetus");
            cap.UnlockedHeroes.Add("Hero_Cetus");

            Dictionary<SkillSlotLocation, List<string>> skills = new Dictionary<SkillSlotLocation, List<string>>();
            skills[SkillSlotLocation.Q] = new List<string> { "St_Q_Default", "St_Q_Ice" };
            skills[SkillSlotLocation.R] = new List<string> { "St_R_Default" };
            skills[SkillSlotLocation.Identity] = new List<string> { "St_D_Default" };
            skills[SkillSlotLocation.Movement] = new List<string> { "St_M_Default" };
            cap.HeroLoadoutSkills["Hero_Cetus"] = skills;
            cap.UnlockedSkills.Add("St_Q_Ice");
            cap.UnlockedSkills.Add("St_R_Default");
            cap.UnlockedSkills.Add("St_D_Default");
            cap.UnlockedSkills.Add("St_M_Default");

            Dictionary<StarCategory, List<int>> slots = new Dictionary<StarCategory, List<int>>();
            slots[StarCategory.Destruction] = new List<int> { 0, 1 };
            slots[StarCategory.Life] = new List<int> { 0, 1 };
            slots[StarCategory.Imagination] = new List<int> { 0, 1 };
            slots[StarCategory.Flexible] = new List<int> { 0, 1 };
            cap.HeroUnlockedStarSlots["Hero_Cetus"] = slots;

            cap.StarCatalog["Se_Star_Cetus_D_1"] = new StarMetadataInfo { StarKey = "Se_Star_Cetus_D_1", RequiredHeroKey = "Hero_Cetus", MaxLevel = 3, NativeCategory = StarCategory.Destruction };
            cap.OwnedStarLevels["Se_Star_Cetus_D_1"] = 3;

            cap.ValidDejavuItems.Add("Gem_L_Paranoia");
            cap.CompletedDejavuUnlocks.Add("Gem_L_Paranoia");
            cap.DejavuWinItems.Add("Gem_L_Paranoia");
            cap.DejavuCosts["Gem_L_Paranoia"] = 100;

            cap.BannableItems.Add("Gem_C_Junk");
            cap.KnownLucidDreams.Add("LucidDream_Wild");
            cap.AvailableLucidDreams.Add("LucidDream_Wild");

            cap.KnownSkins.Add("Skin_Cetus_Ice");
            cap.UnlockedSkins.Add("Skin_Cetus_Ice");
            return cap;
        }

        private static LobbyPresetData CreateMockPreset()
        {
            LobbyPresetData p = new LobbyPresetData();
            p.HeroKey = "Hero_Cetus";
            p.Name = "Mock Preset";
            p.HasTravelerSkills = true;
            p.SkillQKey = "St_Q_Ice";
            p.SkillRKey = "St_R_Default";
            p.HasConstellations = true;
            p.StarsDestruction.Add("Se_Star_Cetus_D_1");
            p.HasDejavu = true;
            p.DejavuItemKey = "Gem_L_Paranoia";
            p.HasObliterationBans = true;
            p.BannedGameItems.Add("Gem_C_Junk");
            p.HasLucidDreams = true;
            p.LucidDreams.Add("LucidDream_Wild");
            p.HasCosmetics = true;
            p.SkinKey = "Skin_Cetus_Ice";
            return p;
        }

        private static ArchivedRunRecord MakeRun(string id, long ts, RunOutcome outcome, int limbo, string heroKey)
        {
            ArchivedRunRecord r = new ArchivedRunRecord();
            r.RunId = id;
            r.StartTimestamp = ts;
            r.Outcome = outcome;
            r.LimboDepth = limbo;
            r.VisitedWorlds = 5;
            r.ElapsedSeconds = 1800;
            ArchivedPlayerBuild p = new ArchivedPlayerBuild();
            p.IsLocalPlayer = true;
            p.HeroKey = heroKey;
            p.Level = 25;
            r.Players.Add(p);
            return r;
        }

        private static bool HasStatus(ImportPreviewPlan plan, ImportDiffStatus status)
        {
            for (int i = 0; i < plan.Entries.Count; i++)
            {
                if (plan.Entries[i].Status == status) return true;
            }
            return false;
        }

        private sealed class MockResolver : IBuildNameResolver
        {
            public string GetHeroName(string k) { return k == "Hero_Cetus" ? "Cetus" : k; }
            public string GetSkillName(string k) { return k; }
            public string GetGemName(string k) { return k; }
            public string GetStarName(string k) { return k; }
            public string GetLucidDreamName(string k) { return k; }
            public string GetDifficultyName(string k) { return k; }
            public string GetItemName(string k) { return k; }
        }
    }
}
