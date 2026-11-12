using System;
using System.Collections.Generic;
using HarmonyLib;
using OWDirectMP.Shared;
using UnityEngine;
using Object = UnityEngine.Object;

namespace OWDirectMP.Mod
{
    public static class SharedWorldManager
    {
        private static readonly Dictionary<string, AbstractDoor> _doors = new Dictionary<string, AbstractDoor>(StringComparer.Ordinal);
        private static readonly Dictionary<string, NomaiInterfaceSlot> _slots = new Dictionary<string, NomaiInterfaceSlot>(StringComparer.Ordinal);
        private static readonly Dictionary<string, NomaiInterfaceOrb> _orbs = new Dictionary<string, NomaiInterfaceOrb>(StringComparer.Ordinal);
        private static readonly Dictionary<string, Campfire> _campfires = new Dictionary<string, Campfire>(StringComparer.Ordinal);
        private static readonly Dictionary<string, CageElevator> _elevators = new Dictionary<string, CageElevator>(StringComparer.Ordinal);
        private static readonly Dictionary<string, DreamCandle> _candles = new Dictionary<string, DreamCandle>(StringComparer.Ordinal);
        private static readonly Dictionary<string, AbstractGhostDoorInterface> _ghostDoors = new Dictionary<string, AbstractGhostDoorInterface>(StringComparer.Ordinal);
        private static readonly Dictionary<string, OWItemSocket> _itemSockets = new Dictionary<string, OWItemSocket>(StringComparer.Ordinal);
        private static readonly Dictionary<string, OWItem> _items = new Dictionary<string, OWItem>(StringComparer.Ordinal);
        private static readonly Dictionary<string, RaftController> _rafts = new Dictionary<string, RaftController>(StringComparer.Ordinal);
        private static readonly Dictionary<string, RaftCarrier> _raftCarriers = new Dictionary<string, RaftCarrier>(StringComparer.Ordinal);
        private static readonly Dictionary<string, GhostAirlock> _ghostAirlocks = new Dictionary<string, GhostAirlock>(StringComparer.Ordinal);
        private static readonly Dictionary<string, PictureFrameDoorInterface> _pictureFrames = new Dictionary<string, PictureFrameDoorInterface>(StringComparer.Ordinal);
        private static readonly Dictionary<string, LightCodeDoor> _lightCodeDoors = new Dictionary<string, LightCodeDoor>(StringComparer.Ordinal);
        private static readonly Dictionary<string, DreamObjectProjector> _dreamProjectors = new Dictionary<string, DreamObjectProjector>(StringComparer.Ordinal);

        private static readonly System.Reflection.MethodInfo? GhostAirlockOnOpen = AccessTools.Method(typeof(GhostAirlock), "OnOpen");
        private static readonly System.Reflection.MethodInfo? GhostAirlockOnClose = AccessTools.Method(typeof(GhostAirlock), "OnClose");
        private static readonly System.Reflection.MethodInfo? GhostAirlockSetOpenImmediate = AccessTools.Method(typeof(GhostAirlock), "SetOpenImmediate", new[] { typeof(bool) });
        private static readonly System.Reflection.MethodInfo? PictureFrameToggle = AccessTools.Method(typeof(PictureFrameDoorInterface), "ToggleOpenState");
        private static readonly System.Reflection.MethodInfo? LightCodeDoorSetActive = AccessTools.Method(typeof(LightCodeDoor), "SetActive", new[] { typeof(bool) });

        private static readonly List<NomaiInterfaceSlot> _subscribedSlots = new List<NomaiInterfaceSlot>();
        private static readonly List<AbstractGhostDoorInterface> _subscribedGhostDoors = new List<AbstractGhostDoorInterface>();

        private static bool _harmonyApplied;
        private static bool _cachesBuilt;
        private static float _warpInvincibleTimer;

        public static bool SuppressNetworkSend { get; private set; }

        public static event Action<string>? OnLocalFactRevealed;
        public static event Action<WorldObjectStatePacket>? OnLocalWorldObjectChanged;
        public static event Action<ItemSocketSyncPacket>? OnLocalItemSocketChanged;
        public static event Action? OnLocalLoopRestarted;

        public static void SetWarpInvincible(float seconds)
        {
            _warpInvincibleTimer = Mathf.Max(_warpInvincibleTimer, seconds);
        }

        public static void TickWarpInvincible(float dt)
        {
            if (_warpInvincibleTimer > 0f)
            {
                _warpInvincibleTimer -= dt;
                if (_warpInvincibleTimer < 0f)
                    _warpInvincibleTimer = 0f;
            }
        }

        public static void EnsureHarmonyPatched()
        {
            if (_harmonyApplied)
                return;

            var harmony = new Harmony("OWDirectMP.SharedWorld");
            harmony.PatchAll(typeof(SharedWorldManager).Assembly);
            _harmonyApplied = true;
        }

        public static void RunSuppressed(Action action)
        {
            bool prev = SuppressNetworkSend;
            SuppressNetworkSend = true;
            try
            {
                action();
            }
            finally
            {
                SuppressNetworkSend = prev;
            }
        }

        public static void RebuildWorldCaches()
        {
            ClearCaches();

            foreach (var door in Resources.FindObjectsOfTypeAll<AbstractDoor>())
            {
                if (door != null && door.gameObject.scene.IsValid())
                    _doors[GetTransformPath(door.transform)] = door;
            }

            foreach (var slot in Resources.FindObjectsOfTypeAll<NomaiInterfaceSlot>())
            {
                if (slot != null && slot.gameObject.scene.IsValid())
                {
                    _slots[GetTransformPath(slot.transform)] = slot;
                    slot.OnSlotActivated += HandleSlotActivated;
                    slot.OnSlotDeactivated += HandleSlotDeactivated;
                    _subscribedSlots.Add(slot);
                }
            }

            foreach (var orb in Resources.FindObjectsOfTypeAll<NomaiInterfaceOrb>())
            {
                if (orb != null && orb.gameObject.scene.IsValid())
                    _orbs[GetTransformPath(orb.transform)] = orb;
            }

            foreach (var cf in Resources.FindObjectsOfTypeAll<Campfire>())
            {
                if (cf != null && cf.gameObject.scene.IsValid())
                    _campfires[GetTransformPath(cf.transform)] = cf;
            }

            foreach (var elev in Resources.FindObjectsOfTypeAll<CageElevator>())
            {
                if (elev != null && elev.gameObject.scene.IsValid())
                    _elevators[GetTransformPath(elev.transform)] = elev;
            }

            foreach (var candle in Resources.FindObjectsOfTypeAll<DreamCandle>())
            {
                if (candle != null && candle.gameObject.scene.IsValid())
                    _candles[GetTransformPath(candle.transform)] = candle;
            }

            foreach (var gd in Resources.FindObjectsOfTypeAll<AbstractGhostDoorInterface>())
            {
                if (gd != null && gd.gameObject.scene.IsValid())
                {
                    _ghostDoors[GetTransformPath(gd.transform)] = gd;
                    gd.OnOpen += HandleGhostDoorOpen;
                    gd.OnClose += HandleGhostDoorClose;
                    _subscribedGhostDoors.Add(gd);
                }
            }

            foreach (var sock in Resources.FindObjectsOfTypeAll<OWItemSocket>())
            {
                if (sock != null && sock.gameObject.scene.IsValid())
                    _itemSockets[GetTransformPath(sock.transform)] = sock;
            }

            foreach (var item in Resources.FindObjectsOfTypeAll<OWItem>())
            {
                if (item != null && item.gameObject.scene.IsValid())
                    _items[GetTransformPath(item.transform)] = item;
            }

            foreach (var raft in Resources.FindObjectsOfTypeAll<RaftController>())
            {
                if (raft != null && raft.gameObject.scene.IsValid())
                    _rafts[GetTransformPath(raft.transform)] = raft;
            }

            foreach (var carrier in Resources.FindObjectsOfTypeAll<RaftCarrier>())
            {
                if (carrier != null && carrier.gameObject.scene.IsValid())
                    _raftCarriers[GetTransformPath(carrier.transform)] = carrier;
            }

            foreach (var airlock in Resources.FindObjectsOfTypeAll<GhostAirlock>())
            {
                if (airlock != null && airlock.gameObject.scene.IsValid())
                    _ghostAirlocks[GetTransformPath(airlock.transform)] = airlock;
            }

            foreach (var pf in Resources.FindObjectsOfTypeAll<PictureFrameDoorInterface>())
            {
                if (pf != null && pf.gameObject.scene.IsValid())
                    _pictureFrames[GetTransformPath(pf.transform)] = pf;
            }

            foreach (var lcd in Resources.FindObjectsOfTypeAll<LightCodeDoor>())
            {
                if (lcd != null && lcd.gameObject.scene.IsValid())
                    _lightCodeDoors[GetTransformPath(lcd.transform)] = lcd;
            }

            foreach (var proj in Resources.FindObjectsOfTypeAll<DreamObjectProjector>())
            {
                if (proj != null && proj.gameObject.scene.IsValid())
                    _dreamProjectors[GetTransformPath(proj.transform)] = proj;
            }

            _cachesBuilt = true;
        }

        public static void ClearCaches()
        {
            for (int i = 0; i < _subscribedSlots.Count; i++)
            {
                if (_subscribedSlots[i] != null)
                {
                    _subscribedSlots[i].OnSlotActivated -= HandleSlotActivated;
                    _subscribedSlots[i].OnSlotDeactivated -= HandleSlotDeactivated;
                }
            }
            _subscribedSlots.Clear();

            for (int i = 0; i < _subscribedGhostDoors.Count; i++)
            {
                if (_subscribedGhostDoors[i] != null)
                {
                    _subscribedGhostDoors[i].OnOpen -= HandleGhostDoorOpen;
                    _subscribedGhostDoors[i].OnClose -= HandleGhostDoorClose;
                }
            }
            _subscribedGhostDoors.Clear();

            _doors.Clear();
            _slots.Clear();
            _orbs.Clear();
            _campfires.Clear();
            _elevators.Clear();
            _candles.Clear();
            _ghostDoors.Clear();
            _itemSockets.Clear();
            _items.Clear();
            _rafts.Clear();
            _raftCarriers.Clear();
            _ghostAirlocks.Clear();
            _pictureFrames.Clear();
            _lightCodeDoors.Clear();
            _dreamProjectors.Clear();
            _cachesBuilt = false;
        }

        public static IReadOnlyCollection<RaftController> GetActiveRafts()
        {
            if (!_cachesBuilt)
                RebuildWorldCaches();
            return _rafts.Values;
        }

        public static string GetTransformPath(Transform tf)
        {
            var segments = new Stack<string>();
            Transform? curr = tf;
            while (curr != null)
            {
                segments.Push($"{curr.name}[{curr.GetSiblingIndex()}]");
                curr = curr.parent;
            }
            return "/" + string.Join("/", segments);
        }

        public static List<string> CollectLocalRevealedFacts()
        {
            var result = new List<string>();
            ShipLogManager? mgr = Locator.GetShipLogManager();
            if (mgr == null)
                return result;

            var entries = mgr.GetEntryList();
            if (entries == null)
                return result;

            for (int i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                if (entry == null) continue;

                var rumors = entry.GetRumorFacts();
                if (rumors != null)
                {
                    for (int j = 0; j < rumors.Count; j++)
                    {
                        var fact = rumors[j];
                        if (fact != null && fact.IsRevealed())
                            result.Add(fact.GetID());
                    }
                }

                var explores = entry.GetExploreFacts();
                if (explores != null)
                {
                    for (int j = 0; j < explores.Count; j++)
                    {
                        var fact = explores[j];
                        if (fact != null && fact.IsRevealed())
                            result.Add(fact.GetID());
                    }
                }
            }

            return result;
        }

        public static int ApplyShipLogFacts(List<string> factIds, bool showNotification)
        {
            if (factIds == null || factIds.Count == 0)
                return 0;

            ShipLogManager? mgr = Locator.GetShipLogManager();
            if (mgr == null)
                return 0;

            int revealedCount = 0;
            RunSuppressed(() =>
            {
                for (int i = 0; i < factIds.Count; i++)
                {
                    string id = factIds[i];
                    if (string.IsNullOrEmpty(id))
                        continue;

                    if (mgr.GetFact(id) != null && !mgr.IsFactRevealed(id))
                    {
                        if (mgr.RevealFact(id, saveGame: showNotification, showNotification: showNotification))
                            revealedCount++;
                    }
                }

                if (!showNotification && revealedCount > 0)
                {
                    try { PlayerData.SaveCurrentGame(); } catch { }
                }
            });

            return revealedCount;
        }

        public static void ApplyWorldObjectState(WorldObjectStatePacket obj)
        {
            if (obj == null || string.IsNullOrEmpty(obj.ObjectPath))
                return;

            if (!_cachesBuilt)
                RebuildWorldCaches();

            RunSuppressed(() =>
            {
                switch (obj.Kind)
                {
                    case WorldObjectKind.Door:
                        if (_doors.TryGetValue(obj.ObjectPath, out AbstractDoor? door) && door != null)
                        {
                            bool shouldOpen = obj.StateValue == 1;
                            if (obj.Immediate)
                                door.SetOpenImmediate(shouldOpen);
                            else if (shouldOpen && !door.IsOpen())
                                door.Open();
                            else if (!shouldOpen && door.IsOpen())
                                door.Close();
                        }
                        else if (_ghostAirlocks.TryGetValue(obj.ObjectPath, out GhostAirlock? airlock) && airlock != null)
                        {
                            if (obj.Immediate && GhostAirlockSetOpenImmediate != null)
                                GhostAirlockSetOpenImmediate.Invoke(airlock, new object[] { obj.StateValue == 1 });
                            else if (obj.StateValue == 1)
                                GhostAirlockOnOpen?.Invoke(airlock, null);
                            else
                                GhostAirlockOnClose?.Invoke(airlock, null);
                        }
                        else if (_pictureFrames.TryGetValue(obj.ObjectPath, out PictureFrameDoorInterface? pf) && pf != null)
                        {
                            PictureFrameToggle?.Invoke(pf, null);
                        }
                        else if (_lightCodeDoors.TryGetValue(obj.ObjectPath, out LightCodeDoor? lcd) && lcd != null)
                        {
                            LightCodeDoorSetActive?.Invoke(lcd, new object[] { obj.StateValue == 1 });
                        }
                        else if (_ghostDoors.TryGetValue(obj.ObjectPath, out AbstractGhostDoorInterface? ghostDoor) && ghostDoor != null)
                        {
                            ghostDoor.SetStartingPosition(obj.StateValue == 1);
                        }
                        break;

                    case WorldObjectKind.NomaiSlot:
                        if (_slots.TryGetValue(obj.ObjectPath, out NomaiInterfaceSlot? slot) && slot != null)
                        {
                            if (obj.StateValue == 1 && !string.IsNullOrEmpty(obj.TargetPath) &&
                                _orbs.TryGetValue(obj.TargetPath, out NomaiInterfaceOrb? orb) && orb != null)
                            {
                                if (!slot.IsActivated() || slot.GetOccupyingInterfaceOrb() != orb)
                                    orb.SetOrbPosition(slot.transform.position);
                            }
                        }
                        break;

                    case WorldObjectKind.Campfire:
                        if (_campfires.TryGetValue(obj.ObjectPath, out Campfire? cf) && cf != null)
                        {
                            var targetState = (Campfire.State)obj.StateValue;
                            if (cf.GetState() != targetState)
                                cf.SetState(targetState, true);
                        }
                        break;

                    case WorldObjectKind.Elevator:
                        if (_elevators.TryGetValue(obj.ObjectPath, out CageElevator? elev) && elev != null)
                        {
                            elev.GoToDestination(obj.StateValue);
                        }
                        break;

                    case WorldObjectKind.DreamCandle:
                        if (_candles.TryGetValue(obj.ObjectPath, out DreamCandle? candle) && candle != null)
                        {
                            candle.SetLit(obj.StateValue == 1, playAudio: !obj.Immediate, instant: obj.Immediate);
                        }
                        break;

                    case WorldObjectKind.GhostDoor:
                        if (_ghostDoors.TryGetValue(obj.ObjectPath, out AbstractGhostDoorInterface? gd) && gd != null)
                        {
                            gd.SetStartingPosition(obj.StateValue == 1);
                        }
                        break;

                    case WorldObjectKind.RaftCarrier:
                        if (_raftCarriers.TryGetValue(obj.ObjectPath, out RaftCarrier? carrier) && carrier != null)
                        {
                            GameObject? targetObj = null;
                            if (!string.IsNullOrEmpty(obj.TargetPath))
                            {
                                if (_rafts.TryGetValue(obj.TargetPath, out RaftController? r) && r != null)
                                    targetObj = r.gameObject;
                                else
                                    targetObj = GameObject.Find(obj.TargetPath);
                            }
                            if (targetObj != null)
                            {
                                typeof(RaftCarrier).GetMethod("OnEntry", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)?.Invoke(carrier, new object[] { targetObj });
                            }
                        }
                        break;

                    case WorldObjectKind.DreamObjectProjector:
                        if (_dreamProjectors.TryGetValue(obj.ObjectPath, out DreamObjectProjector? proj) && proj != null)
                        {
                            bool targetLit = obj.StateValue == 1;
                            if (proj.isLit != targetLit)
                            {
                                proj.SetLit(targetLit);
                            }
                        }
                        break;
                }
            });
        }

        public static void ApplyItemSocketSync(ItemSocketSyncPacket sync)
        {
            if (sync == null || string.IsNullOrEmpty(sync.SocketPath))
                return;

            if (!_cachesBuilt)
                RebuildWorldCaches();

            RunSuppressed(() =>
            {
                if (_itemSockets.TryGetValue(sync.SocketPath, out OWItemSocket? socket) && socket != null)
                {
                    if (sync.IsSocketed)
                    {
                        if (!string.IsNullOrEmpty(sync.ItemPath) && _items.TryGetValue(sync.ItemPath, out OWItem? item) && item != null)
                        {
                            if (socket.GetSocketedItem() != item)
                            {
                                socket.PlaceIntoSocket(item);
                            }
                        }
                    }
                    else
                    {
                        if (socket.IsSocketOccupied())
                        {
                            socket.RemoveFromSocket();
                        }
                    }
                }
            });
        }

        public static void ApplyRaftSync(RaftSyncPacket sync)
        {
            if (sync == null || string.IsNullOrEmpty(sync.RaftPath))
                return;

            if (!_cachesBuilt)
                RebuildWorldCaches();

            if (_rafts.TryGetValue(sync.RaftPath, out RaftController? raft) && raft != null)
            {
                // Disable local river forces so local simulation does not fight remote updates
                var forceApplier = raft.GetComponent<ForceApplier>();
                if (forceApplier != null && forceApplier.GetApplyForces())
                {
                    forceApplier.SetApplyForces(false);
                }

                // If local player is driving this raft, do not overwrite from remote
                if (raft.IsPlayerRiding(false))
                    return;

                var body = raft.GetBody();
                if (body != null)
                {
                    var refBody = AstroSyncHelper.ResolveReference(sync.RefBodyId);
                    if (refBody != null)
                    {
                        Vector3 lp = new Vector3(sync.Position.X, sync.Position.Y, sync.Position.Z);
                        Quaternion lr = new Quaternion(sync.Rotation.X, sync.Rotation.Y, sync.Rotation.Z, sync.Rotation.W);
                        Vector3 lv = new Vector3(sync.Velocity.X, sync.Velocity.Y, sync.Velocity.Z);

                        if (AstroSyncHelper.TryToWorld(sync.RefBodyId, lp, lr, out Vector3 worldPos, out Quaternion worldRot))
                        {
                            Vector3 worldVel = AstroSyncHelper.ToWorldVelocity(refBody, lv);

                            // Check if local player is standing/riding on this raft
                            OWRigidbody? playerBody = Locator.GetPlayerBody();
                            var pcc = Locator.GetPlayerTransform()?.GetComponent<PlayerCharacterController>();
                            bool playerOnRaft = playerBody != null &&
                                ((pcc != null && pcc.GetGroundBody() == body) || (playerBody.GetPosition() - body.GetPosition()).sqrMagnitude < 25f);

                            Vector3 relPos = Vector3.zero;
                            Quaternion relRot = Quaternion.identity;
                            if (playerOnRaft && playerBody != null)
                            {
                                relPos = raft.transform.InverseTransformPoint(playerBody.GetPosition());
                                relRot = Quaternion.Inverse(raft.transform.rotation) * playerBody.GetRotation();
                            }

                            body.WarpToPositionRotation(worldPos, worldRot);
                            body.SetVelocity(worldVel);

                            // Re-anchor player at relative deck offset in the same frame to prevent ground detachment
                            if (playerOnRaft && playerBody != null)
                            {
                                playerBody.WarpToPositionRotation(raft.transform.TransformPoint(relPos), raft.transform.rotation * relRot);
                                playerBody.SetVelocity(worldVel);
                                Physics.SyncTransforms();
                            }
                        }
                    }
                }
            }
        }

        public static void PostNotification(string text, float duration = 4f)
        {
            try
            {
                NotificationManager.SharedInstance?.PostNotification(
                    new NotificationData(NotificationTarget.Player, text, duration, true),
                    false);
            }
            catch { }
        }

        private static void HandleSlotActivated(NomaiInterfaceSlot slot)
        {
            if (SuppressNetworkSend || slot == null || !slot.gameObject.scene.IsValid())
                return;

            NomaiInterfaceOrb? orb = slot.GetOccupyingInterfaceOrb();
            if (orb == null)
                return;

            OnLocalWorldObjectChanged?.Invoke(new WorldObjectStatePacket
            {
                Kind = WorldObjectKind.NomaiSlot,
                ObjectPath = GetTransformPath(slot.transform),
                TargetPath = GetTransformPath(orb.transform),
                StateValue = 1,
                Immediate = false
            });
        }

        private static void HandleSlotDeactivated(NomaiInterfaceSlot slot)
        {
            if (SuppressNetworkSend || slot == null || !slot.gameObject.scene.IsValid())
                return;

            OnLocalWorldObjectChanged?.Invoke(new WorldObjectStatePacket
            {
                Kind = WorldObjectKind.NomaiSlot,
                ObjectPath = GetTransformPath(slot.transform),
                StateValue = 0,
                Immediate = false
            });
        }

        private static void HandleGhostDoorOpen()
        {
            // Fallback handled by individual sender if needed or via patched event
        }

        private static void HandleGhostDoorClose()
        {
        }

        // ── Harmony Patches ────────────────────────────────────────────────────

        [HarmonyPatch(typeof(ImpactSensor), "OnCollisionEnter")]
        private static class ImpactSensorCollisionPatch
        {
            private static bool Prefix()
            {
                if (_warpInvincibleTimer > 0f)
                    return false;
                return true;
            }
        }

        [HarmonyPatch(typeof(DeathManager), nameof(DeathManager.KillPlayer))]
        private static class DeathManagerKillPatch
        {
            private static bool Prefix(DeathType deathType)
            {
                if (_warpInvincibleTimer > 0f && (deathType == DeathType.Impact || deathType == DeathType.Default || deathType == DeathType.Crushed))
                    return false;
                return true;
            }
        }

        [HarmonyPatch(typeof(ShipLogManager), nameof(ShipLogManager.RevealFact))]
        private static class ShipLogRevealPatch
        {
            private static void Postfix(string id, bool __result)
            {
                if (!SuppressNetworkSend && __result && !string.IsNullOrEmpty(id))
                    OnLocalFactRevealed?.Invoke(id);
            }
        }

        private static void NotifyDoor(AbstractDoor door, int state)
        {
            if (!SuppressNetworkSend && door != null && door.gameObject.scene.IsValid())
            {
                OnLocalWorldObjectChanged?.Invoke(new WorldObjectStatePacket
                {
                    Kind = WorldObjectKind.Door,
                    ObjectPath = GetTransformPath(door.transform),
                    StateValue = state
                });
            }
        }

        private static void NotifyObject(Component comp, WorldObjectKind kind, int state)
        {
            if (!SuppressNetworkSend && comp != null && comp.gameObject.scene.IsValid())
            {
                OnLocalWorldObjectChanged?.Invoke(new WorldObjectStatePacket
                {
                    Kind = kind,
                    ObjectPath = GetTransformPath(comp.transform),
                    StateValue = state
                });
            }
        }

        [HarmonyPatch(typeof(SlidingDoor), nameof(SlidingDoor.Open))]
        private static class SlidingDoorOpenPatch
        {
            private static void Postfix(SlidingDoor __instance) => NotifyDoor(__instance, 1);
        }

        [HarmonyPatch(typeof(SlidingDoor), nameof(SlidingDoor.Close))]
        private static class SlidingDoorClosePatch
        {
            private static void Postfix(SlidingDoor __instance) => NotifyDoor(__instance, 0);
        }

        [HarmonyPatch(typeof(RotatingDoor), nameof(RotatingDoor.Open))]
        private static class RotatingDoorOpenPatch
        {
            private static void Postfix(RotatingDoor __instance) => NotifyDoor(__instance, 1);
        }

        [HarmonyPatch(typeof(RotatingDoor), nameof(RotatingDoor.Close))]
        private static class RotatingDoorClosePatch
        {
            private static void Postfix(RotatingDoor __instance) => NotifyDoor(__instance, 0);
        }

        [HarmonyPatch(typeof(RotatingDoubleDoor), nameof(RotatingDoubleDoor.Open))]
        private static class RotatingDoubleDoorOpenPatch
        {
            private static void Postfix(RotatingDoubleDoor __instance) => NotifyDoor(__instance, 1);
        }

        [HarmonyPatch(typeof(RotatingDoubleDoor), nameof(RotatingDoubleDoor.Close))]
        private static class RotatingDoubleDoorClosePatch
        {
            private static void Postfix(RotatingDoubleDoor __instance) => NotifyDoor(__instance, 0);
        }

        [HarmonyPatch(typeof(GhostAirlock), "OnOpen")]
        private static class GhostAirlockOpenPatch
        {
            private static void Postfix(GhostAirlock __instance) => NotifyObject(__instance, WorldObjectKind.Door, 1);
        }

        [HarmonyPatch(typeof(GhostAirlock), "OnClose")]
        private static class GhostAirlockClosePatch
        {
            private static void Postfix(GhostAirlock __instance) => NotifyObject(__instance, WorldObjectKind.Door, 0);
        }

        [HarmonyPatch(typeof(PictureFrameDoorInterface), "ToggleOpenState")]
        private static class PictureFrameDoorPatch
        {
            private static void Postfix(PictureFrameDoorInterface __instance) => NotifyObject(__instance, WorldObjectKind.Door, 1);
        }

        [HarmonyPatch(typeof(AbstractGhostDoorInterface), "CallOpenEvent")]
        private static class GhostDoorCallOpenPatch
        {
            private static void Postfix(AbstractGhostDoorInterface __instance) => NotifyObject(__instance, WorldObjectKind.GhostDoor, 1);
        }

        [HarmonyPatch(typeof(AbstractGhostDoorInterface), "CallCloseEvent")]
        private static class GhostDoorCallClosePatch
        {
            private static void Postfix(AbstractGhostDoorInterface __instance) => NotifyObject(__instance, WorldObjectKind.GhostDoor, 0);
        }

        [HarmonyPatch(typeof(LightCodeDoor), "SetActive")]
        private static class LightCodeDoorSetActivePatch
        {
            private static void Postfix(LightCodeDoor __instance, bool toSetTo) => NotifyObject(__instance, WorldObjectKind.Door, toSetTo ? 1 : 0);
        }

        [HarmonyPatch(typeof(Campfire), nameof(Campfire.SetState))]
        private static class CampfireSetStatePatch
        {
            private static void Postfix(Campfire __instance, Campfire.State newState)
            {
                if (!SuppressNetworkSend && __instance != null && __instance.gameObject.scene.IsValid())
                {
                    OnLocalWorldObjectChanged?.Invoke(new WorldObjectStatePacket
                    {
                        Kind = WorldObjectKind.Campfire,
                        ObjectPath = GetTransformPath(__instance.transform),
                        StateValue = (int)newState
                    });
                }
            }
        }

        [HarmonyPatch(typeof(CageElevator), "GoToFloor")]
        private static class ElevatorGoToFloorPatch
        {
            private static void Postfix(CageElevator __instance, int __0)
            {
                if (!SuppressNetworkSend && __instance != null && __instance.gameObject.scene.IsValid())
                {
                    OnLocalWorldObjectChanged?.Invoke(new WorldObjectStatePacket
                    {
                        Kind = WorldObjectKind.Elevator,
                        ObjectPath = GetTransformPath(__instance.transform),
                        StateValue = __0
                    });
                }
            }
        }

        [HarmonyPatch(typeof(DreamCandle), nameof(DreamCandle.SetLit), new Type[] { typeof(bool), typeof(bool), typeof(bool) })]
        private static class DreamCandleSetLitPatch
        {
            private static void Postfix(DreamCandle __instance, bool lit)
            {
                if (!SuppressNetworkSend && __instance != null && __instance.gameObject.scene.IsValid())
                {
                    OnLocalWorldObjectChanged?.Invoke(new WorldObjectStatePacket
                    {
                        Kind = WorldObjectKind.DreamCandle,
                        ObjectPath = GetTransformPath(__instance.transform),
                        StateValue = lit ? 1 : 0
                    });
                }
            }
        }

        [HarmonyPatch(typeof(DreamObjectProjector), nameof(DreamObjectProjector.SetLit))]
        private static class DreamObjectProjectorSetLitPatch
        {
            private static void Postfix(DreamObjectProjector __instance, bool lit)
            {
                if (!SuppressNetworkSend && __instance != null && __instance.gameObject.scene.IsValid())
                {
                    OnLocalWorldObjectChanged?.Invoke(new WorldObjectStatePacket
                    {
                        Kind = WorldObjectKind.DreamObjectProjector,
                        ObjectPath = GetTransformPath(__instance.transform),
                        StateValue = lit ? 1 : 0
                    });
                }
            }
        }

        [HarmonyPatch(typeof(RaftCarrier), "OnEntry")]
        private static class RaftCarrierOnEntryPatch
        {
            private static void Postfix(RaftCarrier __instance, GameObject hitObj)
            {
                if (!SuppressNetworkSend && __instance != null && __instance.gameObject.scene.IsValid())
                {
                    var raftTf = hitObj != null ? hitObj.transform : null;
                    string raftPath = raftTf != null ? GetTransformPath(raftTf) : string.Empty;
                    OnLocalWorldObjectChanged?.Invoke(new WorldObjectStatePacket
                    {
                        Kind = WorldObjectKind.RaftCarrier,
                        ObjectPath = GetTransformPath(__instance.transform),
                        TargetPath = raftPath,
                        StateValue = 1
                    });
                }
            }
        }

        [HarmonyPatch(typeof(OWItemSocket), nameof(OWItemSocket.PlaceIntoSocket))]
        private static class ItemSocketPlacePatch
        {
            private static void Postfix(OWItemSocket __instance, OWItem item, bool __result)
            {
                if (!SuppressNetworkSend && __result && __instance != null && item != null && __instance.gameObject.scene.IsValid())
                {
                    OnLocalItemSocketChanged?.Invoke(new ItemSocketSyncPacket
                    {
                        SocketPath = GetTransformPath(__instance.transform),
                        ItemPath = GetTransformPath(item.transform),
                        IsSocketed = true
                    });
                }
            }
        }

        [HarmonyPatch(typeof(OWItemSocket), nameof(OWItemSocket.RemoveFromSocket))]
        private static class ItemSocketRemovePatch
        {
            private static void Postfix(OWItemSocket __instance, OWItem __result)
            {
                if (!SuppressNetworkSend && __result != null && __instance != null && __instance.gameObject.scene.IsValid())
                {
                    OnLocalItemSocketChanged?.Invoke(new ItemSocketSyncPacket
                    {
                        SocketPath = GetTransformPath(__instance.transform),
                        ItemPath = GetTransformPath(__result.transform),
                        IsSocketed = false
                    });
                }
            }
        }

        [HarmonyPatch(typeof(TimeLoop), nameof(TimeLoop.RestartTimeLoop))]
        private static class RestartTimeLoopPatch
        {
            private static void Postfix()
            {
                if (!SuppressNetworkSend)
                    OnLocalLoopRestarted?.Invoke();
            }
        }
    }
}
