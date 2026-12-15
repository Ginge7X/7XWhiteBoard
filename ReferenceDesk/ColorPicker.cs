using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace ReferenceDesk;
public sealed class ColorPicker : Window
{
    readonly Image spectrum = new() { Width = 280, Height = 170, Cursor = Cursors.Cross };
    readonly Slider hue = new() { Minimum = 0, Maximum = 360, Margin = new Thickness(5), ToolTip = "色相" };
    readonly TextBox hex = new();
    readonly TextBox[] channels = [new(), new(), new()];
    readonly Border sample = new() { Height = 28, Margin = new Thickness(5) };
    double saturation = .6, value = .8; bool updating;
    public string SelectedHex { get; private set; } = "#4C7BD4";
    public ColorPicker(string initial = "#4C7BD4")
    {
        Title = "调色盘"; Width = 340; Height = 510; ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var panel = new StackPanel { Margin = new Thickness(12) }; Content = panel;
        var presets = new WrapPanel(); panel.Children.Add(presets);
        foreach (var entry in ColorIndex.Palette) { var button = MainWindow.Button("", (_, _) => Set(entry.Hex)); button.Width = 22; button.Height = 22; button.Margin = new Thickness(2); button.Background = (Brush)new BrushConverter().ConvertFromString(entry.Hex)!; presets.Children.Add(button); }
        panel.Children.Add(spectrum); panel.Children.Add(hue); panel.Children.Add(sample);
        panel.Children.Add(new TextBlock { Text = "HEX" }); panel.Children.Add(hex);
        var rgb = new UniformGrid { Columns = 3 }; panel.Children.Add(rgb);
        for (int i = 0; i < 3; i++) { var group = new StackPanel(); group.Children.Add(new TextBlock { Text = new[] { "R", "G", "B" }[i], Margin = new Thickness(5) }); group.Children.Add(channels[i]); rgb.Children.Add(group); channels[i].TextChanged += (_, _) => ReadRgb(); }
        hex.TextChanged += (_, _) => { if (!updating && hex.Text.Length == 7) try { Set(hex.Text); } catch { } };
        spectrum.MouseLeftButtonDown += (_, e) => { spectrum.CaptureMouse(); Pick(e.GetPosition(spectrum)); };
        spectrum.MouseMove += (_, e) => { if (spectrum.IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed) Pick(e.GetPosition(spectrum)); };
        spectrum.MouseLeftButtonUp += (_, _) => spectrum.ReleaseMouseCapture();
        hue.ValueChanged += (_, _) => { if (!updating) Publish(FromHsv(hue.Value, saturation, value)); RenderSpectrum(); };
        panel.Children.Add(MainWindow.Button("使用此颜色", (_, _) => DialogResult = true));
        Set(initial.StartsWith('#') ? initial : "#4C7BD4");
    }
    void Pick(Point point) { saturation = Math.Clamp(point.X / spectrum.Width, 0, 1); value = 1 - Math.Clamp(point.Y / spectrum.Height, 0, 1); Publish(FromHsv(hue.Value, saturation, value)); }
    void ReadRgb() { if (updating) return; if (channels.All(c => byte.TryParse(c.Text, out _))) Set($"#{byte.Parse(channels[0].Text):X2}{byte.Parse(channels[1].Text):X2}{byte.Parse(channels[2].Text):X2}"); }
    void Set(string text)
    {
        var color = (Color)ColorConverter.ConvertFromString(text); double max = Math.Max(color.R, Math.Max(color.G, color.B)), min = Math.Min(color.R, Math.Min(color.G, color.B)), delta = max - min;
        double h = delta == 0 ? 0 : max == color.R ? 60 * ((color.G-color.B)/delta % 6) : max == color.G ? 60 * ((color.B-color.R)/delta+2) : 60 * ((color.R-color.G)/delta+4); if (h < 0) h += 360;
        updating = true; hue.Value = h; updating = false; saturation = max == 0 ? 0 : delta / max; value = max / 255; Publish(color); RenderSpectrum();
    }
    void Publish(Color color) { updating = true; SelectedHex = $"#{color.R:X2}{color.G:X2}{color.B:X2}"; hex.Text = SelectedHex; channels[0].Text = color.R.ToString(); channels[1].Text = color.G.ToString(); channels[2].Text = color.B.ToString(); sample.Background = new SolidColorBrush(color); updating = false; }
    void RenderSpectrum()
    {
        const int w = 280, h = 170; var pixels = new byte[w*h*4]; for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { var color = FromHsv(hue.Value,x/(double)(w-1),1-y/(double)(h-1)); int p = (y*w+x)*4; pixels[p]=color.B; pixels[p+1]=color.G; pixels[p+2]=color.R; pixels[p+3]=255; }
        spectrum.Source = BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,pixels,w*4);
    }
    static Color FromHsv(double h, double s, double v) { double c=v*s, x=c*(1-Math.Abs(h/60%2-1)), m=v-c; var (r,g,b) = h < 60 ? (c,x,0d) : h < 120 ? (x,c,0d) : h < 180 ? (0d,c,x) : h < 240 ? (0d,x,c) : h < 300 ? (x,0d,c) : (c,0d,x); return Color.FromRgb((byte)((r+m)*255),(byte)((g+m)*255),(byte)((b+m)*255)); }
}
