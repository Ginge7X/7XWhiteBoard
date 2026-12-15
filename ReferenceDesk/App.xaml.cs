using System.Windows;

namespace ReferenceDesk;
public partial class App : Application
{
    System.Threading.Mutex? instance;
    bool ownsInstance;
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        try
        {
            if (e.Args.Contains("--self-test")) { SmokeTests.Run(); Shutdown(); return; }
            var key = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(AppContext.BaseDirectory.ToUpperInvariant())));
            instance = new System.Threading.Mutex(true, "Local\\ReferenceDesk-" + key, out ownsInstance);
            if (!ownsInstance) { MessageBox.Show("此便携目录的 ReferenceDesk 已在运行，请从任务栏打开。", "ReferenceDesk"); Shutdown(); return; }
            var store = new LibraryStore();
            new MainWindow(store).Show();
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
        instance?.Dispose();
        base.OnExit(e);
    }
}
