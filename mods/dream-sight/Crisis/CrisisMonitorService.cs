using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Mirror;
using UnityEngine;
using ShapeOfDreamsDreamSight.Core;
using ShapeOfDreamsDreamSight.Vfx;

namespace ShapeOfDreamsDreamSight.Crisis
{
    /// <summary>
    /// Live pure-client combat survival monitor:
    /// - Subscribes to Entity.ClientEntityEvent_OnStatusEffectAdded / Removed + 10Hz reconciliation.
    /// - Reads Se_HeroOneShotProtection directly on Host/Solo and runs deterministic OspStateTracker on Clients.
    /// - Scans live room entities at 10Hz for Boss Immunity Pillars, Sanctification tether casters, and Mirage elites.
    /// - Drives CrisisHudOverlay, OffscreenThreatOverlay, CombatCursorOverlay status ring, and AudioCoachService.
    /// </summary>
    internal sealed class CrisisMonitorService : IDisposable
    {
        private const float ScanIntervalSeconds = 0.10f;

        private static readonly FieldInfo OspCanBeProtectedField = AccessTools.Field(typeof(Se_HeroOneShotProtection), "_canBeProtected");
        private static readonly FieldInfo OspExpirationField = AccessTools.Field(typeof(Se_HeroOneShotProtection), "_protectionExpirationTime");
        private static readonly FieldInfo OspDisableCounterField = AccessTools.Field(typeof(Se_HeroOneShotProtection), "_disableProtectionCounter");

        private readonly Func<DreamSightConfig> _configProvider;
        private readonly AudioCoachService _audio;
        private readonly CrisisClassifier _classifier = new CrisisClassifier();
        private readonly OspStateTracker _ospTracker = new OspStateTracker();

        private readonly List<StatusEffectSnapshot> _seScratch = new List<StatusEffectSnapshot>();
        private readonly List<MirageEliteSnapshot> _mirageScratch = new List<MirageEliteSnapshot>();
        private readonly List<ThreatPointerInput> _pointerInputScratch = new List<ThreatPointerInput>();
        private readonly List<CrisisAlertItem> _activeAlerts = new List<CrisisAlertItem>();
        private readonly List<OffscreenPointerResult> _activePointers = new List<OffscreenPointerResult>();
        private readonly HashSet<int> _knownPillarEntityIds = new HashSet<int>();
        private readonly HashSet<string> _seenAlertIds = new HashSet<string>(StringComparer.Ordinal);

        private Entity _trackedHero;
        private ZoneManager _subscribedZoneManager;
        private CameraManager _subscribedCameraManager;
        private float _nextScanTime;
        private bool _forceScan;
        private bool _wasAlive = true;
        private bool _hasEnteredAtLeastOneRoom;
        private OspSnapshot _latestOsp;
        private bool _disposed;

        private readonly Action<EventInfoStatusEffect> _onStatusAdded;
        private readonly Action<EventInfoStatusEffect> _onStatusRemoved;
        private readonly Action<EventInfoLoadRoom> _onRoomLoaded;
        private readonly Action<Entity, Entity> _onFocusedEntityChanged;

        public IList<CrisisAlertItem> ActiveAlerts { get { return _activeAlerts; } }
        public IList<OffscreenPointerResult> ActivePointers { get { return _activePointers; } }
        public OspSnapshot LatestOsp { get { return _latestOsp; } }
        public bool HasTrackedHero { get { return _trackedHero != null && _trackedHero.isAlive; } }
        public bool IsLowHpActive { get { return _classifier.IsLowHpAlertActive; } }
        public bool IsDelusionalActive { get; private set; }
        public bool IsHardCcOrOblivionActive { get; private set; }
        public bool IsInCombat { get; private set; }

        public CrisisMonitorService(Func<DreamSightConfig> configProvider, AudioCoachService audio)
        {
            _configProvider = configProvider;
            _audio = audio;

            _onStatusAdded = HandleStatusAdded;
            _onStatusRemoved = HandleStatusRemoved;
            _onRoomLoaded = HandleRoomLoaded;
            _onFocusedEntityChanged = HandleFocusedEntityChanged;
        }

        public void Initialize()
        {
            _ospTracker.ResetForNewRoom(false);
            EnsureManagerSubscriptions();
            RebindHero(VfxContextHelper.ResolveViewerEntity());
        }

        public void Update()
        {
            if (_disposed) return;

            EnsureManagerSubscriptions();

            Entity viewerEnt = VfxContextHelper.ResolveViewerEntity();
            if (!ReferenceEquals(viewerEnt, _trackedHero))
            {
                RebindHero(viewerEnt);
            }

            if (_trackedHero == null)
            {
                _activeAlerts.Clear();
                _activePointers.Clear();
                IsDelusionalActive = false;
                IsHardCcOrOblivionActive = false;
                IsInCombat = false;
                return;
            }

            bool aliveNow = _trackedHero.isAlive;
            if (aliveNow && !_wasAlive)
            {
                _ospTracker.NotifyHeroRevived();
                _classifier.Reset();
            }
            _wasAlive = aliveNow;

            // Update offscreen pointers smoothly every frame if any threats exist, while full entity scans run at 10Hz
            if (_forceScan || Time.unscaledTime >= _nextScanTime)
            {
                _forceScan = false;
                _nextScanTime = Time.unscaledTime + ScanIntervalSeconds;
                EvaluateFullSnapshot();
            }
            else
            {
                // Still update fast OSP sample every frame so 0.70s grace trigger is never missed between 10Hz ticks!
                UpdateOspOnly();
            }
        }

        public void NotifyRoomLoadedExternal()
        {
            HandleRoomLoaded(default(EventInfoLoadRoom));
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            UnbindHero();
            if (_subscribedZoneManager != null)
            {
                try
                {
                    if (_subscribedZoneManager.ClientEvent_OnRoomLoaded != null)
                    {
                        _subscribedZoneManager.ClientEvent_OnRoomLoaded.Remove(_onRoomLoaded);
                    }
                }
                catch { }
                _subscribedZoneManager = null;
            }
            if (_subscribedCameraManager != null)
            {
                try { _subscribedCameraManager.onFocusedEntityChanged -= _onFocusedEntityChanged; }
                catch { }
                _subscribedCameraManager = null;
            }

            _activeAlerts.Clear();
            _activePointers.Clear();
            _knownPillarEntityIds.Clear();
            _seenAlertIds.Clear();
        }

        private void EnsureManagerSubscriptions()
        {
            ZoneManager zm = NetworkedManagerBase<ZoneManager>.softInstance;
            if (!ReferenceEquals(zm, _subscribedZoneManager))
            {
                if (_subscribedZoneManager != null && _subscribedZoneManager.ClientEvent_OnRoomLoaded != null)
                {
                    try { _subscribedZoneManager.ClientEvent_OnRoomLoaded.Remove(_onRoomLoaded); }
                    catch { }
                }
                _subscribedZoneManager = zm;
                if (_subscribedZoneManager != null)
                {
                    if (_subscribedZoneManager.ClientEvent_OnRoomLoaded == null)
                    {
                        _subscribedZoneManager.ClientEvent_OnRoomLoaded = new SafeAction<EventInfoLoadRoom>();
                    }
                    _subscribedZoneManager.ClientEvent_OnRoomLoaded.Add(_onRoomLoaded);
                }
            }

            CameraManager cm = ManagerBase<CameraManager>.softInstance;
            if (!ReferenceEquals(cm, _subscribedCameraManager))
            {
                if (_subscribedCameraManager != null)
                {
                    try { _subscribedCameraManager.onFocusedEntityChanged -= _onFocusedEntityChanged; }
                    catch { }
                }
                _subscribedCameraManager = cm;
                if (_subscribedCameraManager != null)
                {
                    _subscribedCameraManager.onFocusedEntityChanged += _onFocusedEntityChanged;
                }
            }
        }

        private void RebindHero(Entity nextHero)
        {
            UnbindHero();
            _trackedHero = nextHero;
            _wasAlive = nextHero != null && nextHero.isAlive;
            _seenAlertIds.Clear();
            _classifier.Reset();

            if (_trackedHero != null)
            {
                try
                {
                    if (_trackedHero.ClientEntityEvent_OnStatusEffectAdded != null)
                    {
                        _trackedHero.ClientEntityEvent_OnStatusEffectAdded.Add(_onStatusAdded);
                    }
                    if (_trackedHero.ClientEntityEvent_OnStatusEffectRemoved != null)
                    {
                        _trackedHero.ClientEntityEvent_OnStatusEffectRemoved.Add(_onStatusRemoved);
                    }
                }
                catch
                {
                }

                // If joining mid-room as a non-host client before our first room load event, stay honest about OSP charge
                bool joinedMidRoomClient = !NetworkServer.active && !_hasEnteredAtLeastOneRoom &&
                                           _trackedHero.normalizedHealth < 0.79f;
                _ospTracker.ResetForNewRoom(joinedMidRoomClient);
                _forceScan = true;
            }
        }

        private void UnbindHero()
        {
            if (_trackedHero == null) return;
            try
            {
                if (_trackedHero.ClientEntityEvent_OnStatusEffectAdded != null)
                {
                    _trackedHero.ClientEntityEvent_OnStatusEffectAdded.Remove(_onStatusAdded);
                }
                if (_trackedHero.ClientEntityEvent_OnStatusEffectRemoved != null)
                {
                    _trackedHero.ClientEntityEvent_OnStatusEffectRemoved.Remove(_onStatusRemoved);
                }
            }
            catch
            {
            }
            _trackedHero = null;
        }

        private void HandleStatusAdded(EventInfoStatusEffect info)
        {
            _forceScan = true;
            if (info.effect == null || _audio == null) return;
            string t = info.effect.GetType().Name;

            if (CrisisClassifier.IsDelusionalEffect(t) || CrisisClassifier.IsHighPriorityCurse(t))
            {
                _audio.PlayCue(CrisisAudioCue.FatalCurse, false);
            }
            else if (CrisisClassifier.IsOblivionOrSkillLockEffect(t))
            {
                _audio.PlayCue(CrisisAudioCue.HardCc, false);
            }
        }

        private void HandleStatusRemoved(EventInfoStatusEffect info)
        {
            _forceScan = true;
        }

        private void HandleRoomLoaded(EventInfoLoadRoom info)
        {
            _hasEnteredAtLeastOneRoom = true;
            _knownPillarEntityIds.Clear();
            _ospTracker.ResetForNewRoom(false);
            _forceScan = true;
        }

        private void HandleFocusedEntityChanged(Entity oldEnt, Entity newEnt)
        {
            RebindHero(VfxContextHelper.ResolveViewerEntity());
        }

        private void UpdateOspOnly()
        {
            if (_trackedHero == null || _trackedHero.Status == null) return;
            OspSampleInput ospIn = BuildOspSample(_trackedHero);
            _latestOsp = _ospTracker.Update(ospIn);
            EmitOspAudio(_latestOsp);
        }

        private void EvaluateFullSnapshot()
        {
            DreamSightConfig cfg = _configProvider != null ? _configProvider() : null;
            if (cfg == null || _trackedHero == null || _trackedHero.Status == null)
            {
                _activeAlerts.Clear();
                _activePointers.Clear();
                return;
            }

            EntityStatus st = _trackedHero.Status;

            // 1. Update OSP snapshot
            OspSampleInput ospIn = BuildOspSample(_trackedHero);
            _latestOsp = _ospTracker.Update(ospIn);
            EmitOspAudio(_latestOsp);

            // 2. Collect status effects snapshot
            _seScratch.Clear();
            if (st.statusEffects != null)
            {
                for (int i = 0; i < st.statusEffects.Count; i++)
                {
                    StatusEffect se = st.statusEffects[i];
                    if (se == null) continue;
                    _seScratch.Add(BuildStatusSnapshot(se));
                }
            }

            // 3. Scan room entities for Mirage Skin elites, Boss Immunity Pillars, and combat state
            ScanRoomThreats(cfg);

            // 4. Classify Crisis Alerts
            HeroCrisisInput crisisIn = new HeroCrisisInput();
            crisisIn.NormalizedHealth = st.normalizedHealth;
            crisisIn.IsAlive = _trackedHero.isAlive;
            crisisIn.FireStacks = st.fireStack;
            crisisIn.DarkStacks = st.darkStack;
            crisisIn.LightStacks = st.lightStack;
            crisisIn.HasCold = st.hasCold;
            crisisIn.HasStun = st.hasStun;
            crisisIn.HasRoot = st.hasRoot;
            crisisIn.HasSilence = st.hasSilence;
            crisisIn.HasBlind = st.hasBlind;
            crisisIn.HasArmorReduction = st.hasArmorReduction;
            crisisIn.Osp = _latestOsp;
            crisisIn.StatusEffects = _seScratch;
            crisisIn.NearbyMirageElites = _mirageScratch;

            bool newlyLowHp;
            _classifier.Evaluate(crisisIn, cfg, _activeAlerts, out newlyLowHp);

            // Update cursor status flags & edge-triggered audio cues
            bool delActive = false;
            bool ccActive = false;
            for (int i = 0; i < _activeAlerts.Count; i++)
            {
                CrisisAlertItem a = _activeAlerts[i];
                if (a.Kind == CrisisAlertKind.DelusionalHealCut) delActive = true;
                if (a.Kind == CrisisAlertKind.OblivionSkillLock || a.Kind == CrisisAlertKind.HardCrowdControl) ccActive = true;

                if (_seenAlertIds.Add(a.Id) && _audio != null)
                {
                    if (a.Kind == CrisisAlertKind.HardCrowdControl)
                    {
                        _audio.PlayCue(CrisisAudioCue.HardCc, false);
                    }
                    else if (a.Kind == CrisisAlertKind.DelusionalHealCut || a.Kind == CrisisAlertKind.DarkUrgeFriendlyFire)
                    {
                        _audio.PlayCue(CrisisAudioCue.FatalCurse, false);
                    }
                }
            }

            // Prune cleared alert IDs so re-application plays audio cleanly
            PruneClearedSeenAlerts();

            IsDelusionalActive = delActive;
            IsHardCcOrOblivionActive = ccActive;

            if (newlyLowHp && _audio != null)
            {
                _audio.PlayCue(CrisisAudioCue.LowHp, false);
            }
        }

        private void EmitOspAudio(OspSnapshot snap)
        {
            if (_audio == null) return;
            if (snap.JustTriggeredGrace)
            {
                _audio.PlayCue(CrisisAudioCue.OspTriggered, false);
            }
            else if (snap.JustBecameBlocked)
            {
                _audio.PlayCue(CrisisAudioCue.OspBlocked, false);
            }
        }

        private void PruneClearedSeenAlerts()
        {
            if (_seenAlertIds.Count == 0) return;
            List<string> toRemove = null;
            foreach (string id in _seenAlertIds)
            {
                bool present = false;
                for (int i = 0; i < _activeAlerts.Count; i++)
                {
                    if (string.Equals(_activeAlerts[i].Id, id, StringComparison.Ordinal))
                    {
                        present = true;
                        break;
                    }
                }
                if (!present)
                {
                    if (toRemove == null) toRemove = new List<string>();
                    toRemove.Add(id);
                }
            }
            if (toRemove != null)
            {
                for (int i = 0; i < toRemove.Count; i++) _seenAlertIds.Remove(toRemove[i]);
            }
        }

        private OspSampleInput BuildOspSample(Entity hero)
        {
            OspSampleInput sample = new OspSampleInput();
            sample.UnscaledTime = Time.unscaledTime;
            sample.GameTime = Time.time;
            sample.NormalizedHealth = hero.Status.normalizedHealth;
            sample.IsAlive = hero.isAlive;
            sample.HasProtectedOrInvulnEffect = hero.Status.hasProtected || hero.Status.hasInvulnerable;
            sample.HasDeathInterruptLifeline = hero.Status.hasDeathInterrupt;

            Se_HeroOneShotProtection ospSe = null;
            if (hero.Status.statusEffects != null)
            {
                for (int i = 0; i < hero.Status.statusEffects.Count; i++)
                {
                    StatusEffect se = hero.Status.statusEffects[i];
                    if (se == null) continue;
                    string name = se.GetType().Name;

                    if (ospSe == null)
                    {
                        Se_HeroOneShotProtection cast = se as Se_HeroOneShotProtection;
                        if (cast != null) ospSe = cast;
                    }

                    if (CrisisClassifier.IsOspBlockingCurse(name))
                    {
                        sample.HasBlockingCurse = true;
                        sample.BlockingCurseName = SafeGetEffectName(se, name);
                    }
                    else if (CrisisClassifier.IsOblivionOrSkillLockEffect(name))
                    {
                        sample.IsOblivionSilenced = true;
                    }
                    else if (!sample.HasDeathInterruptLifeline && IsLifelineEffectName(name))
                    {
                        sample.HasDeathInterruptLifeline = true;
                    }
                }
            }

            if (ospSe != null)
            {
                sample.ActiveHpRatio = ospSe.activeHpRatio > 0.05f ? ospSe.activeHpRatio : 0.80f;
                sample.ProtectionDuration = ospSe.protectionDuration > 0.05f ? ospSe.protectionDuration : 0.70f;

                if (NetworkServer.active)
                {
                    try
                    {
                        bool canProt = OspCanBeProtectedField != null && (bool)OspCanBeProtectedField.GetValue(ospSe);
                        float expTime = OspExpirationField != null ? (float)OspExpirationField.GetValue(ospSe) : 0f;
                        int disCount = OspDisableCounterField != null ? (int)OspDisableCounterField.GetValue(ospSe) : 0;

                        sample.HasAuthoritativeServerState = true;
                        sample.ServerCanBeProtected = canProt;
                        sample.ServerProtectionExpirationTime = expTime;
                        sample.ServerDisableProtectionCounter = disCount;
                    }
                    catch
                    {
                        sample.HasAuthoritativeServerState = false;
                    }
                }
            }

            return sample;
        }

        private static bool IsLifelineEffectName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            return string.Equals(name, "Se_Gem_U_SoulPrison_DeathInterrupt", StringComparison.Ordinal) ||
                   string.Equals(name, "Se_FatalHitProtection_Interrupt", StringComparison.Ordinal) ||
                   string.Equals(name, "Se_Star_L_FatalHitProtection", StringComparison.Ordinal) ||
                   string.Equals(name, "Se_Star_Husk_L_FatalHitProtectionWithPenalty", StringComparison.Ordinal) ||
                   string.Equals(name, "Se_Star_Bismuth_L_SecondWindWithPenalty", StringComparison.Ordinal) ||
                   string.Equals(name, "Se_Star_Nachia_F_SB_SecondWind", StringComparison.Ordinal) ||
                   string.Equals(name, "Se_HeroDeathInterrupt", StringComparison.Ordinal);
        }

        private static StatusEffectSnapshot BuildStatusSnapshot(StatusEffect se)
        {
            StatusEffectSnapshot snap = new StatusEffectSnapshot();
            string typeName = se.GetType().Name;
            snap.TypeName = typeName;
            snap.DisplayName = SafeGetEffectName(se, typeName);
            snap.IsCleansable = se.isCleansable;

            if (se.remainingDuration.HasValue) snap.RemainingSeconds = Mathf.Max(0f, se.remainingDuration.Value);
            if (se.maxDuration.HasValue) snap.MaxDurationSeconds = Mathf.Max(0f, se.maxDuration.Value);

            StackedStatusEffect stacked = se as StackedStatusEffect;
            if (stacked != null) snap.Stacks = stacked.stack;

            CurseStatusEffect curse = se as CurseStatusEffect;
            if (curse != null)
            {
                snap.IsCurse = true;
                snap.CurseProgress = curse.currentProgress;
                snap.CurseRequired = curse.requiredAmount;
                try
                {
                    string cn = curse.GetName();
                    if (!string.IsNullOrEmpty(cn)) snap.DisplayName = cn;
                }
                catch { }
            }

            IReadOnlyList<BasicEffect> basics = se.basicEffects;
            if (basics != null)
            {
                for (int i = 0; i < basics.Count; i++)
                {
                    BasicEffect be = basics[i];
                    if (be == null || !be.isAlive) continue;
                    BasicEffectMask mask = be.mask;
                    if ((mask & BasicEffectMask.HealReduction) != 0) snap.HasHealReduction = true;
                    if ((mask & BasicEffectMask.Stun) != 0) snap.HasStun = true;
                    if ((mask & BasicEffectMask.Root) != 0) snap.HasRoot = true;
                    if ((mask & BasicEffectMask.Silence) != 0) snap.HasSilence = true;
                    if ((mask & BasicEffectMask.Blind) != 0) snap.HasBlind = true;
                    if ((mask & BasicEffectMask.ArmorReduction) != 0) snap.HasArmorReduction = true;
                }
            }

            return snap;
        }

        private void ScanRoomThreats(DreamSightConfig cfg)
        {
            _mirageScratch.Clear();
            _pointerInputScratch.Clear();
            _activePointers.Clear();

            ActorManager actorMgr = NetworkedManagerBase<ActorManager>.softInstance;
            if (actorMgr == null || actorMgr.allEntities == null || _trackedHero == null)
            {
                IsInCombat = false;
                return;
            }

            Camera cam = Camera.main;
            Vector3 heroPos = _trackedHero.position;
            bool inBossRoom = false;
            bool anyHostileAlive = false;

            foreach (Entity e in actorMgr.allEntities)
            {
                if (e == null || !e.isAlive) continue;
                if (e is BossMonster) inBossRoom = true;
                if (e is Monster) anyHostileAlive = true;
            }
            IsInCombat = anyHostileAlive;

            bool newPillarDetected = false;

            foreach (Entity e in actorMgr.allEntities)
            {
                if (e == null || !e.isAlive || ReferenceEquals(e, _trackedHero)) continue;
                Monster mon = e as Monster;
                if (mon == null) continue;

                string monType = mon.GetType().Name;
                float dist = Vector3.Distance(heroPos, mon.position);
                int entId = mon.GetInstanceID();

                bool isPillar = OffscreenPointerMath.IsBossImmunityPillarType(monType) ||
                                OffscreenPointerMath.IsFallbackBossMechanicSummon(monType, inBossRoom);

                if (isPillar)
                {
                    if (_knownPillarEntityIds.Add(entId))
                    {
                        newPillarDetected = true;
                    }
                    if (cfg.ShowOffscreenPillarPointers && cam != null)
                    {
                        Vector3 vp = cam.WorldToViewportPoint(mon.position + new Vector3(0f, 1.2f, 0f));
                        ThreatPointerInput pi = new ThreatPointerInput();
                        pi.EntityId = entId;
                        pi.Kind = ThreatPointerKind.BossImmunityPillar;
                        pi.Label = Loc.T("免疫柱", "PILLAR");
                        pi.ViewportX = vp.x;
                        pi.ViewportY = vp.y;
                        pi.ViewportZ = vp.z;
                        pi.DistanceMeters = dist;
                        _pointerInputScratch.Add(pi);
                    }
                    continue;
                }

                // Check Mirage Skin elites (Delusion, Oblivion, Sanctification, Oppression, Pulverization)
                if (mon.Status != null && mon.Status.hasMirageSkin && mon.Status.statusEffects != null)
                {
                    string mirageType = FindPriorityMirageType(mon.Status.statusEffects);
                    if (!string.IsNullOrEmpty(mirageType))
                    {
                        MirageEliteSnapshot ms = new MirageEliteSnapshot();
                        ms.MirageTypeName = mirageType;
                        ms.EntityName = SafeGetEntityName(mon);
                        ms.DistanceMeters = dist;
                        _mirageScratch.Add(ms);

                        bool isSanctify = mirageType.IndexOf("Sanctification", StringComparison.OrdinalIgnoreCase) >= 0;
                        bool wantPointer = (isSanctify && cfg.ShowOffscreenPillarPointers) ||
                                           (!isSanctify && cfg.ShowOffscreenMiragePointers && dist <= 35f);

                        if (wantPointer && cam != null)
                        {
                            Vector3 vp = cam.WorldToViewportPoint(mon.position + new Vector3(0f, 1.2f, 0f));
                            ThreatPointerInput pi = new ThreatPointerInput();
                            pi.EntityId = entId;
                            pi.Kind = isSanctify ? ThreatPointerKind.SanctificationTether : ThreatPointerKind.MirageElite;
                            pi.Label = isSanctify ? Loc.T("庇护源", "TETHER") : Loc.T("幻象精英", "MIRAGE");
                            pi.ViewportX = vp.x;
                            pi.ViewportY = vp.y;
                            pi.ViewportZ = vp.z;
                            pi.DistanceMeters = dist;
                            _pointerInputScratch.Add(pi);
                        }
                    }
                }
            }

            if (newPillarDetected && _audio != null)
            {
                _audio.PlayCue(CrisisAudioCue.PillarSpawn, false);
            }

            if (_pointerInputScratch.Count > 0)
            {
                OffscreenPointerMath.SelectAndProject(
                    _pointerInputScratch,
                    Screen.width,
                    Screen.height,
                    54f,
                    cfg.MaxOffscreenPointers,
                    _activePointers);
            }
        }

        private static string FindPriorityMirageType(List<StatusEffect> effects)
        {
            for (int i = 0; i < effects.Count; i++)
            {
                StatusEffect se = effects[i];
                if (se == null) continue;
                string n = se.GetType().Name;
                if (n.StartsWith("Se_MirageSkin_", StringComparison.Ordinal))
                {
                    if (n.IndexOf("Delusion", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("Oblivion", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("Sanctification", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("Oppression", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("Pulverization", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return n;
                    }
                }
            }
            return string.Empty;
        }

        private static string SafeGetEffectName(StatusEffect se, string fallback)
        {
            try
            {
                string custom = se.GetCustomTooltipName();
                if (!string.IsNullOrEmpty(custom)) return custom;
                string readable = se.GetActorReadableName();
                if (!string.IsNullOrEmpty(readable)) return readable;
            }
            catch
            {
            }
            return fallback;
        }

        private static string SafeGetEntityName(Entity e)
        {
            try
            {
                string readable = e.GetActorReadableName();
                if (!string.IsNullOrEmpty(readable)) return readable;
            }
            catch
            {
            }
            return e.GetType().Name;
        }
    }
}
