using Microsoft.Win32;
using System.IO;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;

namespace ReferenceDesk;

internal static class BrowserBridge
{
    internal const string Origin="chrome-extension://acelninniodhmjoeekhfmnhmmbdgpibk/";
    const string Host="com.ginge7x.whiteboard";
    const int Limit=34*1024*1024;
    static readonly string[] Keys=[@"Software\Google\Chrome\NativeMessagingHosts\"+Host,@"Software\Microsoft\Edge\NativeMessagingHosts\"+Host];
    static readonly string Manifest=Path.Combine(AppPaths.BaseDirectory,"7x-host.json");
    static readonly string PipeName="7X-"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Environment.ProcessPath!.ToUpperInvariant())))[..24];

    internal static void Configure(Window owner)
    {
        try
        {
            bool enabled=Keys.All(k=>Registry.GetValue(@"HKEY_CURRENT_USER\"+k,"",null) as string==Manifest)
                && File.Exists(Manifest) && File.ReadAllText(Manifest)==HostDefinition();
            var prompt=enabled ? "当前程序已连接 Chrome / Edge。确认要断开浏览器采集吗？" :
                "允许 7X 白板采集器向当前程序发送图片？\n\n将在当前用户的 Chrome 和 Edge 注册本地通信组件。移动程序后需重新连接。使用时请只打开一个桌面实例。";
            if(DeskDialog.Show(owner,prompt,"浏览器采集",MessageBoxButton.YesNo)!=MessageBoxResult.Yes) return;
            if(enabled){
                foreach(var key in Keys) Registry.CurrentUser.DeleteSubKey(key,false);
                File.Delete(Manifest);
            } else {
                File.WriteAllText(Manifest,HostDefinition());
                foreach(var key in Keys) { using var reg=Registry.CurrentUser.CreateSubKey(key); reg.SetValue("",Manifest); }
            }
            DeskDialog.Show(owner,enabled?"已断开。":"已连接。请在浏览器中加载 7X 扩展，刷新图片页面后长按并拖动图片。","浏览器采集");
        }
        catch(Exception ex){ DeskDialog.Show(owner,ex.Message,"无法配置浏览器采集"); }
    }

    static string HostDefinition()=>JsonSerializer.Serialize(new {
        name=Host,description="7X WhiteBoard",path=Environment.ProcessPath,type="stdio",allowed_origins=new[]{Origin}
    });

    static async Task<byte[]> Read(Stream stream,CancellationToken ct)
    {
        byte[] header=new byte[4];
        await stream.ReadExactlyAsync(header,ct);
        int size=BitConverter.ToInt32(header);
        if(size<1 || size>Limit) throw new InvalidDataException();
        var bytes=new byte[size];
        await stream.ReadExactlyAsync(bytes,ct);
        return bytes;
    }
    static async Task Write(Stream stream,byte[] data,CancellationToken ct)
    {
        await stream.WriteAsync(BitConverter.GetBytes(data.Length),ct);
        await stream.WriteAsync(data,ct);
        await stream.FlushAsync(ct);
    }

    // One native messaging invocation forwards one frame to the running desktop.
    internal static async Task Forward()
    {
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(40));
        var ct=timeout.Token;
        byte[] result;
        try {
            var data=await Read(Console.OpenStandardInput(),ct);
            using var pipe=new NamedPipeClientStream(".",PipeName,PipeDirection.InOut,PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly);
            await pipe.ConnectAsync(1800,ct);
            await Write(pipe,data,ct);
            result=await Read(pipe,ct);
        }
        catch { result=JsonSerializer.SerializeToUtf8Bytes(new {ok=false,message="请先打开已连接的 7X 桌面版和素材库"}); }
        await Write(Console.OpenStandardOutput(),result,CancellationToken.None);
    }

    internal static async Task Listen(App app,CancellationToken stop)
    {
        while(!stop.IsCancellationRequested)
        {
            try {
                using var pipe=new NamedPipeServerStream(PipeName,PipeDirection.InOut,1,PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly|PipeOptions.FirstPipeInstance);
                await pipe.WaitForConnectionAsync(stop).ConfigureAwait(false);
                using var timeout=CancellationTokenSource.CreateLinkedTokenSource(stop);
                timeout.CancelAfter(TimeSpan.FromSeconds(35));
                var ct=timeout.Token;
                var request=await Read(pipe,ct);
                object result;
                try {
                    var input=JsonSerializer.Deserialize<Input>(request) ?? throw new InvalidDataException();
                    var picture=input.target=="status" ? null : WebPicture.Parse(input);
                    result=await app.Dispatcher.InvokeAsync(()=>app.MainWindow is MainWindow main && main.IsVisible && main.IsEnabled
                        ? main.ReceiveWebPicture(input,picture) : throw new InvalidOperationException("请先打开素材库并关闭对话框"));
                }
                catch(Exception ex){result=new {ok=false,message=ex switch {
                    InvalidOperationException=>ex.Message,
                    InvalidDataException=>"图片数据不可用，请尝试打开原图",
                    _=>"无法保存，请检查图片格式和库写入权限"
                }};}
                await Write(pipe,JsonSerializer.SerializeToUtf8Bytes(result),ct);
            }
            catch(OperationCanceledException) when(stop.IsCancellationRequested){return;}
            catch(UnauthorizedAccessException){return;}
            catch(IOException){if(!stop.IsCancellationRequested) await Task.Delay(200);}
            catch(OperationCanceledException){}
            catch(InvalidDataException){}
        }
    }
    internal record Input(string target,string? data,string? page,string? title);
}

internal record WebPicture(byte[] Bytes,string Extension,string Hash,int Width,int Height)
{
    internal static WebPicture Parse(BrowserBridge.Input input)
    {
        if(input.target is not ("library" or "board") || input.data==null) throw new InvalidDataException();
        var bytes=Convert.FromBase64String(input.data);
        if(bytes.Length>24*1024*1024) throw new InvalidDataException();
        using var codec=SkiaSharp.SKCodec.Create(new MemoryStream(bytes)) ?? throw new InvalidDataException();
        var info=codec.Info;
        if(info.Width<=0 || info.Height<=0 || (long)info.Width*info.Height>100_000_000)
            throw new InvalidOperationException("图片超过一亿像素");
        string ext=codec.EncodedFormat switch {
            SkiaSharp.SKEncodedImageFormat.Jpeg=>".jpg", SkiaSharp.SKEncodedImageFormat.Png=>".png",
            SkiaSharp.SKEncodedImageFormat.Webp=>".webp", SkiaSharp.SKEncodedImageFormat.Gif=>".gif",
            SkiaSharp.SKEncodedImageFormat.Bmp=>".bmp", SkiaSharp.SKEncodedImageFormat.Avif=>".avif",
            _=>throw new InvalidOperationException("暂不支持这种图片格式")
        };
        return new(bytes,ext,Convert.ToHexString(SHA256.HashData(bytes)),info.Width,info.Height);
    }
}

public sealed partial class MainWindow
{
    internal object ReceiveWebPicture(BrowserBridge.Input input,WebPicture? picture)
    {
        if(importing || embedded==null) throw new InvalidOperationException("请等待素材导入完成并选择白板");
        string library=CurrentLibrary?.Name ?? Path.GetFileName(store.Root);
        if(picture==null) return new {ok=true,message=library+"  /  "+embedded.Board.Name};
        var asset=store.Data.Assets.FirstOrDefault(a=>a.Hash==picture.Hash && (!a.BoardMedia || a.CollectedFromBoard));
        bool fresh=asset==null;
        if(asset?.DeletedAt!=null) throw new InvalidOperationException("相同素材在垃圾桶中，请先恢复");
        if(asset!=null && !File.Exists(store.PathFor(asset))) throw new InvalidOperationException("库中已有相同的离线素材，请先恢复文件");
        if(asset==null){
            if(!Uri.TryCreate(input.page,UriKind.Absolute,out var page) || page.Scheme is not ("https" or "http")) throw new InvalidDataException();
            var title=input.title?.Trim() ?? "";
            asset=new Asset {Generated=true,Hash=picture.Hash,Size=picture.Bytes.Length,
                Name=title.Length==0 ? page.Host : title[..Math.Min(title.Length,120)],
                Notes=page.GetLeftPart(UriPartial.Path),Tags="网页采集"};
            asset.File=Path.Combine("Images",asset.Id+picture.Extension);
            var path=store.PathFor(asset);
            try {
                File.WriteAllBytes(path,picture.Bytes);
                ColorIndex.Update(store,asset);
                store.Data.Assets.Add(asset);
                store.Save();
            } catch { store.Data.Assets.Remove(asset); File.Delete(path); throw; }
        }
        if(input.target=="board"){
            embedded.AddWebPicture(asset,picture);
            if(!embedded.Flush()) throw new InvalidOperationException("图片已入库，白板保存失败");
        }
        SelectNavigation("全部素材"); search.Clear(); RefreshCategories();
        var item=assets.Items.Cast<System.Windows.Controls.ListBoxItem>().FirstOrDefault(i=>i.Tag==asset);
        if(item!=null){ assets.SelectedItem=item; assets.ScrollIntoView(item); }
        status.Text=input.target=="board" ? "已加入白板 · "+embedded.Board.Name : (fresh?"已保存到 ":"素材已存在于 ")+library;
        return new {ok=true,message=status.Text};
    }
}

public sealed partial class BoardView
{
    internal void AddWebPicture(Asset asset,WebPicture picture)
    {
        var center=WorldCenter();
        double width=Math.Clamp(viewport.ActualWidth*.46/scale.ScaleX,100,480);
        double height=Math.Clamp(width*picture.Height/picture.Width+24,84,3000);
        int stack=board.Items.Count(i=>Math.Abs(i.X+ i.Width/2-center.X)<150 && Math.Abs(i.Y+i.Height/2-center.Y)<150);
        double shift=stack%6*20;
        var item=new BoardItem {AssetId=asset.Id,Width=width,Height=height,X=center.X-width/2+shift,Y=center.Y-height/2+shift};
        board.Items.Add(item); selected.Clear(); selected.Add(item); primary=item;
        Reload(); Changed();
    }
}
