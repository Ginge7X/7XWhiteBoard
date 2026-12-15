using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
namespace ReferenceDesk;
public sealed partial class MainWindow
{
    int selectionAnchor;
    bool canDragAssets;
    void AssetPointerDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;
        dragStart = e.GetPosition(assets); pendingSingleItem = null; dragSelectionSnapshot = null; canDragAssets = false;
        if (ItemsControl.ContainerFromElement(assets, e.OriginalSource as DependencyObject) is not ListBoxItem { Tag: Asset asset } item)
        {
            e.Handled = BeginAssetMarquee(e);
            return;
        }
        if (e.ClickCount == 2)
        {
            if (assets.IsMouseCaptured) assets.ReleaseMouseCapture();
            assets.SelectedItems.Clear();
            item.IsSelected = true;
            var sequence = assets.Items.Cast<ListBoxItem>().Select(card => (Asset)card.Tag).ToList();
            new MediaWindow(store, asset, sequence) { Owner = this }.Show();
            e.Handled = true;
            return;
        }
        rebuildingAssets = true;
        bool control = Keyboard.Modifiers.HasFlag(ModifierKeys.Control), shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        int index = assets.Items.IndexOf(item);
        if (shift)
        {
            if (!control) assets.SelectedItems.Clear();
            for (int i = Math.Min(selectionAnchor, index); i <= Math.Max(selectionAnchor, index) && i < assets.Items.Count; i++) ((ListBoxItem)assets.Items[i]).IsSelected = true;
        }
        else if (control) { item.IsSelected = !item.IsSelected; selectionAnchor = index; }
        else if (item.IsSelected && assets.SelectedItems.Count > 1) { pendingSingleItem = item; dragSelectionSnapshot = SelectedAssets().Select(a => a.Id).ToHashSet(); }
        else { assets.SelectedItems.Clear(); item.IsSelected = true; selectionAnchor = index; }
        rebuildingAssets = false; UpdateSelection(); assets.Focus(); canDragAssets = item.IsSelected;
        if (canDragAssets) assets.CaptureMouse(); e.Handled = true;
    }
    void AssetPointerUp(object sender, MouseButtonEventArgs e)
    {
        if (EndAssetMarquee()) { e.Handled = true; return; }
        if (assets.IsMouseCaptured) assets.ReleaseMouseCapture(); canDragAssets = false; dragSelectionSnapshot = null;
        if (pendingSingleItem == null) return; assets.SelectedItems.Clear(); pendingSingleItem.IsSelected = true; pendingSingleItem = null; e.Handled = true;
    }
    IEnumerable<string> AllTags() => store.Data.Tags.Concat(store.Data.Assets.SelectMany(a => BatchEditDialog.SplitTags(a.Tags))).Distinct(StringComparer.OrdinalIgnoreCase).Order();
    void SelectNavigation(string mode)
    {
        refreshing = true; filterMode = mode; categoryFilter = tagFilter = colorFilter = ""; categories.SelectedItem = null; tagDrop.SelectedIndex = 0; refreshing = false; RefreshAssets();
    }
    void SelectCategoryFilter(string value) { categoryFilter = value; filterMode = "全部素材"; colorFilter = ""; RefreshAssets(); }
    void ConfigureBrowsing()
    {
        ConfigureMarquee();
        categories.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (ItemsControl.ContainerFromElement(categories, e.OriginalSource as DependencyObject) is ListBoxItem { Content: string value } && (categoryFilter != value || filterMode != "全部素材")) SelectCategoryFilter(value);
        };
        tagDrop.SelectionChanged += (_, _) => { if (refreshing) return; tagFilter = (tagDrop.SelectedItem as ComboBoxItem)?.Tag as string ?? ""; filterMode = "全部素材"; RefreshAssets(); };
        tagDrop.AllowDrop = true; tagDrop.DragOver += AcceptAssetDrag;
        tagDrop.Drop += (_, e) => { if (tagDrop.SelectedItem is ComboBoxItem { Tag: string tag } && tag.Length > 0) DropOnTag(e, tag); else e.Handled = true; };
        tagDrop.ContextMenu = new ContextMenu(); tagDrop.ContextMenuOpening += (_, _) => { if (tagDrop.SelectedItem is ComboBoxItem { Tag: string tag } && tag.Length > 0) tagDrop.ContextMenu = TagButton(tag).ContextMenu; };
        tagPicker.Changed += value => tags.Text = value;
        tagPicker.AddRequested += () =>
        {
            var value = Prompt("新建标签", "标签名称"); if (string.IsNullOrWhiteSpace(value)) return;
            var split = BatchEditDialog.SplitTags(value); if (split.Length != 1) return; value = split[0];
            if (!store.Data.Tags.Contains(value)) store.Data.Tags.Add(value);
            tags.Text = BatchEditDialog.JoinTags(tags.Text, value); tagPicker.Set(AllTags(), tags.Text); Persist();
        };
    }
    void RebuildTagDropdown()
    {
        tagDrop.Items.Clear(); tagDrop.Items.Add(new ComboBoxItem { Content = "全部标签", Tag = "" });
        foreach (var tag in AllTags())
        {
            var item = new ComboBoxItem { Content = "# " + tag, Tag = tag, AllowDrop = true };
            item.PreviewMouseRightButtonDown += (_, e) =>
            {
                e.Handled = true;
                tagDrop.IsDropDownOpen = false;
                tagDrop.ContextMenu = TagButton(tag).ContextMenu;
                tagDrop.ContextMenu.PlacementTarget = tagDrop;
                tagDrop.ContextMenu.IsOpen = true;
            };
            item.DragOver += AcceptAssetDrag; item.Drop += (_, e) => DropOnTag(e, tag); tagDrop.Items.Add(item);
        }
        tagDrop.SelectedItem = tagDrop.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == tagFilter) ?? tagDrop.Items[0];
    }
    void DropOnTag(DragEventArgs e, string tag)
    {
        if (e.Data.GetData("ReferenceDesk.Assets") is string[] ids) { foreach (var a in FindAssets(ids)) a.Tags = BatchEditDialog.JoinTags(a.Tags, tag); Persist(); RefreshCategories(); }
        else if (e.Data.GetData(DataFormats.FileDrop) is string[] files) _ = ImportPaths(files, importTag: tag);
        e.Handled = true;
    }
    void ConfigureTilePanel()
    {
        var factory = new FrameworkElementFactory(typeof(VirtualizingTilePanel)); factory.SetValue(VirtualizingTilePanel.TileWidthProperty, thumbWidth + 12); factory.SetValue(VirtualizingTilePanel.TileHeightProperty, thumbWidth * .75 + 55);
        assets.ItemsPanel = new ItemsPanelTemplate(factory); ScrollViewer.SetCanContentScroll(assets, true); VirtualizingPanel.SetIsVirtualizing(assets, true);
    }
    void SetPathLinks(Asset asset)
    {
        pathLinks.Children.Clear(); AddPath("保存路径", store.PathFor(asset)); AddPath("原始路径", asset.OriginalPath.Length > 0 ? asset.OriginalPath : asset.Linked ? store.PathFor(asset) : "",asset.Generated?"粘贴或拼图生成，无原始文件":"旧版未记录");
    }
    void AddPath(string label, string path, string emptyText="旧版未记录")
    {
        pathLinks.Children.Add(new TextBlock { Text = label, Margin = new Thickness(8, 7, 8, 0) });
        var button = Button("", (_, _) => OpenFolder(path)); button.IsEnabled = path.Length > 0;
        button.Content = new TextBlock { Text = path.Length > 0 ? path : emptyText, TextWrapping = TextWrapping.Wrap, MaxWidth = 400 }; button.ToolTip = "打开所在文件夹并选中文件"; pathLinks.Children.Add(button);
    }
    static void OpenFolder(string path)
    {
        try
        {
            if (File.Exists(path)) Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + Path.GetFullPath(path) + "\"") { UseShellExecute = true });
            else if (Directory.Exists(Path.GetDirectoryName(path))) Process.Start(new ProcessStartInfo("explorer.exe", "\"" + Path.GetDirectoryName(path) + "\"") { UseShellExecute = true });
            else DeskDialog.Show("文件或其所在文件夹当前不可用。\n" + path);
        }
        catch (Exception ex) { DeskDialog.Show(ex.Message); }
    }
}
