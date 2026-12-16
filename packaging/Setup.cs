using System;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using System.Drawing;
using Microsoft.Win32;

class Setup
{
    const string Key=@"Software\Microsoft\Windows\CurrentVersion\Uninstall\7XWhiteBoard";
    static string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","7XWhiteBoard");
    static string App { get { return Path.Combine(Root,"ReferenceDesk.exe"); } }
    static string Remove { get { return Path.Combine(Root,"Uninstall.exe"); } }
    static bool Same(string a,string b) { return String.Equals(a,b,StringComparison.OrdinalIgnoreCase); }
    static string InstalledPath()
    {
        using(var k=Registry.CurrentUser.OpenSubKey(Key)) {
            if(k==null) return null;
            var path=k.GetValue("InstallLocation") as string;
            if(!String.IsNullOrEmpty(path)) return path;
            // Original installers only stored the executable path.
            var icon=k.GetValue("DisplayIcon") as string;
            return String.IsNullOrEmpty(icon) ? null : Path.GetDirectoryName(icon);
        }
    }
#if !REMOVE
    static string ValidatePath(string input,string previous)
    {
        var path=Environment.ExpandEnvironmentVariables(input.Trim().Trim('"')).Replace('/','\\');
        if(path.Length<3 || path[1]!=':' || path[2]!='\\' || !Char.IsLetter(path[0]))
            throw new ArgumentException(@"请输入完整的本地路径，例如 D:\Apps\7XWhiteBoard。");
        path=Path.GetFullPath(path).TrimEnd('\\');
        if(path.Length<=2 || path.Length>205 || Directory.GetParent(path)==null)
            throw new ArgumentException("请选择磁盘下的专用文件夹，路径长度不超过 205 个字符。");
        if(!Same(path,previous) && (File.Exists(Path.Combine(path,"ReferenceDesk.exe")) ||
            File.Exists(Path.Combine(path,"Uninstall.exe"))))
            throw new IOException("该目录中已有同名程序或卸载器，请另选文件夹。");
        Directory.CreateDirectory(path);
        using(File.Create(Path.Combine(path,Path.GetRandomFileName()),4096,FileOptions.DeleteOnClose)) {}
        return path;
    }
    static bool PickPath()
    {
        var previous=InstalledPath();
        var accent=Color.FromArgb(63,124,201);
        using(var form=new Form { Text="7X WhiteBoard  ·  安装", Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath),
            StartPosition=FormStartPosition.CenterScreen, FormBorderStyle=FormBorderStyle.FixedDialog,
            MaximizeBox=false, MinimizeBox=false, BackColor=Color.FromArgb(34,35,39), ForeColor=Color.WhiteSmoke,
            Font=new Font("Microsoft YaHei UI",10), ClientSize=new Size(564,285) }) {
            var title=new Label { Text="选择安装位置", Font=new Font(form.Font.FontFamily,16,FontStyle.Bold),AutoSize=true,Location=new Point(22,20) };
            var hint=new Label { Text="请先退出旧版。安装程序将创建桌面和开始菜单快捷方式。",AutoSize=true,Location=new Point(24,67),ForeColor=Color.LightGray };
            var path=new TextBox { Text=previous ?? Root, Location=new Point(26,108),Width=418,BackColor=Color.FromArgb(48,50,56),ForeColor=Color.White };
            var browse=new Button { Text="浏览…",Location=new Point(453,103),Size=new Size(86,36),FlatStyle=FlatStyle.Flat };
            var note=new Label { Text="可直接输入完整路径。更改安装位置不会迁移原有设置或素材库。",Location=new Point(24,155),Size=new Size(518,54),ForeColor=Color.LightGray };
            var cancel=new Button { Text="取消", Location=new Point(332,222), Size=new Size(90,38), DialogResult=DialogResult.Cancel,FlatStyle=FlatStyle.Flat };
            var install=new Button { Text=previous==null?"安装":"安装 / 更新",Location=new Point(432,222), Size=new Size(107,38),BackColor=accent,FlatStyle=FlatStyle.Flat };
            install.FlatAppearance.BorderSize=0;
            browse.FlatAppearance.BorderColor=cancel.FlatAppearance.BorderColor=Color.DimGray;
            browse.Click+=delegate {
                using(var chooser=new FolderBrowserDialog {Description="选择安装位置，将自动补上 7XWhiteBoard 子目录。",SelectedPath=path.Text}) {
                    if(chooser.ShowDialog(form)!=DialogResult.OK) return;
                    string selected=chooser.SelectedPath;
                    path.Text=Same(selected,previous) || Same(Path.GetFileName(selected),"7XWhiteBoard") ? selected : Path.Combine(selected,"7XWhiteBoard");
                }
            };
            install.Click+=delegate {
                try {
                    if(previous!=null && !Same(path.Text.Trim().TrimEnd('\\'),previous) &&
                        MessageBox.Show(form,"快捷方式和卸载入口将指向新目录。旧目录中的程序和数据会保留，请勿再运行旧卸载器。继续吗？","更改安装位置",MessageBoxButtons.OKCancel)!=DialogResult.OK) return;
                    Root=ValidatePath(path.Text,previous);
                    form.DialogResult=DialogResult.OK;
                } catch(Exception ex) { MessageBox.Show(form,ex.Message,"请选择可写的安装位置"); }
            };
            form.Controls.AddRange(new Control[]{title,hint,path,browse,note,cancel,install});
            form.AcceptButton=install; form.CancelButton=cancel;
            return form.ShowDialog()==DialogResult.OK;
        }
    }
#endif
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
            Application.EnableVisualStyles();
#if REMOVE
            Root=Path.GetDirectoryName(Application.ExecutablePath);
            if(!Same(InstalledPath(),Root)) throw new InvalidOperationException("此目录不是当前安装位置，请从 Windows 已安装的应用卸载。");
            if(MessageBox.Show("卸载此目录中的 7X WhiteBoard 并保留设置和素材库？\n"+Root,"7X WhiteBoard",MessageBoxButtons.OKCancel)!=DialogResult.OK) return 0;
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
            if(!PickPath()) return 0;
            Extract("desktop",App);
            Extract("remove",Remove);
            using(var k=Registry.CurrentUser.CreateSubKey(Key)) {
                k.SetValue("DisplayName","7X WhiteBoard");
                k.SetValue("DisplayIcon",App);
                k.SetValue("InstallLocation",Root);
                k.SetValue("DisplayVersion",System.Diagnostics.FileVersionInfo.GetVersionInfo(App).ProductVersion.Split('+')[0]);
                k.SetValue("UninstallString","\""+Remove+"\"");
            }
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            foreach(var link in Links) {
                dynamic shortcut=shell.CreateShortcut(link);
                shortcut.TargetPath=App; shortcut.WorkingDirectory=Root; shortcut.IconLocation=App+",0"; shortcut.Save();
            }
            MessageBox.Show("安装完成。请从桌面或开始菜单启动 7X WhiteBoard。","7X WhiteBoard");
#endif
            return 0;
        } catch(Exception ex) { MessageBox.Show(ex.Message,"7X WhiteBoard"); return 1; }
    }
}
