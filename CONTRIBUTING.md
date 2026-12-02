# Contributing to AShot

Thank you for your interest in contributing to **AShot**!

## Prerequisites

- Windows 10 (2004+) or Windows 11 (x64)
- [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0)
- Optional: `ffmpeg.exe` on `PATH` to run end-to-end video/GIF export tests locally

## Building & Testing

```powershell
# Restore & build (x64 only — ScreenRecorderLib uses native x64 Media Foundation wrappers)
dotnet build AShot.slnx -c Release

# Run all unit & E2E tests
dotnet test AShot.slnx -c Release
```

## Guidelines

- Keep startup latency and memory usage minimal — avoid heavy dependencies.
- All capture-excluded overlays (`RecordingHudWindow`, `ToastNotificationWindow`) must use `AllowsTransparency="False"` so Win32 `SetWindowDisplayAffinity(WDA_EXCLUDEFROMCAPTURE)` succeeds reliably on both Windows 10 and Windows 11.
- Never block inside low-level Win32 input hook callbacks (`GlobalInputHook`); dispatch UI updates asynchronously.
- Ensure `dotnet build AShot.slnx -c Release` compiles with **0 warnings and 0 errors** and `dotnet test` passes before opening a Pull Request.
