using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
namespace ReferenceDesk;
public sealed class GifImage : Image, IDisposable
{
    readonly string path; readonly int width;
    readonly DispatcherTimer timer = new();
    List<(BitmapSource Image, int Delay)> frames = [];
    int index, generation; bool active;
    public GifImage(string path, int width = 800)
    {
        this.path = path; this.width = width;
        timer.Tick += (_, _) => { if (frames.Count == 0) return; index = (index + 1) % frames.Count; Source = frames[index].Image; timer.Interval = TimeSpan.FromMilliseconds(frames[index].Delay); };
        Unloaded += (_, _) => Dispose();
    }
    public async void Activate()
    {
        if (active) return; active = true; int version = ++generation;
        try
        {
            var decoded = await Task.Run(() =>
            {
                using var stream = File.OpenRead(path); var decoder = new GifBitmapDecoder(stream, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad); var list = new List<(BitmapSource, int)>();
                foreach (var frame in decoder.Frames.Take(240))
                {
                    int delay = 100; try { if (frame.Metadata is BitmapMetadata metadata && metadata.GetQuery("/grctlext/Delay") is ushort ticks) delay = Math.Max(20, ticks * 10); } catch { }
                    BitmapSource image = frame;
                    if (image.PixelWidth > width) { var ratio = width / (double)image.PixelWidth; image = new TransformedBitmap(image, new System.Windows.Media.ScaleTransform(ratio, ratio)); }
                    image.Freeze(); list.Add((image, delay));
                }
                return list;
            });
            if (!active || version != generation || decoded.Count == 0) return; frames = decoded; index = 0; Source = frames[0].Image; timer.Interval = TimeSpan.FromMilliseconds(frames[0].Delay); if (frames.Count > 1) timer.Start();
        }
        catch { active = false; }
    }
    public void Dispose() { active = false; generation++; timer.Stop(); frames.Clear(); Source = null; }
}
