using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace ReferenceDesk;
public static class BoardRenderer
{
    public static BitmapSource Render(LibraryStore store,IReadOnlyList<BoardItem> items)
    {
        if(items.Count==0)throw new InvalidOperationException("请先框选素材。");
        var bounds=BoardGeometry.Bounds(items.Select(i=>new Rect(i.X,i.Y,i.Width,Math.Max(i.IsText ? 36 : 84,i.Height))));
        double factor=Math.Min(1,Math.Min(8192/bounds.Width,8192/bounds.Height)); var visual=new DrawingVisual();
        using(var dc=visual.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(27,33,35)),null,new Rect(0,0,Math.Ceiling(bounds.Width*factor),Math.Ceiling(bounds.Height*factor)));
            dc.PushTransform(new ScaleTransform(factor,factor));dc.PushTransform(new TranslateTransform(-bounds.X,-bounds.Y));
            foreach(var item in items)
            {
                var rect=new Rect(item.X,item.Y,item.Width,Math.Max(item.IsText ? 36 : 84,item.Height));
                if(item.IsText)
                {
                    var background=(Brush)new BrushConverter().ConvertFromString(item.BackgroundColor)!;dc.DrawRectangle(background,null,rect);
                    var text=new FormattedText(item.Text,CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),item.FontSize,(Brush)new BrushConverter().ConvertFromString(item.TextColor)!,1) {MaxTextWidth=Math.Max(1,rect.Width-20),MaxTextHeight=Math.Max(1,rect.Height-20)};
                    dc.DrawText(text,new Point(rect.X+10,rect.Y+10));
                }
                else if(store.Data.Assets.FirstOrDefault(a=>a.Id==item.AssetId) is Asset asset)
                { try{dc.DrawImage(LibraryStore.LoadImage(store.PreviewPath(asset),2048),rect);}catch{dc.DrawRectangle(Brushes.DimGray,null,rect);} }
            }
            dc.Pop();dc.Pop();
        }
        var bitmap=new RenderTargetBitmap(Math.Max(1,(int)Math.Ceiling(bounds.Width*factor)),Math.Max(1,(int)Math.Ceiling(bounds.Height*factor)),96,96,PixelFormats.Pbgra32);bitmap.Render(visual);bitmap.Freeze();return bitmap;
    }
}
