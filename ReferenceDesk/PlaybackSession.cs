namespace ReferenceDesk;

public enum PlaybackChange { Play, Pause, Seek, Position }
public sealed class PlaybackSession
{
    readonly HashSet<object> members = [];
    public double Position { get; private set; }
    public bool Playing { get; private set; }
    public object? Leader { get; private set; }
    public event Action<object, PlaybackChange>? Changed;
    public void Register(object member) { members.Add(member); Leader ??= member; }
    public void Unregister(object member)
    {
        members.Remove(member);
        if (!ReferenceEquals(Leader, member)) return;
        Leader = members.FirstOrDefault();
        if (Leader == null) { Playing = false; return; }
        Changed?.Invoke(member, Playing ? PlaybackChange.Play : PlaybackChange.Pause);
    }
    public void Update(object sender, double position, bool playing, PlaybackChange change)
    {
        Position = Math.Max(0, position); Playing = playing;
        if (change != PlaybackChange.Position) Leader = sender;
        Changed?.Invoke(sender, change);
    }
}
// Pointer movement changes only the preview; one release means one decoder seek.
public sealed class SeekGesture(Action<double> commit)
{
    public bool Active { get; private set; }
    public double Target { get; private set; }
    public int Commits { get; private set; }
    public void Begin(double value) { Active = true; Target = value; }
    public void Preview(double value) { if (Active) Target = Math.Clamp(value, 0, 1); }
    public void End() { if (!Active) return; Active = false; Commits++; commit(Target); }
    public void Cancel() => Active = false;
}
