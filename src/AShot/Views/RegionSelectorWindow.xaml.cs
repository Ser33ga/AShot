using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AShot.Native;

namespace AShot.Views;

public partial class RegionSelectorWindow : Window
{
    private Point _startDip;
    private bool _isDragging;

    // Resulting physical desktop pixels
    public int SelectedX { get; private set; }
    public int SelectedY { get; private set; }
    public int SelectedWidth { get; private set; }
    public int SelectedHeight { get; private set; }
    public bool HasSelection { get; private set; }

    public RegionSelectorWindow()
    {
        InitializeComponent();

        Left = SystemParameters.VirtualScreenLeft;
        Top = SystemParameters.VirtualScreenTop;
        Width = SystemParameters.VirtualScreenWidth;
        Height = SystemParameters.VirtualScreenHeight;

        SourceInitialized += (_, _) => Win32.ExcludeFromCapture(this, true);

        MouseLeftButtonDown += OnMouseDown;
        MouseMove += OnMouseMove;
        MouseLeftButtonUp += OnMouseUp;
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                HasSelection = false;
                Close();
            }
        };
    }

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        _startDip = e.GetPosition(OverlayCanvas);
        _isDragging = true;
        HintPill.Visibility = Visibility.Collapsed;
        SelectionBorder.Visibility = Visibility.Visible;
        SizeBadge.Visibility = Visibility.Visible;
        CaptureMouse();
        UpdateSelection(_startDip);
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (!_isDragging) return;
        UpdateSelection(e.GetPosition(OverlayCanvas));
    }

    private void OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isDragging) return;
        _isDragging = false;
        ReleaseMouseCapture();

        var endDip = e.GetPosition(OverlayCanvas);
        var (x, y, w, h) = ToPhysicalRect(_startDip, endDip);

        if (w >= 32 && h >= 32)
        {
            SelectedX = x;
            SelectedY = y;
            SelectedWidth = w & ~1;
            SelectedHeight = h & ~1;
            HasSelection = true;
            Close();
        }
        else
        {
            SelectionBorder.Visibility = Visibility.Collapsed;
            SizeBadge.Visibility = Visibility.Collapsed;
            HintPill.Visibility = Visibility.Visible;
        }
    }

    private void UpdateSelection(Point currentDip)
    {
        double left = Math.Min(_startDip.X, currentDip.X);
        double top = Math.Min(_startDip.Y, currentDip.Y);
        double w = Math.Abs(currentDip.X - _startDip.X);
        double h = Math.Abs(currentDip.Y - _startDip.Y);

        Canvas.SetLeft(SelectionBorder, left);
        Canvas.SetTop(SelectionBorder, top);
        SelectionBorder.Width = Math.Max(1, w);
        SelectionBorder.Height = Math.Max(1, h);

        var (_, _, pw, ph) = ToPhysicalRect(_startDip, currentDip);
        SizeBadgeText.Text = $"{pw} × {ph} px";
        Canvas.SetLeft(SizeBadge, left);
        Canvas.SetTop(SizeBadge, Math.Max(8, top - 30));
    }

    private (int x, int y, int w, int h) ToPhysicalRect(Point p1, Point p2)
    {
        var screenP1 = PointToScreen(p1);
        var screenP2 = PointToScreen(p2);

        int x = (int)Math.Round(Math.Min(screenP1.X, screenP2.X));
        int y = (int)Math.Round(Math.Min(screenP1.Y, screenP2.Y));
        int w = (int)Math.Round(Math.Abs(screenP2.X - screenP1.X));
        int h = (int)Math.Round(Math.Abs(screenP2.Y - screenP1.Y));
        return (x, y, w, h);
    }
}
