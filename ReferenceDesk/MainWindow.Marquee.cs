using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace ReferenceDesk;

public sealed partial class MainWindow
{
    TileMarquee? assetMarquee;
    VirtualizingTilePanel? marqueePanel;
    DispatcherTimer? marqueeScroll;
    Point marqueeOrigin;
    bool marqueeDragging;
    HashSet<ListBoxItem> marqueeBaseline = [];
    HashSet<ListBoxItem> marqueeSelected = [];

    void ConfigureMarquee()
    {
        marqueeScroll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(32) };
        marqueeScroll.Tick += (_, _) => UpdateAssetMarquee(scrolling: true);
        assets.LostMouseCapture += (_, _) => EndAssetMarquee();
    }

    bool BeginAssetMarquee(MouseButtonEventArgs e)
    {
        for (var current = e.OriginalSource as DependencyObject; current is Visual; current = VisualTreeHelper.GetParent(current))
        {
            if (current is ScrollBar or Thumb) return false;
            if (current == assets) break;
        }
        var panel = FindTiles(assets);
        if (panel == null) { assets.SelectedItems.Clear(); return false; }
        marqueeOrigin = e.GetPosition(panel);
        marqueeOrigin.Y += panel.VerticalOffset;
        marqueeDragging = false;
        marqueeBaseline = Keyboard.Modifiers.HasFlag(ModifierKeys.Control) ? assets.SelectedItems.Cast<ListBoxItem>().ToHashSet() : [];
        marqueeSelected = [.. marqueeBaseline];
        if (marqueeBaseline.Count == 0) assets.SelectedItems.Clear();
        assets.Focus();
        if (!assets.CaptureMouse()) return false;
        marqueePanel = panel;
        assetMarquee = new TileMarquee(panel) { IsHitTestVisible = false };
        AdornerLayer.GetAdornerLayer(panel)?.Add(assetMarquee);
        return true;
    }

    bool UpdateAssetMarquee(bool scrolling = false)
    {
        if (marqueePanel is not { } panel) return false;
        var pointer = Mouse.GetPosition(panel);
        var contentPoint = new Point(pointer.X, pointer.Y + panel.VerticalOffset);
        if (!marqueeDragging && (contentPoint - marqueeOrigin).Length < 5) return true;
        marqueeDragging = true;
        marqueeScroll?.Start();
        if (scrolling)
        {
            double change = pointer.Y < 0 ? Math.Max(-65, pointer.Y) : pointer.Y > panel.ViewportHeight ? Math.Min(65, pointer.Y - panel.ViewportHeight) : 0;
            if (change != 0) panel.SetVerticalOffset(panel.VerticalOffset + change);
        }
        if (assetMarquee != null)
        {
            assetMarquee.Selection = new Rect(new Point(marqueeOrigin.X, marqueeOrigin.Y - panel.VerticalOffset), pointer);
            assetMarquee.InvalidateVisual();
        }
        var bounds = new Rect(marqueeOrigin, new Point(pointer.X, pointer.Y + panel.VerticalOffset));
        var updated = panel.TilesIntersecting(bounds, assets.Items.Count).Select(index => (ListBoxItem)assets.Items[index]).ToHashSet();
        updated.UnionWith(marqueeBaseline);
        rebuildingAssets = true;
        foreach (var item in marqueeSelected.Except(updated)) item.IsSelected = false;
        foreach (var item in updated.Except(marqueeSelected)) item.IsSelected = true;
        rebuildingAssets = false;
        marqueeSelected = updated;
        selectionCount.Text = $"已选 {assets.SelectedItems.Count} 项";
        return true;
    }

    bool EndAssetMarquee()
    {
        if (marqueePanel == null) return false;
        marqueeScroll?.Stop();
        if (assetMarquee != null) AdornerLayer.GetAdornerLayer(marqueePanel)?.Remove(assetMarquee);
        marqueePanel = null;
        assetMarquee = null;
        marqueeBaseline.Clear();
        marqueeSelected.Clear();
        if (assets.IsMouseCaptured) assets.ReleaseMouseCapture();
        UpdateSelection();
        return true;
    }

    static VirtualizingTilePanel? FindTiles(DependencyObject node)
    {
        if (node is VirtualizingTilePanel panel) return panel;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            if (FindTiles(VisualTreeHelper.GetChild(node, i)) is { } found) return found;
        return null;
    }

    sealed class TileMarquee(VirtualizingTilePanel panel) : Adorner(panel)
    {
        public Rect Selection { get; set; } = Rect.Empty;
        protected override void OnRender(DrawingContext context)
        {
            if (Selection.IsEmpty) return;
            context.PushClip(new RectangleGeometry(new Rect(panel.RenderSize)));
            context.DrawRectangle(new SolidColorBrush(Color.FromArgb(44, 147, 165, 222)), new Pen(Brushes.LightSteelBlue, 1), Selection);
            context.Pop();
        }
    }
}
