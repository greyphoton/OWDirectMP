using System;
using System.Collections.Generic;
using HarmonyLib;
using OWDirectMP.Shared;
using UnityEngine;

namespace OWDirectMP.Mod
{
    public static class DreamWorldAndEyeModule
    {
        private static bool _isPatched;
        private static Func<IReadOnlyCollection<RemotePlayerProxy>>? _remotePlayersProvider;
        private static Func<int>? _connectedPlayerCountProvider;

        private static readonly System.Reflection.MethodInfo? AlarmTotemCheckPoint =
            AccessTools.Method(typeof(AlarmTotem), "CheckPointInVisionCone", new[] { typeof(Vector3) });
        private static readonly System.Reflection.MethodInfo? AlarmTotemCheckOccluded =
            AccessTools.Method(typeof(AlarmTotem), "CheckLineOccluded", new[] { typeof(Vector3), typeof(Vector3) });
        private static readonly System.Reflection.MethodInfo? TombToggleLitMethod =
            AccessTools.Method(typeof(EyeTombController), "ToggleLitState", new[] { typeof(int) });

        public static EyeSequencePhase LocalEyePhase { get; private set; } = EyeSequencePhase.AboardVessel;
        public static readonly Dictionary<uint, EyeSequencePhase> PlayerEyePhases = new();
        public static readonly HashSet<string> GatheredInstruments = new(StringComparer.OrdinalIgnoreCase);

        // Fake sleeping bodies for remote players inside DreamWorld
        private static readonly Dictionary<uint, GameObject> SleepingBodies = new();

        public static event Action<EyePhasePacket>? OnLocalEyePhaseChanged;
        public static event Action<string>? OnStatusMessageRequested;

        public static void SetProviders(
            Func<IReadOnlyCollection<RemotePlayerProxy>> remotePlayersProvider,
            Func<int> connectedPlayerCountProvider)
        {
            _remotePlayersProvider = remotePlayersProvider;
            _connectedPlayerCountProvider = connectedPlayerCountProvider;
        }

        public static void Initialize(Harmony harmony)
        {
            if (_isPatched) return;

            try
            {
                // 1. GalaxyMapController Patches
                var galaxyInteract = AccessTools.Method(typeof(GalaxyMapController), "OnPressInteract");
                if (galaxyInteract != null)
                {
                    harmony.Patch(galaxyInteract, prefix: new HarmonyMethod(typeof(DreamWorldAndEyeModule), nameof(OnGalaxyMapInteractPrefix)));
                }

                // 2. OldGrowthForestController Illumination Check
                var forestCheckIllum = AccessTools.Method(typeof(OldGrowthForestController), "CheckIllumination", new[] { typeof(Vector3) });
                if (forestCheckIllum != null)
                {
                    harmony.Patch(forestCheckIllum, postfix: new HarmonyMethod(typeof(DreamWorldAndEyeModule), nameof(OnForestCheckIlluminationPostfix)));
                }

                var forestEyeState = AccessTools.Method(typeof(OldGrowthForestController), "OnEyeStateChanged");
                if (forestEyeState != null)
                {
                    harmony.Patch(forestEyeState, postfix: new HarmonyMethod(typeof(DreamWorldAndEyeModule), nameof(OnForestEyeStateChangedPostfix)));
                }

                // 3. QuantumInstrument Gather Patches
                var instrumentGather = AccessTools.Method(typeof(QuantumInstrument), "Gather");
                if (instrumentGather != null)
                {
                    harmony.Patch(instrumentGather, postfix: new HarmonyMethod(typeof(DreamWorldAndEyeModule), nameof(OnInstrumentGatherPostfix)));
                }

                // 4. MaskZoneController Gather Patches
                var maskFinishGather = AccessTools.Method(typeof(MaskZoneController), "OnFinishGather");
                if (maskFinishGather != null)
                {
                    harmony.Patch(maskFinishGather, postfix: new HarmonyMethod(typeof(DreamWorldAndEyeModule), nameof(OnMaskZoneFinishGatherPostfix)));
                }

                // 5. EyeTombController Patches
                var tombToggleLit = AccessTools.Method(typeof(EyeTombController), "ToggleLitState", new[] { typeof(int) });
                if (tombToggleLit != null)
                {
                    harmony.Patch(tombToggleLit, postfix: new HarmonyMethod(typeof(DreamWorldAndEyeModule), nameof(OnTombToggleLitPostfix)));
                }

                var tombEnterStage = AccessTools.Method(typeof(EyeTombController), "OnEnterStage", new[] { typeof(GameObject) });
                if (tombEnterStage != null)
                {
                    harmony.Patch(tombEnterStage, postfix: new HarmonyMethod(typeof(DreamWorldAndEyeModule), nameof(OnTombEnterStagePostfix)));
                }

                // 6. DLC AlarmTotem & AlarmBell Patches
                var alarmTotemVisible = AccessTools.Method(typeof(AlarmTotem), "CheckPlayerVisible");
                if (alarmTotemVisible != null)
                {
                    harmony.Patch(alarmTotemVisible, postfix: new HarmonyMethod(typeof(DreamWorldAndEyeModule), nameof(OnAlarmTotemCheckPlayerVisiblePostfix)));
                }

                var alarmBellEntry = AccessTools.Method(typeof(AlarmBell), "OnEntry", new[] { typeof(GameObject) });
                if (alarmBellEntry != null)
                {
                    harmony.Patch(alarmBellEntry, postfix: new HarmonyMethod(typeof(DreamWorldAndEyeModule), nameof(OnAlarmBellEntryPostfix)));
                }

                // 7. DLC VisionTorchItem Patches
                var visionProjComplete = AccessTools.Method(typeof(VisionTorchItem), "OnProjectionComplete");
                if (visionProjComplete != null)
                {
                    harmony.Patch(visionProjComplete, postfix: new HarmonyMethod(typeof(DreamWorldAndEyeModule), nameof(OnVisionTorchProjectionCompletePostfix)));
                }

                _isPatched = true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[OWDirectMP] DreamWorldAndEyeModule patch initialization: {ex.Message}");
            }
        }

        public static void ResetState()
        {
            LocalEyePhase = EyeSequencePhase.AboardVessel;
            PlayerEyePhases.Clear();
            GatheredInstruments.Clear();
            ClearSleepingBodies();
        }

        public static void SetLocalEyePhase(EyeSequencePhase phase, int subPhaseData = 0, string extraData = "")
        {
            LocalEyePhase = phase;
            OnLocalEyePhaseChanged?.Invoke(new EyePhasePacket
            {
                Phase = phase,
                SubPhaseData = subPhaseData,
                ExtraData = extraData
            });
        }

        public static void ApplyEyePhase(EyePhasePacket pkt)
        {
            if (pkt == null) return;

            PlayerEyePhases[pkt.PlayerId] = pkt.Phase;

            SharedWorldManager.RunSuppressed(() =>
            {
                try
                {
                    switch (pkt.Phase)
                    {
                        case EyeSequencePhase.Observatory:
                            if (pkt.SubPhaseData == 1) // ZoomOut trigger
                            {
                                var galaxyMap = UnityEngine.Object.FindObjectOfType<GalaxyMapController>();
                                if (galaxyMap != null)
                                {
                                    AccessTools.Method(typeof(GalaxyMapController), "WarpPlayerToZoomSequence")?.Invoke(galaxyMap, null);
                                    OnStatusMessageRequested?.Invoke(LocalizationService.Get("eye.galaxy_zoom"));
                                }
                            }
                            break;

                        case EyeSequencePhase.ForestIsDark:
                            var forest = UnityEngine.Object.FindObjectOfType<OldGrowthForestController>();
                            if (forest != null)
                            {
                                AccessTools.Method(typeof(OldGrowthForestController), "OnEyeStateChanged")?.Invoke(forest, new object[] { EyeState.ForestIsDark });
                            }
                            break;

                        case EyeSequencePhase.InstrumentHunt:
                            if (!string.IsNullOrEmpty(pkt.ExtraData) && GatheredInstruments.Add(pkt.ExtraData))
                            {
                                foreach (var inst in UnityEngine.Object.FindObjectsOfType<QuantumInstrument>())
                                {
                                    if (inst != null && string.Equals(inst.gameObject.name, pkt.ExtraData, StringComparison.OrdinalIgnoreCase))
                                    {
                                        AccessTools.Method(typeof(QuantumInstrument), "Gather")?.Invoke(inst, null);
                                        OnStatusMessageRequested?.Invoke(LocalizationService.Get("eye.instrument_gathered", pkt.ExtraData));
                                        break;
                                    }
                                }
                            }
                            break;

                        case EyeSequencePhase.JamSession:
                            OnStatusMessageRequested?.Invoke(LocalizationService.Get("eye.jam_session"));
                            break;
                    }

                    // Handle Tomb / Prisoner extra data
                    if (!string.IsNullOrEmpty(pkt.ExtraData) && pkt.ExtraData.StartsWith("TombLit:", StringComparison.Ordinal))
                    {
                        if (int.TryParse(pkt.ExtraData.Substring("TombLit:".Length), out int dir))
                        {
                            var tomb = UnityEngine.Object.FindObjectOfType<EyeTombController>();
                            if (tomb != null)
                            {
                                TombToggleLitMethod?.Invoke(tomb, new object[] { dir });
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[OWDirectMP] Error applying EyePhase: {ex.Message}");
                }
            });
        }

        public static void UpdateDreamWorldSleepingBodies()
        {
            if (_remotePlayersProvider == null) return;

            var remotePlayers = _remotePlayersProvider();
            var activeIds = new HashSet<uint>();

            foreach (var proxy in remotePlayers)
            {
                if (proxy == null) continue;
                activeIds.Add(proxy.PlayerId);

                if (proxy.IsInDreamWorld)
                {
                    if (!SleepingBodies.ContainsKey(proxy.PlayerId))
                    {
                        SpawnSleepingBody(proxy);
                    }
                }
                else
                {
                    if (SleepingBodies.TryGetValue(proxy.PlayerId, out var bodyGo))
                    {
                        UnityEngine.Object.Destroy(bodyGo);
                        SleepingBodies.Remove(proxy.PlayerId);
                    }
                }
            }

            // Remove bodies for disconnected players
            var toRemove = new List<uint>();
            foreach (var id in SleepingBodies.Keys)
            {
                if (!activeIds.Contains(id))
                    toRemove.Add(id);
            }
            foreach (var id in toRemove)
            {
                if (SleepingBodies.TryGetValue(id, out var go))
                    UnityEngine.Object.Destroy(go);
                SleepingBodies.Remove(id);
            }
        }

        private static void SpawnSleepingBody(RemotePlayerProxy proxy)
        {
            try
            {
                // Find a campfire or location on the Stranger
                var campfire = UnityEngine.Object.FindObjectOfType<Campfire>();
                Vector3 spawnPos = campfire != null ? campfire.transform.position + new Vector3(1.2f, 0.1f, 1.2f) : proxy.PlayerTransform.position;
                Quaternion spawnRot = Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 90f); // Lying down

                var bodyGo = new GameObject($"DreamWorldSleepingBody_{proxy.PlayerId}");
                bodyGo.transform.position = spawnPos;
                bodyGo.transform.rotation = spawnRot;

                if (campfire != null)
                {
                    bodyGo.transform.SetParent(campfire.transform.parent, true);
                }

                // Add a visual capsule proxy for the sleeping body
                var visual = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                visual.transform.SetParent(bodyGo.transform, false);
                visual.transform.localScale = new Vector3(0.6f, 0.9f, 0.6f);

                var collider = visual.GetComponent<Collider>();
                if (collider != null) collider.enabled = false;

                var renderer = visual.GetComponent<Renderer>();
                if (renderer != null)
                {
                    renderer.material.color = new Color(0.3f, 0.45f, 0.55f, 0.9f);
                }

                SleepingBodies[proxy.PlayerId] = bodyGo;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[OWDirectMP] Failed to spawn sleeping body for player {proxy.PlayerId}: {ex.Message}");
            }
        }

        private static void ClearSleepingBodies()
        {
            foreach (var go in SleepingBodies.Values)
            {
                if (go != null)
                    UnityEngine.Object.Destroy(go);
            }
            SleepingBodies.Clear();
        }

        // ── Harmony Hook Handlers ──────────────────────────────────────────

        private static bool OnGalaxyMapInteractPrefix(GalaxyMapController __instance)
        {
            if (SharedWorldManager.SuppressNetworkSend) return true;

            int totalPlayers = _connectedPlayerCountProvider != null ? _connectedPlayerCountProvider() : 1;
            if (totalPlayers <= 1)
            {
                // Solo player, proceed
                SetLocalEyePhase(EyeSequencePhase.Observatory, subPhaseData: 1);
                return true;
            }

            // Check if all other players are at least in Observatory phase
            bool allInObservatory = true;
            if (_remotePlayersProvider != null)
            {
                foreach (var proxy in _remotePlayersProvider())
                {
                    if (proxy == null) continue;
                    if (!PlayerEyePhases.TryGetValue(proxy.PlayerId, out var phase) || phase < EyeSequencePhase.Observatory)
                    {
                        allInObservatory = false;
                        break;
                    }
                }
            }

            if (!allInObservatory)
            {
                string msg = LocalizationService.Get("toast.waiting_observatory");
                OnStatusMessageRequested?.Invoke(msg);
                return false; // Gate: block zoom out until everyone arrives
            }

            SetLocalEyePhase(EyeSequencePhase.Observatory, subPhaseData: 1);
            return true;
        }

        private static void OnForestCheckIlluminationPostfix(OldGrowthForestController __instance, Vector3 worldPosition, ref bool __result)
        {
            if (__result) return; // Already illuminated locally

            if (_remotePlayersProvider == null) return;

            // Check remote player flashlights and probes
            foreach (var proxy in _remotePlayersProvider())
            {
                if (proxy == null) continue;

                if (proxy.FlashlightOn)
                {
                    Vector3 toTarget = worldPosition - proxy.FlashlightPosition;
                    float distSq = toTarget.sqrMagnitude;
                    if (distSq < 1600f) // 40 meters
                    {
                        float angle = Vector3.Angle(proxy.FlashlightForward, toTarget);
                        if (angle < 45f)
                        {
                            __result = true;
                            return;
                        }
                    }
                }
            }
        }

        private static void OnForestEyeStateChangedPostfix(OldGrowthForestController __instance, EyeState state)
        {
            if (SharedWorldManager.SuppressNetworkSend) return;

            if (state == EyeState.ForestIsDark)
            {
                SetLocalEyePhase(EyeSequencePhase.ForestIsDark);
            }
        }

        private static void OnInstrumentGatherPostfix(QuantumInstrument __instance)
        {
            if (SharedWorldManager.SuppressNetworkSend || __instance == null) return;

            string instName = __instance.gameObject.name;
            if (GatheredInstruments.Add(instName))
            {
                SetLocalEyePhase(EyeSequencePhase.InstrumentHunt, subPhaseData: GatheredInstruments.Count, extraData: instName);
            }
        }

        private static void OnMaskZoneFinishGatherPostfix(MaskZoneController __instance)
        {
            if (SharedWorldManager.SuppressNetworkSend) return;

            SetLocalEyePhase(EyeSequencePhase.JamSession, subPhaseData: 1, extraData: "MaskGathered");
        }

        private static void OnTombToggleLitPostfix(EyeTombController __instance, int direction)
        {
            if (SharedWorldManager.SuppressNetworkSend) return;

            SetLocalEyePhase(EyeSequencePhase.JamSession, subPhaseData: direction, extraData: $"TombLit:{direction}");
        }

        private static void OnTombEnterStagePostfix(EyeTombController __instance, GameObject hitObj)
        {
            if (SharedWorldManager.SuppressNetworkSend) return;

            SetLocalEyePhase(EyeSequencePhase.JamSession, subPhaseData: 2, extraData: "TombStage");
        }

        private static void OnAlarmTotemCheckPlayerVisiblePostfix(AlarmTotem __instance, ref bool __result)
        {
            if (__result) return;

            if (_remotePlayersProvider == null || __instance == null) return;

            foreach (var proxy in _remotePlayersProvider())
            {
                if (proxy == null || !proxy.IsInDreamWorld) continue;

                if (proxy.LanternLit || proxy.LanternFocused)
                {
                    Vector3 remoteHead = proxy.PlayerTransform.position + new Vector3(0f, 1.2f, 0f);
                    bool inCone = AlarmTotemCheckPoint != null && (bool)AlarmTotemCheckPoint.Invoke(__instance, new object[] { remoteHead });
                    bool occluded = AlarmTotemCheckOccluded != null && (bool)AlarmTotemCheckOccluded.Invoke(__instance, new object[] { __instance.transform.position, remoteHead });
                    if (inCone && !occluded)
                    {
                        __result = true;
                        OnStatusMessageRequested?.Invoke(LocalizationService.Get("dlc.alarm_triggered"));
                        return;
                    }
                }
            }
        }

        private static void OnAlarmBellEntryPostfix(AlarmBell __instance, GameObject hitObj)
        {
            if (SharedWorldManager.SuppressNetworkSend) return;

            OnStatusMessageRequested?.Invoke(LocalizationService.Get("dlc.alarm_triggered"));
        }

        private static void OnVisionTorchProjectionCompletePostfix(VisionTorchItem __instance)
        {
            if (SharedWorldManager.SuppressNetworkSend) return;

            OnStatusMessageRequested?.Invoke(LocalizationService.Get("dlc.vision_shared"));
        }
    }
}
