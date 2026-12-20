# HeadsetVoiceBridge — 离开电脑也能跟 AI Agent 语音对话（AFK 耳机控）

> **AFK（Away From Keyboard）神器**：站起来走动、离开键盘时，直接**滑一下蓝牙耳机**就能跟你的 AI Agent 说话并发送消息——不用走回电脑前按键盘。

把任意标准蓝牙耳机（索尼 WH/WF、AirPods、Bose、森海塞尔、三星、漫步者等）的**滑动/切歌/双击手势**，变成任意 Windows AI Agent（Antigravity、Claude Code、Codex、DeepSeek Harness、Cursor 等）的**无线语音唤醒 + 可选切麦 + 一键发送**工具。

## 多种使用形态（自由切换）

1. **`Win+H` 通用听写形态**：把规则里的 `start_hotkey` 设为 `win+h`、`stop_hotkey` 设为 `esc`、`send_key` 设为 `enter`，几乎所有 Windows 输入框都能直接用，不用记各家软件快捷键（注：`Win+H` 依赖系统听写面板，启动和收尾会有一点延迟）。
2. **Agent 原生语音形态**：给不同软件配各自的原生语音快捷键（如 Antigravity 用 `ctrl+m`、DeepSeek Harness / LearnHarness 用 `ctrl+d`），切到哪个软件前台就自动套用哪套规则，通常比系统 `Win+H` 响应更跟手。
3. **Agent Skill 对话配置形态**：装进 Agent 的 Skill/Plugin 目录后，直接用自然语言跟 Agent 说“帮我换个麦克风 / 改个快捷键”，它改完 `config.json` 后 **约 1 秒自动热重载**，不用手动开软件。

## 设置界面怎么打开？

程序为了不打扰桌面，**启动时默认静默无弹窗**，只在系统右下角托盘驻留图标（Windows 11 默认收在任务栏右下角的 `^` 折叠箭头里）：
- **方式一**：找到右下角托盘图标（`HeadsetVoiceBridge`），**双击**或右键点 **「打开设置（手势 / 麦克风 / 软件规则）...」**。
- **方式二**：在程序目录运行命令行 `.\HeadsetVoiceBridge.exe --settings`。
- 设置界面内自带：**「录入手势」按钮**、麦克风下拉选择、运行中软件窗口选择器，以及每条规则的开始/结束/发送快捷键。

- **零常驻窗口**：平时静默待在后台（约 40 KB 纯原生 `.exe`，无 Electron、无安装包、无运行时依赖），**绝不弹窗口**。
- **Agent 原生集成**：装进任意 Agent 的 Skill/Plugin 目录后，直接跟 Agent 说「帮我把说话键改成 `Ctrl+D`，麦克风换成 XX」即可自动热重载 `config.json`，不需要开软件调参数。
- **按需设置界面**：双击托盘图标或运行 `--settings` 才弹出设置窗口，内置**「录入手势」按钮**、麦克风下拉框、运行中窗口选择器。
- **解决 Windows 11 蓝牙被浏览器抢占的坑**：后台开着暂停的 B 站/YouTube 视频时，普通键盘钩子/AHK 会直接失效；本工具在目标软件回到前台时自动动态接管 **SMTC**，切走 0.25 秒内自动归还，且默认在**后台正在播放（`Playing`）**时自动让给播放器。

## 快速使用

### 1. 编译（无需安装 VS 或 .NET SDK）
Windows 自带 .NET Framework 4 编译器，直接运行：
```powershell
.\build.ps1
```
或者从 GitHub Actions Artifact 直接下载编译好的 `HeadsetVoiceBridge.exe`。

### 2. 接入你的 AI Agent

| Agent | 接入方式 |
| :--- | :--- |
| **Antigravity** | 把 `plugins/antigravity/` 复制到 `~/.gemini/config/plugins/headset-voice-bridge/`，将 `sidecars/headset-voice/sidecar.json` 里的路径改为你的 `HeadsetVoiceBridge.exe` 绝对路径，并复制 `skills/headset-voice-bridge/` 到插件 `skills/` 下即可随 Antigravity 自动启停。 |
| **Claude Code / Codex / DeepSeek Harness / WorkBuddy / Cursor** | 把 `skills/headset-voice-bridge/` 复制到对应 Agent 的 Skills 目录，需要时运行 `Start-Process HeadsetVoiceBridge.exe -WindowStyle Hidden`（带单实例互斥锁，多个 Agent 共用同一个后台进程，不会重复启动）。 |
| **云端网页 Bot（如 Coze 网页版）** | 本地 Windows 蓝牙切麦工具不适用于纯云端平台；若在桌面浏览器里使用网页版，可把目标进程设成 `chrome` / `msedge`（但会与浏览器其他标签页共享进程名，慎用）。 |

### 3. 配置方式（二选一，支持 `Win+H` 通用听写）
- **对 Agent 说话**（推荐）：直接让 Agent 调用 `--list-mics` / `--list-windows` 并编辑 `config.json`（改完约 1 秒自动热重载，不用重启）。
- **图形设置**：运行 `.\HeadsetVoiceBridge.exe --settings` 或双击托盘图标，点「录入手势」对耳机滑一下即可绑定。
- **不想逐个软件记快捷键？** 把某条规则的 `start_hotkey` 设为 `win+h`（Windows 自带语音听写，几乎所有输入框都能直接用；`stop_hotkey` 可填 `esc` 或留空复用 `win+h`，`send_key` 填 `enter`）。若软件自带语音（如 `ctrl+m`、`ctrl+d`），通常收尾上屏更干脆，按自己手感二选一即可。

## CLI 参数
- `--list-mics`：列出当前可用麦克风（`*` 为默认）
- `--list-windows`：列出当前有可见窗口的进程名
- `--settings`：打开设置窗口
- `--config <path>`：指定配置文件路径
- `--test-smtc`：自检 Windows SMTC 媒体焦点接管

## 已知硬件限制（诚实说明）
- **蓝牙切麦提示音与短暂电话音质**：经典蓝牙切到 HFP 麦克风时，耳机固件自身会播提示音并切到单声道通话音质，这是蓝牙协议硬件限制。若使用桌面 USB 麦，关闭 `switch_mic` 即可全程保持高音质。
- **仅限 AVRCP 暴露给 Windows 的手势**：像索尼捂耳透传、AirPods 某些仅限 Apple 生态的动作不会发给 Windows，但标准的切歌/播放暂停手势基本全支持。
- **杀软误报提醒**：未签名的开源 `.exe` 使用了 `WH_KEYBOARD_LL` 与 Windows `IPolicyConfig` 接口，个别杀软可能误报，推荐直接查看源码并运行 `.\build.ps1` 本地编译。

## License
MIT
