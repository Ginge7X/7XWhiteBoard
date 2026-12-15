using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ReferenceDesk;
internal static class SmokeTests
{
    public static void Run()
    {
        var root = Path.Combine(Path.GetTempPath(), "ReferenceDesk-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var source = Path.Combine(root, "sample.png");
            var bitmap = BitmapSource.Create(2, 2, 96, 96, PixelFormats.Bgra32, null, new byte[16], 8);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var stream = File.Create(source)) encoder.Save(stream);
            var store = new LibraryStore(Path.Combine(root, "Data"));
            var asset = store.Import(source, "Architecture") ?? throw new Exception("Import failed");
            if (store.Import(source, "") != null) throw new Exception("Duplicate detection failed");
            asset.Tags = "concrete, urban"; asset.Favorite = true;
            store.Data.Boards[0].Items.Add(new BoardItem { AssetId = asset.Id, X = 123, Y = 456, Width = 789 });
            store.Save(); store.Save();
            var loaded = new LibraryStore(store.Root);
            if (loaded.Data.Assets.Count != 1 || loaded.Data.Assets[0].Tags != asset.Tags || loaded.Data.Boards[0].Items[0].X != 123) throw new Exception("Persistence failed");
            if (!File.Exists(source) || !File.Exists(loaded.PathFor(asset)) || !File.Exists(Path.Combine(store.Root, "library.json.bak"))) throw new Exception("Source preservation / backup failed");
            var main = new MainWindow(loaded); main.Show(); main.Close();
            var board = new BoardWindow(loaded, loaded.Data.Boards[0]); board.Show(); board.Close();
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "self-test-result.txt"), "PASS: import, duplicate detection, metadata, board persistence, backup, source preservation, library and board windows.");
        }
        finally { if (Directory.Exists(root) && Path.GetFileName(root).StartsWith("ReferenceDesk-test-")) Directory.Delete(root, true); }
    }
}
