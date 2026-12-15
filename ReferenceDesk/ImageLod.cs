using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ReferenceDesk;

internal static class ImageLod
{
    const long Budget = 96L * 1024 * 1024;
    static readonly int[] Levels = [192, 384, 768, 1536, 3072, 4096];
    static readonly SemaphoreSlim Workers = new(2);
    static readonly object Gate = new();
    static readonly Dictionary<Key, LinkedListNode<Entry>> Cache = [];
    static readonly LinkedList<Entry> Lru = new();
    static long size;
    readonly record struct Key(string Path, long Modified, long Length, int Edge);
    sealed record Entry(Key Key, BitmapSource Bitmap, long Bytes);
    static int generation;

    public static int Level(double pixels) => Levels.FirstOrDefault(level => level >= pixels, Levels[^1]);

    public static async Task<BitmapSource?> Load(string path, int edge, CancellationToken token)
    {
        try
        {
            await Workers.WaitAsync(token).ConfigureAwait(false);
            try { return await Task.Run(() => Get(path, edge, token), token).ConfigureAwait(false); }
            finally { Workers.Release(); }
        }
        catch (OperationCanceledException) { return null; }
        catch (OutOfMemoryException) { Clear(); return null; }
        catch (Exception) { return null; }
    }

    static BitmapSource Get(string path, int edge, CancellationToken token)
    {
        var file = new FileInfo(path);
        Key key;
        int started;
        lock (Gate)
        {
            started = generation;
            key = new(path, file.LastWriteTimeUtc.Ticks, file.Length, edge);
            if (Cache.TryGetValue(key, out var existing))
            {
                Lru.Remove(existing);
                Lru.AddFirst(existing);
                return existing.Value.Bitmap;
            }
        }
        token.ThrowIfCancellationRequested();
        var bitmap = DecodeFile(path, edge);
        token.ThrowIfCancellationRequested();
        long bytes = (long)bitmap.PixelWidth * bitmap.PixelHeight * Math.Max(4, (bitmap.Format.BitsPerPixel + 7) / 8);
        lock (Gate)
        {
            if (started != generation || bytes > Budget) return bitmap;
            if (Cache.TryGetValue(key, out var existing)) return existing.Value.Bitmap;
            Cache.Add(key, Lru.AddFirst(new Entry(key, bitmap, bytes)));
            size += bytes;
            while (size > Budget || Cache.Count > 256) Remove(Lru.Last!);
        }
        return bitmap;
    }

    public static void Invalidate(string path)
    {
        lock (Gate)
        {
            foreach (var item in Cache.Where(pair => pair.Key.Path.Equals(path, StringComparison.OrdinalIgnoreCase)).Select(pair => pair.Value).ToArray())
                Remove(item);
            generation++;
        }
    }

    public static void Clear()
    {
        lock (Gate) { Cache.Clear(); Lru.Clear(); size = 0; generation++; }
    }

    static void Remove(LinkedListNode<Entry> item)
    {
        Cache.Remove(item.Value.Key);
        Lru.Remove(item);
        size -= item.Value.Bytes;
    }

    internal static BitmapSource DecodeFile(string path, int edge)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        try { return Decode(stream, edge); }
        catch (Exception ex) when (ex is FileFormatException or NotSupportedException or ArgumentException or IOException or System.Runtime.InteropServices.COMException)
        {
            stream.Position = 0;
            int first = stream.ReadByte(), second = stream.ReadByte();
            if (first == 0xff && second == 0xd8 && stream.Length <= 96L * 1024 * 1024)
            {
                stream.Position = 0;
                using var bytes = new MemoryStream();
                stream.CopyTo(bytes);
                using var repaired = new MemoryStream(LibraryStore.WithoutJpegMetadata(bytes.ToArray()));
                try { return Decode(repaired, edge); } catch (Exception decodeError) when (decodeError is not OutOfMemoryException) { }
            }
            return DecodeWithCodec(path, edge);
        }
    }

    static BitmapSource Decode(Stream stream, int edge)
    {
        var header = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0];
        int width = header.PixelWidth, height = header.PixelHeight;
        stream.Position = 0;
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
        if (width >= height) image.DecodePixelWidth = Math.Min(width, edge);
        else image.DecodePixelHeight = Math.Min(height, edge);
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }

    static BitmapSource DecodeWithCodec(string path, int edge)
    {
        using var data = SkiaSharp.SKData.Create(path);
        using var codec = SkiaSharp.SKCodec.Create(data) ?? throw new InvalidDataException("无法识别图片编码。");
        var original = codec.Info;
        float ratio = Math.Min(1, (float)edge / Math.Max(original.Width, original.Height));
        var native = codec.GetScaledDimensions(ratio);
        // Some formats cannot decode at a reduced size. Bound their transient allocation.
        if ((long)native.Width * native.Height > 32_000_000) throw new InvalidDataException("解码器无法按预览尺寸读取此大图。");
        var format = new SkiaSharp.SKImageInfo(native.Width, native.Height, SkiaSharp.SKColorType.Bgra8888, SkiaSharp.SKAlphaType.Premul);
        using var decoded = new SkiaSharp.SKBitmap(format);
        if (codec.GetPixels(format, decoded.GetPixels()) != SkiaSharp.SKCodecResult.Success) throw new InvalidDataException("图片无法解码。");
        var target = new SkiaSharp.SKImageInfo(Math.Max(1, (int)(original.Width * ratio)), Math.Max(1, (int)(original.Height * ratio)), format.ColorType, format.AlphaType);
        using var output = new SkiaSharp.SKBitmap(target);
        if (!decoded.ScalePixels(output, new SkiaSharp.SKSamplingOptions(SkiaSharp.SKFilterMode.Linear))) throw new InvalidDataException("无法生成图片预览。");
        var bitmap = BitmapSource.Create(output.Width, output.Height, 96, 96, PixelFormats.Pbgra32, null, output.GetPixels(), output.ByteCount, output.RowBytes);
        bitmap.Freeze();
        return bitmap;
    }
}
