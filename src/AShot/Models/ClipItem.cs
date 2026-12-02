using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media.Imaging;

namespace AShot.Models;

public class ClipItem : INotifyPropertyChanged
{
    private BitmapSource? _thumbnail;
    private TimeSpan _duration;

    public string FilePath { get; set; } = "";
    public string FileName { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public long SizeBytes { get; set; }
    public bool IsEdited => FileName.Contains("_edit", StringComparison.OrdinalIgnoreCase);
    public string KeyLogPath => System.IO.Path.ChangeExtension(FilePath, ".keys.txt");
    public bool HasKeyLog => !string.IsNullOrWhiteSpace(FilePath) && System.IO.File.Exists(KeyLogPath);
    public Visibility KeyLogVisibility => HasKeyLog ? Visibility.Visible : Visibility.Collapsed;

    public TimeSpan Duration
    {
        get => _duration;
        set
        {
            if (_duration != value)
            {
                _duration = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(DurationText));
            }
        }
    }

    public BitmapSource? Thumbnail
    {
        get => _thumbnail;
        set
        {
            if (_thumbnail != value)
            {
                _thumbnail = value;
                OnPropertyChanged();
            }
        }
    }

    public string DurationText => Duration.TotalSeconds > 0
        ? (Duration.TotalHours >= 1 ? Duration.ToString(@"hh\:mm\:ss") : Duration.ToString(@"mm\:ss"))
        : "--:--";

    public string SizeText
    {
        get
        {
            if (SizeBytes < 1024) return $"{SizeBytes} Б";
            if (SizeBytes < 1024 * 1024) return $"{SizeBytes / 1024.0:F0} КБ";
            return $"{SizeBytes / (1024.0 * 1024.0):F1} МБ";
        }
    }

    public string DateText
    {
        get
        {
            var now = DateTime.Now;
            if (CreatedAt.Date == now.Date) return $"Сегодня, {CreatedAt:HH:mm}";
            if (CreatedAt.Date == now.Date.AddDays(-1)) return $"Вчера, {CreatedAt:HH:mm}";
            return CreatedAt.ToString("dd.MM.yyyy HH:mm");
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public enum AnnotationTool
{
    Pen,
    Arrow,
    Ellipse,
    Rectangle,
    Text
}

public class EditorAnnotation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public AnnotationTool Tool { get; set; } = AnnotationTool.Pen;
    public string ColorHex { get; set; } = "#FF3B30";
    public double Thickness { get; set; } = 4.5;
    public double StartSec { get; set; }
    public double EndSec { get; set; }

    // Normalized coordinates (0..1) relative to video viewport
    public List<Point> Points { get; set; } = new();
    public string Text { get; set; } = "";
    public double FontSize { get; set; } = 28;

    public string ToolLabel => Tool switch
    {
        AnnotationTool.Pen => "Кисть",
        AnnotationTool.Arrow => "Стрелка",
        AnnotationTool.Ellipse => "Овал",
        AnnotationTool.Rectangle => "Рамка",
        AnnotationTool.Text => $"Текст: {(Text.Length > 14 ? Text[..14] + "…" : Text)}",
        _ => Tool.ToString()
    };

    public string DisplayLabel => $"{ToolLabel}  [{FormatSec(StartSec)} – {FormatSec(EndSec)}]";

    private static string FormatSec(double sec)
    {
        var ts = TimeSpan.FromSeconds(Math.Max(0, sec));
        return ts.ToString(@"mm\:ss\.f");
    }
}

public class VoiceoverTake
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string FilePath { get; set; } = "";
    public double StartSec { get; set; }
    public double DurationSec { get; set; }
    public double Volume { get; set; } = 1.0;

    public string DisplayLabel
    {
        get
        {
            var s = TimeSpan.FromSeconds(Math.Max(0, StartSec)).ToString(@"mm\:ss\.f");
            var e = TimeSpan.FromSeconds(Math.Max(0, StartSec + DurationSec)).ToString(@"mm\:ss\.f");
            return $"Голос [{s} – {e}] ({DurationSec:F1}с)";
        }
    }
}
