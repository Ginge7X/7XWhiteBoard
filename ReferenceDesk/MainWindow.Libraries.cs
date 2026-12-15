using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Microsoft.Win32;

namespace ReferenceDesk;

public sealed partial class MainWindow
{
    readonly Button libraryButton = new() { HorizontalContentAlignment = HorizontalAlignment.Left };
    App? LibraryApp => Application.Current as App;
    LibrarySettings? Catalog => LibraryApp?.Settings;
    LibraryEntry? CurrentLibrary => Catalog?.Libraries.FirstOrDefault(e => IsCurrent(e));
    bool IsCurrent(LibraryEntry entry) => entry.FullPath.Equals(Path.TrimEndingDirectorySeparator(store.Root), StringComparison.OrdinalIgnoreCase);

    void ConfigureLibraries()
    {
        UpdateLibraryName();
        libraryButton.IsEnabled = Catalog != null;
        libraryButton.ContextMenu = new ContextMenu();
        libraryButton.ContextMenuOpening += (_, _) => libraryButton.ContextMenu = LibraryMenu(false);
        libraryButton.Click += (_, _) =>
        {
            var menu = LibraryMenu(true);
            menu.PlacementTarget = libraryButton;
            menu.Placement = PlacementMode.Bottom;
            menu.IsOpen = true;
        };
    }

    void UpdateLibraryName()
    {
        string name = CurrentLibrary?.Name ?? Path.GetFileName(Path.TrimEndingDirectorySeparator(store.Root));
        var row=Row(42);
        Right(row,DeskIcons.Glyph("down",12));
        row.Children.Add(new Border { Width=26, Height=28, CornerRadius=new CornerRadius(5), Background=Brush("#35475D"),
            Child=new TextBlock { Text="R", FontSize=16,FontWeight=FontWeights.Bold,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center } });
        var labels=new StackPanel { VerticalAlignment=VerticalAlignment.Center, Margin=new Thickness(7,0,0,0) };
        labels.Children.Add(new TextBlock { Text=name, FontWeight=FontWeights.SemiBold, TextTrimming=TextTrimming.CharacterEllipsis });
        labels.Children.Add(Caption(store.Data.StorageMode=="Link" ? "引用原文件" : "复制入库"));
        row.Children.Add(labels); libraryButton.Content=row;
        libraryButton.ToolTip = name + "\n" + store.Root;
        Title = "ReferenceDesk · " + name + " · 0.7.1";
    }

    ContextMenu LibraryMenu(bool switcher)
    {
        var menu = new ContextMenu();
        if (Catalog == null) return menu;
        if (switcher)
        {
            foreach (var entry in Catalog.Libraries)
            {
                var item = Menu(entry.Name, () => UseLibrary(entry, Catalog.Libraries));
                item.IsCheckable = true;
                item.IsChecked = IsCurrent(entry);
                item.IsEnabled = !IsCurrent(entry);
                item.ToolTip = entry.FullPath;
                menu.Items.Add(item);
            }
            menu.Items.Add(new Separator());
        }
        menu.Items.Add(Menu("新建 / 打开素材库…", AddLibrary));
        menu.Items.Add(Menu("重命名当前库…", RenameLibrary));
        menu.Items.Add(Menu("库设置 / 调整路径…", ChangeLibraryPath));
        var remove = new MenuItem { Header = "删除库登记" };
        foreach (var entry in Catalog.Libraries)
            remove.Items.Add(Menu(entry.Name, () => RemoveLibrary(entry)));
        menu.Items.Add(remove);
        return menu;
    }

    void UseLibrary(LibraryEntry entry, List<LibraryEntry> entries, bool allowNew = false)
    {
        if (importing || IsCurrent(entry)) return;
        if (!allowNew && !File.Exists(Path.Combine(entry.FullPath, "library.json")))
        {
            var folder = new OpenFolderDialog { Title = "素材库已移动，请选择包含 library.json 的新位置" };
            if (folder.ShowDialog(this) == true) RelinkLibrary(entry, folder.FolderName);
            return;
        }
        LibraryApp?.OpenLibrary(this, entry, entries);
    }

    void AddLibrary()
    {
        if (Catalog == null || importing) return;
        var setup = new LibrarySetup { Owner = this };
        if (setup.ShowDialog() != true || setup.Settings is not { } chosen) return;
        string path = Path.TrimEndingDirectorySeparator(chosen.FullPath);
        var existing = Catalog.Libraries.FirstOrDefault(e => e.FullPath.Equals(path, StringComparison.OrdinalIgnoreCase));
        if (existing != null) { UseLibrary(existing, Catalog.Libraries); return; }
        var name = Prompt("素材库名称", "输入素材库显示名称", Path.GetFileName(path));
        if (string.IsNullOrWhiteSpace(name)) return;
        var entry = new LibraryEntry(name, path, chosen.Mode);
        UseLibrary(entry, [.. Catalog.Libraries, entry], allowNew: true);
    }

    void RenameLibrary()
    {
        if (CurrentLibrary is not { } current || Catalog == null) return;
        var name = Prompt("重命名素材库", "输入新的显示名称", current.Name);
        if (string.IsNullOrWhiteSpace(name)) return;
        SaveCatalog(Catalog.Libraries.Select(e => e == current ? e with { Name = name } : e).ToList());
    }

    void ChangeLibraryPath()
    {
        if (importing || CurrentLibrary is not { } current) return;
        var dialog = new OpenFolderDialog { Title = "库设置：选择包含 library.json 的素材库位置", InitialDirectory = current.FullPath };
        if (dialog.ShowDialog(this) == true) RelinkLibrary(current, dialog.FolderName);
    }

    void RelinkLibrary(LibraryEntry entry, string path)
    {
        if (Catalog == null || importing) return;
        var replacement = entry with { Path = path };
        if (replacement.FullPath.Equals(entry.FullPath, StringComparison.OrdinalIgnoreCase)) return;
        if (!File.Exists(Path.Combine(replacement.FullPath, "library.json")) ||
            Catalog.Libraries.Any(e => e.FullPath.Equals(replacement.FullPath, StringComparison.OrdinalIgnoreCase)))
        {
            DeskDialog.Show(this, "请选择尚未登记、且包含 library.json 的素材库目录。");
            return;
        }
        LibraryApp?.OpenLibrary(this, replacement, Catalog.Libraries.Select(e => e == entry ? replacement : e).ToList());
    }

    void RemoveLibrary(LibraryEntry entry)
    {
        if (Catalog == null || importing) return;
        var remaining = Catalog.Libraries.Where(e => e != entry).ToList();
        if (DeskDialog.Show(this, $"删除「{entry.Name}」的库登记？磁盘上的库文件与素材会保留。", "删除库登记", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        if (!IsCurrent(entry)) { SaveCatalog(remaining); return; }
        var next = remaining.FirstOrDefault(e => File.Exists(Path.Combine(e.FullPath, "library.json")));
        if (next != null) { UseLibrary(next, remaining); return; }
        var previousPath = Catalog.Path;
        Catalog.Path = "";
        if (!SaveCatalog(remaining)) { Catalog.Path = previousPath; return; }
        Close();
        if (IsVisible)
        {
            Catalog.Path = previousPath;
            SaveCatalog([.. remaining, entry]);
        }
    }

    bool SaveCatalog(List<LibraryEntry> entries)
    {
        if (Catalog == null) return false;
        var previous = Catalog.Libraries;
        Catalog.Libraries = entries;
        try { Catalog.Save(); UpdateLibraryName(); return true; }
        catch (Exception ex)
        {
            Catalog.Libraries = previous;
            DeskDialog.Show(this, "无法保存库设置。\n" + ex.Message);
            return false;
        }
    }
}
