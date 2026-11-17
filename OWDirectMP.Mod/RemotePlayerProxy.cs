using System;
using System.Collections.Generic;
using System.Reflection;
using OWDirectMP.Shared;
using UnityEngine;
using Object = UnityEngine.Object;

namespace OWDirectMP.Mod
{
    public sealed class RemotePlayerProxy
    {
        private static readonly RaycastHit[] GroundHits = new RaycastHit[12];
        private static readonly Color[] Palette =
        {
            new Color(0.95f, 0.45f, 0.15f), // Hearthian orange
            new Color(0.20f, 0.75f, 0.95f), // Nomai cyan
            new Color(0.45f, 0.90f, 0.40f), // Timber green
            new Color(0.95f, 0.80f, 0.20f), // Sun gold
            new Color(0.80f, 0.40f, 0.95f), // Quantum violet
            new Color(0.95f, 0.35f, 0.55f), // Rose
        };

        private struct LightPreset
        {
            public bool Valid;
            public Color Color;
            public float Range;
            public float SpotAngle;
            public float InnerSpotAngle;
            public float Intensity;
            public float BounceIntensity;
            public Texture? Cookie;
            public LightShadows Shadows;
            public float ShadowStrength;
        }

        private static readonly BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly FieldInfo? OwLightGameplayIntensityField = typeof(OWLight2).GetField("_gameplayIntensity", PrivateInstance);
        private static readonly FieldInfo? OwLightIntensityScaleField = typeof(OWLight2).GetField("_intensityScale", PrivateInstance);
        private static readonly FieldInfo? LanternMinRangeField = typeof(DreamLanternController).GetField("_minRange", PrivateInstance);
        private static readonly FieldInfo? LanternMaxRangeField = typeof(DreamLanternController).GetField("_maxRange", PrivateInstance);
        private static readonly FieldInfo? LanternMinAngleField = typeof(DreamLanternController).GetField("_minAngle", PrivateInstance);
        private static readonly FieldInfo? LanternMaxAngleField = typeof(DreamLanternController).GetField("_maxAngle", PrivateInstance);
        private static readonly FieldInfo? LanternLightField = typeof(DreamLanternController).GetField("_light", PrivateInstance);

        private static LightPreset _cachedFlashlightPreset;
        private static LightPreset _cachedLanternUnfocusedPreset;
        private static LightPreset _cachedLanternFocusedPreset;

        private readonly List<Material> _playerFallbackMaterials = new List<Material>();
        private readonly List<Material> _shipFallbackMaterials = new List<Material>();
        private readonly List<Material> _probeFallbackMaterials = new List<Material>();
        private readonly List<Renderer> _playerThrusterRenderers = new List<Renderer>();
        private readonly List<Renderer> _shipThrusterRenderers = new List<Renderer>();
        private readonly List<Renderer> _headRenderers = new List<Renderer>();
        private readonly Color _accentColor;
        private bool _spectatorHideHead;
        private int _appliedLightMode = -1;
        private float _lastGroundLift;

        public static bool SuppressRemoteShipProxies { get; set; } = true;

        private static readonly List<RemotePlayerProxy> _activeProxies = new List<RemotePlayerProxy>();
        public static IReadOnlyList<RemotePlayerProxy> ActiveProxies => _activeProxies;

        public static Transform? SpectatorCameraTransform { get; set; }
        public uint PlayerId { get; }
        public string PlayerName { get; }

        // Player visual objects
        private readonly GameObject _playerRoot;
        private GameObject? _playerVisual;
        private GameObject? _suitedVisualGroup;
        private GameObject? _unsuitedVisualGroup;
        private GameObject? _fallbackHelmetVisor;
        private GameObject? _fallbackJetpackPack;
        private Animator? _playerAnimator;
        private GameObject? _fallbackJetpackFlame;
        private GameObject? _flashlightBulb;
        private Light _flashlight;
        private Transform _playerNameTagTransform;
        private TextMesh _playerNameText;
        private bool _usingRealPlayerModel;

        // Ship visual objects
        private readonly GameObject _shipRoot;
        private GameObject? _shipVisual;
        private GameObject? _fallbackShipFlame;
        private Transform _shipNameTagTransform;
        private TextMesh _shipNameText;
        private bool _usingRealShipModel;

        // Remote Little Scout (SurveyorProbe) visual objects
        private readonly GameObject _probeRoot;
        private readonly Transform _probeNameTagTransform;

        // Player interpolation state (in RefBodyId local space)
        private bool _hasPlayerState;
        private int _playerRefBodyId = -1;
        private Vector3 _playerCurrPos;
        private Vector3 _playerTargetPos;
        private Quaternion _playerCurrRot = Quaternion.identity;
        private Quaternion _playerTargetRot = Quaternion.identity;
        private Vector3 _playerTargetVel;
        private Vector3 _playerSmoothVel;
        private float _playerCameraPitch;
        private Vector3 _playerAngularVel;
        private float _lastPlayerPacketTime = -100f;
        private PlayerStateFlags _playerFlags;
        private Vector3 _smoothedAnimLocalVel;
        private Vector3 _mountedAnimWorldVel;
        private RaftController? _mountedRaft;
        private DreamRaftController? _mountedDreamRaft;
        private Vector3 _mountedRaftLocalPos;
        private Vector3 _mountedRaftTargetLocalPos;
        private Quaternion _mountedRaftLocalRot = Quaternion.identity;
        private Quaternion _mountedRaftTargetLocalRot = Quaternion.identity;
        private Vector3 _mountedShipLocalPos = new Vector3(0.45f, 0.85f, -1.15f);
        private Vector3 _mountedShipTargetLocalPos = new Vector3(0.45f, 0.85f, -1.15f);
        private Quaternion _mountedShipLocalRot = Quaternion.identity;
        private Quaternion _mountedShipTargetLocalRot = Quaternion.identity;
        private bool _wasInShip;

        // Ship interpolation state (in RefBodyId local space)
        private bool _hasShipState;
        private int _shipRefBodyId = -1;
        private Vector3 _shipCurrPos;
        private Vector3 _shipTargetPos;
        private Quaternion _shipCurrRot = Quaternion.identity;
        private Quaternion _shipTargetRot = Quaternion.identity;
        private Vector3 _shipTargetVel;
        private Vector3 _shipSmoothVel;
        private float _lastShipPacketTime = -100f;
        private bool _shipThrusters;

        // Probe interpolation state
        private bool _probeLaunched;
        private int _probeRefBodyId = -1;
        private Vector3 _probeCurrPos;
        private Vector3 _probeTargetPos;
        private Quaternion _probeCurrRot = Quaternion.identity;
        private Quaternion _probeTargetRot = Quaternion.identity;
        private Quaternion _probeCameraRot = Quaternion.identity;
        private bool _probeLightActive = true;
        private Light? _probeLightComponent;

        // Carried items
        private readonly List<OWItem> _carriedItems = new List<OWItem>();
        private Transform? _handSocketTransform;

        public bool IsInShip => (_playerFlags & PlayerStateFlags.InShip) != 0;
        public bool IsAtFlightConsole => (_playerFlags & PlayerStateFlags.AtFlightConsole) != 0;
        public bool IsDead => (_playerFlags & PlayerStateFlags.IsDead) != 0;
        public int PlayerRefBodyId => _playerRefBodyId;
        public bool HasPlayerState => _hasPlayerState;
        public bool IsInDreamWorld => _playerRefBodyId == (int)AstroObject.Name.DreamWorld;
        public bool IsOnRaft => (_playerFlags & PlayerStateFlags.OnRaft) != 0 && !IsInShip && !IsAtFlightConsole && !IsDead && !IsPassengerOnShip;
        public bool FlashlightOn => (_playerFlags & PlayerStateFlags.FlashlightOn) != 0 && !IsInDreamWorld && !IsInShip && !IsDead && _playerRoot != null && _playerRoot.activeSelf;
        public bool LanternLit => (_playerFlags & PlayerStateFlags.FlashlightOn) != 0 && IsInDreamWorld && !IsInShip && !IsDead && _playerRoot != null && _playerRoot.activeSelf;
        public bool LanternFocused => (_playerFlags & PlayerStateFlags.LanternFocused) != 0 && !IsInShip && !IsDead && _playerRoot != null && _playerRoot.activeSelf;
        public Vector3 FlashlightPosition => _flashlight != null ? _flashlight.transform.position : (_playerRoot != null ? _playerRoot.transform.position : Vector3.zero);
        public Vector3 FlashlightForward => _flashlight != null ? _flashlight.transform.forward : (_playerRoot != null ? _playerRoot.transform.forward : Vector3.forward);
        public GameObject ShipRoot => _shipRoot;
        public Transform PlayerTransform => _playerRoot.transform;
        public Vector3 PlayerVelocity => _playerTargetVel;
        public Vector3 ShipVelocity => _shipTargetVel;
        public bool IsPassengerOnShip { get; set; }
        public uint HostShipPlayerId { get; set; }
        public Vector3 LocalSeatPos { get; set; }
        public Transform? CabinSeatTransform => _cabinSeatTransform;

        private Transform? _cabinSeatTransform;

        public RemotePlayerProxy(uint playerId, string playerName, Action<string>? log = null)
        {
            PlayerId = playerId;
            PlayerName = playerName;
            _accentColor = Palette[(int)(playerId % (uint)Palette.Length)];

            ModelTemplateCache.EnsureTemplates(log);

            // ── Player Root ────────────────────────────────────────────────────
            _playerRoot = new GameObject($"RemotePlayer_{playerId}_{playerName}");
            Object.DontDestroyOnLoad(_playerRoot);

            var lightGo = new GameObject("RemoteFlashlight");
            lightGo.transform.SetParent(_playerRoot.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 0.75f, 0.25f);
            _flashlight = lightGo.AddComponent<Light>();
            _flashlight.type = LightType.Spot;
            _flashlight.range = 35f;
            _flashlight.spotAngle = 55f;
            _flashlight.intensity = 2.2f;
            _flashlight.color = new Color(1f, 0.96f, 0.88f);
            _flashlight.enabled = false;

            (_playerNameTagTransform, _playerNameText) = CreateNameTag(_playerRoot.transform, playerName, new Vector3(0f, 1.5f, 0f), _accentColor);

            BuildPlayerVisual();
            _playerRoot.SetActive(false);

            // ── Ship Root ──────────────────────────────────────────────────────
            _shipRoot = new GameObject($"RemoteShip_{playerId}_{playerName}");
            Object.DontDestroyOnLoad(_shipRoot);

            (_shipNameTagTransform, _shipNameText) = CreateNameTag(_shipRoot.transform, $"[Ship] {playerName}", new Vector3(0f, 3.8f, 0f), _accentColor);

            BuildShipVisual();

            var seatGo = new GameObject("CabinSeatFallback");
            seatGo.transform.SetParent(_shipRoot.transform, false);
            seatGo.transform.localPosition = new Vector3(0f, 0.85f, -1.25f);
            _cabinSeatTransform = seatGo.transform;

            _shipRoot.SetActive(false);

            // ── Little Scout (SurveyorProbe) Root ──────────────────────────────
            _probeRoot = new GameObject($"RemoteProbe_{playerId}_{playerName}");
            Object.DontDestroyOnLoad(_probeRoot);

            CreateFallbackPart(PrimitiveType.Sphere, _probeRoot.transform, new Color(0.32f, 0.36f, 0.42f),
                Vector3.zero, new Vector3(0.45f, 0.45f, 0.45f), _probeFallbackMaterials);
            CreateFallbackPart(PrimitiveType.Cylinder, _probeRoot.transform, _accentColor,
                Vector3.zero, new Vector3(0.65f, 0.08f, 0.65f), _probeFallbackMaterials);
            CreateFallbackPart(PrimitiveType.Sphere, _probeRoot.transform, new Color(0.55f, 0.95f, 1f),
                new Vector3(0f, 0.16f, 0f), new Vector3(0.22f, 0.22f, 0.22f), _probeFallbackMaterials, unlit: true);

            var probeLightGo = new GameObject("ProbeLight");
            probeLightGo.transform.SetParent(_probeRoot.transform, false);
            var probeLight = probeLightGo.AddComponent<Light>();
            probeLight.type = LightType.Point;
            probeLight.range = 18f;
            probeLight.intensity = 1.6f;
            probeLight.color = new Color(0.75f, 0.92f, 1f);
            _probeLightComponent = probeLight;

            (_probeNameTagTransform, _) = CreateNameTag(_probeRoot.transform, $"Scout [{playerName}]", new Vector3(0f, 0.75f, 0f), _accentColor);
            _probeRoot.SetActive(false);

            _activeProxies.Add(this);
        }

        private void BuildPlayerVisual()
        {
            ClearPlayerVisual();

            GameObject? realVisual = ModelTemplateCache.InstantiatePlayerVisual(_playerRoot.transform);
            if (realVisual != null)
            {
                _playerRoot.transform.localScale = Vector3.one;
                realVisual.transform.localPosition = Vector3.zero;
                realVisual.transform.localRotation = Quaternion.identity;
                realVisual.transform.localScale = Vector3.one;

                _usingRealPlayerModel = true;
                _playerVisual = realVisual;
                _playerAnimator = realVisual.GetComponentInChildren<Animator>(true);

                foreach (var tf in realVisual.GetComponentsInChildren<Transform>(true))
                {
                    if (tf.name.Contains(ModelTemplateCache.SuitedGroupTag))
                        _suitedVisualGroup = tf.gameObject;
                    else if (tf.name.Contains(ModelTemplateCache.UnsuitedGroupTag))
                        _unsuitedVisualGroup = tf.gameObject;
                }

                foreach (var r in realVisual.GetComponentsInChildren<Renderer>(true))
                {
                    if (r.gameObject.name.Contains(ModelTemplateCache.ThrusterTag))
                    {
                        r.enabled = false;
                        _playerThrusterRenderers.Add(r);
                    }
                    else if (IsRendererOnHeadHierarchy(r.transform, realVisual.transform))
                    {
                        _headRenderers.Add(r);
                    }
                }

                // Deterministic offsets matched to ModelTemplateCache (feet at -0.98m, head at +0.87m)
                _flashlight.transform.localPosition = new Vector3(0.16f, 0.72f, 0.22f);
                _flashlight.transform.localRotation = Quaternion.identity;
                _playerNameTagTransform.localPosition = new Vector3(0f, 1.35f, 0f);

                if (_playerThrusterRenderers.Count == 0)
                {
                    _fallbackJetpackFlame = CreateFallbackPart(PrimitiveType.Sphere, realVisual.transform,
                        new Color(0.35f, 0.85f, 1f),
                        new Vector3(0f, -0.15f, -0.36f),
                        new Vector3(0.24f, 0.40f, 0.24f),
                        _playerFallbackMaterials,
                        unlit: true);
                    _fallbackJetpackFlame.SetActive(false);
                }
                UpdateSuitVisualState((_playerFlags & PlayerStateFlags.WearingSuit) != 0);
                ApplyHeadVisibility();
                return;
            }

            // Fallback primitive model if SolarSystem templates aren't ready yet
            _usingRealPlayerModel = false;
            var fallback = new GameObject("FallbackPlayerVisual");
            fallback.transform.SetParent(_playerRoot.transform, false);
            _playerVisual = fallback;

            CreateFallbackPart(PrimitiveType.Capsule, fallback.transform, _accentColor,
                new Vector3(0f, -0.05f, 0f), new Vector3(0.55f, 0.65f, 0.45f), _playerFallbackMaterials);
            var fallbackHead = CreateFallbackPart(PrimitiveType.Sphere, fallback.transform, new Color(0.92f, 0.92f, 0.94f),
                new Vector3(0f, 0.72f, 0f), new Vector3(0.50f, 0.50f, 0.50f), _playerFallbackMaterials);
            _fallbackHelmetVisor = CreateFallbackPart(PrimitiveType.Cube, fallback.transform, new Color(0.08f, 0.25f, 0.35f),
                new Vector3(0f, 0.72f, 0.20f), new Vector3(0.36f, 0.20f, 0.14f), _playerFallbackMaterials);
            var headR = fallbackHead.GetComponent<Renderer>();
            if (headR != null) _headRenderers.Add(headR);
            var visorR = _fallbackHelmetVisor.GetComponent<Renderer>();
            if (visorR != null) _headRenderers.Add(visorR);
            ApplyHeadVisibility();
            _fallbackJetpackPack = CreateFallbackPart(PrimitiveType.Cube, fallback.transform, new Color(0.28f, 0.30f, 0.34f),
                new Vector3(0f, 0.05f, -0.32f), new Vector3(0.46f, 0.62f, 0.26f), _playerFallbackMaterials);
            UpdateSuitVisualState((_playerFlags & PlayerStateFlags.WearingSuit) != 0);

            _fallbackJetpackFlame = CreateFallbackPart(PrimitiveType.Sphere, fallback.transform, new Color(0.35f, 0.85f, 1f),
                new Vector3(0f, -0.45f, -0.34f), new Vector3(0.28f, 0.45f, 0.28f), _playerFallbackMaterials, unlit: true);
            _fallbackJetpackFlame.SetActive(false);

            _flashlightBulb = CreateFallbackPart(PrimitiveType.Sphere, fallback.transform, new Color(1f, 0.98f, 0.85f),
                new Vector3(0.22f, 0.78f, 0.22f), new Vector3(0.10f, 0.10f, 0.10f), _playerFallbackMaterials, unlit: true);
            _flashlightBulb.SetActive(false);

            _flashlight.transform.localPosition = new Vector3(0.22f, 0.78f, 0.26f);
            _playerNameTagTransform.localPosition = new Vector3(0f, 1.35f, 0f);
        }

        private void BuildShipVisual()
        {
            ClearShipVisual();

            GameObject? realVisual = ModelTemplateCache.InstantiateShipVisual(_shipRoot.transform);
            if (realVisual != null)
            {
                _usingRealShipModel = true;
                _shipVisual = realVisual;

                foreach (var r in realVisual.GetComponentsInChildren<Renderer>(true))
                {
                    if (r.gameObject.name.Contains(ModelTemplateCache.ThrusterTag))
                    {
                        r.enabled = false;
                        _shipThrusterRenderers.Add(r);
                    }
                }

                _shipNameTagTransform.localPosition = new Vector3(0f, 4.5f, 0f);
                return;
            }

            // Fallback primitive ship
            _usingRealShipModel = false;
            var fallback = new GameObject("FallbackShipVisual");
            fallback.transform.SetParent(_shipRoot.transform, false);
            _shipVisual = fallback;

            CreateFallbackPart(PrimitiveType.Sphere, fallback.transform, new Color(0.55f, 0.40f, 0.25f),
                new Vector3(0f, 0.6f, 0f), new Vector3(3.4f, 3.0f, 3.8f), _shipFallbackMaterials);
            CreateFallbackPart(PrimitiveType.Sphere, fallback.transform, new Color(0.20f, 0.65f, 0.85f),
                new Vector3(0f, 0.9f, 1.55f), new Vector3(1.8f, 1.4f, 1.4f), _shipFallbackMaterials);
            CreateFallbackPart(PrimitiveType.Cube, fallback.transform, _accentColor,
                new Vector3(-1.8f, -0.4f, -0.4f), new Vector3(1.2f, 0.25f, 2.2f), _shipFallbackMaterials, new Vector3(0f, 0f, 25f));
            CreateFallbackPart(PrimitiveType.Cube, fallback.transform, _accentColor,
                new Vector3(1.8f, -0.4f, -0.4f), new Vector3(1.2f, 0.25f, 2.2f), _shipFallbackMaterials, new Vector3(0f, 0f, -25f));
            CreateFallbackPart(PrimitiveType.Cylinder, fallback.transform, new Color(0.32f, 0.34f, 0.38f),
                new Vector3(0f, 0.5f, -2.0f), new Vector3(1.4f, 0.6f, 1.4f), _shipFallbackMaterials, new Vector3(90f, 0f, 0f));

            _fallbackShipFlame = CreateFallbackPart(PrimitiveType.Sphere, fallback.transform, new Color(1f, 0.55f, 0.15f),
                new Vector3(0f, 0.5f, -3.1f), new Vector3(1.2f, 1.2f, 2.2f), _shipFallbackMaterials, unlit: true);
            _fallbackShipFlame.SetActive(false);

            _shipNameTagTransform.localPosition = new Vector3(0f, 3.6f, 0f);
        }

        public void TryUpgradeRealModels(Action<string>? log = null)
        {
            if (_usingRealPlayerModel && _usingRealShipModel)
                return;

            ModelTemplateCache.EnsureTemplates(log);
            if (!_usingRealPlayerModel && ModelTemplateCache.HasPlayerTemplate)
                BuildPlayerVisual();
            if (!_usingRealShipModel && ModelTemplateCache.HasShipTemplate)
                BuildShipVisual();
        }

        public void ApplyPlayerState(PlayerStatePacket pkt)
        {
            Vector3 pos = new Vector3(pkt.Position.X, pkt.Position.Y, pkt.Position.Z);
            Quaternion rot = new Quaternion(pkt.Rotation.X, pkt.Rotation.Y, pkt.Rotation.Z, pkt.Rotation.W);
            if (rot.x == 0f && rot.y == 0f && rot.z == 0f && rot.w == 0f)
                rot = Quaternion.identity;

            if (!_hasPlayerState)
            {
                _playerRefBodyId = pkt.RefBodyId;
                _playerCurrPos = pos;
                _playerCurrRot = rot;
                _playerSmoothVel = Vector3.zero;
                _hasPlayerState = true;
            }
            else if (_playerRefBodyId != pkt.RefBodyId)
            {
                bool converted = false;
                if (AstroSyncHelper.TryToWorld(_playerRefBodyId, _playerCurrPos, _playerCurrRot, out Vector3 oldWorldPos, out Quaternion oldWorldRot) &&
                    AstroSyncHelper.TryToWorld(pkt.RefBodyId, pos, rot, out Vector3 newWorldPos, out _) &&
                    (oldWorldPos - newWorldPos).sqrMagnitude < 2500f)
                {
                    AstroObject? newRef = AstroSyncHelper.ResolveReference(pkt.RefBodyId);
                    if (newRef != null)
                    {
                        _playerCurrPos = newRef.transform.InverseTransformPoint(oldWorldPos);
                        _playerCurrRot = Quaternion.Inverse(newRef.transform.rotation) * oldWorldRot;
                        _playerSmoothVel = newRef.transform.InverseTransformDirection(GetPlayerWorldVelocity());
                        converted = true;
                    }
                }

                _playerRefBodyId = pkt.RefBodyId;
                if (!converted)
                {
                    _playerCurrPos = pos;
                    _playerCurrRot = rot;
                    _playerSmoothVel = Vector3.zero;
                }
            }

            _playerTargetPos = pos;
            _playerTargetRot = rot;
            _playerTargetVel = new Vector3(pkt.Velocity.X, pkt.Velocity.Y, pkt.Velocity.Z);
            _playerCameraPitch = pkt.CameraPitch;
            _playerAngularVel = new Vector3(pkt.AngularVelocity.X, pkt.AngularVelocity.Y, pkt.AngularVelocity.Z);
            _lastPlayerPacketTime = Time.unscaledTime;
            _playerFlags = pkt.Flags;
            UpdateMountedShipState();
            UpdateMountedRaftState();
        }

        private void UpdateMountedShipState()
        {
            bool inShip = IsInShip || IsAtFlightConsole || IsPassengerOnShip;
            if (!inShip)
            {
                _wasInShip = false;
                return;
            }

            if (IsAtFlightConsole)
            {
                _mountedShipTargetLocalPos = (_playerTargetVel.sqrMagnitude > 0.001f && _playerTargetVel.sqrMagnitude < 20f)
                    ? _playerTargetVel
                    : new Vector3(0f, 0.85f, 1.15f);
            }
            else if (IsInShip && _playerTargetVel.sqrMagnitude > 0.001f && _playerTargetVel.sqrMagnitude < 20f)
            {
                _mountedShipTargetLocalPos = _playerTargetVel;
            }
            else if (LocalSeatPos.sqrMagnitude > 0.001f)
            {
                _mountedShipTargetLocalPos = LocalSeatPos;
            }
            else
            {
                _mountedShipTargetLocalPos = new Vector3(0.45f, 0.85f, -1.15f);
            }

            Transform? shipTf = Locator.GetShipTransform();
            Quaternion targetLocalRot = Quaternion.identity;
            if (!IsAtFlightConsole && !IsPassengerOnShip && shipTf != null &&
                AstroSyncHelper.TryToWorld(_playerRefBodyId, _playerTargetPos, _playerTargetRot, out _, out Quaternion pWorldRot))
            {
                targetLocalRot = Quaternion.Inverse(shipTf.rotation) * pWorldRot;
            }
            _mountedShipTargetLocalRot = targetLocalRot;

            if (!_wasInShip)
            {
                _mountedShipLocalPos = _mountedShipTargetLocalPos;
                _mountedShipLocalRot = _mountedShipTargetLocalRot;
                _wasInShip = true;
            }
        }

        private void ClearMountedRaft()
        {
            _mountedRaft = null;
            _mountedDreamRaft = null;
        }

        private bool HasActiveMountedRaft()
        {
            if (_mountedRaft != null)
            {
                if (!_mountedRaft.gameObject.activeInHierarchy || _mountedRaft.IsDockingOrDocked())
                    return false;
                OWRigidbody? rBody = _mountedRaft.GetBody();
                return rBody != null && !rBody.IsSuspended();
            }

            if (_mountedDreamRaft != null)
            {
                if (!_mountedDreamRaft.gameObject.activeInHierarchy)
                    return false;
                OWRigidbody? drBody = SharedWorldManager.GetDreamRaftBody(_mountedDreamRaft);
                return drBody != null && !drBody.IsSuspended();
            }

            return false;
        }

        private Transform? GetMountedRaftTransform()
        {
            if (_mountedRaft != null)
                return _mountedRaft.transform;
            if (_mountedDreamRaft != null)
                return _mountedDreamRaft.transform;
            return null;
        }

        private OWRigidbody? GetMountedRaftBody()
        {
            if (_mountedRaft != null)
                return _mountedRaft.GetBody();
            if (_mountedDreamRaft != null)
                return SharedWorldManager.GetDreamRaftBody(_mountedDreamRaft);
            return null;
        }

        private void UpdateMountedRaftState()
        {
            bool onRaft = (_playerFlags & PlayerStateFlags.OnRaft) != 0;
            if (!onRaft || IsInShip || IsAtFlightConsole || IsDead || IsPassengerOnShip)
            {
                ClearMountedRaft();
                return;
            }

            if (!AstroSyncHelper.TryToWorld(_playerRefBodyId, _playerTargetPos, _playerTargetRot, out Vector3 worldPos, out Quaternion worldRot))
            {
                ClearMountedRaft();
                return;
            }

            RaftController? matchedRaft = null;
            if (SharedWorldManager.TryGetLocalPlayerRaft(out RaftController? localRaft, out _) &&
                localRaft != null &&
                localRaft.gameObject.activeInHierarchy &&
                !localRaft.IsDockingOrDocked() &&
                localRaft.GetBody() != null &&
                !localRaft.GetBody().IsSuspended())
            {
                float maxDistSq = _mountedRaft == localRaft ? 400f : 196f;
                if ((localRaft.transform.position - worldPos).sqrMagnitude < maxDistSq)
                    matchedRaft = localRaft;
            }

            if (matchedRaft == null)
            {
                float bestDistSq = 196f; // within 14m
                foreach (var raft in SharedWorldManager.GetActiveRafts())
                {
                    if (raft == null || !raft.gameObject.activeInHierarchy || raft.IsDockingOrDocked())
                        continue;

                    OWRigidbody? rBody = raft.GetBody();
                    if (rBody == null || rBody.IsSuspended())
                        continue;

                    float limitSq = _mountedRaft == raft ? 400f : bestDistSq;
                    float dSq = (raft.transform.position - worldPos).sqrMagnitude;
                    if (dSq < limitSq)
                    {
                        bestDistSq = dSq;
                        matchedRaft = raft;
                    }
                }
            }

            DreamRaftController? matchedDreamRaft = null;
            if (matchedRaft == null)
            {
                if (SharedWorldManager.TryGetLocalPlayerDreamRaft(out DreamRaftController? localDreamRaft, out _) &&
                    localDreamRaft != null &&
                    localDreamRaft.gameObject.activeInHierarchy)
                {
                    OWRigidbody? drBody = SharedWorldManager.GetDreamRaftBody(localDreamRaft);
                    float maxDistSq = _mountedDreamRaft == localDreamRaft ? 400f : 196f;
                    if (drBody != null && !drBody.IsSuspended() && (localDreamRaft.transform.position - worldPos).sqrMagnitude < maxDistSq)
                        matchedDreamRaft = localDreamRaft;
                }

                if (matchedDreamRaft == null)
                {
                    float bestDreamDistSq = 196f; // within 14m
                    foreach (var dRaft in SharedWorldManager.GetActiveDreamRafts())
                    {
                        if (dRaft == null || !dRaft.gameObject.activeInHierarchy)
                            continue;

                        OWRigidbody? drBody = SharedWorldManager.GetDreamRaftBody(dRaft);
                        if (drBody == null || drBody.IsSuspended())
                            continue;

                        float limitSq = _mountedDreamRaft == dRaft ? 400f : bestDreamDistSq;
                        float dSq = (dRaft.transform.position - worldPos).sqrMagnitude;
                        if (dSq < limitSq)
                        {
                            bestDreamDistSq = dSq;
                            matchedDreamRaft = dRaft;
                        }
                    }
                }
            }

            Transform? matchedTransform = matchedRaft != null
                ? matchedRaft.transform
                : (matchedDreamRaft != null ? matchedDreamRaft.transform : null);

            if (matchedTransform != null)
            {
                Vector3 rawOffset = _playerTargetVel;
                Vector3 raftOffset;
                if (rawOffset.sqrMagnitude >= 0.001f &&
                    Mathf.Abs(rawOffset.x) < 3.5f &&
                    Mathf.Abs(rawOffset.z) < 3.5f &&
                    rawOffset.y > -1.5f &&
                    rawOffset.y < 3.5f)
                {
                    raftOffset = new Vector3(
                        Mathf.Clamp(rawOffset.x, -2.3f, 2.3f),
                        Mathf.Clamp(rawOffset.y, 0.2f, 2.3f),
                        Mathf.Clamp(rawOffset.z, -2.3f, 2.3f));
                }
                else
                {
                    Vector3 fallbackLocal = matchedTransform.InverseTransformPoint(worldPos);
                    raftOffset = new Vector3(
                        Mathf.Clamp(fallbackLocal.x, -2.3f, 2.3f),
                        Mathf.Clamp(fallbackLocal.y, 0.2f, 2.3f),
                        Mathf.Clamp(fallbackLocal.z, -2.3f, 2.3f));
                }

                Quaternion matchedLocalRot = Quaternion.Inverse(matchedTransform.rotation) * worldRot;

                if (_mountedRaft != matchedRaft || _mountedDreamRaft != matchedDreamRaft)
                {
                    _mountedRaft = matchedRaft;
                    _mountedDreamRaft = matchedDreamRaft;
                    _mountedRaftLocalPos = raftOffset;
                    _mountedRaftLocalRot = matchedLocalRot;
                }
                _mountedRaftTargetLocalPos = raftOffset;
                _mountedRaftTargetLocalRot = matchedLocalRot;
            }
            else
            {
                ClearMountedRaft();
            }
        }

        public void ApplyShipState(ShipStatePacket pkt)
        {
            Vector3 pos = new Vector3(pkt.Position.X, pkt.Position.Y, pkt.Position.Z);
            Quaternion rot = new Quaternion(pkt.Rotation.X, pkt.Rotation.Y, pkt.Rotation.Z, pkt.Rotation.W);
            if (rot.x == 0f && rot.y == 0f && rot.z == 0f && rot.w == 0f)
                rot = Quaternion.identity;

            if (!_hasShipState)
            {
                _shipRefBodyId = pkt.RefBodyId;
                _shipCurrPos = pos;
                _shipCurrRot = rot;
                _shipSmoothVel = Vector3.zero;
                _hasShipState = true;
            }
            else if (_shipRefBodyId != pkt.RefBodyId)
            {
                bool converted = false;
                if (AstroSyncHelper.TryToWorld(_shipRefBodyId, _shipCurrPos, _shipCurrRot, out Vector3 oldWorldPos, out Quaternion oldWorldRot) &&
                    AstroSyncHelper.TryToWorld(pkt.RefBodyId, pos, rot, out Vector3 newWorldPos, out _) &&
                    (oldWorldPos - newWorldPos).sqrMagnitude < 2500f)
                {
                    AstroObject? newRef = AstroSyncHelper.ResolveReference(pkt.RefBodyId);
                    if (newRef != null)
                    {
                        _shipCurrPos = newRef.transform.InverseTransformPoint(oldWorldPos);
                        _shipCurrRot = Quaternion.Inverse(newRef.transform.rotation) * oldWorldRot;
                        _shipSmoothVel = newRef.transform.InverseTransformDirection(GetShipWorldVelocity());
                        converted = true;
                    }
                }

                _shipRefBodyId = pkt.RefBodyId;
                if (!converted)
                {
                    _shipCurrPos = pos;
                    _shipCurrRot = rot;
                    _shipSmoothVel = Vector3.zero;
                }
            }

            _shipTargetPos = pos;
            _shipTargetRot = rot;
            _shipTargetVel = new Vector3(pkt.Velocity.X, pkt.Velocity.Y, pkt.Velocity.Z);
            _lastShipPacketTime = Time.unscaledTime;
            _shipThrusters = pkt.ThrustersActive;
        }

        public Vector3 GetPlayerWorldVelocity()
        {
            if ((IsInShip || IsAtFlightConsole || IsPassengerOnShip) && Locator.GetShipBody() != null)
                return Locator.GetShipBody().GetVelocity();
            OWRigidbody? mountedBody = GetMountedRaftBody();
            if (mountedBody != null)
                return mountedBody.GetVelocity();
            if ((_playerFlags & PlayerStateFlags.OnRaft) != 0)
                return Vector3.zero;

            var refBody = AstroSyncHelper.ResolveReference(_playerRefBodyId);
            if (refBody != null)
                return AstroSyncHelper.ToWorldVelocity(refBody, _playerTargetVel);
            return _playerTargetVel;
        }

        public Vector3 GetShipWorldVelocity()
        {
            var refBody = AstroSyncHelper.ResolveReference(_shipRefBodyId);
            if (refBody != null)
                return AstroSyncHelper.ToWorldVelocity(refBody, _shipTargetVel);
            return _shipTargetVel;
        }

        public void ApplyProbeState(ProbeStatePacket pkt)
        {
            if (!pkt.IsLaunched)
            {
                _probeLaunched = false;
                return;
            }

            Vector3 pos = new Vector3(pkt.Position.X, pkt.Position.Y, pkt.Position.Z);
            Quaternion rot = new Quaternion(pkt.Rotation.X, pkt.Rotation.Y, pkt.Rotation.Z, pkt.Rotation.W);
            if (rot.x == 0f && rot.y == 0f && rot.z == 0f && rot.w == 0f)
                rot = Quaternion.identity;

            Quaternion camRot = new Quaternion(pkt.CameraRotation.X, pkt.CameraRotation.Y, pkt.CameraRotation.Z, pkt.CameraRotation.W);
            if (camRot.x == 0f && camRot.y == 0f && camRot.z == 0f && camRot.w == 0f)
                camRot = Quaternion.identity;

            if (!_probeLaunched || _probeRefBodyId != pkt.RefBodyId)
            {
                _probeRefBodyId = pkt.RefBodyId;
                _probeCurrPos = pos;
                _probeCurrRot = rot;
                _probeLaunched = true;
            }

            _probeTargetPos = pos;
            _probeTargetRot = rot;
            _probeCameraRot = camRot;
            _probeLightActive = pkt.LightActive;

            if (_probeLightComponent != null)
            {
                _probeLightComponent.enabled = _probeLightActive;
            }
        }

        public void AttachCarriedItem(OWItem item)
        {
            if (item == null) return;
            if (!_carriedItems.Contains(item))
            {
                _carriedItems.Add(item);
            }

            Transform parent = GetHandSocketTransform();
            item.transform.SetParent(parent, false);
            item.transform.localPosition = new Vector3(0f, 0f, 0.35f);
            item.transform.localRotation = Quaternion.identity;

            var rb = item.GetComponent<OWRigidbody>();
            if (rb != null)
            {
                rb.SetVelocity(Vector3.zero);
                rb.SetAngularVelocity(Vector3.zero);
                rb.enabled = false;
            }
        }

        public void DetachCarriedItem(OWItem item)
        {
            if (item == null) return;
            _carriedItems.Remove(item);
            item.transform.SetParent(null, true);
            var rb = item.GetComponent<OWRigidbody>();
            if (rb != null)
            {
                rb.enabled = true;
            }
        }

        private Transform GetHandSocketTransform()
        {
            if (_handSocketTransform != null) return _handSocketTransform;

            if (_playerAnimator != null && _playerAnimator.isHuman)
            {
                var rHand = _playerAnimator.GetBoneTransform(HumanBodyBones.RightHand);
                if (rHand != null)
                {
                    _handSocketTransform = rHand;
                    return _handSocketTransform;
                }
            }

            _handSocketTransform = _playerRoot.transform;
            return _handSocketTransform;
        }

        public bool TryGetPlayerWorldLocation(out Vector3 worldPos, out Quaternion worldRot, out int refBodyId)
        {
            if (!_hasPlayerState)
            {
                worldPos = Vector3.zero;
                worldRot = Quaternion.identity;
                refBodyId = -1;
                return false;
            }

            if ((IsInShip || IsAtFlightConsole || IsPassengerOnShip) && Locator.GetShipTransform() is Transform shipTf)
            {
                worldPos = shipTf.TransformPoint(_mountedShipLocalPos);
                worldRot = shipTf.rotation * _mountedShipLocalRot;
                refBodyId = _playerRefBodyId > 1 ? _playerRefBodyId : 2;
                return true;
            }

            if (HasActiveMountedRaft() && GetMountedRaftTransform() is Transform raftTf)
            {
                worldPos = raftTf.TransformPoint(_mountedRaftLocalPos);
                worldRot = raftTf.rotation * _mountedRaftLocalRot;
                refBodyId = _playerRefBodyId > 1 ? _playerRefBodyId : 2;
                return true;
            }

            if (_playerRoot != null && _playerRoot.activeInHierarchy)
            {
                worldPos = _playerRoot.transform.position;
                worldRot = _playerRoot.transform.rotation;
                refBodyId = _playerRefBodyId;
                return true;
            }

            refBodyId = _playerRefBodyId;
            return AstroSyncHelper.TryToWorld(_playerRefBodyId, _playerTargetPos, _playerTargetRot, out worldPos, out worldRot);
        }

        public bool TryGetShipWorldLocation(out Vector3 worldPos, out Quaternion worldRot, out int refBodyId)
        {
            if (!_hasShipState)
            {
                worldPos = Vector3.zero;
                worldRot = Quaternion.identity;
                refBodyId = -1;
                return false;
            }
            refBodyId = _shipRefBodyId;
            return AstroSyncHelper.TryToWorld(_shipRefBodyId, _shipCurrPos, _shipCurrRot, out worldPos, out worldRot);
        }

        public void Update(float dt)
        {
            float ts = Time.timeScale <= 0.001f ? 0f : Mathf.Max(Time.timeScale, 0f);
            float t = dt > 0f ? (1f - Mathf.Exp(-18f * dt)) : 0f;
            float mountT = dt > 0f ? (1f - Mathf.Exp(-28f * dt)) : 0f;
            float rotT = dt > 0f ? (1f - Mathf.Exp(-22f * dt)) : 0f;
            OWCamera? cam = Locator.GetActiveCamera();

            // ── Update Player Avatar ───────────────────────────────────────────
            bool inShip = IsInShip || IsAtFlightConsole || IsPassengerOnShip;
            bool isDead = (_playerFlags & PlayerStateFlags.IsDead) != 0;
            bool suppressShip = SuppressRemoteShipProxies && Locator.GetShipBody() != null;
            // In shared-ship mode, still render the remote player inside the real shared ship!
            bool showAvatar = _hasPlayerState && !isDead && (suppressShip || !inShip);

            if (showAvatar)
            {
                Vector3 worldPos;
                Quaternion worldRot;
                bool hasWorldPose;
                bool skipGroundAdjust = false;

                Transform? shipTf = inShip ? Locator.GetShipTransform() : null;
                if (inShip && shipTf != null)
                {
                    Vector3 prevShipLocal = _mountedShipLocalPos;
                    if ((_mountedShipLocalPos - _mountedShipTargetLocalPos).sqrMagnitude > 36f)
                    {
                        _mountedShipLocalPos = _mountedShipTargetLocalPos;
                        _mountedShipLocalRot = _mountedShipTargetLocalRot;
                        _mountedAnimWorldVel = Vector3.zero;
                    }
                    else if (dt > 0f)
                    {
                        _mountedShipLocalPos = Vector3.Lerp(_mountedShipLocalPos, _mountedShipTargetLocalPos, mountT);
                        _mountedShipLocalRot = Quaternion.Slerp(_mountedShipLocalRot, _mountedShipTargetLocalRot, rotT);
                        _mountedAnimWorldVel = dt > 0.0001f
                            ? shipTf.TransformDirection((_mountedShipLocalPos - prevShipLocal) / dt)
                            : Vector3.zero;
                    }
                    else
                    {
                        _mountedAnimWorldVel = Vector3.zero;
                    }
                    worldPos = shipTf.TransformPoint(_mountedShipLocalPos);
                    worldRot = shipTf.rotation * _mountedShipLocalRot;
                    hasWorldPose = true;
                    skipGroundAdjust = true;
                }
                else if (HasActiveMountedRaft())
                {
                    Transform mountedTf = GetMountedRaftTransform()!;
                    Vector3 prevRaftLocal = _mountedRaftLocalPos;
                    if ((_mountedRaftLocalPos - _mountedRaftTargetLocalPos).sqrMagnitude > 36f)
                    {
                        _mountedRaftLocalPos = _mountedRaftTargetLocalPos;
                        _mountedRaftLocalRot = _mountedRaftTargetLocalRot;
                        _mountedAnimWorldVel = Vector3.zero;
                    }
                    else if (dt > 0f)
                    {
                        _mountedRaftLocalPos = Vector3.Lerp(_mountedRaftLocalPos, _mountedRaftTargetLocalPos, mountT);
                        _mountedRaftLocalRot = Quaternion.Slerp(_mountedRaftLocalRot, _mountedRaftTargetLocalRot, rotT);
                        _mountedAnimWorldVel = dt > 0.0001f
                            ? mountedTf.TransformDirection((_mountedRaftLocalPos - prevRaftLocal) / dt)
                            : Vector3.zero;
                    }
                    else
                    {
                        _mountedAnimWorldVel = Vector3.zero;
                    }

                    Vector3 candidateWorldPos = mountedTf.TransformPoint(_mountedRaftLocalPos);
                    if (AstroSyncHelper.TryToWorld(_playerRefBodyId, _playerTargetPos, _playerTargetRot, out Vector3 trueWorldPos, out _) &&
                        (candidateWorldPos - trueWorldPos).sqrMagnitude > 400f)
                    {
                        ClearMountedRaft();
                        if (dt > 0f)
                        {
                            float age = Mathf.Clamp(Time.unscaledTime - _lastPlayerPacketTime, 0f, 0.12f) * ts;
                            Vector3 pred = _playerTargetPos + _playerTargetVel * age;
                            _playerCurrPos = Vector3.SmoothDamp(_playerCurrPos, pred, ref _playerSmoothVel, 0.055f, Mathf.Infinity, dt);
                            _playerCurrRot = Quaternion.Slerp(_playerCurrRot, _playerTargetRot, rotT);
                        }
                        hasWorldPose = AstroSyncHelper.TryToWorld(_playerRefBodyId, _playerCurrPos, _playerCurrRot, out worldPos, out worldRot);
                    }
                    else
                    {
                        worldPos = candidateWorldPos;
                        worldRot = mountedTf.rotation * _mountedRaftLocalRot;
                        hasWorldPose = true;
                        skipGroundAdjust = true;
                    }
                }
                else
                {
                    _mountedAnimWorldVel = Vector3.zero;
                    ClearMountedRaft();
                    float age = Mathf.Clamp(Time.unscaledTime - _lastPlayerPacketTime, 0f, 0.12f) * ts;
                    Vector3 predictedPos = _playerTargetPos + _playerTargetVel * age;
                    Quaternion predictedRot = _playerTargetRot;
                    if (_playerAngularVel.sqrMagnitude > 0.0001f && _playerAngularVel.sqrMagnitude < 2500f)
                    {
                        float angleDeg = _playerAngularVel.magnitude * Mathf.Rad2Deg * age;
                        predictedRot = Quaternion.AngleAxis(angleDeg, _playerAngularVel.normalized) * _playerTargetRot;
                    }

                    if ((_playerCurrPos - predictedPos).sqrMagnitude > 2500f)
                    {
                        _playerCurrPos = predictedPos;
                        _playerCurrRot = predictedRot;
                        _playerSmoothVel = Vector3.zero;
                    }
                    else if (dt > 0f)
                    {
                        _playerCurrPos = Vector3.SmoothDamp(_playerCurrPos, predictedPos, ref _playerSmoothVel, 0.055f, Mathf.Infinity, dt);
                        _playerCurrRot = Quaternion.Slerp(_playerCurrRot, predictedRot, rotT);
                    }

                    hasWorldPose = AstroSyncHelper.TryToWorld(_playerRefBodyId, _playerCurrPos, _playerCurrRot, out worldPos, out worldRot);
                }

                if (hasWorldPose)
                {
                    bool wearingSuit = (_playerFlags & PlayerStateFlags.WearingSuit) != 0 && !IsInDreamWorld;
                    UpdateSuitVisualState(wearingSuit);

                    bool jetpackOn = wearingSuit && (_playerFlags & PlayerStateFlags.JetpackOn) != 0;
                    _lastGroundLift = 0f;
                    if (!skipGroundAdjust)
                    {
                        Vector3 adjustedPos = AdjustForGroundSurface(worldPos, worldRot, jetpackOn, inShip);
                        Vector3 upDir = worldRot * Vector3.up;
                        _lastGroundLift = Vector3.Dot(adjustedPos - worldPos, upDir);
                        worldPos = adjustedPos;
                    }

                    if (!_playerRoot.activeSelf)
                        _playerRoot.SetActive(true);

                    _playerRoot.transform.SetPositionAndRotation(worldPos, worldRot);

                    for (int i = 0; i < _playerThrusterRenderers.Count; i++)
                    {
                        if (_playerThrusterRenderers[i] != null && _playerThrusterRenderers[i].enabled != jetpackOn)
                            _playerThrusterRenderers[i].enabled = jetpackOn;
                    }
                    if (_fallbackJetpackFlame != null && _fallbackJetpackFlame.activeSelf != jetpackOn)
                        _fallbackJetpackFlame.SetActive(jetpackOn);

                    bool flashOn = FlashlightOn;
                    bool lanternFocused = LanternFocused;
                    bool lanternLit = LanternLit;
                    bool anyLight = flashOn || lanternFocused || lanternLit;
                    if (_flashlight.enabled != anyLight)
                        _flashlight.enabled = anyLight;

                    int targetLightMode = flashOn ? 1 : (lanternFocused ? 2 : (lanternLit ? 3 : 0));
                    if (targetLightMode != _appliedLightMode)
                    {
                        _appliedLightMode = targetLightMode;
                        if (targetLightMode == 1)
                            ApplyLightPreset(_flashlight, GetFlashlightPreset());
                        else if (targetLightMode == 2)
                            ApplyLightPreset(_flashlight, GetLanternPreset(focused: true));
                        else if (targetLightMode == 3)
                            ApplyLightPreset(_flashlight, GetLanternPreset(focused: false));
                    }
                    if (_flashlightBulb != null && _flashlightBulb.activeSelf != flashOn)
                        _flashlightBulb.SetActive(flashOn);

                    UpdatePlayerAnimator(dt, jetpackOn);

                    Transform? billboardCamTf = (SharedWorldManager.IsLocalSpectating && SpectatorCameraTransform != null)
                        ? SpectatorCameraTransform
                        : cam?.transform;
                    if (billboardCamTf != null && !_spectatorHideHead)
                        Billboard(_playerNameTagTransform, billboardCamTf);
                }
                else if (_playerRoot.activeSelf)
                {
                    _playerRoot.SetActive(false);
                }
            }
            else if (_playerRoot.activeSelf)
            {
                _playerRoot.SetActive(false);
            }

            // ── Update Ship Proxy ──────────────────────────────────────────────
            if (suppressShip)
            {
                if (_shipRoot.activeSelf)
                    _shipRoot.SetActive(false);
            }
            else if (_hasShipState)
            {
                float shipAge = Mathf.Clamp(Time.unscaledTime - _lastShipPacketTime, 0f, 0.12f) * ts;
                Vector3 shipPred = _shipTargetPos + _shipTargetVel * shipAge;
                if ((_shipCurrPos - shipPred).sqrMagnitude > 2500f)
                {
                    _shipCurrPos = shipPred;
                    _shipCurrRot = _shipTargetRot;
                    _shipSmoothVel = Vector3.zero;
                }
                else if (dt > 0f)
                {
                    _shipCurrPos = Vector3.SmoothDamp(_shipCurrPos, shipPred, ref _shipSmoothVel, 0.06f, Mathf.Infinity, dt);
                    _shipCurrRot = Quaternion.Slerp(_shipCurrRot, _shipTargetRot, rotT);
                }

                if (AstroSyncHelper.TryToWorld(_shipRefBodyId, _shipCurrPos, _shipCurrRot, out Vector3 shipPos, out Quaternion shipRot))
                {
                    if (!_shipRoot.activeSelf)
                        _shipRoot.SetActive(true);

                    _shipRoot.transform.SetPositionAndRotation(shipPos, shipRot);

                    for (int i = 0; i < _shipThrusterRenderers.Count; i++)
                    {
                        if (_shipThrusterRenderers[i] != null && _shipThrusterRenderers[i].enabled != _shipThrusters)
                            _shipThrusterRenderers[i].enabled = _shipThrusters;
                    }
                    if (_fallbackShipFlame != null && _fallbackShipFlame.activeSelf != _shipThrusters)
                        _fallbackShipFlame.SetActive(_shipThrusters);

                    _shipNameText.text = inShip ? $"{PlayerName} [In Ship]" : $"[Ship] {PlayerName}";
                    if (cam != null)
                        Billboard(_shipNameTagTransform, cam.transform);
                }
                else if (_shipRoot.activeSelf)
                {
                    _shipRoot.SetActive(false);
                }
            }

            // ── Update Remote Little Scout ─────────────────────────────────────
            if (_probeLaunched)
            {
                _probeCurrPos = Vector3.Lerp(_probeCurrPos, _probeTargetPos, t);
                _probeCurrRot = Quaternion.Slerp(_probeCurrRot, _probeTargetRot, t);

                if (AstroSyncHelper.TryToWorld(_probeRefBodyId, _probeCurrPos, _probeCurrRot, out Vector3 probePos, out Quaternion probeRot))
                {
                    if (!_probeRoot.activeSelf)
                        _probeRoot.SetActive(true);

                    Quaternion finalProbeRot = probeRot;
                    if (_probeCameraRot.x != 0f || _probeCameraRot.y != 0f || _probeCameraRot.z != 0f || _probeCameraRot.w != 0f)
                    {
                        finalProbeRot = probeRot * _probeCameraRot;
                    }
                    _probeRoot.transform.SetPositionAndRotation(probePos, finalProbeRot);
                    if (cam != null)
                        Billboard(_probeNameTagTransform, cam.transform);
                }
                else if (_probeRoot.activeSelf)
                {
                    _probeRoot.SetActive(false);
                }
            }
            else if (_probeRoot.activeSelf)
            {
                _probeRoot.SetActive(false);
            }
        }

        public void LateUpdate()
        {
            if (_playerRoot == null)
                return;

            OWCamera? cam = Locator.GetActiveCamera();

            if (_playerRoot.activeSelf)
            {
                if (IsInShip || IsAtFlightConsole || IsPassengerOnShip)
                {
                    Transform? shipTf = Locator.GetShipTransform();
                    if (shipTf != null)
                    {
                        _playerRoot.transform.SetPositionAndRotation(shipTf.TransformPoint(_mountedShipLocalPos), shipTf.rotation * _mountedShipLocalRot);
                    }
                }
                else if (HasActiveMountedRaft())
                {
                    Transform mountedTf = GetMountedRaftTransform()!;
                    Vector3 candidateWorldPos = mountedTf.TransformPoint(_mountedRaftLocalPos);
                    if (!AstroSyncHelper.TryToWorld(_playerRefBodyId, _playerTargetPos, _playerTargetRot, out Vector3 trueWorldPos, out _) ||
                        (candidateWorldPos - trueWorldPos).sqrMagnitude <= 400f)
                    {
                        _playerRoot.transform.SetPositionAndRotation(
                            candidateWorldPos,
                            mountedTf.rotation * _mountedRaftLocalRot);
                    }
                    else
                    {
                        _mountedAnimWorldVel = Vector3.zero;
                        ClearMountedRaft();
                    }
                }
                else if (_hasPlayerState && AstroSyncHelper.TryToWorld(_playerRefBodyId, _playerCurrPos, _playerCurrRot, out Vector3 lateWorldPos, out Quaternion lateWorldRot))
                {
                    // Re-project after FixedUpdate so rotating bodies (e.g. The Stranger) & floating-origin shifts stay locked without 1-frame drift.
                    if (Mathf.Abs(_lastGroundLift) > 0.0001f)
                        lateWorldPos += (lateWorldRot * Vector3.up) * _lastGroundLift;
                    _playerRoot.transform.SetPositionAndRotation(lateWorldPos, lateWorldRot);
                }

                if (cam != null && !_spectatorHideHead)
                    Billboard(_playerNameTagTransform, cam.transform);

                ApplyCameraPitchToHead();
            }

            if (_shipRoot != null && _shipRoot.activeSelf && _hasShipState &&
                AstroSyncHelper.TryToWorld(_shipRefBodyId, _shipCurrPos, _shipCurrRot, out Vector3 lateShipPos, out Quaternion lateShipRot))
            {
                _shipRoot.transform.SetPositionAndRotation(lateShipPos, lateShipRot);
                if (cam != null)
                    Billboard(_shipNameTagTransform, cam.transform);
            }
        }

        private void ApplyCameraPitchToHead()
        {
            float pitch = Mathf.Clamp(_playerCameraPitch, -85f, 85f);
            if (_playerAnimator != null && _playerAnimator.isHuman)
            {
                var headBone = _playerAnimator.GetBoneTransform(HumanBodyBones.Head);
                if (headBone != null)
                {
                    headBone.localRotation = Quaternion.Euler(pitch, 0f, 0f);
                    return;
                }
            }

            // Fallback for visual nodes tagged with HeadTag or fallback model head
            foreach (var r in _headRenderers)
            {
                if (r != null && r.transform != null)
                {
                    r.transform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
                }
            }
        }

        private void UpdatePlayerAnimator(float dt, bool jetpackOn)
        {
            if (_playerAnimator == null || !_playerAnimator.isActiveAndEnabled)
                return;

            Vector3 bodyLocalVel;
            if (IsInShip || IsAtFlightConsole || IsPassengerOnShip)
            {
                if (IsAtFlightConsole || IsPassengerOnShip)
                    bodyLocalVel = Vector3.zero;
                else
                    bodyLocalVel = _playerRoot.transform.InverseTransformDirection(_mountedAnimWorldVel);
            }
            else if (HasActiveMountedRaft())
            {
                bodyLocalVel = _playerRoot.transform.InverseTransformDirection(_mountedAnimWorldVel);
            }
            else if ((_playerFlags & PlayerStateFlags.OnRaft) != 0)
            {
                // When OnRaft is flagged, _playerTargetVel carries the raft-local offset rather than world velocity.
                bodyLocalVel = Vector3.zero;
            }
            else
            {
                // Convert AstroObject-local velocity into the remote player's local body frame (immune to floating origin)
                AstroObject? refAstro = AstroSyncHelper.ResolveReference(_playerRefBodyId);
                Vector3 worldVel = refAstro != null
                    ? refAstro.transform.TransformDirection(_playerTargetVel)
                    : _playerTargetVel;
                bodyLocalVel = _playerRoot.transform.InverseTransformDirection(worldVel);
            }

            _smoothedAnimLocalVel = Vector3.Lerp(_smoothedAnimLocalVel, bodyLocalVel, Mathf.Clamp01(dt * 12f));
            if (_smoothedAnimLocalVel.sqrMagnitude < 0.01f && bodyLocalVel.sqrMagnitude < 0.01f)
                _smoothedAnimLocalVel = Vector3.zero;

            bool grounded = !jetpackOn && Mathf.Abs(_smoothedAnimLocalVel.y) < 1.5f;
            _playerAnimator.SetFloat("RunSpeedX", Mathf.Clamp(_smoothedAnimLocalVel.x / 3f, -2f, 2f));
            _playerAnimator.SetFloat("RunSpeedY", Mathf.Clamp(_smoothedAnimLocalVel.z / 3f, -2f, 2f));
            _playerAnimator.SetFloat("TurnSpeed", 0f);
            _playerAnimator.SetBool("Grounded", grounded);
            _playerAnimator.SetBool("InZeroG", !grounded && !jetpackOn);
            _playerAnimator.SetBool("UsingJetpack", jetpackOn);
            _playerAnimator.SetFloat("FreefallSpeed", grounded ? 0f : _smoothedAnimLocalVel.y);
        }

        private Vector3 AdjustForGroundSurface(Vector3 worldPos, Quaternion worldRot, bool jetpackOn, bool inShip)
        {
            if (IsPassengerOnShip)
                return worldPos;

            Vector3 up = (worldRot * Vector3.up).normalized;
            if (up.sqrMagnitude < 0.1f)
                up = Vector3.up;

            const float probeStartHeight = 2.8f;
            float maxRayDist = jetpackOn ? 3.85f : 5.6f;
            Vector3 rayOrigin = worldPos + up * probeStartHeight;

            int mask;
            try
            {
                mask = OWLayerMask.groundMask | OWLayerMask.physicalMask;
            }
            catch
            {
                mask = 0;
            }
            if (mask == 0)
                mask = LayerMask.GetMask("Default", "Terrain", "Primitive");

            int hitCount = Physics.RaycastNonAlloc(rayOrigin, -up, GroundHits, maxRayDist, mask, QueryTriggerInteraction.Ignore);
            if (hitCount <= 0)
                return worldPos;

            Collider? localCol = Locator.GetPlayerCollider();
            Rigidbody? localRb = Locator.GetPlayerBody()?.GetRigidbody();

            bool found = false;
            RaycastHit bestHit = default;
            float bestDist = float.MaxValue;

            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit hit = GroundHits[i];
                if (hit.collider == null || hit.collider.isTrigger)
                    continue;
                if (hit.collider == localCol || (localRb != null && hit.rigidbody == localRb))
                    continue;
                if (Vector3.Dot(hit.normal, up) <= 0.25f)
                    continue;
                if (hit.distance < bestDist)
                {
                    bestDist = hit.distance;
                    bestHit = hit;
                    found = true;
                }
            }

            if (!found)
                return worldPos;

            // Player visual feet sit 1.0m below worldPos along -up (clonedRoot localPosition.y = -1f).
            const float nominalFeetDist = probeStartHeight + 1.0f;
            if (bestHit.distance < nominalFeetDist || (!jetpackOn && !inShip && bestHit.distance <= nominalFeetDist + 1.6f))
            {
                return bestHit.point + up * 1.0f;
            }

            return worldPos;
        }

        public void SetFirstPersonSpectatorMode(bool hideHead)
        {
            if (_spectatorHideHead == hideHead)
                return;
            _spectatorHideHead = hideHead;
            ApplyHeadVisibility();
        }

        public bool TryGetSpectatorPose(out Vector3 eyePos, out Quaternion eyeRot, out Vector3 bodyPos, out Quaternion bodyRot)
        {
            if (!_hasPlayerState || IsDead || _playerRoot == null)
            {
                eyePos = Vector3.zero;
                eyeRot = Quaternion.identity;
                bodyPos = Vector3.zero;
                bodyRot = Quaternion.identity;
                return false;
            }

            if (_playerRoot.activeInHierarchy)
            {
                bodyPos = _playerRoot.transform.position;
                bodyRot = _playerRoot.transform.rotation;
            }
            else if (!TryGetPlayerWorldLocation(out bodyPos, out bodyRot, out _))
            {
                eyePos = Vector3.zero;
                eyeRot = Quaternion.identity;
                return false;
            }

            eyePos = bodyPos + bodyRot * new Vector3(0f, 0.90f, 0.26f);
            eyeRot = bodyRot;
            return true;
        }

        private void ApplyHeadVisibility()
        {
            bool visible = !_spectatorHideHead;
            for (int i = 0; i < _headRenderers.Count; i++)
            {
                Renderer? r = _headRenderers[i];
                if (r != null && r.enabled != visible)
                    r.enabled = visible;
            }
            if (_playerNameTagTransform != null && _playerNameTagTransform.gameObject.activeSelf != visible)
                _playerNameTagTransform.gameObject.SetActive(visible);
        }

        private static bool IsRendererOnHeadHierarchy(Transform tf, Transform stopAt)
        {
            Transform? cur = tf;
            while (cur != null && cur != stopAt)
            {
                if (cur.name.Contains(ModelTemplateCache.HeadTag))
                    return true;
                cur = cur.parent;
            }
            return false;
        }

        private static void ApplyLightPreset(Light dst, in LightPreset preset)
        {
            if (dst == null || !preset.Valid)
                return;
            dst.color = preset.Color;
            dst.range = preset.Range;
            dst.spotAngle = preset.SpotAngle;
            if (preset.InnerSpotAngle > 0f && preset.InnerSpotAngle <= preset.SpotAngle)
                dst.innerSpotAngle = preset.InnerSpotAngle;
            dst.intensity = preset.Intensity;
            dst.bounceIntensity = preset.BounceIntensity;
            dst.cookie = preset.Cookie;
            dst.shadows = preset.Shadows;
            dst.shadowStrength = preset.ShadowStrength;
        }

        private static LightPreset GetFlashlightPreset()
        {
            if (_cachedFlashlightPreset.Valid)
                return _cachedFlashlightPreset;

            try
            {
                Flashlight? localFlash = Locator.GetFlashlight();
                OWLight2[]? lights = localFlash?.GetLights();
                if (lights != null)
                {
                    OWLight2? bestOwLight = null;
                    Light? bestLight = null;
                    for (int i = 0; i < lights.Length; i++)
                    {
                        OWLight2? owl = lights[i];
                        Light? l = owl != null ? owl.GetLight() : null;
                        if (l == null) continue;
                        if (l.type == LightType.Spot)
                        {
                            bestOwLight = owl;
                            bestLight = l;
                            break;
                        }
                        if (bestLight == null)
                        {
                            bestOwLight = owl;
                            bestLight = l;
                        }
                    }

                    if (bestLight != null)
                    {
                        float intensity = ReadOwLightBaseIntensity(bestOwLight, bestLight);
                        _cachedFlashlightPreset = new LightPreset
                        {
                            Valid = true,
                            Color = bestLight.color,
                            Range = bestLight.range > 1f ? bestLight.range : 30f,
                            SpotAngle = bestLight.spotAngle > 5f ? bestLight.spotAngle : 55f,
                            InnerSpotAngle = bestLight.innerSpotAngle,
                            Intensity = intensity > 0.01f ? intensity : 1.25f,
                            BounceIntensity = bestLight.bounceIntensity,
                            Cookie = bestLight.cookie,
                            Shadows = bestLight.shadows,
                            ShadowStrength = bestLight.shadowStrength
                        };
                        return _cachedFlashlightPreset;
                    }
                }
            }
            catch { }

            return new LightPreset
            {
                Valid = true,
                Color = new Color(1f, 0.96f, 0.88f, 1f),
                Range = 30f,
                SpotAngle = 55f,
                Intensity = 1.25f,
                BounceIntensity = 1f,
                Shadows = LightShadows.None,
                ShadowStrength = 0.8f
            };
        }

        private static LightPreset GetLanternPreset(bool focused)
        {
            ref LightPreset cached = ref (focused ? ref _cachedLanternFocusedPreset : ref _cachedLanternUnfocusedPreset);
            if (cached.Valid)
                return cached;

            try
            {
                DreamLanternController? ctrl = Locator.GetDreamWorldController()?.GetPlayerLantern()?.GetLanternController();
                OWLight2? owLight = ctrl != null ? (ctrl.GetLight() ?? (LanternLightField?.GetValue(ctrl) as OWLight2)) : null;
                Light? l = owLight != null ? owLight.GetLight() : null;
                float intensity = l != null ? ReadOwLightBaseIntensity(owLight, l) : 0f;

                if (ctrl == null || l == null || intensity <= 0.05f)
                {
                    foreach (var cand in Resources.FindObjectsOfTypeAll<DreamLanternController>())
                    {
                        if (cand == null || !cand.gameObject.scene.IsValid())
                            continue;
                        OWLight2? candOw = cand.GetLight() ?? (LanternLightField?.GetValue(cand) as OWLight2);
                        Light? candLight = candOw != null ? candOw.GetLight() : null;
                        if (candLight == null)
                            continue;
                        float candInt = ReadOwLightBaseIntensity(candOw, candLight);
                        if (candInt > 0.05f)
                        {
                            ctrl = cand;
                            owLight = candOw;
                            l = candLight;
                            intensity = candInt;
                            break;
                        }
                    }
                }

                if (ctrl != null && l != null && intensity > 0.05f)
                {
                    float minRange = LanternMinRangeField != null ? (float)LanternMinRangeField.GetValue(ctrl) : 10f;
                    float maxRange = LanternMaxRangeField != null ? (float)LanternMaxRangeField.GetValue(ctrl) : 30f;
                    float minAngle = LanternMinAngleField != null ? (float)LanternMinAngleField.GetValue(ctrl) : 30f;
                    float maxAngle = LanternMaxAngleField != null ? (float)LanternMaxAngleField.GetValue(ctrl) : 110f;
                    cached = new LightPreset
                    {
                        Valid = true,
                        Color = l.color,
                        Range = focused
                            ? (maxRange > 1f ? maxRange : (l.range > 1f ? l.range : 30f))
                            : (minRange > 0.5f ? minRange : 10f),
                        SpotAngle = focused
                            ? (minAngle > 5f ? minAngle : (l.spotAngle > 5f ? l.spotAngle : 30f))
                            : (maxAngle > 5f ? maxAngle : 110f),
                        InnerSpotAngle = l.innerSpotAngle,
                        Intensity = intensity,
                        BounceIntensity = l.bounceIntensity,
                        Cookie = l.cookie,
                        Shadows = l.shadows,
                        ShadowStrength = l.shadowStrength
                    };
                    return cached;
                }
            }
            catch { }

            return new LightPreset
            {
                Valid = true,
                Color = new Color(0.55f, 1.0f, 0.72f, 1f),
                Range = focused ? 30f : 10f,
                SpotAngle = focused ? 30f : 110f,
                Intensity = 1.4f,
                BounceIntensity = 1f,
                Shadows = LightShadows.None,
                ShadowStrength = 0.8f
            };
        }

        private static float ReadOwLightBaseIntensity(OWLight2? owLight, Light unityLight)
        {
            if (owLight != null)
            {
                float gameplayInt = OwLightGameplayIntensityField != null ? (float)OwLightGameplayIntensityField.GetValue(owLight) : 0f;
                float intScale = OwLightIntensityScaleField != null ? (float)OwLightIntensityScaleField.GetValue(owLight) : 1f;
                if (gameplayInt > 0.01f)
                    return gameplayInt * (intScale > 0.01f ? intScale : 1f);
            }
            return unityLight.intensity;
        }

        public void Destroy()
        {
            _activeProxies.Remove(this);
            ClearPlayerVisual();
            ClearShipVisual();
            ClearMaterialList(_probeFallbackMaterials);
            if (_playerRoot != null) Object.Destroy(_playerRoot);
            if (_shipRoot != null) Object.Destroy(_shipRoot);
            if (_probeRoot != null) Object.Destroy(_probeRoot);
        }

        private void UpdateSuitVisualState(bool wearingSuit)
        {
            if (_suitedVisualGroup != null && _unsuitedVisualGroup != null)
            {
                if (_suitedVisualGroup.activeSelf != wearingSuit)
                    _suitedVisualGroup.SetActive(wearingSuit);
                bool showUnsuited = !wearingSuit;
                if (_unsuitedVisualGroup.activeSelf != showUnsuited)
                    _unsuitedVisualGroup.SetActive(showUnsuited);
            }

            if (_fallbackHelmetVisor != null && _fallbackHelmetVisor.activeSelf != wearingSuit)
                _fallbackHelmetVisor.SetActive(wearingSuit);
            if (_fallbackJetpackPack != null && _fallbackJetpackPack.activeSelf != wearingSuit)
                _fallbackJetpackPack.SetActive(wearingSuit);
            if (_spectatorHideHead)
                ApplyHeadVisibility();
        }

        public static void ClearLightPresets()
        {
            _cachedFlashlightPreset = default;
            _cachedLanternUnfocusedPreset = default;
            _cachedLanternFocusedPreset = default;
        }

        private void ClearPlayerVisual()
        {
            _playerThrusterRenderers.Clear();
            _headRenderers.Clear();
            _suitedVisualGroup = null;
            _unsuitedVisualGroup = null;
            _fallbackHelmetVisor = null;
            _fallbackJetpackPack = null;
            _playerAnimator = null;
            _handSocketTransform = null;
            _fallbackJetpackFlame = null;
            _flashlightBulb = null;
            if (_playerVisual != null)
            {
                Object.Destroy(_playerVisual);
                _playerVisual = null;
            }
            ClearMaterialList(_playerFallbackMaterials);
        }

        private void ClearShipVisual()
        {
            _shipThrusterRenderers.Clear();
            _fallbackShipFlame = null;
            if (_shipVisual != null)
            {
                Object.Destroy(_shipVisual);
                _shipVisual = null;
            }
            ClearMaterialList(_shipFallbackMaterials);
        }

        private static void ClearMaterialList(List<Material> materials)
        {
            for (int i = materials.Count - 1; i >= 0; i--)
            {
                if (materials[i] != null)
                    Object.Destroy(materials[i]);
            }
            materials.Clear();
        }

        private static GameObject CreateFallbackPart(
            PrimitiveType type,
            Transform parent,
            Color color,
            Vector3 localPos,
            Vector3 localScale,
            List<Material> materialBucket,
            Vector3? localEuler = null,
            bool unlit = false)
        {
            var go = GameObject.CreatePrimitive(type);
            var col = go.GetComponent<Collider>();
            if (col != null)
                Object.Destroy(col);

            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            if (localEuler.HasValue)
                go.transform.localEulerAngles = localEuler.Value;

            var renderer = go.GetComponent<Renderer>();
            if (renderer != null)
            {
                Shader shader = unlit
                    ? (Shader.Find("Unlit/Color") ?? Shader.Find("Standard"))
                    : (Shader.Find("Standard") ?? Shader.Find("Diffuse"));
                var mat = new Material(shader) { color = color };
                renderer.material = mat;
                materialBucket.Add(mat);
            }

            return go;
        }

        private static (Transform TagTransform, TextMesh Mesh) CreateNameTag(Transform parent, string text, Vector3 localPos, Color color)
        {
            var go = new GameObject("NameTag");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;

            var tm = go.AddComponent<TextMesh>();
            tm.text = text;
            tm.characterSize = 0.14f;
            tm.fontSize = 36;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = color;
            return (go.transform, tm);
        }

        private static void Billboard(Transform tagTransform, Transform camTransform)
        {
            tagTransform.rotation = Quaternion.LookRotation(tagTransform.position - camTransform.position, camTransform.up);
        }
    }
}
