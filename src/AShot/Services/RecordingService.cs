using System.Diagnostics;
using System.IO;
using AShot.Models;
using AShot.Native;
using ScreenRecorderLib;
using Forms = System.Windows.Forms;

namespace AShot.Services;

public record MonitorOption(string DeviceName, string FriendlyName, int Width, int Height, int Left, int Top, bool IsPrimary)
{
    public string DisplayText => $"{FriendlyName} ({Width}×{Height}){(IsPrimary ? " • Основной" : "")}";
    public override string ToString() => DisplayText;
}

public record WindowOption(IntPtr Handle, string Title, string ProcessName)
{
    public string DisplayText => string.IsNullOrWhiteSpace(ProcessName) ? Title : $"[{ProcessName}] {Title}";
    public override string ToString() => DisplayText;
}

public record AudioDeviceOption(string DeviceName, string FriendlyName, bool IsDefault)
{
    public string DisplayText => IsDefault ? $"{FriendlyName} (По умолч.)" : FriendlyName;
    public override string ToString() => DisplayText;
}

public sealed class RecordingService : IDisposable
{
    private readonly SettingsService _settings;
    private Recorder? _recorder;
    private readonly Stopwatch _elapsedWatch = new();
    private string? _activeOutputPath;

    public bool IsRecording => _recorder?.Status is RecorderStatus.Recording or RecorderStatus.Paused;
    public bool IsPaused => _recorder?.Status == RecorderStatus.Paused;
    public RecorderStatus Status => _recorder?.Status ?? RecorderStatus.Idle;
    public TimeSpan Elapsed => _elapsedWatch.Elapsed;
    public string? ActiveOutputPath => _activeOutputPath;
    public System.Windows.Rect? ActiveCaptureBoundsPx { get; private set; }

    public event Action<RecorderStatus>? StatusChanged;
    public event Action<string>? RecordingCompleted;
    public event Action<string>? RecordingFailed;

    public RecordingService(SettingsService settings)
    {
        _settings = settings;
    }

    public static List<MonitorOption> GetMonitors()
    {
        var result = new List<MonitorOption>();
        try
        {
            var srlDisplays = Recorder.GetDisplays();
            var screens = Forms.Screen.AllScreens;

            foreach (var screen in screens)
            {
                var match = srlDisplays.FirstOrDefault(d =>
                    string.Equals(d.DeviceName, screen.DeviceName, StringComparison.OrdinalIgnoreCase));
                string friendly = match?.FriendlyName ?? screen.DeviceName.Replace(@"\\.\", "");
                result.Add(new MonitorOption(
                    screen.DeviceName,
                    friendly,
                    screen.Bounds.Width,
                    screen.Bounds.Height,
                    screen.Bounds.Left,
                    screen.Bounds.Top,
                    screen.Primary));
            }
        }
        catch { }

        if (result.Count == 0)
        {
            var primary = Forms.Screen.PrimaryScreen;
            if (primary != null)
            {
                result.Add(new MonitorOption(
                    primary.DeviceName,
                    "Основной монитор",
                    primary.Bounds.Width,
                    primary.Bounds.Height,
                    primary.Bounds.Left,
                    primary.Bounds.Top,
                    true));
            }
        }

        return result.OrderByDescending(m => m.IsPrimary).ToList();
    }

    public static List<WindowOption> GetWindows(IntPtr? excludePid = null)
    {
        var result = new List<WindowOption>();
        int myPid = Environment.ProcessId;
        try
        {
            foreach (var w in Recorder.GetWindows())
            {
                if (!w.IsValidWindow() || string.IsNullOrWhiteSpace(w.Title))
                    continue;
                if (w.Pid.HasValue && w.Pid.Value == myPid)
                    continue;

                string proc = Win32.GetProcessName(w.Handle) ?? "";
                if (proc.Equals("TextInputHost", StringComparison.OrdinalIgnoreCase) ||
                    proc.Equals("ApplicationFrameHost", StringComparison.OrdinalIgnoreCase) && w.Title.Length < 2)
                    continue;

                result.Add(new WindowOption(w.Handle, w.Title.Trim(), proc));
            }
        }
        catch { }

        return result;
    }

    public static List<AudioDeviceOption> GetMicrophones()
    {
        var list = new List<AudioDeviceOption>();
        try
        {
            foreach (var d in Recorder.GetSystemAudioCaptureDevices())
            {
                list.Add(new AudioDeviceOption(d.DeviceName, d.FriendlyName, d.IsDefaultDevice));
            }
        }
        catch { }
        return list.OrderByDescending(d => d.IsDefault).ToList();
    }

    public static List<AudioDeviceOption> GetSystemAudioDevices()
    {
        var list = new List<AudioDeviceOption>();
        try
        {
            foreach (var d in Recorder.GetSystemAudioLoopbackDevices())
            {
                list.Add(new AudioDeviceOption(d.DeviceName, d.FriendlyName, d.IsDefaultDevice));
            }
        }
        catch { }
        return list.OrderByDescending(d => d.IsDefault).ToList();
    }

    public (bool Success, string Message) StartRecording(CaptureConfig config)
    {
        if (IsRecording)
            return (false, "Запись уже идёт");

        try
        {
            Directory.CreateDirectory(_settings.Current.OutputFolder);
            string fileName = $"AShot_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.mp4";
            _activeOutputPath = Path.Combine(_settings.Current.OutputFolder, fileName);

            var (source, cropRect, warningNote, boundsPx) = BuildRecordingSource(config);
            ActiveCaptureBoundsPx = boundsPx;

            var audioSources = new List<AudioSourceBase>();
            if (config.RecordSystemAudio)
            {
                var loopback = string.IsNullOrWhiteSpace(config.SystemAudioDeviceName)
                    ? LoopbackAudioSource.Default
                    : new LoopbackAudioSource(config.SystemAudioDeviceName);
                loopback.Volume = Math.Clamp(config.SystemAudioVolume, 0f, 2f);
                loopback.IsAudioCaptureEnabled = true;
                audioSources.Add(loopback);
            }

            if (config.RecordMicrophone)
            {
                var mic = string.IsNullOrWhiteSpace(config.MicrophoneDeviceName)
                    ? CaptureAudioSource.Default
                    : new CaptureAudioSource(config.MicrophoneDeviceName);
                mic.Volume = Math.Clamp(config.MicrophoneVolume, 0f, 2f);
                mic.IsAudioCaptureEnabled = true;
                audioSources.Add(mic);
            }

            var outputOpts = new OutputOptions
            {
                RecorderMode = RecorderMode.Video,
                Stretch = StretchMode.Uniform
            };

            if (cropRect != null)
            {
                outputOpts.SourceRect = cropRect;
                outputOpts.OutputFrameSize = new ScreenSize(cropRect.Width, cropRect.Height);
            }

            var options = new RecorderOptions
            {
                SourceOptions = new SourceOptions
                {
                    RecordingSources = new List<RecordingSourceBase> { source }
                },
                OutputOptions = outputOpts,
                AudioOptions = new AudioOptions
                {
                    IsAudioEnabled = audioSources.Count > 0,
                    AudioSources = audioSources,
                    Bitrate = AudioBitrate.bitrate_160kbps,
                    Channels = AudioChannels.Stereo
                },
                VideoEncoderOptions = new VideoEncoderOptions
                {
                    Framerate = Math.Clamp(config.Fps, 15, 120),
                    Bitrate = Math.Clamp(config.BitrateMbps, 2, 40) * 1_000_000,
                    Quality = Math.Clamp(config.Quality, 40, 100),
                    IsHardwareEncodingEnabled = config.HardwareEncoding,
                    IsLowLatencyEnabled = true,
                    IsMp4FastStartEnabled = true,
                    IsFixedFramerate = false,
                    Encoder = new H264VideoEncoder
                    {
                        BitrateMode = H264BitrateControlMode.CBR,
                        EncoderProfile = H264Profile.High
                    }
                },
                MouseOptions = new MouseOptions
                {
                    IsMousePointerEnabled = config.CaptureCursor,
                    IsMouseClicksDetected = config.HighlightClicks,
                    MouseLeftClickDetectionColor = "#FF3B5C",
                    MouseRightClickDetectionColor = "#3B82F6",
                    MouseClickDetectionRadius = 24,
                    MouseClickDetectionDuration = 160,
                    MouseClickDetectionMode = MouseDetectionMode.Hook
                }
            };

            CleanupRecorder();
            _recorder = Recorder.CreateRecorder(options);
            _recorder.OnRecordingComplete += OnRecComplete;
            _recorder.OnRecordingFailed += OnRecFailed;
            _recorder.OnStatusChanged += OnRecStatusChanged;

            _elapsedWatch.Reset();
            _recorder.Record(_activeOutputPath);

            // Persist as last capture config
            _settings.Current.LastCapture = config.Clone();
            _settings.Save();

            return (true, warningNote ?? $"Запись: {config.GetShortSummary()}");
        }
        catch (Exception ex)
        {
            CleanupRecorder();
            return (false, $"Ошибка старта записи: {ex.Message}");
        }
    }

    private (RecordingSourceBase Source, ScreenRect? Crop, string? Note, System.Windows.Rect? BoundsPx) BuildRecordingSource(CaptureConfig config)
    {
        if (config.Mode == CaptureMode.WindowIsolated || config.Mode == CaptureMode.WindowArea)
        {
            IntPtr hwnd = ResolveWindowHandle(config);
            if (hwnd != IntPtr.Zero)
            {
                if (Win32.IsIconic(hwnd))
                    Win32.ShowWindow(hwnd, 9); // SW_RESTORE

                if (config.Mode == CaptureMode.WindowIsolated)
                {
                    var wSrc = new WindowRecordingSource(hwnd)
                    {
                        IsCursorCaptureEnabled = config.CaptureCursor,
                        IsBorderRequired = false
                    };
                    return (wSrc, null, null, null);
                }

                // WindowArea: bring to front and crop its display rect so live drawing overlay is captured!
                Win32.SetForegroundWindow(hwnd);
                if (Win32.TryGetWindowBounds(hwnd, out var wr))
                {
                    return BuildDisplayCropFromAbsoluteRect(wr.Left, wr.Top, wr.Width, wr.Height, config.CaptureCursor);
                }
            }

            // Graceful fallback to primary monitor if window was closed
            var fallback = new DisplayRecordingSource(DisplayRecordingSource.MainMonitor)
            {
                IsCursorCaptureEnabled = config.CaptureCursor,
                IsBorderRequired = false,
                RecorderApi = RecorderApi.WindowsGraphicsCapture
            };
            return (fallback, null, "Окно не найдено — запись основного экрана", null);
        }

        if (config.Mode == CaptureMode.Region && config.RegionWidth >= 32 && config.RegionHeight >= 32)
        {
            return BuildDisplayCropFromAbsoluteRect(
                config.RegionX, config.RegionY, config.RegionWidth, config.RegionHeight, config.CaptureCursor);
        }

        // Default: Monitor
        var deviceName = string.IsNullOrWhiteSpace(config.MonitorDeviceName)
            ? DisplayRecordingSource.MainMonitor.DeviceName
            : config.MonitorDeviceName;

        var monSrc = new DisplayRecordingSource(deviceName)
        {
            IsCursorCaptureEnabled = config.CaptureCursor,
            IsBorderRequired = false,
            RecorderApi = RecorderApi.WindowsGraphicsCapture
        };
        var matchedScreen = Forms.Screen.AllScreens.FirstOrDefault(s =>
            string.Equals(s.DeviceName, deviceName, StringComparison.OrdinalIgnoreCase)) ?? Forms.Screen.PrimaryScreen;
        System.Windows.Rect? monBounds = matchedScreen != null
            ? new System.Windows.Rect(matchedScreen.WorkingArea.Left, matchedScreen.WorkingArea.Top, matchedScreen.WorkingArea.Width, matchedScreen.WorkingArea.Height)
            : null;
        return (monSrc, null, null, monBounds);
    }

    private static (RecordingSourceBase Source, ScreenRect? Crop, string? Note, System.Windows.Rect? BoundsPx) BuildDisplayCropFromAbsoluteRect(
        int absX, int absY, int width, int height, bool captureCursor)
    {
        int centerX = absX + width / 2;
        int centerY = absY + height / 2;
        var screen = Forms.Screen.FromPoint(new System.Drawing.Point(centerX, centerY));
        var sb = screen.Bounds;

        var (left, top, w, h) = ClampEvenRegion(absX - sb.Left, absY - sb.Top, width, height, sb.Width, sb.Height);

        var src = new DisplayRecordingSource(screen.DeviceName)
        {
            IsCursorCaptureEnabled = captureCursor,
            IsBorderRequired = false,
            RecorderApi = RecorderApi.WindowsGraphicsCapture
        };

        var absClamped = new System.Windows.Rect(sb.Left + left, sb.Top + top, w, h);
        return (src, new ScreenRect(left, top, w, h), null, absClamped);
    }

    public static (int Left, int Top, int Width, int Height) ClampEvenRegion(
        int relX, int relY, int width, int height, int boundsW, int boundsH)
    {
        int left = Math.Clamp(relX, 0, Math.Max(0, boundsW - 32));
        int top = Math.Clamp(relY, 0, Math.Max(0, boundsH - 32));
        int right = Math.Clamp(relX + width, left + 32, boundsW);
        int bottom = Math.Clamp(relY + height, top + 32, boundsH);

        int w = Math.Max(32, (right - left) & ~1);
        int h = Math.Max(32, (bottom - top) & ~1);
        return (left, top, w, h);
    }

    private static IntPtr ResolveWindowHandle(CaptureConfig config)
    {
        if (config.WindowHandle != IntPtr.Zero && Win32.IsWindow(config.WindowHandle))
            return config.WindowHandle;

        // Re-find by process name / title if app restarted
        var windows = GetWindows();
        if (!string.IsNullOrWhiteSpace(config.WindowTitle))
        {
            var exact = windows.FirstOrDefault(w =>
                string.Equals(w.Title, config.WindowTitle, StringComparison.OrdinalIgnoreCase));
            if (exact != null) return exact.Handle;
        }
        if (!string.IsNullOrWhiteSpace(config.WindowProcessName))
        {
            var byProc = windows.FirstOrDefault(w =>
                string.Equals(w.ProcessName, config.WindowProcessName, StringComparison.OrdinalIgnoreCase));
            if (byProc != null) return byProc.Handle;
        }
        return IntPtr.Zero;
    }

    public void TogglePause()
    {
        if (_recorder == null) return;
        if (_recorder.Status == RecorderStatus.Recording)
        {
            _recorder.Pause();
            _elapsedWatch.Stop();
        }
        else if (_recorder.Status == RecorderStatus.Paused)
        {
            _recorder.Resume();
            _elapsedWatch.Start();
        }
    }

    public void StopRecording()
    {
        if (_recorder == null) return;
        try
        {
            _elapsedWatch.Stop();
            _recorder.Stop();
        }
        catch { }
    }

    private void OnRecStatusChanged(object? sender, RecordingStatusEventArgs e)
    {
        if (e.Status == RecorderStatus.Recording)
            _elapsedWatch.Start();
        else if (e.Status == RecorderStatus.Paused || e.Status == RecorderStatus.Idle)
            _elapsedWatch.Stop();

        StatusChanged?.Invoke(e.Status);
    }

    private void OnRecComplete(object? sender, RecordingCompleteEventArgs e)
    {
        _elapsedWatch.Stop();
        string path = !string.IsNullOrWhiteSpace(e.FilePath) ? e.FilePath : (_activeOutputPath ?? "");
        RecordingCompleted?.Invoke(path);
    }

    private void OnRecFailed(object? sender, RecordingFailedEventArgs e)
    {
        _elapsedWatch.Stop();
        RecordingFailed?.Invoke(e.Error ?? "Неизвестная ошибка записи");
    }

    private void CleanupRecorder()
    {
        if (_recorder != null)
        {
            _recorder.OnRecordingComplete -= OnRecComplete;
            _recorder.OnRecordingFailed -= OnRecFailed;
            _recorder.OnStatusChanged -= OnRecStatusChanged;
            try { _recorder.Dispose(); } catch { }
            _recorder = null;
        }
    }

    public void Dispose() => CleanupRecorder();
}
