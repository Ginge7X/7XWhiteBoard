using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
namespace ReferenceDesk;
public sealed class ColorPicker : Window
{
    readonly Grid spectrum = new() { Width = 280, Height = 170, Cursor = Cursors.Cross, ClipToBounds = true };
    readonly Canvas markerLayer = new() { IsHitTestVisible = false };
    readonly Ellipse marker = new() { Width = 12, Height = 12, Stroke = Brushes.White, StrokeThickness = 2, Fill = Brushes.Transparent };
    readonly Border hueBar = new() { Height = 18, Margin = new Thickness(8, 10, 8, 6), Cursor = Cursors.Cross, ToolTip = "拖动选择色相" };
    readonly Canvas hueMarkers = new() { IsHitTestVisible = false };
    readonly Ellipse hueMarker = new() { Width = 14, Height = 14, Stroke = Brushes.White, StrokeThickness = 2 };
    readonly TextBox hex = new();
    readonly TextBox[] channels = [new(), new(), new()];
    readonly Border sample = new() { Height = 28, Margin = new Thickness(5) };
    double saturation = .6, value = .8; bool updating;
    public string SelectedHex { get; private set; } = "#4C7BD4";
    public event Action<string>? ColorChanged;
    double hue;
    public ColorPicker(string initial = "#4C7BD4")
    {
        Title = "调色盘"; Width = 340; Height = 510; ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var panel = new StackPanel { Margin = new Thickness(12) }; Content = panel;
        var presets = new WrapPanel(); panel.Children.Add(presets);
        foreach (var entry in ColorIndex.Palette) { var button = MainWindow.Button("", (_, _) => Set(entry.Hex)); button.Width = 22; button.Height = 22; button.Margin = new Thickness(2); button.Background = (Brush)new BrushConverter().ConvertFromString(entry.Hex)!; presets.Children.Add(button); }
        spectrum.Children.Add(new Border { Background = new LinearGradientBrush(Colors.White, Colors.Transparent, 0) });
        spectrum.Children.Add(new Border { Background = new LinearGradientBrush(Colors.Transparent, Colors.Black, 90) });
        markerLayer.Children.Add(marker);
        spectrum.Children.Add(markerLayer);
        var rainbow = new LinearGradientBrush { StartPoint = new Point(0,0), EndPoint = new Point(1,0) };
        for (int i = 0; i <= 6; i++) rainbow.GradientStops.Add(new GradientStop(FromHsv(i * 60 % 360, 1, 1), i / 6d));
        hueBar.Background = rainbow;
        hueMarkers.Children.Add(hueMarker);
        hueBar.Child = hueMarkers;
        panel.Children.Add(spectrum); panel.Children.Add(hueBar); panel.Children.Add(sample);
        panel.Children.Add(new TextBlock { Text = "HEX" }); panel.Children.Add(hex);
        var rgb = new UniformGrid { Columns = 3 }; panel.Children.Add(rgb);
        for (int i = 0; i < 3; i++) { var group = new StackPanel(); group.Children.Add(new TextBlock { Text = new[] { "R", "G", "B" }[i], Margin = new Thickness(5) }); group.Children.Add(channels[i]); rgb.Children.Add(group); channels[i].TextChanged += (_, _) => ReadRgb(); }
        hex.TextChanged += (_, _) => { if (!updating && hex.Text.Length == 7) try { Set(hex.Text); } catch { } };
        spectrum.MouseLeftButtonDown += (_, e) => { spectrum.CaptureMouse(); Pick(e.GetPosition(spectrum)); };
        spectrum.MouseMove += (_, e) => { if (spectrum.IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed) Pick(e.GetPosition(spectrum)); };
        spectrum.MouseLeftButtonUp += (_, _) => spectrum.ReleaseMouseCapture();
        hueBar.MouseLeftButtonDown += (_, e) => { hueBar.CaptureMouse(); PickHue(e.GetPosition(hueBar)); };
        hueBar.MouseMove += (_, e) => { if (hueBar.IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed) PickHue(e.GetPosition(hueBar)); };
        hueBar.MouseLeftButtonUp += (_, _) => hueBar.ReleaseMouseCapture();
        hueBar.SizeChanged += (_, _) => UpdateMarkers();
        panel.Children.Add(MainWindow.Button("使用此颜色", (_, _) => DialogResult = true));
        Set(initial.StartsWith('#') ? initial : "#4C7BD4");
    }
    void Pick(Point point) { saturation = Math.Clamp(point.X / spectrum.Width, 0, 1); value = 1 - Math.Clamp(point.Y / spectrum.Height, 0, 1); Publish(FromHsv(hue, saturation, value)); }
    void PickHue(Point point) { hue = Math.Clamp(point.X / Math.Max(1, hueBar.ActualWidth), 0, 1) * 359.999; Publish(FromHsv(hue, saturation, value)); }
    void ReadRgb() { if (updating) return; if (channels.All(c => byte.TryParse(c.Text, out _))) Set($"#{byte.Parse(channels[0].Text):X2}{byte.Parse(channels[1].Text):X2}{byte.Parse(channels[2].Text):X2}"); }
    void Set(string text)
    {
        var color = (Color)ColorConverter.ConvertFromString(text); double max = Math.Max(color.R, Math.Max(color.G, color.B)), min = Math.Min(color.R, Math.Min(color.G, color.B)), delta = max - min;
        double h = delta == 0 ? 0 : max == color.R ? 60 * ((color.G-color.B)/delta % 6) : max == color.G ? 60 * ((color.B-color.R)/delta+2) : 60 * ((color.R-color.G)/delta+4); if (h < 0) h += 360;
        hue = h; saturation = max == 0 ? 0 : delta / max; value = max / 255; Publish(color);
    }
    void Publish(Color color)
    {
        updating = true;
        SelectedHex = $"#{color.R:X2}{color.G:X2}{color.B:X2}";
        hex.Text = SelectedHex;
        channels[0].Text = color.R.ToString(); channels[1].Text = color.G.ToString(); channels[2].Text = color.B.ToString();
        sample.Background = new SolidColorBrush(color);
        UpdateMarkers();
        updating = false;
        ColorChanged?.Invoke(SelectedHex);
    }
    void UpdateMarkers()
    {
        var fullHue = new SolidColorBrush(FromHsv(hue, 1, 1));
        spectrum.Background = fullHue;
        hueMarker.Fill = fullHue;
        Canvas.SetLeft(hueMarker, Math.Clamp(hue / 360 * hueBar.ActualWidth - 7, 0, Math.Max(0, hueBar.ActualWidth - 14)));
        Canvas.SetTop(hueMarker, 2);
        Canvas.SetLeft(marker, Math.Clamp(saturation * spectrum.Width - 6, 0, spectrum.Width - 12));
        Canvas.SetTop(marker, Math.Clamp((1 - value) * spectrum.Height - 6, 0, spectrum.Height - 12));
    }
    static Color FromHsv(double h, double s, double v) { double c=v*s, x=c*(1-Math.Abs(h/60%2-1)), m=v-c; var (r,g,b) = h < 60 ? (c,x,0d) : h < 120 ? (x,c,0d) : h < 180 ? (0d,c,x) : h < 240 ? (0d,x,c) : h < 300 ? (x,0d,c) : (c,0d,x); return Color.FromRgb((byte)((r+m)*255),(byte)((g+m)*255),(byte)((b+m)*255)); }
}
