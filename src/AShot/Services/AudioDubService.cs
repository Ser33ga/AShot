using System.Diagnostics;
using System.IO;
using AShot.Models;
using NAudio.Wave;

namespace AShot.Services;

public record WaveMicDevice(int DeviceNumber, string Name)
{
    public override string ToString() => Name;
}

public sealed class AudioDubService : IDisposable
{
    private WaveIn? _waveIn;
    private WaveFileWriter? _writer;
    private WaveOut? _previewOut;
    private AudioFileReader? _previewReader;
    private readonly Stopwatch _sw = new();
    private string? _currentFilePath;
    private double _currentStartSec;
    private readonly List<string> _tempFiles = new();

    public bool IsRecording { get; private set; }
    public event Action<float>? LevelChanged;

    public static List<WaveMicDevice> GetInputDevices()
    {
        var list = new List<WaveMicDevice>();
        for (int i = 0; i < WaveIn.DeviceCount; i++)
        {
            try
            {
                var caps = WaveIn.GetCapabilities(i);
                list.Add(new WaveMicDevice(i, caps.ProductName));
            }
            catch { }
        }
        return list;
    }

    public bool StartRecording(int deviceNumber, double startSecInVideo)
    {
        if (IsRecording) return false;

        try
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "AShot_Dub");
            Directory.CreateDirectory(tempDir);
            _currentFilePath = Path.Combine(tempDir, $"dub_{Guid.NewGuid():N}.wav");
            _tempFiles.Add(_currentFilePath);
            _currentStartSec = Math.Max(0, startSecInVideo);

            var format = new WaveFormat(48000, 16, 1);
            _waveIn = new WaveIn
            {
                DeviceNumber = deviceNumber,
                WaveFormat = format,
                BufferMilliseconds = 40
            };

            _writer = new WaveFileWriter(_currentFilePath, format);

            _waveIn.DataAvailable += (_, e) =>
            {
                if (_writer == null) return;
                _writer.Write(e.Buffer, 0, e.BytesRecorded);

                float peak = 0;
                for (int i = 0; i + 1 < e.BytesRecorded; i += 2)
                {
                    short sample = BitConverter.ToInt16(e.Buffer, i);
                    float abs = Math.Abs(sample / 32768f);
                    if (abs > peak) peak = abs;
                }
                LevelChanged?.Invoke(peak);
            };

            _sw.Restart();
            _waveIn.StartRecording();
            IsRecording = true;
            return true;
        }
        catch
        {
            StopInternal();
            return false;
        }
    }

    public VoiceoverTake? StopRecording()
    {
        if (!IsRecording) return null;

        _sw.Stop();
        double duration = _sw.Elapsed.TotalSeconds;
        string? file = _currentFilePath;
        double start = _currentStartSec;

        StopInternal();
        LevelChanged?.Invoke(0);

        if (string.IsNullOrWhiteSpace(file) || !File.Exists(file) || duration < 0.15)
            return null;

        return new VoiceoverTake
        {
            FilePath = file,
            StartSec = start,
            DurationSec = duration,
            Volume = 1.0
        };
    }

    private void StopInternal()
    {
        IsRecording = false;
        if (_waveIn != null)
        {
            try { _waveIn.StopRecording(); } catch { }
            try { _waveIn.Dispose(); } catch { }
            _waveIn = null;
        }
        if (_writer != null)
        {
            try { _writer.Flush(); _writer.Dispose(); } catch { }
            _writer = null;
        }
    }

    public void PlayPreview(string wavPath)
    {
        StopPreview();
        if (string.IsNullOrWhiteSpace(wavPath) || !File.Exists(wavPath)) return;
        try
        {
            _previewReader = new AudioFileReader(wavPath);
            _previewOut = new WaveOut();
            _previewOut.Init(_previewReader);
            _previewOut.PlaybackStopped += (_, _) => StopPreview();
            _previewOut.Play();
        }
        catch
        {
            StopPreview();
        }
    }

    public void StopPreview()
    {
        if (_previewOut != null)
        {
            try { _previewOut.Stop(); _previewOut.Dispose(); } catch { }
            _previewOut = null;
        }
        if (_previewReader != null)
        {
            try { _previewReader.Dispose(); } catch { }
            _previewReader = null;
        }
    }

    public void Dispose()
    {
        StopPreview();
        StopInternal();
        foreach (var f in _tempFiles)
        {
            try { if (File.Exists(f)) File.Delete(f); } catch { }
        }
        _tempFiles.Clear();
    }
}
