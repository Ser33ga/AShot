using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AShot.Models;
using AShot.Views;

namespace AShot.Services;

public class VideoExportOptions
{
    public string InputPath { get; set; } = "";
    public string OutputPath { get; set; } = "";
    public bool ExportAsGif { get; set; }
    public int GifFps { get; set; } = 15;
    public int GifMaxWidth { get; set; } = 960;
    public double TrimStartSec { get; set; }
    public double TrimEndSec { get; set; }
    public double TotalDurationSec { get; set; }
    public List<EditorAnnotation> Annotations { get; set; } = new();
    public List<VoiceoverTake> Voiceovers { get; set; } = new();
    public bool ReplaceOriginalAudio { get; set; }
    public double OriginalAudioVolume { get; set; } = 0.6;
    public double VoiceoverVolume { get; set; } = 1.2;
    public string? CustomFfmpegPath { get; set; }
}

public record VideoProbeInfo(int Width, int Height, bool HasAudio, double DurationSec);

public static class VideoExportService
{
    public static VideoProbeInfo ProbeVideo(string ffmpegExe, string videoPath)
    {
        int w = 1920, h = 1080;
        bool hasAudio = false;
        double dur = 0;

        try
        {
            string ffprobe = Path.Combine(Path.GetDirectoryName(ffmpegExe)!, "ffprobe.exe");
            if (File.Exists(ffprobe))
            {
                using var p = new Process();
                p.StartInfo = new ProcessStartInfo
                {
                    FileName = ffprobe,
                    Arguments = $"-v error -show_entries stream=codec_type,width,height -show_entries format=duration -of default=noprint_wrappers=1 \"{videoPath}\"",
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                p.Start();
                string text = p.StandardOutput.ReadToEnd();
                p.WaitForExit(3000);

                foreach (var raw in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                {
                    var line = raw.Trim();
                    if (line.StartsWith("width=") && int.TryParse(line[6..], out int pw) && pw > 0) w = pw;
                    else if (line.StartsWith("height=") && int.TryParse(line[7..], out int ph) && ph > 0) h = ph;
                    else if (line.Equals("codec_type=audio", StringComparison.OrdinalIgnoreCase)) hasAudio = true;
                    else if (line.StartsWith("duration=") && double.TryParse(line[9..], NumberStyles.Float, CultureInfo.InvariantCulture, out double d) && d > 0) dur = d;
                }
                return new VideoProbeInfo(w, h, hasAudio, dur);
            }

            // Fallback when ffprobe.exe is absent: parse `ffmpeg -i` stderr directly
            using var fp = new Process();
            fp.StartInfo = new ProcessStartInfo
            {
                FileName = ffmpegExe,
                Arguments = $"-hide_banner -i \"{videoPath}\"",
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            fp.Start();
            string stderr = fp.StandardError.ReadToEnd();
            fp.WaitForExit(3000);
            return ParseFfmpegProbeStderr(stderr);
        }
        catch { }

        return new VideoProbeInfo(w, h, hasAudio, dur);
    }

    public static VideoProbeInfo ParseFfmpegProbeStderr(string stderr)
    {
        int w = 1920, h = 1080;
        bool hasAudio = false;
        double dur = 0;

        var durMatch = Regex.Match(stderr, @"Duration:\s*(\d+):(\d+):(\d+(?:\.\d+)?)");
        if (durMatch.Success)
        {
            int hh = int.Parse(durMatch.Groups[1].Value, CultureInfo.InvariantCulture);
            int mm = int.Parse(durMatch.Groups[2].Value, CultureInfo.InvariantCulture);
            double ss = double.Parse(durMatch.Groups[3].Value, CultureInfo.InvariantCulture);
            dur = hh * 3600 + mm * 60 + ss;
        }

        foreach (var raw in stderr.Split('\n'))
        {
            if (raw.Contains("Video:", StringComparison.OrdinalIgnoreCase))
            {
                var resMatch = Regex.Match(raw, @",\s*(\d{2,5})x(\d{2,5})[\s,\[]");
                if (resMatch.Success)
                {
                    w = int.Parse(resMatch.Groups[1].Value, CultureInfo.InvariantCulture);
                    h = int.Parse(resMatch.Groups[2].Value, CultureInfo.InvariantCulture);
                }
            }
            else if (raw.Contains("Audio:", StringComparison.OrdinalIgnoreCase))
            {
                hasAudio = true;
            }
        }

        return new VideoProbeInfo(w, h, hasAudio, dur);
    }

    public static async Task<(bool Success, string Message)> ExportAsync(VideoExportOptions opt)
    {
        var ff = FfmpegLocator.Detect(opt.CustomFfmpegPath);
        if (!ff.IsAvailable || string.IsNullOrWhiteSpace(ff.ExecutablePath))
        {
            return (false, "FFmpeg с поддержкой H.264 не найден. Укажите путь к ffmpeg.exe в Настройках.");
        }

        string tempDir = Path.Combine(Path.GetTempPath(), $"AShot_Export_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var probe = ProbeVideo(ff.ExecutablePath, opt.InputPath);
            double trimStart = Math.Max(0, opt.TrimStartSec);
            double trimEnd = opt.TrimEndSec > trimStart + 0.1 ? opt.TrimEndSec : (probe.DurationSec > 0 ? probe.DurationSec : opt.TotalDurationSec);
            double outDuration = Math.Max(0.2, trimEnd - trimStart);

            // 1. Render timed annotation PNG layers on UI thread
            var overlayLayers = new List<(string PngPath, double RelStart, double RelEnd)>();
            var grouped = opt.Annotations
                .Where(a => a.EndSec > trimStart && a.StartSec < trimEnd)
                .GroupBy(a => (Start: Math.Round(Math.Max(0, a.StartSec - trimStart), 2),
                               End: Math.Round(Math.Min(outDuration, a.EndSec - trimStart), 2)))
                .ToList();

            if (grouped.Count > 0)
            {
                await Application.Current.Dispatcher.InvokeAsync(() =>
                {
                    int idx = 0;
                    foreach (var grp in grouped)
                    {
                        string pngPath = Path.Combine(tempDir, $"ann_{idx++}.png");
                        RenderAnnotationsToPng(grp.ToList(), probe.Width, probe.Height, pngPath);
                        overlayLayers.Add((pngPath, grp.Key.Start, grp.Key.End));
                    }
                });
            }

            // 2. Build FFmpeg arguments
            var args = new StringBuilder();
            args.Append("-y -hide_banner ");

            // Input 0: trimmed video
            if (trimStart > 0.02)
                args.Append(CultureInfo.InvariantCulture, $"-ss {trimStart:F3} ");
            if (trimEnd > trimStart + 0.1 && (opt.TotalDurationSec <= 0 || trimEnd < opt.TotalDurationSec - 0.05))
                args.Append(CultureInfo.InvariantCulture, $"-t {outDuration:F3} ");

            args.Append($"-i \"{opt.InputPath}\" ");

            // Inputs 1..K: overlay PNGs
            int nextInputIdx = 1;
            var overlayInputIndices = new List<(int InputIdx, double Start, double End)>();
            foreach (var layer in overlayLayers)
            {
                args.Append($"-i \"{layer.PngPath}\" ");
                overlayInputIndices.Add((nextInputIdx++, layer.RelStart, layer.RelEnd));
            }

            // Inputs K+1..M: voiceover WAV takes (only for MP4, skipped for silent GIF)
            var activeTakes = opt.ExportAsGif
                ? new List<VoiceoverTake>()
                : opt.Voiceovers
                    .Where(v => File.Exists(v.FilePath) && (v.StartSec + v.DurationSec) > trimStart && v.StartSec < trimEnd)
                    .ToList();

            var voiceInputIndices = new List<(int InputIdx, VoiceoverTake Take)>();
            foreach (var take in activeTakes)
            {
                args.Append($"-i \"{take.FilePath}\" ");
                voiceInputIndices.Add((nextInputIdx++, take));
            }

            // Filtergraph
            var fc = new List<string>();
            string videoMap = "0:v";

            if (overlayInputIndices.Count > 0)
            {
                string currentV = "[0:v]";
                for (int i = 0; i < overlayInputIndices.Count; i++)
                {
                    var (inIdx, s, e) = overlayInputIndices[i];
                    string outLabel = i == overlayInputIndices.Count - 1 ? "[vout]" : $"[v{i}]";
                    fc.Add(string.Format(CultureInfo.InvariantCulture,
                        "{0}[{1}:v]overlay=0:0:enable='between(t,{2:F3},{3:F3})'{4}",
                        currentV, inIdx, s, e, outLabel));
                    currentV = outLabel;
                }
                videoMap = "[vout]";
            }

            if (opt.ExportAsGif)
            {
                string srcVideo = videoMap == "0:v" ? "[0:v]" : videoMap;
                int gifFps = Math.Clamp(opt.GifFps, 8, 30);
                int maxW = Math.Clamp(opt.GifMaxWidth, 320, 1920);
                fc.Add($"{srcVideo}fps={gifFps},scale='min({maxW},iw)':-1:flags=lanczos,split[s0][s1];[s0]palettegen=stats_mode=diff[p];[s1][p]paletteuse=dither=bayer:bayer_scale=3[gifout]");

                args.Append($"-filter_complex \"{string.Join(";", fc)}\" ");
                args.Append($"-map \"[gifout]\" -an -loop 0 \"{opt.OutputPath}\"");

                var (gifOk, gifErr) = await RunFfmpegAsync(ff.ExecutablePath, args.ToString());
                return gifOk ? (true, opt.OutputPath) : (false, $"Ошибка экспорта GIF: {gifErr}");
            }

            string? audioMap = null;
            bool reencodeAudio = false;

            if (voiceInputIndices.Count > 0)
            {
                reencodeAudio = true;
                var mixInputs = new List<string>();

                if (probe.HasAudio && !opt.ReplaceOriginalAudio)
                {
                    fc.Add(string.Format(CultureInfo.InvariantCulture,
                        "[0:a]aformat=sample_rates=48000:channel_layouts=stereo,volume={0:F2}[origa]", Math.Clamp(opt.OriginalAudioVolume, 0, 2)));
                    mixInputs.Add("[origa]");
                }

                for (int i = 0; i < voiceInputIndices.Count; i++)
                {
                    var (inIdx, take) = voiceInputIndices[i];
                    double relStart = take.StartSec - trimStart;
                    double totalVol = Math.Clamp(take.Volume * opt.VoiceoverVolume, 0, 3);
                    string label = $"[dub{i}]";

                    if (relStart >= 0)
                    {
                        int delayMs = (int)Math.Round(relStart * 1000.0);
                        fc.Add(string.Format(CultureInfo.InvariantCulture,
                            "[{0}:a]aformat=sample_rates=48000:channel_layouts=stereo,volume={1:F2},adelay={2}|{2}{3}",
                            inIdx, totalVol, delayMs, label));
                    }
                    else
                    {
                        double skip = Math.Abs(relStart);
                        fc.Add(string.Format(CultureInfo.InvariantCulture,
                            "[{0}:a]atrim=start={1:F3},asetpts=PTS-STARTPTS,aformat=sample_rates=48000:channel_layouts=stereo,volume={2:F2}{3}",
                            inIdx, skip, totalVol, label));
                    }

                    mixInputs.Add(label);
                }

                if (mixInputs.Count == 1)
                {
                    fc.Add(string.Format(CultureInfo.InvariantCulture,
                        "{0}apad=whole_dur={1:F3},atrim=0:{1:F3}[aout]", mixInputs[0], outDuration));
                }
                else
                {
                    string joined = string.Concat(mixInputs);
                    fc.Add(string.Format(CultureInfo.InvariantCulture,
                        "{0}amix=inputs={1}:duration=longest:dropout_transition=0:normalize=0,atrim=0:{2:F3}[aout]",
                        joined, mixInputs.Count, outDuration));
                }

                audioMap = "[aout]";
            }
            else if (probe.HasAudio)
            {
                if (opt.ReplaceOriginalAudio)
                {
                    audioMap = null; // Mute original
                }
                else if (Math.Abs(opt.OriginalAudioVolume - 1.0) > 0.05)
                {
                    reencodeAudio = true;
                    fc.Add(string.Format(CultureInfo.InvariantCulture,
                        "[0:a]volume={0:F2}[aout]", Math.Clamp(opt.OriginalAudioVolume, 0, 2)));
                    audioMap = "[aout]";
                }
                else
                {
                    audioMap = "0:a";
                }
            }

            if (fc.Count > 0)
            {
                args.Append($"-filter_complex \"{string.Join(";", fc)}\" ");
            }

            args.Append($"-map \"{videoMap}\" ");
            if (audioMap != null)
                args.Append($"-map \"{audioMap}\" ");
            else
                args.Append("-an ");

            // Video encoder (fastest hardware encoder first)
            args.Append(BuildVideoEncoderArgs(ff.BestH264Encoder!));

            // Audio encoder
            if (audioMap != null)
            {
                args.Append(reencodeAudio ? "-c:a aac -b:a 160k -ar 48000 " : "-c:a copy ");
            }

            args.Append($"-movflags +faststart \"{opt.OutputPath}\"");

            var (ok, err) = await RunFfmpegAsync(ff.ExecutablePath, args.ToString());
            if (!ok && ff.BestH264Encoder == "h264_nvenc")
            {
                // Fallback to libx264 if NVENC session limit or unsupported dimensions occurred
                string fallbackArgs = args.ToString()
                    .Replace(BuildVideoEncoderArgs("h264_nvenc"), BuildVideoEncoderArgs("libx264"));
                (ok, err) = await RunFfmpegAsync(ff.ExecutablePath, fallbackArgs);
            }

            return ok
                ? (true, opt.OutputPath)
                : (false, $"Ошибка FFmpeg: {err}");
        }
        catch (Exception ex)
        {
            return (false, $"Ошибка экспорта: {ex.Message}");
        }
        finally
        {
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }

    private static string BuildVideoEncoderArgs(string encoder) => encoder switch
    {
        "h264_nvenc" => "-c:v h264_nvenc -preset p4 -rc vbr -cq 21 -pix_fmt yuv420p ",
        "h264_qsv" => "-c:v h264_qsv -preset veryfast -global_quality 22 -pix_fmt yuv420p ",
        "h264_amf" => "-c:v h264_amf -quality speed -pix_fmt yuv420p ",
        "h264_mf" => "-c:v h264_mf -b:v 8M -pix_fmt yuv420p ",
        _ => "-c:v libx264 -preset ultrafast -crf 20 -pix_fmt yuv420p "
    };

    private static async Task<(bool Ok, string Error)> RunFfmpegAsync(string exe, string arguments)
    {
        using var proc = new Process();
        proc.StartInfo = new ProcessStartInfo
        {
            FileName = exe,
            Arguments = arguments,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        var errSb = new StringBuilder();
        proc.ErrorDataReceived += (_, e) =>
        {
            if (e.Data != null) errSb.AppendLine(e.Data);
        };

        proc.Start();
        proc.BeginErrorReadLine();
        await proc.WaitForExitAsync();

        if (proc.ExitCode == 0)
            return (true, "");

        var lines = errSb.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        string tail = string.Join(" | ", lines.TakeLast(4).Select(l => l.Trim()));
        return (false, tail);
    }

    private static void RenderAnnotationsToPng(List<EditorAnnotation> annotations, int width, int height, string outputPath)
    {
        var dv = new DrawingVisual();
        double scaleRef = Math.Max(width, height) / 1280.0;

        using (var dc = dv.RenderOpen())
        {
            foreach (var ann in annotations)
            {
                Color color = Colors.Red;
                try { color = (Color)ColorConverter.ConvertFromString(ann.ColorHex); } catch { }

                var brush = new SolidColorBrush(color);
                double thick = Math.Max(2.0, ann.Thickness * scaleRef);
                var shadowPen = new Pen(new SolidColorBrush(Color.FromArgb(160, 0, 0, 0)), thick + 2.5)
                {
                    LineJoin = PenLineJoin.Round,
                    StartLineCap = PenLineCap.Round,
                    EndLineCap = PenLineCap.Round
                };
                var pen = new Pen(brush, thick)
                {
                    LineJoin = PenLineJoin.Round,
                    StartLineCap = PenLineCap.Round,
                    EndLineCap = PenLineCap.Round
                };

                var pts = ann.Points.Select(p => new Point(p.X * width, p.Y * height)).ToList();

                switch (ann.Tool)
                {
                    case AnnotationTool.Pen when pts.Count >= 2:
                        var geo = new StreamGeometry();
                        using (var ctx = geo.Open())
                        {
                            ctx.BeginFigure(pts[0], false, false);
                            ctx.PolyLineTo(pts.Skip(1).ToList(), true, true);
                        }
                        geo.Freeze();
                        dc.DrawGeometry(null, shadowPen, geo);
                        dc.DrawGeometry(null, pen, geo);
                        break;

                    case AnnotationTool.Rectangle when pts.Count >= 2:
                        var rect = new Rect(pts[0], pts[^1]);
                        dc.DrawRoundedRectangle(null, shadowPen, rect, 6, 6);
                        dc.DrawRoundedRectangle(null, pen, rect, 6, 6);
                        break;

                    case AnnotationTool.Ellipse when pts.Count >= 2:
                        var er = new Rect(pts[0], pts[^1]);
                        var center = new Point(er.X + er.Width / 2, er.Y + er.Height / 2);
                        dc.DrawEllipse(null, shadowPen, center, er.Width / 2, er.Height / 2);
                        dc.DrawEllipse(null, pen, center, er.Width / 2, er.Height / 2);
                        break;

                    case AnnotationTool.Arrow when pts.Count >= 2:
                        var arrowGeo = LiveAnnotationOverlay.BuildArrowGeometry(pts[0], pts[^1], thick);
                        dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(150, 0, 0, 0)), shadowPen, arrowGeo);
                        dc.DrawGeometry(brush, pen, arrowGeo);
                        break;

                    case AnnotationTool.Text when pts.Count >= 1 && !string.IsNullOrWhiteSpace(ann.Text):
                        double fontSize = Math.Max(18, ann.FontSize * scaleRef);
                        var typeface = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
                        var ft = new FormattedText(ann.Text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, typeface, fontSize, brush, 1.0);
                        var bgRect = new Rect(pts[0].X - 8, pts[0].Y - 4, ft.Width + 16, ft.Height + 8);
                        dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(200, 14, 16, 22)), null, bgRect, 6, 6);
                        dc.DrawText(ft, pts[0]);
                        break;
                }
            }
        }

        var rtb = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = File.Create(outputPath);
        encoder.Save(fs);
    }
}
