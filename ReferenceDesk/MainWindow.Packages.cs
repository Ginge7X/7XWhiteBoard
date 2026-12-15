using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace ReferenceDesk;

public sealed partial class MainWindow
{
    const string BoardFileFilter = "ReferenceDesk 白板 (*.rdboard)|*.rdboard";

    void PickBoardFile()
    {
        var dialog = new OpenFileDialog { Filter = BoardFileFilter };
        if (dialog.ShowDialog(this) == true) _ = OpenBoardFile(dialog.FileName);
    }

    internal async Task OpenBoardFile(string path)
    {
        if (importing) return;
        var existing = store.Data.Boards.FirstOrDefault(board => board.PackagePath.Equals(Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase));
        if (existing != null)
        {
            RefreshBoards(existing);
            SelectNavigation("白板素材");
            return;
        }
        importing = true;
        workspace.IsEnabled = false;
        status.Text = "正在打开白板和媒体…";
        try
        {
            var imported = await Task.Run(() => BoardPackage.Read(path, store.Root));
            store.Data.Boards.Add(imported.Board);
            store.Data.Assets.AddRange(imported.Assets);
            try { store.Save(); }
            catch
            {
                store.Data.Boards.Remove(imported.Board);
                foreach (var asset in imported.Assets) store.Data.Assets.Remove(asset);
                Directory.Delete(imported.TemporaryFolder, true);
                throw;
            }
            foreach (var asset in imported.Assets)
            {
                if (asset.Kind == "Video") await VideoPreview.Generate(store, asset);
                await Task.Run(() => ColorIndex.Update(store, asset));
            }
            Persist();
            RefreshBoards(imported.Board);
            SelectNavigation("白板素材");
            store.NotifyBoardChanged(this);
        }
        catch (Exception ex) { DeskDialog.Show(this, "打开白板失败。\n" + ex.Message); }
        finally { importing = false; workspace.IsEnabled = true; }
    }

    void SaveBoardFile(Board? board, bool saveAs = false)
    {
        if (board == null || importing) return;
        string path = board.PackagePath;
        if (saveAs || path.Length == 0)
        {
            var dialog = new SaveFileDialog { Filter = BoardFileFilter, DefaultExt = BoardPackage.Extension, FileName = string.Concat(board.Name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)) };
            if (dialog.ShowDialog(this) != true) return;
            path = dialog.FileName;
        }
        try
        {
            BoardPackage.Write(path, store, board);
            board.PackagePath = path;
            Persist();
            status.Text = "白板已保存 · " + path;
        }
        catch (Exception ex) { DeskDialog.Show(this, "保存独立白板失败。\n" + ex.Message); }
    }

    void CollectBoardMedia(IEnumerable<Asset> selection)
    {
        int collected = 0, duplicates = 0;
        var errors = new List<string>();
        foreach (var asset in selection.Where(a => a.BoardMedia && !a.CollectedFromBoard && a.DeletedAt == null))
        {
            var same = store.Data.Assets.FirstOrDefault(a => a != asset && a.Hash == asset.Hash && a.DeletedAt == null && (!a.BoardMedia || a.CollectedFromBoard) && File.Exists(store.PathFor(a)));
            string previous = asset.File;
            try
            {
                if (same != null) { duplicates++; continue; }
                string target = Path.Combine("Images", asset.Id + Path.GetExtension(asset.File));
                if (!File.Exists(Path.Combine(store.Root, target))) File.Copy(store.PathFor(asset), Path.Combine(store.Root, target));
                asset.File = target;
                asset.CollectedFromBoard = true;
                try { store.Save(); }
                catch { asset.File = previous; asset.CollectedFromBoard = false; throw; }
                collected++;
            }
            catch (Exception ex) { errors.Add(asset.Name + " · " + ex.Message); }
        }
        RefreshCategories();
        store.NotifyBoardChanged(this);
        DeskDialog.Show(this, $"已收集 {collected} 项，库中已存在 {duplicates} 项。" + (errors.Count > 0 ? "\n" + string.Join("\n", errors.Take(6)) : ""), "收集白板素材");
    }

    async Task HandleDroppedPaths(string[] paths)
    {
        foreach (var path in paths.Where(path => Path.GetExtension(path).Equals(BoardPackage.Extension, StringComparison.OrdinalIgnoreCase)))
            await OpenBoardFile(path);
        var mediaPaths = paths.Where(path => !Path.GetExtension(path).Equals(BoardPackage.Extension, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (mediaPaths.Length > 0) await ImportPaths(mediaPaths);
    }
}
