using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace ReferenceDesk;
public sealed class VideoPlayerControl : UserControl, IDisposable
{
    readonly MediaElement media = new() { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Manual, Stretch = Stretch.Uniform, ScrubbingEnabled = true };
    readonly Image poster = new() { Stretch = Stretch.Uniform };
    readonly ScrubBar seek = new() { Margin = new Thickness(10, 4, 10, 8), IsEnabled = false, ToolTip = "拖动预览时间，松开跳转" };
    readonly TextBlock time = new() { FontSize = 10, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(5) };
    readonly Button play, mute;
    readonly PlaybackSession session;
    readonly string source;
    readonly SeekGesture gesture;
    readonly DispatcherTimer ticker = new() { Interval = TimeSpan.FromMilliseconds(200) };
    readonly DispatcherTimer keySeek = new() { Interval = TimeSpan.FromMilliseconds(150) };
    bool opened, ready, disposed, muted;
    double pendingSeek;
    public int DecoderSeekCount { get; private set; }
    public VideoPlayerControl(LibraryStore store, Asset asset, PlaybackSession? shared = null, bool autoPlay = false)
    {
        source = store.PathFor(asset); session = shared ?? new();
        session.Register(this);
        var root = new Grid(); root.RowDefinitions.Add(new RowDefinition()); root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); Content = root;
        var visual = new Grid { Background = Brushes.Black }; visual.Children.Add(media); visual.Children.Add(poster); root.Children.Add(visual);
        try { poster.Source = LibraryStore.LoadImage(store.PreviewPath(asset), 800); } catch { }
        var controls = new StackPanel { Background = new SolidColorBrush(Color.FromRgb(25, 32, 32)) }; Grid.SetRow(controls, 1); root.Children.Add(controls);
        var row = new DockPanel(); controls.Children.Add(row);
        play = MainWindow.Button("▶", (_, _) => Toggle()); play.Padding = new Thickness(9, 4, 9, 4); play.ToolTip = "播放 / 暂停"; row.Children.Add(play);
        mute = MainWindow.Button("声音", (_, _) => { muted = !muted; ApplyVolume(); }); mute.Padding = new Thickness(8, 4, 8, 4); DockPanel.SetDock(mute, Dock.Right); row.Children.Add(mute); row.Children.Add(time); controls.Children.Add(seek);
        gesture = new SeekGesture(value => SeekTo(value));
        seek.Started += () => { keySeek.Stop(); gesture.Begin(seek.Value); media.Pause(); };
        seek.Previewed += value => { gesture.Preview(value); ShowTime(value * Duration); };
        seek.Committed += () => gesture.End();
        seek.KeyboardChanged += () => { if (!ready) return; keySeek.Stop(); keySeek.Start(); };
        keySeek.Tick += (_, _) => { keySeek.Stop(); SeekTo(seek.Value); };
        media.MediaOpened += (_, _) => { if (disposed) return; ready = true; seek.IsEnabled = true; poster.Visibility = Visibility.Collapsed; CommitPosition(pendingSeek); ApplyPlayback(); };
        media.MediaEnded += (_, _) => { if (disposed) return; CommitPosition(0); poster.Visibility = Visibility.Visible; session.Update(this, 0, false, PlaybackChange.Pause); };
        media.MediaFailed += (_, e) => { if (disposed) return; ready = false; opened = false; seek.IsEnabled = false; time.Text = "无法解码 / 文件离线"; time.ToolTip = e.ErrorException.Message; poster.Visibility = Visibility.Visible; media.Close(); media.Source = null; };
        session.Changed += OnSession;
        ticker.Tick += (_, _) =>
        {
            if (!ready || gesture.Active || keySeek.IsEnabled) return;
            seek.Value = Duration > 0 ? media.Position.TotalSeconds / Duration : 0;
            ShowTime(media.Position.TotalSeconds);
            if (session.Playing && ReferenceEquals(session.Leader, this)) session.Update(this, media.Position.TotalSeconds, true, PlaybackChange.Position);
        };
        ticker.Start(); Loaded += (_, _) => { if (autoPlay && !opened) Toggle(); else if (session.Playing) EnsureOpen(); };
        time.Text = "点击 ▶ 播放";
    }
    double Duration => media.NaturalDuration.HasTimeSpan ? media.NaturalDuration.TimeSpan.TotalSeconds : 0;
    void ShowTime(double position) => time.Text = $"{TimeSpan.FromSeconds(Math.Max(0, position)):mm\\:ss} / {TimeSpan.FromSeconds(Duration):mm\\:ss}";
    void Toggle()
    {
        var playing = !session.Playing;
        session.Update(this, ready ? media.Position.TotalSeconds : session.Position, playing, playing ? PlaybackChange.Play : PlaybackChange.Pause);
        EnsureOpen(); ApplyPlayback();
    }
    void EnsureOpen()
    {
        if (opened || disposed) return;
        opened = true; pendingSeek = session.Position;
        media.Source = new Uri(Path.GetFullPath(source)); media.Play();
    }
    void SeekTo(double fraction)
    {
        if (!ready || Duration <= 0) return;
        double target = Math.Clamp(fraction, 0, 1) * Duration;
        CommitPosition(target); session.Update(this, target, session.Playing, PlaybackChange.Seek); ApplyPlayback();
    }
    void CommitPosition(double seconds) { media.Position = TimeSpan.FromSeconds(Math.Max(0, seconds)); DecoderSeekCount++; }
    void OnSession(object sender, PlaybackChange change)
    {
        if (disposed) return;
        if (session.Playing) EnsureOpen();
        if (!ReferenceEquals(sender, this))
        {
            pendingSeek = session.Position;
            if (ready && !gesture.Active && (change == PlaybackChange.Seek || Math.Abs(media.Position.TotalSeconds - session.Position) > 1.5)) CommitPosition(session.Position);
        }
        if (change != PlaybackChange.Position) ApplyPlayback();
    }
    void ApplyPlayback()
    {
        play.Content = session.Playing ? "Ⅱ" : "▶"; ApplyVolume();
        if (!ready) return;
        if (session.Playing && !gesture.Active) { poster.Visibility = Visibility.Collapsed; media.Play(); } else media.Pause();
    }
    void ApplyVolume() { media.Volume = !muted && ReferenceEquals(session.Leader, this) ? .5 : 0; mute.Content = muted ? "静音" : "声音"; }
    public void Dispose()
    {
        if (disposed) return;
        disposed = true; gesture.Cancel(); keySeek.Stop(); ticker.Stop(); session.Changed -= OnSession; session.Unregister(this); media.Close();
    }
}
