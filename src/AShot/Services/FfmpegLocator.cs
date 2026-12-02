using System.Diagnostics;
using System.IO;

namespace AShot.Services;

public record FfmpegInfo(string? ExecutablePath, string? BestH264Encoder, bool HasAudioEncoder)
{
    public bool IsAvailable => !string.IsNullOrWhiteSpace(ExecutablePath)
                               && File.Exists(ExecutablePath)
                               && !string.IsNullOrWhiteSpace(BestH264Encoder);
}

public static class FfmpegLocator
{
    private static FfmpegInfo? _cached;

    public static FfmpegInfo Detect(string? customPath = null, bool forceRefresh = false)
    {
        if (!forceRefresh && _cached != null && string.IsNullOrWhiteSpace(customPath))
            return _cached;

        var candidates = new List<string>();

        if (!string.IsNullOrWhiteSpace(customPath) && File.Exists(customPath))
            candidates.Add(customPath);

        string baseDir = AppDomain.CurrentDomain.BaseDirectory;
        candidates.Add(Path.Combine(baseDir, "ffmpeg.exe"));
        candidates.Add(Path.Combine(baseDir, "ffmpeg", "ffmpeg.exe"));
        candidates.Add(Path.Combine(baseDir, "bin", "ffmpeg.exe"));

        // Search PATH entries
        var envPath = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var dir in envPath.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var candidate = Path.Combine(dir.Trim(), "ffmpeg.exe");
                if (File.Exists(candidate))
                    candidates.Add(candidate);
            }
            catch { }
        }

        // Common Windows locations & Documents/ffmpeg*
        string[] commonDirs =
        {
            @"C:\ffmpeg\bin",
            @"C:\Program Files\ffmpeg\bin",
            @"C:\tools\ffmpeg\bin",
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WinGet", "Links")
        };
        foreach (var d in commonDirs)
        {
            var c = Path.Combine(d, "ffmpeg.exe");
            if (File.Exists(c)) candidates.Add(c);
        }

        // Look inside Documents for ffmpeg builds (e.g. ffmpeg-master-latest-win64-gpl-shared)
        try
        {
            var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if (Directory.Exists(docs))
            {
                foreach (var dir in Directory.EnumerateDirectories(docs, "*ffmpeg*"))
                {
                    foreach (var file in Directory.EnumerateFiles(dir, "ffmpeg.exe", SearchOption.AllDirectories))
                        candidates.Add(file);
                }
            }
        }
        catch { }

        FfmpegInfo? best = null;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var path in candidates)
        {
            if (!File.Exists(path) || !seen.Add(Path.GetFullPath(path)))
                continue;

            var info = Probe(path);
            if (!info.IsAvailable) continue;

            // Prefer h264_nvenc > h264_amf/h264_qsv > libx264 > h264_mf
            if (info.BestH264Encoder == "h264_nvenc")
            {
                best = info;
                break;
            }
            if (best == null || Rank(info.BestH264Encoder) > Rank(best.BestH264Encoder))
            {
                best = info;
            }
        }

        var result = best ?? new FfmpegInfo(null, null, false);
        if (string.IsNullOrWhiteSpace(customPath))
            _cached = result;
        return result;
    }

    private static int Rank(string? encoder) => encoder switch
    {
        "h264_nvenc" => 5,
        "h264_qsv" => 4,
        "h264_amf" => 4,
        "libx264" => 3,
        "h264_mf" => 2,
        _ => 0
    };

    private static FfmpegInfo Probe(string exePath)
    {
        try
        {
            using var p = new Process();
            p.StartInfo = new ProcessStartInfo
            {
                FileName = exePath,
                Arguments = "-hide_banner -encoders",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            p.Start();
            string output = p.StandardOutput.ReadToEnd();
            p.WaitForExit(3000);

            string? bestVideo = null;
            if (output.Contains("h264_nvenc")) bestVideo = "h264_nvenc";
            else if (output.Contains("h264_qsv")) bestVideo = "h264_qsv";
            else if (output.Contains("h264_amf")) bestVideo = "h264_amf";
            else if (output.Contains("libx264")) bestVideo = "libx264";
            else if (output.Contains("h264_mf")) bestVideo = "h264_mf";

            bool hasAac = output.Contains(" aac ") || output.Contains("aac_mf");
            return new FfmpegInfo(exePath, bestVideo, hasAac);
        }
        catch
        {
            return new FfmpegInfo(null, null, false);
        }
    }
}
