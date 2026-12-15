using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
namespace ReferenceDesk;
public sealed partial class BoardView
{
    readonly Button undo = new() { Content="↶ 上一步", ToolTip="撤销 Ctrl+Z" }, redo = new() { Content="↷ 下一步", ToolTip="重做 Ctrl+Y / Ctrl+Shift+Z" };
    Point contextPoint;
    public event Action<bool>? SavePackageRequested;
    public event Action<string>? OpenPackageRequested;
    void ConfigureActions(WrapPanel bar)
    {
        bar.Children.Insert(0,undo);bar.Children.Insert(1,redo);undo.Click+=(_,_)=>Undo();redo.Click+=(_,_)=>Redo();
        var export = new Border
        {
            Padding = new Thickness(9, 6, 9, 6), Margin = new Thickness(4), CornerRadius = new CornerRadius(4),
            Background = BrushFor("#303B36"), Cursor = Cursors.Hand,
            Child = new TextBlock { Text = "↗ 按住拖出原文件", IsHitTestVisible = false },
            ToolTip = "选中素材后，从这里按住左键拖到目标应用"
        };
        Point dragStart = default;
        export.MouseLeftButtonDown += (_, e) =>
        {
            if (!SelectedMedia().Any(asset => File.Exists(store.PathFor(asset)))) return;
            dragStart = e.GetPosition(export);
            export.CaptureMouse();
            e.Handled = true;
        };
        export.MouseMove += (_, e) =>
        {
            if (!export.IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed ||
                (e.GetPosition(export) - dragStart).Length < 6) return;
            export.ReleaseMouseCapture();
            DragFiles(export);
        };
        export.MouseLeftButtonUp += (_, _) => { if (export.IsMouseCaptured) export.ReleaseMouseCapture(); };
        bar.Children.Add(export);
        viewport.PreviewMouseRightButtonDown+=(_,_)=>contextPoint=Mouse.GetPosition(canvas);
        PreviewKeyDown+=async(_,e)=>
        {
            if(Keyboard.FocusedElement is TextBoxBase)return;
            var key = e.Key == Key.ImeProcessed ? e.ImeProcessedKey : e.Key;
            if (Keyboard.Modifiers == ModifierKeys.None && key is Key.T or Key.N)
            {
                e.Handled = true;
                InsertText(key == Key.N);
                return;
            }
            bool ctrl=Keyboard.Modifiers.HasFlag(ModifierKeys.Control);if(!ctrl)return;
            if(e.Key==Key.Z){if(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))Redo();else Undo();e.Handled=true;}
            if(e.Key==Key.Y){Redo();e.Handled=true;}
            if (e.Key == Key.S && SavePackageRequested != null) { SavePackageRequested(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)); e.Handled = true; }
            if(e.Key==Key.C){e.Handled=true;CopySelection();}
            if(e.Key==Key.V){e.Handled=true;await PasteClipboard();}
        };
        UpdateHistoryButtons();
        CreateGroupHandles();
    }
    public void InsertText(bool note) => AddText(viewport.IsMouseOver ? Mouse.GetPosition(canvas) : WorldCenter(), note);
    void UpdateHistoryButtons(){if(history==null)return;undo.IsEnabled=history.CanUndo;redo.IsEnabled=history.CanRedo;}
    public void Undo(){if(history.Undo()){selected.Clear();primary=null;Reload();Changed();}}
    public void Redo(){if(history.Redo()){selected.Clear();primary=null;Reload();Changed();}}
    void AddOperations(ContextMenu menu)
    {
        menu.Items.Add(new Separator());
        void Add(string label,Action action,bool enabled=true){var item=new MenuItem{Header=label,IsEnabled=enabled};item.Click+=(_,_)=>action();menu.Items.Add(item);}
        Add("添加文本…   T",()=>AddText(contextPoint));
        Add("添加便签…   N",()=>AddText(contextPoint, true));
        Add("编辑文字 / 字号 / 颜色…",()=>{if(primary?.IsText==true)EditText(primary);},primary?.IsText==true);
        var textItems = Targets().Where(item => item.IsText).ToList();
        if (textItems.Count > 0)
        {
            Add("调整文字颜色…", () =>
            {
                var picker = new ColorPicker(textItems[0].TextColor) { Owner = Window.GetWindow(this) };
                if (picker.ShowDialog() != true) return;
                foreach (var item in textItems) item.TextColor = picker.SelectedHex;
                Reload(); Changed();
            });
            Add("调整字号…", () =>
            {
                string? value = MainWindow.Prompt("调整字号", "输入字号（8–160）", textItems[0].FontSize.ToString("0"));
                if (value == null) return;
                if (!double.TryParse(value, out var size) || !double.IsFinite(size) || size < 8 || size > 160)
                { DeskDialog.Show("字号须在 8 至 160 之间。"); return; }
                foreach (var item in textItems) { item.FontSize = size; FitText(item); }
                Reload(); Changed();
            });
        }
        Add("移除便签背景色",()=>{foreach(var i in selected.Where(i=>i.IsText))i.BackgroundColor="Transparent";Reload();Changed();},selected.Any(i=>i.IsText));
        Add("自动紧密拼排 / 吸附在一起",()=>{BoardLayout.PackTight(Targets());Reload();Changed();},selected.Count>1);
        Add("自动拼图为新图片（保留原项）",()=>CreateCollage(true),selected.Count>0);
        Add("复制选中项为组合图片   Ctrl+C",CopySelection,selected.Count>0);
        Add("复制选中原文件",()=>{try{Clipboard.SetDataObject(MediaTransfer.FileData(store,SelectedMedia()),true);}catch(Exception ex){DeskDialog.Show(ex.Message);}},selected.Count>0);
        var media = SelectedMedia().DistinctBy(asset => asset.Id).ToList();
        if (media.Count > 0)
        {
            bool add = media.Any(asset => !asset.Favorite);
            Add(add ? "加入收藏" : "取消收藏", () => store.SetFavorite(media, add));
        }
        Add("粘贴图片 / 文件   Ctrl+V",()=>_ = PasteClipboard());
        if (SavePackageRequested != null) Add("保存独立白板文件   Ctrl+S", () => SavePackageRequested(false));
    }
    IEnumerable<Asset> SelectedMedia()=>board.Items.Where(selected.Contains).Select(i=>store.Data.Assets.FirstOrDefault(a=>a.Id==i.AssetId)).OfType<Asset>();
    void DragFiles(DependencyObject source)
    {
        var media=SelectedMedia().Where(a=>File.Exists(store.PathFor(a))).ToList();if(media.Count==0)return;
        DragDrop.DoDragDrop(source,MediaTransfer.FileData(store,media),DragDropEffects.Copy);
    }
    void CopySelection()
    {
        if(selected.Count==0)return;
        try{var items=Targets();var image=BoardRenderer.Render(store,items);var path=MediaTransfer.NextImagePath(Path.Combine(store.Root,"Exports"),"Reference_Selection");MediaTransfer.WritePng(image,path);MediaTransfer.CopyImage(image,path);}
        catch(Exception ex){DeskDialog.Show("复制图片失败："+ex.Message);}
    }
    void CreateCollage(bool pack)
    {
        if(selected.Count==0)return;
        try
        {
            var items=Targets();var copies=System.Text.Json.JsonSerializer.Deserialize<List<BoardItem>>(System.Text.Json.JsonSerializer.Serialize(items))!;
            if(pack)BoardLayout.PackTight(copies);
            var image=BoardRenderer.Render(store,copies);var asset=MediaTransfer.SaveImage(store,image,"Reference_Collage");
            var bounds=BoardGeometry.Bounds(items.Select(RectFor));AddAssets([asset.Id],new Point(bounds.X,bounds.Bottom+40));store.NotifyAssetsChanged();
        }
        catch(Exception ex){DeskDialog.Show("拼图失败："+ex.Message);}
    }
    public async Task PasteClipboard()
    {
        try{var data=Clipboard.GetDataObject();if(data!=null)await PasteData(data,WorldCenter());}
        catch(Exception ex){DeskDialog.Show("无法读取剪贴板，请重新复制图片后再试。\n"+ex.Message);}
    }
    async Task PasteData(IDataObject data,Point point)
    {
        try
        {
            var ids=new List<string>();
            if(data.GetData(DataFormats.FileDrop) is string[] files)
            {
                foreach(var file in files.Where(File.Exists))
                {
                    if (Path.GetExtension(file).Equals(BoardPackage.Extension, StringComparison.OrdinalIgnoreCase))
                    {
                        OpenPackageRequested?.Invoke(file);
                        continue;
                    }
                    var asset=store.Import(file,"",out var duplicate)??duplicate;if(asset==null||asset.DeletedAt!=null)continue;
                    ids.Add(asset.Id);if(asset.Kind=="Video"&&!File.Exists(store.PreviewPath(asset))){await VideoPreview.Generate(store,asset);ColorIndex.Update(store,asset);}
                }
            }
            else
            {
                var bitmap=MediaTransfer.ReadImage(data);if(bitmap==null&&Clipboard.ContainsImage())bitmap=Clipboard.GetImage();
                if(bitmap==null){DeskDialog.Show("剪贴板中没有图片或图片文件。请在浏览器中选择“复制图片”，在微信中复制图片，而不是复制链接。");return;}
                ids.Add(MediaTransfer.SaveImage(store,bitmap,"Clipboard_Image").Id);
            }
            if(ids.Count>0){AddAssets(ids,point);store.Save();store.NotifyAssetsChanged();}
        }
        catch(Exception ex){DeskDialog.Show("粘贴 / 拖放失败："+ex.Message);}
    }
    void AddText(Point point, bool note = false)
    {
        var item=new BoardItem{IsText=true,Text="",X=point.X,Y=point.Y,Width=320,BackgroundColor=note?"#414353":"Transparent"};
        if(!TextEditor.Edit(Window.GetWindow(this),item))return;
        FitText(item);board.Items.Add(item);selected.Clear();selected.Add(item);primary=item;Reload();Changed();
    }
    void EditText(BoardItem item){if(TextEditor.Edit(Window.GetWindow(this),item)){FitText(item);Reload();Changed();}}
    static void FitText(BoardItem item)
    {
        var label = new TextBlock { Text = item.Text, FontSize = item.FontSize, Padding = new Thickness(10), TextWrapping = TextWrapping.NoWrap };
        label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        item.Width = Math.Clamp(label.DesiredSize.Width + 2, 90, 640);
        label.TextWrapping = TextWrapping.Wrap;
        label.Measure(new Size(item.Width - 2, double.PositiveInfinity));
        item.Height = Math.Clamp(label.DesiredSize.Height + 2, 36, 3000);
    }
    Border CreateTextNode(BoardItem item)
    {
        var node=new Border{BorderThickness=new Thickness(1)};var body=new Grid{ClipToBounds=true};node.Child=body;
        var label=new TextBlock{TextWrapping=TextWrapping.Wrap,Padding=new Thickness(10),Cursor=Cursors.SizeAll};body.Children.Add(label);WireDrag(label,item,null,node);
        AddHandle(body,item,node,ResizeEdges.Left,HorizontalAlignment.Left,VerticalAlignment.Stretch);AddHandle(body,item,node,ResizeEdges.Right,HorizontalAlignment.Right,VerticalAlignment.Stretch);AddHandle(body,item,node,ResizeEdges.Top,HorizontalAlignment.Stretch,VerticalAlignment.Top);AddHandle(body,item,node,ResizeEdges.Bottom,HorizontalAlignment.Stretch,VerticalAlignment.Bottom);
        node.PreviewMouseRightButtonDown+=(_,_)=>Select(item,null,true,true);node.ContextMenu=Operations();node.ContextMenuOpening+=(_,_)=>node.ContextMenu=Operations();return node;
    }
    static void ApplyText(BoardItem item,Border node)
    {
        node.Background=BrushFor(item.BackgroundColor);if(node.Child is Grid body&&body.Children[0] is TextBlock label){label.Text=item.Text;label.FontSize=item.FontSize;label.Foreground=BrushFor(item.TextColor);}
    }
    static Brush BrushFor(string value){try{return (Brush)new BrushConverter().ConvertFromString(value)!;}catch{return Brushes.Transparent;}}
}
