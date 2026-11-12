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
        private static readonly Color[] Palette =
        {
            new Color(0.95f, 0.45f, 0.15f), // Hearthian orange
            new Color(0.20f, 0.75f, 0.95f), // Nomai cyan
            new Color(0.45f, 0.90f, 0.40f), // Timber green
            new Color(0.95f, 0.80f, 0.20f), // Sun gold
            new Color(0.80f, 0.40f, 0.95f), // Quantum violet
            new Color(0.95f, 0.35f, 0.55f), // Rose
        };

        private readonly List<Material> _fallbackMaterials = new List<Material>();
        private readonly List<Renderer> _playerThrusterRenderers = new List<Renderer>();
        private readonly List<Renderer> _shipThrusterRenderers = new List<Renderer>();
        private readonly Color _accentColor;

        public uint PlayerId { get; }
        public string PlayerName { get; }

        // Player visual objects
        private readonly GameObject _playerRoot;
        private GameObject? _playerVisual;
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
        private PlayerStateFlags _playerFlags;
        private Vector3 _smoothedAnimLocalVel;

        // Ship interpolation state (in RefBodyId local space)
        private bool _hasShipState;
        private int _shipRefBodyId = -1;
        private Vector3 _shipCurrPos;
        private Vector3 _shipTargetPos;
        private Quaternion _shipCurrRot = Quaternion.identity;
        private Quaternion _shipTargetRot = Quaternion.identity;
        private Vector3 _shipTargetVel;
        private bool _shipThrusters;

        // Probe interpolation state
        private bool _probeLaunched;
        private int _probeRefBodyId = -1;
        private Vector3 _probeCurrPos;
        private Vector3 _probeTargetPos;
        private Quaternion _probeCurrRot = Quaternion.identity;
        private Quaternion _probeTargetRot = Quaternion.identity;

        public bool IsInShip => (_playerFlags & PlayerStateFlags.InShip) != 0;
        public bool IsDead => (_playerFlags & PlayerStateFlags.IsDead) != 0;
        public GameObject ShipRoot => _shipRoot;
        public Transform PlayerTransform => _playerRoot.transform;
        public Vector3 PlayerVelocity => _playerTargetVel;
        public Vector3 ShipVelocity => _shipTargetVel;
        public bool IsPassengerOnShip { get; set; }
        public uint HostShipPlayerId { get; set; }
        public Vector3 LocalSeatPos { get; set; }
        public PlayerAttachPoint? PassengerAttachPoint => _passengerAttachPoint;

        private PlayerAttachPoint? _passengerAttachPoint;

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

            var seatGo = new GameObject("PassengerAttachPoint");
            seatGo.transform.SetParent(_shipRoot.transform, false);
            seatGo.transform.localPosition = new Vector3(0.5f, 0.2f, -0.6f);
            var attach = seatGo.AddComponent<PlayerAttachPoint>();
            typeof(PlayerAttachPoint).GetField("_lockPlayerTurning", BindingFlags.NonPublic | BindingFlags.Instance)?.SetValue(attach, false);
            typeof(PlayerAttachPoint).GetField("_centerCamera", BindingFlags.NonPublic | BindingFlags.Instance)?.SetValue(attach, false);
            typeof(PlayerAttachPoint).GetField("_matchRotation", BindingFlags.NonPublic | BindingFlags.Instance)?.SetValue(attach, false);
            _passengerAttachPoint = attach;

            _shipRoot.SetActive(false);

            // ── Little Scout (SurveyorProbe) Root ──────────────────────────────
            _probeRoot = new GameObject($"RemoteProbe_{playerId}_{playerName}");
            Object.DontDestroyOnLoad(_probeRoot);

            CreateFallbackPart(PrimitiveType.Sphere, _probeRoot.transform, new Color(0.32f, 0.36f, 0.42f),
                Vector3.zero, new Vector3(0.45f, 0.45f, 0.45f));
            CreateFallbackPart(PrimitiveType.Cylinder, _probeRoot.transform, _accentColor,
                Vector3.zero, new Vector3(0.65f, 0.08f, 0.65f));
            CreateFallbackPart(PrimitiveType.Sphere, _probeRoot.transform, new Color(0.55f, 0.95f, 1f),
                new Vector3(0f, 0.16f, 0f), new Vector3(0.22f, 0.22f, 0.22f), unlit: true);

            var probeLightGo = new GameObject("ProbeLight");
            probeLightGo.transform.SetParent(_probeRoot.transform, false);
            var probeLight = probeLightGo.AddComponent<Light>();
            probeLight.type = LightType.Point;
            probeLight.range = 18f;
            probeLight.intensity = 1.6f;
            probeLight.color = new Color(0.75f, 0.92f, 1f);

            (_probeNameTagTransform, _) = CreateNameTag(_probeRoot.transform, $"Scout [{playerName}]", new Vector3(0f, 0.75f, 0f), _accentColor);
            _probeRoot.SetActive(false);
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

                foreach (var r in realVisual.GetComponentsInChildren<Renderer>(true))
                {
                    if (r.gameObject.name.Contains(ModelTemplateCache.ThrusterTag))
                    {
                        r.enabled = false;
                        _playerThrusterRenderers.Add(r);
                    }
                }

                Bounds b = CalculateLocalBounds(_playerRoot.transform, realVisual);
                float topY = b.size.sqrMagnitude > 0.01f ? b.max.y : 1.0f;
                float centerY = b.size.sqrMagnitude > 0.01f ? b.center.y : 0.0f;

                _flashlight.transform.localPosition = new Vector3(0.16f, topY - 0.16f, 0.22f);
                _flashlight.transform.localRotation = Quaternion.identity;
                _playerNameTagTransform.localPosition = new Vector3(0f, topY + 0.55f, 0f);

                if (_playerThrusterRenderers.Count == 0)
                {
                    _fallbackJetpackFlame = CreateFallbackPart(PrimitiveType.Sphere, realVisual.transform,
                        new Color(0.35f, 0.85f, 1f),
                        new Vector3(0f, centerY - 0.15f, -0.36f),
                        new Vector3(0.24f, 0.40f, 0.24f),
                        unlit: true);
                    _fallbackJetpackFlame.SetActive(false);
                }
                return;
            }

            // Fallback primitive model if SolarSystem templates aren't ready yet
            _usingRealPlayerModel = false;
            var fallback = new GameObject("FallbackPlayerVisual");
            fallback.transform.SetParent(_playerRoot.transform, false);
            _playerVisual = fallback;

            CreateFallbackPart(PrimitiveType.Capsule, fallback.transform, _accentColor,
                new Vector3(0f, 0.95f, 0f), new Vector3(0.55f, 0.65f, 0.45f));
            CreateFallbackPart(PrimitiveType.Sphere, fallback.transform, new Color(0.92f, 0.92f, 0.94f),
                new Vector3(0f, 1.72f, 0f), new Vector3(0.50f, 0.50f, 0.50f));
            CreateFallbackPart(PrimitiveType.Cube, fallback.transform, new Color(0.08f, 0.25f, 0.35f),
                new Vector3(0f, 1.72f, 0.20f), new Vector3(0.36f, 0.20f, 0.14f));
            CreateFallbackPart(PrimitiveType.Cube, fallback.transform, new Color(0.28f, 0.30f, 0.34f),
                new Vector3(0f, 1.05f, -0.32f), new Vector3(0.46f, 0.62f, 0.26f));

            _fallbackJetpackFlame = CreateFallbackPart(PrimitiveType.Sphere, fallback.transform, new Color(0.35f, 0.85f, 1f),
                new Vector3(0f, 0.55f, -0.34f), new Vector3(0.28f, 0.45f, 0.28f), unlit: true);
            _fallbackJetpackFlame.SetActive(false);

            _flashlightBulb = CreateFallbackPart(PrimitiveType.Sphere, fallback.transform, new Color(1f, 0.98f, 0.85f),
                new Vector3(0.22f, 1.78f, 0.22f), new Vector3(0.10f, 0.10f, 0.10f), unlit: true);
            _flashlightBulb.SetActive(false);

            _flashlight.transform.localPosition = new Vector3(0.22f, 1.78f, 0.26f);
            _playerNameTagTransform.localPosition = new Vector3(0f, 2.35f, 0f);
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

                Bounds b = CalculateLocalBounds(_shipRoot.transform, realVisual);
                float topY = b.size.sqrMagnitude > 0.1f ? Mathf.Clamp(b.max.y + 1.2f, 3.0f, 9.0f) : 4.5f;
                _shipNameTagTransform.localPosition = new Vector3(0f, topY, 0f);
                return;
            }

            // Fallback primitive ship
            _usingRealShipModel = false;
            var fallback = new GameObject("FallbackShipVisual");
            fallback.transform.SetParent(_shipRoot.transform, false);
            _shipVisual = fallback;

            CreateFallbackPart(PrimitiveType.Sphere, fallback.transform, new Color(0.55f, 0.40f, 0.25f),
                new Vector3(0f, 0.6f, 0f), new Vector3(3.4f, 3.0f, 3.8f));
            CreateFallbackPart(PrimitiveType.Sphere, fallback.transform, new Color(0.20f, 0.65f, 0.85f),
                new Vector3(0f, 0.9f, 1.55f), new Vector3(1.8f, 1.4f, 1.4f));
            CreateFallbackPart(PrimitiveType.Cube, fallback.transform, _accentColor,
                new Vector3(-1.8f, -0.4f, -0.4f), new Vector3(1.2f, 0.25f, 2.2f), new Vector3(0f, 0f, 25f));
            CreateFallbackPart(PrimitiveType.Cube, fallback.transform, _accentColor,
                new Vector3(1.8f, -0.4f, -0.4f), new Vector3(1.2f, 0.25f, 2.2f), new Vector3(0f, 0f, -25f));
            CreateFallbackPart(PrimitiveType.Cylinder, fallback.transform, new Color(0.32f, 0.34f, 0.38f),
                new Vector3(0f, 0.5f, -2.0f), new Vector3(1.4f, 0.6f, 1.4f), new Vector3(90f, 0f, 0f));

            _fallbackShipFlame = CreateFallbackPart(PrimitiveType.Sphere, fallback.transform, new Color(1f, 0.55f, 0.15f),
                new Vector3(0f, 0.5f, -3.1f), new Vector3(1.2f, 1.2f, 2.2f), unlit: true);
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

            if (!_hasPlayerState || _playerRefBodyId != pkt.RefBodyId)
            {
                _playerRefBodyId = pkt.RefBodyId;
                _playerCurrPos = pos;
                _playerCurrRot = rot;
                _hasPlayerState = true;
            }

            _playerTargetPos = pos;
            _playerTargetRot = rot;
            _playerTargetVel = new Vector3(pkt.Velocity.X, pkt.Velocity.Y, pkt.Velocity.Z);
            _playerFlags = pkt.Flags;
        }

        public void ApplyShipState(ShipStatePacket pkt)
        {
            Vector3 pos = new Vector3(pkt.Position.X, pkt.Position.Y, pkt.Position.Z);
            Quaternion rot = new Quaternion(pkt.Rotation.X, pkt.Rotation.Y, pkt.Rotation.Z, pkt.Rotation.W);
            if (rot.x == 0f && rot.y == 0f && rot.z == 0f && rot.w == 0f)
                rot = Quaternion.identity;

            if (!_hasShipState || _shipRefBodyId != pkt.RefBodyId)
            {
                _shipRefBodyId = pkt.RefBodyId;
                _shipCurrPos = pos;
                _shipCurrRot = rot;
                _hasShipState = true;
            }

            _shipTargetPos = pos;
            _shipTargetRot = rot;
            _shipTargetVel = new Vector3(pkt.Velocity.X, pkt.Velocity.Y, pkt.Velocity.Z);
            _shipThrusters = pkt.ThrustersActive;
        }

        public Vector3 GetPlayerWorldVelocity()
        {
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

            if (!_probeLaunched || _probeRefBodyId != pkt.RefBodyId)
            {
                _probeRefBodyId = pkt.RefBodyId;
                _probeCurrPos = pos;
                _probeCurrRot = rot;
                _probeLaunched = true;
            }

            _probeTargetPos = pos;
            _probeTargetRot = rot;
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
            refBodyId = _playerRefBodyId;
            return AstroSyncHelper.TryToWorld(_playerRefBodyId, _playerCurrPos, _playerCurrRot, out worldPos, out worldRot);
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
            float t = Mathf.Clamp01(dt * 18f);
            OWCamera? cam = Locator.GetActiveCamera();

            // ── Update Player Avatar ───────────────────────────────────────────
            bool inShip = (_playerFlags & PlayerStateFlags.InShip) != 0;
            bool isDead = (_playerFlags & PlayerStateFlags.IsDead) != 0;
            bool showAvatar = _hasPlayerState && !inShip && !isDead && !IsPassengerOnShip;

            if (showAvatar)
            {
                _playerCurrPos = Vector3.Lerp(_playerCurrPos, _playerTargetPos, t);
                _playerCurrRot = Quaternion.Slerp(_playerCurrRot, _playerTargetRot, t);

                if (AstroSyncHelper.TryToWorld(_playerRefBodyId, _playerCurrPos, _playerCurrRot, out Vector3 worldPos, out Quaternion worldRot))
                {
                    if (!_playerRoot.activeSelf)
                        _playerRoot.SetActive(true);

                    _playerRoot.transform.SetPositionAndRotation(worldPos, worldRot);

                    bool jetpackOn = (_playerFlags & PlayerStateFlags.JetpackOn) != 0;
                    for (int i = 0; i < _playerThrusterRenderers.Count; i++)
                    {
                        if (_playerThrusterRenderers[i] != null && _playerThrusterRenderers[i].enabled != jetpackOn)
                            _playerThrusterRenderers[i].enabled = jetpackOn;
                    }
                    if (_fallbackJetpackFlame != null && _fallbackJetpackFlame.activeSelf != jetpackOn)
                        _fallbackJetpackFlame.SetActive(jetpackOn);

                    bool flashOn = (_playerFlags & PlayerStateFlags.FlashlightOn) != 0;
                    _flashlight.enabled = flashOn;
                    if (_flashlightBulb != null && _flashlightBulb.activeSelf != flashOn)
                        _flashlightBulb.SetActive(flashOn);

                    UpdatePlayerAnimator(dt, jetpackOn);

                    if (cam != null)
                        Billboard(_playerNameTagTransform, cam.transform);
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
            if (_hasShipState)
            {
                _shipCurrPos = Vector3.Lerp(_shipCurrPos, _shipTargetPos, t);
                _shipCurrRot = Quaternion.Slerp(_shipCurrRot, _shipTargetRot, t);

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

                    _probeRoot.transform.SetPositionAndRotation(probePos, probeRot);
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

        private void UpdatePlayerAnimator(float dt, bool jetpackOn)
        {
            if (_playerAnimator == null || !_playerAnimator.isActiveAndEnabled)
                return;

            // Convert AstroObject-local velocity into the remote player's local body frame (immune to floating origin)
            AstroObject? refAstro = AstroSyncHelper.ResolveReference(_playerRefBodyId);
            Vector3 worldVel = refAstro != null
                ? refAstro.transform.TransformDirection(_playerTargetVel)
                : _playerTargetVel;
            Vector3 bodyLocalVel = _playerRoot.transform.InverseTransformDirection(worldVel);

            _smoothedAnimLocalVel = Vector3.Lerp(_smoothedAnimLocalVel, bodyLocalVel, Mathf.Clamp01(dt * 12f));

            bool grounded = !jetpackOn && Mathf.Abs(_smoothedAnimLocalVel.y) < 1.5f;
            _playerAnimator.SetFloat("RunSpeedX", Mathf.Clamp(_smoothedAnimLocalVel.x / 3f, -2f, 2f));
            _playerAnimator.SetFloat("RunSpeedY", Mathf.Clamp(_smoothedAnimLocalVel.z / 3f, -2f, 2f));
            _playerAnimator.SetFloat("TurnSpeed", 0f);
            _playerAnimator.SetBool("Grounded", grounded);
            _playerAnimator.SetBool("InZeroG", !grounded && !jetpackOn);
            _playerAnimator.SetBool("UsingJetpack", jetpackOn);
            _playerAnimator.SetFloat("FreefallSpeed", grounded ? 0f : _smoothedAnimLocalVel.y);
        }

        public void Destroy()
        {
            ClearPlayerVisual();
            ClearShipVisual();
            if (_playerRoot != null) Object.Destroy(_playerRoot);
            if (_shipRoot != null) Object.Destroy(_shipRoot);
            if (_probeRoot != null) Object.Destroy(_probeRoot);
        }

        private void ClearPlayerVisual()
        {
            _playerThrusterRenderers.Clear();
            _playerAnimator = null;
            _fallbackJetpackFlame = null;
            _flashlightBulb = null;
            if (_playerVisual != null)
            {
                Object.Destroy(_playerVisual);
                _playerVisual = null;
            }
            ClearFallbackMaterials();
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
            ClearFallbackMaterials();
        }

        private void ClearFallbackMaterials()
        {
            for (int i = _fallbackMaterials.Count - 1; i >= 0; i--)
            {
                if (_fallbackMaterials[i] != null)
                    Object.Destroy(_fallbackMaterials[i]);
            }
            _fallbackMaterials.Clear();
        }

        private GameObject CreateFallbackPart(
            PrimitiveType type,
            Transform parent,
            Color color,
            Vector3 localPos,
            Vector3 localScale,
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
                _fallbackMaterials.Add(mat);
            }

            return go;
        }

        private static Bounds CalculateLocalBounds(Transform root, GameObject target)
        {
            Bounds? combined = null;
            foreach (var r in target.GetComponentsInChildren<Renderer>(false))
            {
                if (r == null || !r.enabled) continue;
                Bounds wb = r.bounds;
                Vector3 localCenter = root.InverseTransformPoint(wb.center);
                Bounds lb = new Bounds(localCenter, wb.size);
                combined = combined.HasValue ? Encapsulate(combined.Value, lb) : lb;
            }
            return combined ?? new Bounds(Vector3.zero, Vector3.zero);
        }

        private static Bounds Encapsulate(Bounds a, Bounds b)
        {
            a.Encapsulate(b);
            return a;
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
