using System;
using System.IO;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace OWDirectMP.Mod
{
    public static class MultiplayerSaveManager
    {
        private const string MultiplayerSaveFileName = "data_mult.owsave";
        private static bool _isMultiplayerActive;
        private static bool _isPatched;

        public static bool IsMultiplayerActive => _isMultiplayerActive;

        public static void SetMultiplayerActive(bool active)
        {
            _isMultiplayerActive = active;
        }

        public static void Initialize(Harmony harmony)
        {
            if (_isPatched)
                return;

            try
            {
                // Patch PlayerData.SaveCurrentGame to redirect or isolate save data in multiplayer
                var saveMethod = AccessTools.Method(typeof(PlayerData), nameof(PlayerData.SaveCurrentGame));
                if (saveMethod != null)
                {
                    var prefix = new HarmonyMethod(typeof(MultiplayerSaveManager), nameof(SaveCurrentGamePrefix));
                    harmony.Patch(saveMethod, prefix: prefix);
                }

                // Patch PlayerData.ResetGame
                var resetMethod = AccessTools.Method(typeof(PlayerData), nameof(PlayerData.ResetGame));
                if (resetMethod != null)
                {
                    var prefix = new HarmonyMethod(typeof(MultiplayerSaveManager), nameof(ResetGamePrefix));
                    harmony.Patch(resetMethod, prefix: prefix);
                }

                _isPatched = true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[OWDirectMP] MultiplayerSaveManager failed to patch: {ex.Message}");
            }
        }

        private static bool SaveCurrentGamePrefix()
        {
            if (!_isMultiplayerActive)
                return true; // Let single-player handle it normally

            try
            {
                // Isolate multiplayer saves into data_mult.owsave
                SaveMultiplayerGame();
                return false; // Skip original single-player save write!
            }
            catch (Exception ex)
            {
                Debug.LogError($"[OWDirectMP] Failed to save multiplayer game: {ex.Message}");
                return false;
            }
        }

        private static bool ResetGamePrefix()
        {
            if (!_isMultiplayerActive)
                return true;

            try
            {
                // Reset multiplayer save rather than wiping single-player save
                ResetMultiplayerGame();
                return false;
            }
            catch (Exception ex)
            {
                Debug.LogError($"[OWDirectMP] Failed to reset multiplayer game: {ex.Message}");
                return false;
            }
        }

        private static void SaveMultiplayerGame()
        {
            var profileManager = StandaloneProfileManager.SharedInstance;
            if (profileManager == null)
                return;

            var currentProfile = profileManager.currentProfile;
            if (currentProfile == null)
                return;

            string profilePath = GetProfilePath(profileManager, currentProfile.profileName);
            if (string.IsNullOrEmpty(profilePath))
                return;

            if (!Directory.Exists(profilePath))
                Directory.CreateDirectory(profilePath);

            string filePath = Path.Combine(profilePath, MultiplayerSaveFileName);
            var gameSaveField = AccessTools.Field(typeof(PlayerData), "_currentGameSave");
            var gameSave = gameSaveField?.GetValue(null) as GameSave;
            if (gameSave != null)
            {
                gameSave.version = Application.version;
                // Serialize gameSave to filePath using BinaryFormatter or JSON
                using var fs = File.Create(filePath);
                var bf = new System.Runtime.Serialization.Formatters.Binary.BinaryFormatter();
                bf.Serialize(fs, gameSave);
            }
        }

        private static void ResetMultiplayerGame()
        {
            var gameSaveField = AccessTools.Field(typeof(PlayerData), "_currentGameSave");
            var currentGameSave = gameSaveField?.GetValue(null) as GameSave;
            bool didInitGamma = currentGameSave != null && currentGameSave.didRunInitGammaSetting;

            var newSave = new GameSave
            {
                didRunInitGammaSetting = didInitGamma
            };
            gameSaveField?.SetValue(null, newSave);

            SaveMultiplayerGame();
        }

        private static string GetProfilePath(StandaloneProfileManager manager, string profileName)
        {
            try
            {
                var field = AccessTools.Field(typeof(StandaloneProfileManager), "_profilesPath");
                string basePath = field?.GetValue(manager) as string;
                if (!string.IsNullOrEmpty(basePath) && !string.IsNullOrEmpty(profileName))
                {
                    return Path.Combine(basePath, profileName);
                }
            }
            catch { }

            return Path.Combine(Application.persistentDataPath, "SteamSaves", profileName ?? "Default");
        }
    }
}
