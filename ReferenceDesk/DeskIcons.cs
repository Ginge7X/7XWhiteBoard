using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace ReferenceDesk;

internal static class DeskIcons
{
    // All glyphs share a 24-unit canvas and the same optical stroke weight.
    static readonly Dictionary<string, string> Paths = new()
    {
        ["全部素材"]="M3 3H10V10H3Z M14 3H21V10H14Z M3 14H10V21H3Z M14 14H21V21H14Z",
        ["白板素材"]="M3 4H21V20H3Z M10 4V20 M10 12H21",
        ["图片"]="M3 3H21V21H3Z M3 17L9 11L13 15L16 12L21 17 M14 7A1.5 1.5 0 1 0 17 7A1.5 1.5 0 1 0 14 7",
        ["视频"]="M4 5V19 M9 5L21 12L9 19Z",
        ["★ 收藏"]="M12 21L4 13C-3 5 7 0 12 7C17 0 27 5 20 13Z",
        ["未分类"]="M3 4H21V8H3Z M5 8V20H19V8 M10 12H14",
        ["离线文件"]="M4 5H20V16H15 M10 16H4V10 M3 3L21 21 M12 16V20 M8 20H16",
        ["垃圾桶"]="M3 6H21 M9 6V3H15V6 M5 6L6 21H18L19 6 M10 10V17 M14 10V17",
        ["folder"]="M2 6Q2 4 4 4H10L13 7H20Q22 7 22 9V18Q22 20 20 20H4Q2 20 2 18Z",
        ["add"]="M5 12H19 M12 5V19", ["minus"]="M5 12H19",
        ["full"]="M4 4H20V20H4Z", ["panel"]="M3 4H21V20H3Z M15 4V20",
        ["down"]="M6 9L12 15L18 9", ["search"]="M17 10A7 7 0 1 1 3 10A7 7 0 1 1 17 10 M15 15L21 21",
        ["paste"]="M8 5H4V21H20V5H16 M8 3H16V8H8Z",
        ["edit"]="M4 16L16 4L20 8L8 20L3 21Z M13 7L17 11",
        ["restore"]="M4 5V11H10 M4 11A8 8 0 1 1 6 18",
        ["text"]="M4 7V4H20V7 M12 4V20 M8 20H16",
        ["note"]="M4 3H20V14L14 21H4Z M14 21V14H20 M8 8H16",
        ["snap"]="M4 4H9V13A3 3 0 0 0 15 13V4H20V13A8 8 0 0 1 4 13Z M4 9H9 M15 9H20",
        ["undo"]="M9 4L3 10L9 16 M3 10H15A5 5 0 0 1 15 20H12",
        ["redo"]="M15 4L21 10L15 16 M21 10H9A5 5 0 0 0 9 20H12",
        ["save"]="M4 3H17L21 7V21H4Z M8 3V9H16V3 M8 21V14H17V21",
        ["more"]="M4 12H5 M12 12H13 M20 12H21",
        ["pin"]="M13 3L21 11 M14 4L7 10L4 10L14 20L14 17L20 10 M9 15L3 21",
        ["drag"]="M5 6V20H19V15 M10 14L21 3 M13 3H21V11",
        ["fit"]="M3 9V3H9 M15 3H21V9 M21 15V21H15 M9 21H3V15 M8 8H16V16H8Z",
        ["settings"]="M3 7H6 M10 7H21 M3 17H14 M18 17H21 M6 7A2 2 0 1 0 10 7A2 2 0 1 0 6 7 M14 17A2 2 0 1 0 18 17A2 2 0 1 0 14 17",
        ["info"]="M21 12A9 9 0 1 1 3 12A9 9 0 1 1 21 12 M12 11V16 M12 7V8"
    };
    internal static Viewbox Glyph(string key, double size=16)
    {
        var path = new Path { Data=Geometry.Parse(Paths[key]), Stroke=Brushes.WhiteSmoke,
            StrokeThickness=key=="more" ? 3 : 1.55, StrokeLineJoin=PenLineJoin.Round,
            StrokeStartLineCap=PenLineCap.Round, StrokeEndLineCap=PenLineCap.Round };
        return new Viewbox { Width=size, Height=size, Opacity=.83, IsHitTestVisible=false,
            Child=new Canvas { Width=24,Height=24,Children={path} } };
    }
    internal static void Flat(Button b, string tip)
    {
        b.ToolTip=tip;
        System.Windows.Automation.AutomationProperties.SetName(b,tip);
        ToolTipService.SetInitialShowDelay(b,350);
        b.Padding=new Thickness(0); b.Margin=new Thickness(1);
        b.BorderThickness=new Thickness(0); b.Background=Brushes.Transparent;
    }
    internal static Button Tool(string key,string tip,RoutedEventHandler click)
    {
        var b=MainWindow.Button("",click);
        Flat(b,tip); b.Width=b.Height=28; b.Content=Glyph(key);
        return b;
    }
    internal static void Active(Button b,bool active)
    {
        b.Background=active ? new SolidColorBrush(Color.FromRgb(46,94,142)) : Brushes.Transparent;
    }
}
