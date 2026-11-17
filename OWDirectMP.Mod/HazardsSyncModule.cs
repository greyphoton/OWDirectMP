using System;
using System.Collections.Generic;
using HarmonyLib;
using OWDirectMP.Shared;
using UnityEngine;

namespace OWDirectMP.Mod
{
    public static class HazardsSyncModule
    {
        private static bool _isPatched;
        public static uint HazardsAuthorityPlayerId { get; set; }

        public static event Action<HazardEventPacket>? OnLocalHazardEvent;

        public static void Initialize(Harmony harmony)
        {
            if (_isPatched) return;
            try
            {
                // Hook AnglerfishController
                var anglerState = AccessTools.Method(typeof(AnglerfishController), "ChangeState");
                if (anglerState != null)
                {
                    harmony.Patch(anglerState, postfix: new HarmonyMethod(typeof(HazardsSyncModule), nameof(OnAnglerfishChangeStatePostfix)));
                }

                // Hook GeyserController
                var geyserErupt = AccessTools.Method(typeof(GeyserController), "StartEruption");
                if (geyserErupt != null)
                {
                    harmony.Patch(geyserErupt, postfix: new HarmonyMethod(typeof(HazardsSyncModule), nameof(OnGeyserEruptPostfix)));
                }

                // Hook TornadoController
                var tornadoWander = AccessTools.Method(typeof(TornadoController), "RefreshState");
                if (tornadoWander != null)
                {
                    harmony.Patch(tornadoWander, postfix: new HarmonyMethod(typeof(HazardsSyncModule), nameof(OnTornadoRefreshPostfix)));
                }

                // Hook MeteorLauncher
                var meteorLaunch = AccessTools.Method(typeof(MeteorLauncher), "LaunchMeteor");
                if (meteorLaunch != null)
                {
                    harmony.Patch(meteorLaunch, postfix: new HarmonyMethod(typeof(HazardsSyncModule), nameof(OnMeteorLaunchPostfix)));
                }

                // Hook FragmentIntegrity
                var fragmentCollapse = AccessTools.Method(typeof(FragmentIntegrity), "Collapse");
                if (fragmentCollapse != null)
                {
                    harmony.Patch(fragmentCollapse, postfix: new HarmonyMethod(typeof(HazardsSyncModule), nameof(OnFragmentCollapsePostfix)));
                }

                _isPatched = true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[OWDirectMP] HazardsSyncModule patch failed: {ex.Message}");
            }
        }

        public static bool HasAuthority(uint localPlayerId)
        {
            if (localPlayerId == 0) return false;
            if (HazardsAuthorityPlayerId != 0)
                return HazardsAuthorityPlayerId == localPlayerId;
            return false;
        }

        public static void ApplyHazardEvent(HazardEventPacket pkt)
        {
            if (pkt == null || string.IsNullOrEmpty(pkt.HazardId)) return;

            SharedWorldManager.RunSuppressed(() =>
            {
                try
                {
                    // HazardType 1 = Anglerfish
                    if (pkt.HazardType == 1)
                    {
                        foreach (var angler in Resources.FindObjectsOfTypeAll<AnglerfishController>())
                        {
                            if (angler != null && SharedWorldManager.GetTransformPath(angler.transform) == pkt.HazardId)
                            {
                                try
                                {
                                    AccessTools.Method(typeof(AnglerfishController), "ChangeState")?.Invoke(angler, new object[] { (AnglerfishController.AnglerState)pkt.StateValue });
                                }
                                catch { }
                                return;
                            }
                        }
                    }
                    // HazardType 2 = Geyser
                    else if (pkt.HazardType == 2)
                    {
                        foreach (var geyser in Resources.FindObjectsOfTypeAll<GeyserController>())
                        {
                            if (geyser != null && SharedWorldManager.GetTransformPath(geyser.transform) == pkt.HazardId)
                            {
                                try
                                {
                                    if (pkt.StateValue == 1)
                                        AccessTools.Method(typeof(GeyserController), "StartEruption")?.Invoke(geyser, null);
                                    else
                                        AccessTools.Method(typeof(GeyserController), "StopEruption")?.Invoke(geyser, null);
                                }
                                catch { }
                                return;
                            }
                        }
                    }
                    // HazardType 3 = Meteor
                    else if (pkt.HazardType == 3)
                    {
                        foreach (var launcher in Resources.FindObjectsOfTypeAll<MeteorLauncher>())
                        {
                            if (launcher != null && SharedWorldManager.GetTransformPath(launcher.transform) == pkt.HazardId)
                            {
                                try
                                {
                                    AccessTools.Method(typeof(MeteorLauncher), "LaunchMeteor")?.Invoke(launcher, null);
                                }
                                catch { }
                                return;
                            }
                        }
                    }
                    // HazardType 4 = FragmentIntegrity
                    else if (pkt.HazardType == 4)
                    {
                        foreach (var fragment in Resources.FindObjectsOfTypeAll<FragmentIntegrity>())
                        {
                            if (fragment != null && SharedWorldManager.GetTransformPath(fragment.transform) == pkt.HazardId)
                            {
                                try
                                {
                                    AccessTools.Method(typeof(FragmentIntegrity), "Collapse")?.Invoke(fragment, null);
                                }
                                catch { }
                                return;
                            }
                        }
                    }
                }
                catch { }
            });
        }

        private static void OnAnglerfishChangeStatePostfix(AnglerfishController __instance, AnglerfishController.AnglerState newState)
        {
            if (SharedWorldManager.SuppressNetworkSend || __instance == null) return;
            if (!HasAuthority(SharedWorldManager.LocalPlayerId)) return;

            string id = SharedWorldManager.GetTransformPath(__instance.transform);
            var pkt = new HazardEventPacket
            {
                SourcePlayerId = SharedWorldManager.LocalPlayerId,
                HazardType = 1,
                HazardId = id,
                StateValue = (int)newState,
                Position = new NetVec3(__instance.transform.position.x, __instance.transform.position.y, __instance.transform.position.z),
                Velocity = NetVec3.Zero
            };
            OnLocalHazardEvent?.Invoke(pkt);
        }

        private static void OnGeyserEruptPostfix(GeyserController __instance)
        {
            if (SharedWorldManager.SuppressNetworkSend || __instance == null) return;
            if (!HasAuthority(SharedWorldManager.LocalPlayerId)) return;

            string id = SharedWorldManager.GetTransformPath(__instance.transform);
            var pkt = new HazardEventPacket
            {
                SourcePlayerId = SharedWorldManager.LocalPlayerId,
                HazardType = 2,
                HazardId = id,
                StateValue = 1,
                Position = new NetVec3(__instance.transform.position.x, __instance.transform.position.y, __instance.transform.position.z),
                Velocity = NetVec3.Zero
            };
            OnLocalHazardEvent?.Invoke(pkt);
        }

        private static void OnTornadoRefreshPostfix(TornadoController __instance)
        {
            if (SharedWorldManager.SuppressNetworkSend || __instance == null) return;
            if (!HasAuthority(SharedWorldManager.LocalPlayerId)) return;
            // State synchronization
        }

        private static void OnMeteorLaunchPostfix(MeteorLauncher __instance)
        {
            if (SharedWorldManager.SuppressNetworkSend || __instance == null) return;
            if (!HasAuthority(SharedWorldManager.LocalPlayerId)) return;

            string id = SharedWorldManager.GetTransformPath(__instance.transform);
            var pkt = new HazardEventPacket
            {
                SourcePlayerId = SharedWorldManager.LocalPlayerId,
                HazardType = 3,
                HazardId = id,
                StateValue = 1,
                Position = new NetVec3(__instance.transform.position.x, __instance.transform.position.y, __instance.transform.position.z),
                Velocity = NetVec3.Zero
            };
            OnLocalHazardEvent?.Invoke(pkt);
        }

        private static void OnFragmentCollapsePostfix(FragmentIntegrity __instance)
        {
            if (SharedWorldManager.SuppressNetworkSend || __instance == null) return;
            if (!HasAuthority(SharedWorldManager.LocalPlayerId)) return;

            string id = SharedWorldManager.GetTransformPath(__instance.transform);
            var pkt = new HazardEventPacket
            {
                SourcePlayerId = SharedWorldManager.LocalPlayerId,
                HazardType = 4,
                HazardId = id,
                StateValue = 1,
                Position = new NetVec3(__instance.transform.position.x, __instance.transform.position.y, __instance.transform.position.z),
                Velocity = NetVec3.Zero
            };
            OnLocalHazardEvent?.Invoke(pkt);
        }
    }
}
