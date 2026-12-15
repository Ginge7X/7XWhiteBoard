using System.Text.Json;
namespace ReferenceDesk;
// One history per shared board. Playback sessions remain attached to surviving item IDs.
public sealed class BoardHistory
{
    readonly Board board;
    readonly List<string> states = [];
    int position;
    string Snapshot() => JsonSerializer.Serialize(new State(board.SnapEnabled, board.Items));
    public BoardHistory(Board board) { this.board = board; states.Add(Snapshot()); }
    public bool CanUndo => position > 0;
    public bool CanRedo => position + 1 < states.Count;
    public void Record()
    {
        var snapshot = Snapshot(); if (states[position] == snapshot) return;
        states.RemoveRange(position + 1, states.Count - position - 1); states.Add(snapshot); position++;
        if (states.Count > 101) { states.RemoveAt(0); position--; }
    }
    public bool Undo() => Restore(position - 1);
    public bool Redo() => Restore(position + 1);
    bool Restore(int next)
    {
        if (next < 0 || next >= states.Count) return false;
        var state = JsonSerializer.Deserialize<State>(states[next])!;
        var existing = board.Items.ToDictionary(i => i.Id);
        for (int i=0;i<state.Items.Count;i++)
        {
            var item=state.Items[i];if(!existing.TryGetValue(item.Id,out var live))continue;
            live.X=item.X;live.Y=item.Y;live.Width=item.Width;live.Height=item.Height;live.KeepAspect=item.KeepAspect;
            live.Text=item.Text;live.IsText=item.IsText;live.FontSize=item.FontSize;live.TextColor=item.TextColor;live.BackgroundColor=item.BackgroundColor;state.Items[i]=live;
        }
        board.Items = state.Items; board.SnapEnabled = state.SnapEnabled; position = next; return true;
    }
    public sealed record State(bool SnapEnabled, List<BoardItem> Items);
}
