using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ReferenceDesk;
internal static class SmokeTests
{
    public static void Run(string? sources = null)
    {
        var root = Path.Combine(Path.GetTempPath(), "ReferenceDesk-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var source = Path.Combine(root, "sample.png");
            var bitmap = BitmapSource.Create(2, 2, 96, 96, PixelFormats.Bgra32, null, new byte[16], 8);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var stream = File.Create(source)) encoder.Save(stream);
            using var store = new LibraryStore(Path.Combine(root, "Data"));
            var asset = store.Import(source, "Architecture") ?? throw new Exception("Import failed");
            if (store.Import(source, "") != null) throw new Exception("Duplicate detection failed");
            asset.Tags = "concrete, urban"; asset.Favorite = true;
            store.Data.Boards[0].Items.Add(new BoardItem { AssetId = asset.Id, X = 123, Y = 456, Width = 789 });
            store.Save(); store.Save();
            store.Dispose();
            using var loaded = new LibraryStore(store.Root);
            if (loaded.Data.Assets.Count != 1 || loaded.Data.Assets[0].Tags != asset.Tags || loaded.Data.Boards[0].Items[0].X != 123) throw new Exception("Persistence failed");
            if (!File.Exists(source) || !File.Exists(loaded.PathFor(asset)) || !File.Exists(Path.Combine(store.Root, "library.json.bak"))) throw new Exception("Source preservation / backup failed");
            var report = "PASS: import, duplicate detection, metadata, board persistence, backup, source preservation, library and board windows.";
            if (sources != null)
            {
                int oldFailures = 0, count = 0, previewFailures = 0;
                foreach (var path in Directory.EnumerateFiles(sources).Where(p => LibraryStore.Extensions.Contains(Path.GetExtension(p).ToLowerInvariant())))
                {
                    try
                    {
                        var old = new BitmapImage(); old.BeginInit(); old.CacheOption = BitmapCacheOption.OnLoad; old.DecodePixelWidth = 32; old.UriSource = new Uri(path); old.EndInit(); old.Freeze();
                    }
                    catch { oldFailures++; }
                    var a = loaded.Import(path, "Regression");
                    if (a == null) continue;
                    count++;
                    if (a.PreviewError.Length > 0) { previewFailures++; if (previewFailures <= 3) report += "\n" + Path.GetFileName(path) + ": " + a.PreviewError; }
                    if (!File.ReadAllBytes(path).SequenceEqual(File.ReadAllBytes(loaded.PathFor(a)))) throw new Exception("Source bytes changed");
                }
                loaded.Save();
                report += $"\nUSER SOURCES: {count} imported; legacy decoder failures={oldFailures}; new preview failures={previewFailures}; all copies byte-identical.";
            }
            var main = new MainWindow(loaded); main.Show(); main.Close();
            var board = new BoardWindow(loaded, loaded.Data.Boards[0]); board.Show(); board.Close();
            using var linked = new LibraryStore(Path.Combine(root, "Linked"), "Link");
            var linkedAsset = linked.Import(source, "") ?? throw new Exception("Link import failed");
            if (!linkedAsset.Linked || linked.PathFor(linkedAsset) != source) throw new Exception("Link mode failed");
            linked.Save();
            var legacyRoot = Path.Combine(root, "Legacy"); Directory.CreateDirectory(legacyRoot);
            File.WriteAllText(Path.Combine(legacyRoot, "library.json"), """{"Version":1,"Assets":[{"Id":"legacy-asset","File":"Images/original.jpg","Name":"Legacy","Tags":"test"}],"Boards":[{"Name":"Legacy board","Items":[{"AssetId":"legacy-asset","X":12,"Width":240}]}]}""");
            using (var legacy = new LibraryStore(legacyRoot))
            {
                if (legacy.Data.StorageMode != "Copy" || legacy.Data.Assets[0].Kind != "Image" || legacy.Data.Boards[0].Items[0].AssetId != "legacy-asset") throw new Exception("Legacy migration failed");
                legacy.Save();
                if (!File.ReadAllText(Path.Combine(legacyRoot, "library.json.bak")).Contains("\"Version\":1")) throw new Exception("Legacy backup failed");
            }
            report += "\nPASS: v1 JSON compatibility and migration backup.";
            report += "\nPASS: linked storage and library lock.";
            try { using var duplicate = new LibraryStore(linked.Root); throw new Exception("Lock failed"); } catch (IOException) { }
            File.WriteAllText(Path.Combine(AppPaths.BaseDirectory, "self-test-result.txt"), report);
        }
        finally { if (Directory.Exists(root) && Path.GetFileName(root).StartsWith("ReferenceDesk-test-")) Directory.Delete(root, true); }
    }
}
