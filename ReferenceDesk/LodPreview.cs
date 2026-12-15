using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace ReferenceDesk;

internal sealed class LodPreview(Image image)
{
    CancellationTokenSource? request;
    string? activePath;
    int level;
    public Image Image => image;

    public async void Show(string path, double pixels, Action<BitmapSource>? ready = null)
    {
        int next = ImageLod.Level(pixels);
        if (activePath == path && level == next) return;
        request?.Cancel();
        request?.Dispose();
        var current = new CancellationTokenSource();
        request = current;
        var token = current.Token;
        if (activePath != path || level >= next * 4) image.Source = null;
        activePath = path;
        level = next;
        if (image.Source == null && next > 192)
        {
            var small = await ImageLod.Load(path, 192, token);
            if (token.IsCancellationRequested) return;
            if (small != null) { image.Source = small; ready?.Invoke(small); }
        }
        var bitmap = await ImageLod.Load(path, next, token);
        if (token.IsCancellationRequested) return;
        if (bitmap != null) { image.Source = bitmap; ready?.Invoke(bitmap); }
    }

    public void Release()
    {
        request?.Cancel();
        request?.Dispose();
        request = null;
        activePath = null;
        level = 0;
        image.Source = null;
    }
}
