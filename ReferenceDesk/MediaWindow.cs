using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Input;
using System.Windows.Controls.Primitives;

namespace ReferenceDesk;
public sealed class MediaWindow : Window
{
    IDisposable? active;
    public MediaWindow(LibraryStore store, Asset asset, IReadOnlyList<Asset>? sequence = null)
    {
        Width = Math.Min(1000, SystemParameters.WorkArea.Width - 40); Height = Math.Min(780, SystemParameters.WorkArea.Height - 40); WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var items = sequence?.ToList() ?? [asset];
        int index = items.IndexOf(asset);
        if (index < 0) { items.Insert(0, asset); index = 0; }
        Closed += (_, _) => active?.Dispose();
        PreviewKeyDown += (_, e) =>
        {
            if (items.Count < 2 || e.Key is not (Key.Left or Key.Right) || Keyboard.FocusedElement is ScrubBar or Slider) return;
            int next = Math.Clamp(index + (e.Key == Key.Left ? -1 : 1), 0, items.Count - 1);
            if (next != index) { index = next; Display(store, items[index], index, items.Count); }
            e.Handled = true;
        };
        Display(store, asset, index, items.Count);
    }

    void Display(LibraryStore store, Asset asset, int index, int count)
    {
        active?.Dispose(); active = null;
        Title = count > 1 ? $"{asset.Name} · {index + 1}/{count} · ← →" : asset.Name;
        if (asset.Kind != "Video")
        {
            if (MediaKind.Of(asset) == "GIF")
            {
                var gif = new GifImage(store.PathFor(asset), 1600) { Stretch = Stretch.Uniform };
                active = gif;
                gif.Loaded += (_, _) => gif.Activate();
                Content = gif;
                return;
            }
            try { Content = new Image { Source = LibraryStore.LoadImage(store.PathFor(asset), 0), Stretch = Stretch.Uniform }; }
            catch (Exception ex) { Content = new TextBlock { Text = "无法预览：" + ex.Message, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(30) }; }
            return;
        }
        var player = new VideoPlayerControl(store, asset, autoPlay: true); Content = player;
        active = player;
    }
}
public static class VideoPreview
{
    public static async Task<bool> Generate(LibraryStore store, Asset asset, bool durationOnly = false)
    {
        if (asset.Kind != "Video") return true;
        bool existingPreview = File.Exists(store.PreviewPath(asset));
        if (asset.DurationSeconds.HasValue && (existingPreview || durationOnly)) return true;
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
            if (duration > 0) asset.DurationSeconds = duration;
            if (durationOnly || existingPreview) return true;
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
