using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AShot.Models;
using AShot.Native;
using AShot.Services;
using AShot.Views;
using AShot.Views.Controls;
using Microsoft.Win32;
using ScreenRecorderLib;
using Forms = System.Windows.Forms;

namespace AShot;

public partial class MainWindow : Window
{
    private readonly SettingsService _settings;
    private readonly ClipLibraryService _library;
    private readonly RecordingService _recording;
    private readonly HotkeyManager _hotkeys;
    private readonly App _app;

    private bool _isLoadingUi = true;
    private bool _allowRealClose;

    public MainWindow(
        App app,
        SettingsService settings,
        ClipLibraryService library,
        RecordingService recording,
        HotkeyManager hotkeys)
    {
        InitializeComponent();
        Icon = TrayIconService.CreateWpfAppIcon(false);
        _app = app;
        _settings = settings;
        _library = library;
        _recording = recording;
        _hotkeys = hotkeys;

        SourceInitialized += (_, _) => Win32.EnableDarkTitleBar(this);

        MainClipsList.ItemsSource = _library.Clips;
        _library.ClipsUpdated += () => Dispatcher.BeginInvoke(RefreshClipsUiState);
        _recording.StatusChanged += status => Dispatcher.BeginInvoke(() => UpdateRecordingStateUi(status));

        Loaded += (_, _) =>
        {
            LoadSettingsToUi();
            BuildHotkeysPanel();
            RefreshClipsUiState();
            UpdateRecordingStateUi(_recording.Status);
            UpdateFfmpegStatus();
        };
    }

    public void ForceClose()
    {
        _allowRealClose = true;
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_allowRealClose && _settings.Current.MinimizeToTrayOnClose)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        base.OnClosing(e);
    }

    private void NavTab_Click(object sender, RoutedEventArgs e)
    {
        NavClipsBtn.IsChecked = sender == NavClipsBtn;
        NavHotkeysBtn.IsChecked = sender == NavHotkeysBtn;
        NavSettingsBtn.IsChecked = sender == NavSettingsBtn;

        ClipsTab.Visibility = sender == NavClipsBtn ? Visibility.Visible : Visibility.Collapsed;
        HotkeysTab.Visibility = sender == NavHotkeysBtn ? Visibility.Visible : Visibility.Collapsed;
        SettingsTab.Visibility = sender == NavSettingsBtn ? Visibility.Visible : Visibility.Collapsed;

        if (sender == NavClipsBtn) _library.Refresh();
        if (sender == NavHotkeysBtn) BuildHotkeysPanel();
        if (sender == NavSettingsBtn)
        {
            LoadSettingsToUi();
            UpdateFfmpegStatus();
        }
    }

    public void UpdateRecordingStateUi(RecorderStatus status)
    {
        bool rec = status is RecorderStatus.Recording or RecorderStatus.Paused;
        SidebarStatusText.Text = status switch
        {
            RecorderStatus.Recording => "● Идёт запись...",
            RecorderStatus.Paused => "⏸ Пауза",
            RecorderStatus.Finishing => "Сохранение...",
            _ => "Готов к записи"
        };
        SidebarStatusText.Foreground = rec
            ? (Brush)FindResource("AccentRed")
            : (Brush)FindResource("TextSecondary");

        QuickRecordBtn.Visibility = rec ? Visibility.Collapsed : Visibility.Visible;
        PickRecordBtn.Visibility = rec ? Visibility.Collapsed : Visibility.Visible;
        StopRecordBtn.Visibility = rec ? Visibility.Visible : Visibility.Collapsed;
        LastSourceText.Text = _settings.Current.LastCapture.GetShortSummary();
    }

    private void RefreshClipsUiState()
    {
        int count = _library.Clips.Count;
        ClipsSummaryText.Text = count == 1 ? "1 запись" : $"{count} записей";
        MainEmptyClipsText.Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
        LastSourceText.Text = _settings.Current.LastCapture.GetShortSummary();

        var hk = _settings.Current.Hotkeys;
        if (_settings.Current.MouseOnlyUiMode)
        {
            HotkeyCheatSheetText.Text =
                "🖱 Включён игровой режим «Только UI мышкой» — все глобальные хоткеи и перехват клавиш отключены (управление через окно, трей и HUD).";
        }
        else
        {
            HotkeyCheatSheetText.Text =
                $"Запись (выбор): {hk[HotkeyAction.RecordWithPicker].ToDisplayString()}   •   " +
                $"Быстрая запись: {hk[HotkeyAction.RecordLastSettings].ToDisplayString()}   •   " +
                $"Обвести: {hk[HotkeyAction.ToggleLiveDraw].ToDisplayString()}   •   " +
                $"Стоп: {hk[HotkeyAction.StopRecording].ToDisplayString()}   •   " +
                $"Ред.: {hk[HotkeyAction.EditLastClip].ToDisplayString()}   •   " +
                $"Файл: {hk[HotkeyAction.PasteFileToChat].ToDisplayString()}   •   " +
                $"Путь: {hk[HotkeyAction.PastePathToChat].ToDisplayString()}   •   " +
                $"Видео+клавиши: {hk[HotkeyAction.PasteVideoAndKeysToChat].ToDisplayString()}";
        }
    }

    public void RefreshHotkeysInspectorFromExternal()
    {
        Dispatcher.BeginInvoke(() =>
        {
            RefreshClipsUiState();
            BuildHotkeysPanel();
        });
    }

    // === HOTKEYS INSPECTOR PANEL ===
    private void SyncPresetAndModeUi()
    {
        _isLoadingUi = true;
        var s = _settings.Current;
        MouseOnlyModeCheck.IsChecked = s.MouseOnlyUiMode;
        DisableDrawInterceptCheck.IsChecked = s.DisableDrawKeyboardIntercept;
        DisableDrawInterceptCheck.IsEnabled = !s.MouseOnlyUiMode;

        string active = s.MouseOnlyUiMode ? "MouseOnly" : s.ActiveHotkeyPreset;
        PresetStandardBtn.IsChecked = active == nameof(HotkeyPreset.Standard);
        PresetGamerBtn.IsChecked = active == nameof(HotkeyPreset.GamerFKeys);
        PresetDevBtn.IsChecked = active == nameof(HotkeyPreset.DevCtrlShift);
        PresetMouseOnlyBtn.IsChecked = active == nameof(HotkeyPreset.MouseOnly);
        _isLoadingUi = false;
    }

    private void PresetBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Primitives.ToggleButton tb &&
            tb.Tag is string tag &&
            Enum.TryParse<HotkeyPreset>(tag, out var preset))
        {
            _settings.Current.ApplyPreset(preset);
            _settings.Save();
            _app.ReapplyHotkeys(showConflictToast: preset != HotkeyPreset.MouseOnly);
            RefreshClipsUiState();
            BuildHotkeysPanel();

            string label = preset switch
            {
                HotkeyPreset.GamerFKeys => "Геймерский (F-клавиши)",
                HotkeyPreset.DevCtrlShift => "Dev (Ctrl+Shift)",
                HotkeyPreset.MouseOnly => "Только мышкой (0 клавиш)",
                _ => "Стандарт (Ctrl+Alt)"
            };
            ToastNotificationWindow.ShowToast("Пресет применён", label, "#3B82F6");
        }
    }

    private void HotkeyModeCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_isLoadingUi) return;

        bool mouseOnly = MouseOnlyModeCheck.IsChecked == true;
        _settings.Current.MouseOnlyUiMode = mouseOnly;
        if (mouseOnly)
        {
            _settings.Current.DisableDrawKeyboardIntercept = true;
            _settings.Current.ActiveHotkeyPreset = nameof(HotkeyPreset.MouseOnly);
        }
        else
        {
            _settings.Current.DisableDrawKeyboardIntercept = DisableDrawInterceptCheck.IsChecked == true;
            if (_settings.Current.ActiveHotkeyPreset == nameof(HotkeyPreset.MouseOnly))
                _settings.Current.ActiveHotkeyPreset = "Custom";
        }

        _settings.Save();
        _app.ReapplyHotkeys(showConflictToast: !mouseOnly);
        RefreshClipsUiState();
        BuildHotkeysPanel();
    }

    private void BuildHotkeysPanel()
    {
        SyncPresetAndModeUi();
        HotkeysStackPanel.Children.Clear();

        bool mouseOnly = _settings.Current.MouseOnlyUiMode;
        bool drawKeysOff = mouseOnly || _settings.Current.DisableDrawKeyboardIntercept;

        // SECTION 1 HEADER: GLOBAL HOTKEYS
        HotkeysStackPanel.Children.Add(BuildSectionHeader(
            mouseOnly ? "ГЛОБАЛЬНЫЕ ХОТКЕИ (ОТКЛЮЧЕНЫ — РЕЖИМ ТОЛЬКО МЫШКОЙ)" : "ГЛОБАЛЬНЫЕ ХОТКЕИ",
            "Сбросить глобальные",
            (_, _) =>
            {
                _settings.Current.Hotkeys = AppSettings.CreateDefaultHotkeys();
                _settings.Current.ActiveHotkeyPreset = "Custom";
                _settings.Save();
                _app.ReapplyHotkeys(showConflictToast: !mouseOnly);
                RefreshClipsUiState();
                BuildHotkeysPanel();
                ToastNotificationWindow.ShowToast("Глобальные хоткеи сброшены", "Восстановлены значения по умолчанию", "#3B82F6");
            }));

        foreach (var action in Enum.GetValues<HotkeyAction>())
        {
            var binding = _settings.Current.Hotkeys.TryGetValue(action, out var b) ? b : new HotkeyBinding();
            bool ok = mouseOnly || !_hotkeys.RegistrationStatus.TryGetValue(action, out bool regOk) || regOk;

            var card = BuildHotkeyRowCard(
                HotkeyActionMeta.GetTitle(action),
                HotkeyActionMeta.GetDescription(action),
                binding,
                ok ? null : "⚠ Комбинация занята другой программой — выберите другую",
                dimmed: mouseOnly,
                onCapturingChanged: capturing =>
                {
                    if (capturing) _hotkeys.UnregisterAll();
                    else _app.ReapplyHotkeys(showConflictToast: false);
                },
                onBindingChanged: newBinding =>
                {
                    _settings.Current.Hotkeys[action] = newBinding;
                    _settings.Current.ActiveHotkeyPreset = "Custom";
                    _settings.Save();
                    _app.ReapplyHotkeys(showConflictToast: !mouseOnly);
                    RefreshClipsUiState();
                    BuildHotkeysPanel();
                });

            HotkeysStackPanel.Children.Add(card);
        }

        // SECTION 2 HEADER: DRAWING MODE HOTKEYS
        HotkeysStackPanel.Children.Add(BuildSectionHeader(
            drawKeysOff
                ? "ХОТКЕИ РИСОВАНИЯ (ОТКЛЮЧЕНЫ — ПЕРЕКЛЮЧЕНИЕ ТОЛЬКО МЫШКОЙ)"
                : "ХОТКЕИ РЕЖИМА РИСОВАНИЯ (ЖИВАЯ ОБВОДКА И РЕДАКТОР)",
            "Сбросить рисование",
            (_, _) =>
            {
                _settings.Current.DrawHotkeys = AppSettings.CreateDefaultDrawHotkeys();
                _settings.Save();
                BuildHotkeysPanel();
                ToastNotificationWindow.ShowToast("Хоткеи рисования сброшены", "Восстановлены 1–4, F1–F5, Tab, [ ], Ctrl+Z, C, Esc", "#3B82F6");
            },
            topMargin: 16));

        foreach (var drawAction in Enum.GetValues<DrawHotkeyAction>())
        {
            var binding = _settings.Current.DrawHotkeys.TryGetValue(drawAction, out var b) ? b : new HotkeyBinding();

            var card = BuildHotkeyRowCard(
                HotkeyActionMeta.GetDrawTitle(drawAction),
                HotkeyActionMeta.GetDrawDescription(drawAction),
                binding,
                warningText: null,
                dimmed: drawKeysOff,
                onCapturingChanged: capturing =>
                {
                    if (capturing) _hotkeys.UnregisterAll();
                    else _app.ReapplyHotkeys(showConflictToast: false);
                },
                onBindingChanged: newBinding =>
                {
                    _settings.Current.DrawHotkeys[drawAction] = newBinding;
                    _settings.Current.ActiveHotkeyPreset = "Custom";
                    _settings.Save();
                    BuildHotkeysPanel();
                });

            HotkeysStackPanel.Children.Add(card);
        }
    }

    private Grid BuildSectionHeader(string title, string resetLabel, RoutedEventHandler onReset, double topMargin = 2)
    {
        var g = new Grid { Margin = new Thickness(2, topMargin, 2, 8) };
        g.Children.Add(new TextBlock
        {
            Text = title,
            Foreground = (Brush)FindResource("TextSecondary"),
            FontSize = 11,
            FontWeight = FontWeights.Bold,
            VerticalAlignment = VerticalAlignment.Center
        });
        var btn = new Button
        {
            Content = $"↺ {resetLabel}",
            HorizontalAlignment = HorizontalAlignment.Right,
            Style = (Style)FindResource("GhostButton"),
            Padding = new Thickness(8, 3, 8, 3),
            FontSize = 11.5
        };
        btn.Click += onReset;
        g.Children.Add(btn);
        return g;
    }

    private Border BuildHotkeyRowCard(
        string title,
        string description,
        HotkeyBinding binding,
        string? warningText,
        bool dimmed,
        Action<bool> onCapturingChanged,
        Action<HotkeyBinding> onBindingChanged)
    {
        var card = new Border
        {
            Background = (Brush)FindResource("BgSurface"),
            BorderBrush = (Brush)FindResource("BorderSubtle"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14, 10, 14, 10),
            Margin = new Thickness(0, 0, 0, 7),
            Opacity = dimmed ? 0.52 : 1.0
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) };
        info.Children.Add(new TextBlock
        {
            Text = title,
            Foreground = (Brush)FindResource("TextPrimary"),
            FontSize = 13,
            FontWeight = FontWeights.SemiBold
        });
        info.Children.Add(new TextBlock
        {
            Text = description,
            Foreground = (Brush)FindResource("TextSecondary"),
            FontSize = 11.5,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 2, 0, 0)
        });

        if (!string.IsNullOrWhiteSpace(warningText))
        {
            info.Children.Add(new TextBlock
            {
                Text = warningText,
                Foreground = new SolidColorBrush(Color.FromRgb(245, 158, 11)),
                FontSize = 11,
                Margin = new Thickness(0, 3, 0, 0)
            });
        }

        var hkBox = new HotkeyBox
        {
            Binding = binding,
            VerticalAlignment = VerticalAlignment.Center
        };
        hkBox.CaptureStateChanged += onCapturingChanged;
        hkBox.BindingChanged += onBindingChanged;

        Grid.SetColumn(info, 0);
        Grid.SetColumn(hkBox, 1);
        grid.Children.Add(info);
        grid.Children.Add(hkBox);
        card.Child = grid;
        return card;
    }

    private void ResetHotkeys_Click(object sender, RoutedEventArgs e)
    {
        _settings.Current.ApplyPreset(HotkeyPreset.Standard);
        _settings.Save();
        _app.ReapplyHotkeys(showConflictToast: true);
        RefreshClipsUiState();
        BuildHotkeysPanel();
        ToastNotificationWindow.ShowToast("Все хоткеи сброшены", "Восстановлен стандартный пресет (глобальные + рисование)", "#3B82F6");
    }

    // === SETTINGS ===
    private void LoadSettingsToUi()
    {
        _isLoadingUi = true;
        var s = _settings.Current;

        OutputFolderBox.Text = s.OutputFolder;
        SettingsFpsCombo.SelectedIndex = s.LastCapture.Fps >= 60 ? 1 : 0;

        SettingsBitrateCombo.SelectedIndex = s.LastCapture.BitrateMbps switch
        {
            <= 5 => 0,
            <= 9 => 1,
            <= 15 => 2,
            _ => 3
        };

        SettingsHwEncCheck.IsChecked = s.LastCapture.HardwareEncoding;
        SettingsCursorCheck.IsChecked = s.LastCapture.CaptureCursor;
        SettingsClicksCheck.IsChecked = s.LastCapture.HighlightClicks;
        SettingsKeyOverlayCheck.IsChecked = s.LastCapture.ShowKeystrokesOnScreen;
        SettingsKeyLogCheck.IsChecked = s.LastCapture.LogKeystrokesToFile;
        SettingsMicCheck.IsChecked = s.LastCapture.RecordMicrophone;
        SettingsSysAudioCheck.IsChecked = s.LastCapture.RecordSystemAudio;

        SettingsAutoCtrlVCheck.IsChecked = s.AutoSendCtrlVOnPaste;
        SettingsAutoCopyCheck.IsChecked = s.AutoCopyFileAfterStop;
        SettingsAutoEditorCheck.IsChecked = s.AutoOpenEditorAfterStop;
        PasteTemplateBox.Text = s.PastePathTemplate;
        SettingsVideoKeysModeCombo.SelectedIndex = s.VideoAndKeysPasteMode switch
        {
            VideoAndKeysPasteMode.PathAndInlineLog => 1,
            VideoAndKeysPasteMode.FilesDrop => 2,
            _ => 0
        };

        SettingsPenThicknessSlider.Value = s.LivePenThickness;
        PenThicknessLabel.Text = $"Толщина кисти: {s.LivePenThickness:F1} px";
        SettingsFadeCombo.SelectedIndex = s.LiveAutoFadeSeconds switch
        {
            <= 0.1 => 0,
            <= 3.5 => 1,
            _ => 2
        };

        SettingsStartupCheck.IsChecked = s.StartWithWindows;
        SettingsMinimizeCloseCheck.IsChecked = s.MinimizeToTrayOnClose;
        SettingsShowHudCheck.IsChecked = s.ShowRecordingHud;
        SettingsToastsCheck.IsChecked = s.ShowToastNotifications;
        FfmpegPathBox.Text = s.CustomFfmpegPath ?? "";

        _isLoadingUi = false;
    }

    private void SaveSettingsFromUi()
    {
        if (_isLoadingUi || !IsLoaded || _settings == null) return;
        var s = _settings.Current;

        if (!string.IsNullOrWhiteSpace(OutputFolderBox.Text))
            s.OutputFolder = OutputFolderBox.Text.Trim();

        if (SettingsFpsCombo.SelectedItem is ComboBoxItem fpsItem && int.TryParse(fpsItem.Tag?.ToString(), out int fps))
            s.LastCapture.Fps = fps;

        if (SettingsBitrateCombo.SelectedItem is ComboBoxItem brItem && int.TryParse(brItem.Tag?.ToString(), out int br))
            s.LastCapture.BitrateMbps = br;

        s.LastCapture.HardwareEncoding = SettingsHwEncCheck.IsChecked == true;
        s.LastCapture.CaptureCursor = SettingsCursorCheck.IsChecked == true;
        s.LastCapture.HighlightClicks = SettingsClicksCheck.IsChecked == true;
        s.LastCapture.ShowKeystrokesOnScreen = SettingsKeyOverlayCheck.IsChecked == true;
        s.LastCapture.LogKeystrokesToFile = SettingsKeyLogCheck.IsChecked == true;
        s.LastCapture.RecordMicrophone = SettingsMicCheck.IsChecked == true;
        s.LastCapture.RecordSystemAudio = SettingsSysAudioCheck.IsChecked == true;

        s.AutoSendCtrlVOnPaste = SettingsAutoCtrlVCheck.IsChecked == true;
        s.AutoCopyFileAfterStop = SettingsAutoCopyCheck.IsChecked == true;
        s.AutoOpenEditorAfterStop = SettingsAutoEditorCheck.IsChecked == true;
        s.PastePathTemplate = string.IsNullOrWhiteSpace(PasteTemplateBox.Text) ? "{path}" : PasteTemplateBox.Text;
        if (SettingsVideoKeysModeCombo.SelectedItem is ComboBoxItem vkItem &&
            Enum.TryParse<VideoAndKeysPasteMode>(vkItem.Tag?.ToString(), out var vkMode))
        {
            s.VideoAndKeysPasteMode = vkMode;
        }

        s.LivePenThickness = SettingsPenThicknessSlider.Value;
        if (SettingsFadeCombo.SelectedItem is ComboBoxItem fadeItem &&
            double.TryParse(fadeItem.Tag?.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double fadeSec))
        {
            s.LiveAutoFadeSeconds = fadeSec;
        }

        s.StartWithWindows = SettingsStartupCheck.IsChecked == true;
        s.MinimizeToTrayOnClose = SettingsMinimizeCloseCheck.IsChecked == true;
        s.ShowRecordingHud = SettingsShowHudCheck.IsChecked == true;
        s.ShowToastNotifications = SettingsToastsCheck.IsChecked == true;
        s.CustomFfmpegPath = string.IsNullOrWhiteSpace(FfmpegPathBox.Text) ? null : FfmpegPathBox.Text.Trim();

        _settings.Save();
    }

    private void SettingControl_Changed(object sender, RoutedEventArgs e) => SaveSettingsFromUi();
    private void SettingInput_Changed(object sender, RoutedEventArgs e) => SaveSettingsFromUi();

    private void PenSlider_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (PenThicknessLabel != null)
            PenThicknessLabel.Text = $"Толщина кисти: {SettingsPenThicknessSlider.Value:F1} px";
        SaveSettingsFromUi();
    }

    private void BrowseOutputFolder_Click(object sender, RoutedEventArgs e)
    {
        using var dlg = new Forms.FolderBrowserDialog
        {
            SelectedPath = _settings.Current.OutputFolder,
            Description = "Выберите папку для сохранения записей AShot"
        };
        if (dlg.ShowDialog() == Forms.DialogResult.OK)
        {
            OutputFolderBox.Text = dlg.SelectedPath;
            SaveSettingsFromUi();
            _library.Refresh();
        }
    }

    private void BrowseFfmpeg_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Filter = "FFmpeg (ffmpeg.exe)|ffmpeg.exe|Все исполняемые (*.exe)|*.exe",
            Title = "Выберите ffmpeg.exe"
        };
        if (dlg.ShowDialog() == true)
        {
            FfmpegPathBox.Text = dlg.FileName;
            SaveSettingsFromUi();
            UpdateFfmpegStatus(force: true);
        }
    }

    private void AutoDetectFfmpeg_Click(object sender, RoutedEventArgs e)
    {
        FfmpegPathBox.Text = "";
        SaveSettingsFromUi();
        UpdateFfmpegStatus(force: true);
    }

    private void UpdateFfmpegStatus(bool force = false)
    {
        Task.Run(() =>
        {
            var info = FfmpegLocator.Detect(_settings.Current.CustomFfmpegPath, forceRefresh: force);
            Dispatcher.BeginInvoke(() =>
            {
                if (info.IsAvailable)
                {
                    FfmpegStatusText.Text = $"✓ FFmpeg готов ({info.BestH264Encoder}): {info.ExecutablePath}";
                    FfmpegStatusText.Foreground = (Brush)FindResource("AccentGreen");
                }
                else
                {
                    FfmpegStatusText.Text = "⚠ FFmpeg не найден (запись экрана работает без него, но для экспорта в редакторе нужен ffmpeg.exe)";
                    FfmpegStatusText.Foreground = new SolidColorBrush(Color.FromRgb(245, 158, 11));
                }
            });
        });
    }

    // === BUTTON ACTIONS ===
    private void QuickRecordBtn_Click(object sender, RoutedEventArgs e) => _app.TriggerAction(HotkeyAction.RecordLastSettings);
    private void PickRecordBtn_Click(object sender, RoutedEventArgs e) => _app.TriggerAction(HotkeyAction.RecordWithPicker);
    private void StopRecordBtn_Click(object sender, RoutedEventArgs e) => _app.TriggerAction(HotkeyAction.StopRecording);
    private void EditLastBtn_Click(object sender, RoutedEventArgs e) => _app.TriggerAction(HotkeyAction.EditLastClip);
    private void OpenOutputFolder_Click(object sender, RoutedEventArgs e) => ClipLibraryService.RevealInExplorer(_settings.Current.OutputFolder);
    private void RefreshClips_Click(object sender, RoutedEventArgs e) => _library.Refresh();

    private void ClipEdit_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is ClipItem clip)
            _app.OpenEditor(clip.FilePath);
    }

    private void ClipCopyFile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is ClipItem clip)
        {
            ClipboardPasteService.CopyFileToClipboard(clip.FilePath);
            _settings.Current.LastClipPath = clip.FilePath;
            _settings.Save();
            ToastNotificationWindow.ShowToast("Файл скопирован", clip.FileName, "#22C55E");
        }
    }

    private void ClipCopyPath_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is ClipItem clip)
        {
            ClipboardPasteService.CopyPathTextToClipboard(clip.FilePath, _settings.Current.PastePathTemplate);
            _settings.Current.LastClipPath = clip.FilePath;
            _settings.Save();
            ToastNotificationWindow.ShowToast("Путь скопирован", clip.FileName, "#3B82F6");
        }
    }

    private void ClipOpenLog_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is ClipItem clip && clip.HasKeyLog)
        {
            try { Process.Start(new ProcessStartInfo(clip.KeyLogPath) { UseShellExecute = true }); } catch { }
        }
    }

    private void ClipPlay_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is ClipItem clip)
        {
            try { Process.Start(new ProcessStartInfo(clip.FilePath) { UseShellExecute = true }); } catch { }
        }
    }

    private void ClipReveal_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is ClipItem clip)
            ClipLibraryService.RevealInExplorer(clip.FilePath);
    }

    private void ClipDelete_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is ClipItem clip)
            _library.DeleteClip(clip);
    }
}
