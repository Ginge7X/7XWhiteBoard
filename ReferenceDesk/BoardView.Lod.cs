using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace ReferenceDesk;

public sealed partial class BoardView
{
    readonly Dictionary<BoardItem, LodPreview> picturePreviews = [];
    readonly Dictionary<BoardItem, Asset> pictureAssets = [];
    readonly HashSet<BoardItem> pendingAspect = [];
    readonly DispatcherTimer previewWork = new() { Interval = TimeSpan.FromMilliseconds(75) };

    void ConfigurePreviews()
    {
        previewWork.Tick += (_, _) => { previewWork.Stop(); UpdateVisiblePreviews(); };
        viewport.SizeChanged += (_, _) => { if(autoFit && IsLoaded) Fit(); SchedulePreviews(); };
        translation.Changed += (_, _) => SchedulePreviews();
        scale.Changed += (_, _) => SchedulePreviews();
        store.MediaChanged += ReloadMedia;
        Loaded += (_, _) => SchedulePreviews();
        Unloaded += (_, _) => ReleasePreviews();
        IsVisibleChanged += (_, _) => { if (IsVisible) SchedulePreviews(); else ReleasePreviews(); };
    }

    void SchedulePreviews()
    {
        if (!disposed && IsLoaded && IsVisible && !previewWork.IsEnabled) previewWork.Start();
    }

    void UpdateVisiblePreviews()
    {
        if (disposed || !IsLoaded || !IsVisible || viewport.ActualWidth <= 0 || viewport.ActualHeight <= 0) return;
        double zoomLevel = scale.ScaleX;
        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        var visible = new Rect(-translation.X / zoomLevel, -translation.Y / zoomLevel,
            viewport.ActualWidth / zoomLevel, viewport.ActualHeight / zoomLevel);
        visible.Inflate(48 / zoomLevel, 48 / zoomLevel);
        double pixelCap = Math.Max(viewport.ActualWidth, viewport.ActualHeight) * dpi * 2;
        foreach (var (item, preview) in picturePreviews)
        {
            if (!visible.IntersectsWith(RectFor(item))) { preview.Release(); continue; }
            var asset = pictureAssets[item];
            double pixels = Math.Min(pixelCap, Math.Max(item.Width, item.Height) * zoomLevel * dpi);
            preview.Show(store.PathFor(asset), pixels, source =>
            {
                if (!pendingAspect.Remove(item) || item.Height != 210 || !nodes.TryGetValue(item, out var node)) return;
                item.Height = Math.Clamp(item.Width * source.PixelHeight / Math.Max(1, source.PixelWidth) + 24, 84, 3000);
                ApplyGeometry(item, node);
                if(autoFit && pendingAspect.Count==0 && !gesture) Fit();
                UpdateGroupHandles();
                SchedulePreviews();
            });
        }
        foreach (var (item, player) in players)
            player.SetPosterPixels(visible.IntersectsWith(RectFor(item)) ? Math.Min(768, item.Width * zoomLevel * dpi) : 0);
    }

    void ReleasePreviews()
    {
        previewWork.Stop();
        foreach (var preview in picturePreviews.Values) preview.Release();
        foreach (var player in players.Values) player.SetPosterPixels(0);
    }

    void ReloadMedia(HashSet<string> ids)
    {
        foreach (var item in nodes.Keys.Where(item => ids.Contains(item.AssetId)).ToArray())
            RemoveNode(item);
        Reload();
    }

    void RemoveNode(BoardItem item)
    {
        if (picturePreviews.Remove(item, out var preview)) preview.Release();
        pictureAssets.Remove(item);
        pendingAspect.Remove(item);
        if (players.Remove(item, out var player)) player.Dispose();
        canvas.Children.Remove(nodes[item]);
        nodes.Remove(item);
    }
}
