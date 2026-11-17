using System;
using System.Collections.Generic;
using HarmonyLib;
using OWDirectMP.Shared;
using UnityEngine;

namespace OWDirectMP.Mod
{
    public static class QuantumSyncModule
    {
        private static bool _isPatched;
        public static uint QuantumAuthorityPlayerId { get; set; }

        public static event Action<QuantumStatePacket>? OnLocalQuantumStateChanged;

        public static void Initialize(Harmony harmony)
        {
            if (_isPatched) return;
            try
            {
                // Hook QuantumObject.ChangeQuState
                var collapse = AccessTools.Method(typeof(QuantumObject), "Collapse");
                if (collapse != null)
                {
                    harmony.Patch(collapse, prefix: new HarmonyMethod(typeof(QuantumSyncModule), nameof(OnQuantumCollapsePrefix)));
                }

                var setLocIndex = AccessTools.Method(typeof(QuantumObject), "SetLocationIndex");
                if (setLocIndex != null)
                {
                    harmony.Patch(setLocIndex, postfix: new HarmonyMethod(typeof(QuantumSyncModule), nameof(OnQuantumSetLocationIndexPostfix)));
                }

                // Hook QuantumMoon
                var qmCollapse = AccessTools.Method(typeof(QuantumMoon), "Collapse");
                if (qmCollapse != null)
                {
                    harmony.Patch(qmCollapse, prefix: new HarmonyMethod(typeof(QuantumSyncModule), nameof(OnQuantumMoonCollapsePrefix)));
                }

                _isPatched = true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[OWDirectMP] QuantumSyncModule patch failed: {ex.Message}");
            }
        }

        public static bool HasAuthority(uint localPlayerId)
        {
            if (localPlayerId == 0) return false;
            if (QuantumAuthorityPlayerId != 0)
                return QuantumAuthorityPlayerId == localPlayerId;
            return false;
        }

        public static void ApplyQuantumState(QuantumStatePacket pkt)
        {
            if (pkt == null || string.IsNullOrEmpty(pkt.QuantumId)) return;

            SharedWorldManager.RunSuppressed(() =>
            {
                try
                {
                    foreach (var qo in Resources.FindObjectsOfTypeAll<QuantumObject>())
                    {
                        if (qo != null && SharedWorldManager.GetTransformPath(qo.transform) == pkt.QuantumId)
                        {
                            try
                            {
                                AccessTools.Method(typeof(QuantumObject), "SetLocationIndex")?.Invoke(qo, new object[] { pkt.CurrentLocationIndex });
                            }
                            catch { }
                            return;
                        }
                    }

                    foreach (var qm in Resources.FindObjectsOfTypeAll<QuantumMoon>())
                    {
                        if (qm != null && (SharedWorldManager.GetTransformPath(qm.transform) == pkt.QuantumId || pkt.QuantumId == "QuantumMoon"))
                        {
                            try
                            {
                                AccessTools.Method(typeof(QuantumMoon), "SetStateIndex")?.Invoke(qm, new object[] { pkt.CurrentLocationIndex });
                            }
                            catch { }
                            return;
                        }
                    }
                }
                catch { }
            });
        }

        private static bool OnQuantumCollapsePrefix(QuantumObject __instance)
        {
            if (SharedWorldManager.SuppressNetworkSend || __instance == null) return true;
            // If any remote player or local player is observing or has camera snapshot, prevent collapse
            if (IsAnyPlayerObserving(__instance))
            {
                return false;
            }

            if (!HasAuthority(SharedWorldManager.LocalPlayerId))
            {
                return false; // Only authority triggers collapses/transitions
            }

            return true;
        }

        private static bool OnQuantumMoonCollapsePrefix(QuantumMoon __instance)
        {
            if (SharedWorldManager.SuppressNetworkSend || __instance == null) return true;
            if (!HasAuthority(SharedWorldManager.LocalPlayerId))
            {
                return false; // Non-authority Moon collapses are suppressed
            }

            return true;
        }

        private static void OnQuantumSetLocationIndexPostfix(QuantumObject __instance, int index)
        {
            if (SharedWorldManager.SuppressNetworkSend || __instance == null) return;
            if (!HasAuthority(SharedWorldManager.LocalPlayerId)) return;

            string id = SharedWorldManager.GetTransformPath(__instance.transform);
            var pkt = new QuantumStatePacket
            {
                QuantumId = id,
                CurrentLocationIndex = index,
                IsObserved = false,
                ObserverPlayerId = SharedWorldManager.LocalPlayerId,
                Position = new NetVec3(__instance.transform.position.x, __instance.transform.position.y, __instance.transform.position.z),
                Rotation = NetQuat.Identity
            };
            OnLocalQuantumStateChanged?.Invoke(pkt);
        }

        private static bool IsAnyPlayerObserving(QuantumObject qo)
        {
            try
            {
                // Local check
                if (qo.IsVisible())
                    return true;

                // Check SurveyorProbe
                var probe = Locator.GetProbe();
                if (probe != null && probe.IsLaunched())
                {
                    // If probe camera sees it
                    var probeCam = probe.transform.Find("ProbeCamera")?.GetComponent<OWCamera>();
                    if (probeCam != null && qo.IsVisible())
                        return true;
                }
            }
            catch { }
            return false;
        }
    }
}
