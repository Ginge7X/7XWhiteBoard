using System.IO;
namespace ReferenceDesk;
public static class AssetQuery
{
    public static bool Matches(LibraryStore store, Asset asset, string mode, string category, string tag, string color, string query)
    {
        if ((asset.DeletedAt != null) != (mode == "垃圾桶")) return false;
        if (mode == "白板素材" && !asset.BoardMedia) return false;
        if (mode != "白板素材" && mode != "垃圾桶" && asset.BoardMedia && !asset.CollectedFromBoard) return false;
        if (mode == "离线文件" && File.Exists(store.PathFor(asset))) return false;
        if (mode == "★ 收藏" && !asset.Favorite || mode == "图片" && asset.Kind == "Video" || mode == "视频" && asset.Kind != "Video" || mode == "GIF" && MediaKind.Of(asset) != "GIF" || mode == "未分类" && asset.Category.Length > 0) return false;
        if (category.Length > 0 && !asset.Category.Equals(category, StringComparison.OrdinalIgnoreCase)) return false;
        if (tag.Length > 0 && !BatchEditDialog.SplitTags(asset.Tags).Contains(tag, StringComparer.OrdinalIgnoreCase)) return false;
        if (color.Length > 0 && !ColorIndex.Matches(asset, color)) return false;
        return query.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(word => $"{asset.Name} {asset.Category} {asset.Tags} {asset.Notes}".Contains(word, StringComparison.OrdinalIgnoreCase));
    }
}
public static class MediaKind
{
    public static string Of(Asset asset) => asset.Kind == "Video" ? "VIDEO" : Path.GetExtension(asset.File).Equals(".gif", StringComparison.OrdinalIgnoreCase) ? "GIF" : "IMAGE";
}
