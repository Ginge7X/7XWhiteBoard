using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace ReferenceDesk;
public sealed class LibrarySettings
{
    public List<LibraryEntry> Libraries { get; set; } = [];
    public string Path { get; set; } = "";
    public string Mode { get; set; } = "Copy";
    public static string SettingsFile => System.IO.Path.Combine(AppPaths.BaseDirectory, "ReferenceDesk.settings.json");
    [System.Text.Json.Serialization.JsonIgnore]
    public string FullPath => System.IO.Path.GetFullPath(Path, AppPaths.BaseDirectory);
    public void Save()
    {
        var relative = Path.Length == 0 ? "" : System.IO.Path.GetRelativePath(AppPaths.BaseDirectory, FullPath);
        if (!relative.StartsWith("..")) Path = relative;
        string temp = SettingsFile + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(this));
        File.Move(temp, SettingsFile, true);
    }
    public static LibrarySettings? Load()
    {
        try { return File.Exists(SettingsFile) ? JsonSerializer.Deserialize<LibrarySettings>(File.ReadAllText(SettingsFile)) : null; }
        catch { return null; }
    }
}
public sealed record LibraryEntry(string Name, string Path, string Mode)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public string FullPath => System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(Path, AppPaths.BaseDirectory));
}
public sealed class LibrarySetup : Window
{
    readonly TextBox path = new() { IsReadOnly = true };
    readonly RadioButton copy = new() { Content = "复制到素材库（推荐）", IsChecked = true, Margin = new Thickness(8) };
    readonly RadioButton link = new() { Content = "仅引用原文件（不复制）", Margin = new Thickness(8) };
    public LibrarySettings? Settings { get; private set; }
    public LibrarySetup()
    {
        Title = "ReferenceDesk · 创建或打开素材库"; Width = 650; Height = 530; ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var panel = new StackPanel { Margin = new Thickness(28) }; Content = panel;
        panel.Children.Add(new TextBlock { Text = "先安放灵感，再开始创作。", FontSize = 25, Margin = new Thickness(0, 0, 0, 12) });
        panel.Children.Add(new TextBlock { Text = "选择素材库文件夹。可打开第一版的 Data 文件夹，原有图片和白板会保留。", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 16) });
        panel.Children.Add(path);
        panel.Children.Add(MainWindow.Button("选择素材库路径…", (_, _) =>
        {
            var d = new OpenFolderDialog(); if (d.ShowDialog() != true) return;
            path.Text = d.FolderName; copy.IsEnabled = link.IsEnabled = true;
            var metadata = System.IO.Path.Combine(d.FolderName, "library.json");
            if (!File.Exists(metadata)) return;
            try
            {
                using var json = JsonDocument.Parse(File.ReadAllText(metadata));
                var mode = json.RootElement.TryGetProperty("StorageMode", out var value) ? value.GetString() : "Copy";
                copy.IsChecked = mode != "Link"; link.IsChecked = mode == "Link";
                copy.IsEnabled = link.IsEnabled = false;
            }
            catch { MessageBox.Show(this, "所选目录的资料库无法读取，打开时将显示详细错误。请保留原文件。"); }
        }));
        panel.Children.Add(copy);
        panel.Children.Add(new TextBlock { Text = "原素材不变，完整副本存入所选路径的 Images 子目录。搬迁时复制整个库。", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(10, 0, 10, 10) });
        panel.Children.Add(link);
        panel.Children.Add(new TextBlock { Text = "素材保留在原位置，库中仅保存绝对路径；原文件移动或离线后将无法查看。", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(10, 0, 10, 10) });
        panel.Children.Add(new TextBlock { Text = "已有库沿用原存储方式。设置与库路径保存在 EXE 旁，素材始终存放在你选择的位置。", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(10) });
        panel.Children.Add(MainWindow.Button("确认位置并打开素材库", (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(path.Text)) { MessageBox.Show(this, "请先选择路径。"); return; }
            Settings = new LibrarySettings { Path = path.Text, Mode = copy.IsChecked == true ? "Copy" : "Link" }; DialogResult = true;
        }));
    }
}
