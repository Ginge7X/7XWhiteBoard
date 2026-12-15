using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace ReferenceDesk;
public sealed record AssetCardData(LibraryStore Store, Asset Asset, double Width);

public sealed class AssetCardPresenter : ContentControl
{
    public static readonly DependencyProperty CardProperty = DependencyProperty.Register(nameof(Card), typeof(AssetCardData),
        typeof(AssetCardPresenter), new PropertyMetadata(null, (element, args) =>
        {
            ((AssetCardPresenter)element).Content = args.NewValue is AssetCardData model ? new AssetCard(model.Store, model.Asset, model.Width) : null;
        }));
    public AssetCardData? Card { get => (AssetCardData?)GetValue(CardProperty); set => SetValue(CardProperty, value); }
}

public sealed class AssetCard : StackPanel
{
    readonly Image image;
    CancellationTokenSource? thumbnailRequest;
    public AssetCard(LibraryStore store, Asset asset, double width)
    {
        Width = width; string kind = MediaKind.Of(asset);
        var accent = (SolidColorBrush)new BrushConverter().ConvertFromString(kind == "VIDEO" ? "#7EB9E7" : kind == "GIF" ? "#C6A3E8" : "#D8DADE")!;
        var poster = new Grid { Height = width * .75, Background = new SolidColorBrush(Color.FromRgb(31, 31, 33)), ClipToBounds = true };
        image = new Image { Stretch = Stretch.Uniform }; poster.Children.Add(image);
        var placeholder=new TextBlock { Text="◇", FontSize=19, Opacity=.65, HorizontalAlignment=HorizontalAlignment.Center,
            VerticalAlignment=VerticalAlignment.Center, Foreground=accent, IsHitTestVisible=false };
        if(kind=="IMAGE") poster.Children.Add(placeholder);
        else poster.Children.Add(new Border {
            Width=26, Height=26, CornerRadius=new CornerRadius(13), Background=new SolidColorBrush(Color.FromArgb(150,15,16,19)),
            HorizontalAlignment=HorizontalAlignment.Center, VerticalAlignment=VerticalAlignment.Center, IsHitTestVisible=false,
            Child=kind=="VIDEO" ? DeskIcons.Glyph("视频",14) : DeskIcons.Glyph("restore",14)
        });
        void Badge(string label, HorizontalAlignment side)
        {
            poster.Children.Add(new Border { Background=new SolidColorBrush(Color.FromArgb(215,17,17,19)),
                CornerRadius=new CornerRadius(3), HorizontalAlignment=side, VerticalAlignment=VerticalAlignment.Bottom,
                Margin=new Thickness(3), Padding=new Thickness(4,1,4,1),
                Child=new TextBlock { Text=label, Foreground=accent, FontSize=9, FontWeight=FontWeights.SemiBold } });
        }
        Badge(System.IO.Path.GetExtension(asset.File).TrimStart('.').ToUpperInvariant(),HorizontalAlignment.Left);
        if(kind=="VIDEO" && asset.DurationSeconds is double seconds && seconds>=0 && seconds<3155760000)
            Badge(TimeSpan.FromSeconds(seconds).ToString(seconds>=3600 ? @"h\:mm\:ss" : @"mm\:ss"),HorizontalAlignment.Right);
        Children.Add(poster);
        if (kind == "GIF")
        {
            var gif = new GifImage(store.PathFor(asset), 360) { Stretch = Stretch.Uniform, IsHitTestVisible = false }; poster.Children.Insert(1, gif);
            MouseEnter += (_, _) => gif.Activate(); MouseLeave += (_, _) => gif.Dispose();
        }
        Children.Add(new TextBlock { FontSize=11, Text = (asset.Favorite ? "★ " : "") + asset.Name, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(2, 7, 2, 3), ToolTip = asset.Name });
        var meta=new DockPanel { Margin=new Thickness(2,0,2,0) };
        var bytes=new TextBlock { Text=asset.Size>=1048576 ? $"{asset.Size/1048576d:0.#} MB" : $"{asset.Size/1024d:0} KB", FontSize=9, Foreground=Brushes.DarkGray };
        DockPanel.SetDock(bytes,Dock.Right); meta.Children.Add(bytes);
        meta.Children.Add(new TextBlock { Text=kind=="VIDEO" ? "视频" : kind=="GIF" ? "动图" : "图片", FontSize=9, Foreground=accent });
        Children.Add(meta);
        Loaded += async (_, _) =>
        {
            thumbnailRequest?.Cancel();
            thumbnailRequest?.Dispose();
            thumbnailRequest = new CancellationTokenSource();
            var token = thumbnailRequest.Token;
            int level = ImageLod.Level(width * VisualTreeHelper.GetDpi(this).DpiScaleX);
            var source = await ThumbnailService.Load(store, asset, level, token);
            if (token.IsCancellationRequested || !IsLoaded) return;
            image.Source = source;
            placeholder.Visibility = source==null ? Visibility.Visible : Visibility.Collapsed;
        };
        Unloaded += (_, _) => { thumbnailRequest?.Cancel(); thumbnailRequest?.Dispose(); thumbnailRequest = null; image.Source = null; };
    }
}
