using System.Windows;

namespace ReferenceDesk;
public partial class App : Application
{
    internal static System.Windows.Media.ImageSource BrandIcon { get; } = System.Windows.Media.Imaging.BitmapFrame.Create(new Uri("pack://application:,,,/001_7X_Whiteboard.ico"));
    readonly CancellationTokenSource bridgeStop=new();
    LibraryStore? store;
    internal LibrarySettings? Settings { get; private set; }
    internal bool OpenLibrary(MainWindow current, LibraryEntry entry, List<LibraryEntry> entries)
    {
        LibraryStore? next = null;
        var oldSettings = Settings;
        try
        {
            next = new LibraryStore(entry.FullPath, entry.Mode);
            next.Save();
            var settings = new LibrarySettings { Path = entry.FullPath, Mode = next.Data.StorageMode, Libraries = entries };
            settings.Save();
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            current.Close();
            if (current.IsVisible)
            {
                oldSettings?.Save();
                return false;
            }
            store?.Dispose();
            ImageLod.Clear();
            store = next;
            next = null;
            Settings = settings;
            MainWindow = new MainWindow(store);
            MainWindow.Show();
            return true;
        }
        catch (Exception ex)
        {
            DeskDialog.Show("无法切换素材库。\n" + ex.Message);
            if (!current.IsVisible) Shutdown(1);
            return false;
        }
        finally
        {
            next?.Dispose();
            ShutdownMode = ShutdownMode.OnMainWindowClose;
        }
    }
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        if(e.Args.FirstOrDefault()==BrowserBridge.Origin){
            try { await BrowserBridge.Forward(); } finally { Shutdown(); }
            return;
        }
        EventManager.RegisterClassHandler(typeof(Window), Window.LoadedEvent, new RoutedEventHandler(WindowTheme.Apply));
        try
        {
            if (e.Args.Length == 3 && e.Args[0] == "--make-preview-samples")
            {
                try { await PreviewSamples.Generate(e.Args[1], e.Args[2]); Shutdown(); }
                catch (Exception ex) { System.IO.File.WriteAllText(System.IO.Path.Combine(AppPaths.BaseDirectory, "sample-error.txt"), ex.ToString()); Environment.Exit(1); }
                return;
            }
            if (e.Args.Contains("--self-test"))
            {
                try { SmokeTests.Run(e.Args.Length > 1 ? e.Args[1] : null); Shutdown(); }
                catch (Exception ex) { System.IO.File.WriteAllText(System.IO.Path.Combine(AppPaths.BaseDirectory, "self-test-result.txt"), ex.ToString()); Environment.Exit(1); }
                return;
            }
            if (e.Args.Length >= 2 && e.Args[0] == "--ui-test")
            {
                store = new LibraryStore(System.IO.Path.Combine(AppPaths.BaseDirectory, "UITestData"), "Link");
                foreach (var path in System.IO.Directory.EnumerateFiles(e.Args[1])) store.Import(path, "参考图");
                if (System.IO.Path.GetFileName(e.Args[1]).Contains("Preview-Comparison"))
                {
                    foreach (var asset in store.Data.Assets) { asset.Category = MediaKind.Of(asset); asset.Tags = MediaKind.Of(asset) == "GIF" ? "Reference, Animation" : "Reference"; }
                }
                if (e.Args.Length > 2)
                {
                    var video = store.Import(e.Args[2], "视频参考");
                    if (video != null) video.Name = "Anime confrontation clip";
                }
                if (!store.Data.Tags.Contains("Reference")) store.Data.Tags.Add("Reference");
                if (!store.Data.Categories.Contains("Characters")) store.Data.Categories.Add("Characters");
                if (!store.Data.Assets.Any(a => a.Name == "Offline reference")) store.Data.Assets.Add(new Asset { Name = "Offline reference", Linked = true, File = System.IO.Path.Combine(AppPaths.BaseDirectory, "missing-reference.png") });
                if (store.Data.Boards[0].Items.Count == 0)
                    foreach (var asset in store.Data.Assets.Where(a => a.Name != "Offline reference").Take(5)) { int i = store.Data.Boards[0].Items.Count; store.Data.Boards[0].Items.Add(new BoardItem { AssetId = asset.Id, X = 40 + i % 3 * 310, Y = 40 + i / 3 * 350 }); }
                var clip = store.Data.Assets.FirstOrDefault(a => a.Kind == "Video");
                if (clip != null && !System.IO.File.Exists(store.PreviewPath(clip))) { await VideoPreview.Generate(store,clip); ColorIndex.Update(store,clip); }
                if (clip != null && !store.Data.Boards[0].Items.Any(i => i.AssetId == clip.Id)) store.Data.Boards[0].Items.Add(new BoardItem { AssetId = clip.Id, X = 40, Y = 40, Width = 420 });
                store.Save();
                if (e.Args.Contains("--prepare")) { store.Dispose(); store = null; Shutdown(); return; }
                MainWindow = new MainWindow(store); ShutdownMode = ShutdownMode.OnMainWindowClose; MainWindow.Show(); _=BrowserBridge.Listen(this,bridgeStop.Token); return;
            }
            var settings = e.Args.Contains("--choose-library") ? null : LibrarySettings.Load();
            var boardPath = e.Args.FirstOrDefault(arg => System.IO.Path.GetExtension(arg).Equals(BoardPackage.Extension, StringComparison.OrdinalIgnoreCase));
            if (boardPath != null && (settings == null || string.IsNullOrWhiteSpace(settings.Path)))
            {
                settings ??= new LibrarySettings();
                settings.Path = "SharedBoards";
                System.IO.Directory.CreateDirectory(settings.FullPath);
            }
            if (settings == null || string.IsNullOrWhiteSpace(settings.Path) || !System.IO.Directory.Exists(settings.FullPath))
            {
                var setup = new LibrarySetup();
                if (setup.ShowDialog() != true || setup.Settings == null) { Shutdown(); return; }
                setup.Settings.Libraries = settings?.Libraries ?? [];
                settings = setup.Settings;
            }
            store = new LibraryStore(settings.FullPath, settings.Mode);
            store.Save();
            settings.Mode = store.Data.StorageMode;
            var root = System.IO.Path.TrimEndingDirectorySeparator(settings.FullPath);
            if (!settings.Libraries.Any(e => e.FullPath.Equals(root, StringComparison.OrdinalIgnoreCase)))
                settings.Libraries.Add(new(System.IO.Path.GetFileName(root) is { Length: > 0 } name ? name : root, root, settings.Mode));
            settings.Save();
            Settings = settings;
            MainWindow = new MainWindow(store);
            ShutdownMode = ShutdownMode.OnMainWindowClose;
            MainWindow.Show();
            _=BrowserBridge.Listen(this,bridgeStop.Token);
            if (boardPath != null) await ((MainWindow)MainWindow).OpenBoardFile(boardPath);
        }
        catch (Exception ex)
        {
            DeskDialog.Show("无法打开资料库。请将便携包解压到可写目录。\n\n" + ex.Message, "ReferenceDesk");
            Shutdown(1);
        }
    }
    protected override void OnExit(ExitEventArgs e)
    {
        bridgeStop.Cancel();
        store?.Dispose();
        base.OnExit(e);
    }
}
