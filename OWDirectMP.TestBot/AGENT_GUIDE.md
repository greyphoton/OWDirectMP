# AntigravityBot — Antigravity Agent Control Bridge

`OWDirectMP.TestBot` connects to `OWDirectMP.Server` as a 50Hz co-op companion player and exposes a local HTTP/JSON bridge for live control by an Antigravity AI agent (no external LLM API key required).

## Launch Options

```powershell
dotnet run --project OWDirectMP.TestBot\OWDirectMP.TestBot.csproj -c Release -- 51.255.167.150 7777 AntigravityBot --bridge-port 7788
```

Flags:
- `[host] [port] [name]` (or `--host`, `--port`, `--name`): server address and bot player name.
- `--bridge-port <port>`: HTTP bridge port on `127.0.0.1` (default `7788`).
- `--no-bridge`: disable HTTP bridge (standalone reflex mode only).
- `--no-reflex`: disable built-in automatic chat/spawn/ship reflexes so the Antigravity agent has 100% exclusive control.

## HTTP Bridge Endpoints (`http://127.0.0.1:7788`)

- `GET /health` — connection status, `localPlayerId`, `latestEventId`.
- `GET /state` — live world snapshot: `loop` (`elapsedSeconds`, `formattedTime`, `loopCount`), `bot` (`mode`, `refBodyName`, `position`, `attachedToShip`, `wearingSuit`, `flashlightOn`, `lanternFocused`, `probeLaunched`), and all `players` (`playerId`, `name`, `refBodyName`, `distanceToBot`, `inShip`, `isDead`, `onRaft`, `wearingSuit`, `flashlightOn`).
- `GET /events?since=<eventId>&waitMs=<0..30000>` — long-poll endpoint returning new game events (`ChatMessage`, `PlayerDied`, `PlayerRevived`, `PlayerEnteredShip`, `PlayerEnteredDreamWorld`, `GhostAlert`, `LoopRestarted`, etc.) plus current `state`.
- `POST /act` — send intelligent agent decisions as JSON:
  ```json
  {
    "thought": "Player died while I am inside the ship; respawning them now.",
    "mode": "Follow",
    "targetPlayerId": 1,
    "spawnFriend": true,
    "sendAid": false,
    "flashlight": true,
    "lanternFocus": false,
    "jetpack": false,
    "suit": "auto",
    "attachToShip": true,
    "probe": false,
    "jump": false,
    "gotoRefBodyId": 5,
    "gotoOffset": { "x": 1.5, "y": 0.0, "z": 0.0 },
    "chat": "دارم توی سفینه ری‌اسپاونت می‌کنم!"
  }
  ```
- `POST /shutdown` — gracefully disconnects and exits the bot process.
