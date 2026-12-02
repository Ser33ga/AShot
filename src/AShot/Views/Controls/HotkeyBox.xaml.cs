using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AShot.Models;

namespace AShot.Views.Controls;

public partial class HotkeyBox : UserControl
{
    private bool _isCapturing;
    private HotkeyBinding _binding = new();

    public event Action<HotkeyBinding>? BindingChanged;
    public event Action<bool>? CaptureStateChanged;

    public HotkeyBinding Binding
    {
        get => _binding;
        set
        {
            _binding = value.Clone();
            RefreshLabel();
        }
    }

    public HotkeyBox()
    {
        InitializeComponent();

        MouseLeftButtonDown += (_, e) =>
        {
            StartCapture();
            e.Handled = true;
        };

        LostKeyboardFocus += (_, _) =>
        {
            if (_isCapturing) StopCapture();
        };

        PreviewKeyDown += OnPreviewKeyDown;
    }

    private void StartCapture()
    {
        _isCapturing = true;
        Focus();
        Keyboard.Focus(this);
        BoxBorder.BorderBrush = (Brush)FindResource("AccentRed");
        BoxBorder.Background = new SolidColorBrush(Color.FromArgb(40, 255, 70, 85));
        KeyText.Text = "Нажмите клавиши...";
        KeyText.Foreground = Brushes.White;
        CaptureStateChanged?.Invoke(true);
    }

    private void StopCapture()
    {
        _isCapturing = false;
        BoxBorder.BorderBrush = (Brush)FindResource("BorderSubtle");
        BoxBorder.Background = (Brush)FindResource("BgCard");
        RefreshLabel();
        CaptureStateChanged?.Invoke(false);
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (!_isCapturing) return;
        e.Handled = true;

        Key key = e.Key == Key.System ? e.SystemKey : e.Key;

        if (key == Key.Escape)
        {
            StopCapture();
            return;
        }

        if (key == Key.Back || key == Key.Delete)
        {
            _binding = new HotkeyBinding(0, 0, false);
            StopCapture();
            BindingChanged?.Invoke(_binding.Clone());
            return;
        }

        // Ignore pure modifier presses until actual key is hit
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
            or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
            return;

        var mods = Keyboard.Modifiers;
        _binding = HotkeyBinding.FromWpf(mods, key);
        StopCapture();
        BindingChanged?.Invoke(_binding.Clone());
    }

    private void RefreshLabel()
    {
        KeyText.Text = _binding.ToDisplayString();
        KeyText.Foreground = _binding.Enabled && _binding.VirtualKey != 0
            ? (Brush)FindResource("TextPrimary")
            : (Brush)FindResource("TextSecondary");
    }
}
