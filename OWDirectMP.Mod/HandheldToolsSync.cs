using System;
using HarmonyLib;
using OWDirectMP.Shared;
using UnityEngine;

namespace OWDirectMP.Mod
{
    public static class HandheldToolsSync
    {
        private static bool _isPatched;

        public static void Initialize(Harmony harmony)
        {
            if (_isPatched) return;
            try
            {
                // Hook Signalscope Enter/Exit/Frequency change
                var sigFrequency = AccessTools.Method(typeof(Signalscope), "SelectFrequency");
                if (sigFrequency != null)
                {
                    harmony.Patch(sigFrequency, postfix: new HarmonyMethod(typeof(HandheldToolsSync), nameof(OnSignalscopeFrequencyChangedPostfix)));
                }

                // Hook NomaiTranslatorProp / NomaiTranslator
                var transText = AccessTools.Method(typeof(NomaiTranslator), "Translate");
                if (transText != null)
                {
                    harmony.Patch(transText, postfix: new HarmonyMethod(typeof(HandheldToolsSync), nameof(OnNomaiTranslateTextPostfix)));
                }

                _isPatched = true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[OWDirectMP] HandheldToolsSync patch failed: {ex.Message}");
            }
        }

        private static void OnSignalscopeFrequencyChangedPostfix(Signalscope __instance)
        {
            if (SharedWorldManager.SuppressNetworkSend || __instance == null) return;
            // Broadcast via SharedWorldManager PlayerAction or WorldObjectState if needed
        }

        private static void OnNomaiTranslateTextPostfix(NomaiTranslator __instance)
        {
            if (SharedWorldManager.SuppressNetworkSend || __instance == null) return;
            // Translation state
        }
    }
}
