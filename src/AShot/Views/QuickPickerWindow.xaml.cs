using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AShot.Models;
using AShot.Native;
using AShot.Services;
using CaptureMode = AShot.Models.CaptureMode;

namespace AShot.Views;

public partial class QuickPickerWindow : Window
{
    private readonly CaptureConfig _config;
    private readonly Action<CaptureConfig> _onStartRequested;
    private List<MonitorOption> _monitors = new();
    private List<WindowOption> _windows = new();
    private List<AudioDeviceOption> _mics = new();
    private List<AudioDeviceOption> _outputs = new();

    public QuickPickerWindow(CaptureConfig initialConfig, Action<CaptureConfig> onStartRequested)
    {
        InitializeComponent();
        _config = initialConfig.Clone();
        _onStartRequested = onStartRequested;

        SourceInitialized += (_, _) => Win32.ExcludeFromCapture(this, true);
        Loaded += (_, _) => PopulateOptions();
        PreviewKeyDown += OnWindowKeyDown;
    }

    private void PopulateOptions()
    {
        _monitors = RecordingService.GetMonitors();
        MonitorCombo.ItemsSource = _monitors;
        var selMon = _monitors.FirstOrDefault(m => m.DeviceName == _config.MonitorDeviceName) ?? _monitors.FirstOrDefault();
        MonitorCombo.SelectedItem = selMon;

        RefreshWindows();

        _mics = RecordingService.GetMicrophones();
        MicCombo.ItemsSource = _mics;
        MicCombo.SelectedItem = _mics.FirstOrDefault(m => m.DeviceName == _config.MicrophoneDeviceName) ?? _mics.FirstOrDefault();

        _outputs = RecordingService.GetSystemAudioDevices();
        SysAudioCombo.ItemsSource = _outputs;
        SysAudioCombo.SelectedItem = _outputs.FirstOrDefault(o => o.DeviceName == _config.SystemAudioDeviceName) ?? _outputs.FirstOrDefault();

        MicCheck.IsChecked = _config.RecordMicrophone;
        SysAudioCheck.IsChecked = _config.RecordSystemAudio;
        ClicksCheck.IsChecked = _config.HighlightClicks;
        KeyOverlayCheck.IsChecked = _config.ShowKeystrokesOnScreen;
        KeyLogCheck.IsChecked = _config.LogKeystrokesToFile;
        WindowIsolatedCheck.IsChecked = _config.Mode == CaptureMode.WindowIsolated;
        FpsCombo.SelectedIndex = _config.Fps >= 60 ? 1 : 0;

        UpdateRegionLabel();

        if (_config.Mode == CaptureMode.WindowArea || _config.Mode == CaptureMode.WindowIsolated)
            SetModeUi("Window");
        else if (_config.Mode == CaptureMode.Region)
            SetModeUi("Region");
        else
            SetModeUi("Monitor");
    }

    private void RefreshWindows()
    {
        _windows = RecordingService.GetWindows();
        WindowsList.ItemsSource = _windows;
        var match = _windows.FirstOrDefault(w => w.Handle == _config.WindowHandle)
                    ?? _windows.FirstOrDefault(w => !string.IsNullOrWhiteSpace(_config.WindowTitle) &&
                                                    w.Title.Equals(_config.WindowTitle, StringComparison.OrdinalIgnoreCase))
                    ?? _windows.FirstOrDefault();
        WindowsList.SelectedItem = match;
    }

    private void SetModeUi(string mode)
    {
        ModeMonitorBtn.IsChecked = mode == "Monitor";
        ModeWindowBtn.IsChecked = mode == "Window";
        ModeRegionBtn.IsChecked = mode == "Region";

        MonitorPanel.Visibility = mode == "Monitor" ? Visibility.Visible : Visibility.Collapsed;
        WindowPanel.Visibility = mode == "Window" ? Visibility.Visible : Visibility.Collapsed;
        RegionPanel.Visibility = mode == "Region" ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateRegionLabel()
    {
        if (_config.RegionWidth >= 32 && _config.RegionHeight >= 32)
            RegionSummaryText.Text = $"Область: {_config.RegionWidth} × {_config.RegionHeight} px  ({_config.RegionX}, {_config.RegionY})";
        else
            RegionSummaryText.Text = "Область не выбрана";
    }

    private void ModeBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender == ModeMonitorBtn) SetModeUi("Monitor");
        else if (sender == ModeWindowBtn) SetModeUi("Window");
        else if (sender == ModeRegionBtn) SetModeUi("Region");
    }

    private void RefreshWindows_Click(object sender, RoutedEventArgs e) => RefreshWindows();

    private void SelectRegion_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        var selector = new RegionSelectorWindow();
        selector.Closed += (_, _) =>
        {
            if (selector.HasSelection)
            {
                _config.RegionX = selector.SelectedX;
                _config.RegionY = selector.SelectedY;
                _config.RegionWidth = selector.SelectedWidth;
                _config.RegionHeight = selector.SelectedHeight;
                UpdateRegionLabel();
            }
            if (IsLoaded)
            {
                Show();
                Activate();
            }
        };
        selector.Show();
        selector.Activate();
    }

    private void StartBtn_Click(object sender, RoutedEventArgs e) => ConfirmAndStart();

    private void ConfirmAndStart()
    {
        if (ModeWindowBtn.IsChecked == true)
        {
            if (WindowsList.SelectedItem is not WindowOption w)
            {
                ToastNotificationWindow.ShowToast("Выберите окно", "Список окон пуст или окно не выделено", "#F59E0B");
                return;
            }
            _config.Mode = WindowIsolatedCheck.IsChecked == true ? CaptureMode.WindowIsolated : CaptureMode.WindowArea;
            _config.WindowHandle = w.Handle;
            _config.WindowTitle = w.Title;
            _config.WindowProcessName = w.ProcessName;
        }
        else if (ModeRegionBtn.IsChecked == true)
        {
            if (_config.RegionWidth < 32 || _config.RegionHeight < 32)
            {
                SelectRegion_Click(this, new RoutedEventArgs());
                return;
            }
            _config.Mode = CaptureMode.Region;
        }
        else
        {
            _config.Mode = CaptureMode.Monitor;
            if (MonitorCombo.SelectedItem is MonitorOption m)
            {
                _config.MonitorDeviceName = m.DeviceName;
                _config.MonitorFriendlyName = m.FriendlyName;
            }
        }

        _config.RecordMicrophone = MicCheck.IsChecked == true;
        _config.MicrophoneDeviceName = (MicCombo.SelectedItem as AudioDeviceOption)?.DeviceName;
        _config.RecordSystemAudio = SysAudioCheck.IsChecked == true;
        _config.SystemAudioDeviceName = (SysAudioCombo.SelectedItem as AudioDeviceOption)?.DeviceName;
        _config.HighlightClicks = ClicksCheck.IsChecked == true;
        _config.ShowKeystrokesOnScreen = KeyOverlayCheck.IsChecked == true;
        _config.LogKeystrokesToFile = KeyLogCheck.IsChecked == true;
        _config.Fps = FpsCombo.SelectedIndex == 1 ? 60 : 30;

        var finalConfig = _config.Clone();
        Close();
        _onStartRequested(finalConfig);
    }

    private void OnWindowKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
        }
        else if (e.Key == Key.Enter)
        {
            e.Handled = true;
            ConfirmAndStart();
        }
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    private void CancelBtn_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
