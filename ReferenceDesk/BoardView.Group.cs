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
    readonly List<(Thumb Handle, int X, int Y)> groupHandles = [];

    void CreateGroupHandles()
    {
        canvas.Children.Add(groupOutline);
        Panel.SetZIndex(groupOutline, int.MaxValue - 3);
        foreach (var (x, y) in new[] { (-1, 0), (1, 0), (0, -1), (0, 1), (-1, -1), (1, -1), (-1, 1), (1, 1) })
        {
            bool corner = x != 0 && y != 0;
            var handle = new Thumb
            {
                Cursor = corner ? (x == y ? Cursors.SizeNWSE : Cursors.SizeNESW) : x != 0 ? Cursors.SizeWE : Cursors.SizeNS,
                Visibility = Visibility.Collapsed, ToolTip = corner ? "等比缩放整个选区" : "沿此边自由缩放整个选区"
            };
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.BackgroundProperty, corner ? Brushes.LightSteelBlue : Brushes.Transparent);
            handle.Template = new ControlTemplate(typeof(Thumb)) { VisualTree = border };
            groupHandles.Add((handle, x, y));
            canvas.Children.Add(handle);
            Panel.SetZIndex(handle, int.MaxValue - 2);
            Dictionary<BoardItem, Rect> initial = [];
            Dictionary<BoardItem, double> fonts = [];
            Rect bounds = Rect.Empty;
            Point anchor = default, startPoint = default;
            handle.DragStarted += (_, _) =>
            {
                initial = Targets().ToDictionary(item => item, RectFor);
                if (initial.Count < 2) return;
                fonts = initial.Keys.Where(item => item.IsText).ToDictionary(item => item, item => item.FontSize);
                bounds = BoardGeometry.Bounds(initial.Values);
                anchor = new Point(x < 0 ? bounds.Right : bounds.Left, y < 0 ? bounds.Bottom : bounds.Top);
                startPoint = Mouse.GetPosition(canvas);
                gesture = true;
                Focus();
            };
            handle.DragDelta += (_, _) =>
            {
                if (initial.Count < 2) return;
                var movement = Mouse.GetPosition(canvas) - startPoint;
                double minX = Math.Min(1, initial.Values.Max(rect => 90 / rect.Width));
                double minY = Math.Min(1, initial.Max(pair => (pair.Key.IsText ? 36 : 84) / pair.Value.Height));
                double maxX = Math.Max(1, initial.Values.Min(rect => 3000 / rect.Width));
                double maxY = Math.Max(1, initial.Values.Min(rect => 3000 / rect.Height));
                double scaleX = x == 0 ? 1 : Math.Clamp(1 + movement.X * x / bounds.Width, minX, maxX);
                double scaleY = y == 0 ? 1 : Math.Clamp(1 + movement.Y * y / bounds.Height, minY, maxY);
                if (corner)
                {
                    var span = new Vector(x * bounds.Width, y * bounds.Height);
                    scaleX = scaleY = Math.Clamp(1 + Vector.Multiply(movement, span) / span.LengthSquared, Math.Max(minX, minY), Math.Min(maxX, maxY));
                }
                foreach (var (item, rect) in initial)
                {
                    SetRect(item, new Rect(anchor.X + (rect.X - anchor.X) * scaleX, anchor.Y + (rect.Y - anchor.Y) * scaleY, rect.Width * scaleX, rect.Height * scaleY));
                    if (fonts.TryGetValue(item, out double font))
                    {
                        item.FontSize = Math.Clamp(font * scaleY, 8, 160);
                        ApplyText(item, nodes[item]);
                    }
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
        double size = 8 / scale.ScaleX, margin = 4 / scale.ScaleX;
        bounds.Inflate(margin, margin);
        groupOutline.Width = bounds.Width;
        groupOutline.Height = bounds.Height;
        groupOutline.StrokeThickness = 1 / scale.ScaleX;
        Canvas.SetLeft(groupOutline, bounds.Left);
        Canvas.SetTop(groupOutline, bounds.Top);
        foreach (var (handle, x, y) in groupHandles)
        {
            handle.Width = x == 0 ? Math.Max(1, bounds.Width - size) : size;
            handle.Height = y == 0 ? Math.Max(1, bounds.Height - size) : size;
            Canvas.SetLeft(handle, x == 0 ? bounds.Left + size / 2 : (x < 0 ? bounds.Left : bounds.Right) - size / 2);
            Canvas.SetTop(handle, y == 0 ? bounds.Top + size / 2 : (y < 0 ? bounds.Top : bounds.Bottom) - size / 2);
        }
    }
}
