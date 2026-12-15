using System.Windows;
using System.Windows.Controls;
namespace ReferenceDesk;
public sealed class BoardWindow : Window
{
    readonly BoardView view;
    readonly CheckBox pin;
    public BoardView View => view;
    public BoardWindow(LibraryStore store, Board board)
    {
        Title = "ReferenceDesk · " + board.Name; Width = Math.Min(1100, SystemParameters.WorkArea.Width - 40); Height = Math.Min(760, SystemParameters.WorkArea.Height - 40); MinWidth = 650; MinHeight = 400; Topmost = true;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var root = new DockPanel(); Content = root;
        pin = new CheckBox { Content = "始终置顶", IsChecked = true };
        pin.Checked += (_, _) => Topmost = true; pin.Unchecked += (_, _) => Topmost = false;
        StateChanged += (_, _) => { if (WindowState == WindowState.Maximized) pin.IsChecked = false; };
        DockPanel.SetDock(pin, Dock.Top); root.Children.Add(pin);
        view = new BoardView(store, board); root.Children.Add(view);
        Closing += (_, e) => { if (!view.Flush()) e.Cancel = true; };
        Action<object?> rename = _ => Title = "ReferenceDesk · " + board.Name;
        store.BoardChanged += rename;
        Closed += (_, _) => { view.Dispose(); store.BoardChanged -= rename; };
    }
    public void Reload() => view.Reload();
    public void Present(bool maximize)
    {
        pin.IsChecked = !maximize;
        WindowState = maximize ? WindowState.Maximized : WindowState.Normal;
        Show(); Activate();
    }
}
