using System;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.Win32;

class Setup
{
    const string Key=@"Software\Microsoft\Windows\CurrentVersion\Uninstall\7XWhiteBoard";
    static string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","7XWhiteBoard");
    static string App=Path.Combine(Root,"ReferenceDesk.exe");
    static string Remove=Path.Combine(Root,"Uninstall.exe");
    static string[] Links={
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),"7X WhiteBoard.lnk"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs),"7X WhiteBoard.lnk")};

    static void Extract(string resource,string path)
    {
        string tmp=path+"."+Guid.NewGuid().ToString("N");
        try {
            using(var input=Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
            using(var file=File.Create(tmp)) input.CopyTo(file);
            if(File.Exists(path)) File.Replace(tmp,path,null); else File.Move(tmp,path);
        } finally { File.Delete(tmp); }
    }
    [STAThread] static int Main(string[] args)
    {
        try {
#if REMOVE
            if(MessageBox.Show("卸载 7X WhiteBoard 并保留设置和素材库？","7X WhiteBoard",MessageBoxButtons.OKCancel)!=DialogResult.OK) return 0;
            File.Delete(App);
            foreach(var link in Links) File.Delete(link);
            foreach(string browser in new[]{@"Google\Chrome",@"Microsoft\Edge"}) {
                string key=@"Software\"+browser+@"\NativeMessagingHosts\com.ginge7x.whiteboard";
                if((string)Registry.GetValue(@"HKEY_CURRENT_USER\"+key,"",null)==Path.Combine(Root,"7x-host.json"))
                    Registry.CurrentUser.DeleteSubKey(key,false);
            }
            File.Delete(Path.Combine(Root,"7x-host.json"));
            Registry.CurrentUser.DeleteSubKey(Key,false);
            MessageBox.Show("程序已卸载。设置、素材库和卸载器保留在原位置。","7X WhiteBoard");
#else
            if(args.Length==2 && args[0]=="--extract") {
                Directory.CreateDirectory(args[1]);
                Extract("desktop",Path.Combine(args[1],"ReferenceDesk.exe"));
                Extract("remove",Path.Combine(args[1],"Uninstall.exe"));
                return 0;
            }
            if(MessageBox.Show("安装或更新 7X WhiteBoard 到\n"+Root+"\n\n将创建桌面和开始菜单快捷方式。请先退出旧版。","7X WhiteBoard",MessageBoxButtons.OKCancel)!=DialogResult.OK) return 0;
            Directory.CreateDirectory(Root);
            Extract("desktop",App);
            Extract("remove",Remove);
            using(var k=Registry.CurrentUser.CreateSubKey(Key)) {
                k.SetValue("DisplayName","7X WhiteBoard");
                k.SetValue("DisplayIcon",App);
                k.SetValue("DisplayVersion",System.Diagnostics.FileVersionInfo.GetVersionInfo(App).ProductVersion.Split('+')[0]);
                k.SetValue("UninstallString","\""+Remove+"\"");
            }
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            foreach(var link in Links) {
                dynamic shortcut=shell.CreateShortcut(link);
                shortcut.TargetPath=App; shortcut.WorkingDirectory=Root; shortcut.Save();
            }
            MessageBox.Show("安装完成。请从桌面或开始菜单启动 7X WhiteBoard。","7X WhiteBoard");
#endif
            return 0;
        } catch(Exception ex) { MessageBox.Show(ex.Message,"7X WhiteBoard"); return 1; }
    }
}
