---
name: headset-voice-bridge
description: Configure, start, stop, or troubleshoot HeadsetVoiceBridge (Windows Bluetooth AVRCP/SMTC headset gesture -> AI agent voice hotkey + optional mic switch + Send). Works with Antigravity, Claude Code, Codex, DeepSeek Harness, Cursor, and any desktop app with a voice-input hotkey.
---

# HeadsetVoiceBridge Agent Skill

A tiny (~40 KB), silent, zero-dependency Windows background bridge that turns standard Bluetooth headset gestures (`prev_track` / `next_track` / `play_pause`) into per-app voice hotkeys, optional microphone switching, and optional Send (`Enter` / `Ctrl+Enter`).

## Quick CLI Reference

Run next to `HeadsetVoiceBridge.exe`:

- List active microphones (`*` marks current default):
  `.\HeadsetVoiceBridge.exe --list-mics`
- List running visible app process names (for `profiles[].process`):
  `.\HeadsetVoiceBridge.exe --list-windows`
- Open the on-demand Settings UI (with gesture recorder, mic dropdowns, and profile editor):
  `.\HeadsetVoiceBridge.exe --settings`
- Verify Windows SMTC takeover works:
  `.\HeadsetVoiceBridge.exe --test-smtc`

## Configuring via `config.json` (Hot-Reloads Automatically)

`HeadsetVoiceBridge.exe` automatically reloads `config.json` within ~1 second after you edit it — no restart needed.

Key fields:
- `trigger`: `"prev_track"` (swipe back `0xB1`), `"next_track"` (swipe forward `0xB0`), `"double_play_pause"`, `"play_pause"`, `"stop"`, `"none"`
- `send_trigger`: gesture to stop speaking (if active), restore mic, wait `send_settle_ms`, and send `send_key` (default `"next_track"`; `"none"` to disable)
- `auto_send_on_stop`: `true`/`false`
- `switch_mic`: `true`/`false`
- `talk_mic`: exact name or substring from `--list-mics` (empty = keep current mic)
- `restore_mic`: exact name or substring from `--list-mics` (empty = restore previous mic)
- `mic_settle_ms`: delay after switching mic before sending `start_hotkey` (default `500` for Bluetooth HFP; use `0` for USB/wired mics)
- `smtc_takeover`: `true` (default) — claims Windows SMTC focus when a matching app is foreground so paused browser videos don't swallow Bluetooth AVRCP gestures
- `yield_when_other_playing`: `true` (default) — yields SMTC when another app is actively `Playing` (paused videos do NOT block you)
- `profiles`: array of `{ name, process, enabled, start_hotkey, stop_hotkey, send_key }`
  - Leave `stop_hotkey` empty `""` to reuse `start_hotkey` as a toggle.
  - Supported keys: `ctrl`, `alt`, `shift`, `win`, `a-z`, `0-9`, `f1-f24`, `enter`, `space`, `tab`, `esc`, `none`.

## Starting Silently (for Agents without Native Sidecars)

If your agent does not auto-launch sidecars (e.g. Claude Code, Codex, DeepSeek Harness), start it once in the background — a single-instance mutex prevents duplicates across multiple agents:

```powershell
Start-Process '.\HeadsetVoiceBridge.exe' -WindowStyle Hidden
```

## Known Hardware Limits

- Switching a Classic Bluetooth headset into HFP mic mode triggers the headset's own firmware chime and temporarily lowers audio to mono call quality. Set `switch_mic: false` to stay in stereo A2DP using a desk/USB mic.
- Gestures the headset does not expose over Windows AVRCP (e.g. Sony palm-cover Quick Attention) cannot be captured.
