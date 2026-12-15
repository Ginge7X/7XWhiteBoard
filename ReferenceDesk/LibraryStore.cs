using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Media.Imaging;

namespace ReferenceDesk;
public sealed class Asset
{
    public bool BoardMedia { get; set; }
    public bool CollectedFromBoard { get; set; }
    public double? DurationSeconds { get; set; }
    public bool Generated { get; set; }
    public List<string> DominantColors { get; set; } = [];
    public string OriginalPath { get; set; } = "";
    public List<string> Colors { get; set; } = [];
    public DateTime? DeletedAt { get; set; }
    public string Kind { get; set; } = "Image";
    public bool Linked { get; set; }
    public string PreviewError { get; set; } = "";
    public long Size { get; set; }
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string File { get; set; } = "";
    public string Name { get; set; } = "";
    public string Category { get; set; } = "";
    public string Tags { get; set; } = "";
    public string Notes { get; set; } = "";
    public string Hash { get; set; } = "";
    public bool Favorite { get; set; }
    public DateTime Imported { get; set; } = DateTime.Now;
}
public sealed class BoardItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Text { get; set; } = "";
    public bool IsText { get; set; }
    public double FontSize { get; set; } = 28;
    public string TextColor { get; set; } = "#E6E9E3";
    public string BackgroundColor { get; set; } = "Transparent";
    [System.Text.Json.Serialization.JsonIgnore]
    public PlaybackSession Playback { get; } = new();
    public string AssetId { get; set; } = "";
    public double X { get; set; }
    public double Y { get; set; }
    public double Width { get; set; } = 280;
    public double Height { get; set; }
    public bool KeepAspect { get; set; }
}
public sealed class Board
{
    public string PackagePath { get; set; } = "";
    public bool SnapEnabled { get; set; } = true;
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "新建白板";
    public List<BoardItem> Items { get; set; } = [];
}
public sealed class LibraryData
{
    public int Version { get; set; } = 6;
    public string StorageMode { get; set; } = "Copy";
    public List<Asset> Assets { get; set; } = [];
    public List<string> Categories { get; set; } = [];
    public List<string> Tags { get; set; } = [];
    public List<Board> Boards { get; set; } = [new() { Name = "场景灵感" }];
}
public sealed class LibraryStore : IDisposable
{
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, BitmapImage> thumbnails = new();
    public static readonly string[] VideoExtensions = [".mp4", ".mov", ".m4v", ".avi", ".wmv", ".mkv", ".webm"];
    public static readonly string[] Extensions = [".jpg", ".jpeg", ".png", ".bmp", ".gif", ".tif", ".tiff", ".webp", ".avif", ".heic", ..VideoExtensions];
    readonly ILibraryRepository repository;
    readonly FileStream libraryLock;
    readonly Dictionary<string, BoardHistory> histories = [];
    public BoardHistory History(Board board) { if (!histories.TryGetValue(board.Id, out var history)) histories[board.Id] = history = new(board); return history; }
    public event Action<object?>? BoardChanged;
    public event Action? AssetsChanged;
    public event Action<HashSet<string>>? MediaChanged;
    public void NotifyMediaChanged(IEnumerable<Asset> assets) => MediaChanged?.Invoke(assets.Select(asset => asset.Id).ToHashSet());
    public void NotifyAssetsChanged() => AssetsChanged?.Invoke();
    public void SetFavorite(IReadOnlyList<Asset> assets, bool value)
    {
        var previous = assets.Select(asset => asset.Favorite).ToArray();
        for (int i = 0; i < assets.Count; i++) assets[i].Favorite = value;
        try { Save(); }
        catch (Exception ex)
        {
            for (int i = 0; i < assets.Count; i++) assets[i].Favorite = previous[i];
            DeskDialog.Show("收藏保存失败。\n" + ex.Message);
            return;
        }
        NotifyAssetsChanged();
    }
    public void NotifyBoardChanged(object? sender) => BoardChanged?.Invoke(sender);
    public string Root { get; }
    public LibraryData Data { get; private set; }
    public string PathFor(Asset asset) => Path.Combine(Root, asset.File);
    public LibraryStore(string? root = null, string mode = "Copy")
    {
        Root = root ?? Path.Combine(AppPaths.BaseDirectory, "Data");
        Directory.CreateDirectory(Path.Combine(Root, "Images"));
        Directory.CreateDirectory(Path.Combine(Root, "Previews"));
        try { libraryLock = new FileStream(Path.Combine(Root, ".library.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException) { throw new IOException("这个素材库已被另一个程序实例打开，请先关闭它。"); }
        repository = new JsonLibraryRepository(Root);
        try { Data = repository.Load(); } catch { libraryLock.Dispose(); throw; }
        if (Data.Version < 6 && System.IO.File.Exists(Path.Combine(Root, "library.json")))
        {
            try
            {
                var backup = Path.Combine(Root, $"library.v{Data.Version}.backup.json");
                if (!System.IO.File.Exists(backup)) System.IO.File.Copy(Path.Combine(Root, "library.json"), backup);
            }
            catch { libraryLock.Dispose(); throw; }
        }
        if (!System.IO.File.Exists(Path.Combine(Root, "library.json"))) Data.StorageMode = mode;
        Data.Version = 6;
        if (Data.Boards.Count == 0) Data.Boards.Add(new());
    }
    public void Save()
    {
        repository.Save(Data);
    }
    public Asset? Import(string source, string category)
        => Import(source, category, out _);
    public Asset? Import(string source, string category, out Asset? duplicate)
    {
        duplicate = null;
        if (!Extensions.Contains(Path.GetExtension(source).ToLowerInvariant())) return null;
        source = Path.GetFullPath(source);
        using var stream = System.IO.File.OpenRead(source);
        var hash = Convert.ToHexString(SHA256.HashData(stream));
        duplicate = Data.Assets.FirstOrDefault(a => a.Hash == hash && (!a.BoardMedia || a.CollectedFromBoard));
        if (duplicate != null) return null;
        var asset = new Asset { OriginalPath = source, Name = Path.GetFileNameWithoutExtension(source), Category = category, Hash = hash, Size = stream.Length,
            Kind = VideoExtensions.Contains(Path.GetExtension(source).ToLowerInvariant()) ? "Video" : "Image", Linked = Data.StorageMode == "Link" };
        asset.File = asset.Linked ? source : Path.Combine("Images", asset.Id + Path.GetExtension(source));
        if (!asset.Linked) System.IO.File.Copy(source, PathFor(asset));
        // Preview decoding must never gate lossless import. Broken metadata and absent
        // optional codecs affect the preview, not the preservation of the source file.
        if (asset.Kind == "Image")
        {
            try { _ = LoadImage(PathFor(asset), 32); ColorIndex.Update(this, asset); }
            catch (Exception ex) { asset.PreviewError = "预览暂不可用：" + ex.Message; }
        }
        Data.Assets.Add(asset);
        return asset;
    }
    public void Trash(IEnumerable<Asset> assets) { foreach (var a in assets) a.DeletedAt = DateTime.Now; Save(); NotifyBoardChanged(this); }
    public void Restore(IEnumerable<Asset> assets) { foreach (var a in assets) a.DeletedAt = null; Save(); NotifyBoardChanged(this); }
    public string PreviewPath(Asset asset) => asset.Kind == "Video" ? Path.Combine(Root, "Previews", asset.Id + ".png") : PathFor(asset);
    public void Dispose() => libraryLock.Dispose();
    public static BitmapImage LoadImage(string path, int width = 360)
    {
        var key = path + "|" + System.IO.File.GetLastWriteTimeUtc(path).Ticks + "|" + width;
        if (width is > 0 and <= 512 && thumbnails.TryGetValue(key, out var cached)) return cached;
        var bytes = System.IO.File.ReadAllBytes(path);
        BitmapImage result;
        try { result = Decode(bytes, width); }
        catch
        {
            try
            {
                if (bytes.Length > 2 && bytes[0] == 0xff && bytes[1] == 0xd8) result = Decode(WithoutJpegMetadata(bytes), width);
                else throw new InvalidDataException();
            }
            catch
            {
                using var bitmap = SkiaSharp.SKBitmap.Decode(bytes) ?? throw new InvalidDataException("无法解码该文件。原文件已保留。");
                using var skImage = SkiaSharp.SKImage.FromBitmap(bitmap);
                using var encoded = skImage.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
                result = Decode(encoded.ToArray(), width);
            }
        }
        if (width is > 0 and <= 512)
        {
            if (thumbnails.Count >= 100 && thumbnails.Keys.FirstOrDefault() is string oldest) thumbnails.TryRemove(oldest, out _);
            thumbnails[key] = result;
        }
        return result;
    }
    static BitmapImage Decode(byte[] bytes, int width)
    {
        using var stream = new MemoryStream(bytes);
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        if (width > 0) image.DecodePixelWidth = width;
        image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }
    // Only the temporary decoder input is stripped; original/copy bytes are unchanged.
    internal static byte[] WithoutJpegMetadata(byte[] bytes)
    {
        using var output = new MemoryStream(); output.Write(bytes, 0, 2);
        int p = 2;
        while (p + 3 < bytes.Length && bytes[p] == 0xff)
        {
            int begin = p; while (p < bytes.Length && bytes[p] == 0xff) p++;
            if (p >= bytes.Length) break;
            byte marker = bytes[p++];
            if (marker is 0xda or 0xd9) { output.Write(bytes, begin, bytes.Length - begin); return output.ToArray(); }
            if (p + 1 >= bytes.Length) break;
            int length = (bytes[p] << 8) | bytes[p + 1];
            if (length < 2 || p + length > bytes.Length) break;
            if (marker is not (0xe1 or 0xe2 or 0xed or 0xfe)) output.Write(bytes, begin, p + length - begin);
            p += length;
        }
        throw new InvalidDataException("JPEG 图像数据不完整；已保留原文件，可用外部查看器检查。");
    }
}
