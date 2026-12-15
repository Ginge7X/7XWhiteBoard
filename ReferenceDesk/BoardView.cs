using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace ReferenceDesk;
public sealed class BoardView : UserControl, IDisposable
{
    readonly LibraryStore store;
    readonly Board board;
    readonly Canvas canvas = new() { Width = 10000, Height = 10000, Background = new SolidColorBrush(Color.FromRgb(24, 27, 34)) };
    readonly ScrollViewer viewport = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    readonly ScaleTransform scale = new(1, 1);
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(450) };
    readonly TextBlock zoom = new() { Margin = new Thickness(12), VerticalAlignment = VerticalAlignment.Center };
    Border? selected;
    Point start, panStart;
    double initialX, initialY, initialWidth, panX, panY;
    bool resizing, panning;
    bool dirty;
    public BoardView(LibraryStore store, Board board)
    {
        this.store = store; this.board = board;
        Focusable = true;
        var root = new DockPanel(); Content = root;
        var toolbar = new WrapPanel { Margin = new Thickness(6) }; DockPanel.SetDock(toolbar, Dock.Top); root.Children.Add(toolbar);
        var top = new CheckBox { Content = "网格", IsChecked = true, VerticalAlignment = VerticalAlignment.Center };
        top.Checked += (_, _) => ApplyGrid(true); top.Unchecked += (_, _) => ApplyGrid(false); toolbar.Children.Add(top); ApplyGrid(true);
        toolbar.Children.Add(MainWindow.Button("−", (_, _) => SetZoom(scale.ScaleX / 1.2)));
        toolbar.Children.Add(zoom); toolbar.Children.Add(MainWindow.Button("＋", (_, _) => SetZoom(scale.ScaleX * 1.2)));
        toolbar.Children.Add(MainWindow.Button("适合窗口", (_, _) => Fit()));
        toolbar.Children.Add(MainWindow.Button("整齐排列", (_, _) => { for (int i = 0; i < board.Items.Count; i++) { board.Items[i].X = 60 + i % 4 * 320; board.Items[i].Y = 60 + i / 4 * 340; board.Items[i].Width = 280; } Changed(); Reload(); Fit(); }));
        toolbar.Children.Add(MainWindow.Button("移除选中", (_, _) => Remove()));
        toolbar.Children.Add(MainWindow.Button("重命名", (_, _) => { var name = MainWindow.Prompt("重命名白板", "名称"); if (!string.IsNullOrWhiteSpace(name)) { board.Name = name; Changed(); } }));
        var hint = new TextBlock { Text = "拖动移动 · 右下角缩放 · 滚轮缩放画布 · 中键平移 · Delete 移除 · 自动保存", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12, 6, 12, 6), Foreground = Brushes.LightSteelBlue };
        DockPanel.SetDock(hint, Dock.Bottom); root.Children.Add(hint);
        canvas.LayoutTransform = scale; viewport.Content = canvas; root.Children.Add(viewport);
        viewport.PreviewMouseWheel += (_, e) => { var point = e.GetPosition(canvas); var position = e.GetPosition(viewport); SetZoom(scale.ScaleX * (e.Delta > 0 ? 1.12 : 1 / 1.12)); viewport.UpdateLayout(); viewport.ScrollToHorizontalOffset(point.X * scale.ScaleX - position.X); viewport.ScrollToVerticalOffset(point.Y * scale.ScaleY - position.Y); e.Handled = true; };
        viewport.PreviewMouseDown += (_, e) => { if (e.ChangedButton != MouseButton.Middle) return; panning = true; panStart = e.GetPosition(viewport); panX = viewport.HorizontalOffset; panY = viewport.VerticalOffset; viewport.CaptureMouse(); e.Handled = true; };
        viewport.PreviewMouseMove += (_, e) => { if (!panning) return; var p = e.GetPosition(viewport); viewport.ScrollToHorizontalOffset(panX - p.X + panStart.X); viewport.ScrollToVerticalOffset(panY - p.Y + panStart.Y); };
        viewport.PreviewMouseUp += (_, e) => { if (e.ChangedButton == MouseButton.Middle && panning) { panning = false; viewport.ReleaseMouseCapture(); e.Handled = true; } };
        KeyDown += (_, e) => { if (e.Key == Key.Delete) Remove(); };
        timer.Tick += (_, _) => { timer.Stop(); Save(); };
        store.BoardChanged += OnBoardChanged;
        AllowDrop = true;
        DragOver += (_, e) => { e.Effects = e.Data.GetDataPresent("ReferenceDesk.Assets") ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; };
        Drop += (_, e) => { if (e.Data.GetData("ReferenceDesk.Assets") is string[] ids) { var point = e.GetPosition(canvas); AddAssets(ids, point); } e.Handled = true; };
        Reload(); SetZoom(1);
    }
    public event Action<Asset>? AssetSelected;
    public Board Board => board;
    void OnBoardChanged(object? sender) { if (!ReferenceEquals(sender, this)) Reload(); }
    public void AddAssets(IEnumerable<string> ids, Point? position = null)
    {
        var point = position ?? new Point(80, 80);
        int index = 0;
        foreach (var id in ids) { board.Items.Add(new BoardItem { AssetId = id, X = point.X + index % 4 * 310, Y = point.Y + index / 4 * 300 }); index++; }
        Reload(); Changed();
    }
    void ApplyGrid(bool show)
    {
        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(27, 33, 35)), null, new RectangleGeometry(new Rect(0, 0, 24, 24))));
        if (show) group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(68, 76, 75)), null, new EllipseGeometry(new Point(12, 12), .8, .8)));
        canvas.Background = new DrawingBrush(group) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 24, 24), ViewportUnits = BrushMappingMode.Absolute, Stretch = Stretch.None };
    }
    public bool Flush() { timer.Stop(); return Save(); }
    public void Dispose() { Flush(); store.BoardChanged -= OnBoardChanged; }
    public void Reload()
    {
        canvas.Children.Clear(); selected = null;
        foreach (var item in board.Items)
        {
            var asset = store.Data.Assets.Find(a => a.Id == item.AssetId); if (asset == null) continue;
            var image = new Image { Stretch = Stretch.Uniform, ToolTip = asset.Name };
            try { image.Source = LibraryStore.LoadImage(store.PreviewPath(asset), 1600); } catch { image.Height = 150; }
            var grid = new Grid(); grid.Children.Add(image); if (image.Source == null) grid.Children.Add(new TextBlock { Text = (asset.Kind == "Video" ? "▶ 视频 · " : "预览不可用 · ") + asset.Name, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.LightGray });
            var handle = new Rectangle { Width = 15, Height = 15, Fill = Brushes.LightSteelBlue, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Cursor = Cursors.SizeNWSE };
            grid.Children.Add(handle);
            var border = new Border { Tag = item, Width = item.Width, BorderThickness = new Thickness(2), BorderBrush = Brushes.Transparent, Child = grid, Cursor = Cursors.SizeAll };
            Canvas.SetLeft(border, item.X); Canvas.SetTop(border, item.Y); canvas.Children.Add(border);
            border.MouseLeftButtonDown += (_, e) =>
            {
                if (selected != null) selected.BorderBrush = Brushes.Transparent;
                selected = border; border.BorderBrush = Brushes.CornflowerBlue; AssetSelected?.Invoke(asset); Focus();
                foreach (var child in canvas.Children.OfType<Border>()) Panel.SetZIndex(child, 0);
                canvas.Children.Remove(border); canvas.Children.Add(border);
                board.Items.Remove(item); board.Items.Add(item);
                if (e.ClickCount == 2 && asset.Kind == "Video") { new MediaWindow(store, asset).Show(); e.Handled = true; return; }
                start = e.GetPosition(canvas); initialX = item.X; initialY = item.Y; initialWidth = item.Width;
                var local = e.GetPosition(border);
                resizing = local.X >= border.ActualWidth - 24 && local.Y >= border.ActualHeight - 24;
                Panel.SetZIndex(border, canvas.Children.Count + 1); border.CaptureMouse(); e.Handled = true;
            };
            border.MouseMove += (_, e) =>
            {
                if (!border.IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed) return;
                var p = e.GetPosition(canvas);
                if (resizing) { item.Width = Math.Clamp(initialWidth + p.X - start.X, 60, 3000); border.Width = item.Width; }
                else { item.X = Math.Clamp(initialX + p.X - start.X, 0, 7000); item.Y = Math.Clamp(initialY + p.Y - start.Y, 0, 7000); Canvas.SetLeft(border, item.X); Canvas.SetTop(border, item.Y); }
                Changed();
            };
            border.MouseLeftButtonUp += (_, e) => { border.ReleaseMouseCapture(); Changed(); e.Handled = true; };
        }
    }
    void SetZoom(double value) { scale.ScaleX = scale.ScaleY = Math.Clamp(value, .08, 4); zoom.Text = $"{scale.ScaleX:P0}"; }
    void Fit()
    {
        if (canvas.Children.Count == 0) return;
        canvas.UpdateLayout();
        var visible = canvas.Children.OfType<Border>().ToList();
        double x = visible.Min(b => Canvas.GetLeft(b)), y = visible.Min(b => Canvas.GetTop(b));
        double right = visible.Max(b => Canvas.GetLeft(b) + b.ActualWidth), bottom = visible.Max(b => Canvas.GetTop(b) + b.ActualHeight);
        SetZoom(Math.Min((viewport.ActualWidth - 50) / (right - x + 40), (viewport.ActualHeight - 50) / (bottom - y + 40)));
        viewport.UpdateLayout(); viewport.ScrollToHorizontalOffset(Math.Max(0, x - 20) * scale.ScaleX); viewport.ScrollToVerticalOffset(Math.Max(0, y - 20) * scale.ScaleY);
    }
    void Remove() { if (selected?.Tag is BoardItem item) { board.Items.Remove(item); Reload(); Changed(); } }
    void Changed() { dirty = true; timer.Stop(); timer.Start(); }
    bool Save()
    {
        if (!dirty) return true;
        try { store.Save(); dirty = false; store.NotifyBoardChanged(this); return true; }
        catch (Exception ex) { MessageBox.Show("白板保存失败：" + ex.Message); return false; }
    }
}
