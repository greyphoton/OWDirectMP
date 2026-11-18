using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace OWDirectMP.Mod
{
    public struct PlayerMarkerData
    {
        public uint PlayerId;
        public string PlayerName;
        public Vector3 WorldPosition;
        public float DistanceMeters;
        public bool IsInShip;
    }

    public sealed class MPMenuUI : MonoBehaviour
    {
        private readonly List<(string Text, float ExpireAt)> _toastLines = new List<(string, float)>();
        private readonly List<string> _chatHistory = new List<string>();
        private readonly List<(GameObject Root, RectTransform Rect, Text Label, Image Bg)> _markerPool = new List<(GameObject, RectTransform, Text, Image)>();

        private Canvas _canvas;
        private GameObject _markersContainer;
        private Font _uiFont;
        private GameObject _menuPanel;
        private GameObject _proximityPromptBox;
        private Text _proximityPromptText;
        private Text _statusPillText;
        private Text _toastText;
        private Text _playersListText;
        private Text _chatLogText;
        private Text _connectButtonText;
        private Image _connectButtonImage;
        private Text? _loopTimerText;
        private GameObject? _loopTimerBox;
        private GameObject? _hudBannerBox;
        private Text? _hudBannerText;
        private Image? _hudBannerBg;
        private Button? _spawnFriendButton;
        private Image? _spawnFriendButtonImage;
        private Text? _spawnFriendButtonText;
        private Text? _spawnFriendHintText;
        private int _lastDisplayedLoopSec = -1;

        private InputField _ipInput;
        private InputField _portInput;
        private InputField _nameInput;
        private InputField _chatInput;

        private Key _toggleKey = Key.F8;
        private bool _menuOpen;
        private bool _inputModePushed;
        private bool _chatWasFocused;

        public event Action<string, int, string>? OnConnectClicked;
        public event Action? OnDisconnectClicked;
        public event Action<string>? OnSendChat;
        public event Action? OnSpawnFriendClicked;
        public event Action? OnExitPassengerShipClicked;

        public bool IsMenuOpen => _menuOpen;
        public bool IsPassengerMode { get; set; }

        private void Awake()
        {
            BuildUI();
            SetMenuOpen(false);
        }

        public void Configure(string ip, int port, string playerName, Key toggleKey)
        {
            _toggleKey = toggleKey;
            if (_ipInput != null) _ipInput.text = ip;
            if (_portInput != null) _portInput.text = port.ToString();
            if (_nameInput != null) _nameInput.text = playerName;
            RefreshStatusPill(false, false, 0, 0, string.Empty);
        }

        public void RefreshStatusPill(bool connected, bool joined, int playerCount, int pingMs, string endpoint)
        {
            if (_statusPillText == null)
                return;

            if (joined)
            {
                _statusPillText.text = $"[OWDirectMP] Connected ({endpoint}) | Players: {playerCount} | {pingMs} ms | [{_toggleKey}] Menu";
                _statusPillText.color = new Color(0.45f, 1f, 0.55f);
            }
            else if (connected)
            {
                _statusPillText.text = $"[OWDirectMP] Joining {endpoint}... | [{_toggleKey}] Menu";
                _statusPillText.color = new Color(1f, 0.85f, 0.35f);
            }
            else
            {
                _statusPillText.text = $"[OWDirectMP] Offline | [{_toggleKey}] Menu";
                _statusPillText.color = new Color(0.95f, 0.65f, 0.35f);
            }

            if (_connectButtonText != null)
                _connectButtonText.text = (connected || joined) ? "Disconnect" : "Connect";

            if (_connectButtonImage != null)
                _connectButtonImage.color = (connected || joined)
                    ? new Color(0.65f, 0.20f, 0.20f, 0.95f)
                    : new Color(0.18f, 0.52f, 0.32f, 0.95f);
        }

        public void UpdatePlayerList(IEnumerable<string> playerNames)
        {
            if (_playersListText == null)
                return;

            var sb = new StringBuilder();
            int count = 0;
            foreach (string name in playerNames)
            {
                sb.AppendLine($"• {name}");
                count++;
            }
            if (count == 0)
                sb.Append("(No players connected)");

            _playersListText.text = sb.ToString();
        }

        public void SetProximityPrompt(string? promptText)
        {
            if (_proximityPromptBox == null || _proximityPromptText == null)
                return;

            bool hasText = !string.IsNullOrEmpty(promptText);
            if (_proximityPromptBox.activeSelf != hasText)
                _proximityPromptBox.SetActive(hasText);

            if (hasText)
                _proximityPromptText.text = promptText!;
        }

        public void UpdateLoopTimer(float elapsedSeconds, bool visible)
        {
            if (_loopTimerBox == null || _loopTimerText == null)
                return;

            if (_loopTimerBox.activeSelf != visible)
                _loopTimerBox.SetActive(visible);

            if (!visible)
            {
                _lastDisplayedLoopSec = -1;
                return;
            }

            int totalSecs = Mathf.Max(0, Mathf.FloorToInt(elapsedSeconds));
            if (totalSecs == _lastDisplayedLoopSec)
                return;
            _lastDisplayedLoopSec = totalSecs;

            int mins = totalSecs / 60;
            int secs = totalSecs % 60;
            _loopTimerText.text = $"Loop {mins:00}:{secs:00}";
        }

        public void SetHudBanner(string? bannerText, Color? bgColor = null)
        {
            if (_hudBannerBox == null || _hudBannerText == null)
                return;

            bool hasText = !string.IsNullOrEmpty(bannerText);
            if (_hudBannerBox.activeSelf != hasText)
                _hudBannerBox.SetActive(hasText);

            if (hasText)
            {
                _hudBannerText.text = bannerText!;
                if (_hudBannerBg != null)
                    _hudBannerBg.color = bgColor ?? new Color(0.06f, 0.09f, 0.14f, 0.84f);
            }
        }

        public void SetSpawnFriendState(bool canSpawn, string buttonLabel, string menuHint)
        {
            if (_spawnFriendButton != null)
                _spawnFriendButton.interactable = canSpawn;
            if (_spawnFriendButtonText != null)
                _spawnFriendButtonText.text = buttonLabel;
            if (_spawnFriendButtonImage != null)
            {
                _spawnFriendButtonImage.color = canSpawn
                    ? new Color(0.18f, 0.56f, 0.34f, 0.96f)
                    : new Color(0.22f, 0.25f, 0.30f, 0.72f);
            }
            if (_spawnFriendHintText != null)
            {
                _spawnFriendHintText.text = menuHint;
                _spawnFriendHintText.color = canSpawn
                    ? new Color(0.55f, 1f, 0.70f)
                    : new Color(0.75f, 0.80f, 0.86f);
            }
        }

        public void UpdatePlayerMarkers(IReadOnlyList<PlayerMarkerData> markers, Camera? cam)
        {
            if (cam == null || markers == null || markers.Count == 0)
            {
                for (int i = 0; i < _markerPool.Count; i++)
                    _markerPool[i].Root.SetActive(false);
                return;
            }

            while (_markerPool.Count < markers.Count)
            {
                var markerGo = CreateBox(_markersContainer.transform, "PlayerMarker_" + _markerPool.Count,
                    Vector2.zero, Vector2.zero, new Vector2(0.5f, 0.5f),
                    Vector2.zero, new Vector2(170f, 38f),
                    new Color(0.06f, 0.09f, 0.14f, 0.78f));

                var txt = CreateText(markerGo.transform, _uiFont, string.Empty, 13,
                    Vector2.zero, new Vector2(160f, 34f),
                    TextAnchor.MiddleCenter, new Color(0.95f, 0.85f, 0.45f), FontStyle.Bold);

                _markerPool.Add((markerGo, markerGo.GetComponent<RectTransform>(), txt, markerGo.GetComponent<Image>()));
            }

            float screenW = Screen.width;
            float screenH = Screen.height;
            Vector2 screenCenter = new Vector2(screenW * 0.5f, screenH * 0.5f);
            float margin = 50f;

            for (int i = 0; i < _markerPool.Count; i++)
            {
                if (i >= markers.Count)
                {
                    _markerPool[i].Root.SetActive(false);
                    continue;
                }

                var data = markers[i];
                var marker = _markerPool[i];

                Vector3 sp = cam.WorldToScreenPoint(data.WorldPosition);
                bool behind = sp.z < 0f;

                string distStr = data.DistanceMeters < 1000f
                    ? $"{(int)data.DistanceMeters}m"
                    : $"{(data.DistanceMeters * 0.001f):F1}km";

                if (behind)
                {
                    sp.x = screenW - sp.x;
                    sp.y = screenH - sp.y;
                }

                bool offScreen = behind || sp.x < margin || sp.x > screenW - margin || sp.y < margin || sp.y > screenH - margin;

                if (offScreen)
                {
                    Vector2 dir = ((Vector2)sp - screenCenter).normalized;
                    if (dir.sqrMagnitude < 0.001f)
                        dir = Vector2.up;

                    float edgeX = dir.x > 0 ? (screenW * 0.5f - margin) : (-screenW * 0.5f + margin);
                    float edgeY = dir.y > 0 ? (screenH * 0.5f - margin) : (-screenH * 0.5f + margin);

                    float tX = Mathf.Abs(dir.x) > 0.0001f ? (edgeX / dir.x) : float.MaxValue;
                    float tY = Mathf.Abs(dir.y) > 0.0001f ? (edgeY / dir.y) : float.MaxValue;
                    float t = Mathf.Min(Mathf.Abs(tX), Mathf.Abs(tY));

                    Vector2 clampedPos = screenCenter + dir * t;
                    marker.Rect.position = clampedPos;

                    string arrow = Mathf.Abs(dir.x) > Mathf.Abs(dir.y)
                        ? (dir.x > 0 ? "▶ " : "◀ ")
                        : (dir.y > 0 ? "▲ " : "▼ ");

                    marker.Label.text = $"{arrow}{data.PlayerName} ({distStr})";
                    marker.Bg.color = new Color(0.12f, 0.08f, 0.05f, 0.85f);
                }
                else
                {
                    marker.Rect.position = (Vector2)sp;
                    marker.Label.text = $"{data.PlayerName}\n{distStr}";
                    marker.Bg.color = new Color(0.06f, 0.09f, 0.14f, 0.75f);
                }

                marker.Root.SetActive(true);
            }
        }

        public void AddChatLine(string line)
        {
            _chatHistory.Add(line);
            if (_chatHistory.Count > 40)
                _chatHistory.RemoveAt(0);

            if (_chatLogText != null)
                _chatLogText.text = string.Join("\n", _chatHistory);

            _toastLines.Add((line, Time.unscaledTime + 8f));
            if (_toastLines.Count > 5)
                _toastLines.RemoveAt(0);
            RefreshToast();
        }

        public void AddToast(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            _toastLines.Add((line, Time.unscaledTime + 8f));
            if (_toastLines.Count > 5)
                _toastLines.RemoveAt(0);
            RefreshToast();
        }

        private void Update()
        {
            Keyboard? kb = Keyboard.current;
            if (kb != null)
            {
                if (kb[_toggleKey].wasPressedThisFrame)
                {
                    SetMenuOpen(!_menuOpen);
                }
                else if (_menuOpen && kb[Key.Escape].wasPressedThisFrame)
                {
                    SetMenuOpen(false);
                }
                else if (_menuOpen && (kb[Key.Enter].wasPressedThisFrame || kb[Key.NumpadEnter].wasPressedThisFrame))
                {
                    if (_chatInput != null && (_chatInput.isFocused || _chatWasFocused))
                        SubmitChat();
                }
                else if (IsPassengerMode && !_menuOpen && !OWTime.IsPaused() && !PlayerState.IsDead() && kb[Key.Space].wasPressedThisFrame)
                {
                    OnExitPassengerShipClicked?.Invoke();
                }
            }

            _chatWasFocused = _menuOpen && _chatInput != null && _chatInput.isFocused;

            // Expire toast messages
            if (_toastLines.Count > 0)
            {
                bool removed = false;
                float now = Time.unscaledTime;
                for (int i = _toastLines.Count - 1; i >= 0; i--)
                {
                    if (now >= _toastLines[i].ExpireAt)
                    {
                        _toastLines.RemoveAt(i);
                        removed = true;
                    }
                }
                if (removed)
                    RefreshToast();
            }
        }

        public void SetMenuOpen(bool open)
        {
            _menuOpen = open;
            if (_menuPanel != null)
                _menuPanel.SetActive(open);

            if (open)
            {
                try
                {
                    if (!_inputModePushed)
                    {
                        if (SharedWorldManager.GetPendingInputMode() != InputMode.KeyboardInput)
                            OWInput.ChangeInputMode(InputMode.KeyboardInput);
                        _inputModePushed = true;
                    }
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }
                catch { }
            }
            else
            {
                _ipInput?.DeactivateInputField();
                _portInput?.DeactivateInputField();
                _nameInput?.DeactivateInputField();
                _chatInput?.DeactivateInputField();

                if (SharedWorldManager.IsLocalSpectating)
                {
                    try
                    {
                        for (int i = 0; i < 4; i++)
                        {
                            if (SharedWorldManager.GetPendingInputMode() == InputMode.KeyboardInput)
                                OWInput.RestorePreviousInputs();
                            else
                                break;
                        }
                        SharedWorldManager.SyncCurrentInputModeWithPending();
                        Cursor.lockState = CursorLockMode.Locked;
                        Cursor.visible = false;
                    }
                    catch { }
                }
                else if (_inputModePushed || SharedWorldManager.GetPendingInputMode() == InputMode.KeyboardInput)
                {
                    try
                    {
                        // OWInput.GetInputMode() lags _pendingInputMode by 1 frame; inspect the stack head directly.
                        for (int i = 0; i < 4; i++)
                        {
                            if (SharedWorldManager.GetPendingInputMode() == InputMode.KeyboardInput)
                                OWInput.RestorePreviousInputs();
                            else
                                break;
                        }

                        InputMode pending = SharedWorldManager.GetPendingInputMode();
                        if (pending == InputMode.KeyboardInput || pending == InputMode.Menu ||
                            pending == InputMode.Rebinding || pending == InputMode.None)
                        {
                            OWInput.ChangeInputMode(PlayerState.AtFlightConsole() ? InputMode.ShipCockpit : InputMode.Character);
                        }

                        SharedWorldManager.SyncCurrentInputModeWithPending();
                        InputMode finalMode = SharedWorldManager.GetPendingInputMode();
                        if (finalMode == InputMode.Character || finalMode == InputMode.ShipCockpit)
                        {
                            Cursor.lockState = CursorLockMode.Locked;
                            Cursor.visible = false;
                        }
                    }
                    catch { }
                }

                _inputModePushed = false;
                if (EventSystem.current != null)
                    EventSystem.current.SetSelectedGameObject(null);
            }
        }

        private void RefreshToast()
        {
            if (_toastText == null)
                return;

            var sb = new StringBuilder();
            for (int i = 0; i < _toastLines.Count; i++)
            {
                if (i > 0) sb.AppendLine();
                sb.Append(_toastLines[i].Text);
            }
            _toastText.text = sb.ToString();
        }

        private void SubmitConnectOrDisconnect()
        {
            bool currentlyActive = _connectButtonText != null && _connectButtonText.text == "Disconnect";
            if (currentlyActive)
            {
                OnDisconnectClicked?.Invoke();
                return;
            }

            string ip = (_ipInput?.text ?? "127.0.0.1").Trim();
            if (string.IsNullOrEmpty(ip)) ip = "127.0.0.1";

            if (!int.TryParse((_portInput?.text ?? "7777").Trim(), out int port) || port < 1 || port > 65535)
                port = 7777;

            string name = (_nameInput?.text ?? "Hatchling").Trim();
            if (string.IsNullOrEmpty(name)) name = "Hatchling";

            OnConnectClicked?.Invoke(ip, port, name);
        }

        private void SubmitChat()
        {
            if (_chatInput == null)
                return;

            string msg = _chatInput.text.Trim();
            if (msg.Length > 0)
            {
                OnSendChat?.Invoke(msg);
                _chatInput.text = string.Empty;
            }
            _chatInput.ActivateInputField();
        }

        private void BuildUI()
        {
            Font font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            _uiFont = font;

            var canvasGo = new GameObject("OWDirectMP_Canvas");
            canvasGo.transform.SetParent(transform, false);
            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 500;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            canvasGo.AddComponent<GraphicRaycaster>();

            _markersContainer = new GameObject("PlayerMarkersContainer");
            _markersContainer.transform.SetParent(canvasGo.transform, false);

            // ── Status Pill (Top-Left) ─────────────────────────────────────────
            var pill = CreateBox(canvasGo.transform, "StatusPill",
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(18f, -18f), new Vector2(650f, 34f),
                new Color(0.05f, 0.07f, 0.10f, 0.72f));

            _statusPillText = CreateText(pill.transform, font, "[OWDirectMP] Offline | [F8] Menu", 15,
                new Vector2(12f, 0f), new Vector2(626f, 30f),
                TextAnchor.MiddleLeft, new Color(0.95f, 0.65f, 0.35f), FontStyle.Bold);

            // ── Synchronized Loop Timer HUD (Top-Left below Status Pill) ──────
            _loopTimerBox = CreateBox(canvasGo.transform, "LoopTimerPill",
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(18f, -56f), new Vector2(165f, 30f),
                new Color(0.05f, 0.07f, 0.10f, 0.78f));
            _loopTimerText = CreateText(_loopTimerBox.transform, font, "Loop 00:00", 16,
                Vector2.zero, new Vector2(148f, 26f),
                TextAnchor.MiddleCenter, new Color(0.68f, 0.90f, 1f), FontStyle.Bold);
            _loopTimerBox.SetActive(false);

            // ── Top-Center HUD Banner (Spectator / Spawn Friend Hint) ─────────
            _hudBannerBox = CreateBox(canvasGo.transform, "HudBanner",
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -18f), new Vector2(680f, 36f),
                new Color(0.06f, 0.09f, 0.14f, 0.84f));
            _hudBannerBg = _hudBannerBox.GetComponent<Image>();
            _hudBannerText = CreateText(_hudBannerBox.transform, font, string.Empty, 15,
                Vector2.zero, new Vector2(660f, 32f),
                TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);
            _hudBannerBox.SetActive(false);

            // ── Mini Toast Feed (Bottom-Left) ──────────────────────────────────
            var toastBox = CreateBox(canvasGo.transform, "ChatToast",
                new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(18f, 18f), new Vector2(560f, 130f),
                new Color(0f, 0f, 0f, 0f));
            _toastText = CreateText(toastBox.transform, font, string.Empty, 15,
                new Vector2(0f, 0f), new Vector2(560f, 130f),
                TextAnchor.LowerLeft, new Color(0.95f, 0.97f, 1f), FontStyle.Normal);

            // ── Proximity Aid Prompt (Bottom-Center) ───────────────────────────
            _proximityPromptBox = CreateBox(canvasGo.transform, "ProximityPrompt",
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 96f), new Vector2(520f, 36f),
                new Color(0.05f, 0.08f, 0.12f, 0.80f));
            _proximityPromptText = CreateText(_proximityPromptBox.transform, font, string.Empty, 16,
                Vector2.zero, new Vector2(500f, 32f),
                TextAnchor.MiddleCenter, new Color(0.55f, 1f, 0.70f), FontStyle.Bold);
            _proximityPromptBox.SetActive(false);

            // ── Main MP Menu Panel (Center) ────────────────────────────────────
            _menuPanel = CreateBox(canvasGo.transform, "MPMenuPanel",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(780f, 540f),
                new Color(0.07f, 0.09f, 0.13f, 0.94f));

            // Header
            CreateText(_menuPanel.transform, font, "OWDirectMP — Direct IP Multiplayer", 22,
                new Vector2(0f, 240f), new Vector2(720f, 36f),
                TextAnchor.MiddleLeft, new Color(1f, 0.75f, 0.25f), FontStyle.Bold);

            CreateButton(_menuPanel.transform, font, "Close [F8]", new Vector2(315f, 240f), new Vector2(110f, 32f),
                new Color(0.25f, 0.28f, 0.34f, 0.95f), () => SetMenuOpen(false));

            // Connection Row
            CreateText(_menuPanel.transform, font, "Server IP", 14,
                new Vector2(-285f, 192f), new Vector2(160f, 22f), TextAnchor.MiddleLeft, Color.white);
            _ipInput = CreateInputField(_menuPanel.transform, font, "127.0.0.1",
                new Vector2(-240f, 162f), new Vector2(250f, 34f));

            CreateText(_menuPanel.transform, font, "Port", 14,
                new Vector2(-55f, 192f), new Vector2(90f, 22f), TextAnchor.MiddleLeft, Color.white);
            _portInput = CreateInputField(_menuPanel.transform, font, "7777",
                new Vector2(-55f, 162f), new Vector2(90f, 34f));

            CreateText(_menuPanel.transform, font, "Player Name", 14,
                new Vector2(105f, 192f), new Vector2(190f, 22f), TextAnchor.MiddleLeft, Color.white);
            _nameInput = CreateInputField(_menuPanel.transform, font, "Hatchling",
                new Vector2(105f, 162f), new Vector2(190f, 34f));

            (_connectButtonImage, _connectButtonText) = CreateButton(_menuPanel.transform, font, "Connect",
                new Vector2(290f, 162f), new Vector2(150f, 34f),
                new Color(0.18f, 0.52f, 0.32f, 0.95f), SubmitConnectOrDisconnect);

            // Shared-world action row: dynamic Spawn Friend button + hint
            (_spawnFriendButtonImage, _spawnFriendButtonText) = CreateButton(_menuPanel.transform, font, "Spawn Friend",
                new Vector2(-240f, 114f), new Vector2(210f, 30f),
                new Color(0.22f, 0.25f, 0.30f, 0.72f), () => OnSpawnFriendClicked?.Invoke());
            _spawnFriendButton = _spawnFriendButtonImage != null ? _spawnFriendButtonImage.GetComponent<Button>() : null;
            if (_spawnFriendButton != null)
                _spawnFriendButton.interactable = false;

            _spawnFriendHintText = CreateText(_menuPanel.transform, font,
                "Connect and board your ship to respawn a dead teammate inside.", 13,
                new Vector2(115f, 114f), new Vector2(465f, 28f),
                TextAnchor.MiddleLeft, new Color(0.75f, 0.80f, 0.86f));

            // Players List (Left Column)
            CreateText(_menuPanel.transform, font, "Connected Players", 15,
                new Vector2(-245f, 74f), new Vector2(240f, 24f), TextAnchor.MiddleLeft, new Color(0.75f, 0.90f, 1f), FontStyle.Bold);

            var playersBg = CreateBox(_menuPanel.transform, "PlayersBox",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-245f, -75f), new Vector2(240f, 260f),
                new Color(0.04f, 0.05f, 0.08f, 0.9f));

            _playersListText = CreateText(playersBg.transform, font, "(No players connected)", 14,
                new Vector2(0f, 0f), new Vector2(220f, 240f), TextAnchor.UpperLeft, Color.white);

            // Chat Log (Right Column)
            CreateText(_menuPanel.transform, font, "Chat & Log", 15,
                new Vector2(125f, 74f), new Vector2(460f, 24f), TextAnchor.MiddleLeft, new Color(0.75f, 0.90f, 1f), FontStyle.Bold);

            var chatBg = CreateBox(_menuPanel.transform, "ChatBox",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(125f, -50f), new Vector2(460f, 210f),
                new Color(0.04f, 0.05f, 0.08f, 0.9f));
            chatBg.AddComponent<RectMask2D>();

            _chatLogText = CreateText(chatBg.transform, font, string.Empty, 14,
                new Vector2(0f, 0f), new Vector2(440f, 194f), TextAnchor.LowerLeft, new Color(0.92f, 0.94f, 0.98f));
            _chatLogText.verticalOverflow = VerticalWrapMode.Overflow;

            _chatInput = CreateInputField(_menuPanel.transform, font, "",
                new Vector2(75f, -184f), new Vector2(360f, 34f), placeholderText: "Type chat message and press Enter...");

            CreateButton(_menuPanel.transform, font, "Send",
                new Vector2(310f, -184f), new Vector2(90f, 34f),
                new Color(0.24f, 0.45f, 0.65f, 0.95f), SubmitChat);
        }

        private static GameObject CreateBox(Transform parent, string name,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot,
            Vector2 anchoredPos, Vector2 size, Color bgColor)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;
            var img = go.AddComponent<Image>();
            img.color = bgColor;
            return go;
        }

        private static Text CreateText(Transform parent, Font font, string content, int fontSize,
            Vector2 anchoredPos, Vector2 size, TextAnchor alignment, Color color, FontStyle style = FontStyle.Normal)
        {
            var go = new GameObject("Label");
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;

            var t = go.AddComponent<Text>();
            t.font = font;
            t.text = content;
            t.fontSize = fontSize;
            t.alignment = alignment;
            t.color = color;
            t.fontStyle = style;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            return t;
        }

        private static InputField CreateInputField(Transform parent, Font font, string initialText,
            Vector2 anchoredPos, Vector2 size, string placeholderText = "")
        {
            var go = CreateBox(parent, "InputField",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                anchoredPos, size, new Color(0.14f, 0.17f, 0.22f, 1f));

            var textGo = new GameObject("Text");
            textGo.transform.SetParent(go.transform, false);
            var textRt = textGo.AddComponent<RectTransform>();
            textRt.anchorMin = Vector2.zero;
            textRt.anchorMax = Vector2.one;
            textRt.offsetMin = new Vector2(8f, 4f);
            textRt.offsetMax = new Vector2(-8f, -4f);
            var textComp = textGo.AddComponent<Text>();
            textComp.font = font;
            textComp.fontSize = 14;
            textComp.color = Color.white;
            textComp.supportRichText = false;
            textComp.alignment = TextAnchor.MiddleLeft;

            var phGo = new GameObject("Placeholder");
            phGo.transform.SetParent(go.transform, false);
            var phRt = phGo.AddComponent<RectTransform>();
            phRt.anchorMin = Vector2.zero;
            phRt.anchorMax = Vector2.one;
            phRt.offsetMin = new Vector2(8f, 4f);
            phRt.offsetMax = new Vector2(-8f, -4f);
            var phComp = phGo.AddComponent<Text>();
            phComp.font = font;
            phComp.fontSize = 14;
            phComp.fontStyle = FontStyle.Italic;
            phComp.color = new Color(0.6f, 0.65f, 0.7f, 0.7f);
            phComp.text = placeholderText;
            phComp.alignment = TextAnchor.MiddleLeft;

            var input = go.AddComponent<InputField>();
            input.textComponent = textComp;
            input.placeholder = phComp;
            input.text = initialText;
            return input;
        }

        private static (Image Bg, Text Label) CreateButton(Transform parent, Font font, string label,
            Vector2 anchoredPos, Vector2 size, Color bgColor, Action onClick)
        {
            var go = CreateBox(parent, "Button_" + label,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                anchoredPos, size, bgColor);

            var btn = go.AddComponent<Button>();
            btn.targetGraphic = go.GetComponent<Image>();
            btn.onClick.AddListener(() => onClick());

            var txt = CreateText(go.transform, font, label, 14, Vector2.zero, size,
                TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);

            return (go.GetComponent<Image>(), txt);
        }

        private void OnDestroy()
        {
            if (_inputModePushed)
            {
                try
                {
                    if (SharedWorldManager.GetPendingInputMode() == InputMode.KeyboardInput)
                    {
                        OWInput.RestorePreviousInputs();
                        SharedWorldManager.SyncCurrentInputModeWithPending();
                    }
                }
                catch { }
                _inputModePushed = false;
            }
        }
    }
}
