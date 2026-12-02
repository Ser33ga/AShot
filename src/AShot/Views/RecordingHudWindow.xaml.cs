using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using AShot.Models;
using AShot.Native;
using AShot.Services;

namespace AShot.Views;

public partial class RecordingHudWindow : Window
{
    private readonly RecordingService _recording;
    private readonly LiveAnnotationOverlay _overlay;
    private readonly SettingsService _settings;
    private readonly Func<bool>? _onToggleKeyOverlay;
    private readonly DispatcherTimer _tickTimer;
    private readonly bool _standaloneDrawMode;
    private bool _blinkState;
    private bool _keyOverlayOn;

    public RecordingHudWindow(
        RecordingService recording,
        LiveAnnotationOverlay overlay,
        SettingsService settings,
        bool keyOverlayInitiallyOn,
        Func<bool>? onToggleKeyOverlay = null,
        bool standaloneDrawMode = false)
    {
        InitializeComponent();
        _recording = recording;
        _overlay = overlay;
        _settings = settings;
        _keyOverlayOn = keyOverlayInitiallyOn;
        _onToggleKeyOverlay = onToggleKeyOverlay;
        _standaloneDrawMode = standaloneDrawMode;

        SourceInitialized += (_, _) =>
        {
            Win32.MakeNoActivateToolWindow(this);
            Win32.ExcludeFromCapture(this, true);
        };

        Loaded += (_, _) =>
        {
            if (_standaloneDrawMode)
            {
                RecordingBar.Visibility = Visibility.Collapsed;
                DrawToolbar.Margin = new Thickness(0);
                DrawToolbar.BorderThickness = new Thickness(0);
                DrawToolbar.Padding = new Thickness(2);
                DrawToolbar.Visibility = Visibility.Visible;
            }

            ApplyDynamicLabels();
            var wa = SystemParameters.WorkArea;
            Left = wa.Left + (wa.Width - ActualWidth) / 2;
            Top = wa.Top + 14;
            UpdateToolHighlight();
            UpdateColorHighlight();
            UpdateKeysBtnUi();
            Win32.KeepOnTopNoActivate(this);
        };

        _overlay.DrawingModeChanged += OnDrawingModeChanged;
        _overlay.StyleChanged += OnOverlayStyleChanged;

        _tickTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _tickTimer.Tick += (_, _) => UpdateTimerUi();
        if (!_standaloneDrawMode)
            _tickTimer.Start();
    }

    private void ApplyDynamicLabels()
    {
        bool noKeys = _settings.Current.MouseOnlyUiMode || _settings.Current.DisableDrawKeyboardIntercept;
        var dk = _settings.Current.DrawHotkeys;

        string Hint(DrawHotkeyAction a) => (!noKeys && dk.TryGetValue(a, out var b) && b.Enabled && b.VirtualKey != 0)
            ? $" ({b.ToDisplayString()})"
            : "";

        ToolPenBtn.Content = "Кисть";
        ToolEllipseBtn.Content = "Овал";
        ToolArrowBtn.Content = "Стрелка";
        ToolRectBtn.Content = "Рамка";

        ToolPenBtn.ToolTip = $"Кисть{Hint(DrawHotkeyAction.ToolPen)}";
        ToolEllipseBtn.ToolTip = $"Овал / круг{Hint(DrawHotkeyAction.ToolEllipse)}";
        ToolArrowBtn.ToolTip = $"Стрелка{Hint(DrawHotkeyAction.ToolArrow)}";
        ToolRectBtn.ToolTip = $"Рамка{Hint(DrawHotkeyAction.ToolRectangle)}";

        ColorRedBtn.ToolTip = $"Красный{Hint(DrawHotkeyAction.ColorRed)}";
        ColorYellowBtn.ToolTip = $"Жёлтый{Hint(DrawHotkeyAction.ColorYellow)}";
        ColorGreenBtn.ToolTip = $"Зелёный{Hint(DrawHotkeyAction.ColorGreen)}";
        ColorCyanBtn.ToolTip = $"Голубой{Hint(DrawHotkeyAction.ColorCyan)}";
        ColorWhiteBtn.ToolTip = $"Белый{Hint(DrawHotkeyAction.ColorWhite)}";
    }

    private void OnOverlayStyleChanged()
    {
        Dispatcher.BeginInvoke(() =>
        {
            UpdateToolHighlight();
            UpdateColorHighlight();
        });
    }

    private void UpdateTimerUi()
    {
        var el = _recording.Elapsed;
        TimerText.Text = el.TotalHours >= 1 ? el.ToString(@"hh\:mm\:ss") : el.ToString(@"mm\:ss");

        if (_recording.IsPaused)
        {
            RecDot.Fill = new SolidColorBrush(Color.FromRgb(250, 204, 21));
            PauseBtn.Content = "▶";
        }
        else
        {
            _blinkState = !_blinkState;
            RecDot.Fill = new SolidColorBrush(_blinkState
                ? Color.FromRgb(255, 59, 77)
                : Color.FromRgb(180, 30, 45));
            PauseBtn.Content = "⏸";
        }
    }

    private void OnDrawingModeChanged(bool drawing)
    {
        Dispatcher.BeginInvoke(() =>
        {
            DrawToolbar.Visibility = drawing ? Visibility.Visible : Visibility.Collapsed;
            DrawBtn.Background = drawing
                ? new SolidColorBrush(Color.FromArgb(90, 255, 70, 85))
                : Brushes.Transparent;
            DrawBtn.Content = drawing ? "✎ Рисование ВКЛ" : "✎ Обвести";
            UpdateToolHighlight();
            // Always keep HUD clickable ABOVE the fullscreen LiveAnnotationOverlay!
            Win32.KeepOnTopNoActivate(this);
        });
    }

    private void UpdateKeysBtnUi()
    {
        KeysBtn.Background = _keyOverlayOn
            ? new SolidColorBrush(Color.FromArgb(75, 59, 130, 246))
            : Brushes.Transparent;
    }

    private void KeysBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_onToggleKeyOverlay != null)
        {
            _keyOverlayOn = _onToggleKeyOverlay();
            UpdateKeysBtnUi();
        }
    }

    private void UpdateToolHighlight()
    {
        var activeBg = new SolidColorBrush(Color.FromArgb(80, 255, 70, 85));
        ToolPenBtn.Background = _overlay.CurrentTool == AnnotationTool.Pen ? activeBg : Brushes.Transparent;
        ToolEllipseBtn.Background = _overlay.CurrentTool == AnnotationTool.Ellipse ? activeBg : Brushes.Transparent;
        ToolArrowBtn.Background = _overlay.CurrentTool == AnnotationTool.Arrow ? activeBg : Brushes.Transparent;
        ToolRectBtn.Background = _overlay.CurrentTool == AnnotationTool.Rectangle ? activeBg : Brushes.Transparent;
    }

    private void MainPill_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
            DragMove();
    }

    private void DrawBtn_Click(object sender, RoutedEventArgs e) => _overlay.ToggleDrawingMode();
    private void PauseBtn_Click(object sender, RoutedEventArgs e) => _recording.TogglePause();
    private void StopBtn_Click(object sender, RoutedEventArgs e) => _recording.StopRecording();
    private void UndoBtn_Click(object sender, RoutedEventArgs e) => _overlay.Undo();
    private void ClearBtn_Click(object sender, RoutedEventArgs e) => _overlay.ClearAll();

    private void Tool_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string tag && Enum.TryParse<AnnotationTool>(tag, out var tool))
        {
            _overlay.SetTool(tool);
        }
    }

    private void Color_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string hex)
        {
            _overlay.SetColorHex(hex);
        }
    }

    private void UpdateColorHighlight()
    {
        var activeBorder = new SolidColorBrush(Colors.White);
        var idleBorder = new SolidColorBrush(Color.FromArgb(90, 255, 255, 255));
        var cur = _overlay.CurrentColor;
        ThicknessBadge.Text = $"{_overlay.CurrentThickness:0.#}px";

        foreach (var child in ColorSwatchesPanel.Children)
        {
            if (child is Button btn && btn.Tag is string hex)
            {
                bool match = false;
                try
                {
                    var c = (Color)ColorConverter.ConvertFromString(hex);
                    match = c.R == cur.R && c.G == cur.G && c.B == cur.B;
                }
                catch { }

                btn.BorderBrush = match ? activeBorder : idleBorder;
                btn.BorderThickness = match ? new Thickness(2.8) : new Thickness(1);
            }
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _tickTimer.Stop();
        _overlay.DrawingModeChanged -= OnDrawingModeChanged;
        _overlay.StyleChanged -= OnOverlayStyleChanged;
        base.OnClosed(e);
    }
}
