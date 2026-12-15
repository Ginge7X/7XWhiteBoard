using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
namespace ReferenceDesk;
public sealed class BoardView : UserControl, IDisposable
{
    readonly LibraryStore store; readonly Board board;
    readonly Canvas canvas = new() { Width = 10000, Height = 10000, Background = Brushes.Transparent };
    readonly Border decoration = new();
    readonly ScrollViewer viewport = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Background = Brushes.Transparent };
    readonly ScaleTransform scale = new(1, 1);
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(450) };
    readonly TextBlock zoom = new() { Margin = new Thickness(8), VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock selectionText = new() { Margin = new Thickness(8), VerticalAlignment = VerticalAlignment.Center };
    readonly CheckBox snapToggle = new() { Content = "吸附" };
    readonly Dictionary<BoardItem, Border> nodes = [];
    readonly Dictionary<BoardItem, VideoPlayerControl> players = [];
    readonly HashSet<BoardItem> selected = [];
    readonly List<Line> guides = [];
    readonly Rectangle marquee = new() { Fill = new SolidColorBrush(Color.FromArgb(35, 180, 210, 160)), Stroke = Brushes.DarkSeaGreen, Visibility = Visibility.Collapsed, IsHitTestVisible = false };
    readonly Dictionary<BoardItem, Rect> dragOrigins = [];
    HashSet<BoardItem> marqueeBase = [];
    BoardItem? primary; Point start, panStart, marqueeStart; Rect initialRect;
    double panX, panY; bool panning, selecting, dirty, disposed;
    public event Action<Asset>? AssetSelected;
    public Board Board => board;
    public BoardView(LibraryStore store, Board board)
    {
        this.store = store; this.board = board; Focusable = true;
        var root = new DockPanel(); Content = root;
        var bar = new WrapPanel { Margin = new Thickness(5) }; DockPanel.SetDock(bar, Dock.Top); root.Children.Add(bar);
        var grid = new CheckBox { Content = "网格", IsChecked = true }; grid.Checked += (_, _) => ApplyGrid(true); grid.Unchecked += (_, _) => ApplyGrid(false); bar.Children.Add(grid); ApplyGrid(true);
        snapToggle.IsChecked = board.SnapEnabled; snapToggle.Checked += (_, _) => ToggleSnap(true); snapToggle.Unchecked += (_, _) => ToggleSnap(false); bar.Children.Add(snapToggle);
        bar.Children.Add(MainWindow.Button("−", (_, _) => SetZoom(scale.ScaleX / 1.2))); bar.Children.Add(zoom); bar.Children.Add(MainWindow.Button("＋", (_, _) => SetZoom(scale.ScaleX * 1.2))); bar.Children.Add(MainWindow.Button("适合窗口", (_, _) => Fit()));
        var arrange = MainWindow.Button("操作 ▾", (_, _) => { }); arrange.Click += (_, _) => { var menu = Operations(); menu.PlacementTarget = arrange; menu.Placement = PlacementMode.Bottom; menu.IsOpen = true; }; bar.Children.Add(arrange); bar.Children.Add(selectionText);
        var hint = new TextBlock { Text = "空白处左键框选 · Ctrl 多选 · 拖边框缩放 · Shift 等比 · Alt 暂停吸附 · 双击打开 · 右键批量操作", Margin = new Thickness(10, 5, 10, 5), TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DarkSeaGreen }; DockPanel.SetDock(hint, Dock.Bottom); root.Children.Add(hint);
        canvas.LayoutTransform = scale; viewport.Content = canvas; decoration.Child = viewport; root.Children.Add(decoration);
        canvas.Children.Add(marquee); Panel.SetZIndex(marquee, int.MaxValue);
        viewport.PreviewMouseWheel += (_, e) => { var p = e.GetPosition(canvas); var local = e.GetPosition(viewport); SetZoom(scale.ScaleX * (e.Delta > 0 ? 1.12 : 1 / 1.12)); viewport.UpdateLayout(); viewport.ScrollToHorizontalOffset(p.X * scale.ScaleX - local.X); viewport.ScrollToVerticalOffset(p.Y * scale.ScaleY - local.Y); e.Handled = true; };
        viewport.PreviewMouseDown += (_, e) => { if (e.ChangedButton != MouseButton.Middle) return; panning = true; panStart = e.GetPosition(viewport); panX = viewport.HorizontalOffset; panY = viewport.VerticalOffset; viewport.CaptureMouse(); e.Handled = true; };
        viewport.PreviewMouseMove += (_, e) => { if (!panning) return; var p = e.GetPosition(viewport); viewport.ScrollToHorizontalOffset(panX - p.X + panStart.X); viewport.ScrollToVerticalOffset(panY - p.Y + panStart.Y); };
        viewport.PreviewMouseUp += (_, e) => { if (e.ChangedButton == MouseButton.Middle && panning) { panning = false; viewport.ReleaseMouseCapture(); e.Handled = true; } };
        canvas.MouseLeftButtonDown += (_, e) => { if (!ReferenceEquals(e.OriginalSource, canvas)) return; Focus(); selecting = true; marqueeStart = e.GetPosition(canvas); marqueeBase = Keyboard.Modifiers.HasFlag(ModifierKeys.Control) ? selected.ToHashSet() : []; if (marqueeBase.Count == 0) selected.Clear(); marquee.Visibility = Visibility.Visible; SetMarquee(new Rect(marqueeStart, marqueeStart)); canvas.CaptureMouse(); Highlight(); e.Handled = true; };
        canvas.MouseMove += (_, e) => { if (!selecting) return; var box = new Rect(marqueeStart, e.GetPosition(canvas)); SetMarquee(box); selected.Clear(); selected.UnionWith(marqueeBase); foreach (var item in nodes.Keys.Where(i => box.IntersectsWith(RectFor(i)))) selected.Add(item); primary = selected.LastOrDefault(); Highlight(); e.Handled = true; };
        canvas.MouseLeftButtonUp += (_, e) => { if (!selecting) return; selecting = false; marquee.Visibility = Visibility.Collapsed; canvas.ReleaseMouseCapture(); e.Handled = true; };
        canvas.LostMouseCapture += (_, _) => { if (selecting && !canvas.IsMouseCaptured) { selecting = false; marquee.Visibility = Visibility.Collapsed; } };
        canvas.ContextMenu = Operations(); canvas.ContextMenuOpening += (_, e) => { if (ReferenceEquals(e.Source, canvas)) canvas.ContextMenu = Operations(); };
        KeyDown += (_, e) => { if (Keyboard.FocusedElement is TextBox) return; if (e.Key == Key.Delete) { Remove(); e.Handled = true; } if (e.Key == Key.A && Keyboard.Modifiers == ModifierKeys.Control) { selected.UnionWith(nodes.Keys); primary = selected.LastOrDefault(); Highlight(); e.Handled = true; } };
        timer.Tick += (_, _) => { timer.Stop(); Save(); }; store.BoardChanged += OnBoardChanged;
        AllowDrop = true; DragOver += (_, e) => { e.Effects = e.Data.GetDataPresent("ReferenceDesk.Assets") ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; };
        Drop += (_, e) => { if (e.Data.GetData("ReferenceDesk.Assets") is string[] ids) AddAssets(ids, e.GetPosition(canvas)); e.Handled = true; };
        Reload(); SetZoom(1);
    }
    void ToggleSnap(bool value) { if (board.SnapEnabled == value) return; board.SnapEnabled = value; ClearGuides(); Changed(); }
    IReadOnlyList<BoardItem> Targets() => board.Items.Where(i => nodes.ContainsKey(i) && selected.Contains(i)).ToList();
    ContextMenu Operations()
    {
        var menu = new ContextMenu(); var snap = new MenuItem { Header = "自动对齐与尺寸吸附", IsCheckable = true, IsChecked = board.SnapEnabled }; snap.Click += (_, _) => ToggleSnap(snap.IsChecked); menu.Items.Add(snap); menu.Items.Add(new Separator());
        foreach (var mode in new[] { "网格排列", "横向排列", "纵向排列" }) { var item = new MenuItem { Header = mode }; item.Click += (_, _) => { BoardLayout.Arrange(selected.Count > 0 ? Targets() : board.Items.Where(nodes.ContainsKey).ToList(), mode); Reload(); Changed(); }; menu.Items.Add(item); }
        menu.Items.Add(new Separator());
        foreach (var mode in new[] { "批量设置尺寸…", "匹配主选宽度", "匹配主选高度", "匹配主选宽高" }) { var item = new MenuItem { Header = mode, IsEnabled = selected.Count > 0 }; item.Click += (_, _) => BatchSize(mode); menu.Items.Add(item); }
        var ratio = new MenuItem { Header = "选中项锁定宽高比", IsCheckable = true, IsChecked = selected.Count > 0 && selected.All(i => i.KeepAspect), IsEnabled = selected.Count > 0 }; ratio.Click += (_, _) => { foreach (var i in selected) i.KeepAspect = ratio.IsChecked; Changed(); }; menu.Items.Add(ratio);
        var remove = new MenuItem { Header = "移除选中引用", IsEnabled = selected.Count > 0 }; remove.Click += (_, _) => Remove(); menu.Items.Add(remove); return menu;
    }
    void BatchSize(string mode)
    {
        if (primary == null || selected.Count == 0) return; double width = primary.Width, height = primary.Height;
        if (mode == "批量设置尺寸…")
        {
            var value = MainWindow.Prompt("批量设置尺寸", "画布宽 × 高，例如 320x240"); if (value == null) return;
            var split = value.Split(new[] { 'x', 'X', '×', ',', '，', '*' }, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (split.Length != 2 || !double.TryParse(split[0], out width) || !double.TryParse(split[1], out height) || !double.IsFinite(width) || !double.IsFinite(height) || width < 90 || width > 3000 || height < 84 || height > 3000) { MessageBox.Show("宽度范围 90–3000，高度范围 84–3000。"); return; }
        }
        foreach (var i in selected) { if (mode != "匹配主选高度") i.Width = width; if (mode != "匹配主选宽度") i.Height = height; }
        Reload(); Changed();
    }
    void OnBoardChanged(object? sender) { if (!disposed && !ReferenceEquals(sender, this)) Reload(); }
    public void AddAssets(IEnumerable<string> ids, Point? position = null)
    {
        var p = position ?? new Point(viewport.HorizontalOffset / scale.ScaleX + 40, viewport.VerticalOffset / scale.ScaleY + 40); int index = 0;
        foreach (var id in ids) { if (!store.Data.Assets.Any(a => a.Id == id && a.DeletedAt == null)) continue; board.Items.Add(new BoardItem { AssetId = id, X = p.X + index % 4 * 310, Y = p.Y + index / 4 * 300 }); index++; }
        Reload(); Changed();
    }
    public void Reload()
    {
        if (disposed) return; var live = board.Items.Where(i => store.Data.Assets.Any(a => a.Id == i.AssetId && a.DeletedAt == null)).ToList();
        foreach (var item in nodes.Keys.Except(live).ToList()) { canvas.Children.Remove(nodes[item]); nodes.Remove(item); selected.Remove(item); if (players.Remove(item, out var player)) player.Dispose(); }
        foreach (var item in live)
        {
            var asset = store.Data.Assets.First(a => a.Id == item.AssetId);
            if (!nodes.TryGetValue(item, out var node)) { node = CreateNode(item, asset); nodes.Add(item, node); canvas.Children.Add(node); }
            ApplyGeometry(item, node); Panel.SetZIndex(node, board.Items.IndexOf(item));
            if (node.Child is Grid body && body.Children[0] is TextBlock title) { title.Text = MediaKind.Of(asset) + "  " + asset.Name; title.ToolTip = asset.Name; }
        }
        if (primary != null && !nodes.ContainsKey(primary)) primary = selected.LastOrDefault(); snapToggle.IsChecked = board.SnapEnabled; Highlight();
        canvas.Width = Math.Max(10000, live.Select(i => i.X + i.Width + 600).DefaultIfEmpty().Max()); canvas.Height = Math.Max(10000, live.Select(i => i.Y + i.Height + 600).DefaultIfEmpty().Max());
    }
    Border CreateNode(BoardItem item, Asset asset)
    {
        var node = new Border { BorderThickness = new Thickness(2), BorderBrush = Brushes.Transparent, Background = new SolidColorBrush(Color.FromRgb(26, 33, 33)) };
        var body = new Grid { ClipToBounds = true }; body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(24) }); body.RowDefinitions.Add(new RowDefinition()); node.Child = body;
        var title = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, Padding = new Thickness(7, 3, 7, 3), FontSize = 10, Background = new SolidColorBrush(Color.FromRgb(37, 46, 44)), Cursor = Cursors.SizeAll }; body.Children.Add(title);
        FrameworkElement media;
        if (asset.Kind == "Video") { var player = new VideoPlayerControl(store, asset, item.Playback, hoverControls: true); players.Add(item, player); media = player; if (item.Height <= 0) item.Height = item.Width * .5625 + 24; }
        else
        {
            Image image = MediaKind.Of(asset) == "GIF" ? new GifImage(store.PathFor(asset), 1200) : new Image(); image.Stretch = Stretch.Fill; image.Cursor = Cursors.SizeAll;
            if (image is GifImage animated) image.Loaded += (_, _) => animated.Activate();
            try { image.Source = LibraryStore.LoadImage(store.PathFor(asset), 1600); if (item.Height <= 0) item.Height = Math.Clamp(item.Width * image.Source.Height / Math.Max(1, image.Source.Width) + 24, 84, 3000); } catch { if (item.Height <= 0) item.Height = 210; }
            media = image; WireDrag(image, item, asset, node);
        }
        Grid.SetRow(media, 1); body.Children.Add(media); WireDrag(title, item, asset, node);
        AddHandle(body, item, node, ResizeEdges.Left, HorizontalAlignment.Left, VerticalAlignment.Stretch); AddHandle(body, item, node, ResizeEdges.Right, HorizontalAlignment.Right, VerticalAlignment.Stretch);
        AddHandle(body, item, node, ResizeEdges.Top, HorizontalAlignment.Stretch, VerticalAlignment.Top); AddHandle(body, item, node, ResizeEdges.Bottom, HorizontalAlignment.Stretch, VerticalAlignment.Bottom);
        foreach (var (edges, horizontal, vertical) in new[] { (ResizeEdges.Left | ResizeEdges.Top, HorizontalAlignment.Left, VerticalAlignment.Top), (ResizeEdges.Right | ResizeEdges.Top, HorizontalAlignment.Right, VerticalAlignment.Top), (ResizeEdges.Left | ResizeEdges.Bottom, HorizontalAlignment.Left, VerticalAlignment.Bottom), (ResizeEdges.Right | ResizeEdges.Bottom, HorizontalAlignment.Right, VerticalAlignment.Bottom) }) AddHandle(body, item, node, edges, horizontal, vertical);
        node.PreviewMouseRightButtonDown += (_, _) => Select(item, asset, true, true);
        node.PreviewMouseDown += (_, e) =>
        {
            if (e.ChangedButton != MouseButton.Left || asset.Kind != "Video") return;
            if (e.ClickCount == 2 && !Interactive(e.OriginalSource as DependencyObject)) { new MediaWindow(store, asset).Show(); e.Handled = true; return; }
            Select(item, asset, false, true);
        };
        node.ContextMenu = Operations(); node.ContextMenuOpening += (_, _) => node.ContextMenu = Operations(); return node;
    }
    static bool Interactive(DependencyObject? child)
    {
        while (child != null) { if (child is ButtonBase or ScrubBar or Thumb) return true; child = child is System.Windows.Media.Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(child) : LogicalTreeHelper.GetParent(child); } return false;
    }
    void AddHandle(Grid body, BoardItem item, Border node, ResizeEdges edges, HorizontalAlignment horizontal, VerticalAlignment vertical)
    {
        bool corner = horizontal != HorizontalAlignment.Stretch && vertical != VerticalAlignment.Stretch;
        var handle = new Thumb { HorizontalAlignment = horizontal, VerticalAlignment = vertical, Width = horizontal == HorizontalAlignment.Stretch ? double.NaN : corner ? 12 : 7, Height = vertical == VerticalAlignment.Stretch ? double.NaN : corner ? 12 : 7, Cursor = corner ? (edges == (ResizeEdges.Left | ResizeEdges.Top) || edges == (ResizeEdges.Right | ResizeEdges.Bottom) ? Cursors.SizeNWSE : Cursors.SizeNESW) : horizontal == HorizontalAlignment.Stretch ? Cursors.SizeNS : Cursors.SizeWE };
        var visual = new FrameworkElementFactory(typeof(Border)); visual.SetValue(Border.BackgroundProperty, corner ? new SolidColorBrush(Color.FromArgb(160, 143, 188, 143)) : Brushes.Transparent); handle.Template = new ControlTemplate(typeof(Thumb)) { VisualTree = visual }; Grid.SetRowSpan(handle, 2); body.Children.Add(handle);
        handle.DragStarted += (_, _) => { Select(item, store.Data.Assets.First(a => a.Id == item.AssetId), true, true); start = Mouse.GetPosition(canvas); initialRect = RectFor(item); };
        handle.DragDelta += (_, _) =>
        {
            var p = Mouse.GetPosition(canvas); bool keep = item.KeepAspect || Keyboard.Modifiers.HasFlag(ModifierKeys.Shift); var rect = BoardGeometry.Resize(initialRect, p.X - start.X, p.Y - start.Y, edges, keep);
            ClearGuides(); if (board.SnapEnabled && !Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) { var snap = BoardGeometry.ResizeSnap(initialRect, rect, edges, keep, nodes.Keys.Where(i => i != item).Select(RectFor).ToList(), 8 / scale.ScaleX); rect = snap.Bounds; DrawGuides(snap.Guides); }
            SetRect(item, rect); ApplyGeometry(item, node); Changed();
        };
        handle.DragCompleted += (_, _) => { ClearGuides(); Changed(); };
    }
    void WireDrag(FrameworkElement surface, BoardItem item, Asset asset, Border node)
    {
        surface.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ClickCount == 2) { new MediaWindow(store, asset).Show(); e.Handled = true; return; }
            Select(item, asset, true, false); start = e.GetPosition(canvas); dragOrigins.Clear(); foreach (var current in selected) dragOrigins[current] = RectFor(current);
            if (!selected.Contains(item)) { e.Handled = true; return; }
            board.Items.Remove(item); board.Items.Add(item); Reload(); surface.CaptureMouse(); e.Handled = true;
        };
        surface.MouseMove += (_, e) =>
        {
            if (!surface.IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed || dragOrigins.Count == 0) return;
            var p = e.GetPosition(canvas); var initial = BoardGeometry.Bounds(dragOrigins.Values); var group = new Rect(Math.Max(0, initial.X + p.X - start.X), Math.Max(0, initial.Y + p.Y - start.Y), initial.Width, initial.Height);
            ClearGuides(); if (board.SnapEnabled && !Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) { var snap = BoardGeometry.Move(group, nodes.Keys.Where(i => !dragOrigins.ContainsKey(i)).Select(RectFor).ToList(), 8 / scale.ScaleX); group = snap.Bounds; DrawGuides(snap.Guides); }
            foreach (var pair in dragOrigins) { pair.Key.X = pair.Value.X + group.X - initial.X; pair.Key.Y = pair.Value.Y + group.Y - initial.Y; ApplyGeometry(pair.Key, nodes[pair.Key]); } Changed();
        };
        surface.MouseLeftButtonUp += (_, e) => { if (!surface.IsMouseCaptured) return; surface.ReleaseMouseCapture(); ClearGuides(); Changed(); e.Handled = true; };
    }
    void Select(BoardItem item, Asset asset, bool focus, bool preserve)
    {
        bool additive = Keyboard.Modifiers.HasFlag(ModifierKeys.Control) || Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        if (additive && !preserve && selected.Contains(item)) selected.Remove(item); else { if (!additive && !selected.Contains(item)) selected.Clear(); selected.Add(item); }
        primary = selected.Contains(item) ? item : selected.LastOrDefault(); Highlight(); if (selected.Count == 1) AssetSelected?.Invoke(asset); if (focus) Focus();
    }
    void Highlight() { foreach (var pair in nodes) pair.Value.BorderBrush = selected.Contains(pair.Key) ? Brushes.DarkSeaGreen : Brushes.Transparent; selectionText.Text = selected.Count > 0 ? $"{selected.Count} 项" : ""; }
    void SetMarquee(Rect bounds) { Canvas.SetLeft(marquee, bounds.X); Canvas.SetTop(marquee, bounds.Y); marquee.Width = bounds.Width; marquee.Height = bounds.Height; marquee.StrokeThickness = 1 / scale.ScaleX; }
    static Rect RectFor(BoardItem item) => new(item.X, item.Y, item.Width, Math.Max(84, item.Height));
    static void SetRect(BoardItem item, Rect rect) { item.X = rect.X; item.Y = rect.Y; item.Width = rect.Width; item.Height = rect.Height; }
    static void ApplyGeometry(BoardItem item, Border node) { node.Width = item.Width; node.Height = Math.Max(84, item.Height); Canvas.SetLeft(node, item.X); Canvas.SetTop(node, item.Y); }
    void DrawGuides(IReadOnlyList<SnapGuide> lines)
    {
        foreach (var guide in lines) { var line = new Line { X1 = guide.Vertical ? guide.Position : 0, X2 = guide.Vertical ? guide.Position : canvas.Width, Y1 = guide.Vertical ? 0 : guide.Position, Y2 = guide.Vertical ? canvas.Height : guide.Position, Stroke = Brushes.LightSkyBlue, StrokeThickness = 1 / scale.ScaleX, StrokeDashArray = new DoubleCollection { 4, 3 }, IsHitTestVisible = false }; guides.Add(line); canvas.Children.Add(line); Panel.SetZIndex(line, int.MaxValue - 1); }
    }
    void ClearGuides() { foreach (var line in guides) canvas.Children.Remove(line); guides.Clear(); }
    void ApplyGrid(bool show)
    {
        var group = new DrawingGroup(); group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(27, 33, 35)), null, new RectangleGeometry(new Rect(0, 0, 24, 24)))); if (show) group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(68, 76, 75)), null, new EllipseGeometry(new Point(12, 12), .8, .8)));
        decoration.Background = new DrawingBrush(group) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 24, 24), ViewportUnits = BrushMappingMode.Absolute, Stretch = Stretch.None };
    }
    void SetZoom(double value) { scale.ScaleX = scale.ScaleY = Math.Clamp(value, .08, 4); zoom.Text = $"{scale.ScaleX:P0}"; }
    void Fit() { var items = nodes.Keys.ToList(); if (items.Count == 0) return; var rect = BoardGeometry.Bounds(items.Select(RectFor)); SetZoom(Math.Min((viewport.ActualWidth - 50) / (rect.Width + 40), (viewport.ActualHeight - 50) / (rect.Height + 40))); viewport.UpdateLayout(); viewport.ScrollToHorizontalOffset(Math.Max(0, rect.X - 20) * scale.ScaleX); viewport.ScrollToVerticalOffset(Math.Max(0, rect.Y - 20) * scale.ScaleY); }
    void Remove() { foreach (var item in selected.ToList()) board.Items.Remove(item); selected.Clear(); primary = null; Reload(); Changed(); }
    void Changed() { dirty = true; timer.Stop(); timer.Start(); store.NotifyBoardChanged(this); }
    bool Save() { if (!dirty) return true; try { store.Save(); dirty = false; return true; } catch (Exception ex) { MessageBox.Show("白板保存失败：" + ex.Message); return false; } }
    public bool Flush() { timer.Stop(); return Save(); }
    public void Dispose() { if (disposed) return; Flush(); disposed = true; store.BoardChanged -= OnBoardChanged; foreach (var player in players.Values) player.Dispose(); players.Clear(); nodes.Clear(); }
}
