using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;

namespace ReferenceDesk;

public sealed partial class MainWindow
{
    CancellationTokenSource? detailRequest;
    void ReleaseDetailsPreview()
    {
        detailRequest?.Cancel();
        detailRequest?.Dispose();
        detailRequest = null;
        preview.Source = null;
        keyframes.Children.Clear();
    }

    async void LoadDetailsPreview(Asset asset)
    {
        ReleaseDetailsPreview();
        detailRequest = new CancellationTokenSource();
        var token = detailRequest.Token;
        var image = await ImageLod.Load(store.PreviewPath(asset), 384, token);
        if (token.IsCancellationRequested || !IsVisible) return;
        preview.Source = image;
        if (asset.Kind != "Video") return;
        for (int index = 0; index < 3; index++)
        {
            var path = index == 0 ? store.PreviewPath(asset) : Path.Combine(store.Root, "Previews", asset.Id + $"-{index}.png");
            var frame = await ImageLod.Load(path, 192, token);
            if (token.IsCancellationRequested || !IsVisible) return;
            if (frame != null) keyframes.Children.Add(new Image { Source = frame, Width = 65, Height = 50, Margin = new Thickness(3), ToolTip = new[] { "10%", "50%", "90%" }[index] + " 关键帧" });
        }
    }
    void AddAssetCommands(ContextMenu menu, List<Asset> selection)
    {
        var live = selection.Where(asset => asset.DeletedAt == null).ToList();
        if (live.Count == 0) return;
        if (live.Count == 1)
        {
            menu.Items.Add(Menu("重命名文件…", () => RenameAssetFile(live[0])));
            menu.Items.Add(Menu("定位文件夹", () => OpenFolder(store.PathFor(live[0]))));
        }
        menu.Items.Add(Menu("刷新素材", () => _ = RefreshFiles(live)));
        foreach (bool isTag in new[] { true, false })
        {
            var parent = new MenuItem { Header = isTag ? "添加标签" : "设置分类" };
            var names = isTag ? AllTags() : store.Data.Categories.Concat(store.Data.Assets.Select(a => a.Category))
                .Where(name => name.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Order();
            foreach (string name in names) parent.Items.Add(Menu(name, () => AssignMetadata(live, name, isTag)));
            if (parent.Items.Count > 0) parent.Items.Add(new Separator());
            parent.Items.Add(Menu(isTag ? "新建标签并添加…" : "新建分类并设置…", () =>
            {
                string? name = Prompt(isTag ? "添加标签" : "设置分类", isTag ? "标签名称" : "分类名称");
                if (!string.IsNullOrWhiteSpace(name) && (!isTag || BatchEditDialog.SplitTags(name).Length == 1))
                    AssignMetadata(live, name, isTag);
            }));
            if (!isTag) parent.Items.Add(Menu("取消分类", () => AssignMetadata(live, "", false)));
            menu.Items.Add(parent);
        }
    }

    void AssignMetadata(List<Asset> items, string value, bool isTag)
    {
        var previous = items.Select(asset => isTag ? asset.Tags : asset.Category).ToArray();
        var names = isTag ? store.Data.Tags : store.Data.Categories;
        bool added = value.Length > 0 && !names.Contains(value, StringComparer.OrdinalIgnoreCase);
        if (added) names.Add(value);
        foreach (var item in items)
        {
            if (isTag) item.Tags = BatchEditDialog.JoinTags(item.Tags, value);
            else item.Category = value;
        }
        if (!Persist())
        {
            if (added) names.Remove(value);
            for (int i = 0; i < items.Count; i++)
                if (isTag) items[i].Tags = previous[i]; else items[i].Category = previous[i];
            return;
        }
        RefreshCategories();
        status.Text = isTag ? $"已为 {items.Count} 项添加标签「{value}」" : $"已更新 {items.Count} 项的分类";
    }

    void RenameAssetFile(Asset asset)
    {
        string source = store.PathFor(asset);
        if (!File.Exists(source)) { DeskDialog.Show(this, "素材文件离线，请确认保存路径。"); return; }
        string extension = Path.GetExtension(source);
        string? input = Prompt("重命名文件", $"输入文件名（保留 {extension} 格式）", Path.GetFileNameWithoutExtension(source));
        if (string.IsNullOrWhiteSpace(input)) return;
        string name = input.Trim();
        if (name.EndsWith(extension, StringComparison.OrdinalIgnoreCase)) name = name[..^extension.Length];
        if (string.IsNullOrWhiteSpace(name) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.EndsWith('.') || name.EndsWith(' '))
        { DeskDialog.Show(this, "文件名无效，请输入一个有效名称。"); return; }
        string target = Path.Combine(Path.GetDirectoryName(source)!, name + extension);
        if (source == target) return;
        if (asset.Linked && DeskDialog.Show(this, "这项素材引用外部原文件。确认修改磁盘上的文件名？", "重命名引用文件", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        try
        {
            var affected = store.Data.Assets.Where(a => store.PathFor(a).Equals(source, StringComparison.OrdinalIgnoreCase) ||
                a.OriginalPath.Equals(source, StringComparison.OrdinalIgnoreCase)).Select(a => (Asset: a, a.File, a.OriginalPath, a.Name)).ToList();
            RenameWithoutOverwrite(source, target);
            try
            {
                foreach (var entry in affected)
                {
                    if (store.PathFor(entry.Asset).Equals(source, StringComparison.OrdinalIgnoreCase))
                        entry.Asset.File = entry.Asset.Linked ? target : Path.GetRelativePath(store.Root, target);
                    if (entry.Asset.OriginalPath.Equals(source, StringComparison.OrdinalIgnoreCase)) entry.Asset.OriginalPath = target;
                }
                asset.Name = name;
                store.Save();
            }
            catch
            {
                foreach (var entry in affected)
                { entry.Asset.File = entry.File; entry.Asset.OriginalPath = entry.OriginalPath; entry.Asset.Name = entry.Name; }
                RenameWithoutOverwrite(target, source);
                throw;
            }
            ImageLod.Invalidate(source);
            ImageLod.Invalidate(target);
            store.NotifyMediaChanged(affected.Select(entry => entry.Asset));
            RefreshAssets();
        }
        catch (Exception ex) { DeskDialog.Show(this, "重命名文件失败。\n" + ex.Message); }
    }

    static void RenameWithoutOverwrite(string source, string target)
    {
        if (!source.Equals(target, StringComparison.OrdinalIgnoreCase)) { File.Move(source, target); return; }
        string temporary = source + "." + Guid.NewGuid().ToString("N") + ".rename";
        File.Move(source, temporary);
        try { File.Move(temporary, target); }
        catch { File.Move(temporary, source); throw; }
    }

    async Task RefreshFiles(List<Asset> items)
    {
        if (importing) return;
        importing = true;
        workspace.IsEnabled = false;
        var warnings = new List<string>();
        try
        {
            foreach (var asset in items)
            {
                string path = store.PathFor(asset);
                status.Text = "正在刷新 · " + asset.Name;
                try
                {
                    var metadata = await Task.Run(() =>
                    {
                        using var file = File.OpenRead(path);
                        return (Size: file.Length, Hash: Convert.ToHexString(SHA256.HashData(file)));
                    });
                    asset.Size = metadata.Size;
                    asset.Hash = metadata.Hash;
                    ImageLod.Invalidate(path);
                    if (asset.Kind == "Video")
                    {
                        asset.DurationSeconds = null;
                        for (int index = 0; index < 3; index++)
                        {
                            string poster = index == 0 ? store.PreviewPath(asset) : Path.Combine(store.Root, "Previews", asset.Id + $"-{index}.png");
                            File.Delete(poster);
                            ImageLod.Invalidate(poster);
                        }
                        if (!await VideoPreview.Generate(store, asset)) throw new IOException("系统解码器无法生成视频预览。");
                    }
                    else if (await ImageLod.Load(path, 192, CancellationToken.None) == null) throw new IOException("无法解码图片。");
                    await Task.Run(() => ColorIndex.Update(store, asset));
                    asset.PreviewError = "";
                }
                catch (Exception ex) { asset.PreviewError = ex.Message; warnings.Add(asset.Name + " · " + ex.Message); }
            }
            Persist();
            store.NotifyMediaChanged(items);
            RefreshAssets();
            status.Text = $"已刷新 {items.Count - warnings.Count} / {items.Count} 项";
            if (warnings.Count > 0) DeskDialog.Show(this, string.Join("\n", warnings.Take(8)), "部分素材刷新失败");
        }
        finally { importing = false; workspace.IsEnabled = true; }
    }
}
