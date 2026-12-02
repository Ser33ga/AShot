using System.Collections.Concurrent;
using System.IO;
using System.Text;

namespace AShot.Services;

public sealed class KeystrokeLogService
{
    private readonly ConcurrentQueue<string> _entries = new();
    private bool _enabled;
    private DateTime _startedAt;

    public void BeginSession(bool enabled)
    {
        while (_entries.TryDequeue(out _)) { }
        _enabled = enabled;
        _startedAt = DateTime.Now;
    }

    public void LogKey(TimeSpan videoTime, string label, bool isDown, bool ctrl, bool alt, bool shift)
    {
        if (!_enabled) return;

        string action = isDown ? "DOWN " : "UP   ";
        string combo = "";
        if (isDown && label is not ("Ctrl" or "Alt" or "Shift"))
        {
            var mods = new List<string>();
            if (ctrl) mods.Add("Ctrl");
            if (alt) mods.Add("Alt");
            if (shift) mods.Add("Shift");
            if (mods.Count > 0)
                combo = $"  ({string.Join("+", mods)}+{label})";
        }

        _entries.Enqueue($"[{FormatTs(videoTime)}] {action} {label}{combo}");
    }

    public void LogMouse(TimeSpan videoTime, string button, bool isDown, int x, int y)
    {
        if (!_enabled) return;
        string action = isDown ? "CLICK" : "REL  ";
        _entries.Enqueue($"[{FormatTs(videoTime)}] {action} {button} ({x}, {y})");
    }

    public string? SaveForVideo(string videoFilePath)
    {
        if (!_enabled || string.IsNullOrWhiteSpace(videoFilePath))
            return null;

        var lines = new List<string>();
        while (_entries.TryDequeue(out var line))
            lines.Add(line);

        if (lines.Count == 0)
            return null;

        try
        {
            string logPath = GetLogPathForVideo(videoFilePath);
            var sb = new StringBuilder();
            sb.AppendLine($"# AShot Keystroke Log — {Path.GetFileName(videoFilePath)}");
            sb.AppendLine($"# Started: {_startedAt:yyyy-MM-dd HH:mm:ss}  |  Events: {lines.Count}");
            sb.AppendLine("# Format: [mm:ss.fff] ACTION KEY");
            sb.AppendLine();
            foreach (var l in lines) sb.AppendLine(l);

            File.WriteAllText(logPath, sb.ToString(), Encoding.UTF8);
            return logPath;
        }
        catch
        {
            return null;
        }
    }

    public static string GetLogPathForVideo(string videoFilePath)
        => Path.ChangeExtension(videoFilePath, ".keys.txt");

    public static void CopyTrimmedLogForEdit(string sourceVideoPath, string editedVideoPath, double trimStartSec, double trimEndSec)
    {
        try
        {
            string srcLog = GetLogPathForVideo(sourceVideoPath);
            if (!File.Exists(srcLog)) return;

            string dstLog = GetLogPathForVideo(editedVideoPath);
            var lines = File.ReadAllLines(srcLog, Encoding.UTF8);
            var outEvents = new List<string>();

            foreach (var line in lines)
            {
                if (!line.StartsWith('[') || line.IndexOf(']') is not (var closeIdx and > 1))
                    continue;

                string tsText = line[1..closeIdx];
                if (!TryParseTs(tsText, out var ts))
                    continue;

                double sec = ts.TotalSeconds;
                if (sec < trimStartSec - 0.05) continue;
                if (trimEndSec > trimStartSec + 0.1 && sec > trimEndSec + 0.05) continue;

                var shifted = TimeSpan.FromSeconds(Math.Max(0, sec - trimStartSec));
                outEvents.Add($"[{FormatTs(shifted)}]{line[(closeIdx + 1)..]}");
            }

            if (outEvents.Count == 0) return;

            var sb = new StringBuilder();
            sb.AppendLine($"# AShot Keystroke Log — {Path.GetFileName(editedVideoPath)}");
            sb.AppendLine($"# Derived from: {Path.GetFileName(sourceVideoPath)}  |  Events: {outEvents.Count}");
            sb.AppendLine("# Format: [mm:ss.fff] ACTION KEY");
            sb.AppendLine();
            foreach (var ev in outEvents) sb.AppendLine(ev);

            File.WriteAllText(dstLog, sb.ToString(), Encoding.UTF8);
        }
        catch { }
    }

    private static bool TryParseTs(string text, out TimeSpan ts)
    {
        // Supports mm:ss.fff and hh:mm:ss.fff
        if (text.Count(c => c == ':') == 1)
            text = "00:" + text;
        return TimeSpan.TryParse(text, System.Globalization.CultureInfo.InvariantCulture, out ts);
    }

    private static string FormatTs(TimeSpan ts)
        => ts.TotalHours >= 1
            ? ts.ToString(@"hh\:mm\:ss\.fff")
            : ts.ToString(@"mm\:ss\.fff");
}
