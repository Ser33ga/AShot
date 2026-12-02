using System.Text.Json.Serialization;

namespace AShot.Models;

public enum CaptureMode
{
    Monitor,
    WindowArea,
    WindowIsolated,
    Region
}

public class CaptureConfig
{
    public CaptureMode Mode { get; set; } = CaptureMode.Monitor;
    public string? MonitorDeviceName { get; set; }
    public string? MonitorFriendlyName { get; set; }

    public string? WindowTitle { get; set; }
    public string? WindowProcessName { get; set; }

    [JsonIgnore]
    public IntPtr WindowHandle { get; set; }

    // Physical pixel coordinates on the desktop
    public int RegionX { get; set; }
    public int RegionY { get; set; }
    public int RegionWidth { get; set; } = 1280;
    public int RegionHeight { get; set; } = 720;

    public int Fps { get; set; } = 60;
    public int BitrateMbps { get; set; } = 10;
    public int Quality { get; set; } = 80;
    public bool HardwareEncoding { get; set; } = true;
    public bool CaptureCursor { get; set; } = true;
    public bool HighlightClicks { get; set; } = true;
    public bool ShowKeystrokesOnScreen { get; set; } = true;
    public bool LogKeystrokesToFile { get; set; } = true;

    public bool RecordMicrophone { get; set; } = true;
    public string? MicrophoneDeviceName { get; set; }
    public float MicrophoneVolume { get; set; } = 1.0f;

    public bool RecordSystemAudio { get; set; } = true;
    public string? SystemAudioDeviceName { get; set; }
    public float SystemAudioVolume { get; set; } = 0.85f;

    public CaptureConfig Clone() => new()
    {
        Mode = Mode,
        MonitorDeviceName = MonitorDeviceName,
        MonitorFriendlyName = MonitorFriendlyName,
        WindowTitle = WindowTitle,
        WindowProcessName = WindowProcessName,
        WindowHandle = WindowHandle,
        RegionX = RegionX,
        RegionY = RegionY,
        RegionWidth = RegionWidth,
        RegionHeight = RegionHeight,
        Fps = Fps,
        BitrateMbps = BitrateMbps,
        Quality = Quality,
        HardwareEncoding = HardwareEncoding,
        CaptureCursor = CaptureCursor,
        HighlightClicks = HighlightClicks,
        ShowKeystrokesOnScreen = ShowKeystrokesOnScreen,
        LogKeystrokesToFile = LogKeystrokesToFile,
        RecordMicrophone = RecordMicrophone,
        MicrophoneDeviceName = MicrophoneDeviceName,
        MicrophoneVolume = MicrophoneVolume,
        RecordSystemAudio = RecordSystemAudio,
        SystemAudioDeviceName = SystemAudioDeviceName,
        SystemAudioVolume = SystemAudioVolume
    };

    public string GetShortSummary() => Mode switch
    {
        CaptureMode.Monitor => string.IsNullOrWhiteSpace(MonitorFriendlyName) ? "Основной монитор" : $"Экран: {MonitorFriendlyName}",
        CaptureMode.WindowArea => string.IsNullOrWhiteSpace(WindowTitle) ? "Окно (область)" : $"Окно: {Truncate(WindowTitle, 32)}",
        CaptureMode.WindowIsolated => string.IsNullOrWhiteSpace(WindowTitle) ? "Окно (WGC)" : $"Окно (WGC): {Truncate(WindowTitle, 28)}",
        CaptureMode.Region => $"Область {RegionWidth}×{RegionHeight}",
        _ => "Экран"
    };

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..(max - 1)] + "…";
}
