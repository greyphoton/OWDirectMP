using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using OWDirectMP.Shared;
using OWML.Common;
using OWML.ModHelper;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OWDirectMP.Mod
{
    public sealed class OWDirectMPMod : ModBehaviour
    {
        private readonly NetClient _netClient = new NetClient();
        private readonly Dictionary<uint, RemotePlayerProxy> _proxies = new Dictionary<uint, RemotePlayerProxy>();

        private GameObject? _uiRoot;
        private MPMenuUI? _menuUI;

        private string _serverIp = "127.0.0.1";
        private int _serverPort = ProtocolConstants.DefaultPort;
        private string _playerName = "Hatchling";
        private Key _toggleKey = Key.F8;
        private bool _autoConnect;
        private bool _syncTimeLoop = true;
        private bool _syncShipLog = true;
        private bool _sharedLoopReset = true;

        private float _sendAccumulator;
        private float _uiRefreshAccumulator;
        private float _lastAidShareTime = -10f;
        private bool _wasLocalProbeLaunched;
        private bool _inPlayableScene;
        private JetpackThrusterModel? _cachedJetpack;
        private ShipThrusterModel? _cachedShipThruster;

        private bool _isPassenger;
        private uint _hostShipPlayerId;
        private Vector3 _passengerLocalSeatPos = new Vector3(0.6f, 0.2f, -0.8f);

        private void Start()
        {
            Application.runInBackground = true;
            ModHelper.Console.WriteLine($"[OWDirectMP] Loaded v{ModHelper.Manifest.Version} (Shared World TCP)", MessageType.Success);

            SharedWorldManager.EnsureHarmonyPatched();
            SharedWorldManager.OnLocalFactRevealed += HandleLocalFactRevealed;
            SharedWorldManager.OnLocalWorldObjectChanged += HandleLocalWorldObjectChanged;
            SharedWorldManager.OnLocalItemSocketChanged += HandleLocalItemSocketChanged;
            SharedWorldManager.OnLocalLoopRestarted += HandleLocalLoopRestarted;

            Configure(ModHelper.Config);
            LoadManager.OnCompleteSceneLoad += OnSceneLoaded;

            OWScene current = LoadManager.GetCurrentScene();
            if (IsPlayableScene(current))
                OnSceneLoaded(OWScene.None, current);
        }

        public override void Configure(IModConfig config)
        {
            _serverIp = (config.GetSettingsValue<string>("serverIp") ?? "127.0.0.1").Trim();
            if (string.IsNullOrEmpty(_serverIp)) _serverIp = "127.0.0.1";

            int port = config.GetSettingsValue<int>("serverPort");
            _serverPort = (port >= 1 && port <= 65535) ? port : ProtocolConstants.DefaultPort;

            _playerName = (config.GetSettingsValue<string>("playerName") ?? "Hatchling").Trim();
            if (string.IsNullOrEmpty(_playerName)) _playerName = "Hatchling";

            string keyName = config.GetSettingsValue<string>("toggleMenuKey") ?? "F8";
            if (!Enum.TryParse(keyName, true, out Key parsedKey) || parsedKey == Key.None)
                parsedKey = Key.F8;
            _toggleKey = parsedKey;

            _autoConnect = config.GetSettingsValue<bool>("autoConnect");
            _syncTimeLoop = config.GetSettingsValue<bool>("syncTimeLoop");
            _syncShipLog = config.GetSettingsValue<bool>("syncShipLog");
            _sharedLoopReset = config.GetSettingsValue<bool>("sharedLoopReset");

            if (_menuUI != null)
                _menuUI.Configure(_serverIp, _serverPort, _playerName, _toggleKey);
        }

        private static bool IsPlayableScene(OWScene scene)
        {
            return scene == OWScene.SolarSystem || scene == OWScene.EyeOfTheUniverse;
        }

        private void OnSceneLoaded(OWScene oldScene, OWScene newScene)
        {
            _cachedJetpack = null;
            _cachedShipThruster = null;
            _wasLocalProbeLaunched = false;

            if (IsPlayableScene(newScene))
            {
                _inPlayableScene = true;
                _isPassenger = false;
                _hostShipPlayerId = 0;
                if (_menuUI != null)
                    _menuUI.IsPassengerMode = false;

                EnsureUI();
                AstroSyncHelper.RefreshCache();
                try
                {
                    SharedWorldManager.RebuildWorldCaches();
                }
                catch (Exception ex)
                {
                    ModHelper.Console.WriteLine($"[OWDirectMP] RebuildWorldCaches warning: {ex.Message}", MessageType.Warning);
                }
                ModelTemplateCache.EnsureTemplates(LogInfo);

                if (_autoConnect && !_netClient.IsConnected)
                {
                    ConnectToServer(_serverIp, _serverPort, _playerName);
                }
            }
            else
            {
                _inPlayableScene = false;
                _isPassenger = false;
                _hostShipPlayerId = 0;
                AstroSyncHelper.ClearCache();
                SharedWorldManager.ClearCaches();
                SharedWorldManager.ClearLoopState();
                ClearAllProxies();
                ModelTemplateCache.Clear();
                if (_netClient.IsConnected)
                    _netClient.Disconnect("Left solar system");
                DestroyUI();
            }
        }

        private void EnsureUI()
        {
            if (_uiRoot != null)
                return;

            _uiRoot = new GameObject("OWDirectMP_UI");
            DontDestroyOnLoad(_uiRoot);
            _menuUI = _uiRoot.AddComponent<MPMenuUI>();
            _menuUI.Configure(_serverIp, _serverPort, _playerName, _toggleKey);

            _menuUI.OnConnectClicked += ConnectToServer;
            _menuUI.OnDisconnectClicked += () => _netClient.Disconnect("User disconnected");
            _menuUI.OnSendChat += SendChat;
            _menuUI.OnSyncLoopClicked += PushLoopSyncToServer;
            _menuUI.OnWarpToFriendClicked += () => WarpToFriend(toShip: false);
            _menuUI.OnBoardFriendShipClicked += EnterPassengerMode;
            _menuUI.OnExitPassengerShipClicked += ExitPassengerShip;
            _menuUI.OnSharedLoopRestartClicked += TriggerSharedLoopRestart;
        }

        private void DestroyUI()
        {
            if (_uiRoot != null)
            {
                Destroy(_uiRoot);
                _uiRoot = null;
                _menuUI = null;
            }
        }

        private void ConnectToServer(string ip, int port, string name)
        {
            _serverIp = ip;
            _serverPort = port;
            _playerName = name;

            _menuUI?.AddChatLine($"Connecting to {ip}:{port} as '{name}'...");
            _netClient.Connect(ip, port, name);
            RefreshPlayerListUI();
        }

        private void SendChat(string text)
        {
            if (!_netClient.IsJoined)
            {
                _menuUI?.AddChatLine("[Local] Not connected to a server.");
                return;
            }

            _netClient.Send(PacketSerializer.SerializeChatMessage(new ChatMessagePacket
            {
                PlayerId = _netClient.LocalPlayerId,
                SenderName = _playerName,
                Text = text
            }));
        }

        private void PushLoopSyncToServer()
        {
            if (!_netClient.IsJoined)
            {
                _menuUI?.AddChatLine("[Local] Connect to a server first.");
                return;
            }

            float elapsed = TimeLoop.GetSecondsElapsed();
            int count = TimeLoop.GetLoopCount();
            _netClient.Send(PacketSerializer.SerializeTimeLoopSync(new TimeLoopSyncPacket
            {
                ElapsedSeconds = elapsed,
                LoopCount = count,
                ForceRestart = false
            }));
            _menuUI?.AddChatLine($"[Local] Pushed loop sync (elapsed={elapsed:0.1}s, loop #{count}).");
        }

        private void LogInfo(string msg) => ModHelper.Console.WriteLine(msg, MessageType.Info);

        private void HandleLocalFactRevealed(string factId)
        {
            if (!_netClient.IsJoined || !_syncShipLog)
                return;

            _netClient.Send(PacketSerializer.SerializeShipLogFactRevealed(new ShipLogFactRevealedPacket
            {
                FactIds = new List<string> { factId },
                ShowNotification = true
            }));
        }

        private void HandleLocalWorldObjectChanged(WorldObjectStatePacket pkt)
        {
            if (!_netClient.IsJoined)
                return;

            _netClient.Send(PacketSerializer.SerializeWorldObjectState(pkt));
        }

        private void HandleLocalItemSocketChanged(ItemSocketSyncPacket pkt)
        {
            if (!_netClient.IsJoined)
                return;

            _netClient.Send(PacketSerializer.SerializeItemSocketSync(pkt));
        }

        private void HandleLocalLoopRestarted()
        {
            if (!_netClient.IsJoined || !_sharedLoopReset)
                return;

            _netClient.Send(PacketSerializer.SerializePlayerAction(new PlayerActionPacket
            {
                SourcePlayerId = _netClient.LocalPlayerId,
                ActionType = PlayerActionType.SharedLoopRestart,
                Message = _playerName
            }));
        }

        private void TriggerSharedLoopRestart()
        {
            if (_netClient.IsJoined && _sharedLoopReset)
            {
                _netClient.Send(PacketSerializer.SerializePlayerAction(new PlayerActionPacket
                {
                    SourcePlayerId = _netClient.LocalPlayerId,
                    ActionType = PlayerActionType.SharedLoopRestart,
                    Message = _playerName
                }));
            }

            _menuUI?.SetMenuOpen(false);
            SharedWorldManager.RunSuppressed(() =>
            {
                if (TimeLoop.IsTimeLoopEnabled())
                    TimeLoop.RestartTimeLoop();
            });
        }

        private void WarpToFriend(bool toShip)
        {
            if (!_netClient.IsJoined || _proxies.Count == 0)
            {
                _menuUI?.AddChatLine("[Local] No connected friends to warp to.");
                return;
            }

            if (PlayerState.IsDead())
            {
                _menuUI?.AddChatLine("[Local] Cannot warp while dead.");
                return;
            }

            OWRigidbody? localBody = Locator.GetPlayerBody();
            if (localBody == null)
                return;

            foreach (var proxy in _proxies.Values)
            {
                Vector3 targetPos;
                Quaternion targetRot;
                int refId;
                bool ok = toShip
                    ? proxy.TryGetShipWorldLocation(out targetPos, out targetRot, out refId)
                    : proxy.TryGetPlayerWorldLocation(out targetPos, out targetRot, out refId);

                if (!ok && toShip)
                    ok = proxy.TryGetPlayerWorldLocation(out targetPos, out targetRot, out refId);

                // Wait until position & rotation are initialized properly
                if (!ok || refId <= 1 || targetPos.sqrMagnitude <= 100f)
                    continue;

                // Close menu BEFORE exiting ship/consoles so RestorePreviousInputs() pops KeyboardInput cleanly first
                _menuUI?.SetMenuOpen(false);
                if (_isPassenger || SharedWorldManager.IsBuckledToSharedShip)
                    ExitPassengerShip();
                ExitLocalShipAndConsoles();

                AstroObject? refAstro = AstroSyncHelper.ResolveReference(refId);
                Vector3 up = (targetRot * Vector3.up).normalized;
                if (up.sqrMagnitude < 0.1f) up = Vector3.up;
                Vector3 destPos = toShip ? targetPos + up * 4.5f : targetPos + up * 0.2f;

                if (toShip)
                {
                    int groundMask = LayerMask.GetMask("Default", "Terrain");
                    if (groundMask == 0) groundMask = 1;
                    if (Physics.Raycast(destPos + up * 4f, -up, out RaycastHit hit, 8f, groundMask))
                    {
                        destPos = hit.point + up * 1.5f;
                    }
                }

                Vector3 matchVel = toShip ? proxy.GetShipWorldVelocity() : proxy.GetPlayerWorldVelocity();
                if (matchVel.sqrMagnitude < 0.01f && refAstro != null && refAstro.GetOWRigidbody() != null)
                {
                    matchVel = refAstro.GetOWRigidbody().GetPointVelocity(destPos);
                }

                SharedWorldManager.SetWarpInvincible(2.5f);
                SyncEnvironmentPreWarp(refAstro, destPos);

                localBody.WarpToPositionRotation(destPos, targetRot);
                localBody.SetVelocity(matchVel);
                Physics.SyncTransforms();

                SyncEnvironmentPostWarp(localBody, refAstro, destPos, targetRot, matchVel);
                Physics.SyncTransforms();
                SharedWorldManager.ReapplyKnownStates();
                SharedWorldManager.EnsureGameplayInputAndCameraReady(restoreCharacterMovement: true);

                string label = toShip ? $"{proxy.PlayerName}'s ship" : proxy.PlayerName;
                _menuUI?.AddChatLine($"[Local] Warped to {label}.");
                SharedWorldManager.PostNotification($"WARPED TO {label.ToUpperInvariant()}");
                return;
            }

            _menuUI?.AddChatLine("[Local] Waiting for friend position data...");
        }

        private static void AddPlayerDetectorsToVolume(OWTriggerVolume? volume, GameObject? playerDet, GameObject? camDet)
        {
            if (volume == null)
                return;
            if (playerDet != null)
                volume.AddObjectToVolume(playerDet);
            if (camDet != null)
                volume.AddObjectToVolume(camDet);
        }

        private void SyncEnvironmentPreWarp(AstroObject? refAstro, Vector3 destPos)
        {
            bool targetInDream = refAstro != null && refAstro.GetAstroObjectName() == AstroObject.Name.DreamWorld;
            DreamWorldController? dwc = Locator.GetDreamWorldController();

            if (targetInDream)
            {
                if (dwc != null && !PlayerState.InDreamWorld())
                {
                    DreamArrivalPoint? nearestArrival = FindNearestDreamArrivalPoint(destPos);
                    if (nearestArrival != null)
                    {
                        try
                        {
                            dwc.SpawnInDreamWorld(nearestArrival.GetLocation(), nearestArrival);
                        }
                        catch (Exception ex)
                        {
                            ModHelper.Console.WriteLine($"[OWDirectMP] SpawnInDreamWorld warning: {ex.Message}", MessageType.Warning);
                        }
                    }
                }
            }
            else if (PlayerState.InDreamWorld() && dwc != null)
            {
                try
                {
                    SharedWorldManager.CompleteDreamExitImmediately(dwc);
                }
                catch (Exception ex)
                {
                    ModHelper.Console.WriteLine($"[OWDirectMP] ExitDreamWorld warning: {ex.Message}", MessageType.Warning);
                }
            }

            if (refAstro != null)
            {
                foreach (var sector in refAstro.GetComponentsInChildren<Sector>(true))
                {
                    if (sector != null && !sector.enabled)
                        sector.enabled = true;
                }
            }
        }

        private void SyncEnvironmentPostWarp(OWRigidbody localBody, AstroObject? refAstro, Vector3 destPos, Quaternion targetRot, Vector3 matchVel)
        {
            if (refAstro == null)
                return;

            GameObject? playerDet = Locator.GetPlayerDetector();
            GameObject? camDet = Locator.GetPlayerCameraDetector();
            AstroObject.Name astroName = refAstro.GetAstroObjectName();

            if (astroName == AstroObject.Name.DreamWorld)
            {
                DreamWorldController? dwc = Locator.GetDreamWorldController();
                DreamArrivalPoint? nearestArrival = FindNearestDreamArrivalPoint(destPos);
                if (dwc != null)
                {
                    var dwSector = AccessTools.Field(typeof(DreamWorldController), "_dreamWorldSector")?.GetValue(dwc) as Sector;
                    var dwVolume = AccessTools.Field(typeof(DreamWorldController), "_dreamWorldVolume")?.GetValue(dwc) as OWTriggerVolume;
                    AddPlayerDetectorsToVolume(dwSector?.GetTriggerVolume(), playerDet, camDet);
                    AddPlayerDetectorsToVolume(dwVolume, playerDet, camDet);

                    if (nearestArrival != null)
                    {
                        try
                        {
                            nearestArrival.OnEnterDreamWorld(dwc.GetPlayerLantern());
                        }
                        catch (Exception ex)
                        {
                            ModHelper.Console.WriteLine($"[OWDirectMP] Arrival OnEnterDreamWorld warning: {ex.Message}", MessageType.Warning);
                        }

                        AddPlayerDetectorsToVolume(nearestArrival.GetSector()?.GetTriggerVolume(), playerDet, camDet);
                        var entryVols = AccessTools.Field(typeof(DreamArrivalPoint), "_entrywayVolumes")?.GetValue(nearestArrival) as OWTriggerVolume[];
                        if (entryVols != null)
                        {
                            foreach (var v in entryVols)
                                AddPlayerDetectorsToVolume(v, playerDet, camDet);
                        }
                    }

                    // Restore exact target destination after SpawnInDreamWorld/OnEnterDreamWorld
                    localBody.SetPosition(destPos);
                    localBody.SetRotation(targetRot);
                    localBody.SetVelocity(matchVel);
                }
                return;
            }

            AddPlayerDetectorsToVolume(refAstro.GetRootSector()?.GetTriggerVolume(), playerDet, camDet);

            if (astroName == AstroObject.Name.RingWorld)
            {
                CloakFieldController? cfc = Locator.GetCloakFieldController();
                if (cfc != null)
                {
                    var cloakVol = AccessTools.Field(typeof(CloakFieldController), "_cloakSphereVolume")?.GetValue(cfc) as OWTriggerVolume;
                    AddPlayerDetectorsToVolume(cloakVol, playerDet, camDet);
                }

                RingWorldController? rwc = Locator.GetRingWorldController();
                OWRingRiverCollider? riverCol = refAstro.GetComponentInChildren<OWRingRiverCollider>(true);
                bool insideHabitat = false;
                if (riverCol != null)
                {
                    Vector3 lp = riverCol.transform.InverseTransformPoint(destPos);
                    float radialDist = Mathf.Sqrt(lp.x * lp.x + lp.z * lp.z);
                    insideHabitat = Mathf.Abs(lp.y) < 340f && radialDist < 420f;
                }
                else if (rwc != null)
                {
                    insideHabitat = Vector3.Distance(destPos, refAstro.transform.position) < 420f;
                }

                if (insideHabitat && rwc != null)
                {
                    try
                    {
                        rwc.OnExitDreamWorld();
                    }
                    catch (Exception ex)
                    {
                        ModHelper.Console.WriteLine($"[OWDirectMP] RingWorld OnExitDreamWorld warning: {ex.Message}", MessageType.Warning);
                    }

                    var insideVol = AccessTools.Field(typeof(RingWorldController), "_insideRingWorldVolume")?.GetValue(rwc) as OWTriggerVolume;
                    AddPlayerDetectorsToVolume(insideVol, playerDet, camDet);

                    foreach (var sector in refAstro.GetComponentsInChildren<Sector>(true))
                    {
                        if (sector == null)
                            continue;
                        if (sector.GetName() == Sector.Name.InvisiblePlanet)
                        {
                            sector.enabled = true;
                            AddPlayerDetectorsToVolume(sector.GetTriggerVolume(), playerDet, camDet);
                        }
                    }

                    foreach (var campfire in refAstro.GetComponentsInChildren<DreamCampfire>(true))
                    {
                        if (campfire != null && Vector3.Distance(campfire.transform.position, destPos) < 35f)
                        {
                            try { campfire.OnExitDreamWorld(); } catch { }
                        }
                    }
                }
            }
        }

        private static DreamArrivalPoint? FindNearestDreamArrivalPoint(Vector3 destPos)
        {
            DreamArrivalPoint? nearest = null;
            float bestDistSq = float.MaxValue;
            foreach (var arrival in Resources.FindObjectsOfTypeAll<DreamArrivalPoint>())
            {
                if (arrival == null || !arrival.gameObject.scene.IsValid())
                    continue;
                float dSq = (arrival.transform.position - destPos).sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    nearest = arrival;
                }
            }
            return nearest;
        }

        private void EnterPassengerMode()
        {
            if (!_netClient.IsJoined || _proxies.Count == 0)
            {
                _menuUI?.AddChatLine("[Local] No connected friends to board.");
                return;
            }

            if (PlayerState.IsDead())
            {
                _menuUI?.AddChatLine("[Local] Cannot board while dead.");
                return;
            }

            if (_isPassenger || SharedWorldManager.IsBuckledToSharedShip)
            {
                ExitPassengerShip();
                return;
            }

            OWRigidbody? localBody = Locator.GetPlayerBody();
            OWRigidbody? sharedShip = Locator.GetShipBody();
            if (localBody == null) return;
            if (sharedShip == null)
            {
                _menuUI?.AddChatLine("[Local] Shared ship is unavailable right now.");
                return;
            }

            foreach (var proxy in _proxies.Values)
            {
                // Close menu BEFORE exiting cockpit/attach points so input stack pops KeyboardInput first
                _menuUI?.SetMenuOpen(false);
                if (PlayerState.InDreamWorld())
                    SharedWorldManager.CompleteDreamExitImmediately(Locator.GetDreamWorldController());
                ExitLocalShipAndConsoles();

                SharedWorldManager.EnsureShipUnsuspended(sharedShip);

                // If shared ship exists and friend's ship position is known, sync destination environment/sectors & move ship before buckling
                if (!PlayerState.AtFlightConsole() &&
                    proxy.TryGetShipWorldLocation(out Vector3 remoteShipPos, out Quaternion remoteShipRot, out int shipRefId) &&
                    shipRefId > 1 && remoteShipPos.sqrMagnitude > 100f)
                {
                    AstroObject? shipRefAstro = AstroSyncHelper.ResolveReference(shipRefId);
                    Vector3 shipVel = proxy.GetShipWorldVelocity();
                    if (shipVel.sqrMagnitude < 0.01f && shipRefAstro != null && shipRefAstro.GetOWRigidbody() != null)
                        shipVel = shipRefAstro.GetOWRigidbody().GetPointVelocity(remoteShipPos);

                    bool shipMoved = (sharedShip.GetPosition() - remoteShipPos).sqrMagnitude > 25f;
                    OWRigidbody? curPlayerBody = Locator.GetPlayerBody();
                    bool playerFar = curPlayerBody == null || (curPlayerBody.GetPosition() - remoteShipPos).sqrMagnitude > 100f;

                    if (shipMoved || playerFar)
                    {
                        SharedWorldManager.SetWarpInvincible(2.5f);
                        SharedWorldManager.PostNotification("SYNCING TO FRIEND'S SHIP...", 2f);
                        SyncEnvironmentPreWarp(shipRefAstro, remoteShipPos);

                        if (shipMoved)
                        {
                            sharedShip.SetPosition(remoteShipPos);
                            sharedShip.SetRotation(remoteShipRot);
                            sharedShip.SetVelocity(shipVel);
                            Physics.SyncTransforms();
                        }

                        if (curPlayerBody != null)
                        {
                            Vector3 cabinTarget = sharedShip.transform.TransformPoint(new Vector3(0f, 0.85f, -1.25f));
                            curPlayerBody.WarpToPositionRotation(cabinTarget, sharedShip.GetRotation());
                            curPlayerBody.SetVelocity(shipVel);
                            Physics.SyncTransforms();
                            SyncEnvironmentPostWarp(curPlayerBody, shipRefAstro, cabinTarget, sharedShip.GetRotation(), shipVel);
                            Physics.SyncTransforms();
                            SharedWorldManager.ReapplyKnownStates();
                        }
                    }
                }

                if (SharedWorldManager.ToggleSharedShipBuckle(warpInsideCabin: true))
                {
                    SharedWorldManager.EnsureGameplayInputAndCameraReady(restoreCharacterMovement: false);
                    _isPassenger = true;
                    _hostShipPlayerId = proxy.PlayerId;

                    _netClient.Send(PacketSerializer.SerializePassengerSync(new PassengerSyncPacket
                    {
                        PassengerPlayerId = _netClient.LocalPlayerId,
                        HostShipPlayerId = proxy.PlayerId,
                        IsPassenger = true,
                        LocalSeatPos = new NetVec3(0f, 0.85f, -1.25f)
                    }));

                    if (_menuUI != null)
                    {
                        _menuUI.IsPassengerMode = true;
                        _menuUI.SetProximityPrompt($"[BUCKLED] Riding with {proxy.PlayerName} — Press [B] or [Space] to Unbuckle");
                    }

                    SharedWorldManager.PostNotification($"BOARDED & BUCKLED IN SHIP ({proxy.PlayerName.ToUpperInvariant()})");
                    _menuUI?.AddChatLine($"[Co-op] Boarded shared ship and buckled to floor.");
                    return;
                }
            }

            _menuUI?.AddChatLine("[Local] Shared ship is unavailable right now.");
        }

        private void ExitPassengerShip()
        {
            if (!_isPassenger && !SharedWorldManager.IsBuckledToSharedShip)
                return;

            SharedWorldManager.SetWarpInvincible(1.5f);
            SharedWorldManager.UnbuckleFromSharedShip();

            _isPassenger = false;
            _hostShipPlayerId = 0;

            if (_menuUI != null)
            {
                _menuUI.IsPassengerMode = false;
                _menuUI.SetProximityPrompt(null);
            }

            if (_netClient.IsJoined)
            {
                _netClient.Send(PacketSerializer.SerializePassengerSync(new PassengerSyncPacket
                {
                    PassengerPlayerId = _netClient.LocalPlayerId,
                    HostShipPlayerId = 0,
                    IsPassenger = false
                }));
            }

            SharedWorldManager.PostNotification("UNBUCKLED FROM SHIP FLOOR");
            _menuUI?.AddChatLine("[Co-op] Unbuckled from ship floor.");
        }

        private static void ExitLocalShipAndConsoles()
        {
            try
            {
                if (PlayerState.UsingShipComputer())
                {
                    var shipLogUsingField = AccessTools.Field(typeof(ShipLogController), "_usingShipLog");
                    var exitShipLogMethod = AccessTools.Method(typeof(ShipLogController), "ExitShipComputer");
                    foreach (var log in UnityEngine.Object.FindObjectsOfType<ShipLogController>())
                    {
                        if (log != null && (shipLogUsingField == null || (bool)shipLogUsingField.GetValue(log)))
                        {
                            try { exitShipLogMethod?.Invoke(log, null); } catch { }
                        }
                    }
                }

                if (PlayerState.InMapView())
                {
                    var exitMapViewMethod = AccessTools.Method(typeof(MapController), "ExitMapView");
                    foreach (var map in UnityEngine.Object.FindObjectsOfType<MapController>())
                    {
                        if (map != null)
                        {
                            try { exitMapViewMethod?.Invoke(map, null); } catch { }
                        }
                    }
                }

                var cfRoastingField = AccessTools.Field(typeof(Campfire), "_isPlayerRoasting");
                var cfSleepingField = AccessTools.Field(typeof(Campfire), "_isPlayerSleeping");
                var cfFastFwdField = AccessTools.Field(typeof(Campfire), "_isTimeFastForwarding");
                foreach (var cf in UnityEngine.Object.FindObjectsOfType<Campfire>())
                {
                    if (cf == null)
                        continue;
                    try
                    {
                        if (cfFastFwdField != null && (bool)cfFastFwdField.GetValue(cf))
                            AccessTools.Method(typeof(Campfire), "StopFastForwarding")?.Invoke(cf, null);
                        if (cfSleepingField != null && (bool)cfSleepingField.GetValue(cf))
                            AccessTools.Method(typeof(Campfire), "StopSleeping", new[] { typeof(bool) })?.Invoke(cf, new object[] { true });
                        if (cfRoastingField != null && (bool)cfRoastingField.GetValue(cf))
                            AccessTools.Method(typeof(Campfire), "StopRoasting")?.Invoke(cf, null);
                    }
                    catch { }
                }

                if (OWInput.IsInputMode(InputMode.StationaryProbeLauncher))
                {
                    foreach (var launcher in UnityEngine.Object.FindObjectsOfType<StationaryProbeLauncher>())
                    {
                        if (launcher != null)
                        {
                            try { AccessTools.Method(typeof(StationaryProbeLauncher), "FinishExitSequence")?.Invoke(launcher, null); } catch { }
                        }
                    }
                }

                if (PlayerState.InConversation())
                {
                    var endConvMethod = AccessTools.Method(typeof(CharacterDialogueTree), "EndConversation");
                    foreach (var dlg in UnityEngine.Object.FindObjectsOfType<CharacterDialogueTree>())
                    {
                        if (dlg != null && dlg.enabled)
                        {
                            try { endConvMethod?.Invoke(dlg, null); } catch { }
                        }
                    }
                }

                if (PlayerState.UsingNomaiRemoteCamera() || OWInput.IsInputMode(InputMode.NomaiRemoteCam))
                {
                    var activeField = AccessTools.Field(typeof(NomaiRemoteCameraPlatform), "_active");
                    var slaveField = AccessTools.Field(typeof(NomaiRemoteCameraPlatform), "_slavePlatform");
                    var switchPlayerCamMethod = AccessTools.Method(typeof(NomaiRemoteCameraPlatform), "SwitchToPlayerCamera");
                    foreach (var camPlat in UnityEngine.Object.FindObjectsOfType<NomaiRemoteCameraPlatform>())
                    {
                        if (camPlat == null)
                            continue;
                        bool isActive = activeField != null && (bool)activeField.GetValue(camPlat);
                        if (isActive && slaveField?.GetValue(camPlat) != null)
                        {
                            try { switchPlayerCamMethod?.Invoke(camPlat, null); } catch { }
                        }
                    }
                }

                var cancelProjMethod = AccessTools.Method(typeof(SlideProjector), "CancelInteraction");
                var timeFrozenField = AccessTools.Field(typeof(SlideProjector), "_timeFrozen");
                foreach (var proj in UnityEngine.Object.FindObjectsOfType<SlideProjector>())
                {
                    if (proj != null && timeFrozenField != null && (bool)timeFrozenField.GetValue(proj))
                    {
                        try { cancelProjMethod?.Invoke(proj, null); } catch { }
                    }
                }

                var zoomStateField = AccessTools.Field(typeof(LanternZoomPoint), "_state");
                var cancelZoomMethod = AccessTools.Method(typeof(LanternZoomPoint), "CancelZoom");
                foreach (var zoomPt in UnityEngine.Object.FindObjectsOfType<LanternZoomPoint>())
                {
                    if (zoomPt != null && zoomStateField != null && Convert.ToInt32(zoomStateField.GetValue(zoomPt)) != 0)
                    {
                        try { cancelZoomMethod?.Invoke(zoomPt, null); } catch { }
                    }
                }

                var peepingField = AccessTools.Field(typeof(Peephole), "_peeping");
                var unpeepMethod = AccessTools.Method(typeof(Peephole), "Unpeep");
                foreach (var peep in UnityEngine.Object.FindObjectsOfType<Peephole>())
                {
                    if (peep != null && peepingField != null && (bool)peepingField.GetValue(peep))
                    {
                        try { unpeepMethod?.Invoke(peep, null); } catch { }
                    }
                }

                var ghostAttachedField = AccessTools.Field(typeof(GhostGrabController), "_playerAttached");
                var ghostReleaseMethod = AccessTools.Method(typeof(GhostGrabController), "ReleasePlayer");
                foreach (var grab in UnityEngine.Object.FindObjectsOfType<GhostGrabController>())
                {
                    if (grab != null && ghostAttachedField != null && (bool)ghostAttachedField.GetValue(grab))
                    {
                        try { ghostReleaseMethod?.Invoke(grab, null); } catch { }
                    }
                }

                var signalscope = UnityEngine.Object.FindObjectOfType<Signalscope>();
                if (signalscope != null && signalscope.InZoomMode())
                {
                    try { AccessTools.Method(typeof(Signalscope), "ExitSignalscopeZoom")?.Invoke(signalscope, null); } catch { }
                }

                var cockpit = Locator.GetShipTransform()?.GetComponentInChildren<ShipCockpitController>();
                if (cockpit != null)
                {
                    if (PlayerState.AtFlightConsole())
                    {
                        AccessTools.Method(typeof(ShipCockpitController), "ExitFlightConsole")?.Invoke(cockpit, null);
                    }
                    if (PlayerState.AtFlightConsole() || cockpit.enabled)
                    {
                        // Complete immediately so delayed CompleteExitFlightConsole doesn't fire post-warp or detach buckle later.
                        AccessTools.Method(typeof(ShipCockpitController), "CompleteExitFlightConsole")?.Invoke(cockpit, null);
                        cockpit.enabled = false;
                    }
                }

                // Detach from any active external PlayerAttachPoint (benches, elevators, cockpits, campfires, shiplog, etc.)
                var sharedAttach = SharedWorldManager.SharedShipAttachPoint;
                foreach (var ap in UnityEngine.Object.FindObjectsOfType<PlayerAttachPoint>())
                {
                    if (ap != null && ap.enabled && ap != sharedAttach)
                    {
                        try { ap.DetachPlayer(); } catch { }
                        ap.enabled = false;
                    }
                }

                // Reset internal ship/attach flags so HighSpeedImpactSensor doesn't kill player post-warp
                SharedWorldManager.UnbuckleFromSharedShip();
                Transform? playerTf = Locator.GetPlayerTransform();
                if (playerTf != null && playerTf.parent != null)
                    playerTf.SetParent(null);
                Locator.GetPlayerBody()?.MakeNonKinematic();
                Locator.GetPlayerController()?.SetColliderActivation(true);

                AccessTools.Field(typeof(PlayerState), "_insideShip")?.SetValue(null, false);
                AccessTools.Field(typeof(PlayerState), "_atFlightConsole")?.SetValue(null, false);
                AccessTools.Field(typeof(PlayerState), "_isAttached")?.SetValue(null, false);

                SharedWorldManager.EnsureGameplayInputAndCameraReady(restoreCharacterMovement: true);
            }
            catch { }
        }

        private void FixedUpdate()
        {
            if (!_inPlayableScene)
                return;

            float fdt = Time.fixedDeltaTime;
            SharedWorldManager.UpdateSharedShip(fdt);
            SharedWorldManager.UpdateRemoteRafts(fdt);
        }

        private void LateUpdate()
        {
            if (!_inPlayableScene)
                return;

            foreach (var proxy in _proxies.Values)
            {
                proxy.LateUpdate();
            }
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            Application.runInBackground = true;
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            Application.runInBackground = true;
        }

        private void Update()
        {
            if (!Application.runInBackground)
                Application.runInBackground = true;

            if (!_inPlayableScene)
                return;

            DrainNetworkEvents();

            // Interpolate & position remote player/ship/probe proxies every frame
            float dt = Time.deltaTime;
            SharedWorldManager.TickWarpInvincible(dt);

            if (!ModelTemplateCache.HasPlayerTemplate || !ModelTemplateCache.HasShipTemplate)
                ModelTemplateCache.EnsureTemplates(LogInfo);

            foreach (var proxy in _proxies.Values)
            {
                proxy.Update(dt);
            }

            // Handle [B] / [Space] buckle & unbuckle inside the shared ship
            Keyboard? kb = Keyboard.current;
            bool menuOpen = _menuUI != null && _menuUI.IsMenuOpen;
            if (kb != null && !menuOpen && !OWTime.IsPaused() && !PlayerState.IsDead())
            {
                if (SharedWorldManager.IsBuckledToSharedShip)
                {
                    if (kb[Key.B].wasPressedThisFrame || kb[Key.Space].wasPressedThisFrame)
                    {
                        ExitPassengerShip();
                    }
                }
                else if (PlayerState.IsInsideShip() && !PlayerState.AtFlightConsole())
                {
                    if (kb[Key.B].wasPressedThisFrame && SharedWorldManager.ToggleSharedShipBuckle(warpInsideCabin: false))
                    {
                        _isPassenger = true;
                        if (_menuUI != null)
                            _menuUI.IsPassengerMode = true;
                        SharedWorldManager.PostNotification("BUCKLED TO SHIP FLOOR — PRESS [B] OR [SPACE] TO UNBUCKLE", 3f);
                    }
                }
            }

            UpdateProximityAid();
            UpdatePlayerMarkers();

            // 20 Hz local state transmission
            if (_netClient.IsJoined)
            {
                _sendAccumulator += Time.unscaledDeltaTime;
                float interval = 1f / ProtocolConstants.TickRateHz;
                if (_sendAccumulator >= interval)
                {
                    _sendAccumulator -= interval;
                    if (_sendAccumulator > interval) _sendAccumulator = 0f;
                    SendLocalStates();
                }

                _netClient.SendPingIfDue(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            }

            _uiRefreshAccumulator += Time.unscaledDeltaTime;
            if (_uiRefreshAccumulator >= 0.4f)
            {
                _uiRefreshAccumulator = 0f;
                foreach (var proxy in _proxies.Values)
                    proxy.TryUpgradeRealModels(LogInfo);
                int totalPlayers = _netClient.IsJoined ? (_proxies.Count + 1) : 0;
                _menuUI?.RefreshStatusPill(_netClient.IsConnected, _netClient.IsJoined, totalPlayers, _netClient.PingMs, _netClient.TargetEndpoint);
            }
        }

        private void UpdatePlayerMarkers()
        {
            if (_menuUI == null || _proxies.Count == 0)
            {
                _menuUI?.UpdatePlayerMarkers(Array.Empty<PlayerMarkerData>(), null);
                return;
            }

            Camera? cam = Locator.GetActiveCamera()?.mainCamera ?? Camera.main;
            if (cam == null)
                return;

            var playerTf = Locator.GetPlayerTransform();
            Vector3 localPos = playerTf != null ? playerTf.position : cam.transform.position;

            var markerList = new List<PlayerMarkerData>(_proxies.Count);
            foreach (var proxy in _proxies.Values)
            {
                Vector3 targetPos;
                Quaternion targetRot;
                int refId;
                bool ok = proxy.IsInShip
                    ? proxy.TryGetShipWorldLocation(out targetPos, out targetRot, out refId)
                    : proxy.TryGetPlayerWorldLocation(out targetPos, out targetRot, out refId);

                if (!ok)
                    ok = proxy.TryGetPlayerWorldLocation(out targetPos, out targetRot, out refId);

                if (ok && refId > 1 && targetPos.sqrMagnitude > 100f)
                {
                    float dist = Vector3.Distance(localPos, targetPos);
                    markerList.Add(new PlayerMarkerData
                    {
                        PlayerId = proxy.PlayerId,
                        PlayerName = proxy.PlayerName,
                        WorldPosition = targetPos,
                        DistanceMeters = dist,
                        IsInShip = proxy.IsInShip
                    });
                }
            }

            _menuUI.UpdatePlayerMarkers(markerList, cam);
        }

        private void UpdateProximityAid()
        {
            if (_menuUI == null)
                return;

            if (_menuUI.IsMenuOpen || PlayerState.IsDead())
            {
                _menuUI.SetProximityPrompt(null);
                return;
            }

            OWRigidbody? localBody = Locator.GetPlayerBody();
            if (localBody == null)
            {
                _menuUI.SetProximityPrompt(null);
                return;
            }

            RemotePlayerProxy? nearest = null;
            if (_netClient.IsJoined)
            {
                Vector3 myPos = localBody.GetPosition();
                float bestDistSq = 100f; // 10 meters

                foreach (var proxy in _proxies.Values)
                {
                    if (proxy.IsDead) continue;
                    if (!proxy.TryGetPlayerWorldLocation(out Vector3 friendPos, out _, out _)) continue;
                    float dSq = (friendPos - myPos).sqrMagnitude;
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        nearest = proxy;
                    }
                }
            }

            if (nearest == null)
            {
                if (SharedWorldManager.IsBuckledToSharedShip)
                    _menuUI.SetProximityPrompt("[Buckled to Ship Floor] Press [B] or [Space] to Unbuckle");
                else if (PlayerState.IsInsideShip() && !PlayerState.AtFlightConsole())
                    _menuUI.SetProximityPrompt("Press [B] to Buckle to Ship Floor");
                else
                    _menuUI.SetProximityPrompt(null);
                return;
            }

            if (SharedWorldManager.IsBuckledToSharedShip)
                _menuUI.SetProximityPrompt($"[G] Share Aid with {nearest.PlayerName}  |  [B]/[Space] Unbuckle");
            else if (PlayerState.IsInsideShip() && !PlayerState.AtFlightConsole())
                _menuUI.SetProximityPrompt($"[G] Share Aid with {nearest.PlayerName}  |  [B] Buckle to Ship Floor");
            else
                _menuUI.SetProximityPrompt($"[G] Share O2, Fuel & Medkit with {nearest.PlayerName}");

            Keyboard? kb = Keyboard.current;
            if (kb != null && kb[Key.G].wasPressedThisFrame && Time.unscaledTime - _lastAidShareTime >= 2.0f)
            {
                _lastAidShareTime = Time.unscaledTime;
                _netClient.Send(PacketSerializer.SerializePlayerAction(new PlayerActionPacket
                {
                    SourcePlayerId = _netClient.LocalPlayerId,
                    TargetPlayerId = nearest.PlayerId,
                    ActionType = PlayerActionType.ShareAid,
                    Message = _playerName
                }));

                string msg = $"Shared O2, Fuel & Medkit with {nearest.PlayerName}!";
                _menuUI.AddChatLine($"[Aid] {msg}");
                SharedWorldManager.PostNotification(msg.ToUpperInvariant(), 3f);
            }
        }

        private void DrainNetworkEvents()
        {
            while (_netClient.TryDequeueEvent(out NetEvent ev))
            {
                switch (ev.Type)
                {
                    case NetEventType.ConnectedTcp:
                        _menuUI?.AddChatLine($"TCP connected to {_netClient.TargetEndpoint}. Handshaking...");
                        break;

                    case NetEventType.JoinResponse:
                    {
                        var resp = (JoinResponsePacket)ev.Payload!;
                        if (!resp.Accepted)
                        {
                            _menuUI?.AddChatLine($"Join rejected: {resp.RejectReason}");
                            _netClient.Disconnect("Rejected");
                            break;
                        }

                        ClearAllProxies();
                        if (resp.ExistingPlayers != null)
                        {
                            foreach (var p in resp.ExistingPlayers)
                            {
                                if (p.PlayerId != resp.AssignedPlayerId && !_proxies.ContainsKey(p.PlayerId))
                                    _proxies[p.PlayerId] = new RemotePlayerProxy(p.PlayerId, p.Name, LogInfo);
                            }
                        }

                        _menuUI?.AddChatLine($"Joined as #{resp.AssignedPlayerId} '{_playerName}'. Players online: {_proxies.Count + 1}");
                        ApplyServerTimeLoop(resp.CurrentLoopElapsed, forceRestart: false);

                        if (_syncShipLog)
                        {
                            var localFacts = SharedWorldManager.CollectLocalRevealedFacts();
                            if (localFacts.Count > 0)
                            {
                                _netClient.Send(PacketSerializer.SerializeShipLogFactRevealed(new ShipLogFactRevealedPacket
                                {
                                    FactIds = localFacts,
                                    ShowNotification = false
                                }));
                            }
                        }

                        RefreshPlayerListUI();
                        break;
                    }

                    case NetEventType.WorldStateSnapshot:
                    {
                        var snap = (WorldStateSnapshotPacket)ev.Payload!;
                        if (_syncShipLog && snap.RevealedFacts != null && snap.RevealedFacts.Count > 0)
                        {
                            int added = SharedWorldManager.ApplyShipLogFacts(snap.RevealedFacts, showNotification: false);
                            if (added > 0)
                                _menuUI?.AddChatLine($"[ShipLog] Synced {added} discovered fact(s) from server.");
                        }

                        if (snap.ObjectStates != null)
                        {
                            for (int i = 0; i < snap.ObjectStates.Count; i++)
                            {
                                SharedWorldManager.ApplyWorldObjectState(snap.ObjectStates[i]);
                            }
                        }

                        if (snap.ItemSockets != null)
                        {
                            for (int i = 0; i < snap.ItemSockets.Count; i++)
                            {
                                SharedWorldManager.ApplyItemSocketSync(snap.ItemSockets[i]);
                            }
                        }

                        if (snap.Rafts != null)
                        {
                            for (int i = 0; i < snap.Rafts.Count; i++)
                            {
                                SharedWorldManager.ApplyRaftSync(snap.Rafts[i]);
                            }
                        }
                        break;
                    }

                    case NetEventType.RaftSync:
                    {
                        var raft = (RaftSyncPacket)ev.Payload!;
                        SharedWorldManager.ApplyRaftSync(raft);
                        break;
                    }

                    case NetEventType.ItemSocketSync:
                    {
                        var sock = (ItemSocketSyncPacket)ev.Payload!;
                        SharedWorldManager.ApplyItemSocketSync(sock);
                        break;
                    }

                    case NetEventType.PassengerSync:
                    {
                        var pax = (PassengerSyncPacket)ev.Payload!;
                        if (pax.PassengerPlayerId != _netClient.LocalPlayerId && _proxies.TryGetValue(pax.PassengerPlayerId, out var pProxy))
                        {
                            pProxy.IsPassengerOnShip = pax.IsPassenger;
                            pProxy.HostShipPlayerId = pax.HostShipPlayerId;
                            pProxy.LocalSeatPos = new Vector3(pax.LocalSeatPos.X, pax.LocalSeatPos.Y, pax.LocalSeatPos.Z);
                        }
                        break;
                    }

                    case NetEventType.ShipLogFactRevealed:
                    {
                        if (!_syncShipLog) break;
                        var factPkt = (ShipLogFactRevealedPacket)ev.Payload!;
                        int revealed = SharedWorldManager.ApplyShipLogFacts(factPkt.FactIds, factPkt.ShowNotification);
                        if (revealed > 0 && factPkt.ShowNotification)
                        {
                            _menuUI?.AddChatLine($"[ShipLog] Friend discovered +{revealed} entry fact(s)!");
                        }
                        break;
                    }

                    case NetEventType.WorldObjectState:
                    {
                        var obj = (WorldObjectStatePacket)ev.Payload!;
                        SharedWorldManager.ApplyWorldObjectState(obj);
                        break;
                    }

                    case NetEventType.ProbeState:
                    {
                        var probe = (ProbeStatePacket)ev.Payload!;
                        if (_proxies.TryGetValue(probe.PlayerId, out RemotePlayerProxy? proxy))
                            proxy.ApplyProbeState(probe);
                        break;
                    }

                    case NetEventType.PlayerAction:
                    {
                        var action = (PlayerActionPacket)ev.Payload!;
                        if (action.ActionType == PlayerActionType.ShareAid)
                        {
                            var resources = Locator.GetPlayerTransform()?.GetComponent<PlayerResources>();
                            if (resources != null)
                                resources.DebugRefillResources();

                            string sender = string.IsNullOrEmpty(action.Message) ? "A friend" : action.Message;
                            string msg = $"{sender} refilled your O2, Fuel & Health!";
                            _menuUI?.AddChatLine($"[Aid] {msg}");
                            SharedWorldManager.PostNotification(msg.ToUpperInvariant(), 4f);
                        }
                        else if (action.ActionType == PlayerActionType.SharedLoopRestart && _sharedLoopReset)
                        {
                            string sender = string.IsNullOrEmpty(action.Message) ? "A friend" : action.Message;
                            string msg = $"{sender} restarted the time loop!";
                            _menuUI?.AddChatLine($"[Loop] {msg}");
                            SharedWorldManager.PostNotification(msg.ToUpperInvariant(), 3f);
                            SharedWorldManager.RunSuppressed(() =>
                            {
                                if (TimeLoop.IsTimeLoopEnabled())
                                    TimeLoop.RestartTimeLoop();
                            });
                        }
                        break;
                    }

                    case NetEventType.PlayerJoined:
                    {
                        var pj = (PlayerJoinedPacket)ev.Payload!;
                        if (pj.PlayerId != _netClient.LocalPlayerId && !_proxies.ContainsKey(pj.PlayerId))
                        {
                            _proxies[pj.PlayerId] = new RemotePlayerProxy(pj.PlayerId, pj.PlayerName, LogInfo);
                            _menuUI?.AddChatLine($"* {pj.PlayerName} joined the session.");
                            RefreshPlayerListUI();
                        }
                        break;
                    }

                    case NetEventType.PlayerLeft:
                    {
                        var pl = (PlayerLeftPacket)ev.Payload!;
                        if (_proxies.TryGetValue(pl.PlayerId, out RemotePlayerProxy? proxy))
                        {
                            _menuUI?.AddChatLine($"* {proxy.PlayerName} left ({pl.Reason}).");
                            proxy.Destroy();
                            _proxies.Remove(pl.PlayerId);
                            RefreshPlayerListUI();
                        }
                        break;
                    }

                    case NetEventType.PlayerState:
                    {
                        var ps = (PlayerStatePacket)ev.Payload!;
                        if (_proxies.TryGetValue(ps.PlayerId, out RemotePlayerProxy? proxy))
                            proxy.ApplyPlayerState(ps);
                        break;
                    }

                    case NetEventType.ShipState:
                    {
                        var ss = (ShipStatePacket)ev.Payload!;
                        if (_proxies.TryGetValue(ss.PlayerId, out RemotePlayerProxy? proxy))
                        {
                            proxy.ApplyShipState(ss);
                            if (ShouldApplyRemoteShipState(ss.PlayerId))
                                SharedWorldManager.ApplySharedShipState(ss);
                        }
                        break;
                    }

                    case NetEventType.TimeLoopSync:
                    {
                        var sync = (TimeLoopSyncPacket)ev.Payload!;
                        ApplyServerTimeLoop(sync.ElapsedSeconds, sync.ForceRestart);
                        break;
                    }

                    case NetEventType.ChatMessage:
                    {
                        var chat = (ChatMessagePacket)ev.Payload!;
                        _menuUI?.AddChatLine($"[{chat.SenderName}]: {chat.Text}");
                        break;
                    }

                    case NetEventType.Disconnected:
                        ClearAllProxies();
                        _menuUI?.SetProximityPrompt(null);
                        _menuUI?.AddChatLine($"Disconnected: {ev.Text}");
                        RefreshPlayerListUI();
                        break;
                }
            }
        }

        private bool AnyRemoteAtFlightConsole()
        {
            foreach (var p in _proxies.Values)
            {
                if (p.IsAtFlightConsole)
                    return true;
            }
            return false;
        }

        private bool IsLowestConnectedPlayerId()
        {
            uint myId = _netClient.LocalPlayerId;
            if (myId == 0) return false;
            foreach (var id in _proxies.Keys)
            {
                if (id < myId)
                    return false;
            }
            return true;
        }

        private bool ShouldLocalSendShipState()
        {
            if (PlayerState.AtFlightConsole())
                return true;
            if (AnyRemoteAtFlightConsole())
                return false;
            return IsLowestConnectedPlayerId();
        }

        private bool ShouldApplyRemoteShipState(uint senderPlayerId)
        {
            if (PlayerState.AtFlightConsole())
                return false;
            if (_proxies.TryGetValue(senderPlayerId, out var sender) && sender.IsAtFlightConsole)
                return true;
            if (AnyRemoteAtFlightConsole())
                return false;
            return !IsLowestConnectedPlayerId();
        }

        private void SendLocalStates()
        {
            SharedWorldManager.LocalPlayerId = _netClient.LocalPlayerId;
            OWRigidbody? playerBody = Locator.GetPlayerBody();
            OWRigidbody? shipBody = Locator.GetShipBody();
            if (playerBody != null)
            {
                AstroObject? refAstro = AstroSyncHelper.GetBestReference(playerBody.GetPosition());
                if (refAstro != null)
                {
                    AstroSyncHelper.ToLocal(playerBody, refAstro, out int refId, out NetVec3 pos, out NetQuat rot, out NetVec3 vel);

                    if (_cachedJetpack == null)
                        _cachedJetpack = playerBody.GetComponentInChildren<JetpackThrusterModel>();

                    bool jetpackOn = _cachedJetpack != null &&
                                     (_cachedJetpack.IsTranslationalThrusterFiring() || _cachedJetpack.IsBoosterFiring());

                    bool localInShip = PlayerState.IsInsideShip() || PlayerState.AtFlightConsole() || SharedWorldManager.IsBuckledToSharedShip;
                    if (!localInShip && shipBody != null)
                    {
                        Vector3 shipOffset = shipBody.transform.InverseTransformPoint(playerBody.GetPosition());
                        if (Mathf.Abs(shipOffset.x) < 2.2f && Mathf.Abs(shipOffset.y) < 2.2f && shipOffset.z > -3.2f && shipOffset.z < 2.6f)
                            localInShip = true;
                    }

                    PlayerStateFlags flags = PlayerStateFlags.None;
                    if (jetpackOn) flags |= PlayerStateFlags.JetpackOn;
                    if (PlayerState.IsFlashlightOn()) flags |= PlayerStateFlags.FlashlightOn;
                    if (PlayerState.IsDead()) flags |= PlayerStateFlags.IsDead;
                    if (localInShip) flags |= PlayerStateFlags.InShip;
                    if (PlayerState.AtFlightConsole()) flags |= PlayerStateFlags.AtFlightConsole;
                    if (PlayerState.IsWearingSuit()) flags |= PlayerStateFlags.WearingSuit;

                    DreamLanternItem? heldLantern = Locator.GetToolModeSwapper()?.GetItemCarryTool()?.GetHeldItem() as DreamLanternItem;
                    if (heldLantern == null && PlayerState.InDreamWorld())
                    {
                        var dreamLantern = Locator.GetDreamWorldController()?.GetPlayerLantern();
                        if (dreamLantern != null && dreamLantern.GetLanternController() != null && dreamLantern.GetLanternController().IsHeldByPlayer())
                            heldLantern = dreamLantern;
                    }
                    if (heldLantern != null)
                    {
                        var lanternCtrl = heldLantern.GetLanternController();
                        if (lanternCtrl != null && lanternCtrl.IsLit() && !lanternCtrl.IsConcealed() && lanternCtrl.IsFocused(0.35f))
                            flags |= PlayerStateFlags.LanternFocused;
                    }

                    if (localInShip && shipBody != null)
                    {
                        Vector3 localShipPos = shipBody.transform.InverseTransformPoint(playerBody.GetPosition());
                        vel = new NetVec3(localShipPos.x, localShipPos.y, localShipPos.z);
                    }
                    else if (!localInShip && SharedWorldManager.TryGetLocalPlayerRaft(out _, out Vector3 localRaftOffset))
                    {
                        flags |= PlayerStateFlags.OnRaft;
                        vel = new NetVec3(localRaftOffset.x, localRaftOffset.y, localRaftOffset.z);
                    }
                    else if (!localInShip && SharedWorldManager.TryGetLocalPlayerDreamRaft(out _, out Vector3 localDreamRaftOffset))
                    {
                        flags |= PlayerStateFlags.OnRaft;
                        vel = new NetVec3(localDreamRaftOffset.x, localDreamRaftOffset.y, localDreamRaftOffset.z);
                    }

                    _netClient.Send(PacketSerializer.SerializePlayerState(new PlayerStatePacket
                    {
                        PlayerId = _netClient.LocalPlayerId,
                        RefBodyId = refId,
                        Position = pos,
                        Rotation = rot,
                        Velocity = vel,
                        Flags = flags
                    }));
                }
            }

            if (shipBody != null && ShouldLocalSendShipState())
            {
                AstroObject? refAstro = AstroSyncHelper.GetBestReference(shipBody.GetPosition());
                if (refAstro != null)
                {
                    AstroSyncHelper.ToLocal(shipBody, refAstro, out int refId, out NetVec3 pos, out NetQuat rot, out NetVec3 vel);

                    if (_cachedShipThruster == null)
                        _cachedShipThruster = shipBody.GetComponentInChildren<ShipThrusterModel>();

                    bool thrusters = _cachedShipThruster != null && _cachedShipThruster.IsTranslationalThrusterFiring();

                    _netClient.Send(PacketSerializer.SerializeShipState(new ShipStatePacket
                    {
                        PlayerId = _netClient.LocalPlayerId,
                        RefBodyId = refId,
                        Position = pos,
                        Rotation = rot,
                        Velocity = vel,
                        ThrustersActive = thrusters
                    }));
                }
            }

            SurveyorProbe? probe = Locator.GetProbe();
            if (probe != null)
            {
                bool launched = probe.IsLaunched();
                if (launched)
                {
                    OWRigidbody? probeBody = probe.GetOWRigidbody();
                    if (probeBody != null)
                    {
                        AstroObject? refAstro = AstroSyncHelper.GetBestReference(probeBody.GetPosition());
                        if (refAstro != null)
                        {
                            AstroSyncHelper.ToLocal(probeBody, refAstro, out int refId, out NetVec3 pos, out NetQuat rot, out _);
                            _netClient.Send(PacketSerializer.SerializeProbeState(new ProbeStatePacket
                            {
                                PlayerId = _netClient.LocalPlayerId,
                                IsLaunched = true,
                                IsAnchored = probe.IsAnchored(),
                                RefBodyId = refId,
                                Position = pos,
                                Rotation = rot
                            }));
                        }
                    }
                    _wasLocalProbeLaunched = true;
                }
                else if (_wasLocalProbeLaunched)
                {
                    _wasLocalProbeLaunched = false;
                    _netClient.Send(PacketSerializer.SerializeProbeState(new ProbeStatePacket
                    {
                        PlayerId = _netClient.LocalPlayerId,
                        IsLaunched = false
                    }));
                }
            }

            foreach (var raft in SharedWorldManager.GetActiveRafts())
            {
                if (raft == null) continue;
                string raftPath = SharedWorldManager.GetStableRaftId(raft);
                if (SharedWorldManager.IsLocalPlayerActivelyDrivingRaft(raft, raftPath))
                {
                    var raftBody = raft.GetBody();
                    if (raftBody != null)
                    {
                        var refAstro = AstroSyncHelper.GetBestReference(raftBody.GetPosition());
                        if (refAstro != null)
                        {
                            AstroSyncHelper.ToLocal(raftBody, refAstro, out int refId, out NetVec3 rPos, out NetQuat rRot, out NetVec3 rVel);
                            _netClient.Send(PacketSerializer.SerializeRaftSync(new RaftSyncPacket
                            {
                                RaftPath = raftPath,
                                RefBodyId = refId,
                                Position = rPos,
                                Rotation = rRot,
                                Velocity = rVel
                            }));
                        }
                    }
                }
            }

            foreach (var dRaft in SharedWorldManager.GetActiveDreamRafts())
            {
                if (dRaft == null) continue;
                string raftPath = SharedWorldManager.GetStableDreamRaftId(dRaft);
                if (SharedWorldManager.IsLocalPlayerActivelyDrivingDreamRaft(dRaft, raftPath))
                {
                    OWRigidbody? raftBody = SharedWorldManager.GetDreamRaftBody(dRaft);
                    if (raftBody != null)
                    {
                        var refAstro = AstroSyncHelper.GetBestReference(raftBody.GetPosition());
                        if (refAstro != null)
                        {
                            AstroSyncHelper.ToLocal(raftBody, refAstro, out int refId, out NetVec3 rPos, out NetQuat rRot, out NetVec3 rVel);
                            _netClient.Send(PacketSerializer.SerializeRaftSync(new RaftSyncPacket
                            {
                                RaftPath = raftPath,
                                RefBodyId = refId,
                                Position = rPos,
                                Rotation = rRot,
                                Velocity = rVel
                            }));
                        }
                    }
                }
            }
        }

        private void ApplyServerTimeLoop(float serverElapsed, bool forceRestart)
        {
            if (!_syncTimeLoop)
                return;

            try
            {
                if (forceRestart && TimeLoop.IsTimeLoopEnabled())
                {
                    SharedWorldManager.RunSuppressed(() => TimeLoop.RestartTimeLoop());
                    return;
                }

                if (!TimeLoop.IsTimeFlowing())
                    return;

                float duration = TimeLoop.GetLoopDuration();
                float targetRemaining = Mathf.Clamp(duration - serverElapsed, 6f, duration);
                float currentRemaining = TimeLoop.GetSecondsRemaining();

                if (Mathf.Abs(currentRemaining - targetRemaining) > 2.5f && targetRemaining > 6f)
                {
                    TimeLoop.SetSecondsRemaining(targetRemaining);
                }
            }
            catch (Exception ex)
            {
                ModHelper.Console.WriteLine($"[OWDirectMP] TimeLoop sync error: {ex.Message}", MessageType.Warning);
            }
        }

        private void RefreshPlayerListUI()
        {
            if (_menuUI == null)
                return;

            var names = new List<string>();
            if (_netClient.IsJoined)
                names.Add($"{_playerName} (You, #{_netClient.LocalPlayerId})");

            foreach (var kv in _proxies)
                names.Add($"{kv.Value.PlayerName} (#{kv.Key})");

            _menuUI.UpdatePlayerList(names);
        }

        private void ClearAllProxies()
        {
            foreach (var proxy in _proxies.Values)
                proxy.Destroy();
            _proxies.Clear();
        }

        private void OnDestroy()
        {
            SharedWorldManager.OnLocalFactRevealed -= HandleLocalFactRevealed;
            SharedWorldManager.OnLocalWorldObjectChanged -= HandleLocalWorldObjectChanged;
            SharedWorldManager.OnLocalItemSocketChanged -= HandleLocalItemSocketChanged;
            SharedWorldManager.OnLocalLoopRestarted -= HandleLocalLoopRestarted;
            LoadManager.OnCompleteSceneLoad -= OnSceneLoaded;
            ClearAllProxies();
            SharedWorldManager.ClearCaches();
            ModelTemplateCache.Clear();
            _netClient.Dispose();
            DestroyUI();
        }
    }
}
