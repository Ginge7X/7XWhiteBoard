using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
namespace ReferenceDesk;
public sealed class BoardView : UserControl, IDisposable
{
    readonly LibraryStore store;
    readonly Board board;
    readonly Canvas canvas = new() { Width = 10000, Height = 10000 };
    readonly ScrollViewer viewport = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    readonly ScaleTransform scale = new(1, 1);
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(450) };
    readonly TextBlock zoom = new() { Margin = new Thickness(10), VerticalAlignment = VerticalAlignment.Center };
    readonly Dictionary<BoardItem, Border> nodes = [];
    readonly Dictionary<BoardItem, VideoPlayerControl> players = [];
    BoardItem? selected;
    Point start, panStart;
    double initialX, initialY, initialWidth, initialHeight, panX, panY;
    bool panning, dirty, disposed;
    public event Action<Asset>? AssetSelected;
    public Board Board => board;
    public BoardView(LibraryStore store, Board board)
    {
        this.store = store; this.board = board; Focusable = true;
        var root = new DockPanel(); Content = root;
        var toolbar = new WrapPanel { Margin = new Thickness(6) }; DockPanel.SetDock(toolbar, Dock.Top); root.Children.Add(toolbar);
        var grid = new CheckBox { Content = "网格", IsChecked = true, VerticalAlignment = VerticalAlignment.Center };
        grid.Checked += (_, _) => ApplyGrid(true); grid.Unchecked += (_, _) => ApplyGrid(false); toolbar.Children.Add(grid); ApplyGrid(true);
        toolbar.Children.Add(MainWindow.Button("−", (_, _) => SetZoom(scale.ScaleX / 1.2))); toolbar.Children.Add(zoom); toolbar.Children.Add(MainWindow.Button("＋", (_, _) => SetZoom(scale.ScaleX * 1.2)));
        toolbar.Children.Add(MainWindow.Button("适合窗口", (_, _) => Fit()));
        var arrange = MainWindow.Button("排列 ▾", (_, _) => { }); arrange.ContextMenu = ArrangeMenu(); arrange.Click += (_, _) => { arrange.ContextMenu.PlacementTarget = arrange; arrange.ContextMenu.Placement = PlacementMode.Bottom; arrange.ContextMenu.IsOpen = true; }; toolbar.Children.Add(arrange);
        toolbar.Children.Add(MainWindow.Button("移除选中", (_, _) => Remove()));
        var hint = new TextBlock { Text = "图片拖动移动 · 视频拖动标题栏 · 右下角自由缩放（Shift 等比） · 滚轮缩放 · 中键平移 · 右键排列", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(10, 6, 10, 6), Foreground = Brushes.DarkSeaGreen };
        DockPanel.SetDock(hint, Dock.Bottom); root.Children.Add(hint);
        canvas.LayoutTransform = scale; viewport.Content = canvas; root.Children.Add(viewport);
        viewport.PreviewMouseWheel += (_, e) => { var p = e.GetPosition(canvas); var local = e.GetPosition(viewport); SetZoom(scale.ScaleX * (e.Delta > 0 ? 1.12 : 1 / 1.12)); viewport.UpdateLayout(); viewport.ScrollToHorizontalOffset(p.X * scale.ScaleX - local.X); viewport.ScrollToVerticalOffset(p.Y * scale.ScaleY - local.Y); e.Handled = true; };
        viewport.PreviewMouseDown += (_, e) => { if (e.ChangedButton != MouseButton.Middle) return; panning = true; panStart = e.GetPosition(viewport); panX = viewport.HorizontalOffset; panY = viewport.VerticalOffset; viewport.CaptureMouse(); e.Handled = true; };
        viewport.PreviewMouseMove += (_, e) => { if (!panning) return; var p = e.GetPosition(viewport); viewport.ScrollToHorizontalOffset(panX - p.X + panStart.X); viewport.ScrollToVerticalOffset(panY - p.Y + panStart.Y); };
        viewport.PreviewMouseUp += (_, e) => { if (e.ChangedButton == MouseButton.Middle && panning) { panning = false; viewport.ReleaseMouseCapture(); e.Handled = true; } };
        KeyDown += (_, e) => { if (e.Key == Key.Delete) { Remove(); e.Handled = true; } };
        canvas.ContextMenu = ArrangeMenu();
        timer.Tick += (_, _) => { timer.Stop(); Save(); };
        store.BoardChanged += OnBoardChanged;
        AllowDrop = true;
        DragOver += (_, e) => { e.Effects = e.Data.GetDataPresent("ReferenceDesk.Assets") ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; };
        Drop += (_, e) => { if (e.Data.GetData("ReferenceDesk.Assets") is string[] ids) AddAssets(ids, e.GetPosition(canvas)); e.Handled = true; };
        Reload(); SetZoom(1);
    }
    ContextMenu ArrangeMenu()
    {
        var menu = new ContextMenu();
        foreach (var mode in new[] { "网格排列", "横向排列", "纵向排列" })
        {
            var entry = new MenuItem { Header = mode }; entry.Click += (_, _) => { BoardLayout.Arrange(board.Items.Where(nodes.ContainsKey).ToList(), mode); Reload(); Changed(); Fit(); }; menu.Items.Add(entry);
        }
        return menu;
    }
    void OnBoardChanged(object? sender) { if (!disposed && !ReferenceEquals(sender, this)) Reload(); }
    public void AddAssets(IEnumerable<string> ids, Point? position = null)
    {
        var p = position ?? new Point(viewport.HorizontalOffset / scale.ScaleX + 40, viewport.VerticalOffset / scale.ScaleY + 40); int index = 0;
        foreach (var id in ids)
        {
            if (!store.Data.Assets.Any(a => a.Id == id && a.DeletedAt == null)) continue;
            board.Items.Add(new BoardItem { AssetId = id, X = p.X + index % 4 * 310, Y = p.Y + index / 4 * 300 }); index++;
        }
        Reload(); Changed();
    }
    public void Reload()
    {
        if (disposed) return;
        var live = board.Items.Where(item => store.Data.Assets.Any(a => a.Id == item.AssetId && a.DeletedAt == null)).ToList();
        foreach (var item in nodes.Keys.Except(live).ToList())
        {
            canvas.Children.Remove(nodes[item]); nodes.Remove(item);
            if (players.Remove(item, out var player)) player.Dispose();
        }
        foreach (var item in live)
        {
            var asset = store.Data.Assets.First(a => a.Id == item.AssetId);
            if (!nodes.TryGetValue(item, out var node)) { node = CreateNode(item, asset); nodes.Add(item, node); canvas.Children.Add(node); }
            ApplyGeometry(item, node); Panel.SetZIndex(node, board.Items.IndexOf(item));
            if (node.Child is Grid body && body.Children[0] is TextBlock title) { title.Text = (asset.Kind == "Video" ? "▶  " : "◇  ") + asset.Name; title.ToolTip = asset.Name; }
        }
        if (selected != null && !nodes.ContainsKey(selected)) selected = null;
        canvas.Width = Math.Max(10000, live.Select(i => i.X + i.Width + 600).DefaultIfEmpty().Max());
        canvas.Height = Math.Max(10000, live.Select(i => i.Y + i.Height + 600).DefaultIfEmpty().Max());
    }
    Border CreateNode(BoardItem item, Asset asset)
    {
        var node = new Border { BorderThickness = new Thickness(2), BorderBrush = Brushes.Transparent, Background = new SolidColorBrush(Color.FromRgb(26, 33, 33)) };
        var body = new Grid { ClipToBounds = true }; body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(24) }); body.RowDefinitions.Add(new RowDefinition()); node.Child = body;
        var title = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, Padding = new Thickness(6, 3, 6, 3), FontSize = 10, Background = new SolidColorBrush(Color.FromRgb(37, 46, 44)), Cursor = Cursors.SizeAll }; body.Children.Add(title);
        FrameworkElement media;
        if (asset.Kind == "Video") { var player = new VideoPlayerControl(store, asset, item.Playback); players.Add(item, player); media = player; if (item.Height <= 0) item.Height = item.Width * .5625 + 96; }
        else
        {
            var image = new Image { Stretch = Stretch.Fill, Cursor = Cursors.SizeAll };
            try { image.Source = LibraryStore.LoadImage(store.PathFor(asset), 1600); if (item.Height <= 0) item.Height = Math.Clamp(item.Width * image.Source.Height / Math.Max(1, image.Source.Width) + 24, 84, 3000); }
            catch { if (item.Height <= 0) item.Height = 210; }
            media = image; WireDrag(image, item, asset, node);
        }
        Grid.SetRow(media, 1); body.Children.Add(media); WireDrag(title, item, asset, node);
        var handle = new Thumb { Width = 16, Height = 16, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Cursor = Cursors.SizeNWSE, Background = Brushes.DarkSeaGreen };
        var handleVisual = new FrameworkElementFactory(typeof(Border)); handleVisual.SetValue(Border.BackgroundProperty, Brushes.DarkSeaGreen);
        handle.Template = new ControlTemplate(typeof(Thumb)) { VisualTree = handleVisual };
        Grid.SetRowSpan(handle, 2); body.Children.Add(handle);
        handle.DragStarted += (_, _) => { Select(item, asset); start = Mouse.GetPosition(canvas); initialWidth = item.Width; initialHeight = item.Height; };
        handle.DragDelta += (_, _) =>
        {
            var p = Mouse.GetPosition(canvas); item.Width = Math.Clamp(initialWidth + p.X - start.X, 90, 3000);
            item.Height = item.KeepAspect || Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? Math.Clamp(24 + (initialHeight - 24) * item.Width / initialWidth, 84, 3000) : Math.Clamp(initialHeight + p.Y - start.Y, 84, 3000);
            ApplyGeometry(item, node); Changed();
        };
        handle.DragCompleted += (_, _) => Changed();
        node.PreviewMouseRightButtonDown += (_, _) => Select(item, asset);
        node.PreviewMouseLeftButtonDown += (_, _) => { if (asset.Kind == "Video") Select(item, asset, false); };
        var menu = ArrangeMenu();
        menu.Items.Add(new Separator()); var keep = new MenuItem { Header = "锁定宽高比（Shift 临时锁定）", IsCheckable = true, IsChecked = item.KeepAspect };
        keep.Click += (_, _) => { item.KeepAspect = keep.IsChecked; Changed(); }; menu.Items.Add(keep);
        var remove = new MenuItem { Header = "从白板移除" }; remove.Click += (_, _) => { selected = item; Remove(); }; menu.Items.Add(remove); node.ContextMenu = menu;
        return node;
    }
    void WireDrag(FrameworkElement surface, BoardItem item, Asset asset, Border node)
    {
        surface.MouseLeftButtonDown += (_, e) =>
        {
            Select(item, asset); start = e.GetPosition(canvas); initialX = item.X; initialY = item.Y;
            board.Items.Remove(item); board.Items.Add(item); Reload();
            surface.CaptureMouse(); e.Handled = true;
        };
        surface.MouseMove += (_, e) => { if (!surface.IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed) return; var p = e.GetPosition(canvas); item.X = Math.Clamp(initialX + p.X - start.X, 0, 100000); item.Y = Math.Clamp(initialY + p.Y - start.Y, 0, 100000); ApplyGeometry(item, node); Changed(); };
        surface.MouseLeftButtonUp += (_, e) => { if (!surface.IsMouseCaptured) return; surface.ReleaseMouseCapture(); Changed(); e.Handled = true; };
    }
    void Select(BoardItem item, Asset asset, bool focus = true)
    {
        if (selected != null && nodes.TryGetValue(selected, out var previous)) previous.BorderBrush = Brushes.Transparent;
        selected = item; if (nodes.TryGetValue(item, out var node)) node.BorderBrush = Brushes.DarkSeaGreen;
        AssetSelected?.Invoke(asset); if (focus) Focus();
    }
    static void ApplyGeometry(BoardItem item, Border node) { node.Width = item.Width; node.Height = Math.Max(84, item.Height); Canvas.SetLeft(node, item.X); Canvas.SetTop(node, item.Y); }
    void ApplyGrid(bool show)
    {
        var group = new DrawingGroup(); group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(27, 33, 35)), null, new RectangleGeometry(new Rect(0, 0, 24, 24))));
        if (show) group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(68, 76, 75)), null, new EllipseGeometry(new Point(12, 12), .8, .8)));
        canvas.Background = new DrawingBrush(group) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 24, 24), ViewportUnits = BrushMappingMode.Absolute, Stretch = Stretch.None };
    }
    void SetZoom(double value) { scale.ScaleX = scale.ScaleY = Math.Clamp(value, .08, 4); zoom.Text = $"{scale.ScaleX:P0}"; }
    void Fit()
    {
        var items = board.Items.Where(nodes.ContainsKey).ToList(); if (items.Count == 0) return;
        double x = items.Min(i => i.X), y = items.Min(i => i.Y), right = items.Max(i => i.X + i.Width), bottom = items.Max(i => i.Y + i.Height);
        SetZoom(Math.Min((viewport.ActualWidth - 50) / (right - x + 40), (viewport.ActualHeight - 50) / (bottom - y + 40)));
        viewport.UpdateLayout(); viewport.ScrollToHorizontalOffset(Math.Max(0, x - 20) * scale.ScaleX); viewport.ScrollToVerticalOffset(Math.Max(0, y - 20) * scale.ScaleY);
    }
    void Remove() { if (selected == null) return; board.Items.Remove(selected); selected = null; Reload(); Changed(); }
    void Changed() { dirty = true; timer.Stop(); timer.Start(); store.NotifyBoardChanged(this); }
    bool Save()
    {
        if (!dirty) return true;
        try { store.Save(); dirty = false; return true; } catch (Exception ex) { MessageBox.Show("白板保存失败：" + ex.Message); return false; }
    }
    public bool Flush() { timer.Stop(); return Save(); }
    public void Dispose() { if (disposed) return; Flush(); disposed = true; store.BoardChanged -= OnBoardChanged; foreach (var player in players.Values) player.Dispose(); players.Clear(); nodes.Clear(); }
}
