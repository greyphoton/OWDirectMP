# OWDirectMP — Direct IP:Port Multiplayer for Outer Wilds

**OWDirectMP** is a pure TCP socket multiplayer mod and standalone dedicated server for **Outer Wilds**.  
It uses **zero Steamworks** and **zero Epic Online Services** authentication — you connect directly by **IP:Port**, so it works over **LAN**, **Radmin VPN**, **ZeroTier**, **Hamachi**, or **Port Forwarding** with any copy of the game.

---

## Solution Structure

| Project | Target | Description |
|---|---|---|
| `OWDirectMP.Shared` | `netstandard2.0` | Shared binary packet models & length-prefixed framing (`PacketSerializer`) |
| `OWDirectMP.Server` | `net8.0` | Standalone TCP server (`TcpListener`, `NoDelay`, console commands, loop sync) |
| `OWDirectMP.Mod` | `net48` | OWML mod: floating-origin-safe `AstroObject` sync, remote player/ship proxies, chat & MP menu |

---

## Features

- **Pure `System.Net.Sockets` TCP** (`NoDelay = true`, 20 Hz transform ticks, length-prefixed binary framing, Protocol v3)
- **Floating-Origin Safe Sync**: Player & ship positions/rotations are serialized in the nearest major `AstroObject`'s local coordinate frame (`Sun`, `TimberHearth`, `BrittleHollow`, `GiantsDeep`, `DarkBramble`, `CaveTwin`, `TowerTwin`, `Comet`, `WhiteHole`, `QuantumMoon`, `RingWorld`, `ProbeCannon`, `HourglassTwins`, `DreamWorld`), eliminating `CenterOfTheUniverse` desync
- **Authentic Visual Models (Zero Cloned Scripts)**: Pure visual mesh reconstruction of the player spacesuit (with animated `Animator` locomotion, jetpack flame, and helmet spotlight) and Hearthian ship (with thruster flames and `[Ship] <Name>` nametag), eliminating phantom `SingularityController`/`Camera` white screen bugs.
- **Co-op Ship Riding (Passenger Mode)**: Board a friend's ship from the menu or proximity prompt to ride together in a single cockpit; press **`Space`** to disembark safely into space or onto the planet with matched velocity.
- **On-Screen & Off-Screen Player HUD Distance Markers**: Always track friend locations in 3D space (`[Hatchling] [142m]` / `2.4km`), with edge arrows (`◀ ▶ ▲ ▼`) guiding your camera when off-screen or behind you.
- **True Shared World (Base Game & Echoes of the Eye DLC)**:
  - **Shared Ship Log (`ShipLogManager`)**: Discovering a rumor/fact reveals it for all connected players (and late joiners receive the combined Ship Log snapshot on connect)
  - **Stranger River Rafts & Dam Cranes (`RaftController` / `RaftCarrier` / `DamRaftLift`)**: River rafts sync across the Stranger, and entering a crane lift synchronizes hook engagement and lift elevation across all clients.
  - **Shared Interactive Sockets & Items (`OWItemSocket` / `OWItem`)**: Sync scrolls, warp cores, lanterns, slide reels, and projection stones inserted or removed from sockets.
  - **Comprehensive Doors & Secret Passages**: Concrete synchronization for `SlidingDoor`, `RotatingDoor`, `RotatingDoubleDoor`, `GhostAirlock`, `PictureFrameDoorInterface` (portrait secret doors), `LightCodeDoor`, and `DreamCandle`.
  - **Remote Little Scouts (`SurveyorProbe`)**: See where friends launch or anchor their Scout probes, complete with point light and `Scout [<Name>]` nametag.
  - **Player-to-Player Aid (`G`)**: Approach within 10 m of a friend and press **`G`** to refill their O2, fuel, health, and suit punctures (`DebugRefillResources`).
  - **Safe Warp & Loop Reset**: Safe `WarpToFriend` with terrain clearance raycast, flight console exit guards, orbital velocity matching, and impact immunity grace period.
- **In-Game HUD & Chat (`F8`)**:
  - Top-left connection/ping pill + live chat toast feed
  - Toggleable menu (`F8`) using `Unity.InputSystem` and `OWInput.ChangeInputMode(InputMode.KeyboardInput)` so typing never triggers gameplay controls and cursor unlocks cleanly
  - Enter IP, Port, Player Name, Connect/Disconnect, view Connected Players, and chat
- **Authoritative Time Loop Sync**: Server tracks elapsed loop time so late joiners jump straight to the matching solar system state (sand levels, sun expansion, etc.)

---

## Quick Start

### 1. Start the Standalone Server (Host)

#### Option A — Windows
Run `OWDirectMP.Server` on the host machine (default TCP port `7777`):

```powershell
cd C:\Users\Keam\.gemini\antigravity\scratch\OWDirectMP\OWDirectMP.Server\bin\Release\net8.0
.\OWDirectMP.Server.exe
```

Optional custom port:

```powershell
.\OWDirectMP.Server.exe --port 7777
```

#### Option B — Ubuntu / Linux (Self-Contained Single File — No .NET Runtime Required)
A pre-built Linux x64 single-file executable is published in `publish-ubuntu\OWDirectMP.Server`.

1. **Copy the binary to your Ubuntu server**:
   ```bash
   scp publish-ubuntu/OWDirectMP.Server user@your-ubuntu-ip:~/owdirectmp/
   ```
2. **Make it executable and open TCP port 7777 in UFW**:
   ```bash
   ssh user@your-ubuntu-ip
   cd ~/owdirectmp
   chmod +x ./OWDirectMP.Server
   sudo ufw allow 7777/tcp
   ```
3. **Run in `tmux` or `screen` (interactive console)**:
   ```bash
   tmux new -s owmp
   ./OWDirectMP.Server --port 7777
   # Detach with Ctrl+B then D; reattach later with: tmux attach -t owmp
   ```
4. **Or run as a `systemd` service (auto-start & clean `SIGTERM` shutdown)**:
   Create `/etc/systemd/system/owdirectmp.service`:
   ```ini
   [Unit]
   Description=OWDirectMP Standalone Server
   After=network.target

   [Service]
   Type=simple
   User=ubuntu
   WorkingDirectory=/home/ubuntu/owdirectmp
   ExecStart=/home/ubuntu/owdirectmp/OWDirectMP.Server --port 7777
   Restart=on-failure
   RestartSec=5

   [Install]
   WantedBy=multi-user.target
   ```
   Enable and start:
   ```bash
   sudo systemctl daemon-reload
   sudo systemctl enable --now owdirectmp
   sudo journalctl -u owdirectmp -f
   ```

To rebuild the Ubuntu binary from Windows:
```powershell
dotnet publish OWDirectMP.Server\OWDirectMP.Server.csproj -c Release -r linux-x64 --self-contained true -p:PublishSingleFile=true -o publish-ubuntu
```

On startup, the server prints all detected local/LAN/VPN IPv4 addresses and accepts console commands:

| Command | Description |
|---|---|
| `help` | List available console commands |
| `list` | List connected players, endpoints, and idle time |
| `say <message>` | Broadcast a `[SERVER]` chat message to all players |
| `kick <id\|name>` | Disconnect a player |
| `loop` | Print current server loop count & elapsed/remaining seconds |
| `resetloop` | Reset the loop timer and broadcast restart |
| `quit` | Gracefully stop the server |

---

### 2. How Friends Connect (3 Ways)

1. **Same LAN / Wi-Fi**:
   - Use the host's local IPv4 (e.g. `192.168.1.42`) and port `7777`.
2. **Virtual LAN (Easiest over the Internet — No Port Forwarding)**:
   - Install **Radmin VPN**, **ZeroTier**, or **Hamachi** on both host and friends' PCs and join the same virtual network.
   - Share the host's virtual LAN IP printed in the server console (e.g. `26.x.x.x` on Radmin VPN or `10.x.x.x` on ZeroTier) with port `7777`.
3. **Direct Internet (Port Forwarding)**:
   - Forward **TCP port `7777`** on the host router to the host PC's local IPv4, allow `OWDirectMP.Server.exe` through Windows Firewall, and share your public IP + port `7777`.

---

### 3. Install & Use the Mod

Building the mod with `-t:Deploy` automatically installs it to:
`%AppData%\OuterWildsModManager\OWML\Mods\OWDirectMP\`

Required files in the mod folder:
- `OWDirectMP.Mod.dll`
- `OWDirectMP.Shared.dll`
- `manifest.json`
- `default-config.json`

#### In-Game Controls
- Launch **Outer Wilds** via **OWML** and load into the Solar System.
- Press **`F8`** (configurable in Mod Manager) to open the **OWDirectMP** menu.
- Enter the **Server IP**, **Port** (`7777`), and your **Player Name**, then click **Connect**.
- Type in the chat box and press **Enter** to chat with other players.
- Use **`Warp to Friend`**, **`Board Friend's Ship`**, or **`Restart Shared Loop`** in the menu as needed.
- When standing within 10 m of a friend outside the menu, press **`G`** to share O2, fuel, and health.
- Press **`F8`** or **`Esc`** to close the menu and return to flight/walking controls.

---

## Building from Source

```powershell
cd C:\Users\Keam\.gemini\antigravity\scratch\OWDirectMP

# Build entire solution (Shared + Server + Mod)
dotnet build OWDirectMP.sln -c Release

# Build & deploy the mod directly to OWML Mods folder
dotnet build OWDirectMP.Mod\OWDirectMP.Mod.csproj -c Release -t:Deploy
```

*(Note: `OWDirectMP.Mod.csproj` expects OWML at `%AppData%\OuterWildsModManager\OWML` by default; override with `-p:OWMLPath=...` if installed elsewhere.)*

---

## Configuration (`default-config.json` / Mod Manager)

| Setting | Default | Description |
|---|---|---|
| `serverIp` | `127.0.0.1` | Default server IP pre-filled in the menu |
| `serverPort` | `7777` | Default TCP port |
| `playerName` | `Hatchling` | Default display name |
| `toggleMenuKey` | `F8` | `UnityEngine.InputSystem.Key` name for toggling the MP menu |
| `autoConnect` | `false` | Automatically connect on entering Solar System |
| `syncTimeLoop` | `true` | Sync loop remaining time with server/host |
| `syncShipLog` | `true` | Share Ship Log discoveries across players |
| `sharedLoopReset` | `true` | Restart loop for everyone when a player restarts the loop |

---

## Known Limitations

- **Physics & Ship Interiors**: Remote players, ships, and Scouts are rendered as collider-free visual proxies to prevent `ImpactSensor` collision launches; use **Board Friend's Ship** / **Warp to Friend** in the `F8` menu to join a friend at their ship or location.
- **No Built-in TLS/Auth**: Designed for trusted friend sessions over LAN, VPN, or private port-forwarding.
