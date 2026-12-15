using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
namespace ReferenceDesk;
public sealed class VirtualizingTilePanel : VirtualizingPanel, IScrollInfo
{
    public static readonly DependencyProperty TileWidthProperty = DependencyProperty.Register(nameof(TileWidth), typeof(double), typeof(VirtualizingTilePanel), new FrameworkPropertyMetadata(154d, FrameworkPropertyMetadataOptions.AffectsMeasure));
    public static readonly DependencyProperty TileHeightProperty = DependencyProperty.Register(nameof(TileHeight), typeof(double), typeof(VirtualizingTilePanel), new FrameworkPropertyMetadata(162d, FrameworkPropertyMetadataOptions.AffectsMeasure));
    public double TileWidth { get => (double)GetValue(TileWidthProperty); set => SetValue(TileWidthProperty, value); }
    public double TileHeight { get => (double)GetValue(TileHeightProperty); set => SetValue(TileHeightProperty, value); }
    Size extent, viewport; double offset; int columns = 1;
    protected override Size MeasureOverride(Size available)
    {
        var owner = ItemsControl.GetItemsOwner(this); if (owner == null) return new();
        double width = double.IsInfinity(available.Width) ? Math.Max(1, ActualWidth) : available.Width;
        double height = double.IsInfinity(available.Height) ? 700 : available.Height;
        var previousViewport = viewport; var previousExtent = extent;
        columns = Math.Max(1, (int)(width / TileWidth)); viewport = new Size(width, height); extent = new Size(width, Math.Ceiling(owner.Items.Count / (double)columns) * TileHeight);
        offset = Math.Clamp(offset, 0, Math.Max(0, extent.Height - height)); if (previousExtent != extent || previousViewport != viewport) ScrollOwner?.InvalidateScrollInfo();
        int first = Math.Max(0, ((int)(offset / TileHeight) - 1) * columns), last = Math.Min(owner.Items.Count - 1, ((int)Math.Ceiling((offset + height) / TileHeight) + 1) * columns - 1);
        _ = InternalChildren.Count; // Forces WPF to initialize the panel's generator.
        var generator = ItemContainerGenerator; if (generator == null) return viewport;
        for (int i = InternalChildren.Count - 1; i >= 0; i--)
        {
            var position = new GeneratorPosition(i, 0); int index = generator.IndexFromGeneratorPosition(position);
            if (index < first || index > last) { generator.Remove(position, 1); RemoveInternalChildRange(i, 1); }
        }
        if (last >= first)
        {
            var position = generator.GeneratorPositionFromIndex(first); int childIndex = position.Offset == 0 ? position.Index : position.Index + 1;
            using (generator.StartAt(position, GeneratorDirection.Forward, true))
                for (int index = first; index <= last; index++, childIndex++)
                {
                    var child = (UIElement)generator.GenerateNext(out bool fresh);
                    if (fresh || !InternalChildren.Contains(child)) { if (childIndex >= InternalChildren.Count) AddInternalChild(child); else InsertInternalChild(childIndex, child); generator.PrepareItemContainer(child); }
                    child.Measure(new Size(TileWidth, TileHeight));
                }
        }
        return viewport;
    }
    protected override Size ArrangeOverride(Size finalSize)
    {
        var generator = ItemContainerGenerator;
        for (int i = 0; i < InternalChildren.Count; i++) { int index = generator.IndexFromGeneratorPosition(new GeneratorPosition(i, 0)); InternalChildren[i].Arrange(new Rect(index % columns * TileWidth, index / columns * TileHeight - offset, TileWidth, TileHeight)); }
        return finalSize;
    }
    protected override void OnItemsChanged(object sender, ItemsChangedEventArgs args) { base.OnItemsChanged(sender, args); if (args.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Reset) { RemoveInternalChildRange(0, InternalChildren.Count); offset = 0; } InvalidateMeasure(); }
    public bool CanHorizontallyScroll { get; set; }
    public bool CanVerticallyScroll { get; set; } = true;
    public double ExtentWidth => extent.Width; public double ExtentHeight => extent.Height;
    public double ViewportWidth => viewport.Width; public double ViewportHeight => viewport.Height;
    public double HorizontalOffset => 0; public double VerticalOffset => offset;
    public Rect TileBounds(int index) => new(index % columns * TileWidth, index / columns * TileHeight, TileWidth, TileHeight);
    public IEnumerable<int> TilesIntersecting(Rect bounds, int count)
    {
        if (count == 0 || bounds.Right < 0 || bounds.Bottom < 0 || bounds.Left > ViewportWidth) yield break;
        int firstCol = Math.Clamp((int)Math.Floor(bounds.Left / TileWidth), 0, columns - 1);
        int lastCol = Math.Clamp((int)Math.Floor(bounds.Right / TileWidth), 0, columns - 1);
        int firstRow = Math.Max(0, (int)Math.Floor(bounds.Top / TileHeight));
        int lastRow = Math.Min((count - 1) / columns, (int)Math.Floor(bounds.Bottom / TileHeight));
        for (int row = firstRow; row <= lastRow; row++)
            for (int col = firstCol; col <= lastCol; col++)
            {
                int index = row * columns + col;
                if (index < count && bounds.IntersectsWith(TileBounds(index))) yield return index;
            }
    }
    public ScrollViewer? ScrollOwner { get; set; }
    public void SetVerticalOffset(double value) { double next = Math.Clamp(value, 0, Math.Max(0, ExtentHeight - ViewportHeight)); if (Math.Abs(offset - next) < .01) return; offset = next; ScrollOwner?.InvalidateScrollInfo(); InvalidateMeasure(); }
    public void SetHorizontalOffset(double value) { }
    public void LineUp() => SetVerticalOffset(offset - 24); public void LineDown() => SetVerticalOffset(offset + 24);
    public void PageUp() => SetVerticalOffset(offset - ViewportHeight); public void PageDown() => SetVerticalOffset(offset + ViewportHeight);
    public void MouseWheelUp() => SetVerticalOffset(offset - 100); public void MouseWheelDown() => SetVerticalOffset(offset + 100);
    public void LineLeft() { } public void LineRight() { } public void PageLeft() { } public void PageRight() { } public void MouseWheelLeft() { } public void MouseWheelRight() { }
    public Rect MakeVisible(Visual visual, Rect rectangle)
    {
        var owner = ItemsControl.GetItemsOwner(this); if (owner == null) return rectangle;
        var container = ItemsControl.ContainerFromElement(owner, visual); int index = container == null ? -1 : owner.ItemContainerGenerator.IndexFromContainer(container);
        if (index >= 0) { double top = index / columns * TileHeight; if (top < offset) SetVerticalOffset(top); else if (top + TileHeight > offset + ViewportHeight) SetVerticalOffset(top + TileHeight - ViewportHeight); }
        return rectangle;
    }
}
