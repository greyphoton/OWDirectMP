using System;
using System.Collections.Generic;
using HarmonyLib;
using OWDirectMP.Shared;
using UnityEngine;

namespace OWDirectMP.Mod
{
    public static class ItemsAndSocketsSync
    {
        private static bool _isPatched;
        private static readonly Dictionary<string, (int refBodyId, Vector3 localPos, Quaternion localRot)> _itemSpawnPositions =
            new Dictionary<string, (int, Vector3, Quaternion)>(StringComparer.Ordinal);

        public static event Action<ItemCarryStatePacket>? OnLocalItemCarryChanged;

        public static void Initialize(Harmony harmony)
        {
            if (_isPatched) return;
            try
            {
                var pickup = AccessTools.Method(typeof(ItemTool), "PickUpItemInstantly") ??
                             AccessTools.Method(typeof(ItemTool), "PickUpItem");
                if (pickup != null)
                {
                    harmony.Patch(pickup, postfix: new HarmonyMethod(typeof(ItemsAndSocketsSync), nameof(OnPickUpItemPostfix)));
                }

                var drop = AccessTools.Method(typeof(ItemTool), "DropItemInstantly") ??
                           AccessTools.Method(typeof(ItemTool), "DropItem");
                if (drop != null)
                {
                    harmony.Patch(drop, postfix: new HarmonyMethod(typeof(ItemsAndSocketsSync), nameof(OnDropItemPostfix)));
                }

                var socket = AccessTools.Method(typeof(ItemTool), "SocketItem");
                if (socket != null)
                {
                    harmony.Patch(socket, postfix: new HarmonyMethod(typeof(ItemsAndSocketsSync), nameof(OnSocketItemPostfix)));
                }

                _isPatched = true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[OWDirectMP] ItemsAndSocketsSync patch failed: {ex.Message}");
            }
        }

        public static void CacheInitialItemLocations()
        {
            try
            {
                foreach (var item in Resources.FindObjectsOfTypeAll<OWItem>())
                {
                    if (item == null || !item.gameObject.scene.IsValid()) continue;
                    string path = SharedWorldManager.GetTransformPath(item.transform);
                    if (!_itemSpawnPositions.ContainsKey(path))
                    {
                        var body = item.GetComponent<OWRigidbody>();
                        AstroObject? refAstro = body != null ? AstroSyncHelper.GetBestReference(body.GetPosition()) : null;
                        if (body != null && refAstro != null)
                        {
                            AstroSyncHelper.ToLocal(body, refAstro, out int refId, out NetVec3 pos, out NetQuat rot, out _);
                            _itemSpawnPositions[path] = (refId, new Vector3(pos.X, pos.Y, pos.Z), new Quaternion(rot.X, rot.Y, rot.Z, rot.W));
                        }
                        else
                        {
                            _itemSpawnPositions[path] = (-1, item.transform.position, item.transform.rotation);
                        }
                    }
                }
            }
            catch { }
        }

        public static void ApplyItemCarryState(ItemCarryStatePacket pkt, Dictionary<uint, RemotePlayerProxy> proxies)
        {
            if (pkt == null || string.IsNullOrEmpty(pkt.ItemId)) return;

            OWItem? targetItem = null;
            foreach (var item in Resources.FindObjectsOfTypeAll<OWItem>())
            {
                if (item != null && item.gameObject.scene.IsValid() && SharedWorldManager.GetTransformPath(item.transform) == pkt.ItemId)
                {
                    targetItem = item;
                    break;
                }
            }

            if (targetItem == null) return;

            switch (pkt.CarryMode)
            {
                case ItemCarryMode.Carried:
                    if (proxies.TryGetValue(pkt.CarrierPlayerId, out var proxy))
                    {
                        proxy.AttachCarriedItem(targetItem);
                    }
                    break;

                case ItemCarryMode.Dropped:
                    // Detach from any proxy
                    if (proxies.TryGetValue(pkt.CarrierPlayerId, out var detachingProxy))
                    {
                        detachingProxy.DetachCarriedItem(targetItem);
                    }
                    else
                    {
                        foreach (var p in proxies.Values)
                        {
                            p.DetachCarriedItem(targetItem);
                        }
                    }

                    // Place item at specified relative position or recover to spawn position if CarrierPlayerId == 0
                    if (pkt.CarrierPlayerId == 0 && _itemSpawnPositions.TryGetValue(pkt.ItemId, out var spawnPos))
                    {
                        if (spawnPos.refBodyId != -1 && AstroSyncHelper.TryToWorld(spawnPos.refBodyId, spawnPos.localPos, spawnPos.localRot, out Vector3 wPos, out Quaternion wRot))
                        {
                            targetItem.transform.position = wPos;
                            targetItem.transform.rotation = wRot;
                        }
                        else
                        {
                            targetItem.transform.position = spawnPos.localPos;
                            targetItem.transform.rotation = spawnPos.localRot;
                        }
                    }
                    else if (pkt.RefBodyId != -1 && AstroSyncHelper.TryToWorld(pkt.RefBodyId, new Vector3(pkt.LocalPosition.X, pkt.LocalPosition.Y, pkt.LocalPosition.Z), new Quaternion(pkt.LocalRotation.X, pkt.LocalRotation.Y, pkt.LocalRotation.Z, pkt.LocalRotation.W), out Vector3 worldPos, out Quaternion worldRot))
                    {
                        targetItem.transform.position = worldPos;
                        targetItem.transform.rotation = worldRot;
                    }
                    else
                    {
                        targetItem.transform.position = new Vector3(pkt.LocalPosition.X, pkt.LocalPosition.Y, pkt.LocalPosition.Z);
                        targetItem.transform.rotation = new Quaternion(pkt.LocalRotation.X, pkt.LocalRotation.Y, pkt.LocalRotation.Z, pkt.LocalRotation.W);
                    }

                    var itemRb = targetItem.GetComponent<OWRigidbody>();
                    if (itemRb != null)
                    {
                        itemRb.SetVelocity(Vector3.zero);
                        itemRb.SetAngularVelocity(Vector3.zero);
                    }
                    break;

                case ItemCarryMode.Socketed:
                    if (proxies.TryGetValue(pkt.CarrierPlayerId, out var socketProxy))
                    {
                        socketProxy.DetachCarriedItem(targetItem);
                    }
                    break;
            }
        }

        private static void OnPickUpItemPostfix(ItemTool __instance, OWItem item)
        {
            if (SharedWorldManager.SuppressNetworkSend || item == null) return;
            string itemId = SharedWorldManager.GetTransformPath(item.transform);
            var pkt = new ItemCarryStatePacket
            {
                ItemId = itemId,
                CarrierPlayerId = SharedWorldManager.LocalPlayerId,
                CarryMode = ItemCarryMode.Carried,
                RefBodyId = -1,
                LocalPosition = NetVec3.Zero,
                LocalRotation = NetQuat.Identity,
                SocketPath = string.Empty
            };
            OnLocalItemCarryChanged?.Invoke(pkt);
        }

        private static void OnDropItemPostfix(ItemTool __instance, OWItem item)
        {
            if (SharedWorldManager.SuppressNetworkSend || item == null) return;
            string itemId = SharedWorldManager.GetTransformPath(item.transform);

            var body = item.GetComponent<OWRigidbody>();
            AstroObject? refAstro = body != null ? AstroSyncHelper.GetBestReference(body.GetPosition()) : null;
            int refId = -1;
            NetVec3 pos = new NetVec3(item.transform.position.x, item.transform.position.y, item.transform.position.z);
            NetQuat rot = new NetQuat(item.transform.rotation.x, item.transform.rotation.y, item.transform.rotation.z, item.transform.rotation.w);

            if (body != null && refAstro != null)
            {
                AstroSyncHelper.ToLocal(body, refAstro, out refId, out pos, out rot, out _);
            }

            var pkt = new ItemCarryStatePacket
            {
                ItemId = itemId,
                CarrierPlayerId = SharedWorldManager.LocalPlayerId,
                CarryMode = ItemCarryMode.Dropped,
                RefBodyId = refId,
                LocalPosition = pos,
                LocalRotation = rot,
                SocketPath = string.Empty
            };
            OnLocalItemCarryChanged?.Invoke(pkt);
        }

        private static void OnSocketItemPostfix(ItemTool __instance, OWItemSocket socket)
        {
            if (SharedWorldManager.SuppressNetworkSend || socket == null) return;
            var item = socket.GetSocketedItem();
            if (item == null) return;

            string itemId = SharedWorldManager.GetTransformPath(item.transform);
            string sockPath = SharedWorldManager.GetTransformPath(socket.transform);

            var pkt = new ItemCarryStatePacket
            {
                ItemId = itemId,
                CarrierPlayerId = SharedWorldManager.LocalPlayerId,
                CarryMode = ItemCarryMode.Socketed,
                RefBodyId = -1,
                LocalPosition = NetVec3.Zero,
                LocalRotation = NetQuat.Identity,
                SocketPath = sockPath
            };
            OnLocalItemCarryChanged?.Invoke(pkt);
        }
    }
}
