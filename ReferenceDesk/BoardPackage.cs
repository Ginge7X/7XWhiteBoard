using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace ReferenceDesk;

internal static class BoardPackage
{
    public const string Extension = ".rdboard";
    const string Manifest = "board.json";
    public sealed record Media(string Id, string Name, string Extension, double? Duration);
    public sealed record Document(int Version, Board Board, List<Media> Media);
    public sealed record Imported(Board Board, List<Asset> Assets, string TemporaryFolder);

    public static void Write(string path, LibraryStore store, Board board)
    {
        var ids = board.Items.Where(item => !item.IsText).Select(item => item.AssetId).Distinct().ToList();
        var media = ids.Select(id => store.Data.Assets.FirstOrDefault(a => a.Id == id)).ToList();
        if (media.Any(a => a == null || !File.Exists(store.PathFor(a))))
            throw new IOException("白板含有离线素材，请恢复源文件后再保存独立白板。");
        var entries = media.Select(a => new Media(a!.Id, a.Name, Path.GetExtension(a.File).ToLowerInvariant(), a.DurationSeconds)).ToList();
        var snapshot = new Board { Id = board.Id, Name = board.Name, SnapEnabled = board.SnapEnabled, Items = board.Items };
        var document = new Document(1, snapshot, entries);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var archive = ZipFile.Open(temporary, ZipArchiveMode.Create))
            {
                using (var manifest = archive.CreateEntry(Manifest).Open()) JsonSerializer.Serialize(manifest, document);
                for (int index = 0; index < entries.Count; index++)
                    archive.CreateEntryFromFile(store.PathFor(media[index]!), EntryName(index, entries[index].Extension), CompressionLevel.Fastest);
            }
            File.Move(temporary, path, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    public static Imported Read(string path, string root)
    {
        using var archive = ZipFile.OpenRead(path);
        var manifest = archive.GetEntry(Manifest);
        if (manifest == null || manifest.Length > 16 * 1024 * 1024) throw new InvalidDataException("白板清单缺失或超出大小限制。");
        using var stream = manifest.Open();
        var document = JsonSerializer.Deserialize<Document>(stream);
        if (document?.Version != 1 || document.Board?.Items == null || document.Media == null ||
            document.Board.Items.Count > 20000 || document.Media.Count > 10000)
            throw new InvalidDataException("不支持此白板文件版本或文件已损坏。");

        var board = document.Board;
        board.Id = Guid.NewGuid().ToString("N");
        board.PackagePath = Path.GetFullPath(path);
        board.Name = string.IsNullOrWhiteSpace(board.Name) ? Path.GetFileNameWithoutExtension(path) : board.Name;
        string folder = Path.Combine(root, "BoardMedia", board.Id);
        Directory.CreateDirectory(folder);
        try
        {
            var assets = new Dictionary<string, Asset>(StringComparer.Ordinal);
            for (int index = 0; index < document.Media.Count; index++)
            {
                var media = document.Media[index];
                if (string.IsNullOrWhiteSpace(media.Id) || !LibraryStore.Extensions.Contains(media.Extension))
                    throw new InvalidDataException("白板包含无效的媒体条目。");
                var source = archive.GetEntry(EntryName(index, media.Extension)) ?? throw new InvalidDataException("白板媒体文件缺失。");
                var asset = new Asset
                {
                    Name = string.IsNullOrWhiteSpace(media.Name) ? $"素材 {index + 1}" : media.Name,
                    BoardMedia = true, Kind = LibraryStore.VideoExtensions.Contains(media.Extension) ? "Video" : "Image",
                    Size = source.Length,
                    DurationSeconds = media.Duration is > 0 and < double.PositiveInfinity ? media.Duration : null
                };
                var output = Path.Combine(folder, asset.Id + media.Extension);
                source.ExtractToFile(output);
                using var file = File.OpenRead(output);
                asset.Hash = Convert.ToHexString(SHA256.HashData(file));
                asset.File = Path.GetRelativePath(root, output);
                assets.Add(media.Id, asset);
            }
            foreach (var item in board.Items)
            {
                item.Id = Guid.NewGuid().ToString("N");
                if (!double.IsFinite(item.X) || !double.IsFinite(item.Y) ||
                    !double.IsFinite(item.Width) || item.Width <= 0 || !double.IsFinite(item.Height) || item.Height < 0)
                    throw new InvalidDataException("白板条目尺寸无效。");
                if (item.IsText)
                {
                    item.Text ??= "";
                    item.FontSize = double.IsFinite(item.FontSize) ? Math.Clamp(item.FontSize, 8, 160) : 28;
                }
                else item.AssetId = assets.TryGetValue(item.AssetId, out var asset) ? asset.Id : throw new InvalidDataException("白板引用的素材不存在。");
            }
            return new Imported(board, assets.Values.ToList(), folder);
        }
        catch
        {
            Directory.Delete(folder, true);
            throw;
        }
    }

    static string EntryName(int index, string extension) => $"media/{index:D5}{extension}";
}
