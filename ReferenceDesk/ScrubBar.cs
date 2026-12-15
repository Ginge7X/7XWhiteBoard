using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
namespace ReferenceDesk;
// Own the pointer gesture instead of letting Slider/Thumb compete for capture.
public sealed class ScrubBar : FrameworkElement
{
    double value;
    bool dragging;
    public event Action? Started;
    public event Action<double>? Previewed;
    public event Action? Committed;
    public event Action? KeyboardChanged;
    public double Value { get => value; set { this.value = Math.Clamp(value, 0, 1); InvalidateVisual(); } }
    public ScrubBar() { Focusable = true; Cursor = Cursors.Hand; Height = 20; }
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc); double left = 6, right = Math.Max(left, ActualWidth - 6), y = ActualHeight / 2;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));
        dc.DrawLine(new Pen(new SolidColorBrush(Color.FromRgb(64, 78, 70)), 3), new Point(left, y), new Point(right, y));
        double x = left + value * (right - left);
        dc.DrawLine(new Pen(Brushes.DarkSeaGreen, 3), new Point(left, y), new Point(x, y)); dc.DrawEllipse(Brushes.DarkSeaGreen, null, new Point(x, y), 6, 6);
    }
    void Preview(Point point) { Value = (point.X - 6) / Math.Max(1, ActualWidth - 12); Previewed?.Invoke(value); }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (!IsEnabled) return; Focus(); dragging = true; Started?.Invoke(); CaptureMouse(); Preview(e.GetPosition(this)); e.Handled = true;
    }
    protected override void OnMouseMove(MouseEventArgs e) { if (dragging) { Preview(e.GetPosition(this)); e.Handled = true; } }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (!dragging) return; Preview(e.GetPosition(this)); dragging = false; Committed?.Invoke(); ReleaseMouseCapture(); e.Handled = true;
    }
    protected override void OnLostMouseCapture(MouseEventArgs e) { if (dragging) { dragging = false; Committed?.Invoke(); } base.OnLostMouseCapture(e); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key is Key.Left or Key.Right or Key.Home or Key.End)
        {
            Value = e.Key == Key.Home ? 0 : e.Key == Key.End ? 1 : value + (e.Key == Key.Right ? .02 : -.02); KeyboardChanged?.Invoke(); e.Handled = true;
        }
        base.OnKeyDown(e);
    }
}
