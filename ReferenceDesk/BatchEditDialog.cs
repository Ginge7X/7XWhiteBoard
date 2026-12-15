using System.Windows;
using System.Windows.Controls;
namespace ReferenceDesk;
public sealed class BatchEditDialog : Window
{
    readonly TextBox pattern = new(), category = new(), tags = new(), notes = new();
    readonly CheckBox rename = new() { Content = "批量重命名" }, setCategory = new() { Content = "设置分类" }, setTags = new() { Content = "设置标签" }, setNotes = new() { Content = "设置备注" };
    readonly CheckBox append = new() { Content = "追加标签（不勾选则替换；空白可清空）", IsChecked = true };
    readonly IReadOnlyList<Asset> assets;
    public BatchEditDialog(IReadOnlyList<Asset> assets)
    {
        this.assets = assets; Title = $"批量编辑 · {assets.Count} 项素材"; Width = 560; Height = 690; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var panel = new StackPanel { Margin = new Thickness(20) }; Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        panel.Children.Add(new TextBlock { Text = $"将修改 {assets.Count} 项素材，仅应用已勾选的字段。", TextWrapping = TextWrapping.Wrap, FontSize = 15 });
        panel.Children.Add(rename); panel.Children.Add(pattern); pattern.Text = "{name}_{n}";
        panel.Children.Add(new TextBlock { Text = "{name} 原显示名 · {n} 从 001 连续编号\n只修改素材库内名称，不修改磁盘上的原文件名。", Margin = new Thickness(8), TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(setCategory); panel.Children.Add(category); panel.Children.Add(setTags); panel.Children.Add(tags); panel.Children.Add(append); panel.Children.Add(setNotes); notes.Height = 90; notes.AcceptsReturn = true; panel.Children.Add(notes);
        panel.Children.Add(MainWindow.Button("应用到选中素材", (_, _) =>
        {
            if (rename.IsChecked == true && string.IsNullOrWhiteSpace(pattern.Text)) { MessageBox.Show(this, "请输入名称模板。"); return; }
            int i = 0;
            foreach (var asset in assets)
            {
                if (rename.IsChecked == true) asset.Name = Rename(pattern.Text.Trim(), asset.Name, ++i);
                if (setCategory.IsChecked == true) asset.Category = category.Text.Trim();
                if (setTags.IsChecked == true) asset.Tags = append.IsChecked == true ? JoinTags(asset.Tags, tags.Text) : JoinTags(tags.Text);
                if (setNotes.IsChecked == true) asset.Notes = notes.Text;
            }
            DialogResult = true;
        }));
    }
    internal static string Rename(string pattern, string old, int number) => pattern.Replace("{name}", old).Replace("{n}", number.ToString("000"));
    public static string[] SplitTags(string value) => value.Split(new[] { ',', '，', ';', '；' }, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
    public static string JoinTags(params string[] values) => string.Join(", ", values.SelectMany(SplitTags).Distinct(StringComparer.OrdinalIgnoreCase));
}
