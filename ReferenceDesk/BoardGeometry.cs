using System.Windows;
namespace ReferenceDesk;
[Flags] public enum ResizeEdges { Left = 1, Top = 2, Right = 4, Bottom = 8 }
public readonly record struct SnapGuide(bool Vertical, double Position);
public readonly record struct SnapResult(Rect Bounds, IReadOnlyList<SnapGuide> Guides);
public static class BoardGeometry
{
    static double? Closest(double value, IEnumerable<double> targets, double tolerance)
    {
        var candidates = targets.Select(target => new { Target = target, Distance = Math.Abs(target - value) }).Where(x => x.Distance <= tolerance).OrderBy(x => x.Distance).ToList();
        return candidates.Count == 0 ? null : candidates[0].Target;
    }
    public static SnapResult Move(Rect moving, IReadOnlyList<Rect> neighbors, double tolerance)
    {
        var guides = new List<SnapGuide>();
        var xs = neighbors.SelectMany(r => new[] { r.Left, r.Right, r.Left - moving.Width, r.Right - moving.Width, r.Left + (r.Width - moving.Width) / 2 });
        var ys = neighbors.SelectMany(r => new[] { r.Top, r.Bottom, r.Top - moving.Height, r.Bottom - moving.Height, r.Top + (r.Height - moving.Height) / 2 });
        if (Closest(moving.X, xs, tolerance) is double x) { moving.X = x; guides.Add(new(true, x)); }
        if (Closest(moving.Y, ys, tolerance) is double y) { moving.Y = y; guides.Add(new(false, y)); }
        return new(moving, guides);
    }
    public static Rect Resize(Rect initial, double dx, double dy, ResizeEdges edges, bool keepAspect, double minHeight = 84)
    {
        double left = initial.Left, top = initial.Top, right = initial.Right, bottom = initial.Bottom;
        if (edges.HasFlag(ResizeEdges.Left)) left = Math.Min(left + dx, right - 90);
        if (edges.HasFlag(ResizeEdges.Right)) right = Math.Clamp(right + dx, left + 90, left + 3000);
        if (edges.HasFlag(ResizeEdges.Top)) top = Math.Min(top + dy, bottom - minHeight);
        if (edges.HasFlag(ResizeEdges.Bottom)) bottom = Math.Clamp(bottom + dy, top + minHeight, top + 3000);
        var result = new Rect(left, top, right - left, bottom - top);
        return keepAspect ? Aspect(initial, result, edges, minHeight) : result;
    }
    static Rect Aspect(Rect initial, Rect result, ResizeEdges edges, double minHeight)
    {
        double ratio = initial.Width / initial.Height;
        bool horizontal = (edges & (ResizeEdges.Left | ResizeEdges.Right)) != 0;
        double width = horizontal ? result.Width : result.Height * ratio, height = horizontal ? result.Width / ratio : result.Height;
        if (width < 90 || height < minHeight) { var factor = Math.Max(90 / width, minHeight / height); width *= factor; height *= factor; }
        if (width > 3000 || height > 3000) { var factor = Math.Min(3000 / width, 3000 / height); width *= factor; height *= factor; }
        return new Rect(edges.HasFlag(ResizeEdges.Left) ? initial.Right - width : initial.Left, edges.HasFlag(ResizeEdges.Top) ? initial.Bottom - height : initial.Top, width, height);
    }
    public static SnapResult ResizeSnap(Rect initial, Rect bounds, ResizeEdges edges, bool keepAspect, IReadOnlyList<Rect> neighbors, double tolerance, double minHeight = 84)
    {
        var guides = new List<SnapGuide>(); double l = bounds.Left, t = bounds.Top, r = bounds.Right, b = bounds.Bottom;
        if (edges.HasFlag(ResizeEdges.Left) && Closest(l, neighbors.SelectMany(n => new[] { n.Left, n.Right, r - n.Width }), tolerance) is double sl) { l = Math.Min(sl, r - 90); guides.Add(new(true, l)); }
        if (edges.HasFlag(ResizeEdges.Right) && Closest(r, neighbors.SelectMany(n => new[] { n.Left, n.Right, l + n.Width }), tolerance) is double sr) { r = Math.Clamp(sr, l + 90, l + 3000); guides.Add(new(true, r)); }
        if (edges.HasFlag(ResizeEdges.Top) && Closest(t, neighbors.SelectMany(n => new[] { n.Top, n.Bottom, b - n.Height }), tolerance) is double st) { t = Math.Min(st, b - minHeight); guides.Add(new(false, t)); }
        if (edges.HasFlag(ResizeEdges.Bottom) && Closest(b, neighbors.SelectMany(n => new[] { n.Top, n.Bottom, t + n.Height }), tolerance) is double sb) { b = Math.Clamp(sb, t + minHeight, t + 3000); guides.Add(new(false, b)); }
        var result = new Rect(l, t, r - l, b - t); if (keepAspect) result = Aspect(initial, result, edges, minHeight);
        return new(result, guides);
    }
    public static Rect Bounds(IEnumerable<Rect> rectangles) { var result = Rect.Empty; foreach (var rect in rectangles) result.Union(rect); return result; }
}
