using System.Windows;
using System.Windows.Controls;
namespace ReferenceDesk;
public sealed class BoardWindow : Window
{
    readonly BoardView view;
    public BoardView View => view;
    public BoardWindow(LibraryStore store, Board board)
    {
        Title = "ReferenceDesk · " + board.Name; Width = 1100; Height = 760; MinWidth = 650; MinHeight = 400; Topmost = true;
        var root = new DockPanel(); Content = root;
        var pin = new CheckBox { Content = "始终置顶", IsChecked = true };
        pin.Checked += (_, _) => Topmost = true; pin.Unchecked += (_, _) => Topmost = false;
        DockPanel.SetDock(pin, Dock.Top); root.Children.Add(pin);
        view = new BoardView(store, board); root.Children.Add(view);
        Closing += (_, e) => { if (!view.Flush()) e.Cancel = true; };
        Closed += (_, _) => view.Dispose();
    }
    public void Reload() => view.Reload();
}
