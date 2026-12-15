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
    LodPreview? picture;
    FrameworkElement? zoomSurface;
    readonly ScaleTransform zoomScale = new(1, 1);
    readonly TranslateTransform zoomOffset = new();
    readonly TransformGroup zoomTransform = new();
    readonly DispatcherTimer zoomTimer = new() { Interval = TimeSpan.FromMilliseconds(85) };
    string? imagePath;
    public MediaWindow(LibraryStore store, Asset asset, IReadOnlyList<Asset>? sequence = null)
    {
        Width = Math.Min(1000, SystemParameters.WorkArea.Width - 40); Height = Math.Min(780, SystemParameters.WorkArea.Height - 40); WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var items = sequence?.ToList() ?? [asset];
        int index = items.IndexOf(asset);
        if (index < 0) { items.Insert(0, asset); index = 0; }
        zoomTransform.Children.Add(zoomScale);
        zoomTransform.Children.Add(zoomOffset);
        zoomTimer.Tick += (_, _) => { zoomTimer.Stop(); RequestPicture(); };
        SizeChanged += (_, _) => RequestPicture();
        PreviewMouseWheel += ZoomPreview;
        Closed += (_, _) => { zoomTimer.Stop(); picture?.Release(); active?.Dispose(); };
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
        picture?.Release();
        picture = null;
        imagePath = null;
        active?.Dispose(); active = null;
        zoomSurface = null;
        zoomScale.ScaleX = zoomScale.ScaleY = 1;
        zoomOffset.X = zoomOffset.Y = 0;
        Title = count > 1 ? $"{asset.Name} · {index + 1}/{count} · ← →" : asset.Name;
        if (asset.Kind != "Video")
        {
            if (MediaKind.Of(asset) == "GIF")
            {
                var gif = new GifImage(store.PathFor(asset), 1600) { Stretch = Stretch.Uniform };
                active = gif;
                gif.Loaded += (_, _) => gif.Activate();
                SetZoomSurface(gif);
                return;
            }
            imagePath = store.PathFor(asset);
            if (!File.Exists(imagePath))
            {
                Content = new TextBlock { Text = "素材文件离线", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                return;
            }
            var image = new Image { Stretch = Stretch.Uniform };
            picture = new LodPreview(image);
            image.Loaded += (_, _) => RequestPicture();
            SetZoomSurface(image);
            return;
        }
        var player = new VideoPlayerControl(store, asset, autoPlay: true); Content = player;
        zoomSurface = player.VideoSurface;
        zoomSurface.RenderTransform = zoomTransform;
        active = player;
    }

    void SetZoomSurface(FrameworkElement surface)
    {
        zoomSurface = surface;
        surface.RenderTransform = zoomTransform;
        var clip = new Grid { ClipToBounds = true, Background = Brushes.Black };
        clip.Children.Add(surface);
        Content = clip;
    }

    void ZoomPreview(object sender, MouseWheelEventArgs e)
    {
        if (zoomSurface?.Parent is not FrameworkElement viewport) return;
        Point position = e.GetPosition(viewport);
        if (!new Rect(viewport.RenderSize).Contains(position)) return;
        double previous = zoomScale.ScaleX;
        double next = Math.Clamp(previous * (e.Delta > 0 ? 1.2 : 1 / 1.2), .35, 10);
        double ratio = next / previous;
        zoomOffset.X = position.X - (position.X - zoomOffset.X) * ratio;
        zoomOffset.Y = position.Y - (position.Y - zoomOffset.Y) * ratio;
        zoomScale.ScaleX = zoomScale.ScaleY = next;
        if (Math.Abs(next - 1) < .001) zoomOffset.X = zoomOffset.Y = 0;
        if (!zoomTimer.IsEnabled) zoomTimer.Start();
        e.Handled = true;
    }

    void RequestPicture()
    {
        if (picture == null || imagePath == null || zoomSurface == null) return;
        var dpi = VisualTreeHelper.GetDpi(this);
        picture.Show(imagePath, Math.Max(zoomSurface.ActualWidth * dpi.DpiScaleX, zoomSurface.ActualHeight * dpi.DpiScaleY) * zoomScale.ScaleX);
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
