using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using AShot.Models;
using AShot.Native;
using AShot.Services;

namespace AShot.Views;

public partial class EditorWindow : Window
{
    private readonly string _inputPath;
    private readonly SettingsService _settings;
    private readonly ClipLibraryService _library;
    private readonly AudioDubService _dubService = new();
    private readonly DispatcherTimer _playbackTimer;

    private readonly ObservableCollection<EditorAnnotation> _annotations = new();
    private readonly ObservableCollection<VoiceoverTake> _voiceovers = new();

    private bool _isPlaying;
    private bool _isScrubbing;
    private double _totalDurationSec;
    private double _trimStartSec;
    private double _trimEndSec;

    private AnnotationTool? _currentTool = AnnotationTool.Pen;
    private string _currentColorHex = "#FF3B30";
    private bool _isDrawing;
    private EditorAnnotation? _activeDraft;
    private Point _pendingTextNormalized;

    public EditorWindow(string clipPath, SettingsService settings, ClipLibraryService library)
    {
        InitializeComponent();
        Icon = TrayIconService.CreateWpfAppIcon(false);
        _inputPath = clipPath;
        _settings = settings;
        _library = library;

        FileNameText.Text = System.IO.Path.GetFileName(clipPath);
        AnnotationsList.ItemsSource = _annotations;
        VoiceoversList.ItemsSource = _voiceovers;

        SourceInitialized += (_, _) => Win32.EnableDarkTitleBar(this);

        // Populate microphones for voiceover
        var mics = AudioDubService.GetInputDevices();
        DubMicCombo.ItemsSource = mics;
        if (mics.Count > 0) DubMicCombo.SelectedIndex = 0;

        _dubService.LevelChanged += level =>
        {
            Dispatcher.BeginInvoke(() =>
            {
                MicLevelBar.Width = Math.Clamp(level * 290, 0, 290);
            });
        };

        _playbackTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
        _playbackTimer.Tick += PlaybackTimer_Tick;

        Loaded += (_, _) =>
        {
            VideoPlayer.Source = new Uri(_inputPath, UriKind.Absolute);
            VideoPlayer.Play();
            VideoPlayer.Pause();
            VideoPlayer.Position = TimeSpan.Zero;
            _playbackTimer.Start();
            SyncCanvasToVideo();
            UpdateEditorColorHighlight();
        };

        VideoPlayer.SizeChanged += (_, _) => SyncCanvasToVideo();
        SizeChanged += (_, _) => SyncCanvasToVideo();
        PreviewKeyDown += EditorWindow_KeyDown;
    }

    private void SyncCanvasToVideo()
    {
        if (VideoPlayer.ActualWidth > 1 && VideoPlayer.ActualHeight > 1)
        {
            AnnotationCanvas.Width = VideoPlayer.ActualWidth;
            AnnotationCanvas.Height = VideoPlayer.ActualHeight;
            RedrawAnnotationsForTime(VideoPlayer.Position.TotalSeconds);
        }
    }

    private void VideoPlayer_MediaOpened(object sender, RoutedEventArgs e)
    {
        if (VideoPlayer.NaturalDuration.HasTimeSpan)
        {
            _totalDurationSec = VideoPlayer.NaturalDuration.TimeSpan.TotalSeconds;
            _trimStartSec = 0;
            _trimEndSec = _totalDurationSec;
            TimelineSlider.Maximum = Math.Max(0.1, _totalDurationSec);
            UpdateTrimText();
            UpdateTimeLabel();
            SyncCanvasToVideo();
        }
    }

    private void VideoPlayer_MediaEnded(object sender, RoutedEventArgs e)
    {
        if (_dubService.IsRecording)
            StopVoiceoverRecording();

        _isPlaying = false;
        VideoPlayer.Pause();
        PlayPauseBtn.Content = "▶ Играть";
    }

    private void PlaybackTimer_Tick(object? sender, EventArgs e)
    {
        if (_isScrubbing || _totalDurationSec <= 0) return;

        double pos = VideoPlayer.Position.TotalSeconds;
        TimelineSlider.Value = Math.Clamp(pos, 0, _totalDurationSec);
        UpdateTimeLabel();
        RedrawAnnotationsForTime(pos);

        if (_isPlaying && _trimEndSec > 0 && pos >= _trimEndSec)
        {
            if (_dubService.IsRecording)
                StopVoiceoverRecording();
            PausePlayback();
        }
    }

    private void PlayPlayback()
    {
        if (VideoPlayer.Position.TotalSeconds >= _trimEndSec - 0.05)
            VideoPlayer.Position = TimeSpan.FromSeconds(_trimStartSec);

        VideoPlayer.Volume = ReplaceAudioCheck.IsChecked == true ? 0 : Math.Clamp(OrigVolSlider.Value, 0, 1);
        VideoPlayer.Play();
        _isPlaying = true;
        PlayPauseBtn.Content = "⏸ Пауза";
    }

    private void PausePlayback()
    {
        VideoPlayer.Pause();
        _isPlaying = false;
        PlayPauseBtn.Content = "▶ Играть";
    }

    private void PlayPauseBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_isPlaying) PausePlayback();
        else PlayPlayback();
    }

    private void StepBack_Click(object sender, RoutedEventArgs e) => SeekTo(VideoPlayer.Position.TotalSeconds - 1.0);
    private void StepFwd_Click(object sender, RoutedEventArgs e) => SeekTo(VideoPlayer.Position.TotalSeconds + 1.0);

    private void SeekTo(double sec)
    {
        sec = Math.Clamp(sec, 0, Math.Max(0, _totalDurationSec));
        VideoPlayer.Position = TimeSpan.FromSeconds(sec);
        TimelineSlider.Value = sec;
        UpdateTimeLabel();
        RedrawAnnotationsForTime(sec);
    }

    private void TimelineSlider_MouseDown(object sender, MouseButtonEventArgs e) => _isScrubbing = true;

    private void TimelineSlider_MouseUp(object sender, MouseButtonEventArgs e)
    {
        _isScrubbing = false;
        SeekTo(TimelineSlider.Value);
    }

    private void TimelineSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isScrubbing)
        {
            VideoPlayer.Position = TimeSpan.FromSeconds(TimelineSlider.Value);
            UpdateTimeLabel();
            RedrawAnnotationsForTime(TimelineSlider.Value);
        }
    }

    private void UpdateTimeLabel()
    {
        var cur = VideoPlayer.Position;
        var tot = TimeSpan.FromSeconds(Math.Max(0, _totalDurationSec));
        TimeText.Text = $"{cur:mm\\:ss\\.f} / {tot:mm\\:ss\\.f}";
    }

    private void SetTrimStart_Click(object sender, RoutedEventArgs e)
    {
        double cur = VideoPlayer.Position.TotalSeconds;
        if (cur < _trimEndSec - 0.2)
        {
            _trimStartSec = cur;
            UpdateTrimText();
        }
    }

    private void SetTrimEnd_Click(object sender, RoutedEventArgs e)
    {
        double cur = VideoPlayer.Position.TotalSeconds;
        if (cur > _trimStartSec + 0.2)
        {
            _trimEndSec = cur;
            UpdateTrimText();
        }
    }

    private void ResetTrim_Click(object sender, RoutedEventArgs e)
    {
        _trimStartSec = 0;
        _trimEndSec = _totalDurationSec;
        UpdateTrimText();
    }

    private void UpdateTrimText()
    {
        bool trimmed = _trimStartSec > 0.05 || (_totalDurationSec > 0 && _trimEndSec < _totalDurationSec - 0.05);
        TrimRangeText.Text = trimmed
            ? $"Обрезка: {TimeSpan.FromSeconds(_trimStartSec):mm\\:ss\\.f} – {TimeSpan.FromSeconds(_trimEndSec):mm\\:ss\\.f}"
            : "Обрезка: полностью";
    }

    // === DRAWING TOOLS ===
    private void ToolToggle_Click(object sender, RoutedEventArgs e)
    {
        var toggles = new[] { ToolPen, ToolEllipse, ToolArrow, ToolRect, ToolText, ToolNone };
        foreach (var t in toggles) t.IsChecked = (t == sender);

        if (sender is System.Windows.Controls.Primitives.ToggleButton tb && tb.Tag is string tag)
        {
            if (tag == "None")
            {
                _currentTool = null;
                AnnotationCanvas.Cursor = Cursors.Arrow;
            }
            else if (Enum.TryParse<AnnotationTool>(tag, out var parsed))
            {
                _currentTool = parsed;
                AnnotationCanvas.Cursor = parsed == AnnotationTool.Text ? Cursors.IBeam : Cursors.Cross;
            }
        }
    }

    private void DrawColor_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string hex)
        {
            _currentColorHex = hex;
            UpdateEditorColorHighlight();
        }
    }

    private void UpdateEditorColorHighlight()
    {
        var active = new SolidColorBrush(Colors.White);
        var idle = new SolidColorBrush(Color.FromArgb(90, 255, 255, 255));
        foreach (var child in EditorColorSwatches.Children)
        {
            if (child is Button btn && btn.Tag is string hex)
            {
                bool match = string.Equals(hex, _currentColorHex, StringComparison.OrdinalIgnoreCase);
                btn.BorderBrush = match ? active : idle;
                btn.BorderThickness = match ? new Thickness(2.8) : new Thickness(1);
            }
        }
    }

    private (double Start, double End) ComputeAnnotationSpan()
    {
        double dur = Math.Max(0.5, _totalDurationSec);
        double cur = Math.Clamp(VideoPlayer.Position.TotalSeconds, 0, dur);
        string? tag = (AnnDurationCombo.SelectedItem as ComboBoxItem)?.Tag as string;

        if (tag == "-1")
            return (0, dur);

        double span = double.TryParse(tag, out double s) ? s : 3.0;
        return (cur, Math.Min(dur, cur + span));
    }

    private void AnnotationCanvas_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_currentTool == null || AnnotationCanvas.ActualWidth < 2 || AnnotationCanvas.ActualHeight < 2)
            return;

        if (_isPlaying) PausePlayback();

        var pos = e.GetPosition(AnnotationCanvas);
        var norm = new Point(
            Math.Clamp(pos.X / AnnotationCanvas.ActualWidth, 0, 1),
            Math.Clamp(pos.Y / AnnotationCanvas.ActualHeight, 0, 1));

        if (_currentTool == AnnotationTool.Text)
        {
            _pendingTextNormalized = norm;
            InlineTextBoxBorder.Margin = new Thickness(
                Math.Clamp(pos.X, 8, Math.Max(8, AnnotationCanvas.ActualWidth - 270)),
                Math.Clamp(pos.Y, 8, Math.Max(8, AnnotationCanvas.ActualHeight - 50)),
                0, 0);
            InlineTextInput.Text = "";
            InlineTextBoxBorder.Visibility = Visibility.Visible;
            InlineTextInput.Focus();
            return;
        }

        var (s, en) = ComputeAnnotationSpan();
        _activeDraft = new EditorAnnotation
        {
            Tool = _currentTool.Value,
            ColorHex = _currentColorHex,
            Thickness = ThicknessSlider.Value,
            StartSec = s,
            EndSec = en,
            Points = new List<Point> { norm }
        };

        _isDrawing = true;
        AnnotationCanvas.CaptureMouse();
        RedrawAnnotationsForTime(VideoPlayer.Position.TotalSeconds);
    }

    private void AnnotationCanvas_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isDrawing || _activeDraft == null) return;

        var pos = e.GetPosition(AnnotationCanvas);
        var norm = new Point(
            Math.Clamp(pos.X / AnnotationCanvas.ActualWidth, 0, 1),
            Math.Clamp(pos.Y / AnnotationCanvas.ActualHeight, 0, 1));

        if (_activeDraft.Tool == AnnotationTool.Pen)
        {
            _activeDraft.Points.Add(norm);
        }
        else
        {
            if (_activeDraft.Points.Count == 1) _activeDraft.Points.Add(norm);
            else _activeDraft.Points[1] = norm;
        }

        RedrawAnnotationsForTime(VideoPlayer.Position.TotalSeconds);
    }

    private void AnnotationCanvas_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isDrawing || _activeDraft == null) return;
        _isDrawing = false;
        AnnotationCanvas.ReleaseMouseCapture();

        if (_activeDraft.Points.Count >= 2)
        {
            _annotations.Add(_activeDraft);
            UpdateCounts();
        }
        _activeDraft = null;
        RedrawAnnotationsForTime(VideoPlayer.Position.TotalSeconds);
    }

    private void InlineTextInput_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) ConfirmInlineText();
        else if (e.Key == Key.Escape) InlineTextBoxBorder.Visibility = Visibility.Collapsed;
    }

    private void InlineTextConfirm_Click(object sender, RoutedEventArgs e) => ConfirmInlineText();

    private void ConfirmInlineText()
    {
        InlineTextBoxBorder.Visibility = Visibility.Collapsed;
        string txt = InlineTextInput.Text.Trim();
        if (string.IsNullOrEmpty(txt)) return;

        var (s, en) = ComputeAnnotationSpan();
        _annotations.Add(new EditorAnnotation
        {
            Tool = AnnotationTool.Text,
            ColorHex = _currentColorHex,
            StartSec = s,
            EndSec = en,
            Text = txt,
            FontSize = 26,
            Points = new List<Point> { _pendingTextNormalized }
        });
        UpdateCounts();
        RedrawAnnotationsForTime(VideoPlayer.Position.TotalSeconds);
    }

    private void RedrawAnnotationsForTime(double currentSec)
    {
        AnnotationCanvas.Children.Clear();
        double w = AnnotationCanvas.ActualWidth;
        double h = AnnotationCanvas.ActualHeight;
        if (w < 2 || h < 2) return;

        IEnumerable<EditorAnnotation> visible = _annotations.Where(a => currentSec >= a.StartSec - 0.05 && currentSec <= a.EndSec + 0.05);
        if (_activeDraft != null) visible = visible.Append(_activeDraft);

        foreach (var ann in visible)
        {
            Color col = Colors.Red;
            try { col = (Color)ColorConverter.ConvertFromString(ann.ColorHex); } catch { }
            var brush = new SolidColorBrush(col);
            var pts = ann.Points.Select(p => new Point(p.X * w, p.Y * h)).ToList();

            switch (ann.Tool)
            {
                case AnnotationTool.Pen when pts.Count >= 2:
                    var pl = new Polyline
                    {
                        Stroke = brush,
                        StrokeThickness = ann.Thickness,
                        StrokeLineJoin = PenLineJoin.Round,
                        StrokeStartLineCap = PenLineCap.Round,
                        StrokeEndLineCap = PenLineCap.Round
                    };
                    foreach (var pt in pts) pl.Points.Add(pt);
                    AnnotationCanvas.Children.Add(pl);
                    break;

                case AnnotationTool.Rectangle when pts.Count >= 2:
                    var r = new Rect(pts[0], pts[^1]);
                    var rectEl = new Rectangle
                    {
                        Stroke = brush,
                        StrokeThickness = ann.Thickness,
                        RadiusX = 4,
                        RadiusY = 4,
                        Width = Math.Max(2, r.Width),
                        Height = Math.Max(2, r.Height)
                    };
                    Canvas.SetLeft(rectEl, r.X);
                    Canvas.SetTop(rectEl, r.Y);
                    AnnotationCanvas.Children.Add(rectEl);
                    break;

                case AnnotationTool.Ellipse when pts.Count >= 2:
                    var er = new Rect(pts[0], pts[^1]);
                    var ellEl = new Ellipse
                    {
                        Stroke = brush,
                        StrokeThickness = ann.Thickness,
                        Width = Math.Max(2, er.Width),
                        Height = Math.Max(2, er.Height)
                    };
                    Canvas.SetLeft(ellEl, er.X);
                    Canvas.SetTop(ellEl, er.Y);
                    AnnotationCanvas.Children.Add(ellEl);
                    break;

                case AnnotationTool.Arrow when pts.Count >= 2:
                    var path = new System.Windows.Shapes.Path
                    {
                        Stroke = brush,
                        Fill = brush,
                        StrokeThickness = ann.Thickness,
                        Data = LiveAnnotationOverlay.BuildArrowGeometry(pts[0], pts[^1], ann.Thickness)
                    };
                    AnnotationCanvas.Children.Add(path);
                    break;

                case AnnotationTool.Text when pts.Count >= 1:
                    var border = new Border
                    {
                        Background = new SolidColorBrush(Color.FromArgb(200, 14, 16, 22)),
                        CornerRadius = new CornerRadius(5),
                        Padding = new Thickness(7, 3, 7, 3),
                        Child = new TextBlock
                        {
                            Text = ann.Text,
                            Foreground = brush,
                            FontSize = Math.Max(14, ann.FontSize * (Math.Max(w, h) / 1280.0)),
                            FontWeight = FontWeights.Bold
                        }
                    };
                    Canvas.SetLeft(border, pts[0].X);
                    Canvas.SetTop(border, pts[0].Y);
                    AnnotationCanvas.Children.Add(border);
                    break;
            }
        }
    }

    private void AnnotationsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (AnnotationsList.SelectedItem is EditorAnnotation ann)
            SeekTo(ann.StartSec);
    }

    private void DeleteAnnotation_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is EditorAnnotation ann)
        {
            _annotations.Remove(ann);
            UpdateCounts();
            RedrawAnnotationsForTime(VideoPlayer.Position.TotalSeconds);
        }
    }

    private void UndoAnnotation_Click(object sender, RoutedEventArgs e)
    {
        if (_annotations.Count == 0) return;
        _annotations.RemoveAt(_annotations.Count - 1);
        UpdateCounts();
        RedrawAnnotationsForTime(VideoPlayer.Position.TotalSeconds);
    }

    private void ClearAnnotations_Click(object sender, RoutedEventArgs e)
    {
        _annotations.Clear();
        UpdateCounts();
        RedrawAnnotationsForTime(VideoPlayer.Position.TotalSeconds);
    }

    // === VOICEOVER RECORDING ===
    private void RecordDubBtn_Click(object sender, RoutedEventArgs e) => ToggleVoiceoverRecording();

    private void ToggleVoiceoverRecording()
    {
        if (_dubService.IsRecording)
        {
            StopVoiceoverRecording();
            return;
        }

        if (DubMicCombo.SelectedItem is not WaveMicDevice mic)
        {
            ToastNotificationWindow.ShowToast("Микрофон не найден", "Подключите микрофон для записи озвучки", "#F59E0B");
            return;
        }

        double startAt = VideoPlayer.Position.TotalSeconds;
        if (startAt >= _trimEndSec - 0.2)
        {
            startAt = _trimStartSec;
            SeekTo(startAt);
        }

        if (_dubService.StartRecording(mic.DeviceNumber, startAt))
        {
            RecordDubBtn.Content = "■ Остановить запись голоса (R)";
            PlayPlayback();
            StatusBadge.Text = "● Идёт запись озвучки...";
        }
    }

    private void StopVoiceoverRecording()
    {
        var take = _dubService.StopRecording();
        PausePlayback();
        RecordDubBtn.Content = "🎤 Записать голос сверху (R)";
        StatusBadge.Text = "";

        if (take != null)
        {
            _voiceovers.Add(take);
            UpdateCounts();
            ToastNotificationWindow.ShowToast("Озвучка добавлена", take.DisplayLabel, "#22C55E");
        }
    }

    private void PlayVoiceover_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is VoiceoverTake take)
        {
            _dubService.PlayPreview(take.FilePath);
        }
    }

    private void DeleteVoiceover_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is VoiceoverTake take)
        {
            _dubService.StopPreview();
            _voiceovers.Remove(take);
            UpdateCounts();
        }
    }

    private void VolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsLoaded) return;
        if (OrigVolLabel != null && OrigVolSlider != null) OrigVolLabel.Text = $"{Math.Round(OrigVolSlider.Value * 100)}%";
        if (DubVolLabel != null && DubVolSlider != null) DubVolLabel.Text = $"{Math.Round(DubVolSlider.Value * 100)}%";
        if (VideoPlayer != null && ReplaceAudioCheck != null && OrigVolSlider != null)
            VideoPlayer.Volume = ReplaceAudioCheck.IsChecked == true ? 0 : Math.Clamp(OrigVolSlider.Value, 0, 1);
    }

    private void UpdateCounts()
    {
        AnnotationsCountText.Text = $"Пометки ({_annotations.Count})";
        VoiceoversCountText.Text = $"Записанные дорожки ({_voiceovers.Count})";
    }

    // === EXPORT ===
    private async void SaveBtn_Click(object sender, RoutedEventArgs e) => await ExportClipAsync("none");
    private async void SaveCopyFileBtn_Click(object sender, RoutedEventArgs e) => await ExportClipAsync("file");
    private async void SaveCopyPathBtn_Click(object sender, RoutedEventArgs e) => await ExportClipAsync("path");

    private async Task ExportClipAsync(string afterAction)
    {
        if (_dubService.IsRecording)
            StopVoiceoverRecording();

        PausePlayback();

        bool asGif = (ExportFormatCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() == "gif";
        string ext = asGif ? ".gif" : ".mp4";

        string dir = System.IO.Path.GetDirectoryName(_inputPath) ?? _settings.Current.OutputFolder;
        string stem = System.IO.Path.GetFileNameWithoutExtension(_inputPath);
        if (stem.EndsWith("_edit", StringComparison.OrdinalIgnoreCase))
            stem = stem[..^5];

        string outPath = System.IO.Path.Combine(dir, $"{stem}_edit{ext}");
        int counter = 2;
        while (File.Exists(outPath) || string.Equals(outPath, _inputPath, StringComparison.OrdinalIgnoreCase))
        {
            outPath = System.IO.Path.Combine(dir, $"{stem}_edit{counter++}{ext}");
        }

        ExportOverlay.Visibility = Visibility.Visible;
        ExportStatusText.Text = asGif ? "Экспорт GIF (FFmpeg palettegen)..." : "Экспорт видео (GPU / FFmpeg)...";
        SaveBtn.IsEnabled = SaveCopyFileBtn.IsEnabled = SaveCopyPathBtn.IsEnabled = false;

        var opts = new VideoExportOptions
        {
            InputPath = _inputPath,
            OutputPath = outPath,
            ExportAsGif = asGif,
            TrimStartSec = _trimStartSec,
            TrimEndSec = _trimEndSec,
            TotalDurationSec = _totalDurationSec,
            Annotations = _annotations.ToList(),
            Voiceovers = _voiceovers.ToList(),
            ReplaceOriginalAudio = ReplaceAudioCheck.IsChecked == true,
            OriginalAudioVolume = OrigVolSlider.Value,
            VoiceoverVolume = DubVolSlider.Value,
            CustomFfmpegPath = _settings.Current.CustomFfmpegPath
        };

        var (ok, msg) = await VideoExportService.ExportAsync(opts);

        ExportOverlay.Visibility = Visibility.Collapsed;
        SaveBtn.IsEnabled = SaveCopyFileBtn.IsEnabled = SaveCopyPathBtn.IsEnabled = true;

        if (!ok)
        {
            MessageBox.Show(this, msg, "AShot — Ошибка экспорта", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        if (!asGif)
            KeystrokeLogService.CopyTrimmedLogForEdit(_inputPath, outPath, _trimStartSec, _trimEndSec);
        _library.RegisterNewClip(outPath);

        if (afterAction == "file")
        {
            ClipboardPasteService.CopyFileToClipboard(outPath);
            ToastNotificationWindow.ShowToast("Сохранено и скопировано!", System.IO.Path.GetFileName(outPath), "#22C55E");
        }
        else if (afterAction == "path")
        {
            ClipboardPasteService.CopyPathTextToClipboard(outPath, _settings.Current.PastePathTemplate);
            ToastNotificationWindow.ShowToast("Путь скопирован!", System.IO.Path.GetFileName(outPath), "#3B82F6");
        }
        else
        {
            ToastNotificationWindow.ShowToast("Клип сохранён", System.IO.Path.GetFileName(outPath), "#22C55E");
        }
    }

    private static readonly string[] EditorColors = { "#FF3B30", "#FFD60A", "#22C55E", "#38BDF8", "#FFFFFF" };

    private void SelectEditorTool(System.Windows.Controls.Primitives.ToggleButton target)
        => ToolToggle_Click(target, new RoutedEventArgs());

    private void SelectEditorColorIndex(int idx)
    {
        if (idx < 0 || idx >= EditorColors.Length) return;
        _currentColorHex = EditorColors[idx];
        UpdateEditorColorHighlight();
    }

    private void EditorWindow_KeyDown(object sender, KeyEventArgs e)
    {
        if (InlineTextBoxBorder.Visibility == Visibility.Visible) return;

        // Respect game-safe / mouse-only UI mode
        if (_settings.Current.MouseOnlyUiMode || _settings.Current.DisableDrawKeyboardIntercept)
            return;

        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        var mods = Keyboard.Modifiers;
        bool noMods = mods == ModifierKeys.None;

        if (key == Key.Space && noMods)
        {
            if (_isPlaying) PausePlayback();
            else PlayPlayback();
            e.Handled = true;
            return;
        }
        if (key == Key.R && noMods)
        {
            ToggleVoiceoverRecording();
            e.Handled = true;
            return;
        }

        foreach (var (action, binding) in _settings.Current.DrawHotkeys)
        {
            if (!binding.MatchesWpf(key, mods))
                continue;

            switch (action)
            {
                case DrawHotkeyAction.ToolPen:
                    SelectEditorTool(ToolPen);
                    e.Handled = true;
                    return;
                case DrawHotkeyAction.ToolEllipse:
                    SelectEditorTool(ToolEllipse);
                    e.Handled = true;
                    return;
                case DrawHotkeyAction.ToolArrow:
                    SelectEditorTool(ToolArrow);
                    e.Handled = true;
                    return;
                case DrawHotkeyAction.ToolRectangle:
                    SelectEditorTool(ToolRect);
                    e.Handled = true;
                    return;
                case DrawHotkeyAction.ToolText:
                    SelectEditorTool(ToolText);
                    e.Handled = true;
                    return;
                case DrawHotkeyAction.ToolCursor:
                    SelectEditorTool(ToolNone);
                    e.Handled = true;
                    return;
                case DrawHotkeyAction.ColorRed:
                    SelectEditorColorIndex(0);
                    e.Handled = true;
                    return;
                case DrawHotkeyAction.ColorYellow:
                    SelectEditorColorIndex(1);
                    e.Handled = true;
                    return;
                case DrawHotkeyAction.ColorGreen:
                    SelectEditorColorIndex(2);
                    e.Handled = true;
                    return;
                case DrawHotkeyAction.ColorCyan:
                    SelectEditorColorIndex(3);
                    e.Handled = true;
                    return;
                case DrawHotkeyAction.ColorWhite:
                    SelectEditorColorIndex(4);
                    e.Handled = true;
                    return;
                case DrawHotkeyAction.CycleColor:
                    int cur = Array.FindIndex(EditorColors, c => c.Equals(_currentColorHex, StringComparison.OrdinalIgnoreCase));
                    SelectEditorColorIndex((cur + 1) % EditorColors.Length);
                    e.Handled = true;
                    return;
                case DrawHotkeyAction.BrushThinner:
                    ThicknessSlider.Value = Math.Max(ThicknessSlider.Minimum, ThicknessSlider.Value - 1);
                    e.Handled = true;
                    return;
                case DrawHotkeyAction.BrushThicker:
                    ThicknessSlider.Value = Math.Min(ThicknessSlider.Maximum, ThicknessSlider.Value + 1);
                    e.Handled = true;
                    return;
                case DrawHotkeyAction.Undo:
                    if (_annotations.Count > 0)
                    {
                        _annotations.RemoveAt(_annotations.Count - 1);
                        UpdateCounts();
                        RedrawAnnotationsForTime(VideoPlayer.Position.TotalSeconds);
                    }
                    e.Handled = true;
                    return;
                case DrawHotkeyAction.ClearAll:
                    _annotations.Clear();
                    UpdateCounts();
                    RedrawAnnotationsForTime(VideoPlayer.Position.TotalSeconds);
                    e.Handled = true;
                    return;
            }
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _playbackTimer.Stop();
        try { VideoPlayer.Stop(); VideoPlayer.Close(); } catch { }
        _dubService.Dispose();
        base.OnClosed(e);
    }
}
