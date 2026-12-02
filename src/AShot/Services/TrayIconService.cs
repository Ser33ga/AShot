using System.Drawing;
using System.Drawing.Drawing2D;
using AShot.Models;
using Forms = System.Windows.Forms;

namespace AShot.Services;

public sealed class TrayIconService : IDisposable
{
    private readonly Forms.NotifyIcon _notifyIcon;
    private readonly Icon _idleIcon;
    private readonly Icon _recordingIcon;
    private readonly Forms.ToolStripMenuItem _recMenuItem;
    private readonly Forms.ToolStripMenuItem _stopMenuItem;
    private readonly Forms.ToolStripMenuItem _drawMenuItem;
    private readonly Forms.ToolStripMenuItem _mouseOnlyMenuItem;

    public event Action<HotkeyAction>? ActionRequested;
    public event Action<bool>? MouseOnlyModeToggled;
    public event Action? ExitRequested;

    public TrayIconService()
    {
        _idleIcon = CreateAppIcon(isRecording: false);
        _recordingIcon = CreateAppIcon(isRecording: true);

        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Открыть AShot", null, (_, _) => ActionRequested?.Invoke(HotkeyAction.OpenApp));
        menu.Items.Add("Недавние записи", null, (_, _) => ActionRequested?.Invoke(HotkeyAction.OpenRecentClips));
        menu.Items.Add(new Forms.ToolStripSeparator());

        _recMenuItem = new Forms.ToolStripMenuItem("Запись (выбрать источник)...", null,
            (_, _) => ActionRequested?.Invoke(HotkeyAction.RecordWithPicker));
        menu.Items.Add(_recMenuItem);

        menu.Items.Add("Быстрая запись (последние настройки)", null,
            (_, _) => ActionRequested?.Invoke(HotkeyAction.RecordLastSettings));

        _drawMenuItem = new Forms.ToolStripMenuItem("Обвести / рисовать на экране", null,
            (_, _) => ActionRequested?.Invoke(HotkeyAction.ToggleLiveDraw));
        menu.Items.Add(_drawMenuItem);

        _stopMenuItem = new Forms.ToolStripMenuItem("Остановить запись", null,
            (_, _) => ActionRequested?.Invoke(HotkeyAction.StopRecording))
        { Enabled = false };
        menu.Items.Add(_stopMenuItem);

        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Редактировать последний клип", null,
            (_, _) => ActionRequested?.Invoke(HotkeyAction.EditLastClip));
        menu.Items.Add("Вставить последний файл в чат", null,
            (_, _) => ActionRequested?.Invoke(HotkeyAction.PasteFileToChat));
        menu.Items.Add("Вставить путь в чат", null,
            (_, _) => ActionRequested?.Invoke(HotkeyAction.PastePathToChat));
        menu.Items.Add("Вставить видео + клавиши в чат", null,
            (_, _) => ActionRequested?.Invoke(HotkeyAction.PasteVideoAndKeysToChat));

        menu.Items.Add(new Forms.ToolStripSeparator());
        _mouseOnlyMenuItem = new Forms.ToolStripMenuItem("Режим: Только мышкой (без клавиш)")
        {
            CheckOnClick = true
        };
        _mouseOnlyMenuItem.Click += (_, _) => MouseOnlyModeToggled?.Invoke(_mouseOnlyMenuItem.Checked);
        menu.Items.Add(_mouseOnlyMenuItem);

        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Выход", null, (_, _) => ExitRequested?.Invoke());

        _notifyIcon = new Forms.NotifyIcon
        {
            Icon = _idleIcon,
            Text = "AShot — Быстрая запись экрана",
            Visible = true,
            ContextMenuStrip = menu
        };

        _notifyIcon.DoubleClick += (_, _) => ActionRequested?.Invoke(HotkeyAction.OpenApp);
    }

    public void SetRecordingState(bool isRecording)
    {
        _notifyIcon.Icon = isRecording ? _recordingIcon : _idleIcon;
        _notifyIcon.Text = isRecording ? "AShot — ИДЁТ ЗАПИСЬ..." : "AShot — Быстрая запись экрана";
        _recMenuItem.Enabled = !isRecording;
        _stopMenuItem.Enabled = isRecording;
    }

    public void SetMouseOnlyChecked(bool enabled)
    {
        _mouseOnlyMenuItem.Checked = enabled;
    }

    public static Icon CreateAppIcon(bool isRecording)
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            // Dark rounded badge
            using var bgBrush = new SolidBrush(Color.FromArgb(255, 22, 24, 31));
            using var path = RoundedRect(new Rectangle(1, 1, 30, 30), 8);
            g.FillPath(bgBrush, path);

            using var borderPen = new Pen(isRecording ? Color.FromArgb(255, 255, 59, 79) : Color.FromArgb(255, 72, 78, 98), 2f);
            g.DrawPath(borderPen, path);

            // Inner glowing dot / lens
            var accent = isRecording ? Color.FromArgb(255, 255, 45, 70) : Color.FromArgb(255, 255, 75, 92);
            using var ringBrush = new SolidBrush(Color.FromArgb(70, accent));
            g.FillEllipse(ringBrush, 6, 6, 20, 20);

            using var coreBrush = new SolidBrush(accent);
            g.FillEllipse(coreBrush, 10, 10, 12, 12);

            if (!isRecording)
            {
                using var shine = new SolidBrush(Color.FromArgb(180, 255, 255, 255));
                g.FillEllipse(shine, 12, 12, 4, 4);
            }
        }

        IntPtr hIcon = bmp.GetHicon();
        var icon = (Icon)Icon.FromHandle(hIcon).Clone();
        Native.Win32.DeleteObject(hIcon);
        return icon;
    }

    public static System.Windows.Media.ImageSource CreateWpfAppIcon(bool isRecording = false)
    {
        using var icon = CreateAppIcon(isRecording);
        var src = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(
            icon.Handle,
            System.Windows.Int32Rect.Empty,
            System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
        src.Freeze();
        return src;
    }

    private static GraphicsPath RoundedRect(Rectangle bounds, int radius)
    {
        int d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _idleIcon.Dispose();
        _recordingIcon.Dispose();
    }
}
