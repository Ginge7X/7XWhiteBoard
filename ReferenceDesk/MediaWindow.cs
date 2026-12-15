using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace ReferenceDesk;
public sealed class MediaWindow : Window
{
    public MediaWindow(LibraryStore store, Asset asset)
    {
        Title = asset.Name; Width = Math.Min(1000, SystemParameters.WorkArea.Width - 40); Height = Math.Min(780, SystemParameters.WorkArea.Height - 40); WindowStartupLocation = WindowStartupLocation.CenterScreen;
        if (asset.Kind != "Video")
        {
            try { Content = new Image { Source = LibraryStore.LoadImage(store.PathFor(asset), 0), Stretch = Stretch.Uniform }; }
            catch (Exception ex) { Content = new TextBlock { Text = "无法预览：" + ex.Message, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(30) }; }
            return;
        }
        var root = new DockPanel(); Content = root;
        var video = new MediaElement { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Manual, Stretch = Stretch.Uniform, Source = new Uri(store.PathFor(asset)), Volume = .5 };
        var bar = new StackPanel { Orientation = Orientation.Horizontal };
        DockPanel.SetDock(bar, Dock.Bottom); root.Children.Add(bar);
        bar.Children.Add(MainWindow.Button("播放", (_, _) => video.Play()));
        bar.Children.Add(MainWindow.Button("暂停", (_, _) => video.Pause()));
        var seek = new Slider { Width = 420, Minimum = 0, Maximum = 100, Margin = new Thickness(14), VerticalAlignment = VerticalAlignment.Center };
        bool updating = false;
        seek.ValueChanged += (_, _) => { if (!updating && video.NaturalDuration.HasTimeSpan) video.Position = TimeSpan.FromSeconds(video.NaturalDuration.TimeSpan.TotalSeconds * seek.Value / 100); };
        bar.Children.Add(seek);
        var time = new TextBlock { VerticalAlignment = VerticalAlignment.Center }; bar.Children.Add(time);
        root.Children.Add(video);
        Loaded += (_, _) => video.Play();
        video.MediaOpened += (_, _) => video.Play();
        video.MediaEnded += (_, _) => video.Pause();
        video.MediaFailed += (_, e) => MessageBox.Show(this, "系统解码器无法播放此视频，原文件已保留。可使用外部播放器。\n" + e.ErrorException.Message);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        timer.Tick += (_, _) => { if (!video.NaturalDuration.HasTimeSpan) return; updating = true; seek.Value = video.Position.TotalSeconds / Math.Max(1, video.NaturalDuration.TimeSpan.TotalSeconds) * 100; time.Text = $"{video.Position:hh\\:mm\\:ss} / {video.NaturalDuration.TimeSpan:hh\\:mm\\:ss}"; updating = false; };
        timer.Start(); Closed += (_, _) => { timer.Stop(); video.Close(); };
    }
}
public static class VideoPreview
{
    public static async Task<bool> Generate(LibraryStore store, Asset asset)
    {
        if (asset.Kind != "Video" || File.Exists(store.PreviewPath(asset))) return true;
        var player = new MediaPlayer { Volume = 0, ScrubbingEnabled = true };
        var ready = new TaskCompletionSource<bool>();
        player.MediaOpened += (_, _) => ready.TrySetResult(true);
        player.MediaFailed += (_, _) => ready.TrySetResult(false);
        try
        {
            player.Open(new Uri(store.PathFor(asset)));
            if (await Task.WhenAny(ready.Task, Task.Delay(6000)) != ready.Task || !await ready.Task) return false;
            player.Play(); player.Pause();
            if (player.NaturalVideoWidth <= 0 || player.NaturalVideoHeight <= 0) return false;
            double duration = player.NaturalDuration.HasTimeSpan ? player.NaturalDuration.TimeSpan.TotalSeconds : 0;
            foreach (var (fraction, index) in new[] { (.1, 0), (.5, 1), (.9, 2) })
            {
                player.Position = TimeSpan.FromSeconds(duration * fraction);
                await Task.Delay(700);
                int width = 480, height = Math.Max(1, (int)(480.0 * player.NaturalVideoHeight / player.NaturalVideoWidth));
                var drawing = new DrawingVisual();
                using (var dc = drawing.RenderOpen()) dc.DrawVideo(player, new Rect(0, 0, width, height));
                var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); bitmap.Render(drawing);
                var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
                var path = index == 0 ? store.PreviewPath(asset) : Path.Combine(store.Root, "Previews", asset.Id + $"-{index}.png");
                using var file = File.Create(path); encoder.Save(file);
            }
            return true;
        }
        catch { return false; }
        finally { player.Close(); }
    }
}
