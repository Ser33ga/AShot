<p align="center">
  <img src="assets/banner.svg" alt="AShot — Ultra-fast Windows Screen Recorder" width="100%"/>
</p>

<p align="center">
  <img src="https://img.shields.io/badge/Windows-10%20%2F%2011%20x64-0078D6?style=for-the-badge&logo=windows" alt="Windows 10/11 x64"/>
  <img src="https://img.shields.io/badge/.NET-9.0%20WPF-512BD4?style=for-the-badge&logo=dotnet" alt=".NET 9 WPF"/>
  <img src="https://img.shields.io/badge/Footprint-2.8%20MB-FF4655?style=for-the-badge" alt="2.8 MB"/>
  <img src="https://img.shields.io/badge/License-MIT-22C55E?style=for-the-badge" alt="MIT License"/>
</p>

<p align="center">
  <strong>English</strong> &nbsp;|&nbsp; <a href="README.ru.md">Русский</a>
</p>

---

**AShot** is a blazing-fast, native Windows screen recorder built in **C# / .NET 9 WPF (`x64`)** for rapid debugging, game dev bug reports, and instant video sharing into **any chat** (Telegram, Discord, Slack, browsers, or AI coding assistants).

No Electron. No browser engine bloat. **~2.8 MB portable release**, hardware-accelerated 60 FPS capture, live screen drawing, on-screen keystroke display + `.keys.txt` logging, built-in voiceover/annotation/GIF editor, and one-hotkey chat paste.

---

## Key Features

- **Hardware-Accelerated 60 FPS Recording** — uses native Windows Graphics Capture (WGC) + Media Foundation Hardware H.264 (NVENC / QSV / AMF) via `ScreenRecorderLib`, plus WASAPI system audio loopback & microphone capture.
- **Capture-Invisible HUD & Toasts** — the floating recording bar, live drawing palette, and toast notifications are excluded from the recording via Win32 `WDA_EXCLUDEFROMCAPTURE`, keeping every clip spotless.
- **Flexible Capture Sources** — pick any monitor, a specific window (area-tracked for live drawing, or isolated WGC window), or drag-select a custom screen region; or hit one hotkey to immediately re-record using your last settings.
- **Live Screen Drawing on Hotkey** — toggle a GPU-accelerated click-through overlay right during recording: Freehand Pen, Ellipse, Arrow, Rectangle, 5 vivid colors, instant Undo (`Ctrl+Z` / Right-Click / HUD), Clear (`C`), optional auto-fade, and instant exit (`Esc` or hotkey).
- **On-Screen Keystrokes & Timestamped Key Logger** — displays held keys (`W A S D`, `Space`, `Shift`, `LMB`/`RMB`) and recent key combos directly inside the captured region, and saves a synchronized `.keys.txt` timeline right next to each `.mp4`.
- **Built-in Quick Video Editor** — open the latest (or any) clip to:
  - Draw timed vector annotations (Pen, Ellipse, Arrow, Rectangle, Text) over any timestamp range.
  - Record voiceover commentary over the video via WASAPI (`NAudio`), preview each take (`▶`), and mix with or replace original audio.
  - Trim start/end and export rapidly via FFmpeg (`h264_nvenc` / `h264_qsv` / `h264_amf` / `libx264`) as **MP4** or palette-optimized **GIF**.
- **One-Hotkey Paste into ANY Chat**:
  - **File Drop (`CF_HDROP`) + auto `Ctrl+V`** for Telegram, Discord, Slack, browsers, Explorer.
  - **File Path / Custom Template + auto `Ctrl+V`** for AI coding chats & terminals.
  - **Video + Keystroke Log (`Ctrl+Alt+L`)** — pastes both `.mp4` and `.keys.txt` (paths, inline code block, or dual `CF_HDROP`).
- **Recent Clips Quick Popup** — floating history drawer with native Windows Shell video thumbnails and 1-click Edit, Copy File, Copy Path, Open Key Log, Play, and Delete.

---

## Default Global Hotkeys

All hotkeys work globally over games and desktop apps and are fully customizable in **AShot → Хоткеи**:

| Action | Default Hotkey |
| --- | --- |
| Open AShot main window | `Ctrl + Alt + A` |
| Start recording (choose window / monitor / region) | `Ctrl + Alt + R` |
| Instant record (last settings) | `Ctrl + Alt + Q` |
| Toggle Live Draw while recording (`Ctrl+Z` / RMB undo, `C` clear, `Esc` exit) | `Ctrl + Alt + D` |
| Stop recording | `Ctrl + Alt + S` |
| Edit latest clip (Draw + Voiceover + Trim + GIF) | `Ctrl + Alt + E` |
| Paste latest clip as **FILE** into active chat | `Ctrl + Alt + V` |
| Paste latest clip as **PATH / Prompt** into active chat | `Ctrl + Alt + P` |
| Paste latest clip **+ Keystroke Log** into active chat | `Ctrl + Alt + L` |
| Open Recent Clips quick popup | `Ctrl + Alt + H` |

### Drawing Mode Shortcuts (Fully Rebindable in Inspector + Presets & Mouse-Only Game Mode)

Open **AShot → Хоткеи** to switch between **4 one-click presets** (*Standard `Ctrl+Alt`*, *Gamer `F-Keys`*, *Dev `Ctrl+Shift`*, *Mouse-Only*), toggle **Mouse-Only UI Mode** (zero keyboard hooks/hotkeys so nothing ever interferes in games), or rebind / reset any global or drawing hotkey individually:

| Shortcut (Standard Preset) | Action |
| --- | --- |
| `1` / `2` / `3` / `4` (`5` Text, `0` Cursor in Editor) | Switch tool: Pen / Ellipse / Arrow / Rectangle |
| `F1`–`F5` | Pick color (Red / Yellow / Green / Cyan / White) |
| `Tab` | Cycle next color |
| `[` / `]` or Mouse Wheel | Adjust brush thickness |
| `Ctrl + Z` or Right-Click | Undo last stroke |
| `C` | Clear all strokes |
| `Esc` | Exit live drawing mode |

---

## Architecture

```text
AShot/
├── src/AShot/
│   ├── Assets/           # Multi-resolution AShot.ico (16..256px)
│   ├── Models/           # AppSettings, CaptureConfig, HotkeyBinding, ClipItem, EditorAnnotation
│   ├── Native/           # Win32 P/Invoke, HotkeyManager (HWND_MESSAGE), GlobalInputHook (WH_KEYBOARD_LL/WH_MOUSE_LL)
│   ├── Services/         # RecordingService, AudioDubService, VideoExportService, ClipboardPasteService, KeystrokeLogService, FfmpegLocator, TrayIconService
│   ├── Themes/           # DarkTheme.xaml
│   └── Views/            # MainWindow, QuickPickerWindow, RegionSelectorWindow, LiveAnnotationOverlay, RecordingHudWindow, KeystrokeOverlayWindow, EditorWindow, RecentClipsPopup
└── tests/AShot.Tests/    # xUnit unit & end-to-end FFmpeg export tests
```

---

## Requirements

- **Windows 10 (2004+, build 19041+) or Windows 11 (x64)**
- **[.NET 9 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/9.0)** *(not required if using the `-SelfContained` build)*
- **[Visual C++ Redistributable (x64)](https://aka.ms/vs/17/release/vc_redist.x64.exe)**
- **Optional:** `ffmpeg.exe` on `PATH` (or placed next to `AShot.exe` / configured in Settings) for post-editor MP4/GIF export. Screen recording itself is 100% native Windows Media Foundation and works without FFmpeg.

---

## Build & Test from Source

```powershell
# Build solution (Release x64)
dotnet build AShot.slnx -c Release

# Run unit + E2E tests
dotnet test AShot.slnx -c Release

# Publish lean portable build (~2.8 MB) + release zip
.\build-release.ps1 -Zip

# Publish fully self-contained portable build (no .NET runtime needed)
.\build-release.ps1 -SelfContained -Zip
```

---

## Contributing & License

Contributions, bug reports, and feature ideas are welcome — see [CONTRIBUTING.md](CONTRIBUTING.md).
Released under the [MIT License](LICENSE).
