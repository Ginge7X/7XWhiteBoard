using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace ReferenceDesk;

internal static class DeskDialog
{
    public static MessageBoxResult Show(string message, string title = "ReferenceDesk") =>
        Show(Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive), message, title);

    public static MessageBoxResult Show(Window? owner, string message, string title = "ReferenceDesk", MessageBoxButton buttons = MessageBoxButton.OK)
    {
        var window = new Window
        {
            Title = title, Width = 460, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = owner?.IsVisible == true ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
            ShowInTaskbar = owner?.IsVisible != true
        };
        if (owner?.IsVisible == true) window.Owner = owner;
        var panel = new DockPanel { Margin = new Thickness(20) };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 15, 0, 0) };
        DockPanel.SetDock(actions, Dock.Bottom);
        panel.Children.Add(actions);
        panel.Children.Add(new ScrollViewer
        {
            MaxHeight = 330, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, FontSize = 14, Margin = new Thickness(0, 2, 8, 4) }
        });
        AutomationProperties.SetName(window, title);
        var accept = MainWindow.Button(buttons == MessageBoxButton.YesNo ? "确认" : "确定", (_, _) => window.DialogResult = true);
        accept.IsDefault = buttons != MessageBoxButton.YesNo;
        if (buttons == MessageBoxButton.YesNo) actions.Children.Add(new Button { Content = "取消", IsCancel = true, IsDefault = true });
        actions.Children.Add(accept);
        window.Content = panel;
        bool confirmed = window.ShowDialog() == true;
        return buttons == MessageBoxButton.YesNo ? (confirmed ? MessageBoxResult.Yes : MessageBoxResult.No) : MessageBoxResult.OK;
    }
}
