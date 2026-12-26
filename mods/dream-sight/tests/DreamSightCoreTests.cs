using System;
using System.Collections.Generic;
using System.IO;
using ShapeOfDreamsDreamSight.Core;

namespace ShapeOfDreamsDreamSight.Tests
{
    internal static class Program
    {
        private static int _passed;
        private static int _failed;

        private static int Main(string[] args)
        {
            Run("Config_Presets_And_Sanitize", TestConfigPresetsAndSanitize);
            Run("Config_AtomicSave_And_BackupRecovery", TestConfigAtomicSaveAndBackupRecovery);
            Run("VfxPolicy_Channels_And_DarkUrge_FriendlyFire_Safety", TestVfxChannelsAndDarkUrgeSafety);
            Run("VfxPolicy_Protected_And_EnemyTelegraph_Invariants", TestVfxProtectedAndEnemyInvariants);
            Run("VfxPolicy_4VariantCap_StripVanilla_And_Fallback", TestVfx4VariantCapAndFallback);
            Run("VfxPolicy_ShaderMath_CutoffMonotonicity_And_Hsv", TestVfxShaderMathAndHsv);
            Run("VfxPolicy_ExpOrb_Deescalation_And_ColorblindContrast", TestVfxExpOrbAndColorblind);
            Run("AdaptiveBudgeter_EmaHysteresis_And_EnemyExemption", TestAdaptiveBudgeterHysteresisAndExemption);
            Run("AdaptiveBudgeter_TransitionWarmup_And_StepDown", TestAdaptiveBudgeterWarmupAndStepDown);
            Run("DamageCoalescer_MicroHitAggregation_And_ExactSum", TestDamageCoalescerAggregation);
            Run("DamageCoalescer_SelfTaken_And_Crit_NeverDelayed", TestDamageCoalescerSelfTakenAndCrit);
            Run("DamageCoalescer_ActiveSlotCap_DropsMicroKeepsBoss", TestDamageCoalescerSlotCap);
            Run("CrisisClassifier_PriorityOrdering_Dedup_And_LowHpHysteresis", TestCrisisClassifierOrderingAndHysteresis);
            Run("CrisisClassifier_Curses_MirageElites_And_Cap", TestCrisisClassifierCursesAndMirage);
            Run("OspTracker_HostAuthoritative_AllStates", TestOspHostAuthoritative);
            Run("OspTracker_ClientDeterministic_TriggerGraceSpentRiftReset", TestOspClientDeterministic);
            Run("OspTracker_ClientFragilityBlock_And_MidJoinHonesty", TestOspClientBlockAndMidJoin);
            Run("OspTracker_Lifeline_OblivionSuppression", TestOspLifelineOblivion);
            Run("OffscreenPointer_OnscreenSkip_BehindInversion_And_Clamp", TestOffscreenPointerMath);
            Run("OffscreenPointer_PrioritySort_And_MaxCap", TestOffscreenPointerSorting);
            Run("AudioSynth_AllCues_ValidPcm_Peak_And_ZeroDc", TestAudioSynthPcmValidity);
            Run("AudioCooldownGate_GlobalAndPerCue_And_Bypass", TestAudioCooldownGate);

            Console.WriteLine(string.Format("DreamSightCoreTests summary: {0} passed, {1} failed.", _passed, _failed));
            return _failed == 0 ? 0 : 1;
        }

        private static void Run(string name, Action test)
        {
            try
            {
                test();
                _passed++;
                Console.WriteLine("[PASS] " + name);
            }
            catch (Exception ex)
            {
                _failed++;
                Console.WriteLine("[FAIL] " + name + " -> " + ex.Message);
            }
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new Exception("Assertion failed: " + message);
        }

        private static void AssertNear(float actual, float expected, float eps, string message)
        {
            if (Math.Abs(actual - expected) > eps)
            {
                throw new Exception(string.Format("Assertion failed ({0}): expected {1}, got {2}", message, expected, actual));
            }
        }

        private static void TestConfigPresetsAndSanitize()
        {
            DreamSightConfig cfg = DreamSightConfig.CreateDefault();
            Assert(cfg.ActivePreset == DreamSightPreset.Balanced, "Default preset should be Balanced");
            AssertNear(cfg.SelfVfxOpacity, 0.80f, 0.001f, "Balanced self opacity");
            AssertNear(cfg.AllyVfxOpacity, 0.45f, 0.001f, "Balanced ally opacity");
            Assert(cfg.FriendlyAoETintScope == FriendlyTintScope.GroundTelegraphsOnly, "Balanced friendly tint scope");
            Assert(!cfg.DisableNonImportantVolumetricFog, "Balanced keeps fog on");

            DreamSightConfig.ApplyPreset(cfg, DreamSightPreset.CoopChaos);
            AssertNear(cfg.AllyVfxOpacity, 0.18f, 0.001f, "CoopChaos ally opacity");
            Assert(cfg.FriendlyAoETintScope == FriendlyTintScope.AllAllySkillVfx, "CoopChaos expands friendly tint to all ally VFX");
            AssertNear(cfg.AllyCameraShakeScale, 0.0f, 0.001f, "CoopChaos ally shake zero");

            DreamSightConfig.ApplyPreset(cfg, DreamSightPreset.PotatoFps);
            Assert(cfg.MaxNonEnemyPointLights == 0, "Potato zero non-enemy lights");
            Assert(cfg.DisableNonImportantVolumetricFog, "Potato disables non-important fog");
            Assert(cfg.ShowMiniPerfPill, "Potato shows mini FPS pill");

            // Out-of-bounds clamping
            cfg.SelfVfxOpacity = -5f;
            cfg.AllyVfxOpacity = 99f;
            cfg.TargetFps = 10;
            cfg.StuckVfxTimeoutSeconds = 1f;
            cfg.AllowEnemyNonTelegraphDim = false;
            cfg.EnemyNonTelegraphOpacity = 0.10f;
            cfg.Sanitize();
            AssertNear(cfg.SelfVfxOpacity, 0f, 0.001f, "Clamp min");
            AssertNear(cfg.AllyVfxOpacity, 1f, 0.001f, "Clamp max");
            Assert(cfg.TargetFps == 30, "Target FPS floor 30");
            AssertNear(cfg.StuckVfxTimeoutSeconds, 8f, 0.001f, "Cleanup timeout floor 8s");
            AssertNear(cfg.EnemyNonTelegraphOpacity, 1f, 0.001f, "Enemy opacity forced 1 when advanced dim off");
        }

        private static void TestConfigAtomicSaveAndBackupRecovery()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "DreamSightTest_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                string path = Path.Combine(tempDir, "config.json");
                DreamSightConfig cfg = DreamSightConfig.CreateDefault();
                cfg.AllyVfxOpacity = 0.27f;
                cfg.TargetFps = 120;

                string err;
                Assert(DreamSightConfig.SaveToFile(path, cfg, out err), "First save ok: " + err);
                // Save second time so .bak is created
                cfg.AllyVfxOpacity = 0.33f;
                Assert(DreamSightConfig.SaveToFile(path, cfg, out err), "Second save ok: " + err);
                Assert(File.Exists(path + ".bak"), "Backup file should exist");

                DreamSightConfig loaded = DreamSightConfig.LoadFromFile(path, out err);
                AssertNear(loaded.AllyVfxOpacity, 0.33f, 0.001f, "Round-trip opacity");
                Assert(loaded.TargetFps == 120, "Round-trip target FPS");

                // Corrupt primary file -> must transparently recover .bak (0.27f)
                File.WriteAllText(path, "{ broken json !!!");
                DreamSightConfig recovered = DreamSightConfig.LoadFromFile(path, out err);
                AssertNear(recovered.AllyVfxOpacity, 0.27f, 0.001f, "Backup recovery opacity");
                Assert(!string.IsNullOrEmpty(err), "Corruption recovery warning should be populated");
            }
            finally
            {
                try { Directory.Delete(tempDir, true); }
                catch { }
            }
        }

        private static void TestVfxChannelsAndDarkUrgeSafety()
        {
            DreamSightConfig cfg = DreamSightConfig.CreateDefault();

            VfxClassificationInput selfIn = new VfxClassificationInput();
            selfIn.IsAbilityInstance = true;
            selfIn.HasHumanOwner = true;
            selfIn.OwnerIsViewer = true;
            Assert(VfxChannelPolicy.Classify(selfIn) == VfxChannel.Self, "Viewer ability -> Self");

            VfxClassificationInput allyIn = new VfxClassificationInput();
            allyIn.IsAbilityInstance = true;
            allyIn.HasHumanOwner = true;
            allyIn.OwnerIsViewer = false;
            Assert(VfxChannelPolicy.Classify(allyIn) == VfxChannel.Ally, "Teammate ability -> Ally");

            // Dark Urge friendly fire safety: Ally attacks MUST promote to Protected!
            allyIn.ViewerHasDarkUrgeFriendlyFire = true;
            VfxChannelDecision darkUrgeDec = VfxChannelPolicy.Evaluate(allyIn, cfg, 1, false);
            Assert(darkUrgeDec.Channel == VfxChannel.Protected, "DarkUrge viewer promotes Ally VFX to Protected");
            AssertNear(darkUrgeDec.Opacity, 1f, 0.001f, "DarkUrge Ally VFX opacity must remain 1.0");
            Assert(!darkUrgeDec.ApplyFriendlyTint, "DarkUrge Ally VFX must not be tinted safe cyan");

            allyIn.ViewerHasDarkUrgeFriendlyFire = false;
            allyIn.OwnerHasDarkUrgeFriendlyFire = true;
            Assert(VfxChannelPolicy.Classify(allyIn) == VfxChannel.Protected, "DarkUrge caster promotes Ally VFX to Protected");
        }

        private static void TestVfxProtectedAndEnemyInvariants()
        {
            DreamSightConfig cfg = DreamSightConfig.CreateDefault();
            DreamSightConfig.ApplyPreset(cfg, DreamSightPreset.PotatoFps);

            // IOtherPlayersTonedDownDisable (e.g. Doomsday Meteor, Revive, Curse explosion) NEVER dimmed
            VfxClassificationInput disableIn = new VfxClassificationInput();
            disableIn.IsAbilityInstance = true;
            disableIn.HasHumanOwner = true;
            disableIn.OwnerIsViewer = false;
            disableIn.ImplementsTonedDownDisable = true;
            VfxChannelDecision dec = VfxChannelPolicy.Evaluate(disableIn, cfg, 1, false);
            Assert(dec.Channel == VfxChannel.Protected, "IOtherPlayersTonedDownDisable -> Protected");
            AssertNear(dec.Opacity, 1f, 0.001f, "Protected opacity == 1");
            Assert(!dec.NeedsVariantSlot, "Protected needs no variant slot");

            // Enemy danger telegraphs NEVER dimmed even if advanced non-telegraph enemy dim is turned on
            cfg.AllowEnemyNonTelegraphDim = true;
            cfg.EnemyNonTelegraphOpacity = 0.45f;
            VfxClassificationInput enemyTele = new VfxClassificationInput();
            enemyTele.IsAbilityInstance = true;
            enemyTele.IsTelegraphOrDangerIndicator = true;
            enemyTele.HasHumanOwner = false;
            VfxChannelDecision enemyDec = VfxChannelPolicy.Evaluate(enemyTele, cfg, 1, false);
            Assert(enemyDec.Channel == VfxChannel.Enemy, "Monster telegraph -> Enemy");
            AssertNear(enemyDec.Opacity, 1f, 0.001f, "Enemy telegraph opacity MUST stay 1.0");
            Assert(enemyDec.ApplyEnemyTelegraphBoost, "Enemy telegraph boost enabled");

            // Authored other-player floor (e.g. Sanctuary of El) respected
            VfxClassificationInput flooredAlly = new VfxClassificationInput();
            flooredAlly.IsAbilityInstance = true;
            flooredAlly.HasHumanOwner = true;
            flooredAlly.OwnerIsViewer = false;
            flooredAlly.HasAuthoredOtherPlayerLimit = true;
            flooredAlly.AuthoredOtherPlayerFloorAlpha = 0.45f;
            VfxChannelDecision floorDec = VfxChannelPolicy.Evaluate(flooredAlly, cfg, 1, false);
            AssertNear(floorDec.Opacity, 0.45f, 0.001f, "Authored floor overrides Potato 0.08 ally opacity");
        }

        private static void TestVfx4VariantCapAndFallback()
        {
            DreamSightConfig cfg = DreamSightConfig.CreateDefault();
            cfg.OverrideVanillaOtherPlayerDimming = true;

            VfxClassificationInput allyIn = new VfxClassificationInput();
            allyIn.IsAbilityInstance = true;
            allyIn.HasHumanOwner = true;
            allyIn.OwnerIsViewer = false;

            // 4 existing slots INCLUDING vanilla vOtherPlayersTonedDown -> stripping vanilla frees a slot!
            VfxChannelDecision stripDec = VfxChannelPolicy.Evaluate(allyIn, cfg, 4, true);
            Assert(stripDec.ShouldStripVanillaOtherPlayerVariant, "Should strip vanilla other-player variant");
            Assert(stripDec.NeedsVariantSlot, "Should fit inside 4 slots after stripping vanilla");
            Assert(!stripDec.UseRuntimeFallback, "No fallback needed when slot freed");

            // 4 existing slots with NO vanilla variant to strip -> must cleanly fall back to Tier-2 runtime MPB!
            VfxChannelDecision overflowDec = VfxChannelPolicy.Evaluate(allyIn, cfg, 4, false);
            Assert(!overflowDec.NeedsVariantSlot, "Must not exceed 4 executable variant slots");
            Assert(overflowDec.UseRuntimeFallback, "Must trigger Tier-2 runtime MPB fallback on 4-slot overflow");

            // CompatCrisisPerfOnly disables all variant slots
            cfg.CompatCrisisPerfOnly = true;
            VfxChannelDecision compatDec = VfxChannelPolicy.Evaluate(allyIn, cfg, 1, false);
            Assert(!compatDec.NeedsVariantSlot && !compatDec.UseRuntimeFallback, "Compat mode bypasses VFX variants");
        }

        private static void TestVfxShaderMathAndHsv()
        {
            // Perceptual HDR exponent makes additive shaders fade steeper than plain shaders
            float addAlpha = VfxChannelPolicy.ComputePerceptualAlpha(0.5f, "Shader Graphs/Fx_Shoot&Hit_Particle_add");
            float stdAlpha = VfxChannelPolicy.ComputePerceptualAlpha(0.5f, "URP/Particles/Unlit");
            Assert(addAlpha < stdAlpha, "Additive HDR shader must fade steeper than standard shader");

            // Opaque alpha-clipped cutoff MUST rise monotonically as alpha decreases (erosion, no dark square)
            float c100 = VfxChannelPolicy.ComputeOpaqueErodedCutoff(0.40f, 1.00f);
            float c50 = VfxChannelPolicy.ComputeOpaqueErodedCutoff(0.40f, 0.50f);
            float c10 = VfxChannelPolicy.ComputeOpaqueErodedCutoff(0.40f, 0.10f);
            Assert(c100 < c50 && c50 < c10 && c10 <= 1.0f, "Opaque cutoff must monotonically rise toward 1");

            // Transparent cutoff scales down with alpha
            AssertNear(VfxChannelPolicy.ComputeTransparentScaledCutoff(0.50f, 0.20f), 0.10f, 0.001f, "Transparent cutoff scale");

            // Alpha-test queue detection
            Assert(VfxChannelPolicy.IsAlphaClippedQueue(2450), "2450 is AlphaTest");
            Assert(!VfxChannelPolicy.IsAlphaClippedQueue(3000), "3000 is Transparent");

            // HDR-preserving hue shift keeps HDR brightness (> 1.0) intact
            RgbColor hdrRed = new RgbColor(2.5f, 0.2f, 0.2f, 1f);
            RgbColor hdrCyan = VfxChannelPolicy.ShiftHuePreservingHdr(hdrRed, 0.52f, 1.0f, 1.0f);
            Assert(hdrCyan.G > 2.0f && hdrCyan.B > 2.0f && hdrCyan.R < 0.5f, "HDR hue shift preserves >1 luminance into cyan");
        }

        private static void TestVfxExpOrbAndColorblind()
        {
            DreamSightConfig cfg = DreamSightConfig.CreateDefault();
            VfxClassificationInput xpIn = new VfxClassificationInput();
            xpIn.IsExpOrbPickup = true;
            VfxChannelDecision xpDec = VfxChannelPolicy.Evaluate(xpIn, cfg, 0, false);
            Assert(xpDec.Channel == VfxChannel.NeutralPickup, "XP orb -> NeutralPickup");
            Assert(xpDec.ApplyExpOrbDeescalation, "XP orb de-escalation active");
            Assert(xpDec.VisualScale < 1f && xpDec.Opacity < 1f, "XP orb scaled & softened");

            // Every colorblind palette must maintain strong RGB distance between Friendly and Enemy accents
            ColorblindPalette[] palettes = new ColorblindPalette[]
            {
                ColorblindPalette.ClassicCrimson,
                ColorblindPalette.HighVisAmber,
                ColorblindPalette.ProtanDeutanSafe,
                ColorblindPalette.TritanopiaSafe
            };
            for (int i = 0; i < palettes.Length; i++)
            {
                RgbColor enemy = VfxChannelPolicy.GetEnemyDangerColor(palettes[i]);
                RgbColor friendly = VfxChannelPolicy.GetFriendlyPaletteColor(palettes[i], 190f);
                float dist = VfxChannelPolicy.ComputeColorDistanceRgb(enemy, friendly);
                Assert(dist >= 0.70f, "Palette " + palettes[i] + " must have clear Friendly/Enemy separation (dist=" + dist + ")");
            }
        }

        private static void TestAdaptiveBudgeterHysteresisAndExemption()
        {
            DreamSightConfig cfg = DreamSightConfig.CreateDefault();
            cfg.TargetFps = 60;
            AdaptivePerfBudgeter b = new AdaptivePerfBudgeter();
            b.Reset(0f, 60);

            // Advance past 1.5s warmup at healthy 60 FPS
            PerfBudgetSnapshot snap = b.SampleFrame(1f / 60f, 2.0f, false, cfg);
            Assert(snap.Tier == PerfPressureTier.T0Normal, "Healthy 60 FPS stays T0");

            // Sustained severe lag (25 FPS -> dt = 0.04s) escalates rapidly to T3Emergency
            float t = 2.04f;
            for (int i = 0; i < 60; i++)
            {
                snap = b.SampleFrame(0.04f, t, false, cfg);
                t += 0.04f;
            }
            Assert(snap.Tier == PerfPressureTier.T3Emergency, "Sustained 25 FPS should reach T3Emergency");

            // Hard Enemy & Protected exemptions at T3Emergency
            Assert(b.AllowOneShotBurst(VfxChannel.Enemy, false, cfg), "Enemy burst NEVER culled at T3");
            Assert(b.AllowOneShotBurst(VfxChannel.Protected, false, cfg), "Protected burst NEVER culled at T3");
            Assert(b.AllowOneShotBurst(VfxChannel.Ally, true, cfg), "Telegraph NEVER culled at T3");
            Assert(b.ComputeEffectiveMaxParticles(200, VfxChannel.Enemy, false, cfg) == 200, "Enemy maxParticles untouched at T3");
            Assert(b.ComputeEffectiveMaxParticles(200, VfxChannel.Protected, false, cfg) == 200, "Protected maxParticles untouched at T3");

            // Non-enemy particles ARE scaled down with safe floor >= 4
            int scaledAlly = b.ComputeEffectiveMaxParticles(200, VfxChannel.Ally, false, cfg);
            Assert(scaledAlly >= 4 && scaledAlly < 40, "Ally maxParticles capped sharply at T3: " + scaledAlly);

            // Non-enemy burst cap enforces limit (4 at T3)
            int allowedCount = 0;
            for (int i = 0; i < 10; i++)
            {
                if (b.AllowOneShotBurst(VfxChannel.Ally, false, cfg)) allowedCount++;
            }
            Assert(allowedCount == 4, "T3 allows exactly 4 non-enemy bursts/frame, got " + allowedCount);
        }

        private static void TestAdaptiveBudgeterWarmupAndStepDown()
        {
            DreamSightConfig cfg = DreamSightConfig.CreateDefault();
            cfg.TargetFps = 60;
            AdaptivePerfBudgeter b = new AdaptivePerfBudgeter();
            b.Reset(0f, 60);

            // Lag during room transition warmup MUST NOT escalate
            PerfBudgetSnapshot s = b.SampleFrame(0.10f, 0.5f, false, cfg);
            Assert(s.Tier == PerfPressureTier.T0Normal, "Warmup ignores transition hitch");

            // Lag while paused MUST NOT escalate
            s = b.SampleFrame(0.10f, 3.0f, true, cfg);
            Assert(s.Tier == PerfPressureTier.T0Normal, "Paused frame ignored");

            // Escalate to T2
            float t = 3.0f;
            for (int i = 0; i < 50; i++)
            {
                t += 0.025f;
                s = b.SampleFrame(0.025f, t, false, cfg); // 40 FPS
            }
            Assert(s.Tier >= PerfPressureTier.T2Aggressive, "40 FPS should escalate to T2+");

            // Brief 0.5s recovery MUST hold tier (anti-oscillation hysteresis >= 2.5s)
            PerfPressureTier peakTier = s.Tier;
            for (int i = 0; i < 30; i++)
            {
                t += 1f / 75f;
                s = b.SampleFrame(1f / 75f, t, false, cfg);
            }
            Assert(s.Tier == peakTier, "Short recovery < 2.5s must not prematurely oscillate down");

            // Sustained recovery > 8s steps down gracefully back to T0
            for (int i = 0; i < 600; i++)
            {
                t += 1f / 75f;
                s = b.SampleFrame(1f / 75f, t, false, cfg);
            }
            Assert(s.Tier == PerfPressureTier.T0Normal, "Sustained 75 FPS recovers cleanly back to T0");
        }

        private static void TestDamageCoalescerAggregation()
        {
            DreamSightConfig cfg = DreamSightConfig.CreateDefault();
            cfg.DamageNumberCoalesceMs = 200f;
            DamageNumberCoalescer c = new DamageNumberCoalescer();

            // 5 rapid non-crit hits on same enemy within 100ms -> buffered and summed cleanly!
            CoalescedFlushEvent? imm;
            for (int i = 0; i < 5; i++)
            {
                IncomingNumberEvent e = new IncomingNumberEvent();
                e.VictimId = 101;
                e.Kind = DamageBucketKind.NormalDamage;
                e.Amount = 12.5f;
                e.VictimMaxHealth = 1000f;
                e.TimeSeconds = 10.0f + i * 0.02f;
                NumberDecision d = c.Submit(e, 5, 1.0f, cfg, out imm);
                Assert(d == NumberDecision.BufferedForCoalesce, "Rapid micro-hit should buffer");
                Assert(!imm.HasValue, "Should not flush before batch limit");
            }

            List<CoalescedFlushEvent> flushed = new List<CoalescedFlushEvent>();
            c.FlushDue(10.15f, flushed);
            Assert(flushed.Count == 0, "Not due yet at 10.15s");

            c.FlushDue(10.25f, flushed);
            Assert(flushed.Count == 1, "Exactly one aggregated number flushed at 10.25s");
            AssertNear(flushed[0].TotalAmount, 62.5f, 0.001f, "Exact aggregated damage sum preserved");
            Assert(flushed[0].HitCount == 5, "Hit count tracked accurately");
            Assert(c.TotalCoalesced == 4, "4 hits merged into first bucket");
        }

        private static void TestDamageCoalescerSelfTakenAndCrit()
        {
            DreamSightConfig cfg = DreamSightConfig.CreateDefault();
            cfg.DamageNumberCoalesceMs = 300f;
            cfg.CoalesceCritsInHighPressure = false;
            DamageNumberCoalescer c = new DamageNumberCoalescer();
            CoalescedFlushEvent? imm;

            // Self-taken damage MUST pass through immediately even when active slots are saturated!
            IncomingNumberEvent selfDmg = new IncomingNumberEvent();
            selfDmg.VictimId = 1;
            selfDmg.Kind = DamageBucketKind.SelfTaken;
            selfDmg.Amount = 5f;
            selfDmg.IsSelfTaken = true;
            selfDmg.TimeSeconds = 1.0f;
            Assert(c.Submit(selfDmg, 999, 0.25f, cfg, out imm) == NumberDecision.PassThroughImmediate,
                "Self-taken damage NEVER delayed or suppressed");

            // Self-heal passes through immediately
            IncomingNumberEvent selfHeal = new IncomingNumberEvent();
            selfHeal.VictimId = 1;
            selfHeal.Kind = DamageBucketKind.Heal;
            selfHeal.Amount = 25f;
            selfHeal.IsSelfHeal = true;
            selfHeal.TimeSeconds = 1.0f;
            Assert(c.Submit(selfHeal, 999, 0.25f, cfg, out imm) == NumberDecision.PassThroughImmediate,
                "Self-heal passes through immediately");

            // Crits pass through immediately by default
            IncomingNumberEvent crit = new IncomingNumberEvent();
            crit.VictimId = 202;
            crit.Kind = DamageBucketKind.CritDamage;
            crit.Amount = 850f;
            crit.IsCrit = true;
            crit.TimeSeconds = 1.0f;
            Assert(c.Submit(crit, 999, 1.0f, cfg, out imm) == NumberDecision.PassThroughImmediate,
                "Crit passes through immediately");
        }

        private static void TestDamageCoalescerSlotCap()
        {
            DreamSightConfig cfg = DreamSightConfig.CreateDefault();
            cfg.MaxActiveDamageNumbers = 20;
            DamageNumberCoalescer c = new DamageNumberCoalescer();
            CoalescedFlushEvent? imm;

            // Tiny non-crit non-boss micro-hit under saturated slots -> suppressed
            IncomingNumberEvent micro = new IncomingNumberEvent();
            micro.VictimId = 303;
            micro.Kind = DamageBucketKind.DotDamage;
            micro.Amount = 2f;
            micro.VictimMaxHealth = 2000f;
            micro.IsBossVictim = false;
            micro.TimeSeconds = 2.0f;
            Assert(c.Submit(micro, 25, 1.0f, cfg, out imm) == NumberDecision.SuppressedByCap,
                "Tiny micro-hit under saturated cap should suppress");

            // Same tiny hit on a BOSS victim -> preserved (buffered, never dropped!)
            micro.IsBossVictim = true;
            Assert(c.Submit(micro, 25, 1.0f, cfg, out imm) == NumberDecision.BufferedForCoalesce,
                "Boss hits must not be suppressed by micro-hit cap");
        }

        private static void TestCrisisClassifierOrderingAndHysteresis()
        {
            DreamSightConfig cfg = DreamSightConfig.CreateDefault();
            cfg.LowHpAlertThreshold = 0.30f;
            CrisisClassifier clf = new CrisisClassifier();
            List<CrisisAlertItem> alerts = new List<CrisisAlertItem>();

            HeroCrisisInput inp = new HeroCrisisInput();
            inp.IsAlive = true;
            inp.NormalizedHealth = 0.25f;
            inp.FireStacks = 7;
            inp.Osp = new OspSnapshot { State = OspState.BlockedByCurse, BlockingCurseName = "Fragility" };
            inp.StatusEffects = new List<StatusEffectSnapshot>
            {
                new StatusEffectSnapshot { TypeName = "Se_MirageSkin_Oblivion_Silenced", DisplayName = "Oblivion", RemainingSeconds = 4f },
                new StatusEffectSnapshot { TypeName = "Se_MirageSkin_Delusion_Delusional", DisplayName = "Delusional", RemainingSeconds = 9f, HasHealReduction = true }
            };

            bool lowHpAudio;
            clf.Evaluate(inp, cfg, alerts, out lowHpAudio);
            Assert(lowHpAudio, "First entry below 30% HP triggers Low-HP audio");
            Assert(alerts.Count >= 4, "Should surface P0 + P2 alerts");
            Assert(alerts[0].Severity == CrisisSeverity.P0Lethal, "P0 alerts sorted first");

            // Staying at 25% HP MUST NOT re-trigger audio
            clf.Evaluate(inp, cfg, alerts, out lowHpAudio);
            Assert(!lowHpAudio, "Sustained low HP must not spam audio");

            // Healing slightly to 35% (within hysteresis 0.30 + 0.12 = 0.42) then dipping back MUST NOT re-trigger
            inp.NormalizedHealth = 0.35f;
            clf.Evaluate(inp, cfg, alerts, out lowHpAudio);
            inp.NormalizedHealth = 0.28f;
            clf.Evaluate(inp, cfg, alerts, out lowHpAudio);
            Assert(!lowHpAudio, "Hysteresis prevents re-trigger before healing above threshold+12%");

            // Healing to 50% re-arms -> next dip below 30% triggers cleanly
            inp.NormalizedHealth = 0.50f;
            clf.Evaluate(inp, cfg, alerts, out lowHpAudio);
            inp.NormalizedHealth = 0.25f;
            clf.Evaluate(inp, cfg, alerts, out lowHpAudio);
            Assert(lowHpAudio, "Healing above 42% re-arms Low-HP alert");
        }

        private static void TestCrisisClassifierCursesAndMirage()
        {
            DreamSightConfig cfg = DreamSightConfig.CreateDefault();
            cfg.MaxCrisisPills = 3;
            CrisisClassifier clf = new CrisisClassifier();
            List<CrisisAlertItem> alerts = new List<CrisisAlertItem>();

            HeroCrisisInput inp = new HeroCrisisInput();
            inp.IsAlive = true;
            inp.NormalizedHealth = 0.90f;
            inp.Osp = new OspSnapshot { State = OspState.Armed };
            inp.StatusEffects = new List<StatusEffectSnapshot>
            {
                new StatusEffectSnapshot { TypeName = "Se_Curse_DarkUrge", DisplayName = "Dark Urge", IsCurse = true, CurseProgress = 3, CurseRequired = 10 },
                new StatusEffectSnapshot { TypeName = "Se_Curse_DreamAfflictionInductive", DisplayName = "Inductive", IsCurse = true },
                new StatusEffectSnapshot { TypeName = "Se_GenericStun", HasStun = true, RemainingSeconds = 1.5f, IsCleansable = true }
            };
            inp.NearbyMirageElites = new List<MirageEliteSnapshot>
            {
                new MirageEliteSnapshot { MirageTypeName = "Se_MirageSkin_Oppression", EntityName = "EliteA", DistanceMeters = 12f },
                new MirageEliteSnapshot { MirageTypeName = "Se_MirageSkin_Delusion", EntityName = "EliteB", DistanceMeters = 18f }
            };

            bool lowHp;
            clf.Evaluate(inp, cfg, alerts, out lowHp);
            Assert(alerts.Count == 3, "Must obey MaxCrisisPills = 3");
            Assert(alerts[0].Kind == CrisisAlertKind.DarkUrgeFriendlyFire, "Dark Urge prioritized");

            // With higher cap, Mirage elite chooses Delusion (higher threat rank) over Oppression
            cfg.MaxCrisisPills = 6;
            clf.Evaluate(inp, cfg, alerts, out lowHp);
            bool foundDelusionMirage = false;
            for (int i = 0; i < alerts.Count; i++)
            {
                if (alerts[i].Kind == CrisisAlertKind.NearbyMirageElite && alerts[i].TagKey == "MIRAGE_DELUSION")
                {
                    foundDelusionMirage = true;
                }
            }
            Assert(foundDelusionMirage, "Highest-threat Mirage elite (Delusion) selected");
        }

        private static void TestOspHostAuthoritative()
        {
            OspStateTracker tr = new OspStateTracker();
            OspSampleInput s = new OspSampleInput();
            s.IsAlive = true;
            s.HasAuthoritativeServerState = true;
            s.ActiveHpRatio = 0.80f;
            s.ProtectionDuration = 0.70f;
            s.ServerCanBeProtected = true;
            s.NormalizedHealth = 0.90f;
            s.GameTime = 10f;

            OspSnapshot snap = tr.Update(s);
            Assert(snap.State == OspState.Armed, "Host >=80% canBeProtected -> Armed");

            s.NormalizedHealth = 0.65f;
            snap = tr.Update(s);
            Assert(snap.State == OspState.BelowThreshold, "Host <80% -> BelowThreshold");
            AssertNear(snap.HpDeficitToArmRatio, 0.15f, 0.001f, "Deficit 15%");

            s.ServerProtectionExpirationTime = 10.65f;
            snap = tr.Update(s);
            Assert(snap.State == OspState.ActiveGrace && snap.JustTriggeredGrace, "Host active grace edge trigger");
            AssertNear(snap.GraceRemainingSeconds, 0.65f, 0.001f, "Exact remaining grace");

            s.GameTime = 11.0f;
            s.ServerCanBeProtected = false;
            snap = tr.Update(s);
            Assert(snap.State == OspState.SpentThisRoom, "Host spent after grace");

            s.ServerDisableProtectionCounter = 1;
            snap = tr.Update(s);
            Assert(snap.State == OspState.BlockedByCurse && snap.JustBecameBlocked, "Host disable counter -> BlockedByCurse");
        }

        private static void TestOspClientDeterministic()
        {
            OspStateTracker tr = new OspStateTracker();
            tr.ResetForNewRoom(false);

            OspSampleInput s = new OspSampleInput();
            s.IsAlive = true;
            s.HasAuthoritativeServerState = false;
            s.ActiveHpRatio = 0.80f;
            s.ProtectionDuration = 0.70f;
            s.UnscaledTime = 1.0f;
            s.NormalizedHealth = 0.92f;
            OspSnapshot snap = tr.Update(s);
            Assert(snap.State == OspState.Armed, "Client starts Armed at 92% HP");

            // Massive burst slams HP from 92% onto 15% floor within 0.05s -> detects OSP trigger!
            s.UnscaledTime = 1.05f;
            s.NormalizedHealth = 0.15f;
            snap = tr.Update(s);
            Assert(snap.State == OspState.ActiveGrace && snap.JustTriggeredGrace, "Client detects OSP grace trigger at 15% floor");

            // After 0.70s grace expires -> SpentThisRoom even if player heals back to 100%!
            s.UnscaledTime = 2.0f;
            s.NormalizedHealth = 1.00f;
            snap = tr.Update(s);
            Assert(snap.State == OspState.SpentThisRoom, "Client remains SpentThisRoom until Rift");

            // Rift / Room transition recharges OSP!
            tr.ResetForNewRoom(false);
            s.UnscaledTime = 3.0f;
            s.NormalizedHealth = 0.85f;
            snap = tr.Update(s);
            Assert(snap.State == OspState.Armed, "Rift reset re-arms client OSP");
        }

        private static void TestOspClientBlockAndMidJoin()
        {
            OspStateTracker tr = new OspStateTracker();
            tr.ResetForNewRoom(true); // Mid-room client join honesty!

            OspSampleInput s = new OspSampleInput();
            s.IsAlive = true;
            s.UnscaledTime = 5.0f;
            s.NormalizedHealth = 0.90f;
            OspSnapshot snap = tr.Update(s);
            Assert(snap.State == OspState.UnknownUntilRift, "Mid-room client join stays honest until Rift");

            // Fragility curse immediately overrides to BlockedByCurse
            s.UnscaledTime = 5.1f;
            s.HasBlockingCurse = true;
            s.BlockingCurseName = "Fragility";
            snap = tr.Update(s);
            Assert(snap.State == OspState.BlockedByCurse && snap.JustBecameBlocked, "Blocking curse overrides immediately");
        }

        private static void TestOspLifelineOblivion()
        {
            OspStateTracker tr = new OspStateTracker();
            OspSampleInput s = new OspSampleInput();
            s.IsAlive = true;
            s.NormalizedHealth = 0.85f;
            s.HasDeathInterruptLifeline = true;
            s.IsOblivionSilenced = true;

            OspSnapshot snap = tr.Update(s);
            Assert(snap.HasDeathInterruptLifeline && snap.LifelineSuppressedByOblivion,
                "Oblivion must flag DeathInterrupt lifeline as suppressed");
        }

        private static void TestOffscreenPointerMath()
        {
            Assert(OffscreenPointerMath.IsBossImmunityPillarType("Mon_LavaLand_InfernusPillar"), "Infernus pillar recognized");
            Assert(OffscreenPointerMath.IsBossImmunityPillarType("Mon_Despair_AzurakRoarPillar"), "Azurak pillar recognized");
            Assert(OffscreenPointerMath.IsBossImmunityPillarType("Mon_Sky_StarSeed"), "Nyx StarSeed recognized");

            // On-screen target returns false (no clutter arrow)
            ThreatPointerInput onscreen = new ThreatPointerInput { ViewportX = 0.5f, ViewportY = 0.5f, ViewportZ = 10f };
            OffscreenPointerResult res;
            Assert(!OffscreenPointerMath.TryProjectToEdge(onscreen, 1920f, 1080f, 50f, out res), "Onscreen entity skipped");

            // Off-screen right target clamps to right edge (~1870, 540) with angle ~0 deg
            ThreatPointerInput right = new ThreatPointerInput { ViewportX = 1.4f, ViewportY = 0.5f, ViewportZ = 10f, DistanceMeters = 20f };
            Assert(OffscreenPointerMath.TryProjectToEdge(right, 1920f, 1080f, 50f, out res), "Offscreen right projects");
            AssertNear(res.ScreenX, 1870f, 2f, "Clamped right X");
            AssertNear(res.ScreenY, 540f, 2f, "Clamped right Y");
            AssertNear(res.AngleDegrees, 0f, 1f, "Right angle 0 deg");

            // Behind-camera (z < 0) inverts cleanly!
            ThreatPointerInput behindRight = new ThreatPointerInput { ViewportX = 1.2f, ViewportY = 0.5f, ViewportZ = -5f };
            Assert(OffscreenPointerMath.TryProjectToEdge(behindRight, 1920f, 1080f, 50f, out res), "Behind-camera projects");
            AssertNear(res.ScreenX, 50f, 2f, "Behind-camera right viewport inverts to left edge");
        }

        private static void TestOffscreenPointerSorting()
        {
            List<ThreatPointerInput> inputs = new List<ThreatPointerInput>
            {
                new ThreatPointerInput { EntityId = 1, Kind = ThreatPointerKind.MirageElite, ViewportX = 1.3f, ViewportY = 0.5f, ViewportZ = 5f, DistanceMeters = 10f },
                new ThreatPointerInput { EntityId = 2, Kind = ThreatPointerKind.BossImmunityPillar, ViewportX = -0.3f, ViewportY = 0.5f, ViewportZ = 5f, DistanceMeters = 25f },
                new ThreatPointerInput { EntityId = 3, Kind = ThreatPointerKind.SanctificationTether, ViewportX = 0.5f, ViewportY = 1.3f, ViewportZ = 5f, DistanceMeters = 15f }
            };
            List<OffscreenPointerResult> output = new List<OffscreenPointerResult>();
            OffscreenPointerMath.SelectAndProject(inputs, 1920f, 1080f, 50f, 2, output);
            Assert(output.Count == 2, "Capped at maxPointers=2");
            Assert(output[0].Kind == ThreatPointerKind.BossImmunityPillar, "Boss Immunity Pillar always sorted #1");
            Assert(output[1].Kind == ThreatPointerKind.SanctificationTether, "Sanctification Tether sorted #2");
        }

        private static void TestAudioSynthPcmValidity()
        {
            CrisisAudioCue[] cues = new CrisisAudioCue[]
            {
                CrisisAudioCue.OspTriggered,
                CrisisAudioCue.OspBlocked,
                CrisisAudioCue.FatalCurse,
                CrisisAudioCue.HardCc,
                CrisisAudioCue.LowHp,
                CrisisAudioCue.PillarSpawn
            };

            for (int i = 0; i < cues.Length; i++)
            {
                float[] pcm = AudioSynthCore.Synthesize(cues[i]);
                Assert(pcm != null && pcm.Length >= 4000, "Cue " + cues[i] + " non-empty length");
                double sum = 0.0;
                float peak = 0f;
                for (int s = 0; s < pcm.Length; s++)
                {
                    float v = pcm[s];
                    Assert(!float.IsNaN(v) && !float.IsInfinity(v), "No NaN/Inf in " + cues[i]);
                    sum += v;
                    float av = Math.Abs(v);
                    if (av > peak) peak = av;
                }
                Assert(peak > 0.25f && peak <= AudioSynthCore.MaxSafePeak + 0.001f, "Cue " + cues[i] + " safe audible peak: " + peak);
                double mean = Math.Abs(sum / pcm.Length);
                Assert(mean < 0.01, "Cue " + cues[i] + " near-zero DC offset: " + mean);
            }
        }

        private static void TestAudioCooldownGate()
        {
            AudioCooldownGate gate = new AudioCooldownGate();
            Assert(gate.TryAcquire(CrisisAudioCue.OspTriggered, 10.0f, false), "First play allowed");
            Assert(!gate.TryAcquire(CrisisAudioCue.HardCc, 10.05f, false), "Global 180ms gap blocks immediate second cue");
            Assert(gate.TryAcquire(CrisisAudioCue.HardCc, 10.25f, false), "Different cue allowed after global gap");
            Assert(!gate.TryAcquire(CrisisAudioCue.OspTriggered, 11.0f, false), "Same cue blocked during 1.5s cooldown");
            Assert(gate.TryAcquire(CrisisAudioCue.OspTriggered, 11.6f, false), "Same cue allowed after 1.5s cooldown");
            Assert(gate.TryAcquire(CrisisAudioCue.OspTriggered, 11.61f, true), "Preview test bypasses cooldown");
        }
    }
}
