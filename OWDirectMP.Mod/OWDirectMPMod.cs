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
        private Vector3 _passengerLocalSeatPos = new Vector3(0.6f, 0.2f, -0.8f);

        private GameObject? _spectatorCamObj;
        private Camera? _spectatorCamera;
        private uint _spectatingPlayerId;
        private bool _spectateThirdPerson;
        private float _spectateYaw;
        private float _spectatePitch = 15f;
        private float _spectateOrbitDist = 4.2f;
        private float _serverLoopElapsed;
        private bool _hasServerLoopSync;
        private bool _pendingSharedLoopRestart;
        private bool _hasPendingTimeLoopApply;
        private uint _currentWorldAuthorityPlayerId;
        private bool _sentReadyStateForCurrentScene;
        private uint _lastActiveShipPilotId;
        private float _lastActiveShipPilotTime = -100f;

        private readonly List<GhostSyncPacket> _ghostSyncBuffer = new List<GhostSyncPacket>(16);
        private readonly List<NetEvent> _drainedEvents = new List<NetEvent>(64);
        private readonly Dictionary<uint, int> _lastPlayerStateIdx = new Dictionary<uint, int>();
        private readonly Dictionary<uint, int> _lastShipStateIdx = new Dictionary<uint, int>();
        private readonly Dictionary<uint, int> _lastProbeStateIdx = new Dictionary<uint, int>();
        private readonly Dictionary<string, int> _lastGhostSyncIdx = new Dictionary<string, int>(StringComparer.Ordinal);

        private void Start()
        {
            Application.runInBackground = true;
            ModHelper.Console.WriteLine($"[OWDirectMP] Loaded v{ModHelper.Manifest.Version} (Shared World TCP)", MessageType.Success);

            SharedWorldManager.EnsureHarmonyPatched();
            SharedWorldManager.ShouldInterceptSoloDeath = ShouldInterceptSoloDeath;
            SharedWorldManager.OnSoloDeathIntercepted = EnterSpectatorMode;
            SharedWorldManager.OnLocalFactRevealed += HandleLocalFactRevealed;
            SharedWorldManager.OnLocalWorldObjectChanged += HandleLocalWorldObjectChanged;
            SharedWorldManager.OnLocalItemSocketChanged += HandleLocalItemSocketChanged;
            ItemsAndSocketsSync.OnLocalItemCarryChanged += HandleLocalItemCarryChanged;
            ShipSystemsAndDamageSync.OnLocalShipDamageChanged += HandleLocalShipDamageChanged;
            HazardsSyncModule.OnLocalHazardEvent += HandleLocalHazardEvent;
            QuantumSyncModule.OnLocalQuantumStateChanged += HandleLocalQuantumStateChanged;
            DreamWorldAndEyeModule.OnLocalEyePhaseChanged += HandleLocalEyePhaseChanged;
            DreamWorldAndEyeModule.OnStatusMessageRequested += HandleStatusMessageRequested;
            DreamWorldAndEyeModule.SetProviders(
                () => _proxies.Values,
                () => (_netClient != null && _netClient.IsConnected) ? (_proxies.Count + 1) : 1);
            API = new OWDirectMPAPI(this);
            SharedWorldManager.OnLocalLoopRestarted += HandleLocalLoopRestarted;

            Configure(ModHelper.Config);
            LoadManager.OnCompleteSceneLoad += OnSceneLoaded;

            if (OWScene.None != LoadManager.GetCurrentScene())
            {
                OWScene current = LoadManager.GetCurrentScene();
                if (IsPlayableScene(current))
                    OnSceneLoaded(OWScene.None, current);
            }

            if (Environment.GetEnvironmentVariable("OWDIRECTMP_DEBUG_BRIDGE") == "1")
            {
                _debugBridge = new ModDebugBridge(18080, BuildDebugHealthJson, BuildDebugSceneJson, LogInfo, DebugSpectatePlayer, GetDebugRenderCamera, DebugWarpLocalPlayer);
                _debugBridge.Start();
            }
        }

        private ModDebugBridge? _debugBridge;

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
            ExitSpectatorMode();
            SharedWorldManager.IsSharedLoopRestarting = false;
            _pendingSharedLoopRestart = false;
            _hasPendingTimeLoopApply = false;
            _cachedJetpack = null;
            _cachedShipThruster = null;
            _wasLocalProbeLaunched = false;
            _serverLoopElapsed = 0f;
            _hasServerLoopSync = false;
            _sentReadyStateForCurrentScene = false;
            RemotePlayerProxy.ClearLightPresets();
            DreamWorldAndEyeModule.ResetState();
            if (newScene == OWScene.EyeOfTheUniverse)
            {
                DreamWorldAndEyeModule.SetLocalEyePhase(EyeSequencePhase.AboardVessel);
            }

            if (IsPlayableScene(newScene))
            {
                _inPlayableScene = true;
                _isPassenger = false;
                if (_menuUI != null)
                    _menuUI.IsPassengerMode = false;

                EnsureUI();
                AstroSyncHelper.RefreshCache();
                try
                {
                    SharedWorldManager.RebuildWorldCaches();
                    ItemsAndSocketsSync.CacheInitialItemLocations();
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
                _ghostSyncBuffer.Clear();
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
            _menuUI.OnSpawnFriendClicked += TriggerSpawnFriend;
            _menuUI.OnExitPassengerShipClicked += ExitPassengerShip;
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

        private void LogInfo(string msg) => ModHelper.Console.WriteLine(msg, MessageType.Info);

        private bool ShouldInterceptSoloDeath(DeathManager dm)
        {
            if (!_netClient.IsJoined || SharedWorldManager.IsSharedLoopRestarting)
                return false;
            if (_proxies.Count == 0)
                return false;
            if (SharedWorldManager.CheckShouldWakeInDreamWorld(dm))
                return false;
            return true;
        }

        private void EnterSpectatorMode()
        {
            if (SharedWorldManager.IsLocalSpectating)
                return;

            ExitPassengerShip();
            _isPassenger = false;
            if (_menuUI != null)
                _menuUI.IsPassengerMode = false;
            SharedWorldManager.PrepareSpectatorState();

            OWCamera? playerCam = Locator.GetPlayerCamera();
            Camera? playerMainCam = playerCam != null ? playerCam.mainCamera : null;

            if (_spectatorCamObj == null)
            {
                _spectatorCamObj = new GameObject("OWDirectMP_SpectatorCam");
                DontDestroyOnLoad(_spectatorCamObj);
                _spectatorCamera = _spectatorCamObj.AddComponent<Camera>();
                _spectatorCamera.clearFlags = CameraClearFlags.Skybox;
                _spectatorCamera.nearClipPlane = playerMainCam != null ? Mathf.Max(0.05f, playerMainCam.nearClipPlane) : 0.1f;
                _spectatorCamera.farClipPlane = playerMainCam != null ? playerMainCam.farClipPlane : 20000f;
                _spectatorCamera.fieldOfView = playerMainCam != null ? playerMainCam.fieldOfView : 75f;
                _spectatorCamera.cullingMask = playerMainCam != null ? playerMainCam.cullingMask : ~0;
                _spectatorCamera.depth = 50f;
                _spectatorCamObj.AddComponent<AudioListener>();
            }
            else
            {
                if (_spectatorCamera != null)
                    _spectatorCamera.enabled = true;
                var specListener = _spectatorCamObj.GetComponent<AudioListener>() ?? _spectatorCamObj.AddComponent<AudioListener>();
                specListener.enabled = true;
            }

            if (playerCam != null)
            {
                var playerListener = playerCam.GetComponentInChildren<AudioListener>(true);
                if (playerListener != null)
                    playerListener.enabled = false;
            }

            _spectateThirdPerson = false;
            _spectateYaw = 0f;
            _spectatePitch = 15f;
            _spectatingPlayerId = 0;
            SelectNextLivingSpectatorTarget(1);

            if (_menuUI == null || !_menuUI.IsMenuOpen)
            {
                OWInput.ChangeInputMode(InputMode.None);
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }

            _menuUI?.AddChatLine("[Co-op] You died! Spectating living friend(s). [C] Switch 1st/3rd person, [Space] Switch friend.");
        }

        private void ExitSpectatorMode()
        {
            if (SharedWorldManager.IsLocalSpectating)
                SharedWorldManager.IsLocalSpectating = false;

            foreach (var proxy in _proxies.Values)
                proxy.SetFirstPersonSpectatorMode(false);

            if (_spectatorCamObj != null)
            {
                Destroy(_spectatorCamObj);
                _spectatorCamObj = null;
                _spectatorCamera = null;
            }

            OWCamera? playerCam = Locator.GetPlayerCamera();
            if (playerCam != null)
            {
                if (playerCam.mainCamera != null)
                    playerCam.mainCamera.enabled = true;
                var playerListener = playerCam.GetComponentInChildren<AudioListener>(true);
                if (playerListener != null)
                    playerListener.enabled = true;
            }

            _menuUI?.SetHudBanner(null);
        }

        private bool SelectNextLivingSpectatorTarget(int step)
        {
            var living = new List<RemotePlayerProxy>();
            foreach (var proxy in _proxies.Values)
            {
                if (!proxy.IsDead && proxy.HasPlayerState)
                    living.Add(proxy);
            }

            if (living.Count == 0)
            {
                _spectatingPlayerId = 0;
                return false;
            }

            living.Sort((a, b) => a.PlayerId.CompareTo(b.PlayerId));
            int curIdx = -1;
            for (int i = 0; i < living.Count; i++)
            {
                if (living[i].PlayerId == _spectatingPlayerId)
                {
                    curIdx = i;
                    break;
                }
            }

            int nextIdx = curIdx < 0
                ? 0
                : (curIdx + step + living.Count * 4) % living.Count;
            _spectatingPlayerId = living[nextIdx].PlayerId;
            return true;
        }

        private void UpdateSpectatorCamera()
        {
            if (!SharedWorldManager.IsLocalSpectating)
                return;

            OWCamera? playerCam = Locator.GetPlayerCamera();
            if (playerCam != null)
            {
                if (playerCam.mainCamera != null && playerCam.mainCamera.enabled)
                    playerCam.mainCamera.enabled = false;
                var playerListener = playerCam.GetComponentInChildren<AudioListener>(true);
                if (playerListener != null && playerListener.enabled)
                    playerListener.enabled = false;
            }

            AudioListener.volume = 1f;

            bool menuOpen = _menuUI != null && _menuUI.IsMenuOpen;
            if (!menuOpen && !OWTime.IsPaused())
            {
                Keyboard? kb = Keyboard.current;
                if (kb != null)
                {
                    if (kb[Key.C].wasPressedThisFrame || kb[Key.Tab].wasPressedThisFrame)
                        _spectateThirdPerson = !_spectateThirdPerson;
                    if (kb[Key.Space].wasPressedThisFrame || kb[Key.RightArrow].wasPressedThisFrame)
                        SelectNextLivingSpectatorTarget(1);
                    else if (kb[Key.LeftArrow].wasPressedThisFrame)
                        SelectNextLivingSpectatorTarget(-1);
                }

                Mouse? mouse = Mouse.current;
                if (mouse != null && _spectateThirdPerson)
                {
                    Vector2 delta = mouse.delta.ReadValue();
                    _spectateYaw += delta.x * 0.18f;
                    _spectatePitch = Mathf.Clamp(_spectatePitch - delta.y * 0.14f, -70f, 80f);
                    float scroll = mouse.scroll.ReadValue().y;
                    if (Mathf.Abs(scroll) > 0.01f)
                        _spectateOrbitDist = Mathf.Clamp(_spectateOrbitDist - Mathf.Sign(scroll) * 0.45f, 2.0f, 10.0f);
                }
            }

            if (!_proxies.TryGetValue(_spectatingPlayerId, out RemotePlayerProxy? target) ||
                target.IsDead ||
                !target.HasPlayerState)
            {
                if (!SelectNextLivingSpectatorTarget(1) ||
                    !_proxies.TryGetValue(_spectatingPlayerId, out target))
                {
                    foreach (var p in _proxies.Values)
                        p.SetFirstPersonSpectatorMode(false);
                    _menuUI?.SetHudBanner("YOU DIED — Waiting for Loop Reset or Spawn from a Friend...\n[F8] Menu",
                        new Color(0.28f, 0.08f, 0.08f, 0.85f));
                    return;
                }
            }

            if (_spectatorCamObj != null &&
                target.TryGetSpectatorPose(out Vector3 eyePos, out Quaternion eyeRot, out Vector3 bodyPos, out Quaternion bodyRot))
            {
                foreach (var p in _proxies.Values)
                    p.SetFirstPersonSpectatorMode(p == target && !_spectateThirdPerson);

                RemotePlayerProxy.SpectatorCameraTransform = _spectatorCamObj.transform;
                if (!_spectateThirdPerson)
                {
                    _spectatorCamObj.transform.SetPositionAndRotation(eyePos, eyeRot);
                }
                else
                {
                    Vector3 up = (bodyRot * Vector3.up).normalized;
                    if (up.sqrMagnitude < 0.01f) up = Vector3.up;
                    Vector3 fwd = Vector3.ProjectOnPlane(bodyRot * Vector3.forward, up).normalized;
                    if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.ProjectOnPlane(Vector3.forward, up).normalized;
                    Quaternion baseFrame = Quaternion.LookRotation(fwd, up);
                    Quaternion orbitRot = baseFrame * Quaternion.Euler(_spectatePitch, _spectateYaw, 0f);
                    Vector3 focusPoint = bodyPos + up * 0.7f;
                    Vector3 desiredPos = focusPoint - (orbitRot * Vector3.forward) * _spectateOrbitDist;

                    int mask = LayerMask.GetMask("Default", "Terrain");
                    if (mask == 0) mask = 1;
                    if (Physics.Linecast(focusPoint, desiredPos, out RaycastHit hit, mask, QueryTriggerInteraction.Ignore))
                        desiredPos = hit.point + (focusPoint - desiredPos).normalized * 0.25f;

                    _spectatorCamObj.transform.position = desiredPos;
                    _spectatorCamObj.transform.LookAt(focusPoint, up);
                }
            }

            string viewMode = _spectateThirdPerson ? "3rd Person" : "1st Person";
            string hint = (target.IsInShip || target.IsAtFlightConsole)
                ? $"SPECTATING: {target.PlayerName} ({viewMode})  —  Waiting for {target.PlayerName} to Spawn You in Ship"
                : $"SPECTATING: {target.PlayerName} ({viewMode})";
            _menuUI?.SetHudBanner($"{hint}\n[C] / [Tab] Switch View   |   [Space] / [←][→] Next Friend   |   [F8] Menu",
                new Color(0.08f, 0.14f, 0.24f, 0.85f));
        }

        private bool IsLocalPlayerInsideShip()
        {
            if (PlayerState.IsDead() || SharedWorldManager.IsLocalSpectating)
                return false;
            if (PlayerState.IsInsideShip() || PlayerState.AtFlightConsole() || SharedWorldManager.IsBuckledToSharedShip)
                return true;

            OWRigidbody? playerBody = Locator.GetPlayerBody();
            OWRigidbody? shipBody = Locator.GetShipBody();
            if (playerBody != null && shipBody != null)
            {
                Vector3 shipOffset = shipBody.transform.InverseTransformPoint(playerBody.GetPosition());
                if (Mathf.Abs(shipOffset.x) < 2.2f && Mathf.Abs(shipOffset.y) < 2.2f && shipOffset.z > -3.2f && shipOffset.z < 2.6f)
                    return true;
            }
            return false;
        }

        private RemotePlayerProxy? FindFirstDeadProxy()
        {
            foreach (var proxy in _proxies.Values)
            {
                if (proxy.IsDead)
                    return proxy;
            }
            return null;
        }

        private void UpdateSpawnFriendUI()
        {
            if (_menuUI == null)
                return;

            RemotePlayerProxy? deadFriend = FindFirstDeadProxy();
            bool localInShip = IsLocalPlayerInsideShip();
            bool canSpawn = _netClient.IsJoined && localInShip && deadFriend != null;

            string buttonLabel = deadFriend != null
                ? $"Spawn Friend ({deadFriend.PlayerName})"
                : "Spawn Friend";
            string menuHint;
            if (!_netClient.IsJoined)
                menuHint = "Connect to a server to respawn fallen friends.";
            else if (deadFriend == null)
                menuHint = "All friends are alive. Enabled when a friend dies & you are inside the ship.";
            else if (!localInShip)
                menuHint = $"{deadFriend.PlayerName} is dead! Enter the Ship to enable Spawn Friend.";
            else
                menuHint = $"Ready: Spawn {deadFriend.PlayerName} inside your ship!";

            _menuUI.SetSpawnFriendState(canSpawn, buttonLabel, menuHint);

            if (!SharedWorldManager.IsLocalSpectating)
            {
                if (canSpawn && !_menuUI.IsMenuOpen)
                {
                    _menuUI.SetHudBanner(
                        $"{deadFriend!.PlayerName.ToUpperInvariant()} IS DEAD — Press [{_toggleKey}] and click [Spawn Friend] inside the Ship!",
                        new Color(0.16f, 0.28f, 0.12f, 0.85f));
                }
                else
                {
                    _menuUI.SetHudBanner(null);
                }
            }
        }

        private void TriggerSpawnFriend()
        {
            if (!_netClient.IsJoined)
            {
                _menuUI?.AddChatLine("[Local] Connect to a server first.");
                return;
            }

            if (!IsLocalPlayerInsideShip())
            {
                _menuUI?.AddChatLine("[Co-op] You must be alive inside the ship to Spawn Friend.");
                return;
            }

            RemotePlayerProxy? deadFriend = FindFirstDeadProxy();
            if (deadFriend == null)
            {
                _menuUI?.AddChatLine("[Co-op] No dead friends waiting to respawn.");
                return;
            }

            _netClient.Send(PacketSerializer.SerializePlayerAction(new PlayerActionPacket
            {
                SourcePlayerId = _netClient.LocalPlayerId,
                TargetPlayerId = deadFriend.PlayerId,
                ActionType = PlayerActionType.SpawnFriend,
                Message = _playerName
            }));

            _menuUI?.SetMenuOpen(false);
            string msg = "Spawned dead friend(s) into the ship!";
            _menuUI?.AddChatLine($"[Co-op] {msg}");
            SharedWorldManager.PostNotification(msg.ToUpperInvariant(), 3f);
        }

        private void HandleSpawnFriendAction(PlayerActionPacket action)
        {
            if (!PlayerState.IsDead() && !SharedWorldManager.IsLocalSpectating)
                return;

            RemotePlayerProxy? hostProxy = null;
            if (action.SourcePlayerId != 0)
                _proxies.TryGetValue(action.SourcePlayerId, out hostProxy);

            if (hostProxy == null)
            {
                foreach (var p in _proxies.Values)
                {
                    if (!p.IsDead && (p.IsInShip || p.IsAtFlightConsole))
                    {
                        hostProxy = p;
                        break;
                    }
                }
            }

            Vector3 shipPos = Vector3.zero;
            Quaternion shipRot = Quaternion.identity;
            int shipRefId = 0;
            bool hasHostShip = hostProxy != null &&
                hostProxy.TryGetShipWorldLocation(out shipPos, out shipRot, out shipRefId) &&
                shipRefId > 1 && shipPos.sqrMagnitude > 100f;

            _menuUI?.SetMenuOpen(false);
            ExitSpectatorMode();
            ExitLocalShipAndConsoles();

            AstroObject? shipRefAstro = hasHostShip ? AstroSyncHelper.ResolveReference(shipRefId) : null;
            if (hasHostShip && shipRefAstro != null)
                SyncEnvironmentPreWarp(shipRefAstro, shipPos);

            SharedWorldManager.ResetLocalDeathAndRespawnInShip(shipPos, shipRot);

            OWRigidbody? localBody = Locator.GetPlayerBody();
            if (localBody != null && hasHostShip && shipRefAstro != null)
            {
                Vector3 vel = hostProxy != null ? hostProxy.GetShipWorldVelocity() : Vector3.zero;
                if (vel.sqrMagnitude < 0.01f && shipRefAstro.GetOWRigidbody() != null)
                    vel = shipRefAstro.GetOWRigidbody().GetPointVelocity(localBody.GetPosition());
                SyncEnvironmentPostWarp(localBody, shipRefAstro, localBody.GetPosition(), localBody.GetRotation(), vel);
                Physics.SyncTransforms();
            }

            SharedWorldManager.ReapplyKnownStates();
            SharedWorldManager.EnsureGameplayInputAndCameraReady(restoreCharacterMovement: true);

            string sender = string.IsNullOrEmpty(action.Message) ? "Your friend" : action.Message;
            string msg = $"{sender} respawned you inside the ship!";
            _menuUI?.AddChatLine($"[Co-op] {msg}");
            SharedWorldManager.PostNotification("RESPAWNED IN SHIP!", 4f);
        }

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

        private void HandleLocalItemCarryChanged(ItemCarryStatePacket pkt)
        {
            if (!_netClient.IsJoined)
                return;

            _netClient.Send(PacketSerializer.SerializeItemCarryState(pkt));
        }

        private void HandleLocalShipDamageChanged(ShipDamageStatePacket pkt)
        {
            if (!_netClient.IsJoined)
                return;

            _netClient.Send(PacketSerializer.SerializeShipDamageState(pkt));
        }

        private void HandleLocalHazardEvent(HazardEventPacket pkt)
        {
            if (!_netClient.IsJoined)
                return;

            _netClient.Send(PacketSerializer.SerializeHazardEvent(pkt));
        }

        private void HandleLocalQuantumStateChanged(QuantumStatePacket pkt)
        {
            if (!_netClient.IsJoined)
                return;

            _netClient.Send(PacketSerializer.SerializeQuantumState(pkt));
        }

        private void HandleLocalEyePhaseChanged(EyePhasePacket pkt)
        {
            if (!_netClient.IsJoined)
                return;

            pkt.PlayerId = _netClient.LocalPlayerId;
            _netClient.Send(PacketSerializer.SerializeEyePhase(pkt));
        }

        private void HandleStatusMessageRequested(string msg)
        {
            _menuUI?.AddToast(msg);
            _menuUI?.AddChatLine($"* {msg}");
        }

        public static OWDirectMPAPI? API { get; private set; }
        public override object GetApi() => API!;

        public bool IsConnected => _netClient != null && _netClient.IsConnected;
        public uint LocalPlayerId => _netClient != null ? _netClient.LocalPlayerId : 0;
        public string LocalPlayerName => _playerName;
        public bool IsHost => LocalPlayerId == 1;

        public IReadOnlyList<uint> GetActivePlayerIds()
        {
            var list = new List<uint>(_proxies.Count + 1);
            if (LocalPlayerId != 0) list.Add(LocalPlayerId);
            foreach (var id in _proxies.Keys) list.Add(id);
            return list;
        }

        public string GetActivePlayerName(uint playerId)
        {
            if (playerId == LocalPlayerId) return _playerName;
            if (_proxies.TryGetValue(playerId, out var p)) return p.PlayerName;
            return string.Empty;
        }

        public Vector3? GetActivePlayerPosition(uint playerId)
        {
            if (playerId == LocalPlayerId)
            {
                var pBody = Locator.GetPlayerBody();
                return pBody != null ? pBody.GetPosition() : (Vector3?)null;
            }
            if (_proxies.TryGetValue(playerId, out var p) && p.PlayerTransform != null)
            {
                return p.PlayerTransform.position;
            }
            return null;
        }

        public void SendAddonCustomMessage(string addonName, string messageType, byte[] payload, uint targetPlayerId)
        {
            if (_netClient == null || !_netClient.IsConnected) return;
            var pkt = new AddonCustomMessagePacket
            {
                AddonName = addonName,
                MessageType = messageType,
                SenderPlayerId = LocalPlayerId,
                TargetPlayerId = targetPlayerId,
                Payload = payload
            };
            _netClient.Send(PacketSerializer.SerializeAddonCustomMessage(pkt));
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

        private void ExitPassengerShip()
        {
            if (!_isPassenger && !SharedWorldManager.IsBuckledToSharedShip)
                return;

            SharedWorldManager.SetWarpInvincible(1.5f);
            SharedWorldManager.UnbuckleFromSharedShip();

            _isPassenger = false;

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
            _debugBridge?.ProcessMainThreadQueue();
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
            DreamWorldAndEyeModule.UpdateDreamWorldSleepingBodies();

            UpdateSpectatorCamera();

            if (_pendingSharedLoopRestart && !LoadManager.IsBusy())
            {
                _pendingSharedLoopRestart = false;
                LoadManager.LoadScene(LoadManager.GetCurrentScene(), LoadManager.FadeType.ToBlack, 0.75f, false);
                return;
            }

            if (_hasServerLoopSync && !OWTime.IsPaused())
                _serverLoopElapsed = Mathf.Max(0f, _serverLoopElapsed + Time.unscaledDeltaTime);

            if (_hasPendingTimeLoopApply && _hasServerLoopSync && TimeLoop.IsTimeFlowing())
                ApplyServerTimeLoop(_serverLoopElapsed, forceRestart: false);

            // Handle [B] / [Space] buckle & unbuckle inside the shared ship
            Keyboard? kb = Keyboard.current;
            bool menuOpen = _menuUI != null && _menuUI.IsMenuOpen;
            if (kb != null && !menuOpen && !OWTime.IsPaused() && !PlayerState.IsDead() && !SharedWorldManager.IsLocalSpectating)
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

            UpdateSpawnFriendUI();
            UpdateProximityAid();
            UpdatePlayerMarkers();

            if (_menuUI != null)
            {
                float displayElapsed = (_netClient.IsJoined && _hasServerLoopSync)
                    ? _serverLoopElapsed
                    : (TimeLoop.IsTimeLoopEnabled() ? TimeLoop.GetSecondsElapsed() : 0f);
                bool showTimer = TimeLoop.IsTimeLoopEnabled() || (_netClient.IsJoined && _hasServerLoopSync);
                _menuUI.UpdateLoopTimer(displayElapsed, showTimer);
            }

            // 50 Hz local state transmission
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

            Camera? cam = (SharedWorldManager.IsLocalSpectating && _spectatorCamera != null)
                ? _spectatorCamera
                : (Locator.GetActiveCamera()?.mainCamera ?? Camera.main);
            if (cam == null)
                return;

            var playerTf = Locator.GetPlayerTransform();
            Vector3 localPos = (SharedWorldManager.IsLocalSpectating && _spectatorCamera != null)
                ? _spectatorCamera.transform.position
                : (playerTf != null ? playerTf.position : cam.transform.position);

            var markerList = new List<PlayerMarkerData>(_proxies.Count);
            foreach (var proxy in _proxies.Values)
            {
                if (SharedWorldManager.IsLocalSpectating && !_spectateThirdPerson && proxy.PlayerId == _spectatingPlayerId)
                    continue;

                Vector3 targetPos;
                Quaternion targetRot;
                int refId;
                bool ok = proxy.IsInShip
                    ? proxy.TryGetShipWorldLocation(out targetPos, out targetRot, out refId)
                    : proxy.TryGetPlayerWorldLocation(out targetPos, out targetRot, out refId);

                if (!ok)
                    ok = proxy.TryGetPlayerWorldLocation(out targetPos, out targetRot, out refId);

                if (ok && refId > 1)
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
            _drainedEvents.Clear();
            _lastPlayerStateIdx.Clear();
            _lastShipStateIdx.Clear();
            _lastProbeStateIdx.Clear();
            _lastGhostSyncIdx.Clear();

            while (_netClient.TryDequeueEvent(out NetEvent dequeued))
            {
                int idx = _drainedEvents.Count;
                _drainedEvents.Add(dequeued);

                switch (dequeued.Type)
                {
                    case NetEventType.PlayerState:
                        if (dequeued.Payload is PlayerStatePacket ps)
                            _lastPlayerStateIdx[ps.PlayerId] = idx;
                        break;
                    case NetEventType.ShipState:
                        if (dequeued.Payload is ShipStatePacket ss)
                            _lastShipStateIdx[ss.PlayerId] = idx;
                        break;
                    case NetEventType.ProbeState:
                        if (dequeued.Payload is ProbeStatePacket pr)
                            _lastProbeStateIdx[pr.PlayerId] = idx;
                        break;
                    case NetEventType.GhostSync:
                        if (dequeued.Payload is GhostSyncPacket gs && !string.IsNullOrEmpty(gs.GhostPath))
                            _lastGhostSyncIdx[gs.GhostPath] = idx;
                        break;
                }
            }

            for (int i = 0; i < _drainedEvents.Count; i++)
            {
                NetEvent ev = _drainedEvents[i];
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
                        MultiplayerSaveManager.SetMultiplayerActive(true);
                        bool firstInEmptyServer = _proxies.Count == 0 && resp.CurrentLoopElapsed < 2.0f && IsPlayableScene(LoadManager.GetCurrentScene());
                        ApplyServerTimeLoop(resp.CurrentLoopElapsed, forceRestart: firstInEmptyServer);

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
                            for (int j = 0; j < snap.ObjectStates.Count; j++)
                            {
                                SharedWorldManager.ApplyWorldObjectState(snap.ObjectStates[j]);
                            }
                        }

                        if (snap.ItemSockets != null)
                        {
                            for (int j = 0; j < snap.ItemSockets.Count; j++)
                            {
                                SharedWorldManager.ApplyItemSocketSync(snap.ItemSockets[j]);
                            }
                        }

                        if (snap.Rafts != null)
                        {
                            for (int j = 0; j < snap.Rafts.Count; j++)
                            {
                                SharedWorldManager.ApplyRaftSync(snap.Rafts[j]);
                            }
                        }

                        if (snap.ShipDamageStates != null)
                        {
                            for (int j = 0; j < snap.ShipDamageStates.Count; j++)
                            {
                                ShipSystemsAndDamageSync.ApplyShipDamageState(snap.ShipDamageStates[j]);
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

                    case NetEventType.GhostSync:
                    {
                        var gs = (GhostSyncPacket)ev.Payload!;
                        if (string.IsNullOrEmpty(gs.GhostPath) ||
                            (_lastGhostSyncIdx.TryGetValue(gs.GhostPath, out int latestIdx) && i == latestIdx))
                        {
                            SharedWorldManager.ApplyGhostSync(gs);
                        }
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
                        if (_lastProbeStateIdx.TryGetValue(probe.PlayerId, out int latestIdx) && i != latestIdx)
                            break;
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
                        else if (action.ActionType == PlayerActionType.SpawnFriend)
                        {
                            if (action.TargetPlayerId == 0 ||
                                action.TargetPlayerId == _netClient.LocalPlayerId ||
                                PlayerState.IsDead() ||
                                SharedWorldManager.IsLocalSpectating)
                            {
                                HandleSpawnFriendAction(action);
                            }
                        }
                        else if (action.ActionType == PlayerActionType.SharedLoopRestart && _sharedLoopReset)
                        {
                            string sender = string.IsNullOrEmpty(action.Message) ? "A friend" : action.Message;
                            string msg = $"{sender} restarted the time loop!";
                            _menuUI?.AddChatLine($"[Loop] {msg}");
                            ApplyServerTimeLoop(0f, forceRestart: true);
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
                            API?.RaisePlayerJoined(pj.PlayerId, pj.PlayerName);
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
                            API?.RaisePlayerLeft(pl.PlayerId, pl.Reason);
                        }
                        break;
                    }

                    case NetEventType.PlayerState:
                    {
                        var ps = (PlayerStatePacket)ev.Payload!;
                        if (_lastPlayerStateIdx.TryGetValue(ps.PlayerId, out int latestIdx) && i != latestIdx)
                            break;
                        if (_proxies.TryGetValue(ps.PlayerId, out RemotePlayerProxy? proxy))
                            proxy.ApplyPlayerState(ps);
                        break;
                    }

                    case NetEventType.ShipState:
                    {
                        var ss = (ShipStatePacket)ev.Payload!;
                        if (_lastShipStateIdx.TryGetValue(ss.PlayerId, out int latestIdx) && i != latestIdx)
                            break;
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
                        API?.RaiseChatMessage(chat.SenderName, chat.Text);
                        break;
                    }

                    case NetEventType.ReadyState:
                    {
                        var ready = (ReadyStatePacket)ev.Payload!;
                        _menuUI?.AddChatLine($"[Ready] Player #{ready.PlayerId} ready={ready.IsReady} scene='{ready.SceneName}'");
                        break;
                    }

                    case NetEventType.TimeScaleSync:
                    {
                        var timeScale = (TimeScaleSyncPacket)ev.Payload!;
                        try
                        {
                            OWTime.SetTimeScale(Mathf.Clamp(timeScale.TargetTimeScale, 0f, 2f));
                        }
                        catch { }
                        break;
                    }

                    case NetEventType.AuthorityLease:
                    {
                        var lease = (AuthorityLeasePacket)ev.Payload!;
                        if (lease.DomainType == (byte)AuthorityDomain.World)
                        {
                            _currentWorldAuthorityPlayerId = lease.AuthorityPlayerId;
                        }
                        else if (lease.DomainType == (byte)AuthorityDomain.Hazards)
                        {
                            HazardsSyncModule.HazardsAuthorityPlayerId = lease.AuthorityPlayerId;
                        }
                        else if (lease.DomainType == (byte)AuthorityDomain.Quantum)
                        {
                            QuantumSyncModule.QuantumAuthorityPlayerId = lease.AuthorityPlayerId;
                        }
                        _menuUI?.AddChatLine($"[Authority] {lease.TargetId} authority -> Player #{lease.AuthorityPlayerId}");
                        break;
                    }

                    case NetEventType.ItemCarryState:
                    {
                        var carry = (ItemCarryStatePacket)ev.Payload!;
                        ItemsAndSocketsSync.ApplyItemCarryState(carry, _proxies);
                        break;
                    }

                    case NetEventType.ShipDamageState:
                    {
                        var damage = (ShipDamageStatePacket)ev.Payload!;
                        ShipSystemsAndDamageSync.ApplyShipDamageState(damage);
                        break;
                    }

                    case NetEventType.HazardEvent:
                    {
                        var hazard = (HazardEventPacket)ev.Payload!;
                        HazardsSyncModule.ApplyHazardEvent(hazard);
                        break;
                    }

                    case NetEventType.QuantumState:
                    {
                        var quantum = (QuantumStatePacket)ev.Payload!;
                        QuantumSyncModule.ApplyQuantumState(quantum);
                        break;
                    }

                    case NetEventType.EyePhase:
                    {
                        var eye = (EyePhasePacket)ev.Payload!;
                        DreamWorldAndEyeModule.ApplyEyePhase(eye);
                        break;
                    }

                    case NetEventType.AddonCustomMessage:
                    {
                        var custom = (AddonCustomMessagePacket)ev.Payload!;
                        API?.DispatchIncomingAddonMessage(custom.AddonName, custom.MessageType, custom.SenderPlayerId, custom.Payload);
                        break;
                    }

                    case NetEventType.Disconnected:
                        MultiplayerSaveManager.SetMultiplayerActive(false);
                        ClearAllProxies();
                        _hasServerLoopSync = false;
                        _menuUI?.SetProximityPrompt(null);
                        _menuUI?.AddChatLine($"Disconnected: {ev.Text}");
                        RefreshPlayerListUI();
                        break;
                }
            }
            _drainedEvents.Clear();
        }

        private bool AnyRemoteAtFlightConsole()
        {
            foreach (var p in _proxies.Values)
            {
                if (p.IsAtFlightConsole)
                {
                    _lastActiveShipPilotId = p.PlayerId;
                    _lastActiveShipPilotTime = Time.unscaledTime;
                    return true;
                }
            }
            return false;
        }

        private bool IsLowestConnectedPlayerId()
        {
            uint myId = _netClient.LocalPlayerId;
            if (myId == 0) return false;
            if (_currentWorldAuthorityPlayerId != 0)
                return _currentWorldAuthorityPlayerId == myId;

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
            {
                _lastActiveShipPilotId = _netClient.LocalPlayerId;
                _lastActiveShipPilotTime = Time.unscaledTime;
                return true;
            }
            if (AnyRemoteAtFlightConsole())
                return false;
            if (_lastActiveShipPilotId != 0 && (Time.unscaledTime - _lastActiveShipPilotTime) < 1.5f)
                return _lastActiveShipPilotId == _netClient.LocalPlayerId;
            return IsLowestConnectedPlayerId();
        }

        private bool ShouldApplyRemoteShipState(uint senderPlayerId)
        {
            if (PlayerState.AtFlightConsole())
                return false;
            if (_proxies.TryGetValue(senderPlayerId, out var sender) && sender.IsAtFlightConsole)
            {
                _lastActiveShipPilotId = senderPlayerId;
                _lastActiveShipPilotTime = Time.unscaledTime;
                return true;
            }
            if (AnyRemoteAtFlightConsole())
                return false;
            if (_lastActiveShipPilotId != 0 && (Time.unscaledTime - _lastActiveShipPilotTime) < 1.5f)
                return _lastActiveShipPilotId == senderPlayerId;
            return !IsLowestConnectedPlayerId();
        }

        private void SendLocalStates()
        {
            if (!_inPlayableScene || LoadManager.IsBusy())
                return;

            if (!_sentReadyStateForCurrentScene && _netClient.IsConnected && _netClient.LocalPlayerId != 0)
            {
                bool hasWokenUp = true;
                try
                {
                    hasWokenUp = PlayerState.IsSleepingAtCampfire() == false;
                }
                catch { }

                if (hasWokenUp)
                {
                    _sentReadyStateForCurrentScene = true;
                    string sceneName = LoadManager.GetCurrentScene().ToString();
                    _netClient.Send(PacketSerializer.SerializeReadyState(new ReadyStatePacket
                    {
                        PlayerId = _netClient.LocalPlayerId,
                        IsReady = true,
                        SceneName = sceneName
                    }));
                }
            }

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
                        if (Mathf.Abs(shipOffset.x) < 2.8f && Mathf.Abs(shipOffset.y) < 2.8f && shipOffset.z > -3.8f && shipOffset.z < 3.6f)
                            localInShip = true;
                    }

                    PlayerStateFlags flags = PlayerStateFlags.None;
                    if (jetpackOn) flags |= PlayerStateFlags.JetpackOn;
                    if (PlayerState.IsDead() || SharedWorldManager.IsLocalSpectating) flags |= PlayerStateFlags.IsDead;
                    if (localInShip) flags |= PlayerStateFlags.InShip;
                    if (PlayerState.AtFlightConsole()) flags |= PlayerStateFlags.AtFlightConsole;
                    if (PlayerState.IsWearingSuit()) flags |= PlayerStateFlags.WearingSuit;

                    bool inDreamWorld = PlayerState.InDreamWorld();
                    if (!inDreamWorld && PlayerState.IsFlashlightOn())
                        flags |= PlayerStateFlags.FlashlightOn;

                    DreamLanternItem? heldLantern = Locator.GetToolModeSwapper()?.GetItemCarryTool()?.GetHeldItem() as DreamLanternItem;
                    if (heldLantern == null && inDreamWorld)
                    {
                        var dreamLantern = Locator.GetDreamWorldController()?.GetPlayerLantern();
                        if (dreamLantern != null && dreamLantern.GetLanternController() != null && dreamLantern.GetLanternController().IsHeldByPlayer())
                            heldLantern = dreamLantern;
                    }
                    if (heldLantern != null)
                    {
                        var lanternCtrl = heldLantern.GetLanternController();
                        if (lanternCtrl != null && lanternCtrl.IsLit() && !lanternCtrl.IsConcealed())
                        {
                            // Inside DreamWorld (where helmet flashlight is inactive), FlashlightOn encodes lit unconcealed lantern;
                            // LanternFocused adds focus state so both unfocused wide glow and focused beam replicate accurately.
                            if (inDreamWorld)
                                flags |= PlayerStateFlags.FlashlightOn;
                            if (lanternCtrl.IsFocused(0.35f))
                                flags |= PlayerStateFlags.LanternFocused;
                        }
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

                    float cameraPitch = 0f;
                    try
                    {
                        var camCtrl = Locator.GetPlayerCameraController();
                        if (camCtrl != null)
                            cameraPitch = camCtrl.GetDegreesY();
                    }
                    catch { }

                    Vector3 localAngVel = Vector3.zero;
                    try
                    {
                        localAngVel = playerBody.transform.InverseTransformDirection(playerBody.GetAngularVelocity());
                    }
                    catch { }

                    _netClient.Send(PacketSerializer.SerializePlayerState(new PlayerStatePacket
                    {
                        PlayerId = _netClient.LocalPlayerId,
                        RefBodyId = refId,
                        Position = pos,
                        Rotation = rot,
                        Velocity = vel,
                        Flags = flags,
                        CameraPitch = cameraPitch,
                        AngularVelocity = new NetVec3(localAngVel.x, localAngVel.y, localAngVel.z)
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

                    Vector3 shipAngVel = Vector3.zero;
                    try
                    {
                        shipAngVel = shipBody.transform.InverseTransformDirection(shipBody.GetAngularVelocity());
                    }
                    catch { }

                    _netClient.Send(PacketSerializer.SerializeShipState(new ShipStatePacket
                    {
                        PlayerId = _netClient.LocalPlayerId,
                        RefBodyId = refId,
                        Position = pos,
                        Rotation = rot,
                        Velocity = vel,
                        ThrustersActive = thrusters,
                        AngularVelocity = new NetVec3(shipAngVel.x, shipAngVel.y, shipAngVel.z)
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
                            Quaternion camRot = Quaternion.identity;
                            bool lightOn = true;
                            try
                            {
                                var pCam = probe.transform.Find("ProbeCamera");
                                if (pCam != null) camRot = pCam.localRotation;
                                var pLight = probe.GetComponentInChildren<Light>();
                                if (pLight != null) lightOn = pLight.enabled;
                            }
                            catch { }

                            _netClient.Send(PacketSerializer.SerializeProbeState(new ProbeStatePacket
                            {
                                PlayerId = _netClient.LocalPlayerId,
                                IsLaunched = true,
                                IsAnchored = probe.IsAnchored(),
                                RefBodyId = refId,
                                Position = pos,
                                Rotation = rot,
                                CameraRotation = new NetQuat(camRot.x, camRot.y, camRot.z, camRot.w),
                                LightActive = lightOn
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

            if (PlayerState.InDreamWorld() && !PlayerState.IsDead() && !SharedWorldManager.IsLocalSpectating)
            {
                SharedWorldManager.CollectLocalGhostSyncs(_ghostSyncBuffer);
                for (int i = 0; i < _ghostSyncBuffer.Count; i++)
                {
                    _netClient.Send(PacketSerializer.SerializeGhostSync(_ghostSyncBuffer[i]));
                }
            }
        }

        private void ApplyServerTimeLoop(float serverElapsed, bool forceRestart)
        {
            if (!_syncTimeLoop)
                return;

            try
            {
                if (forceRestart)
                {
                    if (SharedWorldManager.IsSharedLoopRestarting)
                        return;
                    _serverLoopElapsed = 0f;
                    _hasServerLoopSync = true;
                    _menuUI?.SetMenuOpen(false);
                    ExitSpectatorMode();
                    SharedWorldManager.ResetLocalDeathStateForRestart();
                    SharedWorldManager.IsSharedLoopRestarting = true;
                    SharedWorldManager.PostNotification("TIME LOOP RESETTING FOR ALL PLAYERS...", 3f);

                    SharedWorldManager.RunSuppressed(() =>
                    {
                        if (TimeLoop.IsTimeLoopEnabled())
                            TimeLoop.RestartTimeLoop();
                    });

                    if (!LoadManager.IsBusy())
                    {
                        _pendingSharedLoopRestart = false;
                        LoadManager.LoadScene(LoadManager.GetCurrentScene(), LoadManager.FadeType.ToBlack, 0.75f, false);
                    }
                    else
                    {
                        _pendingSharedLoopRestart = true;
                    }
                    return;
                }

                _serverLoopElapsed = Mathf.Max(0f, serverElapsed);
                _hasServerLoopSync = true;

                if (!TimeLoop.IsTimeFlowing())
                {
                    _hasPendingTimeLoopApply = true;
                    return;
                }
                _hasPendingTimeLoopApply = false;

                float duration = TimeLoop.GetLoopDuration();
                float targetRemaining = Mathf.Clamp(duration - serverElapsed, 6f, duration);
                float currentRemaining = TimeLoop.GetSecondsRemaining();

                if (Mathf.Abs(currentRemaining - targetRemaining) > 1.0f && targetRemaining > 6f)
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
            SharedWorldManager.ShouldInterceptSoloDeath = null;
            SharedWorldManager.OnSoloDeathIntercepted = null;
            SharedWorldManager.OnLocalFactRevealed -= HandleLocalFactRevealed;
            SharedWorldManager.OnLocalWorldObjectChanged -= HandleLocalWorldObjectChanged;
            SharedWorldManager.OnLocalItemSocketChanged -= HandleLocalItemSocketChanged;
            ItemsAndSocketsSync.OnLocalItemCarryChanged -= HandleLocalItemCarryChanged;
            ShipSystemsAndDamageSync.OnLocalShipDamageChanged -= HandleLocalShipDamageChanged;
            HazardsSyncModule.OnLocalHazardEvent -= HandleLocalHazardEvent;
            QuantumSyncModule.OnLocalQuantumStateChanged -= HandleLocalQuantumStateChanged;
            DreamWorldAndEyeModule.OnLocalEyePhaseChanged -= HandleLocalEyePhaseChanged;
            DreamWorldAndEyeModule.OnStatusMessageRequested -= HandleStatusMessageRequested;
            SharedWorldManager.OnLocalLoopRestarted -= HandleLocalLoopRestarted;
            LoadManager.OnCompleteSceneLoad -= OnSceneLoaded;
            ExitSpectatorMode();
            ClearAllProxies();
            SharedWorldManager.ClearCaches();
            ModelTemplateCache.Clear();
            _debugBridge?.Dispose();
            _debugBridge = null;
            _netClient.Dispose();
            DestroyUI();
        }

        private string BuildDebugHealthJson()
        {
            string sceneName = LoadManager.GetCurrentScene().ToString();
            bool connected = _netClient != null && _netClient.IsConnected;
            uint localId = _netClient != null ? _netClient.LocalPlayerId : 0;
            return $"{{\"ok\":true,\"scene\":\"{sceneName}\",\"connected\":{(connected ? "true" : "false")},\"localPlayerId\":{localId},\"proxyCount\":{_proxies.Count}}}";
        }

        private Camera? GetDebugRenderCamera()
        {
            if (SharedWorldManager.IsLocalSpectating && _spectatorCamera != null)
                return _spectatorCamera;
            return Locator.GetActiveCamera()?.mainCamera ?? Camera.main;
        }

        private string DebugWarpLocalPlayer(int refBodyId, float x, float y, float z)
        {
            if (refBodyId == (int)AstroObject.Name.DreamWorld)
            {
                DreamWorldController? dwc = Locator.GetDreamWorldController();
                DreamArrivalPoint[] arrivals = Resources.FindObjectsOfTypeAll<DreamArrivalPoint>();
                DreamArrivalPoint? pt = null;
                for (int i = 0; i < arrivals.Length; i++)
                {
                    if (arrivals[i] != null && arrivals[i].gameObject.scene.IsValid())
                    {
                        pt = arrivals[i];
                        break;
                    }
                }
                if (dwc != null && pt != null)
                {
                    SharedWorldManager.SetWarpInvincible(4.0f);
                    dwc.SpawnInDreamWorld(pt.GetLocation(), pt);
                    return $"{{\"ok\":true,\"refBodyId\":{refBodyId},\"dreamArrival\":\"{pt.name}\"}}";
                }
            }

            OWRigidbody? body = Locator.GetPlayerBody();
            if (body == null)
                return "{\"ok\":false,\"error\":\"No player body\"}";

            if (!AstroSyncHelper.TryToWorld(refBodyId, new Vector3(x, y, z), Quaternion.identity, out Vector3 worldPos, out _))
                return $"{{\"ok\":false,\"error\":\"TryToWorld failed for refBodyId={refBodyId}\"}}";

            SharedWorldManager.SetWarpInvincible(4.0f);
            AstroObject? refAstro = AstroSyncHelper.ResolveReference(refBodyId);
            Vector3 worldVel = refAstro != null
                ? AstroSyncHelper.ToWorldVelocityAtPoint(refAstro, Vector3.zero, worldPos)
                : Vector3.zero;
            body.SetPosition(worldPos);
            body.SetVelocity(worldVel);
            Physics.SyncTransforms();
            return $"{{\"ok\":true,\"refBodyId\":{refBodyId}}}";
        }

        private string DebugSpectatePlayer(uint playerId)
        {
            if (playerId == 0)
            {
                ExitSpectatorMode();
                return "{\"ok\":true,\"spectating\":0}";
            }
            _spectatingPlayerId = playerId;
            if (!SharedWorldManager.IsLocalSpectating)
                EnterSpectatorMode();
            _spectatingPlayerId = playerId;
            return $"{{\"ok\":true,\"spectating\":{_spectatingPlayerId}}}";
        }

        private string BuildDebugSceneJson()
        {
            var sb = new System.Text.StringBuilder();
            string sceneName = LoadManager.GetCurrentScene().ToString();
            bool connected = _netClient != null && _netClient.IsConnected;
            uint localId = _netClient != null ? _netClient.LocalPlayerId : 0;
            var playerTf = Locator.GetPlayerTransform();
            Vector3 localPos = playerTf != null ? playerTf.position : Vector3.zero;
            sb.Append("{\"ok\":true,\"scene\":\"").Append(sceneName).Append("\",");
            sb.Append("\"connected\":").Append(connected ? "true" : "false").Append(",");
            sb.Append("\"localPlayerId\":").Append(localId).Append(",");
            sb.Append("\"inShip\":").Append(PlayerState.IsInsideShip() ? "true" : "false").Append(",");
            sb.Append("\"inDreamWorld\":").Append(PlayerState.InDreamWorld() ? "true" : "false").Append(",");
            sb.Append("\"wearingSuit\":").Append(PlayerState.IsWearingSuit() ? "true" : "false").Append(",");
            sb.Append("\"proxies\":[");
            bool first = true;
            foreach (var p in _proxies.Values)
            {
                if (!first) sb.Append(',');
                first = false;
                bool hasPos = p.TryGetPlayerWorldLocation(out Vector3 pPos, out _, out int refId);
                float dist = hasPos && playerTf != null ? Vector3.Distance(localPos, pPos) : -1f;
                int totalRenderers = 0;
                int enabledRenderers = 0;
                bool active = p.PlayerTransform != null && p.PlayerTransform.gameObject.activeInHierarchy;
                if (p.PlayerTransform != null)
                {
                    var rends = p.PlayerTransform.GetComponentsInChildren<Renderer>(true);
                    totalRenderers = rends.Length;
                    for (int i = 0; i < rends.Length; i++)
                        if (rends[i] != null && rends[i].enabled) enabledRenderers++;
                }
                sb.Append("{\"playerId\":").Append(p.PlayerId)
                  .Append(",\"name\":\"").Append((p.PlayerName ?? "").Replace("\"", "\\\"")).Append("\"")
                  .Append(",\"active\":").Append(active ? "true" : "false")
                  .Append(",\"refBodyId\":").Append(refId)
                  .Append(",\"distance\":").Append(dist.ToString("F2", System.Globalization.CultureInfo.InvariantCulture))
                  .Append(",\"inShip\":").Append(p.IsInShip ? "true" : "false")
                  .Append(",\"inDreamWorld\":").Append(p.IsInDreamWorld ? "true" : "false")
                  .Append(",\"flashlightOn\":").Append(p.FlashlightOn ? "true" : "false")
                  .Append(",\"lanternLit\":").Append(p.LanternLit ? "true" : "false")
                  .Append(",\"lanternFocused\":").Append(p.LanternFocused ? "true" : "false")
                  .Append(",\"renderers\":").Append(totalRenderers)
                  .Append(",\"enabledRenderers\":").Append(enabledRenderers)
                  .Append('}');
            }
            sb.Append("]}");
            return sb.ToString();
        }
    }
}
