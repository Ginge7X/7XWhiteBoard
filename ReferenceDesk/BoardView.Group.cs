using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace ReferenceDesk;

public sealed partial class BoardView
{
    readonly Rectangle groupOutline = new() { IsHitTestVisible = false, Stroke = Brushes.LightSkyBlue, Visibility = Visibility.Collapsed };
    readonly List<(Thumb Handle, bool Left, bool Top)> groupHandles = [];

    void CreateGroupHandles()
    {
        canvas.Children.Add(groupOutline);
        Panel.SetZIndex(groupOutline, int.MaxValue - 3);
        foreach (var (left, top) in new[] { (true, true), (false, true), (true, false), (false, false) })
        {
            var handle = new Thumb { Background = Brushes.LightSkyBlue, Cursor = left == top ? Cursors.SizeNWSE : Cursors.SizeNESW, Visibility = Visibility.Collapsed, ToolTip = "拖动等比缩放整个选区" };
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.BackgroundProperty, Brushes.LightSkyBlue);
            border.SetValue(Border.BorderBrushProperty, Brushes.DarkSlateGray);
            border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            handle.Template = new ControlTemplate(typeof(Thumb)) { VisualTree = border };
            groupHandles.Add((handle, left, top));
            canvas.Children.Add(handle);
            Panel.SetZIndex(handle, int.MaxValue - 2);
            Dictionary<BoardItem, Rect> initial = [];
            Point anchor = default, startPoint = default;
            handle.DragStarted += (_, _) =>
            {
                initial = Targets().ToDictionary(item => item, RectFor);
                if (initial.Count < 2) return;
                var bounds = BoardGeometry.Bounds(initial.Values);
                anchor = new Point(left ? bounds.Right : bounds.Left, top ? bounds.Bottom : bounds.Top);
                startPoint = Mouse.GetPosition(canvas);
                gesture = true;
                Focus();
            };
            handle.DragDelta += (_, _) =>
            {
                if (initial.Count < 2) return;
                var origin = startPoint - anchor;
                if (origin.LengthSquared < 1) return;
                var current = Mouse.GetPosition(canvas) - anchor;
                double requested = Vector.Multiply(current, origin) / origin.LengthSquared;
                double minimum = Math.Min(1, initial.Values.Max(rect => Math.Max(90 / rect.Width, 84 / rect.Height)));
                double maximum = Math.Max(1, initial.Values.Min(rect => 3000 / Math.Max(rect.Width, rect.Height)));
                double factor = Math.Clamp(requested, minimum, maximum);
                foreach (var (item, rect) in initial)
                {
                    SetRect(item, new Rect(anchor.X + (rect.X - anchor.X) * factor, anchor.Y + (rect.Y - anchor.Y) * factor, rect.Width * factor, rect.Height * factor));
                    ApplyGeometry(item, nodes[item]);
                }
                Changed();
            };
            handle.DragCompleted += (_, _) =>
            {
                if (initial.Count < 2) return;
                initial.Clear();
                gesture = false;
                Changed();
            };
        }
    }

    void UpdateGroupHandles()
    {
        bool show = selected.Count > 1;
        groupOutline.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        foreach (var (handle, _, _) in groupHandles) handle.Visibility = groupOutline.Visibility;
        if (!show || groupHandles.Count == 0) return;
        var bounds = BoardGeometry.Bounds(selected.Select(RectFor));
        double size = 12 / scale.ScaleX, margin = 4 / scale.ScaleX;
        bounds.Inflate(margin, margin);
        groupOutline.Width = bounds.Width;
        groupOutline.Height = bounds.Height;
        groupOutline.StrokeThickness = 1.5 / scale.ScaleX;
        Canvas.SetLeft(groupOutline, bounds.Left);
        Canvas.SetTop(groupOutline, bounds.Top);
        foreach (var (handle, left, top) in groupHandles)
        {
            handle.Width = handle.Height = size;
            Canvas.SetLeft(handle, (left ? bounds.Left : bounds.Right) - size / 2);
            Canvas.SetTop(handle, (top ? bounds.Top : bounds.Bottom) - size / 2);
        }
    }
}
