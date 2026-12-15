using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace ReferenceDesk;
public static class ColorIndex
{
    public static readonly (string Name, string Hex)[] Palette = [("红", "#DC6464"), ("橙", "#D79A58"), ("黄", "#D7CA65"), ("绿", "#7DB078"), ("青", "#68B5B2"), ("蓝", "#668CC7"), ("紫", "#A581BA"), ("粉", "#D99DBB"), ("棕", "#88664C"), ("白", "#E5E7DE"), ("灰", "#888E8C"), ("黑", "#333939")];
    public static void Update(LibraryStore store, Asset asset)
    {
        try
        {
            var source = LibraryStore.LoadImage(store.PreviewPath(asset), 64);
            var image = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
            int stride = image.PixelWidth * 4; var pixels = new byte[stride * image.PixelHeight]; image.CopyPixels(pixels, stride, 0);
            var counts = new Dictionary<string, int>();
            for (int i = 0; i < pixels.Length; i += 4)
            {
                if (pixels[i + 3] < 128) continue;
                string bucket = Classify(pixels[i + 2], pixels[i + 1], pixels[i]);
                counts[bucket] = counts.GetValueOrDefault(bucket) + 1;
            }
            var total = counts.Values.Sum();
            asset.Colors = counts.OrderByDescending(k => k.Value).Where(k => k.Value >= total * .07).Take(4).Select(k => k.Key).ToList();
        }
        catch { asset.Colors = []; }
    }
    internal static string Classify(byte red, byte green, byte blue)
    {
        double r = red / 255.0, g = green / 255.0, b = blue / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), delta = max - min;
        if (max < .18) return "黑";
        if (delta < .10 || delta / Math.Max(.01, max) < .17) return max > .83 ? "白" : "灰";
        double hue = max == r ? 60 * ((g - b) / delta % 6) : max == g ? 60 * ((b - r) / delta + 2) : 60 * ((r - g) / delta + 4);
        if (hue < 0) hue += 360;
        if (hue is >= 12 and < 65 && max < .64) return "棕";
        if (hue < 18 || hue >= 345) return "红";
        if (hue < 45) return "橙"; if (hue < 70) return "黄"; if (hue < 165) return "绿"; if (hue < 200) return "青"; if (hue < 260) return "蓝"; if (hue < 300) return "紫"; return "粉";
    }
}
