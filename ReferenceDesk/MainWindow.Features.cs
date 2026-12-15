using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
namespace ReferenceDesk;
public sealed partial class MainWindow
{
    readonly Button sort = new() { Content = "排序　导入时间 ↓", HorizontalContentAlignment = HorizontalAlignment.Left };
    int sortField;
    bool descending = true;
    static readonly string[] SortNames = ["导入时间", "素材名称", "文件大小", "视频时长"];

    IEnumerable<Asset> SortedAssets()
    {
        IOrderedEnumerable<Asset> Order<T>(IEnumerable<Asset> source, Func<Asset, T> key) =>
            descending ? source.OrderByDescending(key) : source.OrderBy(key);
        var source = store.Data.Assets;
        return sortField switch
        {
            1 => Order(source, a => a.Name),
            2 => Order(source, a => a.Size),
            3 => Order(source.Where(a => a.DurationSeconds.HasValue), a => a.DurationSeconds).Concat(source.Where(a => !a.DurationSeconds.HasValue)),
            _ => Order(source, a => a.Imported)
        };
    }
    readonly Dictionary<string, Button> colorButtons = [];
    readonly TextBlock selectionCount = new() { Margin = new Thickness(8), Foreground = Brushes.DarkSeaGreen };
    string colorFilter = "";
    bool rebuildingAssets, detailsCollapsed;
    bool draggingAssets;
    ListBoxItem? pendingSingleItem;
    HashSet<string>? dragSelectionSnapshot;
    GridLength detailWidth;
    readonly DockPanel detailsContainer = new();
    readonly Button toggleDetails = new() { Content = "› 收起详情" };
    readonly Dictionary<Board, string> boardNames = [];
    void ConfigureFeatures()
    {
        ConfigureBrowsing();
        ConfigureTransfer();
        sort.Click += (_, _) =>
        {
            var menu = new ContextMenu { PlacementTarget = sort, Placement = PlacementMode.Bottom, MinWidth = 210 };
            for (int i = 0; i < SortNames.Length; i++)
            {
                int index = i;
                var entry = new MenuItem { Header = SortNames[i], IsCheckable = true, IsChecked = sortField == i };
                entry.Click += (_, _) => { sortField = index; ApplySort(); };
                menu.Items.Add(entry);
            }
            menu.Items.Add(new Separator());
            foreach (bool reverse in new[] { false, true })
            {
                var direction = new MenuItem { Header = reverse ? "降序 ↓" : "升序 ↑", IsCheckable = true, IsChecked = descending == reverse };
                direction.Click += (_, _) => { descending = reverse; ApplySort(); };
                menu.Items.Add(direction);
            }
            menu.IsOpen = true;
        };
        toggleDetails.Click += (_, _) =>
        {
            var column = workspace.ColumnDefinitions[6];
            detailsCollapsed = !detailsCollapsed;
            if (detailsCollapsed) { detailWidth = column.Width; column.MinWidth = 44; column.Width = new GridLength(44); toggleDetails.Content = "‹"; }
            else { column.MinWidth = 220; column.Width = detailWidth; toggleDetails.Content = "› 收起详情"; }
            foreach (UIElement child in detailsContainer.Children) if (!ReferenceEquals(child, toggleDetails)) child.Visibility = detailsCollapsed ? Visibility.Collapsed : Visibility.Visible;
        };
        categories.PreviewMouseRightButtonDown += (_, e) => SelectContainer(categories, e.OriginalSource as DependencyObject);
        categories.ContextMenuOpening += (_, _) =>
        {
            var menu = new ContextMenu();
            if (categories.SelectedItem is string current)
            {
                menu.Items.Add(Menu("重命名分类", () => RenameCategory(current)));
                menu.Items.Add(Menu("移除分类（素材改为未分类）", () => { store.Data.Categories.Remove(current); foreach (var a in store.Data.Assets.Where(a => a.Category == current)) a.Category = ""; categoryFilter = ""; Persist(); RefreshCategories(); }));
            }
            categories.ContextMenu = menu;
        };
        categories.ContextMenu = new ContextMenu();
        categories.AllowDrop = true;
        categories.DragOver += AcceptAssetDrag;
        categories.Drop += (_, e) =>
        {
            var item = ItemsControl.ContainerFromElement(categories, e.OriginalSource as DependencyObject) as ListBoxItem;
            if (item?.Content is string value && e.Data.GetData("ReferenceDesk.Assets") is string[] ids) { foreach (var a in FindAssets(ids)) a.Category = value; Persist(); RefreshCategories(); }
            else if (item?.Content is string destination && e.Data.GetData(DataFormats.FileDrop) is string[] files) _ = ImportPaths(files, importCategory: destination);
            e.Handled = true;
        };
        boardList.ContextMenu = new ContextMenu();
        boardList.PreviewMouseRightButtonDown += (_, e) => SelectContainer(boardList, e.OriginalSource as DependencyObject);
        boardList.ContextMenuOpening += (_, _) =>
        {
            var menu = new ContextMenu(); menu.Items.Add(Menu("重命名白板   F2", RenameBoard)); menu.Items.Add(Menu("删除白板   Delete", DeleteBoard)); boardList.ContextMenu = menu;
            menu.Items.Insert(0, Menu("白板另存为…", () => SaveBoardFile(boardList.SelectedItem as Board, true)));
        };
        boardList.KeyDown += (_, e) => { if (e.Key == Key.F2) { RenameBoard(); e.Handled = true; } else if (e.Key == Key.Delete) { DeleteBoard(); e.Handled = true; } };
        assets.PreviewMouseRightButtonDown += (_, e) =>
        {
            if (ItemsControl.ContainerFromElement(assets, e.OriginalSource as DependencyObject) is ListBoxItem item && !item.IsSelected) { assets.SelectedItems.Clear(); item.IsSelected = true; }
        };
        assets.ContextMenu = new ContextMenu();
        assets.ContextMenuOpening += (_, _) =>
        {
            var menu = new ContextMenu(); menu.Items.Add(Menu("全选   Ctrl+A", () => assets.SelectAll()));
            menu.Items.Add(Menu("复制原文件   Ctrl+C", () => { try { Clipboard.SetDataObject(MediaTransfer.FileData(store,SelectedAssets()),true); } catch(Exception ex) { DeskDialog.Show(this,ex.Message); } }));
            AddFavoriteMenu(menu, SelectedAssets());
            AddAssetCommands(menu, SelectedAssets());
            if (SelectedAssets().Any(a => a.BoardMedia && !a.CollectedFromBoard && a.DeletedAt == null))
                menu.Items.Add(Menu("收集到当前素材库", () => CollectBoardMedia(SelectedAssets())));
            if (filterMode == "垃圾桶") { menu.Items.Add(Menu("恢复选中素材", RestoreSelected)); menu.Items.Add(Menu("永久移除选中登记（文件保留）", RemoveSelected)); }
            else { menu.Items.Add(Menu("编辑 / 批量重命名与分类标签", EditSelected)); menu.Items.Add(Menu("加入当前白板", () => embedded?.AddAssets(SelectedAssets().Select(a => a.Id)))); menu.Items.Add(Menu("移入垃圾桶", RemoveSelected)); }
            assets.ContextMenu = menu;
        };
        PreviewKeyDown += (_, e) =>
        {
            if (Keyboard.FocusedElement is TextBoxBase) return;
            if (embedded?.IsKeyboardFocusWithin == true) return;
            var key = e.Key == Key.ImeProcessed ? e.ImeProcessedKey : e.Key;
            if (embedded != null && Keyboard.Modifiers == ModifierKeys.None && key is Key.T or Key.N)
            {
                e.Handled = true;
                embedded.InsertText(key == Key.N);
            }
            if (e.Key == Key.O && Keyboard.Modifiers == ModifierKeys.Control) { PickBoardFile(); e.Handled = true; }
            if (e.Key == Key.S && Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) { SaveBoardFile(boardList.SelectedItem as Board, Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)); e.Handled = true; }
            if (e.Key == Key.A && Keyboard.Modifiers == ModifierKeys.Control) { assets.SelectAll(); assets.Focus(); e.Handled = true; }
            if (assets.IsKeyboardFocusWithin && e.Key == Key.F2) { EditSelected(); e.Handled = true; }
            if (assets.IsKeyboardFocusWithin && e.Key == Key.Delete) { RemoveSelected(); e.Handled = true; }
        };
        foreach (var board in store.Data.Boards) boardNames[board] = board.Name;
        store.BoardChanged += RefreshBoardNames;
        Closed += (_, _) => store.BoardChanged -= RefreshBoardNames;
        Loaded += async (_, _) => { await RebuildColors(); await IndexVideoDurations(); };
    }
    void ApplySort()
    {
        sort.Content = "排序　" + SortNames[sortField] + (descending ? " ↓" : " ↑");
        RefreshAssets();
        if (sortField == 3) _ = IndexVideoDurations();
    }

    bool indexingDurations;
    async Task IndexVideoDurations()
    {
        if (indexingDurations) return;
        indexingDurations = true;
        try
        {
            foreach (var asset in store.Data.Assets.Where(a => a.Kind == "Video" && a.DurationSeconds == null && File.Exists(store.PathFor(a))).ToList())
            {
                await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
                if (!IsVisible || importing) break;
                await VideoPreview.Generate(store, asset, durationOnly: true);
                if (!IsVisible) break;
                if (asset.DurationSeconds != null && sortField == 3) RefreshAssets();
            }
            if (IsVisible && !importing) Persist();
        }
        finally { indexingDurations = false; }
    }
    static void SelectContainer(ListBox list, DependencyObject? source)
    {
        if (source != null && ItemsControl.ContainerFromElement(list, source) is ListBoxItem item) item.IsSelected = true;
    }
    static MenuItem Menu(string text, Action action) { var item = new MenuItem { Header = text }; item.Click += (_, _) => action(); return item; }
    static void AcceptAssetDrag(object sender, DragEventArgs e) { e.Effects = e.Data.GetDataPresent("ReferenceDesk.Assets") || e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; }
    IEnumerable<Asset> FindAssets(string[] ids) => store.Data.Assets.Where(a => ids.Contains(a.Id) && a.DeletedAt == null);
    void RefreshBoardNames(object? sender)
    {
        if (store.Data.Boards.All(b => boardNames.TryGetValue(b, out var name) && name == b.Name) && boardNames.Count == store.Data.Boards.Count) return;
        boardNames.Clear(); foreach (var board in store.Data.Boards) boardNames[board] = board.Name;
        boardList.Items.Refresh();
    }
    void AddTag()
    {
        var value = Prompt("新建标签", "标签名称（一个标签）"); if (string.IsNullOrWhiteSpace(value)) return;
        var values = BatchEditDialog.SplitTags(value); if (values.Length != 1) { DeskDialog.Show(this, "请一次创建一个标签。"); return; } value = values[0];
        if (!store.Data.Tags.Contains(value)) store.Data.Tags.Add(value); Persist(); RefreshCategories();
    }
    Button TagButton(string tag)
    {
        var button = Button("# " + tag, (_, _) => { tagFilter = tag; categoryFilter = ""; filterMode = "全部素材"; RefreshAssets(); });
        button.AllowDrop = true; button.DragOver += AcceptAssetDrag;
        button.Drop += (_, e) => { if (e.Data.GetData("ReferenceDesk.Assets") is string[] ids) { foreach (var a in FindAssets(ids)) a.Tags = BatchEditDialog.JoinTags(a.Tags, tag); Persist(); RefreshCategories(); } else if (e.Data.GetData(DataFormats.FileDrop) is string[] files) _ = ImportPaths(files, importTag: tag); e.Handled = true; };
        var menu = new ContextMenu();
        menu.Items.Add(Menu("重命名标签", () =>
        {
            var value = Prompt("重命名标签", "新名称"); if (string.IsNullOrWhiteSpace(value) || BatchEditDialog.SplitTags(value).Length != 1) return;
            value = BatchEditDialog.SplitTags(value)[0];
            foreach (var a in store.Data.Assets) a.Tags = BatchEditDialog.JoinTags(string.Join(",", BatchEditDialog.SplitTags(a.Tags).Select(t => t == tag ? value : t)));
            store.Data.Tags.Remove(tag); if (!store.Data.Tags.Contains(value)) store.Data.Tags.Add(value); if (tagFilter == tag) tagFilter = value; Persist(); RefreshCategories();
        }));
        menu.Items.Add(Menu("移除标签（保留素材）", () => { foreach (var a in store.Data.Assets) a.Tags = string.Join(", ", BatchEditDialog.SplitTags(a.Tags).Where(t => t != tag)); store.Data.Tags.Remove(tag); if (tagFilter == tag) tagFilter = ""; Persist(); RefreshCategories(); }));
        button.ContextMenu = menu; return button;
    }
    void RenameCategory(string current)
    {
        var value = Prompt("重命名分类", "新分类名称"); if (string.IsNullOrWhiteSpace(value)) return;
        foreach (var a in store.Data.Assets.Where(a => a.Category == current)) a.Category = value;
        store.Data.Categories.Remove(current); if (!store.Data.Categories.Contains(value)) store.Data.Categories.Add(value); if (categoryFilter == current) categoryFilter = value; Persist(); RefreshCategories();
    }
    void RenameBoard()
    {
        if (boardList.SelectedItem is not Board board) return;
        var value = Prompt("重命名白板", "新白板名称"); if (string.IsNullOrWhiteSpace(value)) return;
        board.Name = value; Persist(); store.NotifyBoardChanged(this);
    }
    void DeleteBoard()
    {
        if (boardList.SelectedItem is not Board board) return;
        if (DeskDialog.Show(this, $"删除白板“{board.Name}”及其布局？素材仍保留在库中。", "删除白板", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        if (openBoards.TryGetValue(board, out var window)) { window.Close(); if (window.IsVisible) return; }
        embedded?.Flush(); store.Data.Boards.Remove(board); if (store.Data.Boards.Count == 0) store.Data.Boards.Add(new());
        Persist(); RefreshBoards(store.Data.Boards[0]);
    }
    void EditSelected()
    {
        var list = SelectedAssets(); if (list.Count == 0 || list.Any(a => a.DeletedAt != null)) return;
        var dialog = new BatchEditDialog(list) { Owner = this };
        if (dialog.ShowDialog() == true) { Persist(); RefreshCategories(); store.NotifyBoardChanged(this); }
    }
    void RestoreSelected() { var list = SelectedAssets(); if (list.Count == 0) return; try { store.Restore(list); RefreshCategories(); } catch (Exception ex) { DeskDialog.Show(this, ex.Message); } }
    void UpdateSelection()
    {
        if (rebuildingAssets) return;
        var list = SelectedAssets(); selectionCount.Text = list.Count > 0 ? $"已选 {list.Count} 项 · F2 批量编辑 / 拖入分类或标签" : "从空白处拖动框选 · Ctrl / Shift 多选";
        if (list.Count == 1) { ShowDetails(list[0]); return; }
        selectedAsset = null; ReleaseDetailsPreview(); name.Clear(); category.Clear(); tags.Clear(); notes.Clear(); favorite.IsChecked = false;
        detailColors.Children.Clear();
        pathLinks.Children.Clear(); tagPicker.Set(AllTags(), "");
        info.Text = list.Count > 1 ? $"已选择 {list.Count} 项素材。点击“批量编辑”修改名称、分类、标签或备注。" : "请选择素材查看详情。";
    }
    void SelectFromBoard(Asset asset)
    {
        rebuildingAssets = true; assets.SelectedItems.Clear();
        var item = assets.Items.Cast<ListBoxItem>().FirstOrDefault(i => ((Asset)i.Tag).Id == asset.Id);
        if (item != null) item.IsSelected = true;
        rebuildingAssets = false; selectionCount.Text = "已选白板素材 · " + asset.Name; ShowDetails(asset);
    }
    UIElement ColorFilters()
    {
        var panel = new StackPanel(); panel.Children.Add(new TextBlock { Text = "按画面颜色筛选", Foreground = Brushes.DarkSeaGreen, Margin = new Thickness(8, 10, 8, 4) });
        var row = new WrapPanel { Margin = new Thickness(4) };
        row.Children.Add(Button("全部", (_, _) => { colorFilter = ""; RefreshAssets(); }));
        row.Children.Add(Button("调色盘…", (_, _) => ShowLivePalette()));
        foreach (var color in ColorIndex.Palette)
        {
            var button = Button("", (_, _) => { colorFilter = colorFilter == color.Name ? "" : color.Name; RefreshAssets(); });
            button.SetResourceReference(StyleProperty, "ColorSwatch");
            button.Width = 22; button.Height = 22; button.Padding = new Thickness(0); button.Margin = new Thickness(3); button.Background = Brush(color.Hex); button.ToolTip = color.Name; colorButtons.Add(color.Name, button); row.Children.Add(button);
        }
        panel.Children.Add(row); return panel;
    }
    void ShowLivePalette()
    {
        var picker = new ColorPicker(colorFilter) { Owner = this, WindowStartupLocation = WindowStartupLocation.Manual };
        picker.Left = Math.Max(SystemParameters.WorkArea.Left, Left + ActualWidth - picker.Width);
        picker.Top = Top + 45;
        string original = colorFilter, pending = colorFilter;
        var update = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(55) };
        void Apply(string color)
        {
            if (colorFilter == color) return;
            colorFilter = color;
            RefreshAssets();
        }
        update.Tick += (_, _) => { update.Stop(); Apply(pending); };
        picker.ColorChanged += color => { pending = color; if (!update.IsEnabled) update.Start(); };
        bool apply = picker.ShowDialog() == true;
        update.Stop();
        Apply(apply ? picker.SelectedHex : original);
    }

    void AddFavoriteMenu(ContextMenu menu, List<Asset> items)
    {
        var live = items.Where(a => a.DeletedAt == null).ToList();
        if (live.Count == 0) return;
        bool add = live.Any(a => !a.Favorite);
        menu.Items.Add(Menu(add ? "加入收藏" : "取消收藏", () =>
        {
            store.SetFavorite(live, add);
        }));
    }
    async Task RebuildColors()
    {
        bool changed = false;
        foreach (var asset in store.Data.Assets.Where(a => a.DominantColors.Count == 0 && a.DeletedAt == null).ToList())
        {
            if (importing) break;
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            if (!IsVisible) return; await Task.Run(() => ColorIndex.Update(store, asset)); changed = true;
        }
        if (changed && IsVisible) { Persist(); RefreshAssets(); }
    }
}
