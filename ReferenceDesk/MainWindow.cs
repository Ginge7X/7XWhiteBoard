using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace ReferenceDesk;
public sealed partial class MainWindow : Window
{
    readonly LibraryStore store;
    readonly TextBox search = new(), name = new(), category = new(), tags = new(), notes = new();
    readonly CheckBox favorite = new() { Content = "收藏素材" };
    readonly ListBox categories = new(), assets = new() { SelectionMode = SelectionMode.Extended };
    readonly ListBox boardList = new() { DisplayMemberPath = "Name", MaxHeight = 190 };
    readonly StackPanel tagList = new();
    readonly Image preview = new() { Height = 175, Stretch = Stretch.Uniform, Margin = new Thickness(8) };
    readonly WrapPanel keyframes = new();
    readonly TextBox info = new() { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8), Padding = new Thickness(0), BorderThickness = new Thickness(0), Background = Brushes.Transparent, Foreground = Brushes.DarkGray };
    readonly TextBlock status = new() { Margin = new Thickness(14, 8, 14, 8), Foreground = Brushes.DarkSeaGreen };
    readonly TextBlock heading = new() { Text = "全部素材", FontSize = 24, FontWeight = FontWeights.SemiBold, Margin = new Thickness(8, 12, 8, 4) };
    readonly Grid workspace = new();
    readonly ContentControl boardHost = new();
    readonly Dictionary<Board, BoardWindow> openBoards = [];
    BoardView? embedded;
    Asset? selectedAsset;
    string filterMode = "全部素材", categoryFilter = "", tagFilter = "";
    bool refreshing, importing;
    Point dragStart;
    double thumbWidth = 130;
    int focusedColumn = -1;
    GridLength[]? savedWidths;
    WindowState savedState;
    public MainWindow(LibraryStore store)
    {
        this.store = store;
        Title = "ReferenceDesk · " + Path.GetFileName(store.Root) + " · 0.3.0";
        Width = Math.Min(1550, SystemParameters.WorkArea.Width - 40); Height = Math.Min(930, SystemParameters.WorkArea.Height - 40); MinWidth = 1050; MinHeight = 640;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var root = new DockPanel(); Content = root;
        var header = new DockPanel { Margin = new Thickness(12, 8, 12, 8) }; DockPanel.SetDock(header, Dock.Top); root.Children.Add(header);
        header.Children.Add(new TextBlock { Text = "R·   Reference Desk", FontSize = 18, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 20, 0) });
        var actions = new StackPanel { Orientation = Orientation.Horizontal }; DockPanel.SetDock(actions, Dock.Right); header.Children.Add(actions);
        actions.Children.Add(Button("关于", (_, _) => ShowAbout()));
        actions.Children.Add(Button("切换素材库", (_, _) => SwitchLibrary()));
        actions.Children.Add(Button("导入文件夹", (_, _) => { var d = new OpenFolderDialog(); if (d.ShowDialog() == true) _ = ImportPaths([d.FolderName]); }));
        var importButton = Button("＋ 导入素材", (_, _) => ImportPicker()); importButton.Background = Brush("#BACA9A"); importButton.Foreground = Brush("#192119"); actions.Children.Add(importButton);
        header.Children.Add(new TextBlock { Text = "本地创作空间  /  图片 · 视频 · 白板", Foreground = Brush("#849183"), VerticalAlignment = VerticalAlignment.Center });
        DockPanel.SetDock(status, Dock.Bottom); root.Children.Add(status);
        root.Children.Add(workspace);
        foreach (var width in new[] { new GridLength(185), new GridLength(5), new GridLength(350), new GridLength(5), new GridLength(1, GridUnitType.Star), new GridLength(5), new GridLength(255) }) workspace.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        workspace.ColumnDefinitions[0].MinWidth = 150; workspace.ColumnDefinitions[2].MinWidth = 240; workspace.ColumnDefinitions[4].MinWidth = 290; workspace.ColumnDefinitions[6].MinWidth = 220;
        foreach (int column in new[] { 1, 3, 5 }) Put(new GridSplitter(), column);
        var nav = new StackPanel { Margin = new Thickness(8), Background = Brush("#191F20") };
        Put(new ScrollViewer { Content = nav, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, 0);
        nav.Children.Add(new TextBlock { Text = "我的素材库", FontSize = 17, Margin = new Thickness(8, 10, 8, 4) });
        nav.Children.Add(new TextBlock { Text = store.Data.StorageMode == "Link" ? "引用原文件 · 路径不会迁移" : "复制入库 · 原素材保留", Foreground = Brush("#899684"), Margin = new Thickness(8, 0, 0, 12) });
        foreach (var mode in new[] { "全部素材", "图片", "视频", "★ 收藏", "未分类", "离线文件", "垃圾桶" }) nav.Children.Add(Button(mode, (_, _) => { filterMode = mode; categoryFilter = tagFilter = colorFilter = ""; RefreshAssets(); }));
        nav.Children.Add(Label("创作白板")); nav.Children.Add(boardList);
        boardList.SelectionChanged += (_, _) => { if (!refreshing) ShowBoard(); };
        nav.Children.Add(Button("＋ 新建白板", (_, _) => { var value = Prompt("新建白板", "白板名称"); if (string.IsNullOrWhiteSpace(value)) return; var board = new Board { Name = value }; store.Data.Boards.Add(board); Persist(); RefreshBoards(board); }));
        nav.Children.Add(Label("分类")); categories.MaxHeight = 200; nav.Children.Add(categories);
        categories.SelectionChanged += (_, _) => { if (refreshing || categories.SelectedItem is not string c) return; categoryFilter = c; tagFilter = ""; filterMode = "全部素材"; RefreshAssets(); };
        nav.Children.Add(Button("＋ 新建分类", (_, _) => { var value = Prompt("新建分类", "分类名称"); if (string.IsNullOrWhiteSpace(value)) return; if (!store.Data.Categories.Contains(value)) store.Data.Categories.Add(value); Persist(); RefreshCategories(); }));
        nav.Children.Add(Label("标签")); nav.Children.Add(Button("＋ 新建标签", (_, _) => AddTag())); nav.Children.Add(tagList);
        var listPanel = new DockPanel { Margin = new Thickness(8, 0, 8, 0) }; Put(listPanel, 2);
        var listTools = new StackPanel(); DockPanel.SetDock(listTools, Dock.Top); listPanel.Children.Add(listTools);
        listTools.Children.Add(heading);
        listTools.Children.Add(new TextBlock { Text = "收集此刻的画面，组成下一次创作。", Foreground = Brush("#899684"), Margin = new Thickness(8, 0, 8, 12) });
        search.ToolTip = "搜索名称、分类、标签、备注；空格分隔多个关键词"; search.TextChanged += (_, _) => RefreshAssets(); listTools.Children.Add(search);
        listTools.Children.Add(sort); listTools.Children.Add(ColorFilters());
        var listBar = new WrapPanel(); listBar.Children.Add(Button("素材列表最大化", (_, _) => ToggleFocus(2))); listBar.Children.Add(Button("批量编辑", (_, _) => EditSelected())); listBar.Children.Add(Button("恢复", (_, _) => RestoreSelected())); listTools.Children.Add(selectionCount);
        var slider = new Slider { Minimum = 100, Maximum = 240, Value = thumbWidth, Width = 100, Margin = new Thickness(10), ToolTip = "缩略图大小" };
        slider.ValueChanged += (_, _) => { thumbWidth = slider.Value; RefreshAssets(); }; listBar.Children.Add(slider); listTools.Children.Add(listBar);
        var factory = new FrameworkElementFactory(typeof(WrapPanel)); assets.ItemsPanel = new ItemsPanelTemplate(factory);
        assets.SelectionChanged += (_, _) => UpdateSelection();
        assets.MouseDoubleClick += (_, _) => { if (selectedAsset != null) new MediaWindow(store, selectedAsset).Show(); };
        assets.PreviewMouseDown += (_, e) =>
        {
            if (e.ChangedButton != MouseButton.Left) return;
            dragStart = e.GetPosition(assets); pendingSingleItem = null;
            dragSelectionSnapshot = null;
            if (Keyboard.Modifiers == ModifierKeys.None && assets.SelectedItems.Count > 1 && ItemsControl.ContainerFromElement(assets, e.OriginalSource as DependencyObject) is ListBoxItem item && item.IsSelected) { pendingSingleItem = item; dragSelectionSnapshot = SelectedAssets().Select(a => a.Id).ToHashSet(); e.Handled = true; }
            if (ItemsControl.ContainerFromElement(assets, e.OriginalSource as DependencyObject) is ListBoxItem) assets.CaptureMouse();
        };
        assets.PreviewMouseLeftButtonUp += (_, e) => { if (assets.IsMouseCaptured) assets.ReleaseMouseCapture(); dragSelectionSnapshot = null; if (pendingSingleItem == null) return; assets.SelectedItems.Clear(); pendingSingleItem.IsSelected = true; pendingSingleItem = null; e.Handled = true; };
        assets.MouseMove += (_, e) =>
        {
            if (draggingAssets || e.LeftButton != MouseButtonState.Pressed || (e.GetPosition(assets) - dragStart).Length < 8 || assets.SelectedItems.Count == 0) return;
            var ids = dragSelectionSnapshot?.ToArray() ?? SelectedAssets().Select(a => a.Id).ToArray();
            if (dragSelectionSnapshot != null)
            {
                rebuildingAssets = true;
                foreach (ListBoxItem item in assets.Items) item.IsSelected = dragSelectionSnapshot.Contains(((Asset)item.Tag).Id);
                rebuildingAssets = false; UpdateSelection();
            }
            draggingAssets = true;
            if (assets.IsMouseCaptured) assets.ReleaseMouseCapture();
            try { DragDrop.DoDragDrop(assets, new DataObject("ReferenceDesk.Assets", ids), DragDropEffects.Copy); }
            finally { pendingSingleItem = null; dragSelectionSnapshot = null; draggingAssets = false; }
        };
        listPanel.Children.Add(assets);
        var boardPanel = new DockPanel { Margin = new Thickness(4, 0, 4, 0) }; Put(boardPanel, 4);
        var boardTools = new WrapPanel(); DockPanel.SetDock(boardTools, Dock.Top); boardPanel.Children.Add(boardTools);
        boardTools.Children.Add(Button("＋ 加入选中素材", (_, _) => embedded?.AddAssets(SelectedAssets().Select(a => a.Id))));
        boardTools.Children.Add(Button("白板最大化", (_, _) => OpenFloating(true)));
        boardTools.Children.Add(Button("独立悬浮", (_, _) => OpenFloating()));
        boardPanel.Children.Add(boardHost);
        var details = new StackPanel { Margin = new Thickness(10, 0, 10, 0) }; Put(detailsContainer, 6); DockPanel.SetDock(toggleDetails, Dock.Top); detailsContainer.Children.Add(toggleDetails); detailsContainer.Children.Add(new ScrollViewer { Content = details, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        details.Children.Add(Label("素材详情")); details.Children.Add(preview); details.Children.Add(keyframes); details.Children.Add(new Expander { Header = "路径与文件信息", IsExpanded = true, Content = info, Margin = new Thickness(4) });
        details.Children.Add(Button("打开 / 播放", (_, _) => { if (selectedAsset != null) new MediaWindow(store, selectedAsset).Show(); }));
        var metadata = new StackPanel(); details.Children.Add(new Expander { Header = "编辑名称、分类与标签", IsExpanded = true, Content = metadata, Margin = new Thickness(4, 10, 4, 4) }); metadata.Children.Add(Label("名称")); metadata.Children.Add(name); metadata.Children.Add(Label("分类")); metadata.Children.Add(category);
        metadata.Children.Add(Label("标签（逗号分隔）")); metadata.Children.Add(tags); metadata.Children.Add(Label("备注"));
        notes.Height = 90; notes.AcceptsReturn = true; notes.TextWrapping = TextWrapping.Wrap; metadata.Children.Add(notes); metadata.Children.Add(favorite);
        details.Children.Add(Button("保存素材信息", (_, _) => SaveDetails()));
        details.Children.Add(Button("移入垃圾桶 / 移除登记", (_, _) => RemoveSelected()));
        AllowDrop = true;
        DragOver += (_, e) => { if (e.Handled) return; e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; };
        Drop += (_, e) => { if (!e.Handled && e.Data.GetData(DataFormats.FileDrop) is string[] paths) _ = ImportPaths(paths); e.Handled = true; };
        KeyDown += (_, e) => { if (e.Key == Key.Escape && focusedColumn != -1) ToggleFocus(focusedColumn); if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) search.Focus(); };
        Closing += (_, e) =>
        {
            if (importing) { e.Cancel = true; status.Text = "正在保存导入素材，请完成后再关闭。"; return; }
            if (embedded?.Flush() == false || !Persist()) { e.Cancel = true; return; }
            foreach (var window in openBoards.Values.ToArray()) { window.Close(); if (window.IsVisible) { e.Cancel = true; return; } }
            embedded?.Dispose();
        };
        ConfigureFeatures(); RefreshCategories(); RefreshBoards(); RefreshAssets();
    }
    void Put(UIElement child, int column) { Grid.SetColumn(child, column); workspace.Children.Add(child); }
    static SolidColorBrush Brush(string value) => (SolidColorBrush)new BrushConverter().ConvertFromString(value)!;
    public static Button Button(string text, RoutedEventHandler click) { var b = new Button { Content = text }; b.Click += click; return b; }
    static TextBlock Label(string text) => new() { Text = text, Margin = new Thickness(8, 16, 8, 6), Foreground = Brush("#8C9A85") };
    bool Persist()
    {
        try { store.Save(); return true; }
        catch (Exception ex) { MessageBox.Show(this, "保存失败，请检查目录权限或磁盘空间：\n" + ex.Message); return false; }
    }
    void ToggleFocus(int column)
    {
        if (focusedColumn == -1)
        {
            savedWidths = workspace.ColumnDefinitions.Select(c => c.Width).ToArray(); savedState = WindowState;
            focusedColumn = column; WindowState = WindowState.Maximized;
            for (int i = 0; i < 7; i++) { workspace.ColumnDefinitions[i].MinWidth = 0; workspace.ColumnDefinitions[i].Width = i == column ? new GridLength(1, GridUnitType.Star) : new GridLength(0); }
            foreach (UIElement child in workspace.Children) child.Visibility = Grid.GetColumn(child) == column ? Visibility.Visible : Visibility.Collapsed;
        }
        else
        {
            for (int i = 0; i < 7; i++) workspace.ColumnDefinitions[i].Width = savedWidths![i];
            workspace.ColumnDefinitions[0].MinWidth = 150; workspace.ColumnDefinitions[2].MinWidth = 240; workspace.ColumnDefinitions[4].MinWidth = 290; workspace.ColumnDefinitions[6].MinWidth = detailsCollapsed ? 44 : 220;
            foreach (UIElement child in workspace.Children) child.Visibility = Visibility.Visible;
            focusedColumn = -1; WindowState = savedState;
        }
    }
    void RefreshCategories()
    {
        refreshing = true; var old = categories.SelectedItem;
        categories.Items.Clear();
        foreach (var c in store.Data.Categories.Concat(store.Data.Assets.Select(a => a.Category)).Where(c => c.Length > 0).Distinct().Order()) categories.Items.Add(c);
        if (old != null) categories.SelectedItem = old;
        tagList.Children.Clear();
        foreach (var tag in store.Data.Tags.Concat(store.Data.Assets.Where(a => a.DeletedAt == null).SelectMany(a => BatchEditDialog.SplitTags(a.Tags))).Distinct().Order())
            tagList.Children.Add(TagButton(tag));
        refreshing = false; RefreshAssets();
    }
    void RefreshBoards(Board? board = null)
    {
        refreshing = true; board ??= boardList.SelectedItem as Board;
        boardList.ItemsSource = null; boardList.ItemsSource = store.Data.Boards; boardList.SelectedItem = board ?? store.Data.Boards.First();
        refreshing = false; ShowBoard();
    }
    void ShowBoard()
    {
        embedded?.Dispose(); embedded = null;
        if (boardList.SelectedItem is not Board board) return;
        embedded = new BoardView(store, board); embedded.AssetSelected += SelectFromBoard; boardHost.Content = embedded;
    }
    List<Asset> SelectedAssets() => assets.SelectedItems.Cast<ListBoxItem>().Select(i => (Asset)i.Tag).ToList();
    void RefreshAssets()
    {
        var selected = SelectedAssets().Select(a => a.Id).ToHashSet(); rebuildingAssets = true; assets.Items.Clear();
        var words = search.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        IEnumerable<Asset> list = sortOrder switch { 1 => store.Data.Assets.OrderBy(a => a.Imported), 2 => store.Data.Assets.OrderBy(a => a.Name), 3 => store.Data.Assets.OrderByDescending(a => a.Name), 4 => store.Data.Assets.OrderByDescending(a => a.Size), _ => store.Data.Assets.OrderByDescending(a => a.Imported) };
        foreach (var a in list)
        {
            if ((a.DeletedAt != null) != (filterMode == "垃圾桶")) continue;
            if (filterMode == "离线文件" && File.Exists(store.PathFor(a)) || colorFilter.Length > 0 && !a.Colors.Contains(colorFilter)) continue;
            if (filterMode == "★ 收藏" && !a.Favorite || filterMode == "图片" && a.Kind != "Image" || filterMode == "视频" && a.Kind != "Video" || filterMode == "未分类" && a.Category.Length > 0 || categoryFilter.Length > 0 && a.Category != categoryFilter || tagFilter.Length > 0 && !a.Tags.Split(new[] { ',', '，', ';', '；' }, StringSplitOptions.TrimEntries).Contains(tagFilter)) continue;
            if (!words.All(w => $"{a.Name} {a.Category} {a.Tags} {a.Notes}".Contains(w, StringComparison.OrdinalIgnoreCase))) continue;
            var card = new StackPanel { Width = thumbWidth };
            try { card.Children.Add(new Image { Source = LibraryStore.LoadImage(store.PreviewPath(a)), Height = thumbWidth * .75, Stretch = Stretch.Uniform }); }
            catch { card.Children.Add(new TextBlock { Text = a.Kind == "Video" ? "▶\n视频" : "◇\n预览不可用", Height = thumbWidth * .75, TextAlignment = TextAlignment.Center, Padding = new Thickness(0, 20, 0, 0), Foreground = Brush("#899684") }); }
            card.Children.Add(new TextBlock { Text = (a.Favorite ? "★ " : "") + a.Name, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(2, 8, 2, 2), ToolTip = a.Name });
            card.Children.Add(new TextBlock { Text = (a.Kind == "Video" ? "VIDEO" : Path.GetExtension(a.File).TrimStart('.').ToUpperInvariant()) + $"  ·  {a.Size / 1024.0:N0} KB", FontSize = 10, Foreground = Brush("#899684") });
            var item = new ListBoxItem { Content = card, Tag = a }; assets.Items.Add(item); item.IsSelected = selected.Contains(a.Id);
        }
        rebuildingAssets = false; UpdateSelection(); foreach (var pair in colorButtons) { pair.Value.BorderBrush = pair.Key == colorFilter ? Brushes.White : Brushes.Transparent; pair.Value.BorderThickness = new Thickness(2); }
        heading.Text = categoryFilter.Length > 0 ? categoryFilter : tagFilter.Length > 0 ? "# " + tagFilter : filterMode;
        status.Text = $"{assets.Items.Count} 项 / 共 {store.Data.Assets.Count} 项   ·   {(store.Data.StorageMode == "Link" ? "引用模式" : "复制模式")}   ·   {store.Root}";
    }
    void ShowDetails(Asset asset)
    {
        selectedAsset = asset;
        name.Text = asset.Name; category.Text = asset.Category; tags.Text = asset.Tags; notes.Text = asset.Notes; favorite.IsChecked = asset.Favorite;
        info.Text = $"{(asset.Kind == "Video" ? "视频" : "图片")} · {asset.Size / 1024.0:N0} KB\n{(asset.Linked ? "引用原文件" : "库内副本")}\n库路径：{store.Root}\n保存路径：{store.PathFor(asset)}\n原始路径：{(asset.OriginalPath.Length > 0 ? asset.OriginalPath : asset.Linked ? store.PathFor(asset) : "旧版未记录")}\n分类：{(asset.Category.Length > 0 ? asset.Category : "未分类")}\n标签：{asset.Tags}\n颜色：{string.Join("、", asset.Colors)}" + (asset.PreviewError.Length > 0 ? "\n" + asset.PreviewError : "");
        try { preview.Source = LibraryStore.LoadImage(store.PreviewPath(asset)); } catch { preview.Source = null; }
        keyframes.Children.Clear();
        if (asset.Kind == "Video")
        {
            for (int i = 0; i < 3; i++)
            {
                var path = i == 0 ? store.PreviewPath(asset) : Path.Combine(store.Root, "Previews", asset.Id + $"-{i}.png");
                try { keyframes.Children.Add(new Image { Source = LibraryStore.LoadImage(path, 160), Width = 65, Height = 50, Margin = new Thickness(3), ToolTip = new[] { "10%", "50%", "90%" }[i] + " 关键帧" }); } catch { }
            }
        }
    }
    void SaveDetails()
    {
        if (SelectedAssets().Count > 1) { EditSelected(); return; }
        if (selectedAsset is not Asset a || a.DeletedAt != null) return;
        a.Name = name.Text.Trim(); a.Category = category.Text.Trim(); a.Tags = tags.Text.Trim(); a.Notes = notes.Text; a.Favorite = favorite.IsChecked == true;
        Persist(); RefreshCategories(); store.NotifyBoardChanged(this); ShowDetails(a);
    }
    void ImportPicker()
    {
        var dialog = new OpenFileDialog { Multiselect = true, Filter = "图片与视频|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tif;*.tiff;*.webp;*.avif;*.heic;*.mp4;*.mov;*.m4v;*.avi;*.wmv;*.mkv;*.webm" };
        if (dialog.ShowDialog() == true) _ = ImportPaths(dialog.FileNames);
    }
    async Task ImportPaths(string[] paths, string? importCategory = null, string? importTag = null)
    {
        if (importing) return;
        int added = 0, skipped = 0; var errors = new List<string>(); var previews = new List<Asset>();
        importing = true; workspace.IsEnabled = false;
        try
        {
            var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
            var managedFolders = new[] { "Images", "Previews" }.Select(folder => Path.Combine(store.Root, folder) + Path.DirectorySeparatorChar).ToArray();
            var files = await Task.Run(() => paths.SelectMany(p => Directory.Exists(p) ? Directory.EnumerateFiles(p, "*", options) : [p])
                .Where(p => LibraryStore.Extensions.Contains(Path.GetExtension(p).ToLowerInvariant()))
                .Where(p => !managedFolders.Any(folder => Path.GetFullPath(p).StartsWith(folder, StringComparison.OrdinalIgnoreCase))).ToArray());
            for (int i = 0; i < files.Length; i++)
            {
                status.Text = $"正在导入 {i + 1}/{files.Length} · {Path.GetFileName(files[i])}";
                await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
                try
                {
                    var a = store.Import(files[i], importCategory ?? categoryFilter, out var duplicate);
                    var target = a ?? duplicate;
                    if (target != null && target.DeletedAt == null)
                    {
                        if (importCategory != null) target.Category = importCategory;
                        if (importTag != null) target.Tags = BatchEditDialog.JoinTags(target.Tags, importTag);
                    }
                    if (a == null) skipped++; else { added++; if (a.Kind == "Video") previews.Add(a); }
                }
                catch (Exception ex) { errors.Add(Path.GetFileName(files[i]) + ": " + ex.Message); }
                if (i % 20 == 19) store.Save();
            }
            store.Save();
            foreach (var video in previews)
            {
                status.Text = "正在提取视频 10% / 50% / 90% 关键帧 · " + video.Name;
                if (!await VideoPreview.Generate(store, video)) video.PreviewError = "系统解码器不支持此视频的预览；原文件已保留，可用外部播放器打开。"; else ColorIndex.Update(store, video);
            }
        }
        catch (Exception ex) { errors.Add(ex.Message); }
        finally { importing = false; workspace.IsEnabled = true; Persist(); RefreshCategories(); store.NotifyBoardChanged(this); }
        var warnings = store.Data.Assets.Count(a => a.PreviewError.Length > 0);
        MessageBox.Show(this, $"已导入 {added} 项，跳过重复 {skipped} 项。" + (warnings > 0 ? $"\n库内 {warnings} 项预览暂不可用，文件已保留。" : "") + (errors.Count > 0 ? "\n失败：\n" + string.Join("\n", errors.Take(8)) : ""), "导入完成");
    }
    void RemoveSelected()
    {
        var list = SelectedAssets(); if (list.Count == 0 && selectedAsset != null) list.Add(selectedAsset); if (list.Count == 0) return;
        if (filterMode != "垃圾桶")
        {
            try { store.Trash(list); RefreshCategories(); } catch (Exception ex) { MessageBox.Show(this, "保存失败：" + ex.Message); }
            return;
        }
        if (MessageBox.Show(this, $"永久移除 {list.Count} 项素材的登记？原文件及库内副本保留，但白板引用将清除。", "永久移除登记", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        foreach (var a in list) { store.Data.Assets.Remove(a); foreach (var b in store.Data.Boards) b.Items.RemoveAll(i => i.AssetId == a.Id); }
        Persist(); store.NotifyBoardChanged(this); RefreshCategories();
    }
    void OpenFloating(bool maximize = false)
    {
        if (boardList.SelectedItem is not Board board) return;
        embedded?.Flush();
        if (!openBoards.TryGetValue(board, out var window))
        {
            window = new BoardWindow(store, board); openBoards.Add(board, window); window.View.AssetSelected += SelectFromBoard; window.Closed += (_, _) => openBoards.Remove(board);
        }
        window.Present(maximize);
    }
    void SwitchLibrary()
    {
        if (importing || !Persist()) return;
        if (MessageBox.Show(this, "保存并关闭当前素材库，重新选择库路径？", "切换素材库", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        var executable = Environment.ProcessPath;
        Close();
        if (!IsVisible && executable != null) System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(executable, "--choose-library") { UseShellExecute = true });
    }
    void ShowAbout()
    {
        using var stream = typeof(MainWindow).Assembly.GetManifestResourceStream("ReferenceDesk.THIRD-PARTY-NOTICES.txt");
        using var reader = new StreamReader(stream!);
        var text = "ReferenceDesk 0.3.0 · Windows x64\n本地参考素材库与悬浮白板\n\n第三方组件许可\n\n" + reader.ReadToEnd();
        new Window { Owner = this, Title = "关于 ReferenceDesk · 开源许可", Width = 760, Height = 580, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new TextBox { Text = text, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(16) } }.ShowDialog();
    }
    public static string? Prompt(string title, string label)
    {
        var dialog = new Window { Title = title, Width = 380, Height = 180, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterScreen };
        var panel = new StackPanel { Margin = new Thickness(12) }; var input = new TextBox();
        panel.Children.Add(new TextBlock { Text = label }); panel.Children.Add(input);
        var ok = Button("确定", (_, _) => dialog.DialogResult = true); ok.IsDefault = true; panel.Children.Add(ok); dialog.Content = panel; dialog.Loaded += (_, _) => input.Focus();
        return dialog.ShowDialog() == true ? input.Text.Trim() : null;
    }
}
