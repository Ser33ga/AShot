using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AShot.Models;
using AShot.Native;
using AShot.Services;

namespace AShot.Views;

public partial class RecentClipsPopup : Window
{
    private readonly SettingsService _settings;
    private readonly ClipLibraryService _library;
    private readonly Action<string> _onEditRequested;
    private readonly Action _onOpenMainRequested;
    private bool _isClosing;

    public RecentClipsPopup(
        SettingsService settings,
        ClipLibraryService library,
        Action<string> onEditRequested,
        Action onOpenMainRequested)
    {
        InitializeComponent();
        _settings = settings;
        _library = library;
        _onEditRequested = onEditRequested;
        _onOpenMainRequested = onOpenMainRequested;

        SourceInitialized += (_, _) => Win32.ExcludeFromCapture(this, true);

        Loaded += (_, _) =>
        {
            var wa = SystemParameters.WorkArea;
            Left = wa.Right - Width - 16;
            Top = wa.Bottom - Height - 16;
            _library.Refresh();
            ClipsItemsControl.ItemsSource = _library.Clips;
            UpdateEmptyState();
        };

        _library.ClipsUpdated += () => Dispatcher.BeginInvoke(UpdateEmptyState);

        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) SafeClose();
        };

        Deactivated += (_, _) => SafeClose();
    }

    private void SafeClose()
    {
        if (_isClosing) return;
        _isClosing = true;
        try { Close(); } catch { }
    }

    private void UpdateEmptyState()
    {
        EmptyStateText.Visibility = _library.Clips.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    private void CloseBtn_Click(object sender, RoutedEventArgs e) => SafeClose();

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        ClipLibraryService.RevealInExplorer(_settings.Current.OutputFolder);
        SafeClose();
    }

    private void OpenMain_Click(object sender, RoutedEventArgs e)
    {
        SafeClose();
        _onOpenMainRequested();
    }

    private void EditClip_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is ClipItem clip)
        {
            SafeClose();
            _onEditRequested(clip.FilePath);
        }
    }

    private void CopyFile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is ClipItem clip)
        {
            ClipboardPasteService.CopyFileToClipboard(clip.FilePath);
            _settings.Current.LastClipPath = clip.FilePath;
            _settings.Save();
            ToastNotificationWindow.ShowToast("Файл в буфере", clip.FileName, "#22C55E");
            SafeClose();
        }
    }

    private void CopyPath_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is ClipItem clip)
        {
            ClipboardPasteService.CopyPathTextToClipboard(clip.FilePath, _settings.Current.PastePathTemplate);
            _settings.Current.LastClipPath = clip.FilePath;
            _settings.Save();
            ToastNotificationWindow.ShowToast("Путь скопирован", clip.FileName, "#3B82F6");
            SafeClose();
        }
    }

    private void OpenLog_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is ClipItem clip && clip.HasKeyLog)
        {
            try { Process.Start(new ProcessStartInfo(clip.KeyLogPath) { UseShellExecute = true }); } catch { }
        }
    }

    private void PlayClip_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is ClipItem clip)
        {
            try
            {
                Process.Start(new ProcessStartInfo(clip.FilePath) { UseShellExecute = true });
            }
            catch { }
        }
    }

    private void DeleteClip_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is ClipItem clip)
        {
            _library.DeleteClip(clip);
        }
    }
}
