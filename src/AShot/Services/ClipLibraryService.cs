using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using AShot.Models;
using AShot.Native;

namespace AShot.Services;

public sealed class ClipLibraryService
{
    private readonly SettingsService _settings;

    public ObservableCollection<ClipItem> Clips { get; } = new();
    public event Action? ClipsUpdated;

    public ClipLibraryService(SettingsService settings)
    {
        _settings = settings;
    }

    public string? GetLatestClipPath()
    {
        var saved = _settings.Current.LastClipPath;
        if (!string.IsNullOrWhiteSpace(saved) && File.Exists(saved))
            return saved;

        var first = Clips.FirstOrDefault(c => File.Exists(c.FilePath));
        if (first != null) return first.FilePath;

        var dir = _settings.Current.OutputFolder;
        if (!Directory.Exists(dir)) return null;

        return Directory.EnumerateFiles(dir, "*.mp4")
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .FirstOrDefault();
    }

    public void RegisterNewClip(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath)) return;
        _settings.Current.LastClipPath = filePath;
        _settings.Save();
        Refresh();
    }

    public void Refresh()
    {
        var dir = _settings.Current.OutputFolder;
        if (!Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var files = Directory.EnumerateFiles(dir, "*.*")
            .Where(p => p.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase)
                     || p.EndsWith(".gif", StringComparison.OrdinalIgnoreCase))
            .Select(p => new FileInfo(p))
            .Where(fi => fi.Length > 0)
            .OrderByDescending(fi => fi.LastWriteTimeUtc)
            .Take(80)
            .ToList();

        var existingByPath = Clips.ToDictionary(c => c.FilePath, StringComparer.OrdinalIgnoreCase);

        Application.Current.Dispatcher.Invoke(() =>
        {
            Clips.Clear();
            foreach (var fi in files)
            {
                if (existingByPath.TryGetValue(fi.FullName, out var old) && old.SizeBytes == fi.Length)
                {
                    Clips.Add(old);
                }
                else
                {
                    var item = new ClipItem
                    {
                        FilePath = fi.FullName,
                        FileName = fi.Name,
                        CreatedAt = fi.LastWriteTime,
                        SizeBytes = fi.Length
                    };
                    Clips.Add(item);
                    LoadMetadataAsync(item);
                }
            }
            ClipsUpdated?.Invoke();
        });
    }

    private void LoadMetadataAsync(ClipItem item)
    {
        Task.Run(() =>
        {
            var thumb = Win32.GetShellThumbnail(item.FilePath, 320, 180);
            var dur = TryGetDurationShellOrFfprobe(item.FilePath);

            Application.Current?.Dispatcher.BeginInvoke(() =>
            {
                if (thumb != null) item.Thumbnail = thumb;
                if (dur > TimeSpan.Zero) item.Duration = dur;
            });
        });
    }

    private TimeSpan TryGetDurationShellOrFfprobe(string filePath)
    {
        try
        {
            var ffInfo = FfmpegLocator.Detect(_settings.Current.CustomFfmpegPath);
            if (!string.IsNullOrWhiteSpace(ffInfo.ExecutablePath))
            {
                var ffprobe = Path.Combine(Path.GetDirectoryName(ffInfo.ExecutablePath)!, "ffprobe.exe");
                if (File.Exists(ffprobe))
                {
                    using var p = new Process();
                    p.StartInfo = new ProcessStartInfo
                    {
                        FileName = ffprobe,
                        Arguments = $"-v error -show_entries format=duration -of default=noprint_wrappers=1:nokey=1 \"{filePath}\"",
                        RedirectStandardOutput = true,
                        UseShellExecute = false,
                        CreateNoWindow = true
                    };
                    p.Start();
                    string outStr = p.StandardOutput.ReadToEnd().Trim();
                    p.WaitForExit(2000);
                    if (double.TryParse(outStr, NumberStyles.Float, CultureInfo.InvariantCulture, out double sec) && sec > 0)
                        return TimeSpan.FromSeconds(sec);
                }
            }
        }
        catch { }

        return TimeSpan.Zero;
    }

    public bool DeleteClip(ClipItem item)
    {
        try
        {
            if (File.Exists(item.FilePath))
                File.Delete(item.FilePath);
            if (item.HasKeyLog)
                File.Delete(item.KeyLogPath);

            Application.Current.Dispatcher.Invoke(() => Clips.Remove(item));

            if (string.Equals(_settings.Current.LastClipPath, item.FilePath, StringComparison.OrdinalIgnoreCase))
            {
                _settings.Current.LastClipPath = Clips.FirstOrDefault()?.FilePath;
                _settings.Save();
            }

            ClipsUpdated?.Invoke();
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static void RevealInExplorer(string filePath)
    {
        try
        {
            if (File.Exists(filePath))
                Process.Start("explorer.exe", $"/select,\"{filePath}\"");
            else if (Directory.Exists(filePath))
                Process.Start("explorer.exe", $"\"{filePath}\"");
        }
        catch { }
    }
}
