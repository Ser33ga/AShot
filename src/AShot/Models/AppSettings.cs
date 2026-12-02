using System.IO;
using System.Windows.Input;

namespace AShot.Models;

public enum VideoAndKeysPasteMode
{
    PathsOnly,
    PathAndInlineLog,
    FilesDrop
}

public class AppSettings
{
    public string OutputFolder { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
        "AShot");

    public bool StartWithWindows { get; set; } = false;
    public bool StartMinimizedToTray { get; set; } = false;
    public bool MinimizeToTrayOnClose { get; set; } = true;
    public bool ShowRecordingHud { get; set; } = true;
    public bool ShowToastNotifications { get; set; } = true;

    public bool AutoCopyFileAfterStop { get; set; } = true;
    public bool AutoOpenEditorAfterStop { get; set; } = false;

    public bool AutoSendCtrlVOnPaste { get; set; } = true;
    public string PastePathTemplate { get; set; } = "{path}";
    public VideoAndKeysPasteMode VideoAndKeysPasteMode { get; set; } = VideoAndKeysPasteMode.PathsOnly;

    public string LivePenColor { get; set; } = "#FF3B30";
    public double LivePenThickness { get; set; } = 4.5;
    public double LiveAutoFadeSeconds { get; set; } = 0; // 0 = stays until cleared

    public string? CustomFfmpegPath { get; set; }
    public string? LastClipPath { get; set; }

    public CaptureConfig LastCapture { get; set; } = new();

    public Dictionary<HotkeyAction, HotkeyBinding> Hotkeys { get; set; } = CreateDefaultHotkeys();

    public static Dictionary<HotkeyAction, HotkeyBinding> CreateDefaultHotkeys() => new()
    {
        [HotkeyAction.OpenApp] = HotkeyBinding.FromWpf(ModifierKeys.Control | ModifierKeys.Alt, Key.A),
        [HotkeyAction.RecordWithPicker] = HotkeyBinding.FromWpf(ModifierKeys.Control | ModifierKeys.Alt, Key.R),
        [HotkeyAction.RecordLastSettings] = HotkeyBinding.FromWpf(ModifierKeys.Control | ModifierKeys.Alt, Key.Q),
        [HotkeyAction.ToggleLiveDraw] = HotkeyBinding.FromWpf(ModifierKeys.Control | ModifierKeys.Alt, Key.D),
        [HotkeyAction.StopRecording] = HotkeyBinding.FromWpf(ModifierKeys.Control | ModifierKeys.Alt, Key.S),
        [HotkeyAction.EditLastClip] = HotkeyBinding.FromWpf(ModifierKeys.Control | ModifierKeys.Alt, Key.E),
        [HotkeyAction.PasteFileToChat] = HotkeyBinding.FromWpf(ModifierKeys.Control | ModifierKeys.Alt, Key.V),
        [HotkeyAction.PastePathToChat] = HotkeyBinding.FromWpf(ModifierKeys.Control | ModifierKeys.Alt, Key.P),
        [HotkeyAction.PasteVideoAndKeysToChat] = HotkeyBinding.FromWpf(ModifierKeys.Control | ModifierKeys.Alt, Key.L),
        [HotkeyAction.OpenRecentClips] = HotkeyBinding.FromWpf(ModifierKeys.Control | ModifierKeys.Alt, Key.H),
    };

    public void EnsureAllHotkeysExist()
    {
        var defaults = CreateDefaultHotkeys();
        foreach (var kv in defaults)
        {
            if (!Hotkeys.ContainsKey(kv.Key))
                Hotkeys[kv.Key] = kv.Value;
        }
    }
}
