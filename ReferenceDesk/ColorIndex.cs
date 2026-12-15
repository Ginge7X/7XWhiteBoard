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
            var bins = new Dictionary<int, (int R, int G, int B, int Count)>();
            for (int i = 0; i < pixels.Length; i += 4)
            {
                if (pixels[i + 3] < 128) continue;
                string bucket = Classify(pixels[i + 2], pixels[i + 1], pixels[i]);
                counts[bucket] = counts.GetValueOrDefault(bucket) + 1;
                int r = pixels[i + 2], g = pixels[i + 1], b = pixels[i], key = (r / 32 << 6) | (g / 32 << 3) | b / 32;
                var bin = bins.GetValueOrDefault(key); bins[key] = (bin.R + r, bin.G + g, bin.B + b, bin.Count + 1);
            }
            var total = counts.Values.Sum();
            asset.Colors = counts.OrderByDescending(k => k.Value).Where(k => k.Value >= total * .07).Take(4).Select(k => k.Key).ToList();
            asset.DominantColors = bins.Values.OrderByDescending(v => v.Count).Where(v => v.Count >= total * .02).Take(12).Select(v => $"#{v.R / v.Count:X2}{v.G / v.Count:X2}{v.B / v.Count:X2}").ToList();
        }
        catch { asset.Colors = []; }
    }
    public static bool Matches(Asset asset, string filter, double tolerance = 32)
    {
        if (!filter.StartsWith('#')) return asset.Colors.Contains(filter);
        try { var target = (Color)ColorConverter.ConvertFromString(filter); return asset.DominantColors.Any(hex => Distance(target, (Color)ColorConverter.ConvertFromString(hex)) <= tolerance); } catch { return false; }
    }
    // CIE Lab distance distinguishes nearby custom colors from broad named families.
    public static double Distance(Color a, Color b)
    {
        static (double L, double A, double B) Lab(Color c)
        {
            static double Linear(byte value) { double v = value / 255d; return v <= .04045 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4); }
            static double F(double v) => v > .008856 ? Math.Cbrt(v) : 7.787 * v + 16d / 116;
            double r = Linear(c.R), g = Linear(c.G), b = Linear(c.B);
            double x = F((r * .4124 + g * .3576 + b * .1805) / .95047), y = F(r * .2126 + g * .7152 + b * .0722), z = F((r * .0193 + g * .1192 + b * .9505) / 1.08883);
            return (116 * y - 16, 500 * (x - y), 200 * (y - z));
        }
        var x = Lab(a); var y = Lab(b); return Math.Sqrt(Math.Pow(x.L-y.L,2)+Math.Pow(x.A-y.A,2)+Math.Pow(x.B-y.B,2));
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
