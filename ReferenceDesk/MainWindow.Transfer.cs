using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
namespace ReferenceDesk;
public sealed partial class MainWindow
{
    readonly WrapPanel detailColors=new(){Margin=new Thickness(7)};
    void ConfigureTransfer()
    {
        store.AssetsChanged+=OnAssetsChanged;Closed+=(_,_)=>store.AssetsChanged-=OnAssetsChanged;
        PreviewKeyDown+=async(_,e)=>
        {
            if(Keyboard.FocusedElement is TextBoxBase || embedded?.IsKeyboardFocusWithin==true || Keyboard.Modifiers!=ModifierKeys.Control)return;
            if(e.Key==Key.C&&assets.IsKeyboardFocusWithin){e.Handled=true;try{Clipboard.SetDataObject(MediaTransfer.FileData(store,SelectedAssets()),true);}catch(Exception ex){DeskDialog.Show(this,ex.Message);}return;}
            if(e.Key!=Key.V)return;e.Handled=true;
            await PasteAssets();
        };
    }
    async Task PasteAssets()
    {
        try
        {
            var data=Clipboard.GetDataObject();if(data==null)return;
            if(data.GetData(DataFormats.FileDrop) is string[] files){await ImportPaths(files);return;}
            var bitmap=MediaTransfer.ReadImage(data)??(Clipboard.ContainsImage()?Clipboard.GetImage():null);
            if(bitmap==null){DeskDialog.Show(this,"请先复制图片或图片文件，而不是网页链接。");return;}
            var asset=MediaTransfer.SaveImage(store,bitmap,"Clipboard_Image");asset.Category=categoryFilter;if(tagFilter.Length>0)asset.Tags=BatchEditDialog.JoinTags(asset.Tags,tagFilter);Persist();RefreshCategories();SelectFromBoard(asset);
        }
        catch(Exception ex){DeskDialog.Show(this,"粘贴失败："+ex.Message);}
    }
    void OnAssetsChanged()=>RefreshCategories();
    void ShowColorDetails(Asset asset)
    {
        detailColors.Children.Clear();detailColors.Children.Add(new TextBlock{Text="色系："+string.Join("、",asset.Colors),Width=200,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(3)});
        foreach(var hex in asset.DominantColors)
        {
            var button=Button("",(_,_)=>{colorFilter=hex;RefreshAssets();});button.Width=23;button.Height=23;button.Margin=new Thickness(2);button.Background=Brush(hex);button.ToolTip=hex+" · 点击筛选近似色";detailColors.Children.Add(button);
        }
    }
}
