# HeadsetVoiceBridge — AFK Voice Control for AI Agents via Bluetooth Headset

> **Away From Keyboard (AFK)?** Walk around your room and **swipe your Bluetooth headset** to talk to your AI agent and send messages — no walking back to your desk to press hotkeys.

Turn standard Bluetooth headset gestures (Sony WH/WF, AirPods, Bose, Sennheiser, etc.) into per-app voice-input hotkeys, optional microphone switching, and one-gesture Send on Windows — built to integrate cleanly with AI agents (Antigravity, Claude Code, Codex, DeepSeek Harness, Cursor).

## Multiple Modes

1. **`Win+H` Universal Dictation Mode**: set `start_hotkey` to `win+h`, `stop_hotkey` to `esc`, and `send_key` to `enter`. Works in almost any Windows text box without memorizing per-app shortcuts (note: Windows Voice Typing adds a bit of startup/commit latency).
2. **Agent Native Voice Mode**: bind each foreground app to its own native voice hotkey (e.g., `ctrl+m` for Antigravity, `ctrl+d` for DeepSeek Harness / LearnHarness). Usually snappier than `Win+H`.
3. **Agent-Native Skill Mode**: install `skills/headset-voice-bridge/` and ask your agent in plain language to change hotkeys or microphones; `config.json` hot-reloads automatically within ~1s.

## How to Open the Settings UI

By design, **no window pops up on startup**. The app sits silently in the Windows system tray (on Windows 11, check the `^` overflow menu near the clock):
- **Option 1**: double-click the `HeadsetVoiceBridge` tray icon (or right-click → **Open Settings**).
- **Option 2**: run `.\HeadsetVoiceBridge.exe --settings`.
- Inside Settings you'll find a **gesture recorder**, microphone dropdowns, a running-window process picker, and per-app start/stop/send hotkeys.

- **Zero always-on window**: ~40 KB native Windows executable built with the built-in .NET 4 `csc.exe` (no Electron, no installer, no runtime).
- **Agent-native**: install `skills/headset-voice-bridge/` into your agent and configure `config.json` in plain language (hot-reloads within ~1s).
- **On-demand Settings UI**: run `--settings` or double-click the tray icon for a gesture recorder (captures both `WH_KEYBOARD_LL` and Windows SMTC), microphone dropdowns, and per-app profile editor.
- **Fixes Windows 11 paused-video hijacking**: dynamically claims Windows **SMTC** focus while a configured target app is in the foreground, releases immediately when you switch away, and yields when another app is actively `Playing` (paused browser videos never block your gestures).

## Build

No Visual Studio or SDK required on Windows:

```powershell
.\build.ps1
```

## CLI

- `.\HeadsetVoiceBridge.exe --list-mics` — list active capture devices
- `.\HeadsetVoiceBridge.exe --list-windows` — list visible window process names
- `.\HeadsetVoiceBridge.exe --settings` — open Settings UI on demand
- `.\HeadsetVoiceBridge.exe --config <path>` — use custom config path
- `.\HeadsetVoiceBridge.exe --test-smtc` — verify SMTC takeover

> Tip: Don't want per-app voice hotkeys? Set `start_hotkey` to `win+h` (Windows Voice Typing — works in nearly any text box, with `stop_hotkey: "esc"` or `""` and `send_key: "enter"`). App-native hotkeys like `ctrl+m` / `ctrl+d` are also supported and often commit faster.

## Agent Integration

- **Antigravity**: copy `plugins/antigravity/` to `~/.gemini/config/plugins/headset-voice-bridge/`, copy `skills/headset-voice-bridge/` into its `skills/` folder, and update `sidecars/headset-voice/sidecar.json` with your absolute `HeadsetVoiceBridge.exe` path.
- **Other local agents (Claude Code, Codex, DeepSeek Harness, Cursor, etc.)**: install `skills/headset-voice-bridge/` into the agent's skills directory and run `Start-Process HeadsetVoiceBridge.exe -WindowStyle Hidden` (a single-instance mutex ensures multiple agents share one background process).

## Known Limits

- Switching a Classic Bluetooth headset into HFP mic mode plays the headset's own firmware chime and drops temporarily to mono call quality (hardware limitation). Disable `switch_mic` if you use a desk/USB mic.
- Only gestures forwarded over Windows AVRCP (`Prev`, `Next`, `Play/Pause`, `Stop`) can be captured.
- Unsigned binaries using `WH_KEYBOARD_LL` and undocumented `IPolicyConfig` may trigger antivirus false positives; inspect `src/HeadsetVoiceBridge.cs` and build locally with `.\build.ps1`.
