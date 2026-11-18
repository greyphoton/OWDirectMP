using System;
using System.Collections.Generic;
using UnityEngine;

namespace OWDirectMP.Mod
{
    public interface IOWDirectMPAPI
    {
        bool IsConnected { get; }
        uint LocalPlayerId { get; }
        string LocalPlayerName { get; }
        bool IsHost { get; }
        IReadOnlyList<uint> GetPlayerIds();
        string GetPlayerName(uint playerId);
        Vector3? GetPlayerPosition(uint playerId);
        void SendAddonMessage(string addonName, string messageType, byte[] payload, uint targetPlayerId = 0);
        void RegisterMessageHandler(string addonName, string messageType, Action<uint, byte[]> handler);
        void UnregisterMessageHandler(string addonName, string messageType);
        event Action<uint, string>? OnPlayerJoined;
        event Action<uint, string>? OnPlayerLeft;
        event Action<string, string>? OnChatMessage;
    }

    public sealed class OWDirectMPAPI : IOWDirectMPAPI
    {
        private readonly OWDirectMPMod _mod;
        private readonly Dictionary<string, Action<uint, byte[]>> _handlers = new(StringComparer.OrdinalIgnoreCase);

        public OWDirectMPAPI(OWDirectMPMod mod)
        {
            _mod = mod;
        }

        public bool IsConnected => _mod.IsConnected;
        public uint LocalPlayerId => _mod.LocalPlayerId;
        public string LocalPlayerName => _mod.LocalPlayerName;
        public bool IsHost => _mod.IsHost;

        public IReadOnlyList<uint> GetPlayerIds() => _mod.GetActivePlayerIds();

        public string GetPlayerName(uint playerId) => _mod.GetActivePlayerName(playerId);

        public Vector3? GetPlayerPosition(uint playerId) => _mod.GetActivePlayerPosition(playerId);

        public void SendAddonMessage(string addonName, string messageType, byte[] payload, uint targetPlayerId = 0)
        {
            if (string.IsNullOrEmpty(addonName) || string.IsNullOrEmpty(messageType))
                return;

            _mod.SendAddonCustomMessage(addonName, messageType, payload ?? Array.Empty<byte>(), targetPlayerId);
        }

        public void RegisterMessageHandler(string addonName, string messageType, Action<uint, byte[]> handler)
        {
            if (string.IsNullOrEmpty(addonName) || string.IsNullOrEmpty(messageType) || handler == null)
                return;

            string key = $"{addonName}::{messageType}";
            lock (_handlers)
            {
                if (_handlers.TryGetValue(key, out var existing))
                {
                    _handlers[key] = existing + handler;
                }
                else
                {
                    _handlers[key] = handler;
                }
            }
        }

        public void UnregisterMessageHandler(string addonName, string messageType)
        {
            if (string.IsNullOrEmpty(addonName) || string.IsNullOrEmpty(messageType))
                return;

            string key = $"{addonName}::{messageType}";
            lock (_handlers)
            {
                _handlers.Remove(key);
            }
        }

        public void DispatchIncomingAddonMessage(string addonName, string messageType, uint senderId, byte[] payload)
        {
            string key = $"{addonName}::{messageType}";
            Action<uint, byte[]>? handler = null;
            lock (_handlers)
            {
                _handlers.TryGetValue(key, out handler);
            }

            try
            {
                handler?.Invoke(senderId, payload);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[OWDirectMP] Error in addon message handler for '{key}': {ex.Message}");
            }
        }

        public event Action<uint, string>? OnPlayerJoined;
        public event Action<uint, string>? OnPlayerLeft;
        public event Action<string, string>? OnChatMessage;

        public void RaisePlayerJoined(uint playerId, string name) => OnPlayerJoined?.Invoke(playerId, name);
        public void RaisePlayerLeft(uint playerId, string reason) => OnPlayerLeft?.Invoke(playerId, reason);
        public void RaiseChatMessage(string sender, string text) => OnChatMessage?.Invoke(sender, text);
    }
}
