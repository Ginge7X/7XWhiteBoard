using System.Windows.Media.Imaging;
namespace ReferenceDesk;
public static class ThumbnailService
{
    public static Task<BitmapSource?> Load(LibraryStore store, Asset asset, int edge, CancellationToken token) =>
        ImageLod.Load(store.PreviewPath(asset), edge, token);
}
