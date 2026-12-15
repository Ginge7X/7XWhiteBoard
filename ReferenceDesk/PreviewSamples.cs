using System.IO;
using System.Windows.Media.Imaging;
namespace ReferenceDesk;
public static class PreviewSamples
{
    public static async Task Generate(string videoPath, string destination)
    {
        Directory.CreateDirectory(destination);
        var scratch = Path.Combine(destination, ".preview-work"); Directory.CreateDirectory(scratch);
        try
        {
            using var store = new LibraryStore(scratch, "Link"); var asset = store.Import(videoPath, "") ?? throw new InvalidDataException("需要一个视频样本。");
            if (!await VideoPreview.Generate(store, asset)) throw new InvalidDataException("视频关键帧提取失败。");
            File.Copy(store.PreviewPath(asset), Path.Combine(destination, "001_Anime_Confrontation.png"), true);
            var encoder = new GifBitmapEncoder();
            for (int i = 0; i < 3; i++)
            {
                var path = i == 0 ? store.PreviewPath(asset) : Path.Combine(store.Root, "Previews", asset.Id + $"-{i}.png");
                var image = LibraryStore.LoadImage(path, 480); var metadata = new BitmapMetadata("gif"); metadata.SetQuery("/grctlext/Delay", (ushort)60); metadata.SetQuery("/grctlext/Disposal", (byte)1);
                encoder.Frames.Add(BitmapFrame.Create(image, null, metadata, null));
            }
            using (var stream = File.Create(Path.Combine(destination, "002_Anime_Confrontation.gif"))) encoder.Save(stream);
            if (!Path.GetExtension(videoPath).Equals(".mp4", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("样本视频需为 MP4；不转换原素材格式。");
            File.Copy(videoPath, Path.Combine(destination, "003_Anime_Confrontation.mp4"), true);
        }
        finally { if (Directory.Exists(scratch) && Path.GetFileName(scratch) == ".preview-work") Directory.Delete(scratch, true); }
    }
}
