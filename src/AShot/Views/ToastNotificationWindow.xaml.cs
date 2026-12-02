using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using AShot.Native;

namespace AShot.Views;

public partial class ToastNotificationWindow : Window
{
    private static ToastNotificationWindow? _activeToast;
    private readonly DispatcherTimer _closeTimer;

    public ToastNotificationWindow(string title, string? subtitle, string accentHex, int durationMs)
    {
        InitializeComponent();
        TitleText.Text = title;
        if (string.IsNullOrWhiteSpace(subtitle))
        {
            SubtitleText.Visibility = Visibility.Collapsed;
        }
        else
        {
            SubtitleText.Text = subtitle;
        }

        try
        {
            AccentDot.Fill = (SolidColorBrush)new BrushConverter().ConvertFromString(accentHex)!;
        }
        catch { }

        SourceInitialized += (_, _) =>
        {
            Win32.MakeNoActivateToolWindow(this);
            Win32.ExcludeFromCapture(this, true);
        };

        Loaded += (_, _) =>
        {
            var wa = SystemParameters.WorkArea;
            Left = wa.Right - ActualWidth - 16;
            Top = wa.Bottom - ActualHeight - 16;
        };

        _closeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(durationMs) };
        _closeTimer.Tick += (_, _) =>
        {
            _closeTimer.Stop();
            try { Close(); } catch { }
        };
        _closeTimer.Start();
    }

    public static void ShowToast(string title, string? subtitle = null, string accentHex = "#FF4B5C", int durationMs = 2400)
    {
        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            try
            {
                _activeToast?.Close();
            }
            catch { }

            _activeToast = new ToastNotificationWindow(title, subtitle, accentHex, durationMs);
            _activeToast.Show();
        });
    }
}
