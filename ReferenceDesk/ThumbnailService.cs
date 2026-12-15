using System.IO;
using System.Windows.Media.Imaging;
namespace ReferenceDesk;
public static class ThumbnailService
{
    static readonly SemaphoreSlim slots = new(2);
    public static async Task<BitmapSource?> Load(LibraryStore store, Asset asset, Func<bool> wanted)
    {
        await slots.WaitAsync();
        try
        {
            if (!wanted()) return null;
            return await Task.Run<BitmapSource?>(() =>
            {
                try
                {
                    var source = store.PreviewPath(asset); if (!File.Exists(source)) return null;
                    var cache = Path.Combine(store.Root, "Previews", "thumb-" + asset.Id + ".png");
                    if (File.Exists(cache) && File.GetLastWriteTimeUtc(cache) >= File.GetLastWriteTimeUtc(source)) return LibraryStore.LoadImage(cache, 360);
                    var image = LibraryStore.LoadImage(source, 360);
                    try { var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image)); using var file = File.Create(cache); encoder.Save(file); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                    return image;
                }
                catch { return null; }
            });
        }
        finally { slots.Release(); }
    }
}
