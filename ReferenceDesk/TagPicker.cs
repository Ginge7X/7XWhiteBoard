using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
namespace ReferenceDesk;
public sealed class TagPicker : UserControl
{
    readonly Button button = new() { HorizontalContentAlignment = HorizontalAlignment.Left };
    readonly Popup popup = new() { StaysOpen = false, AllowsTransparency = true, Placement = PlacementMode.Bottom };
    readonly StackPanel options = new();
    readonly HashSet<string> selected = new(StringComparer.OrdinalIgnoreCase);
    public event Action<string>? Changed;
    public event Action? AddRequested;
    public TagPicker()
    {
        Content = button; popup.PlacementTarget = button;
        var panel = new DockPanel(); var add = MainWindow.Button("＋ 新建标签", (_, _) => { popup.IsOpen = false; AddRequested?.Invoke(); }); DockPanel.SetDock(add, Dock.Bottom); panel.Children.Add(add); panel.Children.Add(new ScrollViewer { Content = options, MaxHeight = 260, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        popup.Child = new Border { MinWidth = 235, Background = new SolidColorBrush(Color.FromRgb(30, 40, 38)), BorderBrush = Brushes.DarkSeaGreen, BorderThickness = new Thickness(1), Padding = new Thickness(6), CornerRadius = new CornerRadius(5), Child = panel };
        button.Click += (_, _) => popup.IsOpen = !popup.IsOpen;
        button.PreviewKeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) { popup.IsOpen = false; e.Handled = true; } };
        panel.PreviewKeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) { popup.IsOpen = false; button.Focus(); e.Handled = true; } };
        Unloaded += (_, _) => popup.IsOpen = false;
    }
    public void Set(IEnumerable<string> all, string value)
    {
        selected.Clear(); selected.UnionWith(BatchEditDialog.SplitTags(value)); options.Children.Clear();
        foreach (var tag in all.Concat(selected).Distinct(StringComparer.OrdinalIgnoreCase).Order())
        {
            var check = new CheckBox { Content = tag, IsChecked = selected.Contains(tag) };
            check.Checked += (_, _) => { selected.Add(tag); Publish(); }; check.Unchecked += (_, _) => { selected.Remove(tag); Publish(); }; options.Children.Add(check);
        }
        Caption();
    }
    void Caption() { button.Content = selected.Count == 0 ? "选择标签  ▾" : $"{selected.Count} 个标签  ▾"; button.ToolTip = string.Join("、", selected); }
    void Publish() { Caption(); Changed?.Invoke(string.Join(", ", selected)); }
}
