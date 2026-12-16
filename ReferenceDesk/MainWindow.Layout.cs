using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using static ReferenceDesk.DeskIcons;

namespace ReferenceDesk;

public sealed partial class MainWindow
{
    readonly Dictionary<string,(Button Button, TextBlock Count)> navigation = [];
    readonly TextBlock colorCaption = new() { FontSize=10, Foreground=Brush("#B3B5BA") };
    readonly TextBlock detailCaption = new() { Text="素材详情", Margin=new Thickness(16,0,0,0), VerticalAlignment=VerticalAlignment.Center };
    readonly StackPanel emptyDetails = new() { Margin=new Thickness(12,68,12,0) };
    readonly Grid detailBody = new();
    readonly ScrollViewer editor = new() { VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
    readonly TextBlock emptyTitle = new() { HorizontalAlignment=HorizontalAlignment.Center, FontWeight=FontWeights.SemiBold, Margin=new Thickness(0,18,0,8) };
    readonly TextBlock emptyHint = new() { HorizontalAlignment=HorizontalAlignment.Center, TextAlignment=TextAlignment.Center, Foreground=Brush("#ACADB2"), LineHeight=20 };
    readonly Button editMany = new(), restore = new(), saveMetadata = new() { Content="保存素材信息" };
    readonly TextBlock listHint = new() { HorizontalAlignment=HorizontalAlignment.Center, Margin=new Thickness(0,52,0,0), Foreground=Brush("#ABADB4"), IsHitTestVisible=false };
    static DockPanel Row(double height) => new() { Height=height };
    static void Right(DockPanel panel, UIElement item) { DockPanel.SetDock(item,Dock.Right); panel.Children.Add(item); }
    static TextBlock Caption(string text) => new() { Text=text, VerticalAlignment=VerticalAlignment.Center, FontSize=11, Foreground=Brush("#A6A7AB"), TextTrimming=TextTrimming.CharacterEllipsis };

    UIElement Navigation()
    {
        var nav=new StackPanel { Margin=new Thickness(8,6,8,8) };
        var library=Row(62);
        var settings=Tool("settings","素材库管理", (o,_)=>{
            var menu=LibraryMenu(false); menu.PlacementTarget=(Button)o;
            menu.Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom; menu.IsOpen=true;
        });
        settings.IsEnabled=Catalog!=null; Right(library,settings);
        Flat(libraryButton,"切换素材库"); libraryButton.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        library.Children.Add(libraryButton); nav.Children.Add(library); ConfigureLibraries();
        void Entry(string key)
        {
            var label=key=="★ 收藏" ? "我的收藏" : key;
            var button=Button("",(_,_)=>SelectNavigation(key)); Flat(button,label);
            button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            var row=Row(31); row.Margin=new Thickness(9,0,9,0);
            var count=Caption(""); Right(row,count);
            row.Children.Add(Glyph(key));
            row.Children.Add(new TextBlock { Text=label, VerticalAlignment=VerticalAlignment.Center, Margin=new Thickness(10,0,0,0) });
            button.Content=row; navigation[key]=(button,count); nav.Children.Add(button);
        }
        void Section(string label,RoutedEventHandler create,bool boards=false)
        {
            var row=Row(32); row.Margin=new Thickness(10,16,4,2);
            Right(row,Tool("add","新建"+label,create));
            if(boards) Right(row,Tool("folder","打开白板文件",(_,_)=>PickBoardFile()));
            row.Children.Add(Caption(label)); nav.Children.Add(row);
        }
        foreach(var mode in new[]{"全部素材","白板素材","图片","视频","★ 收藏","离线文件","垃圾桶"}) Entry(mode);
        Section("创作白板",(_,_)=>{
            var value=Prompt("新建白板","白板名称"); if(string.IsNullOrWhiteSpace(value)) return;
            var board=new Board { Name=value }; store.Data.Boards.Add(board); Persist(); RefreshBoards(board);
        },true);
        boardList.ItemTemplate=(DataTemplate)FindResource("BoardRow");
        boardList.SelectionChanged+=(_,_)=>{ if(!refreshing) ShowBoard(); };
        nav.Children.Add(boardList);
        Section("分类",(_,_)=>{
            var value=Prompt("新建分类","分类名称"); if(string.IsNullOrWhiteSpace(value)) return;
            if(!store.Data.Categories.Contains(value)) store.Data.Categories.Add(value);
            Persist(); RefreshCategories();
        });
        Entry("未分类");
        nav.Children.Add(categories); categories.MaxHeight=200; categories.ItemTemplate=(DataTemplate)FindResource("CategoryRow");
        categories.SelectionChanged+=(_,_)=>{ if(!refreshing) SelectCategoryFilter(categories.SelectedItem as string ?? ""); };
        foreach(var list in new[]{categories,boardList}) {
            list.Background=Brushes.Transparent;
            list.ItemContainerStyle=(Style)FindResource("NavigationItem");

        }
        Section("标签",(_,_)=>AddTag()); nav.Children.Add(tagDrop);
        nav.Children.Add(new Separator { Margin=new Thickness(0,16,0,6) });
        nav.Children.Add(Button("浏览器采集",(_,_)=>BrowserBridge.Configure(this)));
        var footer=Row(34);
        Right(footer,Tool("info","关于 Reference Desk",(_,_)=>ShowAbout()));
        var open=Button("",(_,_)=>OpenFolder(System.IO.Path.Combine(store.Root,"library.json")));
        Flat(open,"打开素材库文件夹");
        var link=new StackPanel { Orientation=Orientation.Horizontal };
        link.Children.Add(Glyph("folder",14)); link.Children.Add(Caption("  打开素材库"));
        open.Content=link; footer.Children.Add(open); nav.Children.Add(footer);
        return new ScrollViewer { Background=Brush("#232325"), Content=nav, VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
    }
    void UpdateNavigation()
    {
        // Avoid probing the file system for every asset during live filtering.
        var live=store.Data.Assets.Where(a=>a.DeletedAt==null && (!a.BoardMedia || a.CollectedFromBoard)).ToList();
        foreach(var (key,(button,count)) in navigation)
        {
            bool selected=key==filterMode && categoryFilter=="" && tagFilter=="";
            Active(button,selected);
            count.Foreground=selected ? Brushes.WhiteSmoke : Brush("#A5A6AB");
            count.Text=key switch {
                "全部素材"=>live.Count.ToString(),
                "图片"=>live.Count(a=>a.Kind!="Video").ToString(),
                "视频"=>live.Count(a=>a.Kind=="Video").ToString(),
                "白板素材"=>store.Data.Assets.Count(a=>a.BoardMedia && a.DeletedAt==null).ToString(),
                "★ 收藏"=>live.Count(a=>a.Favorite).ToString(),
                "未分类"=>live.Count(a=>a.Category=="").ToString(),
                "垃圾桶"=>store.Data.Assets.Count(a=>a.DeletedAt!=null).ToString(),
                _=>""
            };
        }
        colorCaption.Text=colorFilter=="" ? "全部颜色" : colorFilter;
        listHint.Visibility=assets.Items.Count==0 ? Visibility.Visible : Visibility.Collapsed;
        listHint.Text=store.Data.Assets.Count==0 ? "拖放图片或视频到这里" : "没有符合条件的素材";
    }

    DockPanel Browser()
    {
        var panel=new DockPanel { Background=Brush("#29292B") };
        var stack=new StackPanel { Margin=new Thickness(12,0,12,0) };
        DockPanel.SetDock(stack,Dock.Top); panel.Children.Add(stack);
        var head=Row(67);
        Right(head,Tool("full","最大化或还原素材列表 · Esc",(_,_)=>ToggleFocus(2)));
        var title=new StackPanel { VerticalAlignment=VerticalAlignment.Center };
        title.Children.Add(new TextBlock { Text="L I B R A R Y", FontSize=9, Foreground=Brush("#A6A7AB"),Margin=new Thickness(1,0,0,3) });
        title.Children.Add(heading); head.Children.Add(title); stack.Children.Add(head);
        var imports=Row(36);
        var folder=Tool("folder","导入文件夹",(_,_)=>{var d=new OpenFolderDialog(); if(d.ShowDialog()==true) _=ImportPaths([d.FolderName]);});
        var paste=Tool("paste","粘贴素材 · Ctrl+V",async(_,_)=>await PasteAssets());
        foreach(var b in new[]{folder,paste}) {
            b.Background=Brush("#373739"); b.Width=b.Height=34; b.Margin=new Thickness(6,1,0,1); Right(imports,b);
        }
        var import=Button("＋  导入素材",(_,_)=>ImportPicker());
        import.Background=Brush("#427FC4"); import.BorderThickness=new Thickness(0); import.Margin=new Thickness(0,1,0,1);
        imports.Children.Add(import); stack.Children.Add(imports);
        var box=new Grid { Height=34, Margin=new Thickness(0,8,0,8) };
        search.Margin=new Thickness(0); search.Padding=new Thickness(27,4,4,4); search.VerticalContentAlignment=VerticalAlignment.Center;
        search.ToolTip="搜索名称、分类、标签、备注，空格分隔关键词 · Ctrl+F";
        var hint=Caption("搜索名称、标签、备注…"); hint.Margin=new Thickness(31,0,0,0); hint.IsHitTestVisible=false;
        search.TextChanged+=(_,_)=>{ hint.Visibility=search.Text.Length==0 ? Visibility.Visible : Visibility.Collapsed; RefreshAssets(); };
        var lens=Glyph("search",14); lens.HorizontalAlignment=HorizontalAlignment.Left; lens.Margin=new Thickness(10,0,0,0);
        box.Children.Add(search); box.Children.Add(hint); box.Children.Add(lens); stack.Children.Add(box);
        var colors=new StackPanel { Visibility=Visibility.Collapsed, Children={ColorFilters()} };
        var arrow=Glyph("down",13); arrow.RenderTransformOrigin=new Point(.5,.5);
        var filter=Button("",(_,_)=>{
            colors.Visibility=colors.IsVisible ? Visibility.Collapsed : Visibility.Visible;
            arrow.RenderTransform=new RotateTransform(colors.Visibility==Visibility.Visible ? 180 : 0);
        });
        filter.HorizontalContentAlignment=HorizontalAlignment.Stretch; filter.Margin=new Thickness(0); filter.Padding=new Thickness(10,6,10,6);
        var row=Row(34); Right(row,arrow);
        row.Children.Add((FrameworkElement)FindResource("Spectrum"));
        var labels=new StackPanel { Margin=new Thickness(10,0,0,0), VerticalAlignment=VerticalAlignment.Center };
        labels.Children.Add(new TextBlock { Text="颜色筛选", FontWeight=FontWeights.SemiBold }); labels.Children.Add(colorCaption);
        row.Children.Add(labels); filter.Content=row; stack.Children.Add(filter); stack.Children.Add(colors);
        var bar=Row(43);
        var slider=new Slider { Minimum=80, Maximum=220, Value=thumbWidth, Width=48, Margin=new Thickness(6,0,2,0), ToolTip="缩略图大小" };
        slider.ValueChanged+=(_,_)=>{ thumbWidth=slider.Value; ConfigureTilePanel(); RefreshAssets(); };
        Right(bar,slider); Flat(sort,"排序方式"); sort.FontSize=11; sort.Content="导入时间 ↓  ﹀"; Right(bar,sort);
        selectionCount.ToolTip="从空白处拖动框选 · Ctrl / Shift 多选 · F2 批量编辑";
        bar.Children.Add(selectionCount); stack.Children.Add(bar);
        assets.Margin=new Thickness(8,0,0,0); assets.Background=Brushes.Transparent;
        panel.Children.Add(new Grid { Children={assets,listHint} });
        return panel;
    }

    void SetupDetails(StackPanel details)
    {
        Put(detailsContainer,6); detailsContainer.Background=Brush("#232325");
        var head=Row(66); DockPanel.SetDock(head,Dock.Top);
        Flat(toggleDetails,"收起或展开素材详情"); toggleDetails.Content=Glyph("panel");
        toggleDetails.Width=40; Right(head,toggleDetails); head.Children.Add(detailCaption);
        detailsContainer.Children.Add(head);
        editor.Content=details;
        var image=Glyph("图片",23);
        emptyDetails.Children.Add(new Border { Width=48, Height=48, CornerRadius=new CornerRadius(9),
            Background=Brush("#2C2D30"), BorderBrush=Brush("#393B40"), BorderThickness=new Thickness(1), Child=image });
        emptyDetails.Children.Add(emptyTitle); emptyDetails.Children.Add(emptyHint);
        editMany.Content="批量编辑"; editMany.Click+=(_,_)=>EditSelected();
        restore.Content="恢复选中素材"; restore.Click+=(_,_)=>RestoreSelected();
        emptyDetails.Children.Add(editMany); DockPanel.SetDock(restore,Dock.Top); detailsContainer.Children.Add(restore);
        detailBody.Children.Add(editor); detailBody.Children.Add(emptyDetails); detailsContainer.Children.Add(detailBody);
    }
    void DetailState(int count)
    {
        bool trash=filterMode=="垃圾桶";
        saveMetadata.Visibility=trash ? Visibility.Collapsed : Visibility.Visible;
        editor.Visibility=count==1 ? Visibility.Visible : Visibility.Collapsed;
        emptyDetails.Visibility=editor.Visibility==Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        emptyTitle.Text=count==0 ? "未选择素材" : $"已选择 {count} 项素材";
        emptyHint.Text=count==0 ? "在列表或白板中选择素材\n查看路径、分类、标签和颜色" :
            trash ? "恢复后可继续编辑" : "统一修改名称、分类、标签或备注";
        editMany.Visibility=count>1 && !trash ? Visibility.Visible : Visibility.Collapsed;
        restore.Visibility=count>0 && trash && !detailsCollapsed ? Visibility.Visible : Visibility.Collapsed;
    }
}
