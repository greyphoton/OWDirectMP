using System;
using System.Collections.Generic;
using HarmonyLib;
using OWDirectMP.Shared;
using UnityEngine;

namespace OWDirectMP.Mod
{
    public static class ShipSystemsAndDamageSync
    {
        private static bool _isPatched;
        private static readonly Dictionary<string, ShipDamageStatePacket> _cachedShipDamage =
            new Dictionary<string, ShipDamageStatePacket>(StringComparer.Ordinal);

        public static event Action<ShipDamageStatePacket>? OnLocalShipDamageChanged;

        public static void Initialize(Harmony harmony)
        {
            if (_isPatched) return;
            try
            {
                // Hook ShipHull.ApplyImpact
                var hullImpact = AccessTools.Method(typeof(ShipHull), "ApplyImpact");
                if (hullImpact != null)
                {
                    harmony.Patch(hullImpact, postfix: new HarmonyMethod(typeof(ShipSystemsAndDamageSync), nameof(OnShipHullImpactPostfix)));
                }

                // Hook ShipComponent.SetDamaged
                var compDamage = AccessTools.Method(typeof(ShipComponent), "SetDamaged");
                if (compDamage != null)
                {
                    harmony.Patch(compDamage, postfix: new HarmonyMethod(typeof(ShipSystemsAndDamageSync), nameof(OnShipComponentDamagedPostfix)));
                }

                // Hook ShipReactorComponent countdown / meltdown
                var reactorMeltdown = AccessTools.Method(typeof(ShipReactorComponent), "UpdateCountdown");
                if (reactorMeltdown != null)
                {
                    harmony.Patch(reactorMeltdown, postfix: new HarmonyMethod(typeof(ShipSystemsAndDamageSync), nameof(OnShipReactorCountdownPostfix)));
                }

                // Hook ShipDetachableModule / ShipDetachableLeg detach
                var detachModule = AccessTools.Method(typeof(ShipDetachableModule), "Detach");
                if (detachModule != null)
                {
                    harmony.Patch(detachModule, postfix: new HarmonyMethod(typeof(ShipSystemsAndDamageSync), nameof(OnShipDetachableModuleDetachPostfix)));
                }

                var detachLeg = AccessTools.Method(typeof(ShipDetachableLeg), "Detach");
                if (detachLeg != null)
                {
                    harmony.Patch(detachLeg, postfix: new HarmonyMethod(typeof(ShipSystemsAndDamageSync), nameof(OnShipDetachableLegDetachPostfix)));
                }

                // Hook ShipLight
                var toggleLights = AccessTools.Method(typeof(ShipLight), "SetLights");
                if (toggleLights != null)
                {
                    harmony.Patch(toggleLights, postfix: new HarmonyMethod(typeof(ShipSystemsAndDamageSync), nameof(OnShipLightTogglePostfix)));
                }

                _isPatched = true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[OWDirectMP] ShipSystemsAndDamageSync patch failed: {ex.Message}");
            }
        }

        public static void ApplyShipDamageState(ShipDamageStatePacket pkt)
        {
            if (pkt == null || string.IsNullOrEmpty(pkt.ComponentPath)) return;
            _cachedShipDamage[pkt.ComponentPath] = pkt;

            var shipTransform = Locator.GetShipTransform();
            if (shipTransform == null) return;

            SharedWorldManager.RunSuppressed(() =>
            {
                try
                {
                    // 1. Check ShipHull
                    foreach (var hull in shipTransform.GetComponentsInChildren<ShipHull>(true))
                    {
                        if (hull != null && SharedWorldManager.GetTransformPath(hull.transform) == pkt.ComponentPath)
                        {
                            try
                            {
                                AccessTools.Field(typeof(ShipHull), "_integrity")?.SetValue(hull, pkt.DamageFraction);
                            }
                            catch { }
                            return;
                        }
                    }

                    // 2. Check ShipComponent
                    foreach (var comp in shipTransform.GetComponentsInChildren<ShipComponent>(true))
                    {
                        if (comp != null && SharedWorldManager.GetTransformPath(comp.transform) == pkt.ComponentPath)
                        {
                            try
                            {
                                comp.SetDamaged(pkt.IsDestroyed);
                            }
                            catch { }
                            return;
                        }
                    }

                    // 3. Check Detachables
                    foreach (var module in shipTransform.GetComponentsInChildren<ShipDetachableModule>(true))
                    {
                        if (module != null && SharedWorldManager.GetTransformPath(module.transform) == pkt.ComponentPath)
                        {
                            try
                            {
                                if (pkt.IsDestroyed && !module.isDetached)
                                {
                                    module.Detach();
                                }
                            }
                            catch { }
                            return;
                        }
                    }

                    foreach (var leg in shipTransform.GetComponentsInChildren<ShipDetachableLeg>(true))
                    {
                        if (leg != null && SharedWorldManager.GetTransformPath(leg.transform) == pkt.ComponentPath)
                        {
                            try
                            {
                                if (pkt.IsDestroyed && !leg.isDetached)
                                {
                                    leg.Detach();
                                }
                            }
                            catch { }
                            return;
                        }
                    }

                    // 4. Check ShipLight
                    foreach (var light in shipTransform.GetComponentsInChildren<ShipLight>(true))
                    {
                        if (light != null && SharedWorldManager.GetTransformPath(light.transform) == pkt.ComponentPath)
                        {
                            try
                            {
                                AccessTools.Method(typeof(ShipLight), "SetLights")?.Invoke(light, new object[] { !pkt.IsDestroyed });
                            }
                            catch { }
                            return;
                        }
                    }
                }
                catch { }
            });
        }

        private static void OnShipHullImpactPostfix(ShipHull __instance)
        {
            if (SharedWorldManager.SuppressNetworkSend || __instance == null) return;
            float integrity = 1f;
            try
            {
                var f = AccessTools.Field(typeof(ShipHull), "_integrity");
                if (f != null) integrity = (float)f.GetValue(__instance);
            }
            catch { }
            BroadcastComponentState(__instance.transform, integrity, isDestroyed: integrity <= 0f, damageType: 1);
        }

        private static void OnShipComponentDamagedPostfix(ShipComponent __instance, bool damaged)
        {
            if (SharedWorldManager.SuppressNetworkSend || __instance == null) return;
            BroadcastComponentState(__instance.transform, damaged ? 0f : 1f, isDestroyed: damaged, damageType: 2);
        }

        private static void OnShipReactorCountdownPostfix(ShipReactorComponent __instance)
        {
            if (SharedWorldManager.SuppressNetworkSend || __instance == null) return;
            BroadcastComponentState(__instance.transform, __instance.isDamaged ? 0.2f : 1f, isDestroyed: __instance.isDamaged, damageType: 3);
        }

        private static void OnShipDetachableModuleDetachPostfix(ShipDetachableModule __instance)
        {
            if (SharedWorldManager.SuppressNetworkSend || __instance == null) return;
            BroadcastComponentState(__instance.transform, 0f, isDestroyed: true, damageType: 4);
        }

        private static void OnShipDetachableLegDetachPostfix(ShipDetachableLeg __instance)
        {
            if (SharedWorldManager.SuppressNetworkSend || __instance == null) return;
            BroadcastComponentState(__instance.transform, 0f, isDestroyed: true, damageType: 5);
        }

        private static void OnShipLightTogglePostfix(ShipLight __instance, bool on)
        {
            if (SharedWorldManager.SuppressNetworkSend || __instance == null) return;
            BroadcastComponentState(__instance.transform, on ? 1f : 0f, isDestroyed: !on, damageType: 6);
        }

        private static void BroadcastComponentState(Transform tf, float damageFraction, bool isDestroyed, byte damageType)
        {
            string compPath = SharedWorldManager.GetTransformPath(tf);
            var pkt = new ShipDamageStatePacket
            {
                PlayerId = SharedWorldManager.LocalPlayerId,
                ComponentPath = compPath,
                DamageFraction = damageFraction,
                IsDestroyed = isDestroyed,
                DamageType = damageType
            };
            _cachedShipDamage[compPath] = pkt;
            OnLocalShipDamageChanged?.Invoke(pkt);
        }
    }
}
