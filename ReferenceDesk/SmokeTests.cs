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
            var bitmap = BitmapSource.Create(2, 2, 96, 96, PixelFormats.Bgra32, null, new byte[] { 0,0,255,255, 0,0,255,255, 0,0,255,255, 0,0,255,255 }, 8);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var stream = File.Create(source)) encoder.Save(stream);
            using var store = new LibraryStore(Path.Combine(root, "Data"));
            var asset = store.Import(source, "Architecture") ?? throw new Exception("Import failed");
            if (store.Import(source, "") != null) throw new Exception("Duplicate detection failed");
            if (store.Import(source, "", out var duplicateAsset) != null || !ReferenceEquals(asset, duplicateAsset)) throw new Exception("Duplicate drop target resolution failed");
            asset.Tags = "concrete, urban"; asset.Favorite = true;
            store.Data.Boards[0].Items.Add(new BoardItem { AssetId = asset.Id, X = 123, Y = 456, Width = 789, Height = 111 });
            store.Data.Tags.Add("empty tag");
            store.Save(); store.Save();
            store.Dispose();
            using var loaded = new LibraryStore(store.Root);
            if (loaded.Data.Assets.Count != 1 || loaded.Data.Assets[0].Tags != asset.Tags || loaded.Data.Boards[0].Items[0].X != 123) throw new Exception("Persistence failed");
            if (!File.Exists(source) || !File.Exists(loaded.PathFor(asset)) || !File.Exists(Path.Combine(store.Root, "library.json.bak"))) throw new Exception("Source preservation / backup failed");
            var report = "PASS: import, duplicate detection, metadata, board persistence, backup, source preservation, library and board windows.";
            var loadedAsset = loaded.Data.Assets[0];
            if (loadedAsset.OriginalPath != source || !loadedAsset.Colors.Contains("红") || loaded.Data.Boards[0].Items[0].Height != 111 || !loaded.Data.Tags.Contains("empty tag")) throw new Exception("V3 metadata or free dimensions failed");
            loaded.Trash([loadedAsset]);
            if (loadedAsset.DeletedAt == null || loaded.Data.Boards[0].Items.Count != 1 || !File.Exists(loaded.PathFor(loadedAsset))) throw new Exception("Trash preservation failed");
            if (new JsonLibraryRepository(loaded.Root).Load().Assets[0].DeletedAt == null) throw new Exception("Trash persistence failed");
            loaded.Restore([loadedAsset]);
            if (loadedAsset.DeletedAt != null) throw new Exception("Restore failed");
            double committed = -1; var gesture = new SeekGesture(value => committed = value); gesture.Begin(0);
            for (int i = 0; i <= 1000; i++) gesture.Preview(i / 1000.0);
            if (committed != -1) throw new Exception("Seek decoded while dragging"); gesture.End(); gesture.End();
            if (gesture.Commits != 1 || committed != 1) throw new Exception("Seek must commit exactly once");
            var session = new PlaybackSession(); int changes = 0; var leader = new object(); session.Changed += (_, _) => changes++;
            session.Update(leader, 32, true, PlaybackChange.Seek); if (changes != 1 || session.Position != 32 || !session.Playing || !ReferenceEquals(session.Leader, leader)) throw new Exception("Playback synchronization failed");
            var follower = new object(); session.Register(leader); session.Register(follower); session.Unregister(leader);
            if (!session.Playing || !ReferenceEquals(session.Leader, follower)) throw new Exception("Playback leader handoff failed");
            session.Unregister(follower); if (session.Playing) throw new Exception("Playback must pause with no views");
            if (BatchEditDialog.Rename("Reference_{n}", "old", 3) != "Reference_003" || BatchEditDialog.JoinTags("one, two", "two，three") != "one, two, three") throw new Exception("Bulk metadata failed");
            var layout = new List<BoardItem> { new() { Width = 100, Height = 80 }, new() { Width = 200, Height = 150 }, new() { Width = 300, Height = 250 } };
            BoardLayout.Arrange(layout, "横向排列"); if (layout[1].X < layout[0].X + layout[0].Width || layout[2].Y != layout[0].Y) throw new Exception("Horizontal layout failed");
            BoardLayout.Arrange(layout, "纵向排列"); if (layout[1].Y < layout[0].Y + layout[0].Height || layout[2].X != layout[0].X) throw new Exception("Vertical layout failed");
            BoardLayout.Arrange(layout, "网格排列"); if (layout[2].Y < layout[1].Y + layout[1].Height) throw new Exception("Grid layout overlaps");
            report += "\nPASS: v3 paths/colors/tags/dimensions, trash + restore, deferred seek (1001 moves / 1 commit), shared playback, bulk metadata, non-overlapping layouts.";
            if (!AssetQuery.Matches(loaded, loadedAsset, "全部素材", "Architecture", "urban", "红", "sample") || AssetQuery.Matches(loaded, loadedAsset, "全部素材", "Other", "", "", "") || AssetQuery.Matches(loaded, loadedAsset, "全部素材", "Architecture", "absent", "", "")) throw new Exception("Category/tag filter intersection failed");
            var edge = BoardGeometry.Resize(new System.Windows.Rect(100, 100, 200, 150), 40, 20, ResizeEdges.Left | ResizeEdges.Top, false);
            if (edge.X != 140 || edge.Y != 120 || edge.Right != 300 || edge.Bottom != 250) throw new Exception("Left/top resize anchors failed");
            var sizeSnap = BoardGeometry.ResizeSnap(new System.Windows.Rect(50,50,100,100), new System.Windows.Rect(50,50,100,198), ResizeEdges.Bottom, false, [new System.Windows.Rect(400,900,250,200)], 4);
            if (sizeSnap.Bounds.Height != 200) throw new Exception("Height matching snap failed");
            var moveSnap = BoardGeometry.Move(new System.Windows.Rect(194,100,100,100), [new System.Windows.Rect(300,100,200,150)], 8);
            if (moveSnap.Bounds.X != 200) throw new Exception("Edge alignment snap failed");
            var aspect = BoardGeometry.Resize(new System.Windows.Rect(100,100,200,100), 80,0,ResizeEdges.Right,true);
            if (Math.Abs(aspect.Width / aspect.Height - 2) > .001) throw new Exception("Aspect resize failed");
            report += "\nPASS: v4 category/tag intersection, four-edge anchors, dimension/edge snapping and locked aspect.";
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
            var main = new MainWindow(loaded); main.Show(); main.UpdateLayout();
            var panel = FindPanel(main);
            if (panel != null && loaded.Data.Assets.Count > 20 && panel.ExtentHeight > panel.ViewportHeight)
            {
                var watch = System.Diagnostics.Stopwatch.StartNew(); panel.SetVerticalOffset(panel.ExtentHeight); main.UpdateLayout(); watch.Stop();
                if (panel.VerticalOffset <= 0 || panel.Children.Count >= loaded.Data.Assets.Count) throw new Exception("Tile virtualization / scrolling failed");
                report += $"\nPASS: first scroll layout {watch.ElapsedMilliseconds} ms; {panel.Children.Count} realized / {loaded.Data.Assets.Count} items.";
            }
            main.Close();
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
                if (!File.Exists(Path.Combine(legacyRoot, "library.v1.backup.json"))) throw new Exception("Stable upgrade backup failed");
            }
            report += "\nPASS: v1 JSON compatibility and migration backup.";
            report += "\nPASS: linked storage and library lock.";
            try { using var duplicate = new LibraryStore(linked.Root); throw new Exception("Lock failed"); } catch (IOException) { }
            File.WriteAllText(Path.Combine(AppPaths.BaseDirectory, "self-test-result.txt"), report);
        }
        finally
        {
            if (Directory.Exists(root) && Path.GetFileName(root).StartsWith("ReferenceDesk-test-"))
                for (int attempt = 0; ; attempt++) { try { Directory.Delete(root, true); break; } catch (IOException) when (attempt < 10) { System.Threading.Thread.Sleep(50); } }
        }
    }
    static VirtualizingTilePanel? FindPanel(System.Windows.DependencyObject root)
    {
        if (root is VirtualizingTilePanel panel) return panel;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++) if (FindPanel(VisualTreeHelper.GetChild(root, i)) is VirtualizingTilePanel found) return found;
        return null;
    }
}
