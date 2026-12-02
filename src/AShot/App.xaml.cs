using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using AShot.Models;
using AShot.Native;
using AShot.Services;
using AShot.Views;
using ScreenRecorderLib;

namespace AShot;

public partial class App : Application
{
    private Mutex? _singleInstanceMutex;
    private EventWaitHandle? _activateSignal;
    private CancellationTokenSource? _signalCts;
    private SettingsService _settings = null!;
    private ClipLibraryService _library = null!;
    private RecordingService _recording = null!;
    private HotkeyManager _hotkeys = null!;
    private TrayIconService _tray = null!;
    private GlobalInputHook _inputHook = null!;
    private KeystrokeLogService _keyLogger = null!;

    private MainWindow? _mainWindow;
    private QuickPickerWindow? _activePicker;
    private LiveAnnotationOverlay? _liveOverlay;
    private KeystrokeOverlayWindow? _keyOverlay;
    private RecordingHudWindow? _recordingHud;
    private RecentClipsPopup? _recentPopup;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += (_, ex) =>
        {
            LogCrash(ex.Exception);
            ex.Handled = true;
            Notify("Ошибка AShot", ex.Exception.Message, "#EF4444", 3500);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, ex) =>
        {
            if (ex.ExceptionObject is Exception exc) LogCrash(exc);
        };

        _activateSignal = new EventWaitHandle(false, EventResetMode.AutoReset, "AShot_ShowMainWindow_Signal");
        _singleInstanceMutex = new Mutex(false, "AShot_SingleInstance_GlobalMutex");
        bool ownsMutex;
        try
        {
            ownsMutex = _singleInstanceMutex.WaitOne(0, false);
        }
        catch (AbandonedMutexException)
        {
            ownsMutex = true;
        }

        if (!ownsMutex)
        {
            _activateSignal.Set();
            Shutdown();
            return;
        }

        _signalCts = new CancellationTokenSource();
        var token = _signalCts.Token;
        _ = Task.Run(() =>
        {
            while (!token.IsCancellationRequested)
            {
                if (_activateSignal.WaitOne(400))
                {
                    Dispatcher.BeginInvoke(ShowMainWindow);
                }
            }
        }, token);

        _settings = new SettingsService();
        _library = new ClipLibraryService(_settings);
        _recording = new RecordingService(_settings);
        _hotkeys = new HotkeyManager();
        _tray = new TrayIconService();
        _inputHook = new GlobalInputHook();
        _keyLogger = new KeystrokeLogService();

        _inputHook.KeyChanged += OnGlobalKeyChanged;
        _inputHook.MouseButtonChanged += OnGlobalMouseChanged;
        _inputHook.KeyInterceptor = InterceptLiveDrawKey;

        _recording.StatusChanged += OnRecordingStatusChanged;
        _recording.RecordingCompleted += OnRecordingCompleted;
        _recording.RecordingFailed += OnRecordingFailed;

        _hotkeys.Initialize();
        _hotkeys.HotkeyPressed += action => Dispatcher.BeginInvoke(() => TriggerAction(action));
        ReapplyHotkeys(showConflictToast: false);

        _tray.ActionRequested += action => Dispatcher.BeginInvoke(() => TriggerAction(action));
        _tray.MouseOnlyModeToggled += enabled => Dispatcher.BeginInvoke(() => SetMouseOnlyMode(enabled));
        _tray.ExitRequested += () => Dispatcher.BeginInvoke(ExitApplication);
        _tray.SetMouseOnlyChecked(_settings.Current.MouseOnlyUiMode);

        _library.Refresh();

        // Warm up FFmpeg detection in background so editor opens instantaneously
        _ = Task.Run(() => FfmpegLocator.Detect(_settings.Current.CustomFfmpegPath));

        bool startMinimized = e.Args.Any(a => a.Equals("--minimized", StringComparison.OrdinalIgnoreCase))
                              || _settings.Current.StartMinimizedToTray;

        _mainWindow = new MainWindow(this, _settings, _library, _recording, _hotkeys);
        MainWindow = _mainWindow;

        if (!startMinimized)
        {
            ShowMainWindow();
        }
        else
        {
            Notify("AShot запущен в трее", $"Открыть: {_settings.Current.Hotkeys[HotkeyAction.OpenApp].ToDisplayString()}", "#3B82F6");
        }
    }

    public void ReapplyHotkeys(bool showConflictToast)
    {
        _tray?.SetMouseOnlyChecked(_settings.Current.MouseOnlyUiMode);

        if (_settings.Current.MouseOnlyUiMode)
        {
            _hotkeys.UnregisterAll();
            _hotkeys.RegistrationStatus.Clear();
            return;
        }

        var failed = _hotkeys.ApplyBindings(_settings.Current.Hotkeys);
        if (showConflictToast && failed.Count > 0)
        {
            string names = string.Join(", ", failed.Select(HotkeyActionMeta.GetTitle));
            Notify("Конфликт хоткеев", $"Заняты другой программой: {names}", "#F59E0B", 3600);
        }
    }

    public void SetMouseOnlyMode(bool enabled)
    {
        _settings.Current.MouseOnlyUiMode = enabled;
        if (enabled)
            _settings.Current.DisableDrawKeyboardIntercept = true;
        _settings.Save();
        ReapplyHotkeys(showConflictToast: false);
        _mainWindow?.RefreshHotkeysInspectorFromExternal();
        Notify(
            enabled ? "Режим: Только мышкой ВКЛ" : "Хоткеи включены",
            enabled ? "Все клавиши свободны — управление только через HUD и трей" : "Глобальные хоткеи снова активны",
            enabled ? "#3B82F6" : "#22C55E",
            2200);
    }

    public async void TriggerAction(HotkeyAction action)
    {
        switch (action)
        {
            case HotkeyAction.OpenApp:
                ShowMainWindow();
                break;

            case HotkeyAction.RecordWithPicker:
                if (_recording.IsRecording)
                {
                    Notify("Запись уже идёт", "Сначала остановите текущую запись", "#F59E0B");
                    return;
                }
                OpenQuickPickerAndRecord();
                break;

            case HotkeyAction.RecordLastSettings:
                if (_recording.IsRecording)
                {
                    _recording.StopRecording();
                    return;
                }
                StartRecordingWithConfig(_settings.Current.LastCapture.Clone());
                break;

            case HotkeyAction.ToggleLiveDraw:
                ToggleLiveDrawOverlay();
                break;

            case HotkeyAction.StopRecording:
                if (_recording.IsRecording)
                    _recording.StopRecording();
                break;

            case HotkeyAction.EditLastClip:
                var latest = _library.GetLatestClipPath();
                if (string.IsNullOrWhiteSpace(latest))
                {
                    Notify("Нет записей для редактирования", "Сначала запишите клип", "#F59E0B");
                    return;
                }
                OpenEditor(latest);
                break;

            case HotkeyAction.PasteFileToChat:
                await HandlePasteAsync(asFile: true);
                break;

            case HotkeyAction.PastePathToChat:
                await HandlePasteAsync(asFile: false);
                break;

            case HotkeyAction.PasteVideoAndKeysToChat:
                await HandlePasteVideoAndKeysAsync();
                break;

            case HotkeyAction.OpenRecentClips:
                ToggleRecentClipsPopup();
                break;
        }
    }

    private void ShowMainWindow()
    {
        if (_mainWindow == null) return;
        _mainWindow.Show();
        if (_mainWindow.WindowState == WindowState.Minimized)
            _mainWindow.WindowState = WindowState.Normal;
        _mainWindow.Activate();
        _mainWindow.Topmost = true;
        _mainWindow.Topmost = false;
        _mainWindow.Focus();
    }

    private void OpenQuickPickerAndRecord()
    {
        if (_activePicker is { IsVisible: true })
        {
            _activePicker.Activate();
            return;
        }

        _activePicker = new QuickPickerWindow(_settings.Current.LastCapture, config =>
        {
            StartRecordingWithConfig(config);
        });
        _activePicker.Closed += (_, _) => _activePicker = null;
        _activePicker.Show();
        _activePicker.Activate();
    }

    private void StartRecordingWithConfig(CaptureConfig config)
    {
        // Hide main window if it's in the way of desktop capture
        if (_mainWindow is { IsVisible: true } && config.Mode != CaptureMode.WindowIsolated)
            _mainWindow.Hide();

        var (ok, message) = _recording.StartRecording(config);
        if (!ok)
        {
            Notify("Не удалось начать запись", message, "#EF4444", 3500);
            return;
        }

        // Launch live annotation overlay, keystroke overlay/logger & capture-excluded HUD
        CloseLiveOverlays();
        _liveOverlay = new LiveAnnotationOverlay
        {
            CurrentThickness = _settings.Current.LivePenThickness,
            AutoFadeSeconds = _settings.Current.LiveAutoFadeSeconds
        };
        try
        {
            _liveOverlay.CurrentColor = (Color)ColorConverter.ConvertFromString(_settings.Current.LivePenColor);
        }
        catch { }
        _liveOverlay.Show();

        // Start input hook only when needed (keystrokes on screen, key logging, or live-draw shortcuts enabled)
        _keyLogger.BeginSession(config.LogKeystrokesToFile);
        if (config.ShowKeystrokesOnScreen)
        {
            _keyOverlay = new KeystrokeOverlayWindow(_recording.ActiveCaptureBoundsPx);
            _keyOverlay.Show();
        }
        bool needHook = config.LogKeystrokesToFile
                        || config.ShowKeystrokesOnScreen
                        || (!_settings.Current.MouseOnlyUiMode && !_settings.Current.DisableDrawKeyboardIntercept);
        if (needHook)
            _inputHook.Start();

        if (_settings.Current.ShowRecordingHud)
        {
            _recordingHud = new RecordingHudWindow(
                _recording,
                _liveOverlay,
                _settings,
                keyOverlayInitiallyOn: _keyOverlay != null,
                onToggleKeyOverlay: ToggleKeystrokeOverlayLive);
            // Setting Owner keeps RecordingHudWindow permanently ABOVE LiveAnnotationOverlay in Z-order!
            _recordingHud.Owner = _liveOverlay;
            _recordingHud.Show();
        }

        _tray.SetRecordingState(true);
        Notify("● Запись пошла", message, "#FF4655", 1900);
    }

    private bool ToggleKeystrokeOverlayLive()
    {
        if (_keyOverlay != null)
        {
            try { _keyOverlay.Close(); } catch { }
            _keyOverlay = null;
            return false;
        }
        _keyOverlay = new KeystrokeOverlayWindow(_recording.ActiveCaptureBoundsPx);
        _keyOverlay.Show();
        return true;
    }

    private void ToggleLiveDrawOverlay()
    {
        // Standalone screen drawing even when not recording!
        if (!_recording.IsRecording)
        {
            if (_liveOverlay != null)
            {
                CloseLiveOverlays();
                Notify("Рисование закрыто", "Клики снова проходят в приложения", "#3B82F6", 1400);
                return;
            }

            _liveOverlay = new LiveAnnotationOverlay
            {
                CurrentThickness = _settings.Current.LivePenThickness,
                AutoFadeSeconds = _settings.Current.LiveAutoFadeSeconds
            };
            _liveOverlay.SetColorHex(_settings.Current.LivePenColor);
            _liveOverlay.DrawingModeChanged += active =>
            {
                if (!active && !_recording.IsRecording)
                    Dispatcher.BeginInvoke(CloseLiveOverlays);
            };
            _liveOverlay.Show();
            _liveOverlay.SetDrawingMode(true);

            _recordingHud = new RecordingHudWindow(_recording, _liveOverlay, _settings, false, null, standaloneDrawMode: true);
            _recordingHud.Owner = _liveOverlay;
            _recordingHud.Show();

            if (!_settings.Current.MouseOnlyUiMode && !_settings.Current.DisableDrawKeyboardIntercept)
                _inputHook.Start();
            Notify("Режим рисования ВКЛ",
                (_settings.Current.MouseOnlyUiMode || _settings.Current.DisableDrawKeyboardIntercept)
                    ? "Режим только мышкой • Нажмите «Готово» на панели для выхода"
                    : "Рисуйте на экране • Инструменты и цвета переключаются хоткеями или на панели",
                "#FF4655", 2200);
            return;
        }

        if (_liveOverlay == null) return;
        _liveOverlay.ToggleDrawingMode();
        bool mouseOnlyDraw = _settings.Current.MouseOnlyUiMode || _settings.Current.DisableDrawKeyboardIntercept;
        Notify(
            _liveOverlay.IsDrawingMode ? "Режим обводки ВКЛ" : "Режим обводки ВЫКЛ",
            _liveOverlay.IsDrawingMode
                ? (mouseOnlyDraw ? "Управление инструментами мышкой на панели • ПКМ — отмена" : "Хоткеи рисования активны • ПКМ — отмена")
                : "Клики снова проходят в приложение",
            _liveOverlay.IsDrawingMode ? "#FF4655" : "#3B82F6",
            1800);
    }

    private bool InterceptLiveDrawKey(uint vk, bool isDown, bool isFirstPress, bool ctrl, bool alt, bool shift)
    {
        if (_liveOverlay is not { IsDrawingMode: true })
            return false;

        // Game-safe mode: do NOT intercept or swallow any keyboard keys!
        if (_settings.Current.MouseOnlyUiMode || _settings.Current.DisableDrawKeyboardIntercept)
            return false;

        // Never swallow global Ctrl+Alt+* shortcuts (like Stop or ToggleLiveDraw)
        if (ctrl && alt) return false;

        var drawKeys = _settings.Current.DrawHotkeys;
        bool triggerOnce = isDown && isFirstPress;

        foreach (var (action, binding) in drawKeys)
        {
            if (!binding.Matches(vk, ctrl, alt, shift))
                continue;

            switch (action)
            {
                case DrawHotkeyAction.ToolPen:
                    if (triggerOnce) Dispatcher.BeginInvoke(() => _liveOverlay?.SetTool(AnnotationTool.Pen));
                    return true;
                case DrawHotkeyAction.ToolEllipse:
                    if (triggerOnce) Dispatcher.BeginInvoke(() => _liveOverlay?.SetTool(AnnotationTool.Ellipse));
                    return true;
                case DrawHotkeyAction.ToolArrow:
                    if (triggerOnce) Dispatcher.BeginInvoke(() => _liveOverlay?.SetTool(AnnotationTool.Arrow));
                    return true;
                case DrawHotkeyAction.ToolRectangle:
                    if (triggerOnce) Dispatcher.BeginInvoke(() => _liveOverlay?.SetTool(AnnotationTool.Rectangle));
                    return true;
                case DrawHotkeyAction.ColorRed:
                    if (triggerOnce) Dispatcher.BeginInvoke(() => _liveOverlay?.SetColorByIndex(0));
                    return true;
                case DrawHotkeyAction.ColorYellow:
                    if (triggerOnce) Dispatcher.BeginInvoke(() => _liveOverlay?.SetColorByIndex(1));
                    return true;
                case DrawHotkeyAction.ColorGreen:
                    if (triggerOnce) Dispatcher.BeginInvoke(() => _liveOverlay?.SetColorByIndex(2));
                    return true;
                case DrawHotkeyAction.ColorCyan:
                    if (triggerOnce) Dispatcher.BeginInvoke(() => _liveOverlay?.SetColorByIndex(3));
                    return true;
                case DrawHotkeyAction.ColorWhite:
                    if (triggerOnce) Dispatcher.BeginInvoke(() => _liveOverlay?.SetColorByIndex(4));
                    return true;
                case DrawHotkeyAction.CycleColor:
                    if (triggerOnce) Dispatcher.BeginInvoke(() => _liveOverlay?.CycleNextColor());
                    return true;
                case DrawHotkeyAction.BrushThinner:
                    if (isDown) Dispatcher.BeginInvoke(() => _liveOverlay?.AdjustThickness(-1.0));
                    return true;
                case DrawHotkeyAction.BrushThicker:
                    if (isDown) Dispatcher.BeginInvoke(() => _liveOverlay?.AdjustThickness(1.0));
                    return true;
                case DrawHotkeyAction.Undo:
                    if (triggerOnce) Dispatcher.BeginInvoke(() => _liveOverlay?.Undo());
                    return true;
                case DrawHotkeyAction.ClearAll:
                    if (triggerOnce) Dispatcher.BeginInvoke(() => _liveOverlay?.ClearAll());
                    return true;
                case DrawHotkeyAction.ExitDrawMode:
                    if (triggerOnce) Dispatcher.BeginInvoke(() => _liveOverlay?.SetDrawingMode(false));
                    return true;
            }
        }

        return false;
    }

    private void OnGlobalKeyChanged(uint vk, string label, bool isDown, bool ctrl, bool alt, bool shift)
    {
        if (_recording.IsRecording)
        {
            _keyLogger.LogKey(_recording.Elapsed, label, isDown, ctrl, alt, shift);
            _keyOverlay?.OnKeyEvent(label, isDown, ctrl, alt, shift);
        }
    }

    private void OnGlobalMouseChanged(string button, bool isDown, int x, int y)
    {
        if (_recording.IsRecording)
        {
            _keyLogger.LogMouse(_recording.Elapsed, button, isDown, x, y);
            _keyOverlay?.OnMouseEvent(button, isDown);
        }
    }

    private void OnRecordingStatusChanged(RecorderStatus status)
    {
        Dispatcher.BeginInvoke(() =>
        {
            bool active = status is RecorderStatus.Recording or RecorderStatus.Paused;
            _tray.SetRecordingState(active);
            _mainWindow?.UpdateRecordingStateUi(status);
        });
    }

    private void OnRecordingCompleted(string filePath)
    {
        Dispatcher.BeginInvoke(() =>
        {
            CloseLiveOverlays();
            _tray.SetRecordingState(false);

            if (!string.IsNullOrWhiteSpace(filePath) && File.Exists(filePath))
            {
                _keyLogger.SaveForVideo(filePath);
                _library.RegisterNewClip(filePath);
                string name = Path.GetFileName(filePath);

                if (_settings.Current.AutoCopyFileAfterStop)
                {
                    ClipboardPasteService.CopyFileToClipboard(filePath);
                    Notify("Запись сохранена и скопирована!", $"{name} — готов к Ctrl+V", "#22C55E", 2800);
                }
                else
                {
                    Notify("Запись сохранена", name, "#22C55E", 2400);
                }

                if (_settings.Current.AutoOpenEditorAfterStop)
                {
                    OpenEditor(filePath);
                }
            }
        });
    }

    private void OnRecordingFailed(string error)
    {
        Dispatcher.BeginInvoke(() =>
        {
            CloseLiveOverlays();
            _tray.SetRecordingState(false);
            Notify("Ошибка записи", error, "#EF4444", 4000);
        });
    }

    private void CloseLiveOverlays()
    {
        _inputHook.Stop();
        if (_keyOverlay != null)
        {
            try { _keyOverlay.Close(); } catch { }
            _keyOverlay = null;
        }
        if (_recordingHud != null)
        {
            try { _recordingHud.Close(); } catch { }
            _recordingHud = null;
        }
        if (_liveOverlay != null)
        {
            try { _liveOverlay.Close(); } catch { }
            _liveOverlay = null;
        }
    }

    public void OpenEditor(string clipPath)
    {
        if (string.IsNullOrWhiteSpace(clipPath) || !File.Exists(clipPath))
        {
            Notify("Файл не найден", "Запись была перемещена или удалена", "#F59E0B");
            return;
        }

        var editor = new EditorWindow(clipPath, _settings, _library);
        editor.Show();
        editor.Activate();
    }

    private async Task HandlePasteAsync(bool asFile)
    {
        var path = _library.GetLatestClipPath();
        if (string.IsNullOrWhiteSpace(path))
        {
            Notify("Нет записей для вставки", "Сначала сделайте запись", "#F59E0B");
            return;
        }

        bool autoPaste = _settings.Current.AutoSendCtrlVOnPaste;
        bool ok = asFile
            ? await ClipboardPasteService.PasteFileToActiveChatAsync(path, autoPaste)
            : await ClipboardPasteService.PastePathToActiveChatAsync(path, _settings.Current.PastePathTemplate, autoPaste);

        if (ok)
        {
            string title = asFile
                ? (autoPaste ? "Файл вставлен в чат!" : "Файл скопирован в буфер")
                : (autoPaste ? "Путь вставлен в чат!" : "Путь скопирован в буфер");
            Notify(title, Path.GetFileName(path), asFile ? "#22C55E" : "#3B82F6", 1900);
        }
    }

    private async Task HandlePasteVideoAndKeysAsync()
    {
        var path = _library.GetLatestClipPath();
        if (string.IsNullOrWhiteSpace(path))
        {
            Notify("Нет записей для вставки", "Сначала сделайте запись", "#F59E0B");
            return;
        }

        bool autoPaste = _settings.Current.AutoSendCtrlVOnPaste;
        var (ok, includedKeys) = await ClipboardPasteService.PasteVideoAndKeysToActiveChatAsync(
            path,
            _settings.Current.PastePathTemplate,
            _settings.Current.VideoAndKeysPasteMode,
            autoPaste);

        if (ok)
        {
            string title = includedKeys
                ? (autoPaste ? "Видео + лог клавиш вставлены!" : "Видео + лог клавиш в буфере")
                : (autoPaste ? "Видео вставлено (лога клавиш нет)" : "Видео в буфере (лога нет)");
            Notify(title, Path.GetFileName(path), "#22C55E", 2000);
        }
    }

    private void ToggleRecentClipsPopup()
    {
        if (_recentPopup is { IsVisible: true })
        {
            _recentPopup.Close();
            _recentPopup = null;
            return;
        }

        _recentPopup = new RecentClipsPopup(
            _settings,
            _library,
            clipPath => OpenEditor(clipPath),
            ShowMainWindow);
        _recentPopup.Closed += (_, _) => _recentPopup = null;
        _recentPopup.Show();
        _recentPopup.Activate();
    }

    private void Notify(string title, string? subtitle, string accentHex = "#FF4655", int durationMs = 2400)
    {
        if (_settings.Current.ShowToastNotifications)
            ToastNotificationWindow.ShowToast(title, subtitle, accentHex, durationMs);
    }

    private void ExitApplication()
    {
        if (_recording.IsRecording)
            _recording.StopRecording();

        _signalCts?.Cancel();
        CloseLiveOverlays();
        _inputHook.Dispose();
        _hotkeys.Dispose();
        _tray.Dispose();
        _recording.Dispose();
        _mainWindow?.ForceClose();
        try { _singleInstanceMutex?.ReleaseMutex(); } catch { }
        _singleInstanceMutex?.Dispose();
        _activateSignal?.Dispose();
        Shutdown();
    }

    private static void LogCrash(Exception ex)
    {
        try
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AShot");
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "crash.log"), $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}\r\n\r\n");
        }
        catch { }
    }
}
