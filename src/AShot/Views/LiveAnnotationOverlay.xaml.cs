using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using AShot.Models;
using AShot.Native;

namespace AShot.Views;

public partial class LiveAnnotationOverlay : Window
{
    private readonly Stack<UIElement> _elements = new();
    private bool _isDrawingMode;
    private bool _isPointerDown;
    private Point _startPoint;

    private Polyline? _activePolyline;
    private Shape? _activeShape;
    private Path? _activeArrow;

    public AnnotationTool CurrentTool { get; set; } = AnnotationTool.Pen;
    public Color CurrentColor { get; set; } = Color.FromRgb(255, 59, 48);
    public double CurrentThickness { get; set; } = 4.5;
    public double AutoFadeSeconds { get; set; } = 0;

    public bool IsDrawingMode => _isDrawingMode;
    public event Action<bool>? DrawingModeChanged;

    public LiveAnnotationOverlay()
    {
        InitializeComponent();

        Left = SystemParameters.VirtualScreenLeft;
        Top = SystemParameters.VirtualScreenTop;
        Width = SystemParameters.VirtualScreenWidth;
        Height = SystemParameters.VirtualScreenHeight;

        SourceInitialized += (_, _) =>
        {
            // Click-through by default, and VISIBLE to screen capture!
            Win32.SetClickThrough(this, true);
        };

        MouseLeftButtonDown += OnMouseDown;
        MouseMove += OnMouseMove;
        MouseLeftButtonUp += OnMouseUp;
        MouseRightButtonDown += (_, e) =>
        {
            if (!_isDrawingMode) return;
            Undo();
            e.Handled = true;
        };
    }

    public void SetDrawingMode(bool enabled)
    {
        _isDrawingMode = enabled;
        Win32.SetClickThrough(this, !enabled);

        if (enabled)
        {
            // Subtle alpha=1 background captures mouse hits across the full screen without darkening
            RootGrid.Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
            Cursor = Cursors.Cross;
            Focusable = true;
            Activate();
            Focus();
        }
        else
        {
            _isPointerDown = false;
            ReleaseMouseCapture();
            RootGrid.Background = Brushes.Transparent;
            Cursor = Cursors.Arrow;
        }

        DrawingModeChanged?.Invoke(enabled);
    }

    public void ToggleDrawingMode() => SetDrawingMode(!_isDrawingMode);

    public void Undo()
    {
        while (_elements.Count > 0)
        {
            var el = _elements.Pop();
            if (DrawCanvas.Children.Contains(el))
            {
                DrawCanvas.Children.Remove(el);
                return;
            }
        }
    }

    public void ClearAll()
    {
        DrawCanvas.Children.Clear();
        _elements.Clear();
    }

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (!_isDrawingMode) return;

        _startPoint = e.GetPosition(DrawCanvas);
        _isPointerDown = true;
        CaptureMouse();

        var brush = new SolidColorBrush(CurrentColor);
        var shadow = new DropShadowEffect
        {
            BlurRadius = 6,
            ShadowDepth = 1,
            Opacity = 0.75,
            Color = Colors.Black
        };

        switch (CurrentTool)
        {
            case AnnotationTool.Pen:
                _activePolyline = new Polyline
                {
                    Stroke = brush,
                    StrokeThickness = CurrentThickness,
                    StrokeLineJoin = PenLineJoin.Round,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                    Effect = shadow
                };
                _activePolyline.Points.Add(_startPoint);
                DrawCanvas.Children.Add(_activePolyline);
                _elements.Push(_activePolyline);
                break;

            case AnnotationTool.Ellipse:
                _activeShape = new Ellipse
                {
                    Stroke = brush,
                    StrokeThickness = CurrentThickness,
                    Fill = Brushes.Transparent,
                    Effect = shadow
                };
                Canvas.SetLeft(_activeShape, _startPoint.X);
                Canvas.SetTop(_activeShape, _startPoint.Y);
                DrawCanvas.Children.Add(_activeShape);
                _elements.Push(_activeShape);
                break;

            case AnnotationTool.Rectangle:
                _activeShape = new Rectangle
                {
                    Stroke = brush,
                    StrokeThickness = CurrentThickness,
                    RadiusX = 4,
                    RadiusY = 4,
                    Fill = Brushes.Transparent,
                    Effect = shadow
                };
                Canvas.SetLeft(_activeShape, _startPoint.X);
                Canvas.SetTop(_activeShape, _startPoint.Y);
                DrawCanvas.Children.Add(_activeShape);
                _elements.Push(_activeShape);
                break;

            case AnnotationTool.Arrow:
                _activeArrow = new Path
                {
                    Stroke = brush,
                    Fill = brush,
                    StrokeThickness = CurrentThickness,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                    Effect = shadow
                };
                DrawCanvas.Children.Add(_activeArrow);
                _elements.Push(_activeArrow);
                break;
        }
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (!_isPointerDown || !_isDrawingMode) return;
        var pos = e.GetPosition(DrawCanvas);

        if (_activePolyline != null)
        {
            _activePolyline.Points.Add(pos);
        }
        else if (_activeShape != null)
        {
            double x = Math.Min(_startPoint.X, pos.X);
            double y = Math.Min(_startPoint.Y, pos.Y);
            double w = Math.Abs(pos.X - _startPoint.X);
            double h = Math.Abs(pos.Y - _startPoint.Y);
            Canvas.SetLeft(_activeShape, x);
            Canvas.SetTop(_activeShape, y);
            _activeShape.Width = Math.Max(2, w);
            _activeShape.Height = Math.Max(2, h);
        }
        else if (_activeArrow != null)
        {
            _activeArrow.Data = BuildArrowGeometry(_startPoint, pos, CurrentThickness);
        }
    }

    private void OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isPointerDown) return;
        _isPointerDown = false;
        ReleaseMouseCapture();

        UIElement? completed = (UIElement?)_activePolyline ?? (UIElement?)_activeShape ?? _activeArrow;
        _activePolyline = null;
        _activeShape = null;
        _activeArrow = null;

        if (completed != null && AutoFadeSeconds > 0.2)
        {
            var fade = new DoubleAnimation(1.0, 0.0, TimeSpan.FromMilliseconds(550))
            {
                BeginTime = TimeSpan.FromSeconds(AutoFadeSeconds)
            };
            fade.Completed += (_, _) => DrawCanvas.Children.Remove(completed);
            completed.BeginAnimation(OpacityProperty, fade);
        }
    }

    public static Geometry BuildArrowGeometry(Point start, Point end, double thickness)
    {
        var group = new GeometryGroup();
        group.Children.Add(new LineGeometry(start, end));

        Vector dir = end - start;
        if (dir.Length > 8)
        {
            dir.Normalize();
            double headLen = Math.Max(14, thickness * 4.0);
            double angle = 28 * Math.PI / 180.0;

            Vector left = Rotate(-dir, angle) * headLen;
            Vector right = Rotate(-dir, -angle) * headLen;

            var fig = new PathFigure { StartPoint = end, IsClosed = true, IsFilled = true };
            fig.Segments.Add(new LineSegment(end + left, true));
            fig.Segments.Add(new LineSegment(end + right, true));
            var head = new PathGeometry();
            head.Figures.Add(fig);
            group.Children.Add(head);
        }

        return group;
    }

    private static Vector Rotate(Vector v, double radians)
    {
        double c = Math.Cos(radians);
        double s = Math.Sin(radians);
        return new Vector(v.X * c - v.Y * s, v.X * s + v.Y * c);
    }
}
