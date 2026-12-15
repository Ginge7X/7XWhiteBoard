using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Media.Imaging;

namespace ReferenceDesk;
public sealed class Asset
{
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
    public string AssetId { get; set; } = "";
    public double X { get; set; }
    public double Y { get; set; }
    public double Width { get; set; } = 280;
}
public sealed class Board
{
    public string Name { get; set; } = "新建白板";
    public List<BoardItem> Items { get; set; } = [];
}
public sealed class LibraryData
{
    public int Version { get; set; } = 1;
    public List<Asset> Assets { get; set; } = [];
    public List<string> Categories { get; set; } = [];
    public List<Board> Boards { get; set; } = [new() { Name = "场景灵感" }];
}
public sealed class LibraryStore
{
    public static readonly string[] Extensions = [".jpg", ".jpeg", ".png", ".bmp", ".gif", ".tif", ".tiff"];
    public string Root { get; }
    public LibraryData Data { get; private set; }
    public string PathFor(Asset asset) => Path.Combine(Root, asset.File);
    public LibraryStore(string? root = null)
    {
        Root = root ?? Path.Combine(AppContext.BaseDirectory, "Data");
        Directory.CreateDirectory(Path.Combine(Root, "Images"));
        var file = Path.Combine(Root, "library.json");
        if (System.IO.File.Exists(file))
        {
            try { Data = JsonSerializer.Deserialize<LibraryData>(System.IO.File.ReadAllText(file)) ?? throw new InvalidDataException("资料库为空"); }
            catch (Exception ex) { throw new InvalidDataException("资料库损坏。请保留 Data 文件夹，并从 library.json.bak 恢复。" , ex); }
        }
        else Data = new();
        if (Data.Boards.Count == 0) Data.Boards.Add(new());
    }
    public void Save()
    {
        var file = Path.Combine(Root, "library.json");
        var temp = file + ".tmp";
        System.IO.File.WriteAllText(temp, JsonSerializer.Serialize(Data, new JsonSerializerOptions { WriteIndented = true }));
        if (System.IO.File.Exists(file)) System.IO.File.Replace(temp, file, file + ".bak");
        else System.IO.File.Move(temp, file);
    }
    public Asset? Import(string source, string category)
    {
        if (!Extensions.Contains(Path.GetExtension(source).ToLowerInvariant())) return null;
        // Decode before copying so corrupt or unsupported images never enter the library.
        _ = LoadImage(source, 32);
        using var stream = System.IO.File.OpenRead(source);
        var hash = Convert.ToHexString(SHA256.HashData(stream));
        if (Data.Assets.Any(a => a.Hash == hash)) return null;
        var asset = new Asset { Name = Path.GetFileNameWithoutExtension(source), Category = category, Hash = hash };
        asset.File = Path.Combine("Images", asset.Id + Path.GetExtension(source));
        System.IO.File.Copy(source, PathFor(asset));
        Data.Assets.Add(asset);
        return asset;
    }
    public static BitmapImage LoadImage(string path, int width = 360)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        if (width > 0) image.DecodePixelWidth = width;
        image.UriSource = new Uri(Path.GetFullPath(path));
        image.EndInit();
        image.Freeze();
        return image;
    }
}
