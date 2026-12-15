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
                using var stream = File.OpenRead(path);
                var decoder = new GifBitmapDecoder(stream, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
                var list = new List<(BitmapSource, int)>();
                int count = Math.Min(decoder.Frames.Count, 240);
                double budgetPerFrame = (24d * 1024 * 1024) / Math.Max(1, count);
                foreach (var frame in decoder.Frames.Take(240))
                {
                    if (version != Volatile.Read(ref generation)) break;
                    int delay = 100; try { if (frame.Metadata is BitmapMetadata metadata && metadata.GetQuery("/grctlext/Delay") is ushort ticks) delay = Math.Max(20, ticks * 10); } catch { }
                    BitmapSource image = frame;
                    double ratio = Math.Min(1, Math.Min(width / (double)Math.Max(image.PixelWidth, image.PixelHeight), Math.Sqrt(budgetPerFrame / ((double)image.PixelWidth * image.PixelHeight * 4))));
                    if (ratio < 1) image = new TransformedBitmap(image, new System.Windows.Media.ScaleTransform(ratio, ratio));
                    var formatted = new FormatConvertedBitmap(image, System.Windows.Media.PixelFormats.Pbgra32, null, 0);
                    int stride = formatted.PixelWidth * 4;
                    var pixels = new byte[stride * formatted.PixelHeight];
                    formatted.CopyPixels(pixels, stride, 0);
                    var frameImage = BitmapSource.Create(formatted.PixelWidth, formatted.PixelHeight, 96, 96, formatted.Format, null, pixels, stride);
                    frameImage.Freeze();
                    list.Add((frameImage, delay));
                }
                return list;
            });
            if (!active || version != generation || decoded.Count == 0) return; frames = decoded; index = 0; Source = frames[0].Image; timer.Interval = TimeSpan.FromMilliseconds(frames[0].Delay); if (frames.Count > 1) timer.Start();
        }
        catch { active = false; }
    }
    public void Dispose() { active = false; generation++; timer.Stop(); frames.Clear(); Source = null; }
}
