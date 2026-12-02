using System.Diagnostics;
using System.IO;
using AShot.Models;
using AShot.Services;

namespace AShot.Tests;

public class VideoExportE2ETests
{
    [Fact]
    public async Task ExportAsync_EndToEnd_Mp4WithTrimAndVoiceover_AndGif()
    {
        var ff = FfmpegLocator.Detect();
        if (!ff.IsAvailable || string.IsNullOrWhiteSpace(ff.ExecutablePath))
        {
            // Skip gracefully on bare CI runners that do not install FFmpeg
            return;
        }

        string tempDir = Path.Combine(Path.GetTempPath(), $"AShot_E2E_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            string srcMp4 = Path.Combine(tempDir, "source.mp4");
            string dubWav = Path.Combine(tempDir, "dub.wav");
            string outMp4 = Path.Combine(tempDir, "out_edit.mp4");
            string outGif = Path.Combine(tempDir, "out_edit.gif");

            // 1. Synthesize a 3-second 640x360 test MP4 with audio + 1-second 48kHz voiceover WAV
            Assert.True(RunProcess(ff.ExecutablePath,
                $"-y -hide_banner -f lavfi -i testsrc=duration=3:size=640x360:rate=30 -f lavfi -i sine=frequency=440:duration=3 -c:v libx264 -preset ultrafast -c:a aac -shortest \"{srcMp4}\""));
            Assert.True(RunProcess(ff.ExecutablePath,
                $"-y -hide_banner -f lavfi -i sine=frequency=880:duration=1 -ar 48000 -ac 1 \"{dubWav}\""));

            // 2. Test MP4 export with Trim [0.5 .. 2.5] + mixed voiceover take
            var mp4Opts = new VideoExportOptions
            {
                InputPath = srcMp4,
                OutputPath = outMp4,
                ExportAsGif = false,
                TrimStartSec = 0.5,
                TrimEndSec = 2.5,
                TotalDurationSec = 3.0,
                OriginalAudioVolume = 0.5,
                VoiceoverVolume = 1.2,
                Voiceovers = new List<VoiceoverTake>
                {
                    new() { FilePath = dubWav, StartSec = 1.0, DurationSec = 1.0, Volume = 1.0 }
                }
            };

            var (mp4Ok, mp4Msg) = await VideoExportService.ExportAsync(mp4Opts);
            Assert.True(mp4Ok, mp4Msg);
            Assert.True(File.Exists(outMp4));

            var probed = VideoExportService.ProbeVideo(ff.ExecutablePath, outMp4);
            Assert.Equal(640, probed.Width);
            Assert.Equal(360, probed.Height);
            Assert.True(probed.HasAudio);
            Assert.InRange(probed.DurationSec, 1.7, 2.3);

            // 3. Test GIF export with Trim [0.0 .. 1.5]
            var gifOpts = new VideoExportOptions
            {
                InputPath = srcMp4,
                OutputPath = outGif,
                ExportAsGif = true,
                GifFps = 12,
                GifMaxWidth = 480,
                TrimStartSec = 0.0,
                TrimEndSec = 1.5,
                TotalDurationSec = 3.0
            };

            var (gifOk, gifMsg) = await VideoExportService.ExportAsync(gifOpts);
            Assert.True(gifOk, gifMsg);
            Assert.True(File.Exists(outGif));

            byte[] header = File.ReadAllBytes(outGif);
            Assert.True(header.Length > 5_000, "GIF output unexpectedly tiny");
            Assert.Equal((byte)'G', header[0]);
            Assert.Equal((byte)'I', header[1]);
            Assert.Equal((byte)'F', header[2]);
        }
        finally
        {
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }

    private static bool RunProcess(string exe, string args)
    {
        using var p = new Process();
        p.StartInfo = new ProcessStartInfo
        {
            FileName = exe,
            Arguments = args,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true
        };
        p.Start();
        p.StandardError.ReadToEnd();
        p.WaitForExit(15000);
        return p.ExitCode == 0;
    }
}
