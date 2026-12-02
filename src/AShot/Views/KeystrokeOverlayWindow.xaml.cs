using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using AShot.Native;

namespace AShot.Views;

public partial class KeystrokeOverlayWindow : Window
{
    private readonly Dictionary<string, Border> _heldBadges = new(StringComparer.OrdinalIgnoreCase);
    private Rect? _anchorPhysicalRect;

    public KeystrokeOverlayWindow(Rect? anchorPhysicalRect = null)
    {
        InitializeComponent();
        _anchorPhysicalRect = anchorPhysicalRect;

        // Click-through & non-activating, AND VISIBLE to screen capture so it appears in the video!
        SourceInitialized += (_, _) =>
        {
            Win32.MakeNoActivateToolWindow(this);
            Win32.SetClickThrough(this, true);
        };

        Loaded += (_, _) => RepositionBottomLeft();
        SizeChanged += (_, _) => RepositionBottomLeft();
    }

    private void RepositionBottomLeft()
    {
        if (_anchorPhysicalRect is { Width: > 100, Height: > 100 } phys)
        {
            var src = PresentationSource.FromVisual(this);
            double scaleX = src?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
            double scaleY = src?.CompositionTarget?.TransformToDevice.M22 ?? 1.0;
            if (scaleX <= 0) scaleX = 1.0;
            if (scaleY <= 0) scaleY = 1.0;

            double dipLeft = phys.Left / scaleX;
            double dipBottom = phys.Bottom / scaleY;
            Left = dipLeft + 18;
            Top = Math.Max(0, dipBottom - ActualHeight - 20);
            return;
        }

        var wa = SystemParameters.WorkArea;
        Left = wa.Left + 22;
        Top = wa.Bottom - ActualHeight - 28;
    }

    public void OnKeyEvent(string label, bool isDown, bool ctrl, bool alt, bool shift)
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (isDown)
            {
                AddOrHighlightHeld(label, isMouse: false);

                // Show combo or key tap badge in the history tape
                string display = label;
                if (label is not ("Ctrl" or "Alt" or "Shift"))
                {
                    var parts = new List<string>();
                    if (ctrl) parts.Add("Ctrl");
                    if (alt) parts.Add("Alt");
                    if (shift) parts.Add("Shift");
                    parts.Add(label);
                    display = string.Join(" + ", parts);
                }
                else
                {
                    return; // Don't clutter tape with standalone modifier taps, they show in Held row
                }

                PushRecentBadge(display, isMouse: false);
            }
            else
            {
                RemoveHeld(label);
            }
        });
    }

    public void OnMouseEvent(string button, bool isDown)
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (isDown)
            {
                AddOrHighlightHeld(button, isMouse: true);
                PushRecentBadge(button, isMouse: true);
            }
            else
            {
                RemoveHeld(button);
            }
        });
    }

    private void AddOrHighlightHeld(string label, bool isMouse)
    {
        if (_heldBadges.ContainsKey(label)) return;

        var badge = CreateKeycap(label, isHeld: true, isMouse: isMouse);
        _heldBadges[label] = badge;
        HeldKeysPanel.Children.Add(badge);
    }

    private void RemoveHeld(string label)
    {
        if (_heldBadges.TryGetValue(label, out var badge))
        {
            _heldBadges.Remove(label);
            HeldKeysPanel.Children.Remove(badge);
        }
    }

    private void PushRecentBadge(string text, bool isMouse)
    {
        while (RecentKeysPanel.Children.Count >= 6)
            RecentKeysPanel.Children.RemoveAt(0);

        var badge = CreateKeycap(text, isHeld: false, isMouse: isMouse);
        RecentKeysPanel.Children.Add(badge);

        var fade = new DoubleAnimation(1.0, 0.0, TimeSpan.FromMilliseconds(420))
        {
            BeginTime = TimeSpan.FromMilliseconds(1450)
        };
        fade.Completed += (_, _) => RecentKeysPanel.Children.Remove(badge);
        badge.BeginAnimation(OpacityProperty, fade);
    }

    private static Border CreateKeycap(string text, bool isHeld, bool isMouse)
    {
        Color bg = isHeld
            ? (isMouse ? Color.FromArgb(230, 59, 130, 246) : Color.FromArgb(235, 255, 70, 85))
            : Color.FromArgb(220, 18, 21, 29);

        Color border = isHeld
            ? Color.FromArgb(200, 255, 255, 255)
            : Color.FromArgb(110, 255, 255, 255);

        return new Border
        {
            Background = new SolidColorBrush(bg),
            BorderBrush = new SolidColorBrush(border),
            BorderThickness = new Thickness(1.2),
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(10, 5, 10, 5),
            Margin = new Thickness(0, 0, 6, 0),
            Effect = new DropShadowEffect
            {
                BlurRadius = 10,
                ShadowDepth = 2,
                Opacity = 0.6,
                Color = Colors.Black
            },
            Child = new TextBlock
            {
                Text = text,
                Foreground = Brushes.White,
                FontFamily = new FontFamily("Segoe UI Semibold, Consolas"),
                FontWeight = FontWeights.Bold,
                FontSize = isHeld ? 14 : 12.5
            }
        };
    }
}
