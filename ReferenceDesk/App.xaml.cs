using System.Windows;

namespace ReferenceDesk;
public partial class App : Application
{
    System.Threading.Mutex? instance;
    bool ownsInstance;
    LibraryStore? store;
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        EventManager.RegisterClassHandler(typeof(Window), Window.LoadedEvent, new RoutedEventHandler(WindowTheme.Apply));
        try
        {
            if (e.Args.Contains("--self-test"))
            {
                try { SmokeTests.Run(e.Args.Length > 1 ? e.Args[1] : null); Shutdown(); }
                catch (Exception ex) { System.IO.File.WriteAllText(System.IO.Path.Combine(AppPaths.BaseDirectory, "self-test-result.txt"), ex.ToString()); Shutdown(1); }
                return;
            }
            if (e.Args.Length == 2 && e.Args[0] == "--ui-test")
            {
                store = new LibraryStore(System.IO.Path.Combine(AppPaths.BaseDirectory, "UITestData"), "Link");
                foreach (var path in System.IO.Directory.EnumerateFiles(e.Args[1])) store.Import(path, "参考图");
                if (store.Data.Boards[0].Items.Count == 0)
                    foreach (var asset in store.Data.Assets.Take(5)) { int i = store.Data.Boards[0].Items.Count; store.Data.Boards[0].Items.Add(new BoardItem { AssetId = asset.Id, X = 40 + i % 3 * 310, Y = 40 + i / 3 * 350 }); }
                store.Save(); MainWindow = new MainWindow(store); ShutdownMode = ShutdownMode.OnMainWindowClose; MainWindow.Show(); return;
            }
            var settings = e.Args.Contains("--choose-library") ? null : LibrarySettings.Load();
            if (settings == null || !System.IO.Directory.Exists(settings.FullPath))
            {
                var setup = new LibrarySetup();
                if (setup.ShowDialog() != true || setup.Settings == null) { Shutdown(); return; }
                settings = setup.Settings;
            }
            var key = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(settings.FullPath.ToUpperInvariant())));
            instance = new System.Threading.Mutex(true, "Local\\ReferenceDesk-" + key, out ownsInstance);
            if (!ownsInstance) { MessageBox.Show("此便携目录的 ReferenceDesk 已在运行，请从任务栏打开。", "ReferenceDesk"); Shutdown(); return; }
            store = new LibraryStore(settings.FullPath, settings.Mode);
            store.Save();
            settings.Mode = store.Data.StorageMode;
            settings.Save();
            MainWindow = new MainWindow(store);
            ShutdownMode = ShutdownMode.OnMainWindowClose;
            MainWindow.Show();
        }
        catch (Exception ex)
        {
            MessageBox.Show("无法打开资料库。请将便携包解压到可写目录。\n\n" + ex.Message, "ReferenceDesk");
            Shutdown(1);
        }
    }
    protected override void OnExit(ExitEventArgs e)
    {
        if (ownsInstance) instance?.ReleaseMutex();
        store?.Dispose();
        instance?.Dispose();
        base.OnExit(e);
    }
}
