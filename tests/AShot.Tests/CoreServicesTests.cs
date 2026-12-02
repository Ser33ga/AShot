using System.IO;
using System.Windows.Input;
using AShot.Models;
using AShot.Native;
using AShot.Services;

namespace AShot.Tests;

public class CoreServicesTests
{
    [Fact]
    public void DefaultHotkeys_CoverAllActions_WithTitlesAndDescriptions()
    {
        var defaults = AppSettings.CreateDefaultHotkeys();
        foreach (var action in Enum.GetValues<HotkeyAction>())
        {
            Assert.True(defaults.ContainsKey(action), $"Missing default hotkey for {action}");
            Assert.True(defaults[action].Enabled);
            Assert.NotEqual(0u, defaults[action].VirtualKey);
            Assert.False(string.IsNullOrWhiteSpace(HotkeyActionMeta.GetTitle(action)));
            Assert.False(string.IsNullOrWhiteSpace(HotkeyActionMeta.GetDescription(action)));
        }
    }

    [Fact]
    public void HotkeyBinding_FormatsReadableDisplayStrings()
    {
        var combo = HotkeyBinding.FromWpf(ModifierKeys.Control | ModifierKeys.Alt, Key.R);
        Assert.Equal("Ctrl + Alt + R", combo.ToDisplayString());

        var disabled = new HotkeyBinding(0, 0, false);
        Assert.Equal("Не задан", disabled.ToDisplayString());
    }

    [Fact]
    public void AppSettings_EnsureAllHotkeysExist_PreservesCustomAndAddsNew()
    {
        var settings = new AppSettings();
        settings.Hotkeys.Remove(HotkeyAction.PasteVideoAndKeysToChat);
        var customStop = HotkeyBinding.FromWpf(ModifierKeys.Shift, Key.F9);
        settings.Hotkeys[HotkeyAction.StopRecording] = customStop;

        settings.EnsureAllHotkeysExist();

        Assert.True(settings.Hotkeys.ContainsKey(HotkeyAction.PasteVideoAndKeysToChat));
        Assert.Equal("Shift + F9", settings.Hotkeys[HotkeyAction.StopRecording].ToDisplayString());
    }

    [Fact]
    public void ClampEvenRegion_EnforcesEvenDimensionsAndBounds()
    {
        var (l, t, w, h) = RecordingService.ClampEvenRegion(-50, 10, 1281, 723, 1920, 1080);
        Assert.Equal(0, l);
        Assert.Equal(10, t);
        Assert.Equal(0, w % 2);
        Assert.Equal(0, h % 2);
        Assert.True(l + w <= 1920);
        Assert.True(t + h <= 1080);

        // Minimum 32x32 guard
        var (_, _, minW, minH) = RecordingService.ClampEvenRegion(100, 100, 5, 7, 1920, 1080);
        Assert.True(minW >= 32 && minW % 2 == 0);
        Assert.True(minH >= 32 && minH % 2 == 0);
    }

    [Fact]
    public void OptionRecords_ToString_ReturnsFriendlyDisplayText()
    {
        var mon = new MonitorOption(@"\\.\DISPLAY1", "24G1WG4", 1920, 1080, 0, 0, true);
        Assert.Contains("24G1WG4", mon.ToString());
        Assert.DoesNotContain("MonitorOption", mon.ToString());

        var win = new WindowOption(new IntPtr(123), "Roblox Studio", "RobloxStudioBeta");
        Assert.Equal("[RobloxStudioBeta] Roblox Studio", win.ToString());

        var audio = new AudioDeviceOption("{dev-id}", "Realtek Mic", true);
        Assert.Contains("Realtek Mic", audio.ToString());
        Assert.DoesNotContain("AudioDeviceOption", audio.ToString());
    }

    [Fact]
    public void KeystrokeLogService_SavesAndTrimsWithExactTimeShift()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"AShot_KeyTest_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            string fakeVideo = Path.Combine(tempDir, "clip.mp4");
            string fakeEdit = Path.Combine(tempDir, "clip_edit.mp4");

            var logger = new KeystrokeLogService();
            logger.BeginSession(true);
            logger.LogKey(TimeSpan.FromSeconds(0.5), "W", true, false, false, false);
            logger.LogKey(TimeSpan.FromSeconds(2.0), "Z", true, true, false, false);
            logger.LogMouse(TimeSpan.FromSeconds(3.25), "LMB", true, 640, 360);
            logger.LogKey(TimeSpan.FromSeconds(6.0), "Space", true, false, false, false);

            string? saved = logger.SaveForVideo(fakeVideo);
            Assert.NotNull(saved);
            Assert.True(File.Exists(saved));

            string raw = File.ReadAllText(saved!);
            Assert.Contains("[00:02.000] DOWN  Z  (Ctrl+Z)", raw);
            Assert.Contains("[00:03.250] CLICK LMB (640, 360)", raw);

            // Trim [1.5 .. 4.5] -> only 2.0s (-> 0.5s) and 3.25s (-> 1.75s) should survive
            KeystrokeLogService.CopyTrimmedLogForEdit(fakeVideo, fakeEdit, 1.5, 4.5);
            string editLogPath = KeystrokeLogService.GetLogPathForVideo(fakeEdit);
            Assert.True(File.Exists(editLogPath));

            string trimmed = File.ReadAllText(editLogPath);
            Assert.DoesNotContain("DOWN  W", trimmed);
            Assert.DoesNotContain("Space", trimmed);
            Assert.Contains("[00:00.500] DOWN  Z  (Ctrl+Z)", trimmed);
            Assert.Contains("[00:01.750] CLICK LMB (640, 360)", trimmed);
        }
        finally
        {
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }

    [Fact]
    public void GlobalInputHook_FormatsCommonVirtualKeys()
    {
        Assert.Equal("Esc", GlobalInputHook.FormatVkLabel(0x1B));
        Assert.Equal("Space", GlobalInputHook.FormatVkLabel(0x20));
        Assert.Equal("W", GlobalInputHook.FormatVkLabel(0x57));
        Assert.Equal("F9", GlobalInputHook.FormatVkLabel(0x78));
        Assert.Equal("Ctrl", GlobalInputHook.FormatVkLabel(0xA2));
    }

    [Fact]
    public void ParseFfmpegProbeStderr_ExtractsDimensionsAudioAndDuration()
    {
        const string sampleWithAudio = """
            Input #0, mov,mp4,m4a,3gp,3g2,mj2, from 'test.mp4':
              Duration: 00:00:18.45, start: 0.000000, bitrate: 8120 kb/s
              Stream #0:0[0x1](und): Video: h264 (High), yuv420p(tv, bt709), 1920x1080 [SAR 1:1 DAR 16:9], 60 fps
              Stream #0:1[0x2](und): Audio: aac (LC), 48000 Hz, stereo, fltp, 160 kb/s
            """;

        var info = VideoExportService.ParseFfmpegProbeStderr(sampleWithAudio);
        Assert.Equal(1920, info.Width);
        Assert.Equal(1080, info.Height);
        Assert.True(info.HasAudio);
        Assert.InRange(info.DurationSec, 18.4, 18.5);

        const string sampleSilent = """
            Input #0, mov,mp4, from 'silent.mp4':
              Duration: 00:01:05.00, start: 0.000000
              Stream #0:0: Video: h264, yuv420p, 1280x720, 30 fps
            """;

        var silent = VideoExportService.ParseFfmpegProbeStderr(sampleSilent);
        Assert.Equal(1280, silent.Width);
        Assert.Equal(720, silent.Height);
        Assert.False(silent.HasAudio);
        Assert.InRange(silent.DurationSec, 64.9, 65.1);
    }

    [Fact]
    public void LiveAnnotationOverlay_PaletteAndThicknessClamp_WorkCleanly()
    {
        Assert.Equal(5, Views.LiveAnnotationOverlay.PaletteHex.Length);
        Assert.Equal(2.0, Views.LiveAnnotationOverlay.ClampThickness(-5));
        Assert.Equal(20.0, Views.LiveAnnotationOverlay.ClampThickness(99));
        Assert.Equal(5.5, Views.LiveAnnotationOverlay.ClampThickness(5.5));
    }

    [Fact]
    public void DrawHotkeys_AndPresets_CoverAllActionsAndMouseOnlyMode()
    {
        var s = new AppSettings();
        s.EnsureAllHotkeysExist();

        foreach (var act in Enum.GetValues<DrawHotkeyAction>())
        {
            Assert.True(s.DrawHotkeys.ContainsKey(act), $"Missing draw hotkey {act}");
            Assert.False(string.IsNullOrWhiteSpace(HotkeyActionMeta.GetDrawTitle(act)));
            Assert.False(string.IsNullOrWhiteSpace(HotkeyActionMeta.GetDrawDescription(act)));
        }

        // Verify matching logic
        Assert.True(s.DrawHotkeys[DrawHotkeyAction.Undo].Matches(0x5A, ctrl: true, alt: false, shift: false));
        Assert.False(s.DrawHotkeys[DrawHotkeyAction.Undo].Matches(0x5A, ctrl: false, alt: false, shift: false));

        // Verify Gamer F-Keys preset
        s.ApplyPreset(HotkeyPreset.GamerFKeys);
        Assert.False(s.MouseOnlyUiMode);
        Assert.Equal("F9", s.Hotkeys[HotkeyAction.RecordLastSettings].ToDisplayString());
        Assert.Equal("NumPad1", s.DrawHotkeys[DrawHotkeyAction.ToolPen].ToDisplayString());

        // Verify Mouse-Only preset disables keyboard interception without deleting bindings
        s.ApplyPreset(HotkeyPreset.MouseOnly);
        Assert.True(s.MouseOnlyUiMode);
        Assert.True(s.DisableDrawKeyboardIntercept);

        // Verify Standard reset restores defaults cleanly
        s.ApplyPreset(HotkeyPreset.Standard);
        Assert.False(s.MouseOnlyUiMode);
        Assert.False(s.DisableDrawKeyboardIntercept);
        Assert.Equal("1", s.DrawHotkeys[DrawHotkeyAction.ToolPen].ToDisplayString());
    }
}
