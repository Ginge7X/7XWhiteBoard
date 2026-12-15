using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace ReferenceDesk;
public sealed class MainWindow : Window
{
    readonly LibraryStore store;
    readonly TextBox search = new(), name = new(), category = new(), tags = new(), notes = new();
    readonly CheckBox favorite = new() { Content = "收藏素材" };
    readonly ListBox categories = new(), assets = new() { SelectionMode = SelectionMode.Extended };
    readonly ListBox boardList = new() { DisplayMemberPath = "Name", MaxHeight = 190 };
    readonly StackPanel tagList = new();
    readonly ComboBox sort = new() { ItemsSource = new[] { "最新导入", "最早导入", "名称 A → Z", "名称 Z → A", "文件大小" }, SelectedIndex = 0 };
    readonly Image preview = new() { Height = 175, Stretch = Stretch.Uniform, Margin = new Thickness(8) };
    readonly WrapPanel keyframes = new();
    readonly TextBlock info = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8), Foreground = Brushes.DarkGray };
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
        Title = "ReferenceDesk · " + Path.GetFileName(store.Root) + " · 0.2.0";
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
        foreach (var mode in new[] { "全部素材", "图片", "视频", "★ 收藏", "未分类" }) nav.Children.Add(Button(mode, (_, _) => { filterMode = mode; categoryFilter = tagFilter = ""; RefreshAssets(); }));
        nav.Children.Add(Label("创作白板")); nav.Children.Add(boardList);
        boardList.SelectionChanged += (_, _) => { if (!refreshing) ShowBoard(); };
        nav.Children.Add(Button("＋ 新建白板", (_, _) => { var value = Prompt("新建白板", "白板名称"); if (string.IsNullOrWhiteSpace(value)) return; var board = new Board { Name = value }; store.Data.Boards.Add(board); Persist(); RefreshBoards(board); }));
        nav.Children.Add(Label("分类")); categories.MaxHeight = 200; nav.Children.Add(categories);
        categories.SelectionChanged += (_, _) => { if (refreshing || categories.SelectedItem is not string c) return; categoryFilter = c; tagFilter = ""; filterMode = "全部素材"; RefreshAssets(); };
        nav.Children.Add(Button("＋ 新建分类", (_, _) => { var value = Prompt("新建分类", "分类名称"); if (string.IsNullOrWhiteSpace(value)) return; if (!store.Data.Categories.Contains(value)) store.Data.Categories.Add(value); Persist(); RefreshCategories(); }));
        nav.Children.Add(Label("标签")); nav.Children.Add(tagList);
        var listPanel = new DockPanel { Margin = new Thickness(8, 0, 8, 0) }; Put(listPanel, 2);
        var listTools = new StackPanel(); DockPanel.SetDock(listTools, Dock.Top); listPanel.Children.Add(listTools);
        listTools.Children.Add(heading);
        listTools.Children.Add(new TextBlock { Text = "收集此刻的画面，组成下一次创作。", Foreground = Brush("#899684"), Margin = new Thickness(8, 0, 8, 12) });
        search.ToolTip = "搜索名称、分类、标签、备注；空格分隔多个关键词"; search.TextChanged += (_, _) => RefreshAssets(); listTools.Children.Add(search);
        listTools.Children.Add(sort); sort.SelectionChanged += (_, _) => RefreshAssets();
        var listBar = new WrapPanel(); listBar.Children.Add(Button("素材列表最大化", (_, _) => ToggleFocus(2)));
        var slider = new Slider { Minimum = 100, Maximum = 240, Value = thumbWidth, Width = 100, Margin = new Thickness(10), ToolTip = "缩略图大小" };
        slider.ValueChanged += (_, _) => { thumbWidth = slider.Value; RefreshAssets(); }; listBar.Children.Add(slider); listTools.Children.Add(listBar);
        var factory = new FrameworkElementFactory(typeof(WrapPanel)); assets.ItemsPanel = new ItemsPanelTemplate(factory);
        assets.SelectionChanged += (_, _) => { if (assets.SelectedItem is ListBoxItem { Tag: Asset a }) ShowDetails(a); };
        assets.MouseDoubleClick += (_, _) => { if (selectedAsset != null) new MediaWindow(store, selectedAsset).Show(); };
        assets.PreviewMouseLeftButtonDown += (_, e) => dragStart = e.GetPosition(assets);
        assets.MouseMove += (_, e) =>
        {
            if (e.LeftButton != MouseButtonState.Pressed || (e.GetPosition(assets) - dragStart).Length < 8 || assets.SelectedItems.Count == 0) return;
            var ids = SelectedAssets().Select(a => a.Id).ToArray();
            DragDrop.DoDragDrop(assets, new DataObject("ReferenceDesk.Assets", ids), DragDropEffects.Copy);
        };
        listPanel.Children.Add(assets);
        var boardPanel = new DockPanel { Margin = new Thickness(4, 0, 4, 0) }; Put(boardPanel, 4);
        var boardTools = new WrapPanel(); DockPanel.SetDock(boardTools, Dock.Top); boardPanel.Children.Add(boardTools);
        boardTools.Children.Add(Button("＋ 加入选中素材", (_, _) => embedded?.AddAssets(SelectedAssets().Select(a => a.Id))));
        boardTools.Children.Add(Button("白板最大化", (_, _) => ToggleFocus(4)));
        boardTools.Children.Add(Button("独立悬浮", (_, _) => OpenFloating()));
        boardPanel.Children.Add(boardHost);
        var details = new StackPanel { Margin = new Thickness(10, 0, 10, 0) }; Put(new ScrollViewer { Content = details, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, 6);
        details.Children.Add(Label("素材详情")); details.Children.Add(preview); details.Children.Add(keyframes); details.Children.Add(info);
        details.Children.Add(Button("打开 / 播放", (_, _) => { if (selectedAsset != null) new MediaWindow(store, selectedAsset).Show(); }));
        details.Children.Add(Label("名称")); details.Children.Add(name); details.Children.Add(Label("分类")); details.Children.Add(category);
        details.Children.Add(Label("标签（逗号分隔）")); details.Children.Add(tags); details.Children.Add(Label("备注"));
        notes.Height = 90; notes.AcceptsReturn = true; notes.TextWrapping = TextWrapping.Wrap; details.Children.Add(notes); details.Children.Add(favorite);
        details.Children.Add(Button("保存素材信息", (_, _) => SaveDetails()));
        details.Children.Add(Button("从素材库移除", (_, _) => RemoveSelected()));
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
        RefreshCategories(); RefreshBoards(); RefreshAssets();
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
            workspace.ColumnDefinitions[0].MinWidth = 150; workspace.ColumnDefinitions[2].MinWidth = 240; workspace.ColumnDefinitions[4].MinWidth = 290; workspace.ColumnDefinitions[6].MinWidth = 220;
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
        foreach (var tag in store.Data.Assets.SelectMany(a => a.Tags.Split(new[] { ',', '，', ';', '；' }, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)).Distinct().Order())
            tagList.Children.Add(Button("# " + tag, (_, _) => { tagFilter = tag; categoryFilter = ""; filterMode = "全部素材"; RefreshAssets(); }));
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
        embedded = new BoardView(store, board); embedded.AssetSelected += ShowDetails; boardHost.Content = embedded;
    }
    List<Asset> SelectedAssets() => assets.SelectedItems.Cast<ListBoxItem>().Select(i => (Asset)i.Tag).ToList();
    void RefreshAssets()
    {
        var selected = SelectedAssets().Select(a => a.Id).ToHashSet(); assets.Items.Clear();
        var words = search.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        IEnumerable<Asset> list = sort.SelectedIndex switch { 1 => store.Data.Assets.OrderBy(a => a.Imported), 2 => store.Data.Assets.OrderBy(a => a.Name), 3 => store.Data.Assets.OrderByDescending(a => a.Name), 4 => store.Data.Assets.OrderByDescending(a => a.Size), _ => store.Data.Assets.OrderByDescending(a => a.Imported) };
        foreach (var a in list)
        {
            if (filterMode == "★ 收藏" && !a.Favorite || filterMode == "图片" && a.Kind != "Image" || filterMode == "视频" && a.Kind != "Video" || filterMode == "未分类" && a.Category.Length > 0 || categoryFilter.Length > 0 && a.Category != categoryFilter || tagFilter.Length > 0 && !a.Tags.Split(new[] { ',', '，', ';', '；' }, StringSplitOptions.TrimEntries).Contains(tagFilter)) continue;
            if (!words.All(w => $"{a.Name} {a.Category} {a.Tags} {a.Notes}".Contains(w, StringComparison.OrdinalIgnoreCase))) continue;
            var card = new StackPanel { Width = thumbWidth };
            try { card.Children.Add(new Image { Source = LibraryStore.LoadImage(store.PreviewPath(a)), Height = thumbWidth * .75, Stretch = Stretch.Uniform }); }
            catch { card.Children.Add(new TextBlock { Text = a.Kind == "Video" ? "▶\n视频" : "◇\n预览不可用", Height = thumbWidth * .75, TextAlignment = TextAlignment.Center, Padding = new Thickness(0, 20, 0, 0), Foreground = Brush("#899684") }); }
            card.Children.Add(new TextBlock { Text = (a.Favorite ? "★ " : "") + a.Name, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(2, 8, 2, 2), ToolTip = a.Name });
            card.Children.Add(new TextBlock { Text = (a.Kind == "Video" ? "VIDEO" : Path.GetExtension(a.File).TrimStart('.').ToUpperInvariant()) + $"  ·  {a.Size / 1024.0:N0} KB", FontSize = 10, Foreground = Brush("#899684") });
            var item = new ListBoxItem { Content = card, Tag = a }; assets.Items.Add(item); item.IsSelected = selected.Contains(a.Id);
        }
        heading.Text = categoryFilter.Length > 0 ? categoryFilter : tagFilter.Length > 0 ? "# " + tagFilter : filterMode;
        status.Text = $"{assets.Items.Count} 项 / 共 {store.Data.Assets.Count} 项   ·   {(store.Data.StorageMode == "Link" ? "引用模式" : "复制模式")}   ·   {store.Root}";
    }
    void ShowDetails(Asset asset)
    {
        selectedAsset = asset;
        name.Text = asset.Name; category.Text = asset.Category; tags.Text = asset.Tags; notes.Text = asset.Notes; favorite.IsChecked = asset.Favorite;
        info.Text = $"{(asset.Kind == "Video" ? "视频" : "图片")} · {asset.Size / 1024.0:N0} KB\n{(asset.Linked ? "引用原文件" : "库内副本")}\n{store.PathFor(asset)}" + (asset.PreviewError.Length > 0 ? "\n" + asset.PreviewError : "");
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
        if (selectedAsset is not Asset a) return;
        a.Name = name.Text.Trim(); a.Category = category.Text.Trim(); a.Tags = tags.Text.Trim(); a.Notes = notes.Text; a.Favorite = favorite.IsChecked == true;
        Persist(); RefreshCategories(); store.NotifyBoardChanged(this); ShowDetails(a);
    }
    void ImportPicker()
    {
        var dialog = new OpenFileDialog { Multiselect = true, Filter = "图片与视频|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tif;*.tiff;*.webp;*.avif;*.heic;*.mp4;*.mov;*.m4v;*.avi;*.wmv;*.mkv;*.webm" };
        if (dialog.ShowDialog() == true) _ = ImportPaths(dialog.FileNames);
    }
    async Task ImportPaths(string[] paths)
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
                    var a = store.Import(files[i], categoryFilter);
                    if (a == null) skipped++; else { added++; if (a.Kind == "Video") previews.Add(a); }
                }
                catch (Exception ex) { errors.Add(Path.GetFileName(files[i]) + ": " + ex.Message); }
                if (i % 20 == 19) store.Save();
            }
            store.Save();
            foreach (var video in previews)
            {
                status.Text = "正在提取视频 10% / 50% / 90% 关键帧 · " + video.Name;
                if (!await VideoPreview.Generate(store, video)) video.PreviewError = "系统解码器不支持此视频的预览；原文件已保留，可用外部播放器打开。";
            }
        }
        catch (Exception ex) { errors.Add(ex.Message); }
        finally { importing = false; workspace.IsEnabled = true; Persist(); RefreshCategories(); store.NotifyBoardChanged(this); }
        var warnings = store.Data.Assets.Count(a => a.PreviewError.Length > 0);
        MessageBox.Show(this, $"已导入 {added} 项，跳过重复 {skipped} 项。" + (warnings > 0 ? $"\n库内 {warnings} 项预览暂不可用，文件已保留。" : "") + (errors.Count > 0 ? "\n失败：\n" + string.Join("\n", errors.Take(8)) : ""), "导入完成");
    }
    void RemoveSelected()
    {
        var list = SelectedAssets();
        if (list.Count == 0 || MessageBox.Show(this, $"移除 {list.Count} 项素材及其白板引用？\n原素材和库内副本均保留。", "移除", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        foreach (var a in list) { store.Data.Assets.Remove(a); foreach (var b in store.Data.Boards) b.Items.RemoveAll(i => i.AssetId == a.Id); }
        selectedAsset = null; preview.Source = null; name.Clear(); category.Clear(); tags.Clear(); notes.Clear(); info.Text = "";
        Persist(); store.NotifyBoardChanged(this); RefreshCategories();
    }
    void OpenFloating()
    {
        if (boardList.SelectedItem is not Board board) return;
        embedded?.Flush();
        if (!openBoards.TryGetValue(board, out var window))
        {
            window = new BoardWindow(store, board); openBoards.Add(board, window); window.View.AssetSelected += ShowDetails; window.Closed += (_, _) => openBoards.Remove(board);
        }
        window.Show(); window.Activate();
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
        var text = "ReferenceDesk 0.2.0 · Windows x64\n本地参考素材库与悬浮白板\n\n第三方组件许可\n\n" + reader.ReadToEnd();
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
