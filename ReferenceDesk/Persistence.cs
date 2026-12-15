using System.IO;
using System.Text.Json;

namespace ReferenceDesk;

// UI and import logic depend on the library model; a future SQLite repository
// implements this boundary without moving media or changing asset/board IDs.
public interface ILibraryRepository
{
    LibraryData Load();
    void Save(LibraryData data);
}

public sealed class JsonLibraryRepository(string root) : ILibraryRepository
{
    readonly string file = Path.Combine(root, "library.json");
    public LibraryData Load()
    {
        if (!File.Exists(file)) return new();
        try
        {
            var data = JsonSerializer.Deserialize<LibraryData>(File.ReadAllText(file)) ?? throw new InvalidDataException("空资料库");
            if (data.Version > 5) throw new InvalidDataException("资料库由更新版本创建，请升级软件。");
            return data;
        }
        catch (Exception ex) { throw new InvalidDataException("资料库无法读取，请保留文件并检查 library.json.bak：" + ex.Message, ex); }
    }
    public void Save(LibraryData data)
    {
        var temp = file + ".tmp";
        using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(stream, data, new JsonSerializerOptions { WriteIndented = true });
            stream.Flush(true);
        }
        if (File.Exists(file)) File.Replace(temp, file, file + ".bak");
        else File.Move(temp, file);
    }
}
