using System;
using System.Collections.Generic;
using ShapeOfDreamsDreamPact.Core;

namespace ShapeOfDreamsDreamPact.Tests
{
    internal static class Program
    {
        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            Run("ConfigDynamicIsAlteringGameplay", TestConfigDynamicIsAlteringGameplay);
            Run("ConstellationValidatorValidAndViolations", TestConstellationValidator);
            Run("SlotAndEssenceValidatorVanillaAndCorruptedChaos", TestSlotAndEssenceValidator);
            Run("SlotAndEssenceValidatorHostModRelaxers", TestSlotAndEssenceHostModRelaxers);
            Run("StatAuditCalculatorSixProcessorsAndZeroFpLoop", TestStatAuditCalculatorSixProcessors);
            Run("StatAuditCalculatorPrefabTamperAndResidual3Tick", TestStatAuditTamperAndResidual);
            Run("CausalProvenanceLedgerMawVirtueUmbraAndRpcGuards", TestCausalProvenanceLedger);
            Run("AntiCheatPolicyEngineTiersHostModAndStealthLobby", TestAntiCheatPolicyEngine);
            Run("AntiYoinkLedgerVanillaShareInteropAndGrace", TestAntiYoinkLedger);
            Run("EquipmentLockStoreFollowsNetIdAndChainsConstraint", TestEquipmentLockStore);
            Run("SlotSwapStateMachineEqualAndCorruptedChaos4To3", TestSlotSwapStateMachine);
            Run("ReadyCheckSessionMultilingualAndJonasVote", TestReadyCheckSession);
            Run("JonasGuardLedgerAllModes", TestJonasGuardLedger);
            Run("RiftReadinessEvaluatorAdvisoryAndSoftGate", TestRiftReadinessEvaluator);
            Run("LobbyTimeMathAndProtocolCodec", TestLobbyTimeMathAndProtocolCodec);

            Console.WriteLine(string.Format("DreamPactCoreTests finished: {0} passed, {1} failed.", _passed, _failed));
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

        private static void AssertTrue(bool cond, string msg)
        {
            if (!cond) throw new Exception(msg);
        }

        private static void AssertEqual(int expected, int actual, string msg)
        {
            if (expected != actual) throw new Exception(msg + " (expected=" + expected + ", actual=" + actual + ")");
        }

        private static void AssertNear(float expected, float actual, float tol, string msg)
        {
            if (Math.Abs(expected - actual) > tol)
            {
                throw new Exception(msg + " (expected=" + expected + ", actual=" + actual + ", tol=" + tol + ")");
            }
        }

        private static void TestConfigDynamicIsAlteringGameplay()
        {
            // Fresh-install default MUST be Zero-[MOD] Cross-Play Pure Client Mode (isAlteringGameplay = false)
            PactConfigData fresh = new PactConfigData();
            AssertTrue(!PactConfigData.ComputeIsAlteringGameplay(fresh), "Fresh-install default MUST have isAlteringGameplay=false");
            AssertTrue(fresh.PureClientCrossPlayMode, "Fresh-install defaults to PureClientCrossPlayMode=true");
            AssertTrue(fresh.EquipmentLockEnabled && fresh.ShiftDragSwapEnabled && fresh.AntiCheatEnabled && fresh.SquadHudEnabled, "Pure client features ON by default");
            AssertTrue(!fresh.AntiYoinkEnabled && fresh.JonasGuardMode == JonasGuardMode.Off && !fresh.BossReadyCheckEnabled && !fresh.InInventoryDismantleHostEnabled, "Host mutators OFF by default");
            AssertTrue(fresh.HostAntiCheatPolicy == AntiCheatPolicy.MonitorAndAlert, "AntiCheat default MonitorAndAlert");
            AssertTrue(fresh.RiftReadinessMode == RiftReadinessMode.Advisory, "RiftReadiness default non-blocking Advisory");

            // Explicit opt-in to Host Co-op Guardian preset sets isAlteringGameplay=true
            PactConfigData cfg = new PactConfigData();
            cfg.ApplyHostCoopGuardianPreset();
            AssertTrue(PactConfigData.ComputeIsAlteringGameplay(cfg), "Host Guardian opt-in must set isAlteringGameplay=true");
            AssertTrue(cfg.AntiYoinkEnabled, "AntiYoink ON in Host Guardian");
            AssertTrue(cfg.JonasGuardMode == JonasGuardMode.WarnAndGrace, "JonasGuard WarnAndGrace in Host Guardian");
            AssertTrue(cfg.BossReadyCheckEnabled, "BossReadyCheck ON in Host Guardian");

            cfg.ApplyPureClientCrossPlayPreset();
            AssertTrue(!PactConfigData.ComputeIsAlteringGameplay(cfg), "Pure Client preset restores isAlteringGameplay=false");

            // Turning off all host mutators even with master flag false yields isAlteringGameplay=false
            cfg.PureClientCrossPlayMode = false;
            AssertTrue(!PactConfigData.ComputeIsAlteringGameplay(cfg), "Zero host mutators -> isAlteringGameplay=false");

            cfg.CustomMaxPlayers = 2;
            AssertTrue(PactConfigData.ComputeIsAlteringGameplay(cfg), "2P cap -> isAlteringGameplay=true");

            cfg.CustomMaxPlayers = 99;
            cfg.Sanitize();
            AssertEqual(4, cfg.CustomMaxPlayers, "CustomMaxPlayers must clamp strictly to 2..4");
            cfg.CustomMaxPlayers = 1;
            cfg.Sanitize();
            AssertEqual(2, cfg.CustomMaxPlayers, "CustomMaxPlayers min clamp 2");
        }

        private static void TestConstellationValidator()
        {
            // Valid loadout with mixed Flexible star
            LoadoutAuditInput valid = new LoadoutAuditInput();
            valid.PlayerGuid = "p1";
            valid.PlayerName = "Alice";
            valid.HeroTypeName = "Hero_Mist";
            valid.MaxDestructionSlots = 2;
            valid.MaxFlexibleSlots = 2;
            valid.AvailableQCount = 2;
            valid.SkillQIndex = 1;
            valid.Stars.Add(new StarEntrySnapshot { Name = "Star_D_1", Level = 3, MaxLevel = 3, ListCategory = PactStarCategory.Destruction, PrefabCategory = PactStarCategory.Destruction });
            valid.Stars.Add(new StarEntrySnapshot { Name = "Star_L_Flex", Level = 1, MaxLevel = 2, ListCategory = PactStarCategory.Flexible, PrefabCategory = PactStarCategory.Life });

            SanitizedLoadoutPlan plan;
            List<AnomalyRecord> res = ConstellationValidator.Validate(valid, new HostModCompatibilityProfile(), 10.0, out plan);
            AssertEqual(0, res.Count, "Valid loadout with Flexible star must produce 0 anomalies");
            AssertTrue(!plan.WasModified, "Valid loadout must not be modified");

            // Cheated loadout: AC-L01 over budget, AC-L02 level 99, AC-L03 dup + wrong color + wrong hero, AC-L04 OOB skill, AC-L05 excluded hero, AC-L06 Limbo dejavu, AC-L07 mastery advisory
            LoadoutAuditInput bad = new LoadoutAuditInput();
            bad.PlayerGuid = "p2";
            bad.PlayerName = "Cheater";
            bad.HeroTypeName = "Hero_BossTest";
            bad.IsHeroExcludedFromPool = true;
            bad.HasProfileStats = true;
            bad.JoinedElapsedSeconds = 10.0;
            bad.HeroMasteryLevel = 2;
            bad.MaxDestructionSlots = 1;
            bad.AvailableQCount = 2;
            bad.SkillQIndex = 9;
            bad.AllowDejavu = false;
            bad.SelectedDejavuItem = "Gem_L_PureSoul";
            bad.Stars.Add(new StarEntrySnapshot { Name = "Star_D_A", Level = 99, MaxLevel = 3, RequiredMasteryLevel = 15, ListCategory = PactStarCategory.Destruction, PrefabCategory = PactStarCategory.Destruction });
            bad.Stars.Add(new StarEntrySnapshot { Name = "Star_D_A", Level = 1, MaxLevel = 3, ListCategory = PactStarCategory.Flexible, PrefabCategory = PactStarCategory.Destruction }); // dup
            bad.Stars.Add(new StarEntrySnapshot { Name = "Star_D_B", Level = 1, MaxLevel = 3, ListCategory = PactStarCategory.Destruction, PrefabCategory = PactStarCategory.Destruction }); // over cap
            bad.Stars.Add(new StarEntrySnapshot { Name = "Star_LifeInDest", Level = 1, MaxLevel = 3, ListCategory = PactStarCategory.Destruction, PrefabCategory = PactStarCategory.Life }); // wrong color
            bad.Stars.Add(new StarEntrySnapshot { Name = "Star_OtherHero", Level = 1, MaxLevel = 3, MatchesHero = false, ListCategory = PactStarCategory.Flexible, PrefabCategory = PactStarCategory.Life }); // wrong hero

            List<AnomalyRecord> badRes = ConstellationValidator.Validate(bad, new HostModCompatibilityProfile(), 20.0, out plan);
            AssertTrue(HasRule(badRes, "AC-L01"), "Must detect AC-L01 over-budget");
            AssertTrue(HasRule(badRes, "AC-L02"), "Must detect AC-L02 star level > maxStarLevel");
            AssertTrue(HasRule(badRes, "AC-L03"), "Must detect AC-L03 dup/wrong-color/wrong-hero");
            AssertTrue(HasRule(badRes, "AC-L04"), "Must detect AC-L04 skill index OOB");
            AssertTrue(HasRule(badRes, "AC-L05"), "Must detect AC-L05 excluded hero");
            AssertTrue(HasRule(badRes, "AC-L06"), "Must detect AC-L06 Limbo dejavu");
            AssertTrue(HasRule(badRes, "AC-L07"), "Must detect AC-L07 mastery advisory");
            AssertTrue(plan.WasModified && plan.ClearDejavu, "Sanitizer must flag modified + clear dejavu");
            AssertEqual(0, plan.ClampedSkillQ, "Sanitizer clamps Q index to 0");
            AssertEqual(1, plan.ValidDestruction.Count, "Sanitizer keeps 1 valid Destruction star");
            AssertEqual(3, plan.ValidDestruction[0].Level, "Sanitizer clamps star level from 99 to maxStarLevel=3");
        }

        private static void TestSlotAndEssenceValidator()
        {
            // Legitimate Loop 5 build: Q has 4 slots via Corrupted Chaos, 11,350% Umbra, 8,970% DivineFaith, 360% Virtue, Lv 28 Memory -> ZERO FP!
            EquipmentAuditInput legitLoop = new EquipmentAuditInput();
            legitLoop.PlayerGuid = "p1";
            legitLoop.PlayerName = "Veteran";
            legitLoop.ZoneIndex = 2;
            legitLoop.LoopIndex = 5;
            legitLoop.ClearedCombatRooms = 80;
            legitLoop.HasServerSlotTracking = true;
            legitLoop.AuthorizedMaxGemCounts = new int[] { 4, 3, 3, 3, 0, 0 };
            legitLoop.Skills.Add(new SkillSlotSnapshot { Slot = PactSkillSlot.Q, SkillTypeName = "St_Q_Fleche", Level = 28, MaxGemCount = 4 });
            legitLoop.Skills.Add(new SkillSlotSnapshot { Slot = PactSkillSlot.Identity, SkillTypeName = "St_P_Mist", Level = 10, MaxGemCount = 0 });
            legitLoop.Skills.Add(new SkillSlotSnapshot { Slot = PactSkillSlot.Movement, SkillTypeName = "St_M_Dash", Level = 1, MaxGemCount = 0 });
            legitLoop.Gems.Add(new GemSocketSnapshot { SkillSlot = PactSkillSlot.Q, GemIndex = 0, GemTypeName = "Gem_L_Umbra", Quality = 11350 });
            legitLoop.Gems.Add(new GemSocketSnapshot { SkillSlot = PactSkillSlot.Q, GemIndex = 1, GemTypeName = "Gem_L_DivineFaith", Quality = 8970 });
            legitLoop.Gems.Add(new GemSocketSnapshot { SkillSlot = PactSkillSlot.Q, GemIndex = 2, GemTypeName = "Gem_E_Virtuousness", Quality = 360 });
            legitLoop.Gems.Add(new GemSocketSnapshot { SkillSlot = PactSkillSlot.Q, GemIndex = 3, GemTypeName = "Gem_U_GlacialCore", Quality = 7280 });

            List<AnomalyRecord> legitRes = SlotAndEssenceValidator.Validate(legitLoop, new HostModCompatibilityProfile(), 100.0);
            AssertEqual(0, legitRes.Count, "Legitimate Loop 5 + Corrupted Chaos 4th slot + 11,350% quality MUST have 0 false positives");

            // Cheater: 6 hidden essences in Identity (Steam #832747471495083407) + duplicate Essence + 5 slots on Q
            EquipmentAuditInput cheater = new EquipmentAuditInput();
            cheater.PlayerGuid = "p2";
            cheater.PlayerName = "StealthCheat";
            cheater.ZoneIndex = 0;
            cheater.LoopIndex = 0;
            cheater.ClearedCombatRooms = 0;
            cheater.Skills.Add(new SkillSlotSnapshot { Slot = PactSkillSlot.Q, SkillTypeName = "St_Q_Slash", Level = 20, MaxGemCount = 5 });
            cheater.Skills.Add(new SkillSlotSnapshot { Slot = PactSkillSlot.Identity, SkillTypeName = "St_P_Id", Level = 1, MaxGemCount = 6 });
            cheater.Skills.Add(new SkillSlotSnapshot { Slot = PactSkillSlot.Movement, SkillTypeName = "St_M_Dash", Level = 1, MaxGemCount = 1 });
            cheater.Gems.Add(new GemSocketSnapshot { SkillSlot = PactSkillSlot.Identity, GemIndex = 5, GemTypeName = "Gem_L_PureSoul", Quality = 900 });
            cheater.Gems.Add(new GemSocketSnapshot { SkillSlot = PactSkillSlot.Q, GemIndex = 0, GemTypeName = "Gem_L_PureSoul", Quality = 100 });

            List<AnomalyRecord> cheatRes = SlotAndEssenceValidator.Validate(cheater, new HostModCompatibilityProfile(), 105.0);
            AssertTrue(HasRule(cheatRes, "AC-S01"), "Must detect Q 5-slot violation");
            AssertTrue(HasRule(cheatRes, "AC-S02"), "Must detect hidden 6-essence Identity / Movement slots");
            AssertTrue(HasRule(cheatRes, "AC-S03"), "Must detect duplicate PureSoul essences");
            AssertTrue(HasRule(cheatRes, "AC-S04"), "Must emit Tier-3 advisory for Zone-0 Room-0 Lv20/900%");
        }

        private static void TestSlotAndEssenceHostModRelaxers()
        {
            HostModCompatibilityProfile compat = new HostModCompatibilityProfile();
            compat.IsLobbyDeclaredModded = true;
            compat.RelaxGemSlotLimits = true;
            compat.RelaxDuplicateEssences = true;

            EquipmentAuditInput modded = new EquipmentAuditInput();
            modded.ZoneIndex = 1;
            modded.ClearedCombatRooms = 5;
            modded.Skills.Add(new SkillSlotSnapshot { Slot = PactSkillSlot.Q, Level = 5, MaxGemCount = 6 });
            modded.Gems.Add(new GemSocketSnapshot { SkillSlot = PactSkillSlot.Q, GemIndex = 4, GemTypeName = "Gem_C_Sulfur", Quality = 150 });
            modded.Gems.Add(new GemSocketSnapshot { SkillSlot = PactSkillSlot.Q, GemIndex = 5, GemTypeName = "Gem_C_Sulfur", Quality = 150 });

            List<AnomalyRecord> res = SlotAndEssenceValidator.Validate(modded, compat, 50.0);
            AssertEqual(0, res.Count, "DewGemSlotCount + ControlledMerge relaxers must produce 0 false positives");
        }

        private static void TestStatAuditCalculatorSixProcessors()
        {
            // Verify Vesper AP->AD, KillingFlow AS->AD, AnnihilationStance, Supersymmetry MaxHP=1, Cetus BonusHP->AD+AP, Excess Crit >100%
            PureBaseStats b = new PureBaseStats { AttackDamage = 60f, AbilityPower = 80f, MaxHealth = 500f, Armor = 20f, CritChance = 0.10f, CritAmp = 1.5f };
            PureBonusStats sc = new PureBonusStats { AttackDamageFlat = 5f, AbilityPowerFlat = 6f, MaxHealthFlat = 50f };
            PureBonusStats bn = new PureBonusStats
            {
                AttackDamageFlat = 1200f,
                AttackDamagePercentage = 50f,
                AbilityPowerFlat = 1800f,
                AbilityPowerPercentage = 40f,
                MaxHealthFlat = 10864f, // Legit Divine Faith 2716 stacks!
                CritChanceFlat = 2.40f, // 250% Excess Supercrit!
                AttackSpeedPercentage = 120f // Excess AS converted by KillingFlow
            };
            StatProcessorFlags proc = new StatProcessorFlags
            {
                HasVesperApToAd = true,
                VesperRatio = 0.5f,
                HasKillingFlow = true,
                KillingFlowRatio = 2.0f,
                HasAnnihilationStance = true,
                AnnihilationAtkSpdPct = 60f,
                HasCetusBonusHp = true,
                CetusAmp = 0.05f
            };

            PureFinalStats expected = StatAuditCalculator.ComputeExpectedFinalStats(b, sc, bn, 15, proc);
            AssertNear(1.60f, expected.AttackSpeedMultiplier, 0.001f, "KillingFlow clamps to 1.0 then AnnihilationStance adds +0.60");
            AssertTrue(expected.AttackDamage > 4000f, "Vesper + KillingFlow + Cetus BonusHP accurately reflected");
            AssertNear(2.50f, expected.CritChance, 0.01f, "Excess Crit 250% computed accurately");

            StatAuditInput legitInput = new StatAuditInput
            {
                PlayerGuid = "v1",
                PlayerName = "VesperMain",
                HeroLevel = 15,
                ZoneIndex = 3,
                LoopIndex = 4,
                ClearedCombatRooms = 50,
                ElapsedGameTime = 2400f,
                HasPrefabBaseline = true,
                PrefabBase = b,
                PrefabScaling = sc,
                LiveBase = b,
                LiveScaling = sc,
                LiveBonus = bn,
                LiveFinal = expected,
                Processors = proc
            };
            PlayerAuditState st = new PlayerAuditState { PlayerGuid = "v1", PlayerName = "VesperMain" };
            List<AnomalyRecord> res = StatAuditCalculator.Evaluate(legitInput, st, new HostModCompatibilityProfile(), 2400.0);
            AssertEqual(0, res.Count, "Exact high-loop 6-processor build MUST yield 0 anomalies");

            // Verify Supersymmetry MaxHP=1 runs BEFORE Cetus BonusHP priority 101
            proc.HasSupersymmetry = true;
            PureFinalStats ssStats = StatAuditCalculator.ComputeExpectedFinalStats(b, sc, bn, 15, proc);
            AssertNear(1.0f, ssStats.MaxHealth, 0.001f, "Supersymmetry sets MaxHealth = 1");
        }

        private static void TestStatAuditTamperAndResidual()
        {
            PureBaseStats prefabBase = new PureBaseStats { AttackDamage = 50f, AbilityPower = 50f, MaxHealth = 400f, Armor = 10f };
            PureBaseStats tamperedBase = prefabBase;
            tamperedBase.AttackDamage = 9999f;

            StatAuditInput inp = new StatAuditInput
            {
                PlayerGuid = "c1",
                PlayerName = "StatHacker",
                HeroLevel = 1,
                HasPrefabBaseline = true,
                PrefabBase = prefabBase,
                LiveBase = tamperedBase,
                LiveFinal = StatAuditCalculator.ComputeExpectedFinalStats(tamperedBase, default(PureBonusStats), default(PureBonusStats), 1, null),
                HasInfiniteUnattributedInvuln = true,
                InvulnSourceId = "ConsoleInvul"
            };
            // Tamper finalStats too
            inp.LiveFinal.AbilityPower = 50000f;

            PlayerAuditState st = new PlayerAuditState { PlayerGuid = "c1", PlayerName = "StatHacker" };
            List<AnomalyRecord> t1 = StatAuditCalculator.Evaluate(inp, st, new HostModCompatibilityProfile(), 1.0);
            AssertTrue(HasRule(t1, "AC-E01"), "Must immediately detect prefab baseStats tamper (Tier 1)");
            AssertTrue(HasRule(t1, "AC-E05"), "Must immediately detect ConsoleInvul (Tier 1)");
            AssertTrue(!HasRule(t1, "AC-E02"), "AC-E02 residual must debounce until 3 consecutive ticks");

            StatAuditCalculator.Evaluate(inp, st, new HostModCompatibilityProfile(), 2.0);
            List<AnomalyRecord> t3 = StatAuditCalculator.Evaluate(inp, st, new HostModCompatibilityProfile(), 3.0);
            AssertTrue(HasRule(t3, "AC-E02"), "AC-E02 fires on 3rd consecutive tampered FinalStats tick");
        }

        private static void TestCausalProvenanceLedger()
        {
            CausalProvenanceLedger ledger = new CausalProvenanceLedger();

            // Legitimate Maw of Doom +3 level jump and 11,350% Umbra upgrade inside CausalTransactionScope -> ZERO FP!
            ledger.EnterScope("ServerOp");
            AssertTrue(ledger.AuditSkillLevelDelta("p1", "Alice", "St_Q_Slash", 10, 13, 50.0) == null, "Maw of Doom +3 inside scope = 0 FP");
            AssertTrue(ledger.AuditQualityDelta("p1", "Alice", "Gem_L_Umbra", 10000, 11350, 50.0) == null, "High-loop upgrade inside scope = 0 FP");
            AssertTrue(ledger.AuditCurrencyJump("p1", "Alice", "Gold", 1000, 20000, 50.0) == null, "EarnGold inside scope = 0 FP");
            ledger.ExitScope("ServerOp");

            // Continue save suppression window -> ZERO FP!
            ledger.SuppressUntil(100.0);
            AssertTrue(ledger.AuditQualityDelta("p1", "Alice", "Gem_E_Virtuousness", 100, 360, 99.0) == null, "Continue restore suppressed = 0 FP");

            // Unsourced Cheat Engine write outside any scope -> Tier 2 caught!
            AnomalyRecord ceGem = ledger.AuditQualityDelta("p2", "CEUser", "Gem_C_Sulfur", 100, 9999, 120.0);
            AssertTrue(ceGem != null && ceGem.RuleId == "AC-S04" && ceGem.Tier == EvidenceTier.Tier2CausalMismatch, "Unsourced CE quality write caught");

            AnomalyRecord ceGold = ledger.AuditCurrencyJump("p2", "CEUser", "Gold", 50, 999999, 121.0);
            AssertTrue(ceGold != null && ceGold.RuleId == "AC-E04", "Unsourced CE gold write caught");

            // RPC guards: negative currency, forged skipRangeCheck, out-of-range interact, 31/s rejected cast spam, position warp
            AssertTrue(CausalProvenanceLedger.ValidateGiveCurrencyRpc("p2", "Bad", 100, 50, -500, 0, "p1", 122.0) != null, "Negative CmdGiveCurrency blocked");
            AssertTrue(CausalProvenanceLedger.ValidateGiveCurrencyRpc("p1", "Good", 100, 50, 50, 0, "p2", 122.0) == null, "Valid CmdGiveCurrency allowed");
            AssertTrue(CausalProvenanceLedger.ValidateCastRpc("p2", "Bad", true, 0, 1, true, false, 122.0) != null, "Forged skipRangeCheck blocked");
            AssertTrue(CausalProvenanceLedger.ValidateCastRpc("p1", "Bismuth", true, 0, 1, false, false, 122.0) == null, "Legit Bismuth cast allowed");
            AssertTrue(CausalProvenanceLedger.ValidateInteractRangeRpc("p2", "Bad", 45f, 3f, 122.0) != null, "Cross-map CmdInteract blocked");

            AnomalyRecord spam = null;
            for (int i = 0; i < 31; i++) spam = ledger.RecordCooldownRejectedCast("p2", "Spam", 130.0 + i * 0.01);
            AssertTrue(spam != null && spam.Tier == EvidenceTier.Tier3HeuristicAdvisory, ">30/s rejected cast flood triggers Tier 3 advisory");

            // Corrupted Chaos +1 slot tracking
            ledger.InitializePlayerSlots("p1", new int[] { 3, 3, 3, 3, 0, 0 });
            ledger.GrantCorruptedChaosSlot("p1", PactSkillSlot.Q);
            AssertEqual(4, ledger.GetOrCreateAuthorizedSlots("p1")[0], "Corrupted Chaos raises Q cap 3->4");
            ledger.GrantCorruptedChaosSlot("p1", PactSkillSlot.Q);
            AssertEqual(4, ledger.GetOrCreateAuthorizedSlots("p1")[0], "Corrupted Chaos caps strictly at 4");
        }

        private static void TestAntiCheatPolicyEngine()
        {
            AntiCheatPolicyEngine engine = new AntiCheatPolicyEngine();
            PactConfigData cfg = new PactConfigData();
            cfg.HostAntiCheatPolicy = AntiCheatPolicy.AutoKick;
            cfg.AutoKickTier1Strikes = 2;

            // While fresh-default PureClientCrossPlayMode == true, even Host enforces AlertOnly (zero mutation)
            bool bcast;
            AnomalyRecord pureCheck = new AnomalyRecord { RuleId = "AC-L01", Tier = EvidenceTier.Tier1Deterministic, PlayerGuid = "g0", PlayerName = "Guest0" };
            AssertTrue(engine.RecordAndDecide(pureCheck, cfg, true, 5.0, out bcast) == PactActionVerdict.AlertOnly, "PureClientCrossPlayMode must stay AlertOnly");

            // Opt into Host Guardian enforcement
            cfg.PureClientCrossPlayMode = false;
            engine.Reset();

            // AC-M01 Stealth Modded Lobby detection (un-badged vanilla lobby containing DewGemSlotCount:: key)
            engine.BuildHostCompatibility(false, null, new string[] { "DewGemSlotCount::slots:v1:12" }, false);
            AssertTrue(engine.IsStealthModdedLobby, "Must detect stealth modded lobby via customData key when isModded=false");

            // AC-M03 Host unknown third-party gameplay mod auto-downgrades stat/slot enforcement to Monitor-Only
            engine.Reset();
            engine.BuildHostCompatibility(true, new string[] { "com.thirdparty.crazyrpgoverhaul" }, null, false);
            AssertTrue(engine.Compat.HasUnknownGameplayMods, "Unknown gameplay mod flagged");

            AnomalyRecord t1Slot = new AnomalyRecord { RuleId = "AC-S01", Tier = EvidenceTier.Tier1Deterministic, PlayerGuid = "g1", PlayerName = "Guest" };
            PactActionVerdict vModded = engine.RecordAndDecide(t1Slot, cfg, true, 10.0, out bcast);
            AssertTrue(vModded == PactActionVerdict.AlertOnly, "Unknown host gameplay mod must auto-downgrade AC-S01 to AlertOnly (0 FP kicks!)");

            // Clean host: Tier 3 NEVER kicks/sanitizes; Tier 2 NEVER auto-kicks; Tier 1 kicks on strike 2
            engine.Reset();
            engine.BuildHostCompatibility(false, new string[] { "com.yemengqi.shapeofdreams.dreampact" }, null, false);

            AnomalyRecord t3 = new AnomalyRecord { RuleId = "AC-E03", Tier = EvidenceTier.Tier3HeuristicAdvisory, PlayerGuid = "g2", PlayerName = "Guest2" };
            AssertTrue(engine.RecordAndDecide(t3, cfg, true, 20.0, out bcast) == PactActionVerdict.AlertOnly, "Tier 3 must ALWAYS be AlertOnly");

            AnomalyRecord t2 = new AnomalyRecord { RuleId = "AC-S04", Tier = EvidenceTier.Tier2CausalMismatch, PlayerGuid = "g2", PlayerName = "Guest2" };
            AssertTrue(engine.RecordAndDecide(t2, cfg, true, 21.0, out bcast) == PactActionVerdict.SanitizeBlock, "Tier 2 must NEVER silent auto-kick");
            AssertTrue(bcast, "First broadcast allowed on initial confirmed anomaly");

            AnomalyRecord s1 = new AnomalyRecord { RuleId = "AC-L01", Tier = EvidenceTier.Tier1Deterministic, PlayerGuid = "g2", PlayerName = "Guest2" };
            AssertTrue(engine.RecordAndDecide(s1, cfg, true, 22.0, out bcast) == PactActionVerdict.SanitizeBlock, "Strike 1 -> SanitizeBlock");
            AssertTrue(!bcast, "Per-player 10s broadcast cooldown prevents chat spam 1s later");

            AnomalyRecord s2 = new AnomalyRecord { RuleId = "AC-L02", Tier = EvidenceTier.Tier1Deterministic, PlayerGuid = "g2", PlayerName = "Guest2" };
            AssertTrue(engine.RecordAndDecide(s2, cfg, true, 33.0, out bcast) == PactActionVerdict.KickPlayer, "Strike 2 -> KickPlayer");
            AssertTrue(bcast, "Broadcast allowed again once 10s cooldown elapses");

            // Host self-protection: registered Host keeps IsHost==true and ALWAYS receives AlertOnly (never kicked/sanitized!)
            PlayerAuditState hostSt = engine.GetOrCreatePlayer("host-1", "HostPlayer", "Hero_Mist", true, true);
            AnomalyRecord hostAnom = new AnomalyRecord { RuleId = "AC-L01", Tier = EvidenceTier.Tier1Deterministic, PlayerGuid = "host-1", PlayerName = "HostPlayer" };
            AssertTrue(engine.RecordAndDecide(hostAnom, cfg, true, 50.0, out bcast) == PactActionVerdict.AlertOnly, "Registered Host must stay AlertOnly");
            AssertTrue(hostSt.IsHost && hostSt.IsLocal, "RecordAndDecide must preserve IsHost and IsLocal flags");
        }

        private static void TestAntiYoinkLedger()
        {
            AntiYoinkLedger ledger = new AntiYoinkLedger();
            List<uint> unlock = new List<uint>();
            List<uint> relock = new List<uint>();

            // Case 1: owner.shareItemsWhenDropped == true (vanilla default) -> Timed 15s lock
            AssertTrue(ledger.RegisterDrop(100, "p1", true, AntiYoinkMode.TimedLock, 15, 10.0), "Registers timed drop");
            AssertTrue(ledger.ShouldBlockDismantleForGrace(100, "p2", 12.0), "Teammate blocked while locked");
            AssertTrue(!ledger.ShouldBlockDismantleForGrace(100, "p1", 12.0), "Owner can dismantle own drop immediately");
            ledger.Tick(26.0, unlock, relock);
            AssertEqual(1, unlock.Count, "Timed lock unlocks after 15s");
            AssertEqual(100, (int)unlock[0], "Item 100 unlocked");

            // Case 2: owner.shareItemsWhenDropped == false (v1.4 vanilla private) -> NEVER unlocked by timer!
            AssertTrue(ledger.RegisterDrop(200, "p1", false, AntiYoinkMode.TimedLock, 15, 30.0), "Registers private drop");
            ledger.Tick(999.0, unlock, relock);
            AssertEqual(0, unlock.Count, "Must respect shareItemsWhenDropped=false and NOT unlock on timer");

            // Owner pings item 200 -> unlocks immediately + activates 3s dismantle grace for teammates
            AssertTrue(ledger.OnOwnerPing(200, "p1", 0, 3, 1000.0), "Owner Ping unlocks item 200");
            AssertTrue(ledger.ShouldBlockDismantleForGrace(200, "p2", 1001.5), "Teammate blocked from accidental dismantle during 3s grace");
            AssertTrue(!ledger.ShouldBlockDismantleForGrace(200, "p2", 1004.0), "Teammate allowed after 3s grace");

            // Case 3: Owner disconnects -> auto-unlocks remaining items
            ledger.RegisterDrop(300, "p3", false, AntiYoinkMode.PrivateUntilPing, 15, 1010.0);
            List<uint> dcUnlocked = ledger.UnlockAllForOwner("p3");
            AssertEqual(1, dcUnlocked.Count, "Owner disconnect unlocks item 300");
        }

        private static void TestEquipmentLockStore()
        {
            EquipmentLockStore store = new EquipmentLockStore();
            store.BindRun("run-abc");
            AssertTrue(store.ToggleLock(501, EquipmentLockStore.SkillSlotKey(PactSkillSlot.Q)), "Locks Q netId=501");
            AssertTrue(store.IsLocked(501, EquipmentLockStore.SkillSlotKey(PactSkillSlot.E)), "Lock follows netId=501 after Q->E swap");
            AssertTrue(store.ShouldBlockAction(501, "", PactLockAction.DestructiveShrine, true), "Blocks Maw of Doom when enabled");
            AssertTrue(!store.ShouldBlockAction(501, "", PactLockAction.DestructiveShrine, false), "Allows destructive shrine if toggle off");

            // Cooperative chaining with BuildWhileDown (must respect prior delegate returning false)
            AssertTrue(!EquipmentLockStore.EvaluateChainedConstraint(false, delegate { return false; }), "Must honor prior BuildWhileDown false constraint");
            AssertTrue(!EquipmentLockStore.EvaluateChainedConstraint(true, delegate { return true; }), "Must block locked item even when prior allows");
            AssertTrue(EquipmentLockStore.EvaluateChainedConstraint(false, delegate { return true; }), "Allows unlocked item when prior allows");

            // JSON persistence & reload reconciliation
            string json = store.ToJson();
            EquipmentLockStore restored = new EquipmentLockStore();
            AssertTrue(restored.LoadFromJson(json, "run-abc"), "Loads persisted lock state");
            Dictionary<string, uint> postReload = new Dictionary<string, uint>();
            postReload[EquipmentLockStore.SkillSlotKey(PactSkillSlot.Q)] = 999; // re-spawned netId after save reload
            restored.ReconcileEquipped(postReload);
            AssertTrue(restored.IsLockedByNetId(999), "Fallback slot key re-binds to new netId after reload");
        }

        private static void TestSlotSwapStateMachine()
        {
            SlotSwapStateMachine fsm = new SlotSwapStateMachine();
            // Corrupted Chaos 4 slots on Q (all 4 occupied) <-> 3 slots on E (all 3 occupied)
            SlotSwapStep s0 = fsm.BeginSwap(PactSkillSlot.Q, PactSkillSlot.E,
                new uint[] { 10, 11, 12, 13 },
                new uint[] { 20, 21, 22 },
                1.0);
            AssertTrue(s0 != null && s0.Kind == SlotSwapStepKind.SwapSkill, "Step 0 swaps skill");

            SlotSwapStep s1 = fsm.OnSkillSwapAck(PactSkillSlot.Q, PactSkillSlot.E, 1.1);
            AssertTrue(s1 != null && s1.Kind == SlotSwapStepKind.SwapGem && s1.FromGemIndex == 0 && s1.ToGemIndex == 0, "Step 1 swaps index 0");

            SlotSwapStep s2 = fsm.OnGemSwapAck(PactSkillSlot.Q, 0, PactSkillSlot.E, 0, 1.2);
            AssertTrue(s2 != null && s2.FromGemIndex == 1 && s2.ToGemIndex == 1, "Step 2 swaps index 1");

            SlotSwapStep s3 = fsm.OnGemSwapAck(PactSkillSlot.Q, 1, PactSkillSlot.E, 1, 1.3);
            AssertTrue(s3 != null && s3.FromGemIndex == 2 && s3.ToGemIndex == 2, "Step 3 swaps index 2");

            SlotSwapStep done = fsm.OnGemSwapAck(PactSkillSlot.Q, 2, PactSkillSlot.E, 2, 1.4);
            AssertTrue(done == null && !fsm.IsActive, "Swap finished cleanly");
            AssertTrue(fsm.LastOutcome == SlotSwapOutcome.CompletedWithOverflowKept, "4th gem safely kept on Q when E full (0 floor drops)");

            // Case 2: 4 slots on Q (only index 3 occupied) <-> 3 slots on E (index 0 empty) -> re-homes Q[3] into E[0]!
            SlotSwapStep r0 = fsm.BeginSwap(PactSkillSlot.Q, PactSkillSlot.E,
                new uint[] { 0, 0, 0, 99 },
                new uint[] { 0, 21, 22 },
                5.0);
            SlotSwapStep r1 = fsm.OnSkillSwapAck(PactSkillSlot.Q, PactSkillSlot.E, 5.1); // swaps index 1
            SlotSwapStep r2 = fsm.OnGemSwapAck(PactSkillSlot.Q, 1, PactSkillSlot.E, 1, 5.2); // swaps index 2
            SlotSwapStep r3 = fsm.OnGemSwapAck(PactSkillSlot.Q, 2, PactSkillSlot.E, 2, 5.3); // re-homes Q[3] -> E[0]
            AssertTrue(r3 != null && r3.FromSkill == PactSkillSlot.Q && r3.FromGemIndex == 3 && r3.ToSkill == PactSkillSlot.E && r3.ToGemIndex == 0,
                "Overflow Q[3] re-homed cleanly into empty E[0]");
            fsm.OnGemSwapAck(PactSkillSlot.Q, 3, PactSkillSlot.E, 0, 5.4);
            AssertTrue(fsm.LastOutcome == SlotSwapOutcome.Completed, "Re-homed swap completed cleanly");
        }

        private static void TestReadyCheckSession()
        {
            AssertTrue(ReadyCheckSession.ParseChatChoice("1") == ReadyVoteChoice.Ready, "Parse '1'");
            AssertTrue(ReadyCheckSession.ParseChatChoice("准备") == ReadyVoteChoice.Ready, "Parse ZH ready");
            AssertTrue(ReadyCheckSession.ParseChatChoice("준비") == ReadyVoteChoice.Ready, "Parse KO ready");
            AssertTrue(ReadyCheckSession.ParseChatChoice("готов") == ReadyVoteChoice.Ready, "Parse RU ready");
            AssertTrue(ReadyCheckSession.ParseChatChoice("0") == ReadyVoteChoice.Wait, "Parse '0'");
            AssertTrue(ReadyCheckSession.ParseChatChoice("等") == ReadyVoteChoice.Wait, "Parse ZH wait");
            AssertTrue(ReadyCheckSession.IsJonasVoteCommand("!jonas"), "Parse !jonas");

            ReadyCheckSession s = new ReadyCheckSession();
            List<ReadyParticipant> parts = new List<ReadyParticipant>
            {
                new ReadyParticipant { Guid = "a", Name = "Alice" },
                new ReadyParticipant { Guid = "b", Name = "Bob" },
                new ReadyParticipant { Guid = "c", Name = "Carol" }
            };
            s.Start("s1", ReadyCheckKind.BossFight, "Boss", parts, 15.0, true, false, "a");
            AssertEqual(1, s.ReadyCount, "Initiator auto-ready");
            s.CastVote("b", ReadyVoteChoice.Ready);
            AssertTrue(s.IsActive, "Still waiting for Carol");
            s.RemoveParticipant("c"); // Carol disconnects
            AssertTrue(s.Phase == ReadyCheckPhase.Passed, "Recalculates pass on disconnect");
        }

        private static void TestJonasGuardLedger()
        {
            JonasGuardLedger jg = new JonasGuardLedger();
            // WarnAndGrace: 1st hit warns + blocks for 3s; hits within 3s silent block; hit after 3s passes
            AssertTrue(jg.EvaluateHit(77, false, JonasGuardMode.WarnAndGrace, 3.0f, 10.0) == JonasHitDecision.BlockAndWarnChat, "1st stray hit warns & blocks");
            AssertTrue(jg.EvaluateHit(77, false, JonasGuardMode.WarnAndGrace, 3.0f, 11.5) == JonasHitDecision.BlockSilent, "Within 3s grace blocks silently");
            AssertTrue(jg.EvaluateHit(77, true, JonasGuardMode.WarnAndGrace, 3.0f, 13.5) == JonasHitDecision.AllowDamage, "After 3s intentional hit allowed");

            // StrictInvulnerable always blocks until UnlockMerchantByVote
            JonasGuardLedger strict = new JonasGuardLedger();
            AssertTrue(strict.EvaluateHit(88, false, JonasGuardMode.StrictInvulnerable, 3.0f, 1.0) == JonasHitDecision.BlockAndWarnChat, "Strict blocks & warns");
            AssertTrue(strict.EvaluateHit(88, false, JonasGuardMode.StrictInvulnerable, 3.0f, 20.0) == JonasHitDecision.BlockAndWarnChat, "Strict still blocks after 20s");
            strict.UnlockMerchantByVote(88);
            AssertTrue(strict.EvaluateHit(88, false, JonasGuardMode.StrictInvulnerable, 3.0f, 21.0) == JonasHitDecision.AllowDamage, "Vote unlock allows attack");

            // UnlockAllForRoom BEFORE first hit must immediately allow first hit on any Jonas in room, and Clear resets it
            JonasGuardLedger preUnlock = new JonasGuardLedger();
            preUnlock.UnlockAllForRoom();
            AssertTrue(preUnlock.EvaluateHit(99, false, JonasGuardMode.StrictInvulnerable, 3.0f, 1.0) == JonasHitDecision.AllowDamage, "!jonas before first hit must allow damage");
            preUnlock.Clear();
            AssertTrue(preUnlock.EvaluateHit(99, false, JonasGuardMode.StrictInvulnerable, 3.0f, 2.0) == JonasHitDecision.BlockAndWarnChat, "Room change Clear() restores protection");
        }

        private static void TestRiftReadinessEvaluator()
        {
            RiftReadinessEvaluator eval = new RiftReadinessEvaluator();
            RoomReadinessSnapshot snap = new RoomReadinessSnapshot();
            snap.UnpickedHighRarityDrops = 1;
            snap.Players.Add(new PlayerReadinessItem { PlayerName = "Alice", HasUnspentDustAtWell = true, DreamDust = 140, HasUnclaimedChaosOrChoice = true });

            RiftReadinessDecision adv = eval.Evaluate(snap, RiftReadinessMode.Advisory, 5, 8.0f, 100.0);
            AssertTrue(!adv.ShouldInterruptTravel && adv.ShouldBroadcastNotice, "Advisory notifies without blocking");

            RiftReadinessDecision g1 = eval.Evaluate(snap, RiftReadinessMode.SoftGate, 5, 8.0f, 110.0);
            AssertTrue(g1.ShouldInterruptTravel && g1.ShouldBroadcastNotice, "SoftGate 1st click interrupts & notifies");

            RiftReadinessDecision g2 = eval.Evaluate(snap, RiftReadinessMode.SoftGate, 5, 8.0f, 114.0);
            AssertTrue(!g2.ShouldInterruptTravel && g2.IsSoftGateOverrideActive, "SoftGate 2nd click within 8s proceeds (zero softlock)");
        }

        private static void TestLobbyTimeMathAndProtocolCodec()
        {
            long now = 1766600000L;
            long start = LobbyTimeMath.ComputeAccurateStartUnixTimestamp(now, 2520f); // 42m
            AssertEqual(2520, (int)(now - start), "Accurate start timestamp subtracts 42m elapsed");
            AssertEqual(0, (int)LobbyTimeMath.ComputeSafeElapsedSeconds(now, now + 999L), "Future timestamp clamped to 0s");
            AssertTrue(LobbyTimeMath.FormatElapsedShort(2520L) == "42m 00s", "Formats 42m cleanly");

            PactRpcEnvelope orig = new PactRpcEnvelope
            {
                Kind = PactRpcKind.QuickDismantleRequest,
                FlagA = true,
                IntA = 2,
                IntB = 1,
                NetId = 4242,
                Text = "Gem_L_Umbra"
            };
            string encoded = PactProtocolCodec.EncodeRpc(orig);
            PactRpcEnvelope decoded;
            AssertTrue(PactProtocolCodec.TryDecodeRpc(encoded, out decoded), "RPC round-trip decodes");
            AssertTrue(decoded.Kind == orig.Kind && decoded.FlagA && decoded.IntA == 2 && decoded.IntB == 1 && decoded.NetId == 4242 && decoded.Text == "Gem_L_Umbra",
                "RPC payload fields preserved identically");
        }

        private static bool HasRule(List<AnomalyRecord> list, string ruleId)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].RuleId == ruleId) return true;
            }
            return false;
        }
    }
}
