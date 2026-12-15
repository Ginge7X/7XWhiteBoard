using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using static ReferenceDesk.DeskIcons;
namespace ReferenceDesk;
public sealed partial class BoardView : UserControl, IDisposable
{
    readonly LibraryStore store; readonly Board board;
    readonly Canvas canvas = new() { Background = Brushes.Transparent };
    readonly Border decoration = new();
    readonly Grid viewport = new() { ClipToBounds = true, Background = Brushes.Transparent };
    readonly ScaleTransform scale = new(1, 1);
    readonly TranslateTransform translation = new();
    readonly BoardHistory history;
    bool gesture;
    bool autoFit=true;
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(450) };
    readonly TextBlock zoom = new() { Margin = new Thickness(8), VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock selectionText = new() { Margin = new Thickness(8), VerticalAlignment = VerticalAlignment.Center };
    readonly Button snapToggle;
    readonly Button undo,redo;
    readonly TextBlock boardName = new() { Margin=new Thickness(12,0,4,0), TextTrimming=TextTrimming.CharacterEllipsis, VerticalAlignment=VerticalAlignment.Center };
    readonly Dictionary<BoardItem, Border> nodes = [];
    readonly Dictionary<BoardItem, VideoPlayerControl> players = [];
    readonly HashSet<BoardItem> selected = [];
    readonly List<Line> guides = [];
    readonly Rectangle marquee = new() { Fill = new SolidColorBrush(Color.FromArgb(35, 180, 210, 160)), Stroke = Brushes.LightSkyBlue, Visibility = Visibility.Collapsed, IsHitTestVisible = false };
    readonly Dictionary<BoardItem, Rect> dragOrigins = [];
    HashSet<BoardItem> marqueeBase = [];
    BoardItem? primary; Point start, panStart, marqueeStart; Rect initialRect;
    double panX, panY; bool panning, selecting, dirty, disposed;
    public event Action<Asset>? AssetSelected;
    public Board Board => board;
    public BoardView(LibraryStore store, Board board, Action? addSelected=null, Action<bool>? openFloating=null)
    {
        this.store = store; this.board = board; Focusable = true;
        InputMethod.SetIsInputMethodEnabled(this, false);
        var root = new DockPanel(); Content = root;
        var top=new DockPanel { Background=BrushFor("#29292B"), LastChildFill=true };
        DockPanel.SetDock(top,Dock.Top); root.Children.Add(top);
        var tools=new WrapPanel { HorizontalAlignment=HorizontalAlignment.Right, Margin=new Thickness(2,6,6,6) };
        top.Children.Add(boardName); top.Children.Add(tools);
        top.SizeChanged+=(_,_)=>boardName.Width=Math.Clamp(top.ActualWidth-390,56,220);
        void Divider() => tools.Children.Add(new Border { Height=16, Width=1, Background=BrushFor("#454548"), Margin=new Thickness(4,7,4,7) });
        if(addSelected!=null) tools.Children.Add(Tool("add","加入素材列表选中项",(_,_)=>addSelected()));
        tools.Children.Add(Tool("text","添加文本 · T",(_,_)=>InsertText(false)));
        tools.Children.Add(Tool("note","添加便签 · N",(_,_)=>InsertText(true)));
        snapToggle=Tool("snap","自动对齐与尺寸吸附",(_,_)=>ToggleSnap(!board.SnapEnabled));
        tools.Children.Add(snapToggle);
        undo=Tool("undo","撤销 · Ctrl+Z",(_,_)=>Undo());
        redo=Tool("redo","重做 · Ctrl+Y",(_,_)=>Redo());
        tools.Children.Add(undo); tools.Children.Add(redo);
        Divider();
        tools.Children.Add(Tool("save","保存白板文件 · Ctrl+S",(_,_)=>SavePackageRequested?.Invoke(false)));
        tools.Children.Add(Tool("more","更多操作与排列", (o,_)=>{
            contextPoint=WorldCenter();
            var menu=Operations(); menu.PlacementTarget=(Button)o; menu.Placement=PlacementMode.Bottom; menu.IsOpen=true;
        }));
        var corner=new StackPanel { Orientation=Orientation.Horizontal, Margin=new Thickness(8,3,8,3), HorizontalAlignment=HorizontalAlignment.Right };
        DockPanel.SetDock(corner,Dock.Bottom); root.Children.Add(corner);
        corner.Children.Add(selectionText);
        bool showGrid=true;
        var grid=Tool("全部素材","显示或隐藏点阵", (o,_)=>{ showGrid=!showGrid; Active((Button)o,showGrid); ApplyGrid(showGrid); });
        Active(grid,true); ApplyGrid(true); corner.Children.Add(grid);
        corner.Children.Add(Tool("minus","缩小",(_,_)=>SetZoom(scale.ScaleX/1.2)));
        corner.Children.Add(zoom);
        corner.Children.Add(Tool("add","放大",(_,_)=>SetZoom(scale.ScaleX*1.2)));
        corner.Children.Add(Tool("fit","适合窗口",(_,_)=>Fit()));
        corner.ToolTip="左键框选 · 中键平移 · Ctrl+C 复制组合图";
        var transforms = new TransformGroup(); transforms.Children.Add(scale); transforms.Children.Add(translation); canvas.RenderTransform = transforms; viewport.Children.Add(canvas); decoration.Child = viewport; root.Children.Add(decoration);
        canvas.Children.Add(marquee); Panel.SetZIndex(marquee, int.MaxValue);
        viewport.PreviewMouseWheel += (_, e) => { autoFit=false; var mouse = e.GetPosition(canvas); var hovered = board.Items.LastOrDefault(i => nodes.ContainsKey(i) && RectFor(i).Contains(mouse)); var target = hovered ?? primary; var center = target == null ? mouse : Center(RectFor(target)); ZoomAt(scale.ScaleX * (e.Delta > 0 ? 1.12 : 1 / 1.12), center); e.Handled = true; };
        viewport.PreviewMouseDown += (_, e) => { if (e.ChangedButton != MouseButton.Middle) return; autoFit=false; panning = true; panStart = e.GetPosition(viewport); panX = translation.X; panY = translation.Y; viewport.CaptureMouse(); e.Handled = true; };
        viewport.PreviewMouseMove += (_, e) => { if (!panning) return; var p = e.GetPosition(viewport); translation.X = panX + p.X - panStart.X; translation.Y = panY + p.Y - panStart.Y; };
        viewport.PreviewMouseUp += (_, e) => { if (e.ChangedButton == MouseButton.Middle && panning) { panning = false; viewport.ReleaseMouseCapture(); e.Handled = true; } };
        viewport.MouseLeftButtonDown += (_, e) => { if (!ReferenceEquals(e.OriginalSource, canvas) && !ReferenceEquals(e.OriginalSource, viewport)) return; Focus(); selecting = true; marqueeStart = e.GetPosition(canvas); marqueeBase = Keyboard.Modifiers.HasFlag(ModifierKeys.Control) ? selected.ToHashSet() : []; if (marqueeBase.Count == 0) selected.Clear(); marquee.Visibility = Visibility.Visible; SetMarquee(new Rect(marqueeStart, marqueeStart)); viewport.CaptureMouse(); Highlight(); e.Handled = true; };
        viewport.MouseMove += (_, e) => { if (!selecting) return; var box = new Rect(marqueeStart, e.GetPosition(canvas)); SetMarquee(box); selected.Clear(); selected.UnionWith(marqueeBase); foreach (var item in nodes.Keys.Where(i => box.IntersectsWith(RectFor(i)))) selected.Add(item); primary = selected.LastOrDefault(); Highlight(); e.Handled = true; };
        viewport.MouseLeftButtonUp += (_, e) => { if (!selecting) return; selecting = false; marquee.Visibility = Visibility.Collapsed; viewport.ReleaseMouseCapture(); e.Handled = true; };
        viewport.LostMouseCapture += (_, _) => { if (selecting && !viewport.IsMouseCaptured) { selecting = false; marquee.Visibility = Visibility.Collapsed; } };
        viewport.ContextMenu = Operations(); viewport.ContextMenuOpening += (_, e) => { if (ReferenceEquals(e.Source, viewport)) { contextPoint = Mouse.GetPosition(canvas); viewport.ContextMenu = Operations(); } };
        KeyDown += (_, e) => { if (Keyboard.FocusedElement is TextBox) return; if (e.Key == Key.Delete) { Remove(); e.Handled = true; } if (e.Key == Key.A && Keyboard.Modifiers == ModifierKeys.Control) { selected.UnionWith(nodes.Keys); primary = selected.LastOrDefault(); Highlight(); e.Handled = true; } };
        timer.Tick += (_, _) => { timer.Stop(); Save(); }; store.BoardChanged += OnBoardChanged;
        AllowDrop = true; DragOver += (_, e) => { e.Effects = e.Data.GetDataPresent("ReferenceDesk.Assets") || e.Data.GetDataPresent(DataFormats.FileDrop) || e.Data.GetDataPresent(DataFormats.Bitmap) || e.Data.GetDataPresent("PNG") ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; };
        Drop += async (_, e) => { var point = e.GetPosition(canvas); e.Handled = true; if (e.Data.GetData("ReferenceDesk.Assets") is string[] ids) AddAssets(ids, point); else await PasteData(e.Data, point); };
        ConfigurePreviews(); Reload(); history = store.History(board); ConfigureActions(tools);
        if(openFloating!=null) {
            Divider();
            tools.Children.Add(Tool("pin","独立悬浮白板",(_,_)=>openFloating(false)));
            tools.Children.Add(Tool("full","最大化白板",(_,_)=>openFloating(true)));
        }
        SetZoom(1); Loaded += (_, _) => Fit();
    }
    void ToggleSnap(bool value) { if (board.SnapEnabled == value) return; board.SnapEnabled = value; Active(snapToggle,value); ClearGuides(); Changed(); }
    IReadOnlyList<BoardItem> Targets() => board.Items.Where(i => nodes.ContainsKey(i) && selected.Contains(i)).ToList();
    ContextMenu Operations()
    {
        var menu = new ContextMenu(); var snap = new MenuItem { Header = "自动对齐与尺寸吸附", IsCheckable = true, IsChecked = board.SnapEnabled }; snap.Click += (_, _) => ToggleSnap(snap.IsChecked); menu.Items.Add(snap); menu.Items.Add(new Separator());
        var arrangement=new MenuItem {Header="排列"};menu.Items.Add(arrangement);
        foreach (var mode in new[] { "网格排列", "横向排列", "纵向排列" }) { var item = new MenuItem { Header = mode }; item.Click += (_, _) => { BoardLayout.Arrange(selected.Count > 0 ? Targets() : board.Items.Where(nodes.ContainsKey).ToList(), mode); Reload(); Changed(); }; arrangement.Items.Add(item); }
        var sizes=new MenuItem{Header="批量尺寸 / 匹配尺寸",IsEnabled=selected.Count>0};menu.Items.Add(sizes);
        foreach (var mode in new[] { "批量设置尺寸…", "匹配主选宽度", "匹配主选高度", "匹配主选宽高" }) { var item = new MenuItem { Header = mode }; item.Click += (_, _) => BatchSize(mode); sizes.Items.Add(item); }
        var ratio = new MenuItem { Header = "选中项锁定宽高比", IsCheckable = true, IsChecked = selected.Count > 0 && selected.All(i => i.KeepAspect), IsEnabled = selected.Count > 0 }; ratio.Click += (_, _) => { foreach (var i in selected) i.KeepAspect = ratio.IsChecked; Changed(); }; menu.Items.Add(ratio);
        var remove = new MenuItem { Header = "移除选中引用", IsEnabled = selected.Count > 0 }; remove.Click += (_, _) => Remove(); menu.Items.Add(remove); AddOperations(menu); return menu;
    }
    void BatchSize(string mode)
    {
        if (primary == null || selected.Count == 0) return; double width = primary.Width, height = primary.Height;
        if (mode == "批量设置尺寸…")
        {
            var value = MainWindow.Prompt("批量设置尺寸", "画布宽 × 高，例如 320x240"); if (value == null) return;
            var split = value.Split(new[] { 'x', 'X', '×', ',', '，', '*' }, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (split.Length != 2 || !double.TryParse(split[0], out width) || !double.TryParse(split[1], out height) || !double.IsFinite(width) || !double.IsFinite(height) || width < 90 || width > 3000 || height < 84 || height > 3000) { DeskDialog.Show("宽度范围 90–3000，高度范围 84–3000。"); return; }
        }
        foreach (var i in selected) { if (mode != "匹配主选高度") i.Width = width; if (mode != "匹配主选宽度") i.Height = height; }
        Reload(); Changed();
    }
    void OnBoardChanged(object? sender) { if (!disposed && !ReferenceEquals(sender, this)) Reload(); }
    public void AddAssets(IEnumerable<string> ids, Point? position = null)
    {
        var p = position ?? WorldCenter(); int index = 0;
        foreach (var id in ids) { if (!store.Data.Assets.Any(a => a.Id == id && a.DeletedAt == null)) continue; board.Items.Add(new BoardItem { AssetId = id, X = p.X + index % 4 * 310, Y = p.Y + index / 4 * 300 }); index++; }
        Reload(); Changed();
    }
    public void Reload()
    {
        if (disposed) return; var live = board.Items.Where(i => i.IsText || store.Data.Assets.Any(a => a.Id == i.AssetId && a.DeletedAt == null)).ToList();
        foreach (var item in nodes.Keys.Except(live).ToList()) { RemoveNode(item); selected.Remove(item); }
        foreach (var item in live)
        {
            var asset = store.Data.Assets.FirstOrDefault(a => a.Id == item.AssetId);
            if (!nodes.TryGetValue(item, out var node)) { node = item.IsText ? CreateTextNode(item) : CreateNode(item, asset!); nodes.Add(item, node); canvas.Children.Add(node); }
            ApplyGeometry(item, node); Panel.SetZIndex(node, board.Items.IndexOf(item));
            if (!item.IsText && node.Child is Grid body && body.Children[0] is TextBlock title) { title.Text = MediaKind.Of(asset!) + "  " + asset!.Name; title.ToolTip = asset.Name; }
            if (item.IsText) ApplyText(item, node);
        }
        if (primary != null && !nodes.ContainsKey(primary)) primary = selected.LastOrDefault(); boardName.Text=board.Name; boardName.ToolTip=board.Name; Active(snapToggle,board.SnapEnabled); Highlight();
        UpdateHistoryButtons();
        SchedulePreviews();
    }
    Border CreateNode(BoardItem item, Asset asset)
    {
        var node = new Border { BorderThickness = new Thickness(1), BorderBrush = Brushes.Transparent, Background = Brushes.Transparent };
        var body = new Grid { ClipToBounds = true }; body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(24) }); body.RowDefinitions.Add(new RowDefinition()); node.Child = body;
        var title = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, Padding = new Thickness(7, 3, 7, 3), FontSize = 10, Background = new SolidColorBrush(Color.FromRgb(44, 46, 54)), Cursor = Cursors.SizeAll }; body.Children.Add(title);
        FrameworkElement media;
        if (asset.Kind == "Video") { var player = new VideoPlayerControl(store, asset, item.Playback, hoverControls: true); players.Add(item, player); media = player; if (item.Height <= 0) item.Height = item.Width * .5625 + 24; }
        else
        {
            var image = new Image { Stretch = Stretch.Fill };
            var surface = new Grid { Background = Brushes.Transparent, Cursor = Cursors.SizeAll };
            surface.Children.Add(image);
            picturePreviews[item] = new LodPreview(image);
            pictureAssets[item] = asset;
            if (item.Height <= 0) { item.Height = 210; pendingAspect.Add(item); }
            if (MediaKind.Of(asset) == "GIF")
            {
                var animation = new GifImage(store.PathFor(asset), 768) { Stretch = Stretch.Fill, IsHitTestVisible = false };
                surface.Children.Add(animation);
                surface.MouseEnter += (_, _) => animation.Activate();
                surface.MouseLeave += (_, _) => animation.Dispose();
            }
            media = surface;
            WireDrag(surface, item, asset, node);
        }
        Grid.SetRow(media, 1); body.Children.Add(media); WireDrag(title, item, asset, node);
        AddHandle(body, item, node, ResizeEdges.Left, HorizontalAlignment.Left, VerticalAlignment.Stretch); AddHandle(body, item, node, ResizeEdges.Right, HorizontalAlignment.Right, VerticalAlignment.Stretch);
        AddHandle(body, item, node, ResizeEdges.Top, HorizontalAlignment.Stretch, VerticalAlignment.Top); AddHandle(body, item, node, ResizeEdges.Bottom, HorizontalAlignment.Stretch, VerticalAlignment.Bottom);
        foreach (var (edges, horizontal, vertical) in new[] { (ResizeEdges.Left | ResizeEdges.Top, HorizontalAlignment.Left, VerticalAlignment.Top), (ResizeEdges.Right | ResizeEdges.Top, HorizontalAlignment.Right, VerticalAlignment.Top), (ResizeEdges.Left | ResizeEdges.Bottom, HorizontalAlignment.Left, VerticalAlignment.Bottom), (ResizeEdges.Right | ResizeEdges.Bottom, HorizontalAlignment.Right, VerticalAlignment.Bottom) }) AddHandle(body, item, node, edges, horizontal, vertical);
        node.MouseEnter+=(_,_)=>UpdateChrome(item,node);
        node.MouseLeave+=(_,_)=>UpdateChrome(item,node);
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
        var handle = new Thumb { HorizontalAlignment = horizontal, VerticalAlignment = vertical, Width = horizontal == HorizontalAlignment.Stretch ? double.NaN : corner ? 8 : 7, Height = vertical == VerticalAlignment.Stretch ? double.NaN : corner ? 8 : 7, Cursor = corner ? (edges == (ResizeEdges.Left | ResizeEdges.Top) || edges == (ResizeEdges.Right | ResizeEdges.Bottom) ? Cursors.SizeNWSE : Cursors.SizeNESW) : horizontal == HorizontalAlignment.Stretch ? Cursors.SizeNS : Cursors.SizeWE };
        var visual = new FrameworkElementFactory(typeof(Border)); visual.SetValue(Border.BackgroundProperty, corner ? new SolidColorBrush(Color.FromArgb(110, 166, 174, 217)) : Brushes.Transparent); handle.Template = new ControlTemplate(typeof(Thumb)) { VisualTree = visual }; Grid.SetRowSpan(handle, 2); body.Children.Add(handle);
        handle.DragStarted += (_, _) => { gesture = true; Select(item, store.Data.Assets.FirstOrDefault(a => a.Id == item.AssetId), true, true); start = Mouse.GetPosition(canvas); initialRect = RectFor(item); };
        handle.DragDelta += (_, _) =>
        {
            var p = Mouse.GetPosition(canvas); bool keep = item.KeepAspect || Keyboard.Modifiers.HasFlag(ModifierKeys.Shift); var rect = BoardGeometry.Resize(initialRect, p.X - start.X, p.Y - start.Y, edges, keep, item.IsText ? 36 : 84);
            ClearGuides(); if (board.SnapEnabled && !Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) { var snap = BoardGeometry.ResizeSnap(initialRect, rect, edges, keep, nodes.Keys.Where(i => i != item).Select(RectFor).ToList(), 8 / scale.ScaleX, item.IsText ? 36 : 84); rect = snap.Bounds; DrawGuides(snap.Guides); }
            SetRect(item, rect); ApplyGeometry(item, node); Changed();
        };
        handle.DragCompleted += (_, _) => { gesture = false; ClearGuides(); Changed(); };
    }
    void WireDrag(FrameworkElement surface, BoardItem item, Asset? asset, Border node)
    {
        surface.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ClickCount == 2) { if (item.IsText) EditText(item); else new MediaWindow(store, asset!).Show(); e.Handled = true; return; }
            Select(item, asset, true, false); start = e.GetPosition(canvas); dragOrigins.Clear(); foreach (var current in selected) dragOrigins[current] = RectFor(current);
            if (!selected.Contains(item)) { e.Handled = true; return; }
            gesture = true; board.Items.Remove(item); board.Items.Add(item); Reload(); surface.CaptureMouse(); e.Handled = true;
        };
        surface.MouseMove += (_, e) =>
        {
            if (!surface.IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed || dragOrigins.Count == 0) return;
            var p = e.GetPosition(canvas); var initial = BoardGeometry.Bounds(dragOrigins.Values); var group = new Rect(initial.X + p.X - start.X, initial.Y + p.Y - start.Y, initial.Width, initial.Height);
            ClearGuides(); if (board.SnapEnabled && !Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) { var snap = BoardGeometry.Move(group, nodes.Keys.Where(i => !dragOrigins.ContainsKey(i)).Select(RectFor).ToList(), 8 / scale.ScaleX); group = snap.Bounds; DrawGuides(snap.Guides); }
            foreach (var pair in dragOrigins) { pair.Key.X = pair.Value.X + group.X - initial.X; pair.Key.Y = pair.Value.Y + group.Y - initial.Y; ApplyGeometry(pair.Key, nodes[pair.Key]); } Changed();
        };
        surface.MouseLeftButtonUp += (_, e) => { if (!surface.IsMouseCaptured) return; surface.ReleaseMouseCapture(); gesture = false; ClearGuides(); Changed(); e.Handled = true; };
        surface.LostMouseCapture += (_, _) => { if (gesture && !surface.IsMouseCaptured) { gesture=false;ClearGuides();Changed(); } };
    }
    void Select(BoardItem item, Asset? asset, bool focus, bool preserve)
    {
        bool additive = Keyboard.Modifiers.HasFlag(ModifierKeys.Control) || Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        if (additive && !preserve && selected.Contains(item)) selected.Remove(item); else { if (!additive && !selected.Contains(item)) selected.Clear(); selected.Add(item); }
        primary = selected.Contains(item) ? item : selected.LastOrDefault(); Highlight(); if (selected.Count == 1 && asset != null) AssetSelected?.Invoke(asset); if (focus) Focus();
    }
    void UpdateChrome(BoardItem item,Border node)
    {
        bool active=selected.Contains(item);
        node.BorderBrush=active ? Brushes.LightSteelBlue : Brushes.Transparent;
        if(node.Child is not Grid body) return;
        double opacity=active || node.IsMouseOver ? 1 : 0;
        if(!item.IsText) body.Children[0].Opacity=opacity;
        foreach(var child in body.Children) if(child is Thumb handle) handle.Opacity=opacity;
    }
    void Highlight() { foreach (var pair in nodes) UpdateChrome(pair.Key,pair.Value); selectionText.Text = selected.Count > 0 ? $"{selected.Count} 项" : ""; UpdateGroupHandles(); }
    void SetMarquee(Rect bounds) { Canvas.SetLeft(marquee, bounds.X); Canvas.SetTop(marquee, bounds.Y); marquee.Width = bounds.Width; marquee.Height = bounds.Height; marquee.StrokeThickness = 1 / scale.ScaleX; }
    static Rect RectFor(BoardItem item) => new(item.X, item.Y, item.Width, Math.Max(item.IsText ? 36 : 84, item.Height));
    static void SetRect(BoardItem item, Rect rect) { item.X = rect.X; item.Y = rect.Y; item.Width = rect.Width; item.Height = rect.Height; }
    static void ApplyGeometry(BoardItem item, Border node) { node.Width = item.Width; node.Height = Math.Max(item.IsText ? 36 : 84, item.Height); Canvas.SetLeft(node, item.X); Canvas.SetTop(node, item.Y); }
    void DrawGuides(IReadOnlyList<SnapGuide> lines)
    {
        double left=-translation.X/scale.ScaleX,top=-translation.Y/scale.ScaleY,right=(viewport.ActualWidth-translation.X)/scale.ScaleX,bottom=(viewport.ActualHeight-translation.Y)/scale.ScaleY;
        foreach (var guide in lines) { var line = new Line { X1 = guide.Vertical ? guide.Position : left, X2 = guide.Vertical ? guide.Position : right, Y1 = guide.Vertical ? top : guide.Position, Y2 = guide.Vertical ? bottom : guide.Position, Stroke = Brushes.LightSkyBlue, StrokeThickness = 1 / scale.ScaleX, StrokeDashArray = new DoubleCollection { 4, 3 }, IsHitTestVisible = false }; guides.Add(line); canvas.Children.Add(line); Panel.SetZIndex(line, int.MaxValue - 1); }
    }
    void ClearGuides() { foreach (var line in guides) canvas.Children.Remove(line); guides.Clear(); }
    void ApplyGrid(bool show)
    {
        var group = new DrawingGroup(); group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(30, 30, 32)), null, new RectangleGeometry(new Rect(0, 0, 24, 24)))); if (show) group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(65, 65, 68)), null, new EllipseGeometry(new Point(12, 12), .8, .8)));
        decoration.Background = new DrawingBrush(group) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 24, 24), ViewportUnits = BrushMappingMode.Absolute, Stretch = Stretch.None };
    }
    void SetZoom(double value) { autoFit=false; ZoomAt(value, primary == null ? WorldCenter() : Center(RectFor(primary))); }
    static Point Center(Rect rect) => new(rect.X+rect.Width/2, rect.Y+rect.Height/2);
    Point WorldCenter() => new((viewport.ActualWidth/2-translation.X)/scale.ScaleX,(viewport.ActualHeight/2-translation.Y)/scale.ScaleY);
    void ZoomAt(double value, Point anchor) { double next=Math.Clamp(value,.01,12), previous=scale.ScaleX; translation.X += anchor.X*(previous-next);translation.Y += anchor.Y*(previous-next);scale.ScaleX=scale.ScaleY=next;zoom.Text=$"{next:P0}"; UpdateGroupHandles(); }
    void Fit() { if (viewport.ActualWidth <= 0 || viewport.ActualHeight <= 0) return; autoFit=true; var items = nodes.Keys.ToList(); if(items.Count==0){scale.ScaleX=scale.ScaleY=1;translation.X=viewport.ActualWidth/2;translation.Y=viewport.ActualHeight/2;return;} var rect = BoardGeometry.Bounds(items.Select(RectFor)); ZoomAt(Math.Min(1,Math.Min((viewport.ActualWidth-60)/(rect.Width+40),(viewport.ActualHeight-60)/(rect.Height+40))),Center(rect)); translation.X=viewport.ActualWidth/2-(rect.X+rect.Width/2)*scale.ScaleX;translation.Y=viewport.ActualHeight/2-(rect.Y+rect.Height/2)*scale.ScaleY; }
    void Remove() { foreach (var item in selected.ToList()) board.Items.Remove(item); selected.Clear(); primary = null; Reload(); Changed(); }
    void Changed() { autoFit=false; if (!gesture) history.Record(); dirty = true; timer.Stop(); timer.Start(); UpdateHistoryButtons(); UpdateGroupHandles(); SchedulePreviews(); store.NotifyBoardChanged(this); }
    bool Save() { if (!dirty) return true; try { store.Save(); dirty = false; return true; } catch (Exception ex) { DeskDialog.Show("白板保存失败：" + ex.Message); return false; } }
    public bool Flush() { timer.Stop(); return Save(); }
    public void Dispose() { if (disposed) return; Flush(); disposed = true; ReleasePreviews(); store.BoardChanged -= OnBoardChanged; store.MediaChanged -= ReloadMedia; foreach (var item in nodes.Keys.ToArray()) RemoveNode(item); }
}
