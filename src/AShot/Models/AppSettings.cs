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

    // Input interception / Game-safe controls
    public bool MouseOnlyUiMode { get; set; } = false;
    public bool DisableDrawKeyboardIntercept { get; set; } = false;
    public string ActiveHotkeyPreset { get; set; } = "Standard";

    public string LivePenColor { get; set; } = "#FF3B30";
    public double LivePenThickness { get; set; } = 4.5;
    public double LiveAutoFadeSeconds { get; set; } = 0; // 0 = stays until cleared

    public string? CustomFfmpegPath { get; set; }
    public string? LastClipPath { get; set; }

    public CaptureConfig LastCapture { get; set; } = new();

    public Dictionary<HotkeyAction, HotkeyBinding> Hotkeys { get; set; } = CreateDefaultHotkeys();
    public Dictionary<DrawHotkeyAction, HotkeyBinding> DrawHotkeys { get; set; } = CreateDefaultDrawHotkeys();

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

    public static Dictionary<DrawHotkeyAction, HotkeyBinding> CreateDefaultDrawHotkeys() => new()
    {
        [DrawHotkeyAction.ToolPen] = HotkeyBinding.FromWpf(ModifierKeys.None, Key.D1),
        [DrawHotkeyAction.ToolEllipse] = HotkeyBinding.FromWpf(ModifierKeys.None, Key.D2),
        [DrawHotkeyAction.ToolArrow] = HotkeyBinding.FromWpf(ModifierKeys.None, Key.D3),
        [DrawHotkeyAction.ToolRectangle] = HotkeyBinding.FromWpf(ModifierKeys.None, Key.D4),
        [DrawHotkeyAction.ToolText] = HotkeyBinding.FromWpf(ModifierKeys.None, Key.D5),
        [DrawHotkeyAction.ToolCursor] = HotkeyBinding.FromWpf(ModifierKeys.None, Key.D0),
        [DrawHotkeyAction.ColorRed] = HotkeyBinding.FromWpf(ModifierKeys.None, Key.F1),
        [DrawHotkeyAction.ColorYellow] = HotkeyBinding.FromWpf(ModifierKeys.None, Key.F2),
        [DrawHotkeyAction.ColorGreen] = HotkeyBinding.FromWpf(ModifierKeys.None, Key.F3),
        [DrawHotkeyAction.ColorCyan] = HotkeyBinding.FromWpf(ModifierKeys.None, Key.F4),
        [DrawHotkeyAction.ColorWhite] = HotkeyBinding.FromWpf(ModifierKeys.None, Key.F5),
        [DrawHotkeyAction.CycleColor] = HotkeyBinding.FromWpf(ModifierKeys.None, Key.Tab),
        [DrawHotkeyAction.BrushThinner] = HotkeyBinding.FromWpf(ModifierKeys.None, Key.OemOpenBrackets),
        [DrawHotkeyAction.BrushThicker] = HotkeyBinding.FromWpf(ModifierKeys.None, Key.OemCloseBrackets),
        [DrawHotkeyAction.Undo] = HotkeyBinding.FromWpf(ModifierKeys.Control, Key.Z),
        [DrawHotkeyAction.ClearAll] = HotkeyBinding.FromWpf(ModifierKeys.None, Key.C),
        [DrawHotkeyAction.ExitDrawMode] = HotkeyBinding.FromWpf(ModifierKeys.None, Key.Escape),
    };

    public void ApplyPreset(HotkeyPreset preset)
    {
        ActiveHotkeyPreset = preset.ToString();

        switch (preset)
        {
            case HotkeyPreset.Standard:
                MouseOnlyUiMode = false;
                DisableDrawKeyboardIntercept = false;
                Hotkeys = CreateDefaultHotkeys();
                DrawHotkeys = CreateDefaultDrawHotkeys();
                break;

            case HotkeyPreset.GamerFKeys:
                MouseOnlyUiMode = false;
                DisableDrawKeyboardIntercept = false;
                Hotkeys = new Dictionary<HotkeyAction, HotkeyBinding>
                {
                    [HotkeyAction.OpenApp] = HotkeyBinding.FromWpf(ModifierKeys.Alt, Key.F6),
                    [HotkeyAction.RecordWithPicker] = HotkeyBinding.FromWpf(ModifierKeys.Alt, Key.F9),
                    [HotkeyAction.RecordLastSettings] = HotkeyBinding.FromWpf(ModifierKeys.None, Key.F9),
                    [HotkeyAction.ToggleLiveDraw] = HotkeyBinding.FromWpf(ModifierKeys.None, Key.F8),
                    [HotkeyAction.StopRecording] = HotkeyBinding.FromWpf(ModifierKeys.None, Key.F10),
                    [HotkeyAction.EditLastClip] = HotkeyBinding.FromWpf(ModifierKeys.Alt, Key.F10),
                    [HotkeyAction.PasteFileToChat] = HotkeyBinding.FromWpf(ModifierKeys.Alt, Key.F11),
                    [HotkeyAction.PastePathToChat] = HotkeyBinding.FromWpf(ModifierKeys.Alt, Key.F12),
                    [HotkeyAction.PasteVideoAndKeysToChat] = HotkeyBinding.FromWpf(ModifierKeys.Control | ModifierKeys.Alt, Key.F12),
                    [HotkeyAction.OpenRecentClips] = HotkeyBinding.FromWpf(ModifierKeys.Alt, Key.F8),
                };
                DrawHotkeys = new Dictionary<DrawHotkeyAction, HotkeyBinding>
                {
                    [DrawHotkeyAction.ToolPen] = HotkeyBinding.FromWpf(ModifierKeys.None, Key.NumPad1),
                    [DrawHotkeyAction.ToolEllipse] = HotkeyBinding.FromWpf(ModifierKeys.None, Key.NumPad2),
                    [DrawHotkeyAction.ToolArrow] = HotkeyBinding.FromWpf(ModifierKeys.None, Key.NumPad3),
                    [DrawHotkeyAction.ToolRectangle] = HotkeyBinding.FromWpf(ModifierKeys.None, Key.NumPad4),
                    [DrawHotkeyAction.ToolText] = HotkeyBinding.FromWpf(ModifierKeys.None, Key.NumPad5),
                    [DrawHotkeyAction.ToolCursor] = HotkeyBinding.FromWpf(ModifierKeys.None, Key.NumPad0),
                    [DrawHotkeyAction.ColorRed] = HotkeyBinding.FromWpf(ModifierKeys.None, Key.F1),
                    [DrawHotkeyAction.ColorYellow] = HotkeyBinding.FromWpf(ModifierKeys.None, Key.F2),
                    [DrawHotkeyAction.ColorGreen] = HotkeyBinding.FromWpf(ModifierKeys.None, Key.F3),
                    [DrawHotkeyAction.ColorCyan] = HotkeyBinding.FromWpf(ModifierKeys.None, Key.F4),
                    [DrawHotkeyAction.ColorWhite] = HotkeyBinding.FromWpf(ModifierKeys.None, Key.F5),
                    [DrawHotkeyAction.CycleColor] = HotkeyBinding.FromWpf(ModifierKeys.None, Key.NumPad7),
                    [DrawHotkeyAction.BrushThinner] = HotkeyBinding.FromWpf(ModifierKeys.None, Key.Subtract),
                    [DrawHotkeyAction.BrushThicker] = HotkeyBinding.FromWpf(ModifierKeys.None, Key.Add),
                    [DrawHotkeyAction.Undo] = HotkeyBinding.FromWpf(ModifierKeys.Control, Key.Z),
                    [DrawHotkeyAction.ClearAll] = HotkeyBinding.FromWpf(ModifierKeys.None, Key.NumPad9),
                    [DrawHotkeyAction.ExitDrawMode] = HotkeyBinding.FromWpf(ModifierKeys.None, Key.Escape),
                };
                break;

            case HotkeyPreset.DevCtrlShift:
                MouseOnlyUiMode = false;
                DisableDrawKeyboardIntercept = false;
                Hotkeys = new Dictionary<HotkeyAction, HotkeyBinding>
                {
                    [HotkeyAction.OpenApp] = HotkeyBinding.FromWpf(ModifierKeys.Control | ModifierKeys.Shift, Key.F1),
                    [HotkeyAction.RecordWithPicker] = HotkeyBinding.FromWpf(ModifierKeys.Control | ModifierKeys.Shift, Key.F2),
                    [HotkeyAction.RecordLastSettings] = HotkeyBinding.FromWpf(ModifierKeys.Control | ModifierKeys.Shift, Key.F3),
                    [HotkeyAction.ToggleLiveDraw] = HotkeyBinding.FromWpf(ModifierKeys.Control | ModifierKeys.Shift, Key.F4),
                    [HotkeyAction.StopRecording] = HotkeyBinding.FromWpf(ModifierKeys.Control | ModifierKeys.Shift, Key.F5),
                    [HotkeyAction.EditLastClip] = HotkeyBinding.FromWpf(ModifierKeys.Control | ModifierKeys.Shift, Key.F6),
                    [HotkeyAction.PasteFileToChat] = HotkeyBinding.FromWpf(ModifierKeys.Control | ModifierKeys.Shift, Key.F7),
                    [HotkeyAction.PastePathToChat] = HotkeyBinding.FromWpf(ModifierKeys.Control | ModifierKeys.Shift, Key.F8),
                    [HotkeyAction.PasteVideoAndKeysToChat] = HotkeyBinding.FromWpf(ModifierKeys.Control | ModifierKeys.Shift, Key.F9),
                    [HotkeyAction.OpenRecentClips] = HotkeyBinding.FromWpf(ModifierKeys.Control | ModifierKeys.Shift, Key.F10),
                };
                DrawHotkeys = CreateDefaultDrawHotkeys();
                break;

            case HotkeyPreset.MouseOnly:
                MouseOnlyUiMode = true;
                DisableDrawKeyboardIntercept = true;
                break;
        }
    }

    public void EnsureAllHotkeysExist()
    {
        Hotkeys ??= new();
        foreach (var kv in CreateDefaultHotkeys())
        {
            if (!Hotkeys.ContainsKey(kv.Key))
                Hotkeys[kv.Key] = kv.Value;
        }

        DrawHotkeys ??= new();
        foreach (var kv in CreateDefaultDrawHotkeys())
        {
            if (!DrawHotkeys.ContainsKey(kv.Key))
                DrawHotkeys[kv.Key] = kv.Value;
        }
    }
}
