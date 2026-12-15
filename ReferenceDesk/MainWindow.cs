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
    readonly CheckBox favorite = new() { Content = "收藏" };
    readonly ListBox categories = new(), assets = new() { SelectionMode = SelectionMode.Extended };
    readonly ComboBox boards = new() { MinWidth = 160, Margin = new Thickness(6), DisplayMemberPath = "Name" };
    readonly Image preview = new() { Height = 190, Stretch = Stretch.Uniform, Margin = new Thickness(8) };
    readonly TextBlock status = new() { Margin = new Thickness(14, 8, 14, 8), Foreground = Brushes.LightSteelBlue };
    readonly Dictionary<Board, BoardWindow> openBoards = [];
    bool refreshing;
    public MainWindow(LibraryStore store)
    {
        this.store = store;
        Title = "ReferenceDesk · 参考资料库  0.1.0";
        Width = 1380; Height = 880; MinWidth = 1050; MinHeight = 650;
        var root = new DockPanel(); Content = root;
        var header = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12) };
        DockPanel.SetDock(header, Dock.Top); root.Children.Add(header);
        header.Children.Add(new TextBlock { Text = "REFERENCE DESK", FontSize = 23, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 24, 0) });
        header.Children.Add(Button("＋ 导入图片", (_, _) => ImportPicker()));
        header.Children.Add(Button("导入文件夹", (_, _) => { var d = new OpenFolderDialog(); if (d.ShowDialog() == true) ImportPaths([d.FolderName]); }));
        search.Width = 260; search.ToolTip = "搜索名称、分类、标签、备注（空格分隔多个关键词）";
        search.TextChanged += (_, _) => RefreshAssets(); header.Children.Add(search);
        header.Children.Add(new TextBlock { Text = "搜索", VerticalAlignment = VerticalAlignment.Center });
        DockPanel.SetDock(status, Dock.Bottom); root.Children.Add(status);
        var left = new StackPanel { Width = 190, Margin = new Thickness(12, 0, 8, 0) };
        DockPanel.SetDock(left, Dock.Left); root.Children.Add(left);
        left.Children.Add(Label("资料分类")); left.Children.Add(categories);
        categories.SelectionChanged += (_, _) => { if (!refreshing) RefreshAssets(); };
        left.Children.Add(Button("＋ 新建分类", (_, _) => { var text = Prompt("新建分类", "分类名称"); if (string.IsNullOrWhiteSpace(text) || text is "全部图片" or "★ 收藏") return; if (!store.Data.Categories.Contains(text)) store.Data.Categories.Add(text); Persist(); RefreshCategories(text); }));
        left.Children.Add(Label("参考白板")); left.Children.Add(boards);
        left.Children.Add(Button("打开悬浮白板", (_, _) => OpenBoard(false)));
        left.Children.Add(Button("选中图片加入白板", (_, _) => OpenBoard(true)));
        left.Children.Add(Button("＋ 新建白板", (_, _) => { var text = Prompt("新建白板", "白板名称"); if (string.IsNullOrWhiteSpace(text)) return; var board = new Board { Name = text }; store.Data.Boards.Add(board); Persist(); RefreshBoards(board); }));
        left.Children.Add(new TextBlock { Text = "将图片拖入资料库即可导入\n\nCtrl / Shift 多选图片\n双击图片查看原图\n\n所有数据保存在程序旁的\nData 文件夹", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.SlateGray, Margin = new Thickness(8, 24, 0, 0) });
        var right = new StackPanel { Width = 260, Margin = new Thickness(8, 0, 12, 0) };
        DockPanel.SetDock(right, Dock.Right); root.Children.Add(right);
        right.Children.Add(Label("图片信息")); right.Children.Add(preview);
        right.Children.Add(Label("名称")); right.Children.Add(name);
        right.Children.Add(Label("分类（可输入新分类）")); right.Children.Add(category);
        right.Children.Add(Label("标签（逗号分隔）")); right.Children.Add(tags);
        right.Children.Add(Label("备注")); notes.Height = 82; notes.AcceptsReturn = true; notes.TextWrapping = TextWrapping.Wrap; right.Children.Add(notes); right.Children.Add(favorite);
        right.Children.Add(Button("保存图片信息", (_, _) => SaveDetails()));
        right.Children.Add(Button("从资料库移除", (_, _) => RemoveSelected()));
        var factory = new FrameworkElementFactory(typeof(WrapPanel));
        assets.ItemsPanel = new ItemsPanelTemplate(factory);
        assets.SelectionChanged += (_, _) => ShowDetails();
        assets.MouseDoubleClick += (_, _) => { if (assets.SelectedItem is ListBoxItem { Tag: Asset a }) ShowOriginal(a); };
        root.Children.Add(assets);
        AllowDrop = true;
        DragOver += (_, e) => { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; };
        Drop += (_, e) => { if (e.Data.GetData(DataFormats.FileDrop) is string[] paths) ImportPaths(paths); };
        Closing += (_, e) => { foreach (var window in openBoards.Values.ToArray()) window.Close(); if (!Persist()) e.Cancel = true; };
        RefreshCategories(); RefreshBoards(); RefreshAssets();
    }
    public static Button Button(string text, RoutedEventHandler click) { var b = new Button { Content = text }; b.Click += click; return b; }
    static TextBlock Label(string text) => new() { Text = text, Margin = new Thickness(8, 12, 8, 3), Foreground = Brushes.LightSteelBlue };
    bool Persist()
    {
        try { store.Save(); return true; }
        catch (Exception ex) { MessageBox.Show(this, "保存失败，请检查目录权限或磁盘空间：\n" + ex.Message); return false; }
    }
    string ActiveCategory => categories.SelectedItem as string ?? "全部图片";
    void RefreshCategories(string? selected = null)
    {
        refreshing = true;
        selected ??= ActiveCategory;
        categories.Items.Clear(); categories.Items.Add("全部图片"); categories.Items.Add("★ 收藏");
        foreach (var c in store.Data.Categories.Concat(store.Data.Assets.Select(a => a.Category)).Where(c => c.Length > 0).Distinct().Order()) categories.Items.Add(c);
        categories.SelectedItem = categories.Items.Contains(selected) ? selected : "全部图片";
        refreshing = false; RefreshAssets();
    }
    void RefreshBoards(Board? board = null) { board ??= boards.SelectedItem as Board; boards.ItemsSource = null; boards.ItemsSource = store.Data.Boards; boards.SelectedItem = board ?? store.Data.Boards.First(); }
    void RefreshAssets()
    {
        var selected = assets.SelectedItems.Cast<ListBoxItem>().Select(i => ((Asset)i.Tag).Id).ToHashSet();
        assets.Items.Clear();
        var words = search.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        foreach (var a in store.Data.Assets.OrderByDescending(a => a.Imported))
        {
            if (ActiveCategory == "★ 收藏" && !a.Favorite || ActiveCategory is not ("全部图片" or "★ 收藏") && a.Category != ActiveCategory) continue;
            var haystack = $"{a.Name} {a.Category} {a.Tags} {a.Notes}";
            if (!words.All(w => haystack.Contains(w, StringComparison.OrdinalIgnoreCase))) continue;
            var card = new StackPanel { Width = 175 };
            try { card.Children.Add(new Image { Source = LibraryStore.LoadImage(store.PathFor(a)), Height = 135, Stretch = Stretch.Uniform }); }
            catch { card.Children.Add(new TextBlock { Text = "图片文件不可用", Height = 135 }); }
            card.Children.Add(new TextBlock { Text = (a.Favorite ? "★ " : "") + a.Name, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(2, 8, 2, 2) });
            card.Children.Add(new TextBlock { Text = a.Tags, FontSize = 11, Foreground = Brushes.SlateGray, TextTrimming = TextTrimming.CharacterEllipsis });
            var item = new ListBoxItem { Content = card, Tag = a, IsSelected = selected.Contains(a.Id) }; assets.Items.Add(item);
        }
        status.Text = $"{assets.Items.Count} 张图片  /  共 {store.Data.Assets.Count} 张     ·     {store.Root}";
    }
    void ShowDetails()
    {
        var a = (assets.SelectedItem as ListBoxItem)?.Tag as Asset;
        name.Text = a?.Name ?? ""; category.Text = a?.Category ?? ""; tags.Text = a?.Tags ?? ""; notes.Text = a?.Notes ?? ""; favorite.IsChecked = a?.Favorite ?? false;
        try { preview.Source = a == null ? null : LibraryStore.LoadImage(store.PathFor(a)); } catch { preview.Source = null; }
    }
    void SaveDetails()
    {
        if (assets.SelectedItem is not ListBoxItem { Tag: Asset a }) return;
        a.Name = name.Text.Trim(); a.Category = category.Text.Trim(); a.Tags = tags.Text.Trim(); a.Notes = notes.Text; a.Favorite = favorite.IsChecked == true;
        Persist(); RefreshCategories();
    }
    void ImportPicker()
    {
        var dialog = new OpenFileDialog { Multiselect = true, Filter = "图片|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tif;*.tiff" };
        if (dialog.ShowDialog() == true) ImportPaths(dialog.FileNames);
    }
    void ImportPaths(string[] paths)
    {
        int added = 0, skipped = 0; var errors = new List<string>();
        Cursor = Cursors.Wait;
        try
        {
            var files = paths.SelectMany(p => Directory.Exists(p) ? Directory.EnumerateFiles(p, "*", SearchOption.AllDirectories) : [p]);
            foreach (var path in files.Where(p => LibraryStore.Extensions.Contains(Path.GetExtension(p).ToLowerInvariant())))
            {
                try { if (store.Import(path, ActiveCategory is "全部图片" or "★ 收藏" ? "" : ActiveCategory) != null) added++; else skipped++; }
                catch (Exception ex) { errors.Add(Path.GetFileName(path) + ": " + ex.Message); }
            }
        }
        catch (Exception ex) { errors.Add(ex.Message); }
        finally { Cursor = null; Persist(); RefreshAssets(); }
        MessageBox.Show(this, $"已导入 {added} 张，跳过重复 {skipped} 张。" + (errors.Count > 0 ? "\n失败：\n" + string.Join("\n", errors.Take(8)) : ""), "导入完成");
    }
    void RemoveSelected()
    {
        var list = assets.SelectedItems.Cast<ListBoxItem>().Select(i => (Asset)i.Tag).ToList();
        if (list.Count == 0 || MessageBox.Show(this, $"从资料库及白板移除 {list.Count} 张图片？\n原素材和 Data/Images 内的副本均保留。", "移除", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        foreach (var a in list) { store.Data.Assets.Remove(a); foreach (var b in store.Data.Boards) b.Items.RemoveAll(i => i.AssetId == a.Id); }
        foreach (var window in openBoards.Values) window.Reload();
        Persist(); RefreshAssets();
    }
    void OpenBoard(bool add)
    {
        if (boards.SelectedItem is not Board board) return;
        if (!openBoards.TryGetValue(board, out var window))
        {
            window = new BoardWindow(store, board); openBoards.Add(board, window); window.Closed += (_, _) => openBoards.Remove(board);
        }
        if (add)
        {
            var selected = assets.SelectedItems.Cast<ListBoxItem>().Select(i => (Asset)i.Tag).ToList();
            foreach (var a in selected) { int index = board.Items.Count; board.Items.Add(new BoardItem { AssetId = a.Id, X = 80 + index % 5 * 310, Y = 80 + index / 5 * 300 }); }
            Persist(); window.Reload();
        }
        window.Show(); window.Activate();
    }
    void ShowOriginal(Asset a)
    {
        try { new Window { Title = a.Name, Width = 1000, Height = 760, Content = new Image { Source = LibraryStore.LoadImage(store.PathFor(a), 0), Stretch = Stretch.Uniform } }.Show(); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message); }
    }
    public static string? Prompt(string title, string label)
    {
        var dialog = new Window { Title = title, Width = 380, Height = 170, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterScreen };
        var panel = new StackPanel { Margin = new Thickness(12) }; var input = new TextBox();
        panel.Children.Add(new TextBlock { Text = label }); panel.Children.Add(input);
        var ok = Button("确定", (_, _) => dialog.DialogResult = true); ok.IsDefault = true; panel.Children.Add(ok); dialog.Content = panel; dialog.Loaded += (_, _) => input.Focus();
        return dialog.ShowDialog() == true ? input.Text.Trim() : null;
    }
}
